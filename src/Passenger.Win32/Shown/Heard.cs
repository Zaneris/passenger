namespace Passenger.Win32;

/// <summary>What the system that shows the windows tells of them and of the person's hands, from any thread. What changed about a
/// window is run on its own thread as that next looks for a message, before all else, as a message sent to it is; what the
/// person did waits there in the order it was done.</summary>
internal static class Heard
{
    /// <summary>The system placed or sized a window itself, or the person did through its frame.</summary>
    /// <param name="stood">How the program had it stand as that was seen: where it has asked for another since, the place is of then, and where it goes from there is told of again.</param>
    public static void Placed(nint window, Rect place, ShownState? stood = null)
    {
        PlaceHeard heard = new(place);
        if (Desk.Of(window) is { } moved)
        {
            Volatile.Write(ref moved.Heard, heard);
        }
        Tell(window, top =>
        {
            Shown.Placed(top, place, stood);
            Interlocked.CompareExchange(ref top.Heard, null, heard);
        });
    }

    /// <summary>The person begins to move or size a window through its frame, or has done with it: said round each <see cref="Placed"/> that is theirs.</summary>
    public static void Moves(nint window, bool does) => Tell(window, top =>
    {
        Desk.Send(top, does ? Wm.EnterSizeMove : Wm.ExitSizeMove);
        if (does)
        {
            Shown.AskLimits(top);
        }
    });

    public static void Stands(nint window, ShownState state) => Tell(window, top => Shown.Stands(top, state));

    /// <summary>A window came to the front with the keys, or lost them to another program's or to none.</summary>
    public static void Activated(nint window, bool active) => Tell(window, top =>
    {
        if (Shown.IsAlone(top))
        {
            if (!active)
            {
                // A menu closes once its program has no active window, which it looks for with each message.
                Desk.Deactivate();
                MessageCalls.PostMessageW(top.Handle, Wm.Null, 0, 0);
            }
            return;
        }
        if (active && !top.IsEnabled && Desk.ToModal(top))
        {
            // Said of a window that waits for the one over it, or told late, once that has come up: the front is that one's.
            return;
        }
        if (active && top.IsRefused)
        {
            // The program refused it the front as it showed it, and isn't asked again because the desktop gives it the front as it comes.
            top.IsRefused = false;
            return;
        }
        if (active && Desk.Mine.Input.IsLate(top.Handle))
        {
            // The program has asked for another since. Believed, that one would lose the front for a moment, by which its open lists close, and at times the window itself.
            WindowSystem.It?.LookAgain(top.Handle, ThreadInput.ToFront);
            return;
        }
        if (active)
        {
            Desk.Activate(top);
        }
        else if (Desk.Active == top.Handle)
        {
            Desk.Deactivate();
        }
    });

    /// <summary>The pixels a window's screen has to a unit are others: it is drawn anew at them.</summary>
    public static void Scaled(nint window, float scale) => Tell(window, top => Shown.Scaled(top, scale));

    /// <summary>The person asks for a window to be closed, by its frame or the system's own ways.</summary>
    public static void CloseAsked(nint window) => Add(window, new CloseRequest());

    /// <summary>The mouse moved, a button of it went down or up, or its wheel turned: at a point of what the window shows.</summary>
    public static void Moved(nint window, Point at, HeldKeys held) => Point(window, at, held, screen => new PointerMoved(screen));

    public static void Pressed(nint window, Point at, HeldKeys held, PointerButton button, bool down) => Point(window, at, held, screen => new PointerPressed(screen, button, down));

    /// <summary>The wheel by its notches, 120 to each: up and to the right are above zero.</summary>
    public static void Turned(nint window, Point at, HeldKeys held, int turned, bool across) => Point(window, at, held, screen => new WheelTurned(screen, turned, across));

    /// <summary>The mouse went from a window to none of the program's.</summary>
    public static void Left(nint window) => Add(window, new PointerLeft());

    /// <summary>A key by its Windows number, and the text the person's layout gives it as it goes down.</summary>
    public static void Key(nint window, int key, HeldKeys held, bool down, string text)
    {
        bool isRepeat = KeysNow.Press(key, down);
        if (!down || !HotkeyCalls.Takes(key, held, isRepeat))
        {
            Add(window, new KeyPressed(key, down, text) { Held = held });
        }
    }

