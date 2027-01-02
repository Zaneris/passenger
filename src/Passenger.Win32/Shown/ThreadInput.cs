using System.Diagnostics;
namespace Passenger.Win32;

/// <summary>What the person does to one thread's windows: which of them has the keys, the front and the mouse, the keys as they
/// were at the message taken last, and what waits to be made into messages. A thing done becomes a message only as it is
/// taken, as whom it is for depends on what the ones before it did; the windows on the way are asked and told first, in the
/// order Windows does it in (tests/Win32Asks' clicks). All but <see cref="Add"/> belongs to the thread itself.</summary>
internal sealed class ThreadInput
{
    /// <summary>How many keys there are, each by its number (VK_).</summary>
    public const int Keys = 256;

    /// <summary>The longest between two presses that make a double click, in milliseconds, and how far apart they may be.</summary>
    public const int DoubleClickTime = 500, DoubleClickAcross = 4;

    /// <summary>How long the mouse rests on a window that asks to hear of it, and how far it may move meanwhile.</summary>
    public const int HoverTime = 400, HoverAcross = 4;

    private readonly Lock gate = new();
    private readonly LinkedList<Input> waiting = [];
    private readonly bool[] down = new bool[Keys];
    private readonly bool[] toggled = new bool[Keys];

    /// <summary>The window told once the mouse leaves its client area, and the one told once it rests there.</summary>
    private nint leaves;

    /// <summary>The window the mouse was over, in its client area, as it was told of last.</summary>
    private nint over;

    /// <summary>The window whose frame has a button the mouse is on.</summary>
    private Window? hot;

    /// <summary>The mouse is on a part of a window's frame, or on none that shows it: the one it was on before looks as it did.</summary>
    public void Heat(Window? window, int? part)
    {
        int? shown = part is Hit.Smallest or Hit.Largest or Hit.Close ? part : null;
        if (hot is { } before && before != window)
        {
            (before.HotPart, before.FrameWaits) = (null, before.FrameWaits | before.IsShown);
        }
        if (window is not null && window.HotPart != shown)
        {
            (window.HotPart, window.FrameWaits) = (shown, window.FrameWaits | window.IsShown);
        }
        hot = shown is null ? null : window;
    }

    /// <summary>How far a double click's number is from its press's.</summary>
    private const uint Twice = 2;

    private (nint Window, uint Since, uint After, Point At)? rests;
    private (nint Window, PointerButton Button, uint Time, Point At)? pressed;
    private (Message Of, string Text)? typed;

    /// <summary>The key a person pressed that was taken last: what it types comes with it or apart from it, and is no program's to make up.</summary>
    private (uint Number, nint Key, uint Time) pressedLast;

    /// <summary>Whether the program has taken the characters of that key out of the queue, as Windows Forms does for one a KeyDown suppresses: what comes late of it goes too.</summary>
    private bool isUntyped;

    /// <summary>What an input method composes for the window with the keys now, and where its cursor is in it; nothing for most.</summary>
    public (string Text, int At) Composed { get; private set; } = (string.Empty, 0);

    /// <summary>The window with the keys that wants characters and has no caret, as a grid does, which makes a field for them only as the first is typed: an input method is told of it.</summary>
    private Window? opens;

    /// <summary>Whether that window was told that an input method has the key, by which it makes its field.</summary>
    private bool isOpened;

    /// <summary>Tells the system where what is typed may be composed, as the keys came to a window. One of the system's own says so itself.</summary>
    public void TellComposed()
    {
        Window? now = Desk.Of(Focus) is { State: null } window && Desk.Mine.Caret.Window is null && ((int)Desk.Send(window, Wm.GetDialogCode) & DialogCode.Characters) != 0 ? window : null;
        if (now is null && opens is { Destroyed: false } before && Desk.Mine.Caret.Window is null)
        {
            Shown.CaretWent(before, null);
        }
        opens = now;
        if (now is not null)
        {
            Shown.CaretWent(now, new Rect(0, 0, 1, 1).Offset(now.PixelCorner.X + now.Client.Left, now.PixelCorner.Y + now.Client.Top));
        }
    }

    private bool isComposing;

    /// <summary>The Mac's own of the keys held as the message taken last came.</summary>
    public HeldKeys Mac { get; private set; }

