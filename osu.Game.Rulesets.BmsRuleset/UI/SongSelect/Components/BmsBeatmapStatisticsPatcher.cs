using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Online.API;
using osu.Game.Rulesets;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Select;

namespace osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Components;

/// <summary>
/// Applies selected mods when the song-select title wedge calculates BMS object statistics.
/// </summary>
internal static class BmsBeatmapStatisticsPatcher
{
    private const string harmony_id = "osu.Game.Rulesets.BmsRuleset.BeatmapStatistics";

    private static readonly Type difficultyDisplayType = typeof(BeatmapTitleWedge.DifficultyDisplay);
    private static readonly PropertyInfo? difficultyDisplayBeatmap = AccessTools.Property(difficultyDisplayType, "beatmap");
    private static readonly PropertyInfo? difficultyDisplayRuleset = AccessTools.Property(difficultyDisplayType, "ruleset");
    private static readonly PropertyInfo? difficultyDisplayMods = AccessTools.Property(difficultyDisplayType, "mods");
    private static readonly FieldInfo? countStatisticsDisplay = AccessTools.Field(difficultyDisplayType, "countStatisticsDisplay");
    private static readonly ConditionalWeakTable<BeatmapTitleWedge.DifficultyDisplay, CountStatisticsState> countStatisticsStates = new();

    [ThreadStatic]
    private static bool calculatingTitleWedgeStatistics;

    internal static void InstallOnce()
    {
        var target = AccessTools.Method(typeof(WorkingBeatmap), nameof(WorkingBeatmap.GetPlayableBeatmap),
            [typeof(IRulesetInfo), typeof(IReadOnlyList<Mod>), typeof(CancellationToken)]);
        var prefix = AccessTools.Method(typeof(BmsBeatmapStatisticsPatcher), nameof(BmsBeatmapStatisticsPatcher.prefix));

        if (target != null && prefix != null)
            new Harmony(harmony_id).Patch(target, prefix: new HarmonyMethod(prefix));

        var updateCountStatistics = AccessTools.Method(difficultyDisplayType, "updateCountStatistics");
        var updateCountPrefix = AccessTools.Method(typeof(BmsBeatmapStatisticsPatcher), nameof(updateCountStatisticsPrefix));
        if (updateCountStatistics != null && updateCountPrefix != null)
            new Harmony(harmony_id).Patch(updateCountStatistics, prefix: new HarmonyMethod(updateCountPrefix));

        var updateDifficultyStatistics = AccessTools.Method(difficultyDisplayType, "updateDifficultyStatistics");
        var updateDifficultyPostfix = AccessTools.Method(typeof(BmsBeatmapStatisticsPatcher), nameof(updateDifficultyStatisticsPostfix));
        if (updateDifficultyStatistics != null && updateDifficultyPostfix != null)
            new Harmony(harmony_id).Patch(updateDifficultyStatistics, postfix: new HarmonyMethod(updateDifficultyPostfix));
    }

    private static bool updateCountStatisticsPrefix(BeatmapTitleWedge.DifficultyDisplay __instance, CancellationToken cancellationToken)
    {
        var workingBeatmap = getBindableValue<WorkingBeatmap>(difficultyDisplayBeatmap, __instance);
        var ruleset = getBindableValue<RulesetInfo>(difficultyDisplayRuleset, __instance);

        if (workingBeatmap == null || workingBeatmap is DummyWorkingBeatmap || ruleset == null)
            return true;

        var mods = getBindableValue<IReadOnlyList<Mod>>(difficultyDisplayMods, __instance) ?? [];
        var snapshot = mods.Select(mod => new APIMod(mod)).ToArray();
        var affectsStatistics = affectsBeatmapStatistics(mods);

        if (ruleset.ShortName != Constant.SHORT_NAME)
        {
            countStatisticsStates.GetValue(__instance, static _ => new CountStatisticsState())
                                 .Update(workingBeatmap.BeatmapInfo.Hash, ruleset.ShortName, snapshot, affectsStatistics);

            if (BmsForeignBeatmapConverterRegistry.DeniesNativeBmsConversion(workingBeatmap.BeatmapInfo, ruleset))
            {
                // Upstream calculates these statistics on a fire-and-forget task with no catch,
                // so converting a native BMS chart for a foreign ruleset would fault the task and crash the game.
                clearCountStatistics(__instance);
                return false;
            }

            return true;
        }

        if (!affectsStatistics)
        {
            countStatisticsStates.GetValue(__instance, static _ => new CountStatisticsState())
                                 .Update(workingBeatmap.BeatmapInfo.Hash, ruleset.ShortName, snapshot, false);
            return true;
        }

        updateCountStatistics(__instance, workingBeatmap, ruleset, mods, cancellationToken);
        return false;
    }

