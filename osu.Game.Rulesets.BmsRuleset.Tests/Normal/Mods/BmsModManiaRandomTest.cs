using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Mods;

[TestFixture]
public class BmsModManiaRandomTest
{
    [Test]
    public void TestUsesManiaSeededColumnPermutationAndKeepsScratch()
    {
        const int seed = 93751;
        var beatmap = new BmsBeatmap
        {
            LayoutVariant = BmsLayoutVariant.Bme7K,
            TotalColumns = 8,
        };

        for (var column = 0; column < 8; column++)
        {
            beatmap.HitObjects.Add(new BmsHitObject
            {
                StartTime = 1000 + column * 125,
                Column = column,
            });
        }

        var rng = new Random(seed);
        var expectedPermutation = Enumerable.Range(1, 7)
                                            .OrderBy(_ => rng.Next())
                                            .ToArray();

        new BmsModManiaRandom { Seed = { Value = seed } }.ApplyToBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.Select(hitObject => hitObject.Column),
            Is.EqualTo(new[] { 0 }.Concat(expectedPermutation)));
    }
}
