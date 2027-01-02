using System.Globalization;
using Passenger.App.Containers;
using Passenger.App.Tables;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A database connection: found in the folder's settings, run environments or running services
/// (<see cref="Found"/> says where), or made by hand and kept for the folder. It is meant by its <see cref="Id"/>: several
/// may have its Name, so what names it to a person or an agent says <see cref="Named"/>, and one asked for by a name is
/// looked for by <see cref="ConnectionNames.By"/> alone.</summary>
public sealed record DatabaseSource(string Name, DatabaseKind Kind, string Folder)
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>What its kind is: its engine.</summary>
    public DatabaseEngine Engine => Kind.Engine;

    /// <summary>Its engine read in SQL, refused for a store that speaks none.</summary>
    internal SqlEngine Sql => Engine as SqlEngine ?? throw new RefusedException(Refusals.NotSql(Engine.Title));
    internal string ConnectionString { get; init; } = string.Empty;

    /// <summary>Where it was found (found in Shop), or null for a connection made by hand.</summary>
    public Words? FoundWhere { get; init; }

    /// <summary>Where it was found in English, as what is kept of it is keyed (<see cref="FoundKey"/>); null for one made by hand.</summary>
    public string? Found => FoundWhere?.English;

    /// <summary>Where an earlier Passenger said it was found, in English, for what it kept of it (<see cref="SharedKey"/>); null
    /// where that is <see cref="Found"/>.</summary>
    internal string? FoundBefore { get; init; }

    /// <summary>Its project's folder from the top the folder's state is kept at, which tells it from one found by the same name
    /// in another project of the same name; null until the controller lists it, and for one made by hand.</summary>
    internal string? Place { get; init; }

    /// <summary>What tells it apart from the others listed by its name (<see cref="DatabaseController.Sources"/>): where it was
    /// found, its project's folder, what it opens; null while no other has its name.</summary>
    internal Words? Apart { get; init; }

    /// <summary>The name the folder's files give a found connection the person named anew, by which what is kept of it goes;
    /// null while it goes by that name.</summary>
    internal string? NameThere { get; init; }

    /// <summary>The name it was found or made by, whatever the person calls it.</summary>
    internal string NameFound => NameThere ?? Name;

    /// <summary>Its connection string as the files it was found in gave it, with those files; null for one made by hand or a
    /// database file of the folder. One an agent's call wrote there anew an agent connects only once the person has
    /// (<see cref="Mcp.AgentReach.WroteAnew"/>).</summary>
    internal FoundString? FoundAs { get; init; }

    /// <summary>Whether it is the DuckDB in memory that reads the open folder's Parquet and CSV files, named
    /// <see cref="DuckDbFiles.Schema"/> in English, as agents and what is kept name it.</summary>
    public bool IsFolderFiles => Engine.ReadsFolderFiles && NameFound == DuckDbFiles.Schema && Found == DatabaseWords.FoundInFolderFiles.English;

    /// <summary>Whether it is a database file the open folder holds, found by its header (<see cref="DatabaseFiles"/>), which
    /// gives way to another connection opening the same file.</summary>
    public bool IsFolderFile => Kind.Engine.IsFile && Found == DatabaseWords.FoundInFolder.English;

    /// <summary>The file a database file's connection opens, whole, a relative one from Passenger's own working folder as its
    /// engine opens it; null for a server's, a database in memory and a URI.</summary>
    internal string? FileOpened => Kind.Engine.IsFile && Kind.Engine.FileOf(ConnectionString) is { Length: > 0 } file && file != ":memory:"
        && !file.StartsWith("file:", StringComparison.OrdinalIgnoreCase) ? Path.GetFullPath(file) : null;

    /// <summary>The database of its server a console chose to run in (<see cref="DatabaseController.Within"/>), said beside its name.</summary>
    public string? Chosen { get; init; }

    /// <summary>Its name as it is said wherever it is named, its secrets masked: the folder's files' in their words, any other
    /// its own, with the database a console chose and what tells it apart from another of its name, so nothing said of a run
    /// names another than it runs in.</summary>
    public Words Named
    {
        get
        {
            Words name = IsFolderFiles && NameThere is null ? DatabaseWords.FolderFiles : Words.Verbatim(ContainerSecrets.InSaid(Name));
            return (Chosen, Apart) switch
            {
                ({ } chosen, { } apart) => DatabaseWords.NameFoundWhere(name, Clauses.Beside(chosen, apart)),
                ({ } chosen, null) => DatabaseWords.ConnectionInDatabase(name, chosen),
                (null, { } apart) => DatabaseWords.NameFoundWhere(name, apart),
                _ => name,
            };
        }
    }

    /// <summary>Its row in every list a connection is chosen from: its name, told apart, and its engine.</summary>
    public Words Choice => DatabaseWords.ConnectionChoice(Named, Engine.Title);

    /// <summary>Whether its secret parts are kept in the system's credential store under <see cref="Account"/>, its
    /// connection string holding the rest; a found connection's string is whole.</summary>
    public bool SecretKept { get; init; }

    /// <summary>The account the system's credential store keeps its secret parts under.</summary>
    public string Account => Id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>The account its own settings' secrets are kept under, the same each time: a found connection's by its
    /// folder, kind, place and name, as its id is new each time the folder's files are read.</summary>
    public string SettingsAccount => Found is null ? Account : "found-" + Passenger.Core.FileNames.Hash($"{Folder}\n{Kind}|{Found}|{NameFound}", 32);

    /// <summary>The account the system's credential store keeps its SSH tunnel's password or key passphrase under.</summary>
    public string TunnelAccount => SettingsAccount + ".ssh";

    /// <summary>The account the secret parts of a found connection's <see cref="Over"/> are kept under.</summary>
    public string OverAccount => SettingsAccount + ".ssl";

    /// <summary>A found connection's own settings laid over the string its folder's files give (its SSL, as connection string
    /// keys): as kept, without their secrets, which are kept under <see cref="OverAccount"/>; as the connection dialog gives
    /// them, with the secrets it was given; empty for none.</summary>
    internal string Over { get; init; } = string.Empty;

    /// <summary>Whether what runs on it may change it freely, never (read-only), or only once the person agrees (production).</summary>
    public DatabaseMark Mark { get; init; }

    /// <summary>The SSH tunnel it reaches its server through, null for none.</summary>
    public SshTunnel? Tunnel { get; init; }

    /// <summary>How it signs in with no password kept (an AWS IAM token, a Secrets Manager secret), null for its own.</summary>
    public CloudSignIn? SignIn { get; init; }

    /// <summary>The tunnel's password or key passphrase as the connection dialog was given it, until the connection is kept
    /// and it is put in the system's credential store (<see cref="TunnelAccount"/>); never kept here.</summary>
    internal string? TunnelSecret { get; init; }

    /// <summary>Whether the person agreed, as the connection dialog gave it, to where its login goes, until it is kept.</summary>
    internal bool AgreedAnew { get; init; }

    /// <summary>What a found connection's mark is kept by, the same each time the folder's files name it and no other's.</summary>
    public string FoundKey => $"{Kind}|{Found}|{NameFound}{(Place is null ? string.Empty : $"|{Place}")}";

    /// <summary>What an earlier Passenger kept of a found connection by, which connections of one name in projects of one name share.</summary>
    internal string SharedKey => $"{Kind}|{FoundBefore ?? Found}|{NameFound}";

    /// <summary>What its history is kept by: a found connection's <see cref="FoundKey"/>, one made by hand its id.</summary>
    public string HistoryKey => Found is null ? Account : FoundKey;

    /// <summary>The database it opens in: its connection string's, for a file of its own the file's name (DuckDB's in
    /// memory "memory"), for ClickHouse's none named its "default". A string holding a keyword its driver refuses is read
    /// plainly, its driver saying why as it connects.</summary>
    public string Database
    {
        get
        {
            try
            {
                return Engine.DatabaseOf(ConnectionString);
            }
            catch (ArgumentException)
            {
                return DatabaseKinds.Value(ConnectionString, "Database", "Initial Catalog") ?? string.Empty;
            }
        }
    }

    /// <summary>Whether a session opened on it reaches what one opened on <paramref name="other"/> would, as it would: the same
    /// connection, string, settings laid over it, tunnel, sign-in and mark (a read-only one's session is read-only).</summary>
    public bool OpensAs(DatabaseSource other) => Id == other.Id && Kind == other.Kind && ConnectionString == other.ConnectionString && Over == other.Over
        && Tunnel == other.Tunnel && SignIn == other.SignIn && Mark == other.Mark;

    /// <summary>Whether a session opened on it goes where one opened on <paramref name="other"/> would, signed in as it
    /// would: of one kind, string, settings laid over it, tunnel and sign-in, whatever its name, mark or where it was found.</summary>
    public bool GoesAs(DatabaseSource other) => Kind == other.Kind && ConnectionString == other.ConnectionString && Over == other.Over
        && Tunnel == other.Tunnel && SignIn == other.SignIn;

    /// <summary>Whether it opens the database another names by its connection string.</summary>
    internal bool Opens(DatabaseSource named) => Kind == named.Kind && ConnectionString == named.ConnectionString && (!LedAway && !named.LedAway || Tunnel == named.Tunnel);

    /// <summary>Whether its string names this machine while its tunnel makes that another: a database of the same address is
    /// not the one it opens.</summary>
    internal bool LedAway
    {
        get
        {
            if (Tunnel is null)
            {
                return false;
            }
            try
            {
                return Engine.Endpoint(ConnectionString).Host is var host && (host.Length == 0 || DatabaseKinds.IsHere(host));
            }
            catch (ArgumentException)
            {
                return true;
            }
        }
    }

    /// <summary>The same connection opening another database of its server.</summary>
    public DatabaseSource In(string database) => database == Database || Kind.Engine.IsFile ? this : this with
    {
        ConnectionString = Engine.InDatabase(ConnectionString, database),
    };

    /// <summary>Its row's words, which typing over a list finds it by.</summary>
    public override string ToString() => Choice.Shown;
}

