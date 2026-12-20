using JustyBase.NetezzaDriver;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>The string an IBM Netezza connection opens with, as its driver reads it.</summary>
internal static class NetezzaConnections
{
    /// <summary>The driver's version whose every way to a file of this machine's is known to be refused, as its tests against
    /// a server asking for one passed with it: written here only once they pass with another.</summary>
    internal const string Proven = "2.0.0";

    /// <summary>A Netezza connection's string, opened without pooling as every other here; through an SSH tunnel to the
    /// server named <paramref name="through"/>, that name the one TLS presents and a certificate's host name is checked
    /// against, as the address dialled is the tunnel's, unless the string names one of its own. Whatever the string says,
    /// the driver refuses every transfer of an external table's, honors no path a statement declares, and holds its files
    /// to a place that can hold none.</summary>
    public static string Of(string whole, string? through)
    {
        NzConnectionStringBuilder nz = new(whole)
        {
            Pooling = false,
            ExternalTableTransfers = false,
            HonorDeclaredExternalPaths = false,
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
