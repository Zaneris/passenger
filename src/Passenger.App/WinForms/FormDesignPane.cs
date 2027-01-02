using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace.WinForms;

namespace Passenger.App.WinForms;

/// <summary>A form's design beside its code, or alone in the editor's place: a header naming what the designer is doing, with
/// the Toolbox's and the Properties window's buttons, what it could not make of the code over the frame, and the frame as Windows Forms draws it, a unit
/// of the code a unit of the window's, as finely as its screen where the system draws so. A click on the frame chooses the component under it, outlined with grab handles;
/// a drag moves it (into the container it is dropped on), a handle's drag resizes it, each asked of the window as an edit
/// (<see cref="EditRequested"/>), its outline drawn meanwhile; a double click hooks its default event. With the keys, Tab
/// and Shift+Tab go from component to component and Escape to the one holding it, the arrows move it a unit and Shift with
/// them sizes it; anything else typed goes to its property (FormDesignPane.Typing.cs). Several of one holder are chosen
/// together (FormDesignPane.Several.cs).</summary>
public sealed partial class FormDesignPane : DockPanel
{
    /// <summary>How far the outline stands outside the box it outlines.</summary>
    public const double OutlineWidth = ElementOutline.Breadth;

    /// <summary>A grab handle's side.</summary>
    public const double HandleSize = 7;

    /// <summary>The handles' places on a box, as fractions of its width and height: the corners and the middles of its sides.</summary>
    private static readonly (double X, double Y)[] Places = [(0, 0), (0.5, 0), (1, 0), (1, 0.5), (1, 1), (0.5, 1), (0, 1), (0, 0.5)];

    private readonly FormDesign design;
    private readonly DesignHeader header;
    private readonly Banner notes = Banner.Wrapping(error: true);
    private readonly Image image;
    private readonly Canvas marks;

    /// <summary>Over each control the design could not draw, why, in its place.</summary>
    private readonly Canvas stopped = new();
    private readonly ElementOutline outline;
    private readonly Border edge;
    private readonly ScrollViewer room;
    private readonly ToolWindows.EmptyState waiting;
    private readonly Border ghost;

    /// <summary>The component tray: what the form holds that draws nothing (a timer, a tooltip), a toggle each.</summary>
    private readonly WrapPanel tray = new() { IsVisible = false };
    private readonly Border[] handles = new Border[Places.Length];

    /// <summary>The lines shown where a dragged box snapped, made as many as a drag has needed.</summary>
    private readonly List<Border> guides = [];

    /// <summary>A press on the frame: what it took (a component, or one of its handles, -1 for none), where, whether it has become
    /// a drag, and whether that draws a frame on the component's ground rather than moving it, beside those chosen where it adds.</summary>
    private sealed record Press(DesignedBox Box, int Handle, Point Start, bool Dragging, bool Frames, bool Adds);

    private Press? pressed;

    /// <summary>The window the design is shown in, whose screen's pixels it is drawn for.</summary>
    private TopLevel? shownOn;

    /// <summary>What the pane last said it needs.</summary>
    private double needed;

