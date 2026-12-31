using System.Data.Common;
using JustyBase.NetezzaDriver;
using Passenger.Core;
using NzSslMode = JustyBase.NetezzaDriver.SslMode;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class NetezzaEngine
{
    /// <summary>Its keys at their defaults left out, so a kept string stays short; the driver reads the defaults back as it would.</summary>
    public override DbConnectionStringBuilder Builder(string connection)
    {
        NzConnectionStringBuilder nz = new(connection);
        NzConnectionStringBuilder defaults = new();
        foreach (string key in nz.Keys.Cast<string>().ToList())
        {
            if (nz.TryGetValue(key, out object? value) && defaults.TryGetValue(key, out object? expected) && Equals(value, expected))
            {
                nz.Remove(key);
            }
        }
        return nz;
    }

    public override (string Host, int Port) Endpoint(string connection)
    {
        NzConnectionStringBuilder nz = new(connection);
        return (nz.Host ?? "localhost", nz.Port);
    }

    public override string AtLoopback(string connection, int port, string host) =>
        new NzConnectionStringBuilder(connection) { Host = "127.0.0.1", Port = port }.ConnectionString;

    public override (string Host, int? Port) EndpointOfSource(string source) => (source, Port);

    public override string DatabaseOf(string connection) => new NzConnectionStringBuilder(connection).Database ?? string.Empty;

    public override string InDatabase(string connection, string database) => new NzConnectionStringBuilder(connection) { Database = database }.ConnectionString;

    internal override string TablesQuery =>
        "SELECT COALESCE(SCHEMA,'ADMIN'), OBJNAME FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE='TABLE' ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SELECT DATABASE FROM _v_database WHERE DATABASE<>'SYSTEM' ORDER BY 1";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            $"SELECT DISTINCT COALESCE(SCHEMA,'ADMIN') FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1",
            $"SELECT COALESCE(SCHEMA,'ADMIN'), OBJNAME, OBJTYPE FROM _v_object_data WHERE DBNAME=@db AND OBJTYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1,2",
            "SELECT ROUTINE_SCHEMA, ROUTINE_NAME, ROUTINE_TYPE FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_SCHEMA<>'INFORMATION_SCHEMA' ORDER BY 1,2");

    internal override string CatalogQuery =>
        $"SELECT COALESCE(SCHEMA,'ADMIN'), NAME, ATTNAME, FORMAT_TYPE FROM _v_relation_column WHERE DATABASE=@db AND TYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
                + $"AND {NetezzaOwn("SCHEMA")} ORDER BY 1, 2, ATTNUM";

    internal override string OwnSchemaQuery =>
        "SELECT current_schema";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromNetezza(notices);

    /// <summary>A condition keeping a Netezza schema's name to the database's own, none of its catalog's or the system's.</summary>
    private static string NetezzaOwn(string schema) =>
        $"COALESCE({schema},'ADMIN') NOT IN ('DEFINITION_SCHEMA','INFORMATION_SCHEMA')";

    /// <summary>Each connection's guard against a server's file transfer, until it opens (<see cref="NetezzaTransfers"/>).</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<DbConnection, NetezzaTransfers> transfers = [];

    internal override DbConnection Connect(SqlOpening opening)
    {
        if (WhyNotSsl(SslOf(opening.Whole)) is { } why)
        {
            throw new DatabaseClientException(why);
        }
        NetezzaTransfers guard = new();
        DbConnection connection = guard.Connection(opening.Whole, opening.Through);
        transfers.Add(connection, guard);
        return connection;
    }

    internal override Task OpenedAsync(DbConnection connection, SqlOpening opening, CancellationToken cancel)
    {
        if (transfers.TryGetValue(connection, out NetezzaTransfers? guard))
        {
            guard.Check();
        }
        return Task.CompletedTask;
    }

    /// <summary>Its catalog's _v_ views: its keys its constraints, distribution and organize in place of indexes.</summary>
    internal override async Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        List<DatabaseColumn> columns = [];
        List<string> keys = [];
        List<DatabasePart> indexes = [];
        List<DatabasePart> triggers = [];
        // Netezza's catalog from its _v_ views: its keys its constraints, distribution and organize in place of indexes.
        (string, object?)[] named = [("@schema", table.Schema), ("@table", table.Name), ("@db", source.Database)];
        DatabaseRows info = await DatabaseClient.ReadAsync(connection, "SELECT ATTNAME, FORMAT_TYPE, ATTNOTNULL FROM _v_relation_column WHERE DATABASE=@db AND TYPE IN ('TABLE','VIEW','EXTERNAL TABLE') "
            + "AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) AND UPPER(NAME)=UPPER(@table) ORDER BY ATTNUM", named, cancel);
        DatabaseRows constraints = await DatabaseClient.ReadAsync(connection, "SELECT CONSTRAINTNAME, CONTYPE, ATTNAME FROM _v_relation_keydata WHERE DATABASE=@db "
            + "AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) AND UPPER(RELATION)=UPPER(@table) ORDER BY CONSTRAINTNAME, CONSEQ", named, cancel);
        HashSet<string> primary = [.. constraints.Rows.Where(k => (string)k[1]! == "p").Select(k => (string)k[2]!)];
        columns.AddRange(info.Rows.Select(r => new DatabaseColumn((string)r[0]!, (string)r[1]!, r[2] is not true, primary.Contains((string)r[0]!), false)));
        keys.AddRange(constraints.Rows.GroupBy(k => ((string)k[0]!, (string)k[1]!)).Select(g => $"{g.Key.Item1} · {g.Key.Item2 switch { "p" => "PRIMARY KEY", "f" => "FOREIGN KEY", "u" => "UNIQUE", var other => other }} · {string.Join(", ", g.Select(k => (string)k[2]!))}"));
        DatabaseRows distribution = await DatabaseClient.ReadAsync(connection, "SELECT ATTNAME FROM _v_table_dist_map WHERE DATABASE=@db AND UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) "
            + "AND UPPER(TABLENAME)=UPPER(@table) ORDER BY DISTSEQNO", named, cancel);
        if (distribution.RowCount > 0)
        {
            keys.Add($"DISTRIBUTION · {string.Join(", ", distribution.Rows.Select(r => (string)r[0]!))}");
        }
        DatabaseRows organize = await DatabaseClient.ReadAsync(connection, "SELECT ATTNAME FROM _v_table_organize_column WHERE UPPER(COALESCE(SCHEMA,'ADMIN'))=UPPER(@schema) "
            + "AND UPPER(TABLENAME)=UPPER(@table) ORDER BY ORGSEQNO", [("@schema", table.Schema), ("@table", table.Name)], cancel);
        if (organize.RowCount > 0)
        {
            keys.Add($"ORGANIZE · {string.Join(", ", organize.Rows.Select(r => (string)r[0]!))}");
        }
        return new DatabaseSchema(table, columns, keys, indexes) { Triggers = triggers };
    }

    internal override (string, object?)[] CatalogParameters(DatabaseSource source) => [("@db", source.Database)];

    /// <summary>Its DB..TABLE resolves in the named database's DEFSCHEMA, which need not be the session's schema.</summary>
    internal override async Task<string?> DatabaseSchemaAsync(DbConnection connection, (string, object?)[] parameters, CancellationToken cancel)
    {
        DatabaseRows defaults = await DatabaseClient.ReadAsync(connection, "SELECT DEFSCHEMA FROM _v_database WHERE DATABASE=@db", parameters, cancel, limit: 1);
        return defaults.Rows is [[{ } defValue, ..], ..] && defValue is not DBNull ? DatabaseClient.Text(defValue) : null;
    }

    /// <summary>Its plan comes as a notice (its QUERY PLANTEXT), its reader holding no rows.</summary>
    internal override Task PlanningAsync(DbConnection connection, List<string> notices, CancellationToken cancel)
    {
        if (connection is NzConnection netezza)
        {
            netezza.NoticeReceived += (_, notice) => notices.Add(notice.Message);
        }
        return Task.CompletedTask;
    }

    internal override string PlanAsked(string statement) => $"EXPLAIN {statement}";

    public override bool SslOffered => true;

    /// <summary>The driver lets go of the server's certificate once it has checked it by a file, and macOS asks for it again
    /// (NetezzaTlsTests holds that it still does).</summary>
    public override Words? WhyNotSsl(SslSettings ssl) =>
        OperatingSystem.IsMacOS() && ssl is { Choice: SslChoice.VerifyAuthority or SslChoice.VerifyHost, Authority: not null } ? DatabaseWords.NetezzaFileOnMac : null;

    public override SslSettings SslOf(string connection)
    {
        JustyBase.NetezzaDriver.NzConnectionStringBuilder nz = new(connection);
        return new SslSettings(DatabaseSsl.Chosen(connection, nz.SslMode, Modes), DatabaseSsl.Named(nz.SslCertFilePath));
    }

    public override string WithSsl(string connection, SslSettings ssl, string? authority, string? certificate, string? key, string? keyPassword)
    {
        JustyBase.NetezzaDriver.NzConnectionStringBuilder nz = new(connection);
        DatabaseSsl.Mode(nz, "SslCertFilePath", ssl.Choice, authority, NzSslMode.Disable, NzSslMode.Require, NzSslMode.VerifyCA, NzSslMode.VerifyFull,
            static (JustyBase.NetezzaDriver.NzConnectionStringBuilder builder, NzSslMode mode) => builder.SslMode = mode,
            static (JustyBase.NetezzaDriver.NzConnectionStringBuilder builder, string file) => builder.SslCertFilePath = file);
        return nz.ConnectionString;
    }

    /// <summary>The choices Netezza's SSL modes stand for; Prefer among them is the driver's own.</summary>
    private static readonly (NzSslMode Mode, SslChoice Choice)[] Modes =
        [(NzSslMode.Disable, SslChoice.Off), (NzSslMode.Require, SslChoice.Required), (NzSslMode.VerifyCA, SslChoice.VerifyAuthority), (NzSslMode.VerifyFull, SslChoice.VerifyHost)];

    public override ConnectionFields FieldsOf(string connection)
    {
        NzConnectionStringBuilder nz = new(connection);
        return new ConnectionFields(nz.Host, nz.Port, nz.Database, nz.UserName, nz.Password);
    }

    public override string Written(string baseline, ConnectionFields typed, string? was) => new NzConnectionStringBuilder(baseline)
    {
        Host = typed.Host!.Trim(), Port = typed.Port ?? Port, Database = typed.Database!.Trim(), UserName = typed.User ?? string.Empty, Password = typed.Password ?? string.Empty,
    }.ConnectionString;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new NzConnectionStringBuilder(written).Database ?? string.Empty, new NzConnectionStringBuilder(written).Host ?? string.Empty).Shown;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.NetezzaAsync(connection, target, source.Database, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} varchar(100) NULL";

    internal override string ColumnDropped(string table, string own) => $"ALTER TABLE {table} DROP COLUMN {own} RESTRICT";

    public override string UsualSchema => "ADMIN";

    /// <summary>Its string names its port (5480) where no package names its driver, which PostgreSQL's could too.</summary>
    internal override int? Claims(FoundConnection found) =>
        found.Has("Host") && (found.Reads("Netezza") || int.TryParse(DatabaseKinds.Value(found.Value, "Port"), out int port) && port == 5480) ? 31 : null;
}
