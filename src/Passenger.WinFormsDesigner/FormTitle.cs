using System.Runtime.InteropServices;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>A button of a title bar: none, there, or there and greyed.</summary>
internal enum TitleButton { None, There, Greyed }

/// <summary>What stands in a form's title bar, as its window has it: Windows Forms makes the window's styles and its icon of ControlBox, MinimizeBox, FormBorderStyle and the others, a form with
/// neither a control box nor a text having no bar at all.</summary>
internal sealed partial record FormTitle(bool IsSmall, bool HasIcon, TitleButton Minimize, TitleButton Maximize, TitleButton Help, TitleButton Close, bool IsMirrored)
{
    private const long Caption = 0xC00000, SystemMenu = 0x80000, MinimizeBox = 0x20000, MaximizeBox = 0x10000, ToolWindow = 0x80, ContextHelp = 0x400, MirroredLayout = 0x400000;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, int message, nint w, nint l);

    /// <summary>Of a form whose window is made; null for one without a title bar.</summary>
    public static FormTitle? Of(Form form)
    {
        const int GetIcon = 0x7F;
        long style = WindowLongs.Get(form.Handle, WindowLongs.Style), extended = WindowLongs.Get(form.Handle, WindowLongs.ExtendedStyle);
        if ((style & Caption) != Caption)
        {
            return null;
        }
        (bool menu, bool small, bool least, bool most) = ((style & SystemMenu) != 0, (extended & ToolWindow) != 0, (style & MinimizeBox) != 0, (style & MaximizeBox) != 0);
        bool sizes = menu && !small && (least || most);
        return new FormTitle(small, menu && !small && SendMessage(form.Handle, GetIcon, 0, 0) != 0, Of(sizes, least), Of(sizes, most),
            Of(menu && !small && !sizes && (extended & ContextHelp) != 0, true), Of(menu, true), (extended & MirroredLayout) != 0);
    }

    private static TitleButton Of(bool stands, bool works) => !stands ? TitleButton.None : works ? TitleButton.There : TitleButton.Greyed;
}
