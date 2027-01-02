namespace Passenger.Win32;

// The messages and styles of the system's own window classes, by their own names' words.

/// <summary>An edit box's messages (EM_), and a rich one's.</summary>
internal static class Em
{
    public const uint GetSel = 0xB0, SetSel = 0xB1, GetRect = 0xB2, SetRect = 0xB3, SetRectQuietly = 0xB4, LineScroll = 0xB6, ScrollCaret = 0xB7, GetModify = 0xB8, SetModify = 0xB9, GetLineCount = 0xBA, LineIndex = 0xBB, LineLength = 0xC1,
        ReplaceSel = 0xC2, LimitText = 0xC5, CanUndo = 0xC6, Undo = 0xC7, LineFromChar = 0xC9, SetPasswordChar = 0xCC, EmptyUndoBuffer = 0xCD, Scroll = 0xB5, GetLine = 0xC4, SetTabStops = 0xCB, GetScrollPos = 0x4DD, SetScrollPos = 0x4DE, GetFirstVisibleLine = 0xCE, SetReadOnly = 0xCF, GetPasswordChar = 0xD2,
        SetMargins = 0xD3, GetMargins = 0xD4, GetLimitText = 0xD5, PosFromChar = 0xD6, CharFromPos = 0xD7, SetCueBanner = 0x1501;

    public const uint CanPaste = 0x432, PasteSpecial = 0x440, ExGetSel = 0x434, ExLimitText = 0x435, ExLineFromChar = 0x436, ExSetSel = 0x437, GetCharFormat = 0x43A, GetOleInterface = 0x43C, GetParaFormat = 0x43D, HideSelection = 0x43F,
        SelectionType = 0x442, SetBackColor = 0x443, SetCharFormat = 0x444, SetEventMask = 0x445, SetOleCallback = 0x446, SetParaFormat = 0x447, SetTargetDevice = 0x448, StreamIn = 0x449, StreamOut = 0x44A,
        GetTextRange = 0x44B, FindText = 0x438, FindTextWide = 0x47B, FindTextIn = 0x44F, FindTextInWide = 0x47C, SetOptions = 0x44D, GetOptions = 0x44E, GetAutoUrlDetect = 0x45C, CanRedo = 0x455, Redo = 0x454, StopGroupTyping = 0x458, GetEventMask = 0x43B, GetUndoName = 0x456, GetRedoName = 0x457, AutoUrlDetect = 0x45B, GetTextEx = 0x45E, GetTextLengthEx = 0x45F, SetLangOptions = 0x478,
        GetLangOptions = 0x479, GetZoom = 0x4E0, SetZoom = 0x4E1;
}

/// <summary>An edit box's styles (ES_) and what it tells of itself (EN_).</summary>
internal static class EditStyle
{
    public const uint AlignMask = 0x3, Center = 0x1, Right = 0x2, Multiline = 0x4, Password = 0x20, AutoScrollAcross = 0x80, KeepsChosen = 0x100, ReadOnly = 0x800;
    public const int GotKeys = 0x100, LostKeys = 0x200, Changed = 0x300, Updated = 0x400, Full = 0x501, ScrolledAcross = 0x601, ScrolledDown = 0x602;
}

/// <summary>A list box's messages (LB_).</summary>
internal static class Lb
{
    public const uint AddString = 0x180, InsertString = 0x181, DeleteString = 0x182, ResetContent = 0x184, SetSel = 0x185, SetCurSel = 0x186, GetSel = 0x187, GetCurSel = 0x188, GetText = 0x189, GetTextLen = 0x18A,
        GetCount = 0x18B, SelectString = 0x18C, GetTopIndex = 0x18E, FindString = 0x18F, GetSelCount = 0x190, GetSelItems = 0x191, SetTabStops = 0x192, GetHorizontalExtent = 0x193, SetHorizontalExtent = 0x194, SetColumnWidth = 0x195, SetTopIndex = 0x197, GetItemRect = 0x198,
        GetItemData = 0x199, SetItemData = 0x19A, SetCaretIndex = 0x19E, GetCaretIndex = 0x19F, SetItemHeight = 0x1A0, GetItemHeight = 0x1A1, FindStringExact = 0x1A2, SetLocale = 0x1A5, ItemFromPoint = 0x1A9;

    public const int Error = -1;
}

