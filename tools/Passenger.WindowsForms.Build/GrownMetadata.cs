using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text;

namespace Passenger.WindowsForms.Build;

/// <summary>An assembly's metadata (ECMA-335, II.24) with rows, names and signatures added after those it has, which keep their
/// numbers and places: what the assembly's code, its symbols and other assemblies know it by stays true. Where an addition would
/// make an index wider, and so every row it is in, nothing is added and it says so.</summary>
internal sealed class GrownMetadata
{
    private const uint Magic = 0x424A5342;
    private const int VersionAt = 12, FlagsSize = 2, CountsAt = 24, HeapSizesAt = 6, ValidAt = 8;
    private const byte WideStrings = 1, WideGuids = 2, WideBlobs = 4, KnownHeaps = WideStrings | WideGuids | WideBlobs;
    private const string TablesName = "#~", StringsName = "#Strings", BlobsName = "#Blob";

    private readonly byte[] bytes;
    private readonly MetadataReader reader;
    private readonly List<(string Name, byte[] Bytes)> streams = [];
    private readonly int streamsAt;
    private readonly byte heaps;
    private readonly List<byte> strings;
    private readonly List<byte> blobs;
    private readonly SortedDictionary<TableIndex, List<(int Before, byte[] Row)>> added = [];

    public GrownMetadata(byte[] bytes, MetadataReader reader)
    {
        (this.bytes, this.reader) = (bytes, reader);
        ReadOnlySpan<byte> all = bytes;
        int at = VersionAt;
        at += sizeof(int) + BinaryPrimitives.ReadInt32LittleEndian(all[at..]) + FlagsSize;
        streamsAt = at;
        int count = BinaryPrimitives.ReadUInt16LittleEndian(all[at..]);
        at += sizeof(ushort);
        if (BinaryPrimitives.ReadUInt32LittleEndian(all) != Magic)
        {
            throw new EditException("its metadata is not where it says");
        }
        for (int i = 0; i < count; i++)
        {
            (int offset, int size) = (BinaryPrimitives.ReadInt32LittleEndian(all[at..]), BinaryPrimitives.ReadInt32LittleEndian(all[(at + 4)..]));
            string name = Encoding.ASCII.GetString(all[(at + 8)..][..all[(at + 8)..].IndexOf((byte)0)]);
            at += 8 + Padded(name.Length + 1);
            streams.Add((name, all.Slice(offset, size).ToArray()));
        }
        string[] names = [.. streams.Select(stream => stream.Name)];
        if (!names.Contains(TablesName) || !names.Contains(StringsName) || !names.Contains(BlobsName) || names.Distinct().Count() != names.Length || names.Except([TablesName, StringsName, BlobsName, "#US", "#GUID"]).Any())
        {
            throw new EditException($"its metadata is of a kind no compiler of an app writes ({string.Join(", ", names)})");
        }
        heaps = Of(TablesName)[HeapSizesAt];
        if ((heaps & ~KnownHeaps) != 0 || Rows(TableIndex.FieldPtr) + Rows(TableIndex.MethodPtr) + Rows(TableIndex.ParamPtr) + Rows(TableIndex.EncLog) > 0)
        {
            throw new EditException("its metadata is one still being edited");
        }
        (strings, blobs) = ([.. Of(StringsName)], [.. Of(BlobsName)]);
    }

    private byte[] Of(string name) => streams.Single(stream => stream.Name == name).Bytes;

    private static int Padded(int size) => (size + 3) & ~3;

    private int Rows(TableIndex table) => reader.GetTableRowCount(table);

    private int RowsNow(TableIndex table) => Rows(table) + (added.TryGetValue(table, out List<(int, byte[])>? rows) ? rows.Count : 0);

    public int String(string text)
    {
        int at = strings.Count;
        strings.AddRange(Encoding.UTF8.GetBytes(text));
        strings.Add(0);
        return at;
    }

