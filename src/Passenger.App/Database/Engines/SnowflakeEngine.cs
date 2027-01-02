using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Snowflake, through its .NET driver: reached by its account's name, with no key it enforces.</summary>
public sealed partial class SnowflakeEngine : SqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.Snowflake;

    public override Words Title => Words.Verbatim("Snowflake");

    public override string Offered => "Snowflake";

    public override int Port => 443;

    public override bool EditsRows => false;

    /// <summary>Its service is reached by its account's name alone.</summary>
    public override bool Tunnels => false;

    public override bool NamesConnection(string type) => type.Contains("Snowflake", StringComparison.OrdinalIgnoreCase);

    public override bool SlashComments => true;

    public override bool DollarQuotes => true;

    public override bool BackslashEscapes => true;

    public override UnquotedNames UnquotedNames => UnquotedNames.FoldedUpper;

    /// <summary>Its statements run as written, its own placeholders its own to read.</summary>
    public override bool BindsParameters => false;

    public override bool FlowsByArrow => true;

    /// <summary>Its SYSTEM$ functions, which cancel, resume and end things, each among those doing more than reading.</summary>
    public override SqlEffect? CallEffect(SqlText.Token token) =>
        token.Word.StartsWith("SYSTEM$", StringComparison.OrdinalIgnoreCase) ? SqlEffect.ChangesData : base.CallEffect(token);

    public override IReadOnlySet<string> ReservedActs => Reserved;

    private static readonly HashSet<string> Reserved = ["INSERT", "UPDATE", "DELETE", "ALTER", "CREATE", "DROP", "GRANT", "REVOKE"];

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "QUALIFY", "ILIKE", "FLATTEN", "LATERAL", "PIVOT", "UNPIVOT", "MATCH_RECOGNIZE", "SAMPLE",
            "SHOW TABLES", "DESCRIBE", "USE WAREHOUSE", "USE ROLE", "CLONE", "VARIANT", "EXPLAIN"];

    public override string BytesLiteral(byte[] bytes) => $"TO_BINARY('{Convert.ToHexString(bytes)}', 'HEX')";

    public override string StringLiteral(string inside) => "'" + inside.Replace("\\", "\\\\", StringComparison.Ordinal) + "'";

    /// <summary>No server of its own has been seen to keep an agent's query to reading.</summary>
    public override bool HoldsReads => false;

    public override bool SchemaChangesCommit => true;

    public override string? OpenTransactionQuery => "SELECT CURRENT_TRANSACTION()";
}