/// <summary>A found connection's string as written where it was read, before Passenger read it into its own, and the files
/// it was read from by canonical path, a folder for every file in it: a project's settings file, launch profiles' file or
/// code, a running compose application's files, an AppHost's own. Equal where both are, as a connection found again is.</summary>
internal sealed record FoundString(string Value, IReadOnlyList<string> Files)
{
    public bool Equals(FoundString? other) => other is not null && Value == other.Value && Files.SequenceEqual(other.Files, PathNames.Comparer);

    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);
}

/// <summary>How a connection holds what runs on it: any change, none (every statement or edit that would change data or
/// schema refused), or each only once the person agrees.</summary>
public enum DatabaseMark
{
    None,
    ReadOnly,
    Production,
}

/// <summary>A table or a view, by its schema (empty for SQLite's) and name.</summary>
public sealed record DatabaseTable(string Schema, string Name)
{
    public override string ToString() => ContainerSecrets.InSaid(Schema.Length == 0 ? Name : $"{Schema}.{Name}");
}

public sealed record DatabaseColumn(string Name, string Type, bool Nullable, bool Primary, bool Generated);

/// <summary>A table's or view's columns, keys, indexes (each by its name and what it says of itself) and triggers.</summary>
public sealed record DatabaseSchema(DatabaseTable Table, IReadOnlyList<DatabaseColumn> Columns, IReadOnlyList<string> Keys, IReadOnlyList<DatabasePart> Indexes)
{
    /// <summary>Its keys in each reader's language where Passenger words them (a Redis key's type and time to live), one for
    /// each of <see cref="Keys"/>, which their rows show; null where they are the database's own.</summary>
    public IReadOnlyList<Words>? KeysSaid { get; init; }

