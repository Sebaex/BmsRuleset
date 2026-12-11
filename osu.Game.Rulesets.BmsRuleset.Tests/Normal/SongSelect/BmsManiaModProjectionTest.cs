using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets;
using osu.Game.Rulesets.BmsRuleset;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.SongSelect;

[TestFixture]
public class BmsManiaModProjectionTest
{
    [Test]
    public void TestConvertsSupportedModsAndSettings()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var sourceRate = new TestDoubleTime { SpeedChange = { Value = 1.25 }, AdjustPitch = { Value = true } };
        var sourceMods = new Mod[]
        {
            sourceRate,
            new BmsModMirror(),
            new BmsModInvert(),
            new BmsModManiaRandom { Seed = { Value = 345 } },
            new TestClassic(),
            new ModScoreV2(),
            new BmsModManiaDifficultyAdjust(),
        };
        var score = new ScoreInfo(new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 }), mania)
        {
            Mods = sourceMods,
        };

        var playback = BmsLocalScores.ForPlayback(score, new BmsRuleset().RulesetInfo);

        Assert.That(playback, Is.Not.SameAs(score));
        Assert.That(playback.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[]
        {
            typeof(BmsModGaugeAutoShift),
            typeof(BmsModHideScratch),
            typeof(BmsModDoubleTime),
            typeof(BmsModMirror),
            typeof(BmsModInvert),
            typeof(BmsModManiaRandom),
            typeof(BmsModManiaClassic),
            typeof(BmsModManiaScoreV2),
            typeof(BmsModManiaDifficultyAdjust),
        }));
        Assert.That(((BmsModDoubleTime)playback.Mods[2]).SpeedChange.Value, Is.EqualTo(1.25));
        Assert.That(((BmsModDoubleTime)playback.Mods[2]).AdjustPitch.Value, Is.True);
        Assert.That(((BmsModManiaRandom)playback.Mods[5]).Seed.Value, Is.EqualTo(345));
        Assert.That(BmsLocalScores.HasCompatibleManiaMods(score.Mods, playback.Mods), Is.True);
        Assert.That(score.Mods, Is.EqualTo(sourceMods));
    }

    [Test]
    public void TestUnsupportedModsAndRandomWithoutSeedAreNotProjected()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var bmsRuleset = new BmsRuleset().RulesetInfo;
        var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var unsupportedScore = new ScoreInfo(beatmap, mania) { Mods = [new TestUnsupportedMod()] };
        var unseededRandomScore = new ScoreInfo(beatmap, mania) { Mods = [new BmsModManiaRandom()] };

        Assert.That(BmsLocalScores.ForPlayback(unsupportedScore, bmsRuleset), Is.SameAs(unsupportedScore));
        Assert.That(BmsLocalScores.ForPlayback(unseededRandomScore, bmsRuleset), Is.SameAs(unseededRandomScore));
        Assert.That(new[] { unsupportedScore, unseededRandomScore }.ForRuleset(new BmsRuleset().RulesetInfo.ShortName, beatmap), Is.Empty);
    }

    [Test]
    public void TestCopiesHalfTimeRateSettings()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var sourceHalfTime = new TestHalfTime { SpeedChange = { Value = 0.8 }, AdjustPitch = { Value = true } };
        var score = new ScoreInfo(new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 }), mania)
        {
            Mods = [sourceHalfTime],
        };

        var playback = BmsLocalScores.ForPlayback(score, new BmsRuleset().RulesetInfo);
        var halfTime = playback.Mods.OfType<BmsModHalfTime>().Single();

        Assert.That(halfTime.SpeedChange.Value, Is.EqualTo(0.8));
        Assert.That(halfTime.AdjustPitch.Value, Is.True);
    }

    [Test]
    public void TestDifficultyAdjustMarkerDoesNotChangeBmsDifficulty()
    {
        var difficulty = new BeatmapDifficulty { DrainRate = 3, OverallDifficulty = 8 };
        var mod = new BmsModManiaDifficultyAdjust
        {
            DrainRate = { Value = 1 },
            OverallDifficulty = { Value = 2 },
        };

        ((IApplicableToDifficulty)mod).ApplyToDifficulty(difficulty);

        Assert.That(difficulty.DrainRate, Is.EqualTo(3));
        Assert.That(difficulty.OverallDifficulty, Is.EqualTo(8));
    }

    private sealed class TestDoubleTime : ModDoubleTime;

    private sealed class TestHalfTime : ModHalfTime;

    private sealed class TestClassic : ModClassic;

    private sealed class TestUnsupportedMod : Mod
    {
        public override string Name => "Unsupported";

        public override string Acronym => "UN";

        public override osu.Framework.Localisation.LocalisableString Description => string.Empty;

        public override ModType Type => ModType.Fun;
    }
}
