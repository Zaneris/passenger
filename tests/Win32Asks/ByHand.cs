using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Functions Windows Forms does without and programs call by hand: a window's own menu, what the system is, drawing by hand, files as the shell names them,
/// and the clipboard, that on a window station of its own.</summary>
internal static unsafe partial class ByHand
{
    private const uint ByPlace = 0x400, Overlapped = 0x00CF0000, Close = 0xF060;

    [LibraryImport("user32")] private static partial nint GetSystemMenu(nint window, int back);
    [LibraryImport("user32")] private static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")] private static partial uint GetMenuItemID(nint menu, int at);
    [LibraryImport("user32")] private static partial uint GetMenuState(nint menu, uint item, uint how);
    [LibraryImport("user32", SetLastError = true)] private static partial int DeleteMenu(nint menu, uint item, uint how);
    [LibraryImport("user32", SetLastError = true)] private static partial int RemoveMenu(nint menu, uint item, uint how);
    [LibraryImport("user32")] private static partial int EnableMenuItem(nint menu, uint item, uint how);
    [LibraryImport("user32")] private static partial uint CheckMenuItem(nint menu, uint item, uint how);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int AppendMenuW(nint menu, uint kind, nint id, string? text);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int InsertMenuW(nint menu, uint before, uint kind, nint id, string? text);
    [LibraryImport("user32")] private static partial int GetMenuStringW(nint menu, uint item, char* into, int most, uint how);
    [LibraryImport("user32")] private static partial nint CreatePopupMenu();
    [LibraryImport("user32")] private static partial nint GetSubMenu(nint menu, int at);
    [LibraryImport("user32")] private static partial int DestroyMenu(nint menu);
    [LibraryImport("user32")] private static partial int GetScrollRange(nint window, int bar, int* least, int* most);
    [LibraryImport("user32")] private static partial int SetScrollRange(nint window, int bar, int least, int most, int redraw);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int SetDlgItemTextW(nint window, int id, string text);
    [LibraryImport("user32")] private static partial uint GetDlgItemTextW(nint window, int id, char* into, int most);
    [LibraryImport("user32")] private static partial uint MsgWaitForMultipleObjects(uint count, nint* handles, int all, uint milliseconds, uint mask);
    [LibraryImport("user32")] private static partial int InvertRect(nint context, RECT* area);
    [LibraryImport("user32")] private static partial int FillRect(nint context, RECT* area, nint brush);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial int TabbedTextOutW(nint context, int x, int y, string text, int count, int stops, int* places, int from);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial uint GetTabbedTextExtentW(nint context, string text, int count, int stops, int* places);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int GetVersionExW(int* told);
    [LibraryImport("ntdll")] private static partial int RtlGetVersion(int* told);
    [LibraryImport("comctl32")] private static partial int DllGetVersion(int* told);
    [LibraryImport("kernel32")] private static partial int GetSystemTimes(long* idle, long* kernel, long* user);
    [LibraryImport("dwmapi")] private static partial int DwmDefWindowProc(nint window, uint message, nint w, nint l, nint* answer);
    [LibraryImport("gdi32")] private static partial int GetTextFaceW(nint context, int most, char* into);
    [LibraryImport("gdi32")] private static partial nint CreateHatchBrush(int style, uint color);
    [LibraryImport("gdi32")] private static partial int ExcludeClipRect(nint context, int left, int top, int right, int bottom);
    [LibraryImport("gdi32")] private static partial int IntersectClipRect(nint context, int left, int top, int right, int bottom);
    [LibraryImport("gdi32")] private static partial int GdiFlush();
    [LibraryImport("gdi32")] private static partial uint GetFontData(nint context, uint table, uint from, void* into, uint size);
    [LibraryImport("gdi32")] private static partial uint GetPixel(nint context, int x, int y);
    [LibraryImport("gdi32")] private static partial int SetBkMode(nint context, int mode);
    [LibraryImport("gdi32")] private static partial uint SetBkColor(nint context, uint color);
    [LibraryImport("gdi32")] private static partial int EnumFontFamiliesExW(nint context, ushort* described, delegate* unmanaged<byte*, byte*, uint, nint, int> each, nint given, uint none);
    [LibraryImport("gdi32")] private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("kernel32")] private static partial char* GlobalLock(nint memory);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint SHGetFileInfoW(string file, uint attributes, byte* into, uint size, uint what);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] private static partial uint ExtractIconExW(string file, int at, nint* large, nint* small, uint count);

    [LibraryImport("user32", SetLastError = true)] private static partial int OpenClipboard(nint window);
    [LibraryImport("user32", SetLastError = true)] private static partial int CloseClipboard();
    [LibraryImport("user32", SetLastError = true)] private static partial int EmptyClipboard();
    [LibraryImport("user32", SetLastError = true)] private static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("user32", SetLastError = true)] private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32")] private static partial int IsClipboardFormatAvailable(uint format);
    [LibraryImport("user32")] private static partial int CountClipboardFormats();
    [LibraryImport("user32")] private static partial uint EnumClipboardFormats(uint after);
    [LibraryImport("user32")] private static partial nint GetClipboardOwner();
    [LibraryImport("user32")] private static partial uint GetClipboardSequenceNumber();
    [LibraryImport("user32")] private static partial int AddClipboardFormatListener(nint window);
    [LibraryImport("user32")] private static partial int RemoveClipboardFormatListener(nint window);

    public static void Ask()
    {
        using Form form = new() { Text = "By hand", ClientSize = new System.Drawing.Size(200, 100) };
        using Button button = new() { Text = "Words" };
        form.Controls.Add(button);
        form.Show();
        Menus(form.Handle);
        Bars(form.Handle);
        SetWindowLongPtrW(button.Handle, -12, 42);
        char* into = stackalloc char[20];
        Program.Tell("words by a control's number", $"{SetDlgItemTextW(form.Handle, 42, "Others")} {button.Text} {GetDlgItemTextW(form.Handle, 42, into, 5)} {new string(into)} {GetDlgItemTextW(form.Handle, 43, into, 5)}");
        Clicks.Pump();
        uint waited = MsgWaitForMultipleObjects(0, null, 0, 20, 0xFF);
        PostMessageW(form.Handle, 0x400, 0, 0);
        Program.Tell("waited for nothing, and for a message", $"{waited} {MsgWaitForMultipleObjects(0, null, 0, 2000, 0xFF)}");
        nint answer = 5;
        Program.Tell("the desktop's part in a window's messages", $"{DwmDefWindowProc(form.Handle, 0xF, 0, 0, &answer)} {answer}");
        System();
        Drawing();
        Files();
    }

    private static string ItemsOf(nint menu) => $"{GetMenuItemCount(menu)}: {string.Join(' ', Enumerable.Range(0, Math.Max(0, GetMenuItemCount(menu))).Select(at => $"{GetMenuItemID(menu, at):X}/{GetMenuState(menu, (uint)at, ByPlace):X}"))}";

    private static string TextOf(nint menu, uint at)
    {
        char* into = stackalloc char[60];
        return new string(into, 0, GetMenuStringW(menu, at, into, 60, ByPlace));
    }

    private static void Menus(nint window)
    {
        nint menu = GetSystemMenu(window, 0);
        Program.Tell("a window's own menu", ItemsOf(menu));
        Program.Tell("asked for again", $"the same {menu == GetSystemMenu(window, 0)}");
        Program.Tell("closing turned off", $"{EnableMenuItem(menu, Close, 3)} {EnableMenuItem(menu, Close, 3)} {GetMenuState(menu, Close, 0):X}");
        Program.Tell("closing turned on", $"{EnableMenuItem(menu, Close, 0)} {GetMenuState(menu, Close, 0):X}");
        Program.Tell("one there isn't turned off", $"{EnableMenuItem(menu, 0x1234, 3)} {GetMenuState(menu, 0x1234, 0):X}");
        Program.Tell("closing taken away", $"{DeleteMenu(menu, Close, 0)} {DeleteMenu(menu, Close, 0)} {Marshal.GetLastPInvokeError()} {ItemsOf(menu)}");
        Program.Tell("the last taken away by its place", $"{RemoveMenu(menu, (uint)GetMenuItemCount(menu) - 1, ByPlace)} {ItemsOf(menu)}");
        Program.Tell("two of the program's own", $"{AppendMenuW(menu, 0x800, 0, null)} {AppendMenuW(menu, 0, 0x100, "&About…")} {ItemsOf(menu)} {TextOf(menu, (uint)GetMenuItemCount(menu) - 1)}");
        Program.Tell("the system's again", $"{GetSystemMenu(window, 1)} {ItemsOf(GetSystemMenu(window, 0))}");
        nint made = CreatePopupMenu(), within = CreatePopupMenu();
        AppendMenuW(within, 0, 7, "Seven");
        Program.Tell("a menu made", $"{InsertMenuW(made, 0, ByPlace, 5, "Five")} {InsertMenuW(made, 0, ByPlace, 4, "Four")} {InsertMenuW(made, 5, 0, 6, "Six")} {AppendMenuW(made, 0x10, within, "More")} {ItemsOf(made)} {TextOf(made, 0)}");
        Program.Tell("one within it", $"{GetSubMenu(made, 3) == within} {GetSubMenu(made, 0)}");
        Program.Tell("one marked", $"{CheckMenuItem(made, 5, 8)} {CheckMenuItem(made, 5, 0)} {CheckMenuItem(made, 99, 8):X}");
        Program.Tell("ended", $"{DestroyMenu(made)} {DestroyMenu(made)} {DestroyMenu(within)} {GetMenuItemCount(made)}");
    }

    private static void Bars(nint window)
    {
        int least = -1, most = -1;
        Program.Tell("a bar's range", $"{SetScrollRange(window, 1, 3, 70, 0)} {GetScrollRange(window, 1, &least, &most)} {least} {most}");
        Program.Tell("of a window there isn't", $"{GetScrollRange(5, 1, &least, &most)}");
    }

    private static void System()
    {
        const int Size = 276, WithMore = 284;
        int* told = stackalloc int[80];
        told[0] = Size;
        Program.Tell("which Windows", $"{GetVersionExW(told)} {told[1]}.{told[2]}.{told[3]} {told[4]} '{new string((char*)(told + 5))}'");
        told[0] = WithMore;
        Program.Tell("which Windows, told more", $"{GetVersionExW(told)} {((ushort*)told)[138]} {((ushort*)told)[139]} {((byte*)told)[282]}");
        told[0] = 7;
        Program.Tell("which Windows, asked wrongly", $"{GetVersionExW(told)} {Marshal.GetLastPInvokeError()}");
        int major = told[1], minor = told[2], build = told[3];
        foreach (int size in new[] { Size, WithMore, 7, 0 })
        {
            new Span<int>(told, 80).Fill(-1);
            told[0] = size;
            Program.Tell($"which Windows by ntdll, asked with a size of {size}", $"{RtlGetVersion(told)}, {((told[1], told[2], told[3]) == (major, minor, build) ? "the same" : "another")} {told[4]}, its service pack {(int)((char*)told)[10]}, more {((byte*)told)[276]} {((byte*)told)[282]}, size {told[0]}");
        }
        told[0] = 20;
        Program.Tell("which controls", $"{DllGetVersion(told)} {told[1]}.{told[2]} {told[4]}");
        long idle, kernel, user;
        Program.Tell("the processors' time", $"{GetSystemTimes(&idle, &kernel, &user)} {idle > 0} {kernel >= idle} {user > 0}");
    }

    private static void Drawing()
    {
        using Bitmap bitmap = new(64, 64, global::System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.White);
        nint context = graphics.GetHdc();
        using Font font = new("Segoe UI", 9);
        nint held = font.ToHfont(), before = SelectObject(context, held);
        char* face = stackalloc char[40];
        Program.Tell("a font's name", $"{GetTextFaceW(context, 40, face)} {new string(face)} {GetTextFaceW(context, 0, null)} {GetTextFaceW(context, 4, face)} {new string(face)}");
        Program.Tell("a table a font hasn't", $"{GetFontData(context, 0x58585858, 0, null, 0):X}");
        int* stops = stackalloc int[2] { 30, 50 };
        string Of(uint size) => $"{size & 0xFFFF}x{size >> 16}";
        Program.Tell("a text with tabs", $"{Of(GetTabbedTextExtentW(context, "a\tb\tc", 5, 0, null))} {Of(GetTabbedTextExtentW(context, "a\tb\tc", 5, 1, stops))} {Of(GetTabbedTextExtentW(context, "a\tb\tc", 5, 2, stops))} {Of(GetTabbedTextExtentW(context, "", 0, 0, null))}");
        Program.Tell("a text with tabs, drawn", $"{Of((uint)TabbedTextOutW(context, 0, 40, "a\tb", 3, 2, stops, 0))} {Of((uint)TabbedTextOutW(context, 5, 40, "a\tb", 3, 2, stops, 0))}");
        nint white = CreateSolidBrush(0xFFFFFF);
        RECT area = new(0, 0, 64, 64);
        FillRect(context, &area, white);
        DeleteObject(white);
        area = new(2, 2, 6, 6);
        InvertRect(context, &area);
        Program.Tell("turned about", $"{GetPixel(context, 1, 1):X} {GetPixel(context, 2, 2):X} {GetPixel(context, 5, 5):X} {GetPixel(context, 6, 6):X}");
        SetBkColor(context, 0xFFFFFF);
        for (int style = 0; style < 6; style++)
        {
            nint brush = CreateHatchBrush(style, 0x0000FF);
            RECT tile = new(16, 16, 32, 32);
            FillRect(context, &tile, brush);
            Program.Tell($"a hatch of style {style}", string.Join('/', Enumerable.Range(16, 8).Select(y => string.Concat(Enumerable.Range(16, 8).Select(x => GetPixel(context, x, y) == 0xFF ? '#' : '.')))));
            DeleteObject(brush);
        }
        RECT box;
        Program.Tell("a hole in what is drawn on", $"{IntersectClipRect(context, 0, 0, 40, 40)} {ExcludeClipRect(context, 10, 10, 20, 20)} {GetClipBox(context, &box)} {box} {ExcludeClipRect(context, 0, 0, 40, 30)} {GetClipBox(context, &box)} {box} {ExcludeClipRect(context, 0, 0, 40, 40)}");
        Program.Tell("drawn at once", $"{GdiFlush()}");
        SelectObject(context, before);
        DeleteObject(held);
        ushort* described = stackalloc ushort[46];
        new Span<ushort>(described, 46).Clear();
        ((byte*)described)[23] = 1;
        "Arial".CopyTo(new Span<char>(described + 14, 32));
        styles.Clear();
        Program.Tell("the styles of a family", $"{EnumFontFamiliesExW(context, described, &Style, 7, 0)} {string.Join(' ', styles.Distinct().Order(StringComparer.Ordinal))}");
        "No such family".CopyTo(new Span<char>(described + 14, 32));
        styles.Clear();
        Program.Tell("the styles of one there isn't", $"{EnumFontFamiliesExW(context, described, &Style, 7, 0)} {styles.Count}");
        described[14] = 0;
        styles.Clear();
        Program.Tell("every family", $"{EnumFontFamiliesExW(context, described, &Style, 7, 0)} {styles.Count > 20}");
        styles.Clear();
        Program.Tell("ended after one", $"{EnumFontFamiliesExW(context, described, &Style, 0, 0)} {styles.Count}");
        graphics.ReleaseHdc(context);
    }

    private static readonly List<string> styles = [];

    [UnmanagedCallersOnly]
    private static int Style(byte* described, byte* metrics, uint kind, nint given)
    {
        styles.Add($"{new string((char*)(described + 28))}/{((int*)described)[4]}/{described[20]}/{kind}");
        return (int)given;
    }

    private static void Files()
    {
        const uint Icon = 0x100, Name = 0x200, Kind = 0x400, Small = 1, ByLooks = 0x10, Folder = 0x10, Normal = 0x80;
        const int Whole = 696, NameAt = 16, KindAt = 536;
        string at = Directory.CreateTempSubdirectory("byhand-").FullName;
        byte* into = stackalloc byte[Whole];
        string Of(string file, uint attributes, uint what)
        {
            new Span<byte>(into, Whole).Clear();
            nint told = SHGetFileInfoW(file, attributes, into, Whole, what);
            return $"{told} icon {*(nint*)into != 0} '{new string((char*)(into + NameAt))}' '{new string((char*)(into + KindAt))}'";
        }
        File.WriteAllText(Path.Combine(at, "a file.txt"), "words");
        Program.Tell("a file", Of(Path.Combine(at, "a file.txt"), 0, Icon | Name | Kind | Small));
        Program.Tell("a file there isn't", Of(Path.Combine(at, "none.txt"), 0, Icon | Name | Kind));
        Program.Tell("one by its looks", Of("none.txt", Normal, Icon | Name | Kind | ByLooks));
        Program.Tell("one of no known kind", Of("none.qqq", Normal, Kind | ByLooks));
        Program.Tell("one with no ending", Of("none", Normal, Kind | ByLooks));
        Program.Tell("a folder by its looks", Of("folder", Folder, Icon | Name | Kind | ByLooks));
        Program.Tell("a folder", Of(at, 0, Kind));
        Program.Tell("icons in a file that has none", $"{ExtractIconExW(Path.Combine(at, "a file.txt"), -1, null, null, 0)}");
        Directory.Delete(at, recursive: true);
    }

    private static readonly List<uint> Heard = [];

    [UnmanagedCallersOnly]
    private static nint Proc(nint window, uint message, nint w, nint l)
    {
        if (message is >= 0x305 and <= 0x31D)
        {
            Heard.Add(message);
        }
        return DefWindowProcW(window, message, w, l);
    }

    public static void AskClips() => Typing.Apart(Clips);

    private static nint Memory(string text)
    {
        nint made = Marshal.AllocHGlobal((text.Length + 1) * 2);
        text.CopyTo(new Span<char>((void*)made, text.Length));
        ((char*)made)[text.Length] = '\0';
        return made;
    }

    private static string Kinds()
    {
        List<uint> kinds = [];
        for (uint kind = EnumClipboardFormats(0); kind != 0; kind = EnumClipboardFormats(kind))
        {
            kinds.Add(kind);
        }
        return $"{CountClipboardFormats()}: {string.Join(' ', kinds)}";
    }

    private static void Clips()
    {
        const uint Text = 1, Wide = 13;
        fixed (char* name = "ByHand")
        {
            WNDCLASSW described = new() { Proc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Proc, Name = name };
            RegisterClassW(&described);
        }
        nint window = CreateWindowExW(0, "ByHand", "By hand", Overlapped, 0, 0, 100, 100, 0, 0, 0, 0);
        Program.Tell("heard of from now on", $"{AddClipboardFormatListener(window)}");
        Program.Tell("emptied unopened", $"{EmptyClipboard()} {Marshal.GetLastPInvokeError()}");
        Program.Tell("put on unopened", $"{SetClipboardData(Wide, Memory("x"))} {Marshal.GetLastPInvokeError()}");
        Program.Tell("read unopened", $"{GetClipboardData(Wide)} {Marshal.GetLastPInvokeError()}");
        Program.Tell("closed unopened", $"{CloseClipboard()} {Marshal.GetLastPInvokeError()}");
        uint before = GetClipboardSequenceNumber();
        Program.Tell("opened", $"{OpenClipboard(window)} {OpenClipboard(window)}");
        Program.Tell("emptied", $"{EmptyClipboard()} {Kinds()} {GetClipboardOwner() == window}");
        nint words = Memory("Grüße");
        Program.Tell("words put on", $"{SetClipboardData(Wide, words) == words} {Kinds()}");
        nint there = GetClipboardData(Wide);
        Program.Tell("read back", $"{(there == 0 ? "nothing" : new string((char*)there))}");
        Program.Tell("closed", $"{CloseClipboard()} {CloseClipboard()} {GetClipboardSequenceNumber() != before}");
        Clicks.Pump();
        Program.Tell("the window heard", string.Join(' ', Heard.Select(each => $"{each:X}")));
        Program.Tell("there is", $"{IsClipboardFormatAvailable(Wide)} {IsClipboardFormatAvailable(Text)} {IsClipboardFormatAvailable(2)}");
        OpenClipboard(0);
        Program.Tell("what there is", Kinds());
        there = GetClipboardData(Text);
        Program.Tell("in letters of one byte", there == 0 ? "nothing" : Convert.ToHexString(new ReadOnlySpan<byte>((void*)there, 6)));
        CloseClipboard();
        Program.Tell("as Windows Forms reads it", Clipboard.GetText());
        Clipboard.SetText("by Windows Forms");
        OpenClipboard(window);
        there = GetClipboardData(Wide);
        Program.Tell("what Windows Forms put on", there == 0 ? "nothing" : new string(GlobalLock(there)));
        CloseClipboard();
        Program.Tell("heard of no more", $"{RemoveClipboardFormatListener(window)} {RemoveClipboardFormatListener(window)}");
        DestroyWindow(window);
    }
}
