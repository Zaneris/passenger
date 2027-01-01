using System.Data.Common;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class SqliteEngine
{
    public override DbConnectionStringBuilder Builder(string connection) => new SqliteConnectionStringBuilder(connection);

    public override string FileOf(string connection) => new SqliteConnectionStringBuilder(connection).DataSource;

    public override string DatabaseOf(string connection) => Path.GetFileName(new SqliteConnectionStringBuilder(connection).DataSource);

    /// <summary>By SQLite's own backup, which takes what a journal beside the file holds too; a copy that failed is taken away.</summary>
    internal override Action<string, string> CopyFile => (file, copy) =>
    {
        try
        {
            using SqliteConnection from = new(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ConnectionString);
            using SqliteConnection to = new(new SqliteConnectionStringBuilder { DataSource = copy, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ConnectionString);
            from.Open();
            to.Open();
            from.BackupDatabase(to);
        }
        catch (SqliteException)
        {
            File.Delete(copy);
            throw;
        }
    };

    /// <summary>A file holds its one database.</summary>
    public override string InDatabase(string connection, string database) => connection;

    internal override string TablesQuery =>
        "SELECT '', name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name";

    internal override string CatalogQuery =>
        "SELECT '', m.name, p.name, p.type FROM sqlite_schema m JOIN pragma_table_info(m.name) p WHERE m.type IN ('table','view') AND m.name NOT LIKE 'sqlite_%' ORDER BY m.name, p.cid";

    /// <summary>Every table and view at once, else each by itself: one SQLite can't read (a view over a table since dropped) fails them all.</summary>
    internal override async Task<DatabaseRows> CatalogRowsAsync(DbConnection connection, (string, object?)[] named, int limit, CancellationToken cancel)
    {
        try
        {
            return await base.CatalogRowsAsync(connection, named, limit, cancel);
        }
        catch (SqliteException)
        {
            DatabaseRows tables = await DatabaseClient.ReadAsync(connection,
                "SELECT '', name, NULL, NULL FROM sqlite_schema WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%' ORDER BY name", [], cancel, limit);
            List<object?[]> rows = [];
            foreach (object?[] table in tables.Rows)
            {
                try
                {
                    DatabaseRows columns = await DatabaseClient.ReadAsync(connection, "SELECT '', @table, name, type FROM pragma_table_info(@table) ORDER BY cid", [("@table", table[1])], cancel, limit);
                    rows.AddRange(columns.RowCount > 0 ? columns.Rows : [table]);
                }
                catch (SqliteException unread)
                {
                    IdeLog.Write(IdeLog.Ide, $"Database completion: the columns of one of SQLite's tables or views could not be read: {unread.Message}");
                    rows.Add(table);
                }
            }
            return new DatabaseRows(tables.Columns, [.. rows.Take(limit)], rows.Count > limit);
        }
    }

    internal override string OwnSchemaQuery =>
        string.Empty;

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromSqlite([.. Enumerable.Range(0, rows.RowCount).Select(r => (Convert.ToInt64(rows.Rows[r][0], CultureInfo.InvariantCulture),
                Convert.ToInt64(rows.Rows[r][1], CultureInfo.InvariantCulture), Said(rows, r, rows.ColumnCount - 1)))]);

    internal override DbConnection Connect(SqlOpening opening) =>
        new SqliteConnection(new SqliteConnectionStringBuilder(opening.Whole) { Mode = opening.ReadOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite, Pooling = false }.ConnectionString);

    public override bool ReadsAlone(DbConnection connection, string text) => DatabaseReach.ReadsAlone((SqliteConnection)connection, text);

    /// <summary>Its pragmas' columns, keys, indexes and triggers, a key of several columns one key.</summary>
    internal override async Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        List<DatabaseColumn> columns = [];
        List<string> keys = [];
        List<DatabasePart> indexes = [];
        List<DatabasePart> triggers = [];
        DatabaseRows info = await DatabaseClient.ReadAsync(connection, "SELECT name, type, \"notnull\", pk, hidden FROM pragma_table_xinfo(@table)", [("@table", table.Name)], cancel);
        foreach (object?[] row in info.Rows)
        {
            bool primary = Convert.ToInt32(row[3], CultureInfo.InvariantCulture) > 0;
            columns.Add(new DatabaseColumn((string)row[0]!, (string)row[1]!, Convert.ToInt32(row[2], CultureInfo.InvariantCulture) == 0 && !primary,
                primary, Convert.ToInt32(row[4], CultureInfo.InvariantCulture) > 0));
        }
        // A key of several columns is one key, its columns in the key's order.
        string[] primaryKey = [.. info.Rows.Where(r => Convert.ToInt32(r[3], CultureInfo.InvariantCulture) > 0).OrderBy(r => Convert.ToInt32(r[3], CultureInfo.InvariantCulture))
            .Select(r => (string)r[0]!)];
        if (primaryKey.Length > 0)
        {
            keys.Add($"PRIMARY KEY · {string.Join(", ", primaryKey)}");
        }
        DatabaseRows foreign = await DatabaseClient.ReadAsync(connection, "SELECT id, \"from\", \"table\", \"to\" FROM pragma_foreign_key_list(@table) ORDER BY id, seq", [("@table", table.Name)], cancel);
        keys.AddRange(foreign.Rows.GroupBy(r => Convert.ToInt64(r[0], CultureInfo.InvariantCulture))
            .Select(g => $"FOREIGN KEY · {string.Join(", ", g.Select(r => $"{r[1]} → {r[2]}.{r[3]}"))}"));
        DatabaseRows indexed = await DatabaseClient.ReadAsync(connection, "SELECT name, \"unique\" FROM pragma_index_list(@table)", [("@table", table.Name)], cancel);
        foreach (object?[] index in indexed.Rows)
        {
            DatabaseRows fields = await DatabaseClient.ReadAsync(connection, "SELECT name FROM pragma_index_info(@index)", [("@index", index[0])], cancel);
            indexes.Add(new DatabasePart((string)index[0]!,
                $"{index[0]} · {(Convert.ToInt32(index[1], CultureInfo.InvariantCulture) != 0 ? "UNIQUE · " : string.Empty)}{string.Join(", ", fields.Rows.Select(r => r[0]))}"));
        }
        DatabaseRows made = await DatabaseClient.ReadAsync(connection, "SELECT name, sql FROM sqlite_schema WHERE type='trigger' AND tbl_name=@table ORDER BY name", [("@table", table.Name)], cancel);
        triggers.AddRange(made.Rows.Select(r => new DatabasePart((string)r[0]!, DatabaseDdl.TriggerWhen(Convert.ToString(r[1], CultureInfo.InvariantCulture) ?? string.Empty, source.Kind))));
        return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
    }

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (null, "SELECT '', name, type FROM sqlite_schema WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%' ORDER BY name", null);

    internal override string PlanAsked(string statement) => $"EXPLAIN QUERY PLAN {statement}";

    public override ConnectionFields FieldsOf(string connection) => new(Database: new SqliteConnectionStringBuilder(connection).DataSource);

    public override string Written(string baseline, ConnectionFields typed, string? was) =>
        new SqliteConnectionStringBuilder(baseline) { DataSource = typed.Database ?? string.Empty }.ConnectionString;

    public override string TitleOf(string written) => Path.GetFileName(new SqliteConnectionStringBuilder(written).DataSource);

    public override Words DatabasePlaceholder => DatabaseWords.SqliteFilePlaceholder;

    /// <summary>A file it names, never a database in memory.</summary>
    public override string FileMadeWhole(string written, string folder)
    {
        SqliteConnectionStringBuilder sqlite = new(written);
        if (string.IsNullOrWhiteSpace(sqlite.DataSource) || sqlite.DataSource == ":memory:" || sqlite.Mode == SqliteOpenMode.Memory)
        {
            throw new RefusedException(DatabaseWords.ChooseSqliteFile);
        }
        sqlite.DataSource = PathNames.Canonical(Path.GetFullPath(sqlite.DataSource, folder));
        return sqlite.ConnectionString;
    }

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.SqliteAsync(connection, target, cancel);

    internal override string TriggerDropped(string name, string own, string table) => $"DROP TRIGGER {own}";

    internal override string IndexDropped(string name, string own, string table) => $"DROP INDEX {own}";

    /// <summary>Its catalog's reads of a schema's shape, for Compare Schemas.</summary>
    internal override ShapeReads? Shapes { get; } = new(
        "SELECT m.name, p.name, p.type, p.\"notnull\" = 0 AND p.pk = 0, p.dflt_value FROM sqlite_schema m JOIN pragma_table_info(m.name) p "
            + "WHERE m.type='table' AND m.name NOT LIKE 'sqlite_%' ORDER BY m.name, p.cid",
        string.Empty,
        "SELECT m.name, l.name, l.\"unique\", (SELECT group_concat(i.name, ',') FROM (SELECT name FROM pragma_index_info(l.name) ORDER BY seqno) i), "
            + "CASE WHEN l.partial OR EXISTS (SELECT 1 FROM pragma_index_info(l.name) WHERE name IS NULL) THEN (SELECT sql FROM sqlite_schema s WHERE s.type='index' "
            + "AND s.name=l.name) END FROM sqlite_schema m JOIN pragma_index_list(m.name) l WHERE m.type='table' AND l.origin='c' ORDER BY 1, 2",
        "SELECT name, sql FROM sqlite_schema WHERE type='view' ORDER BY 1",
        Triggers: "SELECT name, tbl_name, sql FROM sqlite_schema WHERE type='trigger' ORDER BY 2, 1");

    /// <summary>Each table's by its own pragmas.</summary>
    internal override Task<List<object?[]>> ShapeKeysAsync(DbConnection connection, string keys, (string, object?)[] named, CancellationToken cancel) =>
        SchemaReads.SqliteKeysAsync(connection, cancel);

    public override string? SchemaOf(string database) => string.Empty;

    public override string UsualSchema => "main";

    internal override int? Claims(FoundConnection found) => found.NamesFile ? 52 : null;

    /// <summary>The file it names made whole; none for a database in memory.</summary>
    internal override string? Found(FoundConnection found, string folder)
    {
        SqliteConnectionStringBuilder sqlite = new(found.Value);
        if (sqlite.DataSource == ":memory:" || sqlite.Mode == SqliteOpenMode.Memory)
        {
            return null;
        }
        sqlite.DataSource = FoundPaths.Canonical(Path.GetFullPath(sqlite.DataSource, folder));
        return sqlite.ConnectionString;
    }
}
