using System.Globalization;
using System.Text;
using System.Xml;
using Passenger.Core;

namespace Passenger.App.Tables;

/// <summary>An Excel workbook (.xlsx, .xlsm) read for showing: its visible sheets' names, each sheet's cells read only when
/// it is chosen, with their numbers formatted as the sheet's styles say. Its parts are read straight from the zip with an
/// XmlReader, nothing kept but the shared strings and the formats, each part unpacked never past <see cref="MostUnpacked"/>:
/// a workbook with a part past it is refused, saying so, never shown cut short.</summary>
public sealed class Workbook
{
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Excel's last column, XFD: a cell past it is not a cell.</summary>
    private const int LastColumn = 16384;

    /// <summary>Excel's last row: a row numbered past it (in a damaged or hostile file) would make millions of rows of nothing.</summary>
    private const int LastRow = 1_048_576;

    /// <summary>The most a part of a workbook unpacks to, 256 MB: four times the largest CSV the table view opens
    /// (<c>OpenDocument.LargestText</c>), as a sheet's XML takes about four times a CSV's bytes for the same cells, some eight
    /// million cells of numbers. Read to it, the densest part holds about 1.3 GB at its peak (a sheet's cells at 24 bytes each,
    /// a shared string at 2 bytes a character), the most the window spares however few bytes the part is packed in.</summary>
    public const long MostUnpacked = 256L << 20;

    private readonly string name;
    private readonly Func<Stream> open;
    private readonly long most;
    private readonly string[] strings;
    private readonly CellFormat[] formats;
    private readonly bool from1904;

    private Workbook(string name, Func<Stream> open, long most, IReadOnlyList<(string Name, string Part)> sheets, string[] strings, CellFormat[] formats, bool from1904)
    {
        this.name = name;
        this.open = open;
        this.most = most;
        Sheets = sheets;
        this.strings = strings;
        this.formats = formats;
        this.from1904 = from1904;
    }

    /// <summary>The sheets Excel shows, in its order, with the zip part each is in.</summary>
    public IReadOnlyList<(string Name, string Part)> Sheets { get; }

    /// <summary>Whether a file is a workbook the table view reads.</summary>
    public static bool IsWorkbook(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".xlsx" or ".xlsm";

    /// <summary>Reads a workbook's sheets, strings and styles; its sheets' cells are <see cref="ReadSheet"/>'s. The file is
    /// read sharing writes and deletes, so Excel saving it meanwhile is never refused.</summary>
    public static Workbook Open(string path) =>
        Read(Path.GetFileName(path), () => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16));

    /// <summary>Reads a workbook from the stream <paramref name="open"/> gives, asked for a new one at each sheet read, each
    /// part unpacked never past <paramref name="most"/> (<see cref="MostUnpacked"/>, a test's own smaller);
    /// <paramref name="name"/> names it where it is damaged or larger.</summary>
    public static Workbook Read(string name, Func<Stream> open, long most = MostUnpacked)
    {
        try
        {
            return ReadParts(name, open, most);
        }
        catch (PastMostException past)
        {
            throw LargerThanOpened(name, past);
        }
    }

