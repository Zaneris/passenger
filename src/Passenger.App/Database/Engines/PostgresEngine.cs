using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>PostgreSQL, through Npgsql.</summary>
public sealed partial class PostgresEngine : NpgsqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.Postgres;

    public override Words Title => Words.Verbatim("PostgreSQL");

    public override string Offered => "PostgreSQL";

    public override int Port => 5432;

    public override string? XpoProvider => "Postgres";

    public override bool NamesConnection(string type) => type.Contains("Npgsql", StringComparison.OrdinalIgnoreCase);

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "RETURNING", "ILIKE", "ON CONFLICT", "DO NOTHING", "SERIAL", "JSONB", "EXPLAIN", "ANALYZE"];

    public override string BytesLiteral(byte[] bytes) => $"'\\x{Convert.ToHexStringLower(bytes)}'::bytea";

    public override string TextType => "text";

    public override string BooleanType => "boolean";

    public override string IntegerType => "bigint";

    public override string DecimalType(int precision, int scale) => "numeric";

    public override string DateType => "date";

    public override string TimestampType(bool zoned) => zoned ? "timestamptz" : "timestamp";

    public override HeldReadWay HeldRead => HeldReadWay.ReadOnlyTransaction;

    public override bool NamesRoutinesBySignature => true;

    public override bool ChangesSequenceType => true;

    public override IReadOnlyList<string> ColumnChanged(string table, ColumnShape was, ColumnShape now, TableShape there)
    {
        string column = QuotedName(now.Name);
        List<string> changes = [];
        if (was.Type != now.Type)
        {
            changes.Add($"ALTER COLUMN {column} TYPE {now.Type}");
        }
        if (was.Nullable != now.Nullable)
        {
            changes.Add($"ALTER COLUMN {column} {(now.Nullable ? "DROP" : "SET")} NOT NULL");
        }
        if (was.Default != now.Default)
        {
            changes.Add(now.Default is { } value ? $"ALTER COLUMN {column} SET DEFAULT {value}" : $"ALTER COLUMN {column} DROP DEFAULT");
        }
        return [$"ALTER TABLE {table} {string.Join(", ", changes)}"];
    }

    public override string IndexDropped(string table, string schema, IndexShape index) =>
        $"DROP INDEX {(schema.Length > 0 ? QuotedName(schema) + "." : string.Empty)}{QuotedName(index.Name)}";

    /// <summary>By its own name, on its table.</summary>
    public override string TriggerDropped(string name, string table) => $"DROP TRIGGER {name.Split('.')[^1]} ON {table}";
}
