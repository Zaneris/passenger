using System.Data.Common;
using System.Globalization;

namespace Passenger.App.Database;

/// <summary>A schema's shape read from its server's own catalog (PostgreSQL's pg_catalog, MySQL's information_schema and
/// SHOW CREATE, SQL Server's sys views, SQLite's schema table and pragmas): every table's columns with their full types,
/// NULL and defaults, its primary key, its foreign keys and the indexes no constraint makes, and every view's, trigger's
/// and routine's definition and sequence's settings (an extension's routines, a column's own sequence and a partition, which
/// stands under its table, left out).</summary>
internal static class SchemaReads
{
    public static async Task<SchemaShape> ReadAsync(DatabaseSource source, string schema, CancellationToken cancel)
    {
        await using DbConnection connection = await DatabaseClient.OpenAsync(source, cancel);
        (string, object?)[] named = [("@schema", schema)];
        DatabaseKind kind = source.Kind;
        SqlEngine engine = source.Sql;
        ShapeReads sql = engine.Shapes ?? throw new RefusedException(Refusals.NoSchemaReads(engine.Title));
        DatabaseRows columnRows = await DatabaseClient.ReadAsync(connection, sql.Columns, named, cancel, limit: 100_000);
        List<object?[]> keyRows = await engine.ShapeKeysAsync(connection, sql.Keys, named, cancel);
        DatabaseRows indexRows = await DatabaseClient.ReadAsync(connection, await engine.ShapeIndexesAsync(connection, sql.Indexes, cancel), named, cancel, limit: 100_000);
        DatabaseRows viewRows = await DatabaseClient.ReadAsync(connection, sql.Views, named, cancel, limit: 10_000);
        Dictionary<(string Table, string Column), string> vectors = await engine.ColumnTypesAsync(connection, columnRows.Rows.Select(r => Text(r[2])), schema, null, cancel);
        // A partition stands under its table, with its keys, indexes and triggers; the catalog read here holds every partition's table.
        DatabasePartitions partitions = await DatabasePartitions.ReadAsync(connection, kind, cancel);
        bool Partition(string table) => partitions.StandsUnder(schema, table, static (_, _) => true);
        List<TableShape> tables = [];
        foreach (IGrouping<string, object?[]> table in columnRows.Rows.GroupBy(r => Text(r[0])).Where(t => !Partition(t.Key)))
        {
            List<ColumnShape> columns = [.. table.Select(r => new ColumnShape(Text(r[1]), vectors.GetValueOrDefault((table.Key, Text(r[1])), Text(r[2])), Truth(r[3]), Default(engine, r[4])))];
            IEnumerable<object?[]> keys = keyRows.Where(k => Text(k[0]) == table.Key);
            tables.Add(new TableShape(table.Key, columns,
                keys.Where(k => Text(k[2]) == "p").Select(k => Listed(k[3])).FirstOrDefault() ?? [],
                [.. keys.Where(k => Text(k[2]) == "f").Select(k => new ForeignKeyShape(Text(k[1]), Listed(k[3]), Text(k[4]), Listed(k[5]),
                    k.Length > 6 && Text(k[6]) is { Length: > 0 } other && other != schema ? other : string.Empty))],
                [.. indexRows.Rows.Where(i => Text(i[0]) == table.Key).Select(i => new IndexShape(Text(i[1]), Truth(i[2]), Listed(i[3]), i.Length > 4 ? Text(i[4]) : string.Empty))])
            {
                PrimaryKeyName = keys.Where(k => Text(k[2]) == "p").Select(k => Text(k[1])).FirstOrDefault(),
                DefaultNames = table.Where(r => r.Length > 5 && r[5] is not (null or DBNull)).ToDictionary(r => Text(r[1]), r => Text(r[5])),
            });
        }
        List<ViewShape> views = [.. viewRows.Rows.Select(r => new ViewShape(Text(r[0]), engine.ShapeView(Text(r[1]), schema)))];
        return new SchemaShape(kind, engine.NamesSchemas ? schema : string.Empty, tables, views)
        {
            Triggers = [.. (await ReadAsync(connection, sql.Triggers, named, cancel)).Where(r => !Partition(Text(r[1]))).Select(r => new TriggerShape(Text(r[0]), Text(r[1]), Text(r[2])))],
            Routines = await engine.ShapeRoutinesAsync(connection, schema, named, cancel),
            Sequences = await engine.ShapeSequencesAsync(connection, schema, named, cancel),
        };
    }

