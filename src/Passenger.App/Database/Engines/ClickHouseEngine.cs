using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>ClickHouse, through ClickHouse.Driver over HTTP: a database is its one schema, each statement stands alone, and
/// rows change by mutations.</summary>
public sealed partial class ClickHouseEngine : SqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.ClickHouse;

    public override Words Title => Words.Verbatim("ClickHouse");

    public override string Offered => "ClickHouse";

    public override int Port => 8123;

    public override bool SchemaIsDatabase => true;

    public override bool HasTransactions => false;

    public override bool EditsRows => false;

    public override bool NamesConnection(string type) => type.Contains("ClickHouse", StringComparison.OrdinalIgnoreCase);

    public override bool HashComments => true;

    public override bool BackslashEscapes => true;

    public override bool DoubleQuoteEscapes => true;

    public override bool BacktickNames => true;

    public override bool BacktickEscapes => true;

    /// <summary>In backticks escaped by backslashes.</summary>
    public override string QuotedName(string name) => "`" + name.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("`", "\\`", StringComparison.Ordinal) + "`";

    public override UnquotedNames UnquotedNames => UnquotedNames.Exact;

    /// <summary>Its statements run as written, its own placeholders its own to read.</summary>
    public override bool BindsParameters => false;

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "FINAL", "SAMPLE", "PREWHERE", "ARRAY JOIN", "LIMIT BY", "WITH TOTALS", "SETTINGS", "FORMAT",
            "ENGINE", "MergeTree", "PARTITION BY", "TTL", "SHOW TABLES", "DESCRIBE", "EXPLAIN", "OPTIMIZE TABLE", "ALTER TABLE"];

    public override string BytesLiteral(byte[] bytes) => $"unhex('{Convert.ToHexString(bytes)}')";

    public override bool WritesComposites => true;

    public override string StringLiteral(string inside) => "'" + inside.Replace("\\", "\\\\", StringComparison.Ordinal) + "'";
}
