using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>PAGESETUPDLGW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PageAsked
{
    public const uint HasLeast = 0x1, HasMargins = 0x2, InInches = 0x4, InMillimeters = 0x8, NoMargins = 0x10, NoPrinter = 0x20, NoTurning = 0x100, NoPaper = 0x200, OnlyDefault = 0x400, HasHelp = 0x800, HasHook = 0x2000;

    public uint Size;
    public nint Owner, Mode, Names;
    public uint Flags;
    public Point Paper;
    public Rect Least, Margins;
    public nint Instance, Data, Hook, PaintHook;
    public char* Template;
    public nint OwnTemplate;
}

/// <summary>The dialog for a page: its paper, how it lies and its margins, and a small picture of it as they are. Measures are in millimeters or inches, as the program
/// asks or people here measure. The parts have the numbers of Windows' own.</summary>
internal sealed unsafe class PageDialog : SystemDialog
{
    private const int PrinterButton = 0x402, Upright = 0x420, Sideways = 0x421, TurnGroup = 0x430, PaperGroup = 0x431, MarginGroup = 0x433, Picture = 0x438, PaperLabel = 0x441, LeftLabel = 0x44F, Papers = 0x471, LeftMargin = 0x483, TopMargin = 0x484, RightMargin = 0x485, BottomMargin = 0x486;

    private static readonly int[] MarginBoxes = [LeftMargin, TopMargin, RightMargin, BottomMargin];

    private readonly PageAsked* asked;
    private Printer printer;
    private PrintMode mode;

    /// <summary>The margins as they are typed, in the units the program is told them in: thousandths of an inch or hundredths of a millimeter.</summary>
    private Rect margins;
    private bool isWriting;

    private PageDialog(Window window, Window? owner, PageAsked* asked, Printer printer, PrintMode mode) : base(window, owner, (nint)asked, (asked->Flags & PageAsked.HasHook) != 0 ? asked->Hook : 0)
    {
        this.asked = asked;
        (this.printer, this.mode) = (printer, mode);
        margins = MarginsOf(asked);
    }

    private bool Has(uint flag) => (asked->Flags & flag) != 0;

    /// <summary>Whether a program is told measures in millimeters.</summary>
    public static bool IsMetric(uint flags) => (flags & PageAsked.InMillimeters) != 0 || ((flags & PageAsked.InInches) == 0 && RegionInfo.CurrentRegion.IsMetric);

    /// <summary>Its margins: the program's, or an inch all round.</summary>
    public static Rect MarginsOf(PageAsked* asked)
    {
        const int Inch = 1000, Millimeters = 2500;
        int usual = IsMetric(asked->Flags) ? Millimeters : Inch;
        return (asked->Flags & PageAsked.HasMargins) != 0 ? asked->Margins : new Rect(usual, usual, usual, usual);
    }

    /// <summary>A length in tenths of a millimeter in the units a program is told it in.</summary>
    private int Told(int tenths) => IsMetric(asked->Flags) ? tenths * 10 : tenths * 1000 / 254;

    /// <summary>The page as it lies, in those units.</summary>
    private Size Page => mode.Turn == PrintMode.OnItsSide ? new Size(Told(mode.PaperLength), Told(mode.PaperWidth)) : new Size(Told(mode.PaperWidth), Told(mode.PaperLength));

    /// <summary>Asks for a page; what is chosen is written where the program asked from, and the printer's settings given back.</summary>
    public static (Printer Printer, PrintMode Mode)? Ask(PageAsked* asked, Printer printer, PrintMode mode)
    {
        Window? owner = Desk.Of(asked->Owner);
        PageDialog dialog = new(Frame(owner, BoxWords.Of(BoxWords.PageSetup)), owner, asked, printer, mode);
        dialog.Lay();
        dialog.Begin();
        return dialog.Run(dialog.Item(Papers)!) ? (dialog.printer, dialog.mode) : null;
    }

