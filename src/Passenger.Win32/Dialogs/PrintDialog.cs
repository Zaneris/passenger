using System.Globalization;
using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>PRINTDLGW.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct PrintingAsked
{
    public const uint Selection = 0x1, Pages = 0x2, NoSelection = 0x4, NoPages = 0x8, Collates = 0x10, IntoFile = 0x20, OnlySetsUp = 0x40, GivesContext = 0x100, GivesInformation = 0x200, OnlyDefault = 0x400, HasHelp = 0x800, HasHook = 0x1000,
        ModeCopies = 0x40000, NoFile = 0x80000, HidesFile = 0x100000, CurrentPage = 0x400000, NoCurrentPage = 0x800000;

    /// <summary>What a person decides, and the program is told in the flags.</summary>
    public const uint Decided = Selection | Pages | Collates | IntoFile | CurrentPage;

    public uint Size;
    public nint Owner, Mode, Names, Context;
    public uint Flags;
    public ushort From, To, Least, Most, Copies;
    public nint Instance, Data, Hook, SetupHook;
    public char* Template, SetupTemplate;
    public nint OwnTemplate, OwnSetupTemplate;
}

/// <summary>What a program asks about printing, and what a person answers, whichever of Windows' two functions it asks by.</summary>
internal sealed class PrintingChosen
{
    public required Printer Printer { get; set; }

    public required PrintMode Mode { get; set; }

    /// <summary>The flags of either function, which mean the same in both.</summary>
    public required uint Flags { get; set; }

    public int From { get; set; }

    public int To { get; set; }

    public int Least { get; init; }

    public int Most { get; init; }

    public int Copies { get; set; }

    public bool Has(uint flag) => (Flags & flag) != 0;
}

/// <summary>The dialog for printing: the printer, which pages, how many copies, and whether they become a file. The parts have the numbers of Windows' own.</summary>
internal sealed unsafe class PrintDialog : SystemDialog
{
    private const int FileTick = 0x410, CollateTick = 0x411, SidesTick = 0x412, AllPages = 0x420, SelectedAlone = 0x421, SomePages = 0x422, ThisPage = 0x423, PagesGroup = 0x430, CopiesGroup = 0x431, PrinterLabel = 0x443, FromLabel = 0x44A, ToLabel = 0x44B, CopiesLabel = 0x44C,
        PrinterList = 0x473, FromPage = 0x480, ToPage = 0x481, CopyCount = 0x482;

    private const uint DigitsAlone = 0x2000;

    private const int MostCopies = short.MaxValue;

    private readonly PrintingChosen chosen;
    private readonly IReadOnlyList<Printer> printers = Printers.All;

    /// <summary>Whether it offers the page shown, as the newer of the two functions does.</summary>
    private readonly bool offersThisPage;

    /// <summary>Whether the dialog itself writes what its boxes say, which is nothing typed.</summary>
    private bool isWriting;

    private PrintDialog(Window window, Window? owner, PrintingChosen chosen, nint asked, nint hook, bool offersThisPage) : base(window, owner, asked, hook) => (this.chosen, this.offersThisPage) = (chosen, offersThisPage);

    /// <summary>Asks how to print; true where the person agreed, and what they chose is written where it was asked from.</summary>
    public static bool Ask(PrintingChosen chosen, nint owner, nint asked, nint hook, bool offersThisPage)
    {
        Window? over = Desk.Of(owner);
        PrintDialog dialog = new(Frame(over, BoxWords.Of(BoxWords.Print)), over, chosen, asked, hook, offersThisPage);
        dialog.Lay();
        dialog.Begin();
        return dialog.Run(dialog.Item(PrinterList)!);
    }

