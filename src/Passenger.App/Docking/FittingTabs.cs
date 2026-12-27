using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Passenger.App.Docking;

/// <summary>A place's titled tabs in a row at its foot, or a column down a side's edge (a row across the foot's), each
/// whole or not at all but one: all of them where they fit, else those its place has in sight (<see cref="TabsInSight"/>,
/// shared by its foot and its edge), the open one (<see cref="Kept"/>) among them, and the button it ends with
/// (<see cref="More"/>), shown while some are not or as it stays (<see cref="MoreStays"/>), lists every window. At a foot the row fills its width, the next tab
/// cut at its end against that button (<see cref="Fills"/>); along an edge it names only what its place had in sight. A
/// tab gone is laid out past the row's end, which clips it, out of sight.</summary>
internal sealed class FittingTabs : PartsRow
{
    private readonly HashSet<Control> gone = [];
    private readonly Dictionary<Control, ToolWindow> windows = [];
    private readonly bool down;
    private TabsInSight sight = new();
    private Control? kept;
    private Control? cut;

    /// <param name="more">The button listing the tool windows.</param>
    /// <param name="down">Whether the tabs run down a side.</param>
    public FittingTabs(Control more, bool down = false)
    {
        this.down = down;
        More = more;
        Children.Add(more);
        ClipToBounds = true;
    }

    /// <summary>The button listing the tool windows, those with no room here among them, the row's last child.</summary>
    public Control More { get; }

    /// <summary>Whether the button stands though every tab fits.</summary>
    public bool MoreStays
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

    /// <summary>Whether the button shows, as the row was last measured.</summary>
    public bool HasMore => MoreStays || gone.Count > 0;

    /// <summary>Whether the row fills its room, as a place's foot does, bringing tabs out of sight in while they fit and
    /// the next cut at its end; along an edge, false, it names only what its place had in sight.</summary>
    public bool Fills { get; init; } = true;

    /// <summary>The open window's tab, which stays whatever else goes.</summary>
    public Control? Kept
    {
        get => kept;
        set
        {
            if (value != kept)
            {
                kept = value;
                InvalidateMeasure();
            }
        }
    }

    /// <summary>The tabs, in their order.</summary>
    public IEnumerable<Control> Tabs => Children.Where(c => c != More);

    /// <summary>Puts these windows' tabs in the row, before its button, unless it holds them already in this order, what
    /// stood kept in <paramref name="inSight"/>, their place's.</summary>
    public void Hold(IReadOnlyList<(ToolWindow Window, Control Tab)> tabs, TabsInSight inSight)
    {
        if (inSight != sight)
        {
            sight = inSight;
            InvalidateMeasure();
        }
        if (Tabs.SequenceEqual(tabs.Select(t => t.Tab)))
        {
            return;
        }
        windows.Clear();
        foreach ((ToolWindow window, Control tab) in tabs)
        {
            windows[tab] = window;
        }
        Children.Clear();
        Children.AddRange(tabs.Select(t => t.Tab));
        Children.Add(More);
    }

    /// <summary>Whether a tab has no room whole, as the row was last measured: gone, or cut at its end.</summary>
    public bool IsGone(Control tab) => gone.Contains(tab);

    private double Along(Size size) => down ? size.Height : size.Width;

    private double Across(Size size) => down ? size.Width : size.Height;

    protected override Size MeasureOverride(Size availableSize)
    {
        double across = 0;
        foreach (Control child in Children)
        {
            child.Measure(down ? new Size(availableSize.Width, double.PositiveInfinity) : new Size(double.PositiveInfinity, availableSize.Height));
            across = Math.Max(across, Across(child.DesiredSize));
        }
        gone.Clear();
        List<Control> tabs = [.. Tabs];
        TabsInSight.Fitted fitted = sight.Fit([.. tabs.Select(t => (object)windows[t])], [.. tabs.Select(t => Along(t.DesiredSize))], [.. tabs.Select(t => ShrinkingRow.LeadOf(t, down))],
            kept is null ? -1 : tabs.IndexOf(kept), Along(availableSize) - (MoreStays ? Along(More.DesiredSize) : 0), MoreStays ? 0 : Along(More.DesiredSize), Fills);
        gone.UnionWith(tabs.Where((_, i) => !fitted.Standing[i]));
        cut = fitted.Cut >= 0 ? tabs[fitted.Cut] : null;
        double along = cut is not null ? Along(availableSize)
            : tabs.Where(t => !gone.Contains(t)).Sum(t => Along(t.DesiredSize)) + (HasMore ? Along(More.DesiredSize) : 0);
        return down ? new Size(across, along) : new Size(along, across);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double at = 0;
        double end = Along(finalSize) - (HasMore ? Along(More.DesiredSize) : 0);
        foreach (Control tab in Tabs)
        {
            if (tab != cut)
            {
                Show(tab, !gone.Contains(tab));
            }
            double length = Along(tab.DesiredSize);
            tab.Clip = null;
            if (gone.Contains(tab))
            {
                tab.Arrange(Placed(Along(finalSize), length, finalSize));
                continue;
            }
            tab.Arrange(Placed(at, length, finalSize));
            at += length;
        }
        // In its own bounds, which start past its margin.
        double drawn = cut is null ? 0 : end - at - (down ? cut.Margin.Top : cut.Margin.Left);
        if (cut is not null)
        {
            Show(cut, drawn > 0, cut: true);
        }
        if (cut is not null && drawn > 0)
        {
            // Laid out whole after the others and drawn as far as the room goes, so its start shows there are more.
            cut.Arrange(Placed(at, Along(cut.DesiredSize), finalSize));
            cut.Clip = new RectangleGeometry(down ? new Rect(0, 0, finalSize.Width, drawn) : new Rect(0, 0, drawn, finalSize.Height));
        }
        Show(More, HasMore);
        More.Arrange(Placed(HasMore ? end : Along(finalSize), Along(More.DesiredSize), finalSize));
        sight.Saw([.. Tabs.Select(t => (object)windows[t])], Tabs.Where(t => !gone.Contains(t)).Select(t => (object)windows[t]));
        return finalSize;
    }

    /// <summary>A child's place at a distance along the row, so long, as broad as the row.</summary>
    private Rect Placed(double at, double length, Size row) => down ? new Rect(0, at, row.Width, length) : new Rect(at, 0, length, row.Height);
}
