using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>user32's system: its colors, sizes and settings, the one screen, its drawing helpers, menus, scroll bars and message
/// boxes.</summary>
[Answers]
internal static unsafe class SystemCalls
{
    private const string MessageFace = "Segoe UI";
    private const int MessageFontHeight = -12;

    public static uint GetSysColor(int index) => Contexts.ReferenceOf(SystemColors.Of(index));

    public static nint GetSysColorBrush(int index) => SystemColors.Brush(index);

    /// <summary>Windows 11's own sizes at 96 dots an inch, by their numbers (SM_); 0 for any other, as for one it does not know.</summary>
    public static int GetSystemMetrics(int index) => index switch
    {
        0 or 16 => Screen.Width,
        1 => Screen.Height,
        76 => Screen.Together.Left,
        77 => Screen.Together.Top,
        78 => Screen.Together.Width,
        79 => Screen.Together.Height,
        17 => Screen.Main.Work.Height - 23,
        59 => Screen.MostWidth,
        60 => Screen.MostHeight,
        61 => Screen.Width + 16,
        62 => Screen.Main.Work.Height + 16,
        2 or 3 or 9 or 10 or 20 or 21 => 17,
        4 or 51 => 23,
        5 or 6 or 19 or 81 or 83 or 84 => 1,
        7 or 8 or 43 => 3,
        11 or 12 or 13 or 14 => 32,
        15 => 20,
        28 or 34 => WindowKeeper.LeastWidth,
        29 or 35 => WindowKeeper.LeastHeight,
        30 or 31 => 36,
        32 or 33 or 36 or 37 or 68 or 69 or 92 => 4,
        38 or 39 => 75,
        45 or 46 => 2,
        47 or 57 => 160,
        48 or 58 => 31,
        49 or 50 => 16,
        52 or 53 => 22,
        54 or 55 => 19,
        71 or 72 => 15,
        75 => 1,
        80 => Screen.All.Count,
        _ => 0,
    };

    public static int GetSystemMetricsForDpi(int index, uint dpi) => GetSystemMetrics(index);

