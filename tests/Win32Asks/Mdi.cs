using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Windows inside a window by the system's own functions for it, with none of Windows Forms': a frame (DefFrameProc), the
/// window its children stand in (MDICLIENT) and the children (DefMDIChildProc); what each is sent, in turn, and how all stand after.</summary>
internal static unsafe partial class Mdi
{
    private const uint Child = 0x40000000, Visible = 0x10000000, ClipChildren = 0x02000000, ClipSiblings = 0x04000000, Overlapped = 0x00CF0000, Minimized = 0x20000000, Maximized = 0x01000000,
        Caption = 0x00C00000, Border = 0x00800000, SystemMenu = 0x00080000, SizeFrame = 0x00040000, MinimizeBox = 0x00020000, MaximizeBox = 0x00010000, BothBars = 0x00300000, ClientEdge = 0x200, OfMdi = 0x40, ToolWindow = 0x80, DialogFrame = 0x1;
    private const uint Close = 0x10, NcHitTest = 0x84, KeyDown = 0x100, SystemKeyDown = 0x104, SystemCommand = 0x112, Make = 0x220, End = 0x221, Activate = 0x222, Restore = 0x223, Next = 0x224, Maximize = 0x225, Tile = 0x226, Cascade = 0x227, Arrange = 0x228, GetActive = 0x229;
    private const int ByDefault = int.MinValue, Hide = 0, ShowMinimized = 2, ShowMaximized = 3, Show = 5, Minimize = 6, ShowRestored = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct Asked { public char* Class, Title; public nint Owner; public int X, Y, Width, Height; public uint Style; public nint Parameter; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientAsked { public nint WindowMenu; public uint FirstChild; }

    [LibraryImport("user32")] private static partial nint DefFrameProcW(nint hwnd, nint client, uint message, nint w, nint l);
    [LibraryImport("user32")] private static partial nint DefMDIChildProcW(nint hwnd, uint message, nint w, nint l);
    [LibraryImport("user32")] private static partial int TranslateMDISysAccel(nint client, MSG* message);
    [LibraryImport("user32")] private static partial nint CallWindowProcW(nint procedure, nint hwnd, uint message, nint w, nint l);
    [LibraryImport("user32")] private static partial nint GetSystemMenu(nint hwnd, int revert);
    [LibraryImport("user32")] private static partial uint GetMenuState(nint menu, uint item, uint flags);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint CreateMDIWindowW(string name, string title, uint style, int x, int y, int width, int height, nint parent, nint instance, nint param);
    [LibraryImport("user32")] private static partial ushort TileWindows(nint parent, uint how, RECT* within, uint count, nint* windows);
    [LibraryImport("user32")] private static partial ushort CascadeWindows(nint parent, uint how, RECT* within, uint count, nint* windows);

    private static readonly Dictionary<uint, string> Names = new()
    {
        [0x1] = "CREATE", [0x2] = "DESTROY", [0x3] = "MOVE", [0x5] = "SIZE", [0x6] = "ACTIVATE", [0x7] = "SETFOCUS", [0x8] = "KILLFOCUS", [0xC] = "SETTEXT", [0x10] = "CLOSE", [0x18] = "SHOWWINDOW", [0x22] = "CHILDACTIVATE", [0x24] = "GETMINMAXINFO",
        [0x47] = "WINDOWPOSCHANGED", [0x7D] = "STYLECHANGED", [0x81] = "NCCREATE", [0x86] = "NCACTIVATE", [SystemCommand] = "SYSCOMMAND", [0x111] = "COMMAND", [0x210] = "PARENTNOTIFY", [Make] = "MDICREATE", [End] = "MDIDESTROY", [Activate] = "MDIACTIVATE", [Restore] = "MDIRESTORE", [Next] = "MDINEXT",
        [Maximize] = "MDIMAXIMIZE", [Tile] = "MDITILE", [Cascade] = "MDICASCADE", [Arrange] = "MDIICONARRANGE", [0x230] = "MDISETMENU", [0x234] = "MDIREFRESHMENU",
    };

    private static readonly List<string> Log = [];
    private static readonly Dictionary<nint, string> Known = [];
    private static string making = string.Empty;
    private static nint frame, client, ofClient;

    private static string Say(nint window) => Known.TryGetValue(window, out string? name) ? name : window == 0 ? "0" : "other";

    private static void Hear(nint window, uint message, nint w, nint l)
    {
        if (!Names.TryGetValue(message, out string? said))
        {
            return;
        }
        WINDOWPOS* place = (WINDOWPOS*)l;
        if (window == client && (message == 0x18 || (message == 0x47 && (place->Flags & 0x40) != 0)))
        {
            // How Windows keeps it from drawing in between is its own affair.
            return;
        }
        string told = message switch
        {
            0x3 or 0x47 when (StyleOf(window) & Minimized) != 0 => "(small)",
            0x3 or 0x5 => $"({w},{(short)l},{(short)(l >> 16)})", 0x18 => $"({w},{l})", 0x6 => $"({w & 0xFFFF})", 0x7 or 0x8 => $"({Say(w)})", 0x86 => $"({w})", 0x210 => $"({w & 0xFFFF:X})", SystemCommand => $"({w:X},{l:X})",
            0x47 => $"({place->X},{place->Y},{place->Cx},{place->Cy}{((place->Flags & 0x40) != 0 ? " shown" : "")}{((place->Flags & 0x80) != 0 ? " hidden" : "")}{((place->Flags & 0x4) == 0 ? " ordered" : "")})",
            0x7D => $"({(int)w},{((STYLESTRUCT*)l)->Old:X},{((STYLESTRUCT*)l)->New:X})", Activate when window != client => $"({Say(w)},{Say(l)})", Activate or Restore or Maximize or End => $"({Say(w)})", Next => $"({Say(w)},{l})", Tile or Cascade => $"({w})", _ => "",
        };
        Log.Add($"{(Known.TryGetValue(window, out string? name) ? name : making)}.{said}{told}");
    }

    [UnmanagedCallersOnly]
    private static nint OfFrame(nint window, uint message, nint w, nint l)
    {
        Hear(window, message, w, l);
        return DefFrameProcW(window, client, message, w, l);
    }

    [UnmanagedCallersOnly]
    private static nint OfChild(nint window, uint message, nint w, nint l)
    {
        Hear(window, message, w, l);
        int at = Log.Count - 1;
        nint told = DefMDIChildProcW(window, message, w, l);
        if (message == 0x24 && at < Log.Count)
        {
            MINMAXINFO* limits = (MINMAXINFO*)l;
            Log[at] += $"({limits->MaxSize} at {limits->MaxPosition} least {limits->MinTrack})";
        }
        return told;
    }

    [UnmanagedCallersOnly]
    private static nint OfClient(nint window, uint message, nint w, nint l)
    {
        Hear(window, message, w, l);
        return CallWindowProcW(ofClient, window, message, w, l);
    }

    private static void Register(string name, delegate* unmanaged<nint, uint, nint, nint, nint> procedure, int background)
    {
        fixed (char* named = name)
        {
            WNDCLASSW described = new() { Proc = (nint)procedure, Name = named, Background = background };
            RegisterClassW(&described);
        }
    }

    /// <summary>A frame whose client area is 624 by 441, shown, and the window its children stand in.</summary>
    private static void Open(uint style = 0, uint extended = 0)
    {
        Shut();
        making = "frame";
        frame = Named("frame", CreateWindowExW(0, "Framed", "Frame", Overlapped | ClipChildren, 100, 100, 640, 480, 0, 0, 0, 0));
        ClientAsked asked = new() { FirstChild = 100 };
        client = Named("client", CreateWindowExW(extended, "MDICLIENT", null, Child | Visible | ClipChildren | ClipSiblings | style, 0, 0, 0, 0, frame, 0xCAC, 0, (nint)(&asked)));
        ofClient = SetWindowLongPtrW(client, -4, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&OfClient);
        ShowWindow(frame, Show);
        SetActiveWindow(frame);
        Pump();
    }

    private static void Shut()
    {
        if (frame != 0)
        {
            DestroyWindow(frame);
            (frame, client) = (0, 0);
            Known.Clear();
            Pump();
        }
    }

    private static void Pump()
    {
        MSG message;
        while (PeekMessageW(&message, 0, 0, 0, 1) != 0)
        {
            DispatchMessageW(&message);
        }
    }

    /// <summary>A child as an app makes one by hand (WM_MDICREATE).</summary>
    private static nint Made(string name, uint style = 0, int x = ByDefault, int y = ByDefault, int width = ByDefault, int height = ByDefault)
    {
        making = name;
        fixed (char* type = "Inner", title = name)
        {
            Asked asked = new() { Class = type, Title = title, X = x, Y = y, Width = width, Height = height, Style = style };
            return Named(name, SendMessageW(client, Make, 0, (nint)(&asked)));
        }
    }

    /// <summary>One as Windows Forms makes it (WS_EX_MDICHILD).</summary>
    private static nint MadeEx(string name, uint style, int x = ByDefault, int y = ByDefault, int width = ByDefault, int height = ByDefault, uint extended = 0)
    {
        making = name;
        return Named(name, CreateWindowExW(OfMdi | extended, "Inner", name, style, x, y, width, height, client, 0, 0, 0));
    }

    private static nint Named(string name, nint made)
    {
        Known[made] = name;
        return made;
    }

    private static string Text(nint window)
    {
        char* text = stackalloc char[128];
        GetWindowTextW(window, text, 128);
        return new string(text);
    }

    private static uint StyleOf(nint window) => (uint)GetWindowLongPtrW(window, -16);

    private static string Styles(nint window) => $"{StyleOf(window):X} {(uint)GetWindowLongPtrW(window, -20):X} id {GetWindowLongPtrW(window, -12)}";

    private static string Rects(nint window)
    {
        RECT whole, inner;
        GetWindowRect(window, &whole);
        GetClientRect(window, &inner);
        MapWindowPoints(0, GetParent(window), (POINT*)&whole, 2);
        return (StyleOf(window) & Minimized) != 0 ? $"{SmallAt(window, whole)} client {inner.Right},{inner.Bottom}" : $"{whole} client {inner.Right},{inner.Bottom}";
    }

    /// <summary>Where a small one stands, by its number in the rows from the client's foot: Windows gives a program that knows
    /// nothing of scales the size of a screen's that has one.</summary>
    private static string SmallAt(nint window, RECT place)
    {
        RECT within;
        GetClientRect(client, &within);
        (int wide, int high) = (Math.Max(1, place.Right - place.Left), Math.Max(1, place.Bottom - place.Top));
        (int column, int row, int columns) = (place.Left / wide, (within.Bottom - place.Bottom) / high, Math.Max(1, within.Right / wide));
        return place.Left == column * wide && within.Bottom - place.Bottom == row * high ? $"at place {(row * columns) + column}" : "somewhere of its own";
    }

    /// <summary>How all stands: the active child and whether it is large, who has the keys, the frame's title, the client's bars and
    /// each child from the front.</summary>
    private static string Now()
    {
        int large = -1;
        nint active = SendMessageW(client, GetActive, 0, (nint)(&large));
        List<string> children = [];
        for (nint each = GetWindow(client, 5); each != 0; each = GetWindow(each, 2))
        {
            uint style = StyleOf(each);
            children.Add($"{Say(each)}{((style & Visible) == 0 ? " hidden" : "")}{((style & Minimized) != 0 ? " small" : "")}{((style & Maximized) != 0 ? " large" : "")} {Rects(each)}");
        }
        return $"active {Say(active)} large {large} focus {Say(GetFocus())} title '{Text(frame)}' bars {(StyleOf(client) & BothBars) >> 20} [{string.Join("; ", children)}]";
    }

    private static void Each(string asked, Action does)
    {
        Program.At = asked;
        Pump();
        Log.Clear();
        does();
        Program.Tell(asked + ", told", string.Join(' ', Log));
        Pump();
        Program.Tell(asked, Now());
    }

    public static void Ask()
    {
        Register("Framed", &OfFrame, 13);
        Register("Inner", &OfChild, 6);
        Making();
        Placed();
        Activating();
        Large();
        Small();
        Arranged();
        Barred();
        Ending();
        Keyed();
        Framed();
        Shut();
        UnregisterClassW("Framed", 0);
        UnregisterClassW("Inner", 0);
    }

    private static void Making()
    {
        Open();
        Program.Tell("the client", $"{Rects(client)} style {Styles(client)} class {GetClassLongPtrW(client, -26):X} ground {GetClassLongPtrW(client, -10)}");
        nint a = 0, b = 0, c = 0;
        Each("the first made", () => a = Made("a"));
        Program.Tell("its styles", Styles(a));
        Each("the second made", () => b = Made("b"));
        Each("one made hidden by Windows Forms' way", () => c = MadeEx("c", Child | Overlapped | ClipChildren));
        Program.Tell("its styles so", Styles(c));
        Each("that shown", () => ShowWindow(c, Show));
        Each("one made shown by Windows Forms' way", () => MadeEx("d", Child | Overlapped | ClipChildren | Visible, 20, 30, 200, 100));
        Each("one made by CreateMDIWindow", () => { making = "e"; Named("e", CreateMDIWindowW("Inner", "e", 0, 5, 6, 150, 90, client, 0, 0)); });
        Each("the size of the frame changed", () => SetWindowPos(frame, 0, 0, 0, 700, 500, 0x16));
        // With MDIS_ALLCHILDSTYLES a child has the styles it is asked for, none given it.
        Open(style: 1, extended: ClientEdge);
        Each("made with few styles where any go", () => a = Made("a", Child | Visible, 10, 10, 100, 80));
        Program.Tell("its styles where any go", Styles(a));
        Each("one more with a title there", () => b = Made("b", Child | Visible | Caption | SystemMenu, 30, 30, 200, 120));
        Program.Tell("the client with an edge", Rects(client));
    }

    private static void Placed()
    {
        Open();
        for (int i = 1; i <= 14; i++)
        {
            Program.Tell($"left to the system, {i}", Rects(Made($"n{i}")));
        }
        Open();
        SetWindowPos(frame, 0, 0, 0, 316, 239, 0x16);
        for (int i = 1; i <= 6; i++)
        {
            Program.Tell($"left to it in a small frame, {i}", Rects(Made($"n{i}")));
        }
        Open();
        Program.Tell("its width left to it", Rects(Made("a", 0, 10, 20, ByDefault, 100)));
        Program.Tell("its height left to it", Rects(Made("b", 0, 10, 20, 150, ByDefault)));
        Program.Tell("its size left to it", Rects(Made("c", 0, 10, 20)));
        Program.Tell("its place left to it", Rects(Made("d", 0, ByDefault, ByDefault, 150, 100)));
        Program.Tell("its place across left to it", Rects(Made("e", 0, ByDefault, 40, 150, 100)));
        Program.Tell("its place left to it by Windows Forms' way", Rects(MadeEx("f", Child | Overlapped, ByDefault, ByDefault, 150, 100)));
        Program.Tell("too small", Rects(Made("g", 0, 0, 0, 20, 10)));
        Program.Tell("outside", Rects(Made("h", 0, -50, -60, 200, 100)));
        Open();
        Made("a");
        SendMessageW(client, End, Made("b"), 0);
        Program.Tell("left to it after one closed", Rects(Made("c")));
        Program.Tell("its id then", Styles(GetWindow(client, 5)));
        SendMessageW(client, Cascade, 0, 0);
        Program.Tell("left to it after a cascade", Rects(Made("d")));
        SendMessageW(client, Tile, 0, 0);
        Program.Tell("left to it after a tile", Rects(Made("e")));
    }

    private static (nint A, nint B, nint C) Three()
    {
        nint a = MadeEx("a", Child | Overlapped | Visible, 10, 10, 200, 120), b = MadeEx("b", Child | Overlapped | Visible, 60, 60, 200, 120), c = MadeEx("c", Child | Overlapped | Visible, 110, 110, 200, 120);
        return (a, b, c);
    }

    private static void Activating()
    {
        Open();
        (nint a, nint b, nint c) = Three();
        Each("three", () => { });
        Each("the first activated", () => SendMessageW(client, Activate, a, 0));
        Each("it again", () => SendMessageW(client, Activate, a, 0));
        Each("the next", () => SendMessageW(client, Next, 0, 0));
        Each("the next again", () => SendMessageW(client, Next, 0, 0));
        Each("the one before", () => SendMessageW(client, Next, 0, 1));
        Each("the next after one named", () => SendMessageW(client, Next, b, 0));
        Each("one to the front by its place", () => SetWindowPos(a, 0, 0, 0, 0, 0, 0x3));
        Each("one to the front by its place, not activated", () => SetWindowPos(b, 0, 0, 0, 0, 0, 0x13));
        Each("the keys given to one", () => SetFocus(c));
        Each("the keys given to the client", () => SetFocus(client));
        Each("the keys given to the frame", () => SetFocus(frame));
        nint other = CreateWindowExW(0, "Static", "other", Overlapped, 300, 300, 200, 100, 0, 0, 0, 0);
        SendMessageW(client, Activate, b, 0);
        Each("another top window in front", () => { ShowWindow(other, Show); SetActiveWindow(other); });
        Each("a child activated behind it", () => SendMessageW(client, Activate, a, 0));
        Each("the frame in front again", () => SetActiveWindow(frame));
        DestroyWindow(other);
        Each("one hidden that is active", () => ShowWindow(a, Hide));
        Each("one shown", () => ShowWindow(a, Show));
        ShowWindow(b, Hide);
        Each("one shown not activated", () => ShowWindow(b, 8));
        SendMessageW(client, Activate, c, 0);
        Each("one turned off that is active", () => EnableWindow(c, 0));
        Each("the next then", () => SendMessageW(client, Next, 0, 0));
        Each("one that is off activated", () => SendMessageW(client, Activate, c, 0));
        EnableWindow(c, 1);
        Each("all hidden", () => { ShowWindow(a, Hide); ShowWindow(b, Hide); ShowWindow(c, Hide); });
        Each("one shown after that", () => ShowWindow(b, Show));
    }

    private static string Placement(nint window)
    {
        WINDOWPLACEMENT place = new() { Length = (uint)sizeof(WINDOWPLACEMENT) };
        GetWindowPlacement(window, &place);
        return $"show {place.Show} flags {place.Flags} small {(place.Min is { X: -1, Y: -1 } ? "nowhere" : "somewhere")} large at {place.Max} itself {place.Normal}";
    }

    private static void Large()
    {
        Open();
        (nint a, nint b, nint c) = Three();
        Each("made large", () => SendMessageW(client, Maximize, c, 0));
        Program.Tell("styles large", $"{Styles(c)} client {StyleOf(client):X}");
        Program.Tell("placed large", Placement(c));
        Each("another activated while it is large", () => SendMessageW(client, Activate, a, 0));
        Each("the next while large", () => SendMessageW(client, Next, 0, 0));
        Each("its title changed", () => SetWindowTextW(SendMessageW(client, GetActive, 0, 0), "Renamed"));
        Each("its frame's title changed", () => SetWindowTextW(frame, "Frame two"));
        Each("its title taken away", () => SetWindowTextW(SendMessageW(client, GetActive, 0, 0), string.Empty));
        SetWindowTextW(frame, string.Empty);
        SetWindowTextW(SendMessageW(client, GetActive, 0, 0), "Renamed");
        Each("its frame's title taken away", () => { });
        SetWindowTextW(frame, "Frame two");
        Each("the frame's size changed while large", () => SetWindowPos(frame, 0, 0, 0, 700, 500, 0x16));
        Each("one made while large", () => MadeEx("d", Child | Overlapped | Visible, 20, 20, 160, 90));
        Each("one made by hand while large", () => Made("e"));
        Each("itself again", () => SendMessageW(client, Restore, SendMessageW(client, GetActive, 0, 0), 0));
        Each("shown large", () => ShowWindow(a, ShowMaximized));
        Each("shown itself again", () => ShowWindow(a, ShowRestored));
        Each("large by its command", () => SendMessageW(a, SystemCommand, 0xF030, 0));
        Each("closed while large", () => SendMessageW(a, SystemCommand, 0xF060, 0));
        Each("hidden while large", () => ShowWindow(SendMessageW(client, GetActive, 0, 0), Hide));
        Program.Tell("the second then", Placement(b));
        Open();
        nint only = MadeEx("only", Child | Overlapped | Visible, 10, 10, 200, 120);
        SendMessageW(client, Maximize, only, 0);
        Each("the only one closed while large", () => SendMessageW(client, End, only, 0));
        Each("one made large", () => MadeEx("born", Child | Overlapped | Visible | Maximized, 10, 10, 200, 120));
        Open();
        nint quiet = 0;
        Each("one made large and hidden", () => quiet = MadeEx("quiet", Child | Overlapped | Maximized, 10, 10, 200, 120));
        Each("that shown so", () => ShowWindow(quiet, Show));
    }

    private static void Small()
    {
        Open();
        (nint a, nint b, nint c) = Three();
        Program.Tell("placed as itself", Placement(c));
        Each("made small", () => ShowWindow(c, Minimize));
        Program.Tell("placed small", Placement(c));
        Each("another made small by its command", () => SendMessageW(b, SystemCommand, 0xF020, 0));
        Each("the last made small", () => ShowWindow(a, ShowMinimized));
        Each("a small one activated", () => SendMessageW(client, Activate, b, 0));
        SetWindowPos(b, 0, 200, 50, 0, 0, 0x15);
        Each("the small ones arranged", () => SendMessageW(client, Arrange, 0, 0));
        Each("the frame's size changed with small ones", () => SetWindowPos(frame, 0, 0, 0, 500, 300, 0x16));
        Each("a small one itself again", () => ShowWindow(b, ShowRestored));
        Each("a small one made large", () => SendMessageW(client, Maximize, c, 0));
        Each("that made small", () => ShowWindow(c, Minimize));
        Each("that itself again", () => SendMessageW(c, SystemCommand, 0xF120, 0));
        Each("a small one closed", () => SendMessageW(client, End, a, 0));
        WINDOWPLACEMENT place = new() { Length = (uint)sizeof(WINDOWPLACEMENT), Flags = 1, Show = ShowMinimized, Min = new POINT { X = 30, Y = 40 }, Max = new POINT { X = -1, Y = -1 }, Normal = new RECT(5, 6, 205, 126) };
        ShowWindow(c, Minimize);
        ShowWindow(b, ShowRestored);
        SetWindowPlacement(b, &place);
        Each("small at a place given", () => { });
        Program.Tell("placed small there", Placement(b));
        ShowWindow(b, ShowRestored);
        ShowWindow(b, Minimize);
        Each("small again after that", () => { });
        Open();
        SetWindowPos(frame, 0, 0, 0, 416, 300, 0x16);
        nint[] many = [.. Enumerable.Range(1, 6).Select(each => MadeEx($"n{each}", Child | Overlapped | Visible, 10 * each, 10 * each, 200, 120))];
        Each("many made small", () => Array.ForEach(many, each => ShowWindow(each, Minimize)));
        Each("one of many itself again", () => ShowWindow(many[2], ShowRestored));
        Each("that small again", () => ShowWindow(many[2], Minimize));
        Open();
        SetWindowPos(frame, 0, 0, 0, 1080, 600, 0x16);
        many = [.. Enumerable.Range(1, 5).Select(each => MadeEx($"n{each}", Child | Overlapped | Visible, 10 * each, 10 * each, 200, 120))];
        Array.ForEach(many, each => ShowWindow(each, Minimize));
        Program.Tell("how many small ones stand in a row", many.Select((each, number) => Rects(each).Contains($"at place {number}", StringComparison.Ordinal)).All(stands => stands) ? "as many as go in" : Now());
    }

    private static void Arranged()
    {
        foreach (int count in new[] { 1, 2, 3, 4, 5, 7, 9, 12 })
        {
            Open();
            nint[] all = [.. Enumerable.Range(1, count).Select(each => MadeEx($"n{each}", Child | Overlapped | Visible, 10 * each, 10 * each, 200, 120))];
            Each($"{count} cascaded", () => SendMessageW(client, Cascade, 0, 0));
            Each($"{count} beside each other", () => SendMessageW(client, Tile, 0, 0));
            Each($"{count} over each other", () => SendMessageW(client, Tile, 1, 0));
            if (count == 3)
            {
                ArrangedWith(all);
            }
        }
        Open();
        MadeEx("fixed", Child | Visible | Caption | SystemMenu, 10, 10, 200, 120);
        MadeEx("plain", Child | Visible, 30, 30, 210, 110);
        MadeEx("sized", Child | Visible | Overlapped, 50, 50, 220, 100);
        Each("fixed ones cascaded", () => SendMessageW(client, Cascade, 0, 0));
        Each("fixed ones over each other", () => SendMessageW(client, Tile, 1, 0));
        RECT within = new(10, 20, 410, 320);
        Program.Tell("TileWindows within", TileWindows(client, 1, &within, 0, null));
        Each("tiled within", () => { });
        Program.Tell("CascadeWindows within", CascadeWindows(client, 0, &within, 0, null));
        Each("cascaded within", () => { });
    }

    /// <summary>Three arranged, one of them small, hidden, turned off or large.</summary>
    private static void ArrangedWith(nint[] all)
    {
        ShowWindow(all[0], Minimize);
        Each("cascaded with a small one", () => SendMessageW(client, Cascade, 0, 0));
        Each("beside each other with a small one", () => SendMessageW(client, Tile, 0, 0));
        ShowWindow(all[1], Hide);
        Each("cascaded with a hidden one", () => SendMessageW(client, Cascade, 0, 0));
        ShowWindow(all[1], Show);
        EnableWindow(all[1], 0);
        Each("cascaded with one off", () => SendMessageW(client, Cascade, 0, 0));
        Each("cascaded passing over one off", () => SendMessageW(client, Cascade, 2, 0));
        Each("over each other passing over one off", () => SendMessageW(client, Tile, 3, 0));
        EnableWindow(all[1], 1);
        SendMessageW(client, Maximize, all[2], 0);
        Each("cascaded with a large one", () => SendMessageW(client, Cascade, 0, 0));
        SendMessageW(client, Maximize, all[2], 0);
        Each("over each other with a large one", () => SendMessageW(client, Tile, 1, 0));
    }

    private static string Bar(int which)
    {
        SCROLLINFO info = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 0x17 };
        int had = GetScrollInfo(client, which, &info);
        return $"{had} {info.Min}-{info.Max} page {info.Page} at {info.Pos}";
    }

