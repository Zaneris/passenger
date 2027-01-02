using System.Globalization;

namespace Passenger.WindowsForms.SqlServer.Store;

/// <summary>A column as it was declared. What it holds where nothing is given stays the text it was given in.</summary>
internal sealed record Column(string Name, SqlType Type, bool IsNull, bool IsIdentity = false, long Seed = 1, long Step = 1, string? Default = null)
{
    /// <summary>The name of the rule that gives it its default, where it has one.</summary>
    public string? Called { get; init; }
}

internal enum KeyKind
{
    Primary, Unique, Foreign, Check, Index, UniqueIndex,
}

/// <summary>A key, a rule or an index of a table by its name, with its columns and those it refers to.</summary>
internal sealed record Key(KeyKind Kind, string Name, IReadOnlyList<string> Columns, string? Table = null, IReadOnlyList<string>? Theirs = null)
{
    /// <summary>A foreign key's or a check's words to SQLite, as the table's declaration has them, or the condition of the rows an index is over.</summary>
    public string? Clause { get; init; }

    /// <summary>Whether a foreign key's rows go or change with those they refer to.</summary>
    public bool Follows { get; init; }
}

/// <param name="Name">The store's name for it, which has its schema in it (<see cref="InSchema"/>).</param>
internal sealed record Table(string Name, IReadOnlyList<Column> Columns, IReadOnlyList<Key> Keys)
{
    /// <summary>The name with its schema, as SQL Server's messages have it.</summary>
    public string Shown => InSchema.Shown(Name);

    public string Bare => InSchema.Bare(Name);

    public string Schema => InSchema.Schema(Name);

    public Key? Primary => Keys.FirstOrDefault(each => each.Kind == KeyKind.Primary);

    /// <summary>The one column that is SQLite's own number of a row, where the key is one whole number.</summary>
    public Column? RowNumber => Primary is { Theirs: null, Columns: [var only] } && Of(only) is { Type.IsWhole: true } column ? column : null;

    /// <summary>What names one row to SQLite: its number, or its key where rows are kept in the key's order.</summary>
    public IReadOnlyList<string> Locator => Primary is { Kind: KeyKind.Primary, Theirs: null } key && RowNumber is null ? key.Columns : ["rowid"];

    public Column? Of(string name) => Columns.FirstOrDefault(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public bool IsKey(string column) => Primary?.Columns.Contains(column, StringComparer.OrdinalIgnoreCase) == true;
}

/// <summary>What is done to rows that has something else run.</summary>
[Flags]
internal enum Happening
{
    None = 0, Insert = 1, Update = 2, Delete = 4,
}

/// <summary>What a database runs by itself as a table's rows change, after that or in its place, by its text as it was written.</summary>
internal sealed record Trigger(string Name, string Table, string Text, Happening On, bool IsInstead, bool IsOff = false);

/// <summary>What a database's file says of its tables, in tables of its own beside them: SQL Server's types and names, which SQLite has no
/// place for.</summary>
internal sealed class Catalog
{
    /// <summary>The names beginning so are the store's own, and no table of an app's.</summary>
    public const char Own = '~';

    private const char Apart = '\u001F';

    /// <summary>The form this version writes; a file of another isn't opened. Once 1.0.0 is out that no longer does: whoever raises this number
    /// brings a file of each form released before forward here as it is opened, as the data in it is a person's.</summary>
    private const long Form = 2;

    private readonly Sqlite store;
    private readonly Dictionary<string, Table> tables = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, string> procedures = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Trigger> triggers = [];
    private readonly List<(string Name, long Id)> schemas = [];
    private long? read;
    private readonly bool isBrought;
    private readonly HashSet<string> others = new(StringComparer.OrdinalIgnoreCase);

