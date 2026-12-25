using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a common control tells its holder of (NMHDR, WM_NOTIFY), where the message says all there is to say.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Notice
{
    public const int TabChanging = -552, TabChanged = -551;

    public nint From, Id;
    public int What;

    /// <summary>Tells it; what the holder answers.</summary>
    public static unsafe nint Tell(Window control, int what)
    {
        Notice told = new() { From = control.Handle, Id = control.Id, What = what };
        return Desk.Tell(control, Wm.Notify, control.Id, (nint)(&told));
    }
}
