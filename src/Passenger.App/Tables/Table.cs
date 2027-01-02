using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Tables;

/// <summary>Cells in rows, as the table view draws them: a header for each column and the body's rows below it. A cell's
/// text is made only when asked, so a large file costs its rows' places, not a string per cell.</summary>
public abstract class Table
{
    /// <summary>The body's rows, the header's not counted.</summary>
    public abstract int RowCount { get; }

    /// <summary>The rows that hold something, as the table's size counts them: a row standing empty for a new one left out.</summary>
    public virtual int RecordCount => RowCount;

    public abstract int ColumnCount { get; }

    /// <summary>A cell's text as shown, empty for none.</summary>
    public abstract string Cell(int row, int column);

    /// <summary>Its cells' texts as <see cref="Cell"/> gives them, a column's header at row -1, for one pass over many: what each
    /// needs beside itself (a database's rows, the secrets known now) is read once, as the pass begins, so none is kept past it.</summary>
    public virtual Func<int, int, string> Cells() => (row, column) => row < 0 ? Header(column) : Cell(row, column);

    /// <summary>Whether a cell holds a number, which is drawn against its column's right edge.</summary>
    public abstract bool IsNumber(int row, int column);

    /// <summary>A column's header: a spreadsheet's letters unless the table has a header row of its own.</summary>
    public virtual string Header(int column) => Letters(column);

    /// <summary>The number shown beside a row, counting from 1.</summary>
    public virtual long RowNumber(int row) => row + 1L;

    /// <summary>What is shown beside a row: its number.</summary>
    public virtual string RowLabel(int row) => RowNumber(row).ToString(CultureInfo.InvariantCulture);

    /// <summary>Where a row shown is in the file's own order.</summary>
    public virtual int FileRow(int row) => row;

    /// <summary>Whether a cell's text may be written over in the table, which changes the file.</summary>
    public virtual bool IsEditable(int row, int column) => false;

    /// <summary>Why a cell may not be written over, in the table's words; null where it may be, or where the table names no
    /// reason of its own.</summary>
    public virtual Words? WhyNotWritten(int row, int column) => null;

    /// <summary>Whether a row stands empty for a new one, which a cell written in it makes.</summary>
    public virtual bool IsNewRow(int row) => false;

    /// <summary>What taking some of its rows out of the file is called, null where they cannot be.</summary>
    public virtual Words? DeleteTitle(int rows) => null;

    /// <summary>What a cell shows of a change not yet written: written over, in a row added or in one deleted.</summary>
    public virtual CellMark MarkOf(int row, int column) => CellMark.None;

    /// <summary>Why a cell's value doesn't fit its column, which marks it as an error is marked and is its tip; null where it
    /// fits, or where the table doesn't tell.</summary>
    public virtual Words? WhyUnfit(int row, int column) => null;

    /// <summary>What a row's number shows of the changes not yet written in it.</summary>
    public virtual CellMark RowMark(int row) => CellMark.None;

    /// <summary>A cell as a sort compares it: a number, a date, text, or nothing.</summary>
    public abstract CellValue ValueOf(int row, int column);

    /// <summary>A cell's value as a copy writes it (<see cref="RowWriter"/>): a number, a date, bytes or text as read, null
    /// for none; the text shown where the table holds nothing else.</summary>
    public virtual object? ValueAt(int row, int column) => Cell(row, column);

    /// <summary>A column's type as its database names it, by which a copy writes its values; empty where none does.</summary>
    public virtual string TypeOf(int column) => string.Empty;

    /// <summary>A writer of its rows as SQL inserts into the table they came from, in their database's SQL; null where they
    /// are no database's.</summary>
    public virtual RowWriter? Inserts(TextWriter into, string lineBreak) => null;

    /// <summary>The table as its file has it, whatever order it is shown in.</summary>
    public virtual Table Unsorted => this;

    /// <summary>The table a filter narrowed its rows from, of the same columns, which a grid leaves as wide: itself where none did.</summary>
    public virtual Table NarrowedFrom => this;

    /// <summary>Whether a cell stands for a field its row lacks (a document's), drawn muted apart from any value, null too.</summary>
    public virtual bool IsAbsent(int row, int column) => false;

    /// <summary>Whether a cell holds no value at all, whose NULL is drawn muted and in italics, apart from a text of those letters.</summary>
    public virtual bool IsNull(int row, int column) => false;

