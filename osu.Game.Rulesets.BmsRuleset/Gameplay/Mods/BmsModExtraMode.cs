using osu.Framework.Bindables;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Beatmaps;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Rulesets.BmsRuleset.UI.Icons;
using osu.Game.Rulesets.Mods;
using osu.Game.Configuration;

namespace osu.Game.Rulesets.BmsRuleset.Gameplay.Mods;

public enum BmsExtraModeLevel
{
    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ExtraModeLevelAuto))]
    Auto,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ExtraModeLevel1))]
    Level1,

    [LocalisableDescription(typeof(BmsStrings), nameof(BmsStrings.ExtraModeLevel2))]
    Level2,
}

public class BmsModExtraMode : Mod, IApplicableAfterBeatmapConversion
{
    public override string Name => "Extra Mode";
    public override string Acronym => "EXT";
    public override IconUsage? Icon => BmsIcons.ExtraMode;
    public override LocalisableString Description => BmsStrings.ModExtraMode;

    public override ModType Type => ModType.Fun;

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.IncludeScratch), nameof(BmsStrings.IncludeScratchExtraDescription))]
    public Bindable<bool> IncludeScratch { get; } = new();

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ExtraModeLevel), nameof(BmsStrings.ExtraModeLevelDescription))]
    public Bindable<BmsExtraModeLevel> Level { get; } = new(BmsExtraModeLevel.Auto);

    public void ApplyToBeatmap(IBeatmap beatmap)
    {
        if (beatmap is BmsBeatmap bmsBeatmap)
            BmsExtraChartProcessor.Apply(bmsBeatmap, IncludeScratch.Value, Level.Value);
    }
}
