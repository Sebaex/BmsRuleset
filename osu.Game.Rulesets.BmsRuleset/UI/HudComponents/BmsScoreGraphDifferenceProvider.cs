using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Bindables;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Rulesets.BmsRuleset.UI.Ranking;
using osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;
using osu.Game.Rulesets.BmsRuleset.UI.SongSelect.Lamp;
using osu.Game.Scoring;
using osu.Game.Screens.Play;

namespace osu.Game.Rulesets.BmsRuleset.UI.HudComponents;

internal sealed class BmsScoreGraphDifferenceProvider : IDisposable
{
    internal Bindable<int> PersonalBestDifference { get; } = new();
    internal Bindable<int> TargetDifference { get; } = new();

    internal int PersonalBestFinalScore { get; private set; }
    internal int[] PersonalBestProgression { get; private set; } = [];
    internal IReadOnlyList<BmsJudgementEvent> PersonalBestJudgementEvents { get; private set; } = [];
    internal bool IsInitialised { get; private set; }
    internal bool HasLoadedPersonalBest { get; private set; }

    private readonly Bindable<BmsScoreGraphTargetMode> targetMode = new(BmsScoreGraphTargetMode.NextRank);
    private readonly Bindable<double> customTargetPercentage = new(0.9);
    private BmsScoreProcessor? scoreProcessor;
    private int maximumExScore;
    private int totalScoringEvents;
    private int targetFinalScore;
    private int currentScore;
    private int judgedEvents;
    private long displayedStatisticsVersion = -1;
    private CancellationTokenSource? personalBestCancellation;
    private Action<Action>? schedule;

    internal void Initialise(
        GameplayState? gameplayState,
        BmsScoreProcessor? scoreProcessor,
        RealmAccess? realm,
        ScoreManager? scoreManager,
        BeatmapManager? beatmapManager,
        BmsRulesetConfigManager? config,
        Action<Action>? schedule = null)
    {
        if (IsInitialised)
            throw new InvalidOperationException("The score graph difference provider has already been initialised.");

        config ??= BmsRulesetRuntime.ConfigManager;
        config?.BindWith(BmsRulesetSetting.ScoreGraphTargetMode, targetMode);
        config?.BindWith(BmsRulesetSetting.ScoreGraphCustomTargetPercentage, customTargetPercentage);
        targetMode.BindValueChanged(_ => updateTarget(), true);
        customTargetPercentage.BindValueChanged(_ => updateTarget(), true);

        if (targetMode.Value == BmsScoreGraphTargetMode.PersonalBest)
            targetMode.Value = BmsScoreGraphTargetMode.NextRank;

        this.scoreProcessor = scoreProcessor;

        if (scoreProcessor != null)
        {
            maximumExScore = BmsExScore.Calculate(scoreProcessor.MaximumStatistics);
            totalScoringEvents = maximumExScore / 2;
        }

        this.schedule = schedule;
        IsInitialised = true;
        updateTarget();
        Update();
        if (gameplayState != null && realm != null && scoreManager != null && maximumExScore > 0)
        {
            personalBestCancellation = new CancellationTokenSource();
            _ = loadPersonalBestAsync(gameplayState, realm, scoreManager, beatmapManager, personalBestCancellation.Token);
        }
    }

    internal void Update()
    {
        if (scoreProcessor == null || displayedStatisticsVersion == scoreProcessor.StatisticsVersion)
            return;

        displayedStatisticsVersion = scoreProcessor.StatisticsVersion;
        currentScore = BmsExScore.Calculate(scoreProcessor.Statistics);
        judgedEvents = scoreProcessor.ScoringJudgementEventCount;
        updateDifferences();
    }

    public void Dispose()
    {
        personalBestCancellation?.Cancel();
        personalBestCancellation?.Dispose();
        personalBestCancellation = null;
        targetMode.UnbindAll();
        customTargetPercentage.UnbindAll();
    }