    private static Workbook ReadParts(string name, Func<Stream> open, long most)
    {
        using ZipEntries zip = ZipEntries.Read(open());
        Dictionary<string, ZipEntry> parts = Parts(zip);
        Dictionary<string, string> targets = [];
        if (parts.TryGetValue("xl/_rels/workbook.xml.rels", out ZipEntry? rels))
        {
            using XmlReader reader = Reader(rels, most);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship"
                    && reader.GetAttribute("Id") is { } id && reader.GetAttribute("Target") is { } target)
                {
                    targets[id] = target.StartsWith('/') ? target[1..] : "xl/" + target;
                }
            }
        }
        List<(string, string)> sheets = [];
        bool from1904 = false;
        ZipEntry book = parts.GetValueOrDefault("xl/workbook.xml") ?? throw new MalformedException(TableWords.NoWorkbookPart(Words.Verbatim(name)));
        using (XmlReader reader = Reader(book, most))
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }
                if (reader.LocalName == "workbookPr")
                {
                    from1904 = reader.GetAttribute("date1904") is "1" or "true";
                }
                else if (reader.LocalName == "sheet" && reader.GetAttribute("state") is null or "visible"
                    && reader.GetAttribute("id", Relations) is { } id && targets.TryGetValue(id, out string? part))
                {
                    sheets.Add((reader.GetAttribute("name") ?? part, part));
                }
            }
        }
        string[] strings = parts.TryGetValue("xl/sharedStrings.xml", out ZipEntry? shared) ? SharedStrings(shared, most) : [];
        CellFormat[] formats = parts.TryGetValue("xl/styles.xml", out ZipEntry? styles) ? Styles(styles, most) : [];
        return new Workbook(name, open, most, sheets, strings, formats, from1904);
    }

    /// <summary>One sheet's cells, from A1 to the last cell it has, each row holding only the cells it has.</summary>
    public SheetTable ReadSheet(int index)
    {
        try
        {
            return Cells(index);
        }
        catch (PastMostException past)
        {
            throw LargerThanOpened(name, past);
        }
    }

    /// <summary>A sheet's cells, an empty one (a format alone) kept only as the columns it reaches, as a row's column with no
    /// cell is empty as it is drawn.</summary>
    private SheetTable Cells(int index)
    {
        using ZipEntries zip = ZipEntries.Read(open());
        if (!Parts(zip).TryGetValue(Sheets[index].Part, out ZipEntry? entry))
        {
            throw new MalformedException(TableWords.NoPart(Words.Verbatim(name), Words.Verbatim(Sheets[index].Part)));
        }
        List<SheetCell> cells = [];
        List<int> rows = [];
        int columns = 0;
        using XmlReader reader = Reader(entry, most);
        int row = -1;
        int column = -1;
        // The column of the row's last cell taken, and the last row taking one, empty or not.
        int last = -1;
        int held = -1;
        bool inRow = false;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }
            if (reader.LocalName == "row")
            {
                // A row's number may skip empty rows, which are kept as rows of no cells.
                int number = int.TryParse(reader.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out int r) ? r - 1 : row + 1;
                // Rows come in order; one numbered at or before the last, or past Excel's last, is no row of the sheet.
                inRow = number > row && number < LastRow;
                if (!inRow)
                {
                    continue;
                }
                while (row < number)
                {
                    row++;
                    rows.Add(cells.Count);
                }
                column = -1;
                last = -1;
            }
            else if (reader.LocalName == "c" && inRow)
            {
                column = reader.GetAttribute("r") is { } at ? ColumnOf(at) : column + 1;
                // Cells come in order; one at or before the row's last, or past Excel's last column, is no cell of the row.
                if (column is < 0 or >= LastColumn || column <= last)
                {
                    continue;
                }
                last = column;
                held = row;
                string? type = reader.GetAttribute("t");
                // Held at the styles' count, so a damaged file's vast style never overflows a cell's kind.
                int style = int.TryParse(reader.GetAttribute("s"), NumberStyles.None, CultureInfo.InvariantCulture, out int s) ? Math.Min(s, formats.Length) : 0;
                if (Cell(reader, column, type, style) is { Kind: not 0 } cell)
                {
                    cells.Add(cell);
                }
                columns = Math.Max(columns, column + 1);
            }
        }
        // Rows after the last with a cell (a format applied to whole rows) show nothing, so they go.
        rows.RemoveRange(held + 1, rows.Count - held - 1);
        rows.Add(cells.Count);
        return new SheetTable(this, [.. cells], [.. rows], columns);
    }

    /// <summary>A cell's value as its type says, read from the reader on its <c>c</c> element.</summary>
    private SheetCell Cell(XmlReader reader, int column, string? type, int style)
    {
        if (reader.IsEmptyElement)
        {
            return SheetCell.Of(column, null);
        }
        string? value = null;
        StringBuilder? inline = null;
        int depth = reader.Depth;
        reader.Read();
        // Left on the cell's end, so the sheet's loop reads on from the next cell; a value read moves past its own end.
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "v")
            {
                value = reader.ReadElementContentAsString();
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t" && type == "inlineStr")
            {
                (inline ??= new StringBuilder()).Append(reader.ReadElementContentAsString());
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "rPh")
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }
        return type switch
        {
            "s" => SheetCell.Of(column, int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < strings.Length ? strings[index] : null),
            "inlineStr" => SheetCell.Of(column, inline?.ToString()),
            "str" or "e" => SheetCell.Of(column, value),
            "b" => SheetCell.Of(column, value is null ? null : value == "1" ? "TRUE" : "FALSE"),
            "d" => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime date) && date.Year >= CellFormat.FirstSerialYear
                ? SheetCell.Date(column, date.ToOADate() - (from1904 ? CellFormat.Day1904 : 0), style) : SheetCell.Of(column, value),
            _ => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? SheetCell.Number(column, number, style) : SheetCell.Of(column, value),
        };
    }

    /// <summary>A number cell's value as its style formats it; a date written as one shows as a date whatever its style.</summary>
    internal string Format(SheetCell cell)
    {
        CellFormat format = cell.Style < formats.Length ? formats[cell.Style] : CellFormat.General;
        if (cell.IsDate && !format.ShowsDate)
        {
            format = cell.Value % 1 == 0 ? CellFormat.ShortDate : CellFormat.ShortDateTime;
        }
        return format.Show(cell.Value, from1904);
    }

    /// <summary>The column of a cell reference ("BC12" is 54), or -1 for none.</summary>
    private static int ColumnOf(string reference)
    {
        int column = 0;
        int i = 0;
        for (; i < reference.Length && char.IsAsciiLetter(reference[i]); i++)
        {
            column = column * 26 + (char.ToUpperInvariant(reference[i]) - 'A' + 1);
        }
        return i == 0 ? -1 : column - 1;
    }

    /// <summary>The shared strings, each its runs' text joined; phonetic runs (rPh) left out, as Excel shows them. A string of
    /// one run is kept as read, never copied.</summary>
    private static string[] SharedStrings(ZipEntry entry, long most)
    {
        List<string> strings = [];
        using XmlReader reader = Reader(entry, most);
        // The string's text while it is one run, and its runs joined once a second comes.
        string? run = null;
        StringBuilder? runs = null;
        reader.MoveToContent();
        // A text read moves past its own end, so the loop reads on only where nothing was read.
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                run = null;
                runs = null;
                if (reader.IsEmptyElement)
                {
                    strings.Add(string.Empty);
                }
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "rPh")
            {
                reader.Skip();
                continue;
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t")
            {
                string read = reader.ReadElementContentAsString();
                if (runs is not null)
                {
                    runs.Append(read);
                }
                else if (run is null)
                {
                    run = read;
                }
                else
                {
                    runs = new StringBuilder(run).Append(read);
                }
                continue;
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "si")
            {
                strings.Add(runs?.ToString() ?? run ?? string.Empty);
            }
            reader.Read();
        }
        return [.. strings];
    }

    /// <summary>Each cell style's number format (cellXfs, by index), from the custom formats and Excel's built-in ones.</summary>
    private static CellFormat[] Styles(ZipEntry entry, long most)
    {
        Dictionary<int, string> custom = [];
        List<CellFormat> formats = [];
        Dictionary<int, CellFormat> made = [];
        using XmlReader reader = Reader(entry, most);
        bool inCellXfs = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "cellXfs")
            {
                break;
            }
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }
            if (reader.LocalName == "numFmt" && int.TryParse(reader.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out int id)
                && reader.GetAttribute("formatCode") is { } code)
            {
                custom[id] = code;
            }
            else if (reader.LocalName == "cellXfs")
            {
                inCellXfs = true;
            }
            else if (inCellXfs && reader.LocalName == "xf")
            {
                int format = int.TryParse(reader.GetAttribute("numFmtId"), CultureInfo.InvariantCulture, out int f) ? f : 0;
                if (!made.TryGetValue(format, out CellFormat? cellFormat))
                {
                    cellFormat = custom.TryGetValue(format, out string? code2) ? CellFormat.Parse(code2) : CellFormat.BuiltIn(format);
                    made[format] = cellFormat;
                }
                formats.Add(cellFormat);
            }
        }
        return [.. formats];
    }

    private static Dictionary<string, ZipEntry> Parts(ZipEntries zip)
    {
        Dictionary<string, ZipEntry> parts = new(StringComparer.OrdinalIgnoreCase);
        foreach (ZipEntry entry in zip.Entries)
        {
            parts[entry.Path.Replace('\\', '/')] = entry;
        }
        return parts;
    }

    private static XmlReader Reader(ZipEntry entry, long most) =>
        XmlReader.Create(entry.Open(most), new XmlReaderSettings { IgnoreComments = true, IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true });

    /// <summary>Why a workbook with a part past the most is not read: it is larger than Passenger opens.</summary>
    private static RefusedOperationException LargerThanOpened(string name, PastMostException past) =>
        new(TableWords.LargerThanOpened(Words.Verbatim(name), past.Named, Sizes.Words(past.Most)), past);
}

