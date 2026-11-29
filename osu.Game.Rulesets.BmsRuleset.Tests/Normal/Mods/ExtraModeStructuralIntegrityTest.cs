using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Tests.Beatmaps;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Mods;

[TestFixture]
public class ExtraModeStructuralIntegrityTest
{
    [Test]
    public void TestMineSurvivesAndBlocksItsLaneWithoutSeedingSamplePreferences()
    {
        var anchor = note(2000, 1);
        var mine = new BmsLandmine { Column = 1, StartTime = 500, Tick = 500, SampleKey = 3, SampleVolume = 42, LandmineDamagePercent = 30 };
        var beatmap = chart(BmsLayoutVariant.Bms5K, anchor, mine);
        var promoted = new BmsSampleEvent(500, 500, 1, 73);
        var retained = new BmsSampleEvent(1000, 1000, 3, 64);
        beatmap.BackgroundSampleEvents = [promoted, retained];

        new BmsModExtraMode().ApplyToBeatmap(beatmap);

        Assert.Multiple(() =>
        {
            Assert.That(beatmap.HitObjects, Does.Contain(anchor).And.Contain(mine));
            Assert.That((mine.Column, mine.SampleKey, mine.SampleVolume, mine.LandmineDamagePercent), Is.EqualTo((1, (ushort?)3, 42, 30d)));
            var added = beatmap.HitObjects.OfType<BmsNote>().Single(n => n != anchor);
            Assert.That(added.Column, Is.EqualTo(2));
            Assert.That((added.StartTime, added.Tick, added.SampleKey, added.SampleVolume),
                Is.EqualTo((promoted.Time, promoted.Tick, (ushort?)promoted.SampleKey, promoted.Volume)));
            Assert.That(beatmap.BackgroundSampleEvents, Is.EqualTo(new[] { retained }));
        });
    }

    [TestCase(500, 2)]
    [TestCase(1000, 2)]
    [TestCase(1500, 2)]
    [TestCase(1501, 1)]
    public void TestLongNoteBlocksItsClosedInterval(int time, int expectedColumn)
    {
        var hold = new BmsLongNote { Column = 1, StartTime = 500, Tick = 500, Duration = 1000, SampleKey = 1, TailSampleKey = 3, TailSampleVolume = 61 };
        var beatmap = chart(BmsLayoutVariant.Bms5K, hold, note(2000, 1));
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(time, time, 1, 100)];

