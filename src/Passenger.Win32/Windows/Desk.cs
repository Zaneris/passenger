using System.Collections.Concurrent;

namespace Passenger.Win32;

/// <summary>The windows there are: their classes, the top ones in the order they stand, which has the keys, the mouse or the
/// front, their threads' queues, and messages between them.</summary>
internal static unsafe class Desk
{
    private static readonly Lock Gate = new();
    private static readonly List<Window> Standing = [];
    private static readonly ConcurrentDictionary<int, MessageQueue> Queues = new();
    private static int atoms = 0xC000;

    public static ConcurrentDictionary<string, WindowClass> Classes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The window every top one stands on: the whole screen, of the class the system gives it.</summary>
    public static Window Desktop { get; } = MakeDesktop();

    public static nint Focus { get; set; }
    public static nint Active { get; set; }
    public static nint Capture { get; private set; }

    /// <summary>The top windows, the front one first.</summary>
    public static Window[] Tops
    {
        get
        {
            lock (Gate)
            {
                return [.. Standing];
            }
        }
    }

    private static Window MakeDesktop()
    {
        Rect screen = new(0, 0, Screen.Width, Screen.Height);
        Window desktop = new() { Class = new WindowClass("#32769", 0, 0, 0, 0, 0, Atom()) { System = true }, Bounds = screen, Client = screen, Style = Style.Visible };
        desktop.Handle = Handles.Add(desktop);
        return desktop;
    }

    public static int Atom() => Interlocked.Increment(ref atoms);

    public static Window? Of(nint handle) => Handles.Of<Window>(handle);

    public static MessageQueue Queue(int thread) => Queues.GetOrAdd(thread, _ => new MessageQueue());

    public static MessageQueue Mine => Queue(Environment.CurrentManagedThreadId);

    /// <summary>The windows a window stands among, the front one first.</summary>
    public static IReadOnlyList<Window> SiblingsOf(Window window) => window.Parent is { } parent ? parent.Children : Tops;

    /// <summary>Puts a window in its place among its siblings: after one of them, or first or last (HWND_).</summary>
    public static void Stand(Window window, nint after)
    {
        lock (Gate)
        {
            List<Window> siblings = window.Parent?.Children ?? Standing;
            siblings.Remove(window);
            int at = after switch
            {
                Place.Top or Place.Topmost or Place.NotTopmost => 0,
                Place.Bottom => siblings.Count,
                _ => Of(after) is { } front && siblings.IndexOf(front) is >= 0 and int found ? found + 1 : 0,
            };
            siblings.Insert(at, window);
        }
    }

    /// <summary>Takes a window from among its siblings.</summary>
    public static void Leave(Window window)
    {
        lock (Gate)
        {
            (window.Parent?.Children ?? Standing).Remove(window);
        }
    }

    /// <summary>A message given to a window's procedure, on the window's thread; 0 where the window is gone.</summary>
    public static nint Send(Window window, uint message, nint w = 0, nint l = 0)
    {
        if (window.Destroyed || window.Procedure == 0)
        {
            return 0;
        }
        return window.Thread == Environment.CurrentManagedThreadId
            ? ((delegate* unmanaged<nint, uint, nint, nint, nint>)window.Procedure)(window.Handle, message, w, l)
            : Queue(window.Thread).Send(() => Send(window, message, w, l));
    }

    /// <summary>A message a control gives the window it stands in, as each of the system's own does.</summary>
    public static nint Tell(Window control, uint message, nint w, nint l) => Send(control.Parent ?? control, message, w, l);

    /// <summary>WM_COMMAND from a control to the window it stands in: what came of it, its id with it.</summary>
    public static void Notify(Window control, int what) => Tell(control, Wm.Command, (control.Id & 0xFFFF) | ((nint)what << 16), control.Handle);

    /// <summary>The mouse given to a window, or to none: one that had it and loses it to another is told.</summary>
    public static nint CaptureBy(nint handle)
    {
        nint before = Capture;
        Capture = handle;
        if (before != handle && Of(before) is { } lost)
        {
            Send(lost, Wm.CaptureChanged, 0, handle);
        }
        return before;
    }

    /// <summary>The window in front from now on, each of the two told (WM_NCACTIVATE, WM_ACTIVATE).</summary>
    public static void Activate(Window window)
    {
        nint before = Active;
        if (before == window.Handle)
        {
            return;
        }
        Active = window.Handle;
        if (Of(before) is { } was)
        {
            Send(was, Wm.NcActivate, 0);
            Send(was, Wm.Activate, 0, window.Handle);
        }
        if (Active == window.Handle)
        {
            Send(window, Wm.NcActivate, 1);
            Send(window, Wm.Activate, 1, before);
        }
    }

    /// <summary>The keys given to a window, or to none, each of the two told; its top window comes to the front first. The one
    /// that had them.</summary>
    public static nint FocusOn(nint handle)
    {
        nint before = Focus;
        if (before == handle || (handle != 0 && Of(handle) is null))
        {
            return before;
        }
        if (Of(handle) is { } asked)
        {
            Activate(asked.Top);
            before = Focus;
        }
        Focus = handle;
        if (Of(before) is { } was)
        {
            Send(was, Wm.KillFocus, handle);
        }
        if (Focus == handle && Of(handle) is { } window)
        {
            Send(window, Wm.SetFocus, before);
        }
        return before;
    }

    /// <summary>Forgets a destroyed window wherever it was known.</summary>
    public static void Forget(Window window)
    {
        Leave(window);
        Queue(window.Thread).Forget(window.Handle);
        Focus = Focus == window.Handle ? 0 : Focus;
        Active = Active == window.Handle ? 0 : Active;
        Capture = Capture == window.Handle ? 0 : Capture;
        Interlocked.Decrement(ref window.Class.Windows);
        Handles.Remove(window.Handle);
        window.Pixels?.Dispose();
        window.Pixels = null;
    }
}

/// <summary>The one screen the windows stand on, and the scale their pixels are drawn at.</summary>
internal static class Screen
{
    public const int Width = 1920, Height = 1080;

    /// <summary>The height the taskbar takes.</summary>
    public const int Taskbar = 48;

    /// <summary>How wide and how tall a window may be.</summary>
    public static int MostWidth => Core.FormsScreen.MostWindow ?? Width + 20;

    public static int MostHeight => Core.FormsScreen.MostWindow ?? Height + 20;

    /// <summary>The screen's own handle, as a monitor.</summary>
    public const nint Handle = 0x10001;

    /// <summary>How many pixels a top window draws for each of its units, across and down.</summary>
    public static float Scale { get; set; } = 1;
}