    public Catalog(Sqlite store)
    {
        this.store = store;
        if (store.One("SELECT COUNT(*) FROM sqlite_schema WHERE name='~triggers'") is 0L)
        {
            store.Run("BEGIN IMMEDIATE");
            store.Run("CREATE TABLE IF NOT EXISTS \"~about\"(form INTEGER, letters INTEGER, changed INTEGER) STRICT");
            store.Run("INSERT INTO \"~about\" SELECT ?1, ?2, random() WHERE NOT EXISTS (SELECT 1 FROM \"~about\")", Form, Collation.Version);
            store.Run("CREATE TABLE IF NOT EXISTS \"~columns\"(tab TEXT COLLATE NOCASE, n INTEGER, name TEXT, type TEXT, nullable INTEGER, isidentity INTEGER, seed INTEGER, step INTEGER, preset TEXT, called TEXT, PRIMARY KEY (tab, n)) STRICT, WITHOUT ROWID");
            store.Run("CREATE TABLE IF NOT EXISTS \"~keys\"(tab TEXT COLLATE NOCASE, n INTEGER, kind INTEGER, name TEXT, columns TEXT, other TEXT, theirs TEXT, clause TEXT, follows INTEGER, PRIMARY KEY (tab, n)) STRICT, WITHOUT ROWID");
            store.Run("CREATE TABLE IF NOT EXISTS \"~numbers\"(tab TEXT COLLATE NOCASE PRIMARY KEY, last INTEGER) STRICT, WITHOUT ROWID");
            store.Run("CREATE TABLE IF NOT EXISTS \"~procedures\"(name TEXT COLLATE NOCASE PRIMARY KEY, text TEXT) STRICT, WITHOUT ROWID");
            store.Run("CREATE TABLE IF NOT EXISTS \"~triggers\"(name TEXT COLLATE NOCASE PRIMARY KEY, n INTEGER, tab TEXT COLLATE NOCASE, text TEXT, happening INTEGER, instead INTEGER, off INTEGER) STRICT, WITHOUT ROWID");
            store.Run("COMMIT");
        }
        if (store.One("SELECT form FROM \"~about\"") is not Form)
        {
            throw new InvalidDataException("another version's");
        }
        isBrought = store.One("SELECT COUNT(*) FROM sqlite_schema WHERE name='~brought'") is 1L;
        if (isBrought && store.One("SELECT COUNT(*) FROM sqlite_schema WHERE name='~others'") is 1L)
        {
            others.UnionWith(store.Ask("SELECT name FROM \"~others\"").Select(each => (string)each[0]!));
        }
        if (store.One(Letters) is not Collation.Version)
        {
            Order();
        }
    }

    private const string Letters = "SELECT letters FROM \"~about\"";

    /// <summary>Puts every index in the order texts have now: one written by a version with another would no longer find what is in it.</summary>
    private void Order()
    {
        store.Run("BEGIN IMMEDIATE");
        try
        {
            if (store.One(Letters) is not Collation.Version)
            {
                // Twice: SQLite takes rows that are alike in the order of their table, and one kept by its key is put in order itself by the first.
                store.Run("REINDEX");
                store.Run("REINDEX");
                store.Run("UPDATE \"~about\" SET letters=?1, changed=random()", Collation.Version);
            }
            store.Run("COMMIT");
        }
        catch
        {
            if (store.IsInTransaction)
            {
                store.Run("ROLLBACK");
            }
            throw;
        }
    }

    /// <summary>How many times the tables have been read: another once they have changed.</summary>
    public int Readings { get; private set; }

    /// <summary>Reads the tables again where a statement, of whichever process, has made or changed one since: each change leaves a new
    /// number, which none before it had, undone or not.</summary>
    public void Refresh()
    {
        if (store.One("SELECT changed FROM \"~about\"") is long now && now == read)
        {
            return;
        }
        // All of one moment, where another connection may be changing them.
        bool isAlone = !store.IsInTransaction;
        if (isAlone)
        {
            store.Run("BEGIN");
        }
        try
        {
            Read();
        }
        finally
        {
            if (isAlone && store.IsInTransaction)
            {
                store.Run("COMMIT");
            }
        }
    }

