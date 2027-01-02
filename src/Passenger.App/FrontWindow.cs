using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>Another program's window in front as Passenger is about to come forward of its own accord, so the front can be
/// given back to it: on Windows the window itself, under X11 the window its window manager says is active, on macOS its
/// app, which brings its own key window. Only a program in front may hand the front on, so it is given only while
/// Passenger has it. Wayland tells no program which window is in front, nor lets one bring another's there, and the
/// headless platform has none. UI thread only.</summary>
public abstract partial class FrontWindow
{
    /// <summary>The process whose window it is, by which it is told whose the front was.</summary>
    public abstract int Process { get; }

    /// <summary>The window in front, where it is another program's; null where it is one of Passenger's or the system
    /// doesn't say.</summary>
    public static FrontWindow? Theirs(Window ours)
    {
        try
        {
            return ours.TryGetPlatformHandle() switch
            {
                { HandleDescriptor: "NSWindow" } when OperatingSystem.IsMacOS() => MacApp.InFront(),
                { HandleDescriptor: "HWND" } when OperatingSystem.IsWindows() => WindowsWindow.InFront(),
                { HandleDescriptor: "XID" } when OperatingSystem.IsLinux() => X11Window.InFront(),
                _ => null,
            };
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Brings it in front again, where one of Passenger's windows still is; nothing for one gone meanwhile.</summary>
    public abstract void GiveBack();

    /// <summary>A program on macOS, by its process.</summary>
    private sealed class MacApp(int process) : FrontWindow
    {
        public override int Process => process;

        public static MacApp? InFront()
        {
            nint workspace = MacObjC.Send(MacObjC.Class("NSWorkspace"), MacObjC.Selector("sharedWorkspace"));
            nint app = MacObjC.Send(workspace, MacObjC.Selector("frontmostApplication"));
            // A pid is a C int: the register's upper half is no part of it.
            return app != 0 && unchecked((int)MacObjC.Send(app, MacObjC.Selector("processIdentifier"))) is > 0 and int process && process != Environment.ProcessId
                ? new MacApp(process) : null;
        }

        public override void GiveBack()
        {
            nint ours = MacObjC.Send(MacObjC.Class("NSApplication"), MacObjC.Selector("sharedApplication"));
            nint theirs = MacObjC.Send(MacObjC.Class("NSRunningApplication"), MacObjC.Selector("runningApplicationWithProcessIdentifier:"), (uint)process);
            if (theirs == 0 || !MacObjC.IsTrue(ours, MacObjC.Selector("isActive")))
            {
                return;
            }
            if (!OperatingSystem.IsMacOSVersionAtLeast(14))
            {
                const uint ignoringOtherApps = 2;
                MacObjC.Send(theirs, MacObjC.Selector("activateWithOptions:"), ignoringOtherApps);
                return;
            }
            // From macOS 14 the app in front yields to the one it names, whose activation is refused otherwise.
            MacObjC.Send(ours, MacObjC.Selector("yieldActivationToApplication:"), theirs);
            nint current = MacObjC.Send(MacObjC.Class("NSRunningApplication"), MacObjC.Selector("currentApplication"));
            MacObjC.Send(theirs, MacObjC.Selector("activateFromApplication:options:"), current, 0);
        }
    }

    /// <summary>A window on Windows, which lets the process in front alone choose the next one.</summary>
    private sealed partial class WindowsWindow(nint window, uint process) : FrontWindow
    {
        private const string User32 = "user32.dll";

        public override int Process => (int)process;

        public static WindowsWindow? InFront() =>
            GetForegroundWindow() is var front and not 0 && GetWindowThreadProcessId(front, out uint process) != 0 && process != Environment.ProcessId
                ? new WindowsWindow(front, process) : null;

        public override void GiveBack()
        {
            // Its handle may be another program's by now, or none, and a window put away meanwhile is left so.
            if (GetForegroundWindow() is var front and not 0 && GetWindowThreadProcessId(front, out uint ours) != 0 && ours == Environment.ProcessId
                && GetWindowThreadProcessId(window, out uint its) != 0 && its == process && IsIconic(window) == 0)
            {
                SetForegroundWindow(window);
            }
        }

        [LibraryImport(User32)]
        private static partial nint GetForegroundWindow();

        [LibraryImport(User32)]
        private static partial uint GetWindowThreadProcessId(nint window, out uint process);

        [LibraryImport(User32)]
        private static partial int IsIconic(nint window);

        [LibraryImport(User32)]
        private static partial int SetForegroundWindow(nint window);
    }

    /// <summary>A window under X11, by its window manager's _NET_ACTIVE_WINDOW.</summary>
    private sealed class X11Window(nint window, int process) : FrontWindow
    {
        public override int Process => process;

        private const nint WindowAtom = 33;
        private const nint Cardinal = 6;
        private const int ClientMessage = 33;

        /// <summary>The window active on the display, with the process it names as its own; null for Passenger's, and where either
        /// goes unsaid.</summary>
        public static X11Window? InFront() => OnDisplay(display => Long(display, Xlib.DefaultRootWindow(display), "_NET_ACTIVE_WINDOW", WindowAtom) is { } front and not 0
            && Long(display, front, "_NET_WM_PID", Cardinal) is { } process and > 0 && process != Environment.ProcessId ? new X11Window(front, (int)process) : null);

        public override void GiveBack() => OnDisplay(display =>
        {
            if (Long(display, Xlib.DefaultRootWindow(display), "_NET_ACTIVE_WINDOW", WindowAtom) is not { } front || !IsOurs(display, front)
                || Long(display, window, "_NET_WM_PID", Cardinal) != process)
            {
                return null;
            }
            Xlib.ClientMessage message = new()
            {
                Type = ClientMessage,
                SendEvent = 1,
                Display = display,
                Window = window,
                MessageType = Xlib.InternAtom(display, "_NET_ACTIVE_WINDOW", 0),
                Format = 32,
                // From an application, at no time known, whose own window in front this is.
                Data0 = 1,
                Data2 = front,
            };
            const long substructureNotify = 1 << 19, substructureRedirect = 1 << 20;
            Xlib.SendEvent(display, Xlib.DefaultRootWindow(display), 0, substructureNotify | substructureRedirect, ref message);
            Xlib.Flush(display);
            return this;
        });

        private static bool IsOurs(nint display, nint window) => Long(display, window, "_NET_WM_PID", Cardinal) == Environment.ProcessId;

        /// <summary>A window's property of one number, by its name; null where it has none.</summary>
        private static unsafe nint? Long(nint display, nint window, string property, nint type)
        {
            if (Xlib.GetWindowProperty(display, window, Xlib.InternAtom(display, property, 0), 0, 1, 0, type, out _, out int format, out nuint items, out _, out nint data) != 0 || data == 0)
            {
                return null;
            }
            try
            {
                return format == 32 && items == 1 ? *(nint*)data : null;
            }
            finally
            {
                Xlib.Free(data);
            }
        }

        /// <summary>What a display connection of its own answers; null where none opens.</summary>
        private static X11Window? OnDisplay(Func<nint, X11Window?> asked)
        {
            nint display = Xlib.OpenDisplay(0);
            if (display == 0)
            {
                return null;
            }
            try
            {
                return asked(display);
            }
            finally
            {
                Xlib.CloseDisplay(display);
            }
        }
    }
}
