using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>gdi32's functions that print: a document begun and ended on a printer's device context, page by page.</summary>
[Answers]
internal static unsafe class PrintCalls
{
    private const int Failed = -1, WrongHandle = 6, WriteFault = 29, Cancelled = 1223;

    /// <summary>DOCINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct DocumentAsked
    {
        public int Size;
        public char* Name, Output, Kind;
        public uint Type;
    }

    /// <summary>A device context of a printer's, set as asked or as it is; zero where there is none of that name.</summary>
    internal static nint ContextOf(string name, PrintMode* mode)
    {
        if (Printers.Find(name) is not { } printer)
        {
            return 0;
        }
        PrintJob job = new(printer, PrintMode.Of(printer).With(mode, printer));
        return DeviceContext.Add(new DeviceContext(job.Surface, 0, 0, null) { Printing = job }).Handle;
    }

    private static PrintJob? Job(nint context) => DeviceContext.Of(context)?.Printing;

    /// <summary>Begins a document. The printer that writes a PDF asks the person for the file where the program names none, once for each document.</summary>
    public static int StartDocW(nint context, DocumentAsked* asked)
    {
        const string AsksForFile = "FILE:";
        if (Job(context) is not { IsBegun: false } job || asked == null)
        {
            return LastError.Is(WrongHandle) - 1;
        }
        string title = asked->Name == null ? string.Empty : new string(asked->Name), output = asked->Output == null ? string.Empty : new string(asked->Output);
        string? file = output.Length == 0 || output.Equals(AsksForFile, StringComparison.OrdinalIgnoreCase) || output.Equals(SpoolCalls.Port, StringComparison.OrdinalIgnoreCase) ? null : Answers.PathInto(output);
        if (file is null && (job.Printer.WritesFile || output.Equals(AsksForFile, StringComparison.OrdinalIgnoreCase)) && (file = AskedFor(title)) is null)
        {
            return LastError.Is(Cancelled) - 1;
        }
        try
        {
            job.Begin(title, file);
            return 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Failures.Tell($"a document can't be printed into {file}: {e.Message}");
            return LastError.Is(WriteFault) - 1;
        }
    }

    /// <summary>The endings of documents, which a PDF's name takes the place of; whatever else stands behind a dot is the document's name, as a date's year is or a number.</summary>
    private static readonly HashSet<string> Endings = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp", ".csv", ".doc", ".docx", ".gif", ".htm", ".html", ".jpeg", ".jpg", ".json", ".log", ".md", ".odp", ".ods", ".odt", ".pdf", ".png", ".ppt", ".pptx", ".prn", ".rtf", ".svg", ".text", ".tif", ".tiff", ".tsv", ".txt",
        ".webp", ".xls", ".xlsx", ".xml", ".xps",
    };

    /// <summary>A document's name as a file's, without its ending; empty for none.</summary>
    internal static string Offered(string title)
    {
        string name = string.Concat(title.Select(letter => letter is '/' or '\\' or ':' || char.IsControl(letter) ? '-' : letter)).Trim();
        return (Endings.Contains(Path.GetExtension(name)) ? Path.GetFileNameWithoutExtension(name) : name).Trim();
    }

    /// <summary>The file a person names for a PDF, the document's own name offered; none where they leave the panel, or nobody can be asked.</summary>
    private static string? AskedFor(string title)
    {
        if (WindowSystem.It is not { } system)
        {
            Failures.Tell("a document has no file to be printed into, as the program names none and nobody sees its windows");
            return null;
        }
        string name = Offered(title);
        FilesChosen? chosen = Modal.Until<FilesChosen>(0, (over, answered) => system.Ask(new FilesAsked(FilesAskedFor.Save, over)
        {
            Title = BoxWords.Of(BoxWords.PrintToPdf), Folder = Answers.PanelStart(null), Name = name.Length == 0 ? null : name + ".pdf", Extension = "pdf", Kinds = [new FileKind("PDF", ["*.pdf"])], AsksToReplace = true,
        }, answered));
        if (chosen is not { Paths: [var path, ..] })
        {
            return null;
        }
        Answers.PanelUsed(Path.GetDirectoryName(path)!);
        return path;
    }

    public static int StartPage(nint context) => Job(context) is { } job && job.BeginPage() ? 1 : LastError.Is(WrongHandle) - 1;

    public static int EndPage(nint context)
    {
        if (Job(context) is not { IsBegun: true } job)
        {
            return LastError.Is(WrongHandle) - 1;
        }
        job.EndPage();
        return 1;
    }

    /// <summary>Ends the document. One the system won't take is told to the person in the system's own words, as Windows tells it beside the program, which has done
    /// its part; a file that can't be put in its place is the program's to hear of.</summary>
    public static int EndDoc(nint context)
    {
        if (Job(context) is not { IsBegun: true } job)
        {
            return LastError.Is(WrongHandle) - 1;
        }
        const uint Warning = 0x30;
        try
        {
            if (job.End() is { } why)
            {
                MessageBox.Ask(Desk.Active, BoxWords.With(BoxWords.NotPrinted, why), Printers.ShownAs(job.Printer), Warning);
            }
            return 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failures.Tell($"a document can't be put in its place: {e.Message}");
            return LastError.Is(WriteFault) - 1;
        }
    }

    public static int AbortDoc(nint context)
    {
        Job(context)?.Dispose();
        return Job(context) is null ? Failed : 1;
    }

    /// <summary>Sets a printer anew for the pages from the next one on.</summary>
    public static nint ResetDCW(nint context, PrintMode* mode)
    {
        if (Job(context) is not { } job)
        {
            return 0;
        }
        job.Mode = job.Mode.With(mode, job.Printer);
        job.Surface.Turn(null, job.Mode.Page.Width, job.Mode.Page.Height);
        return context;
    }

    /// <summary>What a driver can do beyond drawing: nothing here, as is said to whoever asks.</summary>
    public static int ExtEscape(nint context, int asks, int given, byte* from, int room, byte* into) => 0;

    /// <summary>A printer's numbers (GetDeviceCaps): its page is all paper, and drawn on to the edge.</summary>
    internal static int CapsOf(PrintJob job, int index)
    {
        const int Technology = 2, Across = 4, Down = 6, DotsAcrossPage = 8, DotsDownPage = 10, BitsPixel = 12, Planes = 14, Colors = 24, RasterCaps = 38, DotsAcross = 88, DotsDown = 90, PageAcross = 110, PageDown = 111;
        const int RasterPrinter = 2, AllRaster = 0x7E99;
        const double MillimetersAnInch = 25.4;
        Size page = job.Mode.Page;
        return index switch
        {
            Technology => RasterPrinter,
            Across => (int)Math.Round(page.Width * MillimetersAnInch / PrintMode.Dots, MidpointRounding.AwayFromZero),
            Down => (int)Math.Round(page.Height * MillimetersAnInch / PrintMode.Dots, MidpointRounding.AwayFromZero),
            DotsAcrossPage or PageAcross => page.Width,
            DotsDownPage or PageDown => page.Height,
            BitsPixel => 32,
            Planes => 1,
            Colors => -1,
            RasterCaps => AllRaster,
            DotsAcross or DotsDown => PrintMode.Dots,
            _ => 0,
        };
    }
}