    /// <param name="request">Asks for one of the window's actions: the header's Toolbox and Properties.</param>
    public FormDesignPane(FormDesign design, Action<string> request)
    {
        this.design = design;
        Focusable = true;
        ShownWords.Set(this, AutomationProperties.NameProperty, FormWords.DesignOf(Words.Verbatim(design.Files.Class[(design.Files.Class.LastIndexOf('.') + 1)..])));
        // Asked of the bar, it is asked of this design, which takes the keys.
        orders = ToolButtons.Toggle(AppActions.FormTabOrder, IconKeys.TabOrder, ActionTitles.FormTabOrder, action =>
        {
            orders!.IsChecked = Ordering;
            Focus();
            request(action);
        });
        header = new DesignHeader(FormWords.Design, [AppActions.ShowToolbox, AppActions.ShowProperties], request, orders);
        image = new Image { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);
        outline = new ElementOutline();
        ghost = new Border { BorderThickness = new Thickness(Hairlines.Width), IsVisible = false, IsHitTestVisible = false };
        ghost.Bind(Border.BorderBrushProperty, ghost.GetResourceObservable(TokenKeys.Accent));
        marks = new Canvas { IsHitTestVisible = false, Children = { outline, ghost, composing } };
        HearTyping();
        for (int i = 0; i < handles.Length; i++)
        {
            Border handle = new() { Width = HandleSize, Height = HandleSize, BorderThickness = new Thickness(Hairlines.Width), IsVisible = false };
            handle.Bind(Border.BorderBrushProperty, handle.GetResourceObservable(TokenKeys.Accent));
            handle.Bind(Border.BackgroundProperty, handle.GetResourceObservable(TokenKeys.Editor_Background));
            handles[i] = handle;
            marks.Children.Add(handle);
        }
        Panel framed = new() { Children = { image, stopped, marks, MakeStrips(request), numbers } };
        edge = new DesignEdge(framed);
        room = new ScrollViewer { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = edge };
        room.SizeChanged += (_, _) => ShowStrips();
        waiting = new ToolWindows.EmptyState { MaxWidth = 320, HorizontalAlignment = HorizontalAlignment.Center };
        Panel view = new() { ClipToBounds = true, Background = Brushes.Transparent, Children = { room, waiting } };
        // The view takes the presses, so a handle standing past the frame's edge is grabbed too.
        view.PointerPressed += OnFramePressed;
        view.PointerMoved += OnFrameMoved;
        view.PointerReleased += OnFrameReleased;
        view.PointerCaptureLost += (_, _) => EndDrag();
        view.DoubleTapped += (_, e) =>
        {
            // A double click on a tab brings its page as a click does, and hooks nothing.
            if (design.Frame is not null && ordering is null && e.KeyModifiers == KeyModifiers.None && ComponentAt(e.GetPosition(image)) is { DefaultEvent: not null } box && TabAt(box, e.GetPosition(image)) is null)
            {
                e.Handled = true;
                DefaultEventRequested?.Invoke(this, box);
            }
        };
        SetDock(header.Bar, Dock.Top);
        SetDock(notes, Dock.Top);
        Border trayed = new() { Child = tray, BorderThickness = Hairlines.Above, Padding = new Thickness(Gaps.Normal, Gaps.Small) };
        trayed.Bind(Border.BorderBrushProperty, trayed.GetResourceObservable(TokenKeys.Divider));
        trayed.Bind(IsVisibleProperty, tray.GetObservable(IsVisibleProperty));
        SetDock(trayed, Dock.Bottom);
        Children.Add(header.Bar);
        Children.Add(notes);
        Children.Add(trayed);
        Children.Add(view);
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
        design.Changed += (_, _) => Show();
        AttachedToVisualTree += (_, _) =>
        {
            shownOn = TopLevel.GetTopLevel(this);
            shownOn?.ScalingChanged += OnScalingChanged;
            OnScalingChanged(shownOn, EventArgs.Empty);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            shownOn?.ScalingChanged -= OnScalingChanged;
            shownOn = null;
        };
        Show();
    }

    private void OnScalingChanged(object? sender, EventArgs e) => design.Scaling = shownOn?.RenderScaling ?? design.Scaling;

    /// <summary>A component was chosen on the frame, by the pointer or the keys; raised on the UI thread.</summary>
    public event EventHandler<DesignedBox>? ComponentChosen;

    /// <summary>A gesture or a key asks for an edit of the design; raised on the UI thread.</summary>
    public event EventHandler<DesignEdit>? EditRequested;

    /// <summary>A double click on a component asks for its default event's handler, hooked and gone to.</summary>
    public event EventHandler<DesignedBox>? DefaultEventRequested;

    public FormDesign Design => design;

    /// <summary>The frame shown.</summary>
    public Image Frame => image;

    /// <summary>The width the pane needs to show the form whole, drawn at its size with its edge round it; 0 with no drawing.</summary>
    public double Needs => design.Frame is null ? 0 : image.Width + (2 * (edge.Margin.Left + edge.BorderThickness.Left));

    /// <summary>What the pane needs to show the form whole changed (<see cref="Needs"/>).</summary>
    public event EventHandler? NeedsChanged;

    /// <summary>The field of the component to choose, whether the frame draws it yet or not.</summary>
    private string? wanted;

