using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>DEVMODEW: how a printer is set, as a program keeps it and hands it on.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PrintMode
{
    public const int NameLength = 32;

    /// <summary>Which of its parts are given (DM_).</summary>
    public const uint HasTurn = 0x1, HasPaper = 0x2, HasLength = 0x4, HasWidth = 0x8, HasCopies = 0x100, HasDots = 0x400, HasColor = 0x800, HasDuplex = 0x1000, HasDotsDown = 0x2000, HasCollate = 0x8000, HasForm = 0x10000;

    public const short Upright = 1, OnItsSide = 2, InGray = 1, InColor = 2, OneSided = 1, ByForm = 15;

    private const ushort Version = 0x401;

    /// <summary>How many dots an inch every printer here has: a page is drawn in lines and letters, which the printer makes as fine as it can.</summary>
    public const int Dots = 600;

    public fixed char Device[NameLength];
    public ushort SpecVersion, DriverVersion, Size, Extra;
    public uint Fields;
    public short Turn, PaperKind, PaperLength, PaperWidth, Scale, Copies, Source, Quality, Color, Duplex, DotsDown, TrueType, Collate;
    public fixed char Form[NameLength];
    public ushort LogicalDots;
    public uint BitsPixel, PixelsWidth, PixelsHeight, DisplayFlags, Frequency, ColorMethod, ColorIntent, MediaType, Dither, Reserved1, Reserved2, PanningWidth, PanningHeight;

    /// <summary>A printer's own, before anybody changes it.</summary>
    public static PrintMode Of(Printer printer)
    {
        PrintMode mode = new()
        {
            SpecVersion = Version, DriverVersion = Version, Size = (ushort)sizeof(PrintMode), Fields = HasTurn | HasPaper | HasCopies | HasDots | HasColor | HasDotsDown | HasForm | (printer.HasDuplex ? HasDuplex : 0) | (printer.MostCopies > 1 ? HasCollate : 0),
            Turn = Upright, PaperKind = (short)printer.Usual.Kind, PaperLength = (short)printer.Usual.Height, PaperWidth = (short)printer.Usual.Width, Scale = 100, Copies = 1, Source = ByForm, Quality = Dots, DotsDown = Dots, Color = printer.HasColor ? InColor : InGray, Duplex = printer.HasDuplex ? printer.Sides : OneSided, Collate = 1,
        };
        Strings.Put(printer.Name, mode.Device, NameLength);
        Strings.Put(printer.Usual.Name, mode.Form, NameLength);
        return mode;
    }

    /// <summary>One with what another gives put in place of its own, where the printer can do that.</summary>
    public PrintMode With(PrintMode* given, Printer printer)
    {
        PrintMode mode = this;
        if (given == null)
        {
            return mode;
        }
        mode.Turn = (given->Fields & HasTurn) != 0 && given->Turn is Upright or OnItsSide ? given->Turn : mode.Turn;
        mode.Copies = (given->Fields & HasCopies) != 0 ? (short)Math.Clamp((int)given->Copies, 1, 9999) : mode.Copies;
        mode.Color = (given->Fields & HasColor) != 0 && printer.HasColor ? given->Color : mode.Color;
        mode.Duplex = (given->Fields & HasDuplex) != 0 && printer.HasDuplex ? given->Duplex : mode.Duplex;
        mode.Collate = (given->Fields & HasCollate) != 0 ? given->Collate : mode.Collate;
        bool isMeasured = (given->Fields & (HasWidth | HasLength)) == (HasWidth | HasLength) && given->PaperWidth > 0 && given->PaperLength > 0;
        if ((given->Fields & HasPaper) != 0 && given->PaperKind != 0 && !(isMeasured && given->PaperKind >= Paper.FirstOwn))
        {
            Paper paper = printer.Papers.FirstOrDefault(each => each.Kind == given->PaperKind) ?? printer.Usual;
            (mode.PaperKind, mode.PaperWidth, mode.PaperLength) = ((short)paper.Kind, (short)paper.Width, (short)paper.Height);
            Strings.Put(paper.Name, mode.Form, NameLength);
        }
        else if (isMeasured)
        {
            (mode.PaperKind, mode.PaperWidth, mode.PaperLength, mode.Fields) = (given->PaperKind, given->PaperWidth, given->PaperLength, mode.Fields | HasWidth | HasLength);
        }
        return mode;
    }

    /// <summary>The paper it asks for, lying as it comes out of the tray.</summary>
    public readonly Paper PaperOn(Printer printer)
    {
        (int kind, int width, int height) = (PaperKind, PaperWidth, PaperLength);
        // .NET keeps a paper's sides in hundredths of an inch, so those it gives back of a size of the printer's own are some tenths of a millimeter off.
        const int Turned = 2;
        bool isOwn = kind is 0 or >= Paper.FirstOwn;
        return printer.Papers.Where(paper => isOwn ? Math.Abs(paper.Width - width) <= Turned && Math.Abs(paper.Height - height) <= Turned : paper.Kind == kind && paper.Width == width)
            .OrderByDescending(paper => paper.Kind == kind).FirstOrDefault() ?? new Paper(kind, string.Empty, width, height);
    }

    /// <summary>A page as it is drawn, in dots: on its side the paper's height across.</summary>
    public readonly Win32.Size Page
    {
        get
        {
            const double PerInch = 254;
            (int across, int down) = Turn == OnItsSide ? (PaperLength, PaperWidth) : (PaperWidth, PaperLength);
            return new Win32.Size((int)Math.Round(across * Dots / PerInch, MidpointRounding.AwayFromZero), (int)Math.Round(down * Dots / PerInch, MidpointRounding.AwayFromZero));
        }
    }
}
