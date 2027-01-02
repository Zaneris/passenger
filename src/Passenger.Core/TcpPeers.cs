using System.Globalization;
using System.Net;

namespace Passenger.Core;

/// <summary>Whose a connection taken on loopback is: any program of the machine may make one, another account's too, so a
/// port opened for one process alone asks the system for the process at its other end.</summary>
public static class TcpPeers
{
    private static readonly TimeSpan MacLimit = TimeSpan.FromSeconds(10);

    /// <summary>Has the system name no one, as where its tables can't be read; a test's.</summary>
    public static bool NamesNoOne { get; set; }

    /// <summary>Whether <paramref name="process"/> made the IPv4 connection that comes from <paramref name="peer"/> to
    /// <paramref name="here"/>, both on this machine; null where the system does not say.</summary>
    public static async Task<bool?> IsOfAsync(int process, IPEndPoint peer, IPEndPoint here, CancellationToken cancel = default)
    {
        if (NamesNoOne)
        {
            return null;
        }
        try
        {
            bool? said = OperatingSystem.IsWindows() ? PortHolders.OfConnection(peer.Port, here.Port) is { } made ? made == process : null
                : OperatingSystem.IsLinux() ? IsOfOnLinux(process, peer.Port, here.Port)
                : await IsOfOnMacAsync(process, peer.Port, here.Port, cancel).ConfigureAwait(false);
            if (said is null)
            {
                PassengerLog.Write(string.Create(CultureInfo.InvariantCulture, $"Connections: the system names no one for the one from port {peer.Port}"));
            }
            return said;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException || ChildFailures.Of(unread))
        {
            PassengerLog.Write(string.Create(CultureInfo.InvariantCulture, $"Connections: the system doesn't say whose the one from port {peer.Port} is: {unread.Message}"));
            return null;
        }
    }

    /// <summary>The connection's socket by the kernel's table, then whether the process has it open.</summary>
    private static bool? IsOfOnLinux(int process, int from, int to)
    {
        foreach (string line in File.ReadLines("/proc/net/tcp").Skip(1))
        {
            string[] field = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (field.Length > 9 && Port(field[1]) == from && Port(field[2]) == to)
            {
                string socket = $"socket:[{field[9]}]";
                return Directory.EnumerateFiles(string.Create(CultureInfo.InvariantCulture, $"/proc/{process}/fd")).Any(open => new FileInfo(open).LinkTarget == socket);
            }
        }
        return null;
    }

    /// <summary>The port of an address as the table writes it (0100007F:1F90).</summary>
    private static int Port(string address) =>
        int.TryParse(address.AsSpan(address.IndexOf(':') + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int port) ? port : -1;

    /// <summary>By all the process has open, as lsof exits alike where a process has no such connection and where it may not
    /// look at it: one it shows nothing of is not said.</summary>
    private static async Task<bool?> IsOfOnMacAsync(int process, int from, int to, CancellationToken cancel)
    {
        ChildResult open = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/sbin/lsof", ["-nP", "-p", process.ToString(CultureInfo.InvariantCulture), "-Fn"]),
            limit: Waits.Of(MacLimit), cancel: cancel, answers: [1]).ConfigureAwait(false);
        string ends = string.Create(CultureInfo.InvariantCulture, $":{from}->127.0.0.1:{to}");
        string[] lines = open.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Any(line => line.EndsWith(ends, StringComparison.Ordinal)) ? true : lines.Any(line => line.StartsWith('n')) ? false : null;
    }
}
