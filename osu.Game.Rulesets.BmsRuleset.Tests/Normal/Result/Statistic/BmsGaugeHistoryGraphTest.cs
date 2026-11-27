using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Objects;
using osu.Game.Rulesets.BmsRuleset.BmsParser;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods.Gauge;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Gauge;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Normal.Result.Statistic;

[TestFixture]
public class BmsGaugeHistoryGraphTest
{

    private static BmsBeatmap createBeatmap(double duration = 2000) => new()
    {
        LayoutVariant = BmsLayoutVariant.Bme7K,
        TotalColumns = 8,
        Total = 200,
        HitObjects =
        {
            new BmsNote { StartTime = duration / 2 },
            new BmsNote { StartTime = duration },
        },
    };

    [Test]
    public void TestAutoGaugeCreatesParallelGaugeSeries([Values] BmsGasLowerLimit limit)
    {
        var gas = new BmsModGaugeAutoShift { GasMode = { Value = limit } };
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                Mods = [gas, new BmsModHardGauge()],
                HitEvents = [new HitEvent(0, 1, HitResult.Ok, new BmsNote { StartTime = 1000 }, null, null)],
            },
            createBeatmap());

        string[] expected = limit switch
        {
            BmsGasLowerLimit.Normal => ["Hazard", "ExHard", "Hard", "Normal"],
            BmsGasLowerLimit.Easy => ["Hazard", "ExHard", "Hard", "Normal", "Easy"],
            _ => ["Hazard", "ExHard", "Hard", "Normal", "Easy", "Assist Easy"],
        };
        Assert.That(series.Select(s => s.Name), Is.EqualTo(expected));
        using var processor = new BmsHealthProcessor();
        processor.ApplyBeatmap(createBeatmap());
        gas.ApplyToHealthProcessor(processor);
        Assert.That(processor.CurrentGaugeStates.Select(s => s.GaugeType == BmsGaugeType.AssistEasy ? "Assist Easy" : s.GaugeType.ToString()), Is.EqualTo(expected));

        Assert.That(series.Single(s => s.Name == "Hazard").Points.Last().Health, Is.Zero);
        Assert.That(series.Single(s => s.Name == "ExHard").Points.Last().Health, Is.Zero);
        Assert.That(series.Single(s => s.Name == "Hard").Points.Last().Health, Is.EqualTo(1 - .06 * 10).Within(1e-7));

        var finalGauge = series.Single(s => s.Name == "Hard");

        Assert.That(finalGauge.IsFinalUsedGauge, Is.True);
        Assert.That(finalGauge.LineRadius, Is.GreaterThan(series.Where(s => !s.IsFinalUsedGauge).Max(s => s.LineRadius)));
    }

    [Test]
    public void TestAutoGaugeGraphCyclesFromFinalGaugeAndWrapsWithEachGaugeResult()
    {
        var beatmap = createBeatmap();
        var gas = new BmsModGaugeAutoShift { GasMode = { Value = BmsGasLowerLimit.Normal } };
        var score = new ScoreInfo { Mods = [gas, new BmsModHardGauge()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(0, BmsGaugeType.Hazard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hazard, 1, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 1, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 1, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.2, false),
            ]),
            new BmsGaugeHistoryEvent(2000, BmsGaugeType.Hard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hazard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.ExHard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.25, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.7, false),
            ]),
        ];
        var series = BmsGaugeHistoryGraph.CreateSeries(score, beatmap, [], history);
        var graph = new BmsGaugeHistoryGraph(series, []);
        graph.SetData(series, [], 0.25, score, BmsGaugeType.Hard);

        Assert.Multiple(() =>
        {
            Assert.That(graph.SelectedGaugeType, Is.EqualTo(BmsGaugeType.Hard));
            Assert.That(graph.SelectedGaugeFinalHealth, Is.EqualTo(0.25));
            Assert.That(graph.SelectedGaugePassed, Is.True);
        });

        graph.SelectNextGauge();
        Assert.Multiple(() =>
        {
            Assert.That(graph.SelectedGaugeType, Is.EqualTo(BmsGaugeType.Normal));
            Assert.That(graph.SelectedGaugeFinalHealth, Is.EqualTo(0.7));
            Assert.That(graph.SelectedGaugePassed, Is.False);
        });

        graph.SelectNextGauge();
        graph.SelectNextGauge();
        graph.SelectNextGauge();
        Assert.That(graph.SelectedGaugeType, Is.EqualTo(BmsGaugeType.Hazard));
        graph.SelectNextGauge();
        Assert.That(graph.SelectedGaugeType, Is.EqualTo(BmsGaugeType.ExHard));
        graph.SelectNextGauge();
        Assert.That(graph.SelectedGaugeType, Is.EqualTo(BmsGaugeType.Hard));
    }

    [Test]
    public void TestAutoGaugeUsesPersistedGaugeHistoryWhenHitEventsUnderReportDamage()
    {
        var score = new ScoreInfo
        {
            Mods = [new BmsModGaugeAutoShift()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 3000 }, null, null)],
        };

        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Hard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.2, false),
            ]),
            new BmsGaugeHistoryEvent(3000, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.82, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap(), score.HitEvents, history).ToArray();

        Assert.That(series.Single(s => s.Name == "Hard").FailurePoint, Is.Not.Null);
        Assert.That(series.Single(s => s.Name == "Hard").Points.Last().Health, Is.Zero);
        Assert.That(series.Single(s => s.Name == "Normal").IsFinalUsedGauge, Is.True);
    }

    [Test]
    public void TestCanonicalGaugeEventsAreNotReorderedByExpectedTime()
    {
        BmsJudgementEvent[] events =
        [
            new(
                BmsJudgementSource.From(new BmsNote { StartTime = 2000 }),
                HitResult.Perfect,
                [new BmsTimingObservation(BmsTimingObservationKind.Note, 2000, 2100, 1, HitResult.Perfect)]),
            new(
                BmsJudgementSource.From(new BmsNote { StartTime = 1000 }),
                HitResult.Meh,
                [new BmsTimingObservation(BmsTimingObservationKind.Note, 1000, 2200, 1, HitResult.Meh)]),
        ];
        var score = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()], HitEvents = BmsJudgementEventProjection.CreateTimingHitEvents(events)
        };
        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap(),
            BmsJudgementEventProjection.CreateScoringHitEvents(events), []).Single();

        Assert.That(series.Points[1].Health, Is.GreaterThan(series.Points[2].Health));
        Assert.That(series.Points.Select(p => p.Time), Is.Ordered.Ascending);
    }

    [Test]
    public void TestCourseAutoGaugeFallbackCreatesOnlyCourseGaugeSeries()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                Mods = [new BmsModGaugeAutoShift(), new BmsModExClassGauge()],
                HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
            },
            createBeatmap());

        Assert.That(series.Select(s => s.Name), Is.EqualTo(
        [
            "ExHard Class",
            "ExClass",
            "Class",
        ]));
        Assert.That(series.Single(s => s.Name == "ExClass").IsFinalUsedGauge, Is.True);
    }

    [Test]
    public void TestCourseGaugeDoesNotContinueAfterPreviousStageFailure()
    {
        var firstScore = new ScoreInfo { Mods = [new BmsModGaugeAutoShift()] };
        BmsGaugeHistoryEvent[] firstHistory =
        [
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.5, false),
            ]),
        ];
        var secondScore = new ScoreInfo { Mods = [new BmsModGaugeAutoShift()] };
        BmsGaugeHistoryEvent[] secondHistory =
        [
            new BmsGaugeHistoryEvent(0, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.5, false),
            ]),
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
            ]),
        ];

        var series = BmsResultStatisticsData.CreateCourse(
        [
            (createBeatmap(), BmsResultStatisticsData.Create(firstScore, createBeatmap(), gauges: firstHistory)),
            (createBeatmap(), BmsResultStatisticsData.Create(secondScore, createBeatmap(), gauges: secondHistory)),
        ]).Gauges;

        Assert.Multiple(() =>
        {
            Assert.That(series.Single(gauge => gauge.Name == "Hard").Segments, Has.Count.EqualTo(1));
            var normal = series.Single(gauge => gauge.Name == "Normal");
            Assert.That(normal.Segments[1][0].Health, Is.EqualTo(normal.Segments[0][^1].Health));
        });
    }

    [Test]
    public void TestCourseGaugeStartsEachStageAtPreviousEndingHealth()
    {
        var firstScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
        };
        var secondScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
        };

        var series = BmsGaugeHistoryGraph.CreateCourseSeries(
        [
            (firstScore, createBeatmap()),
            (secondScore, createBeatmap()),
        ]).Single();

        Assert.That(series.Segments, Has.Count.EqualTo(2));
        Assert.That(series.Segments[1][0].Health, Is.EqualTo(series.Segments[0][^1].Health));
    }

    [Test]
    public void TestCourseGaugeUsesStageDurationProportions()
    {
        var firstScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 1000 }, null, null)],
        };
        var secondScore = new ScoreInfo
        {
            Mods = [new BmsModHardGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 3000 }, null, null)],
        };
        (ScoreInfo Score, IBeatmap Beatmap)[] stages =
        [
            (firstScore, createBeatmap(1000)),
            (secondScore, createBeatmap(3000)),
        ];

        var series = BmsGaugeHistoryGraph.CreateCourseSeries(stages).Single();
        var boundaries = BmsGaugeHistoryGraph.CreateCourseStageBoundaries(stages);

        Assert.Multiple(() =>
        {
            Assert.That(series.Segments[0][^1].Time, Is.EqualTo(0.25f).Within(0.001));
            Assert.That(series.Segments[1][0].Time, Is.EqualTo(0.25f).Within(0.001));
            Assert.That(boundaries, Is.EqualTo([0.25f]).Within(0.001));
        });
    }

    [Test]
    public void TestEmptyPoorFailureLocksExHardSeriesAtZero()
    {
        var processor = new BmsScoreProcessor();

        for (var i = 0; i < 13; i++)
            processor.RegisterEmptyPoor(1000 + i * 100);

        var score = new ScoreInfo { Mods = [new BmsModExHardGauge()] };
        processor.PopulateScore(score);
        score.HitEvents.Add(new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 3000 }, null, null));

        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap()).Single();

        Assert.That(series.Name, Is.EqualTo("ExHard"));
        Assert.That(series.Points.Last().Health, Is.Zero);
    }

    [Test]
    public void TestEndFailureMarkerCentreStaysOnFailurePoint()
    {
        var graphSize = new Vector2(300, 180);
        var points = new[]
        {
            new BmsGaugeHistoryGraph.GaugePoint(0, 0.2f),
            new BmsGaugeHistoryGraph.GaugePoint(1, 0.4f),
        };

        var position = BmsGaugeHistoryGraph.CalculateFailureMarkerPosition(points, points[^1], 2, graphSize);

        Assert.That(position.X, Is.EqualTo(graphSize.X).Within(0.001));
        Assert.That(position.Y, Is.EqualTo(graphSize.Y * 0.6f).Within(0.001));
    }

    [Test]
    public void TestEndFailureMarkerStaysOnRightAxis()
    {
        var graphSize = new Vector2(300, 180);
        var points = new[]
        {
            new BmsGaugeHistoryGraph.GaugePoint(0, 0.2f),
            new BmsGaugeHistoryGraph.GaugePoint(1, 0.4f),
        };

        var position = BmsGaugeHistoryGraph.CalculateFailureMarkerPosition(points, points[^1], 2, graphSize);

        Assert.That(position.X, Is.LessThanOrEqualTo(graphSize.X));
    }

    [Test]
    public void TestFallbackGaugeFailureUsesPlayableBeatmapDuration()
    {
        var score = new ScoreInfo
        {
            Mods = [new BmsModInvert(), new BmsModHazardGauge()],
            HitEvents =
            [
                new HitEvent(0, 1, HitResult.Ok, new BmsLongNote { StartTime = 1000, Duration = 500 }, null, null),
            ],
        };
        var beatmap = new BmsBeatmap
        {
            HitObjects =
            {
                new BmsLongNote { StartTime = 1000, Duration = 500 },
                new BmsNote { StartTime = 3000 },
            },
        };

        var series = BmsGaugeHistoryGraph.CreateSeries(score, beatmap).Single();

        Assert.That(series.FailurePoint, Is.Not.Null);
        Assert.That(series.FailurePoint!.Value.Time, Is.EqualTo(0.5f));
        Assert.That(series.Points.Last().Time, Is.EqualTo(1));
    }

    [Test]
    public void TestGaugeFailedByEventAtStageStartIsDisplayed()
    {
        var score = new ScoreInfo { Mods = [new BmsModHardGauge()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(0, BmsGaugeType.Hard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap(), score.HitEvents, history);

        Assert.That(series.Select(gauge => gauge.Name), Is.EqualTo(["Hard"]));
    }

    [Test]
    public void TestGaugeModCreatesSingleGaugeSeries()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                Mods = [new BmsModHardGauge()],
                HitEvents = [new HitEvent(0, 1, HitResult.Great, new BmsNote { StartTime = 1000 }, null, null)],
            },
            createBeatmap());

        Assert.That(series, Has.Count.EqualTo(1));
        Assert.That(series.Single().Name, Is.EqualTo("Hard"));
        Assert.That(series.Single().IsFinalUsedGauge, Is.True);
        Assert.That(series.Single().Points.Last().Time, Is.EqualTo(1));
    }

    [Test]
    public void TestFinalHealthIsAvailableForSoloResultsButNotCourseAggregates()
    {
        var beatmap = createBeatmap();
        var score = new ScoreInfo { Mods = [new BmsModHardGauge()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(2000, BmsGaugeType.Hard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0.6579, false),
            ]),
        ];

        var data = BmsResultStatisticsData.Create(score, beatmap, history);
        var finalGauge = data.Gauges.Single(gauge => gauge.IsFinalUsedGauge);

        Assert.That(data.FinalHealth, Is.EqualTo(finalGauge.Points.Last().Health));

        var courseData = BmsResultStatisticsData.CreateCourse([(beatmap, data)]);
        Assert.That(courseData.FinalHealth, Is.Null);
        Assert.That(courseData.FinalGaugeType, Is.Null);

        var completedCourseData = BmsResultStatisticsData.CreateCourse([(beatmap, data)], 0.72, BmsGaugeType.ExClass);
        Assert.That(completedCourseData.FinalHealth, Is.EqualTo(0.72));
        Assert.That(completedCourseData.FinalGaugeType, Is.EqualTo(BmsGaugeType.ExClass));
    }

    [Test]
    public void TestAbortedStageTruncatesRemainingGaugeHistory()
    {
        var beatmap = createBeatmap();
        var score = new ScoreInfo { Mods = [new BmsModClassGauge()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Class,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Class, 0.72, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(score, beatmap, [], history, truncateAtEnd: true).Single();

        Assert.Multiple(() =>
        {
            Assert.That(series.Points[^1].Time, Is.EqualTo(0.5f));
            Assert.That(series.Points[^1].Health, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(series.Points.Any(point => point.Time == 1), Is.False);
        });
    }

    [Test]
    public void TestUnplayedCourseStagesUseZeroGaugeHistory()
    {
        var beatmap = createBeatmap();
        var score = new ScoreInfo
        {
            Mods = [new BmsModClassGauge()],
            HitEvents = [new HitEvent(0, 1, HitResult.Great, new BmsNote { StartTime = 500 }, null, null)],
        };
        var playedStage = BmsGaugeHistoryGraph.CreateSeries(score, beatmap);

        var courseSeries = BmsGaugeHistoryGraph.CreateCourseSeries([playedStage, []], [1000, 1000], [false, true]);
        var classGauge = courseSeries.Single();
        var unplayedSegment = classGauge.Segments[^1];

        Assert.That(unplayedSegment, Is.EqualTo(new[]
        {
            new BmsGaugeHistoryGraph.GaugePoint(0.5f, 0),
            new BmsGaugeHistoryGraph.GaugePoint(1, 0),
        }));
    }

    [Test]
    public void TestGrooveGaugeFailurePointIsRecordedAtEndWhenBelowClearThreshold()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                HitEvents = [new HitEvent(0, 1, HitResult.Good, new BmsNote { StartTime = 1000 }, null, null)],
            },
            createBeatmap()).Single();

        Assert.That(series.FailurePoint, Is.Not.Null);
        Assert.That(series.FailurePoint!.Value.Time, Is.EqualTo(1));
        Assert.That(series.FailurePoint.Value.Health, Is.LessThan(0.8f));
        Assert.That(series.FailurePoint.Value.Health, Is.GreaterThan(0));
    }

    [Test]
    public void TestGrooveGaugeCanRecoverFromMinimumHealth()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                HitEvents =
                [
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 1000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 2000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 3000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 4000 }, null, null),
                    new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 5000 }, null, null),
                ],
            },
            createBeatmap()).Single();

        Assert.That(series.FailurePoint, Is.Null);
        Assert.That(series.Points.Min(p => p.Health), Is.EqualTo(0.02f).Within(0.001));
        Assert.That(series.Points.Last().Health, Is.GreaterThanOrEqualTo(0.8f));
    }

    [Test]
    public void TestInvertGaugeFailureUsesPlayableBeatmapDuration()
    {
        var score = new ScoreInfo { Mods = [new BmsModInvert(), new BmsModHardGauge()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(1500, BmsGaugeType.Hard,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Hard, 0, true),
            ]),
        ];
        var beatmap = new BmsBeatmap
        {
            HitObjects =
            {
                new BmsLongNote { StartTime = 1000, Duration = 500 },
                new BmsNote { StartTime = 3000 },
            },
        };

        var series = BmsGaugeHistoryGraph.CreateSeries(score, beatmap, score.HitEvents, history).Single();

        Assert.That(series.FailurePoint, Is.Not.Null);
        Assert.That(series.FailurePoint!.Value.Time, Is.EqualTo(0.5f));
        Assert.That(series.Points.Last().Time, Is.EqualTo(1));
    }

    [Test]
    public void TestPersistedHistoryPreservesCanonicalSnapshotOrder()
    {
        var score = new ScoreInfo { Mods = [new BmsModGaugeAutoShift()] };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(2000, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.7, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.8, false),
            ]),
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Easy,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.9, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap(), score.HitEvents, history);

        var easySeries = series.Single(s => s.Name == "Easy");

        Assert.That(easySeries.IsFinalUsedGauge, Is.True);
        Assert.That(easySeries.Points[^1].Health, Is.EqualTo(0.9f));
        Assert.That(easySeries.Points.Select(p => p.Time), Is.Ordered.Ascending);
    }

    [Test]
    public void TestPersistedHistoryUsesResolvedAutoGaugeType()
    {
        var score = new ScoreInfo
        {
            Mods = [new BmsModGaugeAutoShift(), new BmsModEasyGauge()],
        };
        BmsGaugeHistoryEvent[] history =
        [
            new BmsGaugeHistoryEvent(1000, BmsGaugeType.Normal,
            [
                new BmsGaugeStateSnapshot(BmsGaugeType.Normal, 0.6, false),
                new BmsGaugeStateSnapshot(BmsGaugeType.Easy, 0.7, false),
            ]),
        ];

        var series = BmsGaugeHistoryGraph.CreateSeries(score, createBeatmap(), score.HitEvents, history);

        Assert.That(series.Single(s => s.Name == "Easy").IsFinalUsedGauge, Is.True);
        Assert.That(series.Single(s => s.Name == "Normal").IsFinalUsedGauge, Is.False);
    }

    [Test]
    public void TestSurvivalGaugeFailurePointIsRecordedAtZeroHealthEvent()
    {
        var series = BmsGaugeHistoryGraph.CreateSeries(
            new ScoreInfo
            {
                Mods = [new BmsModExHardGauge()],
                HitEvents =
                [
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 1000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 2000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 3000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 4000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 5000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 6000 }, null, null),
                    new HitEvent(0, 1, HitResult.Meh, new BmsNote { StartTime = 7000 }, null, null),
                    new HitEvent(0, 1, HitResult.Perfect, new BmsNote { StartTime = 8000 }, null, null),
                ],
            },
            createBeatmap()).Single();

        Assert.That(series.FailurePoint, Is.Not.Null);
        // N=2 scales ExHard POOR damage by ten, so the first event kills it (1000 / 8000).
        Assert.That(series.FailurePoint!.Value.Time, Is.EqualTo(1000f / 8000).Within(0.001));
        Assert.That(series.FailurePoint.Value.Health, Is.Zero);
        Assert.That(series.Points.Last().Health, Is.Zero, "Later Perfect cannot revive a dead survival gauge.");
    }
}
