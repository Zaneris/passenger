using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using MySqlConnector;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class MySqlEngine
{
    public override DbConnectionStringBuilder Builder(string connection) => new MySqlConnectionStringBuilder(connection);

    public override (string Host, int Port) Endpoint(string connection)
    {
        MySqlConnectionStringBuilder my = new(connection);
        return (my.Server, (int)my.Port);
    }

    /// <summary>A server may ask any client for Windows' or Kerberos' login.</summary>
    public override bool LendsLogin(string connection) => true;

    public override string AtLoopback(string connection, int port, string host) =>
        new MySqlConnectionStringBuilder(connection) { Server = "127.0.0.1", Port = (uint)port }.ConnectionString;

    public override string DatabaseOf(string connection) => new MySqlConnectionStringBuilder(connection).Database;

    public override string InDatabase(string connection, string database) => new MySqlConnectionStringBuilder(connection) { Database = database }.ConnectionString;

    internal override string TablesQuery =>
        "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema=DATABASE() ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SELECT schema_name FROM information_schema.schemata WHERE schema_name NOT IN ('information_schema','performance_schema','mysql','sys') ORDER BY 1";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT DATABASE()",
            "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema=DATABASE() ORDER BY 1,2",
            "SELECT routine_schema, routine_name, routine_type FROM information_schema.routines WHERE routine_schema=DATABASE() ORDER BY 1,2");

    internal override string CatalogQuery =>
        $"SELECT table_schema, table_name, column_name, {ColumnType} FROM information_schema.columns WHERE table_schema = DATABASE() ORDER BY 1, 2, ordinal_position";

    internal override string Compared(string parameter, string type) => Named(type).ToLowerInvariant() switch
    {
        "decimal" => $"CAST({parameter} AS {type})",
        "float" => $"CAST({parameter} AS FLOAT)",
        _ => parameter,
    };

    /// <summary>A float is written with six digits of it, and a tinyint(1) read as true or false.</summary>
    internal override bool TellsApart(string type) => Named(type).ToLowerInvariant() != "float" && !type.Equals("tinyint(1)", StringComparison.OrdinalIgnoreCase);

    internal override string OwnSchemaQuery =>
        "SELECT DATABASE()";

    /// <summary>Its server tells a driver of a USE only while session_track_schema is on, which the person may turn off, and an older one never does.</summary>
    public override string? StandingQuery => OwnSchemaQuery;

    /// <summary>Its server has the driver told of each USE from here on, where it can (session_track_schema), and keeps names in lowercase or compares them
    /// so unless lower_case_table_names is 0. One that refuses a question, as what speaks MySQL's protocol without being MySQL may, tells of none.</summary>
    internal override async Task<(bool ToldOfUse, StringComparison Names)> SessionOpenedAsync(DbConnection connection, CancellationToken cancel)
    {
        bool told = false;
        StringComparison names = StringComparison.Ordinal;
        try
        {
            DatabaseRows kept = await DatabaseClient.ReadAsync(connection,
                "SHOW SESSION VARIABLES WHERE Variable_name IN ('lower_case_table_names','session_track_schema')", [], cancel, limit: 2);
            names = Of(kept, "lower_case_table_names") is null or "0" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            string? tracks = Of(kept, "session_track_schema");
            if (tracks == "OFF")
            {
                await using DbCommand command = connection.CreateCommand();
                command.CommandText = "SET SESSION session_track_schema = ON";
                await command.ExecuteNonQueryAsync(cancel);
            }
            told = tracks is not null;
        }
        catch (DbException refused) when (connection.State == System.Data.ConnectionState.Open)
        {
            IdeLog.Write(IdeLog.Ide, $"Database: a console's server doesn't say how it tells of a USE, so it is asked after each: {refused.Message}");
        }
        return (told, names);

        static string? Of(DatabaseRows kept, string name) => kept.Rows.Where(r => DatabaseClient.Text(r[0]) == name).Select(r => DatabaseClient.Text(r[1])).FirstOrDefault();
    }

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromMySql(Said(rows, 0, 0));

    /// <summary>A MySQL connection, its console's SET @a and SELECT @a the session's own variables, its parameters bound by
    /// name over them, its server given no file of this machine's whatever the string says (LOAD DATA LOCAL); its certificate
    /// verified here where a file names its authority, against that and the server's own name, and with none, against the
    /// system's, through a tunnel, whose address the driver would check, and for a cloud's sign-in, which waits for no later
    /// check of the driver's.</summary>
    internal override DbConnection Connect(SqlOpening opening)
    {
        (string? through, bool held) = (opening.Through, opening.Held);
        MySqlConnectionStringBuilder my = new(opening.Whole) { Pooling = false, AllowUserVariables = true, AllowLoadLocalInfile = false };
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
        bool verified = my.SslMode is MySqlSslMode.VerifyCA or MySqlSslMode.VerifyFull && (held || through is not null || !string.IsNullOrEmpty(my.SslCa));
        X509Certificate2Collection? authorities = verified && !string.IsNullOrEmpty(my.SslCa) ? DatabaseSsl.Authorities(my.SslCa) : null;
        bool named = my.SslMode == MySqlSslMode.VerifyFull;
        bool revoked = named && !held && through is null && !my.SkipCertificateRevocationCheck;
        if (verified)
        {
            my.SslMode = MySqlSslMode.Required;
            my.SslCa = string.Empty;
            my.DeferCertificateValidation = false;
        }
        MySqlConnection connection = new(my.ConnectionString);
        if (verified)
        {
            connection.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                DatabaseSsl.Verified(certificate, chain, errors, named ? DatabaseSsl.Asked(sender, through) : null, authorities, revoked);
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

    /// <summary>A read-only connection's session's transactions read-only.</summary>
    internal override async Task OpenedAsync(DbConnection connection, SqlOpening opening, CancellationToken cancel)
    {
        if (opening.ReadOnly)
        {
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = "SET SESSION TRANSACTION READ ONLY";
            await command.ExecuteNonQueryAsync(cancel);
        }
    }

    internal override bool HasSqlModes => true;

    internal override Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel) =>
        DatabaseClient.InformationSchemaAsync(connection, source, table, cancel);

    /// <summary>Its column_type: varchar(40), enum('a','b').</summary>
    internal override string ColumnType => "column_type";

    internal override string GeneratedColumn => "CASE WHEN extra LIKE '%GENERATED%' OR extra LIKE '%auto_increment%' THEN 1 ELSE 0 END";

    internal override string? IndexesQuery => "SELECT index_name, column_name FROM information_schema.statistics WHERE table_schema=@schema AND table_name=@table ORDER BY index_name,seq_in_index";

    internal override string? TriggersQuery => "SELECT trigger_name, lower(concat(action_timing, ' ', event_manipulation)) FROM information_schema.triggers "
        + "WHERE event_object_schema=@schema AND event_object_table=@table ORDER BY 1";

    internal override string AsText(string column) => $"CAST({column} AS CHAR)";

    internal override string InsertDefaults(string table) => $"INSERT INTO {table} () VALUES ()";

    internal override string Locked(string table, string where) => $"SELECT * FROM {table} WHERE {where} FOR UPDATE";

    internal override string PlanAsked(string statement) => $"EXPLAIN FORMAT=JSON {statement}";

    public override bool SslOffered => true;

    public override bool TakesClientCertificate => true;

    public override SslSettings SslOf(string connection)
    {
        MySqlConnectionStringBuilder my = new(connection);
        return new SslSettings(DatabaseSsl.Chosen(connection, my.SslMode, Modes), DatabaseSsl.Named(my.SslCa), DatabaseSsl.Named(my.SslCert), DatabaseSsl.Named(my.SslKey));
    }

    public override string WithSsl(string connection, SslSettings ssl, string? authority, string? certificate, string? key, string? keyPassword)
    {
        MySqlConnectionStringBuilder my = new(connection);
        my.Remove("SslCert");
        my.Remove("SslKey");
        DatabaseSsl.Mode(my, "SslCa", ssl.Choice, authority, MySqlSslMode.None, MySqlSslMode.Required, MySqlSslMode.VerifyCA, MySqlSslMode.VerifyFull,
            static (MySqlConnectionStringBuilder builder, MySqlSslMode mode) => builder.SslMode = mode,
            static (MySqlConnectionStringBuilder builder, string file) => builder.SslCa = file);
        if (certificate is not null)
        {
            my.SslCert = certificate;
            my.SslKey = key ?? string.Empty;
        }
        if (certificate is null)
        {
            my.Remove("CertificatePassword");
        }
        else if (keyPassword is { Length: > 0 })
        {
            my.CertificatePassword = keyPassword;
        }
        return my.ConnectionString;
    }

    public override string HeldToSsl(string connection, bool verified, CloudHost host)
    {
        MySqlConnectionStringBuilder my = new(connection);
        my.SslMode = verified ? MySqlSslMode.VerifyFull : my.SslMode is MySqlSslMode.VerifyCA or MySqlSslMode.VerifyFull ? my.SslMode : MySqlSslMode.Required;
        return my.ConnectionString;
    }

    /// <summary>The choices MySQL's SSL modes stand for; any other is the driver's own.</summary>
    private static readonly (MySqlSslMode Mode, SslChoice Choice)[] Modes =
        [(MySqlSslMode.None, SslChoice.Off), (MySqlSslMode.Required, SslChoice.Required), (MySqlSslMode.VerifyCA, SslChoice.VerifyAuthority), (MySqlSslMode.VerifyFull, SslChoice.VerifyHost)];

    /// <summary>IAM authentication, a secret, and Entra ID.</summary>
    public override bool SignsIn(CloudSignInKind sign) => true;

    public override ConnectionFields FieldsOf(string connection)
    {
        MySqlConnectionStringBuilder mysql = new(connection);
        return new ConnectionFields(mysql.Server, (int)mysql.Port, mysql.Database, mysql.UserID, mysql.Password);
    }

    public override string Written(string baseline, ConnectionFields typed, string? was) => new MySqlConnectionStringBuilder(baseline)
    {
        Server = typed.Host!.Trim(), Port = (uint)(typed.Port ?? Port), Database = typed.Database!.Trim(), UserID = typed.User ?? string.Empty, Password = typed.Password ?? string.Empty,
    }.ConnectionString;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new MySqlConnectionStringBuilder(written).Database ?? string.Empty, new MySqlConnectionStringBuilder(written).Server ?? string.Empty).Shown;

    public override string AtHost(string host, int port, string? was) =>
        DatabaseKinds.With(DatabaseKinds.With(string.Empty, "Server", host), "Port", port.ToString(CultureInfo.InvariantCulture));

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.MySqlAsync(connection, target, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} varchar(100) NULL";

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} MODIFY COLUMN {column} {type}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind == DatabaseObjectKind.View ? "OR REPLACE" : null;

    /// <summary>Its catalog's reads of a schema's shape, for Compare Schemas.</summary>
    internal override ShapeReads? Shapes { get; } = new(
        "SELECT c.TABLE_NAME, c.COLUMN_NAME, c.COLUMN_TYPE, c.IS_NULLABLE='YES', c.COLUMN_DEFAULT FROM information_schema.COLUMNS c "
            + "JOIN information_schema.TABLES t ON t.TABLE_SCHEMA=c.TABLE_SCHEMA AND t.TABLE_NAME=c.TABLE_NAME AND t.TABLE_TYPE='BASE TABLE' "
            + "WHERE c.TABLE_SCHEMA=@schema ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION",
        "SELECT k.TABLE_NAME, k.CONSTRAINT_NAME, CASE t.CONSTRAINT_TYPE WHEN 'PRIMARY KEY' THEN 'p' ELSE 'f' END, "
            + "GROUP_CONCAT(k.COLUMN_NAME ORDER BY k.ORDINAL_POSITION), MAX(k.REFERENCED_TABLE_NAME), GROUP_CONCAT(k.REFERENCED_COLUMN_NAME ORDER BY k.ORDINAL_POSITION), "
            + "MAX(k.REFERENCED_TABLE_SCHEMA) "
            + "FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.TABLE_CONSTRAINTS t ON t.CONSTRAINT_SCHEMA=k.CONSTRAINT_SCHEMA "
            + "AND t.TABLE_NAME=k.TABLE_NAME AND t.CONSTRAINT_NAME=k.CONSTRAINT_NAME WHERE k.TABLE_SCHEMA=@schema AND t.CONSTRAINT_TYPE IN ('PRIMARY KEY','FOREIGN KEY') "
            + "GROUP BY k.TABLE_NAME, k.CONSTRAINT_NAME, t.CONSTRAINT_TYPE ORDER BY 1, 2",
        "SELECT s.TABLE_NAME, s.INDEX_NAME, MAX(s.NON_UNIQUE)=0, GROUP_CONCAT(s.COLUMN_NAME ORDER BY s.SEQ_IN_INDEX) FROM information_schema.STATISTICS s "
            + "WHERE s.TABLE_SCHEMA=@schema AND s.INDEX_NAME<>'PRIMARY' AND NOT EXISTS (SELECT 1 FROM information_schema.TABLE_CONSTRAINTS t "
            + "WHERE t.CONSTRAINT_SCHEMA=s.TABLE_SCHEMA AND t.TABLE_NAME=s.TABLE_NAME AND t.CONSTRAINT_NAME=s.INDEX_NAME) GROUP BY s.TABLE_NAME, s.INDEX_NAME ORDER BY 1, 2",
        "SELECT TABLE_NAME, VIEW_DEFINITION FROM information_schema.VIEWS WHERE TABLE_SCHEMA=@schema ORDER BY 1",
        Triggers: "SELECT TRIGGER_NAME, EVENT_OBJECT_TABLE, CONCAT(ACTION_TIMING, ' ', EVENT_MANIPULATION, ' FOR EACH ROW ', ACTION_STATEMENT) "
            + "FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=@schema ORDER BY 2, 1");

    /// <summary>MySQL's from 8.0.13, whose key parts may be expressions; MariaDB's as they are.</summary>
    internal override async Task<string> ShapeIndexesAsync(DbConnection connection, string indexes, CancellationToken cancel) =>
        await SchemaReads.ReadsExpressionsAsync(connection, cancel) ? SchemaReads.MySqlExpressionIndexes : indexes;

    internal override Task<IReadOnlyList<RoutineShape>> ShapeRoutinesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel) =>
        SchemaReads.MySqlRoutinesAsync(connection, schema, named, cancel);

    internal override Task<IReadOnlyList<SequenceShape>> ShapeSequencesAsync(DbConnection connection, string schema, (string, object?)[] named, CancellationToken cancel) =>
        SchemaReads.MySqlSequencesAsync(connection, schema, named, cancel);

    /// <summary>Its tables named past the schema's name, which writes it before each.</summary>
    internal override string ShapeView(string definition, string schema) => definition.Replace(QuotedName(schema) + ".", string.Empty, StringComparison.Ordinal);

    /// <summary>MariaDB writes none as NULL.</summary>
    internal override bool WritesNoDefaultAsNull => true;

    public override string? UsingDatabase(string database) => $"USE {QuotedName(database)};\n";

    public override bool PicksDatabase => true;

    public override string? SchemaOf(string database) => database;

    internal override int? Claims(FoundConnection found) => found.Has("Server") && (found.Has("Port") || found.Reads("MySql")) ? 40 : null;
}
