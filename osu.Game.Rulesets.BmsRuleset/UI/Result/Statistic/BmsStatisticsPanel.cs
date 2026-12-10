using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Graphics.Containers;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;
using osu.Game.Screens.Ranking;
using osuTK;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal partial class BmsStatisticsPanel : VisibilityContainer
{
    private const double minimum_chart_visibility_duration = 200;
    private const double content_fade_duration = 450;

    internal readonly Bindable<ScoreInfo?> Score = new();

    internal Action<IReadOnlyList<HitEvent>>? StatisticsLoaded;

    protected override bool StartHidden => true;

    private readonly Container content;
    private readonly Container? overview;
    private CancellationTokenSource? loadCancellation;
    private BmsResultStatisticsGrid? statistics;
    private double? chartsVisibleSince;
    private Drawable? unavailableMessage;
    private bool unavailableTransitionStarted;
    private bool loadCompleted;

    [Resolved]
    protected BeatmapManager Beatmaps { get; private set; } = null!;

    [Resolved]
    private ScoreManager scores { get; set; } = null!;

    internal BmsStatisticsPanel(bool showOverview = true)
    {
        content = new Container { Name = "Result statistics content", RelativeSizeAxes = Axes.Both };
        InternalChild = new BmsResultColumns(
            showOverview ? overview = new Container { RelativeSizeAxes = Axes.Both } : null,
            content);
    }

    [BackgroundDependencyLoader]
    private void load() => Score.BindValueChanged(populate, true);

    protected virtual Task<Score> LoadReplayAsync(ScoreInfo score, CancellationToken cancellationToken) =>
        BmsReplayPatcher.LoadScoreAsync(scores, score, cancellationToken);

    protected virtual async Task<BmsResultStatisticsData?> LoadStatisticsAsync(ScoreInfo score, CancellationToken cancellationToken)
    {
        if (BmsLocalScores.IsManiaPlaybackRequest(score))
            return await BmsManiaScoreProjection.LoadAsync(score, scores, Beatmaps, cancellationToken).ConfigureAwait(false);

        var replay = await LoadReplayAsync(score, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        // Result navigation may clone the projected ScoreInfo and lose its in-memory marker.
        // The restored replay still carries the original ruleset, which identifies Mania scores.
        if (replay.ScoreInfo.Ruleset.OnlineID == 3
            && replay.ScoreInfo.BeatmapInfo != null
            && BmsLocalScores.ForPlayback(replay.ScoreInfo, score.Ruleset) is { } maniaPlaybackScore
            && BmsLocalScores.IsManiaPlaybackRequest(maniaPlaybackScore))
        {
            return await BmsManiaScoreProjection.LoadAsync(maniaPlaybackScore, scores, Beatmaps, cancellationToken).ConfigureAwait(false);
        }

        var workingBeatmap = Beatmaps.GetWorkingBeatmap(score.BeatmapInfo);
        return await Task.Run(() =>
        {
            var mods = replay.ScoreInfo.Mods;
            using var windows = BmsJudgementProfileProvider.UseWindowMods(mods.OfType<IApplicableToJudgementWindow>().ToArray());
            var playableBeatmap = workingBeatmap.GetPlayableBeatmap(score.Ruleset, mods, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return BmsResultStatisticsData.Load(replay.ScoreInfo, playableBeatmap, replay.Replay, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);
    }

    private void populate(ValueChangedEvent<ScoreInfo?> change)
    {
        CancelLoading();
        loadCompleted = false;
        content.Clear();
        statistics = null;
        overview?.Clear();

        if (change.NewValue is not { } score)
            return;

        if (!BmsLocalScores.IsManiaPlaybackRequest(score))
            overview?.Child = new BmsResultOverview(score);

        content.Child = statistics = new BmsResultStatisticsGrid();
        var cancellation = loadCancellation = new CancellationTokenSource();
        _ = populateAsync(score, cancellation.Token);
    }

    private async Task populateAsync(ScoreInfo score, CancellationToken cancellationToken)
    {
        try
        {
            var data = await LoadStatisticsAsync(score, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var isManiaProjection = BmsLocalScores.IsManiaPlaybackRequest(score);
            if (isManiaProjection && data?.ProjectedScore == null)
                data = null;

            Schedule(() =>
            {
                if (IsDisposed || cancellationToken.IsCancellationRequested)
                    return;

                var displayedScore = isManiaProjection
                    ? data?.ProjectedScore
                    : score;

                if (displayedScore != null)
                {
                    if (overview?.Children.FirstOrDefault() is BmsResultOverview resultOverview)
                        resultOverview.SetScore(displayedScore, data?.HitEvents);
                    else if (overview != null)
                        overview.Child = new BmsResultOverview(displayedScore);
                }

                if (data != null && displayedScore != null)
                {
                    statistics!.SetData(data, displayedScore);
                    StatisticsLoaded?.Invoke(data.HitEvents);
                }
                else
                    showUnavailable(new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 15),
                        Children =
                        [
                            new OsuTextFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                TextAnchor = Anchor.Centre,
                                Text = BmsStrings.ResultStatisticsRequireReplay,
                            },
                            new ReplayDownloadButton(score) { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre },
                        ],
                    }, cancellationToken);

                loadCompleted = true;
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to load BMS result statistics.");
            Schedule(() =>
            {
                if (IsDisposed || cancellationToken.IsCancellationRequested)
                    return;

                showUnavailable(new OsuTextFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    TextAnchor = Anchor.Centre,
                    Text = BmsStrings.ResultStatisticsUnavailable,
                }, cancellationToken);
                loadCompleted = true;
            });
        }
    }

    private void showUnavailable(Drawable message, CancellationToken cancellationToken)
    {
        LoadComponentAsync(message, loaded =>
        {
            if (IsDisposed || cancellationToken.IsCancellationRequested)
                return;

            unavailableMessage = loaded;
        }, cancellationToken);
    }

    protected override void UpdateAfterChildren()
    {
        base.UpdateAfterChildren();

        if (statistics is not { IsLoaded: true } currentStatistics || unavailableTransitionStarted)
            return;

        // Loading can fail during the screen's entrance; only count time the charts are visible to the user.
        if (State.Value != Visibility.Visible || DrawColourInfo.Colour.MinAlpha < 0.99f
                                              || currentStatistics.DrawWidth <= 0 || currentStatistics.DrawHeight <= 0)
        {
            chartsVisibleSince = null;
            return;
        }

        chartsVisibleSince ??= Time.Current;
        if (unavailableMessage is not { } message || Time.Current - chartsVisibleSince.Value < minimum_chart_visibility_duration)
            return;

        unavailableTransitionStarted = true;
        var cancellationToken = loadCancellation!.Token;
        currentStatistics.FadeOut(content_fade_duration, Easing.InOutSine).OnComplete(_ =>
        {
            if (IsDisposed || cancellationToken.IsCancellationRequested)
                return;

            unavailableMessage = null;
            content.Child = message;
            message.FadeInFromZero(content_fade_duration, Easing.InOutSine);
        });
    }

    protected override bool OnClick(ClickEvent e) => false;

    protected override void PopIn() => this.FadeIn(350, Easing.OutQuint);

    protected override void PopOut() => this.FadeOut(200, Easing.OutQuint);

    internal void CancelLoading()
    {
        loadCancellation?.Cancel();
        loadCancellation?.Dispose();
        loadCancellation = null;
        chartsVisibleSince = null;
        unavailableMessage?.Dispose();
        unavailableMessage = null;
        unavailableTransitionStarted = false;
    }

    internal void ReloadIfIncomplete()
    {
        if (!loadCompleted && Score.Value != null)
            Score.TriggerChange();
    }

    protected override void Dispose(bool isDisposing)
    {
        CancelLoading();
        Score.ValueChanged -= populate;
        base.Dispose(isDisposing);
    }
}
