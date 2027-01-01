using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Passenger.Core;

/// <summary>Which process listens on a TCP port or holds a connection, as Windows' own tables say.</summary>
[SupportedOSPlatform("windows")]
public static partial class PortHolders
{
    /// <summary>The process Windows' HTTP service listens in, for whichever program answers there.</summary>
    public const int HttpService = 4;

    private const uint IPv4 = 2, IPv6 = 23, ListenersByProcess = 3, ConnectionsByProcess = 4, TooSmall = 122;

    /// <summary>A row's size and where its port and process lie, in 32-bit words, by family.</summary>
    private static readonly (uint Family, int Row, int Port, int Process)[] Tables = [(IPv4, 6, 2, 5), (IPv6, 14, 5, 13)];

    /// <summary>The process listening on a port, over IPv4 or IPv6; null for none, or where Windows will not say.</summary>
    public static int? Of(int port)
    {
        foreach ((uint family, int row, int portAt, int processAt) in Tables)
        {
            int[] table = Table(family, ListenersByProcess);
            for (int at = 1; at + row <= table.Length && (at - 1) / row < table[0]; at += row)
            {
                if (Port(table[at + portAt]) == port)
                {
                    return table[at + processAt];
                }
            }
        }
        return null;
    }

    /// <summary>The process connected over IPv4 from one port of this machine to another; null for none, or where Windows will
    /// not say.</summary>
    public static int? OfConnection(int from, int to)
    {
        const int Row = 6, From = 2, To = 4, Process = 5;
        int[] table = Table(IPv4, ConnectionsByProcess);
        for (int at = 1; at + Row <= table.Length && (at - 1) / Row < table[0]; at += Row)
        {
            if (Port(table[at + From]) == from && Port(table[at + To]) == to)
            {
                return table[at + Process];
            }
        }
        return null;
    }

    /// <summary>A port as a table has it: its two bytes in the network's order, in the word's low half.</summary>
    private static int Port(int word) => (ushort)IPAddress.NetworkToHostOrder((short)word);

    /// <summary>A family's table, its count first; a count of none where Windows gives no table.</summary>
    private static unsafe int[] Table(uint family, uint kind)
    {
        uint size = 4096;
        while (true)
        {
            int[] table = new int[(size + 3) / 4];
            uint answered;
            fixed (int* into = table)
            {
                answered = GetExtendedTcpTable(into, ref size, false, family, kind, 0);
            }
            if (answered != TooSmall)
            {
                return answered == 0 ? table : [0];
            }
        }
    }

    [LibraryImport("iphlpapi.dll")]
    private static unsafe partial uint GetExtendedTcpTable(int* table, ref uint size, [MarshalAs(UnmanagedType.Bool)] bool ordered, uint family, uint kind, uint reserved);
}
