using Avalonia;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>A toolbar's row (the main toolbar's, a tool window's header, the status bar's): at its right the end groups
/// (docked right, the first rightmost: the window's buttons, the run widget, the status bar's widgets), at its left the
/// start group. The start group's least is kept for it before the end groups are measured, so the start group's names
/// give way first and the end groups' (the run configuration's, a header's buttons, the status bar's branch) only once
/// those are at their least: neither group draws over the other. But an end group's parts held elsewhere too
/// (<see cref="ShrinkingRow.HeldElsewhereProperty"/>: a header's Close and Hide) go before the start group's first part
/// (a header's title) gives a letter, or any part does (<see cref="KeepsStartWhole"/>).</summary>
public sealed class ToolbarRow : Panel
{
    /// <summary>The most a main toolbar widget's words take (a project's, a branch's, a build or run configuration's, a run
    /// target's), every one alike: a simulator's name and state whole in German.</summary>
    public const double WidgetWordsMost = 260;

    /// <summary>The least a main toolbar widget of words gives way to, about eight of its letters beside its badge or icon,
    /// chevron and ellipsis: a project's, a branch's and a run target's, so each stays readable and the next gives way instead.</summary>
    public const double ReadableLeast = 104;

    private Control? Start => Children.FirstOrDefault(c => DockPanel.GetDock(c) != Dock.Right);

    private IEnumerable<Control> Ends => Children.Where(c => DockPanel.GetDock(c) == Dock.Right);

    /// <summary>The least the row holds without drawing one group over another, every group at its least, known once it
    /// has been measured.</summary>
    public double LeastWidth { get; private set; }

    /// <summary>The least it holds with its start group's first part whole (a header's title), every other part at its least,
    /// known once it has been measured.</summary>
    public double LeastFirstWhole { get; private set; }

    /// <summary>Whether an end group's parts held elsewhere too go before any of the start group is cut, rather than only
    /// before its first part is: a header's whose end holds two of them.</summary>
    public bool KeepsStartWhole
    {
        get;
        set
        {
            if (value != field)
            {
                field = value;
                InvalidateMeasure();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Control? start = Start;
        double least = 0;
        double keeps = 0;
        double firstWhole = 0;
        if (start is not null)
        {
            start.Measure(availableSize);
            least = LeastOf(start);
            firstWhole = start is ShrinkingRow whole ? whole.LeastFirstWhole + whole.Margin.Left + whole.Margin.Right : least;
            keeps = KeepsStartWhole && start is ShrinkingRow row ? row.WholeWidth + row.Margin.Left + row.Margin.Right : firstWhole;
        }
        double ends = 0;
        double endsLeast = 0;
        double height = 0;
        foreach (Control end in Ends)
        {
            double room = Math.Max(0, availableSize.Width - least - ends);
            end.Measure(availableSize.WithWidth(room));
            if (LeastOf(end) > room)
            {
                // Held below its least (the status bar's widgets, which keep their widths past the branch's), it keeps that least.
                end.Measure(availableSize.WithWidth(Math.Max(0, Math.Min(availableSize.Width - ends, LeastOf(end)))));
            }
            else if (end is ShrinkingRow row && KeptOf(row) < end.DesiredSize.Width)
            {
                // What it holds that is held elsewhere goes while the start group's first part, or any, would give way.
                double leaves = Math.Max(KeptOf(row), availableSize.Width - keeps - ends);
                if (leaves < end.DesiredSize.Width)
                {
                    end.Measure(availableSize.WithWidth(leaves));
                }
            }
            ends += end.DesiredSize.Width;
            endsLeast += LeastOf(end);
            height = Math.Max(height, end.DesiredSize.Height);
        }
        LeastWidth = least + endsLeast;
        LeastFirstWhole = firstWhole + endsLeast;
        if (start is not null)
        {
            start.Measure(availableSize.WithWidth(Math.Max(0, availableSize.Width - ends)));
            height = Math.Max(height, start.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(availableSize.Width) ? ends + (start?.DesiredSize.Width ?? 0) : availableSize.Width, height);
    }

    /// <summary>What an end group keeps while the start group would give way, its margin in it.</summary>
    private static double KeptOf(ShrinkingRow group) => group.KeptWidth + group.Margin.Left + group.Margin.Right;

    private static double LeastOf(Control group) => group switch
    {
        ShrinkingRow row => row.LeastWidth + group.Margin.Left + group.Margin.Right,
        StatusLine => StatusLine.LeastWidth + group.Margin.Left + group.Margin.Right,
        _ => group.DesiredSize.Width,
    };

    protected override Size ArrangeOverride(Size finalSize)
    {
        double right = finalSize.Width;
        foreach (Control end in Ends)
        {
            right -= end.DesiredSize.Width;
            end.Arrange(new Rect(right, 0, end.DesiredSize.Width, finalSize.Height));
        }
        Start?.Arrange(new Rect(0, 0, Math.Max(0, right), finalSize.Height));
        return finalSize;
    }
}
