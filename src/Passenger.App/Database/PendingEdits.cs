using System.Collections;
using System.Collections.Immutable;
using System.Globalization;
using Passenger.App.Containers;
using Passenger.App.Tables;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A row by its primary key's values, as read, equal to another holding the same values.</summary>
public sealed class RowKey(object?[] values) : IEquatable<RowKey>
{
    public object?[] Values { get; } = values;

    public bool Equals(RowKey? other) => other is not null && Values.Length == other.Values.Length
        && Values.Zip(other.Values).All(pair => PendingEdits.Same(pair.First, pair.Second));

    public override bool Equals(object? obj) => Equals(obj as RowKey);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (object? value in Values)
        {
            hash.Add(value is null ? 0 : Convert.ToString(value, CultureInfo.InvariantCulture)?.GetHashCode(StringComparison.Ordinal) ?? 0);
        }
        return hash.ToHashCode();
    }

    public override string ToString() => ContainerSecrets.InSaid(string.Join(", ", Values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture))));
}

/// <summary>What a table's row is, as its words choose by it: a table's row, a collection's document, DynamoDB's item.</summary>
public static class DatabaseNouns
{
    public const string Row = "row";
    public const string Document = "document";
    public const string Item = "item";
}

/// <summary>A write whose answer never came, as the connection failed while it was being saved: it may have been written or not, which only the database as it is
/// now can tell, so it is never said to have failed. <paramref name="oneOfSeveral"/> where those before it are known to be written.</summary>
public sealed class WriteUnknown(Words why, Exception cause, bool oneOfSeveral = false)
    : InvalidOperationException(DatabaseWords.WriteUnknown(oneOfSeveral ? "true" : "false", why).English, cause), IWordedFailure
{
    public Words Why { get; } = DatabaseWords.WriteUnknown(oneOfSeveral ? "true" : "false", why);
}

/// <summary>A submission that wrote some of its changes before a failure or Stop ended it, as no transaction held them
/// together: those not written, which still wait, and what ended it.</summary>
public sealed class PartlyWritten(PendingEdits left, Words why, Exception cause) : InvalidOperationException(why.English, cause), IWordedFailure
{
    public Words Why { get; } = why;

    public PendingEdits Left { get; } = left;
}

/// <summary>A row of the table changed: as it was read, and the text written in each of its cells changed, by column (null
/// for NULL).</summary>
public sealed record ChangedRow(object?[] Read, ImmutableDictionary<int, string?> Written);

/// <summary>A row added, the text written in each of its cells given (null for NULL), the rest left to their defaults.</summary>
public sealed record AddedRow(int Id, ImmutableDictionary<int, string?> Written);

/// <summary>A table's changes not yet written: its rows changed and deleted, by their primary keys and as each was read, and
/// its rows added, in the table's columns' order. Each edit makes a new set, so Undo and Redo go back to the one before.</summary>
public sealed record PendingEdits
{
    public static readonly PendingEdits None = new();

    public ImmutableDictionary<RowKey, ChangedRow> Changed { get; init; } = ImmutableDictionary<RowKey, ChangedRow>.Empty;
    public ImmutableDictionary<RowKey, object?[]> Deleted { get; init; } = ImmutableDictionary<RowKey, object?[]>.Empty;
    public ImmutableList<AddedRow> Added { get; init; } = [];

    public bool IsEmpty => Changed.IsEmpty && Deleted.IsEmpty && Added.IsEmpty;

    /// <summary>How many it changes, deletes and adds, as words of what a row is (<paramref name="noun"/>: row, document or
    /// item), each count said apart (2 rows changed, 1 row deleted).</summary>
    public Words Counted(string noun) => IsEmpty ? DatabaseWords.NoChanges
        : new[] { (Changed.Count, (Func<string, double, Words>)DatabaseWords.RowsChanged), (Deleted.Count, DatabaseWords.RowsDeleted), (Added.Count, DatabaseWords.RowsAdded) }
            .Where(c => c.Item1 > 0).Select(c => c.Item2(noun, c.Item1)).Aggregate(Clauses.Beside);

    /// <summary>How many it changes, deletes and adds, said in a line of what a row is: Not submitted: 2 rows changed.</summary>
    public Words Pending(string noun) => IsEmpty ? DatabaseWords.NoChangesPending : DatabaseWords.ChangesPending(Counted(noun));