        new BmsModExtraMode().ApplyToBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.OfType<BmsNote>().Single(n => n.StartTime == time).Column, Is.EqualTo(expectedColumn));
        Assert.That(beatmap.HitObjects.OfType<BmsLongNote>().Single(), Is.SameAs(hold));
        Assert.That((hold.EndTime, hold.TailSampleKey, hold.TailSampleVolume), Is.EqualTo((1500d, (ushort?)3, 61)));
    }

    [Test]
    public void TestEarlierLongNoteStillBlocksAfterAnInterveningStart()
    {
        var beatmap = chart(BmsLayoutVariant.Bms5K,
            new BmsLongNote { Column = 1, StartTime = 100, Tick = 100, Duration = 1400, SampleKey = 1 },
            new BmsLongNote { Column = 1, StartTime = 300, Tick = 300, Duration = 200, SampleKey = 1 },
            note(2000, 1));
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(1000, 1000, 1, 100)];

        new BmsModExtraMode().ApplyToBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.OfType<BmsNote>().Single(n => n.StartTime == 1000).Column, Is.EqualTo(2));
    }

    [TestCase(BmsLayoutVariant.Bms5KDouble, 5, 10, 5)]
    [TestCase(BmsLayoutVariant.Bme7KDouble, 7, 14, 7)]
    [TestCase(BmsLayoutVariant.Pms9KDouble, 8, 8, 8)]
    [TestCase(BmsLayoutVariant.Pms9KDouble, 17, 17, 17)]
    public void TestAvailablePreferredDoubleLaneAndAlternation(BmsLayoutVariant layout, int source, int first, int second)
    {
        var beatmap = chart(layout, note(2000, source));
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(500, 500, 1, 100), new BmsSampleEvent(1000, 1000, 1, 100)];

        new BmsModExtraMode().ApplyToBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.Where(n => n.StartTime < 2000).Select(n => n.Column), Is.EqualTo(new[] { first, second }));
    }

    [TestCase(2, false)]
    [TestCase(0, true)]
    public void TestDoubleFallbackReachesSameKeyOnOtherSide(int openColumn, bool scratch)
    {
        var beatmap = chart(BmsLayoutVariant.Bms5KDouble, note(2000, openColumn));
        for (var column = 0; column < beatmap.TotalColumns; column++)
        {
            if (column != openColumn)
                beatmap.HitObjects.Add(note(1000, column, 2));
        }

        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(1000, 1000, 1, 100)];
        apply(beatmap, scratch);

        Assert.That(beatmap.BackgroundSampleEvents, Is.Empty);
        Assert.That(beatmap.HitObjects.Single(n => n.SampleKey == 1 && n.StartTime == 1000).Column, Is.EqualTo(openColumn));
    }

    [Test]
    public void TestDoubleFallbackDoesNotWrapAcrossTheSideBoundary()
    {
        var beatmap = chart(BmsLayoutVariant.Pms9KDouble, note(2000, 17), note(1000, 17, 2), note(1000, 16, 2), note(1000, 7, 2));
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(1000, 1000, 1, 100)];

        new BmsModExtraMode().ApplyToBeatmap(beatmap);

        Assert.That(beatmap.HitObjects.Single(n => n.SampleKey == 1 && n.StartTime == 1000).Column, Is.EqualTo(6));
    }

    [TestCase(false, 1)]
    [TestCase(true, 0)]
    public void TestScratchEligibilityInSinglePlay(bool scratch, int expectedColumn)
    {
        var beatmap = chart(BmsLayoutVariant.Bme7K2P, note(2000, 0));
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(500, 500, 1, 100)];

        apply(beatmap, scratch);

        Assert.That(beatmap.HitObjects.Single(n => n.StartTime == 500).Column, Is.EqualTo(expectedColumn));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TestDisabledAndRepeatedConversions(bool removeMines)
    {
        var beatmap = chart(BmsLayoutVariant.Bms5K, note(2000, 1), new BmsLandmine { Column = 1, StartTime = 500, Tick = 500 });
        beatmap.BackgroundSampleEvents = [new BmsSampleEvent(500, 500, 1, 81), new BmsSampleEvent(500, 500, 1, 81)];
        var working = new TestWorkingBeatmap(beatmap);
        var ruleset = new BmsRuleset().RulesetInfo;

        BmsBeatmap convert(bool enabled) => (BmsBeatmap)working.GetPlayableBeatmap(ruleset,
            !enabled ? [] : removeMines ? [new BmsModExtraMode(), new BmsModNoMine()] : [new BmsModExtraMode()]);

        var first = convert(true);
        var disabled = convert(false);
        var repeated = convert(true);

        Assert.Multiple(() =>
        {
            Assert.That(first.HitObjects.OfType<BmsLandmine>().Count(), Is.EqualTo(removeMines ? 0 : 1));
            Assert.That(first.HitObjects.OfType<BmsNote>().Where(n => n.StartTime == 500).Select(n => n.Column), Is.EqualTo(new[] { 2, 3 }));
            Assert.That(first.BackgroundSampleEvents, Is.Empty);
            Assert.That(repeated.HitObjects.Select(n => (n.StartTime, n.Column, n.SampleKey)),
                Is.EqualTo(first.HitObjects.Select(n => (n.StartTime, n.Column, n.SampleKey))));
            Assert.That(disabled.HitObjects.Count, Is.EqualTo(2));
            Assert.That(disabled.BackgroundSampleEvents.Count, Is.EqualTo(2));
            Assert.That(beatmap.HitObjects.Count, Is.EqualTo(2));
            Assert.That(beatmap.BackgroundSampleEvents.Count, Is.EqualTo(2));
        });
    }

    [TestCase("03_outlaw_spa.bms")]
    [TestCase("_14ANOTHER.bms")]
    [TestCase("7HYPER.bml")]
    public void TestRealChartIntegrityAndDeterminism(string file)
    {
        var assembly = typeof(ExtraModeStructuralIntegrityTest).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith("." + file, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var data = new MemoryStream();
        stream.CopyTo(data);
        var source = BmsBeatmapDecoder.DecodeBytes(data.ToArray(), randomValueSelector: _ => 1);
        var ruleset = new BmsRuleset();
        BmsBeatmap convert() => (BmsBeatmap)new BmsBeatmapConverter(source, ruleset) { BranchRandomValueSelector = _ => 1 }.Convert();

        var unmodified = ExtraModeDifferentialParityTest.rows(convert()).ToArray();
        var beatmap = convert();
        var originals = beatmap.HitObjects.ToArray();
        var originalBgm = beatmap.BackgroundSampleEvents;
        var originalTails = beatmap.LongNoteTailSampleEvents;
        var mod = new BmsModExtraMode { IncludeScratch = { Value = true } };
        mod.ApplyToBeatmap(convert());
        var times = new double[7];
        for (var i = 0; i < times.Length; i++)
        {
            var converted = i == 0 ? beatmap : convert();
            var start = Stopwatch.GetTimestamp();
            mod.ApplyToBeatmap(converted);
            times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        var added = beatmap.HitObjects.Except(originals).ToArray();
        var promoted = added.Select(n => new BmsSampleEvent(n.StartTime, n.Tick, n.SampleKey!.Value, n.SampleVolume));
        var chartObjectsByLane = originals.ToLookup(n => n.Column);
        TestContext.Out.WriteLine($"{file}: {originals.Length} originals, {originalBgm.Count} BGM, {added.Length} promotions, median {times.Order().ElementAt(3):F3} ms");

        var repeated = convert();
        mod.ApplyToBeatmap(repeated);
        Assert.Multiple(() =>
        {
            Assert.That(beatmap.HitObjects.Intersect(originals).Count(), Is.EqualTo(originals.Length));
            Assert.That(beatmap.LongNoteTailSampleEvents, Is.SameAs(originalTails));
            Assert.That(beatmap.BackgroundSampleEvents.Concat(promoted), Is.EquivalentTo(originalBgm));
            Assert.That(added, Is.Not.Empty);
            Assert.That(added.All(n => n.Column >= 0 && n.Column < beatmap.TotalColumns), Is.True);
            Assert.That(added.Select(n => (n.Column, n.StartTime)).Distinct().Count(), Is.EqualTo(added.Length));
            Assert.That(added.Any(n => chartObjectsByLane[n.Column].Any(original =>
                original.StartTime == n.StartTime || original is BmsLongNote hold && hold.StartTime <= n.StartTime && n.StartTime <= hold.EndTime)), Is.False);
            Assert.That(ExtraModeDifferentialParityTest.rows(repeated), Is.EqualTo(ExtraModeDifferentialParityTest.rows(beatmap)));
            Assert.That(ExtraModeDifferentialParityTest.rows(convert()), Is.EqualTo(unmodified));
        });
    }

    private static BmsNote note(int time, int column, ushort sample = 1) => new() { StartTime = time, Tick = time, Column = column, SampleKey = sample };

    private static BmsBeatmap chart(BmsLayoutVariant layout, params BmsHitObject[] originals) => new()
    {
        LayoutVariant = layout,
        TotalColumns = BmsLayout.GetTotalColumns(layout),
        HitObjects = [.. originals],
        SampleDefinitions = new Dictionary<ushort, string> { [1] = "key.wav", [2] = "block.wav", [3] = "other.wav" },
    };

    private static void apply(BmsBeatmap beatmap, bool scratch)
    {
        var mod = new BmsModExtraMode { IncludeScratch = { Value = scratch } };
        mod.ApplyToBeatmap(beatmap);
    }
}