    /// <summary>What the key told last types, where the system says so only after it: no key of its own, whose going up would end what that one began.</summary>
    public static void Typed(nint window, string text)
    {
        foreach (char each in text.Where(each => !char.IsControl(each)))
        {
            Add(window, new LateCharacter(each));
        }
    }

    /// <summary>A key the program asked for wherever the person is (<see cref="WindowSystem.TakeKey"/>) was pressed.</summary>
    /// <param name="isRepeat">Whether the system says it again as it is held.</param>
    public static void Hotkey(int number, bool isRepeat = false) => HotkeyCalls.Pressed(number, isRepeat);

    /// <summary>What an input method composes where the program types.</summary>
    public static void Composed(nint window, string text, int at) => Add(window, new TextComposed(text, at));

    /// <summary>The keys leave a window with a word half composed: it is typed as it stands where it was begun, unless the program has moved the keys and typed it already.</summary>
    public static void Finished(nint window, string word) => Tell(window, top => Desk.Mine.Input.FinishComposed(top, word));

    /// <summary>Somebody reads the screen, and asked what is in a window: it is told of that, and of all that changes, from now on.</summary>
    public static void ReaderCame(nint window) => Tell(window, ScreenReader.Came);

    /// <summary>Nobody reads the screen any more.</summary>
    public static void ReaderWent(nint window) => Tell(window, _ => ScreenReader.Went());

    /// <summary>A reader has a thing do something in the person's place.</summary>
    public static void ReaderDoes(SaidKey key, SaidDeed deed, string value) => Tell(key.Window, _ => ScreenReader.Do(key, deed, value));

    /// <summary>An icon in the notification area was pressed at a point of the screen and let go; twice where that made a double click of it.</summary>
    public static void IconPressed(IconKey icon, PointerButton button, bool twice, Point at)
    {
        const uint Down = 0, Up = 1, Double = 2;
        uint first = button switch { PointerButton.Left => Wm.LeftButtonDown, PointerButton.Right => Wm.RightButtonDown, _ => Wm.MiddleButtonDown };
        KeysNow.At = at;
        Tray.Tell(icon, first + (twice ? Double : Down), first + Up);
    }

    public static void OfNote(IconKey icon, NoteEvent what) => Tray.Tell(icon, (uint)what);

    /// <summary>Something another program has is dragged over a window, or dropped there: what the program would do with it (DROPEFFECT_), as far as it has
    /// said so.</summary>
    public static uint Dragged(nint window, Point at, HeldKeys held, uint allowed, bool isDropped, Func<Clipped> what)
    {
        const uint Button = 0x1, Shift = 0x4, Control = 0x8, Alt = 0x20;
        if (Desk.Of(window) is not { } top)
        {
            return 0;
        }
        uint keys = (isDropped ? 0 : Button) | (held.HasFlag(HeldKeys.Shift) ? Shift : 0) | (held.HasFlag(HeldKeys.Control) ? Control : 0) | (held.HasFlag(HeldKeys.Alt) ? Alt : 0);
        return isDropped ? Visit.Drop(top, OnScreen(top, at), keys, allowed, what) : Visit.Over(top, OnScreen(top, at), keys, allowed, what);
    }

    public static void DraggedAway() => Visit.Leave();

    /// <summary>The system has begun to show programs' icons, or no longer does.</summary>
    public static void IconsCame() => Tray.Came();

    private static void Point(nint window, Point at, HeldKeys held, Func<Point, PointerInput> made)
    {
        if (Desk.Of(window) is not { } top)
        {
            return;
        }
        Add(top, made(OnScreen(top, at)) with { Held = held });
    }

    /// <summary>A point of a window on the screen. A program that is busy hears later that its window was moved, and of what was done there after.</summary>
    private static Point OnScreen(Window top, Point at)
    {
        Rect shows = Volatile.Read(ref top.Heard)?.Place ?? Shown.PlaceOf(top);
        return new Point(shows.Left + at.X, shows.Top + at.Y);
    }