    /// <summary>What a message something done comes to is: for whom, where in that window it was done (HT), and whether the thing
    /// done waits on, as another message goes before its own.</summary>
    private readonly record struct Meaning(Message Message, Window For, int Hit = Hit.Client, bool Waits = false);

    /// <summary>What the person has done that is no message yet.</summary>
    public Input[] Waiting
    {
        get
        {
            lock (gate)
            {
                return [.. waiting];
            }
        }
    }

    /// <summary>What is composed as the keys leave its window is typed there as it stands, as Windows has it.</summary>
    public void FinishComposed() => FinishComposed(Composed.Text);

    /// <summary>The same as the system tells it of a top window, by the word it has come to there: the program may not have looked at the last of it yet.</summary>
    public void FinishComposed(Window top, string word)
    {
        bool isLate = false;
        lock (gate)
        {
            foreach (Input input in waiting.Where(input => input is TextComposed && input.Window == top.Handle).ToArray())
            {
                isLate |= waiting.Remove(input);
            }
        }
        if ((isLate || Composed.Text.Length > 0) && Desk.Of(Focus) is { } keys && keys.Top == top)
        {
            FinishComposed(word);
        }
    }

    private void FinishComposed(string word)
    {
        if (word.Length == 0 || Desk.Of(Focus) is not { } window)
        {
            return;
        }
        (isComposing, Composed) = (false, (string.Empty, 0));
        Desk.Send(window, Wm.EndComposition);
        foreach (char typed in word)
        {
            Desk.Send(window, Wm.Char, typed, 1);
        }
    }

    /// <summary>The window with the keys; what is composed in one ends there as it loses them.</summary>
    public nint Focus
    {
        get;
        set
        {
            if (field != value)
            {
                (field, isComposing, Composed) = (value, false, (string.Empty, 0));
            }
        }
    }

    public nint Active { get; set; }

    /// <summary>A key that is a Mac's own with Command, Q or H, on its way through the program; 0 for none.</summary>
    private int offered;

    /// <summary>A message has come to the system's own procedure. A key the program was offered first is left over then: nothing of the program's took it.</summary>
    public void LeftOver(uint message, nint w)
    {
        if (offered != 0 && message == Wm.KeyDown && w == offered)
        {
            offered = 0;
            WindowSystem.It?.LeftOver((int)w);
        }
    }

    /// <summary>The window the thread asked the system to bring to the front last, and when, until the system says that it is there; none.</summary>
    private (nint Window, long At) comes;

    /// <summary>How long the system may take to bring a window to the front. One that is not there by then isn't given the front.</summary>
    public static readonly TimeSpan ToFront = TimeSpan.FromSeconds(1);

    public void Comes(nint window) => comes = (window, Stopwatch.GetTimestamp());

    /// <summary>Whether what the system says of a window, that it is in front, is of before the thread asked for the one that is active now.</summary>
    public bool IsLate(nint window)
    {
        if (window == comes.Window)
        {
            comes = default;
        }
        return comes.Window != 0 && comes.Window == Active && Stopwatch.GetElapsedTime(comes.At) < ToFront;
    }

    public nint Capture { get; set; }

    /// <summary>What one of the thread's boxes has open under it: it takes the keys if it wants them, and a press beside it closes it.</summary>
    public DropWindow? Dropped { get; set; }

    /// <summary>The button the system kept as it moved a window by it: its going up is nobody's, where it is told of at all.</summary>
    private PointerButton? kept;

    /// <summary>Where the mouse was and when, at the message taken last.</summary>
    public Point At { get; private set; } = KeysNow.At;

    /// <summary>The mouse's and the modifying keys' own numbers, each side of the keyboard's with the one both share.</summary>
    public static int[] Both(int key) => key switch
    {
        VirtualKey.LeftShift or VirtualKey.RightShift => [key, VirtualKey.Shift],
        VirtualKey.LeftControl or VirtualKey.RightControl => [key, VirtualKey.Control],
        VirtualKey.LeftAlt or VirtualKey.RightAlt => [key, VirtualKey.Alt],
        >= 0 and < Keys => [key],
        _ => [],
    };

    public static int KeyOf(PointerButton button) => button switch
    {
        PointerButton.Left => VirtualKey.LeftButton, PointerButton.Right => VirtualKey.RightButton, PointerButton.Middle => VirtualKey.MiddleButton, PointerButton.Back => VirtualKey.BackButton, _ => VirtualKey.ForwardButton,
    };

