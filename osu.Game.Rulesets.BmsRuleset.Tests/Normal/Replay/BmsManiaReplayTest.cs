#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Replays.Legacy;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Replays;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Replay;

[TestFixture]
public class BmsManiaReplayTest
{
    [Test]
    public void TestConvertsManiaLaneMaskToBmsActionsAndUsesRequestedScoreCopy()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmapInfo = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var beatmap = new Beatmap { BeatmapInfo = beatmapInfo };
        var native = new Score
        {
            ScoreInfo = new ScoreInfo(beatmapInfo, mania),
            Replay =
            {
                HasReceivedAllFrames = false,
                Frames = [new LaneMaskFrame(1234.5, 0b0100101)],
            },
        };
        var displayed = native.ScoreInfo.DeepClone();
        displayed.Mods = [new BmsModGaugeAutoShift(), new BmsModHideScratch()];
        var requested = BmsLocalScores.ForPlayback(displayed, new BmsRuleset().RulesetInfo);

        var converted = BmsManiaReplay.Convert(native, requested, beatmap);

        Assert.That(converted, Is.Not.Null);
        Assert.That(converted!.ScoreInfo.Ruleset.ShortName, Is.EqualTo(Constant.SHORT_NAME));
        Assert.That(converted.ScoreInfo.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[] { typeof(BmsModGaugeAutoShift), typeof(BmsModHideScratch) }));
        Assert.That(converted.Replay.HasReceivedAllFrames, Is.False);
        Assert.That(converted.Replay.Frames, Has.Count.EqualTo(1));
        Assert.That(converted.Replay.Frames[0].Time, Is.EqualTo(1234.5));
        Assert.That(((BmsReplayFrame)converted.Replay.Frames[0]).Actions,
            Is.EqualTo(new[] { BmsAction.Key1, BmsAction.Key3, BmsAction.Key6 }));
        Assert.That(native.ScoreInfo.Ruleset.ShortName, Is.EqualTo("mania"));
        Assert.That(native.Replay.Frames.Single(), Is.TypeOf<LaneMaskFrame>());
    }

    [Test]
    public void TestDoesNotConvertModdedOrInvalidManiaReplay()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmapInfo = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var beatmap = new Beatmap { BeatmapInfo = beatmapInfo };
        var native = new Score
        {
            ScoreInfo = new ScoreInfo(beatmapInfo, mania) { Mods = [new TestUnsupportedMod()] },
            Replay = { Frames = [new LaneMaskFrame(1, 1)] },
        };
        var displayed = native.ScoreInfo.DeepClone();
        displayed.Mods = [new BmsModGaugeAutoShift(), new BmsModHideScratch()];
        var requested = BmsLocalScores.ForPlayback(displayed, new BmsRuleset().RulesetInfo);

        Assert.That(BmsManiaReplay.Convert(native, requested, beatmap), Is.Null);

        native.ScoreInfo.Mods = [];
        native.Replay.Frames = [new LaneMaskFrame(1, 128)];
        Assert.That(BmsManiaReplay.Convert(native, requested, beatmap), Is.Null);
    }

    [Test]
    public void TestConvertsReplayWithSupportedMods()
    {
        var mania = new RulesetInfo { ShortName = "mania", OnlineID = 3 };
        var beatmapInfo = new BeatmapInfo(mania, new BeatmapDifficulty { CircleSize = 7 });
        var beatmap = new Beatmap { BeatmapInfo = beatmapInfo };
        var native = new Score
        {
            ScoreInfo = new ScoreInfo(beatmapInfo, mania)
            {
                Mods =
                [
                    new TestDoubleTime { SpeedChange = { Value = 1.25 } },
                    new BmsModMirror(),
                    new BmsModInvert(),
                    new BmsModManiaRandom { Seed = { Value = 345 } },
                    new TestClassic(),
                    new BmsModManiaDifficultyAdjust(),
                ],
            },
            Replay = { Frames = [new LaneMaskFrame(1, 1)] },
        };
        var requested = BmsLocalScores.ForPlayback(native.ScoreInfo, new BmsRuleset().RulesetInfo);

        var converted = BmsManiaReplay.Convert(native, requested, beatmap);

        Assert.That(converted, Is.Not.Null);
        Assert.That(converted!.ScoreInfo.Mods.Select(mod => mod.GetType()), Is.EqualTo(new[]
        {
            typeof(BmsModGaugeAutoShift),
            typeof(BmsModHideScratch),
            typeof(BmsModDoubleTime),
            typeof(BmsModMirror),
            typeof(BmsModInvert),
            typeof(BmsModManiaRandom),
            typeof(BmsModManiaClassic),
            typeof(BmsModManiaDifficultyAdjust),
        }));
        Assert.That(((BmsModDoubleTime)converted.ScoreInfo.Mods[2]).SpeedChange.Value, Is.EqualTo(1.25));
        Assert.That(((BmsModManiaRandom)converted.ScoreInfo.Mods[5]).Seed.Value, Is.EqualTo(345));
        Assert.That(BmsLocalScores.HasCompatibleManiaMods(native.ScoreInfo.Mods, converted.ScoreInfo.Mods), Is.True);
    }

    private sealed class LaneMaskFrame(double time, int mask) : ReplayFrame(time), IConvertibleReplayFrame
    {
        public LegacyReplayFrame ToLegacy(IBeatmap beatmap) => new(Time, mask, null, ReplayButtonState.None);

        public void FromLegacy(LegacyReplayFrame currentFrame, IBeatmap beatmap, ReplayFrame? lastFrame = null)
            => throw new NotSupportedException();
    }

    private sealed class TestDoubleTime : ModDoubleTime;

    private sealed class TestClassic : ModClassic;

    private sealed class TestUnsupportedMod : Mod
    {
        public override string Name => "Unsupported";

        public override string Acronym => "UN";

        public override osu.Framework.Localisation.LocalisableString Description => string.Empty;

        public override ModType Type => ModType.Fun;
    }
}