    /// <summary>What its rows' order with no sort is called, as the cells' menu offers it.</summary>
    public virtual Words UnsortedTitle => TableWords.FileOrder;

    /// <summary>The column its rows are sorted by and which way; null in the file's own order.</summary>
    public virtual (int Column, bool Descending)? Sort => null;

    /// <summary>Whether a cell's words are drawn muted, as a list's row draws what says least.</summary>
    public virtual bool IsMuted(int row, int column) => false;

    /// <summary>Whether a cell's words are drawn strong, as a list's row draws what sums the others or a method's own name.</summary>
    public virtual bool IsStrong(int row, int column) => false;

    /// <summary>How many of a cell's first characters are drawn muted and plain whatever the rest is, as a list's row draws
    /// a method's type and namespace before its own name.</summary>
    public virtual int MutedBefore(int row, int column) => 0;

    /// <summary>What a row's tip says, its words whole; null for none.</summary>
    public virtual Words? RowTip(int row) => null;

    /// <summary>What a row stands for, the same in the table it is shown again in, so the row chosen stays chosen as the table
    /// is listed again; null where its rows are known by their places alone.</summary>
    public virtual object? StandsFor(int row) => null;

    /// <summary>A spreadsheet's name of a column: A to Z, then AA.</summary>
    public static string Letters(int column)
    {
        Span<char> name = stackalloc char[4];
        int at = name.Length;
        for (int n = column + 1; n > 0; n = (n - 1) / 26)
        {
            name[--at] = (char)('A' + (n - 1) % 26);
        }
        return new string(name[at..]);
    }
}

/// <summary>What a cell or a row shows of a change not yet written.</summary>
public enum CellMark
{
    None,
    Changed,
    Added,
    Deleted,
}

/// <summary>What a cell holds, as a sort compares it.</summary>
public enum CellKind
{
    Empty,
    Number,
    Date,
    Text,
}

/// <summary>A cell as a sort compares it: its kind, and a number's value or a date's ticks, which reach every date
/// <see cref="DateTime"/> reads; text is compared as the cell shows it.</summary>
public readonly record struct CellValue(CellKind Kind, double Value = 0);

/// <summary>A CSV or TSV file's records, read as RFC 4180 reads them: a quoted field may hold the separator, quotes doubled
/// and line breaks. Each field is kept as where it is in the text, unquoted only when drawn.</summary>
public sealed class CsvTable : Table
{
    private readonly string text;

    /// <summary>Each field's start and end in the text, a pair per field, row after row.</summary>
    private readonly int[] fields;

    /// <summary>Where each record's first field is among the pairs, and one past the last record's.</summary>
    private readonly int[] records;

    private readonly int columns;
    private readonly int first;

    private CsvTable(string text, int[] fields, int[] records, int columns, bool header)
    {
        this.text = text;
        this.fields = fields;
        this.records = records;
        this.columns = columns;
        first = header && records.Length > 1 ? 1 : 0;
    }

    public override int RowCount => records.Length - 1 - first;

    public override int ColumnCount => columns;

    public override string Cell(int row, int column) => Field(row + first, column);

    public override bool IsNumber(int row, int column) => Number(Unquoted(row, column)) is not null;

    /// <summary>A field as a sort compares it: a number as <see cref="IsNumber"/> reads one, a date as the system's culture
    /// or the invariant one writes it (ISO 8601's among them), else its text.</summary>
    public override CellValue ValueOf(int row, int column)
    {
        ReadOnlySpan<char> field = Unquoted(row, column);
        if (field.Length == 0)
        {
            return new CellValue(CellKind.Empty);
        }
        if (Number(field) is { } number)
        {
            return new CellValue(CellKind.Number, number);
        }
        const DateTimeStyles Dated = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault;
        if (DateTime.TryParse(field, CultureInfo.CurrentCulture, Dated, out DateTime date) || DateTime.TryParse(field, CultureInfo.InvariantCulture, Dated, out date))
        {
            return new CellValue(CellKind.Date, date.Ticks);
        }
        return new CellValue(CellKind.Text);
    }