    /// <summary>Something the person did, from any thread: a mouse that only moved on is where it is now.</summary>
    public void Add(Input input)
    {
        lock (gate)
        {
            if (input is PointerMoved && waiting.Last?.Value is PointerMoved last && last.Window == input.Window && last.Held == input.Held)
            {
                waiting.RemoveLast();
            }
            waiting.AddLast(input);
        }
    }

    /// <summary>No window holds the mouse any more: the one it is over is told of it, as Windows does with no move of the mouse, or the one
    /// it left that it is gone. Where it is, is where this thread has heard of it last, before all that waits: what the person has done
    /// since is newer, and a move waiting next tells of it already.</summary>
    public void LetGoOfMouse()
    {
        Window? top = Desk.TopAt(At);
        if (top is not null && top.Thread != Environment.CurrentManagedThreadId)
        {
            return;
        }
        HeldKeys held = (down[VirtualKey.Shift] ? HeldKeys.Shift : 0) | (down[VirtualKey.Control] ? HeldKeys.Control : 0) | (down[VirtualKey.Alt] ? HeldKeys.Alt : 0);
        lock (gate)
        {
            if (waiting.First?.Value is not PointerMoved)
            {
                waiting.AddFirst(top is null ? new PointerLeft() : new PointerMoved(At) { Window = top.Handle, Held = held });
            }
        }
    }

    /// <summary>Whether the system has the mouse's left button now, which is held: whoever was pressed hears nothing of its going up.</summary>
    public bool GiveUpPress()
    {
        bool isHeld = down[VirtualKey.LeftButton];
        (down[VirtualKey.LeftButton], kept) = (false, isHeld ? PointerButton.Left : kept);
        return isHeld;
    }

    /// <summary>Whether what the person pressed last was a key, not a button of the mouse.</summary>
    public bool IsByKeys { get; private set; }

    /// <summary>GetKeyState's word: whether a key was down at the message taken last, and whether it has been pressed an odd number of times.</summary>
    public short Ask(int key) => key is < 0 or >= Keys ? (short)0 : (short)((down[key] ? 0x8000 : 0) | (toggled[key] ? 1 : 0));

    /// <summary>A key as a program says it is, for its own thread alone (SetKeyboardState).</summary>
    public void Say(int key, bool isDown, bool isToggled) => (down[key], toggled[key]) = (isDown, isToggled);

    /// <summary>The next message what the person did comes to, for a window and what it holds where one is named and among the numbers
    /// asked for; what comes to none is let go of.</summary>
    public bool Take(nint window, Window? within, uint first, uint last, bool remove, out Message message)
    {
        while (Next(window, within, first, last) is var (input, meaning))
        {
            message = meaning.Message;
            if (!remove)
            {
                return true;
            }
            if (!meaning.Waits)
            {
                LetGo(input);
            }
            if (Tell(input, meaning))
            {
                At = input is PointerInput pointer ? pointer.At : At;
                (message.At, message.Time) = (At, input.Time);
                if (input is PointerInput)
                {
                    ToolTips.Hear(message);
                }
                return true;
            }
        }
        isUntyped |= remove && (first, last) == (Wm.Char, Wm.Char);
        return TakeRest(window, first, last, remove, out message);
    }

    private (Input Input, Meaning Meaning)? Next(nint window, Window? within, uint first, uint last)
    {
        bool isKeyBefore = false;
        foreach (Input input in Waiting)
        {
            if (input is LateCharacter && isKeyBefore)
            {
                // Its own key is still to be taken: there is no such character yet.
                continue;
            }
            isKeyBefore |= input is KeyPressed { IsDown: true };
            if (input is KeyPressed or LateCharacter ? !Overlaps(Wm.KeyDown, Wm.LastKey) : input is TextComposed ? !Overlaps(Wm.StartComposition, Wm.Composition) : !Overlaps(Wm.NcMouseMove, Wm.MouseLeave))
            {
                continue;
            }
            if ((input is LateCharacter && isUntyped) || MeaningOf(input) is not { } meaning)
            {
                LetGo(input);
            }
            else if (Overlaps(meaning.Message.Number, meaning.Message.Number) && (window == 0 || meaning.For.Handle == window || (within is not null && meaning.For.IsUnder(within))))
            {
                return (input, meaning);
            }
        }
        return null;

        bool Overlaps(uint low, uint high) => (first == 0 && last == 0) || (high >= first && low <= last);
    }