    /// <summary>MySQL's indexes as its catalog gives them where a key part may be an expression (8.0.13 on): such an index's
    /// definition its key parts in turn, a column's quoted and an expression's in its brackets, as CREATE INDEX takes them.</summary>
    internal const string MySqlExpressionIndexes =
        "SELECT s.TABLE_NAME, s.INDEX_NAME, MAX(s.NON_UNIQUE)=0, GROUP_CONCAT(s.COLUMN_NAME ORDER BY s.SEQ_IN_INDEX), "
        + "CASE WHEN MAX(s.EXPRESSION IS NOT NULL) THEN CONCAT('(', GROUP_CONCAT(COALESCE(CONCAT('`', REPLACE(s.COLUMN_NAME, '`', '``'), '`'), "
        + "CONCAT('(', s.EXPRESSION, ')')) ORDER BY s.SEQ_IN_INDEX SEPARATOR ', '), ')') ELSE '' END FROM information_schema.STATISTICS s "
        + "WHERE s.TABLE_SCHEMA=@schema AND s.INDEX_NAME<>'PRIMARY' AND NOT EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS t "
        + "WHERE t.CONSTRAINT_SCHEMA=s.TABLE_SCHEMA AND t.TABLE_NAME=s.TABLE_NAME AND t.CONSTRAINT_NAME=s.INDEX_NAME) GROUP BY s.TABLE_NAME, s.INDEX_NAME ORDER BY 1, 2";

    /// <summary>Whether the server's catalog says an index's key part may be an expression, as MySQL's does and MariaDB's not.</summary>
    internal static async Task<bool> ReadsExpressionsAsync(DbConnection connection, CancellationToken cancel) =>
        (await DatabaseClient.ReadAsync(connection, "SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA='information_schema' "
            + "AND TABLE_NAME='STATISTICS' AND COLUMN_NAME='EXPRESSION'", [], cancel, limit: 1)).Rows is [[{ } count, ..], ..]
        && Convert.ToInt64(count, CultureInfo.InvariantCulture) > 0;

    /// <summary>The schema's functions and procedures as one read gives them, each its name, kind and definition; none where
    /// the engine reads none.</summary>
    internal static async Task<IReadOnlyList<RoutineShape>> RoutinesAsync(DbConnection connection, string? sql, (string, object?)[] named, CancellationToken cancel) =>
        sql is null ? [] : [.. (await ReadAsync(connection, sql, named, cancel)).Select(r => new RoutineShape(Text(r[0]), Text(r[1]), Text(r[2])))];