/// <summary>A sheet's cell at its column: nothing, its text, or a number with the cell style that formats it, which may be
/// a date written as one (its serial in the workbook's date system).</summary>
public readonly record struct SheetCell(int Column, string? Text, double Value, int Kind)
{
    /// <summary>A text cell's <see cref="Kind"/>; a number's is its style plus one, a date's its style plus two negated,
    /// and an empty cell's 0.</summary>
    private const int TextKind = -1;

    public bool IsNumber => Kind is > 0 or < TextKind;

    /// <summary>Whether the cell's number was written as a date, so shown as one whatever its style.</summary>
    public bool IsDate => Kind < TextKind;

    public int Style => IsDate ? -Kind - 2 : Kind - 1;

    public static SheetCell Of(int column, string? text) => new(column, text, 0, text is null ? 0 : TextKind);

    public static SheetCell Number(int column, double value, int style) => new(column, null, value, style + 1);

    public static SheetCell Date(int column, double serial, int style) => new(column, null, serial, -style - 2);
}

/// <summary>A sheet's cells as rows, each row's cells in one array in their columns' order, so a row costs the cells it has
/// and a column it has none in is empty only as it is drawn; a number formatted only when it is drawn.</summary>
public sealed class SheetTable(Workbook book, SheetCell[] cells, int[] rows, int columns) : Table
{
    public override int RowCount => rows.Length - 1;

