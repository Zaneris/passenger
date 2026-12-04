using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>Under titled tabs, one edge of the frame (a side's, or the foot's) where the windows of its places that show
/// none are named (<see cref="HiddenPlace"/>): a side's run down it, the upper place's before the lower's; the foot's run
/// across, the left place's from its start and the right's to its end (<see cref="TwoPlaces"/>). Each place names there
/// what its foot had in sight, the rest behind its Hidden Tool Windows.</summary>
internal sealed class EdgeTabs : Border
{
    /// <summary>How broad an edge with tabs stands.</summary>
    public const double Breadth = 32;

    private readonly HiddenPlace first;
    private readonly HiddenPlace second;
    private readonly bool down;

    public EdgeTabs(DockHost host, ToolAnchor first, ToolAnchor second, bool down, Words said)
    {
        Said = said;
        this.down = down;
        PlacementMode listed = first switch
        {
            ToolAnchor.LeftTop => PlacementMode.RightEdgeAlignedTop,
            ToolAnchor.RightTop => PlacementMode.LeftEdgeAlignedTop,
            _ => PlacementMode.TopEdgeAlignedLeft,
        };
        this.first = new HiddenPlace(host, first, down, listed);
        this.second = new HiddenPlace(host, second, down, listed);
        Child = new Panel { Children = { new ThemeBackdrop(BackgroundPlaces.Frame), new TwoPlaces(this.first.Row, this.second.Row, down) } };
        Classes.Add(StyleClasses.EdgeTabs);
        Classes.Set(StyleClasses.EdgeTabsDown, down);
        IsVisible = false;
        // A right click beside the tabs lists the closed windows of the side of the place it is beside.
        AddHandler(ContextRequestedEvent, (_, e) =>
        {
            if (WindowTabs.IdAt(e.Source) is null)
            {
                e.Handled = true;
                host.ListClosed(this, e.TryGetPosition(this, out Point at) ? AnchorAt(at) : this.first.Place);
            }
        });
    }

    /// <summary>Styled as a Border of its own class (Shell.axaml's edgeTabs), its look the theme's.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>What the edge is told as, entered as one of the window's regions.</summary>
    public Words Said { get; }

    /// <summary>Gives the keys, as by Tab, to the edge's first tab in sight; false with none.</summary>
    public bool TakeKeys() => first.TakeKeys() || second.TakeKeys();

    /// <summary>Whether any window has a tab here.</summary>
    public bool HasTabs => first.HasTabs || second.HasTabs;

    /// <summary>A tab for each of these windows docked at its places, in their order, those in sight as each place keeps
    /// them, the one open over the editors marked chosen.</summary>
    public void Fill(IReadOnlyList<ToolWindow> windows, ToolWindow? peeked, IReadOnlyDictionary<ToolAnchor, TabsInSight> sights)
    {
        foreach (HiddenPlace place in (HiddenPlace[])[first, second])
        {
            place.Fill([.. windows.Where(w => w.Anchor == place.Place).OrderBy(w => w.Order)], peeked, sights[place.Place]);
        }
    }

    /// <summary>The place a window dropped on this edge at a point (in its coordinates) docks in: the half of it the point is in.</summary>
    public ToolAnchor AnchorAt(Point at) => (down ? at.Y < Bounds.Height / 2 : at.X < Bounds.Width / 2) ? first.Place : second.Place;
}

/// <summary>The tabs of a place that shows no window, along the frame's edge or at the end of the foot of the place beside
/// it in its area: those its foot had in sight (<see cref="TabsInSight"/>), the one open over the editors among them, its
/// own Hidden Tool Windows listing the rest. The pointer resting on a tab opens a docked window over the editors without
/// the keys, a click opens it with them (<see cref="DockHost.Peek"/>) and closes it again, opens one that floats or stands
/// among the editors where it stands, and a drag moves it as a titled tab's does. Each takes the keys, Enter or Space
/// opening it, and is a button of its name to a screen reader, as a stripe icon is.</summary>
internal sealed class HiddenPlace
{
    private readonly DockHost host;
    private readonly bool down;
    private readonly PlacementMode listed;
    private readonly Dictionary<ToolWindow, Border> tabs = [];

    /// <param name="down">Whether its tabs run down a side.</param>
    /// <param name="listed">Where Hidden Tool Windows' menu opens beside its button.</param>
    public HiddenPlace(DockHost host, ToolAnchor place, bool down, PlacementMode listed)
    {
        this.host = host;
        this.down = down;
        this.listed = listed;
        Place = place;
        Button more = ToolButtons.Of(IconKeys.ChevronDown, DockingWords.HiddenToolWindows);
        // It lists windows to go to, as the tabs beside it do, so it takes the keys as they do.
        more.Focusable = true;
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.VerticalAlignment = VerticalAlignment.Center;
        Row = new FittingTabs(more, down) { Fills = false, IsVisible = false };
        more.Click += (_, _) => host.ListHidden(more, [.. Row.Tabs.Where(Row.IsGone).Select(tab => tabs.First(t => t.Value == tab).Key)], host.EdgeTabClicked, this.listed);
    }

    /// <summary>The place whose windows it names.</summary>
    public ToolAnchor Place { get; }

    /// <summary>Its tabs and their Hidden Tool Windows, in a row or down a column.</summary>
    public FittingTabs Row { get; }

