namespace Passenger.Win32;

/// <summary>user32's mouse and keys, as the system that shows the windows tells of them (<see cref="Heard"/>). With none, the mouse is
/// nowhere near a window and no key is down; a caret is shown to nobody yet.</summary>
[Answers]
internal static unsafe class InputCalls
{
    /// <summary>A US keyboard's layout, its language in both halves.</summary>
    private const nint Layout = 0x04090409;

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

    public static nint SetCapture(nint window) => Desk.Of(window) is { } held && held.Thread == Environment.CurrentManagedThreadId ? Desk.CaptureBy(window) : 0;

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

    public const nint Arrow = 32512;

    public static nint LoadCursor(nint instance, nint name) => LoadCursorW(instance, name);

    public static nint SetCursor(nint cursor)
    {
        nint before = shown;
        shown = cursor;
        if (before != cursor)
        {
            WindowSystem.It?.Cursor(cursor == 0 ? null : (int)(Handles.Of<Cursor>(cursor)?.Name ?? Arrow));
        }
        return before;
    }

    public static nint GetCursor() => shown == 0 ? Load(Arrow) : shown;

    public static int DestroyCursor(nint cursor) => 1;

    public static int GetCursorPos(Point* into)
    {
        *into = KeysNow.At;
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
        *into = Screen.Together;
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

    /// <summary>TRACKMOUSEEVENT.</summary>
    internal struct Tracking
    {
        public uint Size, Asked;
        public nint Window;
        public uint After;
    }

    /// <summary>A window asks to be told once the mouse leaves it or rests on it, or no longer to be.</summary>
    public static int TrackMouseEvent(Tracking* asked)
    {
        const uint Rests = 0x1, Leaves = 0x2, Query = 0x40000000, Cancel = 0x80000000, SystemTime = 0xFFFFFFFF;
        if ((asked->Asked & Query) != 0 || Desk.Of(asked->Window) is not { } window)
        {
            return 0;
        }
        ThreadInput input = Desk.Mine.Input;
        (bool leaves, bool rests) = ((asked->Asked & Leaves) != 0, (asked->Asked & Rests) != 0);
        if ((asked->Asked & Cancel) != 0)
        {
            input.Untrack(window, leaves, rests);
        }
        else
        {
            input.Track(window, leaves, rests, asked->After is 0 or SystemTime ? ThreadInput.HoverTime : asked->After);
        }
        return 1;
    }

    public static short GetKeyState(int key) => Desk.Mine.Input.Ask(key);

    public static short GetAsyncKeyState(int key) => KeysNow.Ask(key);

    public static int GetKeyboardState(byte* keys)
    {
        for (int key = 0; key < ThreadInput.Keys; key++)
        {
            short state = Desk.Mine.Input.Ask(key);
            keys[key] = (byte)(((state >> 8) & 0x80) | (state & 1));
        }
        return 1;
    }

    public static uint GetDoubleClickTime() => ThreadInput.DoubleClickTime;

    public static uint GetCaretBlinkTime() => 530;

    public static uint GetMessagePos() => (uint)WindowKeeper.Pair(Desk.Mine.Input.At.X, Desk.Mine.Input.At.Y);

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