    private void Lay()
    {
        const int LabelHeight = 17, Least = 400, Inset = 12, MarkRoom = 20, NumberWide = 44, BesideLabel = 6, RowHigh = 25, Dropped = 220, Down = 4, CheckHigh = 17;
        string ok = BoxWords.Of(BoxWords.Ok), cancel = BoxWords.Of(BoxWords.Cancel), help = BoxWords.Of(BoxWords.Help), printer = BoxWords.Of(BoxWords.PrinterName), all = BoxWords.Of(BoxWords.AllPages), some = BoxWords.Of(BoxWords.ChosenPages), from = BoxWords.Of(BoxWords.FromPage), to = BoxWords.Of(BoxWords.ToPage),
            selected = BoxWords.Of(BoxWords.Selection), now = BoxWords.Of(BoxWords.CurrentPage), copies = BoxWords.Of(BoxWords.CopyCount), collate = BoxWords.Of(BoxWords.Collate), sides = BoxWords.Of(BoxWords.BothSides), file = BoxWords.Of(BoxWords.IntoFile);
        int button = WidthOf(ok, cancel, help), someWide = Wide(some) + MarkRoom, fromWide = Wide(from), toWide = Wide(to), printerWide = Wide(printer) + BesideLabel;
        int pagesWide = Math.Max((2 * Inset) + someWide + (4 * BesideLabel) + fromWide + toWide + (2 * NumberWide), new[] { all, selected, now }.Max(Wide) + MarkRoom + (2 * Inset));
        int copiesWide = Math.Max((2 * Inset) + Wide(copies) + BesideLabel + NumberWide, Math.Max(Wide(collate), Wide(sides)) + MarkRoom + (2 * Inset));
        int end = Margin + Math.Max(Math.Max(Least, (3 * (button + Between)) - Between), pagesWide + Margin + copiesWide), x = Margin, y = Margin;
        bool setsUp = chosen.Has(PrintingAsked.OnlySetsUp);

        Label(printer, new Rect(x, y + Down, x + printerWide, y + Down + LabelHeight), PrinterLabel);
        Part("ComboBox", string.Empty, TabStop | Group | ComboStyle.DropDownList | Style.VerticalScroll, PrinterList, new Rect(x + printerWide, y, end, y + Dropped));
        y += FieldHeight + Margin;
        if (!setsUp)
        {
            int copiesAt = end - Math.Max(copiesWide, (end - Margin - Margin - Margin) * 2 / 5), rows = offersThisPage ? 4 : 3, high = LabelHeight + 5 + (rows * RowHigh) + 3, row = y + LabelHeight + 5, inside = x + Inset, pagesEnd = copiesAt - Margin;
            Part("Button", BoxWords.Of(BoxWords.PrintRange), ButtonStyle.Group | Group, PagesGroup, new Rect(x, y, pagesEnd, y + high));
            Button(all, AllPages, new Rect(inside, row + Down, pagesEnd - Inset, row + Down + CheckHigh), ButtonStyle.AutoRadio | Group);
            int someAt = row + RowHigh, at = inside + someWide + BesideLabel;
            Button(some, SomePages, new Rect(inside, someAt + Down, inside + someWide, someAt + Down + CheckHigh), ButtonStyle.AutoRadio);
            int selectedAt = someAt + RowHigh;
            Button(selected, SelectedAlone, new Rect(inside, selectedAt + Down, pagesEnd - Inset, selectedAt + Down + CheckHigh), ButtonStyle.AutoRadio);
            if (offersThisPage)
            {
                Button(now, ThisPage, new Rect(inside, selectedAt + RowHigh + Down, pagesEnd - Inset, selectedAt + RowHigh + Down + CheckHigh), ButtonStyle.AutoRadio);
            }
            Label(from, new Rect(at, someAt + Down, at + fromWide + 2, someAt + Down + LabelHeight), FromLabel);
            at += fromWide + BesideLabel;
            Number(FromPage, new Rect(at, someAt, at + NumberWide, someAt + FieldHeight));
            at += NumberWide + BesideLabel;
            Label(to, new Rect(at, someAt + Down, at + toWide + 2, someAt + Down + LabelHeight), ToLabel);
            at += toWide + BesideLabel;
            Number(ToPage, new Rect(at, someAt, at + NumberWide, someAt + FieldHeight));

            Part("Button", BoxWords.Of(BoxWords.Copies), ButtonStyle.Group | Group, CopiesGroup, new Rect(copiesAt, y, end, y + high));
            Label(copies, new Rect(copiesAt + Inset, row + Down, end - Inset - NumberWide - BesideLabel, row + Down + LabelHeight), CopiesLabel);
            Number(CopyCount, new Rect(end - Inset - NumberWide, row, end - Inset, row + FieldHeight));
            Button(collate, CollateTick, new Rect(copiesAt + Inset, row + RowHigh + Down, end - Inset, row + RowHigh + Down + CheckHigh), ButtonStyle.AutoCheckBox | Group);
            Button(sides, SidesTick, new Rect(copiesAt + Inset, row + (2 * RowHigh) + Down, end - Inset, row + (2 * RowHigh) + Down + CheckHigh), ButtonStyle.AutoCheckBox | Group);
            y += high + Margin;
            Button(file, FileTick, new Rect(x + 1, y, x + 1 + Wide(file) + MarkRoom, y + CheckHigh), ButtonStyle.AutoCheckBox | Group);
            y += CheckHigh + Margin;
        }
        Foot(y, end, button, x, chosen.Has(PrintingAsked.HasHelp));
        Hide(FileTick, chosen.Has(PrintingAsked.HidesFile));
        // The copies of one page lie as they come.
        Hide(CollateTick, HasOnePage);

        void Number(int id, Rect place)
        {
            const int MostDigits = 5;
            Part("Edit", string.Empty, TabStop | Group | DigitsAlone | EditStyle.AutoScrollAcross, id, place, ExtendedStyle.ClientEdge);
            Send(id, Em.LimitText, MostDigits);
        }
    }

