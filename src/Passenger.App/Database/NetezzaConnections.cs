using JustyBase.NetezzaDriver;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>The string an IBM Netezza connection opens with, as its driver reads it.</summary>
internal static class NetezzaConnections
{
    /// <summary>The one switch: whether IBM Netezza is turned off, no connection to its servers opened for anyone.</summary>
    internal static bool Off => true;

    /// <summary>The driver's version whose servers are known to get no file of this machine's: another is written here only
    /// once that is known of it.</summary>
    internal const string Proven = "1.14.2";

    /// <summary>A Netezza connection's string, opened without pooling as every other here; through an SSH tunnel to the
    /// server named <paramref name="through"/>, that name the one TLS presents and a certificate's host name is checked
    /// against, as the address dialled is the tunnel's, unless the string names one of its own. Whatever the string says,
    /// an external table's files are held to a place that can hold none, under Passenger's own program.</summary>
    public static string Of(string whole, string? through)
    {
        NzConnectionStringBuilder nz = new(whole)
        {
            Pooling = false,
            LocalDataDir = Path.Combine(Product.Program, "none"),
            UnloadOverwrite = false,
            UnloadTimestamp = false,
        };
        if (through is not null && string.IsNullOrEmpty(nz.SslTargetHost))
        {
            nz.SslTargetHost = through;
        }
        return nz.ConnectionString;
    }
}