    /// <summary>The system's settings a program reads (SPI_), as Windows 11 has them where nobody changed one; nothing is set.</summary>
    public static int SystemParametersInfoW(uint action, uint parameter, [HasText] void* into, uint update)
    {
        const uint MouseSpeed = 0x70, KeyboardSpeed = 0xA, IconSpacing = 0xD, KeyboardDelay = 0x16, IconVerticalSpacing = 0x18, IconTitleWrap = 0x19, IconTitleFont = 0x1F, DragFullWindows = 0x26, NonClientMetrics = 0x29, IconMetrics = 0x2D,
            WorkArea = 0x30, HighContrast = 0x42, FontSmoothing = 0x4A, SnapToDefault = 0x5F, HoverWidth = 0x62, HoverHeight = 0x64, HoverTime = 0x66, WheelLines = 0x68, MenuShowDelay = 0x6A, WheelCharacters = 0x6C,
            MenuAnimation = 0x1002, ComboBoxAnimation = 0x1004, ListSmoothScrolling = 0x1006, GradientCaptions = 0x1008, KeyboardCues = 0x100A, HotTracking = 0x100E, MenuFade = 0x1012, SelectionFade = 0x1014,
            TooltipAnimation = 0x1016, TooltipFade = 0x1018, DropShadow = 0x1024, FlatMenu = 0x1022, UiEffects = 0x103E, FontSmoothingType = 0x200A, CaretWidth = 0x2006, FontSmoothingContrast = 0x200C, ClientAnimation = 0x1042, FocusWidth = 0x200E, FocusHeight = 0x2010;
        if (into == null)
        {
            return 1;
        }
        switch (action)
        {
            case NonClientMetrics:
                FontDescribed font = FontDescribed.Of(MessageFace, MessageFontHeight, 400, italic: false);
                uint size = ((FrameMetrics*)into)->Size;
                FrameMetrics metrics = new()
                {
                    Size = size, Border = 1, ScrollWidth = 17, ScrollHeight = 17, CaptionWidth = 36, CaptionHeight = 22, CaptionFont = font, SmallCaptionWidth = 22, SmallCaptionHeight = 22, SmallCaptionFont = font,
                    MenuWidth = 19, MenuHeight = 19, MenuFont = font, StatusFont = font, MessageFont = font, PaddedBorder = 4,
                };
                Buffer.MemoryCopy(&metrics, into, size, Math.Min(size, sizeof(FrameMetrics)));
                return 1;
            case IconMetrics:
                int* icons = (int*)into;
                (icons[1], icons[2], icons[3]) = (75, 75, 1);
                *(FontDescribed*)(icons + 4) = FontDescribed.Of(MessageFace, MessageFontHeight, 400, italic: false);
                return 1;
            case IconTitleFont:
                *(FontDescribed*)into = FontDescribed.Of(MessageFace, MessageFontHeight, 400, italic: false);
                return 1;
            case WorkArea:
                *(Rect*)into = Screen.Main.Work;
                return 1;
            case HighContrast:
                // Its flags, which say it is off, and no scheme's name.
                const uint Available = 0x2 | 0x4 | 0x8 | 0x10 | 0x20 | 0x40;
                ((uint*)into)[1] = Available;
                ((nint*)into)[1] = 0;
                return 1;
            case MenuShowDelay or HoverTime:
                *(int*)into = 400;
                return 1;
            case HoverWidth or HoverHeight:
                *(int*)into = 4;
                return 1;
            case IconSpacing or IconVerticalSpacing:
                *(int*)into = 75;
                return 1;
            case WheelLines or WheelCharacters:
                *(int*)into = 3;
                return 1;
            case MouseSpeed:
                *(int*)into = 10;
                return 1;
            case KeyboardSpeed:
                *(int*)into = 31;
                return 1;
            case FontSmoothingContrast:
                *(int*)into = 1200;
                return 1;
            case FontSmoothingType:
                *(int*)into = 2;
                return 1;
            case CaretWidth or KeyboardDelay or IconTitleWrap or DragFullWindows or FontSmoothing or MenuAnimation or ComboBoxAnimation or ListSmoothScrolling or GradientCaptions or HotTracking or MenuFade or SelectionFade
                or TooltipAnimation or TooltipFade or DropShadow or FlatMenu or UiEffects or ClientAnimation or FocusWidth or FocusHeight:
                *(int*)into = 1;
                return 1;
            case SnapToDefault or KeyboardCues:
                *(int*)into = 0;
                return 1;
            default:
                Failures.Tell($"SystemParametersInfo does not answer 0x{action:X}");
                return 0;
        }
    }

    public static int SystemParametersInfoForDpi(uint action, uint parameter, void* into, uint update, uint dpi) => SystemParametersInfoW(action, parameter, into, update);

    public static int FillRect(nint context, Rect* area, nint brush)
    {
        if (DeviceContext.Of(context) is not { } held || SystemColors.BrushOf(brush) is not { } fill)
        {
            return 0;
        }
        held.Fill(*area, fill);
        return 1;
    }

    public static int FrameRect(nint context, Rect* area, nint brush)
    {
        if (DeviceContext.Of(context) is not { } held || SystemColors.BrushOf(brush) is not { } fill)
        {
            return 0;
        }
        Rect at = *area;
        held.Fill(new Rect(at.Left, at.Top, at.Right, at.Top + 1), fill);
        held.Fill(new Rect(at.Left, at.Bottom - 1, at.Right, at.Bottom), fill);
        held.Fill(new Rect(at.Left, at.Top, at.Left + 1, at.Bottom), fill);
        held.Fill(new Rect(at.Right - 1, at.Top, at.Right, at.Bottom), fill);
        return 1;
    }