    private void Lay()
    {
        const int LabelHeight = 17, Inset = 12, MarkRoom = 20, NumberWide = 56, BesideLabel = 6, RowHigh = 27, Dropped = 240, Down = 4, CheckHigh = 17, PictureWide = 150, LeastPaper = 250;
        string ok = BoxWords.Of(BoxWords.Ok), cancel = BoxWords.Of(BoxWords.Cancel), help = BoxWords.Of(BoxWords.Help), chooses = BoxWords.Of(BoxWords.ChoosePrinter), size = BoxWords.Of(BoxWords.PaperSize), upright = BoxWords.Of(BoxWords.Upright), sideways = BoxWords.Of(BoxWords.Sideways),
            turn = BoxWords.Of(BoxWords.Orientation), measures = BoxWords.Of(IsMetric(asked->Flags) ? BoxWords.MarginsMillimeters : BoxWords.MarginsInches);
        string[] sides = [BoxWords.Of(BoxWords.MarginLeft), BoxWords.Of(BoxWords.MarginTop), BoxWords.Of(BoxWords.MarginRight), BoxWords.Of(BoxWords.MarginBottom)];
        int button = WidthOf(ok, cancel, help, chooses), sizeWide = Wide(size) + BesideLabel, across = Math.Max(Wide(sides[0]), Wide(sides[1])) + BesideLabel, across2 = Math.Max(Wide(sides[2]), Wide(sides[3])) + BesideLabel;
        int turnWide = Math.Max(Math.Max(Wide(upright), Wide(sideways)) + MarkRoom, Wide(turn)) + (2 * Inset), marginsWide = Math.Max(across + across2 + (2 * NumberWide) + (3 * Inset), Wide(measures) + (2 * Inset));
        int left = Math.Max(Math.Max(LeastPaper + sizeWide, turnWide + Margin + marginsWide), (4 * (button + Between)) - Between - PictureWide - Margin), x = Margin, y = Margin, end = x + left + Margin + PictureWide;
        int paperHigh = LabelHeight + 5 + FieldHeight + Inset, high = LabelHeight + 5 + (2 * RowHigh) + 4;

        Part("Button", BoxWords.Of(BoxWords.PaperGroup), ButtonStyle.Group | Group, PaperGroup, new Rect(x, y, x + left, y + paperHigh));
        int row = y + LabelHeight + 5;
        Label(size, new Rect(x + Inset, row + Down, x + Inset + sizeWide, row + Down + LabelHeight), PaperLabel);
        Part("ComboBox", string.Empty, TabStop | Group | ComboStyle.DropDownList | Style.VerticalScroll, Papers, new Rect(x + Inset + sizeWide, row, x + left - Inset, row + Dropped));
        y += paperHigh + Margin;

        turnWide = Math.Max(turnWide, left - Margin - marginsWide);
        Part("Button", turn, ButtonStyle.Group | Group, TurnGroup, new Rect(x, y, x + turnWide, y + high));
        row = y + LabelHeight + 5;
        Button(upright, Upright, new Rect(x + Inset, row + Down, x + turnWide - Inset, row + Down + CheckHigh), ButtonStyle.AutoRadio | Group);
        Button(sideways, Sideways, new Rect(x + Inset, row + RowHigh + Down, x + turnWide - Inset, row + RowHigh + Down + CheckHigh), ButtonStyle.AutoRadio);
        int marginsAt = x + turnWide + Margin;
        Part("Button", measures, ButtonStyle.Group | Group, MarginGroup, new Rect(marginsAt, y, x + left, y + high));
        for (int i = 0; i < sides.Length; i++)
        {
            (int column, int label, int top) = (marginsAt + Inset + (i / 2 * (across + NumberWide + Inset)), i < 2 ? across : across2, row + (i % 2 * RowHigh));
            Label(sides[i], new Rect(column, top + Down, column + label, top + Down + LabelHeight), LeftLabel + i);
            Part("Edit", string.Empty, TabStop | Group | EditStyle.AutoScrollAcross, MarginBoxes[i], new Rect(column + label, top, column + label + NumberWide, top + FieldHeight), ExtendedStyle.ClientEdge);
        }
        int bottom = y + high;
        Window picture = Label(string.Empty, new Rect(end - PictureWide, Margin + 7, end, bottom), Picture);
        picture.State = new PagePicture(picture);
        y = bottom + Margin;

        Button(chooses, PrinterButton, new Rect(x, y, x + button, y + ButtonHeight), Group);
        Foot(y, end, button, x + button + Between, Has(PageAsked.HasHelp));
    }

