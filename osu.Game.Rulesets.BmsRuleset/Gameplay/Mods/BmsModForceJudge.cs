using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Judgement;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.Mods;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public enum BmsJudgeList
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.JudgeEasy))]
    Easy,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.JudgeNormal))]
    Normal,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.JudgeHard))]
    Hard,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.JudgeVeryHard))]
    VHard,
}

public class BmsModForceJudge : Mod, IApplicableAfterBeatmapConversion
{
    public override string Name => BmsStrings.ModForceJudgeName.ToString();

    public override string Acronym => BmsStrings.ModForceJudgeAcronym.ToString();

    public override IconUsage? Icon => OsuIcon.ModDifficultyAdjust;

    public override LocalisableString Description => BmsStrings.ModForceJudge;

    public override ModType Type => ModType.Conversion;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.JudgeToForce), nameof(BmsStrings.JudgeToForceDescription))]
    public Bindable<BmsJudgeList> JudgeToForce { get; } = new(BmsJudgeList.Normal);

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        if (beatmap is not BmsBeatmap bmsBeatmap)
            return;

        var rank = JudgeToForce.Value switch
        {
            BmsJudgeList.Easy => 3,
            BmsJudgeList.Normal => 2,
            BmsJudgeList.Hard => 1,
            BmsJudgeList.VHard => 0,
            _ => 2,
        };

        var rate = BmsJudgementProfileProvider.RateForRank(bmsBeatmap.LayoutVariant, rank);

        foreach (var hitObject in bmsBeatmap.HitObjects)
            hitObject.JudgementRate = rate;
    }
}
