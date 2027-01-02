using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Passenger.Win32;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;
using Size = Avalonia.Size;

namespace Passenger.FormsWindows;

/// <summary>All of what is in a window: the program's picture of it, and what the person does on it told to the program.</summary>
internal sealed class Face : Control
{
    private readonly nint window;
    private readonly Pixels pixels;
    private (int Key, HeldKeys Held, string Text)? pressed;

    /// <summary>Whether the key told last types, and what it types is still to come.</summary>
    private bool isTextDue;

    private readonly WheelNotches down = new();
    private readonly WheelNotches across = new();
    private readonly Composing composing;
    private readonly Patch patch;

    public Face(nint window, Pixels pixels)
    {
        (this.window, this.pixels) = (window, pixels);
        Focusable = true;
        composing = new Composing(window, this);
        patch = new Patch(pixels) { IsHitTestVisible = false, UseLayoutRounding = false };
        RenderOptions.SetBitmapInterpolationMode(patch, BitmapInterpolationMode.None);
        VisualChildren.Add(patch);
        TextInputMethodClientRequested += (_, asked) => asked.Client = composing;
        TypesAt(null);
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, (_, e) => Dragged(e, isDropped: false));
        AddHandler(DragDrop.DragOverEvent, (_, e) => Dragged(e, isDropped: false));
        AddHandler(DragDrop.DropEvent, (_, e) => Dragged(e, isDropped: true));
        AddHandler(DragDrop.DragLeaveEvent, (_, _) =>
        {
            dragged = null;
            Heard.DraggedAway();
        });
    }

    /// <summary>The window it stands in, known on the system's side while it does; a menu has another each time it opens.</summary>
    private TopLevel? stands;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        XDrag.Know(stands = TopLevel.GetTopLevel(this), isThere: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        XDrag.Know(stands, isThere: false);
        stands = null;
    }

    /// <summary>What is dragged over the window now, read once as it comes: on some systems that asks the other program.</summary>
    private Clipped? dragged;

    /// <summary>What the program said last of what is in the window, once a reader came.</summary>
    public Said? LastSaid { get; private set; }

    public void Says(Said said)
    {
        LastSaid = said;
        (ControlAutomationPeer.FromElement(this) as FacePeer)?.Take(said);
    }

    public void Forgets()
    {
        LastSaid = null;
        (ControlAutomationPeer.FromElement(this) as FacePeer)?.Forget();
    }

    /// <summary>The peer a reader meets, made as the first asks.</summary>
    public FacePeer Peer => (FacePeer)ControlAutomationPeer.CreatePeerForElement(this);

    protected override AutomationPeer OnCreateAutomationPeer() => new FacePeer(this);

    /// <summary>What another program drags over the window, or drops there: the program says what it would do with it.</summary>
    private void Dragged(DragEventArgs e, bool isDropped)
    {
        Clipped what = dragged ??= SystemClipboard.Of(e.DataTransfer);
        dragged = isDropped ? null : dragged;
        e.DragEffects = (DragDropEffects)Heard.Dragged(window, At(e.GetPosition(this)), Held(e.KeyModifiers), (uint)e.DragEffects, isDropped, () => what);
        e.Handled = true;
    }

    /// <summary>A button goes down on the window, before the program hears of it.</summary>
    public Action? Pressed { get; set; }

    /// <summary>The button is up again.</summary>
    public Action? Released { get; set; }

    /// <summary>The press what is dragged began with, which the system goes on from.</summary>
    private PointerPressedEventArgs? began;

    /// <summary>The press of the left button that is still held; null for none.</summary>
    public PointerPressedEventArgs? HeldPress => began?.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed ? began : null;

    /// <summary>Drags something on over other programs' windows: what was done with it is told once it is, after the button's going up, which only the system
    /// has heard of.</summary>
    public async Task DragAsync(Clipped what, uint allowed, Action<uint> done)
    {
        DragDropEffects took = DragDropEffects.None;
        try
        {
            if (began is { } press && TopLevel.GetTopLevel(this) is { } top)
            {
                took = await DragDrop.DoDragDropAsync(press, await SystemClipboard.MadeAsync(top, what), (DragDropEffects)allowed);
                Heard.Pressed(window, At(press), HeldKeys.None, ButtonOf(press) ?? PointerButton.Left, down: false);
            }
        }
        finally
        {
            done((uint)took);
        }
    }

    /// <summary>Where the program types now; none where what is typed is no text, so no input method takes the keys from it.</summary>
    public void TypesAt(Win32.Rect? place)
    {
        if (place is not { } at)
        {
            composing.Discard();
            InputMethod.SetIsInputMethodEnabled(this, false);
            return;
        }
        composing.At = new Rect(at.Left, at.Top, at.Width, at.Height);
        InputMethod.SetIsInputMethodEnabled(this, true);
        composing.Follow();
    }

    /// <summary>What alone changed of the picture, drawn over it, so that no more of the window is drawn again than that.</summary>
    private sealed class Patch(Pixels pixels) : Control
    {
        public override void Render(DrawingContext context) => pixels.DrawPatch(context);
    }

    /// <summary>There is a new picture.</summary>
    public void Shows()
    {
        InvalidateVisual();
        patch.InvalidateVisual();
    }

    /// <summary>A small part of the picture is another.</summary>
    public void Patched()
    {
        if (pixels.PatchedAt is { } place && place != patch.Bounds)
        {
            InvalidateArrange();
        }
        patch.InvalidateVisual();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        patch.Arrange(pixels.PatchedAt ?? default);
        return finalSize;
    }

    /// <summary>What the program's picture lies on, where that is seen through; the mouse is on it everywhere.</summary>
    public IBrush Ground { get; set; } = Brushes.Transparent;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Ground, new Rect(Bounds.Size));
        pixels.Draw(context);
    }

    private Win32.Point At(PointerEventArgs e) => At(e.GetPosition(this));

    private Win32.Point At(Point at)
    {
        // X11 says which pixel it is, and Avalonia where that begins: at 125 % that is often in the point before the one the pixel shows.
        double middle = OperatingSystem.IsMacOS() ? 0 : 0.5 / (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        return new Win32.Point((int)Math.Floor(at.X + middle), (int)Math.Floor(at.Y + middle));
    }

    /// <summary>The keys held, as Windows names them: a Mac's Command does what Control does on Windows, as well as its own Control.</summary>
    private static HeldKeys Held(KeyModifiers keys) =>
        (keys.HasFlag(KeyModifiers.Shift) ? HeldKeys.Shift : 0) | (keys.HasFlag(KeyModifiers.Alt) ? HeldKeys.Alt : 0)
        | (keys.HasFlag(KeyModifiers.Control) || (IsMac && keys.HasFlag(KeyModifiers.Meta)) ? HeldKeys.Control : 0)
        | (IsMac && keys.HasFlag(KeyModifiers.Meta) ? HeldKeys.Command : 0) | (IsMac && keys.HasFlag(KeyModifiers.Alt) ? HeldKeys.Option : 0);

    private static readonly bool IsMac = OperatingSystem.IsMacOS();

    protected override void OnPointerMoved(PointerEventArgs e) => Heard.Moved(window, At(e), Held(e.KeyModifiers));

    /// <summary>A window that opens under a mouse at rest, or before its first picture is drawn, is told of it so and by no move: to
    /// Windows' programs that is one.</summary>
    protected override void OnPointerEntered(PointerEventArgs e) => Heard.Moved(window, At(e), Held(e.KeyModifiers));

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        began = e;
        Quitting.Stays(window);
        Pressed?.Invoke();
        Press(e, down: true);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        began = null;
        Released?.Invoke();
        Press(e, down: false);
    }

    private PointerButton? ButtonOf(PointerEventArgs e) => e.GetCurrentPoint(this).Properties.PointerUpdateKind switch
    {
        PointerUpdateKind.LeftButtonPressed or PointerUpdateKind.LeftButtonReleased => PointerButton.Left, PointerUpdateKind.RightButtonPressed or PointerUpdateKind.RightButtonReleased => PointerButton.Right,
        PointerUpdateKind.MiddleButtonPressed or PointerUpdateKind.MiddleButtonReleased => PointerButton.Middle, PointerUpdateKind.XButton1Pressed or PointerUpdateKind.XButton1Released => PointerButton.Back,
        PointerUpdateKind.XButton2Pressed or PointerUpdateKind.XButton2Released => PointerButton.Forward, _ => null,
    };

    private void Press(PointerEventArgs e, bool down)
    {
        Tell();
        if (ButtonOf(e) is { } known)
        {
            Heard.Pressed(window, At(e), Held(e.KeyModifiers), known, down);
        }
    }

    protected override void OnPointerExited(PointerEventArgs e) => Heard.Left(window);

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        (double Down, double Across)? lines = MacWheel.Lines();
        Turn(lines is { } y ? down.AddLines(y.Down) : down.Add(e.Delta.Y), isAcross: false);
        Turn(lines is { } x ? across.AddLines(-x.Across) : across.Add(-e.Delta.X), isAcross: true);

        void Turn(int turned, bool isAcross)
        {
            if (turned != 0)
            {
                Tell();
                Heard.Turned(window, At(e), Held(e.KeyModifiers), turned, isAcross);
            }
        }
    }

    /// <summary>A key goes to the program with what it types, which the system says right after it: it is held until then. One with AltGr is told as X11 has it, with
    /// nothing held, where Windows says Control and Alt: a program whose shortcut is Control+Alt+Q would take the @ of a German keyboard for it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        Quitting.Stays(window);
        Tell();
        isTextDue = false;
        int key = KeyNumbers.Of(e);
        if (key != 0)
        {
            pressed = (key, Held(e.KeyModifiers) | KeyNumbers.HeldBy(key), string.Empty);
            // No sooner: a Mac's Avalonia does all that waits above an input's own turn before it hands on the next, the key's text among them.
            Dispatcher.UIThread.Post(Tell, DispatcherPriority.Input);
        }
        // One that types nothing is the program's alone, or Tab would leave the window; one that types is left, or its text never comes, though X11 names no symbol for Shift and a figure.
        e.Handled = key != 0 && (e.KeySymbol is { Length: > 0 } symbol ? char.IsControl(symbol[0]) : !KeyNumbers.Types(key));
    }

    private void Tell()
    {
        if (pressed is var (key, held, text))
        {
            pressed = null;
            isTextDue = text.Length == 0 && KeyNumbers.Types(key);
            Heard.Key(window, key, held, true, text);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        Tell();
        isTextDue = false;
        int key = KeyNumbers.Of(e);
        if (e.Key == Key.RightAlt && !IsMac && !e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            // It held no Alt as it was down, so it is AltGr, which Windows tells with a Control key of its own: let go alone, it opens no menu then.
            Heard.Key(window, KeyNumbers.LeftControl, HeldKeys.Alt | HeldKeys.Control, true, string.Empty);
            Heard.Key(window, KeyNumbers.LeftControl, HeldKeys.Alt, false, string.Empty);
        }
        if (key != 0)
        {
            Heard.Key(window, key, Held(e.KeyModifiers) & ~KeyNumbers.HeldBy(key), false, string.Empty);
        }
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        e.Handled = true;
        if (e.Text is { Length: > 0 } text && !composing.Keeps(text, Take))
        {
            Take(text);
        }
    }

    private void Take(string text)
    {
        if (composing.Composition.Length > 0)
        {
            Heard.Composed(window, string.Empty, 0);
            composing.Committed();
        }
        if (pressed is var (key, held, before))
        {
            pressed = (key, held, before + text);
            return;
        }
        if (isTextDue)
        {
            Heard.Typed(window, text);
            return;
        }
        // Text no key is known to have typed, such as an input method's.
        Heard.Key(window, KeyNumbers.Packet, HeldKeys.None, true, text);
        Heard.Key(window, KeyNumbers.Packet, HeldKeys.None, false, string.Empty);
    }
}