    private static void Barred()
    {
        const uint Across = 0x114, Down = 0x115;
        const int LineBack = 0, LineOn = 1, PageOn = 3, Placed = 4, Dragged = 5, ToEnd = 7, There = 30 << 16;
        foreach ((string kind, uint style, uint edge) in new[] { ("bars", BothBars, ClientEdge), ("no bars", 0u, 0u) })
        {
            Open(style, edge);
            void Step(string asked, Action does)
            {
                Each($"{kind}, {asked}", does);
                Program.Tell($"{kind}, {asked}, the bars", $"{Bar(0)} | {Bar(1)}");
            }
            Step("none", () => { });
            (nint a, nint b, nint c) = Three();
            Step("three", () => { });
            Step("past the right", () => SetWindowPos(a, 0, 500, 10, 0, 0, 0x15));
            Step("past the foot too", () => SetWindowPos(b, 0, 60, 380, 0, 0, 0x15));
            Step("past the left", () => SetWindowPos(c, 0, -40, 110, 0, 0, 0x15));
            if (style == 0)
            {
                continue;
            }
            Step("scrolled across by a line", () => SendMessageW(client, Across, LineOn, 0));
            Step("scrolled across to the end", () => SendMessageW(client, Across, ToEnd, 0));
            Step("scrolled down by a page", () => SendMessageW(client, Down, PageOn, 0));
            Step("scrolled across back by a line", () => SendMessageW(client, Across, LineBack, 0));
            Step("dragged to a place", () => SendMessageW(client, Across, Dragged | There, 0));
            Step("let go there", () => SendMessageW(client, Across, Placed | There, 0));
            Step("one large", () => SendMessageW(client, Maximize, c, 0));
            Step("that itself again", () => SendMessageW(client, Restore, c, 0));
            Step("one hidden", () => ShowWindow(a, Hide));
            Step("one small", () => ShowWindow(b, Minimize));
            ShowWindow(b, ShowRestored);
            Step("all within again", () => { SetWindowPos(b, 0, 10, 10, 0, 0, 0x15); SetWindowPos(c, 0, 20, 20, 0, 0, 0x15); });
            Step("a smaller frame", () => SetWindowPos(frame, 0, 0, 0, 200, 150, 0x16));
            Step("a larger frame", () => SetWindowPos(frame, 0, 0, 0, 640, 480, 0x16));
        }
    }