    public IReadOnlyList<DatabasePart> Triggers { get; init; } = [];

    /// <summary>Whether its rows are written in place alone, none added or deleted: a Redis string's one value.</summary>
    public bool RowsFixed { get; init; }
}

/// <summary>A part of a table by its own name (an index, a trigger) and what its row shows of it.</summary>
public sealed record DatabasePart(string Name, [property: VerbatimWords("an index or a trigger as its database describes it, in that database's own terms")] string Said);

/// <summary>What kind of thing a schema holds, or a table holds of its own (an index, a trigger, a column).</summary>
public enum DatabaseObjectKind
{
    Table,
    View,
    Routine,
    Trigger,
    Index,
    Column,
    File,
}

/// <summary>A table, view or routine of a schema; a routine's detail says whether it is a function or a procedure, a
/// partition's its bound.</summary>
public sealed record DatabaseObject(string Schema, string Name, DatabaseObjectKind Kind, string Detail = "")
{
    /// <summary>Its detail in each reader's language where Passenger words it (a Redis key's time to live), which its row
    /// shows; null where <see cref="Detail"/> is the database's own.</summary>
    public Words? DetailSaid { get; init; }

    /// <summary>A partitioned table's partitions, each a table holding its own where it is partitioned too; null for a table
    /// that is not partitioned (<see cref="DatabasePartitions"/>).</summary>
    public IReadOnlyList<DatabaseObject>? Partitions { get; init; }
}

/// <summary>A field a document lacks, which its row's cell stands for apart from null: shown muted as "missing", a cell
/// written in it adding the field, which MongoDB and Cosmos DB tell apart from one holding null.</summary>
public sealed class AbsentField
{
    public static readonly AbsentField Value = new();

    private AbsentField()
    {
    }

    public override string ToString() => "missing";
}