    /// <summary>An outer and an inner line, raised or sunken, on the sides asked, the middle filled where it is too.</summary>
    public static int DrawEdge(nint context, Rect* area, uint edge, uint flags)
    {
        const uint RaisedOuter = 1, SunkenOuter = 2, RaisedInner = 4, SunkenInner = 8, Left = 1, Top = 2, Right = 4, Bottom = 8, Middle = 0x800, Soft = 0x1000, Adjust = 0x2000, Flat = 0x4000, Mono = 0x8000;
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        // Which of the two lights and of the two shadows is outside turns about where the edge is soft.
        bool soft = (flags & Soft) != 0;
        (int lit, int bright) = soft ? (SystemColor.ButtonHighlight, SystemColor.Light) : (SystemColor.Light, SystemColor.ButtonHighlight);
        (int shaded, int deep) = soft ? (SystemColor.DarkShadow, SystemColor.ButtonShadow) : (SystemColor.ButtonShadow, SystemColor.DarkShadow);
        (int Light, int Dark)? outer = Ring(RaisedOuter, SunkenOuter, (lit, SystemColor.DarkShadow), (shaded, SystemColor.ButtonHighlight));
        (int Light, int Dark)? inner = Ring(RaisedInner, SunkenInner, (bright, SystemColor.ButtonShadow), (deep, SystemColor.Light));
        if ((flags & (Flat | Mono)) != 0)
        {
            (int line, int ground) = (flags & Mono) != 0 ? (SystemColor.WindowFrame, SystemColor.Window) : (SystemColor.ButtonShadow, SystemColor.ButtonFace);
            (outer, inner) = (outer is null ? null : (line, line), inner is null ? null : (ground, ground));
        }
        Rect at = *area;
        foreach ((int Light, int Dark)? ring in new[] { outer, inner })
        {
            if (ring is var (light, dark))
            {
                Side(Left, new Rect(at.Left, at.Top, at.Left + 1, at.Bottom), light);
                Side(Top, new Rect(at.Left, at.Top, at.Right, at.Top + 1), light);
                Side(Right, new Rect(at.Right - 1, at.Top, at.Right, at.Bottom), dark);
                Side(Bottom, new Rect(at.Left, at.Bottom - 1, at.Right, at.Bottom), dark);
                at = new Rect(at.Left + One(Left), at.Top + One(Top), at.Right - One(Right), at.Bottom - One(Bottom));
            }
        }
        if ((flags & Middle) != 0)
        {
            held.Fill(at, SystemColors.Of((flags & Mono) != 0 ? SystemColor.Window : SystemColor.ButtonFace));
        }
        if ((flags & Adjust) != 0)
        {
            *area = at;
        }
        return 1;

        (int, int)? Ring(uint raised, uint sunken, (int, int) up, (int, int) down) => (edge & raised) != 0 ? up : (edge & sunken) != 0 ? down : null;

        int One(uint side) => (flags & side) != 0 ? 1 : 0;

        void Side(uint side, Rect line, int color)
        {
            if ((flags & side) != 0)
            {
                held.Fill(line, SystemColors.Of(color));
            }
        }
    }

    /// <summary>A button, a check or a scroll arrow in the look before themes: a raised box, its mark in its middle.</summary>
    public static int DrawFrameControl(nint context, Rect* area, uint kind, uint state)
    {
        const uint Caption = 1, Menu = 2, Scroll = 3, Button = 4, Checked = 0x400, Pushed = 0x200, Inactive = 0x100, Flat = 0x4000, PushButton = 0x10, Radio = 0x4, KindMask = 0x1F;
        const uint RaisedEdge = 5, SunkenEdge = 10, Rectangle = 0xF, Middle = 0x800, Soft = 0x1000;
        if (DeviceContext.Of(context) is not { } held || kind is < Caption or > Button)
        {
            return 0;
        }
        Rect at = *area;
        bool box = kind == Button && (state & KindMask) < PushButton;
        uint ink = (state & Inactive) != 0 ? (uint)SystemColors.Of(SystemColor.GrayText) : 0xFF000000;
        if (box && (state & KindMask) == Radio)
        {
            held.Draw(canvas => ClassicMarks.Radio(canvas, at, (state & Checked) != 0, ink));
            return 1;
        }
        if (kind != Menu)
        {
            Rect edge = at;
            uint raised = box || (state & (Pushed | Checked)) != 0 ? SunkenEdge : RaisedEdge;
            DrawEdge(context, &edge, raised, Rectangle | Middle | (state & Flat) | (kind == Caption ? Soft : 0));
            if (box)
            {
                held.Fill(new Rect(at.Left + 2, at.Top + 2, at.Right - 2, at.Bottom - 2), SystemColors.Of(SystemColor.Window));
            }
        }
        held.Draw(canvas =>
        {
            if (kind == Scroll)
            {
                // Up, down, left, right, and a combo box's, which points down.
                ClassicMarks.Arrow(canvas, at, (state & KindMask) switch { 0 => Pointing.Up, 2 => Pointing.Left, 3 => Pointing.Right, _ => Pointing.Down }, ink);
            }
            else if ((box && (state & Checked) != 0) || (kind == Menu && (state & KindMask) == 1))
            {
                ClassicMarks.Check(canvas, at, ink);
            }
            else if (kind == Menu)
            {
                ClassicMarks.Arrow(canvas, at, Pointing.Right, ink);
            }
            else if (kind == Caption)
            {
                ClassicMarks.Caption(canvas, at, state & KindMask, ink);
            }
        });
        return 1;
    }