/// <summary>A list box's styles (LBS_) and what it tells of itself (LBN_).</summary>
internal static class ListStyle
{
    public const uint Notifies = 0x1, Sort = 0x2, MultipleSelection = 0x8, OwnerDrawn = 0x10, OwnerDrawnVariable = 0x20, HasStrings = 0x40, UsesTabs = 0x80, NotWholeRows = 0x100, MultiColumn = 0x200, ExtendedSelection = 0x800, KeepsBar = 0x1000,
        NoSelection = 0x4000, AsksForKeys = 0x400;
    public const int SelectionChanged = 1, PressedTwice = 2, GotKeys = 4, LostKeys = 5;
}

/// <summary>A combo box's messages (CB_).</summary>
internal static class Cb
{
    public const uint GetEditSel = 0x140, LimitText = 0x141, SetEditSel = 0x142, AddString = 0x143, DeleteString = 0x144, GetCount = 0x146, GetCurSel = 0x147, GetText = 0x148, GetTextLen = 0x149, InsertString = 0x14A,
        ResetContent = 0x14B, FindString = 0x14C, SelectString = 0x14D, SetCurSel = 0x14E, ShowDropDown = 0x14F, GetItemData = 0x150, SetItemData = 0x151, GetDroppedRect = 0x152, SetItemHeight = 0x153, GetItemHeight = 0x154, GetDroppedState = 0x157, FindStringExact = 0x158,
        GetTopIndex = 0x15B, SetTopIndex = 0x15C, GetDroppedWidth = 0x15F, SetDroppedWidth = 0x160, SetMinVisible = 0x1701, SetCueBanner = 0x1703;
}

/// <summary>A combo box's styles (CBS_) and what it tells of itself (CBN_).</summary>
internal static class ComboStyle
{
    public const uint KindMask = 0x3, Simple = 0x1, DropDown = 0x2, DropDownList = 0x3, OwnerDrawn = 0x10, OwnerDrawnVariable = 0x20, Sort = 0x100, HasStrings = 0x200, NotWholeRows = 0x400;
    public const int SelectionChanged = 1, GotKeys = 3, LostKeys = 4, EditChanged = 5, EditUpdated = 6, Opens = 7, Closes = 8, Agreed = 9, Cancelled = 10;
}

/// <summary>A button's messages (BM_).</summary>
internal static class Bm
{
    public const uint GetCheck = 0xF0, SetCheck = 0xF1, GetState = 0xF2, SetState = 0xF3, SetStyle = 0xF4, Click = 0xF5, GetImage = 0xF6, SetImage = 0xF7;
}

/// <summary>A button's styles (BS_).</summary>
internal static class ButtonStyle
{
    public const uint KindMask = 0xF, Push = 0x0, DefaultPush = 0x1, CheckBox = 0x2, AutoCheckBox = 0x3, Radio = 0x4, ThreeState = 0x5, AutoThreeState = 0x6, Group = 0x7, AutoRadio = 0x9, OwnerDrawn = 0xB, Link = 0xE, DefaultLink = 0xF,
        MarkAtRight = 0x20, Left = 0x100, Right = 0x200, Center = 0x300, Top = 0x400, Bottom = 0x800, Middle = 0xC00, LikePush = 0x1000, Multiline = 0x2000;
}

/// <summary>A tab control's messages (TCM_).</summary>
internal static class Tcm
{
    public const uint GetImageList = 0x1302, GetCurFocus = 0x132F, SetCurFocus = 0x1330, HighlightItem = 0x1333, SetExtendedStyle = 0x1334, GetExtendedStyle = 0x1335, SetImageList = 0x1303, GetItemCount = 0x1304, DeleteItem = 0x1308, DeleteAllItems = 0x1309, GetItemRect = 0x130A, GetCurSel = 0x130B, SetCurSel = 0x130C, HitTest = 0x130D, AdjustRect = 0x1328,
        SetItemSize = 0x1329, SetPadding = 0x132B, SetLeastWidth = 0x1331, GetRowCount = 0x132C, GetTooltips = 0x132D, SetTooltips = 0x132E, GetItem = 0x133C, SetItem = 0x133D, InsertItem = 0x133E;
}

/// <summary>A tab control's styles (TCS_).</summary>
internal static class TabStyle
{
    public const uint AtBottom = 0x2, FlatButtons = 0x8, FollowsMouse = 0x40, Upright = 0x80, Buttons = 0x100, Multiline = 0x200, FixedWidth = 0x400, RaggedRight = 0x800, OwnerDrawn = 0x2000, TellsOfTabs = 0x4000;
}