/// <summary>What one run of a statement or batch came to: its result sets, the rows it changed, or why it failed, in each
/// reader's language where Passenger refused it, else in the database's own words.</summary>
public sealed record SqlResult(string Statement, IReadOnlyList<DatabaseRows> Sets, int Affected, Words? Error, TimeSpan Took);

public sealed class DatabaseRows(string[] columns, object?[][] rows, bool more = false, int affected = -1) : Table
{
    public string[] Columns { get; } = columns;
    public object?[][] Rows { get; } = rows;
    public bool More { get; } = more;
    public int Affected { get; } = affected;
    public DatabaseSchema? Schema { get; init; }
    public long Offset { get; init; }

    /// <summary>Each column's type as its database names it, as the reader gave it.</summary>
    public string[] Types { get; init; } = [];

    /// <summary>The table its rows are written into as SQL inserts: the table read, or the one table its statement reads.</summary>
    public InsertTarget? Into { get; init; }

    /// <summary>What its database said of what was read beside its rows (a Redis key's type and time to live as read), which
    /// its tab's header line shows; null for nothing.</summary>
    public Words? About { get; init; }

    /// <summary>Each row's whole document as JSON, for a document database's rows, whose cells are its top-level fields;
    /// empty for a table's.</summary>
    public string[] Documents { get; init; } = [];

    /// <summary>The column the server ordered the rows by, and which way, as its header's arrow shows.</summary>
    public (int Column, bool Descending)? OrderedBy { get; init; }

    public override (int Column, bool Descending)? Sort => OrderedBy;

    /// <summary>What it was filtered from.</summary>
    private DatabaseRows? from;

    public override DatabaseRows NarrowedFrom => from ?? this;

    /// <summary>The words its rows were narrowed to (<see cref="Holding"/>), empty for a set shown whole.</summary>
    public string Holds { get; private init; } = string.Empty;

    /// <summary>The rows whose cells hold each word of <paramref name="words"/> as shown (<see cref="TypedWords"/>), numbered as before; read off
    /// the window's thread, and given up between two rows.</summary>
    public DatabaseRows Holding(string words, CancellationToken cancel = default)
    {
        Func<int, int, string> cells = Cells();
        List<int> kept = [];
        string[] each = [.. TypedWords.Of(words).Words];
        bool[] held = new bool[each.Length];
        for (int row = 0; row < RowCount; row++)
        {
            cancel.ThrowIfCancellationRequested();
            Array.Clear(held);
            int left = each.Length;
            for (int column = 0; column < ColumnCount && left > 0; column++)
            {
                string cell = cells(row, column);
                for (int word = 0; word < each.Length; word++)
                {
                    if (!held[word] && TypedWords.Holds(cell, each[word]))
                    {
                        held[word] = true;
                        left--;
                    }
                }
            }
            if (left == 0)
            {
                kept.Add(row);
            }
        }
        return new(Columns, [.. kept.Select(r => Rows[r])], More, Affected)
        {
            Schema = Schema, Types = Types, Into = Into, from = this, Holds = words,
            Documents = Documents.Length == RowCount ? [.. kept.Select(r => Documents[r])] : [],
        };
    }

    /// <summary>The places of the rows a filter keeps, in the order a sort by a column gives them, for a store that does
    /// neither itself and so is read whole: a field a row lacks (<see cref="AbsentField"/>) counts as null.</summary>
    public int[] Kept(DatabaseFilter? filter, (string Column, bool Descending)? sort)
    {
        IEnumerable<int> kept = Enumerable.Range(0, RowCount);
        if (filter is not null && Array.IndexOf(Columns, filter.Column) is >= 0 and int by)
        {
            kept = kept.Where(r => filter.Operator switch
            {
                DatabaseFilters.IsNull => Rows[r][by] is null or AbsentField,
                DatabaseFilters.IsNotNull => Rows[r][by] is not (null or AbsentField),
                DatabaseFilters.EqualTo => Cell(r, by) == filter.Value,
                _ => Cell(r, by).Contains(filter.Value, StringComparison.OrdinalIgnoreCase),
            });
        }
        if (sort is { } order && Array.IndexOf(Columns, order.Column) is >= 0 and int sorted)
        {
            int[] ranked = TableSort.Order(this, sorted, order.Descending);
            int[] place = new int[ranked.Length];
            for (int i = 0; i < ranked.Length; i++)
            {
                place[ranked[i]] = i;
            }
            kept = kept.OrderBy(r => place[r]);
        }
        return [.. kept];
    }

