using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Passenger.FormsWindows;

/// <summary>The button a window's frame is closed by, which a form without a control box has none of: a Mac greys it, and an X server's desktop leaves it out or greys it where it goes by what a
/// window says may be done with it (_MOTIF_WM_HINTS), as GNOME and KDE do. Avalonia has no word for it. On the windows' thread alone.</summary>
internal static unsafe partial class CloseButton
{
    private const string X = "libX11.so.6", Objc = "/usr/lib/libobjc.dylib";

    /// <summary>The connection the hints are written by; 0 where there is no X server.</summary>
    private static readonly Lazy<nint> Server = new(() => XOpenDisplay(0));

    /// <param name="before">Whether it had one before, as the system's own frame does: nothing is done where that is right.</param>
    public static void Give(Window shell, bool before, bool can)
    {
        if (can && before)
        {
            return;
        }
        // Avalonia says anew what may be done as any of it changes, a moment from now at the latest.
        Dispatcher.UIThread.Post(() => Write(shell.TryGetPlatformHandle(), can), DispatcherPriority.Background);
    }

    private static void Write(IPlatformHandle? window, bool can)
    {
        if (window is { HandleDescriptor: "NSWindow" })
        {
            const nint Closes = 0;
            nint button = objc_msgSend(window.Handle, sel_registerName("standardWindowButton:"), Closes);
            if (button != 0)
            {
                _ = objc_msgSend(button, sel_registerName("setEnabled:"), can ? 1 : 0);
            }
        }
        else if (window is { HandleDescriptor: "XID" } && Server.Value is not 0 and nint server)
        {
            OnX(server, window.Handle, can);
        }
    }

    /// <summary>The functions (the second of five longs) are those listed, but where the first bit says all others.</summary>
    private static void OnX(nint server, nint window, bool can)
    {
        const int Longs = 5, Bits = 32, Replace = 0;
        const nint AllBut = 1, Close = 1 << 5;
        nint name = XInternAtom(server, "_MOTIF_WM_HINTS", 0), type, count, left;
        int format;
        nint* hints = null;
        if (XGetWindowProperty(server, window, name, 0, Longs, 0, name, &type, &format, &count, &left, &hints) != 0 || hints == null)
        {
            return;
        }
        if (count == Longs && (hints[1] & AllBut) == 0)
        {
            hints[1] = can ? hints[1] | Close : hints[1] & ~Close;
            _ = XChangeProperty(server, window, name, name, Bits, Replace, hints, Longs);
            _ = XFlush(server);
        }
        _ = XFree(hints);
    }

    [LibraryImport(X)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XInternAtom(nint server, string name, int only);

    [LibraryImport(X)]
    private static partial int XGetWindowProperty(nint server, nint window, nint name, nint from, nint most, int removes, nint wanted, nint* type, int* format, nint* count, nint* left, nint** all);

    [LibraryImport(X)]
    private static partial int XChangeProperty(nint server, nint window, nint name, nint type, int format, int how, nint* data, int count);

    [LibraryImport(X)]
    private static partial int XFree(nint* data);

    [LibraryImport(X)]
    private static partial int XFlush(nint server);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);
}