/// <summary>A list view's messages (LVM_).</summary>
internal static class Lvm
{
    public const uint GetBackColor = 0x1000, GetImageList = 0x1002, GetTextColor = 0x1023, GetTextBackColor = 0x1025, GetColumn = 0x105F, SetBackColor = 0x1001, SetImageList = 0x1003, GetItemCount = 0x1004, DeleteItem = 0x1008, DeleteAllItems = 0x1009, GetCallbackMask = 0x100A, SetCallbackMask = 0x100B, GetNextItem = 0x100C, GetItemRect = 0x100E,
        GetItemPosition = 0x1010, HitTest = 0x1012, EnsureVisible = 0x1013, Scroll = 0x1014, RedrawItems = 0x1015, Arrange = 0x1016, GetEditControl = 0x1018, DeleteColumn = 0x101C, GetStringWidth = 0x1057, GetColumnWidth = 0x101D,
        SetColumnWidth = 0x101E, GetHeader = 0x101F, SetIconSpacing = 0x1035, SetTextColor = 0x1024, SetTextBackColor = 0x1026, GetTopIndex = 0x1027, Update = 0x102A, SetItemState = 0x102B, GetItemState = 0x102C, SetItemCount = 0x102F,
        SortItems = 0x1030, FindItem = 0x1053, GetTileViewInfo = 0x10A3, SetItemPosition = 0x1031, SetItemPositionPacked = 0x100F, GetSelectedCount = 0x1032, SetExtendedStyle = 0x1036, GetExtendedStyle = 0x1037, GetSubItemRect = 0x1038, SubItemHitTest = 0x1039, SetColumnOrder = 0x103A,
        SetSelectionMark = 0x1043, GetItem = 0x104B, GetItemText = 0x1073, SetItem = 0x104C, InsertItem = 0x104D, GetTooltips = 0x104E, SetColumn = 0x1060, InsertColumn = 0x1061, SetTooltips = 0x104A, SetItemText = 0x1074,
        SetBackImage = 0x108A, SetView = 0x108E, GetView = 0x108F, GetGroupRect = 0x1062, GetGroupState = 0x105C, InsertGroup = 0x1091, SetGroupInfo = 0x1093, RemoveGroup = 0x1096, EnableGroupView = 0x109D, RemoveAllGroups = 0x10A0, HasGroup = 0x10A1,
        SetTileViewInfo = 0x10A2, IsGroupViewEnabled = 0x10AF, SetInsertMarkColor = 0x10AA, GetInsertMarkColor = 0x10AB, SetInsertMark = 0x10A6,
        EditLabel = 0x1076, CancelEditLabel = 0x10B3, GetSelectionMark = 0x1042, GetFocusedGroup = 0x105D, GetCountPerPage = 0x1028, GetColumnOrder = 0x103B;
}

/// <summary>A list view's styles (LVS_), extended ones (LVS_EX_) and ways to show its items (LV_VIEW_).</summary>
internal static class ListViewStyle
{
    public const uint KindMask = 0x3, Arranges = 0x100, AlignLeft = 0x800, NoHeader = 0x4000, GridLines = 0x1, CheckBoxes = 0x4, FullRow = 0x20, OneOnly = 0x4, KeepsChosen = 0x8, SortedUp = 0x10, SortedDown = 0x20, EditsLabels = 0x200, AsksForItems = 0x1000, HeadsAreNoButtons = 0x8000,
        CellPictures = 0x2, DragsHeads = 0x10, OpensByOne = 0x40, TellsOfItems = 0x400, ChoosesByRest = 0x8;
    public const int LargeIcons = 0, Details = 1, SmallIcons = 2, List = 3, Tiles = 4;
}

/// <summary>The messages of a list view's headings (HDM_).</summary>
internal static class Hdm
{
    public const uint GetItemCount = 0x1200, HitTest = 0x1206, GetItemRect = 0x1207, GetItem = 0x120B, SetItem = 0x120C;
}

/// <summary>A tool tip's messages (TTM_).</summary>
internal static class Ttm
{
    public const uint First = 0x401, Activate = 0x401, SetDelay = 0x403, Relay = 0x407, GetToolCount = 0x40D, Track = 0x411, TrackAt = 0x412, SetGround = 0x413, SetInk = 0x414, GetDelay = 0x415, GetGround = 0x416, GetInk = 0x417,
        SetMostAcross = 0x418, GetMostAcross = 0x419, Pop = 0x41C, Update = 0x41D, GetSize = 0x41E, Adjust = 0x41F, SetTitle = 0x421, AddTool = 0x432, DeleteTool = 0x433, SetToolArea = 0x434, GetTool = 0x435, SetTool = 0x436,
        SetWords = 0x439, GetCurrent = 0x43B, Last = 0x464;
}