    /// <summary>Takes a thing done from those waiting: the keys and the buttons are as it left them.</summary>
    private void LetGo(Input input)
    {
        lock (gate)
        {
            waiting.Remove(input);
        }
        if (input is PointerLeft)
        {
            over = 0;
            Heat(null, null);
            ToolTips.Left();
        }
        Set(VirtualKey.Shift, HeldKeys.Shift);
        Set(VirtualKey.Control, HeldKeys.Control);
        Set(VirtualKey.Alt, HeldKeys.Alt);
        switch (input)
        {
            case KeyPressed key:
                Array.ForEach(Both(key.Key), each => Press(each, key.IsDown));
                IsByKeys = true;
                if (key.IsDown)
                {
                    DefaultProcedure.KeyWent();
                }
                break;
            case PointerPressed button:
                Press(KeyOf(button.Button), button.IsDown);
                IsByKeys = false;
                break;
        }

        void Set(int key, HeldKeys held)
        {
            if (input is not (CloseRequest or PointerLeft or TextComposed or LateCharacter))
            {
                (down[key], Mac) = (input.Held.HasFlag(held), input.Held & (HeldKeys.Command | HeldKeys.Option));
            }
        }

        void Press(int key, bool isDown)
        {
            toggled[key] ^= isDown && !down[key];
            down[key] = isDown;
        }
    }

    private Meaning? MeaningOf(Input input) => input switch
    {
        CloseRequest => Desk.Of(input.Window) is { } top && MenuCalls.MayClose(top) && (top.IsEnabled || !Desk.ToModal(top)) ? new Meaning(new Message { Window = top.Handle, Number = Wm.SystemCommand, W = SystemCommand.Close }, top) : null,
        PointerLeft when Capture != 0 => null,
        PointerLeft => Leaving(),
        KeyPressed key => MeaningOf(key),
        LateCharacter late => KeysTo is { } window ? new Meaning(new Message { Window = window.Handle, Number = Wm.Char, W = late.Letter, L = 1 }, window) : null,
        TextComposed composed => MeaningOf(composed),
        PointerInput pointer => MeaningOf(pointer),
        _ => null,
    };

    private Meaning? Leaving() => Desk.Of(leaves) is { } left ? new Meaning(new Message { Window = leaves, Number = Wm.MouseLeave }, left) : null;

    /// <summary>A composition begins with a message of its own, then has one for each change, and one as it ends.</summary>
    private Meaning? MeaningOf(TextComposed input)
    {
        // One time, by some key: one of no place at all is how Windows says that the input method itself was changed.
        const nint Text = 0x8, Cursor = 0x80, ByKey = 0x1E0001;
        if (Desk.Of(Focus) is not { } window || (input.Text.Length == 0 && !isComposing))
        {
            return null;
        }
        return !isComposing && !isOpened && window == opens ? new Meaning(new Message { Window = window.Handle, Number = Wm.KeyDown, W = VirtualKey.Composed, L = ByKey }, window, Waits: true)
            : input.Text.Length == 0 ? new Meaning(new Message { Window = window.Handle, Number = Wm.EndComposition }, window)
            : !isComposing ? new Meaning(new Message { Window = window.Handle, Number = Wm.StartComposition }, window, Waits: true)
            : new Meaning(new Message { Window = window.Handle, Number = Wm.Composition, W = input.Text[^1], L = Text | Cursor }, window);
    }

    /// <summary>Whom the keys go to: what is open under a box, the window that has them, or the one in front.</summary>
    private Window? KeysTo => Dropped?.KeysTo ?? Desk.Of(Focus) ?? Desk.Of(Active);

