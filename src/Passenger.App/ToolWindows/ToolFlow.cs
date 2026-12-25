using Avalonia;
using Avalonia.Controls;

namespace Passenger.App.ToolWindows;

/// <summary>The parts of a tool window's top bar (<see cref="ToolBars.Top"/>): one row of them, and in a window too narrow
/// for that as many rows as they need, the bar growing with them, so none is drawn over another or cut off. A part given
/// <see cref="FillsProperty"/> asks the least it can work in and takes what its row leaves, the whole row where it stands
/// alone, a row whose parts give way (<see cref="ShrinkingRow"/>) the least they give way to; a part given
/// <see cref="BreaksUnderProperty"/> begins a row in a bar narrower than that. A part that grows lays the bar out again
/// (<see cref="RoomGiven"/>).</summary>
public sealed class ToolFlow : Panel
{
    /// <summary>How a part fills its row, if it does.</summary>
    public static readonly AttachedProperty<ToolLayout.Fills?> FillsProperty = AvaloniaProperty.RegisterAttached<ToolFlow, Control, ToolLayout.Fills?>("Fills");

    /// <summary>The bar's width under which a part begins a row, so what stands before it keeps its row whatever its width
    /// (a filter under a title in a narrow window); 0 for none.</summary>
    public static readonly AttachedProperty<double> BreaksUnderProperty = AvaloniaProperty.RegisterAttached<ToolFlow, Control, double>("BreaksUnder");

    private readonly List<(Control[] Parts, ToolLayout.Piece[] Pieces)> rows = [];

    // Words coming to a part that fills may move it to a row of its own, which its measure, held to its row, never tells.
    static ToolFlow() => AffectsParentMeasure<ToolFlow>(FillsProperty, BreaksUnderProperty, TextBlock.TextProperty);

    /// <summary>The space between parts, and between rows unless they have their own.</summary>
    public double Spacing { get; init; } = 2;

    /// <summary>The space between rows, where it is not the parts'.</summary>
    public double? RowSpacing { get; init; }

    /// <summary>The room left under the last row where there is more than one.</summary>
    public double RoomUnder { get; init; }

    /// <summary>The flows of one list, which break into rows alike; null for one on its own.</summary>
    public FlowsAlike? Alike { get; init; }

    private double BetweenRows => RowSpacing ?? Spacing;

    public static void SetFills(Control part, ToolLayout.Fills fills) => part.SetValue(FillsProperty, fills);

    public static void SetBreaksUnder(Control part, double width) => part.SetValue(BreaksUnderProperty, width);

    /// <summary>A part that only takes what its row leaves, so those after it stand at the row's end.</summary>
    public static Control Spring()
    {
        Border spring = new();
        SetFills(spring, new ToolLayout.Fills(0));
        return spring;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Control[] parts = [.. Children.Where(c => c.IsVisible)];
        ToolLayout.Piece[] pieces = new ToolLayout.Piece[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].Measure(new Size(double.PositiveInfinity, availableSize.Height));
            ToolLayout.Fills? fills = parts[i].GetValue(FillsProperty) is { Own: true } own ? own with { Most = parts[i].DesiredSize.Width } : parts[i].GetValue(FillsProperty);
            pieces[i] = new ToolLayout.Piece(fills is null ? parts[i].DesiredSize.Width : LeastOf(parts[i], fills), fills, parts[i].GetValue(BreaksUnderProperty));
        }
        double room = double.IsInfinity(availableSize.Width) ? pieces.Sum(p => p.Width + Spacing) : availableSize.Width;
        bool apart = Alike is { } alike && !double.IsInfinity(availableSize.Width) && alike.Breaks(this, pieces.Sum(p => p.Width) + (Spacing * Math.Max(0, pieces.Length - 1)), room);
        IReadOnlyList<int> starts = apart ? [.. Enumerable.Range(0, parts.Length)] : ToolLayout.RowStarts(pieces, room, Spacing);
        rows.Clear();
        double height = Math.Max(0, BetweenRows * (starts.Count - 1)) + (starts.Count > 1 ? RoomUnder : 0);
        for (int r = 0; r < starts.Count; r++)
        {
            Range row = starts[r]..(r + 1 < starts.Count ? starts[r + 1] : parts.Length);
            rows.Add((parts[row], pieces[row]));
            double[] widths = ToolLayout.Spread(pieces[row], room, Spacing);
            double tallest = 0;
            for (int i = 0; i < widths.Length; i++)
            {
                Control part = parts[row][i];
                RoomGiven.Measure(part, widths[i], availableSize.Height);
                tallest = Math.Max(tallest, part.DesiredSize.Height);
            }
            height += tallest;
        }
        return new Size(room, height);
    }

    /// <summary>The least a part that fills asks, which is nothing for words not there to show, and a row's least.</summary>
    private static double LeastOf(Control part, ToolLayout.Fills fills) => part switch
    {
        TextBlock { Text: null or "" } => 0,
        ShrinkingRow row => Math.Max(fills.Least, row.LeastWidth + part.Margin.Left + part.Margin.Right),
        _ => fills.Least,
    };

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0;
        foreach ((Control[] parts, ToolLayout.Piece[] pieces) in rows)
        {
            double[] widths = ToolLayout.Spread(pieces, finalSize.Width, Spacing);
            double tallest = parts.Max(p => p.DesiredSize.Height);
            double x = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].Arrange(new Rect(x, y, widths[i], tallest));
                x += widths[i] + Spacing;
            }
            y += tallest + BetweenRows;
        }
        return finalSize;
    }
}
