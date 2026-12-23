using System.Data.Common;
using System.Globalization;
using Npgsql;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class RedshiftEngine
{
    internal override string TablesQuery =>
        $"SELECT table_schema, table_name FROM svv_tables WHERE table_type='BASE TABLE' AND {RedshiftOwn("table_schema")} ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY 1";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            $"SELECT nspname FROM pg_namespace WHERE {RedshiftOwn("nspname")} ORDER BY 1",
            $"SELECT table_schema, table_name, table_type FROM svv_tables WHERE {RedshiftOwn("table_schema")} ORDER BY 1,2",
            $"SELECT n.nspname, p.proname, 'FUNCTION' FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace WHERE {RedshiftOwn("n.nspname")} ORDER BY 1,2");

    internal override string CatalogQuery =>
        $"SELECT table_schema, table_name, column_name, data_type FROM svv_columns WHERE {RedshiftOwn("table_schema")} ORDER BY 1, 2, ordinal_position";

    internal override string OwnSchemaQuery =>
        "SELECT current_schema()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromText([.. Enumerable.Range(0, rows.RowCount).Select(r => Said(rows, r, 0))]);

    /// <summary>A condition keeping a Redshift schema's name to the database's own, none of its catalog's or the system's.</summary>
    private static string RedshiftOwn(string schema) =>
        $"{schema} NOT IN ('pg_catalog','information_schema','pg_internal','pg_automv','catalog_history') AND {schema} NOT LIKE 'pg\\_%'";

    /// <summary>A Redshift connection as Npgsql reaches Redshift: none of PostgreSQL's types read from its catalog, which holds
    /// none of them; its data source, which pools nothing, let go as it closes; a read-only one held so by the client alone.</summary>
    protected override NpgsqlConnection Connect(NpgsqlConnectionStringBuilder connection, bool readOnly)
    {
        NpgsqlDataSource data = new NpgsqlDataSourceBuilder(connection.ConnectionString).ConfigureTypeLoading(loading => loading.EnableTypeLoading(false)).Build();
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

    internal override Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel) =>
        DatabaseClient.InformationSchemaAsync(connection, source, table, cancel);

    /// <summary>Its own view of its columns, which holds external tables' and late-binding views' too.</summary>
    internal override string ColumnsView => "svv_columns";

    /// <summary>It holds no index or trigger: its rows lie by its distribution and sort keys instead.</summary>
    internal override async Task<IEnumerable<string>> LaidOutAsync(DbConnection connection, (string, object?)[] parameters, CancellationToken cancel)
    {
        DatabaseRows laid = await DatabaseClient.ReadAsync(connection, "SELECT diststyle, sortkey1 FROM svv_table_info WHERE \"schema\"=@schema AND \"table\"=@table", parameters, cancel);
        return laid.Rows.SelectMany(r => (string[])[$"DISTRIBUTION · {Convert.ToString(r[0], CultureInfo.InvariantCulture)}", .. r[1] is string sorted && sorted.Length > 0 ? [$"SORT KEY · {sorted}"] : (string[])[]]);
    }

    /// <summary>Its TEXT is VARCHAR(256).</summary>
    internal override string AsText(string column) => $"CAST({column} AS VARCHAR(65535))";

    internal override string PlanAsked(string statement) => $"EXPLAIN {statement}";

    /// <summary>IAM authentication and a secret.</summary>
    public override bool SignsIn(CloudSignInKind sign) => sign != CloudSignInKind.AzureEntra;

    public override bool IamByCluster => true;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.RedshiftAsync(connection, target, cancel);

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} ALTER COLUMN {column} TYPE {type}";

    internal override string? Replacing(DatabaseObjectKind kind) => kind == DatabaseObjectKind.View ? "OR REPLACE" : null;

    /// <summary>Npgsql told so, or a Redshift endpoint its host.</summary>
    internal override int? Claims(FoundConnection found) => found.Has("Host")
        && (DatabaseKinds.Value(found.Value, "Server Compatibility Mode", "ServerCompatibilityMode") is { } mode && mode.Equals("Redshift", StringComparison.OrdinalIgnoreCase)
            || DatabaseKinds.Value(found.Value, "Host", "Server") is { } host && DatabaseKinds.IsRedshiftHost(host)) ? 32 : null;
}
