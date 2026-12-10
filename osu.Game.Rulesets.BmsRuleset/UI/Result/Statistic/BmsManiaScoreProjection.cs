using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring.Events;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.UI.Result.Statistic;

internal static class BmsManiaScoreProjection
{
    internal static async Task<BmsResultStatisticsData?> LoadAsync(
        ScoreInfo score, ScoreManager scoreManager, BeatmapManager beatmaps, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var playbackScore = BmsLocalScores.IsManiaPlaybackRequest(score)
            ? score
            : BmsLocalScores.ForPlayback(score, new BmsRuleset().RulesetInfo);
        if (!BmsLocalScores.IsManiaPlaybackRequest(playbackScore) || playbackScore.BeatmapInfo == null)
            return null;

        var scoreWithReplay = await BmsReplayPatcher.LoadScoreAsync(scoreManager, playbackScore, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!scoreWithReplay.Replay.HasReceivedAllFrames || scoreWithReplay.Replay.Frames.Count == 0)
            return null;

        var workingBeatmap = beatmaps.GetWorkingBeatmap(playbackScore.BeatmapInfo);
        var data = await Task.Run(() =>
        {
            var mods = scoreWithReplay.ScoreInfo.Mods;
            using var windows = BmsJudgementProfileProvider.UseWindowMods(mods.OfType<IApplicableToJudgementWindow>().ToArray());
            var playableBeatmap = workingBeatmap.GetPlayableBeatmap(playbackScore.Ruleset, mods, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return BmsResultStatisticsData.Load(scoreWithReplay.ScoreInfo, playableBeatmap, scoreWithReplay.Replay, cancellationToken);
        }, cancellationToken).ConfigureAwait(false);

        if (data is not { ProjectedScore: { } sourceProjection }
            || !BmsLocalScores.IsManiaPlaybackRequest(playbackScore))
            return null;

        var projectedScore = BmsLocalScores.ForProjection(sourceProjection, playbackScore);
        return data with { ProjectedScore = projectedScore };
    }
}