    private static void updateDifficultyStatisticsPostfix(BeatmapTitleWedge.DifficultyDisplay __instance)
    {
        var workingBeatmap = getBindableValue<WorkingBeatmap>(difficultyDisplayBeatmap, __instance);
        var ruleset = getBindableValue<RulesetInfo>(difficultyDisplayRuleset, __instance);

        if (workingBeatmap == null || workingBeatmap is DummyWorkingBeatmap || ruleset == null)
            return;

        var mods = getBindableValue<IReadOnlyList<Mod>>(difficultyDisplayMods, __instance) ?? [];
        var state = countStatisticsStates.GetValue(__instance, static _ => new CountStatisticsState());
        var modSnapshot = mods.Select(mod => new APIMod(mod)).ToArray();
        var affectsStatistics = affectsBeatmapStatistics(mods);

        if (state.Matches(workingBeatmap.BeatmapInfo.Hash, ruleset.ShortName, modSnapshot))
            return;

        if (!state.AffectsStatistics && !affectsStatistics)
        {
            state.Update(workingBeatmap.BeatmapInfo.Hash, ruleset.ShortName, modSnapshot, false);
            return;
        }

        var cancellationToken = getCancellationToken(__instance);

        if (ruleset.ShortName == Constant.SHORT_NAME)
            updateCountStatistics(__instance, workingBeatmap, ruleset, mods, cancellationToken);
        else if (BmsForeignBeatmapConverterRegistry.DeniesNativeBmsConversion(workingBeatmap.BeatmapInfo, ruleset))
            clearCountStatistics(__instance);
        else
            AccessTools.Method(difficultyDisplayType, "updateCountStatistics")?.Invoke(__instance, [cancellationToken]);
    }

    private static void updateCountStatistics(
        BeatmapTitleWedge.DifficultyDisplay display,
        WorkingBeatmap workingBeatmap,
        RulesetInfo ruleset,
        IReadOnlyList<Mod> mods,
        CancellationToken cancellationToken)
    {
        if (workingBeatmap is DummyWorkingBeatmap)
            return;

        var state = countStatisticsStates.GetValue(display, static _ => new CountStatisticsState());
        var modSnapshot = mods.Select(mod => new APIMod(mod)).ToArray();
        var generation = state.Update(workingBeatmap.BeatmapInfo.Hash, ruleset.ShortName, modSnapshot, affectsBeatmapStatistics(mods));
        var statisticsDisplay = countStatisticsDisplay?.GetValue(display) as BeatmapTitleWedge.DifficultyStatisticsDisplay;

        if (statisticsDisplay == null)
            return;

        var playbackMods = mods.Select(mod => mod.DeepClone()).ToArray();

        _ = Task.Run(() =>
        {
            try
            {
                calculatingTitleWedgeStatistics = true;
                var playableBeatmap = workingBeatmap.GetPlayableBeatmap(ruleset, playbackMods, cancellationToken);
                calculatingTitleWedgeStatistics = false;
                var statistics = playableBeatmap.GetStatistics()
                                                 .Select(statistic => new BeatmapTitleWedge.StatisticDifficulty.Data(
                                                     statistic.Name,
                                                     statistic.BarDisplayLength ?? 0,
                                                     statistic.BarDisplayLength ?? 0,
                                                     1,
                                                     statistic.Content))
                                                 .ToList();

                var action = new Action(() =>
                {
                    if (cancellationToken.IsCancellationRequested || !state.IsCurrent(generation))
                        return;

                    statisticsDisplay.Statistics = statistics;
                    statisticsDisplay.FadeIn(200, Easing.OutQuint);
                });
                AccessTools.Method(typeof(Drawable), "Schedule", [typeof(Action)])?.Invoke(display, [action]);
            }
            catch (OperationCanceledException)
            {
                calculatingTitleWedgeStatistics = false;
            }
            catch (Exception exception)
            {
                calculatingTitleWedgeStatistics = false;
                Logger.Log($"Failed to update BMS beatmap statistics with selected mods: {exception}", LoggingTarget.Runtime, LogLevel.Error);
            }
        }, cancellationToken);
    }

