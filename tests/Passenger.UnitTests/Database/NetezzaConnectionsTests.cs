using JustyBase.NetezzaDriver;
using Passenger.App.Database;
using Passenger.TestTables;

namespace Passenger.UnitTests.Database;

/// <summary>A Netezza connection through an SSH tunnel dials the tunnel's loopback end and asks for the server's own host
/// name in TLS, so a certificate is checked against the server it names; a direct one asks for none but its host, and a
/// name the string gives stands.</summary>
public sealed class NetezzaConnectionsTests
{
    [Fact]
    public void A_connection_through_a_tunnel_asks_for_the_servers_own_host_name() => Cases.Each(new (string Holds, string Whole, string? Through, string TargetHost)[]
    {
        ("through a tunnel the server's name is the one TLS asks for", "Host=127.0.0.1;Port=49152;Database=SALES;SslMode=VerifyFull", "nz.example.com", "nz.example.com"),
        ("a direct connection asks for none but its host", "Host=nz.example.com;Port=5480;Database=SALES;SslMode=VerifyFull", null, ""),
        ("a name the connection gives stands through a tunnel", "Host=127.0.0.1;Port=49152;SslTargetHost=warehouse.example.com", "nz.example.com", "warehouse.example.com"),
    }, row =>
    {
        NzConnectionStringBuilder opened = new(NetezzaConnections.Of(row.Whole, row.Through));
        Assert.True(opened.SslTargetHost == row.TargetHost && !opened.Pooling,
            $"{row.Holds}: TLS asked for \"{opened.SslTargetHost}\" (pooled {opened.Pooling}), so a certificate is checked against another name than the server's");
    });
}