    /// <summary>What a program does with the mouse itself, at a point of the screen: done to its window there, else to the one in front.</summary>
    public static void OnScreen(PointerInput input)
    {
        if ((Desk.TopAt(input.At) ?? Desk.Of(Desk.Foreground)) is { } top)
        {
            Add(top, input with { Held = KeysNow.Held });
        }
        KeysNow.At = input.At;
    }

    private static void Add(Window top, PointerInput input)
    {
        KeysNow.At = input.At;
        if (input is PointerPressed pressed)
        {
            KeysNow.Press(ThreadInput.KeyOf(pressed.Button), pressed.IsDown);
        }
        Desk.Queue(top.Thread).Add(input with { Window = top.Handle });
    }

    private static void Add(nint window, Input input)
    {
        if (Desk.Of(window) is { } top)
        {
            Desk.Queue(top.Thread).Add(input with { Window = window });
        }
    }

    private static void Tell(nint window, Action<Window> change)
    {
        if (Desk.Of(window) is { } top)
        {
            Desk.Queue(top.Thread).Tell(() =>
            {
                if (!top.Destroyed)
                {
                    change(top);
                }
            });
        }
    }
}

/// <summary>A place the system has told of.</summary>
internal sealed record PlaceHeard(Rect Place);

/// <summary>The keys that change what another means, as the system says they are held with each thing a person does.</summary>
[Flags]
internal enum HeldKeys
{
    None = 0,
    Shift = 1,
    Control = 2,
    Alt = 4,

    /// <summary>A Mac's own, by which its fields do more than Windows': Command, which is Control as well, and Option, which is Alt.</summary>
    Command = 8,
    Option = 16,
}

internal enum PointerButton
{
    Left,
    Right,
    Middle,
    Back,
    Forward,
}

/// <summary>One thing a person did, waiting for the thread of the window it was done to.</summary>
internal abstract record Input
{
    /// <summary>The top window the system says it was done to.</summary>
    public nint Window { get; init; }

    public HeldKeys Held { get; init; }

    public uint Time { get; init; } = Ticks.Now;
}

internal abstract record PointerInput(Point At) : Input;

internal sealed record PointerMoved(Point At) : PointerInput(At);

internal sealed record PointerPressed(Point At, PointerButton Button, bool IsDown) : PointerInput(At);

internal sealed record WheelTurned(Point At, int Turned, bool IsAcross) : PointerInput(At);

internal sealed record PointerLeft : Input;

internal sealed record KeyPressed(int Key, bool IsDown, string Text) : Input;

/// <summary>A character of the key before it.</summary>
internal sealed record LateCharacter(char Letter) : Input;

internal sealed record CloseRequest : Input;

/// <summary>What an input method has composed so far, and where in it its cursor is; empty once it is done or given up, before what it came to
/// is typed.</summary>
internal sealed record TextComposed(string Text, int At) : Input;

/// <summary>The mouse and the keys as they are this moment, whatever a program has taken of them yet (GetAsyncKeyState,
/// GetCursorPos): the mouse is far from every window until it is heard of.</summary>
internal static class KeysNow
{
    private const int Away = -1000;

    private static readonly bool[] Down = new bool[ThreadInput.Keys];
    private static readonly bool[] Pressed = new bool[ThreadInput.Keys];

    public static Point At { get; set; } = new(Away, Away);

    /// <summary>The keys that change what another means, as they are held.</summary>
    public static HeldKeys Held => (Down[VirtualKey.Shift] ? HeldKeys.Shift : 0) | (Down[VirtualKey.Control] ? HeldKeys.Control : 0) | (Down[VirtualKey.Alt] ? HeldKeys.Alt : 0);

    /// <returns>Whether it was down already as it went down, as a key does that repeats.</returns>
    public static bool Press(int key, bool down)
    {
        bool isRepeat = down && Down[key];
        foreach (int each in ThreadInput.Both(key))
        {
            Pressed[each] |= down && !Down[each];
            Down[each] = down;
        }
        return isRepeat;
    }

    /// <summary>GetAsyncKeyState's word: whether a key is down, and whether it went down since it was last asked of.</summary>
    public static short Ask(int key)
    {
        if (key is < 0 or >= ThreadInput.Keys)
        {
            return 0;
        }
        short told = (short)((Down[key] ? 0x8000 : 0) | (Pressed[key] ? 1 : 0));
        Pressed[key] = false;
        return told;
    }
}
