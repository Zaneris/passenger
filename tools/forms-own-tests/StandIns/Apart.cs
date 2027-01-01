using System.Runtime.InteropServices;

namespace Passenger.FormsOwnTests;

/// <summary>A window station of the tests' own on Windows, whose clipboard and keys are no person's: everything of a run there stays in it, and none of its windows are seen.</summary>
public static partial class Apart
{
    /// <summary>What begins a run that is to be there.</summary>
    public const string Asked = "--apart";

    private static nint desktop;

    public static void Begin()
    {
        const uint All = 0x10000000;
        nint station = CreateWindowStationW(0, 0, All, 0);
        if (station == 0 || SetProcessWindowStation(station) == 0)
        {
            throw new InvalidOperationException($"no window station of its own: {Marshal.GetLastPInvokeError()}");
        }
        desktop = CreateDesktopW("Tests", 0, 0, 0, All, 0);
        if (desktop == 0)
        {
            throw new InvalidOperationException($"no desktop of its own: {Marshal.GetLastPInvokeError()}");
        }
    }

    /// <summary>Has a new thread make its windows there, where the run is there.</summary>
    internal static void Enter()
    {
        if (desktop != 0 && SetThreadDesktop(desktop) == 0)
        {
            throw new InvalidOperationException($"the desktop of its own takes no thread: {Marshal.GetLastPInvokeError()}");
        }
    }

    [LibraryImport("user32", SetLastError = true)]
    private static partial nint CreateWindowStationW(nint name, uint flags, uint access, nint security);

    [LibraryImport("user32", SetLastError = true)]
    private static partial int SetProcessWindowStation(nint station);

    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktopW(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32", SetLastError = true)]
    private static partial int SetThreadDesktop(nint desktop);
}
