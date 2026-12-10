using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public class BmsModManiaClassic : Mod
{
    public override string Name => BmsStrings.ModManiaClassicName.ToString();

    public override string Acronym => BmsStrings.ModManiaClassicAcronym.ToString();

    public override LocalisableString Description => BmsStrings.ModManiaClassic;

    public override IconUsage? Icon => OsuIcon.ModClassic;

    public override ModType Type => ModType.System;
}