    /// <summary>MySQL's functions and procedures, each by its SHOW CREATE, without its definer, which only the server it was
    /// made on knows.</summary>
    internal static async Task<IReadOnlyList<RoutineShape>> MySqlRoutinesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel)
    {
        List<RoutineShape> routines = [];
        foreach (object?[] row in await ReadAsync(connection, "SELECT ROUTINE_NAME, ROUTINE_TYPE FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA=@schema ORDER BY 1", named, cancel))
        {
            string type = Text(row[1]) == "PROCEDURE" ? "PROCEDURE" : "FUNCTION";
            object?[][] made = await ReadAsync(connection, $"SHOW CREATE {type} {SqlText.QuotedName(DatabaseKind.MySql, schema)}.{SqlText.QuotedName(DatabaseKind.MySql, Text(row[0]))}", [], cancel);
            if (made is [{ Length: > 2 } shown, ..])
            {
                routines.Add(new RoutineShape(Text(row[0]), type, WithoutDefiner(Text(shown[2]))));
            }
        }
        return routines;
    }

    /// <summary>The schema's sequences but those a column owns, as one read gives them; none where the engine reads none.</summary>
    internal static async Task<IReadOnlyList<SequenceShape>> SequencesAsync(DbConnection connection, string? sql, (string, object?)[] named, CancellationToken cancel) =>
        sql is null ? [] : [.. (await ReadAsync(connection, sql, named, cancel)).Select(Sequence)];

    /// <summary>MariaDB's sequences, each read from itself, as its catalog lists its sequences as tables.</summary>
    internal static async Task<IReadOnlyList<SequenceShape>> MySqlSequencesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel)
    {
        List<SequenceShape> sequences = [];
        foreach (object?[] row in await ReadAsync(connection, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=@schema AND TABLE_TYPE='SEQUENCE' ORDER BY 1", named, cancel))
        {
            object?[][] read = await ReadAsync(connection, "SELECT start_value, increment, minimum_value, maximum_value, cycle_option FROM "
                + $"{SqlText.QuotedName(DatabaseKind.MySql, schema)}.{SqlText.QuotedName(DatabaseKind.MySql, Text(row[0]))}", [], cancel);
            if (read is [var settings, ..])
            {
                sequences.Add(Sequence([row[0], string.Empty, .. settings]));
            }
        }
        return sequences;
    }

    private static SequenceShape Sequence(object?[] row) => new(Text(row[0]), Text(row[1]), Text(row[2]), Text(row[3]), Text(row[4]), Text(row[5]), Truth(row[6]));

    private static async Task<object?[][]> ReadAsync(DbConnection connection, string sql, (string, object?)[] named, CancellationToken cancel) =>
        (await DatabaseClient.ReadAsync(connection, sql, named, cancel, limit: 10_000)).Rows;

    /// <summary>A MySQL statement without its DEFINER clause.</summary>
    private static string WithoutDefiner(string statement)
    {
        int at = statement.IndexOf("DEFINER=", StringComparison.OrdinalIgnoreCase);
        int end = at < 0 ? -1 : statement.IndexOf(' ', at);
        return at < 0 || end < 0 ? statement : statement[..at] + statement[(end + 1)..];
    }

    /// <summary>SQLite's primary keys and foreign keys, each table's read by its own pragmas.</summary>
    internal static async Task<List<object?[]>> SqliteKeysAsync(DbConnection connection, CancellationToken cancel)
    {
        List<object?[]> keys = [];
        DatabaseRows tables = await DatabaseClient.ReadAsync(connection, "SELECT name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY 1", [], cancel);
        foreach (string table in tables.Rows.Select(r => Text(r[0])))
        {
            DatabaseRows primary = await DatabaseClient.ReadAsync(connection, "SELECT name FROM pragma_table_info(@table) WHERE pk > 0 ORDER BY pk", [("@table", table)], cancel);
            if (primary.Rows.Length > 0)
            {
                keys.Add([table, "primary", "p", string.Join(',', primary.Rows.Select(r => Text(r[0]))), null, null]);
            }
            DatabaseRows foreign = await DatabaseClient.ReadAsync(connection, "SELECT id, \"from\", \"table\", \"to\" FROM pragma_foreign_key_list(@table) ORDER BY id, seq", [("@table", table)], cancel);
            foreach (IGrouping<string, object?[]> key in foreign.Rows.GroupBy(r => Text(r[0])))
            {
                keys.Add([table, $"{table}_fk{key.Key}", "f", string.Join(',', key.Select(r => Text(r[1]))), Text(key.First()[2]), string.Join(',', key.Select(r => Text(r[3])))]);
            }
        }
        return keys;
    }

    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    private static bool Truth(object? value) => value switch
    {
        bool truth => truth,
        null => false,
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0,
    };

    private static IReadOnlyList<string> Listed(object? value) => Text(value) is { Length: > 0 } list ? list.Split(',') : [];

    /// <summary>A column's default as its server writes it, none where it has none (<see cref="SqlEngine.WritesNoDefaultAsNull"/>).</summary>
    private static string? Default(SqlEngine engine, object? value) =>
        value is null or DBNull || Text(value) is "" || engine.WritesNoDefaultAsNull && Text(value) == "NULL" ? null : Text(value);
}