    private Meaning? MeaningOf(KeyPressed input)
    {
        const uint Repeat = 1, Extended = 1 << 24, WithAlt = 1 << 29, Before = 1 << 30, Up = 1u << 31;
        const uint ToSystem = 4;
        if (KeysTo is not { } window)
        {
            return null;
        }
        int key = Both(input.Key).LastOrDefault(input.Key);
        bool alt = (key == VirtualKey.Alt || input.Held.HasFlag(HeldKeys.Alt)) && !TypesByOption(input, window);
        bool system = (alt && !input.Held.HasFlag(HeldKeys.Control)) || key == VirtualKey.F10 || Focus == 0;
        bool extended = input.Key is VirtualKey.RightControl or VirtualKey.RightAlt or (>= VirtualKey.PageUp and <= VirtualKey.Down) or VirtualKey.Insert or VirtualKey.Delete or VirtualKey.Divide;
        bool before = !input.IsDown || down[key];
        offered = input.IsDown && key is 'Q' or 'H' && input.Held == (HeldKeys.Control | HeldKeys.Command) ? key : 0;
        uint told = Repeat | (extended ? Extended : 0) | (alt && (input.IsDown || key != VirtualKey.Alt) ? WithAlt : 0) | (before ? Before : 0) | (input.IsDown ? 0 : Up);
        return new Meaning(new Message { Window = window.Handle, Number = (input.IsDown ? Wm.KeyDown : Wm.KeyUp) + (system ? ToSystem : 0), W = key, L = (nint)told }, window);
    }

    /// <summary>A Mac's Option types letters of its own where a caret stands, as å: no menu's letter there, as Alt's is on Windows.</summary>
    private static bool TypesByOption(KeyPressed input, Window window) =>
        input.Held.HasFlag(HeldKeys.Option) && !input.Held.HasFlag(HeldKeys.Control) && input.Text.Length > 0 && !char.IsControl(input.Text[0]) && Desk.Mine.Caret.Window == window;

    private Meaning? MeaningOf(PointerInput input)
    {
        if (Desk.Of(Capture) is { } holder)
        {
            return Said(input, holder, Hit.Client);
        }
        if (Desk.Of(input.Window) is not { } given)
        {
            return null;
        }
        // What is open is over all else, shown yet or not; and a button held keeps the system's own mouse with the window it went down in, where Windows' goes on.
        Window top = Dropped is { Window: { IsVisible: true } open } && open.IsAt(input.At) ? open : given.IsAt(input.At) && !given.HasExtended(ExtendedStyle.Transparent) ? given : Desk.TopAt(input.At) ?? given;
        if (top.Thread != Environment.CurrentManagedThreadId)
        {
            Desk.Queue(top.Thread).Add(input with { Window = top.Handle });
            return null;
        }
        if (input is PointerPressed button && IsNobodys(button, top))
        {
            return null;
        }
        if (!top.IsEnabled)
        {
            if (Leaving() is { } gone)
            {
                return gone with { Waits = true };
            }
            if (input is PointerMoved or PointerPressed)
            {
                Desk.Send(top, Wm.SetCursor, top.Handle, WindowKeeper.Pair(Hit.Error, (int)(input is PointerPressed press ? NumberOf(press, top, Hit.Client) : Wm.MouseMove)));
            }
            if (input is PointerPressed { IsDown: true })
            {
                Desk.ToModal(top);
            }
            return null;
        }
        return Find(top, input.At) is var (window, hit) ? Said(input, window, hit) : Leaving() is { } left ? left with { Waits = true } : null;
    }

    /// <summary>Whether a press goes to no window: what the system kept, and one beside what is open, which it closes and does nothing else. That one's going up is told to what
    /// lies under it, as on Windows.</summary>
    private bool IsNobodys(PointerPressed button, Window top)
    {
        if (!button.IsDown && kept == button.Button)
        {
            kept = null;
            return true;
        }
        // Not every system tells of the going up it kept for itself.
        kept = button.IsDown && kept == button.Button ? null : kept;
        if (!button.IsDown || Dropped is not { } open || top == open.Window)
        {
            return false;
        }
        open.Close();
        return true;
    }

    /// <summary>The window a point is on, asked of each on the way (WM_NCHITTEST): what one holds before itself, one that lets the
    /// mouse through passed over, one disabled left to its holder.</summary>
    private static (Window For, int Hit)? Find(Window window, Point at)
    {
        if (!window.IsVisible || !window.IsEnabled || !window.IsAt(at))
        {
            return null;
        }
        if (new Rect(0, 0, window.Client.Width, window.Client.Height).Offset(window.ClientCorner.X, window.ClientCorner.Y).Holds(at))
        {
            foreach (Window child in window.Children.ToArray())
            {
                if (Find(child, at) is { } found)
                {
                    return found;
                }
            }
        }
        int hit = (short)Desk.Send(window, Wm.NcHitTest, 0, WindowKeeper.Pair(at.X, at.Y));
        return hit == Hit.Transparent || window.Destroyed ? null : (window, hit);
    }

