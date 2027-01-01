using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>The window's frame: the side areas left and right of the editor, the bottom area under them (or, in the wide
/// layout, <see cref="IsWide"/>, between them, the sides running the whole height), each side split in two halves that
/// show one window each (<see cref="ToolPane"/>), and the windows named in one of two looks. By stripe
/// icons, a stripe of tool window buttons down each edge (<see cref="Stripe"/>) names and switches every window; by titled
/// tabs, no stripe stands: a place's windows, wherever each stands, are tabs along its foot while it shows one, and those
/// of a place showing none, hidden, are tabs along the frame's edge (<see cref="EdgeTabs"/>) that open them over the
/// editors (<see cref="Peek"/>). A window moves by a drag
/// (<see cref="DockDrag"/>) or by its header's Move to, floats in a <see cref="FloatWindow"/>, and the layout is captured
/// for the next start.</summary>
public sealed class DockHost : Grid
{
    internal const double StripeWidth = 40;

    /// <summary>The part of the frame's width, and of its height, the editor keeps however large the areas were kept (on
    /// a larger screen, say) or dragged, unless a window is maximised.</summary>
    private const double EditorShare = 0.25;

    private readonly List<ToolWindow> windows = [];
    private readonly Dictionary<ToolAnchor, ToolPane> panes = [];

    /// <summary>Which of each place's windows have their titled tabs in sight, at its foot or along the edge alike, so a
    /// place sent to the edge names there what its foot named.</summary>
    private readonly Dictionary<ToolAnchor, TabsInSight> sights = Enum.GetValues<ToolAnchor>().ToDictionary(anchor => anchor, _ => new TabsInSight());
    private readonly Stripe leftStripe;
    private readonly Stripe rightStripe;
    private readonly EdgeTabs leftEdge;
    private readonly EdgeTabs rightEdge;
    private readonly EdgeTabs bottomEdge;

    /// <summary>The window opened over the editors from its edge tab, while one is (<see cref="Peek"/>), and the frame it
    /// stands in there.</summary>
    private ToolWindow? peeked;

    private readonly ToolPane peekPane;
    private readonly Border peekFrame = new() { Classes = { StyleClasses.ToolPeek }, ZIndex = 1, IsVisible = false };

    /// <summary>The edge of the window over the editors toward them, which a drag resizes it by (<see cref="ResizePeek"/>),
    /// and where a drag of it began: the pointer's place and the size it had.</summary>
    private readonly Border peekGrip = new() { Classes = { StyleClasses.PeekGrip } };
    private (Point At, double Size)? gripFrom;
    private readonly Cursor acrossCursor = new(StandardCursorType.SizeWestEast);
    private readonly Cursor downCursor = new(StandardCursorType.SizeNorthSouth);

    /// <summary>The most the window over the editors may be across (or, from the foot, high), as last laid out.</summary>
    private double peekRoom;

    private readonly Grid leftArea = new() { RowDefinitions = new RowDefinitions("*,0,*") };
    private readonly Grid rightArea = new() { RowDefinitions = new RowDefinitions("*,0,*") };
    private readonly Grid bottomArea = new() { ColumnDefinitions = new ColumnDefinitions("*,0,*") };
    private readonly ContentControl center = new();
    private readonly HairlineDivider leftDivider;
    private readonly HairlineDivider rightDivider;
    private readonly HairlineDivider bottomDivider;
    private readonly Border leftSeam = new() { IsHitTestVisible = false, ZIndex = 1, IsVisible = false };
    private readonly Border rightSeam = new() { IsHitTestVisible = false, ZIndex = 1, IsVisible = false };
    private double leftWidth = DefaultLeft;
    private double rightWidth = DefaultRight;
    private double bottomHeight = DefaultBottom;

    /// <summary>The window lifted (<see cref="Lift"/>), and the share of the frame's height it stands at then.</summary>
    private ToolWindow? lifted;
    private const double LiftedShare = 0.5;

    /// <summary>The areas' sizes in the layout the IDE starts with.</summary>
    private const double DefaultLeft = 300;

    private const double DefaultRight = 300;
    private const double DefaultBottom = 280;

    /// <summary>Each window's place as it was added, which Restore Default Layout puts it back in unless the theme places it.</summary>
    private readonly Dictionary<string, DockedWindow> firstPlaces = [];

    /// <summary>The theme's default layout, over <see cref="firstPlaces"/>; null for Passenger's own.</summary>
    private ThemeLayout? themed;

    /// <summary>Whether that default is the chosen theme's, as last told (<see cref="UseDefault"/>); until it is, all a window
    /// is given is the person's own.</summary>
    private bool settled = true;

    /// <summary>The sizes the areas were last given, fitted to the frame: a definition no longer its size was dragged.</summary>
    private (double Left, double Right, double Bottom) given;

    private readonly Dictionary<ToolWindow, FloatWindow> floats = [];

    /// <summary>The places a layout applied gave windows this build does not have (a later build's), kept for the next.</summary>
    private Dictionary<string, DockedWindow> others = [];
    private (ToolWindow Window, double Left, double Right, double Bottom)? maximized;
    private List<ToolWindow>? hiddenAll;

    /// <summary>The windows Hide Side Windows hid, which it shows again (<see cref="ToggleHideSides"/>).</summary>
    private List<ToolWindow>? hiddenSides;

    /// <summary>The IDE's window the frame is in, once it is.</summary>
    private Window? host;

    private readonly DockDrag drag;

    private bool titledTabs;
    private bool closesOffStripe;

    /// <summary>Whether a tool window is being dragged (<see cref="Dragging"/>).</summary>
    private bool dragged;

    /// <summary>When the side areas run the frame's whole height (<see cref="Wide"/>).</summary>
    private WideLayout wideLayout;

    /// <summary>Whether the side areas run the frame's whole height as it stands (<see cref="IsWide"/>).</summary>
    private bool wide;

    /// <summary>The areas' sizes in the layout not standing, kept for when it comes back; while the wide layout does not
    /// stand, null where it never has, so it takes the other's sizes as it first comes.</summary>
    private (double Left, double Right, double Bottom)? apart;

    /// <summary>The window's width over its height past which it takes the wide layout by itself, and under which it goes
    /// back: a 16:9 or 16:10 screen's window stays under 2 whatever bars it is maximised under, and a 21:9 ultrawide
    /// screen's is 2.3 or more, so neither stands near an edge a resize would flip it at, nor does half an ultrawide.</summary>
    public const double WideFrom = 2.2;

    public const double WideUntil = 2;

