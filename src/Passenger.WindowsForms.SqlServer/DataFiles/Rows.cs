namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>A column as a table's rows hold it.</summary>
/// <param name="Id">Its number in its table.</param>
/// <param name="At">Where it begins in a row, or for one of no fixed length which of those it is, less than 0.</param>
/// <param name="Bit">For a bit, which of its byte.</param>
/// <param name="Place">Which of a row's marks says that it is NULL, from 1.</param>
/// <param name="Type">SQL Server's number of its type.</param>
/// <param name="Preset">What a row written before the column was added has in it.</param>
internal sealed record Stored(int Id, int At, int Bit, int Place, byte Type, int Length, byte Precision, byte Scale, byte[]? Preset);

/// <summary>Rows as the pages of a file hold them, each value's own bytes by its column.</summary>
internal sealed class Rows(DataFile file)
{
    /// <summary>The one mark what a long value is kept in has: its kind among rows.</summary>
    private const int Plain = 0x08;

    private const int HasMarks = 0x10, HasVarying = 0x20, Elsewhere = 0x8000;

    /// <summary>The kinds of a row: one where it was written, one moved from there, what tells where one was moved to, and what is deleted.</summary>
    private const int Written = 0, Moved = 1, MovedTo = 2, Deleted = 6;

    /// <param name="isApps">Whether the table is the app's: the server's own are held to what they come to say instead.</param>
    public IEnumerable<byte[]?[]> Of(int map, ulong unit, IReadOnlyList<Stored> columns, bool isApps)
    {
        foreach (int number in map == 0 ? [] : file.PagesOf(map, unit))
        {
            byte[] page = file.Page(number);
            // The pages of an index above a table's rows are among them.
            if (page[1] != DataFile.OfRows || page[3] != 0)
            {
                continue;
            }
            if (DataFile.Unit(page) != unit)
            {
                throw UnreadException.Damaged(number);
            }
            const int OfVersions = 0x2000;
            file.Hold(!isApps || (DataFile.Short(page, 4) & OfVersions & ~file.Known.PageMarks) == 0, $"SNAPSHOT_ISOLATION");
            file.Hold(!isApps || (DataFile.Short(page, 4) & ~file.Known.PageMarks) == 0 && page[2] == 0, $"page marks {page[2]:X2}{DataFile.Short(page, 4):X4}");
            for (int slot = 0; slot < DataFile.Slots(page); slot++)
            {
                if (DataFile.Slot(page, slot) is not 0 and var at && Row(page, at, columns, number) is { } row)
                {
                    yield return row;
                }
            }
        }
    }

    private byte[]?[]? Row(byte[] page, int at, IReadOnlyList<Stored> columns, int number)
    {
        try
        {
            ReadOnlySpan<byte> row = page.AsSpan(at);
            const int OfKind = 0x0E, Versioned = 0x40;
            int kind = row[0] >> 1 & 7;
            // Of what tells where a row was moved to, the second byte is of that place already.
            file.Hold((row[0] & Versioned & ~file.Known.RowMarks) == 0, $"SNAPSHOT_ISOLATION");
            file.Hold((row[0] & ~(file.Known.RowMarks | OfKind)) == 0 && (kind == MovedTo || row[1] == 0), $"row marks {row[1]:X2}{row[0]:X2}");
            file.Hold(kind is not (Moved or MovedTo) || file.Known.HasMoved, $"moved rows");
            switch (kind)
            {
                case Written or Moved:
                    break;
                case MovedTo or Deleted:
                    return null;
                default:
                    throw UnreadException.Damaged(number);
            }
            int next = DataFile.Short(row, 2), marked = 0, marks = 0, varying = 0, ends = 0;
            if ((row[0] & HasMarks) != 0)
            {
                (marked, marks) = (DataFile.Short(row, next), next + 2);
                next = marks + (marked + 7) / 8;
            }
            if ((row[0] & HasVarying) != 0)
            {
                (varying, ends) = (DataFile.Short(row, next), next + 2);
            }
            byte[]?[] values = new byte[columns.Count][];
            for (int i = 0; i < values.Length; i++)
            {
                Stored column = columns[i];
                int place = column.Place - 1;
                values[i] = place >= marked ? column.Preset
                    : (row[marks + place / 8] >> place % 8 & 1) != 0 ? null
                    : column.At <= 0 ? -column.At - 1 is var which && which < varying ? Varying(row, ends, varying, which) : []
                    : column.Type == Contents.Bit ? [(byte)(row[column.At] >> column.Bit & 1)]
                    : row.Slice(column.At, column.Length).ToArray();
            }
            return values;
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            throw UnreadException.Damaged(number);
        }
    }