    public int Blob(byte[] blob)
    {
        const int Short = 0x80;
        if (blob.Length >= Short)
        {
            throw new EditException("a signature is longer than any it was made for");
        }
        int at = blobs.Count;
        blobs.Add((byte)blob.Length);
        blobs.AddRange(blob);
        return at;
    }

    /// <summary>A row added after a table's others, or before the one at a place among them; its number.</summary>
    public int Add(TableIndex table, Action<Row> write, int? before = null)
    {
        Row row = new(this);
        write(row);
        byte[] made = row.ToArray();
        if (Rows(table) > 0 && made.Length != reader.GetTableRowSize(table))
        {
            throw new EditException($"a row of its {table} table is {reader.GetTableRowSize(table)} bytes, not {made.Length}");
        }
        if (!added.TryGetValue(table, out List<(int, byte[])>? rows))
        {
            added[table] = rows = [];
        }
        rows.Add((before ?? Rows(table), made));
        return RowsNow(table);
    }

    /// <summary>Writes a row there is anew, as wide as it was.</summary>
    /// <param name="row">Its number, from 1.</param>
    public void Rewrite(TableIndex table, int row, Action<Row> write)
    {
        Row made = new(this);
        write(made);
        byte[] now = made.ToArray();
        int size = reader.GetTableRowSize(table);
        if (now.Length > size || row < 1 || row > Rows(table))
        {
            throw new EditException($"a row of its {table} table is {size} bytes, not {now.Length}");
        }
        now.CopyTo(bytes, reader.GetTableMetadataOffset(table) + ((row - 1) * size));
    }

    /// <summary>The row that says how a field or an argument is handed over; 0 where none does.</summary>
    public int RowOfMarshalling(EntityHandle of)
    {
        int size = reader.GetTableRowSize(TableIndex.FieldMarshal), start = reader.GetTableMetadataOffset(TableIndex.FieldMarshal);
        int parent = Tables.Tag(Tables.HasFieldMarshal, of.Kind == HandleKind.Parameter ? TableIndex.Param : TableIndex.Field, MetadataTokens.GetRowNumber(of));
        for (int row = 1; row <= Rows(TableIndex.FieldMarshal); row++)
        {
            if (Read(start + ((row - 1) * size), Tables.IsWide(Tables.HasFieldMarshal, Rows)) == parent)
            {
                return row;
            }
        }
        return 0;
    }

    /// <summary>A row as it is written: its numbers, and its indexes as wide as this metadata's are.</summary>
    internal sealed class Row(GrownMetadata metadata)
    {
        private readonly List<byte> written = [];

        public byte[] ToArray() => [.. written];

        public Row Short(int value)
        {
            written.AddRange([(byte)value, (byte)(value >> 8)]);
            return this;
        }

        public Row Long(int value) => Short(value).Short(value >> 16);

        private Row Index(int value, bool isWide) => isWide ? Long(value) : Short(value);

        public Row String(int at) => Index(at, (metadata.heaps & WideStrings) != 0);

        public Row Blob(int at) => Index(at, (metadata.heaps & WideBlobs) != 0);

        public Row To(TableIndex table, int row) => Index(row, Tables.IsWide(table, metadata.Rows));

        public Row To((int Bits, TableIndex[] Into) index, TableIndex table, int row) => Tagged(index, Tables.Tag(index, table, row));

        /// <summary>A tagged index as it is written in a row there is.</summary>
        public Row Tagged((int Bits, TableIndex[] Into) index, int value) => Index(value, Tables.IsWide(index, metadata.Rows));
    }

    /// <summary>The custom attribute rows are in the order of what they are on: where one on something goes among them.</summary>
    public int PlaceOfAttribute(int parent)
    {
        int size = reader.GetTableRowSize(TableIndex.CustomAttribute);
        int start = reader.GetTableMetadataOffset(TableIndex.CustomAttribute);
        for (int row = 0; row < Rows(TableIndex.CustomAttribute); row++)
        {
            if (Read(start + (row * size), Tables.IsWide(Tables.HasCustomAttribute, Rows)) > parent)
            {
                return row;
            }
        }
        return Rows(TableIndex.CustomAttribute);
    }