    /// <summary>The component chosen, outlined; null while none is.</summary>
    public DesignedBox? Chosen { get; private set; }

    /// <summary>What the pane says over the frame of the code it could not draw; null while it says nothing.</summary>
    public string? NotesShown => notes.Said;

    /// <summary>A point of the window's (<paramref name="pointer"/>'s) as a point of the frame, where the frame is shown there;
    /// null elsewhere.</summary>
    public Point? FrameAt(PointerEventArgs pointer)
    {
        if (design.Frame is null || !image.IsEffectivelyVisible)
        {
            return null;
        }
        Point at = pointer.GetPosition(image);
        return at.X >= 0 && at.Y >= 0 && at.X < image.Width && at.Y < image.Height ? new Point(Math.Round(at.X), Math.Round(at.Y)) : null;
    }

    /// <summary>Marks where a Toolbox item dragged over the frame would go, a box of a button's size there; none hides the mark.</summary>
    public void ShowDrop(Point? at)
    {
        ghost.IsVisible = at is not null;
        if (at is { } place)
        {
            Canvas.SetLeft(ghost, place.X);
            Canvas.SetTop(ghost, place.Y);
            ghost.Width = 75;
            ghost.Height = 23;
        }
    }

    /// <summary>Chooses a component by its field (empty for the root), outlining it; none where the frame has no such one.</summary>
    public void Choose(string? field)
    {
        if (wanted != field)
        {
            beside.Clear();
        }
        // Kept by its field, so one the frame does not draw yet (made, renamed) is chosen as the next frame draws it.
        wanted = field;
        // One drawn nowhere (a menu's item, a column, a tab page not shown) is chosen too, outlined nowhere.
        Chosen = field is null ? null : design.Components.FirstOrDefault(c => c.Field == field);
        ShowOutline();
    }

    /// <summary>The deepest component drawn at a point of the frame, in its pixels, under the front-most of those that hold it;
    /// the root where none other is.</summary>
    public DesignedBox? ComponentAt(Point point) => Under(point, []).LastOrDefault();

    /// <summary>The components drawn at a point, from the root inward: of each one's boxes, listed front first as Windows Forms
    /// orders a holder's controls, the first there (those being moved passed over, with what they hold).</summary>
    private List<DesignedBox> Under(Point point, IReadOnlyCollection<string> passing)
    {
        List<DesignedBox> under = [];
        for (DesignedBox? at = design.Components.FirstOrDefault(c => c.Parent is null && There(c)); at is not null;
            at = design.Components.FirstOrDefault(c => c.Parent == at.Field && !passing.Contains(c.Field) && There(c)))
        {
            under.Add(at);
        }
        return under;

        bool There(DesignedBox box) => box.Width > 0 && new Rect(box.X, box.Y, box.Width, box.Height).Contains(point);
    }

    /// <summary>The page of a tab control whose tab is at a point of the frame; null where none is.</summary>
    private DesignedBox? TabAt(DesignedBox tabs, Point at) => design.Components.FirstOrDefault(c => c.Parent == tabs.Field && c.Tab is { } tab
        && new Rect(tab.X, tab.Y, tab.Width, tab.Height).Contains(at));

    /// <summary>The field of the container what is added or pasted goes into: the one chosen, a tab control's page shown, else the
    /// chosen component's holder; the form where none is chosen.</summary>
    public string Holder => Chosen is not { Holds: true } holder ? Chosen?.Parent ?? string.Empty
        : design.Components.FirstOrDefault(c => c.Parent == holder.Field && c is { Tab: not null, Width: > 0 })?.Field ?? holder.Field;

