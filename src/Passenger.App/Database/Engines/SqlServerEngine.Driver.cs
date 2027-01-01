using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class SqlServerEngine
{
    public override DbConnectionStringBuilder Builder(string connection) => new SqlConnectionStringBuilder(connection);

    public override (string Host, int Port) Endpoint(string connection)
    {
        string source = new SqlConnectionStringBuilder(connection).DataSource;
        string address = source.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) ? source[4..] : source;
        string[] parts = address.Split(',', 2);
        return (parts[0].Split('\\')[0].Trim(), parts.Length == 2 && int.TryParse(parts[1].Trim(), out int number) ? number : Port);
    }

    /// <summary>Two instances of one host are two servers, where no port says which.</summary>
    public override bool IsAt(string connection, string source) => base.IsAt(connection, source)
        && InstanceOf(new SqlConnectionStringBuilder(connection).DataSource).Equals(InstanceOf(source), StringComparison.OrdinalIgnoreCase);

    /// <summary>The instance an address names; empty for the host's own and for one that names a port, which is taken over it.</summary>
    private static string InstanceOf(string address) => !address.Contains(',') && address.Split('\\') is [_, var named, ..] ? named.Trim() : string.Empty;

    /// <summary>Its certificate still checked against the name of the server the tunnel reaches.</summary>
    public override string AtLoopback(string connection, int port, string host)
    {
        SqlConnectionStringBuilder sql = new(connection) { DataSource = string.Create(CultureInfo.InvariantCulture, $"127.0.0.1,{port}") };
        if (string.IsNullOrEmpty(sql.HostNameInCertificate))
        {
            sql.HostNameInCertificate = host;
        }
        return sql.ConnectionString;
    }

    public override (string Host, int? Port) EndpointOfSource(string source) =>
        Endpoint(new SqlConnectionStringBuilder { DataSource = source }.ConnectionString);

    public override string DatabaseOf(string connection) => new SqlConnectionStringBuilder(connection).InitialCatalog;

    public override string InDatabase(string connection, string database) => new SqlConnectionStringBuilder(connection) { InitialCatalog = database }.ConnectionString;

    internal override string TablesQuery =>
        "SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE='BASE TABLE' ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SELECT name FROM sys.databases WHERE HAS_DBACCESS(name)=1 ORDER BY name";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT s.name FROM sys.schemas s WHERE s.name NOT IN ('sys','INFORMATION_SCHEMA','guest') AND s.name NOT LIKE 'db\\_%' ESCAPE '\\' ORDER BY 1",
            "SELECT TABLE_SCHEMA, TABLE_NAME, TABLE_TYPE FROM INFORMATION_SCHEMA.TABLES ORDER BY 1,2",
            "SELECT ROUTINE_SCHEMA, ROUTINE_NAME, ROUTINE_TYPE FROM INFORMATION_SCHEMA.ROUTINES ORDER BY 1,2");

    internal override string CatalogQuery =>
        $"SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, {ColumnType} FROM INFORMATION_SCHEMA.COLUMNS ORDER BY 1, 2, ORDINAL_POSITION";

    /// <summary>Its driver keeps a connection open whose wait for an answer ran out (-2).</summary>
    internal override bool Answered(DbConnection connection, Exception failed) => base.Answered(connection, failed) && failed is not SqlException { Number: -2 };

    internal override string OwnSchemaQuery =>
        "SELECT SCHEMA_NAME()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromSqlServer(Said(rows, 0, 0));

    /// <summary>A date is sent as datetime2, which holds every one, where its driver sends the old datetime, rounded and none before 1753; only what is compared
    /// with an old one goes as that, as the two differ in the fraction they keep.</summary>
    internal override void Fit(DbParameter parameter, string type, bool compared)
    {
        if (parameter is not Microsoft.Data.SqlClient.SqlParameter given)
        {
            return;
        }
        given.ResetSqlDbType();
        if (compared && given.Value is string digits && Named(type).ToLowerInvariant() is "decimal" or "numeric")
        {
            given.Value = System.Data.SqlTypes.SqlDecimal.Parse(digits);
        }
        if (given.Value is DateTime && !(compared && Named(type).ToLowerInvariant() is "datetime" or "smalldatetime"))
        {
            given.SqlDbType = System.Data.SqlDbType.DateTime2;
        }
    }

    /// <summary>Asked of the server, as its driver counts the rows of triggers too; its answer is the last, after any rows a trigger gives.</summary>
    internal override async Task<int> ChangedAsync(DbCommand command, CancellationToken cancel)
    {
        command.CommandText += ";\nSELECT @@ROWCOUNT";
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancel);
        int changed = 0;
        do
        {
            while (await reader.ReadAsync(cancel))
            {
                changed = reader.FieldCount == 1 && reader.GetFieldType(0) == typeof(int) && !await reader.IsDBNullAsync(0, cancel) ? reader.GetInt32(0) : 0;
            }
        }
        while (await reader.NextResultAsync(cancel));
        return changed;
    }

    /// <summary>A connection, a read-only one asking for a read-only session, which an availability
    /// group's listener gives on a readable secondary that holds every change away (a server standing alone has none).</summary>
    internal override DbConnection Connect(SqlOpening opening)
    {
        SqlConnectionStringBuilder sql = new(opening.Whole) { Pooling = false };
        if (opening.ReadOnly)
        {
            sql.ApplicationIntent = ApplicationIntent.ReadOnly;
        }
        return new SqlConnection(sql.ConnectionString);
    }

    /// <summary>One signed in to by Microsoft Entra ID opened with its token.</summary>
    internal override Task OpenAsync(DbConnection connection, DatabaseSource source, CancellationToken cancel) =>
        connection is SqlConnection sql && source.SignIn is { Kind: CloudSignInKind.AzureEntra } entra ? SqlEntra.OpenAsync(sql, entra, cancel) : connection.OpenAsync(cancel);

    internal override Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel) =>
        DatabaseClient.InformationSchemaAsync(connection, source, table, cancel);

    /// <summary>A column's type as Show DDL writes it (<see cref="DatabaseDdl.SqlServerType"/>).</summary>
    internal override string ColumnType => $"(SELECT {DatabaseDdl.SqlServerType("c")} FROM sys.columns c WHERE c.object_id=OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)) AND c.name=COLUMN_NAME)";

    internal override string GeneratedColumn => "CASE WHEN COLUMNPROPERTY(OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)), COLUMN_NAME, 'IsComputed')=1 OR COLUMNPROPERTY(OBJECT_ID(QUOTENAME(TABLE_SCHEMA)+'.'+QUOTENAME(TABLE_NAME)), COLUMN_NAME, 'IsIdentity')=1 THEN 1 ELSE 0 END";

    /// <summary>A vector's column written with its dimensions (<see cref="DatabaseDdl.SqlServerVectorsAsync"/>).</summary>
    internal override Task<Dictionary<(string Table, string Column), string>> ColumnTypesAsync(DbConnection connection, IEnumerable<string> types, string schema, string? table,
        CancellationToken cancel) => DatabaseDdl.SqlServerVectorsAsync(connection, types, schema, table, cancel);

    internal override string? IndexesQuery => "SELECT i.name, c.name FROM sys.indexes i JOIN sys.index_columns ic ON i.object_id=ic.object_id AND i.index_id=ic.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id JOIN sys.tables t ON t.object_id=i.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id WHERE s.name=@schema AND t.name=@table ORDER BY i.name,ic.key_ordinal";

    internal override string? TriggersQuery => "SELECT tr.name, CASE WHEN tr.is_instead_of_trigger=1 THEN 'instead of ' ELSE 'after ' END + LOWER(STRING_AGG(te.type_desc, ', ')) FROM sys.triggers tr "
        + "JOIN sys.trigger_events te ON te.object_id=tr.object_id JOIN sys.objects t ON t.object_id=tr.parent_id JOIN sys.schemas s ON s.schema_id=t.schema_id "
        + "WHERE s.name=@schema AND t.name=@table GROUP BY tr.name, tr.is_instead_of_trigger ORDER BY 1";

    /// <summary>Asked of a session that only plans.</summary>
    internal override async Task PlanningAsync(DbConnection connection, List<string> notices, CancellationToken cancel)
    {
        await using DbCommand planning = connection.CreateCommand();
        planning.CommandText = "SET SHOWPLAN_XML ON";
        await planning.ExecuteNonQueryAsync(cancel);
    }

    internal override string Paging => " OFFSET @offset ROWS FETCH NEXT @take ROWS ONLY";

    internal override string CountAll => "COUNT_BIG(*)";

    internal override string AsText(string column) => $"CONVERT(nvarchar(max), {column})";

    internal override string Locked(string table, string where) => $"SELECT * FROM {table} WITH (UPDLOCK, HOLDLOCK) WHERE {where}";

    internal override string PlanAsked(string statement) => statement;

    public override bool SslOffered => true;

    /// <summary>Its driver always verifies the host's name.</summary>
    public override bool VerifiesNameAtAuthority => true;

    /// <summary>Windows' login, or an Entra ID one its driver finds on the machine or asks for.</summary>
    public override bool LendsLogin(string connection) =>
        new SqlConnectionStringBuilder(connection) is var sql && (sql.IntegratedSecurity || sql.Authentication is not (SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword));

    /// <summary>Its driver by itself encrypts and verifies, but where the string takes any certificate.</summary>
    public override SslChoice SslHeld(string connection) => SslOf(connection).Choice is var choice && choice != SslChoice.Driver ? choice
        : new SqlConnectionStringBuilder(connection).TrustServerCertificate ? SslChoice.Required : SslChoice.VerifyAuthority;

    public override SslSettings SslOf(string connection)
    {
        SqlConnectionStringBuilder sql = new(connection);
        SslChoice sqlChoice = !DatabaseSsl.Has(connection, "encrypt") ? SslChoice.Driver
            : sql.Encrypt == SqlConnectionEncryptOption.Optional ? SslChoice.Off
            : sql.TrustServerCertificate ? SslChoice.Required
            : sql.Encrypt == SqlConnectionEncryptOption.Strict ? SslChoice.VerifyHost : SslChoice.VerifyAuthority;
        return new SslSettings(sqlChoice, DatabaseSsl.Named(sql.ServerCertificate));
    }

    public override string WithSsl(string connection, SslSettings ssl, string? authority, string? certificate, string? key, string? keyPassword)
    {
        SqlConnectionStringBuilder sql = new(connection);
        sql.Remove("Encrypt");
        sql.Remove("TrustServerCertificate");
        sql.Remove("ServerCertificate");
        if (ssl.Choice != SslChoice.Driver)
        {
            sql.Encrypt = ssl.Choice switch
            {
                SslChoice.Off => SqlConnectionEncryptOption.Optional,
                SslChoice.VerifyHost => SqlConnectionEncryptOption.Strict,
                _ => SqlConnectionEncryptOption.Mandatory,
            };
            sql.TrustServerCertificate = ssl.Choice == SslChoice.Required;
            if (authority is not null && ssl.Choice is SslChoice.VerifyAuthority or SslChoice.VerifyHost)
            {
                sql.ServerCertificate = authority;
            }
        }
        return sql.ConnectionString;
    }

    public override string HeldToSsl(string connection, bool verified, CloudHost host)
    {
        SqlConnectionStringBuilder sql = new(connection);
        // No system knows RDS's authority, so encryption the string turns off is turned on with nothing verified.
        sql.TrustServerCertificate = !verified && (sql.TrustServerCertificate || host == CloudHost.Rds && sql.Encrypt == SqlConnectionEncryptOption.Optional);
        sql.Encrypt = sql.Encrypt == SqlConnectionEncryptOption.Strict ? SqlConnectionEncryptOption.Strict : SqlConnectionEncryptOption.Mandatory;
        if (verified)
        {
            sql.Remove("Host Name In Certificate");
        }
        return sql.ConnectionString;
    }

    /// <summary>Entra ID and a secret: RDS for SQL Server takes no IAM authentication.</summary>
    public override bool SignsIn(CloudSignInKind sign) => sign != CloudSignInKind.AwsIam;

    public override bool EntraIsAzureSql => true;

    public override ConnectionFields FieldsOf(string connection)
    {
        SqlConnectionStringBuilder sql = new(connection);
        string[] address = sql.DataSource.Split(',', 2);
        return new ConnectionFields(address[0], address.Length == 2 && int.TryParse(address[1], out int number) ? number : 1433, sql.InitialCatalog, sql.UserID, sql.Password,
            Integrated: sql.IntegratedSecurity);
    }

    public override string Written(string baseline, ConnectionFields typed, string? was) => new SqlConnectionStringBuilder(baseline)
    {
        DataSource = Address(typed.Host!.Trim(), typed.Port ?? Port, was), InitialCatalog = typed.Database!.Trim(), IntegratedSecurity = typed.Integrated == true,
        UserID = typed.Integrated == true ? string.Empty : typed.User ?? string.Empty, Password = typed.Integrated == true ? string.Empty : typed.Password ?? string.Empty,
    }.ConnectionString;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new SqlConnectionStringBuilder(written).InitialCatalog ?? string.Empty, new SqlConnectionStringBuilder(written).DataSource ?? string.Empty).Shown;

    public override string AtHost(string host, int port, string? was) => DatabaseKinds.With(string.Empty, "Data Source", Address(host, port, was));

    /// <summary>A data source of a host and port, the one the string was opened on kept as written where it names the same
    /// server at the usual port. A named instance (<c>SHOP\SQLEXPRESS</c>) is found by its name, which a port written after it takes the place of,
    /// so the usual one is left out there.</summary>
    private static string Address(string written, int number, string? was)
    {
        if (was is not null)
        {
            string original = new SqlConnectionStringBuilder(was).DataSource;
            if (!original.Contains(',', StringComparison.Ordinal) && original == written && number == 1433 || original == string.Create(CultureInfo.InvariantCulture, $"{written},{number}"))
            {
                return original;
            }
        }
        if (number == 1433 && InstanceOf(written).Length > 0)
        {
            return written;
        }
        return string.Create(CultureInfo.InvariantCulture, $"{written},{number}");
    }

    public override bool PinsServerCertificate => true;

    public override bool TakesIntegratedSecurity => true;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.SqlServerAsync(connection, target, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD {column} nvarchar(100) NULL";

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} ALTER COLUMN {column} {type}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind is DatabaseObjectKind.View or DatabaseObjectKind.Routine or DatabaseObjectKind.Trigger ? "OR ALTER" : null;

    /// <summary>Its catalog's reads of a schema's shape, for Compare Schemas.</summary>
    internal override ShapeReads? Shapes { get; } = new(
        $"SELECT t.name, c.name, {DatabaseDdl.SqlServerType("c")}, "
            + "c.is_nullable, dc.definition, dc.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.columns c ON c.object_id=t.object_id "
            + "LEFT JOIN sys.default_constraints dc ON dc.object_id=c.default_object_id "
            + "WHERE s.name=@schema ORDER BY t.name, c.column_id",
        "SELECT t.name, kc.name, 'p', STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal), NULL, NULL, NULL FROM sys.key_constraints kc "
            + "JOIN sys.tables t ON t.object_id=kc.parent_object_id JOIN sys.schemas s ON s.schema_id=t.schema_id "
            + "JOIN sys.index_columns ic ON ic.object_id=kc.parent_object_id AND ic.index_id=kc.unique_index_id "
            + "JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE kc.type='PK' AND s.name=@schema GROUP BY t.name, kc.name "
            + "UNION ALL SELECT t.name, fk.name, 'f', STRING_AGG(pc.name, ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id), MAX(rt.name), "
            + "STRING_AGG(rc.name, ',') WITHIN GROUP (ORDER BY fkc.constraint_column_id), MAX(rs.name) FROM sys.foreign_keys fk JOIN sys.tables t ON t.object_id=fk.parent_object_id "
            + "JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id=fk.object_id "
            + "JOIN sys.columns pc ON pc.object_id=fkc.parent_object_id AND pc.column_id=fkc.parent_column_id JOIN sys.tables rt ON rt.object_id=fkc.referenced_object_id "
            + "JOIN sys.schemas rs ON rs.schema_id=rt.schema_id "
            + "JOIN sys.columns rc ON rc.object_id=fkc.referenced_object_id AND rc.column_id=fkc.referenced_column_id WHERE s.name=@schema GROUP BY t.name, fk.name ORDER BY 1, 2",
        "SELECT t.name, i.name, i.is_unique, STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal), "
            + "CONCAT_WS(' ', (SELECT 'INCLUDE (' + STRING_AGG(QUOTENAME(ci.name), ', ') WITHIN GROUP (ORDER BY ii.index_column_id) + ')' FROM sys.index_columns ii "
            + "JOIN sys.columns ci ON ci.object_id=ii.object_id AND ci.column_id=ii.column_id WHERE ii.object_id=i.object_id AND ii.index_id=i.index_id AND ii.is_included_column=1), "
            + "MAX(CASE WHEN i.has_filter=1 THEN 'WHERE ' + i.filter_definition END)) FROM sys.indexes i "
            + "JOIN sys.tables t ON t.object_id=i.object_id JOIN sys.schemas s ON s.schema_id=t.schema_id "
            + "JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id AND ic.is_included_column=0 "
            + "JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id "
            + "WHERE s.name=@schema AND i.is_primary_key=0 AND i.is_unique_constraint=0 AND i.type>0 "
            + "GROUP BY t.name, i.name, i.is_unique, i.object_id, i.index_id ORDER BY 1, 2",
        "SELECT v.name, m.definition FROM sys.views v JOIN sys.schemas s ON s.schema_id=v.schema_id JOIN sys.sql_modules m ON m.object_id=v.object_id "
            + "WHERE s.name=@schema ORDER BY 1",
        Triggers: "SELECT tr.name, t.name, m.definition FROM sys.triggers tr JOIN sys.tables t ON t.object_id=tr.parent_id "
            + "JOIN sys.schemas s ON s.schema_id=t.schema_id JOIN sys.sql_modules m ON m.object_id=tr.object_id WHERE s.name=@schema ORDER BY 2, 1",
        Routines: "SELECT o.name, CASE o.type WHEN 'P' THEN 'PROCEDURE' ELSE 'FUNCTION' END, m.definition FROM sys.objects o "
            + "JOIN sys.schemas s ON s.schema_id=o.schema_id JOIN sys.sql_modules m ON m.object_id=o.object_id WHERE s.name=@schema AND o.type IN ('P','FN','IF','TF') ORDER BY 1",
        Sequences: "SELECT q.name, TYPE_NAME(q.user_type_id), CAST(q.start_value AS varchar(40)), CAST(q.increment AS varchar(40)), "
            + "CAST(q.minimum_value AS varchar(40)), CAST(q.maximum_value AS varchar(40)), q.is_cycling FROM sys.sequences q "
            + "JOIN sys.schemas s ON s.schema_id=q.schema_id WHERE s.name=@schema ORDER BY 1");

    public override string? UsingDatabase(string database) => $"USE {QuotedName(database)}\nGO\n";

    public override bool PicksDatabase => true;

    public override string UsualSchema => "dbo";

    /// <summary>Its data source and its failover partner.</summary>
    public override IReadOnlyList<string>? ServersNamed(string connection)
    {
        SqlConnectionStringBuilder sql = new(connection);
        return [sql.DataSource, sql.FailoverPartner];
    }

    /// <summary>A Server key, else a data source with SQL Server's own keys or its client's package.</summary>
    internal override int? Claims(FoundConnection found) => found.Has("Server") ? 41
        : found.NamesFile && (found.Has("Initial Catalog", "Integrated Security", "Trusted_Connection") || found.Reads("SqlClient") || found.Reads("SqlServer")) ? 50 : null;
}
