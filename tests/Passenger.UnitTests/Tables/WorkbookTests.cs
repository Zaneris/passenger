using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Passenger.App.Tables;
using Passenger.Core;

namespace Passenger.UnitTests.Tables;

/// <summary>A workbook's sheet read for the table view: a date written as one shown as the date it is in either date
/// system and whatever its style, a sheet's cells kept at their columns, the empty ones between made only as drawn, and a
/// workbook with a part unpacking past the most refused, saying so.</summary>
public class WorkbookTests
{
    private const string Ns = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    /// <summary>Styles: General, then a date as yyyy-mm-dd.</summary>
    private const string DateStyles = "<numFmts><numFmt numFmtId=\"165\" formatCode=\"yyyy\\-mm\\-dd\"/></numFmts><cellXfs><xf numFmtId=\"0\"/><xf numFmtId=\"165\"/></cellXfs>";

    [Fact]
    public void A_workbooks_sheet_reads_its_dates_and_cells_as_they_are() => Cases.All(
        ("A date cell earlier than a workbooks dates reach shows as written and the sheet opens", A_date_cell_earlier_than_a_workbooks_dates_reach_shows_as_written_and_the_sheet_opens),
        ("An ISO date in a 1904 date workbook shows the date as written whatever its style", An_ISO_date_in_a_1904_date_workbook_shows_the_date_as_written_whatever_its_style),
        ("An ISO date in a 1900 date workbook shows the date as written", An_ISO_date_in_a_1900_date_workbook_shows_the_date_as_written),
        ("A small workbook holding a cell at the last column of each row reads in a few megabytes", A_small_workbook_holding_a_cell_at_the_last_column_of_each_row_reads_in_a_few_megabytes),
        ("A rows cells show at their columns with the gaps between empty and one out of order left out", A_rows_cells_show_at_their_columns_with_the_gaps_between_empty_and_one_out_of_order_left_out),
        ("A sheets empty cells hold nothing yet keep their rows and columns", A_sheets_empty_cells_hold_nothing_yet_keep_their_rows_and_columns),
        ("A workbook with a part unpacking past the most is refused saying so and opens as before within it", A_workbook_with_a_part_unpacking_past_the_most_is_refused_saying_so_and_opens_as_before_within_it));

    private void A_date_cell_earlier_than_a_workbooks_dates_reach_shows_as_written_and_the_sheet_opens()
    {
        Table sheet = Sheet(Book("<row r=\"1\"><c r=\"A1\" t=\"d\"><v>0001-02-01</v></c><c r=\"B1\" t=\"d\"><v>2023-03-15</v></c></row>", date1904: false, DateStyles));
        Assert.Equal("0001-02-01", sheet.Cell(0, 0));
        Assert.Equal(new DateTime(2023, 3, 15).ToString("d", CultureInfo.CurrentCulture), sheet.Cell(0, 1));
    }

    private void An_ISO_date_in_a_1904_date_workbook_shows_the_date_as_written_whatever_its_style()
    {
        Table sheet = Sheet(Book("<row r=\"1\"><c r=\"A1\" t=\"d\"><v>2023-03-15</v></c><c r=\"B1\" t=\"d\" s=\"1\"><v>2023-03-15T00:00:00</v></c>"
            + "<c r=\"C1\" s=\"1\"><v>43538</v></c><c r=\"D1\" t=\"d\"><v>2023-03-15T10:30:00</v></c></row>", date1904: true, DateStyles));
        CultureInfo culture = CultureInfo.CurrentCulture;

        string general = new DateTime(2023, 3, 15).ToString("d", culture);
        Assert.True(sheet.Cell(0, 0) == general, $"An ISO date in General style showed {sheet.Cell(0, 0)}, not the date written, {general}");
        Assert.True(sheet.Cell(0, 1) == "2023-03-15", $"An ISO date in a date style showed {sheet.Cell(0, 1)}, not the date written, 2023-03-15");
        Assert.True(sheet.Cell(0, 2) == "2023-03-15", $"The 1904 system's serial of the same date showed {sheet.Cell(0, 2)}");
        Assert.Equal(new DateTime(2023, 3, 15, 10, 30, 0).ToString("g", culture), sheet.Cell(0, 3));
        Assert.True(sheet.IsNumber(0, 0), "A date should be drawn against its cell's right edge, as a number is");
    }