    private static void Ending()
    {
        Open();
        (nint a, nint b, nint c) = Three();
        Each("one behind closed", () => SendMessageW(client, End, a, 0));
        Each("the active one closed", () => SendMessageW(c, Close, 0, 0));
        Each("the last closed", () => DestroyWindow(b));
        Program.Tell("closing one that is none", SendMessageW(client, End, 12345, 0));
        Open();
        (_, _, c) = Three();
        Each("the active one ended outright", () => DestroyWindow(c));
        Open();
        Three();
        Log.Clear();
        nint ended = client;
        DestroyWindow(frame);
        Program.Tell("the frame closed, told", string.Join(' ', Log));
        (frame, client) = (0, 0);
        Program.Tell("the client after its frame", IsWindow(ended));
    }

    /// <summary>The keys that are a frame's (TranslateMDISysAccel): what it takes each for, by the keys held.</summary>
    private static void Keyed()
    {
        const ushort Control = 0x11, Shift = 0x10, Alt = 0x12, F4 = 0x73, F6 = 0x75, Tab = 0x9;
        foreach (bool large in new[] { false, true })
        {
            foreach ((string name, uint message, ushort key, ushort[] held) in new (string, uint, ushort, ushort[])[]
            {
                ("Control+F4", KeyDown, F4, [Control]), ("Control+F6", KeyDown, F6, [Control]), ("Control+Shift+F6", KeyDown, F6, [Control, Shift]), ("Control+Tab", KeyDown, Tab, [Control]), ("Control+Shift+Tab", KeyDown, Tab, [Control, Shift]),
                ("F6", KeyDown, F6, []), ("Tab", KeyDown, Tab, []), ("Control+Shift+F4", KeyDown, F4, [Control, Shift]), ("Control+F4 let go", 0x101, F4, [Control]), ("Control+Alt+F6", KeyDown, F6, [Control, Alt]),
                ("Alt+F6", SystemKeyDown, F6, [Alt]), ("Alt+F4", SystemKeyDown, F4, [Alt]), ("Control+W", KeyDown, 0x57, [Control]),
            })
            {
                Open();
                (_, _, nint c) = Three();
                if (large)
                {
                    SendMessageW(client, Maximize, c, 0);
                }
                string asked = name + (large ? " while large" : string.Empty);
                int taken = -1;
                Each(asked, () => taken = Pressed(c, message, key, held));
                Program.Tell($"{asked}, taken", taken);
            }
        }
        Open();
        Program.Tell("a key with no child", Pressed(frame, KeyDown, F6, [Control]));
    }

