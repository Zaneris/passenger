using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Language;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>What is in a file beside rows: a column, a key or an index, a rule or a default, and what is written in SQL.</summary>
internal sealed record FileColumn(int Id, string Name, SqlType Type, bool IsNull, (long Last, long Step, long Seed, bool IsUsed)? Numbers);

/// <param name="Where">The condition of the rows it is over, where it is over some and holds those apart; one that only finds them is over all here.</param>
internal sealed record FileIndex(string Name, bool IsClustered, bool IsUnique, bool IsPrimary, bool IsRule, IReadOnlyList<(string Column, bool IsDown)> Columns, string? Where = null);

internal sealed record FileLink(string Name, IReadOnlyList<string> Columns, string To, IReadOnlyList<string> Theirs, string OnDelete, string OnUpdate, bool IsOff);

internal sealed record FileRule(string Name, string Text, string? Column, bool IsOff);

/// <param name="Name">The store's name for it (<see cref="InSchema"/>), as those of links, of what is written and of triggers.</param>
internal sealed record FileTable(int Id, string Name, IReadOnlyList<FileColumn> Columns, IReadOnlyList<FileIndex> Indexes, IReadOnlyList<FileLink> Links, IReadOnlyList<FileRule> Checks, IReadOnlyList<FileRule> Presets);

/// <summary>What a database's file says of itself, in tables of the server's own that are kept as anybody's: read by their numbers and those of
/// their columns, as the server's catalog views name them. What isn't known in them refuses the file.</summary>
internal sealed class Contents
{
    public const byte Bit = 104;

    /// <summary>The numbers of the server's own tables: of which part has which rows, where its pages are, how its columns are laid out, and of what an app makes.</summary>
    private const int OfColumns = 3, OfParts = 5, OfUnits = 7, OfPresets = 9, OfObjects = 34, OfTheirColumns = 41, OfTypes = 50, OfIndexes = 54, OfIndexColumns = 55, OfTexts = 60, OfNames = 64, OfReferences = 74;

    private const byte TinyInt = 48, SmallInt = 52, Int = 56, BigInt = 127, Binary = 173;

    private readonly Rows rows;
    private readonly DataFile file;
    private readonly Dictionary<ulong, (ulong Unit, int Map)> units = [];
    private readonly ILookup<ulong, object?[]> layouts;
    private readonly ILookup<(int Table, int Index), object?[]> parts;
    private readonly Dictionary<(ulong Part, int Column), byte[]?> presets = [];

    public Contents(DataFile file)
    {
        (this.file, rows) = (file, new Rows(file));
        try
        {
            // The first list is a chain of pages, from the one the file itself names; it tells where the pages of all others are.
            HashSet<int> met = [];
            for (int number = file.First; number != 0; number = DataFile.Next(file.Page(number)))
            {
                if (!met.Add(number))
                {
                    throw UnreadException.Damaged(number);
                }
                foreach (object?[] unit in Listed(number))
                {
                    if (unit[1] is 1L)
                    {
                        units[(ulong)(long)unit[2]!] = ((ulong)(long)unit[0]!, DataFile.Number((byte[])unit[7]!, 0));
                    }
                }
            }
            layouts = Decoded(OfColumns << 16, Fixed((4, BigInt), (12, Int), (16, Int), (20, BigInt), (28, Int), (32, Int), (36, SmallInt), (38, SmallInt), (40, Int), (44, Int), (48, Int), (52, SmallInt))).ToLookup(each => (ulong)(long)each[0]!);
            parts = Decoded(OfParts << 16, Fixed((4, BigInt), (12, TinyInt), (13, Int), (17, Int), (21, Int), (25, Int), (29, SmallInt), (31, BigInt), (39, TinyInt))).ToLookup(each => (Whole(each[2]), Whole(each[3])));
            Presets();
            Read();
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or InvalidCastException or NullReferenceException or FormatException or OverflowException or ArgumentException or IndexOutOfRangeException)
        {
            // Its pages are as SQL Server wrote them, and what they say is none of what is known.
            throw UnreadException.Holds(e.Message);
        }
    }

