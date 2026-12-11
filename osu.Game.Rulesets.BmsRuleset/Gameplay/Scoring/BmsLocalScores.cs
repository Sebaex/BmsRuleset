using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;

internal static class BmsLocalScores
{
    private static readonly ConditionalWeakTable<ScoreInfo, ManiaPlaybackRequest> maniaPlaybackRequests = new();

    internal static ScoreInfo ForPlayback(ScoreInfo displayedScore, RulesetInfo bmsRuleset)
    {
        if (IsManiaPlaybackRequest(displayedScore))
            return displayedScore;

        if (!IsManiaScore(displayedScore)
            || displayedScore.BeatmapInfo == null
            || BmsForeignBeatmapConverterRegistry.FindConverter(displayedScore.BeatmapInfo) == null
            || !TryConvertManiaMods(displayedScore.Mods, out var convertedMods))
            return displayedScore;

        var playbackScore = displayedScore.DeepClone();
        playbackScore.Ruleset = bmsRuleset;
        playbackScore.Mods =
        [
            new BmsModGaugeAutoShift(),
            new BmsModHideScratch(),
            .. convertedMods,
        ];
        maniaPlaybackRequests.Add(playbackScore, new ManiaPlaybackRequest(displayedScore.Ruleset));
        return playbackScore;
    }

    internal static ScoreInfo ForProjection(ScoreInfo projectedScore, ScoreInfo playbackScore)
    {
        if (GetManiaRuleset(playbackScore) is not { } maniaRuleset)
            throw new InvalidOperationException("A projected Mania score requires its BMS playback request.");

        var displayScore = projectedScore.DeepClone();
        displayScore.Ruleset = playbackScore.Ruleset;
        displayScore.Mods =
        [
            .. playbackScore.Mods.Where(mod => mod is not BmsModGauge).Select(mod => mod.DeepClone()),
            .. projectedScore.Mods.OfType<BmsModGauge>().Select(mod => mod.DeepClone()),
        ];
        maniaPlaybackRequests.Add(displayScore, new ManiaPlaybackRequest(maniaRuleset));
        return displayScore;
    }

    internal static bool IsManiaPlaybackRequest(ScoreInfo score) => maniaPlaybackRequests.TryGetValue(score, out _);

    internal static void PreserveManiaPlaybackRequest(ScoreInfo source, ScoreInfo clone)
    {
        if (GetManiaRuleset(source) is { } ruleset)
            maniaPlaybackRequests.Add(clone, new ManiaPlaybackRequest(ruleset));
    }

    internal static RulesetInfo? GetManiaRuleset(ScoreInfo score) =>
        maniaPlaybackRequests.TryGetValue(score, out var request) ? request.Ruleset : null;

    internal static IEnumerable<ScoreInfo> ForRuleset(this IEnumerable<ScoreInfo> scores, string rulesetShortName, IBeatmapInfo? beatmap)
    {
        var includeMania = rulesetShortName == Constant.SHORT_NAME
                           && beatmap != null
                           && BmsForeignBeatmapConverterRegistry.FindConverter(beatmap) != null;

        foreach (var score in scores)
        {
            if (score.Ruleset.ShortName == rulesetShortName)
            {
                yield return score;
                continue;
            }

            if (!includeMania || score.Ruleset.OnlineID != 3)
                continue;

            if (!TryConvertManiaMods(score.Mods, out _))
                continue;

            var projected = score.IsManaged ? score.Detach() : score.DeepClone();
            projected.Mods =
            [
                .. projected.Mods,
                new BmsModGaugeAutoShift(),
                new BmsModHideScratch(),
            ];
            yield return projected;
        }
    }

    private static bool IsManiaScore(ScoreInfo score) => score.Ruleset.OnlineID == 3;

    internal static bool HasCompatibleManiaMods(IEnumerable<Mod> maniaMods, IEnumerable<Mod> playbackMods)
    {
        if (!TryConvertManiaMods(maniaMods, out var convertedMods))
            return false;

        var playbackModArray = playbackMods
            .Where(mod => mod is not BmsModGauge and not BmsModGaugeAutoShift and not BmsModHideScratch)
            .ToArray();

        return convertedMods.Length == playbackModArray.Length
               && convertedMods.All(mod => playbackModArray.Any(mod.Equals))
               && playbackModArray.All(mod => convertedMods.Any(mod.Equals));
    }

    private static bool TryConvertManiaMods(IEnumerable<Mod> sourceMods, out Mod[] convertedMods)
    {
        var result = new List<Mod>();

        foreach (var mod in sourceMods)
        {
            switch (mod)
            {
                case BmsModGauge:
                case BmsModGaugeAutoShift:
                case BmsModHideScratch:
                    continue;

                case ModHalfTime:
                {
                    var target = new BmsModHalfTime();
                    target.CopyCommonSettingsFrom(mod);
                    result.Add(target);
                    break;
                }

                case ModDoubleTime:
                {
                    var target = new BmsModDoubleTime();
                    target.CopyCommonSettingsFrom(mod);
                    result.Add(target);
                    break;
                }

                case ModRandom { Seed.Value: not null }:
                {
                    var target = new BmsModManiaRandom();
                    target.CopyCommonSettingsFrom(mod);
                    result.Add(target);
                    break;
                }

                case ModRandom:
                    convertedMods = [];
                    return false;

                case ModClassic:
                    result.Add(new BmsModManiaClassic());
                    break;

                case ModScoreV2:
                    result.Add(new BmsModManiaScoreV2());
                    break;

                case BmsModManiaClassic:
                    result.Add(new BmsModManiaClassic());
                    break;

                case ModDifficultyAdjust:
                {
                    var target = new BmsModManiaDifficultyAdjust();
                    target.CopyCommonSettingsFrom(mod);
                    result.Add(target);
                    break;
                }

                case BmsModMirror:
                case Mod { Acronym: "MR" }:
                    result.Add(new BmsModMirror());
                    break;

                case BmsModInvert:
                case Mod { Acronym: "IN" }:
                    result.Add(new BmsModInvert());
                    break;

                default:
                    convertedMods = [];
                    return false;
            }
        }

        convertedMods = result.ToArray();
        return true;
    }

    private sealed class ManiaPlaybackRequest(RulesetInfo ruleset)
    {
        internal RulesetInfo Ruleset { get; } = ruleset;
    }
}