    /// <summary>How many it changed, deleted and added once written, said in a line of what a row is.</summary>
    public Words Written(string noun) => IsEmpty ? DatabaseWords.NoChangesWritten : DatabaseWords.ChangesWritten(Counted(noun));

    /// <summary>What of it was written where <paramref name="left"/> still waits, counted in words of what a row is.</summary>
    public Words Besides(PendingEdits left, string noun) => (this with
    {
        Changed = Changed.RemoveRange(left.Changed.Keys),
        Deleted = Deleted.RemoveRange(left.Deleted.Keys),
        Added = Added.RemoveAll(left.Added.Contains),
    }).Counted(noun);

    /// <summary>Why each text written that doesn't fit its column doesn't, with its row's key, null for a row added.</summary>
    public IReadOnlyList<(RowKey? Key, Words Why)> Unfit(IReadOnlyList<ColumnFit> fits)
    {
        return
        [
            .. Changed.SelectMany(row => Of(row.Value.Written).Select(why => ((RowKey?)row.Key, why))),
            .. Added.SelectMany(row => Of(row.Written).Select(why => ((RowKey?)null, why))),
        ];

        IEnumerable<Words> Of(ImmutableDictionary<int, string?> written) =>
            written.OrderBy(cell => cell.Key).Where(cell => cell.Key < fits.Count).Select(cell => fits[cell.Key].WhyNot(cell.Value)).OfType<Words>();
    }

    /// <summary>A cell of a row read written, or put back as read where what is written is <paramref name="asRead"/>.</summary>
    public PendingEdits Write(RowKey key, object?[] read, int column, string? text, bool asRead)
    {
        ChangedRow row = Changed.GetValueOrDefault(key) ?? new ChangedRow(read, ImmutableDictionary<int, string?>.Empty);
        ImmutableDictionary<int, string?> written = asRead ? row.Written.Remove(column) : row.Written.SetItem(column, text);
        return this with { Changed = written.IsEmpty ? Changed.Remove(key) : Changed.SetItem(key, row with { Written = written }) };
    }

    /// <summary>A cell of a row added written; a new row added where <paramref name="id"/> is none of them.</summary>
    public PendingEdits WriteAdded(int id, int column, string? text)
    {
        int at = Added.FindIndex(a => a.Id == id);
        return at < 0 ? this with { Added = Added.Add(new AddedRow(id, ImmutableDictionary<int, string?>.Empty.SetItem(column, text))) }
            : this with { Added = Added.SetItem(at, Added[at] with { Written = Added[at].Written.SetItem(column, text) }) };
    }

    /// <summary>Rows read deleted, their cells' changes with them, and rows added taken out.</summary>
    public PendingEdits Delete(IEnumerable<(RowKey Key, object?[] Read)> read, IEnumerable<int> added) => this with
    {
        Deleted = Deleted.SetItems(read.Select(r => KeyValuePair.Create(r.Key, r.Read))),
        Changed = Changed.RemoveRange(read.Select(r => r.Key)),
        Added = Added.RemoveAll(a => added.Contains(a.Id)),
    };

    /// <summary>Whether two values read are the same: arrays and bytes by what they hold, a type of no value equality by its words.</summary>
    public static bool Same(object? a, object? b) => (a, b) switch
    {
        (null or DBNull, null or DBNull) => true,
        (null or DBNull, _) or (_, null or DBNull) => false,
        (IStructuralEquatable, _) => StructuralComparisons.StructuralEqualityComparer.Equals(a, b),
        _ when a.GetType() != b.GetType() => false,
        (string or ValueType, _) => a.Equals(b),
        _ => Convert.ToString(a, CultureInfo.InvariantCulture) == Convert.ToString(b, CultureInfo.InvariantCulture),
    };
}

/// <summary>A page of a table's rows with its changes not yet written laid over it: each cell changed showing what was
/// written, the rows deleted marked, the rows added after the page's and an empty row last that a cell written in adds.
/// A table that takes no change (no primary key, a view, a read-only connection) has no empty row and no cell written.
/// One per page read, its changes set as they change, so the grid keeps its columns' widths.</summary>
public sealed class PendingTable(DatabaseRows page, PendingEdits edits, bool editable) : Table
{
    public DatabaseRows Page { get; } = page;
    public PendingEdits Edits { get; set; } = edits;
    public bool Editable { get; set; } = editable;