    /// <summary>Dots round a rectangle, each turning what is there about, so drawn twice they are gone.</summary>
    public static int DrawFocusRect(nint context, Rect* area)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        SKRect line = *area;
        held.Draw(canvas => Shapes.Dotted(canvas, line));
        return 1;
    }

    /// <summary>A box in a window of its own, which waits for the person. Where no window is shown to anybody, as in the form designer, that is
    /// told, and it is answered as its first button, or its cancel where it has one.</summary>
    [HandsOn]
    public static int MessageBoxW(nint owner, char* text, char* caption, uint kind)
    {
        if (WindowSystem.It is not null)
        {
            return MessageBox.Ask(owner, new string(text), caption == null ? null : new string(caption), kind);
        }
        const int Ok = 1, Cancel = 2, Abort = 3, No = 7;
        const uint Buttons = 0xF;
        Failures.Tell("a message box is answered by itself, as nobody sees this program's windows");
        return (kind & Buttons) switch { 0 => Ok, 2 => Abort, 4 => No, _ => Cancel };
    }

    public static int EndDialog(nint window, nint answer)
    {
        MessageBox.Of(window)?.End((int)answer);
        SystemDialog? dialog = Desk.Of(window)?.State as SystemDialog;
        dialog?.End(answer);
        return MessageBox.Of(window) is null && dialog is null ? 0 : 1;
    }

    /// <summary>The system's one sound for all of Windows' kinds.</summary>
    public static int MessageBeep(uint kind)
    {
        WindowSystem.It?.Beep();
        return 1;
    }

    /// <summary>SIF_, and the bars by their numbers (SB_): across, down, a control's own.</summary>
    private const uint AsksRange = 1, AsksPage = 2, AsksPosition = 4, DisableNoScroll = 8, AsksDragged = 0x10;

    private const int Across = 0, Down = 1, Both = 3;

    private static ScrollBar? BarOf(Window window, int bar) => bar is Across or Down ? Builtin.Of<MdiClient>(window) is { ShowsBars: false } ? null : window.Bars[bar] : Builtin.Of<ScrollBarControl>(window)?.Bar;

    private static uint StyleOf(int bar) => bar switch { Across => Style.HorizontalScroll, Down => Style.VerticalScroll, _ => 0 };

    /// <summary>A bar's range, page and place set, the place held within them; the bar shown only while there is more than a page.</summary>
    public static int SetScrollInfo(nint handle, int bar, Scrolling* asked, int redraw)
    {
        if (Desk.Of(handle) is not { } window || BarOf(window, bar) is not { } held)
        {
            return 0;
        }
        if ((asked->Asked & AsksRange) != 0)
        {
            (held.Least, held.Most) = (asked->Least, Math.Max(asked->Least, asked->Most));
        }
        if ((asked->Asked & AsksPage) != 0)
        {
            held.Page = (int)Math.Min(asked->Page, Math.Min(held.Span, int.MaxValue));
        }
        if ((asked->Asked & AsksPosition) != 0)
        {
            held.Position = asked->Position;
        }
        held.Position = Math.Clamp(held.Position, held.Least, held.Last);
        if (bar is not (Across or Down))
        {
            Builtin.Of<ScrollBarControl>(window)?.Set();
            return held.Position;
        }
        if ((asked->Asked & (AsksRange | AsksPage)) != 0)
        {
            bool needed = held.Page < held.Span && held.Most > held.Least;
            held.Disabled = !needed && (asked->Asked & DisableNoScroll) != 0;
            ShowBar(window, StyleOf(bar), needed || held.Disabled);
        }
        window.FrameWaits |= redraw != 0 && window.IsShown;
        return held.Position;
    }

    public static int GetScrollInfo(nint handle, int bar, Scrolling* into)
    {
        if (Desk.Of(handle) is not { } window || BarOf(window, bar) is not { } held)
        {
            return 0;
        }
        if ((into->Asked & AsksRange) != 0)
        {
            (into->Least, into->Most) = (held.Least, held.Most);
        }
        into->Page = (into->Asked & AsksPage) != 0 ? (uint)held.Page : into->Page;
        into->Position = (into->Asked & AsksPosition) != 0 ? held.Position : into->Position;
        into->Dragged = (into->Asked & AsksDragged) != 0 ? held.Dragged ?? held.Position : into->Dragged;
        return 1;
    }

    /// <summary>SCROLLBARINFO: its place on the screen, how long an arrow is, where its thumb begins and ends, and the states of the bar and its
    /// parts, of which there is one here: none can be used where it has nowhere to go.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScrollDescribed
    {
        public uint Size;
        public Rect Place;
        public int Arrow, ThumbAt, ThumbEnds, Unused;
        public fixed uint States[6];
    }

    public static int GetScrollBarInfo(nint handle, int which, ScrollDescribed* into)
    {
        const int Itself = -4, OwnDown = -5, OwnAcross = -6, States = 6, OfItself = 2;
        const uint Unavailable = 1, Offscreen = 0x8000;
        if (Desk.Of(handle) is not { } window || into->Size != sizeof(ScrollDescribed) || which is not (Itself or OwnDown or OwnAcross) || BarOf(window, which == Itself ? OfItself : which == OwnDown ? Down : Across) is not { } held)
        {
            return 0;
        }
        bool upright = which == Itself ? ScrollBarControl.IsUpright(window) : which == OwnDown;
        Rect place = which == Itself ? new Rect(0, 0, window.Client.Width, window.Client.Height).Offset(window.ClientCorner.X, window.ClientCorner.Y) : Frames.BarOf(window, upright);
        uint state = which != Itself && !window.Has(upright ? Style.VerticalScroll : Style.HorizontalScroll) ? Offscreen : 0;
        (into->Place, into->Arrow, into->ThumbAt, into->ThumbEnds) = (place, 0, 0, 0);
        if (BarParts.Of(held, upright ? place.Height : place.Width) is { } parts)
        {
            (into->Arrow, into->ThumbAt, into->ThumbEnds) = (parts.Arrow, parts.At, parts.At + parts.Thumb);
        }
        else
        {
            state |= Unavailable;
        }
        for (int i = 0; i < States; i++)
        {
            into->States[i] = state;
        }
        return 1;
    }

    public static int SetScrollPos(nint handle, int bar, int position, int redraw)
    {
        int before = Desk.Of(handle) is { } window ? BarOf(window, bar)?.Position ?? 0 : 0;
        Scrolling asked = new() { Asked = AsksPosition, Position = position };
        SetScrollInfo(handle, bar, &asked, redraw);
        return before;
    }

    public static int GetScrollPos(nint handle, int bar) => Desk.Of(handle) is { } window ? BarOf(window, bar)?.Position ?? 0 : 0;

    public static int SetScrollRange(nint handle, int bar, int least, int most, int redraw)
    {
        Scrolling asked = new() { Asked = AsksRange, Least = least, Most = most };
        SetScrollInfo(handle, bar, &asked, redraw);
        return 1;
    }

    public static int GetScrollRange(nint handle, int bar, int* least, int* most)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return LastError.Is(LastError.InvalidWindow);
        }
        (*least, *most) = BarOf(window, bar) is { } held ? (held.Least, held.Most) : (0, 0);
        return 1;
    }

    public static int ShowScrollBar(nint handle, int bar, int show)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        const int Itself = 2, Hides = 0, Shows = 5;
        if (bar == Itself)
        {
            WindowCalls.ShowWindow(handle, show != 0 ? Shows : Hides);
            return 1;
        }
        ShowBar(window, bar == Both ? Style.HorizontalScroll | Style.VerticalScroll : StyleOf(bar), show != 0);
        return 1;
    }

    private static void ShowBar(Window window, uint style, bool shown)
    {
        uint before = window.Style;
        window.Style = shown ? before | style : before & ~style;
        if (window.Style != before)
        {
            WindowKeeper.Reframe(window);
        }
    }

    /// <summary>A window's contents moved, what is uncovered to be painted: all of it is painted again.</summary>
    public static int ScrollWindowEx(nint handle, int x, int y, Rect* area, Rect* clip, nint region, Rect* uncovered, uint flags)
    {
        const uint Children = 1;
        if (Desk.Of(handle) is not { } window)
        {
            return GdiRegion.Error;
        }
        if ((flags & Children) != 0)
        {
            // Those in the part that moves: a grid's own scroll bars lie beside it and stay.
            foreach (Window child in window.Children.ToArray())
            {
                if (area == null || ((SKRectI)child.Bounds).IntersectsWith(*area))
                {
                    WindowKeeper.Put(child, 0, child.Bounds.Offset(x, y), Place.NoSize | Place.NoZOrder | Place.NoActivate);
                }
            }
        }
        Painter.Invalidate(window, children: true);
        Rect whole = new(0, 0, window.Client.Width, window.Client.Height);
        if (uncovered != null)
        {
            *uncovered = whole;
        }
        return GdiRegion.Simple;
    }

    public static int GetComboBoxInfo(nint handle, ComboBox.Described* into)
    {
        if (Builtin.Of<ComboBox>(Desk.Of(handle)) is not { } combo)
        {
            return 0;
        }
        combo.Describe(into);
        return 1;
    }

    public static int ScrollWindow(nint handle, int x, int y, Rect* area, Rect* clip)
    {
        const uint Children = 1;
        return ScrollWindowEx(handle, x, y, area, clip, 0, null, area == null ? Children : 0) == GdiRegion.Error ? 0 : 1;
    }

    public static nint MonitorFromWindow(nint window, uint flags) => Screen.HandleOf(Desk.Of(window) is { } held ? Screen.IndexOf(new Rect(0, 0, held.Bounds.Width, held.Bounds.Height).Offset(held.Corner.X, held.Corner.Y)) : 0);

    public static nint MonitorFromRect(Rect* area, uint flags) => Screen.HandleOf(Screen.IndexOf(*area));

    public static nint MonitorFromPoint(Point point, uint flags) => Screen.HandleOf(Screen.IndexOf(new Rect(point.X, point.Y, point.X + 1, point.Y + 1)));

    public static int EnumDisplayMonitors(nint context, Rect* clip, delegate* unmanaged<nint, nint, Rect*, nint, int> call, nint parameter)
    {
        for (int i = 0; i < Screen.All.Count; i++)
        {
            Rect screen = Screen.All[i].Whole;
            if (call(Screen.HandleOf(i), context, &screen, parameter) == 0)
            {
                return 0;
            }
        }
        return 1;
    }

    public static int GetMonitorInfoW(nint monitor, MonitorDescribed* into)
    {
        const uint Primary = 1;
        if (Screen.Of(monitor) is not { } screen)
        {
            return 0;
        }
        (into->Whole, into->Work, into->Flags) = (screen.Whole, screen.Work, monitor == Screen.HandleOf(0) ? Primary : 0);
        if (into->Size >= sizeof(MonitorDescribed))
        {
            Strings.Put($@"\\.\DISPLAY{monitor - Screen.HandleOf(0) + 1}", into->Device, MonitorDescribed.DeviceLength);
        }
        return 1;
    }

    /// <summary>The desk the program's windows stand on, which a person sees: a form asks whether one may show a box.</summary>
    public static nint GetProcessWindowStation() => Desk.Desktop.Handle;

    public static int GetUserObjectInformationW(nint handle, int index, int* into, uint size, uint* needed)
    {
        const int Flags = 1, FlagsLength = 12, Visible = 1;
        if (index != Flags || into == null || size < FlagsLength)
        {
            return 0;
        }
        (into[0], into[1], into[2]) = (0, 0, Visible);
        return 1;
    }
}
