using System.Linq;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.BmsRuleset.Localisation;
using osu.Game.Skinning;
using osuTK.Graphics;

namespace osu.Game.Rulesets.BmsRuleset.UI.HudComponents;

public abstract partial class BmsScoreGraphDifferenceCounter : BmsHudComponent
{
    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphDifferenceCounterPositiveColour), nameof(BmsStrings.ScoreGraphDifferenceCounterPositiveColourDescription))]
    public BindableColour4 PositiveDifferenceColour { get; } = new(Color4.White);

    [SettingSource(typeof(BmsStrings), nameof(BmsStrings.ScoreGraphDifferenceCounterNegativeColour), nameof(BmsStrings.ScoreGraphDifferenceCounterNegativeColourDescription))]
    public BindableColour4 NegativeDifferenceColour { get; } = new(new Color4(233, 47, 10, 255));

    private Bindable<int>? difference;
    private readonly OsuSpriteText text;

    protected BmsScoreGraphDifferenceCounter()
    {
        AutoSizeAxes = Axes.Both;
        InternalChild = text = new OsuSpriteText
        {
            Font = OsuFont.GetFont(size: 18, weight: FontWeight.SemiBold),
            Colour = Color4.White,
        };
    }

    protected abstract Bindable<int> GetDifference(BmsScoreGraph scoreGraph);

    protected abstract LocalisableString FormatDifference(int value);

    protected void SetDisplayedDifference(int value) => text.Text = FormatDifference(value);

    protected override void LoadComplete()
    {
        base.LoadComplete();
        PositiveDifferenceColour.BindValueChanged(_ => updateColour());
        NegativeDifferenceColour.BindValueChanged(_ => updateColour());
        Scheduler.AddOnce(bindToScoreGraph);
    }

    private void bindToScoreGraph()
    {
        var graph = findScoreGraph();

        if (graph == null)
            return;

        difference = GetDifference(graph);
        difference.BindValueChanged(updateText, true);
        updateColour();
    }

    private BmsScoreGraph? findScoreGraph()
    {
        for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (ancestor is Container container && container.OfType<BmsScoreGraph>().FirstOrDefault() is { } graph)
                return graph;

            if (ancestor is ISerialisableDrawableContainer serialisableContainer
                && serialisableContainer.Components.OfType<BmsScoreGraph>().FirstOrDefault() is { } serialisableGraph)
                return serialisableGraph;
        }

        return null;
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing && difference != null)
            difference.ValueChanged -= updateText;

        base.Dispose(isDisposing);
    }

    private void updateText(ValueChangedEvent<int> change)
    {
        text.Text = FormatDifference(change.NewValue);
        updateColour();
    }

    private void updateColour() => text.Colour = GetDifferenceColour(
        difference?.Value ?? 0,
        PositiveDifferenceColour.Value,
        NegativeDifferenceColour.Value);

    internal static Color4 GetDifferenceColour(int value, Color4 positiveColour, Color4 negativeColour) =>
        value >= 0 ? positiveColour : negativeColour;
}

public sealed partial class BmsPersonalBestDifferenceCounter : BmsScoreGraphDifferenceCounter
{
    public BmsPersonalBestDifferenceCounter()
    {
        SetDisplayedDifference(0);
    }

    protected override Bindable<int> GetDifference(BmsScoreGraph scoreGraph) => scoreGraph.PersonalBestDifference;

    protected override LocalisableString FormatDifference(int value) => BmsStrings.ScoreGraphPersonalBestDifferenceCounter(value);
}

public sealed partial class BmsTargetDifferenceCounter : BmsScoreGraphDifferenceCounter
{
    public BmsTargetDifferenceCounter()
    {
        SetDisplayedDifference(0);
    }

    protected override Bindable<int> GetDifference(BmsScoreGraph scoreGraph) => scoreGraph.TargetDifference;

    protected override LocalisableString FormatDifference(int value) => BmsStrings.ScoreGraphTargetDifferenceCounter(value);
}