    /// <summary>The message a mouse's doing is to a window: outside its client area, one of its frame's, with where on it.</summary>
    private Meaning Said(PointerInput input, Window window, int hit)
    {
        const uint ToFrame = Wm.MouseMove - Wm.NcMouseMove;
        const int FirstSide = 1, SecondSide = 2;
        nint flags = FlagsWith(input);
        nint onScreen = WindowKeeper.Pair(input.At.X, input.At.Y);
        if (input is WheelTurned wheel)
        {
            return new Meaning(new Message { Window = window.Handle, Number = wheel.IsAcross ? Wm.MouseWheelAcross : Wm.MouseWheel, W = WindowKeeper.Pair((int)flags, wheel.Turned), L = onScreen }, window, hit);
        }
        uint number = input is PointerPressed press ? NumberOf(press, window, hit) : Wm.MouseMove;
        int side = input is PointerPressed { Button: PointerButton.Back } ? FirstSide : input is PointerPressed { Button: PointerButton.Forward } ? SecondSide : 0;
        return hit == Hit.Client
            ? new Meaning(new Message { Window = window.Handle, Number = number, W = WindowKeeper.Pair((int)flags, side), L = Within(window, input.At) }, window, hit)
            : new Meaning(new Message { Window = window.Handle, Number = number - ToFrame, W = WindowKeeper.Pair(hit, side), L = onScreen }, window, hit);
    }

    private static nint Within(Window window, Point at) => WindowKeeper.Pair(at.X - window.ClientCorner.X, at.Y - window.ClientCorner.Y);

    private uint NumberOf(PointerPressed input, Window window, int hit)
    {
        const uint Up = 1;
        uint number = input.Button switch { PointerButton.Left => Wm.LeftButtonDown, PointerButton.Right => Wm.RightButtonDown, PointerButton.Middle => Wm.MiddleButtonDown, _ => Wm.SideButtonDown };
        return !input.IsDown ? number + Up : IsSecond(input, window, hit) ? number + Twice : number;
    }

    /// <summary>Whether a press is a double click's second: of the same button on the same window, soon and near enough, where its class asks for them.</summary>
    private bool IsSecond(PointerPressed input, Window window, int hit)
    {
        const uint DoubleClicks = 0x8;
        return ((window.Class.Style & DoubleClicks) != 0 || hit != Hit.Client) && pressed is var (on, button, time, at) && on == window.Handle && button == input.Button && input.Time - time <= DoubleClickTime
            && Math.Abs(input.At.X - at.X) <= DoubleClickAcross / 2 && Math.Abs(input.At.Y - at.Y) <= DoubleClickAcross / 2;
    }

    /// <summary>The buttons and keys held as a mouse's message tells them (MK_), its own button as it leaves it.</summary>
    private nint FlagsWith(PointerInput input)
    {
        const int Left = 1, Right = 2, Shift = 4, Control = 8, Middle = 0x10, Back = 0x20, Forward = 0x40;
        return Held(PointerButton.Left, Left) | Held(PointerButton.Right, Right) | Held(PointerButton.Middle, Middle) | Held(PointerButton.Back, Back) | Held(PointerButton.Forward, Forward)
            | (input.Held.HasFlag(HeldKeys.Shift) ? Shift : 0) | (input.Held.HasFlag(HeldKeys.Control) ? Control : 0);

        int Held(PointerButton button, int flag) => (input is PointerPressed press && press.Button == button ? press.IsDown : down[KeyOf(button)]) ? flag : 0;
    }

