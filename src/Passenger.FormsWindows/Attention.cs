using System.Runtime.InteropServices;
using Avalonia.Platform;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Asks for the person's eye without taking the front: a Mac's Dock lets the program's icon jump once, and a Linux desktop marks the window where it lists them,
/// each until the person goes to it. A Wayland desktop hears it of the X server the windows are shown by, so xdg-activation, for windows of Wayland's own, has no part in
/// it. The system's sound is asked for here too. On the windows' thread alone.</summary>
internal static unsafe partial class Attention
{
    private const string X = "libX11.so.6", Objc = "/usr/lib/libobjc.dylib", Kit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    /// <summary>The connection the desktop is told by; 0 where there is no X server.</summary>
    private static readonly Lazy<nint> Server = new(() => XOpenDisplay(0));

    /// <summary>What the Dock gave the last asking, to take it back by.</summary>
    private static nint asked;

    /// <param name="does">Whether it is asked for; else what was asked is taken back.</param>
    public static void Call(IPlatformHandle? window, bool does)
    {
        if (OperatingSystem.IsMacOS())
        {
            OnMac(does);
        }
        else if (window is { HandleDescriptor: "XID" } && Server.Value is not 0 and nint server)
        {
            OnX(server, window.Handle, does);
        }
        else
        {
            Said();
        }
    }

    /// <summary>Brings a window to the front by the moment of a key the desktop itself told of: it lets a program there that the person has just asked for something, and marks the window of
    /// any other (<see cref="PortalKeys.PressedAt"/>).</summary>
    public static void Front(IPlatformHandle? window, uint at)
    {
        const int Longs = 24, ClientMessage = 33, Words = 32, ByProgram = 1;
        const nint ToDesktop = (1 << 19) | (1 << 20);
        if (window is { HandleDescriptor: "XID" } && Server.Value is not 0 and nint server)
        {
            nint* told = stackalloc nint[Longs];
            new Span<nint>(told, Longs).Clear();
            (*(int*)told, told[4], told[5], *(int*)(told + 6)) = (ClientMessage, window.Handle, XInternAtom(server, "_NET_ACTIVE_WINDOW", 0), Words);
            (told[7], told[8]) = (ByProgram, (nint)at);
            _ = XSendEvent(server, XDefaultRootWindow(server), 0, ToDesktop, told);
            _ = XFlush(server);
        }
    }

    /// <summary>The sound the person chose for their system, or none: an X server's bell is what a desktop plays it for.</summary>
    public static void Beep()
    {
        if (OperatingSystem.IsMacOS())
        {
            NSBeep();
        }
        else if (Server.Value is not 0 and nint server)
        {
            _ = XBell(server, 0);
            _ = XFlush(server);
        }
    }

    private static void Said() => Failures.Tell("a window that asks for the person's eye (FlashWindow) isn't marked: nothing on this desktop does so");

    private static void OnMac(bool does)
    {
        const int Once = 10;
        nint program = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"), 0);
        if (does)
        {
            asked = objc_msgSend(program, sel_registerName("requestUserAttention:"), Once);
        }
        else
        {
            _ = objc_msgSend(program, sel_registerName("cancelUserAttentionRequest:"), asked);
        }
    }

    /// <summary>By the mark today's desktops know (_NET_WM_STATE_DEMANDS_ATTENTION), and by the older hint, which some go by alone.</summary>
    private static void OnX(nint server, nint window, bool does)
    {
        // XClientMessageEvent: type, serial, send_event, display, window, message_type, format, data.
        const int Longs = 24, ClientMessage = 33, Words = 32, Add = 1, ByProgram = 1;
        const nint ToDesktop = (1 << 19) | (1 << 20), Urgent = 1 << 8;
        nint root = XDefaultRootWindow(server), mark = XInternAtom(server, "_NET_WM_STATE_DEMANDS_ATTENTION", 0);
        nint* hints = XGetWMHints(server, window);
        nint* given = hints == null ? XAllocWMHints() : hints;
        *given = does ? *given | Urgent : *given & ~Urgent;
        _ = XSetWMHints(server, window, given);
        _ = XFree(given);
        nint* told = stackalloc nint[Longs];
        new Span<nint>(told, Longs).Clear();
        (*(int*)told, told[4], told[5], *(int*)(told + 6)) = (ClientMessage, window, XInternAtom(server, "_NET_WM_STATE", 0), Words);
        (told[7], told[8], told[10]) = (does ? Add : 0, mark, ByProgram);
        _ = XSendEvent(server, root, 0, ToDesktop, told);
        _ = XFlush(server);
        if (does && !IsKnown(server, root, mark))
        {
            Said();
        }
    }

    /// <summary>Whether the desktop says it knows a mark (_NET_SUPPORTED); where no window manager runs nothing says anything.</summary>
    private static bool IsKnown(nint server, nint root, nint mark)
    {
        const int Most = 4096, Atoms = 4;
        nint type, count, left;
        int format;
        nint* all = null;
        if (XGetWindowProperty(server, root, XInternAtom(server, "_NET_SUPPORTED", 0), 0, Most, 0, Atoms, &type, &format, &count, &left, &all) != 0 || all == null)
        {
            return false;
        }
        bool isThere = new ReadOnlySpan<nint>(all, (int)count).Contains(mark);
        _ = XFree(all);
        return isThere;
    }

    [LibraryImport(X)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X)]
    private static partial nint XDefaultRootWindow(nint server);

    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint server, string name, int only);

    [LibraryImport(X)]
    private static partial int XSendEvent(nint server, nint window, int passesOn, nint mask, nint* told);

    [LibraryImport(X)]
    private static partial int XGetWindowProperty(nint server, nint window, nint name, nint from, nint most, int removes, nint wanted, nint* type, int* format, nint* count, nint* left, nint** all);

    [LibraryImport(X)]
    private static partial nint* XGetWMHints(nint server, nint window);

    [LibraryImport(X)]
    private static partial nint* XAllocWMHints();

    [LibraryImport(X)]
    private static partial int XSetWMHints(nint server, nint window, nint* hints);

    [LibraryImport(X)]
    private static partial int XFree(nint* held);

    [LibraryImport(X)]
    private static partial int XBell(nint server, int louder);

    [LibraryImport(Kit)]
    private static partial void NSBeep();

    [LibraryImport(X)]
    private static partial int XFlush(nint server);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);
}
