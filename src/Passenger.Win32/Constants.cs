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
    public const uint DialogFrame = 0x1, NoParentNotify = 0x4, Topmost = 0x8, Transparent = 0x20, ToolWindow = 0x80, ClientEdge = 0x200, Right = 0x1000, RightToLeft = 0x2000, BarAtLeft = 0x4000, ControlParent = 0x10000, StaticEdge = 0x20000,
        AppWindow = 0x40000, Layered = 0x80000, RightToLeftLayout = 0x400000, NoActivate = 0x08000000;

    /// <summary>A window of an app's own inside its main one (MDI).</summary>
    public const uint OfMdi = 0x40;
}

/// <summary>Window messages (WM_).</summary>
internal static class Wm
{
    public const uint Null = 0x0, Create = 0x1, Destroy = 0x2, Move = 0x3, Size = 0x5, Activate = 0x6, SetFocus = 0x7, KillFocus = 0x8, Enable = 0xA, SetRedraw = 0xB, SetText = 0xC, GetText = 0xD,
        GetTextLength = 0xE, Paint = 0xF, Close = 0x10, QueryEndSession = 0x11, Quit = 0x12, EndSession = 0x16, EraseBackground = 0x14, ShowWindow = 0x18, CancelMode = 0x1F, SetCursor = 0x20, MouseActivate = 0x21, GetMinMaxInfo = 0x24,
        IconEraseBackground = 0x27, DrawItem = 0x2B, MeasureItem = 0x2C, KeyToItem = 0x2E, CharToItem = 0x2F, SetFont = 0x30, GetFont = 0x31, Help = 0x53, WindowPosChanging = 0x46, WindowPosChanged = 0x47, Notify = 0x4E, StyleChanging = 0x7C,
        StyleChanged = 0x7D, GetObject = 0x3D, GetIcon = 0x7F, SetIcon = 0x80, NcCreate = 0x81, HotKey = 0x312, NcDestroy = 0x82, NcCalcSize = 0x83, NcHitTest = 0x84, NcPaint = 0x85, NcActivate = 0x86, GetDialogCode = 0x87, NcMouseMove = 0xA0, NcLastOfMouse = 0xAD,
        NcLeftButtonDown = 0xA1, NcLeftButtonDoubleClick = 0xA3, NcRightButtonUp = 0xA5, KeyDown = 0x100, KeyUp = 0x101, Char = 0x102, SystemKeyDown = 0x104, SystemKeyUp = 0x105, SystemChar = 0x106, LastKey = 0x109, StartComposition = 0x10D, EndComposition = 0x10E, Composition = 0x10F, ChangeMarks = 0x127, UpdateMarks = 0x128, QueryMarks = 0x129, ContextMenu = 0x7B, Command = 0x111, SystemCommand = 0x112, Timer = 0x113, HorizontalScroll = 0x114, VerticalScroll = 0x115, ColorEdit = 0x133, ColorListBox = 0x134, ColorButton = 0x135, ColorDialog = 0x136,
        ColorScrollBar = 0x137, ColorStatic = 0x138, MouseMove = 0x200, LastOfMouse = 0x20E, LeftButtonDown = 0x201, LeftButtonUp = 0x202, LeftButtonDoubleClick = 0x203,
        RightButtonDown = 0x204, RightButtonUp = 0x205, MiddleButtonDown = 0x207, MouseWheel = 0x20A, SideButtonDown = 0x20B, MouseWheelAcross = 0x20E, ParentNotify = 0x210, CaptureChanged = 0x215, MouseHover = 0x2A1,
        MouseLeave = 0x2A3, Cut = 0x300, Copy = 0x301, Paste = 0x302, Clear = 0x303, Undo = 0x304, Print = 0x317, PrintClient = 0x318, ThemeChanged = 0x31A, User = 0x400;

    /// <summary>What a window within another is told as it comes to the front, and one as a person moves or sizes it.</summary>
    public const uint ChildActivate = 0x22, InitMenu = 0x116, InitMenuPopup = 0x117, MenuSelect = 0x11F, MenuChar = 0x120, EnterIdle = 0x121, UninitMenuPopup = 0x125, EnterMenuLoop = 0x211, ExitMenuLoop = 0x212, Sizing = 0x214, Moving = 0x216, EnterSizeMove = 0x231, ExitSizeMove = 0x232;
}

/// <summary>Where on a window a point is (HT).</summary>
internal static class Hit
{
    public const int Error = -2, Transparent = -1, Client = 1, Across = 6, Down = 7, Border = 18;

    /// <summary>A title bar, what stands in it, the bar under it, and the edges a window is sized by.</summary>
    public const int Title = 2, OwnMenu = 3, MenuBar = 5, Smallest = 8, Largest = 9, Left = 10, Right = 11, Top = 12, TopLeft = 13, TopRight = 14, Foot = 15, FootLeft = 16, FootRight = 17, Close = 20;
}

/// <summary>What a window's frame or its keys ask of it (SC_).</summary>
internal static class SystemCommand
{
    public const int Mask = 0xFFF0, Minimize = 0xF020, Maximize = 0xF030, Close = 0xF060, KeyMenu = 0xF100, Restore = 0xF120;

    /// <summary>Moved or sized, and on to the next of an app's windows inside its main one, or back.</summary>
    public const int Size = 0xF000, Move = 0xF010, NextWindow = 0xF040, PreviousWindow = 0xF050, MouseMenu = 0xF090;
}

/// <summary>The keys whose numbers mean something here (VK_).</summary>
internal static class VirtualKey
{
    public const int LeftButton = 0x1, RightButton = 0x2, MiddleButton = 0x4, BackButton = 0x5, ForwardButton = 0x6, Backspace = 0x8, Tab = 0x9, Enter = 0xD, Shift = 0x10, Control = 0x11, Alt = 0x12, Escape = 0x1B,
        Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Insert = 0x2D, Delete = 0x2E, Menu = 0x5D, Multiply = 0x6A, Add = 0x6B, Subtract = 0x6D, Divide = 0x6F, F1 = 0x70, F4 = 0x73, F10 = 0x79, LeftShift = 0xA0, RightShift = 0xA1, LeftControl = 0xA2, RightControl = 0xA3,
        LeftAlt = 0xA4, RightAlt = 0xA5, OpenBracket = 0xDB, Backslash = 0xDC, CloseBracket = 0xDD;

    public const int F6 = 0x75;

    /// <summary>A key that an input method has taken, whichever it was.</summary>
    public const int Composed = 0xE5;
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
    public const uint ListBox = 2, ComboBox = 3, DrawEntire = 1, Selected = 0x1, Disabled = 0x4, Focus = 0x10, NoLetters = 0x100, NoFocusMark = 0x200, ComboBoxEdit = 0x1000;
}

/// <summary>System colors (COLOR_).</summary>
internal static class SystemColor
{
    public const int Menu = 4, Window = 5, WindowFrame = 6, WindowText = 8, Highlight = 13, HighlightText = 14, ButtonFace = 15, ButtonShadow = 16, GrayText = 17, ButtonText = 18, ButtonHighlight = 20, HotTrack = 26,
        DarkShadow = 21, Light = 22, InfoBackground = 24;

    public const int AppWorkspace = 12;
}