    public override int RowCount => Rows.Length;
    public override int ColumnCount => Columns.Length;
    public override string Header(int column) => ContainerSecrets.InSaid(Columns[column]);
    public override long RowNumber(int row) => Offset + row + 1;
    public override bool IsNumber(int row, int column) => Rows[row][column] is byte or short or int or long or float or double or decimal or ExactNumber
        or System.Numerics.BigInteger or MongoDB.Bson.BsonDecimal128;

    public override bool IsAbsent(int row, int column) => Rows[row][column] is AbsentField;

    public override bool IsNull(int row, int column) => Rows[row][column] is null;

    public override Words UnsortedTitle => TableWords.TableOrder;

    public override CellValue ValueOf(int row, int column) => Rows[row][column] switch
    {
        null or AbsentField => new CellValue(CellKind.Empty),
        ExactNumber exact => new CellValue(CellKind.Number, exact.ToDouble()),
        byte or short or int or long or float or double or decimal => new CellValue(CellKind.Number, Convert.ToDouble(Rows[row][column], CultureInfo.InvariantCulture)),
        System.Numerics.BigInteger whole => new CellValue(CellKind.Number, (double)whole),
        MongoDB.Bson.BsonDecimal128 exact => new CellValue(CellKind.Number, MongoDB.Bson.Decimal128.ToDouble(exact.Value)),
        DateTime date => new CellValue(CellKind.Date, date.Ticks),
        _ => new CellValue(CellKind.Text),
    };

    public override object? ValueAt(int row, int column) => Rows[row][column] is AbsentField ? null : Rows[row][column];

    public override string TypeOf(int column) => column < Types.Length ? Types[column] : string.Empty;

    public override RowWriter? Inserts(TextWriter into, string lineBreak) => Into is { } target ? new SqlInserts(into, target, lineBreak) : null;

    public override bool IsEditable(int row, int column) => WhyNotWritten(row, column) is null;

    /// <summary>Why a cell is not written in place: its row found again by no key, its column in the key or made by the
    /// database, or its value of a kind no cell writes (bytes, a date, a vector, an array, a document's document), which a
    /// statement changes; null where a cell writes it.</summary>
    public override Words? WhyNotWritten(int row, int column)
    {
        if (Schema is not { } schema || schema.Columns.FirstOrDefault(c => c.Name == Columns[column]) is not { } shown)
        {
            return Refusals.CellNotWritten;
        }
        if (!schema.Columns.Any(c => c.Primary))
        {
            return Refusals.NoPrimaryKey(schema.Table.ToString());
        }
        if (!schema.Columns.Where(c => c.Primary).Select((c, at) => (c, at)).All(k => Array.IndexOf(Columns, k.c.Name) switch { < 0 => false, int key => k.at > 0 || Rows[row][key] is not null }))
        {
            return Refusals.CellNotWritten;
        }
        if (shown.Primary || shown.Generated)
        {
            return shown.Primary ? Refusals.KeyCellNotWritten(shown.Name) : Refusals.GeneratedCellNotWritten(shown.Name);
        }
        return Rows[row][column] is null or AbsentField or string or long or int or short or byte or double or float or decimal or ExactNumber or bool
            or System.Numerics.BigInteger or MongoDB.Bson.BsonDecimal128 ? null
            : TypeOf(column) is { Length: > 0 } type ? Refusals.CellOfTypeNotWritten(type) : Refusals.CellNotWritten;
    }

    public override string Cell(int row, int column) => ContainerSecrets.InSaid(Text(row, column));

    public override Func<int, int, string> Cells()
    {
        Func<string, string> masking = ContainerSecrets.Masking();
        return (row, column) => masking(row < 0 ? Columns[column] : Text(row, column));
    }

    /// <summary>A cell's text whole, none of it masked: what a write over its masked text puts back what it hid from; a date
    /// or time as the person's language writes it, to the part of a second it holds (<see cref="Moments"/>), a moment kept
    /// with its zone (a UTC reading, PostgreSQL's timestamptz) in the machine's time zone, one kept with none as it was read.</summary>
    public string Text(int row, int column) => Rows[row][column] switch
    {
        null => "NULL",
        byte[] bytes => $"[{Numbers.Said(bytes.Length)} bytes]",
        DateTime { Kind: DateTimeKind.Utc } at => Moments.Words(new DateTimeOffset(at), MomentParts.Exact).Shown,
        DateTime at => Moments.Read(at).Shown,
        DateTimeOffset at => Moments.Words(at, MomentParts.Exact).Shown,
        DateOnly day => Moments.Read(day).Shown,
        TimeOnly time => Moments.Read(time).Shown,
        IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
        object value => value.ToString() ?? string.Empty,
    };
}