    private async Task loadPersonalBestAsync(GameplayState gameplayState, RealmAccess realm, ScoreManager scoreManager, BeatmapManager? beatmapManager,
                                             CancellationToken cancellationToken)
    {
        try
        {
            var beatmapHash = gameplayState.Score.ScoreInfo.BeatmapHash;
            var rulesetShortName = gameplayState.Ruleset.RulesetInfo.ShortName;
            var localUserId = gameplayState.Score.ScoreInfo.UserID;

            var sources = await Task.Run(() => realm.Run(r => r.All<ScoreInfo>()
                .Where(score => score.BeatmapHash == beatmapHash && !score.DeletePending)
                .ToArray()
                .Where(score => score.Ruleset.ShortName == rulesetShortName
                                || rulesetShortName == Constant.SHORT_NAME && score.Ruleset.OnlineID == 3)
                .Where(score => score.UserID == localUserId || score.UserID <= 1)
                .Select(score => score.Detach())
                .ToArray()), cancellationToken).ConfigureAwait(false);
            var scores = new List<ScoreInfo>();
            var maniaStatistics = new Dictionary<Guid, BmsResultStatisticsData>();

            foreach (var source in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (source.Ruleset.OnlineID != 3)
                {
                    scores.Add(source);
                    continue;
                }

                if (beatmapManager == null)
                    continue;

                var projectedSource = new[] { source }.ForRuleset(rulesetShortName, gameplayState.Score.ScoreInfo.BeatmapInfo).FirstOrDefault();
                if (projectedSource == null)
                    continue;

                var data = await BmsManiaScoreProjection.LoadAsync(projectedSource, scoreManager, beatmapManager, cancellationToken).ConfigureAwait(false);
                if (data?.ProjectedScore is not { } projectedScore)
                    continue;

                scores.Add(projectedScore);
                maniaStatistics[projectedScore.ID] = data;
            }

            var personalBest = BmsLampScoreSelector.SelectBest(scores, gameplayState.Mods, maximumExScore);
            if (personalBest == null)
            {
                dispatch(() => HasLoadedPersonalBest = true);
                return;
            }

            var finalScore = BmsExScore.Calculate(personalBest, maximumExScore);
            IReadOnlyList<BmsJudgementEvent> judgementEvents = [];

            if (maniaStatistics.TryGetValue(personalBest.ID, out var projectedStatistics))
                judgementEvents = projectedStatistics.Judgements;
            else
            {
                var scoreWithReplay = await Task.Run(() => scoreManager.GetScore(personalBest), cancellationToken).ConfigureAwait(false);
                if (scoreWithReplay != null)
                {
                    var replay = scoreWithReplay.Replay;
                    if (beatmapManager != null && replay.HasReceivedAllFrames && replay.Frames.Count > 0)
                    {
                        var mods = scoreWithReplay.ScoreInfo.Mods;
                        using var windows = BmsJudgementProfileProvider.UseWindowMods(mods.OfType<IApplicableToJudgementWindow>().ToArray());
                        var beatmap = beatmapManager.GetWorkingBeatmap(personalBest.BeatmapInfo).GetPlayableBeatmap(personalBest.Ruleset, mods, cancellationToken);
                        if (beatmap is BmsBeatmap bmsBeatmap)
                            judgementEvents = BmsReplaySimulation.Run(bmsBeatmap, replay, scoreWithReplay.ScoreInfo, cancellationToken).Judgements;
                    }
                }
            }

            var progression = BmsExScore.CreateProgression(judgementEvents);
            dispatch(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                PersonalBestFinalScore = finalScore;
                PersonalBestJudgementEvents = judgementEvents;
                PersonalBestProgression = progression;
                HasLoadedPersonalBest = true;
                updateTarget();
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            BmsLogger.Error(exception, "Failed to load the BMS score graph personal best.");
        }

        void dispatch(Action action)
        {
            if (schedule == null)
                action();
            else
                schedule(action);
        }
    }

    private void updateTarget()
    {
        targetFinalScore = BmsScoreGraph.CalculateTargetScore(targetMode.Value, PersonalBestFinalScore, maximumExScore, customTargetPercentage.Value);
        updateDifferences();
    }

    private void updateDifferences()
    {
        if (maximumExScore <= 0)
            return;

        var personalBestScore = BmsScoreGraph.ScoreAtProgress(
            PersonalBestFinalScore,
            PersonalBestProgression,
            judgedEvents,
            totalScoringEvents);
        var targetScore = BmsScoreGraph.ScoreAtProgress(targetFinalScore, [], judgedEvents, totalScoringEvents);

        PersonalBestDifference.Value = currentScore - personalBestScore;
        TargetDifference.Value = currentScore - targetScore;
    }
}
