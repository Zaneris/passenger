using System.Runtime.CompilerServices;

namespace Cassandra.Connections;

/// <summary>A stand-in shaped as the Cassandra driver's connection is where its write queue meets a socket its cluster's
/// shutdown disposed: the frame <see cref="Passenger.App.Database.CassandraFaults"/> knows the driver's own fault by.</summary>
internal static class Connection
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RunWriteQueueAction() => throw new ObjectDisposedException("System.Net.Sockets.SocketAsyncEventArgs");

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void RunWriteQueueAction(string other) => throw new InvalidOperationException(other);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Send() => throw new ObjectDisposedException("System.Net.Sockets.SocketAsyncEventArgs");
}
