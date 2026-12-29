using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What windows are told as the mouse and the keys are used on them, in turn: moved and pressed by the system's own
/// functions for it (SetCursorPos, SendInput), so on Windows it takes a desktop nobody else is using.</summary>
internal static unsafe class Clicks
{
    private const uint Child = 0x40000000, Visible = 0x10000000, Overlapped = 0x00CF0000, DoubleClicks = 0x8, NoParentNotify = 0x4;
    private const int LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, Wheel = 0x800;

    private static readonly Dictionary<uint, string> Names = new()
    {
        [0x6] = "ACTIVATE", [0x7] = "SETFOCUS", [0x8] = "KILLFOCUS", [0x20] = "SETCURSOR", [0x21] = "MOUSEACTIVATE", [0x7B] = "CONTEXTMENU", [0x84] = "NCHITTEST", [0x100] = "KEYDOWN", [0x101] = "KEYUP", [0x102] = "CHAR",
        [0x104] = "SYSKEYDOWN", [0x105] = "SYSKEYUP", [0x106] = "SYSCHAR", [0x112] = "SYSCOMMAND", [0x200] = "MOUSEMOVE", [0x201] = "LBUTTONDOWN", [0x202] = "LBUTTONUP", [0x203] = "LBUTTONDBLCLK", [0x204] = "RBUTTONDOWN",
        [0x205] = "RBUTTONUP", [0x20A] = "MOUSEWHEEL", [0x210] = "PARENTNOTIFY", [0x215] = "CAPTURECHANGED", [0x2A3] = "MOUSELEAVE",
    };

    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];

    [UnmanagedCallersOnly]
    private static nint Proc(nint window, uint message, nint w, nint l)
    {
        if (Known.TryGetValue(window, out string? name) && Names.TryGetValue(message, out string? said))
        {
            string told = message switch
            {
                0x200 or 0x201 or 0x202 or 0x203 or 0x204 or 0x205 => $"({(short)l},{(short)(l >> 16)} {w:X})", 0x6 => $"({w & 0xFFFF})", 0x20 or 0x21 => $"({(short)l},{(l >> 16) & 0xFFFF:X})", 0x20A => $"({(short)(w >> 16)})",
                0x210 => $"({w & 0xFFFF:X})", 0x100 or 0x101 or 0x104 or 0x105 or 0x102 or 0x106 => $"({w:X} {(uint)l >> 29:X})", 0x112 => $"({w & 0xFFF0:X} {l:X})", _ => string.Empty,
            };
            string line = $"{name}.{said}{told}";
            // How often a place is asked about while the mouse stands is Windows' own affair.
            if (message != 0x84 || Log.Count == 0 || Log[^1] != line)
            {
                Log.Add(line);
            }
        }
        return DefWindowProcW(window, message, w, l);
    }

    private static nint Make(string name, uint style, uint extended, int x, int y, int width, int height, nint parent)
    {
        nint made = CreateWindowExW(extended, "Clicked", name, style, x, y, width, height, parent, 0, 0, 0);
        Known[made] = name;
        return made;
    }

    /// <summary>Whether the calling thread is a hand's, which looks at no messages.</summary>
    [ThreadStatic] private static bool isHand;

    internal static bool IsHand => isHand;

    /// <summary>Does something with the mouse from a thread of its own while this one takes its messages: Windows holds a thread in a loop of its own while
    /// a scroll bar is held, and what comes next must come from elsewhere.</summary>
    /// <param name="takes">How this thread takes its messages meanwhile, where that isn't by hand: Windows Forms' own way, by which keys are looked at first.</param>
    internal static void Hand(Action does, Action? takes = null)
    {
        Exception? failed = null;
        Thread hand = new(() =>
        {
            isHand = true;
            try
            {
                does();
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        hand.Start();
        while (!hand.Join(5))
        {
            if (takes is null)
            {
                Pump(1);
            }
            else
            {
                takes();
            }
        }
        if (takes is null)
        {
            Pump();
        }
        if (failed is not null)
        {
            throw new InvalidOperationException("the hand failed", failed);
        }
    }

    internal static void Pump(int quietFor = 8)
    {
        if (isHand)
        {
            Thread.Sleep(quietFor * 15);
            return;
        }
        // Until nothing more comes for a while: what is done to the desk reaches the program a moment later.
        for (int quiet = 0; quiet < quietFor; quiet++)
        {
            MSG message;
            while (PeekMessageW(&message, 0, 0, 0, 1) != 0)
            {
                TranslateMessage(&message);
                DispatchMessageW(&message);
                quiet = 0;
            }
            Thread.Sleep(10);
        }
    }

    /// <summary>A hand's next step of several, and a rest until the program has done what it asks, a second at most where that is nothing: a move that comes before the program has taken the
    /// one before swallows it, on Windows too, and an event less is told.</summary>
    internal static void Step(Action does, Func<object> stands)
    {
        const int Most = 1000, Again = 15;
        object before = stands();
        does();
        for (int waited = 0; waited < Most && stands().Equals(before); waited += Again)
        {
            Thread.Sleep(Again);
        }
        Pump(1);
    }

    private static void Each(string asked, Action does)
    {
        Pump();
        Log.Clear();
        does();
        Pump();
        Program.Tell(asked, string.Join(' ', Log));
    }

    internal static void At(nint window, int x, int y)
    {
        POINT point = new() { X = x, Y = y };
        ClientToScreen(window, &point);
        SetCursorPos(point.X, point.Y);
    }

    internal static void Mouse(int does, int data = 0)
    {
        INPUT input = new() { Type = 0, Flags = (uint)does, MouseData = data };
        SendInput(1, &input, sizeof(INPUT));
    }

    internal static void Press()
    {
        Mouse(LeftDown);
        Mouse(LeftUp);
    }

    private static void Key(ushort key, params ushort[] held)
    {
        foreach (ushort each in (ushort[])[.. held, key])
        {
            Send(each, up: false);
        }
        foreach (ushort each in (ushort[])[key, .. held.Reverse()])
        {
            Send(each, up: true);
        }

        static void Send(ushort key, bool up)
        {
            INPUT input = new() { Type = 1 };
            ((ushort*)&input.X)[0] = key;
            ((uint*)&input.X)[1] = up ? 2u : 0;
            SendInput(1, &input, sizeof(INPUT));
        }
    }

    public static void Ask()
    {
        const ushort Escape = 0x1B, Alt = 0x12, Control = 0x11, Shift = 0x10;
        fixed (char* name = "Clicked")
        {
            WNDCLASSW described = new() { Style = DoubleClicks, Proc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Proc, Name = name, Background = 16 };
            RegisterClassW(&described);
        }
        nint first = Make("first", Overlapped, 0, 100, 100, 300, 200, 0);
        nint one = Make("one", Child | Visible, 0, 10, 10, 80, 60, first);
        nint quiet = Make("quiet", Child | Visible, NoParentNotify, 100, 10, 80, 60, first);
        nint second = Make("second", Overlapped, 0, 450, 100, 300, 200, 0);
        nint other = Make("other", Child | Visible, 0, 10, 10, 80, 60, second);
        nint apart = Make("apart", Overlapped, 0, 800, 100, 100, 100, 0);
        foreach (nint each in new[] { first, second })
        {
            SetWindowPos(each, -1, 0, 0, 0, 0, 0x53);
        }
        At(first, 250, 140);
        Press();
        Each("move onto a child", () => At(one, 20, 20));
        Each("move on it", () => At(one, 22, 21));
        Each("press on a child of the window in front", Press);
        Thread.Sleep(700);
        Each("press twice", () => { Press(); Press(); });
        Thread.Sleep(700);
        Each("press three times", () => { Press(); Press(); Press(); });
        Thread.Sleep(700);
        Each("press the right button", () => { Mouse(RightDown); Mouse(RightUp); });
        Each("turn the wheel", () => Mouse(Wheel, -120));
        Each("move to one that keeps quiet to its holder", () => At(quiet, 20, 20));
        Each("press on it", Press);
        Each("press on a child of the other window", () => { At(other, 20, 20); Press(); });
        Each("drag out of one that takes the mouse", () => { SetCapture(other); At(first, 250, 140); });
        Each("let go of the mouse there", () => ReleaseCapture());
        At(one, 20, 20);
        Each("let go of the mouse as it moves on", () =>
        {
            SetCapture(one);
            At(quiet, 20, 20);
            ReleaseCapture();
        });
        Each("ask to hear of leaving, and leave", () => { At(one, 20, 20); Pump(); Log.Clear(); Leave(one); At(quiet, 20, 20); });
        Each("ask it while elsewhere", () => Leave(one));
        EnableWindow(one, 0);
        Each("press on a disabled child", () => { At(one, 20, 20); Press(); });
        EnableWindow(one, 1);
        SetFocus(one);
        Each("a key", () => Key('A'));
        Each("a key with Shift", () => Key('A', Shift));
        Each("a key with Control", () => Key('C', Control));
        Each("a key with Alt", () => Key('X', Alt));
        Each("Alt alone, then Escape", () =>
        {
            Key(Alt);
            Key(Escape);
        });
        Each("Alt with Control", () => Key('X', Control, Alt));
        SetFocus(0);
        Each("a key with no window that has the keys", () => Key('B'));
        SetFocus(one);
        Each("press on the other, disabled", () => { EnableWindow(second, 0); At(other, 20, 20); Press(); });
        foreach (nint each in new[] { apart, second, first })
        {
            DestroyWindow(each);
        }
    }

    private static void Leave(nint window)
    {
        TRACKMOUSEEVENT asked = new() { Size = (uint)sizeof(TRACKMOUSEEVENT), Flags = 2, Window = window };
        TrackMouseEvent(&asked);
    }
}