    /// <summary>Whether any window has a tab here.</summary>
    public bool HasTabs => Row.Tabs.Any();

    /// <summary>Gives the keys, as by Tab, to its first tab in sight; false with none.</summary>
    public bool TakeKeys() => Row.IsVisible && Row.Tabs.FirstOrDefault(tab => !Row.IsGone(tab)) is { } tab && tab.Focus(NavigationMethod.Tab);

    /// <summary>A tab for each of these windows of its place, in their order, those in sight as <paramref name="sight"/>
    /// keeps them, the one open over the editors marked chosen and kept in sight.</summary>
    public void Fill(IReadOnlyList<ToolWindow> windows, ToolWindow? peeked, TabsInSight sight)
    {
        Keymap keymap = host.Actions?.Keymap ?? AppActions.Keymap();
        Row.Hold([.. windows.Select(w => (w, (Control)TabOf(w)))], sight);
        Row.Kept = peeked is not null && windows.Contains(peeked) ? tabs[peeked] : null;
        Row.IsVisible = windows.Count > 0;
        foreach ((ToolWindow window, Border tab) in tabs)
        {
            tab.Classes.Set(StyleClasses.Active, window == peeked);
            ShownWords.Set(tab, ToolTip.TipProperty, ActionTips.Named(window.Title, window.Action is { } action ? KeyWords.Of(keymap, action) : null));
        }
    }

    /// <summary>A window's tab, made the first time, its name turned to run down a side.</summary>
    private Border TabOf(ToolWindow window)
    {
        if (tabs.TryGetValue(window, out Border? made))
        {
            return made;
        }
        Border tab = WindowTabs.Of(window, down, () => host.EdgeTabClicked(window));
        tab.PointerEntered += (_, _) => host.EdgeTabEntered(window);
        tab.PointerExited += (_, _) => host.EdgeTabLeft(window);
        tab.PointerPressed += (_, e) =>
        {
            host.EdgeTabPressed();
            if (e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
            {
                host.Drag.Begin(window, e, tab);
                e.Handled = true;
            }
        };
        tab.PointerMoved += (_, e) => host.Drag.Continue(e);
        tab.PointerReleased += (_, e) =>
        {
            // A drag is no click; a click is a left press let go over its tab.
            if (!host.Drag.End(e) && e.InitialPressMouseButton == MouseButton.Left && new Rect(tab.Bounds.Size).Contains(e.GetPosition(tab)))
            {
                host.EdgeTabClicked(window);
            }
        };
        tabs[window] = tab;
        return tab;
    }
}

/// <summary>Two places' tabs on one line, the first place's from its start and the second's after it, or across to the
/// line's end where the second place stands there (<see cref="SecondAtEnd"/>): each has the room it wants while both fit,
/// else half, one wanting less leaving the rest to the other, so neither pushes the other off and each lists what has no
/// room behind its own Hidden Tool Windows.</summary>
internal sealed class TwoPlaces : Panel
{
    private readonly Control first;
    private readonly Control second;
    private readonly bool down;

    public TwoPlaces(Control first, Control second, bool down)
    {
        this.first = first;
        this.second = second;
        this.down = down;
        Children.Add(first);
        Children.Add(second);
    }

    /// <summary>Whether, across, the second place's tabs stand at the line's end, as the bottom area's right place's do;
    /// else right after the first's.</summary>
    public bool SecondAtEnd { get; init; } = true;

    private double Along(Size size) => down ? size.Height : size.Width;

    private Size Room(double along, Size available) => down ? new Size(available.Width, along) : new Size(along, available.Height);

    /// <summary>The room between the two places' tabs, none where either has none.</summary>
    private double Gap => first.IsVisible && second.IsVisible ? Gaps.Wide : 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        first.Measure(Room(double.PositiveInfinity, availableSize));
        second.Measure(Room(double.PositiveInfinity, availableSize));
        double a = Along(first.DesiredSize);
        double b = Along(second.DesiredSize);
        double room = Math.Max(0, Along(availableSize) - Gap);
        (double toFirst, double toSecond) = a + b <= room ? (a, b) : a <= room / 2 ? (a, room - a) : b <= room / 2 ? (room - b, b) : (room / 2, room / 2);
        first.Measure(Room(toFirst, availableSize));
        second.Measure(Room(toSecond, availableSize));
        double across = Math.Max(down ? first.DesiredSize.Width : first.DesiredSize.Height, down ? second.DesiredSize.Width : second.DesiredSize.Height);
        double along = double.IsInfinity(Along(availableSize)) || !first.IsVisible || !second.IsVisible || down || !SecondAtEnd
            ? Along(first.DesiredSize) + Gap + Along(second.DesiredSize) : Along(availableSize);
        return down ? new Size(across, along) : new Size(along, across);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double a = Along(first.DesiredSize);
        double b = Along(second.DesiredSize);
        first.Arrange(down ? new Rect(0, 0, finalSize.Width, a) : new Rect(0, 0, a, finalSize.Height));
        double at = down || !SecondAtEnd ? a + Gap : Math.Max(a + Gap, finalSize.Width - b);
        second.Arrange(down ? new Rect(0, at, finalSize.Width, b) : new Rect(at, 0, b, finalSize.Height));
        return finalSize;
    }
}
