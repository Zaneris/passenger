using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using JustyBase.NetezzaDriver;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;
using Passenger.App.Containers;
using Passenger.App.Tables;
using Passenger.Core;

namespace Passenger.App.Database;

public sealed record DatabaseFilter(string Column, string Value, string Operator);

/// <summary>A table filter's comparisons, as its <see cref="DatabaseFilter.Operator"/> names them.</summary>
public static class DatabaseFilters
{
    public const string Sql = "SQL condition";
    public const string Contains = "Contains";
    public const string EqualTo = "Equals";
    public const string IsNull = "Is NULL";
    public const string IsNotNull = "Is not NULL";
}

internal static partial class DatabaseClient
{
    internal const int PageSize = 100;

    /// <summary>Opens a connection and lets it go, running nothing on it; one whose client has no connection to open reads
    /// the server's databases.</summary>
    internal static async Task CheckAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (source.Engine.SpeaksSql)
        {
            await using DbConnection connection = await OpenAsync(source, cancel, transacted: false);
        }
        else
        {
            await DatabasesAsync(source, cancel);
        }
    }

    /// <summary>Opens a connection, whole (<see cref="Whole"/>), through its SSH tunnel where it has one (its certificate still checked
    /// against its server's own name), held to what it reaches of this machine (<see cref="DatabaseReach"/>, <see cref="NetezzaTransfers"/>).
    /// A read-only connection is one the server holds read-only too where it can: SQLite's file opened read-only, PostgreSQL's and
    /// MySQL's sessions' transactions read-only, SQL Server's asked for a read-only session, DuckDB's opened in its read-only
    /// transaction (<see cref="BeginReadOnlyAsync"/>) unless <paramref name="transacted"/> is false.</summary>
    internal static async Task<DbConnection> OpenAsync(DatabaseSource source, CancellationToken cancel, bool transacted = true)
    {
        SqlEngine engine = source.Sql;
        await engine.ReadyAsync(cancel);
        string whole = Whole(source);
        bool held = false;
        if (source.SignIn is { } signIn)
        {
            held = DatabaseSsl.Holds(source.Kind, whole, signIn.Kind);
            whole = await CloudSignIns.SignedInAsync(source, whole, signIn, cancel);
        }
        string? through = null;
        if (source.Tunnel is { } tunnel && engine.Tunnels)
        {
            (string host, int port) = engine.Endpoint(whole);
            whole = engine.AtLoopback(whole, await SshTunnels.PortAsync(source, tunnel, host, port, cancel), host);
            through = host;
        }
        SqlOpening opening = new(whole, source.Mark == DatabaseMark.ReadOnly, through, held, transacted);
        DbConnection connection = Held(engine, engine.Connect(opening));
        try
        {
            try
            {
                await engine.OpenAsync(connection, source, cancel);
            }
            catch (DbException) when (opening.ReadOnly && engine.Apart(connection) is { } apart)
            {
                // A file this process may not write (another program holds it, the person may not) opens read-only, as nothing could write it anyway.
                await connection.DisposeAsync();
                connection = Held(engine, apart);
                await connection.OpenAsync(cancel);
            }
            catch (DbException failed) when (held && DatabaseSsl.WhyNotSent(failed, through ?? engine.Endpoint(whole).Host) is { } why)
            {
                throw new DatabaseClientException(why, failed);
            }
            await engine.OpenedAsync(connection, opening, cancel);
            await DatabaseReach.HoldAsync(connection, source, cancel);
            await engine.HeldAsync(connection, opening, cancel);
            return connection;
        }
        catch (Exception)
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>A connection whose file, where it is one, no reader in this process takes the engine's lock off until it is disposed.</summary>
    private static DbConnection Held(SqlEngine engine, DbConnection connection)
    {
        if (engine.IsFile && engine.FileOf(connection.ConnectionString) is { Length: > 0 } file && File.Exists(file))
        {
            DatabaseReach.Keep(connection, file);
        }
        return connection;
    }

    /// <summary>What a read held to the first <paramref name="read"/> of <paramref name="whole"/> things (a count where it is
    /// known) says beside its rows: how many it read, and that its filter and sort hold among those alone; <paramref name="noun"/>
    /// is rows, items or elements.</summary>
    internal static Words ReadOf(long read, long? whole, string noun) =>
        whole is { } all ? DatabaseWords.ReadFirstOf(noun, read, all) : DatabaseWords.ReadFirst(noun, read);

    /// <summary>A connection's string whole, as every client of it opens it: its secret parts read from the system's store
    /// where they are kept there, and a found connection's own settings laid over it, each secret marked so no message says it;
    /// refused before any is read where its login would go elsewhere than where it belongs (<see cref="LoginServers.Check"/>).</summary>
    internal static string Whole(DatabaseSource source)
    {
        LoginServers.Check(source);
        string whole = source.ConnectionString;
        if (source.SecretKept && SystemCredentials.Read(DatabaseController.CredentialService, source.Account) is { Length: > 0 } secret)
        {
            MarkSecrets(secret);
            whole = KeptConnection.Joined(source.Kind, whole, secret);
        }
        if (source.Over.Length > 0)
        {
            string? overSecret = SystemCredentials.Read(DatabaseController.CredentialService, source.OverAccount);
            MarkSecrets(overSecret);
            whole = DatabaseKinds.LaidOver(source.Kind, whole, KeptConnection.Joined(source.Kind, source.Over, overSecret));
        }
        return whole;
    }

    /// <summary>Begins DuckDB's read-only transaction, which refuses any change whatever its file's instance allows; closing
    /// the connection rolls it back.</summary>
    internal static async Task BeginReadOnlyAsync(DbConnection connection, CancellationToken cancel)
    {
        await using DbCommand begin = connection.CreateCommand();
        begin.CommandText = "BEGIN TRANSACTION READ ONLY";
        await begin.ExecuteNonQueryAsync(cancel);
    }

    /// <summary>Marks each part of a connection string's secret parts, so no message says them.</summary>
    internal static void MarkSecrets(string? secret)
    {
        if (secret is not { Length: > 0 })
        {
            return;
        }
        DbConnectionStringBuilder parts = new() { ConnectionString = secret };
        foreach (string key in parts.Keys)
        {
            ContainerSecrets.Mark(Convert.ToString(parts[key], CultureInfo.InvariantCulture) ?? string.Empty);
        }
    }

    internal static string Quote(DatabaseKind kind, string name) => SqlText.QuotedName(kind, name);

    /// <summary>A table as a statement names it: one of the folder's files listed for DuckDB by its full path, which is all
    /// DuckDB's lock lets it read (<see cref="DatabaseReach"/>).</summary>
    internal static string Full(DatabaseSource source, DatabaseTable table) =>
        source.Engine.ReadsFolderFiles && table.Schema == DuckDbFiles.Schema ? DuckDbFiles.Read(source.Folder, table.Name)
        : (table.Schema.Length > 0 ? Quote(source.Kind, table.Schema) + "." : string.Empty) + Quote(source.Kind, table.Name);

    internal static async Task<IReadOnlyList<DatabaseTable>> TablesAsync(DatabaseSource source, CancellationToken cancel)
    {
        await using DbConnection connection = await OpenAsync(source, cancel);
        DatabaseRows rows = await ReadAsync(connection, source.Sql.TablesQuery, source.Sql.CatalogParameters(source), cancel, limit: 10000);
        return [.. rows.Rows.Select(r => new DatabaseTable((string)r[0]!, (string)r[1]!))];
    }

    internal static async Task<DatabaseSchema> SchemaAsync(DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        if (source.Engine.Store is { } store)
        {
            return await store.Schema(source, table, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        return await source.Sql.SchemaAsync(connection, source, table, cancel);
    }

    /// <summary>A table's or view's columns, keys, indexes and triggers as information_schema and its server's own catalog
    /// give them (<see cref="SqlEngine.ColumnsView"/> and the members after it).</summary>
    internal static async Task<DatabaseSchema> InformationSchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        SqlEngine engine = source.Sql;
        List<DatabaseColumn> columns = [];
        List<string> keys = [];
        List<DatabasePart> indexes = [];
        List<DatabasePart> triggers = [];
        (string, object?)[] parameters = [("@schema", table.Schema), ("@table", table.Name)];
        // SQL Server resolves even system names under the database collation, where i and I can differ.
        DatabaseRows info = await ReadAsync(connection, $"SELECT COLUMN_NAME, {engine.ColumnType}, IS_NULLABLE, {engine.GeneratedColumn} FROM {engine.ColumnsView} "
            + "WHERE TABLE_SCHEMA=@schema AND TABLE_NAME=@table ORDER BY ORDINAL_POSITION", parameters, cancel);
        DatabaseRows constraints = await ReadAsync(connection,
            "SELECT tc.CONSTRAINT_TYPE, kcu.COLUMN_NAME, tc.CONSTRAINT_NAME FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc "
            + "JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE kcu ON tc.CONSTRAINT_NAME=kcu.CONSTRAINT_NAME AND tc.TABLE_SCHEMA=kcu.TABLE_SCHEMA AND tc.TABLE_NAME=kcu.TABLE_NAME "
            + "WHERE tc.TABLE_SCHEMA=@schema AND tc.TABLE_NAME=@table ORDER BY tc.CONSTRAINT_NAME,kcu.ORDINAL_POSITION", parameters, cancel);
        // A key of several columns is one key, its columns in the key's order.
        keys.AddRange(constraints.Rows.GroupBy(r => (Name: Convert.ToString(r[2], CultureInfo.InvariantCulture), Type: Convert.ToString(r[0], CultureInfo.InvariantCulture)))
            .Select(g => $"{g.Key.Name} · {g.Key.Type} · {string.Join(", ", g.Select(r => Convert.ToString(r[1], CultureInfo.InvariantCulture)))}"));
        if (DatabasePartitions.Kept(connection, source.Kind))
        {
            // A partitioned table's rows stand in its partitions by this key.
            keys.AddRange((await ReadAsync(connection, "SELECT pg_get_partkeydef(c.oid) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace "
                + "WHERE n.nspname=@schema AND c.relname=@table AND c.relkind='p'", parameters, cancel)).Rows.Select(r => $"PARTITION BY · {r[0]}"));
        }
        Dictionary<(string Table, string Column), string> typed = await engine.ColumnTypesAsync(connection, info.Rows.Select(r => (string)r[1]!), table.Schema, table.Name, cancel);
        foreach (object?[] row in info.Rows)
        {
            columns.Add(new DatabaseColumn((string)row[0]!, typed.GetValueOrDefault((table.Name, (string)row[0]!), (string)row[1]!), (string)row[2]! == "YES",
                constraints.Rows.Any(k => (string)k[0]! == "PRIMARY KEY" && Equals(k[1], row[0])), Convert.ToInt32(row[3], CultureInfo.InvariantCulture) != 0));
        }
        keys.AddRange(await engine.LaidOutAsync(connection, parameters, cancel));
        if (engine.IndexesQuery is { } indexSql)
        {
            DatabaseRows indexed = await ReadAsync(connection, indexSql, parameters, cancel);
            indexes.AddRange(indexed.Rows.Select(r => new DatabasePart(Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty, $"{r[0]} · {r[1]}")));
        }
        if (engine.TriggersQuery is { } triggerSql)
        {
            triggers.AddRange((await ReadAsync(connection, triggerSql, parameters, cancel)).Rows.Select(r =>
                new DatabasePart(Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty, Convert.ToString(r[1], CultureInfo.InvariantCulture) ?? string.Empty)));
        }
        return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
    }

    /// <summary>A DuckDB or Snowflake table's or view's columns as information_schema gives them, read where <paramref name="catalog"/>
    /// holds, each of <paramref name="primary"/> its key's, with the keys and indexes its own catalog gave.</summary>
    internal static async Task<DatabaseSchema> AnalyticalSchemaAsync(DbConnection connection, DatabaseTable table, string catalog, List<string> keys, List<DatabasePart> indexes,
        HashSet<string> primary, CancellationToken cancel)
    {
        DatabaseRows read = await ReadAsync(connection, $"SELECT column_name, data_type, is_nullable FROM information_schema.columns WHERE table_schema=@schema AND table_name=@table{catalog} ORDER BY ordinal_position",
            [("@schema", table.Schema), ("@table", table.Name)], cancel);
        return new DatabaseSchema(table, [.. read.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[2]) == "YES", primary.Contains(Text(r[0])), false))], keys, indexes);
    }

    /// <summary>A catalog's value as text.</summary>
    internal static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    internal static async Task<DatabaseRows> PageAsync(DatabaseSource source, DatabaseSchema schema, long offset, int pageSize, CancellationToken cancel, DatabaseFilter? filter = null,
        (string Column, bool Descending)? sort = null)
    {
        if (source.Engine.Store is { } store)
        {
            return await store.Page(source, schema, checked((int)offset), cancel, filter, sort);
        }
        (string sql, List<(string Name, object? Value)> parameters) = Selecting(source, schema, filter, sort);
        await using DbConnection connection = await OpenAsync(source, cancel);
        // Only the paging clause has parameters when the condition is SQL. A quoted '@take' in it is the person's text.
        int parametersFrom = parameters.Count == 0 ? sql.Length : 0;
        parameters.Add(("@offset", offset));
        parameters.Add(("@take", pageSize + 1));
        sql += source.Sql.Paging;
        DatabaseRows rows = await ReadAsync(connection, sql, parameters, cancel, pageSize, parametersFrom: parametersFrom, exact: true);
        return new DatabaseRows(rows.Columns, rows.Rows, rows.More)
        {
            Schema = schema,
            Offset = offset,
            Types = rows.Types,
            Into = new InsertTarget(source.Kind, Full(source, schema.Table)),
            OrderedBy = sort is { } sorted ? (Array.IndexOf(rows.Columns, sorted.Column), sorted.Descending) : null,
        };
    }

    /// <summary>A table's rows as a query reads them, filtered and sorted on the server, else in its primary key's order,
    /// with the parameters it takes.</summary>
    internal static (string Sql, List<(string Name, object? Value)> Parameters) Selecting(DatabaseSource source, DatabaseSchema schema, DatabaseFilter? filter,
        (string Column, bool Descending)? sort)
    {
        DatabaseKind kind = source.Kind;
        if (sort is { } wanted && !schema.Columns.Any(c => c.Name == wanted.Column))
        {
            throw new RefusedException(DatabaseWords.ChooseTableColumn);
        }
        // Break ties by key so two pages of the same sort don't repeat or miss a row.
        List<string> order = [];
        if (sort is { } by)
        {
            order.Add(Quote(kind, by.Column) + (by.Descending ? " DESC" : string.Empty));
        }
        order.AddRange(schema.Columns.Where(c => c.Primary && c.Name != sort?.Column).Select(c => Quote(kind, c.Name)));
        (string from, List<(string Name, object? Value)> parameters) = Filtered(source, schema, filter);
        return ($"SELECT * {from} ORDER BY {(order.Count == 0 ? "1" : string.Join(",", order))}", parameters);
    }

    /// <summary>An exact count can scan the whole table. Only Count Matching Rows asks for one, which takes as long as it
    /// takes until Stop, as a console's statement does.</summary>
    internal static async Task<long> CountAsync(DatabaseSource source, DatabaseSchema schema, DatabaseFilter? filter, CancellationToken cancel)
    {
        (string from, List<(string Name, object? Value)> parameters) = Filtered(source, schema, filter);
        await using DbConnection connection = await OpenAsync(source, cancel);
        DatabaseRows result = await ReadAsync(connection, $"SELECT {source.Sql.CountAll} {from}", parameters, cancel, limit: 1, seconds: 0);
        return Convert.ToInt64(result.Rows[0][0], CultureInfo.InvariantCulture);
    }

    /// <summary>How many rows a table holds, named as a statement on the connection names it.</summary>
    internal static async Task<long> CountAsync(DatabaseSource source, string table, CancellationToken cancel)
    {
        await using DbConnection connection = await OpenAsync(source, cancel);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        DatabaseRows result = await ReadAsync(connection, $"SELECT {source.Sql.CountAll} FROM {table}", [], cancel, limit: 1);
        return Convert.ToInt64(result.Rows[0][0], CultureInfo.InvariantCulture);
    }

    private static (string From, List<(string Name, object? Value)> Parameters) Filtered(DatabaseSource source, DatabaseSchema schema, DatabaseFilter? filter)
    {
        DatabaseKind kind = source.Kind;
        List<(string Name, object? Value)> parameters = [];
        string where = string.Empty;
        if (filter is { Operator: DatabaseFilters.Sql })
        {
            if (!SqlText.ReadCondition(filter.Value, kind))
            {
                throw new RefusedException(DatabaseWords.OneReadCondition);
            }
            where = $" WHERE ({InFolder(source, filter.Value)})";
        }
        else if (filter is not null)
        {
            if (!schema.Columns.Any(c => c.Name == filter.Column)) { throw new RefusedException(DatabaseWords.ChooseTableColumn); }
            string column = Quote(kind, filter.Column);
            string text = source.Sql.AsText(column);
            where = filter.Operator switch
            {
                DatabaseFilters.IsNull => $" WHERE {column} IS NULL",
                DatabaseFilters.IsNotNull => $" WHERE {column} IS NOT NULL",
                DatabaseFilters.EqualTo => $" WHERE {text} = @filter",
                _ => $" WHERE LOWER({text}) LIKE LOWER(@filter) ESCAPE '!'",
            };
            string value = filter.Operator == DatabaseFilters.Contains ? "%" + filter.Value.Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal)
                .Replace("_", "!_", StringComparison.Ordinal).Replace("[", "![", StringComparison.Ordinal) + "%" : filter.Value;
            parameters.Add(("@filter", value));
        }
        return ($"FROM {Full(source, schema.Table)}{where}", parameters);
    }

    /// <summary>The databases of the connection's server; SQLite's main database alone.</summary>
    internal static async Task<IReadOnlyList<string>> DatabasesAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (source.Engine.IsFile)
        {
            return [source.Database];
        }
        if (source.Engine.Store is { } store)
        {
            return await store.Databases(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        string sql = source.Sql.DatabasesQuery;
        DatabaseRows rows = await ReadAsync(connection, sql, [], cancel);
        int named = source.Sql.DatabaseColumn(rows.Columns);
        return [.. rows.Rows.Select(r => Convert.ToString(r[named], CultureInfo.InvariantCulture) ?? string.Empty)];
    }

    /// <summary>A database's schemas (none of the system's) with the tables, views and routines each holds, a partition under
    /// its table (<see cref="DatabasePartitions"/>); MySQL's database is its one schema, and SQLite's has none of a name.</summary>
    internal static async Task<IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)>> ObjectsAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (source.Engine.Store is { } store)
        {
            return await store.Objects(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        return await ObjectsAsync(connection, source, cancel);
    }

    internal static async Task<IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)>> ObjectsAsync(
        DbConnection connection, DatabaseSource source, CancellationToken cancel)
    {
        List<DatabaseObject> objects = [];
        List<string> schemas = [];
        (string? Schemas, string Tables, string? Routines) sql = source.Sql.ObjectQueries;
        (string, object?)[] named = source.Sql.CatalogParameters(source);
        if (sql.Schemas is { } schemasSql)
        {
            schemas.AddRange((await ReadAsync(connection, schemasSql, named, cancel)).Rows.Select(r => Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty));
        }
        else
        {
            schemas.Add(string.Empty);
        }
        foreach (object?[] row in (await ReadAsync(connection, sql.Tables, named, cancel)).Rows)
        {
            string type = Convert.ToString(row[2], CultureInfo.InvariantCulture) ?? string.Empty;
            objects.Add(new DatabaseObject((string)row[0]!, (string)row[1]!, type.Contains("VIEW", StringComparison.OrdinalIgnoreCase) ? DatabaseObjectKind.View : DatabaseObjectKind.Table));
        }
        if (sql.Routines is { } routinesSql)
        {
            foreach (object?[] row in (await ReadAsync(connection, routinesSql, [], cancel)).Rows)
            {
                objects.Add(new DatabaseObject((string)row[0]!, (string)row[1]!, DatabaseObjectKind.Routine,
                    (Convert.ToString(row[2], CultureInfo.InvariantCulture) ?? string.Empty).ToLowerInvariant()));
            }
        }
        if (source.Engine.ReadsFolderFiles && DuckDbFiles.Under(source.Folder) is { Count: > 0 } files)
        {
            schemas.Add(DuckDbFiles.Schema);
            objects.AddRange(files.Select(f => new DatabaseObject(DuckDbFiles.Schema, f, DatabaseObjectKind.File)));
        }
        IReadOnlyList<DatabaseObject> listed = (await DatabasePartitions.ReadAsync(connection, source.Kind, cancel)).Nested(objects);
        return [.. schemas.Union(listed.Select(o => o.Schema)).Select(schema => (schema, (IReadOnlyList<DatabaseObject>)[.. listed.Where(o => o.Schema == schema)]))];
    }

    /// <summary>The schema the session reads a bare name in, such as the first of PostgreSQL's search path that exists.</summary>
    internal static async Task<string?> OwnSchemaAsync(DbConnection connection, DatabaseSource source, CancellationToken cancel)
    {
        if (source.Sql.OwnSchemaQuery is not { Length: > 0 } query)
        {
            return string.Empty;
        }
        DatabaseRows rows = await ReadAsync(connection, query, [], cancel, limit: 1);
        return rows.Rows is [[{ } value, ..], ..] && value is not DBNull ? Text(value) : null;
    }

    /// <summary>The most columns completion knows of a database.</summary>
    private const int CatalogLimit = 50000;

    /// <summary>The tables and views of the connection's database with their columns, for completion, each partition known
    /// as one (<see cref="DatabasePartitions"/>).</summary>
    internal static async Task<SqlCatalog> CatalogAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (source.Engine.Store is { } store)
        {
            return await store.Catalog(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        (string, object?)[] named = source.Sql.CatalogParameters(source);
        DatabaseRows rows = await source.Sql.CatalogRowsAsync(connection, named, CatalogLimit, cancel);
        string? own = await OwnSchemaAsync(connection, source, cancel);
        string? databaseDefaultSchema = await source.Sql.DatabaseSchemaAsync(connection, named, cancel);
        DatabasePartitions partitions = await DatabasePartitions.ReadAsync(connection, source.Kind, cancel);
        HashSet<(string, string)> listed = [.. rows.Rows.Select(r => (Text(r[0]), Text(r[1])))];
        return new SqlCatalog([.. rows.Rows.GroupBy(r => (Schema: Text(r[0]), Table: Text(r[1])))
            .Select(g => new SqlTableInfo(g.Key.Schema, g.Key.Table, [.. g.Where(r => r[2] is not (null or DBNull)).Select(r => (Text(r[2]), Text(r[3])))])
            {
                IsPartition = partitions.StandsUnder(g.Key.Schema, g.Key.Table, (schema, table) => listed.Contains((schema, table))),
            })], own, source.Database, databaseDefaultSchema);
    }

    /// <summary>Runs each of <paramref name="runs"/> in turn on one connection, telling each one's result sets (each read to
    /// <paramref name="limit"/> rows), the rows it changed or its failure, after which nothing more runs; its parameters
    /// given the <paramref name="values"/> asked by name, where they were; <paramref name="stood"/> told the database the last of them ran in.</summary>
    internal static async Task RunAsync(DatabaseSource source, IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel,
        IReadOnlyDictionary<string, string>? values = null, Action<string>? stood = null)
    {
        if (source.Engine.Store is { } store)
        {
            await store.Run(source, runs, limit, told, cancel);
            return;
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        await RunOnAsync(source, connection, null, runs, limit, told, cancel, values);
        stood?.Invoke(connection.Database);
    }

    /// <summary>Runs each of <paramref name="runs"/> in turn on a connection held open, in its <paramref name="transaction"/>
    /// where it has one, as <see cref="RunAsync"/> does; false where one failed. Where a run goes <paramref name="alone"/>, its
    /// text is sent as one statement, which no driver parts and whose server refuses a second in it.</summary>
    internal static async Task<bool> RunOnAsync(DatabaseSource source, DbConnection connection, DbTransaction? transaction, IReadOnlyList<string> runs, int limit,
        Action<SqlResult> told, CancellationToken cancel, IReadOnlyDictionary<string, string>? values = null, bool alone = false, SqlSession? held = null)
    {
        // A read-only connection's text was read as reading in MySQL's usual mode, which its session must then be in.
        if (source is { Engine: SqlEngine { HasSqlModes: true }, Mark: DatabaseMark.ReadOnly } && runs.FirstOrDefault(run => !SqlText.ReadSurely(run, source.Kind)) is { } unsure
            && await InOtherModeAsync(connection, cancel))
        {
            told(new SqlResult(unsure, [], -1, Refusals.ReadOnlyConnection(source.Named), TimeSpan.Zero));
            return false;
        }
        List<List<SqlParameter>> parameters = SqlParameters.Of(runs, source.Kind);
        for (int at = 0; at < runs.Count; at++)
        {
            string run = runs[at];
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            List<DatabaseRows> sets = [];
            bool ran = false;
            try
            {
                if (held is not null)
                {
                    if (await held.EndsAsync(run, cancel))
                    {
                        told(new SqlResult(run, [], -1, null, System.Diagnostics.Stopwatch.GetElapsedTime(began)));
                        continue;
                    }
                    transaction = await held.HeldAsync(cancel);
                }
                await using DbCommand command = connection.CreateCommand();
                command.CommandText = InFolder(source, values is null ? run : Bind(command, run, parameters[at], values, source.Kind));
                command.Transaction = transaction;
                command.CommandTimeout = 0;
                await using DbBatch? single = alone && connection is NpgsqlConnection ? connection.CreateBatch() : null;
                if (single is not null)
                {
                    DbBatchCommand only = single.CreateBatchCommand();
                    only.CommandText = command.CommandText;
                    single.BatchCommands.Add(only);
                    single.Timeout = 0;
                }
                using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
                int affected;
                bool cut = false;
                DbDataReader reader = single is null ? await ExactlyAsync(command, cancel) : await single.ExecuteReaderAsync(cancel);
                try
                {
                    do
                    {
                        if (reader.FieldCount > 0)
                        {
                            DatabaseRows rows = await RowsAsync(reader, limit, cancel, new InsertTarget(source.Kind, SqlInserts.TableOf(run, source.Kind)));
                            sets.Add(rows);
                            if (rows.More)
                            {
                                // The rest of a long result is cancelled unread, but passed over in PostgreSQL's transaction, which a cancel ends.
                                cut = true;
                                if (single is not null)
                                {
                                    single.Cancel();
                                }
                                else if (transaction is null || !source.Engine.SpeaksPostgres)
                                {
                                    command.Cancel();
                                }
                                break;
                            }
                        }
                    }
                    while (await reader.NextResultAsync(cancel));
                    affected = reader.RecordsAffected;
                }
                finally
                {
                    await LetGoAsync(reader, cut);
                }
                ran = true;
                told(new SqlResult(run, sets, affected, null, System.Diagnostics.Stopwatch.GetElapsedTime(began)));
            }
            catch (DbException failed) when (!cancel.IsCancellationRequested)
            {
                told(new SqlResult(run, sets, -1, DatabaseController.Failure(failed, source), System.Diagnostics.Stopwatch.GetElapsedTime(began)));
                return false;
            }
            finally
            {
                if (held is not null)
                {
                    await held.SettleAsync(run, ran);
                }
            }
        }
        return true;
    }

    /// <summary>MySQL's modes in which a backslash is no escape or a double quote opens a name, or that bring one.</summary>
    private static readonly string[] OtherModes = ["NO_BACKSLASH_ESCAPES", "ANSI_QUOTES", "ANSI", "DB2", "MAXDB", "MSSQL", "ORACLE", "POSTGRESQL"];

    /// <summary>Whether a MySQL session reads a backslash in a string, or a double quote, otherwise than <see cref="SqlText"/>
    /// does in the usual mode.</summary>
    internal static async Task<bool> InOtherModeAsync(DbConnection connection, CancellationToken cancel)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT @@SESSION.sql_mode";
        string[] modes = (Convert.ToString(await command.ExecuteScalarAsync(cancel), CultureInfo.InvariantCulture) ?? string.Empty).Split(',', StringSplitOptions.TrimEntries);
        return modes.Intersect(OtherModes, StringComparer.OrdinalIgnoreCase).Any();
    }

    /// <summary>A run with its parameters given the values asked, as its driver binds them: by name, a place's in its
    /// order with no name (PostgreSQL's $n, MySQL's ?), SQLite's ? and ?NNN written as the number of their place in this
    /// run alone, each place from the first taken (<see cref="SqlParameters.Places"/>), which SQLite binds by.</summary>
    internal static string Bind(DbCommand command, string run, IReadOnlyList<SqlParameter> found, IReadOnlyDictionary<string, string> values, DatabaseKind kind)
    {
        if (found.Count == 0)
        {
            return run;
        }
        if (kind.Engine.PlaceMark is { } mark && found.Any(p => p.Name[0] == mark))
        {
            IEnumerable<string> places = mark == '$'
                ? Enumerable.Range(1, found.Where(p => p.Name[0] == '$').Max(p => int.Parse(p.Name[1..], CultureInfo.InvariantCulture))).Select(n => $"${n.ToString(CultureInfo.InvariantCulture)}")
                : found.Select(p => p.Name);
            foreach (string place in places)
            {
                command.Parameters.Add(Made(command, string.Empty, values.GetValueOrDefault(place, "NULL"), kind));
            }
            return run;
        }
        string sql = run;
        Dictionary<string, string> numbered = kind.Engine.NumbersPlaces ? SqlParameters.Places(found) : [];
        foreach (SqlParameter parameter in found.Where(p => numbered.ContainsKey(p.Name)).Reverse())
        {
            sql = sql[..parameter.Start] + numbered[parameter.Name] + sql[parameter.End..];
        }
        foreach (string name in found.Select(p => p.Name).Distinct(StringComparer.Ordinal))
        {
            command.Parameters.Add(Made(command, numbered.GetValueOrDefault(name, name), values.GetValueOrDefault(name, "NULL"), kind));
        }
        return sql;
    }

    private static DbParameter Made(DbCommand command, string name, string text, DatabaseKind kind)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = SqlParameters.Value(text, kind);
        if (parameter is Npgsql.NpgsqlParameter literal && parameter.Value is string)
        {
            // PostgreSQL reads the text as it reads a literal of the type its place needs.
            literal.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
        }
        return parameter;
    }

    /// <summary>A statement as it is sent: DuckDB's with a relative path where it reads a file made the open folder's, once the
    /// folder is trusted (<see cref="SqlText.Rooted"/>); any other as written.</summary>
    internal static string InFolder(DatabaseSource source, string statement) =>
        DatabaseReach.Of(source) is { } folder ? source.Sql.Sent(statement, folder) : statement;

    /// <summary>A statement's plan as its database explains it without running it (<see cref="SqlPlans"/>), its parameters
    /// given the <paramref name="values"/> asked; SQL Server's asked of a session that only plans.</summary>
    internal static async Task<PlanStep> ExplainAsync(DatabaseSource source, string statement, IReadOnlyDictionary<string, string>? values, CancellationToken cancel)
    {
        await using DbConnection connection = await OpenAsync(source, cancel);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        List<string> notices = [];
        await source.Sql.PlanningAsync(connection, notices, cancel);
        string asked = source.Sql.PlanAsked(statement);
        await using DbCommand command = connection.CreateCommand();
        command.CommandTimeout = 60;
        command.CommandText = InFolder(source, values is null ? asked : Bind(command, asked, SqlParameters.Of([asked], source.Kind)[0], values, source.Kind));
        DatabaseRows rows;
        await using (DbDataReader reader = await command.ExecuteReaderAsync(cancel))
        {
            rows = await RowsAsync(reader, 10000, cancel);
        }
        if (rows.RowCount == 0 && notices.Count == 0)
        {
            throw new RefusedException(Refusals.NoPlan);
        }
        return source.Sql.Plan(rows, notices);
    }

    /// <summary>Commits a transaction, which Stop no longer ends once it is begun; one whose answer never came throws <see cref="WriteUnknown"/>.</summary>
    internal static async Task CommitAsync(DatabaseSource source, DbConnection connection, DbTransaction transaction)
    {
        try
        {
            await transaction.CommitAsync(CancellationToken.None);
        }
        catch (Exception failed) when (!source.Sql.Answered(connection, failed))
        {
            throw new WriteUnknown(DatabaseController.Failure(failed, source), failed);
        }
    }

    /// <summary>Writes a table's changes in one transaction: each row deleted or changed found by its primary key, locked,
    /// and refused where it no longer holds what was read (deleted or changed elsewhere since), then each row added; nothing
    /// is written unless all of it is. The text written in a cell is read by the server as it reads a value of its column's
    /// type, or converted to the type its column was read as where it is a value of it.</summary>
    internal static async Task SubmitAsync(DatabaseSource source, DatabaseSchema schema, DatabaseRows page, PendingEdits edits, CancellationToken cancel)
    {
        if (source.Engine.Store is { Submit: { } submit })
        {
            await submit(source, schema, page, edits, cancel);
            return;
        }
        string[] columns = page.Columns;
        string[] keys = [.. schema.Columns.Where(c => c.Primary).Select(c => c.Name)];
        if (keys.Length == 0 && !(edits.Changed.IsEmpty && edits.Deleted.IsEmpty))
        {
            throw new RefusedException(Refusals.NoPrimaryKey(schema.Table.ToString()));
        }
        string table = Full(source, schema.Table);
        await using DbConnection connection = await OpenAsync(source, cancel);
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancel);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        foreach ((RowKey key, object?[] read) in edits.Deleted)
        {
            await HeldAsync(key, read);
            await WriteAsync($"DELETE FROM {table} WHERE {Where(keys)}", key, []);
        }
        foreach ((RowKey key, ChangedRow changed) in edits.Changed)
        {
            await HeldAsync(key, changed.Read);
            (string Column, object? Read, string? Text)[] set = [.. changed.Written.OrderBy(w => w.Key).Select(w => (columns[w.Key], changed.Read[w.Key], w.Value))];
            await WriteAsync($"UPDATE {table} SET {string.Join(", ", set.Select((c, i) => string.Create(CultureInfo.InvariantCulture, $"{Quote(source.Kind, c.Column)}=@v{i}")))} WHERE {Where(keys)}", key, set);
        }
        foreach (AddedRow added in edits.Added)
        {
            (string Column, object? Read, string? Text)[] given = [.. added.Written.OrderBy(w => w.Key).Select(w => (columns[w.Key], Like(w.Key), w.Value))];
            await using DbCommand command = Command(given.Length == 0
                ? source.Sql.InsertDefaults(table)
                : $"INSERT INTO {table} ({string.Join(", ", given.Select(g => Quote(source.Kind, g.Column)))}) VALUES ({string.Join(", ", given.Select((_, i) => string.Create(CultureInfo.InvariantCulture, $"@v{i}")))})");
            for (int i = 0; i < given.Length; i++)
            {
                Written(command, string.Create(CultureInfo.InvariantCulture, $"@v{i}"), given[i]);
            }
            Place(command);
            await command.ExecuteNonQueryAsync(cancel);
        }
        await CommitAsync(source, connection, transaction);

        string Where(string[] names) => string.Join(" AND ", names.Select((name, i) => Quote(source.Kind, name) + "=" + source.Sql.Compared(string.Create(CultureInfo.InvariantCulture, $"@k{i}"), TypeOf(name))));

        DbCommand Command(string sql)
        {
            DbCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandTimeout = 30;
            command.CommandText = sql;
            return command;
        }

        void Keyed(DbCommand command, RowKey key)
        {
            for (int i = 0; i < key.Values.Length; i++)
            {
                DbParameter parameter = Add(command, string.Create(CultureInfo.InvariantCulture, $"@k{i}"), key.Values[i] is ExactNumber exact ? exact.Digits : key.Values[i]);
                if (parameter is NpgsqlParameter { Value: not (DBNull or byte[] or bool) } literal)
                {
                    // Its text read as the key's own type, as a char's trailing blanks, a money's or an array's would compare otherwise.
                    literal.Value = RowValues.Text(literal.Value, TypeOf(keys[i]));
                    literal.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
                }
                source.Sql.Fit(parameter, TypeOf(keys[i]), compared: true);
            }
        }

        // The row as read, locked until the transaction ends, or why it may not be written.
        async Task HeldAsync(RowKey key, object?[] read)
        {
            string locked = source.Sql.Locked(table, Where(keys));
            await using DbCommand command = Command(locked);
            Keyed(command, key);
            Place(command);
            DatabaseRows now;
            await using (DbDataReader reader = await ExactlyAsync(command, cancel))
            {
                now = await RowsAsync(reader, 2, cancel);
            }
            if (now.RowCount != 1)
            {
                throw new RefusedException(keys.All(k => source.Sql.TellsApart(TypeOf(k))) ? Refusals.RowGone(key: key.ToString(), table: schema.Table.ToString())
                    : Refusals.RowNotToldApart(key: key.ToString(), table: schema.Table.ToString()));
            }
            for (int i = 0; i < columns.Length; i++)
            {
                if (Array.IndexOf(now.Columns, columns[i]) is not (>= 0 and int at) || !PendingEdits.Same(now.Rows[0][at], read[i]))
                {
                    throw new RefusedException(Refusals.RowChanged(key: key.ToString(), table: schema.Table.ToString()));
                }
            }
        }

        async Task WriteAsync(string sql, RowKey key, (string Column, object? Read, string? Text)[] set)
        {
            await using DbCommand command = Command(sql);
            for (int i = 0; i < set.Length; i++)
            {
                Written(command, string.Create(CultureInfo.InvariantCulture, $"@v{i}"), set[i]);
            }
            Keyed(command, key);
            Place(command);
            if (await source.Sql.ChangedAsync(command, cancel) != 1)
            {
                throw new RefusedException(Refusals.RowChanged(key: key.ToString(), table: schema.Table.ToString()));
            }
        }

        // A value of the column as read on the page, whose type a new row's text is converted to.
        object? Like(int column) => page.Rows.Select(r => r[column]).FirstOrDefault(v => v is not null);

        void Written(DbCommand command, string name, (string Column, object? Like, string? Text) cell)
        {
            string? text = cell.Text;
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = text is null ? DBNull.Value : Typed(cell.Column, cell.Like, text);
            if (parameter is NpgsqlParameter literal && text is not null)
            {
                // PostgreSQL reads the text as it reads a literal of the column's type.
                literal.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
            }
            source.Sql.Fit(parameter, TypeOf(cell.Column), compared: false);
            command.Parameters.Add(parameter);
        }

        string TypeOf(string column) => schema.Columns.FirstOrDefault(c => c.Name == column)?.Type ?? string.Empty;

        // The value a text is for its column, as an import gives it; the text itself where it is none, for the database to judge.
        object Typed(string column, object? like, string text)
        {
            if (source.Engine.SpeaksPostgres)
            {
                return text;
            }
            string type = TypeOf(column);
            Type? bound = source.Engine.Takes(type) == ColumnTakes.TrueOrFalse ? typeof(bool) : like is IConvertible and not string ? like.GetType() : null;
            return bound is not null && new ColumnFit(source.Kind, column, type).Fits(text) && ImportTypes.TryConvert(text, bound, out object value) ? value : text;
        }
    }

    /// <summary>A statement's rows, at most <paramref name="limit"/>, its server given <paramref name="seconds"/> to answer
    /// (0 for as long as it takes, until <paramref name="cancel"/>).</summary>
    internal static async Task<DatabaseRows> ReadAsync(DbConnection connection, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancel, int limit = 10000,
        int seconds = 30, int parametersFrom = 0, bool exact = false)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = seconds;
        foreach ((string name, object? value) in parameters)
        {
            Add(command, name, value);
        }
        Place(command, parametersFrom);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        await using DbDataReader reader = exact ? await ExactlyAsync(command, cancel) : await command.ExecuteReaderAsync(cancel);
        return await RowsAsync(reader, limit, cancel);
    }

    /// <summary>A number by its database's text: a decimal where that holds all of it, the text where it is no number of digits (NaN).</summary>
    private static object Number(string text) => ImportTypes.TryConvert(text, typeof(decimal), out object number) ? number : text.Any(char.IsAsciiDigit) ? new ExactNumber(text) : text;

    /// <summary>PostgreSQL's types that hold what .NET's don't (more digits, NaN, 24:00, months, a network's mask), read as its own text.</summary>
    private static readonly string[] AsText = ["numeric", "time with", "time(", "interval", "inet", "cidr"];

    /// <summary>Runs a statement whose rows a person reads, each value as its server has it: PostgreSQL is asked first what columns it has, which runs nothing of
    /// it, as its driver gives a value's text only where it was told to beforehand.</summary>
    internal static async Task<DbDataReader> ExactlyAsync(DbCommand command, CancellationToken cancel)
    {
        if (command is NpgsqlCommand asked)
        {
            await using NpgsqlDataReader described = await asked.ExecuteReaderAsync(CommandBehavior.SchemaOnly, cancel);
            bool[] text = [.. Enumerable.Range(0, described.FieldCount).Select(i => described.GetDataTypeName(i) is var type && !type.EndsWith(']')
                && AsText.Any(named => type.StartsWith(named, StringComparison.Ordinal)))];
            asked.UnknownResultTypeList = text.Contains(true) ? text : null;
        }
        return await command.ExecuteReaderAsync(cancel);
    }

    /// <summary>A command's @name parameters as its driver binds them: DuckDB's $name, ClickHouse's {name:Type} of the value's
    /// type, Snowflake's ? in the order they stand; the others' as written. Only the part from <paramref name="parametersFrom"/>
    /// on is SQL in which Passenger put parameters.</summary>
    internal static void Place(DbCommand command, int parametersFrom = 0)
    {
        if (command.Connection is not (DuckDB.NET.Data.DuckDBConnection or ClickHouse.Driver.ADO.ClickHouseConnection or Snowflake.Data.Client.SnowflakeDbConnection)
            || command.Parameters.Count == 0)
        {
            return;
        }
        Dictionary<string, object?> given = command.Parameters.Cast<DbParameter>().ToDictionary(p => p.ParameterName.TrimStart('@'), p => p.Value is DBNull ? null : p.Value, StringComparer.Ordinal);
        command.Parameters.Clear();
        List<(string Name, object? Value)> placed = [];
        command.CommandText = Parameter().Replace(command.CommandText, match =>
        {
            string name = match.Groups[1].Value;
            if (!given.TryGetValue(name, out object? value))
            {
                return match.Value;
            }
            if (command.Connection is ClickHouse.Driver.ADO.ClickHouseConnection)
            {
                placed.Add((name, value));
                string type = value switch { null => "Nullable(String)", bool => "Bool", int => "Int32", long => "Int64", double => "Float64", decimal => "Decimal(38, 10)", _ => "String" };
                return "{" + name + ":" + type + "}";
            }
            (string written, string bound) = Placed(command.Connection, name, placed.Count);
            placed.Add((bound, value));
            return written;
        }, count: -1, startat: parametersFrom);
        foreach ((string name, object? value) in placed.DistinctBy(p => p.Name))
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            parameter.DbType = value switch { int => DbType.Int32, long => DbType.Int64, double => DbType.Double, decimal => DbType.Decimal, bool => DbType.Boolean, _ => DbType.String };
            command.Parameters.Add(parameter);
        }
    }

    /// <summary>How a command on <paramref name="connection"/> writes its parameter <paramref name="name"/>, the
    /// <paramref name="place"/>th from 0, in its SQL, and the name it binds it by: DuckDB's $name, Snowflake's ? by its
    /// place from 1, every other's @name.</summary>
    internal static (string Written, string Bound) Placed(DbConnection? connection, string name, int place) => connection switch
    {
        DuckDB.NET.Data.DuckDBConnection => ("$" + name, name),
        Snowflake.Data.Client.SnowflakeDbConnection => ("?", (place + 1).ToString(CultureInfo.InvariantCulture)),
        _ => ("@" + name, "@" + name),
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<![\w@])@(\w+)")]
    private static partial System.Text.RegularExpressions.Regex Parameter();

    /// <summary>Closes a reader, whose driver reports the cancel of a result cut short as a failure of its own.</summary>
    private static async Task LetGoAsync(DbDataReader reader, bool cut)
    {
        try
        {
            await reader.DisposeAsync();
        }
        catch (DbException) when (cut)
        {
            IdeLog.Write(IdeLog.Ide, "Database: a result cut short was cancelled as asked.");
        }
    }

    /// <summary>SQLite runs in the calling thread's native code, which only its interrupt stops.</summary>
    internal static CancellationTokenRegistration Interrupt(DbConnection connection, CancellationToken cancel) =>
        connection is SqliteConnection { Handle: { } handle } ? cancel.Register(() => SQLitePCL.raw.sqlite3_interrupt(handle)) : default;

    /// <summary>A reader's current result set, its first <paramref name="limit"/> rows and whether more follow.</summary>
    private static async Task<DatabaseRows> RowsAsync(DbDataReader reader, int limit, CancellationToken cancel, InsertTarget? into = null)
    {
        string[] columns = [.. Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)];
        string[] types = Types(reader);
        List<object?[]> rows = [];
        bool more = false;
        while (await reader.ReadAsync(cancel))
        {
            if (rows.Count == limit)
            {
                more = true;
                break;
            }
            object?[] values = new object?[reader.FieldCount];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = await reader.IsDBNullAsync(i, cancel) ? null : Cell(reader, i);
            }
            rows.Add(values);
        }
        return new DatabaseRows(columns, [.. rows], more, reader.RecordsAffected) { Types = Typed(types, rows), Into = into };
    }

    /// <summary>Each column's type as its reader names it, a vector's with its dimensions and base type as its values hold
    /// them (vector(3, float32)), where the reader names only vector.</summary>
    private static string[] Typed(string[] types, List<object?[]> rows)
    {
        for (int column = 0; column < types.Length; column++)
        {
            if (rows.Select(r => r[column]).OfType<DatabaseVector>().FirstOrDefault() is { } vector)
            {
                types[column] = vector.Type;
            }
        }
        return types;
    }

    /// <summary>A reader's value that is not null as a row's cell holds it, the one read every table page, console result
    /// and export takes: a SQL Server vector as its values (<see cref="DatabaseVector"/>), its geography, geometry and
    /// hierarchyid as text (<see cref="SqlServerClrTypes"/>) and another CLR type as bytes, a value made of others as its
    /// database writes it (<see cref="DatabaseComposite"/>), a stream as its bytes, any other as its driver reads it, or as
    /// its text where the driver maps its type to none of .NET's.</summary>
    internal static object Cell(DbDataReader reader, int column)
    {
        // SqlClient reads these only through Microsoft.SqlServer.Types, which DB Deck doesn't carry: their bytes are read instead.
        if (reader is SqlDataReader sql && SqlServerClrTypes.Of(reader.GetDataTypeName(column)) is { } kind)
        {
            byte[] bytes = sql.GetSqlBytes(column).Value;
            return SqlServerClrTypes.Text(kind, bytes) ?? (object)bytes;
        }
        // This driver rounds a number to what a decimal holds, saying nothing.
        if (reader is MySqlDataReader my && my.GetFieldType(column) == typeof(decimal))
        {
            return Number(my.GetMySqlDecimal(column).ToString());
        }
        object value;
        try
        {
            value = reader.GetValue(column);
        }
        catch (OverflowException) when (reader is SqlDataReader longer)
        {
            return Number(longer.GetSqlDecimal(column).ToString());
        }
        catch (Exception unloaded) when (reader is SqlDataReader clr && unloaded is FileNotFoundException or FileLoadException)
        {
            // A CLR type of the database's own, whose assembly DB Deck can't load, is shown as its bytes.
            return clr.GetSqlBytes(column).Value;
        }
        catch (InvalidCastException) when (reader is DuckDB.NET.Data.DuckDBDataReader && NullableList(reader.GetFieldType(column)) is { } nullable)
        {
            // DuckDB reads a list holding a NULL only as a list of a nullable type.
            value = typeof(DbDataReader).GetMethod(nameof(DbDataReader.GetFieldValue))!.MakeGenericMethod(nullable).Invoke(reader, [column])!;
        }
        catch (Exception unmapped) when (unmapped is InvalidCastException or NotSupportedException)
        {
            return reader.GetString(column);
        }
        return value switch
        {
            string digits when reader is NpgsqlDataReader && reader.GetDataTypeName(column).StartsWith("numeric", StringComparison.Ordinal) => Number(digits),
            SqlVector<float> single => DatabaseVector.Of(single.Memory.Span),
            SqlVector<Half> half => DatabaseVector.Of(half.Memory.Span),
            Stream stream => DatabaseComposite.BytesOf(stream),
            // ClickHouse reads an Array(UInt8) as bytes, and a FixedString too.
            byte[] bytes when reader is not ClickHouse.Driver.ADO.Readers.ClickHouseDataReader || !reader.GetDataTypeName(column).StartsWith("Array(", StringComparison.Ordinal) => bytes,
            _ when Notation(reader) is { } notation && DatabaseComposite.Of(value, notation) is { } composite => composite,
            _ => value,
        };
    }

    /// <summary>How a reader's database writes a value made of others; null for one whose driver reads none as such.</summary>
    private static CompositeNotation? Notation(DbDataReader reader) => reader switch
    {
        NpgsqlDataReader => CompositeNotation.Postgres,
        DuckDB.NET.Data.DuckDBDataReader => CompositeNotation.DuckDb,
        ClickHouse.Driver.ADO.Readers.ClickHouseDataReader => CompositeNotation.ClickHouse,
        _ => null,
    };

    /// <summary>A list type (of lists) with each element type that is a value nullable, as DuckDB reads a list holding a NULL.</summary>
    private static Type? NullableList(Type type)
    {
        if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(List<>))
        {
            return null;
        }
        Type element = type.GetGenericArguments()[0];
        return typeof(List<>).MakeGenericType(NullableList(element) ?? (element.IsValueType && Nullable.GetUnderlyingType(element) is null ? typeof(Nullable<>).MakeGenericType(element) : element));
    }


    /// <summary>Each of a reader's columns' types as its database names them, empty where it names none.</summary>
    internal static string[] Types(DbDataReader reader) => [.. Enumerable.Range(0, reader.FieldCount).Select(i =>
    {
        try
        {
            return reader.GetDataTypeName(i);
        }
        catch (Exception unnamed) when (unnamed is InvalidOperationException or NotSupportedException or IndexOutOfRangeException)
        {
            return string.Empty;
        }
    })];

    private static DbParameter Add(DbCommand command, string name, object? value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
        return parameter;
    }
}
