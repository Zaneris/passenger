namespace Passenger.Win32;

// Windows' constants the answers read, by their own names' words.

/// <summary>Window styles (WS_).</summary>
internal static class Style
{
    public const uint Popup = 0x80000000, Child = 0x40000000, Minimize = 0x20000000, Visible = 0x10000000, Disabled = 0x08000000, ClipSiblings = 0x04000000, ClipChildren = 0x02000000,
        Maximize = 0x01000000, Caption = 0x00C00000, Border = 0x00800000, DialogFrame = 0x00400000, VerticalScroll = 0x00200000, HorizontalScroll = 0x00100000, SystemMenu = 0x00080000,
        SizeFrame = 0x00040000, MinimizeBox = 0x00020000, MaximizeBox = 0x00010000;
}

/// <summary>Extended window styles (WS_EX_).</summary>
internal static class ExtendedStyle
{
    public const uint DialogFrame = 0x1, NoParentNotify = 0x4, Topmost = 0x8, Transparent = 0x20, ToolWindow = 0x80, ClientEdge = 0x200, RightToLeft = 0x2000, ControlParent = 0x10000, StaticEdge = 0x20000,
        Layered = 0x80000, RightToLeftLayout = 0x400000, NoActivate = 0x08000000;
}

/// <summary>Window messages (WM_).</summary>
internal static class Wm
{
    public const uint Null = 0x0, Create = 0x1, Destroy = 0x2, Move = 0x3, Size = 0x5, Activate = 0x6, SetFocus = 0x7, KillFocus = 0x8, Enable = 0xA, SetRedraw = 0xB, SetText = 0xC, GetText = 0xD,
        GetTextLength = 0xE, Paint = 0xF, Close = 0x10, Quit = 0x12, EraseBackground = 0x14, ShowWindow = 0x18, CancelMode = 0x1F, SetCursor = 0x20, MouseActivate = 0x21, GetMinMaxInfo = 0x24,
        IconEraseBackground = 0x27, DrawItem = 0x2B, MeasureItem = 0x2C, SetFont = 0x30, GetFont = 0x31, WindowPosChanging = 0x46, WindowPosChanged = 0x47, Notify = 0x4E, StyleChanging = 0x7C,
        StyleChanged = 0x7D, NcCreate = 0x81, NcDestroy = 0x82, NcCalcSize = 0x83, NcHitTest = 0x84, NcPaint = 0x85, NcActivate = 0x86, GetDialogCode = 0x87, KeyDown = 0x100, KeyUp = 0x101, Char = 0x102,
        Command = 0x111, SystemCommand = 0x112, Timer = 0x113, HorizontalScroll = 0x114, VerticalScroll = 0x115, ColorEdit = 0x133, ColorListBox = 0x134, ColorButton = 0x135, ColorDialog = 0x136,
        ColorScrollBar = 0x137, ColorStatic = 0x138, MouseMove = 0x200, LeftButtonDown = 0x201, LeftButtonUp = 0x202, LeftButtonDoubleClick = 0x203, ParentNotify = 0x210, CaptureChanged = 0x215,
        Print = 0x317, PrintClient = 0x318, User = 0x400;
}

/// <summary>SetWindowPos' flags (SWP_).</summary>
internal static class Place
{
    public const uint NoSize = 0x1, NoMove = 0x2, NoZOrder = 0x4, NoRedraw = 0x8, NoActivate = 0x10, FrameChanged = 0x20, ShowWindow = 0x40, HideWindow = 0x80, NoOwnerZOrder = 0x200, NoSendChanging = 0x400,
        NoClientSize = 0x800, NoClientMove = 0x1000;

    /// <summary>What a window may be put after in place of another (HWND_).</summary>
    public const nint Top = 0, Bottom = 1, Topmost = -1, NotTopmost = -2;
}

/// <summary>WM_PRINT's flags (PRF_).</summary>
internal static class PrintPart
{
    public const uint CheckVisible = 0x1, Frame = 0x2, Client = 0x4, Background = 0x8, Children = 0x10;
}

/// <summary>Owner-drawn items' kinds, actions and states (ODT_, ODA_, ODS_).</summary>
internal static class OwnerDrawn
{
    public const uint ListBox = 2, ComboBox = 3, DrawEntire = 1, Selected = 0x1, Disabled = 0x4, Focus = 0x10, ComboBoxEdit = 0x1000;
}

/// <summary>System colors (COLOR_).</summary>
internal static class SystemColor
{
    public const int Menu = 4, Window = 5, WindowFrame = 6, WindowText = 8, Highlight = 13, HighlightText = 14, ButtonFace = 15, ButtonShadow = 16, GrayText = 17, ButtonText = 18, ButtonHighlight = 20,
        DarkShadow = 21, Light = 22, InfoBackground = 24;
}
