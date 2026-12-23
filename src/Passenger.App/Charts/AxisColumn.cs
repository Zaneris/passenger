namespace Passenger.App.Charts;

/// <summary>The one column of axis words the charts of a pane share (a Stats tab's lines, one under another or side by
/// side), as wide as the widest words among the charts shown, so every chart's plot begins and ends at one place across and
/// one moment stands at one place on each. A chart says how wide its own words are as it draws (<see
/// cref="ValueChart.AxisWidth"/>) and leaves as it goes from the window; a change of the widest draws them all again.</summary>
public sealed class AxisColumn
{
    /// <summary>How wide each chart shown says its words are.</summary>
    private readonly Dictionary<ValueChart, double> widths = [];

    /// <summary>Whether the charts' drawing again is asked for already.</summary>
    private bool asked;

    /// <summary>How wide the column is: the widest words of the charts shown.</summary>
    public double Width { get; private set; }

    /// <summary>Takes how wide a chart's own words are, and answers the column's width.</summary>
    internal double Of(ValueChart chart, double own)
    {
        if (!widths.TryGetValue(chart, out double was) || was != own)
        {
            widths[chart] = own;
            Count();
        }
        return Width;
    }

    /// <summary>A chart gone from the window, whose words no longer count.</summary>
    internal void Leave(ValueChart chart)
    {
        if (widths.Remove(chart))
        {
            Count();
        }
    }

    /// <summary>The widest words counted again; where that changes the width, every chart is drawn again once the frame
    /// drawing one of them is done.</summary>
    private void Count()
    {
        double widest = 0;
        foreach (double width in widths.Values)
        {
            widest = Math.Max(widest, width);
        }
        if (widest == Width)
        {
            return;
        }
        Width = widest;
        if (asked)
        {
            return;
        }
        asked = true;
        UiThread.Post(() =>
        {
            asked = false;
            foreach (ValueChart chart in widths.Keys)
            {
                chart.InvalidateVisual();
            }
        });
    }
}