    public override int ColumnCount => columns;

    public override string Cell(int row, int column)
    {
        int at = At(row, column);
        if (at < 0)
        {
            return string.Empty;
        }
        SheetCell cell = cells[at];
        return cell.IsNumber ? book.Format(cell) : cell.Text ?? string.Empty;
    }

    public override bool IsNumber(int row, int column)
    {
        int at = At(row, column);
        return at >= 0 && cells[at].IsNumber;
    }

    /// <summary>A cell as a sort compares it: a number by its value, a date's too (its serial day), so a column of dates
    /// sorts by when they are; text as shown.</summary>
    public override CellValue ValueOf(int row, int column)
    {
        int at = At(row, column);
        return at < 0 ? new CellValue(CellKind.Empty)
            : cells[at].IsNumber ? new CellValue(CellKind.Number, cells[at].Value)
            : string.IsNullOrEmpty(cells[at].Text) ? new CellValue(CellKind.Empty)
            : new CellValue(CellKind.Text);
    }

    /// <summary>Where a row's cell in a column is among the cells, or -1 where the row has none there.</summary>
    private int At(int row, int column)
    {
        int start = rows[row];
        int end = rows[row + 1];
        // A row with no gap before the column holds it at its own place.
        int direct = start + column;
        if (direct < end && cells[direct].Column == column)
        {
            return direct;
        }
        int at = start + Passenger.Core.Sorted.FirstAtOrAfter<SheetCell, int>(cells.AsSpan(start, end - start), static c => c.Column, column);
        return at < end && cells[at].Column == column ? at : -1;
    }
}
