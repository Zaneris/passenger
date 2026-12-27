using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Passenger.Core;

/// <summary>Which process listens on a TCP port, as Windows' own table of listeners says.</summary>
[SupportedOSPlatform("windows")]
public static partial class PortHolders
{
    /// <summary>The process Windows' HTTP service listens in, for whichever program answers there.</summary>
    public const int HttpService = 4;

    private const uint IPv4 = 2, IPv6 = 23, ListenersByProcess = 3, TooSmall = 122;

    /// <summary>A row's size and where its port and process lie, in 32-bit words, by family.</summary>
    private static readonly (uint Family, int Row, int Port, int Process)[] Tables = [(IPv4, 6, 2, 5), (IPv6, 14, 5, 13)];

    /// <summary>The process listening on a port, over IPv4 or IPv6; null for none, or where Windows will not say.</summary>
    public static int? Of(int port)
    {
        foreach ((uint family, int row, int portAt, int processAt) in Tables)
        {
            int[] table = Listeners(family);
            for (int at = 1; at + row <= table.Length && (at - 1) / row < table[0]; at += row)
            {
                // The port's two bytes come in the network's order, in the word's low half.
                if ((ushort)IPAddress.NetworkToHostOrder((short)table[at + portAt]) == port)
                {
                    return table[at + processAt];
                }
            }
        }
        return null;
    }

    /// <summary>A family's table, its count first; a count of none where Windows gives no table.</summary>
    private static unsafe int[] Listeners(uint family)
    {
        uint size = 4096;
        while (true)
        {
            int[] table = new int[(size + 3) / 4];
            uint answered;
            fixed (int* into = table)
            {
                answered = GetExtendedTcpTable(into, ref size, false, family, ListenersByProcess, 0);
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
