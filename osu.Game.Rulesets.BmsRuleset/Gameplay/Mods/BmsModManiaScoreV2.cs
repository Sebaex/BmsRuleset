using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public class BmsModManiaScoreV2 : Mod
{
    public override string Name => BmsStrings.ModManiaScoreV2Name.ToString();

    public override string Acronym => BmsStrings.ModManiaScoreV2Acronym.ToString();

    public override LocalisableString Description => BmsStrings.ModManiaScoreV2;

    public override IconUsage? Icon => OsuIcon.ModScoreV2;

    public override ModType Type => ModType.System;
}