    private byte[] Varying(ReadOnlySpan<byte> row, int ends, int varying, int which)
    {
        int from = which == 0 ? ends + 2 * varying : DataFile.Short(row, ends + 2 * (which - 1)) & ~Elsewhere, end = DataFile.Short(row, ends + 2 * which);
        ReadOnlySpan<byte> own = row[from..(end & ~Elsewhere)];
        return (end & Elsewhere) == 0 ? own.ToArray() : Pointed(own);
    }

    /// <summary>A value kept off its row, which has only where it is: whole in one place, or where each of its first parts is.</summary>
    private byte[] Pointed(ReadOnlySpan<byte> row)
    {
        const int OfText = 16, First = 12, Each = 12;
        MemoryStream all = new();
        HashSet<(int, int)> met = [];
        if (row.Length == OfText)
        {
            Add(all, DataFile.Number(row, 8), DataFile.Short(row, 14), met, 0);
            return all.ToArray();
        }
        if (row[0] is not (2 or 4))
        {
            throw UnreadException.Holds(FormattableString.Invariant($"a long value's row of kind {row[0]}"));
        }
        for (int at = First; at + Each <= row.Length; at += Each)
        {
            int page = DataFile.Number(row, at + 4);
            Add(all, page, DataFile.Short(row, at + 10), met, 0);
            Hold(all, DataFile.Whole(row, at), page);
        }
        return all.ToArray();
    }

    /// <summary>What has been read of a value has to end where its parts say, each of them read once: neither a circle nor a gap goes unseen.</summary>
    private static void Hold(MemoryStream all, ulong end, int page)
    {
        if ((ulong)all.Length != end)
        {
            throw UnreadException.Damaged(page);
        }
    }

    private void Add(MemoryStream all, int number, int slot, HashSet<(int, int)> met, int depth)
    {
        const int Deepest = 16, Small = 0, Inner = 2, Part = 3, Root = 5;
        byte[] page = file.Page(number);
        if (page[1] is not (DataFile.OfLongMixed or DataFile.OfLongTree) || DataFile.Slot(page, slot) is 0 || depth > Deepest || !met.Add((number, slot)))
        {
            throw UnreadException.Damaged(number);
        }
        file.Hold((DataFile.Short(page, 4) & ~file.Known.LongMarks) == 0 && page[2] == 0, $"long value's page marks {page[2]:X2}{DataFile.Short(page, 4):X4}");
        try
        {
            ReadOnlySpan<byte> row = page.AsSpan(DataFile.Slot(page, slot));
            int kind = DataFile.Short(row, 12);
            file.Hold(file.Known.LongKinds.Contains(kind) && (row[0] & ~Plain) == 0 && row[1] == 0, $"long value of kind {kind}, marks {row[1]:X2}{row[0]:X2}");
            switch (kind)
            {
                case Small:
                    all.Write(row.Slice(20, DataFile.Short(row, 14)));
                    break;
                case Part:
                    all.Write(row[14..DataFile.Short(row, 2)]);
                    break;
                case Inner or Root:
                    long before = all.Length;
                    for (int i = 0; i < DataFile.Short(row, 16); i++)
                    {
                        int link = kind == Inner ? 20 + i * 16 : 24 + i * 12, to = kind == Inner ? link + 8 : link + 4;
                        Add(all, DataFile.Number(row, to), DataFile.Short(row, to + 6), met, depth + 1);
                        Hold(all, (ulong)before + (kind == Inner ? DataFile.Long(row, link) : DataFile.Whole(row, link)), number);
                    }
                    break;
            }
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            throw UnreadException.Damaged(number);
        }
    }
}
