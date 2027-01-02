using System.Data.Common;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class SnowflakeEngine
{
    public override (string Host, int Port) Endpoint(string connection) =>
        (DatabaseKinds.SnowflakeHost(connection), int.TryParse(DatabaseKinds.Value(connection, "port"), CultureInfo.InvariantCulture, out int told) ? told : Port);

    /// <summary>Any authenticator but a password's: a key's file, the browser's sign-in, a token.</summary>
    public override bool LendsLogin(string connection) =>
        DatabaseKinds.Value(connection, "authenticator") is { } way && !way.Equals("snowflake", StringComparison.OrdinalIgnoreCase);

    public override (string Host, int? Port) EndpointOfSource(string source) => DatabaseKinds.HttpEndpointOf(source);

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "db") ?? string.Empty;

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "db", database);

    internal override string TablesQuery =>
        "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema<>'INFORMATION_SCHEMA' ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SHOW TERSE DATABASES";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT schema_name FROM information_schema.schemata WHERE schema_name<>'INFORMATION_SCHEMA' ORDER BY 1",
            "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema<>'INFORMATION_SCHEMA' ORDER BY 1,2",
            "SELECT function_schema, function_name, 'function' FROM information_schema.functions UNION ALL SELECT procedure_schema, procedure_name, 'procedure' FROM information_schema.procedures ORDER BY 1,2");

    internal override string CatalogQuery =>
        "SELECT table_schema, table_name, column_name, data_type FROM information_schema.columns WHERE table_schema <> 'INFORMATION_SCHEMA' ORDER BY 1, 2, ordinal_position";

    internal override string OwnSchemaQuery =>
        "SELECT CURRENT_SCHEMA()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromSnowflake(Said(rows, 0, 0));

    internal override DbConnection Connect(SqlOpening opening) => new Snowflake.Data.Client.SnowflakeDbConnection { ConnectionString = opening.Whole };

    /// <summary>Its columns alone, as it enforces no key and holds no index.</summary>
    internal override Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel) =>
        DatabaseClient.AnalyticalSchemaAsync(connection, table, string.Empty, [], [], [], cancel);

    internal override string AsText(string column) => $"TO_VARCHAR({column})";

    /// <summary>SHOW TERSE DATABASES' name column.</summary>
    internal override int DatabaseColumn(string[] columns) => Math.Max(0, Array.FindIndex(columns, c => c.Equals("name", StringComparison.OrdinalIgnoreCase)));

    internal override string PlanAsked(string statement) => $"EXPLAIN USING JSON {statement}";

    public override ConnectionFields FieldsOf(string connection) => new(DatabaseKinds.Value(connection, "account"), Database: DatabaseKinds.Value(connection, "db"),
        User: DatabaseKinds.Value(connection, "user"), Password: DatabaseKinds.Value(connection, "password"));

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("account", typed.Host!.Trim()),
        ("db", typed.Database?.Trim() ?? string.Empty), ("user", typed.User ?? string.Empty), ("password", typed.Password ?? string.Empty));

    public override Words? WhyNotWritten(string? host, string? database) => string.IsNullOrWhiteSpace(host) ? DatabaseWords.EnterAccount : null;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(DatabaseKinds.Value(written, "db") ?? string.Empty, DatabaseKinds.Value(written, "account") ?? string.Empty).Shown;

    public override bool ReachedByAccount => true;

    public override Words HostLabel => DatabaseWords.AccountLabel;

    public override Words? HostPlaceholder => DatabaseWords.SnowflakePlaceholder;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.SnowflakeAsync(connection, target, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} varchar";

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} ALTER COLUMN {column} SET DATA TYPE {type}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind is DatabaseObjectKind.View or DatabaseObjectKind.Routine ? "OR REPLACE" : null;

    public override string? UsingDatabase(string database) => $"USE DATABASE {QuotedName(database)};\n";

    public override string UsualSchema => "PUBLIC";

    internal override int? Claims(FoundConnection found) => found.Has("account") ? 20 : null;
}
