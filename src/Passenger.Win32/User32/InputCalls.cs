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

    /// <summary>The cursor the program set last is seen again, where another was for a while.</summary>
    internal static void ShowCursor() => WindowSystem.It?.Cursor(shown == 0 ? null : (int)(Handles.Of<Cursor>(shown)?.Name ?? Arrow));

    public static nint SetCursor(nint cursor)
    {
        nint before = shown;
        shown = cursor;
        if (before != cursor)
        {
            ShowCursor();
        }
        return before;
    }

    public static nint GetCursor() => shown == 0 ? Load(Arrow) : shown;

    /// <summary>One a program made, as an icon is; the system's own stay.</summary>
    public static int DestroyCursor(nint cursor) => Handles.Of<GdiIcon>(cursor) is null || Handles.Remove(cursor) ? 1 : 0;

    /// <summary>On a screen, as it always is on Windows: at the side nearest to where the mouse was last told of.</summary>
    public static int GetCursorPos(Point* into)
    {
        *into = OnScreen(KeysNow.At);
        return 1;
    }

    public static int GetPhysicalCursorPos(Point* into) => GetCursorPos(into);

    internal static Point OnScreen(Point at)
    {
        Rect all = Screen.Together;
        return new Point(Math.Clamp(at.X, all.Left, Math.Max(all.Left, all.Right - 1)), Math.Clamp(at.Y, all.Top, Math.Max(all.Top, all.Bottom - 1)));
    }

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

    /// <summary>The thread's one caret, of a picture's size where one is given (a grey one, by its number 1, is as any).</summary>
    public static int CreateCaret(nint handle, nint bitmap, int width, int height)
    {
        if (Desk.Of(handle) is not { } window || window.Thread != Environment.CurrentManagedThreadId)
        {
            return 0;
        }
        (int across, int down) = Handles.Of<GdiBitmap>(bitmap) is { } picture ? (picture.Surface.Width, picture.Surface.Height) : (width, height);
        Desk.Mine.Caret.Make(window, across, down);
        return 1;
    }

    public static int DestroyCaret()
    {
        bool had = Desk.Mine.Caret.Window is not null;
        Desk.Mine.Caret.End();
        return had ? 1 : 0;
    }

    public static int SetCaretPos(int x, int y)
    {
        if (Desk.Mine.Caret.Window is null)
        {
            return 0;
        }
        Desk.Mine.Caret.Put(new Point(x, y));
        return 1;
    }

    public static int GetCaretPos(Point* into)
    {
        *into = Desk.Mine.Caret.At;
        return 1;
    }

    public static int HideCaret(nint window) => Turn(window, shows: false);

    public static int ShowCaret(nint window) => Turn(window, shows: true);

    /// <summary>For a window named or for any of the thread's: one that isn't the caret's changes nothing.</summary>
    private static int Turn(nint window, bool shows)
    {
        if (Desk.Mine.Caret.Window is not { } held || (window != 0 && window != held.Handle))
        {
            return 0;
        }
        Desk.Mine.Caret.Show(shows);
        return 1;
    }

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

    public static short GetAsyncKeyState(int key)
    {
        // Before its first window shows, and while none of them does, it isn't another program's that keeps the keys from it.
        if (Desk.Foreground == 0 && Array.Exists(Desk.Tops, top => top.IsVisible))
        {
            Failures.TellCaller("GetAsyncKeyState, which knows the keys pressed in the program's own windows alone: one pressed in another program's reads as up");
        }
        return KeysNow.Ask(key);
    }

    public static int GetKeyboardState(byte* keys)
    {
        for (int key = 0; key < ThreadInput.Keys; key++)
        {
            short state = Desk.Mine.Input.Ask(key);
            keys[key] = (byte)(((state >> 8) & 0x80) | (state & 1));
        }
        return 1;
    }

    public static int SetKeyboardState(byte* keys)
    {
        const byte Down = 0x80, Toggled = 1;
        for (int key = 0; key < ThreadInput.Keys; key++)
        {
            Desk.Mine.Input.Say(key, (keys[key] & Down) != 0, (keys[key] & Toggled) != 0);
        }
        return 1;
    }

    public static uint GetDoubleClickTime() => ThreadInput.DoubleClickTime;

    public static uint GetCaretBlinkTime() => Caret.Blink;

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