    private static int Pressed(nint window, uint message, ushort key, ushort[] held)
    {
        const int Keys = 256;
        byte* before = stackalloc byte[Keys], now = stackalloc byte[Keys];
        GetKeyboardState(before);
        new Span<byte>(now, Keys).Clear();
        foreach (ushort each in held)
        {
            now[each] = 0x80;
        }
        SetKeyboardState(now);
        MSG asked = new() { Hwnd = window, Message = message, W = key, L = 1 };
        int taken = TranslateMDISysAccel(client, &asked);
        SetKeyboardState(before);
        return taken;
    }

    /// <summary>Which part of a child's frame each point of a line across or down it is on (WM_NCHITTEST), run by run.</summary>
    private static string Hits(nint window, int along, bool across)
    {
        const int PastIcon = 30;
        RECT place;
        GetWindowRect(window, &place);
        List<string> runs = [];
        int length = across ? place.Right - place.Left : place.Bottom - place.Top, from = 0;
        nint before = 0;
        for (int at = 0; at <= length; at++)
        {
            (int x, int y) = across ? (place.Left + at, place.Top + along) : (place.Left + along, place.Top + at);
            nint hit = at == length ? nint.MinValue : SendMessageW(window, NcHitTest, 0, (nint)(uint)((x & 0xFFFF) | (y << 16)));
            if (at > 0 && hit != before)
            {
                runs.Add($"{Told(from)}-{Told(at - 1)}:{before}");
                from = at;
            }
            before = hit;
        }
        return string.Join(' ', runs);

        // What lies past a small one's icon is told from its end, as how long it is, is the screen's.
        string Told(int at) => (StyleOf(window) & Minimized) != 0 && at > PastIcon ? $"<{length - at}" : $"{at}";
    }

