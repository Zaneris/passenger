namespace Passenger.Win32;

/// <summary>user32's mouse and keys, where nobody moves one or presses the other: the mouse is nowhere near a window, no key is
/// down, and a cursor or a caret is shown to nobody.</summary>
[Answers]
internal static unsafe class InputCalls
{
    /// <summary>A US keyboard's layout, its language in both halves.</summary>
    private const nint Layout = 0x04090409;

    private const int Away = -1000;

    /// <summary>A cursor or an icon of the system's, by its number.</summary>
    private sealed record Cursor(nint Name);

    private static readonly Dictionary<nint, nint> Loaded = [];
    private static nint shown;

    private static nint Load(nint name)
    {
        lock (Loaded)
        {
            return Loaded.TryGetValue(name, out nint handle) ? handle : Loaded[name] = Handles.Add(new Cursor(name));
        }
    }

    public static nint SetCapture(nint window) => Desk.Of(window) is null ? Desk.Capture : Desk.CaptureBy(window);

    public static nint GetCapture() => Desk.Capture;

    public static int ReleaseCapture()
    {
        Desk.CaptureBy(0);
        return 1;
    }

    public static nint SetFocus(nint window) => Desk.Of(window) is { IsEnabled: false } ? 0 : Desk.FocusOn(window);

    public static nint GetFocus() => Desk.Focus;

    /// <summary>One of the system's cursors; a program's own from its file is the arrow.</summary>
    public static nint LoadCursorW(nint instance, nint name) => Load(instance == 0 ? name : Arrow);

    private const nint Arrow = 32512;

    public static nint LoadCursor(nint instance, nint name) => LoadCursorW(instance, name);

    public static nint SetCursor(nint cursor)
    {
        nint before = shown;
        shown = cursor;
        return before;
    }

    public static nint GetCursor() => shown == 0 ? Load(Arrow) : shown;

    public static int DestroyCursor(nint cursor) => 1;

    public static int GetCursorPos(Point* into)
    {
        *into = new Point(Away, Away);
        return 1;
    }

    public static int GetPhysicalCursorPos(Point* into) => GetCursorPos(into);

    [Same]
    public static int SetCursorPos(int x, int y) => 1;

    /// <summary>How many times more the cursor was shown than hidden.</summary>
    [Same]
    public static int ShowCursor(int show) => 0;

    [Same]
    public static int ClipCursor(Rect* area) => 1;

    public static int GetClipCursor(Rect* into)
    {
        *into = new Rect(0, 0, Screen.Width, Screen.Height);
        return 1;
    }

    [Same]
    public static int CreateCaret(nint window, nint bitmap, int width, int height) => 1;

    [Same]
    public static int DestroyCaret() => 1;

    [Same]
    public static int SetCaretPos(int x, int y) => 1;

    [Same]
    public static int HideCaret(nint window) => 1;

    [Same]
    public static int ShowCaret(nint window) => 1;

    /// <summary>The mouse is over no window, so none is told it stays or leaves.</summary>
    [Same]
    public static int TrackMouseEvent(void* asked) => 1;

    public static short GetKeyState(int key) => 0;

    public static short GetAsyncKeyState(int key) => 0;

    public static int GetKeyboardState(byte* keys)
    {
        const int Keys = 256;
        new Span<byte>(keys, Keys).Clear();
        return 1;
    }

    public static uint GetDoubleClickTime() => 500;

    public static uint GetCaretBlinkTime() => 530;

    public static uint GetMessagePos() => (uint)WindowKeeper.Pair(Away, Away);

    public static int GetMessageTime() => (int)Ticks.Now;

    public static nint GetKeyboardLayout(uint thread) => Layout;

    public static int GetKeyboardLayoutList(int count, nint* list)
    {
        if (count > 0)
        {
            list[0] = Layout;
        }
        return 1;
    }
}
