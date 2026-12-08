using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.UnitTests.Database;

/// <summary>The one fault of the Cassandra driver's the IDE passes over, its write queue's write to a socket a cluster's
/// shutdown disposed, known by its exception and the frame it was thrown through, and no other: the same exception
/// elsewhere in the driver, another one out of that frame, or one among others in a fault is the IDE's to hear.</summary>
public sealed class CassandraFaultsTests
{
    [Fact]
    public void Only_the_drivers_write_to_a_socket_its_shutdown_disposed_is_a_dropped_write() => Cases.Each(new (string Holds, Func<AggregateException> Fault, bool Dropped)[]
    {
        ("the write queue's ObjectDisposedException is the driver's dropped write", () => new(Thrown(Cassandra.Connections.Connection.RunWriteQueueAction)), true),
        ("one thrown elsewhere in the driver is not", () => new(Thrown(Cassandra.Connections.Connection.Send)), false),
        ("another exception out of the write queue is not", () => new(Thrown(() => Cassandra.Connections.Connection.RunWriteQueueAction("its queue was empty"))), false),
        ("the dropped write among other faults is not", () => new(Thrown(Cassandra.Connections.Connection.RunWriteQueueAction), new TimeoutException()), false),
    }, row => Assert.True(CassandraFaults.IsDroppedWrite(row.Fault()) == row.Dropped, $"{row.Holds}: read as {(row.Dropped ? "the IDE's" : "a dropped write")}"));

    /// <summary>The exception an action throws, with the frames it was thrown through.</summary>
    private static Exception Thrown(Action action)
    {
        try
        {
            action();
        }
        catch (Exception thrown) when (thrown is ObjectDisposedException or InvalidOperationException)
        {
            return thrown;
        }
        throw new Xunit.Sdk.XunitException("The action threw nothing");
    }
}
