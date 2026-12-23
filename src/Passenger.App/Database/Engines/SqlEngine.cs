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
    public sealed override bool SpeaksSql => true;
}
