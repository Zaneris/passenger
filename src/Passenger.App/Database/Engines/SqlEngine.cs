using System.Text.RegularExpressions;

namespace Passenger.App.Database;

/// <summary>How an agent's read is held to reading on a connection of its own (<see cref="Mcp.HeldReads"/>): by the session
/// as it opens, read-only already; in a read-only transaction the server holds; prepared from its bytes in one; or refused
/// where its plan's statements do more than read.</summary>
public enum HeldReadWay
{
    AsOpened,
    ReadOnlyTransaction,
    Prepared,
    Planned,
}

/// <summary>An engine read in SQL through its ADO.NET driver: how its driver opens a connection, how its catalog is read,
/// and how its pages, counts, plans and writes are asked (<see cref="DatabaseClient"/>), stand in its driver part.</summary>
public abstract partial class SqlEngine : DatabaseEngine
{
    public override IReadOnlySet<string> Reserves => ReservedWords.Postgres;

    public sealed override bool SpeaksSql => true;

    /// <summary>The types every one of them names alike, and what each takes.</summary>
    private static readonly Dictionary<string, ColumnTakes> SharedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["smallint"] = ColumnTakes.WholeNumber, ["int"] = ColumnTakes.WholeNumber, ["integer"] = ColumnTakes.WholeNumber, ["bigint"] = ColumnTakes.WholeNumber,
        ["decimal"] = ColumnTakes.Number, ["numeric"] = ColumnTakes.Number, ["real"] = ColumnTakes.Number, ["float"] = ColumnTakes.Number,
        ["double precision"] = ColumnTakes.Number, ["date"] = ColumnTakes.Date,
    };

    /// <summary>Its own types beyond those, by their names without lengths, and what each surely takes.</summary>
    protected virtual IReadOnlyDictionary<string, ColumnTakes> OwnTypes => NoTypes;

    private static readonly Dictionary<string, ColumnTakes> NoTypes = [];

    public override ColumnTakes? Takes(string type)
    {
        string named = Named(type);
        return OwnTypes.TryGetValue(named, out ColumnTakes takes) || SharedTypes.TryGetValue(named, out takes) ? takes : null;
    }

    /// <summary>A type's name without its digits and lengths, its words one space apart: timestamp(3) with time zone, timestamp
    /// with time zone.</summary>
    protected static string Named(string type) => string.Join(' ', Lengths().Replace(type, " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Lengths();
}
