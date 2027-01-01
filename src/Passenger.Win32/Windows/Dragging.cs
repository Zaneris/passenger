using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>A window that takes drops, and what is told of them.</summary>
internal readonly record struct TakesDrops(nint Window, nint Target);

/// <summary>Something dragged from one control to another by the mouse (DoDragDrop): until the button goes up the thread hears of the mouse and the keys alone
/// here. At each move and each key the one it comes from is asked whether it goes on (IDropSource), the window under the mouse, or the nearest round it
/// that takes drops, is told and says what it would do (IDropTarget), and the one it comes from hears of that.</summary>
internal static unsafe class Dragging
{
    /// <summary>What the one it comes from answers: that it is dropped, taken back, or looks as always.</summary>
    public const int Drops = 0x00040100, Cancels = 0x00040101, LooksAsAlways = 0x00040102;

    private const int NotRegistered = unchecked((int)0x80040100), RegisteredAlready = unchecked((int)0x80040101), NoWindow = unchecked((int)0x80040102);

    /// <summary>Where in each interface's table its calls are.</summary>
    private const int GoesOn = 3, Looks = 4, Leaves = 5;
    public const int Enters = 3, Over = 4, Dropped = 6;

    /// <summary>What is done with what is dragged (DROPEFFECT_).</summary>
    private const uint Copy = 1, Move = 2, Link = 4;

    /// <summary>The windows that take drops, each with what is told of them.</summary>
    private static readonly ConcurrentDictionary<nint, nint> Targets = new();

    public static int Register(nint window, nint target)
    {
        if (Desk.Of(window) is null || target == 0)
        {
            return target == 0 ? Results.InvalidArgument : NoWindow;
        }
        if (!Targets.TryAdd(window, target))
        {
            return RegisteredAlready;
        }
        Marshal.AddRef(target);
        return Results.Ok;
    }

    public static int Revoke(nint window)
    {
        if (!Targets.TryRemove(window, out nint target))
        {
            return NotRegistered;
        }
        Marshal.Release(target);
        return Results.Ok;
    }

    /// <summary>What the mouse is over while it is over another program's window: none of this one's, and not nothing either.</summary>
    private static readonly TakesDrops Elsewhere = new(-1, 0);

    /// <summary>How soon the window under the mouse is told again while that rests on it, in milliseconds: some scroll by it.</summary>
    private const int Again = 50;

    /// <summary>Drags an object of the program's until it is dropped or taken back; what was done with it, and which of the two it was.</summary>
    public static int Do(nint data, nint source, uint allowed, uint* done)
    {
        *done = 0;
        MessageQueue mine = Desk.Mine;
        // The one pressed on lets go of the mouse; what comes of it comes here, wherever it goes.
        Desk.CaptureBy(0);
        mine.Input.Capture = Desk.Active;
        // Nothing is asked before the mouse moves; then it is over something, or over nothing for the first time.
        TakesDrops? before = null;
        TakesDrops over = default;
        (uint takes, Point at) = (0, mine.Input.At);
        int? ended = null;
        long due = 0;
        // What the window of another program under the mouse would do with it; null over the program's own.
        uint? outside = null;
        DragWay? way = WindowSystem.It?.Drags();
        try
        {
            Drag();
        }
        finally
        {
            way?.End();
        }
        mine.Input.Capture = 0;
        mine.Input.LetGoOfMouse();
        mine.Wake();
        InputCalls.ShowCursor();
        *done = takes;
        return ended ?? Cancels;

        void Drag()
        {
            while (ended is null)
            {
                if (way is null && LetOut(data, allowed) is { } elsewhere)
                {
                    (takes, ended) = (elsewhere, Drops);
                    break;
                }
                Message message;
                if (MessageCalls.PeekMessageW(&message, 0, 0, 0, 1) == 0)
                {
                    if (before is null)
                    {
                        MessageCalls.WaitMessage();
                    }
                    else if (due > Ticks.Now)
                    {
                        mine.Wait((int)(due - Ticks.Now));
                    }
                    else
                    {
                        ended = Ask(false);
                    }
                    continue;
                }
                switch (message.Number)
                {
                    case Wm.Quit:
                        mine.Quit((int)message.W);
                        Leave(ref over);
                        ended = Cancels;
                        break;
                    case (>= Wm.MouseMove and <= Wm.LastOfMouse) or (>= Wm.NcMouseMove and <= Wm.NcLastOfMouse):
                        // The mouse given back by the one pressed on is said to move where it is.
                        if (before is null && message.Number == Wm.MouseMove && (message.At.X, message.At.Y) == (at.X, at.Y))
                        {
                            break;
                        }
                        at = message.At;
                        ended = Ask(false);
                        break;
                    case >= Wm.KeyDown and <= Wm.LastKey:
                        ended = Ask(message.Number == Wm.KeyDown && message.W == VirtualKey.Escape);
                        break;
                    default:
                        MessageCalls.TranslateMessage(&message);
                        MessageCalls.DispatchMessageW(&message);
                        break;
                }
            }
        }

        int? Ask(bool escape)
        {
            due = Ticks.Now + Again;
            const uint Buttons = 0x13;
            uint keys = Held();
            bool isLetGo = (keys & Buttons) != 0 && way is { IsLetGo: true };
            keys &= isLetGo ? ~Buttons : ~0u;
            int goesOn = ((delegate* unmanaged<nint, int, uint, int>)Call(source, GoesOn))(source, escape ? 1 : 0, keys);
            if (goesOn is not Results.Ok and not Drops || (isLetGo && goesOn == Drops && outside is null))
            {
                Leave(ref over);
                takes = 0;
                return goesOn;
            }
            outside = goesOn == Results.Ok ? way?.Over(() => Clip.Read(data, own: false), Wanted(keys, allowed), allowed) : outside;
            if (outside is { } there)
            {
                // Come back from there every window is another than the last, also one that takes nothing.
                before = Elsewhere;
                Leave(ref over);
                takes = goesOn == Results.Ok ? there : DropOutside(way!, allowed);
                if (goesOn == Results.Ok)
                {
                    Look();
                    return null;
                }
                return Drops;
            }
            TakesDrops now = TargetAt(at);
            if (now != before)
            {
                before = now;
                Leave(ref over);
                (over, takes) = (now, 0);
                if (over.Target != 0)
                {
                    takes = Tell(over, Enters, data, keys, at, allowed);
                }
                Look();
                if (goesOn == Results.Ok && over.Target != 0)
                {
                    takes = Tell(over, Over, data, keys, at, allowed);
                    Look();
                }
            }
            else if (goesOn == Results.Ok)
            {
                if (over.Target != 0)
                {
                    takes = Tell(over, Over, data, keys, at, allowed);
                    Look();
                }
            }
            if (goesOn == Results.Ok)
            {
                return null;
            }
            if (takes == 0)
            {
                Leave(ref over);
            }
            else
            {
                takes = Tell(over, Dropped, data, keys, at, allowed);
            }
            return Drops;
        }

        void Look()
        {
            if (((delegate* unmanaged<nint, uint, int>)Call(source, Looks))(source, takes) == LooksAsAlways)
            {
                WindowSystem.It?.Cursor((takes & Move) != 0 ? WindowSystem.MovingCursor : (takes & Copy) != 0 ? WindowSystem.CopyingCursor : (takes & Link) != 0 ? WindowSystem.LinkingCursor : WindowSystem.RefusingCursor);
            }
        }
    }

