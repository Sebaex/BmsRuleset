using System.Linq;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps.Conversion;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Scoring;
using osu.Game.Rulesets.BmsRuleset.IO.Input;
using osu.Game.Rulesets.Replays.Types;
using osu.Game.Scoring;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Replays;

internal static class BmsManiaReplay
{
    internal static Score? Convert(Score native, ScoreInfo requested, IBeatmap beatmap)
    {
        if (!BmsLocalScores.IsManiaPlaybackRequest(requested)
            || BmsForeignBeatmapConverterRegistry.FindConverter(beatmap) == null
            || native.ScoreInfo.Ruleset.OnlineID != 3
            || native.ScoreInfo.ID != requested.ID
            || !BmsLocalScores.HasCompatibleManiaMods(native.ScoreInfo.Mods, requested.Mods)
            || native.Replay.Frames.Count == 0)
            return null;

        var convertedScoreInfo = requested.DeepClone();
        BmsLocalScores.PreserveManiaPlaybackRequest(requested, convertedScoreInfo);

        var converted = new Score { ScoreInfo = convertedScoreInfo };
        converted.Replay.HasReceivedAllFrames = native.Replay.HasReceivedAllFrames;

        foreach (var frame in native.Replay.Frames)
        {
            if (frame is not IConvertibleReplayFrame convertible
                || convertible.ToLegacy(beatmap).MouseX is not { } mask
                || mask is < 0 or > 127)
                return null;

            var input = new BmsReplayFrame(frame.Time);
            for (var lane = 0; lane < 7; lane++)
            {
                if (((int)mask & (1 << lane)) != 0)
                    input.Actions.Add((BmsAction)((int)BmsAction.Key1 + lane));
            }

            converted.Replay.Frames.Add(input);
        }

        return converted;
    }
}
