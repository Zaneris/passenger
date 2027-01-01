using System.Data.Common;
using DuckDB.NET.Data;
using DuckDB.NET.Native;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class DuckDbEngine
{
    public override string DatabaseOf(string connection) => FileOf(connection) is { Length: > 0 } file ? Path.GetFileName(file) : "memory";

    /// <summary>A file holds its one database.</summary>
    public override string InDatabase(string connection, string database) => connection;

    internal override string TablesQuery =>
        "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_catalog=current_database() ORDER BY 1,2";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT schema_name FROM information_schema.schemata WHERE catalog_name=current_database() AND schema_name NOT IN ('information_schema','pg_catalog') ORDER BY 1",
            "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_catalog=current_database() AND table_schema NOT IN ('information_schema','pg_catalog') ORDER BY 1,2",
            "SELECT schema_name, function_name, function_type FROM duckdb_functions() WHERE NOT internal AND database_name=current_database() ORDER BY 1,2");

    internal override string CatalogQuery =>
        "SELECT table_schema, table_name, column_name, data_type FROM information_schema.columns WHERE table_catalog = current_database() "
                + "AND table_schema NOT IN ('information_schema','pg_catalog') ORDER BY 1, 2, ordinal_position";

    internal override string OwnSchemaQuery =>
        "SELECT current_schema()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromDuckDb(Said(rows, 0, rows.ColumnCount - 1));

    /// <summary>The engine Passenger downloads, there before any connection opens.</summary>
    internal override async Task ReadyAsync(CancellationToken cancel)
    {
        try
        {
            await DuckDbNative.Current.ReadyAsync(cancel);
        }
        catch (Updates.ReleaseAssetException failed)
        {
            throw new DatabaseClientException(Refusals.NoDuckDbEngine(failed.Why), failed);
        }
    }

    /// <summary>A DuckDB connection: its file opened as it is, never made where it is not there (as DuckDB would), with none
    /// of the settings its lock holds itself (<see cref="DatabaseReach"/>). Opened writable whatever its mark, as the process
    /// holds one instance of a file for every connection to it, in the first open's mode: a read-only one's reads run in
    /// DuckDB's read-only transaction instead (<see cref="DatabaseClient.BeginReadOnlyAsync"/>).</summary>
    internal override DbConnection Connect(SqlOpening opening)
    {
        string whole = opening.Whole;
        string file = FileOf(whole);
        if (file.Length > 0 && !File.Exists(file))
        {
            throw new DatabaseClientException(DatabaseWords.NoDuckDbFile(file));
        }
        DatabaseReach.CheckDuckDbSettings(whole);
        return new DuckDB.NET.Data.DuckDBConnection(whole);
    }

    /// <summary>A DuckDB file's connection opened read-only for the process, for a file it could not open to write; null for
    /// DuckDB in memory.</summary>
    internal override DbConnection? Apart(DbConnection refused) =>
        refused is DuckDB.NET.Data.DuckDBConnection writable && writable.ConnectionString is var whole && FileOf(whole) is { Length: > 0 } and not ":memory:"
            ? new DuckDB.NET.Data.DuckDBConnection(DatabaseKinds.With(whole, "ACCESS_MODE", "READ_ONLY")) : null;

    /// <summary>A read-only connection's reads in DuckDB's read-only transaction, unless asked otherwise.</summary>
    internal override async Task HeldAsync(DbConnection connection, SqlOpening opening, CancellationToken cancel)
    {
        if (opening.ReadOnly && opening.Transacted)
        {
            await DatabaseClient.BeginReadOnlyAsync(connection, cancel);
        }
    }

    /// <summary>A relative path it reads made the open folder's (<see cref="SqlText.Rooted"/>).</summary>
    internal override string Sent(string statement, string folder) => SqlText.Rooted(statement, folder);

    /// <summary>A folder's file's columns as DuckDB reads it; a table's keys and indexes its own catalog's.</summary>
    internal override async Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        if (table.Schema == DuckDbFiles.Schema)
        {
            DatabaseRows described = await DatabaseClient.ReadAsync(connection, $"DESCRIBE SELECT * FROM {DatabaseClient.Full(source, table)}", [], cancel);
            return new DatabaseSchema(table, [.. described.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[2]) != "NO", false, false))], [], []);
        }
        (string, object?)[] parameters = [("@schema", table.Schema), ("@table", table.Name)];
        DatabaseRows constraints = await DatabaseClient.ReadAsync(connection, "SELECT constraint_type, array_to_string(constraint_column_names, ', ') FROM duckdb_constraints() "
            + "WHERE database_name=current_database() AND schema_name=@schema AND table_name=@table AND constraint_type IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY') ORDER BY 1", parameters, cancel);
        DatabaseRows indexed = await DatabaseClient.ReadAsync(connection, "SELECT index_name, sql FROM duckdb_indexes() WHERE database_name=current_database() AND schema_name=@schema AND table_name=@table ORDER BY 1", parameters, cancel);
        return await DatabaseClient.AnalyticalSchemaAsync(connection, table, " AND table_catalog=current_database()", [.. constraints.Rows.Select(r => $"{Text(r[0])} · {Text(r[1])}")],
            [.. indexed.Rows.Select(r => new DatabasePart(Text(r[0]), $"{Text(r[0])} · {Text(r[1])}"))],
            [.. constraints.Rows.Where(r => Text(r[0]) == "PRIMARY KEY").SelectMany(r => Text(r[1]).Split(", "))], cancel);

        static string Text(object? value) => DatabaseClient.Text(value);
    }

    internal override string PlanAsked(string statement) => $"EXPLAIN (FORMAT json) {statement}";

    public override ConnectionFields FieldsOf(string connection) => new(Database: FileOf(connection));

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.With(baseline, "Data Source", typed.Database?.Trim() ?? string.Empty);

    public override string TitleOf(string written) => FileOf(written) is { Length: > 0 } file ? Path.GetFileName(file) : DatabaseWords.DuckDbInMemory.Shown;

    public override Words DatabasePlaceholder => DatabaseWords.DuckDbFilePlaceholder;

    /// <summary>None named is a database in memory, which reads the folder's files alone.</summary>
    public override string FileMadeWhole(string written, string folder) =>
        DatabaseKinds.With(written, "Data Source", FileOf(written) is { Length: > 0 } file ? PathNames.Canonical(Path.GetFullPath(file, folder)) : ":memory:");

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.DuckDbAsync(connection, target, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} varchar";

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} ALTER COLUMN {column} TYPE {type}";

    internal override string IndexDropped(string name, string own, string table) => $"DROP INDEX {name}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind is DatabaseObjectKind.View or DatabaseObjectKind.Routine ? "OR REPLACE" : null;

    public override string UsualSchema => "main";

    internal override bool ReadsInReadOnlyTransaction => true;

    /// <summary>One statement alone never leaves the read-only transaction it runs in, as one after a COMMIT would. DuckDB
    /// parts statements at a semicolon alone, so a text with none but at its end holds one, though DuckDB may make several of
    /// it (a PIVOT's).</summary>
    public override bool ReadsAlone(DbConnection connection, string text)
    {
        if (!text.AsSpan().TrimEnd("; \t\r\n").Contains(';'))
        {
            return true;
        }
        int found = NativeMethods.ExtractStatements.DuckDBExtractStatements(((DuckDBConnection)connection).NativeConnection, text, out DuckDBExtractedStatements statements);
        using (statements)
        {
            return found <= 1;
        }
    }

    public override string? DriverPackage => "DuckDB.NET.Data";

    internal override int? Claims(FoundConnection found) =>
        found.NamesFile && (found.Reads("DuckDB") || DatabaseKinds.Value(found.Value, "Data Source", "DataSource") is { } file && PathNames.HasExtension(file, [".duckdb", ".ddb"])) ? 51 : null;

    /// <summary>A file it names made whole, a database in memory as it is.</summary>
    internal override string? Found(FoundConnection found, string folder) =>
        DatabaseKinds.Value(found.Value, "Data Source", "DataSource") is { Length: > 0 } file && file != ":memory:"
            ? DatabaseKinds.With(found.Value, "Data Source", FoundPaths.Canonical(Path.GetFullPath(file, folder))) : found.Value;
}
