using System.ComponentModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Passenger.WinFormsDesigner;

/// <summary>What only a control itself says of how its window is made: its border and its styles, by which Windows Forms scales
/// it.</summary>
internal static partial class ControlStyling
{
    /// <summary>A control's window's border round its client area, as its CreateParams' styles make it.</summary>
    internal static int[] Adorned(Control control)
    {
        CreateParams made = (CreateParams)typeof(Control).GetProperty("CreateParams", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(control)!;
        Bounds rect = default;
        AdjustWindowRectEx(ref rect, (uint)made.Style, false, (uint)made.ExStyle);
        return [rect.Right - rect.Left, rect.Bottom - rect.Top];
    }

    /// <summary>A control's style, which only the control reads (Control.GetStyle).</summary>
    internal static bool Styled(IComponent component, ControlStyles style) =>
        component is Control control && (bool)typeof(Control).GetMethod("GetStyle", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(control, [style])!;

    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustWindowRectEx(ref Bounds rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle);
}
