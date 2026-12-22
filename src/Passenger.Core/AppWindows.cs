using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Passenger.Core;

/// <summary>The windows a program shows on Windows, asked to close as a person closes them, which a desktop app takes for
/// its end: each top-level window of its own that is seen and that no other window owns.</summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class AppWindows
{
    private const string User32 = "user32.dll";

    /// <summary>WM_CLOSE, what a window's own close button sends it.</summary>
    private const uint CloseMessage = 0x0010;

    /// <summary>GW_OWNER, GetWindow's question of the window that owns one.</summary>
    private const uint Owner = 4;

    /// <summary>DESKTOP_READOBJECTS and DESKTOP_WRITEOBJECTS: a desktop opened to list its windows and send to them.</summary>
    private const uint ReadAndWrite = 0x0081;

    /// <summary>Asks a process's windows to close, those on the <paramref name="desktop"/> it was started on where it is one
    /// of its own (<see cref="OwnDesktop"/>); false where it shows none.</summary>
    public static bool Close(int process, string? desktop)
    {
        if (desktop is null)
        {
            return CloseOn(0, process);
        }
        // A window takes messages only from its own desktop's threads, which this one is not to leave its own for.
        bool closed = false;
        ApartThreads.Start("Passenger app windows", () =>
        {
            nint there = OpenDesktopW(desktop, 0, 0, ReadAndWrite);
            closed = there != 0 && SetThreadDesktop(there) != 0 && CloseOn(there, process);
        }).Join();
        return closed;
    }

    private static bool CloseOn(nint desktop, int process)
    {
        Closing closing = new((uint)process);
        GCHandle held = GCHandle.Alloc(closing);
        try
        {
            _ = EnumDesktopWindows(desktop, &Each, GCHandle.ToIntPtr(held));
        }
        finally
        {
            held.Free();
        }
        return closing.Asked;
    }

    [UnmanagedCallersOnly]
    private static int Each(nint window, nint state)
    {
        Closing closing = (Closing)GCHandle.FromIntPtr(state).Target!;
        if (GetWindowThreadProcessId(window, out uint process) != 0 && process == closing.Process && IsWindowVisible(window) != 0 && GetWindow(window, Owner) == 0)
        {
            closing.Asked |= PostMessageW(window, CloseMessage, 0, 0) != 0;
        }
        return 1;
    }

    private sealed class Closing(uint process)
    {
        public uint Process { get; } = process;

        public bool Asked { get; set; }
    }

    [LibraryImport(User32)]
    private static partial int EnumDesktopWindows(nint desktop, delegate* unmanaged<nint, nint, int> each, nint state);

    [LibraryImport(User32)]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport(User32)]
    private static partial int IsWindowVisible(nint window);

    [LibraryImport(User32)]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport(User32)]
    private static partial int PostMessageW(nint window, uint message, nint first, nint second);

    [LibraryImport(User32, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint OpenDesktopW(string name, uint flags, int inherit, uint access);

    [LibraryImport(User32)]
    private static partial int SetThreadDesktop(nint desktop);
}
