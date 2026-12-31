using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A graph's picture, one way wherever a graph is drawn (the dependency map and a class diagram, a schema's diagram,
/// Aspire's graph), each keeping its own layout and what its nodes do: its nodes and their edges drawn once in their own
/// units on a layer that <see cref="PanAndZoom"/> moves and scales, so panning and zooming draw nothing again; the wheel
/// pans, with the command key zooms about the pointer, and a drag on the ground or from a node pans; a node's tip says
/// what it is, the arrow keys choose the nearest node that way, brought into view, Enter or F4 opens the chosen one, a
/// double click the one clicked; a screen reader hears the picture by the node chosen; each edge runs the one way
/// <see cref="GraphEdges.WayOf"/> lays, and the whole copies as Mermaid's text (<see cref="Mermaid"/>). UiRulesTests fails
/// a graph drawn apart from it.</summary>
public abstract class GraphPicture<TNode> : Control, IZoomed, IOwnKeys, ITellsNodes
    where TNode : notnull
{
    private Point? pressed;
    private Vector pressedOffset;
    private bool dragged;
    private TNode? pressedNode;
    private TNode? tipped;
    private TNode? chosen;

    protected GraphPicture()
    {
        View = new PanAndZoom(this, Layer, () => Drawn, () => Zoomed?.Invoke(this, EventArgs.Empty));
        VisualChildren.Add(Layer);
        LogicalChildren.Add(Layer);
        ClipToBounds = true;
        Focusable = true;
        ShownWords.SetName(this, ToolWindows.ToolWindowWords.GraphTab);
        ToolTip.SetPlacement(this, PlacementMode.Custom);
        ToolTip.SetCustomPopupPlacementCallback(this, Beside);
        // After a node's own part (Aspire's button) takes the press or its release, so a drag from it pans too and ends.
        AddHandler(PointerPressedEvent, Press, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, Release, handledEventsToo: true);
    }

    /// <summary>A ground that takes the pointer wherever no node stands, so a drag or the wheel there reaches the picture.</summary>
    public override void Render(DrawingContext context) => context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));

    /// <summary>The layer its nodes and edges are drawn on, in the graph's own units.</summary>
    protected Panel Layer { get; } = new() { RenderTransformOrigin = RelativePoint.TopLeft };

    /// <summary>Where the layer stands in the control.</summary>
    protected PanAndZoom View { get; }

    /// <summary>Its nodes and their boxes, in the graph's own units.</summary>
    protected abstract IEnumerable<(TNode Node, Rect Box)> Placed { get; }

    /// <summary>What it shows, in the graph's own units, which Fit shows whole.</summary>
    protected abstract Rect Drawn { get; }

    /// <summary>The room in which Fit shows the whole graph as large as it is.</summary>
    internal Size Whole => new(Drawn.Width + (2 * Gaps.Wide), Drawn.Height + (2 * Gaps.Wide));

    /// <summary>A node's name, as a screen reader hears the picture while it is chosen.</summary>
    protected abstract Words NameOf(TNode node);

    /// <summary>What a node's tip says; null for a node with none.</summary>
    protected abstract Words? TipOf(TNode node);

    /// <summary>The graph as it is drawn, as Mermaid's text to put in a document (<see cref="Passenger.App.Mermaid"/>); none
    /// where it shows nothing.</summary>
    public abstract string? Mermaid();

    /// <summary>The zoom changed.</summary>
    public event EventHandler? Zoomed;

    /// <summary>The node chosen, by a click or the arrow keys, which a screen reader hears the picture by, told as its tip
    /// says it while the picture has the keys.</summary>
    public TNode? Chosen
    {
        get => chosen;
        set
        {
            if (EqualityComparer<TNode?>.Default.Equals(chosen, value))
            {
                return;
            }
            chosen = value;
            OnChosen();
            if (IsFocused && value is { } node)
            {
                Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(TipOf(node) ?? NameOf(node), Urgency.Polite, this);
            }
        }
    }

    /// <summary>The node chosen changed: what marks it is drawn again.</summary>
    protected virtual void OnChosen()
    {
    }

    /// <summary>A node chosen by the keys or a click: chosen, as a graph whose choice its owner keeps overrides.</summary>
    protected virtual void Choose(TNode node) => Chosen = node;

    /// <summary>A node to open: double clicked, or chosen as Enter or F4 was pressed.</summary>
    protected virtual void Open(TNode node)
    {
    }

    public double Zoom => View.Zoom;

    /// <summary>The zoom's keys are the picture's ahead of the keymap's, where macOS's Command and minus is Back too.</summary>
    public bool TakesKey(KeyEventArgs e) => ZoomBar.CommandFor(this, e) is not null;

    public void ZoomIn() => ZoomKept(ZoomedPicture.StepIn(View.Zoom));

    public void ZoomOut() => ZoomKept(ZoomedPicture.StepOut(View.Zoom));

    public void ActualSize() => ZoomKept(1);

    /// <summary>Zooms to <paramref name="to"/> about the chosen node where it stands in view, then shows it whole, else about
    /// the drawing's top left where that does, else the middle, the drawing kept in view as every zoom keeps it
    /// (<see cref="PanAndZoom.ZoomAbout"/>).</summary>
    private void ZoomKept(double to)
    {
        fitted = false;
        Rect view = new(Bounds.Size);
        Point corner = new((Drawn.X * View.Zoom) + View.Offset.X, (Drawn.Y * View.Zoom) + View.Offset.Y);
        if (Chosen is { } node && Shown(node) is { } shown && view.Contains(shown.Center))
        {
            View.ZoomAbout(to, shown.Center);
            Reveal(node);
            return;
        }
        View.ZoomAbout(to, view.Contains(corner) ? corner : view.Center);
    }

    /// <summary>Whether the view stands as Fit left it, which a new size fits again; the person's pan or zoom leaves it.</summary>
    private bool fitted;

    /// <summary>The view moved by the person or the keys, no longer fitted.</summary>
    private void Moved(Action move)
    {
        fitted = false;
        move();
    }

    /// <summary>A graph fitted fits its new room as its pane is given another size.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (fitted)
        {
            FitWhenArranged();
        }
    }

    /// <summary>The zoom at which the whole graph fits, centred, never enlarged.</summary>
    public void Fit() => FitTo(Bounds.Size, 0);

    /// <summary>Fits the graph as it is next arranged, laid out anew: in view whole however large it came out, but no
    /// smaller than <see cref="FitsNoSmallerThan"/>.</summary>
    public void FitWhenArranged()
    {
        fitting = true;
        InvalidateArrange();
    }

    private bool fitting;

    /// <summary>The least zoom a graph fitted by itself (as it is laid out, as its pane changes size) is shown at, the
    /// drawing's top left in view where the whole is not, where its first node stands: none by default.</summary>
    protected virtual double FitsNoSmallerThan => 0;

    private void FitTo(Size room, double least)
    {
        Rect content = Drawn;
        if (content.Width <= 0 || room.Width <= 0)
        {
            return;
        }
        double whole = Math.Min(1, Math.Min(room.Width / (content.Width + (2 * Gaps.Wide)), room.Height / (content.Height + (2 * Gaps.Wide))));
        View.Zoom = Math.Max(whole, Math.Min(1, least));
        View.Offset = View.Zoom > whole
            ? new Vector(Gaps.Wide - (content.X * View.Zoom), Gaps.Wide - (content.Y * View.Zoom))
            : new Vector(((room.Width - (content.Width * View.Zoom)) / 2) - (content.X * View.Zoom), ((room.Height - (content.Height * View.Zoom)) / 2) - (content.Y * View.Zoom));
        View.Place();
        fitted = true;
        Zoomed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Where a node stands in the control as it is shown now.</summary>
    public Rect? Shown(TNode node) => BoxOf(node) is { } box
        ? new Rect((box.X * View.Zoom) + View.Offset.X, (box.Y * View.Zoom) + View.Offset.Y, box.Width * View.Zoom, box.Height * View.Zoom)
        : null;

    /// <summary>The nodes as the picture shows them now, each by its name and where it stands in the control.</summary>
    IEnumerable<(Words Name, Rect Box)> ITellsNodes.Told => [.. Placed.Select(placed => (NameOf(placed.Node), Shown(placed.Node) ?? default))];

    /// <summary>Pans the least that shows the whole of a node, or its top left where it is larger than the view.</summary>
    public void Reveal(TNode node)
    {
        if (Shown(node) is not { } shown || Bounds.Width <= 0)
        {
            return;
        }
        double x = shown.Left < Gaps.Wide || shown.Width > Bounds.Width - (2 * Gaps.Wide) ? Gaps.Wide - shown.Left
            : shown.Right > Bounds.Width - Gaps.Wide ? Bounds.Width - Gaps.Wide - shown.Right : 0;
        double y = shown.Top < Gaps.Wide || shown.Height > Bounds.Height - (2 * Gaps.Wide) ? Gaps.Wide - shown.Top
            : shown.Bottom > Bounds.Height - Gaps.Wide ? Bounds.Height - Gaps.Wide - shown.Bottom : 0;
        if (x != 0 || y != 0)
        {
            fitted = false;
            View.Offset += new Vector(x, y);
            View.Place();
        }
    }

    /// <summary>The node at a point of the graph, in its own units: the last placed whose box holds it.</summary>
    protected virtual TNode? NodeAt(Point at)
    {
        TNode? found = default;
        foreach ((TNode node, Rect box) in Placed)
        {
            if (box.Contains(at))
            {
                found = node;
            }
        }
        return found;
    }

    /// <summary>The node at a point of the control, as it is shown now.</summary>
    public TNode? NodeAtShown(Point at) => NodeAt(View.ToContent(at));

    private Rect? BoxOf(TNode node)
    {
        foreach ((TNode placed, Rect box) in Placed)
        {
            if (EqualityComparer<TNode>.Default.Equals(placed, node))
            {
                return box;
            }
        }
        return null;
    }

    /// <summary>A node pressed: what pressing it does beside choosing it (a diagram's box picked up to move).</summary>
    protected virtual void Pressed(TNode node, Point at)
    {
    }

    /// <summary>A node pressed and dragged by <paramref name="moved"/> in the control: true where it moves the node, false
    /// where the drag pans the picture as on its ground.</summary>
    protected virtual bool Dragged(TNode node, Vector moved) => false;

    /// <summary>The press let go: <paramref name="node"/> clicked where it was not dragged, or left where it was moved.</summary>
    protected virtual void Released(TNode node, Point at, bool wasDragged)
    {
        if (!wasDragged)
        {
            Choose(node);
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Layer.Measure(Size.Infinity);
        return default;
    }

    /// <summary>Where the layer is laid out, in the graph's own units: as large as its parts ask by default.</summary>
    protected virtual Rect LayerBox => new(Layer.DesiredSize);

    protected override Size ArrangeOverride(Size finalSize)
    {
        Layer.Arrange(LayerBox);
        if (fitting && finalSize.Width > 0)
        {
            fitting = false;
            FitTo(finalSize, FitsNoSmallerThan);
        }
        View.Place();
        return finalSize;
    }

    /// <summary>A press on the picture: on a node it chooses, picks up or opens it, and on the ground or a node's own part
    /// that took it, a drag from it pans.</summary>
    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        Focus();
        Point at = e.GetPosition(this);
        if (e.Handled)
        {
            pressed = at;
            pressedOffset = View.Offset;
            dragged = false;
            pressedNode = default;
            return;
        }
        TNode? node = NodeAtShown(at);
        e.Handled = true;
        if (e.ClickCount == 2 && node is not null && OpensOnDoubleClick(node, at))
        {
            Open(node);
            return;
        }
        pressed = at;
        pressedOffset = View.Offset;
        dragged = false;
        pressedNode = node;
        if (node is not null)
        {
            Pressed(node, at);
        }
        e.Pointer.Capture(this);
    }

    /// <summary>Whether one node stands within another, which the arrow keys pass over from either: none does by default.</summary>
    protected virtual bool Within(TNode inner, TNode outer) => false;

    /// <summary>The part of a node's box the arrow keys measure it by: all of it by default, an open container's header.</summary>
    protected virtual Rect KeyedBy(TNode node, Rect box) => box;

    /// <summary>Whether the arrow keys step from one node to another: to any by default.</summary>
    protected virtual bool StepsBetween(TNode from, TNode to) => true;

    /// <summary>Whether a double click on a node opens it, not a part of it of its own (a node's chevron).</summary>
    protected virtual bool OpensOnDoubleClick(TNode node, Point at) => true;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point at = e.GetPosition(this);
        if (pressed is { } from)
        {
            Vector moved = at - from;
            if (!dragged && Docking.DragGesture.Drags(moved))
            {
                dragged = true;
                bool whole = fitted;
                HeldDrag.Begin(this, () => Abandon(whole));
            }
            if (dragged && (pressedNode is null || !Dragged(pressedNode, moved)))
            {
                // Taken from a node's own part that took the press, so its click does not follow the drag.
                e.Pointer.Capture(this);
                fitted = false;
                View.Offset = pressedOffset + moved;
                View.Place();
            }
            return;
        }
        TNode? over = NodeAtShown(at);
        if (!EqualityComparer<TNode?>.Default.Equals(over, tipped))
        {
            tipped = over;
            ShownWords.Set(this, ToolTip.TipProperty, over is null ? null : TipOf(over));
        }
    }

    /// <summary>A drag Escape ended: the node carried is back where it stood, or the picture where it was panned from.</summary>
    private void Abandon(bool whole)
    {
        pressed = null;
        if (pressedNode is { } node)
        {
            Abandoned(node);
        }
        pressedNode = default;
        fitted = whole;
        View.Offset = pressedOffset;
        View.Place();
    }

    /// <summary>A node picked up is put back where it stood, its drag ended by Escape.</summary>
    protected virtual void Abandoned(TNode node)
    {
    }

    /// <summary>The press let go, wherever its release was taken.</summary>
    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (pressed is not { } at)
        {
            return;
        }
        pressed = null;
        if (e.Pointer.Captured == this)
        {
            e.Pointer.Capture(null);
        }
        if (pressedNode is { } node)
        {
            pressedNode = default;
            Released(node, at, dragged);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        fitted = false;
        View.Wheel(e);
    }

    /// <summary>The zoom's keys, the arrows choosing the nearest node that way among those it steps to, by the part of each
    /// they measure (<see cref="KeyedBy"/>), none it stands within or holds, brought into view, and Enter or F4 opening the
    /// chosen one.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (ZoomBar.CommandFor(this, e) is { } zoom)
        {
            Moved(zoom);
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.None && e.Key is ListKeys.OpenKey or ListKeys.SourceKey && chosen is { } open)
        {
            Open(open);
            e.Handled = true;
        }
        else if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            (int across, int down) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), _ => (0, 1) };
            IEnumerable<(TNode Node, Rect Box)> among = chosen is not { } from ? Placed
                : Placed.Where(p => EqualityComparer<TNode>.Default.Equals(p.Node, from) || (!Within(p.Node, from) && !Within(from, p.Node) && StepsBetween(from, p.Node)));
            if (GraphNodes.Toward([.. among.Select(p => (p.Node, Keyed: KeyedBy(p.Node, p.Box))).Select(p => (p.Node, new GraphBox(p.Keyed.X, p.Keyed.Y, p.Keyed.Width, p.Keyed.Height)))],
                chosen, across, down) is { } next)
            {
                Choose(next);
                Reveal(next);
            }
            e.Handled = true;
        }
    }

    /// <summary>A node's tip beside the node, never over its own rows: right of it, else left, then below or above it from
    /// its left, from its right or slid along to fit, the first place in the picture that covers no other node, else the
    /// one in it covering least of them, else right of it.</summary>
    private void Beside(CustomPopupPlacement placement)
    {
        if (tipped is not { } node || Shown(node) is not { } shown || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }
        // The control's bounds in the top level's coordinates, which the places in its own are scaled to.
        Rect bounds = placement.AnchorRectangle;
        (double scaleX, double scaleY) = (bounds.Width / Bounds.Width, bounds.Height / Bounds.Height);
        Size tip = new(placement.PopupSize.Width / scaleX, placement.PopupSize.Height / scaleY);
        Rect view = new(Bounds.Size);
        Rect[] others = [.. Placed.Where(p => !EqualityComparer<TNode>.Default.Equals(p.Node, node) && !Within(node, p.Node) && !Within(p.Node, node))
            .Select(p => Shown(p.Node)).OfType<Rect>()];
        double slid = Math.Clamp(shown.X, Gaps.Small, Math.Max(Gaps.Small, view.Width - Gaps.Small - tip.Width));
        (double right, double left) = (shown.Right + Gaps.Small, shown.X - Gaps.Small - tip.Width);
        (double below, double above) = (shown.Bottom + Gaps.Small, shown.Y - Gaps.Small - tip.Height);
        Rect[] places = [.. ((Point[])[new(right, shown.Y), new(left, shown.Y), new(shown.X, below), new(shown.Right - tip.Width, below), new(slid, below),
            new(shown.X, above), new(shown.Right - tip.Width, above), new(slid, above)]).Select(place => new Rect(place, tip))];
        double Covered(Rect place) => others.Sum(other => other.Intersect(place) is { Width: > 0, Height: > 0 } over ? over.Width * over.Height : 0);
        Rect[] inView = [.. places.Where(view.Contains)];
        Point at = inView.Length == 0 ? places[0].TopLeft : inView.MinBy(Covered).TopLeft;
        placement.AnchorRectangle = new Rect(bounds.X + (at.X * scaleX), bounds.Y + (at.Y * scaleY), 1, 1);
        placement.Anchor = PopupAnchor.TopLeft;
        placement.Gravity = PopupGravity.BottomRight;
        placement.ConstraintAdjustment = PopupPositionerConstraintAdjustment.SlideX | PopupPositionerConstraintAdjustment.SlideY;
        placement.Offset = default;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GraphPeer(this);

    /// <summary>The picture as a screen reader meets it: a group named by the node chosen, else by its own name, its help what
    /// the chosen node's tip says.</summary>
    private sealed class GraphPeer(GraphPicture<TNode> owner) : ControlAutomationPeer(owner)
    {
        protected override string? GetNameCore() => owner.chosen is { } node ? owner.NameOf(node).Shown : base.GetNameCore();

        protected override string? GetHelpTextCore() => owner.chosen is { } node && owner.TipOf(node) is { } tip ? tip.Shown : base.GetHelpTextCore();

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;
    }
}

/// <summary>A graph's picture, whatever its nodes are, told by them.</summary>
internal interface ITellsNodes
{
    IEnumerable<(Words Name, Rect Box)> Told { get; }
}