    private void Begin()
    {
        foreach ((uint flag, int[] parts) in new[] { (PageAsked.NoPaper, new[] { Papers, PaperLabel }), (PageAsked.NoTurning, [Upright, Sideways]), (PageAsked.NoPrinter, [PrinterButton]), (PageAsked.NoMargins, [.. MarginBoxes, LeftLabel, LeftLabel + 1, LeftLabel + 2, LeftLabel + 3]) })
        {
            foreach (int part in parts)
            {
                WindowKeeper.Enable(Item(part)!, !Has(flag));
            }
        }
        Send(mode.Turn == PrintMode.OnItsSide ? Sideways : Upright, Bm.SetCheck, 1);
        List();
        Tell();
    }

    /// <summary>Lists the printer's papers, the one in force chosen.</summary>
    private void List()
    {
        IReadOnlyList<Paper> papers = printer.Papers;
        Fill(Papers, papers.Select(paper => paper.Name));
        for (int i = 0; i < papers.Count; i++)
        {
            Send(Papers, Cb.SetItemData, i, papers[i].Kind);
        }
        int kind = mode.PaperKind;
        Send(Papers, Cb.SetCurSel, papers.ToList().FindIndex(paper => paper.Kind == kind));
    }

    /// <summary>Writes the margins in their boxes and has the picture drawn.</summary>
    private void Tell()
    {
        isWriting = true;
        foreach ((int id, int margin) in MarginBoxes.Zip([margins.Left, margins.Top, margins.Right, margins.Bottom]))
        {
            Write(id, (margin / (IsMetric(asked->Flags) ? 100m : 1000m)).ToString("0.###", CultureInfo.CurrentCulture));
        }
        isWriting = false;
        Painter.Invalidate(Item(Picture)!);
    }

    /// <summary>What a box of a margin says, in the program's units, whatever stands after the number (12 mm), and none for an empty one; null for what is no length.</summary>
    private int? Typed(int id)
    {
        const int Most = 10000;
        string text = TextOf(id).Trim(), point = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        string number = string.Concat(text.TakeWhile(letter => char.IsAsciiDigit(letter) || point.Contains(letter, StringComparison.Ordinal)));
        return text.Length == 0 ? 0 : decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal typed) && typed < Most ? (int)(typed * (IsMetric(asked->Flags) ? 100 : 1000)) : null;
    }

    /// <summary>The page and its margins as they are typed now, for the picture.</summary>
    public (Size Page, Rect Margins) Shown => (Page, Has(PageAsked.NoMargins) ? default : margins);

    protected override void Heard(int id, int what)
    {
        const int Clicked = 0;
        if (isWriting)
        {
            return;
        }
        switch (id, what)
        {
            case (Papers, ComboStyle.SelectionChanged):
                Take();
                break;
            case (Upright or Sideways, Clicked) when mode.Turn != (id == Sideways ? PrintMode.OnItsSide : PrintMode.Upright):
                // The margins turn with the page, each staying at its own edge of the paper.
                mode.Turn = id == Sideways ? PrintMode.OnItsSide : PrintMode.Upright;
                margins = Turned(margins, id == Sideways);
                Tell();
                break;
            case (LeftMargin or TopMargin or RightMargin or BottomMargin, EditStyle.Changed):
                margins = new Rect(Typed(LeftMargin) ?? margins.Left, Typed(TopMargin) ?? margins.Top, Typed(RightMargin) ?? margins.Right, Typed(BottomMargin) ?? margins.Bottom);
                Painter.Invalidate(Item(Picture)!);
                break;
            case (PrinterButton, Clicked):
                PrintingChosen chosen = new() { Printer = printer, Mode = mode, Flags = PrintingAsked.OnlySetsUp };
                if (PrintDialog.Ask(chosen, Window.Handle, 0, 0, offersThisPage: false))
                {
                    (printer, mode) = (chosen.Printer, chosen.Mode);
                    List();
                    Painter.Invalidate(Item(Picture)!);
                }
                break;
        }
    }

    private void Take()
    {
        if ((int)Send(Papers, Cb.GetCurSel) is >= 0 and int at)
        {
            Paper paper = printer.Papers[at];
            (mode.PaperKind, mode.PaperWidth, mode.PaperLength) = ((short)paper.Kind, (short)paper.Width, (short)paper.Height);
            fixed (char* form = mode.Form)
            {
                Strings.Put(paper.Name, form, PrintMode.NameLength);
            }
            Painter.Invalidate(Item(Picture)!);
        }
    }

    protected override bool Agrees()
    {
        const int LeastRoom = 10;
        Size page = Page;
        if (!Has(PageAsked.NoMargins))
        {
            Rect least = LeastOf(asked, printer, mode);
            foreach (int id in MarginBoxes)
            {
                if (Typed(id) is null)
                {
                    return Refused(BoxWords.Of(BoxWords.MarginIsNoNumber), id);
                }
            }
            // One under the least a printer or the program allows is that, as Windows has it, without a word.
            margins = new Rect(Math.Max(margins.Left, least.Left), Math.Max(margins.Top, least.Top), Math.Max(margins.Right, least.Right), Math.Max(margins.Bottom, least.Bottom));
            if (margins.Left + margins.Right > page.Width - LeastRoom || margins.Top + margins.Bottom > page.Height - LeastRoom)
            {
                return Refused(BoxWords.Of(BoxWords.MarginsTooWide), margins.Left + margins.Right > page.Width - LeastRoom ? LeftMargin : TopMargin);
            }
        }
        asked->Margins = margins;
        asked->Paper = new Point(page.Width, page.Height);
        return true;
    }

    /// <summary>The least margins: the program's, or what the printer can't print on.</summary>
    private Rect LeastOf(PageAsked* asked, Printer printer, PrintMode mode)
    {
        if (Has(PageAsked.HasLeast))
        {
            return asked->Least;
        }
        Rect edges = mode.PaperOn(printer).Edges;
        Rect upright = new(Told(edges.Left), Told(edges.Top), Told(edges.Right), Told(edges.Bottom));
        return mode.Turn == PrintMode.OnItsSide ? Turned(upright, onItsSide: true) : upright;
    }

    /// <summary>What lies along each edge of a page once it is turned on its side, or back.</summary>
    private static Rect Turned(Rect edges, bool onItsSide) => onItsSide ? new Rect(edges.Bottom, edges.Left, edges.Top, edges.Right) : new Rect(edges.Top, edges.Right, edges.Bottom, edges.Left);
}