    private void An_ISO_date_in_a_1900_date_workbook_shows_the_date_as_written()
    {
        Table sheet = Sheet(Book("<row r=\"1\"><c r=\"A1\" t=\"d\" s=\"1\"><v>2023-03-15</v></c><c r=\"B1\" t=\"d\"><v>2023-03-15</v></c></row>", date1904: false, DateStyles));
        Assert.Equal("2023-03-15", sheet.Cell(0, 0));
        Assert.Equal(new DateTime(2023, 3, 15).ToString("d", CultureInfo.CurrentCulture), sheet.Cell(0, 1));
    }

    private void A_small_workbook_holding_a_cell_at_the_last_column_of_each_row_reads_in_a_few_megabytes()
    {
        StringBuilder rows = new();
        for (int row = 1; row <= 200; row++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\"><c r=\"XFD{row}\"><v>{row}</v></c></row>");
        }
        byte[] book = Book(rows.ToString());

        long before = GC.GetAllocatedBytesForCurrentThread();
        Table sheet = Sheet(book);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 4 << 20,
            $"Reading a {book.Length} byte workbook of 200 cells allocated {allocated >> 20} MB: such a file shared to a person would take the window's memory");
        Assert.Equal((200, 16384), (sheet.RowCount, sheet.ColumnCount));
        Assert.Equal("200", sheet.Cell(199, 16383));
        Assert.Equal(string.Empty, sheet.Cell(199, 16382));
        Assert.False(sheet.IsNumber(0, 0), "A column a row has no cell in should be empty");
    }

    private void A_rows_cells_show_at_their_columns_with_the_gaps_between_empty_and_one_out_of_order_left_out()
    {
        Table sheet = Sheet(Book("<row r=\"1\"><c r=\"B1\" t=\"inlineStr\"><is><t>b</t></is></c><c r=\"D1\"><v>4</v></c><c><v>5</v></c><c r=\"C1\"><v>3</v></c></row>"
            + "<row r=\"3\"><c><v>1</v></c><c><v>2</v></c><c r=\"F3\"/></row>"));

        Assert.Equal((3, 6), (sheet.RowCount, sheet.ColumnCount));
        Assert.Equal(["", "b", "", "4", "5", ""], Enumerable.Range(0, 6).Select(c => sheet.Cell(0, c)));
        Assert.Equal(["", "", "", "", "", ""], Enumerable.Range(0, 6).Select(c => sheet.Cell(1, c)));
        Assert.Equal(["1", "2", "", "", "", ""], Enumerable.Range(0, 6).Select(c => sheet.Cell(2, c)));
        Assert.True(sheet.IsNumber(0, 3) && !sheet.IsNumber(0, 2) && !sheet.IsNumber(0, 1), "Only the numbers' cells should be drawn as numbers");
    }

    /// <summary>An empty cell (a format alone) costs nothing as it is read, so a sheet of them stays within the memory its
    /// part's most allows; a row of only such cells still stands where rows of no cell after the last go.</summary>
    private void A_sheets_empty_cells_hold_nothing_yet_keep_their_rows_and_columns()
    {
        StringBuilder rows = new("<row r=\"1\"><c r=\"A1\"><v>1</v></c></row>");
        for (int row = 2; row <= 41; row++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\">").Insert(rows.Length, "<c/>", 16384).Append("</row>");
        }
        byte[] book = Book(rows.Append("<row r=\"42\"><c r=\"C42\" s=\"1\"/></row><row r=\"43\"/>").ToString(), styles: DateStyles);

        long before = GC.GetAllocatedBytesForCurrentThread();
        Table sheet = Sheet(book);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(allocated < 4 << 20, $"Reading a sheet of {40 * 16384} empty cells allocated {allocated >> 20} MB: each would hold memory a cell with a value needs");
        Assert.Equal((42, 16384), (sheet.RowCount, sheet.ColumnCount));
        Assert.Equal(("1", string.Empty, string.Empty), (sheet.Cell(0, 0), sheet.Cell(41, 2), sheet.Cell(20, 16383)));
    }

    /// <summary>Each part is held to the most it may unpack to: shared strings past it refuse the workbook, a sheet past it
    /// refuses that sheet, both saying the workbook is larger than Passenger opens, naming the part and the most, and a part
    /// its zip says unpacks past 256 MB is refused unread; the same workbook opens as before within the most.</summary>
    private void A_workbook_with_a_part_unpacking_past_the_most_is_refused_saying_so_and_opens_as_before_within_it()
    {
        const long Most = 16 * 1024;
        StringBuilder strings = new($"<sst {Ns}>");
        StringBuilder rows = new();
        for (int i = 0; i < 2000; i++)
        {
            strings.Append(CultureInfo.InvariantCulture, $"<si><t>Name {i}</t></si>");
            rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{i + 1}\"><c r=\"A{i + 1}\" t=\"s\"><v>{i}</v></c></row>");
        }
        byte[] named = Book("<row r=\"1\"><c r=\"A1\" t=\"s\"><v>1999</v></c></row>", strings: strings.Append("</sst>").ToString());
        byte[] tall = Book(rows.ToString(), strings: $"<sst {Ns}><si><t>Name</t></si></sst>");

        RefusedOperationException refused = Assert.Throws<RefusedOperationException>(() => Workbook.Read("named.xlsx", () => new MemoryStream(named, writable: false), Most));
        Assert.Equal("named.xlsx is larger than Passenger opens, its part xl/sharedStrings.xml unpacking to more than 16 KB", refused.Why.English);
        Workbook book = Workbook.Read("tall.xlsx", () => new MemoryStream(tall, writable: false), Most);
        RefusedOperationException sheet = Assert.Throws<RefusedOperationException>(() => book.ReadSheet(0));
        Assert.Equal("tall.xlsx is larger than Passenger opens, its part xl/worksheets/sheet1.xml unpacking to more than 16 KB", sheet.Why.English);
        byte[] said = Saying(named, "xl/sharedStrings.xml", Workbook.MostUnpacked + 1);
        RefusedOperationException vast = Assert.Throws<RefusedOperationException>(() => Workbook.Read("vast.xlsx", () => new MemoryStream(said, writable: false)));
        Assert.Equal("vast.xlsx is larger than Passenger opens, its part xl/sharedStrings.xml unpacking to more than 256 MB", vast.Why.English);

        Assert.Equal("Name 1999", Sheet(named).Cell(0, 0));
        Assert.Equal((2000, "Name"), (Sheet(tall).RowCount, Sheet(tall).Cell(0, 0)));
    }

    private static Table Sheet(byte[] book) => Workbook.Read("book.xlsx", () => new MemoryStream(book, writable: false)).ReadSheet(0);

    /// <summary>A workbook whose zip says a part unpacks to <paramref name="length"/> bytes, its packed bytes as they were:
    /// the part's record in the zip's central directory given that size.</summary>
    private static byte[] Saying(byte[] book, string part, long length)
    {
        byte[] said = [.. book];
        byte[] name = Encoding.UTF8.GetBytes(part);
        for (int at = 0; at + 46 + name.Length <= said.Length; at++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(said.AsSpan(at)) == 0x02014B50 && BinaryPrimitives.ReadUInt16LittleEndian(said.AsSpan(at + 28)) == name.Length
                && said.AsSpan(at + 46, name.Length).SequenceEqual(name))
            {
                BinaryPrimitives.WriteUInt32LittleEndian(said.AsSpan(at + 24), checked((uint)length));
                return said;
            }
        }
        throw new InvalidOperationException($"The workbook's zip has no {part}");
    }

    /// <summary>A workbook of one sheet holding these rows, in the 1904 date system where asked, with these styles and, where
    /// given, these shared strings.</summary>
    private static byte[] Book(string rows, bool date1904 = false, string styles = "", string? strings = null)
    {
        using MemoryStream bytes = new();
        using (ZipArchive zip = new(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string name, string xml)
            {
                using StreamWriter writer = new(zip.CreateEntry(name).Open());
                writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml);
            }
            Part("xl/workbook.xml", $"<workbook {Ns}>{(date1904 ? "<workbookPr date1904=\"1\"/>" : "")}<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + "<Relationship Id=\"rId1\" Type=\"ws\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            Part("xl/styles.xml", $"<styleSheet {Ns}>{styles}</styleSheet>");
            Part("xl/worksheets/sheet1.xml", $"<worksheet {Ns}><sheetData>{rows}</sheetData></worksheet>");
            if (strings is not null)
            {
                Part("xl/sharedStrings.xml", strings);
            }
        }
        return bytes.ToArray();
    }
}
