using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Amazon Redshift, through Npgsql: PostgreSQL's protocol and SQL, its own catalog, plans and keys.</summary>
public sealed partial class RedshiftEngine : NpgsqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.Redshift;

    public override Words Title => Words.Verbatim("Redshift");

    public override string Offered => "Amazon Redshift";

    public override int Port => 5439;

    /// <summary>It keeps no key it enforces.</summary>
    public override bool EditsRows => false;

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "ILIKE", "QUALIFY", "DISTKEY", "SORTKEY", "DISTSTYLE", "INTERLEAVED", "ENCODE", "COPY", "UNLOAD",
            "VACUUM", "ANALYZE COMPRESSION", "SUPER", "VARBYTE", "LISTAGG", "APPROXIMATE COUNT", "EXPLAIN", "SHOW TABLE"];

    public override string BytesLiteral(byte[] bytes) => $"FROM_HEX('{Convert.ToHexString(bytes)}')";

    /// <summary>It takes TEXT as VARCHAR(256).</summary>
    public override string TextType => "varchar(65535)";

    public override string TimestampType(bool zoned) => zoned ? "timestamptz" : "timestamp";

    /// <summary>No server of its own has been seen to keep an agent's query to reading.</summary>
    public override bool HoldsReads => false;
}
