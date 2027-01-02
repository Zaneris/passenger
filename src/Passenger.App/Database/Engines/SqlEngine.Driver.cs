using System.Data.Common;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>An engine's catalog's reads of a schema's shape, for Compare Schemas (<see cref="SchemaReads"/>): every table's
/// columns, its keys (empty where they are read otherwise), the indexes no constraint makes, and the views, triggers,
/// routines and sequences (null for none).</summary>
internal sealed record ShapeReads(string Columns, string Keys, string Indexes, string Views, string Triggers, string? Routines = null, string? Sequences = null);

/// <summary>A connection's string and settings as an engine's driver is given them to open it: its string whole, whether
/// it is read-only, the server's own name where a tunnel leads there, whether a cloud's sign-in holds it to SSL, and whether
/// a read-only one's reads are to run in a read-only transaction.</summary>
internal sealed record SqlOpening(string Whole, bool ReadOnly, string? Through, bool Held, bool Transacted);

/// <summary>How an engine read in SQL opens a connection through its driver, how its catalog is read, and how its pages,
/// counts, plans and writes are asked (<see cref="DatabaseClient"/>).</summary>
public abstract partial class SqlEngine
{
    /// <summary>Readies what the driver needs before any connection opens.</summary>
    internal virtual Task ReadyAsync(CancellationToken cancel) => Task.CompletedTask;

    /// <summary>A connection made by its driver, not yet opened.</summary>
    internal abstract DbConnection Connect(SqlOpening opening);

    /// <summary>Opens a connection made, signed in as its source says.</summary>
    internal virtual Task OpenAsync(DbConnection connection, DatabaseSource source, CancellationToken cancel) => connection.OpenAsync(cancel);

    /// <summary>Whether a commit that failed was answered, so nothing of it is written: by a server that is still there to ask, not by a connection that broke or
    /// a wait that ran out.</summary>
    internal virtual bool Answered(DbConnection connection, Exception failed) => failed is DbException && connection.State == System.Data.ConnectionState.Open;

    /// <summary>Runs a statement that changes rows: how many it changed itself, those its table's triggers changed apart.</summary>
    internal virtual Task<int> ChangedAsync(DbCommand command, CancellationToken cancel) => command.ExecuteNonQueryAsync(cancel);

    /// <summary>A read-only connection made again for a database its open was refused to write; null where none is.</summary>
    internal virtual DbConnection? Apart(DbConnection refused) => null;

    /// <summary>A parameter as a key of the type named is compared with it, where the server would otherwise compare the two as another type that holds less.</summary>
    internal virtual string Compared(string parameter, string type) => parameter;

    /// <summary>Whether a value read from a column of the type named finds its row again: false for one its server writes with fewer digits than it compares.</summary>
    internal virtual bool TellsApart(string type) => true;

    /// <summary>Readies a parameter whose value is set for a column of the type named, one <paramref name="compared"/> with it or written to it, where its
    /// driver would send the value as another type that holds less.</summary>
    internal virtual void Fit(DbParameter parameter, string type, bool compared)
    {
    }

    /// <summary>What is done on a connection just opened, before what it reaches of this machine is held.</summary>
    internal virtual Task OpenedAsync(DbConnection connection, SqlOpening opening, CancellationToken cancel) => Task.CompletedTask;

    /// <summary>What is done on a connection once what it reaches of this machine is held, as it is handed over.</summary>
    internal virtual Task HeldAsync(DbConnection connection, SqlOpening opening, CancellationToken cancel) => Task.CompletedTask;

    /// <summary>The parameters its catalog's reads of a database take.</summary>
    internal virtual (string, object?)[] CatalogParameters(DatabaseSource source) => [];

    /// <summary>The read of a database's tables: each one's schema and name.</summary>
    internal abstract string TablesQuery { get; }