    private static T? getBindableValue<T>(PropertyInfo? property, BeatmapTitleWedge.DifficultyDisplay display)
    {
        if (property?.GetValue(display) is IBindable<T> bindable)
            return bindable.Value;

        return default;
    }

    private static bool affectsBeatmapStatistics(IEnumerable<Mod> mods) => mods.Any(mod => mod is IAffectsBeatmapStatistics);

    private static CancellationToken getCancellationToken(BeatmapTitleWedge.DifficultyDisplay display)
    {
        var cancellationSource = AccessTools.Field(difficultyDisplayType, "cancellationSource")?.GetValue(display) as CancellationTokenSource;
        return cancellationSource?.Token ?? CancellationToken.None;
    }

    private sealed class CountStatisticsState
    {
        private string? beatmapHash;
        private string? rulesetShortName;
        private APIMod[] mods = [];
        private int generation;

        internal bool AffectsStatistics { get; private set; }

        internal bool Matches(string hash, string shortName, APIMod[] modSnapshot)
            => beatmapHash == hash && rulesetShortName == shortName && mods.SequenceEqual(modSnapshot);

        internal int Update(string hash, string shortName, APIMod[] modSnapshot, bool affectsStatistics)
        {
            beatmapHash = hash;
            rulesetShortName = shortName;
            mods = modSnapshot;
            AffectsStatistics = affectsStatistics;
            return Interlocked.Increment(ref generation);
        }

        internal bool IsCurrent(int value) => Volatile.Read(ref generation) == value;
    }

    private static void clearCountStatistics(BeatmapTitleWedge.DifficultyDisplay display)
    {
        if (countStatisticsDisplay?.GetValue(display) is BeatmapTitleWedge.DifficultyStatisticsDisplay statisticsDisplay)
        {
            statisticsDisplay.Statistics = [];
            statisticsDisplay.FadeOut();
        }
    }

    // ReSharper disable InconsistentNaming
    private static bool prefix(WorkingBeatmap __instance, IRulesetInfo ruleset, ref IBeatmap __result)
    {
        // Working beatmaps that bypass BmsWorkingBeatmap still pass through here;
        // apply the same native BMS denial (see BmsForeignBeatmapConverterRegistry).
        if (BmsForeignBeatmapConverterRegistry.DeniesNativeBmsConversion(__instance.BeatmapInfo, ruleset))
        {
            if (!calculatingTitleWedgeStatistics && !isTitleWedgeCall())
                throw BmsForeignBeatmapConverterRegistry.CreateNativeBmsConversionDeniedException(ruleset);

            __result = new BmsBeatmap
            {
                BeatmapInfo = __instance.BeatmapInfo.Clone(),
            };
            return false;
        }

        if (ruleset.ShortName != Constant.SHORT_NAME || (!calculatingTitleWedgeStatistics && !isTitleWedgeCall()))
            return true;

        var converter = ruleset.CreateInstance().CreateBeatmapConverter(__instance.Beatmap);
        if (converter.CanConvert())
            return true;

        __result = new BmsBeatmap
        {
            BeatmapInfo = __instance.BeatmapInfo.Clone(),
        };
        return false;
    }
    // ReSharper restore InconsistentNaming

    private static bool isTitleWedgeCall() => new StackTrace().GetFrames().Any(frame =>
        frame.GetMethod()?.DeclaringType?.FullName?.Contains("BeatmapTitleWedge", StringComparison.Ordinal) == true);
}