    public override int RowCount => Page.RowCount + Edits.Added.Count + (Editable && Grows ? 1 : 0);

    /// <summary>Whether rows may be added and deleted, as a Redis string's one value may not.</summary>
    private bool Grows => Page.Schema is not { RowsFixed: true };
    public override int RecordCount => Page.RowCount + Edits.Added.Count;
    public override int ColumnCount => Page.ColumnCount;
    public override string Header(int column) => Page.Header(column);
    public override (int Column, bool Descending)? Sort => Page.Sort;

    /// <summary>The row read at a place, null for a row added or the empty row.</summary>
    public bool IsRead(int row) => row < Page.RowCount;

    /// <summary>The row added at a place, null for a row read or the empty row.</summary>
    public AddedRow? AddedAt(int row) => row >= Page.RowCount && row - Page.RowCount < Edits.Added.Count ? Edits.Added[row - Page.RowCount] : null;

    public override bool IsNewRow(int row) => Editable && Grows && row == RowCount - 1;

    /// <summary>A row read's primary key, null where a key's column holds nothing or the table has none.</summary>
    public RowKey? KeyOf(int row)
    {
        if (!IsRead(row) || Page.Schema is not { } schema || !schema.Columns.Any(c => c.Primary))
        {
            return null;
        }
        object?[] values = [.. schema.Columns.Where(c => c.Primary).Select(c => Array.IndexOf(Page.Columns, c.Name) is >= 0 and int at ? Page.Rows[row][at] : null)];
        // A key column past the first may hold null: a Cosmos DB item's partition value, which is a value of its own.
        return values[0] is null ? null : new RowKey(values);
    }

    public override long RowNumber(int row) => Page.RowNumber(row);

    public override string RowLabel(int row) => IsNewRow(row) ? "+" : base.RowLabel(row);

    public override string Cell(int row, int column) => WrittenAt(row, column) is { } text ? ContainerSecrets.InSaid(text)
        : IsRead(row) ? Page.Cell(row, column) : string.Empty;

    public override Func<int, int, string> Cells()
    {
        Func<int, int, string> page = Page.Cells();
        Func<string, string> masking = ContainerSecrets.Masking();
        return (row, column) => row < 0 ? page(row, column) : WrittenAt(row, column) is { } text ? masking(text) : IsRead(row) ? page(row, column) : string.Empty;
    }

    /// <summary>A cell's text as written and not yet submitted, null where nothing is.</summary>
    private string? WrittenAt(int row, int column) =>
        (IsRead(row) ? KeyOf(row) is { } key && Edits.Changed.TryGetValue(key, out ChangedRow? changed) ? changed.Written : null : AddedAt(row)?.Written) is { } written
            && written.TryGetValue(column, out string? text) ? text ?? "NULL" : null;

    /// <summary>A cell's text whole, as <see cref="Cell"/> shows it masked: as written and not yet submitted, else as read.</summary>
    public string Whole(int row, int column) => WrittenAt(row, column) ?? (IsRead(row) ? Page.Text(row, column) : string.Empty);

    /// <summary>A cell's value as written and not yet submitted (its text, or none for NULL), else as read.</summary>
    public override object? ValueAt(int row, int column)
    {
        if (IsRead(row))
        {
            return KeyOf(row) is { } key && Edits.Changed.TryGetValue(key, out ChangedRow? changed) && changed.Written.TryGetValue(column, out string? text)
                ? text : Page.ValueAt(row, column);
        }
        return AddedAt(row) is { } added && added.Written.TryGetValue(column, out string? written) ? written : null;
    }

    public override string TypeOf(int column) => Page.TypeOf(column);

    /// <summary>Each of its columns' fit, which a value written is held to; empty where nothing tells.</summary>
    public IReadOnlyList<ColumnFit> Fits { get; init; } = [];

    /// <summary>Why a value written and not yet submitted doesn't fit its column; null for one as read.</summary>
    public override Words? WhyUnfit(int row, int column)
    {
        if (column >= Fits.Count)
        {
            return null;
        }
        ImmutableDictionary<int, string?>? written = IsRead(row) ? KeyOf(row) is { } key && Edits.Changed.TryGetValue(key, out ChangedRow? changed) ? changed.Written : null
            : AddedAt(row)?.Written;
        return written is not null && written.TryGetValue(column, out string? text) ? Fits[column].WhyNot(text) : null;
    }