    private void OnFramePressed(object? sender, PointerPressedEventArgs e)
    {
        if (design.Frame is null)
        {
            return;
        }
        if (e.GetCurrentPoint(image).Properties.IsRightButtonPressed)
        {
            // The menu that follows is of the component pressed, as the design has the keys.
            if (ComponentAt(e.GetPosition(image)) is { } under && under.Field != Chosen?.Field)
            {
                PickedAmong(under);
            }
            Focus();
            return;
        }
        if (!e.GetCurrentPoint(image).Properties.IsLeftButtonPressed)
        {
            return;
        }
        Point at = e.GetPosition(image);
        if (ordering is not null)
        {
            e.Handled = true;
            if (ComponentAt(at) is { } numbered)
            {
                Number(numbered);
            }
            return;
        }
        bool adds = (e.KeyModifiers & (KeyModifiers.Shift | (CommandKey.IsCmd ? KeyModifiers.Meta : KeyModifiers.Control))) != 0;
        int handle = adds ? -1 : HandleAt(at);
        DesignedBox? on = handle < 0 ? ComponentAt(at) : Chosen;
        if (on is null)
        {
            return;
        }
        e.Handled = true;
        bool frames = handle < 0 && Frames(on);
        if (handle < 0)
        {
            if (TabAt(on, at) is { Width: 0 } page)
            {
                design.Bring(page);
            }
            if (!adds)
            {
                PickedAmong(on);
            }
            else if (!Toggled(on))
            {
                // On the ground those chosen stand on, a frame adds to them.
                adds = frames && Chosen?.Parent == on.Field;
                if (!adds)
                {
                    Picked(on);
                }
            }
            else
            {
                return;
            }
        }
        TakeKeys();
        pressed = new Press(on, handle, at, false, frames, adds);
        e.Pointer.Capture((IInputElement?)sender);
    }

    private void OnFrameMoved(object? sender, PointerEventArgs e)
    {
        Point at = e.GetPosition(image);
        if (pressed is not { } press)
        {
            ((Control)sender!).Cursor = PointerFor(at);
            return;
        }
        if (!press.Dragging && (!Docking.DragGesture.Drags(at - press.Start) || press.Handle < 0 && press.Box.Parent is null && !press.Frames))
        {
            return;
        }
        if (!press.Dragging)
        {
            HeldDrag.Begin(this, EndDrag);
        }
        pressed = press with { Dragging = true };
        (Rect box, IReadOnlyList<DesignSnapping.Guide> met) = press.Frames ? (Drawn(press, at), []) : Held(press, at);
        ShowGuides(met);
        if (!press.Frames && press.Handle < 0)
        {
            ShowBeside(box.X - press.Box.X, box.Y - press.Box.Y);
        }
        Canvas.SetLeft(ghost, box.X);
        Canvas.SetTop(ghost, box.Y);
        ghost.Width = Math.Max(1, box.Width);
        ghost.Height = Math.Max(1, box.Height);
        ghost.IsVisible = true;
    }