    /// <summary>A table's or view's columns, keys, indexes and triggers, as its catalog gives them.</summary>
    internal abstract Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel);

    /// <summary>The read of its server's databases; empty for a file, its one database.</summary>
    internal virtual string DatabasesQuery => string.Empty;

    /// <summary>The column of <see cref="DatabasesQuery"/>'s rows a database's name stands in.</summary>
    internal virtual int DatabaseColumn(string[] columns) => 0;

    /// <summary>The reads of a database's schemas (null for its one unnamed schema), its tables and views (each one's schema,
    /// name and type), and its routines (each one's schema, name and kind; null for none).</summary>
    internal abstract (string? Schemas, string Tables, string? Routines) ObjectQueries { get; }

    /// <summary>The read of every table's and view's columns, for completion: each one's schema, table, name and type.</summary>
    internal abstract string CatalogQuery { get; }

    /// <summary>As a console's session opens: whether its server tells the driver of each USE, and how it tells databases' names apart.</summary>
    internal virtual Task<(bool ToldOfUse, StringComparison Names)> SessionOpenedAsync(DbConnection connection, CancellationToken cancel) =>
        Task.FromResult((true, StringComparison.Ordinal));

    /// <summary>What <see cref="CatalogQuery"/> gives: a table's schema, its name, and a column's name and type on each row, one of a table whose columns
    /// can't be read with neither.</summary>
    internal virtual Task<DatabaseRows> CatalogRowsAsync(DbConnection connection, (string, object?)[] named, int limit, CancellationToken cancel) =>
        DatabaseClient.ReadAsync(connection, CatalogQuery, named, cancel, limit);

    /// <summary>The read of the schema a name with no schema is read in; empty for a database with no schema of a name.</summary>
    internal abstract string OwnSchemaQuery { get; }

    /// <summary>The schema a name qualified by its database alone resolves in, where that need not be the session's own.</summary>
    internal virtual Task<string?> DatabaseSchemaAsync(DbConnection connection, (string, object?)[] parameters, CancellationToken cancel) => Task.FromResult<string?>(null);

    /// <summary>What a page's read ends with, taking @offset and @take.</summary>
    internal virtual string Paging => " LIMIT @take OFFSET @offset";

    /// <summary>The count of a read's rows, however many.</summary>
    internal virtual string CountAll => "COUNT(*)";

    /// <summary>A column's value as text, which a filter compares.</summary>
    internal virtual string AsText(string column) => $"CAST({column} AS TEXT)";

    /// <summary>The statement adding a row of every column's default.</summary>
    internal virtual string InsertDefaults(string table) => $"INSERT INTO {table} DEFAULT VALUES";

    /// <summary>A row read by its key, locked until its transaction ends where the database locks so.</summary>
    internal virtual string Locked(string table, string where) => $"SELECT * FROM {table} WHERE {where}";

    /// <summary>A statement asking for its plan, which runs nothing (<see cref="SqlPlans"/>).</summary>
    internal abstract string PlanAsked(string statement);

    /// <summary>What a connection is told before a plan is asked of it, and where the notices it sends are heard.</summary>
    internal virtual Task PlanningAsync(DbConnection connection, List<string> notices, CancellationToken cancel) => Task.CompletedTask;

    /// <summary>A plan as its database answered the ask, in rows or notices.</summary>
    internal abstract PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices);

    /// <summary>A statement as it is sent, where it reads files of the open folder.</summary>
    internal virtual string Sent(string statement, string folder) => statement;

    /// <summary>Whether the library that runs this database in Passenger's own process finds one statement alone in an agent's
    /// text, as it is sent, asked before any of it runs; true for a database whose server is asked instead (<see
    /// cref="DatabaseEngine.HeldRead"/>), and of a text the library can't read, which fails so as it runs.</summary>
    public virtual bool ReadsAlone(DbConnection connection, string text) => true;

    /// <summary>Whether a session's mode can change how its text reads (a backslash in a string, a double quote), which a
    /// read-only connection then checks (<see cref="DatabaseClient.InOtherModeAsync"/>).</summary>
    internal virtual bool HasSqlModes => false;

    /// <summary>For a schema read through information_schema (<see cref="DatabaseClient.InformationSchemaAsync"/>): the
    /// view its columns are read from.</summary>
    internal virtual string ColumnsView => "INFORMATION_SCHEMA.COLUMNS";

    /// <summary>For a schema read through information_schema: a column's type as its server's own definition writes it, in
    /// a read of the columns' view; its data_type where the server writes it so.</summary>
    internal virtual string ColumnType => "data_type";

    /// <summary>For a schema read through information_schema: 1 for a column the server makes itself, else 0.</summary>
    internal virtual string GeneratedColumn => "0";

    /// <summary>For a schema read through information_schema: the read of a table's indexes, each one's name and what it
    /// covers; null for a database with none.</summary>
    internal virtual string? IndexesQuery => null;

    /// <summary>For a schema read through information_schema: the read of a table's triggers, each one's name and when it
    /// fires; null for a database with none.</summary>
    internal virtual string? TriggersQuery => null;

    /// <summary>A column's type where its server writes it otherwise than a read gives it, by its table and name: a table's
    /// of a schema, or every table's where <paramref name="table"/> is null.</summary>
    internal virtual Task<Dictionary<(string Table, string Column), string>> ColumnTypesAsync(DbConnection connection, IEnumerable<string> types, string schema, string? table,
        CancellationToken cancel) => Task.FromResult<Dictionary<(string Table, string Column), string>>([]);

    /// <summary>For a schema read through information_schema: what lays a table's rows out besides its keys.</summary>
    internal virtual Task<IEnumerable<string>> LaidOutAsync(DbConnection connection, (string, object?)[] parameters, CancellationToken cancel) =>
        Task.FromResult<IEnumerable<string>>([]);

    /// <summary>Whether a connection's server keeps partitions as tables (<see cref="DatabasePartitions"/>).</summary>
    internal virtual bool KeepsPartitions(DbConnection connection) => false;

    /// <summary>A cell of a plan's rows as text.</summary>
    protected static string Said(DatabaseRows rows, int row, int column) => Convert.ToString(rows.Rows[row][column], CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>A server's connection names its host and database.</summary>
    public override Words? WhyNotWritten(string? host, string? database) =>
        !IsFile && (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(database)) ? DatabaseWords.EnterHostAndDatabase : null;

    /// <summary>An object's definition as its database gives it, a table's with its indexes and triggers after it (<see cref="DatabaseDdl"/>).</summary>
    internal abstract Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel);

    /// <summary>A column added to a table, for a script to name and type.</summary>
    internal virtual string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} text";

    /// <summary>A column's type changed, for a script to change; else its name kept, where the database changes no type in place.</summary>
    internal virtual string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} RENAME COLUMN {column} TO {column}";

    /// <summary>A trigger dropped, named whole or by its own name on its table.</summary>
    internal virtual string TriggerDropped(string name, string own, string table) => $"DROP TRIGGER {name}";

    /// <summary>An index dropped, named whole or by its own name on its table.</summary>
    internal virtual string IndexDropped(string name, string own, string table) => $"DROP INDEX {own} ON {table}";

    internal virtual string ColumnDropped(string table, string own) => $"ALTER TABLE {table} DROP COLUMN {own}";

    /// <summary>The words a definition's CREATE takes to replace what stands (CREATE OR REPLACE, CREATE OR ALTER); null where
    /// the database has none for the object, which is dropped and made again.</summary>
    internal virtual string? Replacing(DatabaseObjectKind kind) => null;

    /// <summary>Its catalog's reads of a schema's shape, for Compare Schemas (<see cref="SchemaReads"/>); null where it reads none.</summary>
    internal virtual ShapeReads? Shapes => null;

    /// <summary>A schema's primary and foreign keys, by the shape's read of them.</summary>
    internal virtual async Task<List<object?[]>> ShapeKeysAsync(DbConnection connection, string keys, (string, object?)[] named, CancellationToken cancel) =>
        [.. (await DatabaseClient.ReadAsync(connection, keys, named, cancel, limit: 100_000)).Rows];

    /// <summary>The read of a schema's indexes, as the server's catalog can give them.</summary>
    internal virtual Task<string> ShapeIndexesAsync(DbConnection connection, string indexes, CancellationToken cancel) => Task.FromResult(indexes);

    internal virtual Task<IReadOnlyList<RoutineShape>> ShapeRoutinesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel) =>
        SchemaReads.RoutinesAsync(connection, Shapes?.Routines, named, cancel);

    internal virtual Task<IReadOnlyList<SequenceShape>> ShapeSequencesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel) =>
        SchemaReads.SequencesAsync(connection, Shapes?.Sequences, named, cancel);

    /// <summary>A view's definition as compared, written as its server gives it.</summary>
    internal virtual string ShapeView(string definition, string schema) => definition;

    /// <summary>Whether its catalog writes a column with no default as NULL.</summary>
    internal virtual bool WritesNoDefaultAsNull => false;

    /// <summary>Whether a read-only connection's reads run in its read-only transaction, the connection itself writable.</summary>
    internal virtual bool ReadsInReadOnlyTransaction => false;
}
