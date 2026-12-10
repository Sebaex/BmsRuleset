using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Rulesets.Mods;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.SongSelect;

[TestFixture]
public class BmsLocalLeaderboardServiceTest
{

    private static ScoreInfo score(string beatmapHash, string rulesetShortName, long totalScore, BeatmapInfo beatmapInfo = null, params Mod[] mods) => new()
    {
        BeatmapInfo = beatmapInfo ?? new BeatmapInfo { Hash = beatmapHash },
        BeatmapHash = beatmapHash,
        Ruleset = new RulesetInfo { ShortName = rulesetShortName },
        TotalScore = totalScore,
        Date = DateTimeOffset.UtcNow,
        Mods = mods,
    };

    [Test]
    public void TestAttachesFallbackBeatmapForScoresWithoutBeatmapInfo()
    {
        var currentBeatmap = new BeatmapInfo { Hash = "target-hash" };
        var scoreWithoutBeatmapInfo = score("target-hash", Constant.SHORT_NAME, 900_000);
        scoreWithoutBeatmapInfo.BeatmapInfo = null;

        var selected = BmsLocalLeaderboardService.SelectScores(
            [scoreWithoutBeatmapInfo],
            "target-hash",
            Constant.SHORT_NAME,
            null,
            LeaderboardSortMode.Score,
            currentBeatmap);

        Assert.That(selected.Single().BeatmapInfo, Is.SameAs(currentBeatmap));
    }