    /// <summary>Tells the windows on the way of a message about to be given: whether it still is, as the window may be gone or say the
    /// press only brings it to the front.</summary>
    private bool Tell(Input input, Meaning meaning)
    {
        (Window window, uint number) = (meaning.For, meaning.Message.Number);
        if (number == Wm.MouseLeave)
        {
            leaves = 0;
            rests = null;
            return true;
        }
        if (input is TextComposed composed)
        {
            isOpened = number == Wm.KeyDown;
            if (isOpened)
            {
                typed = null;
                return true;
            }
            isComposing = composed.Text.Length > 0;
            Composed = number == Wm.StartComposition ? (string.Empty, 0) : (composed.Text, composed.At);
            return true;
        }
        if (input is KeyPressed key)
        {
            typed = key.IsDown ? (meaning.Message, TextOf(key)) : null;
            (pressedLast, isUntyped) = ((number, meaning.Message.W, input.Time), false);
            return true;
        }
        if (input is not PointerInput pointer)
        {
            return true;
        }
        if (rests is { } resting && (Math.Abs(resting.At.X - pointer.At.X) > HoverAcross / 2 || Math.Abs(resting.At.Y - pointer.At.Y) > HoverAcross / 2))
        {
            rests = resting with { Since = input.Time, At = pointer.At };
        }
        bool isPress = input is PointerPressed { IsDown: true };
        if (Capture == 0)
        {
            over = meaning.Hit == Hit.Client ? window.Handle : 0;
            if (hot is not null && (hot != window || meaning.Hit == Hit.Client))
            {
                Heat(null, null);
            }
            if (Leaving() is { } left && (leaves != window.Handle || meaning.Hit != Hit.Client))
            {
                // The window the mouse left hears so once the one it is on has been told of it.
                Desk.Queue(left.For.Thread).Post(left.Message with { Time = input.Time, At = pointer.At });
                leaves = 0;
                rests = null;
            }
            // A double click's second press is asked about as any press, and a wheel is none of the cursor's.
            uint asks = input is PointerPressed { IsDown: true } second && IsSecond(second, window, meaning.Hit) ? number - Twice : number;
            nint where = WindowKeeper.Pair(meaning.Hit, (int)asks);
            if (isPress && !BringsForward(window, asks, pointer.At, where))
            {
                return false;
            }
            if (input is not WheelTurned)
            {
                Desk.Send(window, Wm.SetCursor, window.Handle, where);
            }
        }
        if (isPress)
        {
            PointerPressed press = (PointerPressed)input;
            pressed = IsSecond(press, window, meaning.Hit) ? null : (window.Handle, press.Button, press.Time, press.At);
        }
        return !window.Destroyed;
    }

    /// <summary>A press on a window is told to those it stands in (WM_PARENTNOTIFY); the window is asked what it does (WM_MOUSEACTIVATE), in
    /// front already or not, and its top one brought to the front unless it says not to; whether the press goes on to it.</summary>
    private static bool BringsForward(Window window, uint number, Point at, nint where)
    {
        const nint ActivateAndEat = 2, NoActivate = 3, NoActivateAndEat = 4;
        for (Window? child = window; child is { Parent: { } holder } && !child.HasExtended(ExtendedStyle.NoParentNotify) && child.State is not MdiClient; child = holder)
        {
            Desk.Send(holder, Wm.ParentNotify, (nint)number, Within(holder, at));
        }
        nint does = Desk.Send(window, Wm.MouseActivate, window.Top.Handle, where);
        if (Desk.Active != window.Top.Handle && does is not (NoActivate or NoActivateAndEat) && !window.Top.HasExtended(ExtendedStyle.NoActivate) && !window.Destroyed)
        {
            Desk.Activate(window.Top, byPress: true);
        }
        return does is not (ActivateAndEat or NoActivateAndEat);
    }

    /// <summary>TranslateMessage: the characters of the key message taken last, left for its window behind it.</summary>
    public bool Translate(in Message message)
    {
        const uint ToCharacter = Wm.Char - Wm.KeyDown;
        if (message.Number is not (Wm.KeyDown or Wm.KeyUp or Wm.SystemKeyDown or Wm.SystemKeyUp))
        {
            return false;
        }
        // A program may have turned the key to another window meanwhile, as Windows Forms does to a menu that is open: what it types goes there too.
        bool isPressed = typed is { } last && last.Of.Number == message.Number && last.Of.W == message.W;
        string? text = isPressed ? typed!.Value.Text : (message.Number, message.W, message.Time) == pressedLast ? null : TextOf(message);
        if (text is not null && Desk.Of(message.Window) is { } window)
        {
            typed = isPressed ? null : typed;
            foreach (char each in text)
            {
                Desk.Queue(window.Thread).Post(new Message { Window = message.Window, Number = message.Number + ToCharacter, W = each, L = message.L, Time = message.Time, At = message.At });
            }
        }
        return true;
    }

