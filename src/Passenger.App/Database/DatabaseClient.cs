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
using Passenger.Core;

namespace Passenger.App.Database;

public sealed record DatabaseFilter(string Column, string Value, string Operator);

/// <summary>A table filter's comparisons, as its <see cref="DatabaseFilter.Operator"/> names them.</summary>
public static class DatabaseFilters
{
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
        if (DatabaseKinds.SpeaksSql(source.Kind))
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
        if (!DatabaseKinds.SpeaksSql(source.Kind))
        {
            throw new RefusedException(Refusals.NotSql(DatabaseKinds.Title(source.Kind)));
        }
        if (source.Kind == DatabaseKind.DuckDb)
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
        string whole = Whole(source);
        bool held = false;
        if (source.SignIn is { } signIn)
        {
            held = DatabaseSsl.Holds(source.Kind, whole, signIn.Kind);
            whole = await CloudSignIns.SignedInAsync(source, whole, signIn, cancel);
        }
        string? through = null;
        if (source.Tunnel is { } tunnel && !DatabaseKinds.IsFile(source.Kind) && source.Kind != DatabaseKind.Snowflake)
        {
            (string host, int port) = DatabaseKinds.Endpoint(source.Kind, whole);
            whole = DatabaseKinds.AtLoopback(source.Kind, whole, await SshTunnels.PortAsync(source, tunnel, host, port, cancel), host);
            through = host;
        }
        bool readOnly = source.Mark == DatabaseMark.ReadOnly;
        // An array holding a NULL reads as one of a nullable type, as one holding none still reads.
        NpgsqlConnectionStringBuilder? postgres = DatabaseKinds.SpeaksPostgres(source.Kind)
            ? new NpgsqlConnectionStringBuilder(whole) { Pooling = false, ArrayNullabilityMode = ArrayNullabilityMode.PerInstance } : null;
        if (postgres is not null && readOnly && source.Kind == DatabaseKind.Postgres)
        {
            postgres.Options = $"{postgres.Options} -c default_transaction_read_only=on".Trim();
        }
        NetezzaTransfers? transfers = source.Kind == DatabaseKind.Netezza ? new() : null;
        DbConnection connection = source.Kind switch
        {
            DatabaseKind.Sqlite => new SqliteConnection(new SqliteConnectionStringBuilder(whole) { Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWrite, Pooling = false }.ConnectionString),
            DatabaseKind.Postgres => new NpgsqlConnection(postgres!.ConnectionString),
            DatabaseKind.Redshift => RedshiftConnection(postgres!.ConnectionString),
            DatabaseKind.SqlServer => new SqlConnection(SqlServer(whole, readOnly)),
            DatabaseKind.MySql => MySql(whole, through, held),
            DatabaseKind.DuckDb => DuckDb(whole),
            DatabaseKind.ClickHouse => new ClickHouse.Driver.ADO.ClickHouseConnection(whole),
            DatabaseKind.Snowflake => new Snowflake.Data.Client.SnowflakeDbConnection { ConnectionString = whole },
            DatabaseKind.Netezza => transfers!.Connection(whole, through),
            _ => throw new UnreachableException($"Unknown database provider {source.Kind}"),
        };
        if (readOnly && connection is ClickHouse.Driver.ADO.ClickHouseConnection clickHouse)
        {
            // 2 refuses every change of data or schema and still takes the settings a query sends.
            clickHouse.CustomSettings["readonly"] = 2;
        }
        if (through is not null && connection is NpgsqlConnection npgsql)
        {
            npgsql.SslClientAuthenticationOptionsCallback = options => options.TargetHost = through;
        }
        try
        {
            try
            {
                await (connection is SqlConnection sql && source.SignIn is { Kind: CloudSignInKind.AzureEntra } entra ? SqlEntra.OpenAsync(sql, entra, cancel)
                    : connection.OpenAsync(cancel));
            }
            catch (DbException) when (readOnly && connection is DuckDB.NET.Data.DuckDBConnection writable && DuckDbApart(writable.ConnectionString) is { } apart)
            {
                // A file this process may not write (another program holds it, the person may not) opens read-only, as nothing could write it anyway.
                await connection.DisposeAsync();
                connection = apart;
                await connection.OpenAsync(cancel);
            }
            catch (DbException failed) when (held && DatabaseSsl.WhyNotSent(failed, through ?? DatabaseKinds.Endpoint(source.Kind, whole).Host) is { } why)
            {
                throw new DatabaseClientException(why, failed);
            }
            if (readOnly && source.Kind == DatabaseKind.MySql)
            {
                await using DbCommand command = connection.CreateCommand();
                command.CommandText = "SET SESSION TRANSACTION READ ONLY";
                await command.ExecuteNonQueryAsync(cancel);
            }
            transfers?.Check();
            await DatabaseReach.HoldAsync(connection, source, cancel);
            if (readOnly && transacted && source.Kind == DatabaseKind.DuckDb)
            {
                await BeginReadOnlyAsync(connection, cancel);
            }
            return connection;
        }
        catch (Exception)
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>What a read held to the first <paramref name="read"/> of <paramref name="whole"/> things (a count where it is
    /// known) says beside its rows: how many it read, and that its filter and sort hold among those alone; <paramref name="noun"/>
    /// is rows, items or elements.</summary>
    internal static Words ReadOf(long read, long? whole, string noun) =>
        whole is { } all ? DatabaseWords.ReadFirstOf(noun, read, all) : DatabaseWords.ReadFirst(noun, read);

    /// <summary>A connection's string whole, as every client of it opens it: its secret parts read from the system's store
    /// where they are kept there, and a found connection's own settings laid over it, each secret marked so no message says it.</summary>
    internal static string Whole(DatabaseSource source)
    {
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

    /// <summary>A Redshift connection as Npgsql reaches Redshift: none of PostgreSQL's types read from its catalog, which holds
    /// none of them; its data source, which pools nothing, let go as it closes.</summary>
    private static NpgsqlConnection RedshiftConnection(string connection)
    {
        NpgsqlDataSource data = new NpgsqlDataSourceBuilder(connection).ConfigureTypeLoading(loading => loading.EnableTypeLoading(false)).Build();
        NpgsqlConnection made = data.CreateConnection();
        made.StateChange += (_, change) =>
        {
            if (change.CurrentState == System.Data.ConnectionState.Closed && change.OriginalState != System.Data.ConnectionState.Closed)
            {
                data.Dispose();
            }
        };
        return made;
    }

    /// <summary>A MySQL connection, its console's SET @a and SELECT @a the session's own variables, its parameters bound by
    /// name over them, its server given no file of this machine's whatever the string says (LOAD DATA LOCAL); its certificate
    /// verified here, against its authority's file, else the system's, and its server's own name, through a tunnel, whose
    /// address the driver would check, and for a cloud's sign-in (<paramref name="held"/>), which waits for no later check of
    /// the driver's.</summary>
    private static MySqlConnection MySql(string whole, string? through, bool held)
    {
        MySqlConnectionStringBuilder my = new(whole) { Pooling = false, AllowUserVariables = true, AllowLoadLocalInfile = false };
        X509Certificate2? client = null;
        if (my is { SslCert.Length: > 0, SslKey.Length: > 0, CertificatePassword.Length: > 0, CertificateFile.Length: 0 })
        {
            try
            {
                client = DatabaseSsl.ClientCertificate(my.SslCert, my.SslKey, my.CertificatePassword);
            }
            catch (CryptographicException unread)
            {
                throw new DatabaseClientException(DatabaseWords.ClientCertificateUnread(Path.GetFileName(my.SslCert), RefusedException.Of(unread)), unread);
            }
            my.SslCert = string.Empty;
            my.SslKey = string.Empty;
            my.CertificatePassword = string.Empty;
        }
        bool verified = (held || through is not null) && my.SslMode is MySqlSslMode.VerifyCA or MySqlSslMode.VerifyFull;
        string? authority = my.SslCa;
        bool named = my.SslMode == MySqlSslMode.VerifyFull;
        if (verified)
        {
            my.SslMode = MySqlSslMode.Required;
            my.SslCa = string.Empty;
        }
        MySqlConnection connection = new(my.ConnectionString);
        if (verified)
        {
            connection.RemoteCertificateValidationCallback = (_, certificate, chain, errors) => DatabaseSsl.Verified(certificate, chain, errors, authority, named, through);
        }
        if (client is not null)
        {
            connection.ProvideClientCertificatesCallback = certificates =>
            {
                certificates.Add(client);
                return ValueTask.CompletedTask;
            };
        }
        return connection;
    }

    /// <summary>A SQL Server connection's string, a read-only one asking for a read-only session, which an availability
    /// group's listener gives on a readable secondary that holds every change away (a server standing alone has none).</summary>
    private static string SqlServer(string whole, bool readOnly)
    {
        SqlConnectionStringBuilder sql = new(whole) { Pooling = false };
        if (readOnly)
        {
            sql.ApplicationIntent = ApplicationIntent.ReadOnly;
        }
        return sql.ConnectionString;
    }

    /// <summary>A DuckDB connection: its file opened as it is, never made where it is not there (as DuckDB would), with none
    /// of the settings its lock holds itself (<see cref="DatabaseReach"/>). Opened writable whatever its mark, as the process
    /// holds one instance of a file for every connection to it, in the first open's mode: a read-only one's reads run in
    /// DuckDB's read-only transaction instead (<see cref="BeginReadOnlyAsync"/>).</summary>
    private static DuckDB.NET.Data.DuckDBConnection DuckDb(string whole)
    {
        string file = DatabaseKinds.FileOf(DatabaseKind.DuckDb, whole);
        if (file.Length > 0 && !File.Exists(file))
        {
            throw new DatabaseClientException(DatabaseWords.NoDuckDbFile(file));
        }
        DatabaseReach.CheckDuckDbSettings(whole);
        return new DuckDB.NET.Data.DuckDBConnection(whole);
    }

    /// <summary>A DuckDB file's connection opened read-only for the process, for a file it could not open to write; null for
    /// DuckDB in memory.</summary>
    private static DuckDB.NET.Data.DuckDBConnection? DuckDbApart(string whole) =>
        DatabaseKinds.FileOf(DatabaseKind.DuckDb, whole) is { Length: > 0 } and not ":memory:" ? new(DatabaseKinds.With(whole, "ACCESS_MODE", "READ_ONLY")) : null;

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

    /// <summary>A condition keeping a Netezza schema's name to the database's own, none of its catalog's or the system's.</summary>
    private static string NetezzaOwn(string schema) =>
        $"COALESCE({schema},'ADMIN') NOT IN ('DEFINITION_SCHEMA','INFORMATION_SCHEMA')";

    /// <summary>A condition keeping a Redshift schema's name to the database's own, none of its catalog's or the system's.</summary>
    private static string RedshiftOwn(string schema) =>
        $"{schema} NOT IN ('pg_catalog','information_schema','pg_internal','pg_automv','catalog_history') AND {schema} NOT LIKE 'pg\\_%'";

    internal static string Quote(DatabaseKind kind, string name) => SqlText.QuotedName(kind, name);

    /// <summary>A table as a statement names it: one of the folder's files listed for DuckDB by its full path, which is all
    /// DuckDB's lock lets it read (<see cref="DatabaseReach"/>).</summary>
    internal static string Full(DatabaseSource source, DatabaseTable table) =>
        source.Kind == DatabaseKind.DuckDb && table.Schema == DuckDbFiles.Schema ? DuckDbFiles.Read(source.Folder, table.Name)
        : (table.Schema.Length > 0 ? Quote(source.Kind, table.Schema) + "." : string.Empty) + Quote(source.Kind, table.Name);

    internal static async Task<IReadOnlyList<DatabaseTable>> TablesAsync(DatabaseSource source, CancellationToken cancel)
    {
        await using DbConnection connection = await OpenAsync(source, cancel);
        (string, object?)[] named = source.Kind == DatabaseKind.Netezza ? [("@db", source.Database)] : [];
        string sql = source.Kind switch
        {
            DatabaseKind.Netezza => "SELECT COALESCE(SCHEMA,'ADMIN'), OBJNAME FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE='TABLE' ORDER BY 1,2",
            DatabaseKind.Sqlite => "SELECT '', name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name",
            DatabaseKind.Redshift => $"SELECT table_schema, table_name FROM svv_tables WHERE table_type='BASE TABLE' AND {RedshiftOwn("table_schema")} ORDER BY 1,2",
            DatabaseKind.Postgres => "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2",
            DatabaseKind.SqlServer => "SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE='BASE TABLE' ORDER BY 1,2",
            DatabaseKind.MySql => "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema=DATABASE() ORDER BY 1,2",
            DatabaseKind.DuckDb => "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_catalog=current_database() ORDER BY 1,2",
            DatabaseKind.ClickHouse => "SELECT database, name FROM system.tables WHERE database=currentDatabase() AND engine NOT LIKE '%View' ORDER BY name",
            _ => "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema<>'INFORMATION_SCHEMA' ORDER BY 1,2",
        };
        DatabaseRows rows = await ReadAsync(connection, sql, named, cancel, limit: 10000);
        return [.. rows.Rows.Select(r => new DatabaseTable((string)r[0]!, (string)r[1]!))];
    }

    internal static async Task<DatabaseSchema> SchemaAsync(DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        if (StoreClient.Of(source.Kind) is { } store)
        {
            return await store.Schema(source, table, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        if (source.Kind is DatabaseKind.DuckDb or DatabaseKind.ClickHouse or DatabaseKind.Snowflake)
        {
            return await AnalyticalSchemaAsync(connection, source, table, cancel);
        }
        List<DatabaseColumn> columns = [];
        List<string> keys = [];
        List<DatabasePart> indexes = [];
        List<DatabasePart> triggers = [];
        if (source.Kind == DatabaseKind.Sqlite)
        {
            DatabaseRows info = await ReadAsync(connection, "SELECT name, type, \"notnull\", pk, hidden FROM pragma_table_xinfo(@table)", [("@table", table.Name)], cancel);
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
            DatabaseRows foreign = await ReadAsync(connection, "SELECT id, \"from\", \"table\", \"to\" FROM pragma_foreign_key_list(@table) ORDER BY id, seq", [("@table", table.Name)], cancel);
            keys.AddRange(foreign.Rows.GroupBy(r => Convert.ToInt64(r[0], CultureInfo.InvariantCulture))
                .Select(g => $"FOREIGN KEY · {string.Join(", ", g.Select(r => $"{r[1]} → {r[2]}.{r[3]}"))}"));
            DatabaseRows indexed = await ReadAsync(connection, "SELECT name, \"unique\" FROM pragma_index_list(@table)", [("@table", table.Name)], cancel);
            foreach (object?[] index in indexed.Rows)
            {
                DatabaseRows fields = await ReadAsync(connection, "SELECT name FROM pragma_index_info(@index)", [("@index", index[0])], cancel);
                indexes.Add(new DatabasePart((string)index[0]!,
                    $"{index[0]} · {(Convert.ToInt32(index[1], CultureInfo.InvariantCulture) != 0 ? "UNIQUE · " : string.Empty)}{string.Join(", ", fields.Rows.Select(r => r[0]))}"));
            }
            DatabaseRows made = await ReadAsync(connection, "SELECT name, sql FROM sqlite_schema WHERE type='trigger' AND tbl_name=@table ORDER BY name", [("@table", table.Name)], cancel);
            triggers.AddRange(made.Rows.Select(r => new DatabasePart((string)r[0]!, DatabaseDdl.TriggerWhen(Convert.ToString(r[1], CultureInfo.InvariantCulture) ?? string.Empty, source.Kind))));
        }
        else if (source.Kind == DatabaseKind.Netezza)
        {
            // Netezza's catalog from its _v_ views: its keys its constraints, distribution and organize in place of indexes.
            (string, object?)[] named = [("@schema", table.Schema), ("@table", table.Name), ("@db", source.Database)];
            DatabaseRows info = await ReadAsync(connection, "SELECT ATTNAME, FORMAT_TYPE, ATTNOTNULL FROM _v_relation_column WHERE DATABASE=@db AND TYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                + "AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) AND UPPER(NAME)=UPPER(@table) ORDER BY ATTNUM", named, cancel);
            DatabaseRows constraints = await ReadAsync(connection, "SELECT CONSTRAINTNAME, CONTYPE, ATTNAME FROM _v_relation_keydata WHERE DATABASE=@db "
                + "AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) AND UPPER(RELATION)=UPPER(@table) ORDER BY CONSTRAINTNAME, CONSEQ", named, cancel);
            HashSet<string> primary = [.. constraints.Rows.Where(k => (string)k[1]! == "p").Select(k => (string)k[2]!)];
            columns.AddRange(info.Rows.Select(r => new DatabaseColumn((string)r[0]!, (string)r[1]!, r[2] is not true, primary.Contains((string)r[0]!), false)));
            keys.AddRange(constraints.Rows.GroupBy(k => ((string)k[0]!, (string)k[1]!)).Select(g => $"{g.Key.Item1} · {g.Key.Item2 switch { "p" => "PRIMARY KEY", "f" => "FOREIGN KEY", "u" => "UNIQUE", var other => other }} · {string.Join(", ", g.Select(k => (string)k[2]!))}"));
            DatabaseRows distribution = await ReadAsync(connection, "SELECT ATTNAME FROM _v_table_dist_map WHERE DATABASE=@db AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) "
                + "AND UPPER(TABLENAME)=UPPER(@table) ORDER BY DISTSEQNO", named, cancel);
            if (distribution.RowCount > 0)
            {
                keys.Add($"DISTRIBUTION · {string.Join(", ", distribution.Rows.Select(r => (string)r[0]!))}");
            }
            DatabaseRows organize = await ReadAsync(connection, "SELECT ATTNAME FROM _v_table_organize_column WHERE UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) "
                + "AND UPPER(TABLENAME)=UPPER(@table) ORDER BY ORGSEQNO", [("@schema", table.Schema), ("@table", table.Name)], cancel);
            if (organize.RowCount > 0)
            {
                keys.Add($"ORGANIZE · {string.Join(", ", organize.Rows.Select(r => (string)r[0]!))}");
            }
            return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
        }
        else
        {
            (string, object?)[] parameters = [("@schema", table.Schema), ("@table", table.Name)];
            string generated = source.Kind switch
            {
                DatabaseKind.Postgres => "CASE WHEN is_identity='YES' OR is_generated='ALWAYS' THEN 1 ELSE 0 END",
                DatabaseKind.Redshift => "0",
                DatabaseKind.MySql => "CASE WHEN extra LIKE '%GENERATED%' OR extra LIKE '%auto_increment%' THEN 1 ELSE 0 END",
                _ => "CASE WHEN COLUMNPROPERTY(OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)), COLUMN_NAME, 'IsComputed')=1 OR COLUMNPROPERTY(OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)), COLUMN_NAME, 'IsIdentity')=1 THEN 1 ELSE 0 END",
            };
            // Redshift's own view of its columns holds external tables' and late-binding views' too.
            string columnsOf = source.Kind == DatabaseKind.Redshift ? "svv_columns" : "INFORMATION_SCHEMA.COLUMNS";
            // SQL Server resolves even system names under the database collation, where i and I can differ.
            DatabaseRows info = await ReadAsync(connection, $"SELECT COLUMN_NAME, {ColumnType(source.Kind)}, IS_NULLABLE, {generated} FROM {columnsOf} "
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
            Dictionary<(string Table, string Column), string> vectors = source.Kind == DatabaseKind.SqlServer
                ? await DatabaseDdl.SqlServerVectorsAsync(connection, info.Rows.Select(r => (string)r[1]!), table.Schema, table.Name, cancel) : [];
            foreach (object?[] row in info.Rows)
            {
                columns.Add(new DatabaseColumn((string)row[0]!, vectors.GetValueOrDefault((table.Name, (string)row[0]!), (string)row[1]!), (string)row[2]! == "YES",
                    constraints.Rows.Any(k => (string)k[0]! == "PRIMARY KEY" && Equals(k[1], row[0])), Convert.ToInt32(row[3], CultureInfo.InvariantCulture) != 0));
            }
            if (source.Kind == DatabaseKind.Redshift)
            {
                // Redshift holds no index or trigger: its rows lie by its distribution and sort keys instead.
                DatabaseRows laid = await ReadAsync(connection, "SELECT diststyle, sortkey1 FROM svv_table_info WHERE \"schema\"=@schema AND \"table\"=@table", parameters, cancel);
                keys.AddRange(laid.Rows.SelectMany(r => (string[])[$"DISTRIBUTION · {Convert.ToString(r[0], CultureInfo.InvariantCulture)}", .. r[1] is string sorted && sorted.Length > 0 ? [$"SORT KEY · {sorted}"] : (string[])[]]));
                return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
            }
            string indexSql = source.Kind switch
            {
                DatabaseKind.Postgres => "SELECT indexname, indexdef FROM pg_indexes WHERE schemaname=@schema AND tablename=@table ORDER BY indexname",
                DatabaseKind.MySql => "SELECT index_name, column_name FROM information_schema.statistics WHERE table_schema=@schema AND table_name=@table ORDER BY index_name,seq_in_index",
                _ => "SELECT i.name, c.name FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id JOIN sys.tables t ON t.object_id=i.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE s.name=@schema AND t.name=@table ORDER BY i.name,ic.key_ordinal",
            };
            DatabaseRows indexed = await ReadAsync(connection, indexSql, parameters, cancel);
            indexes.AddRange(indexed.Rows.Select(r => new DatabasePart(Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty, $"{r[0]} · {r[1]}")));
            string triggerSql = source.Kind switch
            {
                DatabaseKind.Postgres => "SELECT trigger_name, string_agg(DISTINCT lower(action_timing || ' ' || event_manipulation), ', ') FROM information_schema.triggers "
                    + "WHERE event_object_schema=@schema AND event_object_table=@table GROUP BY trigger_name ORDER BY 1",
                DatabaseKind.MySql => "SELECT trigger_name, lower(concat(action_timing, ' ', event_manipulation)) FROM information_schema.triggers "
                    + "WHERE event_object_schema=@schema AND event_object_table=@table ORDER BY 1",
                _ => "SELECT tr.name, CASE WHEN tr.is_instead_of_trigger=1 THEN 'instead of ' ELSE 'after ' END + LOWER(STRING_AGG(te.type_desc, ', ')) FROM sys.triggers tr "
                    + "JOIN sys.trigger_events te ON te.object_id=tr.object_id JOIN sys.objects t ON t.object_id=tr.parent_id JOIN sys.schemas s ON s.schema_id=t.schema_id "
                    + "WHERE s.name=@schema AND t.name=@table GROUP BY tr.name, tr.is_instead_of_trigger ORDER BY 1",
            };
            triggers.AddRange((await ReadAsync(connection, triggerSql, parameters, cancel)).Rows.Select(r =>
                new DatabasePart(Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty, Convert.ToString(r[1], CultureInfo.InvariantCulture) ?? string.Empty)));
        }
        return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
    }

    /// <summary>A column's type in a read of information_schema.columns as its server's own definition writes it, as Show DDL
    /// and Compare Schemas read it: PostgreSQL's <c>format_type</c> (numeric(10,2), text[], an enum's own name, where data_type
    /// says ARRAY or USER-DEFINED), MySQL's column_type (varchar(40), enum('a','b')) and SQL Server's as Show DDL writes it
    /// (<see cref="DatabaseDdl.SqlServerType"/>); another server's data_type.</summary>
    private static string ColumnType(DatabaseKind kind) => kind switch
    {
        DatabaseKind.Postgres => "(SELECT format_type(a.atttypid, a.atttypmod) FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid=a.attrelid "
            + "JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname=table_schema AND c.relname=table_name AND a.attname=column_name)",
        DatabaseKind.MySql => "column_type",
        DatabaseKind.SqlServer => $"(SELECT {DatabaseDdl.SqlServerType("c")} FROM sys.columns c WHERE c.object_id=OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)) AND c.name=COLUMN_NAME)",
        _ => "data_type",
    };

    /// <summary>A DuckDB, ClickHouse or Snowflake table's or view's columns, keys and indexes as its catalog gives them: a
    /// folder's file's as DuckDB reads it; ClickHouse's keys its primary, sorting and partition keys, its indexes the ones
    /// that skip data; Snowflake's none, as it enforces no key and holds no index.</summary>
    private static async Task<DatabaseSchema> AnalyticalSchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        DatabaseKind kind = source.Kind;
        (string, object?)[] parameters = [("@schema", table.Schema), ("@table", table.Name)];
        List<DatabaseColumn> columns = [];
        List<string> keys = [];
        List<DatabasePart> indexes = [];
        if (kind == DatabaseKind.DuckDb && table.Schema == DuckDbFiles.Schema)
        {
            DatabaseRows described = await ReadAsync(connection, $"DESCRIBE SELECT * FROM {Full(source, table)}", [], cancel);
            columns.AddRange(described.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[2]) != "NO", false, false)));
            return new DatabaseSchema(table, columns, keys, indexes);
        }
        if (kind == DatabaseKind.ClickHouse)
        {
            DatabaseRows info = await ReadAsync(connection, "SELECT name, type, is_in_primary_key, default_kind FROM system.columns WHERE database=@schema AND table=@table ORDER BY position", parameters, cancel);
            columns.AddRange(info.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[1]).StartsWith("Nullable(", StringComparison.Ordinal),
                Convert.ToInt32(r[2], CultureInfo.InvariantCulture) != 0, Text(r[3]) is "MATERIALIZED" or "ALIAS")));
            DatabaseRows told = await ReadAsync(connection, "SELECT primary_key, sorting_key, partition_key FROM system.tables WHERE database=@schema AND name=@table", parameters, cancel);
            foreach (object?[] row in told.Rows)
            {
                keys.AddRange(new[] { ("PRIMARY KEY", Text(row[0])), ("ORDER BY", Text(row[1])), ("PARTITION BY", Text(row[2])) }.Where(k => k.Item2.Length > 0).Select(k => $"{k.Item1} · {k.Item2}"));
            }
            DatabaseRows skipping = await ReadAsync(connection, "SELECT name, type, expr FROM system.data_skipping_indices WHERE database=@schema AND table=@table ORDER BY name", parameters, cancel);
            indexes.AddRange(skipping.Rows.Select(r => new DatabasePart(Text(r[0]), $"{Text(r[0])} · {Text(r[1])} · {Text(r[2])}")));
            return new DatabaseSchema(table, columns, keys, indexes);
        }
        string catalog = kind == DatabaseKind.DuckDb ? " AND table_catalog=current_database()" : string.Empty;
        DatabaseRows read = await ReadAsync(connection, $"SELECT column_name, data_type, is_nullable FROM information_schema.columns WHERE table_schema=@schema AND table_name=@table{catalog} ORDER BY ordinal_position", parameters, cancel);
        HashSet<string> primary = [];
        if (kind == DatabaseKind.DuckDb)
        {
            DatabaseRows constraints = await ReadAsync(connection, "SELECT constraint_type, array_to_string(constraint_column_names, ', ') FROM duckdb_constraints() "
                + "WHERE database_name=current_database() AND schema_name=@schema AND table_name=@table AND constraint_type IN ('PRIMARY KEY', 'UNIQUE', 'FOREIGN KEY') ORDER BY 1", parameters, cancel);
            keys.AddRange(constraints.Rows.Select(r => $"{Text(r[0])} · {Text(r[1])}"));
            primary.UnionWith(constraints.Rows.Where(r => Text(r[0]) == "PRIMARY KEY").SelectMany(r => Text(r[1]).Split(", ")));
            DatabaseRows indexed = await ReadAsync(connection, "SELECT index_name, sql FROM duckdb_indexes() WHERE database_name=current_database() AND schema_name=@schema AND table_name=@table ORDER BY 1", parameters, cancel);
            indexes.AddRange(indexed.Rows.Select(r => new DatabasePart(Text(r[0]), $"{Text(r[0])} · {Text(r[1])}")));
        }
        columns.AddRange(read.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[2]) == "YES", primary.Contains(Text(r[0])), false)));
        return new DatabaseSchema(table, columns, keys, indexes);

        static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    internal static async Task<DatabaseRows> PageAsync(DatabaseSource source, DatabaseSchema schema, long offset, int pageSize, CancellationToken cancel, DatabaseFilter? filter = null,
        (string Column, bool Descending)? sort = null)
    {
        if (StoreClient.Of(source.Kind) is { } store)
        {
            return await store.Page(source, schema, checked((int)offset), cancel, filter, sort);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        (string sql, List<(string Name, object? Value)> parameters) = Selecting(source, schema, filter, sort);
        parameters.Add(("@offset", offset));
        parameters.Add(("@take", pageSize + 1));
        sql += source.Kind == DatabaseKind.SqlServer ? " OFFSET @offset ROWS FETCH NEXT @take ROWS ONLY" : " LIMIT @take OFFSET @offset";
        DatabaseRows rows = await ReadAsync(connection, sql, parameters, cancel, pageSize);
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
        string count = source.Kind == DatabaseKind.SqlServer ? "COUNT_BIG(*)" : "COUNT(*)";
        await using DbConnection connection = await OpenAsync(source, cancel);
        DatabaseRows result = await ReadAsync(connection, $"SELECT {count} {from}", parameters, cancel, limit: 1, seconds: 0);
        return Convert.ToInt64(result.Rows[0][0], CultureInfo.InvariantCulture);
    }

    private static (string From, List<(string Name, object? Value)> Parameters) Filtered(DatabaseSource source, DatabaseSchema schema, DatabaseFilter? filter)
    {
        DatabaseKind kind = source.Kind;
        List<(string Name, object? Value)> parameters = [];
        string where = string.Empty;
        if (filter is not null)
        {
            if (!schema.Columns.Any(c => c.Name == filter.Column)) { throw new RefusedException(DatabaseWords.ChooseTableColumn); }
            string column = Quote(kind, filter.Column);
            string text = kind switch
            {
                DatabaseKind.SqlServer => $"CONVERT(nvarchar(max), {column})",
                DatabaseKind.MySql => $"CAST({column} AS CHAR)",
                DatabaseKind.ClickHouse => $"toString({column})",
                DatabaseKind.Snowflake => $"TO_VARCHAR({column})",
                // Redshift's TEXT is VARCHAR(256).
                DatabaseKind.Redshift => $"CAST({column} AS VARCHAR(65535))",
                _ => $"CAST({column} AS TEXT)",
            };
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
        if (DatabaseKinds.IsFile(source.Kind))
        {
            return [source.Database];
        }
        if (StoreClient.Of(source.Kind) is { } store)
        {
            return await store.Databases(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        string sql = source.Kind switch
        {
            DatabaseKind.Netezza => "SELECT DATABASE FROM _v_database WHERE DATABASE<>'SYSTEM' ORDER BY 1",
            DatabaseKind.Postgres or DatabaseKind.Redshift => "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY 1",
            DatabaseKind.SqlServer => "SELECT name FROM sys.databases WHERE HAS_DBACCESS(name)=1 ORDER BY name",
            DatabaseKind.ClickHouse => "SELECT name FROM system.databases WHERE name NOT IN ('system','information_schema','INFORMATION_SCHEMA') ORDER BY name",
            DatabaseKind.Snowflake => "SHOW TERSE DATABASES",
            _ => "SELECT schema_name FROM information_schema.schemata WHERE schema_name NOT IN ('information_schema','performance_schema','mysql','sys') ORDER BY 1",
        };
        DatabaseRows rows = await ReadAsync(connection, sql, [], cancel);
        int named = source.Kind == DatabaseKind.Snowflake ? Math.Max(0, Array.FindIndex(rows.Columns, c => c.Equals("name", StringComparison.OrdinalIgnoreCase))) : 0;
        return [.. rows.Rows.Select(r => Convert.ToString(r[named], CultureInfo.InvariantCulture) ?? string.Empty)];
    }

    /// <summary>A database's schemas (none of the system's) with the tables, views and routines each holds, a partition under
    /// its table (<see cref="DatabasePartitions"/>); MySQL's database is its one schema, and SQLite's has none of a name.</summary>
    internal static async Task<IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)>> ObjectsAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (StoreClient.Of(source.Kind) is { } store)
        {
            return await store.Objects(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        List<DatabaseObject> objects = [];
        List<string> schemas = [];
        if (source.Kind == DatabaseKind.Sqlite)
        {
            DatabaseRows rows = await ReadAsync(connection, "SELECT name, type FROM sqlite_schema WHERE type IN ('table','view') AND name NOT LIKE 'sqlite_%' ORDER BY name", [], cancel);
            objects.AddRange(rows.Rows.Select(r => new DatabaseObject(string.Empty, (string)r[0]!, (string)r[1]! == "view" ? DatabaseObjectKind.View : DatabaseObjectKind.Table)));
            schemas.Add(string.Empty);
        }
        else
        {
            (string Schemas, string Tables, string Routines) sql = source.Kind switch
            {
                DatabaseKind.Netezza => (
                    $"SELECT DISTINCT COALESCE(SCHEMA,'ADMIN') FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                        + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1",
                    $"SELECT COALESCE(SCHEMA,'ADMIN'), OBJNAME, OBJTYPE FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                        + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1,2",
                    "SELECT ROUTINE_SCHEMA, ROUTINE_NAME, ROUTINE_TYPE FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_SCHEMA<>'INFORMATION_SCHEMA' ORDER BY 1,2"),
                DatabaseKind.Redshift => (
                    $"SELECT nspname FROM pg_namespace WHERE {RedshiftOwn("nspname")} ORDER BY 1",
                    $"SELECT table_schema, table_name, table_type FROM svv_tables WHERE {RedshiftOwn("table_schema")} ORDER BY 1,2",
                    $"SELECT n.nspname, p.proname, 'FUNCTION' FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE {RedshiftOwn("n.nspname")} ORDER BY 1,2"),
                DatabaseKind.Postgres => (
                    "SELECT nspname FROM pg_namespace WHERE nspname NOT IN ('pg_catalog','information_schema') AND nspname NOT LIKE 'pg\\_%' ORDER BY 1",
                    "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2",
                    "SELECT routine_schema, routine_name, routine_type FROM information_schema.routines WHERE routine_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2"),
                DatabaseKind.SqlServer => (
                    "SELECT s.name FROM sys.schemas s WHERE s.name NOT IN ('sys','INFORMATION_SCHEMA','guest') AND s.name NOT LIKE 'db\\_%' ESCAPE '\\' ORDER BY 1",
                    "SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 1,2",
                    "SELECT ROUTINE_SCHEMA, ROUTINE_NAME, ROUTINE_TYPE FROM INFORMATION_SCHEMA.ROUTINES ORDER BY 1,2"),
                DatabaseKind.DuckDb => (
                    "SELECT schema_name FROM information_schema.schemata WHERE catalog_name=current_database() AND schema_name NOT IN ('information_schema','pg_catalog') ORDER BY 1",
                    "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_catalog=current_database() AND table_schema NOT IN ('information_schema','pg_catalog') ORDER BY 1,2",
                    "SELECT schema_name, function_name, function_type FROM duckdb_functions() WHERE NOT internal AND database_name=current_database() ORDER BY 1,2"),
                DatabaseKind.ClickHouse => (
                    "SELECT currentDatabase()",
                    "SELECT database, name, engine FROM system.tables WHERE database=currentDatabase() ORDER BY name",
                    "SELECT currentDatabase(), name, 'function' FROM system.functions WHERE origin='SQLUserDefined' ORDER BY name"),
                DatabaseKind.Snowflake => (
                    "SELECT schema_name FROM information_schema.schemata WHERE schema_name<>'INFORMATION_SCHEMA' ORDER BY 1",
                    "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema<>'INFORMATION_SCHEMA' ORDER BY 1,2",
                    "SELECT function_schema, function_name, 'function' FROM information_schema.functions UNION ALL SELECT procedure_schema, procedure_name, 'procedure' FROM information_schema.procedures ORDER BY 1,2"),
                _ => (
                    "SELECT DATABASE()",
                    "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema=DATABASE() ORDER BY 1,2",
                    "SELECT routine_schema, routine_name, routine_type FROM information_schema.routines WHERE routine_schema=DATABASE() ORDER BY 1,2"),
            };
            (string, object?)[] named = source.Kind == DatabaseKind.Netezza ? [("@db", source.Database)] : [];
            schemas.AddRange((await ReadAsync(connection, sql.Schemas, named, cancel)).Rows.Select(r => Convert.ToString(r[0], CultureInfo.InvariantCulture) ?? string.Empty));
            foreach (object?[] row in (await ReadAsync(connection, sql.Tables, named, cancel)).Rows)
            {
                string type = Convert.ToString(row[2], CultureInfo.InvariantCulture) ?? string.Empty;
                objects.Add(new DatabaseObject((string)row[0]!, (string)row[1]!, type.Contains("VIEW", StringComparison.OrdinalIgnoreCase) ? DatabaseObjectKind.View : DatabaseObjectKind.Table));
            }
            foreach (object?[] row in (await ReadAsync(connection, sql.Routines, source.Kind == DatabaseKind.Netezza ? [] : named, cancel)).Rows)
            {
                objects.Add(new DatabaseObject((string)row[0]!, (string)row[1]!, DatabaseObjectKind.Routine,
                    (Convert.ToString(row[2], CultureInfo.InvariantCulture) ?? string.Empty).ToLowerInvariant()));
            }
        }
        if (source.Kind == DatabaseKind.DuckDb && DuckDbFiles.Under(source.Folder) is { Count: > 0 } files)
        {
            schemas.Add(DuckDbFiles.Schema);
            objects.AddRange(files.Select(f => new DatabaseObject(DuckDbFiles.Schema, f, DatabaseObjectKind.File)));
        }
        IReadOnlyList<DatabaseObject> listed = (await DatabasePartitions.ReadAsync(connection, source.Kind, cancel)).Nested(objects);
        return [.. schemas.Union(listed.Select(o => o.Schema)).Select(schema => (schema, (IReadOnlyList<DatabaseObject>)[.. listed.Where(o => o.Schema == schema)]))];
    }

    /// <summary>The tables and views of the connection's database with their columns, for completion, each partition known
    /// as one (<see cref="DatabasePartitions"/>).</summary>
    internal static async Task<SqlCatalog> CatalogAsync(DatabaseSource source, CancellationToken cancel)
    {
        if (StoreClient.Of(source.Kind) is { } store)
        {
            return await store.Catalog(source, cancel);
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        (string, object?)[] named = source.Kind == DatabaseKind.Netezza ? [("@db", source.Database)] : [];
        string sql = source.Kind switch
        {
            DatabaseKind.Netezza => $"SELECT COALESCE(SCHEMA,'ADMIN'), NAME, ATTNAME, FORMAT_TYPE FROM _v_relation_column WHERE DATABASE=@db AND TYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1, 2, ATTNUM",
            DatabaseKind.Sqlite => "SELECT '', m.name, p.name, p.type FROM sqlite_schema m JOIN pragma_table_info(m.name) p WHERE m.type IN ('table','view') AND m.name NOT LIKE 'sqlite_%' ORDER BY m.name, p.cid",
            DatabaseKind.Postgres => $"SELECT table_schema, table_name, column_name, {ColumnType(source.Kind)} FROM information_schema.columns WHERE table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1, 2, ordinal_position",
            DatabaseKind.Redshift => $"SELECT table_schema, table_name, column_name, data_type FROM svv_columns WHERE {RedshiftOwn("table_schema")} ORDER BY 1, 2, ordinal_position",
            DatabaseKind.SqlServer => $"SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, {ColumnType(source.Kind)} FROM INFORMATION_SCHEMA.COLUMNS ORDER BY 1, 2, ORDINAL_POSITION",
            DatabaseKind.MySql => $"SELECT table_schema, table_name, column_name, {ColumnType(source.Kind)} FROM information_schema.columns WHERE table_schema = DATABASE() ORDER BY 1, 2, ordinal_position",
            DatabaseKind.DuckDb => "SELECT table_schema, table_name, column_name, data_type FROM information_schema.columns WHERE table_catalog = current_database() "
                + "AND table_schema NOT IN ('information_schema','pg_catalog') ORDER BY 1, 2, ordinal_position",
            DatabaseKind.ClickHouse => "SELECT database, table, name, type FROM system.columns WHERE database = currentDatabase() ORDER BY 1, 2, position",
            _ => "SELECT table_schema, table_name, column_name, data_type FROM information_schema.columns WHERE table_schema <> 'INFORMATION_SCHEMA' ORDER BY 1, 2, ordinal_position",
        };
        DatabaseRows rows = await ReadAsync(connection, sql, named, cancel, limit: 50000);
        // The schema a name with no schema is read in, as the session reads it: the first of PostgreSQL's search path that is there.
        string? own = source.Kind switch
        {
            DatabaseKind.Sqlite => string.Empty,
            DatabaseKind.Netezza => "SELECT current_schema",
            DatabaseKind.Postgres or DatabaseKind.Redshift or DatabaseKind.DuckDb => "SELECT current_schema()",
            DatabaseKind.SqlServer => "SELECT SCHEMA_NAME()",
            DatabaseKind.MySql => "SELECT DATABASE()",
            DatabaseKind.ClickHouse => "SELECT currentDatabase()",
            _ => "SELECT CURRENT_SCHEMA()",
        } is { Length: > 0 } asked ? (await ReadAsync(connection, asked, [], cancel, limit: 1)).Rows is [[{ } value, ..], ..] && value is not DBNull ? Text(value) : null
            : string.Empty;
        // Netezza's DB..TABLE resolves in the named database's DEFSCHEMA, which need not be the session schema read above.
        string? databaseDefaultSchema = null;
        if (source.Kind == DatabaseKind.Netezza)
        {
            DatabaseRows defaults = await ReadAsync(connection, "SELECT DEFSCHEMA FROM _v_database WHERE DATABASE=@db", named, cancel, limit: 1);
            databaseDefaultSchema = defaults.Rows is [[{ } defValue, ..], ..] && defValue is not DBNull ? Text(defValue) : null;
        }
        DatabasePartitions partitions = await DatabasePartitions.ReadAsync(connection, source.Kind, cancel);
        HashSet<(string, string)> listed = [.. rows.Rows.Select(r => (Text(r[0]), Text(r[1])))];
        return new SqlCatalog([.. rows.Rows.GroupBy(r => (Schema: Text(r[0]), Table: Text(r[1])))
            .Select(g => new SqlTableInfo(g.Key.Schema, g.Key.Table, [.. g.Select(r => (Text(r[2]), Text(r[3])))])
            {
                IsPartition = partitions.StandsUnder(g.Key.Schema, g.Key.Table, (schema, table) => listed.Contains((schema, table))),
            })], own, source.Database, databaseDefaultSchema);

        static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    /// <summary>Runs each of <paramref name="runs"/> in turn on one connection, telling each one's result sets (each read to
    /// <paramref name="limit"/> rows), the rows it changed or its failure, after which nothing more runs; its parameters
    /// given the <paramref name="values"/> asked by name, where they were.</summary>
    internal static async Task RunAsync(DatabaseSource source, IReadOnlyList<string> runs, int limit, Action<SqlResult> told, CancellationToken cancel,
        IReadOnlyDictionary<string, string>? values = null)
    {
        if (StoreClient.Of(source.Kind) is { } store)
        {
            await store.Run(source, runs, limit, told, cancel);
            return;
        }
        await using DbConnection connection = await OpenAsync(source, cancel);
        await RunOnAsync(source, connection, null, runs, limit, told, cancel, values);
    }

    /// <summary>Runs each of <paramref name="runs"/> in turn on a connection held open, in its <paramref name="transaction"/>
    /// where it has one, as <see cref="RunAsync"/> does; false where one failed. Where a run goes <paramref name="alone"/>, its
    /// text is sent as one statement, which no driver parts and whose server refuses a second in it.</summary>
    internal static async Task<bool> RunOnAsync(DatabaseSource source, DbConnection connection, DbTransaction? transaction, IReadOnlyList<string> runs, int limit,
        Action<SqlResult> told, CancellationToken cancel, IReadOnlyDictionary<string, string>? values = null, bool alone = false)
    {
        // A read-only connection's text was read as reading in MySQL's usual mode, which its session must then be in.
        if (source is { Kind: DatabaseKind.MySql, Mark: DatabaseMark.ReadOnly } && runs.FirstOrDefault(run => !SqlText.ReadSurely(run, source.Kind)) is { } unsure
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
            try
            {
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
                DbDataReader reader = single is null ? await command.ExecuteReaderAsync(cancel) : await single.ExecuteReaderAsync(cancel);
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
                                else if (transaction is null || !DatabaseKinds.SpeaksPostgres(source.Kind))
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
                told(new SqlResult(run, sets, affected, null, System.Diagnostics.Stopwatch.GetElapsedTime(began)));
            }
            catch (DbException failed) when (!cancel.IsCancellationRequested)
            {
                told(new SqlResult(run, sets, -1, DatabaseController.Failure(failed, source), System.Diagnostics.Stopwatch.GetElapsedTime(began)));
                return false;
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
        bool positional = DatabaseKinds.SpeaksPostgres(kind) && found.Any(p => p.Name[0] == '$') || kind == DatabaseKind.MySql && found.Any(p => p.Name[0] == '?');
        if (positional)
        {
            IEnumerable<string> places = DatabaseKinds.SpeaksPostgres(kind)
                ? Enumerable.Range(1, found.Where(p => p.Name[0] == '$').Max(p => int.Parse(p.Name[1..], CultureInfo.InvariantCulture))).Select(n => $"${n.ToString(CultureInfo.InvariantCulture)}")
                : found.Select(p => p.Name);
            foreach (string place in places)
            {
                command.Parameters.Add(Made(command, string.Empty, values.GetValueOrDefault(place, "NULL"), kind));
            }
            return run;
        }
        string sql = run;
        Dictionary<string, string> numbered = kind == DatabaseKind.Sqlite ? SqlParameters.Places(found) : [];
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
    private static string InFolder(DatabaseSource source, string statement) =>
        source.Kind == DatabaseKind.DuckDb && DatabaseReach.Of(source) is { } folder ? SqlText.Rooted(statement, folder) : statement;

    /// <summary>A statement's plan as its database explains it without running it (<see cref="SqlPlans"/>), its parameters
    /// given the <paramref name="values"/> asked; SQL Server's asked of a session that only plans.</summary>
    internal static async Task<PlanStep> ExplainAsync(DatabaseSource source, string statement, IReadOnlyDictionary<string, string>? values, CancellationToken cancel)
    {
        await using DbConnection connection = await OpenAsync(source, cancel);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        List<string> notices = [];
        if (connection is NzConnection netezza)
        {
            // Netezza sends its plan as a notice (its QUERY PLANTEXT), its reader holding no rows.
            netezza.NoticeReceived += (_, notice) => notices.Add(notice.Message);
        }
        if (source.Kind == DatabaseKind.SqlServer)
        {
            await using DbCommand planning = connection.CreateCommand();
            planning.CommandText = "SET SHOWPLAN_XML ON";
            await planning.ExecuteNonQueryAsync(cancel);
        }
        string asked = SqlPlans.Asked(statement, source.Kind);
        await using DbCommand command = connection.CreateCommand();
        command.CommandTimeout = 60;
        command.CommandText = InFolder(source, values is null ? asked : Bind(command, asked, SqlParameters.Of([asked], source.Kind)[0], values, source.Kind));
        DatabaseRows rows;
        await using (DbDataReader reader = await command.ExecuteReaderAsync(cancel))
        {
            rows = await RowsAsync(reader, 10000, cancel);
        }
        string Said(int row, int column) => Convert.ToString(rows.Rows[row][column], CultureInfo.InvariantCulture) ?? string.Empty;
        if (rows.RowCount == 0 && notices.Count == 0)
        {
            throw new RefusedException(Refusals.NoPlan);
        }
        return source.Kind switch
        {
            DatabaseKind.DuckDb => SqlPlans.FromDuckDb(Said(0, rows.ColumnCount - 1)),
            DatabaseKind.ClickHouse => SqlPlans.FromPostgres(string.Join('\n', Enumerable.Range(0, rows.RowCount).Select(r => Said(r, 0)))),
            DatabaseKind.Snowflake => SqlPlans.FromSnowflake(Said(0, 0)),
            DatabaseKind.Postgres => SqlPlans.FromPostgres(Said(0, 0)),
            DatabaseKind.Redshift => SqlPlans.FromText([.. Enumerable.Range(0, rows.RowCount).Select(r => Said(r, 0))]),
            DatabaseKind.Netezza => SqlPlans.FromNetezza(notices),
            DatabaseKind.MySql => SqlPlans.FromMySql(Said(0, 0)),
            DatabaseKind.SqlServer => SqlPlans.FromSqlServer(Said(0, 0)),
            _ => SqlPlans.FromSqlite([.. Enumerable.Range(0, rows.RowCount).Select(r => (Convert.ToInt64(rows.Rows[r][0], CultureInfo.InvariantCulture),
                Convert.ToInt64(rows.Rows[r][1], CultureInfo.InvariantCulture), Said(r, rows.ColumnCount - 1)))]),
        };
    }

    /// <summary>Writes a table's changes in one transaction: each row deleted or changed found by its primary key, locked,
    /// and refused where it no longer holds what was read (deleted or changed elsewhere since), then each row added; nothing
    /// is written unless all of it is. The text written in a cell is read by the server as it reads a value of its column's
    /// type, or converted to the type its column was read as.</summary>
    internal static async Task SubmitAsync(DatabaseSource source, DatabaseSchema schema, DatabaseRows page, PendingEdits edits, CancellationToken cancel)
    {
        if (StoreClient.Of(source.Kind) is { Submit: { } submit })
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
                ? source.Kind == DatabaseKind.MySql ? $"INSERT INTO {table} () VALUES ()" : $"INSERT INTO {table} DEFAULT VALUES"
                : $"INSERT INTO {table} ({string.Join(", ", given.Select(g => Quote(source.Kind, g.Column)))}) VALUES ({string.Join(", ", given.Select((_, i) => string.Create(CultureInfo.InvariantCulture, $"@v{i}")))})");
            for (int i = 0; i < given.Length; i++)
            {
                Written(command, string.Create(CultureInfo.InvariantCulture, $"@v{i}"), given[i].Read, given[i].Text);
            }
            Place(command);
            await command.ExecuteNonQueryAsync(cancel);
        }
        await transaction.CommitAsync(cancel);

        string Where(string[] names) => string.Join(" AND ", names.Select((name, i) => string.Create(CultureInfo.InvariantCulture, $"{Quote(source.Kind, name)}=@k{i}")));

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
                Add(command, string.Create(CultureInfo.InvariantCulture, $"@k{i}"), key.Values[i]);
            }
        }

        // The row as read, locked until the transaction ends, or why it may not be written.
        async Task HeldAsync(RowKey key, object?[] read)
        {
            string locked = source.Kind switch
            {
                DatabaseKind.Postgres or DatabaseKind.MySql => $"SELECT * FROM {table} WHERE {Where(keys)} FOR UPDATE",
                DatabaseKind.SqlServer => $"SELECT * FROM {table} WITH (UPDLOCK, HOLDLOCK) WHERE {Where(keys)}",
                _ => $"SELECT * FROM {table} WHERE {Where(keys)}",
            };
            await using DbCommand command = Command(locked);
            Keyed(command, key);
            Place(command);
            DatabaseRows now;
            await using (DbDataReader reader = await command.ExecuteReaderAsync(cancel))
            {
                now = await RowsAsync(reader, 2, cancel);
            }
            if (now.RowCount != 1)
            {
                throw new RefusedException(Refusals.RowGone(schema.Table.ToString(), key.ToString()));
            }
            for (int i = 0; i < columns.Length; i++)
            {
                if (Array.IndexOf(now.Columns, columns[i]) is not (>= 0 and int at) || !PendingEdits.Same(now.Rows[0][at], read[i]))
                {
                    throw new RefusedException(Refusals.RowChanged(schema.Table.ToString(), key.ToString()));
                }
            }
        }

        async Task WriteAsync(string sql, RowKey key, (string Column, object? Read, string? Text)[] set)
        {
            await using DbCommand command = Command(sql);
            for (int i = 0; i < set.Length; i++)
            {
                Written(command, string.Create(CultureInfo.InvariantCulture, $"@v{i}"), set[i].Read, set[i].Text);
            }
            Keyed(command, key);
            Place(command);
            int affected = await command.ExecuteNonQueryAsync(cancel);
            if (affected != 1)
            {
                throw new RefusedException(Refusals.RowChanged(schema.Table.ToString(), key.ToString()));
            }
        }

        // A value of the column as read on the page, whose type a new row's text is converted to.
        object? Like(int column) => page.Rows.Select(r => r[column]).FirstOrDefault(v => v is not null);

        void Written(DbCommand command, string name, object? like, string? text)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = text is null ? DBNull.Value : Typed(like, text);
            if (parameter is NpgsqlParameter literal && text is not null)
            {
                // PostgreSQL reads the text as it reads a literal of the column's type.
                literal.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Unknown;
            }
            command.Parameters.Add(parameter);
        }

        object Typed(object? like, string text) => DatabaseKinds.SpeaksPostgres(source.Kind) ? text : like switch
        {
            bool => text.Trim() switch
            {
                "1" => true,
                "0" => false,
                string word => bool.TryParse(word, out bool truth) ? truth : throw new StatementRefusedException(Refusals.NotTrueOrFalse(text)),
            },
            IConvertible and not string => Convert.ChangeType(text, like.GetType(), CultureInfo.InvariantCulture),
            _ => text,
        };
    }

    /// <summary>A statement's rows, at most <paramref name="limit"/>, its server given <paramref name="seconds"/> to answer
    /// (0 for as long as it takes, until <paramref name="cancel"/>).</summary>
    internal static async Task<DatabaseRows> ReadAsync(DbConnection connection, string sql, IReadOnlyList<(string Name, object? Value)> parameters, CancellationToken cancel, int limit = 10000,
        int seconds = 30)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = seconds;
        foreach ((string name, object? value) in parameters)
        {
            Add(command, name, value);
        }
        Place(command);
        using CancellationTokenRegistration interrupt = Interrupt(connection, cancel);
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancel);
        return await RowsAsync(reader, limit, cancel);
    }

    /// <summary>A command's @name parameters as its driver binds them: DuckDB's $name, ClickHouse's {name:Type} of the value's
    /// type, Snowflake's ? in the order they stand; the others' as written.</summary>
    internal static void Place(DbCommand command)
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
        });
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
    /// and export takes: a SQL Server vector as its values (<see cref="DatabaseVector"/>), an array, a list or another value
    /// made of others as its database writes it (<see cref="DatabaseComposite"/>), a stream of bytes as its bytes, any other
    /// as its driver reads it, or as its text where the driver maps its type to none of .NET's.</summary>
    internal static object Cell(DbDataReader reader, int column)
    {
        object value;
        try
        {
            value = reader.GetValue(column);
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

    private static void Add(DbCommand command, string name, object? value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
