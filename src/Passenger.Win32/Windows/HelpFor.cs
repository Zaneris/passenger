using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What help is asked for, as a window is told of it (HELPINFO).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct HelpFor
{
    private const int OfWindow = 1;

    public uint Size;
    public int Kind, Id;
    public nint Window, Context;
    public Point Mouse;

    /// <summary>Tells a window that a person asks for help with a control or a button of its.</summary>
    public static void Ask(Window told, Window about, int id)
    {
        HelpFor asked = new() { Size = (uint)sizeof(HelpFor), Kind = OfWindow, Id = id, Window = about.Handle, Mouse = KeysNow.At };
        Desk.Send(told, Wm.Help, 0, (nint)(&asked));
    }
}