    private void Begin()
    {
        isWriting = true;
        Fill(PrinterList, printers.Select(Printers.ShownAs));
        Send(PrinterList, Cb.SetCurSel, Math.Max(0, printers.ToList().FindIndex(printer => printer.Name == chosen.Printer.Name)));
        bool hasPages = !chosen.Has(PrintingAsked.NoPages) && chosen.Least < chosen.Most, hasSelection = !chosen.Has(PrintingAsked.NoSelection);
        Send(chosen.Has(PrintingAsked.CurrentPage) && offersThisPage ? ThisPage : chosen.Has(PrintingAsked.Pages) ? SomePages : chosen.Has(PrintingAsked.Selection) ? SelectedAlone : AllPages, Bm.SetCheck, 1);
        foreach ((int id, bool isOpen) in new[] { (SomePages, hasPages), (FromLabel, hasPages), (FromPage, hasPages), (ToLabel, hasPages), (ToPage, hasPages), (SelectedAlone, hasSelection), (ThisPage, !chosen.Has(PrintingAsked.NoCurrentPage)), (FileTick, !chosen.Has(PrintingAsked.NoFile | PrintingAsked.HidesFile)) })
        {
            Open(id, isOpen);
        }
        if (hasPages)
        {
            Write(FromPage, Said(chosen.From));
            Write(ToPage, Said(chosen.To));
        }
        Write(CopyCount, Said(chosen.Copies));
        Send(CollateTick, Bm.SetCheck, chosen.Has(PrintingAsked.Collates) ? 1 : 0);
        Send(FileTick, Bm.SetCheck, chosen.Has(PrintingAsked.IntoFile) ? 1 : 0);
        isWriting = false;
        Turn();
    }

    private static string Said(int number) => number.ToString(CultureInfo.InvariantCulture);

    private void Open(int id, bool isOpen)
    {
        if (Item(id) is { } part)
        {
            WindowKeeper.Enable(part, isOpen);
        }
    }

    private Printer Now => printers[Math.Max(0, (int)Send(PrinterList, Cb.GetCurSel))];

    private bool HasOnePage => chosen.Least == chosen.Most && !chosen.Has(PrintingAsked.NoPages);

    /// <summary>Whether there is more than one copy to put in order.</summary>
    private bool HasMany => !HasOnePage && DialogCalls.NumberIn(TextOf(CopyCount), signed: false).Number > 1;