    /// <summary>What a key types that a program posted itself, by the keyboard every program is told it has; null where it only lets one go.</summary>
    private string? TextOf(in Message posted)
    {
        HeldKeys held = (down[VirtualKey.Shift] ? HeldKeys.Shift : 0) | (down[VirtualKey.Control] ? HeldKeys.Control : 0) | (down[VirtualKey.Alt] ? HeldKeys.Alt : 0);
        return posted.Number is Wm.KeyDown or Wm.SystemKeyDown ? TextOf(new KeyPressed((int)posted.W, true, SentCalls.TextOf((int)posted.W, down[VirtualKey.Shift])) { Held = held }) : null;
    }

    /// <summary>What a key types: a control character with the control key, else what the person's layout gives.</summary>
    private static string TextOf(KeyPressed input)
    {
        const char LetterToControl = '@', Delete = '\x7f';
        const int FirstPrivate = 0xF700, LastPrivate = 0xF8FF;
        if (input.Held.HasFlag(HeldKeys.Control) && !input.Held.HasFlag(HeldKeys.Alt))
        {
            return input.Key switch
            {
                >= 'A' and <= 'Z' => ((char)(input.Key - LetterToControl)).ToString(), VirtualKey.Enter => "\n", VirtualKey.Backspace => Delete.ToString(), VirtualKey.Space => " ", VirtualKey.Escape => "\x1b",
                VirtualKey.OpenBracket => "\x1b", VirtualKey.Backslash => "\x1c", VirtualKey.CloseBracket => "\x1d", _ => string.Empty,
            };
        }
        return input.Key switch
        {
            VirtualKey.Enter => "\r", VirtualKey.Backspace => "\b", VirtualKey.Tab => "\t", VirtualKey.Escape => "\x1b",
            _ => string.Concat(input.Text.Where(each => !char.IsControl(each) && each is not (>= (char)FirstPrivate and <= (char)LastPrivate))),
        };
    }

    /// <summary>TrackMouseEvent: a window told once the mouse leaves it, or rests on it so long; at once that it left where the mouse is
    /// not on it.</summary>
    public void Track(Window window, bool leaving, bool resting, uint after)
    {
        bool isOn = Capture == window.Handle || over == window.Handle;
        if (leaving && !isOn)
        {
            Desk.Queue(window.Thread).Post(new Message { Window = window.Handle, Number = Wm.MouseLeave, Time = Ticks.Now, At = KeysNow.At });
            return;
        }
        leaves = leaving ? window.Handle : leaves;
        rests = resting && isOn ? (window.Handle, Ticks.Now, after, KeysNow.At) : rests;
    }

    public void Untrack(Window window, bool leaving, bool resting)
    {
        leaves = leaving && leaves == window.Handle ? 0 : leaves;
        rests = resting && rests?.Window == window.Handle ? null : rests;
    }

    /// <summary>How long until the mouse has rested where a window asked to hear of it, in milliseconds; none where none did.</summary>
    public int? RestsIn => rests is var (_, since, after, _) ? (int)Math.Max(0, (long)after - (Ticks.Now - since)) : null;

    private bool TakeRest(nint window, uint first, uint last, bool remove, out Message message)
    {
        message = default;
        if (RestsIn != 0 || rests is not var (on, _, _, at) || (window != 0 && window != on) || (first, last) != (0, 0) && (Wm.MouseHover < first || Wm.MouseHover > last))
        {
            return false;
        }
        rests = remove ? null : rests;
        if (Desk.Of(on) is not { } held)
        {
            return false;
        }
        message = new Message { Window = on, Number = Wm.MouseHover, L = Within(held, at), Time = Ticks.Now, At = at };
        return true;
    }

    /// <summary>Forgets a destroyed window wherever it was known.</summary>
    public void Forget(nint window)
    {
        Focus = Focus == window ? 0 : Focus;
        Active = Active == window ? 0 : Active;
        Capture = Capture == window ? 0 : Capture;
        leaves = leaves == window ? 0 : leaves;
        over = over == window ? 0 : over;
        rests = rests?.Window == window ? null : rests;
        lock (gate)
        {
            for (LinkedListNode<Input>? node = waiting.First; node is not null;)
            {
                LinkedListNode<Input>? next = node.Next;
                if (node.Value.Window == window)
                {
                    waiting.Remove(node);
                }
                node = next;
            }
        }
    }
}