    public DockHost()
    {
        ColumnDefinitions = new ColumnDefinitions(string.Create(CultureInfo.InvariantCulture, $"{StripeWidth},0,0,*,0,0,{StripeWidth}"));
        RowDefinitions = new RowDefinitions("*,0,0,0");
        leftStripe = new Stripe(this, ToolAnchor.LeftTop, ToolAnchor.LeftBottom, ToolAnchor.BottomLeft);
        rightStripe = new Stripe(this, ToolAnchor.RightTop, ToolAnchor.RightBottom, ToolAnchor.BottomRight);
        Place(leftStripe, 0, 0, rowSpan: 4);
        Place(rightStripe, 0, 6, rowSpan: 4);
        leftEdge = new EdgeTabs(this, ToolAnchor.LeftTop, ToolAnchor.LeftBottom, down: true, DockingWords.LeftEdge);
        rightEdge = new EdgeTabs(this, ToolAnchor.RightTop, ToolAnchor.RightBottom, down: true, DockingWords.RightEdge);
        bottomEdge = new EdgeTabs(this, ToolAnchor.BottomLeft, ToolAnchor.BottomRight, down: false, DockingWords.BottomEdge);
        Place(leftEdge, 0, 0, rowSpan: 4);
        Place(rightEdge, 0, 6, rowSpan: 4);
        Place(bottomEdge, 3, 1, columnSpan: 5);
        leftDivider = Divider(GridResizeDirection.Columns, leftArea);
        rightDivider = Divider(GridResizeDirection.Columns, rightArea);
        bottomDivider = Divider(GridResizeDirection.Rows, bottomArea);
        Place(leftArea, 0, 1);
        Place(leftDivider, 0, 2);
        Place(center, 0, 3);
        Place(rightDivider, 0, 4);
        Place(rightArea, 0, 5);
        Place(bottomDivider, 1, 1, columnSpan: 5);
        Place(bottomArea, 2, 1, columnSpan: 5);
        // The bottom area meets a side area of the same ground, so a seam marks that edge.
        Place(leftSeam, 1, 1);
        Place(rightSeam, 1, 5);
        foreach (Border seam in (Border[])[leftSeam, rightSeam])
        {
            seam.Bind(Border.BackgroundProperty, seam.GetResourceObservable(TokenKeys.Divider));
        }
        foreach (ToolAnchor anchor in Enum.GetValues<ToolAnchor>())
        {
            ToolPane pane = new(this, Across(anchor) is { } other ? new HiddenPlace(this, other, down: false, PlacementMode.TopEdgeAlignedRight) : null);
            panes[anchor] = pane;
            // A size the splitter's keys changed is kept first, as a resize keeps it.
            pane.LeastChanged += (_, _) =>
            {
                Remember();
                Fit();
            };
            pane.HeightsChanged += (_, _) =>
            {
                Remember();
                Fit();
                SplitSide(leftArea);
                SplitSide(rightArea);
            };
            (Grid area, int slot) = Area(anchor);
            if (area == bottomArea)
            {
                Grid.SetColumn(pane, slot);
            }
            else
            {
                Grid.SetRow(pane, slot);
            }
            if (area == bottomArea)
            {
                Grid.SetColumn(pane.Edge, slot);
            }
            else
            {
                Grid.SetRow(pane.Edge, slot);
            }
            area.Children.Add(pane);
            area.Children.Add(pane.Edge);
        }
        foreach (Grid side in (Grid[])[leftArea, rightArea])
        {
            HairlineDivider halves = new(GridResizeDirection.Rows) { [Grid.RowProperty] = 1, BetweenPanels = true };
            halves.Splitter.DragCompleted += (_, _) =>
            {
                SplitSide(side);
                TookArea(side);
            };
            side.Children.Add(halves);
            // Its halves are shared by its height.
            side.SizeChanged += (_, _) => SplitSide(side);
        }
        bottomArea.Children.Add(new HairlineDivider(GridResizeDirection.Columns) { [Grid.ColumnProperty] = 1, BetweenPanels = true });
        peekPane = new ToolPane(this) { Peeking = true };
        peekPane.LeastChanged += (_, _) => Fit();
        peekFrame.Child = new Panel { Children = { peekPane, peekPane.Edge, peekGrip } };
        peekGrip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(peekGrip).Properties.IsLeftButtonPressed && peeked is { } over)
            {
                gripFrom = (e.GetPosition(this), over.Anchor is ToolAnchor.BottomLeft or ToolAnchor.BottomRight ? peekFrame.Bounds.Height : peekFrame.Bounds.Width);
                e.Pointer.Capture(peekGrip);
                e.Handled = true;
                (Point At, double Size) from = gripFrom.Value;
                HeldDrag.Begin(this, () =>
                {
                    ResizePeek(from, from.At);
                    gripFrom = null;
                });
            }
        };
        peekGrip.PointerMoved += (_, e) =>
        {
            if (gripFrom is { } from)
            {
                ResizePeek(from, e.GetPosition(this));
            }
        };
        peekGrip.PointerReleased += (_, e) =>
        {
            if (gripFrom is not null)
            {
                gripFrom = null;
                e.Pointer.Capture(null);
                Tell();
            }
        };
        Place(peekFrame, 0, 1, rowSpan: 3, columnSpan: 5);
        drag = new(this, leftStripe, rightStripe, leftEdge, rightEdge);
        Drag = drag.Gesture;
        Drag.DraggingChanged += (_, e) => Dragging(e.Dragging);
        Place(drag.Overlay, 0, 0, rowSpan: 4, columnSpan: 7);
        Layout();
        AttachedToVisualTree += (_, _) => FollowHost();
        // A press anywhere in the frame but the window over the editors and the edges' tabs puts it away; one in it keeps it.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (peeked is not null && e.Source is Visual pressed && !KeepsPeek(pressed))
            {
                Hide(peeked.Id);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>The breadth between two of the frame's places, and between them and the editors: the theme's room, or a
    /// divider's line.</summary>
    private double Between => Panels.Between(this);

    /// <summary>The room round the places the theme gives, at an edge where nothing else stands: none where they meet.</summary>
    private double Around => Panels.GetGap(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Panels.GapProperty)
        {
            Classes.Set(StyleClasses.Apart, Around > 0);
            Layout();
        }
    }

    private static bool Within(Visual visual, params Visual[] parts) => parts.Any(part => part == visual || part.IsVisualAncestorOf(visual));

    /// <summary>Whether a part of the frame is the window over the editors or names a place showing none (an edge's tabs, or
    /// those at the end of the bottom area's other place's foot), where a press or the keys keep that window.</summary>
    private bool KeepsPeek(Visual visual) =>
        Within(visual, peekFrame, leftEdge, rightEdge, bottomEdge) || panes.Values.Any(pane => pane.Beside is { } beside && Within(visual, beside.Row));

    /// <summary>The bottom area's other place, whose tabs a bottom place's foot names while that place shows none; null for
    /// a side's place.</summary>
    private static ToolAnchor? Across(ToolAnchor anchor) => anchor switch
    {
        ToolAnchor.BottomLeft => ToolAnchor.BottomRight,
        ToolAnchor.BottomRight => ToolAnchor.BottomLeft,
        _ => null,
    };

    /// <summary>The IDE's window's close: its floating and windowed tool windows go with it, quietly, each kept shown where
    /// it stood by the layout kept as it closed.</summary>
    private void FollowHost()
    {
        if (host is null && TopLevel.GetTopLevel(this) is Window window)
        {
            host = window;
            host.Closed += (_, _) => CloseFloats();
            // The keys gone anywhere in the IDE's window but the window over the editors and the edges' tabs put it away.
            host.AddHandler(GotFocusEvent, (_, e) =>
            {
                if (peeked is not null && e.Source is Visual focused && !KeepsPeek(focused))
                {
                    Hide(peeked.Id);
                }
            }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        }
    }

    /// <summary>A window dragged by its stripe button or its header.</summary>
    internal DragGesture<ToolWindow> Drag { get; }

    /// <summary>The left stripe's width as laid out, or the left edge's under titled tabs: only the theme's room round the
    /// panels while it is folded away.</summary>
    internal double LeftStripeWidth => ColumnDefinitions[0].ActualWidth;

    /// <summary>The right stripe's width as laid out, or the right edge's under titled tabs: only the theme's room round the
    /// panels while it is folded away.</summary>
    internal double RightStripeWidth => ColumnDefinitions[6].ActualWidth;

    /// <summary>A tool window dragged (by its stripe icon, its header, its titled tab, its edge tab or its editor tab), or
    /// let go: while it is, every stripe shows under stripe icons, as each is a place to drop it.</summary>
    internal void Dragging(bool dragging)
    {
        if (dragging != dragged)
        {
            dragged = dragging;
            FoldStripes();
            Fit();
        }
    }

    /// <summary>The editor area, between the side areas and above the bottom one.</summary>
    public Control? Center
    {
        get => center.Content as Control;
        set => center.Content = value;
    }

    public IReadOnlyList<ToolWindow> Windows => windows;

    /// <summary>Whether the windows are named by titled tabs, a place's along its foot while it shows one and a hidden
    /// one's along the frame's edge while it shows none, no stripe standing; else by stripe icons alone.</summary>
    public bool TitledTabs
    {
        get => titledTabs;
        set
        {
            if (value != titledTabs)
            {
                titledTabs = value;
                foreach (ToolAnchor anchor in Enum.GetValues<ToolAnchor>())
                {
                    Reorder(anchor);
                }
                Layout();
            }
        }
    }

    /// <summary>Whether a window closed by its × leaves its stripe (or its edge, and its place's tabs) until it is opened
    /// again, rather than keeping its icon or its tab as a hidden window does. It governs only ×: a window off its stripe, however it went, stays
    /// off until it is opened or checked on its stripe's checklist again.</summary>
    public bool ClosesOffStripe
    {
        get => closesOffStripe;
        set
        {
            if (value != closesOffStripe)
            {
                closesOffStripe = value;
                Layout();
            }
        }
    }

    /// <summary>Where a window shown as an editor tab (<see cref="ToolMode.Editor"/>) goes: Show opens its tab among the
    /// editors, given the keys when brought forward, and Close closes it; its tab closed there tells
    /// <see cref="EditorTabClosed"/>.</summary>
    public (Action<ToolWindow, bool> Show, Action<ToolWindow> Close)? EditorTabs { get; set; }

    /// <summary>A window as its editor tab shows it, under its header (its title, its own tools, Options) with Dock in
    /// Hide's place, which puts it back in its place; the tab's own × closes it.</summary>
    public Control InEditorTab(ToolWindow window) => new ToolPane(this) { InEditor = window };

    /// <summary>A window's editor tab closed among the editors: the window is hidden, its icon kept. One closed as the window
    /// stopped serving the folder stays shown in its layout, to come back.</summary>
    public void EditorTabClosed(ToolWindow window)
    {
        if (window is { Mode: ToolMode.Editor, IsShown: true, IsOnStripe: true })
        {
            window.IsShown = false;
            PassActive(window);
            Layout();
            Tell();
        }
    }

    /// <summary>The place a window dragged at a point on the screen would dock in, lit in the frame's overlay; null where
    /// it would dock nowhere.</summary>
    public DropZone? ZoneFor(ToolWindow window, PixelPoint at) => drag.ZoneFor(window, this.PointToClient(at));

    /// <summary>Docks a window where it was let go, at a point on the screen, as a drag of its icon docks it.</summary>
    public void DropAt(ToolWindow window, PixelPoint at) => drag.Drop(window, this.PointToClient(at));

    /// <summary>The tool windows' own windows, those that float among them.</summary>
    public IEnumerable<Window> OwnWindows => floats.Values;

    /// <summary>The editor area's place in the frame, where a window dropped goes into an editor tab.</summary>
    internal Rect EditorBounds => center.Bounds;

    /// <summary>The windows the stripes, the places' tabs and the edges name: those serving the open folder but those closed
    /// off them.</summary>
    private List<ToolWindow> OnStripes => [.. windows.Where(w => w.IsOnStripe)];

    /// <summary>The windows that serve the open folder (<see cref="ToolWindow.Unserved"/>), which alone More Tool Windows lists,
    /// and which alone are shown, peeked or brought.</summary>
    internal IEnumerable<ToolWindow> Served => windows.Where(w => w.Unserved is null);

    /// <summary>Why a window serves nothing in the open folder (<see cref="ToolWindow.Unserved"/>), null where it serves it:
    /// asked of each window as it is added, and of all again at <see cref="Serve"/>.</summary>
    public Func<ToolWindow, Words?>? WhyUnserved { get; set; }

    /// <summary>What the open folder holds and has running, for which a window waiting for its first use may stand already
    /// (<see cref="ToolWindowComes.Holds"/>), asked with <see cref="WhyUnserved"/>.</summary>
    public Func<FolderHolds>? Holds { get; set; }

    private bool IsHeld(ToolWindow window) => ((Holds?.Invoke() ?? FolderHolds.None) & window.Comes.Holds) != FolderHolds.None;

    /// <summary>The window left its folder: each tool window that keeps what it found there lets go of it
    /// (<see cref="ToolWindow.Leaves"/>).</summary>
    public void LeaveFolder()
    {
        foreach (ToolWindow window in windows)
        {
            window.Leaves.Leave();
        }
    }

    /// <summary>What windows wait for was begun by the person (<see cref="ToolWindowComes"/>): each comes to its stripe where
    /// the layout has it, hidden, the keys left where they are, and stays until they close it; one they closed stays off.</summary>
    public void Used(ToolWindowComes with)
    {
        List<ToolWindow> came = [.. Served.Where(w => w.Comes == with && w is { Waits: true, Held: false })];
        if (came.Count == 0)
        {
            return;
        }
        foreach (ToolWindow window in came)
        {
            window.KeptClosed = false;
        }
        Layout();
        Tell();
    }

    /// <summary>Asks each window again whether it serves the open folder (<see cref="WhyUnserved"/>), or stands for what it
    /// holds (<see cref="Holds"/>): one that stops leaves the stripes, its place, its tabs and its edge, put away from over the editors, its own window or editor tab closed
    /// quietly, shown or not as its layout keeps it; one that serves again comes back where it stood.</summary>
    public void Serve()
    {
        bool changed = false;
        foreach (ToolWindow window in windows)
        {
            Words? why = WhyUnserved?.Invoke(window);
            bool held = IsHeld(window);
            if (why == window.Unserved && held == window.Held)
            {
                continue;
            }
            (bool served, bool stood) = (window.Unserved is null, window.IsOnStripe);
            (window.Unserved, window.Held) = (why, held);
            bool stands = window.IsOnStripe;
            changed |= stands != stood || served != why is null;
            if (stands == stood || !window.IsShown)
            {
                continue;
            }
            if (!stands)
            {
                if (peeked == window)
                {
                    // Over the editors it is in no kept layout: it goes as Hide puts it away.
                    window.IsShown = false;
                    PeekAt(null);
                }
                if (maximized?.Window == window)
                {
                    Restore();
                }
                TakeOutOfItsOwnPlace(window);
                if (Active == window)
                {
                    Active = OnStripes.FirstOrDefault(w => w.IsShown);
                }
            }
            else if (window.Mode == ToolMode.Editor)
            {
                EditorTabs?.Show(window, false);
            }
            else if (window.Mode != ToolMode.Docked && TopLevel.GetTopLevel(this) is not null)
            {
                Float(window, forward: false);
            }
        }
        if (changed)
        {
            Layout();
        }
    }

    /// <summary>The window shown last, which Shift+Escape hides.</summary>
    public ToolWindow? Active { get; private set; }

    /// <summary>The window whose view last took the keys, shown or not, which Jump to Last Tool Window gives them again.</summary>
    public ToolWindow? LastWithKeys { get; private set; }

    /// <summary>A window header's options menu while it is open.</summary>
    public MenuFlyout? OpenOptions { get; internal set; }

    /// <summary>A window was moved, shown, hidden or resized: the layout to keep has changed.</summary>
    public event EventHandler? LayoutChanged;

    /// <summary>Tells that the layout changed, and marks each window opened, hidden, closed or put back on its stripe since it
    /// was last told as the person's own (<see cref="ToolWindow.OpenedByHand"/>, <see cref="ToolWindow.ClosedByHand"/>) where
    /// it is no longer as the default has it, so no later default opens or closes it again.</summary>
    private void Tell()
    {
        DockLayout? over = null;
        foreach (ToolWindow window in windows)
        {
            (bool shown, bool closed) = (Stays(window), ClosedToKeep(window));
            if (window.Told is var told && told == (shown, closed))
            {
                continue;
            }
            DockedWindow standard = (over ??= Default()).Windows[window.Id];
            window.OpenedByHand = told.Shown == shown ? window.OpenedByHand : !settled || shown != standard.Shown;
            window.ClosedByHand = told.Closed == closed ? window.ClosedByHand : !settled || closed != standard.Closed || (closed && window.Comes.Waits);
            window.Told = (shown, closed);
        }
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Whether a window is closed in the layout as the person has it: as it was before it came by itself.</summary>
    private static bool ClosedToKeep(ToolWindow window) => window.Visit?.WasClosed == true || window.KeptClosed;

    /// <summary>Whether a window is open in the layout as the person has it: shown in its place, not over the editors nor come by
    /// itself (<see cref="Come"/>), or standing back for one that did.</summary>
    private bool Stays(ToolWindow window) => window.IsShown ? window != peeked && window.Visit is null : windows.Any(w => w.Visit?.InPlaceOf == window);

    /// <summary>Marks a window just moved, or given another View Mode, as put there by hand
    /// (<see cref="ToolWindow.PlacedByHand"/>), but where the default puts it there itself.</summary>
    private void Placed(ToolWindow window) =>
        window.PlacedByHand = !settled || Default().Windows[window.Id] is var standard && (window.Anchor, window.Order, window.Mode) != (standard.Anchor, standard.Order, standard.Mode);

    /// <summary>A floating or windowed tool window's own window opened, before it shows: what the IDE puts in each of its
    /// windows (its keys, its popups) goes into it.</summary>
    public event EventHandler<Window>? WindowOpened;

    /// <summary>The window of an id (<see cref="ToolWindowIds"/>); an id no window has is the caller's mistake, and throws.</summary>
    public ToolWindow this[[IdentifierOf(typeof(ToolWindowIds))] string id] => Find(id) ?? throw new ArgumentException($"No tool window has the id '{id}'", nameof(id));

    /// <summary>The window of an id, or null: a kept layout may name one this build has not.</summary>
    private ToolWindow? Find(string id) => windows.FirstOrDefault(w => w.Id == id);

    /// <summary>The window's actions, which each tool window's show action joins as it is added, and whose keymap gives
    /// the stripe buttons' tips.</summary>
    public ActionRegistry? Actions { get; set; }

    /// <summary>Asks for one of the window's actions where it runs, saying why one cannot: a pane's header buttons'.</summary>
    public Func<string, ActionContext, bool>? Request { get; set; }

    public void Add(ToolWindow window)
    {
        window.GotKeys += (_, _) => LastWithKeys = window;
        window.Unserved = WhyUnserved?.Invoke(window);
        window.KeptClosed = window.Comes.Waits;
        window.Held = IsHeld(window);
        window.Told = (false, window.KeptClosed);
        windows.Add(window);
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ToolWindow.Half))
            {
                SplitSide(leftArea);
                SplitSide(rightArea);
            }
        };
        firstPlaces[window.Id] = new DockedWindow(window.Anchor, 0, window.OpenAtFirst) { Mode = window.Mode, Closed = window.KeptClosed };
        OrderFirst(window.Anchor);
        foreach (ToolWindow each in windows.Where(w => w.Anchor == window.Anchor))
        {
            each.Order = firstPlaces[each.Id].Order;
        }
        if (window.ShowAction(this) is { } shows)
        {
            Actions?.Add(shows);
        }
        Layout();
        if (window.OpenAtFirst)
        {
            Show(window.Id);
        }
        foreach (ToolWindow added in windows)
        {
            // Opened as it starts, by no one's hand.
            (added.PlacedByHand, added.OpenedByHand, added.ClosedByHand) = (null, null, null);
        }
    }

    /// <summary>Gives a place's windows their first order, in which one that comes or goes moves none that is always there
    /// (<see cref="ToolWindow.IsAlwaysThere"/>): the bottom area's, which stand on their stripe's foot, have the others before
    /// them, those of a program debugged first of all, as they come and go most; a side's, and every place's titled tabs,
    /// which run from their start, have them after.</summary>
    private void OrderFirst(ToolAnchor anchor)
    {
        bool onFoot = !titledTabs && anchor is (ToolAnchor.BottomLeft or ToolAnchor.BottomRight);
        int order = 0;
        foreach (ToolWindow window in windows.Where(w => firstPlaces[w.Id].Anchor == anchor)
            .OrderBy(w => w.IsAlwaysThere == onFoot ? 1 : 0).ThenBy(w => onFoot && w.Comes == ToolWindowComes.WithDebugging ? 0 : 1).ToList())
        {
            firstPlaces[window.Id] = firstPlaces[window.Id] with { Order = order++ };
        }
    }

    /// <summary>Gives a place's windows the first order its look has (<see cref="OrderFirst"/>), where they stand in the one before
    /// it: one the person put elsewhere, or an earlier version's layout, keeps every order there.</summary>
    private void Reorder(ToolAnchor anchor)
    {
        Dictionary<string, DockedWindow> before = Default().Windows;
        OrderFirst(anchor);
        ToolWindow[] there = [.. windows.Where(w => w.Anchor == anchor)];
        if (there.All(w => w.PlacedByHand != true && before[w.Id].Anchor == anchor && before[w.Id].Order == w.Order))
        {
            Dictionary<string, DockedWindow> now = Default().Windows;
            foreach (ToolWindow window in there)
            {
                window.Order = now[window.Id].Order;
            }
        }
    }

    /// <summary>Restore Default Layout: every window back in its default place (<see cref="Default"/>), docked (or among the
    /// editors where the theme has it), open only if the default opens it, and the areas at their default sizes, halves
    /// shared by what they show, every drag between them forgotten, each window's own kept ones too.</summary>
    public void RestoreDefault()
    {
        halvedBy.Clear();
        foreach (ToolWindow window in windows)
        {
            window.ForgetHalves();
        }
        bottomArea.ColumnDefinitions[0].Width = bottomArea.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
        Apply(Default());
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The default layout: the theme's (<see cref="UseDefault"/>) laid over each window's place as it was added, its
    /// windows first at each place it names, those it puts among the editors as editor tabs, one docked open in each place.
    /// Closed are the ones that wait for their first use (<see cref="ToolWindowComes"/>), and under titled tabs all others, but
    /// for those the theme names or opens.</summary>
    public DockLayout Default()
    {
        Dictionary<string, DockedWindow> places = new(firstPlaces);
        if (themed is { } theme)
        {
            bool namedAlone = theme.ToolWindows == ToolWindowLook.TitledTabs;
            foreach (ToolAnchor anchor in Enum.GetValues<ToolAnchor>())
            {
                IEnumerable<string> placed = theme.Places.Where(p => p.Anchor == anchor && firstPlaces.ContainsKey(p.Id)).Select(p => p.Id);
                IEnumerable<string> rest = firstPlaces.Where(p => p.Value.Anchor == anchor && !theme.Places.Any(t => t.Id == p.Key)).OrderBy(p => p.Value.Order).Select(p => p.Key);
                int order = 0;
                foreach (string id in placed.Concat(rest))
                {
                    bool shown = theme.Open is { } open ? open.Contains(id) : firstPlaces[id].Shown;
                    places[id] = new DockedWindow(anchor, order++, shown)
                    {
                        Mode = firstPlaces[id].Mode,
                        Closed = (namedAlone || firstPlaces[id].Closed) && !shown && !theme.Places.Any(t => t.Id == id) && !theme.InEditor.Contains(id),
                    };
                }
            }
            foreach (string id in theme.InEditor.Where(firstPlaces.ContainsKey))
            {
                places[id] = places[id] with { Mode = ToolMode.Editor };
            }
        }
        foreach (IGrouping<ToolAnchor, KeyValuePair<string, DockedWindow>> place in places.Where(p => p.Value is { Shown: true, Mode: ToolMode.Docked }).GroupBy(p => p.Value.Anchor).ToList())
        {
            foreach (KeyValuePair<string, DockedWindow> extra in place.OrderBy(p => p.Value.Order).Skip(1))
            {
                places[extra.Key] = extra.Value with { Shown = false };
            }
        }
        return new DockLayout
        {
            Windows = places.ToDictionary(p => p.Key, p => p.Value with { Came = false, PlacedByHand = false, OpenedByHand = false, ClosedByHand = false }),
            LeftWidth = themed?.LeftWidth ?? DefaultLeft,
            RightWidth = themed?.RightWidth ?? DefaultRight,
            BottomHeight = themed?.BottomHeight ?? DefaultBottom,
        };
    }

    /// <summary>Takes a theme's layout as the default (null for Passenger's own), a change the layout kept follows window by
    /// window (<see cref="Follow"/>). While the chosen theme is not there to say its own (<paramref name="known"/>), the
    /// default stands as it was.</summary>
    public void UseDefault(ThemeLayout? layout, bool known)
    {
        settled = known;
        if (!known)
        {
            return;
        }
        if (!ReferenceEquals(layout, themed))
        {
            Follow(layout);
        }
        // An earlier version kept no word of what was put by hand: what stands elsewhere than this default has it was.
        DockLayout over = Default();
        foreach (ToolWindow window in windows)
        {
            DockedWindow standard = over.Windows[window.Id];
            window.PlacedByHand ??= (window.Anchor, window.Mode) != (standard.Anchor, standard.Mode);
            window.OpenedByHand ??= window.Told.Shown != standard.Shown;
            window.ClosedByHand ??= window.Told.Closed != standard.Closed;
        }
    }

    /// <summary>Lays another default under what the person arranged, which stays as they left it: a window no one moved goes
    /// where it puts it, one no one opened or hid opens as it says, and an area still at the size the default before gave it
    /// takes its size; one serving nothing in the folder keeps its place. Where they arranged nothing it is laid whole, as
    /// Restore Default Layout lays it.</summary>
    private void Follow(ThemeLayout? layout)
    {
        DockLayout before = Default();
        bool unarranged = Stands(before) && windows.All(w => w.PlacedByHand != true && w.OpenedByHand != true && w.ClosedByHand != true);
        themed = layout;
        if (unarranged)
        {
            RestoreDefault();
            return;
        }
        DockLayout now = Capture();
        string[] visiting = [.. windows.Where(w => w.Visit is not null).Select(w => w.Id)];
        DockLayout after = Default();
        Dictionary<string, DockedWindow> placed = new(now.Windows);
        // Only the windows serving the folder take the new default; the others keep their places for when they serve.
        foreach (ToolWindow window in Served)
        {
            DockedWindow standing = now.Windows[window.Id];
            DockedWindow next = after.Windows[window.Id];
            // Closed as the default before closed it, it closes or opens as the new one says, unless it shows.
            bool closed = window.ClosedByHand == false && !standing.Shown ? next.Closed : standing.Closed;
            placed[window.Id] = standing with
            {
                Anchor = window.PlacedByHand == false ? next.Anchor : standing.Anchor,
                Mode = window.PlacedByHand == false ? next.Mode : standing.Mode,
                Closed = closed,
                // Taken off by the default itself, it waits for its next use.
                Came = standing.Came == true && !(closed && !standing.Closed),
                // One closed yet shown stands for what the folder holds.
                Shown = (!closed || standing is { Closed: true, Shown: true }) && (window.OpenedByHand == false ? next.Shown : standing.Shown),
            };
        }
        foreach (IGrouping<ToolAnchor, ToolWindow> place in windows.GroupBy(w => placed[w.Id].Anchor))
        {
            // Those that follow stand as the new default has them; each that stays goes back in among them where it stood.
            List<ToolWindow> there = [.. place.Where(Follows).OrderBy(w => after.Windows[w.Id].Order)];
            foreach (ToolWindow stays in place.Where(w => !Follows(w)).OrderBy(w => w.Order))
            {
                there.Insert(Math.Min(stays.Order, there.Count), stays);
            }
            for (int i = 0; i < there.Count; i++)
            {
                placed[there[i].Id] = placed[there[i].Id] with { Order = i };
            }
        }
        // A place the new default and the person both open a window in shows the person's.
        foreach (IGrouping<ToolAnchor, string> place in placed.Where(p => p.Value is { Shown: true, Mode: ToolMode.Docked } && Find(p.Key) is not null)
            .GroupBy(p => p.Value.Anchor, p => p.Key).Where(g => g.Count() > 1).ToList())
        {
            string kept = place.FirstOrDefault(id => this[id] is { OpenedByHand: not false, Unserved: null }) ?? place.OrderBy(id => Find(id)!.Unserved is null ? 0 : 1).ThenBy(id => placed[id].Order).First();
            foreach (string other in place.Where(id => id != kept))
            {
                placed[other] = placed[other] with { Shown = false };
            }
        }
        Apply(new DockLayout
        {
            Windows = placed,
            LeftWidth = now.LeftWidth == before.LeftWidth ? after.LeftWidth : now.LeftWidth,
            RightWidth = now.RightWidth == before.RightWidth ? after.RightWidth : now.RightWidth,
            BottomHeight = now.BottomHeight == before.BottomHeight ? after.BottomHeight : now.BottomHeight,
            Wide = now.Wide is { } wideNow ? new AreaSizes(
                wideNow.LeftWidth == WideOf(before).LeftWidth ? WideOf(after).LeftWidth : wideNow.LeftWidth,
                wideNow.RightWidth == WideOf(before).RightWidth ? WideOf(after).RightWidth : wideNow.RightWidth,
                wideNow.BottomHeight == WideOf(before).BottomHeight ? WideOf(after).BottomHeight : wideNow.BottomHeight) : null,
        });
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        foreach (string id in visiting)
        {
            Come(id);
        }

        static bool Follows(ToolWindow window) => window is { PlacedByHand: false, Unserved: null };
    }

    /// <summary>A layout's sizes in the wide layout: its own, else those it keeps for the other.</summary>
    private static AreaSizes WideOf(DockLayout layout) => layout.Wide ?? new AreaSizes(layout.LeftWidth, layout.RightWidth, layout.BottomHeight);

    /// <summary>Whether every window stands docked where a layout puts it, open as it says, the areas at its sizes in both
    /// layouts.</summary>
    private bool Stands(DockLayout layout)
    {
        DockLayout now = Capture();
        return now.LeftWidth == layout.LeftWidth && now.RightWidth == layout.RightWidth && now.BottomHeight == layout.BottomHeight && WideOf(now) == WideOf(layout)
            && windows.All(w => layout.Windows.TryGetValue(w.Id, out DockedWindow? placed) && now.Windows[w.Id] is { } standing
                && (standing.Anchor, standing.Order, standing.Shown, standing.Closed, standing.Mode) == (placed.Anchor, placed.Order, placed.Shown, placed.Closed, placed.Mode));
    }

    /// <summary>Shows a window in its place, hiding the one that was there, with the keys where it takes them as shown
    /// (<see cref="ToolWindow.TakesKeysAsShown"/>); for an attached agent's call, behind (<see cref="ShowBehind"/>).</summary>
    public void Show([IdentifierOf(typeof(ToolWindowIds))] string id) => Show(id, forward: !AgentAsks.Beside);

    /// <summary>Shows a window in its place as <see cref="Show(string)"/> does, but brings no window forward: a floating or
    /// windowed one already open stays where it is, and one opened comes without the keys (an agent's asking).</summary>
    public void ShowBehind([IdentifierOf(typeof(ToolWindowIds))] string id) => Show(id, forward: false);

    /// <summary>Shows a window as <see cref="Come(string)"/> does, but never in the place of one that is to stay in view
    /// (<see cref="PlaceBeside"/>).</summary>
    public void ComeBeside([IdentifierOf(typeof(ToolWindowIds))] string id, [IdentifierOf(typeof(ToolWindowIds))] params IReadOnlyList<string> stays)
    {
        PlaceBeside(id, stays);
        Come(id);
    }

    /// <summary>Has the bottom area stand at half the frame's height or more while a window docked there shows, as something
    /// came to it that wants the room (a recording's rows), until the person sizes the area: the size they gave it is kept,
    /// and comes back with the window hidden.</summary>
    public void Lift([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        lifted = this[id];
        Fit();
    }

    /// <summary>Moves a docked window out of a place where one that is to stay in view stands docked open, to the nearest
    /// place none of them holds (<see cref="Nearest"/>), one where no window stands open first; elsewhere it stays.</summary>
    public void PlaceBeside([IdentifierOf(typeof(ToolWindowIds))] string id, [IdentifierOf(typeof(ToolWindowIds))] params IReadOnlyList<string> stays)
    {
        ToolWindow window = this[id];
        if (window is not { Unserved: null, Mode: ToolMode.Docked })
        {
            return;
        }
        List<ToolWindow> kept = [.. stays.Select(s => this[s]).Where(w => w != window && w is { IsShown: true, IsOnStripe: true, Mode: ToolMode.Docked } && w != peeked)];
        if (kept.All(w => w.Anchor != window.Anchor))
        {
            return;
        }
        ToolAnchor[] places = [.. Nearest(window.Anchor).Where(place => kept.All(w => w.Anchor != place))];
        if (places.Length > 0)
        {
            Move(window, places.FirstOrDefault(place => !DockedOpen(place, window), places[0]));
        }
    }

    /// <summary>Shows a window for what it serves now (a program started under the debugger), as <see cref="Show(string)"/> does,
    /// but as a visit: it goes back once that is over (<see cref="Go"/>), unless the person did anything in it or with it by
    /// then, and no layout keeps it. One open already stays the person's.</summary>
    public void Come([IdentifierOf(typeof(ToolWindowIds))] string id) => Come(id, forward: !AgentAsks.Beside);

    private void Come(string id, bool forward)
    {
        ToolWindow window = this[id];
        ToolWindow? there = window.Mode is ToolMode.Docked
            ? windows.FirstOrDefault(w => w != window && w != peeked && w.Anchor == window.Anchor && w is { IsShown: true, Mode: ToolMode.Docked }) : null;
        coming = window.IsShown && window != peeked ? window.Visit : new ToolVisit(there?.Visit is { } before ? before.InPlaceOf : there, window is { KeptClosed: true, Waits: false });
        try
        {
            Show(id, forward);
        }
        finally
        {
            coming = null;
        }
    }

    /// <summary>The visit the show under way begins, or null.</summary>
    private ToolVisit? coming;

    /// <summary>A window that came by itself goes back, what it came for being over: hidden, the window whose place it took
    /// there again, and offered anew the next time (<see cref="Offer"/>). One the person opened, moved, sized or worked in
    /// stays.</summary>
    public void Go([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        ToolWindow window = this[id];
        if (window.Visit is not { } visit)
        {
            return;
        }
        window.Offered = false;
        if (visit.WasClosed)
        {
            window.KeptClosed = true;
        }
        if (window.Mode is ToolMode.Docked && visit.InPlaceOf is { IsOnStripe: true, Mode: ToolMode.Docked } back && back.Anchor == window.Anchor)
        {
            Show(back.Id, forward: false);
        }
        else
        {
            Hide(id);
        }
    }

    /// <summary>The person did something in a window that came by itself, or with it (a press, a key or a turn of the wheel in
    /// it, a drag of its edge): it is theirs from now.</summary>
    internal void Took(ToolWindow window)
    {
        if (window.Visit is not null && !AgentAsks.Inputting)
        {
            window.Visit = null;
            Tell();
        }
    }

    /// <summary>The person sized an area: the windows docked open in it are theirs (<see cref="Took"/>).</summary>
    private void TookArea(Grid area)
    {
        foreach (ToolWindow sized in windows.Where(w => w is { IsShown: true, Mode: ToolMode.Docked } && Area(w.Anchor).Area == area).ToList())
        {
            Took(sized);
        }
    }

    /// <summary>Shows a window behind, where the layout keeps it, as what it serves comes (a design's Toolbox and
    /// Properties, a running app's element chosen), as a visit (<see cref="Come"/>): hidden, closed or moved after, it stays as the person
    /// leaves it, and one closed off its stripe already stays closed, but for one the default layout closes, which joins its
    /// place's foot. A window docked open in its place stays: it goes to the nearest place where none is
    /// (<see cref="Nearest"/>), else waits to be offered again. Restore Default Layout offers it again.</summary>
    public void Offer([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        ToolWindow window = this[id];
        if (window.Offered || window.Unserved is not null)
        {
            return;
        }
        bool closed = window.IsClosed && Default().Windows.GetValueOrDefault(id) is not { Closed: true };
        if (window is { IsShown: false, Mode: ToolMode.Docked } && !closed && DockedOpen(window.Anchor, window))
        {
            ToolAnchor[] free = [.. Nearest(window.Anchor).Where(place => !DockedOpen(place, window))];
            if (free.Length == 0)
            {
                return;
            }
            Move(window, free[0]);
        }
        window.Offered = true;
        if (window is { IsShown: false } && !closed)
        {
            Come(id, forward: false);
            return;
        }
        Tell();
    }

    /// <summary>Whether a window other than one is docked open in a place.</summary>
    private bool DockedOpen(ToolAnchor anchor, ToolWindow other) =>
        OnStripes.Any(w => w != other && w.Anchor == anchor && w is { IsShown: true, Mode: ToolMode.Docked } && w != peeked);

    /// <summary>The places nearest one, in turn: itself, its area's other half, then the halves of the area beside it, the
    /// one that meets it first: a side's the bottom area's at that side, the bottom area's the side over it, its lower half
    /// first. The side across the editors is never among them.</summary>
    private static ToolAnchor[] Nearest(ToolAnchor anchor) => anchor switch
    {
        ToolAnchor.LeftTop => [ToolAnchor.LeftTop, ToolAnchor.LeftBottom, ToolAnchor.BottomLeft, ToolAnchor.BottomRight],
        ToolAnchor.LeftBottom => [ToolAnchor.LeftBottom, ToolAnchor.LeftTop, ToolAnchor.BottomLeft, ToolAnchor.BottomRight],
        ToolAnchor.RightTop => [ToolAnchor.RightTop, ToolAnchor.RightBottom, ToolAnchor.BottomRight, ToolAnchor.BottomLeft],
        ToolAnchor.RightBottom => [ToolAnchor.RightBottom, ToolAnchor.RightTop, ToolAnchor.BottomRight, ToolAnchor.BottomLeft],
        ToolAnchor.BottomLeft => [ToolAnchor.BottomLeft, ToolAnchor.BottomRight, ToolAnchor.LeftBottom, ToolAnchor.LeftTop],
        _ => [ToolAnchor.BottomRight, ToolAnchor.BottomLeft, ToolAnchor.RightBottom, ToolAnchor.RightTop],
    };

    private void Show(string id, bool forward)
    {
        ToolWindow window = this[id];
        // One serving nothing here has nothing to show, and the window in its place stays.
        if (window.Unserved is not null)
        {
            return;
        }
        // What an agent starts waits behind the window the person has the keys in, its own button the way to it.
        if (AgentAsks.Beside && window is { IsShown: false, Mode: ToolMode.Docked } && windows.Any(w => w != window && w.Anchor == window.Anchor && w.Mode == ToolMode.Docked && HasKeys(w)))
        {
            Stand(window);
            Layout();
            Tell();
            return;
        }
        Shown(window);
        Stand(window);
        if (peeked == window)
        {
            // Shown in its place, a window over the editors docks there.
            PeekAt(null);
        }
        bool left = false;
        if (window.Mode == ToolMode.Docked)
        {
            foreach (ToolWindow other in windows.Where(w => w.Anchor == window.Anchor && w != window && w.Mode == ToolMode.Docked))
            {
                left |= HasKeys(other);
                other.IsShown = false;
            }
        }
        window.IsShown = true;
        window.Visit = coming;
        Active = window;
        if (window.Mode == ToolMode.Editor)
        {
            EditorTabs?.Show(window, forward);
        }
        else if (window.Mode != ToolMode.Docked)
        {
            Float(window, forward);
        }
        Layout();
        Tell();
        if (forward && window.TakesKeysAsShown && !AgentAsks.Inputting)
        {
            // A view just put in its place joins the window as the window is laid out.
            UpdateLayout();
            window.TakeKeys();
        }
        else if (left)
        {
            KeysLeft?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Has a window the person shows or moves on its stripe from now on, but for one that stands for what the folder
    /// holds (<see cref="ToolWindowComes.OfFolder"/>), which the layout leaves waiting.</summary>
    private static void Stand(ToolWindow window)
    {
        if (window is not { Waits: true, Held: true, Comes.OfFolder: true })
        {
            window.KeptClosed = false;
        }
    }

    /// <summary>The keys were in a window that was hidden: whoever holds the file shown gives them to it, so what is typed next
    /// goes somewhere.</summary>
    public event EventHandler? KeysLeft;

    /// <summary>Whether a window shown has the keys: something in its view, or its header or tabs round it.</summary>
    private static bool HasKeys(ToolWindow window) => window is { IsShown: true, Made: { } view } && TopLevel.GetTopLevel(view)?.FocusManager?.GetFocusedElement() is Visual focused
        && (view == focused || (view.FindAncestorOfType<ToolPane>() ?? view).IsVisualAncestorOf(focused));

    /// <summary>Shows a window as a press on its button or its tab does: in its place (<see cref="Show(string)"/>), with the
    /// keys as its action gives them (<see cref="ToolWindow.TakeKeys"/>), which an agent's press leaves where they are.</summary>
    public void ShowPressed([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        Show(id);
        if (this[id].IsShown && !AgentAsks.Beside && !AgentAsks.Inputting)
        {
            UpdateLayout();
            this[id].TakeKeys();
        }
    }

    /// <summary>Shows a window behind as an agent asks for it by name, the agent told where it waits behind one the person has
    /// the keys in.</summary>
    internal void ShowForAgent([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        ShowBehind(id);
        AgentAsks.LeavesKeys(held: this[id] is { IsShown: false, Unserved: null });
    }

    /// <summary>Brings a window into view as the person asks for it (<see cref="Bring"/>) and gives it the keys
    /// (<see cref="ToolWindow.TakeKeys"/>); for an attached agent's call, only shows it behind, the keys left where they are.</summary>
    public void Activate([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        if (AgentAsks.Beside)
        {
            ShowForAgent(id);
            return;
        }
        if (this[id].Unserved is not null)
        {
            return;
        }
        Bring(id);
        // A view just put in its place joins the window as the window is laid out.
        UpdateLayout();
        this[id].TakeKeys();
    }

    /// <summary>Shows a window as the person asks for it (its keys, View | Tool Windows, Find Action): under titled tabs, a
    /// docked one whose place stands hidden opens over the editors (<see cref="Peek"/>), its place left hidden; else in its
    /// place, as <see cref="Show"/> does. For an attached agent's call, it is shown behind, never over the editors.</summary>
    public void Bring([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        if (PeeksAt(this[id]) && !AgentAsks.Beside)
        {
            Peek(id);
        }
        else
        {
            Show(id);
        }
    }

    /// <summary>Whether a window would open over the editors rather than in its place: titled tabs name the windows, it
    /// docks, and no window of its place stands open there.</summary>
    private bool PeeksAt(ToolWindow window) => titledTabs && window is { Mode: ToolMode.Docked, Unserved: null } && panes[window.Anchor].Window is null;

    /// <summary>Opens a window whose place stands hidden over the editors beside its edge, as large as its area, until the
    /// keys or a press go elsewhere in the IDE's window, Escape or Hide puts it away, or its edge tab is clicked again; its
    /// place stays hidden, and a click on its header's Dock, or any show in its place, docks it there. Where it would not
    /// (<see cref="PeeksAt"/>), or for an attached agent's call, which never takes the person's keys, it is shown as
    /// <see cref="Show"/> shows it; for an agent's input into the window, it comes without the keys.</summary>
    public void Peek([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        ToolWindow window = this[id];
        if (!PeeksAt(window) || AgentAsks.Beside)
        {
            Show(id);
            return;
        }
        PeekOver(window);
    }

    /// <summary>Opens a window over the editors, with the keys unless an agent's input opened it.</summary>
    private void PeekOver(ToolWindow window)
    {
        Shown(window);
        Stand(window);
        foreach (ToolWindow other in windows.Where(w => (w.Anchor == window.Anchor && w.Mode == ToolMode.Docked) || w == peeked).Where(w => w != window))
        {
            other.IsShown = false;
        }
        window.IsShown = true;
        PeekAt(window);
        Active = window;
        Layout();
        Tell();
        if (!AgentAsks.Inputting)
        {
            UpdateLayout();
            window.TakeKeys();
        }
    }

    /// <summary>The window open over the editors, if one is.</summary>
    public ToolWindow? Peeked => peeked;

    /// <summary>A window opened over the editors (true), or put away from there, hidden or docked (false): for the window to
    /// tell a screen reader.</summary>
    public event EventHandler<(ToolWindow Window, bool Over)>? PeekChanged;

    private void PeekAt(ToolWindow? window)
    {
        if (peeked == window)
        {
            return;
        }
        ToolWindow? was = peeked;
        peeked = window;
        gripFrom = null;
        if (was is not null)
        {
            PeekChanged?.Invoke(this, (was, false));
        }
        if (window is not null)
        {
            PeekChanged?.Invoke(this, (window, true));
        }
    }

    /// <summary>The window over the editors resized by a drag of its edge toward them, to <paramref name="at"/> from where
    /// the drag began: between its header's least and the editors' share, kept as its side's width (or the foot's height)
    /// for the next time it opens, over the editors or docked.</summary>
    private void ResizePeek((Point At, double Size) from, Point at)
    {
        if (peeked is not { } window)
        {
            return;
        }
        Vector moved = at - from.At;
        bool side = window.Anchor is not (ToolAnchor.BottomLeft or ToolAnchor.BottomRight);
        double wanted = window.Anchor switch
        {
            ToolAnchor.LeftTop or ToolAnchor.LeftBottom => from.Size + moved.X,
            ToolAnchor.RightTop or ToolAnchor.RightBottom => from.Size - moved.X,
            _ => from.Size - moved.Y,
        };
        double least = side ? PeekLeast(peekRoom) : ThemeFiles.LeastArea;
        double size = Math.Clamp(wanted, least, Math.Max(peekRoom, least));
        switch (window.Anchor)
        {
            case ToolAnchor.LeftTop or ToolAnchor.LeftBottom:
                leftWidth = size;
                break;
            case ToolAnchor.RightTop or ToolAnchor.RightBottom:
                rightWidth = size;
                break;
            default:
                bottomHeight = size;
                break;
        }
        Fit();
    }

    /// <summary>The edge whose tabs name the hidden windows of a side (a left or right place's) or of the foot (a bottom
    /// place's), while it shows; null while it has none, or the stripes name the windows.</summary>
    internal EdgeTabs? EdgeOf(ToolAnchor place) => place switch
    {
        ToolAnchor.LeftTop or ToolAnchor.LeftBottom => leftEdge,
        ToolAnchor.RightTop or ToolAnchor.RightBottom => rightEdge,
        _ => bottomEdge,
    } is { IsVisible: true } edge ? edge : null;

    /// <summary>An edge tab clicked: a docked window opens over the editors, or is put away where it is open there; one
    /// floating, windowed or among the editors opens where it stands.</summary>
    internal void EdgeTabClicked(ToolWindow window)
    {
        if (peeked == window)
        {
            Hide(window.Id);
        }
        else if (PeeksAt(window))
        {
            Peek(window.Id);
        }
        else
        {
            ShowPressed(window.Id);
        }
    }

    /// <summary>Closes a window: hidden as <see cref="Hide"/> hides it, and, while <see cref="ClosesOffStripe"/>, taken off its
    /// stripe and its place's tabs until it is opened again (its place kept for then), leaving its place to the tab beside
    /// it (<see cref="TabLeftShown"/>).</summary>
    public void Close([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        if (!closesOffStripe)
        {
            Hide(id);
            return;
        }
        ToolWindow? beside = TabLeftShown(this[id]);
        SetOnStripe(id, false);
        if (beside is not null)
        {
            Show(beside.Id);
        }
    }

    /// <summary>Under titled tabs, the tab a window shown docked in its place leaves it to as it goes (closed, moved to
    /// another place or out of the places): the next in its order, else the one before, so the place stays open; null
    /// where none other is tabbed there.</summary>
    private ToolWindow? TabLeftShown(ToolWindow leaving)
    {
        if (!titledTabs || leaving is not { IsShown: true, Mode: ToolMode.Docked } || leaving == peeked)
        {
            return null;
        }
        List<ToolWindow> tabbed = [.. OnStripes.Where(w => w.Anchor == leaving.Anchor && w.Mode == ToolMode.Docked && w != leaving).OrderBy(w => w.Order)];
        // The tab beside it as the person sees them: among those in sight, where any is.
        List<ToolWindow> seen = [.. tabbed.Where(sights[leaving.Anchor].Has)];
        List<ToolWindow> from = seen.Count > 0 ? seen : tabbed;
        return from.FirstOrDefault(w => w.Order > leaving.Order) ?? from.LastOrDefault();
    }

    /// <summary>A window's stripe icon, as its stripe's checklist sets it whatever <see cref="ClosesOffStripe"/> says: taken
    /// off as a window is closed off it (hidden, its place and its keys kept), or put back, hidden as it was.</summary>
    public void SetOnStripe([IdentifierOf(typeof(ToolWindowIds))] string id, bool on)
    {
        ToolWindow window = this[id];
        if (!on)
        {
            Hide(id);
        }
        if (window.IsClosed == !on)
        {
            return;
        }
        if (window.Waits && !on)
        {
            // It stood by itself: closed so, it stays off whatever comes, as any window the person closes.
            (window.Came, window.ClosedByHand) = (true, true);
        }
        window.KeptClosed = !on;
        Layout();
        Tell();
    }

    /// <summary>The list of the tool windows open now, whatever opened it (<see cref="ListWindows"/>).</summary>
    public ContextMenu? WindowsMenu { get; private set; }

    /// <summary>Opens the list of the tool windows (<see cref="ToolWindowRows"/>) at a control, to open one, or as
    /// <paramref name="switches"/> to put them on the bar or take them off; opened from the keys, its first row has them.</summary>
    internal void ListWindows(Control at, PlacementMode placement, bool switches, bool byKeys = false)
    {
        ContextMenu menu = ToolWindowRows.Menu(this, switches);
        menu.Placement = placement;
        WindowsMenu?.Close();
        WindowsMenu = menu;
        menu.Closed += (_, _) => WindowsMenu = WindowsMenu == menu ? null : WindowsMenu;
        menu.Open(at);
        if (byKeys)
        {
            // Posted: its rows are laid out by then.
            UiThread.Post(() => MenuKeys.TakeFirst(menu.Items));
        }
    }

    /// <summary>Says once, in the tip of the left stripe's More Tool Windows, that the windows without an icon are there, until
    /// the first press or key anywhere in the window; false, saying nothing, where every window has its icon or no stripe
    /// shows.</summary>
    public bool PointOutMore()
    {
        if (!leftStripe.ShowsMore || Served.All(w => w.IsOnStripe) || TopLevel.GetTopLevel(this) is not { } top)
        {
            return false;
        }
        leftStripe.PointOutMore(top);
        return true;
    }

    /// <summary>More Tool Windows as its action opens it, from its button on the bar, or in the row of tabs that has it
    /// (<see cref="FollowMore"/>); false where the frame shows neither.</summary>
    public bool ShowMore()
    {
        if (leftStripe.ShowsMore)
        {
            leftStripe.ShowMore(byKeys: true);
            return true;
        }
        if (Rows().FirstOrDefault(row => row.Row.HasMore).Row is { More: { } more })
        {
            ListWindows(more, PlacementMode.TopEdgeAlignedRight, switches: false, byKeys: true);
            return true;
        }
        return false;
    }

    /// <summary>Closes the window a floating window shows in, keeping where it stood, or its tab among the editors.</summary>
    private void TakeOutOfItsOwnPlace(ToolWindow window)
    {
        if (floats.Remove(window, out FloatWindow? open))
        {
            window.WindowBounds = open.Placement;
            open.CloseQuietly();
        }
        if (window.Mode == ToolMode.Editor)
        {
            EditorTabs?.Close(window);
        }
    }

    /// <summary>Hides a window, the keys it had going to the file shown (<see cref="KeysLeft"/>); one with the person's keys
    /// stays for an attached agent's call.</summary>
    public void Hide([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        bool left = HasKeys(this[id]);
        if (AgentAsks.LeavesKeys(left))
        {
            return;
        }
        TakeAway(this[id]);
        if (left)
        {
            KeysLeft?.Invoke(this, EventArgs.Empty);
        }
    }

    private void TakeAway(ToolWindow window)
    {
        if (window.IsShown)
        {
            Remember();
            if (maximized?.Window == window)
            {
                Restore();
            }
            window.IsShown = false;
            TakeOutOfItsOwnPlace(window);
            PassActive(window);
            Layout();
            Tell();
        }
    }

    /// <summary>A window hidden is no longer the one Shift+Escape hides: a window still shown is.</summary>
    private void PassActive(ToolWindow hidden)
    {
        if (Active == hidden)
        {
            Active = OnStripes.FirstOrDefault(w => w.IsShown);
        }
    }

    /// <summary>Puts a window in its place, over the IDE in a window of its own, or in an independent window (its View
    /// Mode); it stays open if it was, the place it leaves to the tab beside it (<see cref="TabLeftShown"/>).</summary>
    public void SetMode(ToolWindow window, ToolMode mode)
    {
        if (window.Mode == mode)
        {
            return;
        }
        bool shown = window.IsShown;
        ToolWindow? beside = TabLeftShown(window);
        if (shown)
        {
            TakeAway(window);
        }
        window.Mode = mode;
        Placed(window);
        if (beside is not null)
        {
            beside.IsShown = true;
        }
        if (shown)
        {
            Show(window.Id);
        }
        else
        {
            Tell();
        }
    }

    /// <summary>Gives a docked window all of the frame it can have, or gives it back its size (Ctrl+Shift+', a
    /// double-click on its header).</summary>
    public void ToggleMaximize(ToolWindow? window = null)
    {
        if (maximized is not null)
        {
            Restore();
            return;
        }
        if (WhyNotMaximized(window) is not null || (window ?? Active) is not { } target)
        {
            return;
        }
        Took(target);
        Remember();
        maximized = (target, leftWidth, rightWidth, bottomHeight);
        double width = Bounds.Width - Stripes - 80;
        switch (target.Anchor)
        {
            case ToolAnchor.BottomLeft or ToolAnchor.BottomRight:
                bottomHeight = Bounds.Height - 80;
                break;
            case ToolAnchor.LeftTop or ToolAnchor.LeftBottom:
                leftWidth = width - given.Right;
                break;
            default:
                rightWidth = width - given.Left;
                break;
        }
        Layout();
    }

    public bool IsMaximized => maximized is not null;

    /// <summary>Why Maximize can't give <paramref name="window"/> (the active one where none is named) the frame: none is
    /// open, or the one named floats or shows over the editors; null where it can, and while one is maximized, which it
    /// gives back.</summary>
    public Words? WhyNotMaximized(ToolWindow? window = null) =>
        maximized is not null ? null
        : window is null && Active is not { IsShown: true } ? Refusals.NoToolWindowOpen
        : (window ?? Active) is { IsShown: true, Mode: ToolMode.Docked } docked && docked != peeked ? null
        : Refusals.Unmaximized;

    /// <summary>Hides every docked window open, or opens them again in their places (Ctrl+Shift+F12).</summary>
    public void ToggleHideAll() => ToggleHidden(ref hiddenAll, _ => true);

    /// <summary>Hides the docked windows open at the left and right, the editors given their room, or opens them again in
    /// their places; those below the editors stay as they are.</summary>
    public void ToggleHideSides() => ToggleHidden(ref hiddenSides, AtSide);

    private static bool AtSide(ToolWindow window) => window.Anchor is not (ToolAnchor.BottomLeft or ToolAnchor.BottomRight);

    /// <summary>A window shown by the person ends what Hide All Tool Windows hid, and Hide Side Windows' where it is at a side:
    /// the next of either hides again.</summary>
    private void Shown(ToolWindow window)
    {
        hiddenAll = null;
        if (AtSide(window))
        {
            hiddenSides = null;
        }
    }

    /// <summary>Hides the docked windows open that <paramref name="which"/> takes, kept in <paramref name="hidden"/>, or, where
    /// it holds those it hid, opens them again in their places; a window over the editors goes too.</summary>
    private void ToggleHidden(ref List<ToolWindow>? hidden, Func<ToolWindow, bool> which)
    {
        if (hidden is { } was)
        {
            hidden = null;
            foreach (ToolWindow window in was)
            {
                Show(window.Id);
            }
            return;
        }
        if (peeked is { } over && which(over))
        {
            Hide(over.Id);
        }
        List<ToolWindow> open = [.. OnStripes.Where(w => w.IsShown && w.Mode == ToolMode.Docked && which(w))];
        foreach (ToolWindow window in open)
        {
            Hide(window.Id);
        }
        hidden = open;
    }

    private void Restore()
    {
        if (maximized is { } was)
        {
            (leftWidth, rightWidth, bottomHeight) = (was.Left, was.Right, was.Bottom);
            maximized = null;
            Layout();
        }
    }

    /// <summary>A floating or windowed window's own window, opened (where it last stood) or, when <paramref name="forward"/>,
    /// brought forward; opened otherwise, it comes without the keys.</summary>
    private void Float(ToolWindow window, bool forward)
    {
        if (floats.TryGetValue(window, out FloatWindow? open))
        {
            if (forward)
            {
                open.Activate();
            }
            return;
        }
        FloatWindow created = new(this, window.WindowBounds, new Size(520, 420)) { [ShownWords.TitleProperty] = window.Title, ShowInTaskbar = window.Mode == ToolMode.Windowed, ShowActivated = forward };
        ToolPane pane = new(this) { Floating = created, Closes = closesOffStripe };
        pane.LeastChanged += (_, _) =>
        {
            // Told after a layout, by which the window may have closed.
            if (created.IsVisible)
            {
                created.HoldAtLeast(new Size(pane.LeastWidth, created.Least.Height));
            }
        };
        pane.Show(window);
        created.Content = pane;
        created.Dismissed += (_, _) => FloatClosed(window, created);
        // The tool window outlives its window: the pane lets it go, or it holds that window's whole tree.
        created.Closed += (_, _) => pane.Show(null);
        floats[window] = created;
        WindowOpened?.Invoke(this, created);
        if (window.Mode == ToolMode.Floating && TopLevel.GetTopLevel(this) is Window owner)
        {
            created.Show(owner);
        }
        else
        {
            created.Show();
        }
    }

    /// <summary>Every floating or windowed window's own window closed quietly, the tool window left shown, its bounds kept;
    /// one that went with the IDE's window it floated over has closed already.</summary>
    private void CloseFloats()
    {
        foreach ((ToolWindow window, FloatWindow open) in floats.ToList())
        {
            if (open.IsVisible)
            {
                window.WindowBounds = open.Placement;
                open.CloseQuietly();
            }
        }
        floats.Clear();
    }

    /// <summary>A floating window's own window closed by the person: the tool window is hidden, its bounds kept. Closed by
    /// the application's or the system's shutdown, it stays shown where it stood, as the layout kept has it.</summary>
    private void FloatClosed(ToolWindow window, FloatWindow closed)
    {
        if (!floats.Remove(window))
        {
            return;
        }
        window.WindowBounds = closed.Placement;
        if (closed.ShutDown)
        {
            return;
        }
        window.IsShown = false;
        PassActive(window);
        Layout();
        Tell();
    }

    /// <summary>A press on a window's stripe button, or its row in More: shown with the keys, or hidden where it shows.</summary>
    public void Toggle([IdentifierOf(typeof(ToolWindowIds))] string id)
    {
        if (IsShown(id))
        {
            Hide(id);
        }
        else
        {
            ShowPressed(id);
        }
    }

    /// <summary>Hides the window shown last (Shift+Escape); false when none is open.</summary>
    public bool HideActive()
    {
        if (Active is not { IsShown: true } active)
        {
            return false;
        }
        Hide(active.Id);
        return true;
    }

    /// <summary>Whether a window shows: open, and standing in the open folder (<see cref="ToolWindow.IsOnStripe"/>).</summary>
    public bool IsShown([IdentifierOf(typeof(ToolWindowIds))] string id) => this[id] is { IsShown: true, IsOnStripe: true };

    /// <summary>Whether somebody sees a window's view: shown, or looked at apart by an agent (<see cref="ToolWindow.IsSeen"/>).</summary>
    public bool IsSeen([IdentifierOf(typeof(ToolWindowIds))] string id) => IsShown(id) || this[id].IsLookedAt;

    /// <summary>The windows shown docked at these places, in their order, each with the place that shows it.</summary>
    internal IEnumerable<(ToolWindow Window, Control Place)> ShownAt(IEnumerable<ToolAnchor> places) =>
        places.Select(anchor => panes[anchor]).Where(pane => pane.Window is not null && pane.IsEffectivelyVisible).Select(pane => (pane.Window!, (Control)pane));

    /// <summary>Moves a window to another place (at an index among its buttons there), docked there, shown if it was, the
    /// place it leaves to the tab beside it (<see cref="TabLeftShown"/>).</summary>
    public void Move(ToolWindow window, ToolAnchor anchor, int? index = null)
    {
        if (window.Held)
        {
            Stand(window);
        }
        bool shown = window.IsShown;
        ToolWindow? beside = window.Anchor != anchor ? TabLeftShown(window) : null;
        // A window among the editors moved to a place docks there, the place it last stood in left as it stands.
        if (window.Mode == ToolMode.Editor)
        {
            TakeAway(window);
            window.Mode = ToolMode.Docked;
        }
        Remember();
        List<ToolWindow> there = [.. windows.Where(w => w.Anchor == anchor && w != window).OrderBy(w => w.Order)];
        there.Insert(Math.Clamp(index ?? there.Count, 0, there.Count), window);
        window.Anchor = anchor;
        for (int i = 0; i < there.Count; i++)
        {
            there[i].Order = i;
        }
        Renumber();
        Placed(window);
        sights[anchor].Bring(window);
        window.IsShown = false;
        if (beside is not null)
        {
            beside.IsShown = true;
        }
        if (shown)
        {
            Show(window.Id);
        }
        else
        {
            Layout();
            Tell();
        }
    }

    /// <summary>The layout as it stands, to keep: while a window is maximised, with the sizes it gives back.</summary>
    public DockLayout Capture()
    {
        Remember();
        (double Left, double Right, double Bottom) standing = maximized is { } was ? (was.Left, was.Right, was.Bottom) : (leftWidth, rightWidth, bottomHeight);
        // Each layout's sizes: the one standing's as they stand, the other's as kept apart.
        (double left, double right, double bottom) = wide ? apart!.Value : standing;
        AreaSizes? wideSizes = (wide ? standing : apart) is { } kept ? new AreaSizes(kept.Left, kept.Right, kept.Bottom) : null;
        // A window over the editors, or one that came by itself, is kept as hidden, its place's state.
        Dictionary<string, DockedWindow> placed = windows.ToDictionary(w => w.Id, w => new DockedWindow(w.Anchor, w.Order, Stays(w))
        {
            Mode = w.Mode,
            Closed = ClosedToKeep(w),
            Came = w.Came,
            Offered = w.Offered && w.Visit is null,
            PlacedByHand = w.PlacedByHand,
            OpenedByHand = w.OpenedByHand,
            ClosedByHand = w.ClosedByHand,
            Bounds = (floats.TryGetValue(w, out FloatWindow? open) ? open.Placement : w.WindowBounds) is { } at ? [at.X, at.Y, at.Width, at.Height] : null,
        });
        foreach ((string id, DockedWindow other) in others)
        {
            placed.TryAdd(id, other);
        }
        return new DockLayout { Windows = placed, LeftWidth = left, RightWidth = right, BottomHeight = bottom, Wide = wideSizes };
    }

    /// <summary>A kept layout over the windows there are; one it does not name stays where it was added. Applied over
    /// another (a folder's over the window's), the windows floating now are docked back first.</summary>
    public void Apply(DockLayout layout)
    {
        CloseFloats();
        foreach (ToolWindow tabbed in windows.Where(w => w is { Mode: ToolMode.Editor, IsShown: true }))
        {
            tabbed.IsShown = false;
            EditorTabs?.Close(tabbed);
        }
        Restore();
        hiddenAll = null;
        hiddenSides = null;
        PeekAt(null);
        foreach (TabsInSight sight in sights.Values)
        {
            sight.Forget();
        }
        others = layout.Windows.Where(w => Find(w.Key) is null).ToDictionary();
        KeepsEarlierBar = layout.Windows.Any(w => w.Value.Came is null && Find(w.Key) is not null);
        foreach (ToolWindow window in windows)
        {
            if ((layout.Windows.GetValueOrDefault(window.Id) ?? PlaceBefore(layout, window)) is { } placed)
            {
                window.Anchor = placed.Anchor;
                window.Order = placed.Order;
                window.IsShown = placed.Shown;
                window.Visit = null;
                window.Mode = placed.Mode;
                // One kept closed yet open stood for what a folder held, and waits for one that holds it again.
                window.KeptClosed = placed.Closed && (!placed.Shown || (placed.Came == false && window.Comes.Waits));
                window.Came = placed.Came ?? true;
                window.Offered = placed.Offered;
                (window.PlacedByHand, window.OpenedByHand, window.ClosedByHand) = (placed.PlacedByHand, placed.OpenedByHand, placed.ClosedByHand);
                if (placed.Came is null && !window.KeptClosed && window.Comes.Waits)
                {
                    // On its stripe in an earlier version's layout, it stays there whatever this one's default says.
                    window.ClosedByHand = true;
                }
                window.WindowBounds = placed.Bounds is [int x, int y, int width, int height] ? new PixelRect(x, y, width, height) : null;
            }
        }
        // Two shown in one place keep the first serving the folder.
        foreach (IGrouping<ToolAnchor, ToolWindow> place in windows.Where(w => w.IsShown && w.Mode == ToolMode.Docked).GroupBy(w => w.Anchor))
        {
            foreach (ToolWindow extra in place.OrderBy(w => w.IsOnStripe ? 0 : 1).ThenBy(w => w.Order).Skip(1))
            {
                extra.IsShown = false;
            }
        }
        foreach (ToolWindow window in windows)
        {
            window.Told = (window.IsShown, window.KeptClosed);
        }
        Renumber();
        (double Left, double Right, double Bottom) was = wide ? apart!.Value : (leftWidth, rightWidth, bottomHeight);
        (double Left, double Right, double Bottom) across = (Positive(layout.LeftWidth, was.Left), Positive(layout.RightWidth, was.Right), Positive(layout.BottomHeight, was.Bottom));
        (double Left, double Right, double Bottom)? wideSizes = layout.Wide is { } kept
            ? (Positive(kept.LeftWidth, across.Left), Positive(kept.RightWidth, across.Right), Positive(kept.BottomHeight, across.Bottom))
            : null;
        (leftWidth, rightWidth, bottomHeight) = wide ? wideSizes ?? across : across;
        apart = wide ? across : wideSizes;
        Active = OnStripes.FirstOrDefault(w => w.IsShown);
        Layout();
        foreach (ToolWindow tabbed in OnStripes.Where(w => w is { Mode: ToolMode.Editor, IsShown: true }))
        {
            EditorTabs?.Show(tabbed, false);
        }
        // A floating window kept open opens again once the IDE's own window is there to float over.
        foreach (ToolWindow floating in OnStripes.Where(w => w.IsShown && w.Mode is ToolMode.Floating or ToolMode.Windowed))
        {
            if (TopLevel.GetTopLevel(this) is null)
            {
                AttachedToVisualTree += (_, _) =>
                {
                    if (floating is { IsShown: true, IsOnStripe: true, Mode: ToolMode.Floating or ToolMode.Windowed })
                    {
                        Float(floating, forward: true);
                    }
                };
            }
            else
            {
                Float(floating, forward: true);
            }
        }

        static double Positive(double value, double fallback) => value > 40 ? value : fallback;
    }


    /// <summary>Whether the layout is an earlier version's still, whose bar the person arranged: Restore Default Layout, or its
    /// button in What's New, lays this one's.</summary>
    public bool KeepsEarlierBar { get; private set; }

    /// <summary>A layout of an earlier version whose bar the person never arranged (<see cref="DockLayout.ArrangesBar"/>), with
    /// the bar as the default has it now: what was open stays open, on its stripe, and every area its size, so only icons
    /// change; the other windows that wait for their first use wait.</summary>
    internal DockLayout WithBarNow(DockLayout kept)
    {
        DockLayout now = Default();
        return kept with
        {
            Windows = kept.Windows.Where(w => Find(w.Key) is null).Concat(windows.Select(window =>
            {
                DockedWindow standard = now.Windows[window.Id];
                DockedWindow? was = kept.Windows.GetValueOrDefault(window.Id) ?? PlaceBefore(kept, window);
                bool shown = was?.Shown ?? standard.Shown;
                ToolMode mode = shown && was is not null ? was.Mode : standard.Mode;
                bool closed = standard.Closed && !shown;
                return KeyValuePair.Create(window.Id, standard with
                {
                    Anchor = was?.Anchor ?? standard.Anchor,
                    Shown = shown,
                    Mode = mode,
                    Bounds = was?.Bounds,
                    Closed = closed,
                    Came = !closed,
                    Offered = was?.Offered == true,
                    PlacedByHand = mode != standard.Mode,
                    OpenedByHand = shown != standard.Shown,
                    ClosedByHand = closed != standard.Closed,
                });
            })).ToDictionary(),
        };
    }

    /// <summary>Where a layout of an earlier version has the windows that are one now (<see cref="ToolWindowIds.Joined"/>), taken
    /// as the one's place: where one stands open among the editors, else where the first open is, else the first still on its
    /// stripe; null for a window that never was several.</summary>
    private static DockedWindow? PlaceBefore(DockLayout layout, ToolWindow window) =>
        ToolWindowIds.Joined.Where(j => j.Now == window.Id).Select(j => layout.Windows.GetValueOrDefault(j.Former)).OfType<DockedWindow>()
            .OrderBy(place => place switch { { Shown: true, Mode: ToolMode.Editor } => 0, { Shown: true } => 1, { Closed: false } => 2, _ => 3 }).FirstOrDefault();

    /// <summary>The stripes' and the edge tabs' tips said again with the keymap in force, which a change of keymap or
    /// shortcut has replaced.</summary>
    public void FollowKeys()
    {
        leftStripe.Fill(OnStripes);
        rightStripe.Fill(OnStripes);
        FillEdges();
    }

    internal void Layout()
    {
        if (peeked is { } over && !(titledTabs && over is { IsShown: true, IsOnStripe: true, Mode: ToolMode.Docked }))
        {
            PeekAt(null);
        }
        foreach ((ToolAnchor anchor, ToolPane pane) in panes)
        {
            pane.Show(OnStripes.FirstOrDefault(w => w.Anchor == anchor && w.IsShown && w.Mode == ToolMode.Docked && w != peeked));
            pane.Closes = closesOffStripe;
            pane.AutoHides = titledTabs;
        }
        foreach ((ToolAnchor anchor, ToolPane pane) in panes)
        {
            if (pane.Beside is { } beside)
            {
                beside.Fill(NamedBeside(anchor) is { } other ? TabbedAt(other) : [], peeked, sights[beside.Place]);
            }
            pane.ShowTabs(titledTabs && pane.Window is not null ? TabbedAt(anchor) : [], sights[anchor]);
        }
        // After the places, so a window docked from over the editors has left them.
        peekPane.Show(peeked);
        peekPane.Closes = closesOffStripe;
        SplitSide(leftArea);
        SplitSide(rightArea);
        SplitAcross(bottomArea, panes[ToolAnchor.BottomLeft], panes[ToolAnchor.BottomRight]);
        leftStripe.Fill(OnStripes);
        rightStripe.Fill(OnStripes);
        FillEdges();
        FoldStripes();
        Fit();
    }

    /// <summary>Under titled tabs, the windows of a place showing none are named along the frame's edge, those of a bottom
    /// place at the end of the other bottom place's foot while that shows one (<see cref="NamedBeside"/>), so no row of the
    /// edge stands under it for them; none under stripe icons. Each place names what its foot had in sight, its windows
    /// among the editors or floating too, as its foot does, the rest behind More Tool Windows.</summary>
    private void FillEdges()
    {
        List<ToolWindow> edged = [.. OnStripes.Where(w => AtEdge(w.Anchor, ShownIn))];
        foreach (EdgeTabs edge in (EdgeTabs[])[leftEdge, rightEdge, bottomEdge])
        {
            edge.Fill(edged, peeked, sights);
        }
        FollowMore();
    }

    /// <summary>Whether a place's windows are named along the frame's edge, each place showing the pane <paramref name="shown"/>
    /// gives, or none.</summary>
    private bool AtEdge(ToolAnchor anchor, Func<ToolAnchor, ToolPane?> shown) =>
        titledTabs && shown(anchor) is null && (Across(anchor) is not { } other || shown(other) is null);

    /// <summary>The pane of a place that shows a window; null while it shows none.</summary>
    private ToolPane? ShownIn(ToolAnchor place) => panes[place] is { Window: not null } pane ? pane : null;

    /// <summary>A place's windows on the stripes, in their order, as its tabs name them.</summary>
    private List<ToolWindow> TabbedAt(ToolAnchor anchor) => [.. OnStripes.Where(w => w.Anchor == anchor).OrderBy(w => w.Order)];

    /// <summary>Under titled tabs, the bottom place whose windows a bottom place's foot names at its end: the other one, while
    /// it shows none and this one shows a window; else null.</summary>
    private ToolAnchor? NamedBeside(ToolAnchor anchor) =>
        titledTabs && Across(anchor) is { } other && panes[anchor].Window is not null && panes[other].Window is null && OnStripes.Any(w => w.Anchor == other) ? other : null;

    /// <summary>Every row of titled tabs that shows, at a foot or along an edge, with the place it names, the bottom area's first,
    /// whose windows are there whatever the sides show.</summary>
    private IEnumerable<(FittingTabs Row, ToolAnchor Place)> Rows()
    {
        ToolAnchor[] order = [ToolAnchor.BottomLeft, ToolAnchor.BottomRight, ToolAnchor.LeftTop, ToolAnchor.LeftBottom, ToolAnchor.RightTop, ToolAnchor.RightBottom];
        return panes.SelectMany(pane => pane.Value.Rows(pane.Key)).Concat(((EdgeTabs[])[leftEdge, rightEdge, bottomEdge]).SelectMany(edge => edge.Rows))
            .Where(row => row.Row.IsVisible).OrderBy(row => Array.IndexOf(order, row.Place));
    }

    /// <summary>Under titled tabs, one row always ends with More Tool Windows, whether its tabs fit or not: the first
    /// (<see cref="Rows"/>). Another shows it only while its own do not fit.</summary>
    private void FollowMore()
    {
        bool first = titledTabs;
        foreach ((FittingTabs row, _) in Rows())
        {
            row.MoreStays = first;
            first = false;
        }
    }

    /// <summary>Puts a window in its place: one over the editors docks there, one among the editors leaves them.</summary>
    internal void DockIn(ToolWindow window)
    {
        if (window.Mode == ToolMode.Editor)
        {
            SetMode(window, ToolMode.Docked);
        }
        else
        {
            Show(window.Id);
        }
    }

    /// <summary>A window's Options, one menu whether its header's Options or a right click on its tab at a place's foot or
    /// along the edge opens it: its own items, then its View Mode, Move to and Maximize; Dock where it stands over the
    /// editors, among them or in a place showing none; under titled tabs Auto Hide where its place shows a window, sending
    /// the place's windows to the edge, else Hide where it shows; and Close while a window closed leaves its place.</summary>
    internal MenuFlyout OptionsOf(ToolWindow window)
    {
        MenuFlyout menu = new();
        if (window.Options?.Invoke() is { Count: > 0 } own)
        {
            foreach (Control item in own)
            {
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
        }
        if (window.HasTree)
        {
            if (window.ExpandAll is not null || window.CollapseAll is null)
            {
                menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.ExpandAll, () => Ask(window, AppActions.ExpandAll)));
            }
            menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.CollapseAll, () => Ask(window, AppActions.CollapseAll)));
            menu.Items.Add(new Separator());
        }
        // Where the window stands and how it is shown are each one value among several, the one in force ticked.
        menu.Items.Add(ToolWindows.ListMenus.Sub(DockingWords.ViewMode, new[] { (ToolMode.Docked, DockingWords.Docked), (ToolMode.Floating, DockingWords.Floating), (ToolMode.Windowed, DockingWords.Windowed), (ToolMode.Editor, DockingWords.InEditor) }
            .Select(each => MenuChoice.Of(each.Item2, window.Mode == each.Item1, () => SetMode(window, each.Item1)))));
        menu.Items.Add(ToolWindows.ListMenus.Sub(DockingWords.MoveTo, Enum.GetValues<ToolAnchor>().Select(anchor => MenuChoice.Of(ToolWindow.Name(anchor), window.Anchor == anchor, () => Move(window, anchor)))));
        menu.Items.Add(ToolWindows.ListMenus.Item(IsMaximized ? DockingWords.RestoreSize : DockingWords.Maximize, () => ToggleMaximize(window), WhyNotMaximized(window)));
        menu.Items.Add(new Separator());
        ToolWindow? placeShows = titledTabs && window.Mode == ToolMode.Docked && window != peeked ? panes[window.Anchor].Window : null;
        if (window == peeked || window.Mode == ToolMode.Editor || (titledTabs && window.Mode == ToolMode.Docked && placeShows is null))
        {
            menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.Dock, () => DockIn(window)));
        }
        if (placeShows is { } shown)
        {
            menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.AutoHide, () => Hide(shown.Id)));
        }
        else if (window.IsShown)
        {
            menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.Hide, () => Hide(window.Id)));
        }
        if (closesOffStripe)
        {
            menu.Items.Add(ToolWindows.ListMenus.Item(DockingWords.Close, () => Close(window.Id)));
        }
        return menu;
    }

    /// <summary>Asks for an action on a window, from its header or its Options.</summary>
    internal void Ask(ToolWindow window, string action)
    {
        if (Actions is { } actions)
        {
            Request?.Invoke(action, actions.Context().In(window));
        }
    }

    /// <summary>Opens a window's Options (<see cref="OptionsOf"/>) at the pointer, or down from a control at its end; a click
    /// elsewhere that closes it does what it does there too, so another window's Options opens its menu.</summary>
    internal MenuFlyout ShowOptions(ToolWindow window, Control at, bool atPointer)
    {
        MenuFlyout menu = OptionsOf(window);
        // Down from the ⋮ and inside the pane, where Fluent's default centres it on the button.
        menu.Placement = atPointer ? PlacementMode.Pointer : PlacementMode.BottomEdgeAlignedRight;
        menu.OverlayDismissEventPassThrough = true;
        OpenOptions = menu;
        menu.Closed += (_, _) => OpenOptions = OpenOptions == menu ? null : OpenOptions;
        menu.ShowAt(at, atPointer);
        return menu;
    }

    /// <summary>Shows the stripes and the edges' tabs that stand (<see cref="Standing"/>), every stripe while a window is
    /// dragged, as a place to drop it; each folded away leaves its room to the areas and the editors.</summary>
    private void FoldStripes()
    {
        (bool left, bool right, bool foot) = Standing(w => w.Anchor, ShownIn);
        foreach ((Stripe stripe, EdgeTabs edge, bool stands, int column) in ((Stripe, EdgeTabs, bool, int)[])[(leftStripe, leftEdge, left, 0), (rightStripe, rightEdge, right, 6)])
        {
            stripe.IsVisible = !titledTabs && (dragged || stands);
            edge.IsVisible = titledTabs && stands;
            ColumnDefinitions[column].Width = new GridLength(SideBreadth(stripe.IsVisible || edge.IsVisible));
        }
        bottomEdge.IsVisible = foot;
        RowDefinitions[3].Height = new GridLength(FootBreadth(foot));
    }

    /// <summary>Which of the frame's sides, and whether its foot, have their stripe or edge tabs standing, each window at the
    /// place <paramref name="placeOf"/> gives and each place showing the pane <paramref name="shown"/> gives, or none: under
    /// stripe icons a stripe any window's place is on, one the person took off it too, so its checklist can put it back;
    /// under titled tabs an edge that names a window (<see cref="AtEdge"/>).</summary>
    private (bool Left, bool Right, bool Foot) Standing(Func<ToolWindow, ToolAnchor> placeOf, Func<ToolAnchor, ToolPane?> shown)
    {
        HashSet<ToolAnchor> edged = [.. OnStripes.Select(placeOf).Where(place => AtEdge(place, shown))];
        bool Stands(Stripe stripe, EdgeTabs edge) => titledTabs ? edged.Any(edge.Lists) : Served.Any(w => stripe.Lists(placeOf(w)));
        return (Stands(leftStripe, leftEdge), Stands(rightStripe, rightEdge), edged.Any(bottomEdge.Lists));
    }

    /// <summary>How broad a side of the frame is beside its area: its stripe or its edge tabs where they stand, else the
    /// theme's room.</summary>
    private double SideBreadth(bool stands) => !stands ? Around : titledTabs ? EdgeTabs.Breadth : StripeWidth;

    /// <summary>How high the frame's foot is: its edge tabs where they stand, else the theme's room.</summary>
    private double FootBreadth(bool stands) => stands ? EdgeTabs.Breadth : Around;

    /// <summary>The stripes' or edges' widths, as they are to be laid out.</summary>
    private double Stripes => ColumnDefinitions[0].Width.Value + ColumnDefinitions[6].Width.Value;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        // A size the splitter's keys changed, which no drag's end kept, is kept before the sizes are fitted again.
        Remember();
        FollowShape();
        Fit();
    }

    /// <summary>When the side areas run the frame's whole height, the bottom area between them: once the window is wide
    /// for its height (<see cref="WideFrom"/>, back under <see cref="WideUntil"/>), always or never.</summary>
    public WideLayout Wide
    {
        get => wideLayout;
        set
        {
            if (value != wideLayout)
            {
                wideLayout = value;
                FollowShape();
                Fit();
            }
        }
    }

    /// <summary>Whether the side areas run the frame's whole height as it stands, the bottom area between them.</summary>
    public bool IsWide => wide;

    /// <summary>Whether a window of a size takes the wide layout, as <paramref name="layout"/> says, given whether it stands
    /// now: by its shape, past <see cref="WideFrom"/> into it and under <see cref="WideUntil"/> out of it, so a resize at
    /// either edge never flips it to and fro.</summary>
    private static bool Widens(WideLayout layout, bool standing, Size window) => layout switch
    {
        WideLayout.Always => true,
        WideLayout.Never => false,
        _ when window.Width <= 0 || window.Height <= 0 => standing,
        _ => standing ? window.Width / window.Height >= WideUntil : window.Width / window.Height > WideFrom,
    };

    /// <summary>Takes the layout the window's shape and <see cref="Wide"/> ask for: a window maximised gives its sizes back
    /// first, the sizes standing are kept for this layout's return, and the other's come back.</summary>
    private void FollowShape()
    {
        bool next = Widens(wideLayout, wide, host?.ClientSize ?? Bounds.Size);
        if (next == wide)
        {
            return;
        }
        Restore();
        Remember();
        (double Left, double Right, double Bottom) standing = (leftWidth, rightWidth, bottomHeight);
        (leftWidth, rightWidth, bottomHeight) = apart ?? standing;
        apart = standing;
        wide = next;
        PlaceAreas();
    }

    /// <summary>The areas placed for the layout standing: the sides beside the editors, the bottom area and its divider
    /// under all three; or, wide, the sides and their dividers down the whole height, the bottom area under the editors
    /// alone. The seam where the bottom area meets a side's ground runs under that side, or, wide, beside the bottom area.</summary>
    private void PlaceAreas()
    {
        foreach (Control side in (Control[])[leftArea, leftDivider, rightDivider, rightArea])
        {
            SetRowSpan(side, wide ? 3 : 1);
        }
        foreach (Control under in (Control[])[bottomDivider, bottomArea])
        {
            SetColumn(under, wide ? 3 : 1);
            SetColumnSpan(under, wide ? 1 : 5);
        }
        (int row, int left, int right) = wide ? (2, 2, 4) : (1, 1, 5);
        SetRow(leftSeam, row);
        SetColumn(leftSeam, left);
        SetRow(rightSeam, row);
        SetColumn(rightSeam, right);
    }

    /// <summary>The width what the editors show needs whole (a form's design, drawn at its size): on a frame too narrow for it
    /// beside the sides, the sides give way to it down to their least widths; 0 for none.</summary>
    public double EditorsNeed
    {
        get;
        set
        {
            if (Math.Abs(field - value) > 0.5)
            {
                field = value;
                Fit();
            }
        }
    }

    /// <summary>The open areas' sizes in a frame, each side's least across with them, the height the sides hold their halves'
    /// leasts in over the bottom area, and the room there across and down, the editors' part of it across.</summary>
    private readonly record struct Areas(double Left, double Right, double Bottom, double LeastLeft, double LeastRight, double Sides, double Between, double Across, double Down);

    /// <summary>The sizes of the areas showing a pane (<paramref name="shown"/>), fitted to the frame between its stripes and
    /// over its foot: on one smaller than they were kept on, the sides shrink alike, and the bottom, until the editor keeps its
    /// share, or what it shows needs (<see cref="EditorsNeed"/>) where the sides can give it that, neither side below its least
    /// (<see cref="DockShares.Within"/>), the bottom shorter still, down to its own least, until each side holds its halves'
    /// (<see cref="SideLeast"/>). Maximised, a window may take all of it.</summary>
    private Areas Fitted(Func<ToolAnchor, ToolPane?> shown, double stripes, double foot)
    {
        double Least(ToolAnchor place) => shown(place)?.LeastWidth ?? 0;
        double HeaderLeast(ToolAnchor place) => shown(place)?.HeaderLeast ?? 0;
        bool Open(ToolAnchor one, ToolAnchor other) => shown(one) is not null || shown(other) is not null;
        bool bottomOpen = Open(ToolAnchor.BottomLeft, ToolAnchor.BottomRight);
        double share = maximized is null ? EditorShare : 0;
        // Before the first layout there is no frame: the sizes are fitted once there is.
        double apart = Between;
        double across = Math.Max(0, Bounds.Width - stripes - (2 * apart));
        double down = Math.Max(0, Bounds.Height - foot - apart);
        double left = Open(ToolAnchor.LeftTop, ToolAnchor.LeftBottom) ? leftWidth : 0;
        double right = Open(ToolAnchor.RightTop, ToolAnchor.RightBottom) ? rightWidth : 0;
        bool lifts = maximized is null && lifted is not null && (shown(ToolAnchor.BottomLeft)?.Window == lifted || shown(ToolAnchor.BottomRight)?.Window == lifted);
        double bottom = !bottomOpen ? 0 : lifts ? Math.Max(bottomHeight, down * LiftedShare) : bottomHeight;
        double between = Math.Max(across * share, wide && bottomOpen ? Least(ToolAnchor.BottomLeft) + Least(ToolAnchor.BottomRight) + apart : 0);
        double leastLeft = Math.Max(Least(ToolAnchor.LeftTop), Least(ToolAnchor.LeftBottom));
        double leastRight = Math.Max(Least(ToolAnchor.RightTop), Least(ToolAnchor.RightBottom));
        if (across > 0)
        {
            (leastLeft, leastRight) = DockShares.Within(across - between, (leastLeft, Math.Max(HeaderLeast(ToolAnchor.LeftTop), HeaderLeast(ToolAnchor.LeftBottom))),
                (leastRight, Math.Max(HeaderLeast(ToolAnchor.RightTop), HeaderLeast(ToolAnchor.RightBottom))));
            between = Math.Max(0, Math.Min(between, across - leastLeft - leastRight));
        }
        if (maximized is null && EditorsNeed > between)
        {
            between = Math.Max(between, Math.Min(EditorsNeed, across - leastLeft - leastRight));
        }
        (left, right) = (Math.Max(left, leastLeft), Math.Max(right, leastRight));
        if (across > 0 && left + right > across - between)
        {
            double scale = Math.Max(0, across - between) / (left + right);
            (left, right) = (left * scale, right * scale);
            // Neither side below its least: the other gives what it lacks.
            if (left < leastLeft)
            {
                (left, right) = (leastLeft, Math.Max(leastRight, right - (leastLeft - left)));
            }
            else if (right < leastRight)
            {
                (left, right) = (Math.Max(leastLeft, left - (leastRight - right)), leastRight);
            }
        }
        // Under the sides, the bottom area gives way to their leasts down to its own, as the editors' share gives way to theirs.
        double sides = maximized is null && !wide
            ? Math.Max(SideLeast(shown(ToolAnchor.LeftTop), shown(ToolAnchor.LeftBottom)), SideLeast(shown(ToolAnchor.RightTop), shown(ToolAnchor.RightBottom))) : 0;
        double bottomLeast = Math.Max(shown(ToolAnchor.BottomLeft)?.LeastHeight ?? 0, shown(ToolAnchor.BottomRight)?.LeastHeight ?? 0);
        if (down > 0)
        {
            bottom = Math.Min(bottom, down * (1 - share));
            bottom = Math.Max(Math.Min(bottom, down - sides), Math.Min(bottom, bottomLeast));
        }
        // Whole units, the editors taking what the sides leave, so the grid's rounding of each never adds up past the frame.
        return new Areas(Math.Floor(left), Math.Floor(right), bottom, leastLeft, leastRight, sides, between, across, down);
    }

    /// <summary>Gives the open areas their sizes, fitted to the frame (<see cref="Fitted"/>); a splitter stops at their leasts,
    /// across and down, and the editors' share too, and, wide, at the room the bottom area's headers take at their least.</summary>
    private void Fit()
    {
        (double left, double right, double bottom, double leastLeft, double leastRight, double sides, double between, double across, double down) =
            Fitted(ShownIn, Stripes, RowDefinitions[3].Height.Value);
        double apart = Between;
        double share = maximized is null ? EditorShare : 0;
        bool leftOpen = panes[ToolAnchor.LeftTop].Window is not null || panes[ToolAnchor.LeftBottom].Window is not null;
        bool rightOpen = panes[ToolAnchor.RightTop].Window is not null || panes[ToolAnchor.RightBottom].Window is not null;
        bool bottomOpen = panes[ToolAnchor.BottomLeft].Window is not null || panes[ToolAnchor.BottomRight].Window is not null;
        ColumnDefinitions[1].Width = new GridLength(left);
        ColumnDefinitions[1].MinWidth = Math.Min(leastLeft, left);
        ColumnDefinitions[2].Width = new GridLength(leftOpen ? apart : 0);
        ColumnDefinitions[3].MinWidth = across > 0 ? Math.Min(between, Math.Max(0, across - left - right)) : between;
        ColumnDefinitions[4].Width = new GridLength(rightOpen ? apart : 0);
        ColumnDefinitions[5].Width = new GridLength(right);
        ColumnDefinitions[5].MinWidth = Math.Min(leastRight, right);
        bottomArea.ColumnDefinitions[0].MinWidth = Least(ToolAnchor.BottomLeft);
        bottomArea.ColumnDefinitions[2].MinWidth = Least(ToolAnchor.BottomRight);
        RowDefinitions[0].MinHeight = Math.Max(down * share, Math.Min(sides, down - bottom));
        RowDefinitions[1].Height = new GridLength(bottomOpen ? apart : 0);
        RowDefinitions[2].Height = new GridLength(bottom);
        // A closed area's divider, over the editor's edge, would drag an empty area open.
        leftDivider.IsVisible = leftOpen;
        rightDivider.IsVisible = rightOpen;
        bottomDivider.IsVisible = bottomOpen;
        // Two of one ground that stand apart need no line between them.
        leftSeam.IsVisible = leftOpen && bottomOpen && Around == 0;
        rightSeam.IsVisible = rightOpen && bottomOpen && Around == 0;
        given = (left, right, bottom);
        PlacePeek(across, down);
    }

    /// <summary>Where a window let go over a place will stand, between the stripes and edges that stand then
    /// (<see cref="Standing"/>): the place it leaves goes to the tab beside it or closes, an area it opens takes its size, and
    /// it has the whole of its area where the area's other half shows nothing, else its half as they would share it.</summary>
    internal Rect LandingOf(ToolWindow window, ToolAnchor to)
    {
        // The pane of what a place shows then, the window's own known by the one it stands in now.
        ToolPane? Shown(ToolAnchor place) => place == to ? panes[panes[window.Anchor].Window == window ? window.Anchor : to]
            : panes[place] is { Window: { } shown } pane && (shown != window || TabLeftShown(window) is not null) ? pane : null;
        double With(double size) => size > 0 ? size + Between : 0;
        (bool leftStands, bool rightStands, bool footStands) = Standing(w => w == window ? to : w.Anchor, Shown);
        (double start, double foot) = (SideBreadth(leftStands), FootBreadth(footStands));
        double floor = Bounds.Height - foot;
        double end = Bounds.Width - SideBreadth(rightStands);
        Areas sizes = Fitted(Shown, start + SideBreadth(rightStands), foot);
        double from = start + (wide ? With(sizes.Left) : 0);
        double height = wide ? floor : floor - With(sizes.Bottom);
        (Grid holder, int slot) = Area(to);
        Rect area = holder == leftArea ? new Rect(start, 0, sizes.Left, height)
            : holder == rightArea ? new Rect(end - sizes.Right, 0, sizes.Right, height)
            : new Rect(from, floor - sizes.Bottom, Math.Max(0, end - (wide ? With(sizes.Right) : 0) - from), sizes.Bottom);
        ToolAnchor other = panes.Keys.Single(place => place != to && Area(place).Area == holder);
        if (Shown(other) is null)
        {
            return area;
        }
        bool across = holder == bottomArea;
        double whole = Math.Max(0, (across ? area.Width : area.Height) - Between);
        double part = across ? whole * Split() : Half();
        double at = slot > 0 ? whole + Between - part : 0;
        return across ? new Rect(area.X + at, area.Y, part, area.Height) : new Rect(area.X, area.Y + at, area.Width, part);

        double Split() => panes[to].Window is not null && panes[other].Window is not null && panes[to].Bounds.Width + panes[other].Bounds.Width is > 0 and double both
            ? panes[to].Bounds.Width / both : 0.5;

        // As SplitSide shares the side between the two once they stand there.
        double Half()
        {
            ToolWindow beside = panes[other].Window is { } shown && shown != window ? shown : TabLeftShown(window)!;
            (DockShares.Place its, DockShares.Place others) = (Place(Shown(to)!, window), Place(panes[other], beside));
            return slot > 0 ? whole - DockShares.Halves(whole, others, its, Asked(holder, beside, window)).Top
                : DockShares.Halves(whole, its, others, Asked(holder, window, beside)).Top;
        }
    }

    /// <summary>The window over the editors beside its edge, as wide (or, from the foot, as high) as its area is kept,
    /// though never over more than the editors' share leaves nor narrower than its header at its least, its edge toward the
    /// editors drawn, or the panels' line all round it where they stand apart; from the foot in the wide layout, between the sides, and above the other bottom place where that
    /// shows a window and names it at its foot.</summary>
    private void PlacePeek(double across, double down)
    {
        peekFrame.IsVisible = peeked is not null;
        if (peeked is not { } window)
        {
            return;
        }
        double most = 1 - EditorShare;
        double least = PeekLeast(across * most);
        bool side = window.Anchor is not (ToolAnchor.BottomLeft or ToolAnchor.BottomRight);
        // Wide, the foot's window stands between the sides, as its area does.
        SetColumn(peekFrame, wide && !side ? 3 : 1);
        SetColumnSpan(peekFrame, wide && !side ? 1 : 5);
        double under = !side && Across(window.Anchor) is { } other && NamedBeside(other) == window.Anchor ? given.Bottom + Between : 0;
        peekFrame.Margin = new Thickness(0, 0, 0, under);
        down = Math.Max(0, down - under);
        peekRoom = side ? across * most : down * most;
        (HorizontalAlignment h, VerticalAlignment v, double width, double height, Thickness edge) = window.Anchor switch
        {
            ToolAnchor.LeftTop or ToolAnchor.LeftBottom => (HorizontalAlignment.Left, VerticalAlignment.Stretch, Math.Max(least, Math.Min(leftWidth, across * most)), double.NaN, Hairlines.After),
            ToolAnchor.RightTop or ToolAnchor.RightBottom => (HorizontalAlignment.Right, VerticalAlignment.Stretch, Math.Max(least, Math.Min(rightWidth, across * most)), double.NaN, Hairlines.Before),
            _ => (HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, Math.Min(bottomHeight, down * most), Hairlines.Above),
        };
        peekFrame.HorizontalAlignment = h;
        peekFrame.VerticalAlignment = v;
        peekFrame.Width = width;
        peekFrame.Height = height;
        peekFrame.BorderThickness = Around > 0 ? default : edge;
        peekGrip.HorizontalAlignment = h switch
        {
            HorizontalAlignment.Left => HorizontalAlignment.Right,
            HorizontalAlignment.Right => HorizontalAlignment.Left,
            _ => HorizontalAlignment.Stretch,
        };
        peekGrip.VerticalAlignment = side ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        peekGrip.Width = side ? GripBreadth : double.NaN;
        peekGrip.Height = side ? double.NaN : GripBreadth;
        peekGrip.Cursor = side ? acrossCursor : downCursor;
    }

    /// <summary>The least the window over the editors may be across: what its view wants (<see cref="ToolPane.LeastWidth"/>)
    /// within the room it may take, never below what its header holds.</summary>
    private double PeekLeast(double room) => Math.Min(peekPane.LeastWidth, Math.Max(peekPane.HeaderLeast, room));

    /// <summary>How broad the edge a drag resizes the window over the editors by is.</summary>
    private const double GripBreadth = 6;

    /// <summary>The least a place may be while it shows a window: what its header holds at its least, and what its view
    /// wants (<see cref="ToolPane.LeastWidth"/>).</summary>
    private double Least(ToolAnchor anchor) => panes[anchor] is { Window: not null } pane ? pane.LeastWidth : 0;



    /// <summary>The bottom area's two places, side by side: both shown share it as the person last split it while both
    /// were; one shown fills it.</summary>
    private void SplitAcross(Grid area, ToolPane first, ToolPane second)
    {
        bool a = first.Window is not null;
        bool b = second.Window is not null;
        ColumnDefinitions columns = area.ColumnDefinitions;
        bool kept = a && b && columns[0].Width is { IsStar: true, Value: > 0 } && columns[2].Width is { IsStar: true, Value: > 0 };
        columns[0].Width = kept ? columns[0].Width : new GridLength(a ? 1 : 0, GridUnitType.Star);
        columns[1].Width = new GridLength(a && b ? Between : 0);
        columns[2].Width = kept ? columns[2].Width : new GridLength(b ? 1 : 0, GridUnitType.Star);
        area.Children.OfType<HairlineDivider>().Single().IsVisible = a && b;
    }

    /// <summary>The split the person dragged between a side's halves, the share of the side the upper one took, for the two
    /// windows it was dragged between: it stands while both stand there, and goes once either leaves.</summary>
    private readonly Dictionary<Grid, (ToolWindow Top, ToolWindow Under, double Share)> halvedBy = [];

    /// <summary>The height each side's upper half was last given, which a drag of its divider changes.</summary>
    private readonly Dictionary<Grid, double> givenTop = [];

    /// <summary>A side's two halves, one over the other: one shown fills it; both shown share it as the person dragged it
    /// for them (a window's own kept share first, <see cref="ToolWindow.Half"/>), else by what each view needs, each held at
    /// its least (<see cref="DockShares.Halves"/>, <see cref="ToolPane.LeastHeight"/>). A drag of its divider stops at either
    /// least, and each window hears the share it was left at.</summary>
    private void SplitSide(Grid side)
    {
        (ToolPane top, ToolPane under) = side == leftArea ? (panes[ToolAnchor.LeftTop], panes[ToolAnchor.LeftBottom]) : (panes[ToolAnchor.RightTop], panes[ToolAnchor.RightBottom]);
        RowDefinitions rows = side.RowDefinitions;
        HairlineDivider divider = side.Children.OfType<HairlineDivider>().Single();
        double room = side.Bounds.Height - Between;
        if (top.Window is not { } upper || under.Window is not { } lower)
        {
            halvedBy.Remove(side);
            givenTop.Remove(side);
            Rows(rows, (top.Window is null ? 0 : 1, GridUnitType.Star, 0), (under.Window is null ? 0 : 1, GridUnitType.Star, 0), 0);
            divider.IsVisible = false;
            return;
        }
        divider.IsVisible = true;
        if (halvedBy.TryGetValue(side, out (ToolWindow Top, ToolWindow Under, double Share) was) && (was.Top, was.Under) != (upper, lower))
        {
            halvedBy.Remove(side);
        }
        // A divider the person moved, by a drag or its keys, no longer stands at the height it was given.
        if (room > 0 && givenTop.TryGetValue(side, out double given) && rows[0].Height is { IsAbsolute: true } now && Math.Abs(now.Value - given) > 0.5)
        {
            double share = Math.Clamp(now.Value / room, 0, 1);
            halvedBy[side] = (upper, lower, share);
            givenTop[side] = now.Value;
            upper.DraggedHalf(share);
            lower.DraggedHalf(1 - share);
        }
        if (room <= 0)
        {
            // Before the first layout there is no side: its halves are shared once there is.
            givenTop.Remove(side);
            Rows(rows, (1, GridUnitType.Star, 0), (1, GridUnitType.Star, 0), Between);
            return;
        }
        (double high, double leastTop, double leastUnder) = DockShares.Halves(room, Place(top, upper), Place(under, lower), Asked(side, upper, lower));
        Rows(rows, (high, GridUnitType.Pixel, leastTop), (1, GridUnitType.Star, leastUnder), Between);
        givenTop[side] = high;

        static void Rows(RowDefinitions rows, (double Size, GridUnitType Unit, double Least) first, (double Size, GridUnitType Unit, double Least) second, double between)
        {
            rows[0].Height = new GridLength(first.Size, first.Unit);
            rows[0].MinHeight = first.Least;
            rows[1].Height = new GridLength(between);
            rows[2].Height = new GridLength(second.Size, second.Unit);
            rows[2].MinHeight = second.Least;
        }
    }

    /// <summary>The upper half's share of a side as the person split it for its two windows, a window's own kept share first
    /// (<see cref="ToolWindow.Half"/>); null where they never did.</summary>
    private double? Asked(Grid side, ToolWindow upper, ToolWindow lower) => upper.Half ?? (1 - lower.Half)
        ?? (halvedBy.TryGetValue(side, out (ToolWindow Top, ToolWindow Under, double Share) kept) && (kept.Top, kept.Under) == (upper, lower) ? kept.Share : null);

    /// <summary>What a side's place holds showing a window, as its halves are shared by: one it does not show yet by what its
    /// view says where it is built.</summary>
    private static DockShares.Place Place(ToolPane pane, ToolWindow window) =>
        pane.Window == window ? new(pane.LeastHeight, pane.HeaderHigh, pane.MostHeight, pane.MostWhole)
        : window.Made is IWantsHeight view ? new(pane.HeaderHigh + view.HeightLeast, pane.HeaderHigh, pane.HeaderHigh + view.HeightWanted, view.WantedWhole)
        : new(pane.HeaderHigh, pane.HeaderHigh, double.PositiveInfinity);

    /// <summary>The least a side needs for what its halves show (null for none): both their leasts and what stands between
    /// them, or the one shown's.</summary>
    private double SideLeast(ToolPane? top, ToolPane? under) => (top, under) switch
    {
        (not null, not null) => top.LeastHeight + under.LeastHeight + Between,
        _ => (top ?? under)?.LeastHeight ?? 0,
    };

    /// <summary>Keeps the size the person dragged an area to (its definition no longer the size it was given), kept
    /// while the area is closed. While a window is maximised, the sizes kept are the ones it gives back.</summary>
    private void Remember()
    {
        if (maximized is not null)
        {
            return;
        }
        leftWidth = Dragged(ColumnDefinitions[1].Width, given.Left, leftWidth);
        rightWidth = Dragged(ColumnDefinitions[5].Width, given.Right, rightWidth);
        if (Dragged(RowDefinitions[2].Height, given.Bottom, -1) is > 0 and double sized)
        {
            (bottomHeight, lifted) = (sized, null);
        }

        static double Dragged(GridLength now, double given, double kept) => now.IsAbsolute && now.Value > 40 && now.Value != given ? now.Value : kept;
    }

    private void Renumber()
    {
        foreach (IGrouping<ToolAnchor, ToolWindow> place in windows.GroupBy(w => w.Anchor))
        {
            int i = 0;
            foreach (ToolWindow window in place.OrderBy(w => w.Order))
            {
                window.Order = i++;
            }
        }
    }

    private (Grid Area, int Slot) Area(ToolAnchor anchor) => anchor switch
    {
        ToolAnchor.LeftTop => (leftArea, 0),
        ToolAnchor.LeftBottom => (leftArea, 2),
        ToolAnchor.RightTop => (rightArea, 0),
        ToolAnchor.RightBottom => (rightArea, 2),
        ToolAnchor.BottomLeft => (bottomArea, 0),
        _ => (bottomArea, 2),
    };

    private void Place(Control control, int row, int column, int rowSpan = 1, int columnSpan = 1)
    {
        SetRow(control, row);
        SetColumn(control, column);
        SetRowSpan(control, rowSpan);
        SetColumnSpan(control, columnSpan);
        Children.Add(control);
    }

    /// <summary>An area's divider: a tool window's ground beside the editor's, told apart by shade, so no line.</summary>
    private HairlineDivider Divider(GridResizeDirection direction, Grid area)
    {
        HairlineDivider divider = new(direction, drawn: false);
        divider.Splitter.DragCompleted += (_, _) =>
        {
            Remember();
            TookArea(area);
            Tell();
        };
        return divider;
    }
}
