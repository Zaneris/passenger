using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Windows: what each call sends the windows it touches, and what they then say of themselves.</summary>
internal static unsafe class Windows
{
    private const uint Popup = 0x80000000, Child = 0x40000000, Visible = 0x10000000, ClipChildren = 0x02000000, Overlapped = 0x00CF0000, Border = 0x00800000, VScroll = 0x00200000, HScroll = 0x00100000;

    private static readonly Dictionary<uint, string> Names = new()
    {
        [0x1] = "CREATE", [0x2] = "DESTROY", [0x3] = "MOVE", [0x5] = "SIZE", [0x6] = "ACTIVATE", [0x7] = "SETFOCUS", [0x8] = "KILLFOCUS", [0xA] = "ENABLE", [0xC] = "SETTEXT", [0xD] = "GETTEXT", [0xE] = "GETTEXTLENGTH",
        [0xF] = "PAINT", [0x10] = "CLOSE", [0x14] = "ERASEBKGND", [0x18] = "SHOWWINDOW", [0x1C] = "ACTIVATEAPP", [0x1F] = "CANCELMODE", [0x24] = "GETMINMAXINFO", [0x46] = "WINDOWPOSCHANGING", [0x47] = "WINDOWPOSCHANGED",
        [0x7C] = "STYLECHANGING", [0x7D] = "STYLECHANGED", [0x81] = "NCCREATE", [0x82] = "NCDESTROY", [0x83] = "NCCALCSIZE", [0x85] = "NCPAINT", [0x86] = "NCACTIVATE", [0x113] = "TIMER", [0x114] = "HSCROLL", [0x115] = "VSCROLL",
        [0x210] = "PARENTNOTIFY", [0x215] = "CAPTURECHANGED", [0x400] = "USER",
    };

    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];
    private static string making = "";

    public static string Say(nint w) => Known.TryGetValue(w, out string? name) ? name : w == 0 ? "0" : "other";

    [UnmanagedCallersOnly]
    private static nint Proc(nint hwnd, uint message, nint w, nint l)
    {
        string who = Known.TryGetValue(hwnd, out string? name) ? name : making;
        if (Names.TryGetValue(message, out string? said))
        {
            string told = message switch
            {
                0x3 or 0x5 => $"({w},{(short)l},{(short)(l >> 16)})",
                0x18 or 0xA => $"({w},{l})",
                0x7 or 0x8 => $"({Say(w)})",
                0x6 => $"({w & 0xFFFF})",
                0x215 => $"({Say(l)})",
                0x210 => $"({w & 0xFFFF:X},{(w & 0xFFFF) switch { 1 or 2 => Say(l), _ => "" }})",
                0x46 or 0x47 => $"({((WINDOWPOS*)l)->X},{((WINDOWPOS*)l)->Y},{((WINDOWPOS*)l)->Cx},{((WINDOWPOS*)l)->Cy},{((WINDOWPOS*)l)->Flags & 0xFFFF:X})",
                0x7C or 0x7D => $"({(int)w},{((STYLESTRUCT*)l)->Old:X},{((STYLESTRUCT*)l)->New:X})",
                0x83 => $"({w},{*(RECT*)l})",
                0x85 => w == 1 ? "(1)" : "(region)",
                0x113 => $"({w})",
                0x86 => $"({w})",
                _ => "",
            };
            Log.Add($"{who}.{said}{told}");
        }
        if (message == 0xF && painted is { } paint)
        {
            paint(hwnd);
            return 0;
        }
        return DefWindowProcW(hwnd, message, w, l);
    }

    public static string ClassOf(nint window)
    {
        char* name = stackalloc char[128];
        GetClassNameW(window, name, 128);
        return new string(name);
    }

    private static Action<nint>? painted;

    public static string Taken()
    {
        string told = string.Join(" ", Log);
        Log.Clear();
        return told;
    }

    public static nint Make(string name, uint style, uint ex, int x, int y, int w, int h, nint parent, nint id = 0)
    {
        making = name;
        nint made = CreateWindowExW(ex, "Asked", name, style, x, y, w, h, parent, id, 0, 0);
        Known[made] = name;
        return made;
    }

    public static void Pump()
    {
        MSG message;
        while (PeekMessageW(&message, 0, 0, 0, 1) != 0)
        {
            DispatchMessageW(&message);
        }
    }

    private static string Rects(nint hwnd)
    {
        RECT whole, client;
        GetWindowRect(hwnd, &whole);
        GetClientRect(hwnd, &client);
        return $"{whole} client {client}";
    }

    /// <summary>The class of window that keeps what it is told; what registering it answers.</summary>
    public static ushort Register()
    {
        fixed (char* name = "Asked")
        {
            WNDCLASSW described = new() { Proc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Proc, Name = name, Background = 16 };
            return RegisterClassW(&described);
        }
    }

    public static int Unregister() => UnregisterClassW("Asked", 0);

    public static void Ask()
    {
        Program.Tell("RegisterClass", Register() >= 0xC000);
        Program.Tell("RegisterClass again", Register());
        // A top window never shown, then its children.
        nint top = Make("top", Overlapped, 0, 100, 110, 400, 300, 0);
        Program.Tell("create top", Taken());
        Program.Tell("top", Rects(top));
        nint one = Make("one", Child | Visible, 0, 10, 20, 100, 50, top, 11);
        Program.Tell("create child", Taken());
        nint two = Make("two", Child | Visible | Border, 0x200, 30, 40, 100, 50, top, 12);
        Program.Tell("create bordered child", Taken());
        Program.Tell("two", Rects(two));
        nint three = Make("three", Child, 0x4, 5, 5, 20, 20, two, 13);
        Program.Tell("create hidden child, no parent notify", Taken());
        nint popup = Make("popup", Popup, 0, 10, 10, 60, 60, top);
        Program.Tell("create popup", Taken());
        Asked(top, one, two, three, popup);
        Placed(top, one, two, three, popup);
        Painted(top, one, two);
        Messages(top, one);
        GivenAway(top);
        Narrow(top);
        DestroyWindow(top);
        Program.Tell("destroy top", Taken());
        Program.Tell("popup after its owner", IsWindow(popup));
        Program.Tell("UnregisterClass", Unregister());
        Program.Tell("UnregisterClass again", Unregister());
        DestroyWindow(popup);
        Frames();
    }

    /// <summary>What a child's parent is once it is none by its style, was given to the desktop, or both, as Windows Forms makes a control a window of its own and back.</summary>
    private static void GivenAway(nint top)
    {
        const int StyleAt = -16;
        nint given = Make("given", Child, 0, 5, 5, 20, 20, top, 14);
        string Parents() => $"{Said(GetParent(given))} {Said(GetAncestor(given, 1))} {Said(GetWindow(given, 4))} {IsChild(top, given)}";
        string Said(nint window) => window == GetDesktopWindow() ? "desktop" : window == top ? "top" : window == 0 ? "none" : "another";
        Program.Tell("a child's parents", Parents());
        SetWindowLongPtrW(given, StyleAt, 0);
        Program.Tell("one no child by its style", Parents());
        Program.Tell("given to the desktop", $"{Said(SetParent(given, 0))}: {Parents()}");
        SetWindowLongPtrW(given, StyleAt, unchecked((int)Child));
        Program.Tell("a child by its style again", Parents());
        Program.Tell("given to the desktop again", $"{Said(SetParent(given, 0))}: {Parents()}");
        SetWindowLongPtrW(given, StyleAt, unchecked((int)Popup));
        Program.Tell("a popup by its style", Parents());
        SetWindowLongPtrW(given, StyleAt, unchecked((int)Child));
        Program.Tell("given back", $"{Said(SetParent(given, top))}: {Parents()}");
        DestroyWindow(given);
        Taken();
    }

    /// <summary>How much room a window's scroll bars take where there is hardly any.</summary>
    private static void Narrow(nint top)
    {
        const uint Down = 0x200000, Across = 0x100000, ClientEdge = 0x200;
        foreach ((string bars, uint style, uint extended) in new[] { ("down", Down, 0u), ("across", Across, 0u), ("both", Down | Across, 0u), ("down in an edge", Down, ClientEdge), ("both in an edge", Down | Across, ClientEdge) })
        {
            foreach ((int wide, int high) in new[] { (0, 0), (10, 20), (20, 10), (16, 50), (17, 50), (18, 50), (20, 50), (21, 50), (22, 50), (50, 16), (50, 17), (50, 18), (50, 21), (50, 22), (17, 17), (18, 18), (50, 50) })
            {
                nint narrow = Make("narrow", Child | style, extended, 5, 5, wide, high, top, 15);
                RECT client;
                GetClientRect(narrow, &client);
                Program.Tell($"bars {bars} at {wide},{high}", client);
                DestroyWindow(narrow);
            }
        }
        Taken();
    }

    private static void Asked(nint top, nint one, nint two, nint three, nint popup)
    {
        Program.Tell("parents", $"{Say(GetParent(top))} {Say(GetParent(one))} {Say(GetParent(three))} {Say(GetParent(popup))}");
        Program.Tell("ancestors of three", $"{Say(GetAncestor(three, 1))} {Say(GetAncestor(three, 2))} {Say(GetAncestor(three, 3))}");
        Program.Tell("ancestors of popup", $"{Say(GetAncestor(popup, 2))} {Say(GetAncestor(popup, 3))}");
        Program.Tell("owner", $"{Say(GetWindow(popup, 4))} {Say(GetWindow(one, 4))}");
        Program.Tell("children", $"{Say(GetWindow(top, 5))} {Say(GetWindow(one, 0))} {Say(GetWindow(one, 1))} {Say(GetWindow(one, 2))} {Say(GetWindow(one, 3))} {Say(GetWindow(two, 2))}");
        Program.Tell("is child", $"{IsChild(top, three)} {IsChild(two, one)} {IsChild(top, top)} {IsChild(top, popup)}");
        Program.Tell("visible", $"{IsWindowVisible(top)} {IsWindowVisible(one)}");
        string At(int x, int y, uint passes) => Say(ChildWindowFromPointEx(top, new POINT { X = x, Y = y }, passes));
        EnableWindow(two, 0);
        Program.Tell("child at a point", $"{At(15, 25, 0)} {At(50, 60, 0)} {At(120, 80, 0)} {At(120, 80, 1)} {At(120, 80, 2)} {At(300, 200, 0)} {At(900, 200, 0)} {At(-1, 5, 0)}");
        EnableWindow(two, 1);
        Taken();
        Program.Tell("ids", $"{GetWindowLongPtrW(one, -12)} {Say(GetDlgItem(top, 12))} {Say(GetDlgItem(top, 13))}");
        Program.Tell("styles", $"{GetWindowLongPtrW(top, -16):X} {GetWindowLongPtrW(top, -20):X} {GetWindowLongPtrW(one, -16):X} {GetWindowLongPtrW(two, -16):X} {GetWindowLongPtrW(two, -20):X} {GetWindowLongPtrW(popup, -16):X} {GetWindowLongPtrW(popup, -20):X}");
        Program.Tell("window long parent", $"{Say(GetWindowLongPtrW(one, -8))} {Say(GetWindowLongPtrW(popup, -8))}");
        Program.Tell("user data", $"{SetWindowLongPtrW(one, -21, 77)} {SetWindowLongPtrW(one, -21, 78)} {GetWindowLongPtrW(one, -21)}");
        char* text = stackalloc char[64];
        Program.Tell("class name", $"{GetClassNameW(one, text, 64)} {new string(text)} {GetClassNameW(one, text, 3)} {new string(text)}");
        Program.Tell("text", $"{GetWindowTextLengthW(two)} {GetWindowTextW(two, text, 64)} {new string(text)} {GetWindowTextW(two, text, 3)} {new string(text)}");
        Taken();
        Program.Tell("set text", $"{SetWindowTextW(two, "Second")} {Taken()} {GetWindowTextLengthW(two)} {SetWindowTextW(two, null)} {GetWindowTextLengthW(two)}");
        Taken();
        POINT point = new() { X = 3, Y = 4 };
        int by = MapWindowPoints(one, top, &point, 1);
        Program.Tell("map points", $"{point} {(short)by},{(short)(by >> 16)}");
        ClientToScreen(two, &point);
        Program.Tell("client to screen", point);
        ScreenToClient(one, &point);
        Program.Tell("screen to client", point);
        RECT corners = new(1, 2, 3, 4);
        MapWindowPoints(two, 0, (POINT*)&corners, 2);
        Program.Tell("map to screen", corners);
        WINDOWPLACEMENT placement = new() { Length = 44 };
        Program.Tell("placement", $"{GetWindowPlacement(top, &placement)} {placement.Flags} {placement.Show} {placement.Min} {placement.Max} {placement.Normal}");
        placement.Length = 0;
        Program.Tell("placement of no length", GetWindowPlacement(top, &placement));
        Found.Clear();
        EnumChildWindows(top, (nint)(delegate* unmanaged<nint, nint, int>)&Found_, 0);
        Program.Tell("enum children", string.Join(" ", Found));
        WNDCLASSW info;
        Program.Tell("class info", $"{GetClassInfoW(0, "EDIT", &info) != 0} {info.Style:X} {info.Background} {GetClassInfoW(0, "Nothing", &info)}");
        Program.Tell("class long", $"{GetClassLongPtrW(one, -10)} {GetClassLongPtrW(one, -26)} {GetClassLongPtrW(one, -18)} {GetClassLongPtrW(one, -20)}");
        Program.Tell("a window that is none", $"{IsWindow(12345)} {IsWindowVisible(12345)} {GetParent(12345)} {SendMessageW(12345, 0xE, 0, 0)} {DestroyWindow(12345)}");
    }

    private static readonly List<string> Found = [];

    [UnmanagedCallersOnly]
    private static int Found_(nint hwnd, nint param)
    {
        Found.Add(Say(hwnd));
        return 1;
    }

    private static void Placed(nint top, nint one, nint two, nint three, nint popup)
    {
        void Each(string asked, Func<object> ask)
        {
            Log.Clear();
            object told = ask();
            Program.Tell(asked, $"{told}: {Taken()}");
        }
        Each("move child", () => SetWindowPos(one, 0, 12, 22, 100, 50, 0x14));
        Each("size child", () => SetWindowPos(one, 0, 12, 22, 120, 60, 0x14));
        Each("move to where it is", () => SetWindowPos(one, 0, 12, 22, 120, 60, 0x14));
        Each("size only", () => SetWindowPos(one, 0, 99, 99, 110, 55, 0x16));
        Each("move only", () => SetWindowPos(one, 0, 14, 24, 1, 1, 0x15));
        Each("send no changing", () => SetWindowPos(one, 0, 15, 25, 100, 50, 0x414));
        Each("behind two", () => SetWindowPos(one, two, 0, 0, 0, 0, 0x13));
        Program.Tell("children after", $"{Say(GetWindow(top, 5))} {Say(GetWindow(GetWindow(top, 5), 2))}");
        Each("to the front", () => SetWindowPos(one, 0, 0, 0, 0, 0, 0x13));
        Program.Tell("children after that", $"{Say(GetWindow(top, 5))} {Say(GetWindow(GetWindow(top, 5), 2))}");
        Each("to the bottom", () => SetWindowPos(one, 1, 0, 0, 0, 0, 0x13));
        Each("frame changed", () => SetWindowPos(one, 0, 0, 0, 0, 0, 0x37));
        Each("negative size", () => SetWindowPos(one, 0, 0, 0, -5, -5, 0x14));
        Each("size again", () => SetWindowPos(one, 0, 10, 20, 100, 50, 0x14));
        Each("defer", () =>
        {
            nint held = BeginDeferWindowPos(2);
            held = DeferWindowPos(held, one, 0, 20, 30, 100, 50, 0x14);
            held = DeferWindowPos(held, two, 0, 40, 50, 90, 40, 0x14);
            string before = Taken();
            return $"'{before}' {EndDeferWindowPos(held)}";
        });
        Each("move top hidden", () => SetWindowPos(top, 0, 120, 130, 500, 400, 0x14));
        Each("top too small", () => SetWindowPos(top, 0, 120, 130, 10, 10, 0x14));
        Each("top back", () => SetWindowPos(top, 0, 100, 110, 400, 300, 0x14));
        Each("disable", () => EnableWindow(one, 0));
        Each("disable again", () => EnableWindow(one, 0));
        Each("enable", () => EnableWindow(one, 1));
        Each("hide child", () => ShowWindow(one, 0) != 0);
        Each("hide child again", () => ShowWindow(one, 0) != 0);
        Each("show child", () => ShowWindow(one, 5) != 0);
        Each("show child again", () => ShowWindow(one, 5) != 0);
        Each("change style", () => $"{SetWindowLongPtrW(three, -16, GetWindowLongPtrW(three, -16) | (nint)Border):X}");
        Each("change extended style", () => $"{SetWindowLongPtrW(three, -20, 0x200):X}");
        Each("reparent hidden", () => Say(SetParent(three, one)));
        Each("reparent shown", () => Say(SetParent(one, two)));
        Each("reparent back", () => Say(SetParent(one, top)));
        Program.Tell("children after reparenting", $"{Say(GetWindow(top, 5))} {Say(GetWindow(GetWindow(top, 5), 2))}");
        Each("capture", () => Say(SetCapture(one)));
        Each("capture another", () => Say(SetCapture(two)));
        Each("release", () => $"{ReleaseCapture()} {Say(GetCapture())}");
        Each("region", () => $"{SetWindowRgn(two, CreateRectRgn(0, 0, 30, 30), 0)}");
        nint region = CreateRectRgn(0, 0, 1, 1);
        Program.Tell("get region", $"{GetWindowRgn(two, region)} {GetWindowRgn(one, region)}");
        Each("no region", () => $"{SetWindowRgn(two, 0, 0)}");
        Each("show popup", () => ShowWindow(popup, 8) != 0);
        Each("hide popup", () => ShowWindow(popup, 0) != 0);
        Each("scroll range", () =>
        {
            SCROLLINFO info = new() { Size = 28, Mask = 7, Min = 0, Max = 99, Page = 10, Pos = 95 };
            return SetScrollInfo(two, 1, &info, 0);
        });
        Program.Tell("with a scroll bar", $"{Rects(two)} {GetWindowLongPtrW(two, -16):X}");
        SCROLLINFO got = new() { Size = 28, Mask = 0x17 };
        Program.Tell("scroll info", $"{GetScrollInfo(two, 1, &got)} {got.Min} {got.Max} {got.Page} {got.Pos} {got.Track}");
        Each("scroll range that fits", () =>
        {
            SCROLLINFO info = new() { Size = 28, Mask = 3, Min = 0, Max = 9, Page = 10 };
            return SetScrollInfo(two, 1, &info, 0);
        });
        Program.Tell("with none", $"{Rects(two)} {GetWindowLongPtrW(two, -16):X}");
        Each("show bar", () => ShowScrollBar(two, 0, 1));
        Program.Tell("with a bar below", $"{Rects(two)} {GetWindowLongPtrW(two, -16):X}");
        Each("hide bar", () => ShowScrollBar(two, 0, 0));
    }

    private static void Painted(nint top, nint one, nint two)
    {
        Log.Clear();
        ShowWindow(top, 8);
        Program.Tell("show top", Taken());
        Pump();
        Program.Tell("painted", Taken());
        string Update(nint hwnd)
        {
            RECT area;
            int any = GetUpdateRect(hwnd, &area, 0);
            return $"{any} {area}";
        }
        RECT part = new(5, 6, 25, 26);
        InvalidateRect(one, &part, 1);
        Program.Tell("update", Update(one));
        RECT cut = new(5, 6, 25, 10);
        ValidateRect(one, &cut);
        Program.Tell("update less its top", Update(one));
        painted = hwnd =>
        {
            PAINTSTRUCT paint;
            nint hdc = BeginPaint(hwnd, &paint);
            RECT box;
            GetClipBox(hdc, &box);
            Log.Add($"[{paint.Area} erase {paint.Erase} clip {box}]");
            EndPaint(hwnd, &paint);
        };
        UpdateWindow(one);
        Program.Tell("update window", Taken());
        UpdateWindow(one);
        Program.Tell("update window again", Taken());
        Program.Tell("update after", Update(one));
        InvalidateRect(top, null, 0);
        Program.Tell("invalidate parent", $"{Update(top)} / {Update(one)} / {Update(two)}");
        Pump();
        Program.Tell("pumped", Taken());
        RedrawWindow(top, null, 0, 0x1 | 0x4 | 0x80 | 0x100);
        Program.Tell("redraw all now", Taken());
        RedrawWindow(top, null, 0, 0x1 | 0x40 | 0x100);
        Program.Tell("redraw no children now", Taken());
        RedrawWindow(top, null, 0, 0x1 | 0x4 | 0x80 | 0x400);
        Program.Tell("redraw with the frame", Taken());
        Pump();
        Program.Tell("redraw with the frame pumped", Taken());
        SendMessageW(one, 0xB, 0, 0);
        InvalidateRect(one, null, 1);
        Program.Tell("no redraw", $"{Update(one)} {GetWindowLongPtrW(one, -16):X}");
        SendMessageW(one, 0xB, 1, 0);
        Program.Tell("redraw", $"{Update(one)} {GetWindowLongPtrW(one, -16):X}");
        Taken();
        SetWindowPos(one, 0, 40, 40, 100, 50, 0x14);
        Program.Tell("moved shown", $"{Taken()} {Update(one)} / {Update(top)} / {Update(two)}");
        Pump();
        Taken();
        SetWindowPos(one, 0, 40, 40, 130, 70, 0x14);
        Program.Tell("sized shown", $"{Taken()} {Update(one)} / {Update(top)} / {Update(two)}");
        Pump();
        Taken();
        ShowWindow(one, 0);
        Program.Tell("hidden", $"{Taken()} {Update(top)} / {Update(two)}");
        Pump();
        Taken();
        ShowWindow(one, 5);
        Program.Tell("shown", $"{Taken()} {Update(one)} / {Update(top)}");
        Pump();
        Taken();
        EnableWindow(one, 0);
        Program.Tell("disabled shown", $"{Taken()} {Update(one)}");
        EnableWindow(one, 1);
        Taken();
        nint hdc = GetDC(one);
        RECT clip;
        GetClipBox(hdc, &clip);
        Program.Tell("window's context", $"{clip} {Say(WindowFromDC(hdc))} {ReleaseDC(one, hdc)}");
        hdc = GetWindowDC(two);
        GetClipBox(hdc, &clip);
        Program.Tell("whole window's context", $"{clip} {ReleaseDC(two, hdc)}");
        painted = null;
        ShowWindow(top, 0);
        Program.Tell("hide top", Taken());
    }

    private static void Messages(nint top, nint one)
    {
        uint own = RegisterWindowMessageW("Asked message");
        Program.Tell("registered message", $"{own >= 0xC000} {RegisterWindowMessageW("Asked message") == own}");
        PostMessageW(one, 0x400, 1, 2);
        PostMessageW(top, 0x401, 3, 4);
        MSG message;
        Program.Tell("peek another's", $"{PeekMessageW(&message, one, 0x401, 0x401, 1)}");
        Program.Tell("peek a child's through its parent", $"{PeekMessageW(&message, top, 0x400, 0x400, 1)} {Say(message.Hwnd)} {message.Message:X} {message.W} {message.L}");
        Program.Tell("peek and leave", $"{PeekMessageW(&message, 0, 0x401, 0x401, 0)} {PeekMessageW(&message, 0, 0x401, 0x401, 1)} {PeekMessageW(&message, 0, 0x401, 0x401, 1)}");
        PostQuitMessage(7);
        PostMessageW(one, 0x400, 5, 6);
        int first = PeekMessageW(&message, 0, 0, 0, 1);
        string told = $"{first} {message.Message:X}";
        PeekMessageW(&message, 0, 0, 0, 1);
        Program.Tell("quit after what was posted", $"{told} {message.Message:X} {message.W}");
        Program.Tell("timer", $"{SetTimer(one, 5, 10, 0) != 0} {KillTimer(one, 5)} {KillTimer(one, 5)}");
        nint none = SetTimer(0, 5, 10, 0);
        Program.Tell("timer of no window", $"{none != 0} {KillTimer(0, none)}");
        Log.Clear();
    }

    private static void Frames()
    {
        foreach ((uint style, uint ex) in new[] { (Overlapped, 0u), (Popup, 0u), (Child, 0u), (Child | Border, 0u), (Child, 0x200u), (Child | Border, 0x200u), (Child, 0x20000u), (Popup | 0x40000, 0u), (0x00C00000u, 0u), (Popup | 0x00C00000, 0x80u), (Overlapped, 0x200u), (Child | 0x00400000, 0x1u), (Popup | 0x00C80000, 0x1u), (Popup | Border | VScroll | HScroll, 0u) })
        {
            RECT area = new(0, 0, 100, 100);
            AdjustWindowRectEx(&area, style, 0, ex);
            RECT menu = new(0, 0, 100, 100);
            AdjustWindowRectEx(&menu, style, (style & Child) == 0 ? 1 : 0, ex);
            Program.Tell($"frame {style:X} {ex:X}", $"{area} with a menu {menu}");
        }
    }
}
