using System.Data.Common;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class ClickHouseEngine
{
    public override (string Host, int Port) Endpoint(string connection) =>
        (DatabaseKinds.Value(connection, "Host", "Server") ?? "localhost", int.TryParse(DatabaseKinds.Value(connection, "Port"), CultureInfo.InvariantCulture, out int given) ? given : Port);

    public override string AtLoopback(string connection, int port, string host) =>
        DatabaseKinds.With(DatabaseKinds.With(connection, "Host", "127.0.0.1"), "Port", port.ToString(CultureInfo.InvariantCulture));

    public override (string Host, int? Port) EndpointOfSource(string source) => DatabaseKinds.HttpEndpointOf(source);

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "Database") ?? "default";

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Database", database);

    internal override string TablesQuery =>
        "SELECT database, name FROM system.tables WHERE database=currentDatabase() AND engine NOT LIKE '%View' ORDER BY name";

    internal override string DatabasesQuery =>
        "SELECT name FROM system.databases WHERE name NOT IN ('system','information_schema','INFORMATION_SCHEMA') ORDER BY name";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT currentDatabase()",
            "SELECT database, name, engine FROM system.tables WHERE database=currentDatabase() ORDER BY name",
            "SELECT currentDatabase(), name, 'function' FROM system.functions WHERE origin='SQLUserDefined' ORDER BY name");

    internal override string CatalogQuery =>
        "SELECT database, table, name, type FROM system.columns WHERE database = currentDatabase() ORDER BY 1, 2, position";

    internal override string OwnSchemaQuery =>
        "SELECT currentDatabase()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromPostgres(string.Join('\n', Enumerable.Range(0, rows.RowCount).Select(r => Said(rows, r, 0))));

    internal override DbConnection Connect(SqlOpening opening)
    {
        ClickHouse.Driver.ADO.ClickHouseConnection connection = new(opening.Whole);
        if (opening.ReadOnly)
        {
            // 2 refuses every change of data or schema and still takes the settings a query sends.
            connection.CustomSettings["readonly"] = 2;
        }
        return connection;
    }

    /// <summary>Its keys its primary, sorting and partition keys, its indexes the ones that skip data.</summary>
    internal override async Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel)
    {
        (string, object?)[] parameters = [("@schema", table.Schema), ("@table", table.Name)];
        List<string> keys = [];
        DatabaseRows info = await DatabaseClient.ReadAsync(connection, "SELECT name, type, is_in_primary_key, default_kind FROM system.columns WHERE database=@schema AND table=@table ORDER BY position", parameters, cancel);
        List<DatabaseColumn> columns = [.. info.Rows.Select(r => new DatabaseColumn(Text(r[0]), Text(r[1]), Text(r[1]).StartsWith("Nullable(", StringComparison.Ordinal),
            Convert.ToInt32(r[2], CultureInfo.InvariantCulture) != 0, Text(r[3]) is "MATERIALIZED" or "ALIAS"))];
        DatabaseRows told = await DatabaseClient.ReadAsync(connection, "SELECT primary_key, sorting_key, partition_key FROM system.tables WHERE database=@schema AND name=@table", parameters, cancel);
        foreach (object?[] row in told.Rows)
        {
            keys.AddRange(new[] { ("PRIMARY KEY", Text(row[0])), ("ORDER BY", Text(row[1])), ("PARTITION BY", Text(row[2])) }.Where(k => k.Item2.Length > 0).Select(k => $"{k.Item1} · {k.Item2}"));
        }
        DatabaseRows skipping = await DatabaseClient.ReadAsync(connection, "SELECT name, type, expr FROM system.data_skipping_indices WHERE database=@schema AND table=@table ORDER BY name", parameters, cancel);
        return new DatabaseSchema(table, columns, keys, [.. skipping.Rows.Select(r => new DatabasePart(Text(r[0]), $"{Text(r[0])} · {Text(r[1])} · {Text(r[2])}"))]);

        static string Text(object? value) => DatabaseClient.Text(value);
    }

    internal override string AsText(string column) => $"toString({column})";

    internal override string PlanAsked(string statement) => $"EXPLAIN json = 1, description = 1 {statement}";

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("Host", typed.Host!.Trim()),
        ("Port", (typed.Port ?? Port).ToString(CultureInfo.InvariantCulture)), ("Database", typed.Database!.Trim()), ("Username", typed.User ?? string.Empty),
        ("Password", typed.Password ?? string.Empty));

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(DatabaseKinds.Value(written, "Database") ?? Words.Verbatim("default"), Endpoint(written).Host).Shown;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.ClickHouseAsync(connection, target, cancel);

    internal override string ColumnAdded(string table, string column) => $"ALTER TABLE {table} ADD COLUMN {column} Nullable(String)";

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} MODIFY COLUMN {column} {type}";

    internal override string IndexDropped(string name, string own, string table) => $"ALTER TABLE {table} DROP INDEX {own}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind is DatabaseObjectKind.View or DatabaseObjectKind.Routine ? "OR REPLACE" : null;

    public override string? UsingDatabase(string database) => $"USE {QuotedName(database)};\n";

    public override string? SchemaOf(string database) => database;

    internal override int? Claims(FoundConnection found) => found.Has("Host") && found.Reads("ClickHouse") ? 30 : null;
}
