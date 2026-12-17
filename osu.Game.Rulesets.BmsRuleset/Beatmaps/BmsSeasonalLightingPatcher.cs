using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using osu.Framework.Bindables;
using osu.Framework.Logging;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.UI;
using osu.Game.Seasonal;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps;

/// <summary>
///     Keeps native BMS charts out of the main menu seasonal lighting, which unconditionally
///     converts the current beatmap to osu! (ruleset 0) on every beatmap change.
/// </summary>
/// <remarks>
///     Upstream has no catch around that conversion, so when a BMS chart is left selected the
///     resulting <see cref="BeatmapInvalidForRulesetException"/> faults on the update thread and
///     surfaces as a crash at startup. Denying here must therefore log instead of throw:
///     gameplay/difficulty callers keep receiving the typed exception from
///     <see cref="BmsWorkingBeatmap.GetPlayableBeatmap"/>, which they already handle.
/// </remarks>
internal static class BmsSeasonalLightingPatcher
{
    private const string harmony_id = "osu.Game.Rulesets.BmsRuleset.SeasonalLighting";

    private static readonly FieldInfo? workingField = AccessTools.Field(typeof(MainMenuSeasonalLighting), "working");
    private static readonly FieldInfo? osuRulesetField = AccessTools.Field(typeof(MainMenuSeasonalLighting), "osuRuleset");
    private static readonly FieldInfo? beatmapClockField = AccessTools.Field(typeof(MainMenuSeasonalLighting), "beatmapClock");
    private static readonly FieldInfo? hitObjectsField = AccessTools.Field(typeof(MainMenuSeasonalLighting), "hitObjects");

    private static bool installed;

    internal static bool InstallOnce()
    {
        if (installed)
            return true;

        var target = AccessTools.Method(typeof(MainMenuSeasonalLighting), "updateBeatmap");
        var prefixMethod = AccessTools.Method(typeof(BmsSeasonalLightingPatcher), nameof(updateBeatmapPrefix));

        if (target == null || prefixMethod == null)
        {
            BmsLogger.Log("BMS SeasonalLightingPatcher: Cannot install Harmony patch. Missing updateBeatmap.", level: LogLevel.Error);
            return false;
        }

        try
        {
            new Harmony(harmony_id).Patch(target, prefix: new HarmonyMethod(prefixMethod));
            installed = true;
            return true;
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "BMS SeasonalLightingPatcher: Failed to install Harmony patch. Native BMS charts may fault seasonal menu lighting.");
            return false;
        }
    }

    internal static bool updateBeatmapPrefix(MainMenuSeasonalLighting __instance)
    {
        var working = workingField?.GetValue(__instance) as IBindable<WorkingBeatmap>;
        var osuRuleset = osuRulesetField?.GetValue(__instance) as IRulesetInfo;

        if (working?.Value == null || osuRuleset == null
            || !BmsForeignBeatmapConverterRegistry.DeniesNativeBmsConversion(working.Value.BeatmapInfo, osuRuleset))
            return true;

        var denied = BmsForeignBeatmapConverterRegistry.CreateNativeBmsConversionDeniedException(osuRuleset);
        BmsLogger.Log($"Skipping seasonal menu lighting for native BMS chart: {denied.Message}", level: LogLevel.Error, exception: denied);

        beatmapClockField?.SetValue(__instance, null);
        hitObjectsField?.SetValue(__instance, new List<HitObject>());
        return false;
    }
}