    /// <summary>The first cell from the top holding a value written that doesn't fit its column; null where the page has none.</summary>
    public (int Row, int Column)? FirstUnfit()
    {
        for (int row = 0; row < RecordCount; row++)
        {
            for (int column = 0; column < Fits.Count && RowMark(row) is CellMark.Changed or CellMark.Added; column++)
            {
                if (WhyUnfit(row, column) is not null)
                {
                    return (row, column);
                }
            }
        }
        return null;
    }

    public override RowWriter? Inserts(TextWriter into, string lineBreak) => Page.Inserts(into, lineBreak);

    /// <summary>Whether a cell holds a number: as read, or as written where its column holds numbers and the words read as one,
    /// so a value waiting stands where its column's numbers do.</summary>
    public override bool IsNumber(int row, int column)
    {
        string? written = IsRead(row) ? KeyOf(row) is { } key && Edits.Changed.TryGetValue(key, out ChangedRow? changed) && changed.Written.TryGetValue(column, out string? text) ? text : null
            : AddedAt(row) is { } added && added.Written.TryGetValue(column, out string? given) ? given : null;
        if (written is null)
        {
            return IsRead(row) && Page.IsNumber(row, column);
        }
        return double.TryParse(written, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out _)
            && Enumerable.Range(0, Page.RowCount).Any(r => Page.IsNumber(r, column));
    }

    /// <summary>A cell as it stands: one written NULL, one not written as read, a new row's not written yet none.</summary>
    public override bool IsNull(int row, int column) => ValueAt(row, column) is null && !IsAbsent(row, column) && Cell(row, column).Length > 0;

    public override Words UnsortedTitle => Page.UnsortedTitle;

    public override CellValue ValueOf(int row, int column) => IsRead(row) ? Page.ValueOf(row, column) : new CellValue(CellKind.Text);

    /// <summary>A field a read document lacks, until a cell is written in it.</summary>
    public override bool IsAbsent(int row, int column) => IsRead(row) && Page.IsAbsent(row, column)
        && !(KeyOf(row) is { } key && Edits.Changed.TryGetValue(key, out ChangedRow? changed) && changed.Written.ContainsKey(column));

    public override bool IsEditable(int row, int column) => Editable && WhyNotWritten(row, column) is null;

    /// <summary>Why a cell is not written: its row marked to be deleted, a new row's column made by the database, or why its
    /// page's cell is not (<see cref="DatabaseRows.WhyNotWritten"/>); null where it is, once the table takes changes.</summary>
    public override Words? WhyNotWritten(int row, int column)
    {
        if (Page.Schema is not { } schema || schema.Columns.FirstOrDefault(c => c.Name == Page.Columns[column]) is not { } shown)
        {
            return Refusals.CellNotWritten;
        }
        if (!IsRead(row))
        {
            return shown.Generated ? Refusals.GeneratedCellNotWritten(shown.Name) : null;
        }
        return KeyOf(row) is { } key && Edits.Deleted.ContainsKey(key) ? Refusals.DeletedRowNotWritten : Page.WhyNotWritten(row, column);
    }

    /// <summary>What a row is, as its menus name it: a row, a collection's document or DynamoDB's item, the words' choice.</summary>
    public string Noun { get; init; } = DatabaseNouns.Row;

    public override Words? DeleteTitle(int rows) => Editable && Grows ? DatabaseWords.DeleteRows(Noun, rows) : null;

    public override CellMark MarkOf(int row, int column)
    {
        if (!IsRead(row))
        {
            return AddedAt(row) is null ? CellMark.None : CellMark.Added;
        }
        if (KeyOf(row) is not { } key)
        {
            return CellMark.None;
        }
        return Edits.Deleted.ContainsKey(key) ? CellMark.Deleted
            : Edits.Changed.TryGetValue(key, out ChangedRow? changed) && changed.Written.ContainsKey(column) ? CellMark.Changed : CellMark.None;
    }

    public override CellMark RowMark(int row)
    {
        if (!IsRead(row))
        {
            return AddedAt(row) is null ? CellMark.None : CellMark.Added;
        }
        return KeyOf(row) is not { } key ? CellMark.None : Edits.Deleted.ContainsKey(key) ? CellMark.Deleted
            : Edits.Changed.ContainsKey(key) ? CellMark.Changed : CellMark.None;
    }
}
