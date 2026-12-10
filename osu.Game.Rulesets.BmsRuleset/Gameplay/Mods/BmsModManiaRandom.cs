using System;
using System.Linq;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public class BmsModManiaRandom : ModRandom, IApplicableAfterBeatmapConversion
{
    public override string Name => BmsStrings.ModManiaRandomName.ToString();

    public override string Acronym => BmsStrings.ModManiaRandomAcronym.ToString();

    public override LocalisableString Description => BmsStrings.ModManiaRandom;

    public override IconUsage? Icon => OsuIcon.ModRandom;

    public override ModType Type => ModType.System;

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        if (beatmap is not BmsBeatmap { LayoutVariant: BmsLayoutVariant.Bme7K } bmsBeatmap)
            return;

        Seed.Value ??= RNG.Next();
        var rng = new Random(Seed.Value.Value);
        var shuffledColumns = Enumerable.Range(1, 7).OrderBy(_ => rng.Next()).ToArray();

        foreach (var hitObject in bmsBeatmap.HitObjects.Concat(bmsBeatmap.InvisibleNotes))
        {
            if (hitObject.Column is >= 1 and <= 7)
                hitObject.Column = shuffledColumns[hitObject.Column - 1];
        }
    }
}