/// <summary>A tree view's messages (TVM_).</summary>
internal static class Tvm
{
    public const uint DeleteItem = 0x1101, Expand = 0x1102, GetItemRect = 0x1104, GetCount = 0x1105, GetIndent = 0x1106, SetIndent = 0x1107, GetImageList = 0x1108, SetImageList = 0x1109, GetNextItem = 0x110A, SelectItem = 0x110B,
        GetEditControl = 0x110F, GetVisibleCount = 0x1110, HitTest = 0x1111, EnsureVisible = 0x1114, SetTooltips = 0x1118, GetTooltips = 0x1119, SetItemHeight = 0x111B, GetItemHeight = 0x111C, SetBackColor = 0x111D,
        SetTextColor = 0x111E, SetLineColor = 0x1128, GetLineColor = 0x1129, SetExtendedStyle = 0x112C, GetExtendedStyle = 0x112D, InsertItem = 0x1132, GetItem = 0x113E, SetItem = 0x113F, EditLabel = 0x1141, EndEditLabel = 0x1116;
}

/// <summary>A tree view's styles (TVS_).</summary>
internal static class TreeStyle
{
    public const uint Buttons = 0x1, Lines = 0x2, LinesAtRoot = 0x4, EditsLabels = 0x8, KeepsChosen = 0x20, CheckBoxes = 0x100, FullRow = 0x1000, NoScroll = 0x2000, AnyHeight = 0x4000, NoScrollAcross = 0x8000, TellsOfNodes = 0x800;
}

/// <summary>The messages of a progress bar (PBM_), a track bar (TBM_), a month (MCM_), a date (DTM_) and every common control (CCM_).</summary>
internal static class Common
{
    public const uint ProgressSetRangeInOne = 0x401, ProgressSetPos = 0x402, ProgressMove = 0x403, ProgressSetStep = 0x404, ProgressStep = 0x405, ProgressSetRange = 0x406, ProgressGetRange = 0x407, ProgressGetPos = 0x408,
        ProgressSetBarColor = 0x409, ProgressSetMarquee = 0x40A, ProgressGetStep = 0x40D, ProgressSetState = 0x410, ProgressGetState = 0x411, ProgressSetBackColor = 0x2001;

    public const uint TrackGetLeast = 0x401, TrackGetMost = 0x402, TrackGetTick = 0x403, TrackSetRange = 0x406, TrackGetPage = 0x416, TrackGetLine = 0x418;

    /// <summary>A scroll bar's (SBM_).</summary>
    public const uint BarSetPos = 0xE0, BarGetPos = 0xE1, BarSetRange = 0xE2, BarGetRange = 0xE3, BarSetRangeDrawn = 0xE6, BarSetInfo = 0xE9, BarGetInfo = 0xEA;

    public const uint TrackGetPos = 0x400, TrackGetTickAt = 0x40F, TrackSetTick = 0x404, TrackSetPos = 0x405, TrackSetLeast = 0x407, TrackSetMost = 0x408, TrackClearTicks = 0x409, TrackGetTicks = 0x410, TrackSetTickEvery = 0x414,
        TrackSetPage = 0x415, TrackSetLine = 0x417, TrackGetThumb = 0x419, TrackGetChannel = 0x41A, TrackSetBuddy = 0x420;

    public const uint MonthGetSel = 0x1001, MonthGetMostDays = 0x1003, MonthGetSelRange = 0x1005, MonthGetColor = 0x100B, MonthGetFirstDay = 0x1010, MonthGetRange = 0x1011, MonthSetSel = 0x1002, MonthSetMostDays = 0x1004, MonthGetRangeShown = 0x1007, MonthSetDays = 0x1008, MonthGetLeastSize = 0x1009, MonthSetColor = 0x100A, MonthSetToday = 0x100C, MonthGetToday = 0x100D,
        MonthGetCount = 0x1017, MonthGetBorder = 0x101F, MonthHitTest = 0x100E, MonthSetFirstDay = 0x100F, MonthSetRange = 0x1012, MonthGetStep = 0x1013, MonthSetStep = 0x1014, MonthGetTodayWidth = 0x1015, MonthSetSelRange = 0x1006, MonthGetGridInfo = 0x1018, MonthGetView = 0x1016, MonthSetView = 0x1020;

    public const uint DateGetTime = 0x1001, DateSetTime = 0x1002, DateSetRange = 0x1004, DateSetMonthColor = 0x1006, DateGetMonth = 0x1008, DateSetMonthFont = 0x1009, DateCloseMonth = 0x100D, DateSetFormat = 0x1032;

    public const uint SetVersion = 0x2007, GetVersion = 0x2008, LastOfAll = 0x2010;
}