    /// <summary>The schemas an app has made.</summary>
    public List<string> Schemas { get; } = [];

    public List<FileTable> Tables { get; } = [];

    /// <summary>Views, functions and procedures, each as it was written, by the kind the server has for it.</summary>
    public List<(string Name, string Kind, string Text)> Written { get; } = [];

    /// <summary>Triggers, in the order they were made.</summary>
    public List<Trigger> Triggers { get; } = [];

    private static int Whole(object? value) => (int)(long)value!;

    private static List<Stored> Fixed(params (int At, byte Type)[] columns) => [.. columns.Select((each, i) => new Stored(i + 1, each.At, 0, i + 1, each.Type, Size(each.Type), 0, 0, null))];

    private static int Size(byte type) => type switch { TinyInt => 1, SmallInt => 2, Int => 4, BigInt => 8, _ => 6 };

    private IEnumerable<object?[]> Listed(int number)
    {
        List<Stored> layout = Fixed((4, BigInt), (12, TinyInt), (13, BigInt), (21, Int), (25, SmallInt), (27, Binary), (33, Binary), (39, Binary));
        byte[] page = file.Page(number);
        for (int slot = 0; slot < DataFile.Slots(page); slot++)
        {
            int at = DataFile.Slot(page, slot);
            // A list's own rows are never moved, and one deleted is of another kind.
            if ((page[at] >> 1 & 7) == 0)
            {
                yield return [.. layout.Select(each => Values.Of(each, page.AsSpan(at + each.At, each.Length).ToArray()))];
            }
        }
    }

    private void Presets()
    {
        foreach (object?[] each in Decoded(Part(OfPresets, 1).Single()))
        {
            if (each[0] is 1L)
            {
                presets[((ulong)(long)each[1]!, Whole(each[2]))] = each[4] is byte[] value ? Values.Inside(value) : (byte[]?)each[5];
            }
        }
    }

    private object?[][] Part(int table, int index) => [.. parts[(table, index)]];

    /// <summary>How a part's rows are laid out, but for columns that were taken out of the table since.</summary>
    private List<Stored> Layout(ulong part) => [.. layouts[part].Where(each => (Whole(each[8]) & (2 | 16)) == 0).OrderBy(each => Whole(each[1])).Select(each =>
    {
        const int Sparse = 0x100;
        int told = Whole(each[4]), id = Whole(each[2]);
        byte type = (byte)told, precision = 0, scale = 0;
        if ((Whole(each[8]) & Sparse) != 0)
        {
            throw UnreadException.Holds("SPARSE");
        }
        if (type is Values.Decimal or Values.Numeric)
        {
            (precision, scale) = ((byte)(told >> 8 & 0x7F), (byte)(told >> 16));
        }
        else if (type is Values.Time or Values.DateTime2)
        {
            scale = (byte)(told >> 8);
        }
        return new Stored(Whole(each[1]), (short)Whole(each[9]), Whole(each[11]) & 0xFF, Whole(each[10]) & 0xFFFF, type, Values.Size(type, told >> 8 & 0xFFFF, precision, scale), precision, scale, presets.GetValueOrDefault((part, id)));
    })];

    private IEnumerable<object?[]> Decoded(object?[] part, bool isApps = false) => Decoded((ulong)(long)part[0]!, Layout((ulong)(long)part[0]!), isApps);

    private IEnumerable<object?[]> Decoded(ulong part, List<Stored> layout, bool isApps = false)
    {
        (ulong unit, int map) = units[part];
        return rows.Of(map, unit, layout, isApps).Select(row => row.Select((each, i) => Values.Of(layout[i], each)).ToArray());
    }

    private List<object?[]> Own(int table) => [.. Decoded(Part(table, 1).Single())];

