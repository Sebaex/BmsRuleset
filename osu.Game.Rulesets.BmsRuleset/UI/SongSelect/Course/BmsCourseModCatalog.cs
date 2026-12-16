using System.Collections.Generic;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.LongNoteMode;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Course;

/// <summary>
/// Defines the optional mods that Course mode exposes independently of the general song select catalog.
/// </summary>
internal static class BmsCourseModCatalog
{
    private static readonly Mod[] allowedMods = [
            new BmsModHideScratch(),
            new BmsModNoMine(),
            new BmsModNoBad(),
            new BmsModHalfTime(),
            new BmsModConstant(),

            new BmsModClassGauge(),
            new BmsModExClassGauge(),
            new BmsModExHardClassGauge(),
            new BmsModNoGood(),
            new BmsModNoGreat(),
            new BmsModDoubleTime(),

            new BmsModGaugeAutoShift(),

            new BmsModMirror(),

            new BmsModLongNote(),
            new BmsModChargeNote(),
            new BmsModHellChargeNote(),
            new BmsModBackgroundKeysound(),
            new BmsModExtraMode(),
    ];

    internal static IReadOnlyList<Mod> AllowedMods => allowedMods;

    internal static bool IsAllowed(Mod mod)
    {
        foreach (var allowedMod in allowedMods)
        {
            if (allowedMod.GetType().IsInstanceOfType(mod))
                return true;
        }

        return false;
    }
}
