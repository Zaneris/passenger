using System.Drawing.Printing;
using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Choosers;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The dialogs for printing and for a page's paper and margins: what stands in them under each flag, what a person may put in, and what the program is given.
/// They are asked with the printer that makes a PDF, and nothing is printed: the machine's default is never named, only that one is given.</summary>
internal static unsafe class Setups
{
    private const uint GetCheck = 0xF0, GetCount = 0x146, GetCurSel = 0x147, SetCurSel = 0x14E, GetItemData = 0x150, SelectionChanged = 1, Command = 0x111;
    private const int OkId = 1, CancelId = 2;

    /// <summary>Flags of the dialog for printing (PD_).</summary>
    private const uint Selection = 0x1, PageNumbers = 0x2, NoSelection = 0x4, NoPageNumbers = 0x8, Collate = 0x10, ToFile = 0x20, Context = 0x100, Default = 0x400, Help = 0x800, PrintHook = 0x1000, ModeCopies = 0x40000, NoFile = 0x80000, HidesFile = 0x100000;

    /// <summary>Flags of the dialog for a page (PSD_).</summary>
    private const uint Least = 0x1, Margins = 0x2, Inches = 0x4, Millimeters = 0x8, NoMargins = 0x10, NoPrinter = 0x20, NoOrientation = 0x100, NoPaper = 0x200, PageHook = 0x2000;

    /// <summary>The parts of the dialog for printing: every page, what is selected, some pages from one to another, how many copies, collated, to a file.</summary>
    private const int All = 0x420, Selected = 0x421, Some = 0x422, From = 0x480, To = 0x481, Copies = 0x482, Collates = 0x411, IntoFile = 0x410;

    /// <summary>The parts of the dialog for a page: its paper, upright or on its side, and its margins.</summary>
    private const int Papers = 0x471, Upright = 0x420, Sideways = 0x421, Left = 0x483, Top = 0x484, Right = 0x485, Bottom = 0x486;

    [StructLayout(LayoutKind.Sequential)]
    private struct PRINTDLGW
    {
        public uint Size;
        public nint Owner, Mode, Names, Context;
        public uint Flags;
        public ushort From, To, Least, Most, Copies;
        public nint Instance, Data, Hook, SetupHook;
        public char* Template, SetupTemplate;
        public nint PrintTemplate, OwnSetupTemplate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAGESETUPDLGW
    {
        public uint Size;
        public nint Owner, Mode, Names;
        public uint Flags;
        public int Width, Height;
        public RECT Least, Margins;
        public nint Instance, Data, Hook, PaintHook;
        public char* Template;
        public nint OwnTemplate;
    }

    [DllImport("comdlg32")]
    private static extern int PrintDlgW(PRINTDLGW* asked);

    [DllImport("comdlg32")]
    private static extern int PageSetupDlgW(PAGESETUPDLGW* asked);

    [DllImport("kernel32")]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32")]
    private static extern int GlobalUnlock(nint memory);

    [DllImport("gdi32")]
    private static extern int DeleteDC(nint context);

    /// <summary>What a mode and names in memory say, but for a printer's name.</summary>
    private static string Said(nint mode, nint names)
    {
        if (mode == 0 || names == 0)
        {
            return $"mode {(mode == 0 ? "none" : "given")} names {(names == 0 ? "none" : "given")}";
        }
        byte* at = (byte*)GlobalLock(mode);
        ushort* words = (ushort*)GlobalLock(names);
        string said = $"mode turned {*(short*)(at + 76)} paper {*(short*)(at + 78)} copies {*(short*)(at + 86)} collate {*(short*)(at + 100)}, names driver \"{new string((char*)words + words[0])}\" same {new string((char*)words + words[1]) is Prints.Pdf or "Print to PDF"} output \"{new string((char*)words + words[2])}\" default {words[3]}";
        GlobalUnlock(mode);
        GlobalUnlock(names);
        return said;
    }

    private static string Check(nint dialog, int id) => SendDlgItemMessageW(dialog, id, GetCheck, 0, 0).ToString(CultureInfo.InvariantCulture);

    /// <summary>The parts a program's hook may look for: what a person chooses or types in, by the numbers Microsoft's own header names them by.</summary>
    private static string Known(nint dialog)
    {
        int[] known = [OkId, CancelId, 0x40E, IntoFile, Collates, All, Selected, Some, 0x473, From, To, Copies, Papers, Left, Top, Right, Bottom];
        return string.Join(' ', Parts(dialog).Split(' ').Where(part => known.Contains(int.Parse(part.Split(':')[0], CultureInfo.InvariantCulture))));
    }