    private static void Framed()
    {
        foreach ((string name, uint style, uint extended) in new (string, uint, uint)[]
        {
            ("sizable", Overlapped, 0), ("fixed", Caption | SystemMenu | MinimizeBox | MaximizeBox, 0), ("dialog", Caption | SystemMenu, DialogFrame), ("no boxes", Caption | SystemMenu | SizeFrame, 0), ("small alone", Caption | SystemMenu | SizeFrame | MinimizeBox, 0),
            ("large alone", Caption | SystemMenu | SizeFrame | MaximizeBox, 0), ("no menu", Caption | SizeFrame, 0), ("tool", Overlapped, ToolWindow), ("fixed tool", Caption | SystemMenu, ToolWindow), ("sunken", Caption | SystemMenu, ClientEdge), ("an edge", Border, 0), ("a frame alone", SizeFrame, 0), ("nothing round it", 0, 0),
        })
        {
            Open(style: 1);
            nint made = MadeEx("a", Child | Visible | style, 20, 30, 260, 140, extended);
            Program.Tell($"{name}, stands", $"{Rects(made)} style {Styles(made)}");
            RECT needs = new(0, 0, 100, 50);
            AdjustWindowRectEx(&needs, Child | style, 0, extended | OfMdi);
            Program.Tell($"{name}, needs", needs);
            foreach (int down in new[] { 0, 3, 7, 12, 20, 30 })
            {
                Program.Tell($"{name}, across at {down}", Hits(made, down, across: true));
            }
            Program.Tell($"{name}, across at the foot", Hits(made, 137, across: true));
            Program.Tell($"{name}, down at the left", Hits(made, 2, across: false));
            Program.Tell($"{name}, down at the right", Hits(made, 257, across: false));
            Program.Tell($"{name}, its menu", Commands(made));
            ShowWindow(made, Minimize);
            Program.Tell($"{name}, small", $"{Rects(made)} {Hits(made, 12, across: true)}");
            Program.Tell($"{name}, its menu when small", Commands(made));
            ShowWindow(made, ShowMaximized);
            Program.Tell($"{name}, large", Rects(made));
            Program.Tell($"{name}, its menu when large", Commands(made));
        }
    }

    /// <summary>How the commands of a child's own menu stand: gray, off or neither.</summary>
    private static string Commands(nint window)
    {
        nint menu = GetSystemMenu(window, 0);
        return menu == 0 ? "none" : string.Join(' ', new[] { 0xF120u, 0xF010u, 0xF000u, 0xF020u, 0xF030u, 0xF060u, 0xF040u }.Select(each => $"{each:X}:{(int)GetMenuState(menu, each, 0)}"));
    }
}
