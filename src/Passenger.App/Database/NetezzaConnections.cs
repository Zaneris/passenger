using JustyBase.NetezzaDriver;

namespace Passenger.App.Database;

/// <summary>The string an IBM Netezza connection opens with, as its driver reads it.</summary>
internal static class NetezzaConnections
{
    /// <summary>A Netezza connection's string, opened without pooling as every other here; through an SSH tunnel to the
    /// server named <paramref name="through"/>, that name the one TLS presents and a certificate's host name is checked
    /// against, as the address dialled is the tunnel's, unless the string names one of its own.</summary>
    public static string Of(string whole, string? through)
    {
        NzConnectionStringBuilder nz = new(whole) { Pooling = false };
        if (through is not null && string.IsNullOrEmpty(nz.SslTargetHost))
        {
            nz.SslTargetHost = through;
        }
        return nz.ConnectionString;
    }
}
