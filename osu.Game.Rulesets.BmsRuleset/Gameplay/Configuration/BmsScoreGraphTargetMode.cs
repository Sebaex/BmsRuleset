using osu.Framework.Localisation;
using osu.Game.Rulesets.BmsRuleset.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;

public enum BmsScoreGraphTargetMode
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetPersonalBest))]
    PersonalBest,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetNextRank))]
    NextRank,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetRankS))]
    RankS,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetRankAaa))]
    RankAaa,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetRankAa))]
    RankAa,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetRankA))]
    RankA,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetRankB))]
    RankB,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphTargetCustomPercentage))]
    CustomPercentage,
}