    /// <summary>The attribute's kind and what it was given, as a row there is says them.</summary>
    public (int Kind, int Value) AttributeOf(CustomAttributeHandle handle)
    {
        int at = reader.GetTableMetadataOffset(TableIndex.CustomAttribute) + ((MetadataTokens.GetRowNumber(handle) - 1) * reader.GetTableRowSize(TableIndex.CustomAttribute));
        bool wideParent = Tables.IsWide(Tables.HasCustomAttribute, Rows);
        bool wideKind = Tables.IsWide(Tables.CustomAttributeType, Rows);
        at += wideParent ? 4 : 2;
        return (Read(at, wideKind), Read(at + (wideKind ? 4 : 2), (heaps & WideBlobs) != 0));
    }

    private int Read(int at, bool isWide) => isWide ? BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at)) : BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));

    /// <summary>The whole of it, what was added in its place.</summary>
    public byte[] ToArray()
    {
        const int Narrow = 1 << 16;
        bool fits = ((heaps & WideStrings) != 0 || strings.Count < Narrow) && ((heaps & WideBlobs) != 0 || blobs.Count < Narrow);
        if (!fits || !Tables.AreAlike(Rows, RowsNow))
        {
            throw new EditException("it has as many names as fit before its metadata is written another way, and a few more are needed");
        }
        List<byte> root = [.. bytes.AsSpan(0, streamsAt + sizeof(ushort))];
        int headers = streams.Sum(stream => 8 + Padded(stream.Name.Length + 1));
        int at = Padded(root.Count) + headers;
        List<byte> body = [];
        Span<byte> header = stackalloc byte[8];
        foreach ((string name, byte[] before) in streams)
        {
            byte[] now = name switch { TablesName => TablesNow(), StringsName => [.. strings], BlobsName => [.. blobs], _ => before };
            int size = Padded(now.Length);
            BinaryPrimitives.WriteInt32LittleEndian(header, at + body.Count);
            BinaryPrimitives.WriteInt32LittleEndian(header[4..], size);
            root.AddRange(header);
            root.AddRange(Encoding.ASCII.GetBytes(name.PadRight(Padded(name.Length + 1), '\0')));
            body.AddRange(now);
            body.AddRange(new byte[size - now.Length]);
        }
        return [.. root, .. body];
    }

    private byte[] TablesNow()
    {
        byte[] before = Of(TablesName);
        ulong valid = BinaryPrimitives.ReadUInt64LittleEndian(before.AsSpan(ValidAt));
        foreach (TableIndex table in added.Keys)
        {
            valid |= 1UL << (int)table;
        }
        List<byte> written = [.. before.AsSpan(0, CountsAt)];
        BinaryPrimitives.WriteUInt64LittleEndian(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(written)[ValidAt..], valid);
        TableIndex[] tables = [.. Enumerable.Range(0, MetadataTokens.TableCount).Where(table => (valid & (1UL << table)) != 0).Select(table => (TableIndex)table)];
        Span<byte> count = stackalloc byte[4];
        foreach (TableIndex table in tables)
        {
            BinaryPrimitives.WriteInt32LittleEndian(count, RowsNow(table));
            written.AddRange(count);
        }
        foreach (TableIndex table in tables)
        {
            int size = Rows(table) == 0 ? 0 : reader.GetTableRowSize(table);
            int start = Rows(table) == 0 ? 0 : reader.GetTableMetadataOffset(table);
            int from = 0;
            List<(int Before, byte[] Row)> more = added.TryGetValue(table, out List<(int, byte[])>? rows) ? rows : [];
            foreach ((int place, byte[] row) in more.OrderBy(each => each.Before))
            {
                written.AddRange(bytes.AsSpan(start + (from * size), (place - from) * size));
                written.AddRange(row);
                from = place;
            }
            written.AddRange(bytes.AsSpan(start + (from * size), (Rows(table) - from) * size));
        }
        return [.. written];
    }
}
