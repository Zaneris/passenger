using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What a printer's device context prints: its settings, and once a program begins a document, the PDF its pages are drawn into. The file is written beside
/// its place and put there once the document is whole, so one broken off leaves what was there before.</summary>
internal sealed class PrintJob(Printer printer, PrintMode mode) : IDisposable
{
    private SKDocument? document;
    private Stream? stream;
    private string title = string.Empty;

    /// <summary>The file it is written in until it ends, and the one it becomes; null for one that goes to the system's queue.</summary>
    private string? part;
    private string? place;

    public Printer Printer { get; } = printer;

    /// <summary>How the printer is set, for the page after this one on.</summary>
    public PrintMode Mode { get; set; } = mode;

    /// <summary>What a page is drawn on: nowhere, before the first and between two of them.</summary>
    public Surface Surface { get; } = Surface.Page(mode.Page.Width, mode.Page.Height);

    public bool IsBegun => document is not null;

    /// <summary>Begins a document: into a file, or, where none is named, for the queue.</summary>
    public void Begin(string named, string? into)
    {
        const int Letters = 8;
        const UnixFileMode Own = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        title = named;
        // A link stays one, and what is replaced keeps who may read it.
        place = into = into is not null && File.Exists(into) ? File.ResolveLinkTarget(into, returnFinalTarget: true)?.FullName ?? into : into;
        string beside = Guid.NewGuid().ToString("N")[..Letters];
        part = into is null ? Path.Combine(Path.GetTempPath(), $"print-{beside}.pdf") : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(into))!, $".{Path.GetFileName(into)}.{beside}");
        FileStreamOptions makes = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            makes.UnixCreateMode = into is null ? Own : File.Exists(into) ? File.GetUnixFileMode(into) | Own : Own | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        }
        stream = new FileStream(part, makes);
        // Skia's own numbers: finer than 72 an inch it leaves out letters past a part of the page, and pictures are kept as they are, not as JPEG.
        document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = named, Creation = DateTime.Now, Modified = DateTime.Now, RasterDpi = SKDocumentPdfMetadata.DefaultRasterDpi, EncodingQuality = SKDocumentPdfMetadata.DefaultEncodingQuality });
    }

    /// <summary>Begins a page as the printer is set now; what is drawn from here on is on it.</summary>
    public bool BeginPage()
    {
        const float PointsAnInch = 72;
        if (document is null)
        {
            return false;
        }
        (Win32.Size page, float scale) = (Mode.Page, PointsAnInch / PrintMode.Dots);
        SKCanvas canvas = document.BeginPage(page.Width * scale, page.Height * scale);
        canvas.Scale(scale);
        Surface.Turn(canvas, page.Width, page.Height);
        return true;
    }

    public void EndPage()
    {
        Surface.Turn(null, Mode.Page.Width, Mode.Page.Height);
        document?.EndPage();
    }

    /// <summary>Ends the document: puts its file in its place, where one that can't be is an exception, or hands it to the queue; null, or the system's word for why it won't take it.</summary>
    public string? End()
    {
        if (document is null || part is not { } written)
        {
            return null;
        }
        document.Close();
        Let();
        try
        {
            if (place is not null)
            {
                File.Move(written, place, overwrite: true);
                return null;
            }
            PrintMode mode = Mode;
            return PrintSystem.It.Print(new PrintAsked(Printer.Name, written, title, mode.PaperOn(Printer), mode.Copies, mode.Collate != 0, mode.Duplex, mode.Color == PrintMode.InColor));
        }
        finally
        {
            File.Delete(written);
        }
    }

    /// <summary>Gives the document up, and what was written of it.</summary>
    public void Dispose()
    {
        if (document is not null && part is { } written)
        {
            document.Abort();
            Let();
            File.Delete(written);
        }
    }

    private void Let()
    {
        document?.Dispose();
        stream?.Dispose();
        (document, stream, part) = (null, null, null);
    }
}