    private void Read()
    {
        if (store.One(Letters) is not Collation.Version)
        {
            throw new InvalidDataException("another version's letters");
        }
        Readings++;
        read = null;
        tables.Clear();
        procedures.Clear();
        triggers.Clear();
        schemas.Clear();
        if (store.One("SELECT COUNT(*) FROM sqlite_schema WHERE name='~schemas'") is 1L)
        {
            // The numbers below are the server's own schemas'.
            schemas.AddRange(store.Ask("SELECT name, n+4 FROM \"~schemas\" ORDER BY n").Select(each => ((string)each[0]!, (long)each[1]!)));
        }
        ILookup<string, Column> columns = store.Ask("SELECT tab, name, type, nullable, isidentity, seed, step, preset, called FROM \"~columns\" ORDER BY tab, n")
            .Select(row => (Table: (string)row[0]!, Column: new Column((string)row[1]!, SqlType.Read((string)row[2]!), row[3] is 1L, row[4] is 1L, (long)row[5]!, (long)row[6]!, (string?)row[7]) { Called = (string?)row[8] })).ToLookup(each => each.Table, each => each.Column, StringComparer.OrdinalIgnoreCase);
        ILookup<string, Key> keys = store.Ask("SELECT tab, kind, name, columns, other, theirs, clause, follows FROM \"~keys\" ORDER BY tab, n")
            .Select(row => (Table: (string)row[0]!, Key: new Key((KeyKind)(long)row[1]!, (string)row[2]!, Parted((string)row[3]!), (string?)row[4], row[5] is string theirs ? Parted(theirs) : null) { Clause = (string?)row[6], Follows = row[7] is 1L })).ToLookup(each => each.Table, each => each.Key, StringComparer.OrdinalIgnoreCase);
        foreach (IGrouping<string, Column> table in columns)
        {
            tables[table.Key] = new Table(table.Key, [.. table], [.. keys[table.Key]]);
        }
        foreach (object?[] each in store.Ask("SELECT name, text FROM \"~procedures\""))
        {
            procedures[(string)each[0]!] = (string)each[1]!;
        }
        triggers.AddRange(store.Ask("SELECT name, tab, text, happening, instead, off FROM \"~triggers\" ORDER BY n").Select(each => new Trigger((string)each[0]!, (string)each[1]!, (string)each[2]!, (Happening)(long)each[3]!, each[4] is 1L, each[5] is 1L)));
        read = (long)store.One("SELECT changed FROM \"~about\"")!;
    }

