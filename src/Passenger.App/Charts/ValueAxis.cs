using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Charts;

/// <summary>A chart's axis in a column of its own beside it, which the chart's neighbours share (the Timeline's plot and
/// overview): its scale's words right-aligned at the column's edge, cut short to the column's room, each level with its
/// place on the chart's plot, an inset given inside the chart's top and foot. The column stands as tall as the
/// chart, at the same margins.</summary>
public sealed class ValueAxis : Control
{
    private readonly ValueChart chart;
    private readonly double inset;

    public ValueAxis(ValueChart chart, double inset)
    {
        this.chart = chart;
        this.inset = inset;
        Tokens.Follow(this, InvalidateVisual);
        chart.Scale.Changed += (_, _) => InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiLanguage.Changed += LanguageChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UiLanguage.Changed -= LanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        double right = Bounds.Width - ValueScale.Apart;
        chart.Scale.DrawAxis(context, this, Tokens.Brush(this, ValueScale.Colour), right, inset, Bounds.Height - inset, Math.Max(1, right));
    }

    private void LanguageChanged(object? sender, EventArgs e) => InvalidateVisual();
}