    [Test]
    public void TestExactModsFilterUsesNativeLocalLeaderboardSemantics()
    {
        var noModScore = score("target-hash", Constant.SHORT_NAME, 900_000);
        var noMineScore = score("target-hash", Constant.SHORT_NAME, 800_000, mods: new BmsModNoMine());
        var noMineMirrorScore = score("target-hash", Constant.SHORT_NAME, 1_000_000, mods: [new BmsModNoMine(), new BmsModMirror()]);

        var noModSelected = BmsLocalLeaderboardService.SelectScores(
            [noMineScore, noModScore],
            "target-hash",
            Constant.SHORT_NAME,
            [],
            LeaderboardSortMode.Score);

        var noMineSelected = BmsLocalLeaderboardService.SelectScores(
            [noMineMirrorScore, noModScore, noMineScore],
            "target-hash",
            Constant.SHORT_NAME,
            [new BmsModNoMine()],
            LeaderboardSortMode.Score);

        Assert.That(noModSelected, Is.EqualTo([noModScore]));
        Assert.That(noMineSelected, Is.EqualTo([noMineScore]));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestExactModsFilterIgnoresScratchPositionAndPreservesGameplayMods(bool filterSecondPlayer)
    {
        var firstPlayerScore = score("target-hash", Constant.SHORT_NAME, 900_000);
        var secondPlayerScore = score("target-hash", Constant.SHORT_NAME, 800_000, mods: new BmsModSecondPlayer());
        var firstPlayerMirrorScore = score("target-hash", Constant.SHORT_NAME, 950_000, mods: new BmsModMirror());
        var secondPlayerMirrorScore = score("target-hash", Constant.SHORT_NAME, 850_000, mods: [new BmsModSecondPlayer(), new BmsModMirror()]);
        var hideScratchScore = score("target-hash", Constant.SHORT_NAME, 750_000, mods: new BmsModHideScratch());
        ScoreInfo[] scores = [secondPlayerMirrorScore, hideScratchScore, firstPlayerScore, firstPlayerMirrorScore, secondPlayerScore];
        Mod[] scratchPosition = filterSecondPlayer ? [new BmsModSecondPlayer()] : [];

        var noGameplayMods = BmsLocalLeaderboardService.SelectScores(
            scores,
            "target-hash",
            Constant.SHORT_NAME,
            scratchPosition,
            LeaderboardSortMode.Score);

        var mirror = BmsLocalLeaderboardService.SelectScores(
            scores,
            "target-hash",
            Constant.SHORT_NAME,
            [.. scratchPosition, new BmsModMirror()],
            LeaderboardSortMode.Score);

        var hideScratch = BmsLocalLeaderboardService.SelectScores(
            scores,
            "target-hash",
            Constant.SHORT_NAME,
            [new BmsModHideScratch()],
            LeaderboardSortMode.Score);

        Assert.That(noGameplayMods, Is.EqualTo([firstPlayerScore, secondPlayerScore]));
        Assert.That(mirror, Is.EqualTo([firstPlayerMirrorScore, secondPlayerMirrorScore]));
        Assert.That(hideScratch, Is.EqualTo([hideScratchScore]));
    }

    [Test]
    public void TestExcludesOtherHashesRulesetsAndDeletedScores()
    {
        var matching = score("target-hash", Constant.SHORT_NAME, 900_000);
        var otherHash = score("other-hash", Constant.SHORT_NAME, 1_000_000);
        var otherRuleset = score("target-hash", "mania", 1_000_000);
        var deleted = score("target-hash", Constant.SHORT_NAME, 1_000_000);
        deleted.DeletePending = true;

        var selected = BmsLocalLeaderboardService.SelectScores(
            [otherHash, otherRuleset, deleted, matching],
            "target-hash",
            Constant.SHORT_NAME,
            null,
            LeaderboardSortMode.Score);

        Assert.That(selected, Is.EqualTo([matching]));
    }

    [TestCase(7, true)]
    [TestCase(8, false)]
    [TestCase(4, false)]
    public void TestIncludesOnlyConvertibleMania7KScoresWithDefaultMods(int keys, bool included)
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = keys }) { Hash = "target-hash" };
        var native = new ScoreInfo(beatmap, mania) { TotalScore = 900_000 };

        var selected = BmsLocalLeaderboardService.SelectScores(
            [native],
            beatmap.Hash,
            Constant.SHORT_NAME,
            null,
            LeaderboardSortMode.Score,
            beatmap);

        Assert.That(selected.Length, Is.EqualTo(included ? 1 : 0));
        Assert.That(native.Mods, Is.Empty);

        if (!included)
            return;

        var projected = selected.Single();
        Assert.That(projected, Is.Not.SameAs(native));
        Assert.That(projected.ID, Is.EqualTo(native.ID));
        Assert.That(projected.Ruleset, Is.EqualTo(mania));
        Assert.That(projected.Mods.Count(mod => mod is BmsModGaugeAutoShift), Is.EqualTo(1));
        Assert.That(projected.Mods.Count(mod => mod is BmsModHideScratch), Is.EqualTo(1));

        var playback = BmsLocalScores.ForPlayback(projected, new BmsRuleset().RulesetInfo);
        Assert.That(playback, Is.Not.SameAs(projected));
        Assert.That(playback.Ruleset.ShortName, Is.EqualTo(Constant.SHORT_NAME));
        Assert.That(playback.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[] { typeof(BmsModGaugeAutoShift), typeof(BmsModHideScratch) }));
        Assert.That(BmsLocalScores.IsManiaPlaybackRequest(playback), Is.True);

        var nativeBmsScore = score("target-hash", Constant.SHORT_NAME, 900_000, beatmap, new BmsModGaugeAutoShift(), new BmsModHideScratch());
        Assert.That(BmsLocalScores.IsManiaPlaybackRequest(nativeBmsScore), Is.False);
        Assert.That(projected.Ruleset, Is.EqualTo(mania));
        Assert.That(native.Mods, Is.Empty);
    }

    [Test]
    public void TestProjectedManiaScoresMatchTheirDefaultModsFilter()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 }) { Hash = "target-hash" };
        var native = new ScoreInfo(beatmap, mania);

        var selected = BmsLocalLeaderboardService.SelectScores(
            [native],
            beatmap.Hash,
            Constant.SHORT_NAME,
            [new BmsModGaugeAutoShift(), new BmsModHideScratch()],
            LeaderboardSortMode.Score,
            beatmap);

        Assert.That(selected, Has.Length.EqualTo(1));
        Assert.That(native.Mods, Is.Empty);
    }

    [Test]
    public void TestPlaybackWrapsConvertibleManiaScoreWithoutPresentationMods()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var native = new ScoreInfo(beatmap, mania);

        var playback = BmsLocalScores.ForPlayback(native, new BmsRuleset().RulesetInfo);

        Assert.That(playback, Is.Not.SameAs(native));
        Assert.That(playback.Ruleset.ShortName, Is.EqualTo(Constant.SHORT_NAME));
        Assert.That(playback.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[] { typeof(BmsModGaugeAutoShift), typeof(BmsModHideScratch) }));
        Assert.That(BmsLocalScores.IsManiaPlaybackRequest(playback), Is.True);
        Assert.That(native.Ruleset, Is.EqualTo(mania));
        Assert.That(native.Mods, Is.Empty);
    }

    [Test]
    public void TestProjectedScoreKeepsBmsDisplayRulesetAndManiaReplayIdentity()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var bmsRuleset = new BmsRuleset().RulesetInfo;
        var beatmap = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var native = new ScoreInfo(beatmap, mania);
        var playback = BmsLocalScores.ForPlayback(native, bmsRuleset);
        var simulated = new ScoreInfo(beatmap, bmsRuleset)
        {
            Rank = ScoreRank.B,
            Mods = [new BmsModGaugeAutoShift(), new BmsModHideScratch(), new BmsModEasyGauge()],
        };

        var projected = BmsLocalScores.ForProjection(simulated, playback);

        Assert.That(projected.Ruleset, Is.EqualTo(bmsRuleset));
        Assert.That(projected.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[] { typeof(BmsModGaugeAutoShift), typeof(BmsModHideScratch), typeof(BmsModEasyGauge) }));
        Assert.That(BmsLampCalculator.Calculate(projected), Is.EqualTo(BmsLamp.EasyClear));
        Assert.That(BmsLocalScores.GetManiaRuleset(projected), Is.EqualTo(mania));
        Assert.That(BmsLocalScores.ForPlayback(projected, bmsRuleset), Is.SameAs(projected));
        Assert.That(native.Ruleset, Is.EqualTo(mania));
        Assert.That(native.Mods, Is.Empty);

        var reprojected = BmsLocalScores.ForProjection(simulated, projected);
        Assert.That(reprojected.Mods.OfType<BmsModGauge>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void TestSelectsScoreByBeatmapHashWhenBeatmapInfoPointsToOldBeatmap()
    {
        var oldBeatmap = new BeatmapInfo { Hash = "target-hash" };
        var scoreWithOldBeatmapLink = score("target-hash", Constant.SHORT_NAME, 900_000, oldBeatmap);

        var selected = BmsLocalLeaderboardService.SelectScores(
            [scoreWithOldBeatmapLink],
            "target-hash",
            Constant.SHORT_NAME,
            null,
            LeaderboardSortMode.Score);

        Assert.That(selected.Single(), Is.SameAs(scoreWithOldBeatmapLink));
    }

    [Test]
    public void TestSortsByRequestedLeaderboardMode()
    {
        var lowerAccuracy = score("target-hash", Constant.SHORT_NAME, 1_000_000);
        lowerAccuracy.Accuracy = 0.95;

        var higherAccuracy = score("target-hash", Constant.SHORT_NAME, 900_000);
        higherAccuracy.Accuracy = 0.99;

        var selected = BmsLocalLeaderboardService.SelectScores(
            [lowerAccuracy, higherAccuracy],
            "target-hash",
            Constant.SHORT_NAME,
            null,
            LeaderboardSortMode.Accuracy);

        Assert.That(selected, Is.EqualTo([higherAccuracy, lowerAccuracy]));
    }
}