    private void OnFrameReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (pressed is not { Dragging: true } press)
        {
            EndDrag();
            return;
        }
        Point at = e.GetPosition(image);
        Rect box = press.Frames ? Drawn(press, at) : Held(press, at).Box;
        EndDrag();
        e.Handled = true;
        if (press.Frames)
        {
            Framed(press.Box, box, press.Adds);
            return;
        }
        if (press.Handle >= 0)
        {
            EditRequested?.Invoke(this, new DesignEdit(DesignEditKinds.Resize)
            {
                Components = [press.Box.Field], X = (int)box.X, Y = (int)box.Y, Width = (int)Math.Max(1, box.Width), Height = (int)Math.Max(1, box.Height),
            });
            return;
        }
        string? into = ContainerAt(at) is { } container && container.Field != press.Box.Parent ? container.Field : null;
        MoveChosen((int)(box.X - press.Box.X), (int)(box.Y - press.Box.Y), into);
    }

    /// <summary>Whether a drag from a component draws a frame on its ground: what holds controls, but for one that is chosen
    /// already, which moves, where it can (the form, a tab page and a holder's own part never do).</summary>
    private bool Frames(DesignedBox on) => on.Holds && (!FormArranging.Joins(on) || on.Tab is not null || AllChosen.All(c => c.Field != on.Field));

    /// <summary>The handles' pointers, in the order of <see cref="Places"/>.</summary>
    private static readonly StandardCursorType[] Sizing = [StandardCursorType.TopLeftCorner, StandardCursorType.TopSide, StandardCursorType.TopRightCorner, StandardCursorType.RightSide,
        StandardCursorType.BottomRightCorner, StandardCursorType.BottomSide, StandardCursorType.BottomLeftCorner, StandardCursorType.LeftSide];

    private readonly Dictionary<StandardCursorType, Cursor> pointers = [];

    /// <summary>What a press at a point would begin, by its pointer: a control's move, a side's or a corner's, a frame's drawing;
    /// the usual one where a drag does nothing.</summary>
    private Cursor? PointerFor(Point at)
    {
        StandardCursorType? kind = design.Frame is null ? null : HandleAt(at) is >= 0 and var handle ? Sizing[handle]
            : ComponentAt(at) is not { } on ? null : Frames(on) ? StandardCursorType.Cross : FormArranging.Joins(on) ? StandardCursorType.SizeAll : null;
        return kind is not { } shown ? null : pointers.TryGetValue(shown, out Cursor? made) ? made : pointers[shown] = new Cursor(shown);
    }

    private void EndDrag()
    {
        pressed = null;
        ghost.IsVisible = false;
        ShowGuides([]);
        ShowBeside(0, 0);
    }

    /// <summary>A pressed box as the pointer has dragged it, held to the snap lines near it in the holder it would be dropped in
    /// (a resize's, its own holder), and the lines it met.</summary>
    private (Rect Box, IReadOnlyList<DesignSnapping.Guide> Guides) Held(Press press, Point at)
    {
        DesignedBox? own = design.Components.FirstOrDefault(c => c.Field == press.Box.Parent);
        DesignedBox? holder = press.Handle < 0 ? ContainerAt(at) ?? own : own;
        DesignSnapping.Sides sides = press.Handle < 0 ? DesignSnapping.Sides.All
            : Places[press.Handle] is var (x, y) ? new DesignSnapping.Sides(x == 0, y == 0, x == 1, y == 1) : DesignSnapping.Sides.All;
        // Those that move with it hold it to nothing.
        IReadOnlyList<DesignedBox> others = beside.Count == 0 || press.Handle >= 0 ? design.Components : [.. design.Components.Where(c => !beside.Contains(c.Field))];
        return DesignSnapping.Snapped(others, press.Box, holder, Dragged(press, at), sides);
    }

    /// <summary>The snap lines a drag met drawn over the frame, a hairline each; the rest hidden.</summary>
    private void ShowGuides(IReadOnlyList<DesignSnapping.Guide> met)
    {
        while (guides.Count < met.Count)
        {
            Border made = new() { IsHitTestVisible = false };
            made.Bind(Border.BackgroundProperty, made.GetResourceObservable(TokenKeys.Accent));
            guides.Add(made);
            marks.Children.Add(made);
        }
        for (int i = 0; i < guides.Count; i++)
        {
            Border line = guides[i];
            line.IsVisible = i < met.Count;
            if (line.IsVisible)
            {
                DesignSnapping.Guide guide = met[i];
                Canvas.SetLeft(line, guide.Down ? guide.At : guide.From);
                Canvas.SetTop(line, guide.Down ? guide.From : guide.At);
                line.Width = guide.Down ? Hairlines.Width : guide.To - guide.From;
                line.Height = guide.Down ? guide.To - guide.From : Hairlines.Width;
            }
        }
    }

    /// <summary>A pressed box as the pointer has dragged it: moved whole, or by the handle taken, in whole units of the frame.</summary>
    private static Rect Dragged(Press press, Point at)
    {
        double dx = Math.Round(at.X - press.Start.X);
        double dy = Math.Round(at.Y - press.Start.Y);
        DesignedBox box = press.Box;
        if (press.Handle < 0)
        {
            return new Rect(box.X + dx, box.Y + dy, box.Width, box.Height);
        }
        (double x, double y) = Places[press.Handle];
        double left = box.X + (x == 0 ? dx : 0);
        double top = box.Y + (y == 0 ? dy : 0);
        double right = box.X + box.Width + (x == 1 ? dx : 0);
        double bottom = box.Y + box.Height + (y == 1 ? dy : 0);
        return new Rect(Math.Min(left, right - 1), Math.Min(top, bottom - 1), Math.Max(1, right - left), Math.Max(1, bottom - top));
    }

    /// <summary>The chosen component's handle at a point of the frame; -1 where none is.</summary>
    private int HandleAt(Point at)
    {
        for (int i = 0; i < handles.Length; i++)
        {
            if (handles[i].IsVisible && new Rect(Canvas.GetLeft(handles[i]), Canvas.GetTop(handles[i]), HandleSize, HandleSize).Inflate(1).Contains(at))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The deepest component holding controls at a point of the frame that those chosen, dropped there, may go into: never
    /// one of them nor one they hold.</summary>
    private DesignedBox? ContainerAt(Point at) => Under(at, [.. AllChosen.Select(c => c.Field)]).LastOrDefault(c => c.Holds);

    /// <summary>The arrow down since it last moved or sized something, which the system repeats while it is held.</summary>
    private Key? down;

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        down = null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        List<DesignedBox> drawn = [.. design.Components.Where(c => c.Width > 0 || InTray(c))];
        if (e.Handled || drawn.Count == 0)
        {
            return;
        }
        if (e.KeyModifiers == KeyModifiers.None && (ordering is not null ? OrderingTakes(e) : Walked(e.Key)))
        {
            e.Handled = true;
            return;
        }
        int at = Chosen is { } chosen ? drawn.FindIndex(c => c.Field == chosen.Field) : -1;
        DesignedBox? next = (e.Key, e.KeyModifiers) switch
        {
            (Key.Tab, KeyModifiers.None) => drawn[(at + 1) % drawn.Count],
            (Key.Tab, KeyModifiers.Shift) => drawn[(at <= 0 ? drawn.Count : at) - 1],
            (Key.Escape, KeyModifiers.None) when Chosen?.Parent is { } parent => drawn.FirstOrDefault(c => c.Field == parent),
            _ => null,
        };
        if (next is not null)
        {
            e.Handled = true;
            Picked(next);
            return;
        }
        (int dx, int dy) = e.Key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0),
        };
        if (Chosen is not { } box || (dx, dy) == (0, 0) || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            return;
        }
        e.Handled = true;
        bool held = down == e.Key;
        down = e.Key;
        if (e.KeyModifiers == KeyModifiers.Shift)
        {
            SizeChosen(dx, dy, held);
        }
        else if (box.Parent is not null)
        {
            MoveChosen(dx, dy, into: null, held);
        }
    }

    private void Picked(DesignedBox chosen)
    {
        beside.Clear();
        Chosen = chosen;
        wanted = chosen.Field;
        ShowOutline();
        ComponentChosen?.Invoke(this, chosen);
        TakeKeys();
    }

    /// <summary>Whether a component is in the tray, drawn nowhere on the form.</summary>
    public static bool InTray(DesignedBox box) => box is { Width: 0, Parent: null, Field.Length: > 0 };

    private void ShowOutline()
    {
        ShowStrips();
        ShowBeside(0, 0);
        ShowComposed();
        foreach (ToggleButton toggle in tray.Children.OfType<ToggleButton>())
        {
            toggle.IsChecked = Chosen is { } held && toggle.Tag as string == held.Field;
        }
        if (Chosen is not { Width: > 0 } box || design.Frame is null)
        {
            outline.IsVisible = false;
            foreach (Border handle in handles)
            {
                handle.IsVisible = false;
            }
            return;
        }
        outline.Around(new Rect(box.X, box.Y, box.Width, box.Height));
        for (int i = 0; i < handles.Length; i++)
        {
            (double x, double y) = Places[i];
            Canvas.SetLeft(handles[i], box.X - OutlineWidth + (x * (box.Width + (2 * OutlineWidth))) - (HandleSize / 2));
            Canvas.SetTop(handles[i], box.Y - OutlineWidth + (y * (box.Height + (2 * OutlineWidth))) - (HandleSize / 2));
            // The root sizes from its far sides alone, as its place is the frame's.
            handles[i].IsVisible = box.Width > 0 && (box.Parent is not null || x == 1 || y == 1);
        }
    }

    /// <summary>The tray's toggles, one a component drawn nowhere, by its field and type; pressed, it is chosen.</summary>
    private void ShowTray()
    {
        // As the tray's places keep them, row by row.
        List<DesignedBox> held = [.. design.Components.Where(InTray).OrderBy(c => c.Y).ThenBy(c => c.X)];
        while (tray.Children.Count < held.Count)
        {
            ToggleButton made = Segments.Toggle(string.Empty);
            made.Margin = new Thickness(0, 0, Gaps.Small, 0);
            made.Click += (_, _) =>
            {
                if (design.Components.FirstOrDefault(c => c.Field == made.Tag as string) is { } box)
                {
                    Focus();
                    Picked(box);
                }
            };
            tray.Children.Add(made);
        }
        for (int i = 0; i < tray.Children.Count; i++)
        {
            Control toggle = tray.Children[i];
            toggle.IsVisible = i < held.Count;
            if (toggle.IsVisible)
            {
                toggle.Tag = held[i].Field;
                Words field = Words.Verbatim(held[i].Field);
                Words type = Words.Verbatim(held[i].Type);
                ShownWords.Set(toggle, ContentControl.ContentProperty, field);
                ShownWords.Set(toggle, ToolTip.TipProperty, FormWords.TrayTip(field, type));
                ShownWords.Set(toggle, AutomationProperties.NameProperty, FormWords.InTray(field, type));
            }
        }
        tray.IsVisible = held.Count > 0;
    }

    /// <summary>Why each control that is not drawn is not, a box over its place: its words as far as it has room, whole in its tip.</summary>
    private void ShowStopped()
    {
        List<DesignedBox> held = design.Frame is null ? [] : [.. design.Components.Where(c => c.Stopped is not null && c.Width > 0 && c.Height > 0)];
        while (stopped.Children.Count < held.Count)
        {
            WrappingWords why = new() { Classes = { StyleClasses.Caption }, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0) };
            Border made = new() { Child = why, ClipToBounds = true, BorderThickness = new Thickness(Hairlines.Width) };
            made.Bind(Border.BackgroundProperty, made.GetResourceObservable(TokenKeys.Banner));
            made.Bind(Border.BorderBrushProperty, made.GetResourceObservable(TokenKeys.Divider));
            stopped.Children.Add(made);
        }
        for (int i = 0; i < stopped.Children.Count; i++)
        {
            Border place = (Border)stopped.Children[i];
            place.IsVisible = i < held.Count;
            if (place.IsVisible)
            {
                DesignedBox box = held[i];
                Words why = box.Stopped!.Said;
                Canvas.SetLeft(place, box.X);
                Canvas.SetTop(place, box.Y);
                place.Width = box.Width;
                place.Height = box.Height;
                ShownWords.Set(place.Child!, TextBlock.TextProperty, why);
                ShownWords.Set(place, ToolTip.TipProperty, why);
            }
        }
    }

    /// <summary>What the design says in place of the controls it could not draw.</summary>
    public IEnumerable<string?> StoppedShown => stopped.Children.Where(c => c.IsVisible).Select(c => ((c as Border)?.Child as TextBlock)?.Text);

    private void Show()
    {
        Bitmap? frame = design.Frame;
        // The frame's own units, whatever pixels each was drawn with.
        DesignedBox? drawn = frame is null ? null : design.Components.FirstOrDefault(c => c.Field.Length == 0);
        SayStatus();
        image.Source = frame;
        image.Width = drawn?.Width ?? 0;
        image.Height = drawn?.Height ?? 0;
        marks.Width = image.Width;
        marks.Height = image.Height;
        ShowStopped();
        edge.IsVisible = frame is not null;
        // What it drew last may no longer be what the code says.
        room.IsVisible = !design.IsSilent;
        waiting.Say(design.Status);
        waiting.Lead(design.IsSilent ? [(FormWords.StartItAgain, () => IdeErrors.Observe(design.RestartAsync()))] : []);
        waiting.IsVisible = frame is null || design.IsSilent;
        notes.Say(design.Notes.Count == 0 ? null : design.Notes.Count > 5 ? FormWords.NotesMore(design.Notes.Take(5).Aggregate(Clauses.Below), design.Notes.Count - 5)
            : design.Notes.Aggregate(Clauses.Below));
        ShowTray();
        ShowNumbers();
        Choose(wanted);
        if (Math.Abs(Needs - needed) > 0.5)
        {
            needed = Needs;
            NeedsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