    /// <summary>What the keys ask to be done with something dragged to another program: with none copied, where that is allowed, as nobody then loses what they had.</summary>
    private static uint Wanted(uint keys, uint allowed)
    {
        const uint Shift = 0x4, Control = 0x8;
        uint asked = (keys & (Shift | Control)) switch { Shift | Control => Link, Shift => Move, Control => Copy, _ => 0 };
        return new[] { asked, Copy, Move, Link }.FirstOrDefault(each => (each & allowed) != 0);
    }

    private static uint DropOutside(DragWay way, uint allowed) => Modal.Until<object>(0, (_, answer) => way.Drop(allowed, took => answer(took)), takesInput: true) is uint took ? took : 0;

    /// <summary>Where the mouse is over no window of the program's, the system goes on with what other programs can take: what was done with it once it is
    /// dropped or taken back, anywhere; none while it stays here. Come back over the program's windows, it is a <see cref="Visit"/> there.</summary>
    private static uint? LetOut(nint data, uint allowed)
    {
        if (WindowSystem.It is not { LetsOut: true } system || WindowCalls.WindowFromPoint(KeysNow.At) != 0)
        {
            return null;
        }
        Clipped what = Clip.Read(data, own: false);
        if (what.IsEmpty)
        {
            return null;
        }
        Visit.Own = (data, allowed);
        object? done = Modal.Until<object>(0, (_, answer) => system.DragOut(Desk.Active, what, allowed, took => answer(took)), takesInput: true);
        Visit.Own = null;
        return done is uint took ? took : 0;
    }

    private static nint Call(nint held, int which) => (*(nint**)held)[which];

    /// <summary>A window is told on its own thread.</summary>
    private static nint On(nint window, Func<nint> does) => Desk.Of(window) is { } there && there.Thread != Environment.CurrentManagedThreadId ? Desk.Queue(there.Thread).Send(does) : does();

    /// <summary>A window that takes drops told of one (IDropTarget): what it would do with it, or did, of what may be done.</summary>
    public static uint Tell(TakesDrops told, int what, nint data, uint keys, Point at, uint allowed)
    {
        uint* may = stackalloc uint[1] { allowed };
        nint target = told.Target;
        _ = On(told.Window, () => what == Over
            ? ((delegate* unmanaged<nint, uint, Point, uint*, int>)Call(target, what))(target, keys, at, may)
            : ((delegate* unmanaged<nint, nint, uint, Point, uint*, int>)Call(target, what))(target, data, keys, at, may));
        return *may & allowed;
    }

    public static void Leave(ref TakesDrops over)
    {
        if (over.Target is not 0 and nint target)
        {
            _ = On(over.Window, () => ((delegate* unmanaged<nint, int>)Call(target, Leaves))(target));
        }
        over = default;
    }

    /// <summary>The nearest window that takes drops, from the one under a point out.</summary>
    public static TakesDrops TargetAt(Point at)
    {
        for (Window? each = Desk.Of(WindowCalls.WindowFromPoint(at)); each is not null; each = each.Parent)
        {
            if (Targets.TryGetValue(each.Handle, out nint target))
            {
                return new TakesDrops(each.Handle, target);
            }
        }
        return default;
    }

    /// <summary>The buttons and keys held as of the message taken last (MK_).</summary>
    private static uint Held()
    {
        const uint Left = 0x1, Right = 0x2, Shift = 0x4, Control = 0x8, Middle = 0x10, Alt = 0x20;
        return Of(VirtualKey.LeftButton, Left) | Of(VirtualKey.RightButton, Right) | Of(VirtualKey.Shift, Shift) | Of(VirtualKey.Control, Control) | Of(VirtualKey.MiddleButton, Middle) | Of(VirtualKey.Alt, Alt);

        static uint Of(int key, uint held) => InputCalls.GetKeyState(key) < 0 ? held : 0;
    }
}