    private static string Shows(nint dialog) => $"all {Check(dialog, All)} selected {Check(dialog, Selected)} some {Check(dialog, Some)} from \"{Text(dialog, From)}\" to \"{Text(dialog, To)}\" copies \"{Text(dialog, Copies)}\" collates {Check(dialog, Collates)} to a file {Check(dialog, IntoFile)}";

    private static PrinterSettings Pdf(short copies = 1) => new() { PrinterName = Prints.Pdf, Copies = copies };

    private static void Print(string name, uint flags, Action<nint> look, ushort from = 1, ushort to = 1, ushort least = 1, ushort most = 9, ushort copies = 1, short modeCopies = 1)
    {
        PrinterSettings settings = Pdf(modeCopies);
        PRINTDLGW asked = new()
        {
            Size = (uint)sizeof(PRINTDLGW), Owner = Owner, Mode = settings.GetHdevmode(), Names = settings.GetHdevnames(), Flags = flags | PrintHook, From = from, To = to, Least = least, Most = most, Copies = copies, Hook = Hook,
        };
        Asks(&asked);
        nint at = (nint)(&asked);
        int answer = During(() => PrintDlgW((PRINTDLGW*)at), look);
        Program.Tell(name, $"answers {answer} error {CommDlgExtendedError():X} flags {asked.Flags:X} from {asked.From} to {asked.To} copies {asked.Copies} context {asked.Context != 0} {Said(asked.Mode, asked.Names)}");
        Program.Tell($"{name}, heard", string.Join(' ', [.. Heard, .. Boxed]));
        if (asked.Context != 0)
        {
            DeleteDC(asked.Context);
        }
    }

    private static string Page(nint dialog) => $"upright {Check(dialog, Upright)} sideways {Check(dialog, Sideways)} margins \"{Text(dialog, Left)}\" \"{Text(dialog, Top)}\" \"{Text(dialog, Right)}\" \"{Text(dialog, Bottom)}\"";

    private static void Setup(string name, uint flags, Action<nint> look, RECT margins = default, RECT least = default, bool sideways = false)
    {
        PrinterSettings settings = Pdf();
        settings.DefaultPageSettings.PaperSize = settings.PaperSizes.Cast<PaperSize>().First(size => size.RawKind == 9);
        settings.DefaultPageSettings.Landscape = sideways;
        PAGESETUPDLGW asked = new() { Size = (uint)sizeof(PAGESETUPDLGW), Owner = Owner, Mode = settings.GetHdevmode(settings.DefaultPageSettings), Names = settings.GetHdevnames(), Flags = flags | PageHook, Margins = margins, Least = least, Hook = Hook };
        Asks(&asked);
        nint at = (nint)(&asked);
        int answer = During(() => PageSetupDlgW((PAGESETUPDLGW*)at), look);
        Program.Tell(name, $"answers {answer} error {CommDlgExtendedError():X} flags {asked.Flags:X} paper {asked.Width}x{asked.Height} margins {Of(asked.Margins)} least {Of(asked.Least)} {Said(asked.Mode, asked.Names)}");
        Program.Tell($"{name}, heard", string.Join(' ', [.. Heard, .. Boxed]));
    }

    /// <summary>What both dialogs look like, their client areas alone, for a person to look at.</summary>
    public static void Pictures(string into, bool dark)
    {
        string mode = dark ? "-dark" : string.Empty;
        using Form form = OwnedByForm();
        Print("print", Help | Collate, dialog => Shot(dialog, Path.Combine(into, $"setup-print{mode}.png")), to: 9);
        Setup("page", Margins | Millimeters | Help, dialog => Shot(dialog, Path.Combine(into, $"setup-page{mode}.png")), new RECT(2000, 2500, 2000, 2000));
    }

    private static string Of(RECT area) => $"{area.Left},{area.Top},{area.Right},{area.Bottom}";

    private static void Agree(string name, nint dialog)
    {
        Press(dialog, OkId);
        if (IsUp(dialog))
        {
            Program.Tell($"{name}, still up", GetDlgItem(dialog, Papers) != 0 && GetDlgItem(dialog, Left) != 0 ? Page(dialog) : Shows(dialog));
            Press(dialog, CancelId);
        }
    }

