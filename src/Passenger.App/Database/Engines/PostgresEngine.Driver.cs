using System.Data.Common;
using Npgsql;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class PostgresEngine
{
    public override bool PicksDatabase => true;

    internal override string TablesQuery =>
        "SELECT table_schema, table_name FROM information_schema.tables WHERE table_type='BASE TABLE' AND table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2";

    internal override string DatabasesQuery =>
        "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY 1";

    internal override (string? Schemas, string Tables, string? Routines) ObjectQueries =>
        (
            "SELECT nspname FROM pg_namespace WHERE nspname NOT IN ('pg_catalog','information_schema') AND nspname NOT LIKE 'pg\\_%' ORDER BY 1",
            "SELECT table_schema, table_name, table_type FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2",
            "SELECT routine_schema, routine_name, routine_type FROM information_schema.routines WHERE routine_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1,2");

    internal override string CatalogQuery =>
        $"SELECT table_schema, table_name, column_name, {ColumnType} FROM information_schema.columns WHERE table_schema NOT IN ('pg_catalog','information_schema') ORDER BY 1, 2, ordinal_position";

    internal override string OwnSchemaQuery =>
        "SELECT current_schema()";

    internal override PlanStep Plan(DatabaseRows rows, IReadOnlyList<string> notices) =>
        SqlPlans.FromPostgres(Said(rows, 0, 0));

    /// <summary>A read-only connection's transactions read-only, as the server holds them.</summary>
    protected override NpgsqlConnection Connect(NpgsqlConnectionStringBuilder connection, bool readOnly)
    {
        if (readOnly)
        {
            connection.Options = $"{connection.Options} -c default_transaction_read_only=on".Trim();
        }
        return new NpgsqlConnection(connection.ConnectionString);
    }

    internal override Task<DatabaseSchema> SchemaAsync(DbConnection connection, DatabaseSource source, DatabaseTable table, CancellationToken cancel) =>
        DatabaseClient.InformationSchemaAsync(connection, source, table, cancel);

    /// <summary>Its <c>format_type</c>: numeric(10,2), text[], an enum's own name, where data_type says ARRAY or USER-DEFINED.</summary>
    internal override string ColumnType => "(SELECT format_type(a.atttypid, a.atttypmod) FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid=a.attrelid "
        + "JOIN pg_catalog.pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname=table_schema AND c.relname=table_name AND a.attname=column_name)";

    internal override string GeneratedColumn => "CASE WHEN is_identity='YES' OR is_generated='ALWAYS' THEN 1 ELSE 0 END";

    internal override string? IndexesQuery => "SELECT indexname, indexdef FROM pg_indexes WHERE schemaname=@schema AND tablename=@table ORDER BY indexname";

    internal override string? TriggersQuery => "SELECT trigger_name, string_agg(DISTINCT lower(action_timing || ' ' || event_manipulation), ', ') FROM information_schema.triggers "
        + "WHERE event_object_schema=@schema AND event_object_table=@table GROUP BY trigger_name ORDER BY 1";

    /// <summary>Since 10, whose catalog says so.</summary>
    internal override bool KeepsPartitions(DbConnection connection) => connection is NpgsqlConnection { PostgreSqlVersion.Major: >= 10 };

    internal override string Locked(string table, string where) => $"SELECT * FROM {table} WHERE {where} FOR UPDATE";

    internal override string PlanAsked(string statement) => $"EXPLAIN (FORMAT JSON) {statement}";

    public override bool TakesClientCertificate => true;

    /// <summary>IAM authentication, a secret, and Entra ID.</summary>
    public override bool SignsIn(CloudSignInKind sign) => true;

    internal override Task<List<string>> DefinitionAsync(DbConnection connection, DatabaseSource source, DatabaseObjectRef target, CancellationToken cancel) =>
        DatabaseDdl.PostgresAsync(connection, target, cancel);

    internal override string ColumnAltered(string table, string column, string type) => $"ALTER TABLE {table} ALTER COLUMN {column} TYPE {type}";

    internal override string TriggerDropped(string name, string own, string table) => $"DROP TRIGGER {own} ON {table}";

    internal override string IndexDropped(string name, string own, string table) => $"DROP INDEX {name}";

    /// <summary>A routine's CREATE replaces it as written, its OR REPLACE its own.</summary>
    internal override string? Replacing(DatabaseObjectKind kind) => kind switch
    {
        DatabaseObjectKind.View or DatabaseObjectKind.Trigger => "OR REPLACE",
        DatabaseObjectKind.Routine => string.Empty,
        _ => null,
    };

    /// <summary>Its catalog's reads of a schema's shape, for Compare Schemas.</summary>
    internal override ShapeReads? Shapes { get; } = new(
        "SELECT c.relname, a.attname, format_type(a.atttypid, a.atttypmod), NOT a.attnotnull, pg_get_expr(d.adbin, d.adrelid) FROM pg_class c "
            + "JOIN pg_namespace n ON n.oid=c.relnamespace JOIN pg_attribute a ON a.attrelid=c.oid AND a.attnum>0 AND NOT a.attisdropped "
            + "LEFT JOIN pg_attrdef d ON d.adrelid=c.oid AND d.adnum=a.attnum WHERE n.nspname=@schema AND c.relkind IN ('r','p') ORDER BY c.relname, a.attnum",
        "SELECT c.relname, con.conname, CAST(con.contype AS text), "
            + "array_to_string(ARRAY(SELECT a.attname FROM unnest(con.conkey) WITH ORDINALITY k(n, o) JOIN pg_attribute a ON a.attrelid=con.conrelid AND a.attnum=k.n ORDER BY k.o), ','), "
            + "r.relname, array_to_string(ARRAY(SELECT a.attname FROM unnest(con.confkey) WITH ORDINALITY k(n, o) JOIN pg_attribute a ON a.attrelid=con.confrelid AND a.attnum=k.n ORDER BY k.o), ',') "
            + ", rn.nspname FROM pg_constraint con JOIN pg_class c ON c.oid=con.conrelid JOIN pg_namespace n ON n.oid=c.relnamespace LEFT JOIN pg_class r ON r.oid=con.confrelid "
            + "LEFT JOIN pg_namespace rn ON rn.oid=r.relnamespace WHERE n.nspname=@schema AND con.contype IN ('p','f') ORDER BY 1, 2",
        "SELECT t.relname, i.relname, ix.indisunique, array_to_string(ARRAY(SELECT a.attname FROM unnest(ix.indkey) WITH ORDINALITY k(n, o) "
            + "JOIN pg_attribute a ON a.attrelid=t.oid AND a.attnum=k.n ORDER BY k.o), ','), substring(pg_get_indexdef(ix.indexrelid) from ' (USING .*)$') "
            + "FROM pg_index ix JOIN pg_class i ON i.oid=ix.indexrelid "
            + "JOIN pg_class t ON t.oid=ix.indrelid JOIN pg_namespace n ON n.oid=t.relnamespace "
            + "WHERE n.nspname=@schema AND NOT EXISTS (SELECT 1 FROM pg_constraint con WHERE con.conindid=ix.indexrelid) ORDER BY 1, 2",
        "SELECT c.relname, pg_get_viewdef(c.oid, true) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname=@schema AND c.relkind='v' ORDER BY 1",
        Triggers: "SELECT t.tgname, c.relname, pg_get_triggerdef(t.oid) FROM pg_trigger t JOIN pg_class c ON c.oid=t.tgrelid "
            + "JOIN pg_namespace n ON n.oid=c.relnamespace WHERE n.nspname=@schema AND NOT t.tgisinternal ORDER BY 2, 1",
        Routines: "SELECT p.proname || '(' || pg_get_function_identity_arguments(p.oid) || ')', "
            + "CASE p.prokind WHEN 'p' THEN 'PROCEDURE' ELSE 'FUNCTION' END, pg_get_functiondef(p.oid) FROM pg_proc p JOIN pg_namespace n ON n.oid=p.pronamespace "
            + "WHERE n.nspname=@schema AND p.prokind IN ('f','p') AND NOT EXISTS (SELECT 1 FROM pg_depend d WHERE d.objid=p.oid AND d.deptype='e') ORDER BY 1",
        Sequences: "SELECT s.sequencename, CAST(s.data_type AS text), CAST(s.start_value AS text), CAST(s.increment_by AS text), "
            + "CAST(s.min_value AS text), CAST(s.max_value AS text), s.cycle FROM pg_sequences s WHERE s.schemaname=@schema AND NOT EXISTS (SELECT 1 FROM pg_class c "
            + "JOIN pg_namespace n ON n.oid=c.relnamespace JOIN pg_depend d ON d.objid=c.oid WHERE n.nspname=s.schemaname AND c.relname=s.sequencename "
            + "AND d.deptype IN ('a','i')) ORDER BY 1");

    internal override int? Claims(FoundConnection found) => found.Has("Host") ? 33 : null;
}