    /// <summary>A table's rows in the order of its columns, each value as the store keeps it. Their number is held to what the file has for it.</summary>
    public IEnumerable<object?[]> RowsOf(FileTable table)
    {
        object?[] part = Kept(table);
        long count = 0;
        foreach (object?[] row in Decoded(part, isApps: true))
        {
            count++;
            yield return row;
        }
        if (count != (long)part[7]!)
        {
            throw UnreadException.Damaged(units[(ulong)(long)part[0]!].Map);
        }
    }

    /// <summary>The part that has a table's rows: a table in several, or packed, isn't read.</summary>
    private object?[] Kept(FileTable table)
    {
        object?[][] own = [.. Part(table.Id, 0), .. Part(table.Id, 1)];
        const int OfColumnStore = 0x10000;
        if (own.Length != 1)
        {
            throw UnreadException.Holds($"{InSchema.Said(table.Name)}: PARTITION");
        }
        return (Whole(own[0][5]) & OfColumnStore) != 0 || Whole(own[0][8]) != 0 ? throw UnreadException.Holds($"{InSchema.Said(table.Name)}: DATA_COMPRESSION") : own[0];
    }

    private void Read()
    {
        const int Shipped = 1;
        List<object?[]> objects = [.. Own(OfObjects).Where(each => (Whole(each[4]) & Shipped) == 0)], references = Own(OfReferences), indexes = Own(OfIndexes);
        Dictionary<int, string> schemas = Own(OfNames).Where(each => each[0] is 50L).ToDictionary(each => Whole(each[1]), each => (string)each[2]!), types = Own(OfTypes).ToDictionary(each => Whole(each[0]), each => (string)each[2]!);
        ILookup<int, object?[]> columns = Own(OfTheirColumns).Where(each => each[1] is 0L).ToLookup(each => Whole(each[0])), indexColumns = Own(OfIndexColumns).ToLookup(each => Whole(each[0]));
        ILookup<(int Kind, int Of), object?[]> texts = Own(OfTexts).ToLookup(each => (Whole(each[0]), Whole(each[1])));
        Dictionary<int, object?[]> named = objects.ToDictionary(each => Whole(each[0]));
        const int OfServers = 4, OfRoles = 16384;
        Schemas.AddRange(schemas.Where(each => each.Key is > OfServers and < OfRoles).OrderBy(each => each.Key).Select(each => each.Value));
        foreach (object?[] each in objects.OrderBy(each => (long)each[9]!).ThenBy(each => Whole(each[0])))
        {
            string kind = ((string)each[5]!).Trim(), name = Kept(each);
            switch (kind)
            {
                case "U":
                    Tables.Add(Table(Whole(each[0]), name));
                    break;
                case "V" or "P" or "FN" or "IF" or "TF":
                    HoldTo(FileParts.Written, true, InSchema.Said(name));
                    Written.Add((name, kind, Text(Whole(each[0]), null)));
                    break;
                // What belongs to a table is read with it; the server's own queues come with every database.
                case "PK" or "UQ" or "F" or "C" or "D" or "SQ" or "IT" or "S" or "ST":
                    break;
                case "TR":
                    HoldTo(FileParts.Trigger, true, $"TRIGGER {InSchema.Said(name)}");
                    Triggers.Add(Made(each, name));
                    break;
                default:
                    throw UnreadException.Holds($"{kind} {InSchema.Said(name)}");
            }
        }

        string Kept(object?[] each) => InSchema.Of(schemas[Whole(each[2])], (string)each[1]!);

        Trigger Made(object?[] each, string name)
        {
            const int OfEvents = 70, Usual = 0xC0000, Instead = 0x400, NotReplicated = 0x200, Encrypted = 0x10000;
            (int id, int status) = (Whole(each[0]), Whole(each[4]));
            object?[][] events = [.. texts[(OfEvents, id)]];
            // One that is encrypted, was made under other settings, or is given a place among the others isn't read.
            if ((status & ~(Off | Instead | NotReplicated)) != Usual || events.Length == 0 || events.Any(one => Whole(one[2]) is < 1 or > 3 || Values.Inside((byte[])one[4]!)[0] != 0))
            {
                throw UnreadException.Holds($"TRIGGER {InSchema.Said(name)}{((status & Encrypted) != 0 ? " WITH ENCRYPTION" : string.Empty)}");
            }
            Happening on = events.Aggregate(Happening.None, (all, one) => all | (Happening)(1 << (Whole(one[2]) - 1)));
            return new Trigger(name, Kept(named[Whole(each[6])]), Text(id, null), on, (status & Instead) != 0, (status & Off) != 0);
        }

        void HoldTo(FileParts part, bool isThere, string which) => file.Hold(!isThere || file.Known.Parts.HasFlag(part), $"{which}");

        string Text(int of, int? part)
        {
            const int OfModule = 1;
            return Worded(texts[(OfModule, of)].Single(each => part is null || Whole(each[2]) == part));
        }

        static string Worded(object?[] text)
        {
            const int Narrow = 2;
            byte[] bytes = (byte[])text[5]!;
            return (Values.Inside((byte[])text[4]!)[0] & Narrow) != 0 ? Collation.Western.GetString(bytes) : Units.Wide(bytes);
        }

        FileTable Table(int id, string name)
        {
            object?[][] own = [.. objects.Where(each => Whole(each[6]) == id)];
            foreach (object?[] each in own)
            {
                HoldTo(FileParts.Link, each[5] is "F ", (string)each[1]!);
                HoldTo(FileParts.Check, each[5] is "C ", (string)each[1]!);
                HoldTo(FileParts.Preset, each[5] is "D ", (string)each[1]!);
            }
            object?[][] theirs = [.. columns[id].OrderBy(each => Whole(each[2]))];
            Dictionary<int, string> names = theirs.ToDictionary(each => Whole(each[2]), each => (string)each[3]!);
            return new FileTable(id, name, [.. theirs.Select(Column)], [.. indexes.Where(each => Whole(each[0]) == id).OrderBy(each => Whole(each[1])).Select(Index).OfType<FileIndex>()],
                [.. own.Where(each => (string)each[5]! == "F ").Select(Link)], [.. own.Where(each => (string)each[5]! == "C ").Select(each => new FileRule((string)each[1]!, Text(Whole(each[0]), 0), null, (Whole(each[4]) & Off) != 0))],
                [.. own.Where(each => (string)each[5]! == "D ").Select(each => new FileRule((string)each[1]!, Text(Whole(each[0]), 0), names[Whole(each[8])], false)), .. theirs.Select(Bound).OfType<FileRule>()]);

            // A default that was made by itself (CREATE DEFAULT) and then bound to columns, or to the type they are of, is each column's own here.
            FileRule? Bound(object?[] column)
            {
                if (named.GetValueOrDefault(Whole(column[13])) is not { } preset || Whole(preset[6]) != 0)
                {
                    return null;
                }
                string called = (string)column[3]!;
                HoldTo(FileParts.Preset, true, (string)preset[1]!);
                TSqlFragment read = new TSql160Parser(initialQuotedIdentifiers: true).Parse(new StringReader(Text(Whole(preset[0]), null)), out _);
                return read is TSqlScript { Batches: [{ Statements: [CreateDefaultStatement made] }] } ? new FileRule(Catalog.MadeUp("DF", InSchema.Bare(name), called), Session.Words(made.Expression), called, false)
                    : throw UnreadException.Holds($"{InSchema.Said(name)}.{called} DEFAULT {preset[1]}");
            }

            FileColumn Column(object?[] each)
            {
                const int NotNull = 1, Identity = 4, Computed = 16;
                (string called, int status, uint collation) = ((string)each[3]!, Whole(each[10]), unchecked((uint)Whole(each[9])));
                if ((status & Computed) != 0)
                {
                    throw UnreadException.Holds($"{InSchema.Said(name)}.{called} AS");
                }
                if (collation != 0 && collation != Western)
                {
                    throw UnreadException.Holds($"{InSchema.Said(name)}.{called} COLLATE");
                }
                SqlType type = Values.TypeOf((byte)Whole(each[4]), Whole(each[6]), (byte)Whole(each[7]), (byte)Whole(each[8])) ?? throw UnreadException.Holds($"{InSchema.Said(name)}.{called} {types.GetValueOrDefault(Whole(each[5]))}");
                file.Hold(file.Known.Types.Contains(type.Kind), $"{InSchema.Said(name)}.{called} {type}");
                HoldTo(FileParts.Identity, (status & Identity) != 0, $"{InSchema.Said(name)}.{called} IDENTITY");
                return new FileColumn(Whole(each[2]), called, type, (status & NotNull) == 0, (status & Identity) != 0 ? Values.Numbers(type, (byte[])each[15]!) : null);
            }

            FileIndex? Index(object?[] each)
            {
                const int Used = 1, Ignoring = 4, Unique = 8, Disabled = 0x80, Primary = 0x20, Rule = 0x40, Filtered = 0x20000, Down = 4, Included = 16, Chosen = 2, OfFilter = 66;
                (int number, int status, int kind) = (Whole(each[1]), Whole(each[3]), Whole(each[6]));
                if (number == 0 || (status & Used) == 0)
                {
                    return null;
                }
                bool isUnique = (status & Unique) != 0;
                if (kind is not (1 or 2))
                {
                    throw UnreadException.Holds($"{InSchema.Said(name)}: INDEX {each[2]}");
                }
                if ((status & Disabled) != 0)
                {
                    // It holds nobody to anything and finds nothing, until it is built anew; with a table's own order its rows are out of reach.
                    return kind == 2 ? null : throw UnreadException.Holds($"{InSchema.Said(name)}: INDEX {each[2]} DISABLE");
                }
                if ((status & Ignoring) != 0)
                {
                    throw UnreadException.Holds($"{InSchema.Said(name)}: INDEX {each[2]} IGNORE_DUP_KEY");
                }
                bool isOverSome = (status & Filtered) != 0 && isUnique;
                HoldTo(FileParts.Filter, isOverSome, $"{InSchema.Said(name)}: INDEX {each[2]}");
                HoldTo((status & Primary) != 0 ? FileParts.Primary : (status & Rule) != 0 ? FileParts.Unique : FileParts.Index, true, (string)each[2]!);
                object?[][] of = [.. indexColumns[id].Where(one => Whole(one[1]) == number && (Whole(one[3]) & (Chosen | Included)) == Chosen).OrderBy(one => Whole(one[5])).ThenBy(one => Whole(one[2]))];
                return new FileIndex((string)each[2]!, kind == 1, isUnique, (status & Primary) != 0, (status & Rule) != 0, [.. of.Select(one => (names[Whole(one[4])], (Whole(one[3]) & Down) != 0))], isOverSome ? Worded(texts[(OfFilter, id)].Single(one => Whole(one[2]) == number)) : null);
            }

            FileLink Link(object?[] each)
            {
                const int To = 27, Ours = 28, Theirs = 29;
                (int link, int status) = (Whole(each[0]), Whole(each[4]));
                int to = Whole(Of(To).Single()[3]);
                Dictionary<int, string> other = columns[to].ToDictionary(one => Whole(one[2]), one => (string)one[3]!);
                return new FileLink((string)each[1]!, [.. Of(Ours).Select(one => names[Whole(one[4])])], Kept(named[to]), [.. Of(Theirs).Select(one => other[Whole(one[4])])], Then(status >> 14), Then(status >> 12), (status & Off) != 0);

                IEnumerable<object?[]> Of(int kind) => references.Where(one => Whole(one[0]) == kind && Whole(one[1]) == link).OrderBy(one => Whole(one[2]));

                static string Then(int how) => (how & 3) switch { 0 => "NO ACTION", 1 => "CASCADE", 2 => "SET NULL", _ => "SET DEFAULT" };
            }
        }
    }

    private const int Off = 0x100;

    /// <summary>SQL_Latin1_General_CP1_CI_AS, by which this server's texts compare.</summary>
    public const uint Western = 0x3400_D008;
}
