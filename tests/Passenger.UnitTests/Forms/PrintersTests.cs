using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>Which printers a Windows Forms app is told of where there is no Windows, and how one is set (src/Passenger.Win32's Printing).</summary>
public sealed unsafe class PrintersTests
{
    private static Printer Real(string name, bool isDefault = false, bool canAll = true) =>
        new(name, () => new PrinterAbilities(canAll, canAll, canAll ? 99 : 1, [.. Paper.Known.Where(paper => paper.Kind is Paper.Letter or Paper.A4)], Paper.Known.First(paper => paper.Kind == Paper.A4))) { IsDefault = isDefault };

    [Fact]
    public void One_printer_writes_a_pdf_always_and_is_the_default_only_where_the_system_has_none()
    {
        Printer alone = Assert.Single(Printers.Together([]));
        Assert.True(alone is { WritesFile: true, IsDefault: true }, "with no printer of the system's, a program has none to print on");
        IReadOnlyList<Printer> beside = Printers.Together([Real("Office", isDefault: true)]);
        Assert.Equal(["Office"], beside.Where(printer => printer.IsDefault).Select(printer => printer.Name));
        Assert.Contains(beside, printer => printer.WritesFile);
        IReadOnlyList<Printer> undecided = Printers.Together([Real("Office")]);
        Assert.True(Assert.Single(undecided, printer => printer.IsDefault).WritesFile, "a printer nobody made the default is printed on unasked");
    }

    [Theory]
    [InlineData("letter.docx", "letter")]
    [InlineData("Notes.TXT", "Notes")]
    [InlineData("Rechnung 31.12.2026", "Rechnung 31.12.2026")]
    [InlineData("Invoice 2026.001", "Invoice 2026.001")]
    [InlineData("Report for Dr. Smith", "Report for Dr. Smith")]
    [InlineData("A/report.txt", "A-report")]
    [InlineData("", "")]
    public void A_document_is_offered_as_a_pdf_under_its_whole_name(string title, string offered) => Assert.Equal(offered, PrintCalls.Offered(title));

    [Fact]
    public void A_printer_set_to_both_sides_by_its_person_prints_on_both_where_the_program_says_nothing()
    {
        PrinterAbilities able = new(true, true, 9, Paper.Known, Printers.UsualPaper) { Sides = 2 };
        Assert.Equal(2, PrintMode.Of(new Printer("Both", () => able)).Duplex);
        Assert.Equal(PrintMode.OneSided, PrintMode.Of(new Printer("One", () => able with { HasDuplex = false })).Duplex);
    }

    [Fact]
    public void A_systems_own_printer_of_that_name_stands_alone_under_it()
    {
        IReadOnlyList<Printer> printers = Printers.Together([Real("Office", isDefault: true), Real(Printers.Pdf.ToUpperInvariant())]);
        Assert.Equal(2, printers.Count);
        Assert.DoesNotContain(printers, printer => printer.WritesFile);
    }

    [Fact]
    public void A_printers_settings_take_what_a_program_asks_and_the_printer_can()
    {
        Printer able = Real("Office"), plain = Real("Plain", canAll: false);
        PrintMode asked = PrintMode.Of(able);
        (asked.Turn, asked.PaperKind, asked.Copies, asked.Color, asked.Duplex, asked.Collate) = (PrintMode.OnItsSide, Paper.Letter, 3, PrintMode.InGray, 2, 0);
        PrintMode set = PrintMode.Of(able).With(&asked, able);
        Assert.Equal((PrintMode.OnItsSide, (short)Paper.Letter, (short)3, PrintMode.InGray, (short)2, (short)0), (set.Turn, set.PaperKind, set.Copies, set.Color, set.Duplex, set.Collate));
        Assert.Equal((6600, 5100), (set.Page.Width, set.Page.Height));
        Assert.Equal(PrintMode.OneSided, PrintMode.Of(plain).With(&asked, plain).Duplex);
        asked.PaperKind = 8;
        Assert.Equal(Paper.A4, PrintMode.Of(able).With(&asked, able).PaperKind);
        asked = PrintMode.Of(able);
        (asked.Fields, asked.PaperKind, asked.PaperWidth, asked.PaperLength) = (asked.Fields | PrintMode.HasWidth | PrintMode.HasLength, 0, 1000, 500);
        Assert.Equal((2362, 1181), (PrintMode.Of(able).With(&asked, able).Page.Width, PrintMode.Of(able).With(&asked, able).Page.Height));
    }

    [Theory]
    [InlineData("US", Paper.Letter)]
    [InlineData("CA", Paper.Letter)]
    [InlineData("DE", Paper.A4)]
    [InlineData("GB", Paper.A4)]
    [InlineData("BR", Paper.A4)]
    public void A_printer_begins_with_the_paper_of_the_persons_country(string country, int paper) => Assert.Equal(paper, Printers.Usual(new System.Globalization.RegionInfo(country)).Kind);

    [Fact]
    public void A_queues_paper_is_windows_own_where_it_is_as_large()
    {
        Assert.Equal((Paper.A4, "iso_a4_210x297mm"), (Paper.Of("iso_a4_210x297mm", "A4", 2100, 2970, default, 0).Kind, Paper.Of("iso_a4_210x297mm", "A4", 2100, 2970, default, 0).Media));
        Paper own = Paper.Of("roll", "Roll", 620, 1000, default, 4);
        Assert.Equal((Paper.FirstOwn + 4, "Roll"), (own.Kind, own.Name));
    }
}
