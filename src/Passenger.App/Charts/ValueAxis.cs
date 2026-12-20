using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Charts;

/// <summary>A chart's axis in a column of its own beside it, which the chart's neighbours share (the Timeline's plot and
/// overview): its scale's words right-aligned at the column's edge, cut short to the column's room, each level with its
/// place on the chart's plot (<see cref="ValueChart.PlotEnds"/>) wherever the chart stands beside it.</summary>
public sealed class ValueAxis : Control
{
    private readonly ValueChart chart;

    public ValueAxis(ValueChart chart)
    {
        this.chart = chart;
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
        (double top, double foot) = chart.PlotEnds;
        double topAt = chart.TranslatePoint(new Point(0, top), this)?.Y ?? top;
        double footAt = chart.TranslatePoint(new Point(0, foot), this)?.Y ?? foot;
        chart.Scale.DrawAxis(context, this, Tokens.Brush(this, ValueScale.Colour), right, topAt, footAt, Math.Max(1, right));
    }

    private void LanguageChanged(object? sender, EventArgs e) => InvalidateVisual();
}
