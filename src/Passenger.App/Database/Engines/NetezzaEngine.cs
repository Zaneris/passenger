using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>IBM Netezza, through JustyBase.NetezzaDriver: its rows changed by statements alone.</summary>
public sealed partial class NetezzaEngine : SqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.Netezza;

    public override Words Title => Words.Verbatim("IBM Netezza");

    public override string Offered => "IBM Netezza";

    public override int Port => 5480;

    public override bool EditsRows => false;

    public override bool NamesConnection(string type) =>
        type.Contains("Netezza", StringComparison.OrdinalIgnoreCase) || type.Contains("NzConnection", StringComparison.OrdinalIgnoreCase);

    public override bool EscapesByMode => true;

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "ILIKE", "DISTRIBUTE ON", "DISTRIBUTE ON RANDOM", "ORGANIZE ON", "EXPLAIN", "GROOM",
            "CURRENT_SCHEMA", "VERSION()"];

    public override bool QualifiesByDatabase => true;

    /// <summary>It has no TEXT type; its widest text is VARCHAR(64000).</summary>
    public override string TextType => "varchar(64000)";

    public override string TimestampType(bool zoned) => zoned ? "timestamptz" : "timestamp";

    /// <summary>No server of its own has been seen to keep an agent's query to reading.</summary>
    public override bool HoldsReads => false;
}