/// <summary>A page as it lies, with its margins and lines of writing between them.</summary>
internal sealed class PagePicture(Window window) : SystemControl(window)
{
    protected override bool TakesKeys => false;

    protected override nint? Answer(uint message, nint w, nint l) => message == Wm.GetDialogCode ? DialogCode.Label : null;

    protected override void Draw(DeviceContext context)
    {
        const int LineEvery = 6, Shade = 3;
        context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));
        if (Window.Parent?.State is not PageDialog { Shown: var (page, margins) } || page.Width <= 0 || page.Height <= 0)
        {
            return;
        }
        float scale = Math.Min((Client.Width - Shade - 1) / (float)page.Width, (Client.Height - Shade - 1) / (float)page.Height);
        SKRect paper = SKRect.Create(MathF.Round((Client.Width - Shade - (page.Width * scale)) / 2), MathF.Round((Client.Height - Shade - (page.Height * scale)) / 2), MathF.Round(page.Width * scale), MathF.Round(page.Height * scale));
        SKRect within = new(paper.Left + (margins.Left * scale), paper.Top + (margins.Top * scale), paper.Right - (margins.Right * scale), paper.Bottom - (margins.Bottom * scale));
        context.Draw(canvas =>
        {
            using SKPaint fill = new() { Color = new SKColor(0x40000000) };
            canvas.DrawRect(SKRect.Create(paper.Left + Shade, paper.Top + Shade, paper.Width, paper.Height), fill);
            fill.Color = SKColors.White;
            canvas.DrawRect(paper, fill);
            using SKPaint line = new() { Color = new SKColor(0xFF8A8A8A), IsStroke = true, StrokeWidth = 1 };
            canvas.DrawRect(SKRect.Create(paper.Left + 0.5f, paper.Top + 0.5f, paper.Width - 1, paper.Height - 1), line);
            if (within.Width <= 1 || within.Height <= 1)
            {
                return;
            }
            line.Color = new SKColor(0xFFC0C0C0);
            for (float y = MathF.Round(within.Top) + 2.5f; y < within.Bottom; y += LineEvery)
            {
                canvas.DrawLine(within.Left, y, within.Right, y, line);
            }
            line.Color = new SKColor(0xFF0078D4);
            line.PathEffect = SKPathEffect.CreateDash([2, 2], 0);
            canvas.DrawRect(new SKRect(MathF.Round(within.Left) + 0.5f, MathF.Round(within.Top) + 0.5f, MathF.Round(within.Right) - 0.5f, MathF.Round(within.Bottom) - 0.5f), line);
        });
    }
}