    public static void Ask()
    {
        // Where Windows was asked, people measure in inches.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        WindowForOwner();
        foreach ((string name, uint flags) in new[]
        {
            ("no flag", 0u), ("a selection", Selection), ("some pages", PageNumbers), ("no selection", NoSelection), ("no pages", NoPageNumbers), ("neither", NoSelection | NoPageNumbers), ("collated", Collate), ("to a file", ToFile), ("no file", NoFile),
            ("file hidden", HidesFile), ("help", Help), ("the mode's copies", ModeCopies), ("a context", Context),
        })
        {
            Print(name, flags, dialog =>
            {
                Program.Tell($"{name}, parts", Known(dialog));
                Program.Tell($"{name}, shows", Shows(dialog));
                Agree(name, dialog);
            }, from: 2, to: 4);
        }
        Print("left", Collate, dialog => { Write(dialog, Copies, "5"); Press(dialog, CancelId); });
        Print("copies typed", 0, dialog => { Write(dialog, Copies, "5"); Agree("copies typed", dialog); });
        Print("copies of the mode's", 0, dialog => { Program.Tell("copies of the mode's, shows", Shows(dialog)); Agree("copies of the mode's", dialog); }, copies: 2, modeCopies: 4);
        Print("the mode's copies typed", ModeCopies, dialog => { Write(dialog, Copies, "5"); Agree("the mode's copies typed", dialog); });
        foreach (string typed in new[] { "0", "", "9999", "32767", "40000" })
        {
            Print($"copies \"{typed}\"", 0, dialog => { Write(dialog, Copies, typed); Program.Tell($"copies \"{typed}\", shows", Shows(dialog)); Agree($"copies \"{typed}\"", dialog); });
        }
        foreach ((string from, string to) in new[] { ("2", "4"), ("3", "3"), ("4", "2"), ("0", "4"), ("2", "10"), ("", "4"), ("2", ""), ("", "") })
        {
            string name = $"pages \"{from}\" to \"{to}\"";
            Print(name, 0, dialog => { Write(dialog, From, from); Write(dialog, To, to); Program.Tell($"{name}, shows", Shows(dialog)); Press(dialog, Some); Agree(name, dialog); });
        }
        Print("a page typed", 0, dialog => { Write(dialog, From, "3"); Program.Tell("once a page is typed", Shows(dialog)); Agree("a page typed", dialog); });
        Print("pages chosen", 0, dialog => { Press(dialog, Some); Program.Tell("once pages are chosen", $"{Shows(dialog)} keys {(nint)GetDlgItem(dialog, From) == GetFocus()}"); Press(dialog, CancelId); });
        Print("to a file ticked", 0, dialog => { Press(dialog, IntoFile); Agree("to a file ticked", dialog); });
        Print("collated ticked", 0, dialog => { Write(dialog, Copies, "2"); Press(dialog, Collates); Agree("collated ticked", dialog); });
        Print("pages the wrong way round", PageNumbers, dialog => { Program.Tell("pages the wrong way round, shows", Shows(dialog)); Agree("pages the wrong way round", dialog); }, from: 5, to: 3);
        Print("a page past the last", PageNumbers, dialog => { Program.Tell("a page past the last, shows", Shows(dialog)); Agree("a page past the last", dialog); }, from: 5, to: 30);
        Print("one page at all", 0, dialog => { Program.Tell("one page at all, parts", Known(dialog)); Agree("one page at all", dialog); }, least: 1, most: 1);
        Refused();
        Pages();
        DestroyWindow(Owner);
    }