    /// <summary>What the printer chosen can't do is out of reach. Copies its program makes itself are not the printer's to make.</summary>
    private void Turn()
    {
        const short BothSides = 2;
        bool hasCopies = !chosen.Has(PrintingAsked.ModeCopies) || Now.MostCopies > 1;
        Open(CopiesLabel, hasCopies);
        Open(CopyCount, hasCopies);
        Open(CollateTick, hasCopies && HasMany);
        Open(SidesTick, Now.HasDuplex);
        Send(SidesTick, Bm.SetCheck, Now.HasDuplex && chosen.Mode.Duplex >= BothSides ? 1 : 0);
    }

    protected override void Heard(int id, int what)
    {
        const int Clicked = 0;
        if (isWriting)
        {
            return;
        }
        switch (id, what)
        {
            case (PrinterList, ComboStyle.SelectionChanged):
                Turn();
                break;
            case (CopyCount, EditStyle.Changed):
                Open(CollateTick, HasMany);
                break;
            case (SomePages, Clicked):
                DialogKeys.Go(Window, Item(FromPage)!);
                break;
            case (FromPage or ToPage, EditStyle.Changed):
                foreach (int range in new[] { AllPages, SelectedAlone, ThisPage })
                {
                    Send(range, Bm.SetCheck, 0);
                }
                Send(SomePages, Bm.SetCheck, 1);
                break;
        }
    }

    private bool Has(int id) => Send(id, Bm.GetCheck) == 1;

    protected override bool Agrees()
    {
        const uint OneSided = 1, LongEdge = 2;
        Printer printer = Now;
        PrintMode mode = PrintMode.Of(printer);
        PrintMode before = chosen.Mode;
        mode = mode.With(&before, printer);
        if (!chosen.Has(PrintingAsked.OnlySetsUp))
        {
            if (Has(SomePages))
            {
                int to = 0;
                // The first page alone, where no last one is said.
                if (!IsPage(FromPage, chosen.Least, chosen.Most, out int from) || (TextOf(ToPage).Length > 0 && !IsPage(ToPage, from, chosen.Most, out to)))
                {
                    return false;
                }
                to = Math.Max(from, to);
                (chosen.From, chosen.To) = (from, to);
            }
            int most = chosen.Has(PrintingAsked.ModeCopies) ? Math.Max(1, printer.MostCopies) : MostCopies;
            if (!IsBetween(CopyCount, BoxWords.CopiesBetween, 1, most, out int copies))
            {
                return false;
            }
            chosen.Copies = copies;
            uint flags = chosen.Flags & ~PrintingAsked.Decided;
            flags |= Has(SomePages) ? PrintingAsked.Pages : Has(SelectedAlone) ? PrintingAsked.Selection : Has(ThisPage) ? PrintingAsked.CurrentPage : 0;
            bool collates = Has(CollateTick) && copies > 1;
            chosen.Flags = flags | (collates ? PrintingAsked.Collates : 0) | (Has(FileTick) ? PrintingAsked.IntoFile : 0);
            mode.Duplex = (short)(!Has(SidesTick) ? OneSided : before.Duplex > OneSided ? (uint)before.Duplex : LongEdge);
            mode.Collate = (short)(collates ? 1 : 0);
        }
        (chosen.Printer, chosen.Mode) = (printer, mode);
        return true;
    }

    private bool IsPage(int id, int least, int most, out int page) => IsBetween(id, BoxWords.PagesBetween, least, most, out page);

    /// <summary>Whether a box has a number between two, which is told where it hasn't.</summary>
    private bool IsBetween(int id, string words, int least, int most, out int number)
    {
        (uint read, bool isOne) = DialogCalls.NumberIn(TextOf(id), signed: false);
        number = (int)Math.Min(read, int.MaxValue);
        return (isOne && number >= least && number <= most)
            || Refused(BoxWords.Of(words).Replace("{least}", least.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal).Replace("{most}", most.ToString(CultureInfo.CurrentCulture), StringComparison.Ordinal), id);
    }
}
