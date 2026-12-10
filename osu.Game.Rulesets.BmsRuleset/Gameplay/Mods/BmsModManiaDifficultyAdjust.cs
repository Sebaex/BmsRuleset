using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public class BmsModManiaDifficultyAdjust : ModDifficultyAdjust, IApplicableToDifficulty
{
    public override string Name => BmsStrings.ModManiaDifficultyAdjustName.ToString();

    public override string Acronym => BmsStrings.ModManiaDifficultyAdjustAcronym.ToString();

    public override LocalisableString Description => BmsStrings.ModManiaDifficultyAdjust;

    public override IconUsage? Icon => OsuIcon.ModDifficultyAdjust;

    public override ModType Type => ModType.System;

    void IApplicableToDifficulty.ApplyToDifficulty(BeatmapDifficulty difficulty)
    {
    }
}
