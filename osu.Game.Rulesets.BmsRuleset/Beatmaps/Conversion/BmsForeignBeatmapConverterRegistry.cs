using System;
using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.UI;

namespace osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;

internal static class BmsForeignBeatmapConverterRegistry
{
    private static readonly IBmsForeignBeatmapConverter[] converters =
    [
        new Mania7KBeatmapConverter(),
    ];

    public static IBmsForeignBeatmapConverter? FindConverter(IBeatmap source) =>
        findConverter(converters, converter => converter.CanConvert(source), source.BeatmapInfo.Ruleset.ShortName);

    public static IBmsForeignBeatmapConverter? FindConverter(IBeatmapInfo source) =>
        findConverter(converters, converter => converter.CanConvert(source), source.Ruleset.ShortName);

    public static bool AllowsGameplay(IBeatmapInfo source, RulesetInfo targetRuleset, bool allowConversion)
    {
        if (source.AllowGameplayWithRuleset(targetRuleset, allowConversion))
            return true;

        return allowConversion
               && targetRuleset.ShortName == Constant.SHORT_NAME
               && FindConverter(source) != null;
    }

    // Native BMS charts are owned by BMS hit objects that foreign converters cannot interpret
    // (they expose no position/column interfaces), so deny conversion instead of letting each
    // target ruleset reject or silently degrade them.
    internal static bool DeniesNativeBmsConversion(IBeatmapInfo source, IRulesetInfo target) =>
        source.Ruleset.ShortName == Constant.SHORT_NAME
        && target.ShortName != Constant.SHORT_NAME;

    internal static BeatmapInvalidForRulesetException CreateNativeBmsConversionDeniedException(IRulesetInfo target) =>
        new($"Native BMS charts can only be played with the BMS ruleset (requested: {target.InstantiationInfo}).");

    internal static IBmsForeignBeatmapConverter? FindConverter(
        IBeatmap source,
        IReadOnlyList<IBmsForeignBeatmapConverter> candidates) =>
        findConverter(candidates, converter => converter.CanConvert(source), source.BeatmapInfo.Ruleset.ShortName);

    private static IBmsForeignBeatmapConverter? findConverter(
        IReadOnlyList<IBmsForeignBeatmapConverter> candidates,
        Func<IBmsForeignBeatmapConverter, bool> canConvert,
        string sourceRuleset)
    {
        IBmsForeignBeatmapConverter? match = null;

        foreach (var converter in candidates)
        {
            if (!canConvert(converter))
                continue;

            if (match != null)
            {
                throw new InvalidOperationException(
                    $"Multiple BMS beatmap converters match {sourceRuleset}: " +
                    $"{match.GetType().Name} and {converter.GetType().Name}.");
            }

            match = converter;
        }

        return match;
    }
}