    /// <summary>What is answered without a dialog.</summary>
    private static void Refused()
    {
        PRINTDLGW asked = new() { Size = (uint)sizeof(PRINTDLGW), Flags = Default };
        Program.Tell("the default printer", $"{PrintDlgW(&asked) != 0} error {CommDlgExtendedError():X} mode {asked.Mode != 0} names {asked.Names != 0} default {(asked.Names == 0 ? -1 : ((ushort*)GlobalLock(asked.Names))[3])}");
        Program.Tell("the default printer with a mode", $"{PrintDlgW(&asked)} error {CommDlgExtendedError():X}");
        asked = new() { Size = 8 };
        Program.Tell("printing of the wrong size", $"{PrintDlgW(&asked)} error {CommDlgExtendedError():X}");
        asked = new() { Size = (uint)sizeof(PRINTDLGW), Flags = PrintHook };
        Program.Tell("printing with no hook", $"{PrintDlgW(&asked)} error {CommDlgExtendedError():X}");
        PAGESETUPDLGW page = new() { Size = 8 };
        Program.Tell("a page of the wrong size", $"{PageSetupDlgW(&page)} error {CommDlgExtendedError():X}");
        page = new() { Size = (uint)sizeof(PAGESETUPDLGW), Flags = PageHook };
        Program.Tell("a page with no hook", $"{PageSetupDlgW(&page)} error {CommDlgExtendedError():X}");
        page = new() { Size = (uint)sizeof(PAGESETUPDLGW), Flags = Default };
        Program.Tell("the default page", $"{PageSetupDlgW(&page) != 0} error {CommDlgExtendedError():X} mode {page.Mode != 0} names {page.Names != 0}");
        page = new() { Size = (uint)sizeof(PAGESETUPDLGW), Flags = Margins | Least | Millimeters, Margins = new RECT { Left = 100, Top = 100, Right = 100, Bottom = 100 }, Least = new RECT { Left = 200, Top = 200, Right = 200, Bottom = 200 } };
        Program.Tell("margins under the least", $"{PageSetupDlgW(&page)} error {CommDlgExtendedError():X}");
    }

    private static void Pages()
    {
        RECT four = new() { Left = 1000, Top = 1500, Right = 2000, Bottom = 2500 };
        foreach ((string name, uint flags) in new[]
        {
            ("a page", 0u), ("a page in millimeters", Millimeters), ("a page in inches", Inches), ("a page's margins in millimeters", Margins | Millimeters), ("a page's margins in inches", Margins | Inches), ("a page with no margins", NoMargins), ("a page with no paper", NoPaper),
            ("a page that lies as it does", NoOrientation), ("a page with no printer", NoPrinter), ("a page with help", Help),
        })
        {
            Setup(name, flags, dialog =>
            {
                Program.Tell($"{name}, parts", Known(dialog));
                Program.Tell($"{name}, shows", Page(dialog));
                Agree(name, dialog);
            }, four);
        }
        Setup("a page left", Margins | Millimeters, dialog => { Write(dialog, Left, "33"); Press(dialog, CancelId); }, four);
        Setup("a page turned", Margins | Millimeters, dialog =>
        {
            Press(dialog, Sideways);
            Program.Tell("once a page is turned", Page(dialog));
            Press(dialog, Upright);
            Program.Tell("once it is turned back", Page(dialog));
            Press(dialog, Sideways);
            Agree("a page turned", dialog);
        }, four);
        Setup("a page on its side", Margins | Millimeters, dialog => { Program.Tell("a page on its side, shows", Page(dialog)); Agree("a page on its side", dialog); }, four, sideways: true);
        Setup("another paper", Margins | Millimeters, dialog =>
        {
            int rows = (int)SendDlgItemMessageW(dialog, Papers, GetCount, 0, 0);
            int letter = Enumerable.Range(0, rows).FirstOrDefault(row => SendDlgItemMessageW(dialog, Papers, GetItemData, row, 0) == 1, -1);
            Program.Tell("Letter is told by its number", letter >= 0);
            SendDlgItemMessageW(dialog, Papers, SetCurSel, letter, 0);
            SendMessageW(dialog, Command, (nint)((SelectionChanged << 16) | Papers), GetDlgItem(dialog, Papers));
            Agree("another paper", dialog);
        }, four);
        foreach (string typed in new[] { "12", "12.5", "12.345", "0", "", "-5", "abc", "12 mm", "150", "205", "300" })
        {
            Setup($"a margin \"{typed}\"", Margins | Millimeters, dialog => { Write(dialog, Left, typed); Program.Tell($"a margin \"{typed}\", shows", Page(dialog)); Agree($"a margin \"{typed}\"", dialog); }, four);
        }
        Setup("a margin under the least", Margins | Millimeters | Least, dialog => { Write(dialog, Left, "3"); Agree("a margin under the least", dialog); }, four, new RECT { Left = 700, Top = 700, Right = 700, Bottom = 700 });
        Setup("a margin in inches", Margins | Inches, dialog => { Write(dialog, Left, "1.255"); Agree("a margin in inches", dialog); }, four);
    }
}
