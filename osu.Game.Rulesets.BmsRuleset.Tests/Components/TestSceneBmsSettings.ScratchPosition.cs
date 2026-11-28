using System.Linq;
using NUnit.Framework;
using osu.Framework.Testing;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Overlays.Settings;
using osu.Game.Rulesets.BmsRuleset.Gameplay.Configuration;
using osu.Game.Rulesets.BmsRuleset.Localisation;

namespace osu.Game.Rulesets.BmsRuleset.Tests.Components;

public partial class TestSceneBmsSettings
{
    [Test]
    public void ScratchPreferenceDropdownUpdatesThePersistentSetting()
    {
        BmsRulesetConfigManager config = null!;
        FormEnumDropdown<BmsScratchPosition> dropdown = null!;
        AddStep("find scratch position setting", () =>
        {
            config = (BmsRulesetConfigManager)RulesetConfigs.GetConfigFor(new BmsRuleset());
            config.SetValue(BmsRulesetSetting.DefaultScratchPosition, BmsScratchPosition.FirstPlayer);
            dropdown = settings.ChildrenOfType<FormEnumDropdown<BmsScratchPosition>>().Single();
        });
        AddAssert("caption and hint use BMS localisation", () => dropdown.Caption.Equals(BmsStrings.DefaultScratchPosition)
            && dropdown.HintText.Equals(BmsStrings.DefaultScratchPositionHint));
        AddAssert("dropdown initially uses 1P", () => dropdown.Current.Value == BmsScratchPosition.FirstPlayer);
        AddStep("choose 2P in settings", () => dropdown.Current.Value = BmsScratchPosition.SecondPlayer);
        AddAssert("setting receives dropdown selection", () => config.Get<BmsScratchPosition>(BmsRulesetSetting.DefaultScratchPosition) == BmsScratchPosition.SecondPlayer);
        AddStep("change configuration to 1P", () => config.SetValue(BmsRulesetSetting.DefaultScratchPosition, BmsScratchPosition.FirstPlayer));
        AddAssert("dropdown receives configuration change", () => dropdown.Current.Value == BmsScratchPosition.FirstPlayer);
    }

    [Test]
    public void ScoreGraphTargetSettingsUpdatePersistentConfiguration()
    {
        BmsRulesetConfigManager config = null!;
        FormEnumDropdown<BmsScoreGraphTargetMode> targetDropdown = null!;
        SettingsItemV2 customTargetPercentageItem = null!;
        FormSliderBar<double> customTargetSlider = null!;

        AddStep("find score graph target settings", () =>
        {
            config = (BmsRulesetConfigManager)RulesetConfigs.GetConfigFor(new BmsRuleset());
            targetDropdown = settings.ChildrenOfType<FormEnumDropdown<BmsScoreGraphTargetMode>>().Single();
            customTargetPercentageItem = settings.ChildrenOfType<SettingsItemV2>()
                .Single(item => item.Control is FormSliderBar<double> slider && slider.Caption.Equals(BmsStrings.ScoreGraphCustomTargetPercentage));
            customTargetSlider = (FormSliderBar<double>)customTargetPercentageItem.Control;
        });
        AddAssert("target setting defaults to next rank", () =>
            config.Get<BmsScoreGraphTargetMode>(BmsRulesetSetting.ScoreGraphTargetMode) == BmsScoreGraphTargetMode.NextRank
            && targetDropdown.Current.Value == BmsScoreGraphTargetMode.NextRank
            && !targetDropdown.Items.Contains(BmsScoreGraphTargetMode.PersonalBest));
        AddAssert("custom accuracy slider is hidden", () => !customTargetPercentageItem.CanBeShown.Value);
        AddStep("select custom target mode", () => targetDropdown.Current.Value = BmsScoreGraphTargetMode.CustomPercentage);
        AddAssert("custom accuracy slider appears", () => customTargetPercentageItem.CanBeShown.Value);
        AddAssert("custom target mode is persisted", () =>
            config.Get<BmsScoreGraphTargetMode>(BmsRulesetSetting.ScoreGraphTargetMode) == BmsScoreGraphTargetMode.CustomPercentage);
        AddStep("change custom accuracy", () => customTargetSlider.Current.Value = 0.95);
        AddAssert("custom accuracy is persisted", () =>
            config.Get<double>(BmsRulesetSetting.ScoreGraphCustomTargetPercentage) == 0.95);
        AddStep("restore target defaults", () =>
        {
            config.SetValue(BmsRulesetSetting.ScoreGraphTargetMode, BmsScoreGraphTargetMode.NextRank);
            config.SetValue(BmsRulesetSetting.ScoreGraphCustomTargetPercentage, 0.9);
        });
    }
}
