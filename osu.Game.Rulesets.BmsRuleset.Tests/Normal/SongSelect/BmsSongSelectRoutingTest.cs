using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.SongSelect;

[TestFixture]
public class BmsSongSelectRoutingTest
{
    private readonly RulesetInfo bmsRuleset = new() { ShortName = Constant.SHORT_NAME, OnlineID = -1 };

    [Test]
    public void TestKeepsBmsSelectedForConvertibleManiaBeatmap()
    {
        _ = new BmsRuleset();
        var maniaBeatmap = createManiaBeatmapInfo(7);

        Assert.That(BmsSongSelect.ShouldSwitchRulesetForBeatmap(maniaBeatmap, bmsRuleset, true), Is.False);
    }

    [TestCase(4)]
    [TestCase(8)]
    public void TestSwitchesRulesetForUnconvertibleManiaBeatmap(int keyCount)
    {
        var maniaBeatmap = createManiaBeatmapInfo(keyCount);

        Assert.That(BmsSongSelect.ShouldSwitchRulesetForBeatmap(maniaBeatmap, bmsRuleset, true), Is.True);
    }

    [Test]
    public void TestSwitchesRulesetWhenConvertedBeatmapsAreDisabled()
    {
        var maniaBeatmap = createManiaBeatmapInfo(7);

        Assert.That(BmsSongSelect.ShouldSwitchRulesetForBeatmap(maniaBeatmap, bmsRuleset, false), Is.True);
    }

    private static BeatmapInfo createManiaBeatmapInfo(int keyCount) => new(
        new RulesetInfo { ShortName = "mania", OnlineID = 3 },
        new BeatmapDifficulty { CircleSize = keyCount });
}