    /// <summary>A field's words without the quotes around them or the spaces at their ends; a doubled quote inside is left
    /// as it is, which no number or date holds.</summary>
    private ReadOnlySpan<char> Unquoted(int row, int column)
    {
        ReadOnlySpan<char> field = Span(row + first, column);
        // Quoted as a number with thousands' commas must be ("1,234.50"), and Excel reads it as the number it is.
        if (field.Length > 1 && field[0] == '"' && field[^1] == '"')
        {
            field = field[1..^1];
        }
        return field.Trim();
    }

    private static double? Number(ReadOnlySpan<char> field) =>
        field.Length > 0 && double.TryParse(field, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out double value) ? value : null;

    public override string Header(int column) => first == 1 ? Field(0, column) : Letters(column);

    /// <summary>The separator a file's name says (a tab for .tsv), or for a .csv whichever of comma and semicolon its first
    /// record has more of outside quoted fields, as Excel writes semicolons where the comma is the decimal point. The record
    /// is read as <see cref="Parse"/> reads one, a quoted field's line breaks within it.</summary>
    public static char SeparatorFor(string path, ReadOnlySpan<char> text)
    {
        if (Path.GetExtension(path).Equals(".tsv", StringComparison.OrdinalIgnoreCase))
        {
            return '\t';
        }
        int commas = 0;
        int semicolons = 0;
        int i = 0;
        while (i < text.Length)
        {
            // A field, either separator ending it: quoted only where a quote begins it, then on to its end.
            if (text[i] == '"')
            {
                i = PastQuoted(text, i);
            }
            while (i < text.Length && text[i] is not (',' or ';' or '\r' or '\n'))
            {
                i++;
            }
            if (i == text.Length || text[i] is '\r' or '\n')
            {
                break;
            }
            if (text[i] == ',')
            {
                commas++;
            }
            else
            {
                semicolons++;
            }
            i++;
        }
        return semicolons > commas ? ';' : ',';
    }

    /// <summary>Reads a text's records in one pass; with <paramref name="header"/>, the first is the columns' names.</summary>
    public static CsvTable Parse(string text, char separator, bool header)
    {
        List<int> fields = new(Math.Min(text.Length / 4, 1 << 20));
        List<int> records = [];
        int columns = 0;
        int i = 0;
        int length = text.Length;
        while (i < length)
        {
            int record = fields.Count / 2;
            records.Add(record);
            while (true)
            {
                int start = i;
                if (i < length && text[i] == '"')
                {
                    // Quoted: past its closing quote, then on to the separator or the line's end.
                    i = PastQuoted(text, i);
                }
                while (i < length && text[i] != separator && text[i] != '\n' && text[i] != '\r')
                {
                    i++;
                }
                fields.Add(start);
                fields.Add(i);
                if (i < length && text[i] == separator)
                {
                    // A separator last of all still ends in an empty field, which the next turn adds.
                    i++;
                    continue;
                }
                if (i < length && text[i] == '\r')
                {
                    i++;
                }
                if (i < length && text[i] == '\n')
                {
                    i++;
                }
                break;
            }
            columns = Math.Max(columns, fields.Count / 2 - record);
        }
        records.Add(fields.Count / 2);
        return new CsvTable(text, [.. fields], [.. records], columns, header);
    }

    /// <summary>Just past the quote that closes a quoted field opened at <paramref name="open"/>, the one no other quote
    /// follows, or the text's end where none does.</summary>
    private static int PastQuoted(ReadOnlySpan<char> text, int open)
    {
        int i = open + 1;
        while (i < text.Length)
        {
            int quote = text[i..].IndexOf('"');
            if (quote < 0)
            {
                break;
            }
            quote += i;
            if (quote + 1 < text.Length && text[quote + 1] == '"')
            {
                i = quote + 2;
                continue;
            }
            return quote + 1;
        }
        return text.Length;
    }

    private ReadOnlySpan<char> Span(int record, int column)
    {
        int pair = records[record] + column;
        if (pair >= records[record + 1])
        {
            return [];
        }
        int start = fields[pair * 2];
        return text.AsSpan(start, fields[pair * 2 + 1] - start);
    }

    private string Field(int record, int column)
    {
        ReadOnlySpan<char> field = Span(record, column);
        if (field.Length == 0 || field[0] != '"')
        {
            return field.ToString();
        }
        int close = field.LastIndexOf('"');
        ReadOnlySpan<char> inside = close > 0 ? field[1..close] : field[1..];
        return inside.Contains('"') ? inside.ToString().Replace("\"\"", "\"", StringComparison.Ordinal) : inside.ToString();
    }
}
