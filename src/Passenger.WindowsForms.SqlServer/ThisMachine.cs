using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>A server an app names on the very machine it runs on, signed in to as the person Windows knows. Off Windows no server takes
/// such a sign-in from an app as it is, so that where none answers there the app's databases are this process's own. One that does
/// answer, as a person may run one in a container, keeps the connection as the app wrote it.</summary>
internal static class ThisMachine
{
    /// <summary>The port a server listens at that is given no other. An instance by its name has one of its own, told by a service that
    /// nothing off Windows stands for, so it is looked for here too.</summary>
    private const int Usual = 1433;

    private static readonly string[] Names = [".", "(local)", "localhost", "127.0.0.1", "::1", "[::1]", Environment.MachineName];

    private static readonly ConcurrentDictionary<int, bool> Found = new();

    /// <summary>The port a server's name leads to on this machine; null for one elsewhere, or one reached by a pipe.</summary>
    public static int? Port(string server)
    {
        const string Tcp = "tcp:", Memory = "lpc:";
        string named = server.Trim();
        named = named.StartsWith(Tcp, StringComparison.OrdinalIgnoreCase) || named.StartsWith(Memory, StringComparison.OrdinalIgnoreCase) ? named[Tcp.Length..] : named;
        string[] parts = named.Split(',');
        string machine = parts[0].Split('\\')[0].Trim();
        if (parts.Length > 2 || !Names.Contains(machine, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }
        return parts.Length == 1 ? Usual : int.TryParse(parts[1], NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int port) && port is > 0 and <= ushort.MaxValue ? port : null;
    }

    /// <summary>Whether nothing listens at a port of this machine. Asked once, and said once, so that all of an app's connections go the same way.</summary>
    public static bool IsStoodFor(string server, int port) => Found.GetOrAdd(port, static (port, server) =>
    {
        if (IsOpen(IPAddress.Loopback, port) || IsOpen(IPAddress.IPv6Loopback, port))
        {
            return false;
        }
        ConnectionText.Tell($"no SQL Server answers at port {port.ToString(CultureInfo.InvariantCulture)} of this machine, which the app names as {server}, so its databases are SQLite files (PassengerWindowsFormsEdits=false in the project leaves the app as it is)");
        return true;
    }, server);

    private static bool IsOpen(IPAddress address, int port)
    {
        try
        {
            // To the machine itself: it is taken or refused at once.
            using Socket knocks = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            knocks.Connect(address, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
