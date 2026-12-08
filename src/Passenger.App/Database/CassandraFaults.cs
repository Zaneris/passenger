using System.Diagnostics;

namespace Passenger.App.Database;

/// <summary>A fault the Cassandra driver leaves unobserved that is its own and no one's to hear: told by its shape alone, so
/// this reads none of the driver's types.</summary>
internal static class CassandraFaults
{
    /// <summary>Whether a fault nothing observed is the driver's write dropped as a connection it held was shut: its write
    /// queue, run on a task of its own that nothing awaits, checks the connection open, then writes to the socket a
    /// cluster's shutdown disposed in between (an <see cref="ObjectDisposedException"/> out of
    /// <c>Cassandra.Connections.Connection.RunWriteQueueAction</c>).</summary>
    public static bool IsDroppedWrite(AggregateException unobserved) =>
        unobserved.InnerExceptions.Count > 0 && unobserved.InnerExceptions.All(e => e is ObjectDisposedException
            && new StackTrace(e, fNeedFileInfo: false).GetFrames().Any(f => f.GetMethod() is { Name: "RunWriteQueueAction" } method
                && method.DeclaringType?.FullName == "Cassandra.Connections.Connection"));
}
