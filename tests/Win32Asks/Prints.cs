using System.Drawing.Printing;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>Printing as Windows Forms does it: what a printer says of itself and its paper, what a page is given and in what order, and what comes of a
/// printer that isn't there. Only the printer that makes a PDF is asked, by its name, and into a file: never the machine's default, which may be real.</summary>
internal static unsafe class Prints
{
    internal const string Pdf = "Microsoft Print to PDF";

    private const int Letter = 1, A4 = 9;

    /// <summary>The page being asked about now, from 1.</summary>
    private static int asked;

    [DllImport("gdi32")]
    private static extern int GetDeviceCaps(nint context, int index);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode)]
    private static extern int DeviceCapabilitiesW(string device, string? port, ushort what, nint into, nint mode);

    [DllImport("kernel32")]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32")]
    private static extern int GlobalUnlock(nint memory);

    [DllImport("kernel32")]
    private static extern nint GlobalFree(nint memory);

    private static string Of(RectangleF area) => FormattableString.Invariant($"{area.X:0.##},{area.Y:0.##},{area.Width:0.##},{area.Height:0.##}");

    private static string Of(PageSettings page) => FormattableString.Invariant($"bounds {Of(page.Bounds)} paper {page.PaperSize.RawKind} {page.PaperSize.Width}x{page.PaperSize.Height} margins {page.Margins.Left},{page.Margins.Right},{page.Margins.Top},{page.Margins.Bottom} landscape {page.Landscape} color {page.Color} ")
        + FormattableString.Invariant($"printable {Of(page.PrintableArea)} hard {page.HardMarginX:0.##},{page.HardMarginY:0.##} resolution {page.PrinterResolution.Kind} {page.PrinterResolution.X}x{page.PrinterResolution.Y} source {page.PaperSource.Kind}");

    private static PrinterSettings On(string printer, int paper = A4)
    {
        PrinterSettings settings = new() { PrinterName = printer };
        if (settings.IsValid && settings.PaperSizes.Cast<PaperSize>().FirstOrDefault(size => size.RawKind == paper) is { } found)
        {
            settings.DefaultPageSettings.PaperSize = found;
        }
        return settings;
    }

    private static string Thrown(Action does)
    {
        try
        {
            does();
            return "nothing";
        }
        catch (Exception e) when (e is InvalidPrinterException or System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException)
        {
            return $"{e.GetType().Name}{(e is System.ComponentModel.Win32Exception { NativeErrorCode: var code } ? $" {code}" : string.Empty)}";
        }
    }

    public static void Ask()
    {
        PrinterSettings settings = On(Pdf);
        Program.Tell("is it a printer", $"valid {settings.IsValid} plotter {settings.IsPlotter} duplex {settings.CanDuplex} color {settings.SupportsColor} copies {settings.MaximumCopies} of {settings.Copies} collate {settings.Collate} landscape turns {settings.LandscapeAngle}");
        Program.Tell("its pages asked", $"{settings.PrintRange} {settings.FromPage}-{settings.ToPage} within {settings.MinimumPage}-{settings.MaximumPage} duplex {settings.Duplex} to a file {settings.PrintToFile}");
        Program.Tell("its papers", string.Join(' ', settings.PaperSizes.Cast<PaperSize>().Select(size => $"{size.RawKind}:{size.Kind}:{size.Width}x{size.Height}")));
        Program.Tell("its trays", string.Join(' ', settings.PaperSources.Cast<PaperSource>().Select(source => $"{source.RawKind}:{source.Kind}")));
        Program.Tell("its resolutions", string.Join(' ', settings.PrinterResolutions.Cast<PrinterResolution>().Select(one => $"{one.Kind}:{one.X}x{one.Y}")));
        Program.Tell("its page", Of(settings.DefaultPageSettings));
        PageSettings turned = (PageSettings)settings.DefaultPageSettings.Clone();
        turned.Landscape = true;
        Program.Tell("its page on its side", Of(turned));
        Program.Tell("takes pictures as they are", $"{settings.IsDirectPrintingSupported(System.Drawing.Imaging.ImageFormat.Jpeg)} {settings.IsDirectPrintingSupported(System.Drawing.Imaging.ImageFormat.Png)}");
        Program.Tell("is listed", PrinterSettings.InstalledPrinters.Cast<string>().Contains(Pdf));
        foreach ((string name, int what) in new[] { ("fields", 1), ("papers", 2), ("sizes", 3), ("bins", 6), ("duplex", 7), ("a mode's size", 8), ("resolutions", 13), ("orientation", 17), ("copies", 18), ("collate", 22), ("color", 32), ("one that is none", 999) })
        {
            Program.Tell($"can {name}", DeviceCapabilitiesW(Pdf, null, (ushort)what, 0, 0));
        }
        Modes(settings);
        PrinterSettings none = On("No such printer");
        Program.Tell("one that isn't there", $"valid {none.IsValid} default {none.IsDefaultPrinter}");
        Program.Tell("its page's bounds when it isn't there", Thrown(() => _ = none.DefaultPageSettings.Bounds));
        Program.Tell("its papers when it isn't there", Thrown(() => _ = none.PaperSizes.Count));
        Program.Tell("printing on one that isn't there", Thrown(() => new PrintDocument { PrinterSettings = none, PrintController = new StandardPrintController() }.Print()));
        string folder = Directory.CreateTempSubdirectory("asks-print-").FullName;
        Printed("a page", Document(folder, "one.pdf"), 1);
        Printed("three pages", Document(folder, "three.pdf"), 3);
        PrintDocument aside = Document(folder, "aside.pdf");
        aside.DefaultPageSettings.Landscape = true;
        Printed("a page on its side", aside, 1);
        PrintDocument within = Document(folder, "within.pdf");
        within.OriginAtMargins = true;
        within.DefaultPageSettings.Margins = new Margins(50, 60, 70, 80);
        Printed("drawn from its margins", within, 1);
        Printed("on Letter", Document(folder, "letter.pdf", Letter), 1);
        PrintDocument mixed = Document(folder, "mixed.pdf");
        mixed.QueryPageSettings += (_, page) => page.PageSettings.Landscape = asked == 2;
        Printed("its second page on its side", mixed, 2);
        PrintDocument left = Document(folder, "left.pdf");
        left.BeginPrint += (_, begun) => begun.Cancel = true;
        Printed("left before it begins", left, 1);
        PrintDocument leftAtPage = Document(folder, "left-page.pdf");
        leftAtPage.PrintPage += (_, page) => page.Cancel = true;
        Printed("left at its page", leftAtPage, 2);
        PrintDocument broken = Document(folder, "broken.pdf");
        broken.PrintPage += (_, _) => throw new InvalidOperationException("broken off");
        Program.Tell("broken off by its page", Thrown(broken.Print));
        File.WriteAllText(Path.Combine(folder, "there.pdf"), "there before");
        Printed("over a file that is there", Document(folder, "there.pdf"), 1);
        foreach (string file in new[] { "one.pdf", "three.pdf", "aside.pdf", "mixed.pdf", "there.pdf", "left.pdf", "left-page.pdf", "broken.pdf" })
        {
            string path = Path.Combine(folder, file);
            Program.Tell($"{file} is", File.Exists(path) ? $"{(Settled(path).StartsWith("%PDF-", StringComparison.Ordinal) ? "a PDF" : "no PDF")}, {(new FileInfo(path).Length == 0 ? "empty" : "written")}" : "not there");
        }
        PrintDocument seen = Document(folder, "seen.pdf");
        PreviewPrintController preview = new() { UseAntiAlias = true };
        seen.PrintController = preview;
        Printed("seen before", seen, 2);
        PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
        Program.Tell("pages seen before", $"{pages.Length}: {string.Join(' ', pages.Select(page => $"{page.PhysicalSize.Width}x{page.PhysicalSize.Height}"))}");
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>The first letters of a file, once the printer that writes it apart from the program has let go of it.</summary>
    private static string Settled(string path)
    {
        const int Tries = 50, Often = 100;
        for (int i = 0; i < Tries; i++)
        {
            try
            {
                using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.None);
                byte[] first = new byte[5];
                return System.Text.Encoding.Latin1.GetString(first, 0, file.Read(first));
            }
            catch (IOException)
            {
                Thread.Sleep(Often);
            }
        }
        return "held";
    }

    private static PrintDocument Document(string folder, string file, int paper = A4)
    {
        PrintDocument document = new() { DocumentName = file, PrinterSettings = On(Pdf, paper), PrintController = new StandardPrintController() };
        (document.PrinterSettings.PrintToFile, document.PrinterSettings.PrintFileName) = (true, Path.Combine(folder, file));
        document.DefaultPageSettings = (PageSettings)document.PrinterSettings.DefaultPageSettings.Clone();
        return document;
    }

    /// <summary>Prints so many pages, each with a line and a word, and tells what is heard on the way and what each page is given.</summary>
    private static void Printed(string name, PrintDocument document, int pages)
    {
        List<string> heard = [];
        asked = 1;
        document.BeginPrint += (_, begun) => heard.Add($"begin {begun.PrintAction}");
        document.QueryPageSettings += (_, _) => heard.Add($"settings {asked}");
        document.EndPrint += (_, _) => heard.Add("end");
        document.PrintPage += (_, page) =>
        {
            Graphics g = page.Graphics!;
            heard.Add($"page {asked}");
            Program.Tell($"{name}, page {asked}", FormattableString.Invariant($"bounds {Of(page.PageBounds)} within margins {Of(page.MarginBounds)} dots {g.DpiX}x{g.DpiY} unit {g.PageUnit} scale {g.PageScale} clip {Of(g.VisibleClipBounds)} moved {g.Transform.OffsetX:0.##},{g.Transform.OffsetY:0.##}"));
            using Font font = new("Arial", 12);
            Program.Tell($"{name}, page {asked}, words", FormattableString.Invariant($"high {font.GetHeight(g):0.#} wide {Math.Round(g.MeasureString("Printed words", font).Width / 10) * 10}"));
            g.DrawString("Printed words", font, Brushes.Black, page.MarginBounds.Location);
            g.DrawRectangle(Pens.Black, page.MarginBounds);
            nint context = g.GetHdc();
            Program.Tell($"{name}, page {asked}, its device", string.Join(' ', new[] { 2, 4, 6, 8, 10, 12, 88, 90, 110, 111, 112, 113 }.Select(each => $"{each}:{GetDeviceCaps(context, each)}")));
            g.ReleaseHdc(context);
            page.HasMorePages = ++asked <= pages;
        };
        document.Print();
        Program.Tell($"{name}, heard", string.Join(", ", heard));
    }

    /// <summary>What a printer's settings are as DEVMODE and DEVNAMES, which an app keeps and hands on, and that they come back from them.</summary>
    private static void Modes(PrinterSettings settings)
    {
        nint names = settings.GetHdevnames(), mode = settings.GetHdevmode(settings.DefaultPageSettings);
        byte* at = (byte*)GlobalLock(mode);
        Program.Tell("its mode", $"named {new string((char*)at).Length > 0} size {*(ushort*)(at + 68)} fields {*(uint*)(at + 72):X} turned {*(short*)(at + 76)} paper {*(short*)(at + 78)} copies {*(short*)(at + 86)} dots {*(short*)(at + 90)} color {*(short*)(at + 92)} duplex {*(short*)(at + 94)} collate {*(short*)(at + 100)}");
        (*(short*)(at + 76), *(short*)(at + 78)) = (2, Letter);
        GlobalUnlock(mode);
        PrinterSettings back = new();
        back.SetHdevnames(names);
        back.SetHdevmode(mode);
        PageSettings page = new(back);
        page.SetHdevmode(mode);
        Program.Tell("back from them", $"{back.PrinterName} landscape {page.Landscape} paper {page.PaperSize.RawKind}");
        GlobalFree(names);
        GlobalFree(mode);
    }
}