    private static string[] Parted(string text) => text.Split(Apart, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The schemas an app has made, with their numbers.</summary>
    public IReadOnlyList<(string Name, long Id)> Schemas => schemas;

    /// <summary>The name a schema was made by, whatever capitals it is asked for in; null for none of an app's, nor dbo.</summary>
    public string? Schema(string name) => name.Equals(InSchema.Usual, StringComparison.OrdinalIgnoreCase) ? InSchema.Usual : schemas.Find(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Name;

    /// <summary>Notes a schema, in a table that a file has only from its first one on.</summary>
    public void KeepSchema(string name)
    {
        store.Run("CREATE TABLE IF NOT EXISTS \"~schemas\"(n INTEGER PRIMARY KEY, name TEXT COLLATE NOCASE UNIQUE) STRICT");
        store.Run("INSERT INTO \"~schemas\"(name) VALUES (?1)", name);
        store.Run(HasChanged);
    }

    public void ForgetSchema(string name)
    {
        store.Run("DELETE FROM \"~schemas\" WHERE name=?1", name);
        store.Run(HasChanged);
    }

    public IEnumerable<Table> Tables => tables.Values;

    public Table? Find(string name) => tables.GetValueOrDefault(name);

    /// <summary>Whether a name is of a view or a function the file it was brought over from has, which nothing here stands for.</summary>
    public bool IsOther(string name) => others.Contains(name);

    public IEnumerable<string> Procedures => procedures.Keys;

    /// <summary>What a procedure was made by, as it was written; null for none of the name.</summary>
    public string? Procedure(string name) => procedures.GetValueOrDefault(name);

    public void Keep(string procedure, string text)
    {
        store.Run("INSERT INTO \"~procedures\" VALUES (?1,?2) ON CONFLICT(name) DO UPDATE SET text=excluded.text", procedure, text);
        store.Run(HasChanged);
    }

    public void ForgetProcedure(string name)
    {
        store.Run("DELETE FROM \"~procedures\" WHERE name=?1", name);
        store.Run(HasChanged);
    }

    /// <summary>All there are, in the order they were made, which is the order they are run in.</summary>
    public IReadOnlyList<Trigger> Triggers => triggers;

    public Trigger? Trigger(string name) => triggers.Find(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Those of a table that are in force.</summary>
    public IEnumerable<Trigger> TriggersOf(string table) => triggers.Where(each => !each.IsOff && each.Table.Equals(table, StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes down a trigger just made or changed, which stays where it was among the others.</summary>
    public void Keep(Trigger trigger)
    {
        store.Run("INSERT INTO \"~triggers\" VALUES (?1,(SELECT ifnull(max(n),0)+1 FROM \"~triggers\"),?2,?3,?4,?5,?6) ON CONFLICT(name) DO UPDATE SET tab=excluded.tab, text=excluded.text, happening=excluded.happening, instead=excluded.instead, off=excluded.off",
            trigger.Name, trigger.Table, trigger.Text, (long)trigger.On, trigger.IsInstead ? 1L : 0L, trigger.IsOff ? 1L : 0L);
        store.Run(HasChanged);
    }

    public void ForgetTrigger(string name)
    {
        store.Run("DELETE FROM \"~triggers\" WHERE name=?1", name);
        store.Run(HasChanged);
    }

    public void RenameTrigger(string name, string to)
    {
        store.Run("UPDATE \"~triggers\" SET name=?2 WHERE name=?1", name, to);
        store.Run(HasChanged);
    }

    /// <summary>Has a table's triggers go with it, or stay with it under another name.</summary>
    public void ForgetTriggers(string table) => store.Run("DELETE FROM \"~triggers\" WHERE tab=?1", table);

    public void MoveTriggers(string table, string to) => store.Run("UPDATE \"~triggers\" SET tab=?2 WHERE tab=?1", table, to);

    private const string HasChanged = "UPDATE \"~about\" SET changed=random()";

    /// <summary>Writes down a table just made or changed.</summary>
    public void Keep(Table table)
    {
        Forget(table.Name);
        for (int i = 0; i < table.Columns.Count; i++)
        {
            Column each = table.Columns[i];
            store.Run("INSERT INTO \"~columns\" VALUES (?1,?2,?3,?4,?5,?6,?7,?8,?9,?10)", table.Name, (long)i, each.Name, each.Type.ToString(), each.IsNull ? 1L : 0L, each.IsIdentity ? 1L : 0L, each.Seed, each.Step, each.Default, each.Called);
        }
        for (int i = 0; i < table.Keys.Count; i++)
        {
            Key each = table.Keys[i];
            store.Run("INSERT INTO \"~keys\" VALUES (?1,?2,?3,?4,?5,?6,?7,?8,?9)", table.Name, (long)i, (long)each.Kind, each.Name, string.Join(Apart, each.Columns), each.Table, each.Theirs is null ? null : string.Join(Apart, each.Theirs), each.Clause, each.Follows ? 1L : 0L);
        }
    }

    public void Forget(string table)
    {
        store.Run("DELETE FROM \"~columns\" WHERE tab=?1", table);
        store.Run("DELETE FROM \"~keys\" WHERE tab=?1", table);
        // Every connection to the file sees by this that it has to read again.
        store.Run(HasChanged);
    }

    /// <summary>Notes in a database that was brought over from a file of SQL Server's that the app has written to it, once.</summary>
    public void NoteWriting()
    {
        if (isBrought)
        {
            store.Run("UPDATE \"~brought\" SET written=1 WHERE written=0");
        }
    }

    /// <summary>The last number a table's identity column was given, in this file; null before the first.</summary>
    public long? LastNumber(string table) => (long?)store.One("SELECT last FROM \"~numbers\" WHERE tab=?1", table);

    /// <summary>Notes the last number given, which only ever goes on the way the column counts.</summary>
    public void KeepNumber(string table, long last, long step) =>
        store.Run("INSERT INTO \"~numbers\" VALUES (?1,?2) ON CONFLICT(tab) DO UPDATE SET last=iif(?3>0,max(last,excluded.last),min(last,excluded.last))", table, last, step);

    /// <summary>Has a table's numbers begin anew, as those of one made or emptied.</summary>
    public void ForgetNumber(string table) => store.Run("DELETE FROM \"~numbers\" WHERE tab=?1", table);

    public void RenameNumber(string table, string to) => store.Run("UPDATE \"~numbers\" SET tab=?2 WHERE tab=?1", table, to);

    /// <summary>A name as SQLite takes any.</summary>
    public static string Quoted(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    /// <summary>A column's declaration to SQLite: the kind of value that stands for its type, and how its texts compare.</summary>
    public static string Kept(SqlType type) => type switch
    {
        { IsText: true } => $"TEXT {Order(type)}",
        { IsFloat: true } => "REAL",
        { IsBinary: true } or { Kind: SqlKind.UniqueIdentifier } or { Kind: SqlKind.Decimal, Precision: > 18 } => "BLOB",
        _ => "INTEGER",
    };

    public static string Order(SqlType type) => type.IsWide ? "COLLATE s_wide" : "COLLATE s_narrow";

    /// <summary>A name of SQL Server's making for what an app gave none: its kind, its table, its column where it is of one, and a number of its own.</summary>
    public static string MadeUp(string kind, string table, string? column = null) => column is null ? $"{kind}__{Cut(table, 8)}__{Random.Shared.NextInt64(0x1000_0000_0000_0000, long.MaxValue).ToString("X16", CultureInfo.InvariantCulture)}"
        : $"{kind}__{Cut(table, 9)}__{Cut(column, 5)}__{Random.Shared.NextInt64(0x1000_0000, uint.MaxValue).ToString("X8", CultureInfo.InvariantCulture)}";

    private static string Cut(string name, int most) => name[..Math.Min(most, name.Length)];
}
