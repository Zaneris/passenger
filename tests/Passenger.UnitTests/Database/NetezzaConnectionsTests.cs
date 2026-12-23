using System.Reflection;
using JustyBase.NetezzaDriver;
using Passenger.App.Database;
using Passenger.Core;
using Passenger.TestTables;

namespace Passenger.UnitTests.Database;

/// <summary>A Netezza connection through an SSH tunnel dials the tunnel's loopback end and asks for the server's own host
/// name in TLS, so a certificate is checked against the server it names; a direct one asks for none but its host, and a
/// name the string gives stands. No string names a place on this machine for its server's files, and the driver carried is
/// the one NetezzaTransfersTests passed with.</summary>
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

    [Fact]
    public void A_string_names_no_place_for_its_servers_files()
    {
        NzConnectionStringBuilder opened = new(NetezzaConnections.Of("Host=nz.example.com;Database=SALES;externaltabletransfers=true;localdatadir=/srv/files;UnloadOverwrite=true;UNLOADTIMESTAMP=true;honordeclaredexternalpaths=true", null));
        Assert.True(opened.LocalDataDir == Path.Combine(Product.Program, "none")
            && opened is { ExternalTableTransfers: false, HonorDeclaredExternalPaths: false, UnloadOverwrite: false, UnloadTimestamp: false },
            $"The string keeps a place of its own for files, {opened.LocalDataDir} (transfers {opened.ExternalTableTransfers}, the paths a statement declares honored "
            + $"{opened.HonorDeclaredExternalPaths}, overwriting {opened.UnloadOverwrite}, beside one there {opened.UnloadTimestamp})");
    }

    [Fact]
    public void The_driver_is_the_one_whose_servers_are_known_to_get_no_file()
    {
        string carried = typeof(NzConnection).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        Assert.True(carried == NetezzaConnections.Proven, $"IBM Netezza's driver is {carried}, and {NetezzaConnections.Proven} is the one whose every file transfer is known to be "
            + $"refused: read how {carried} answers its server's messages, run NetezzaTransfersTests with it on every system, then write it in NetezzaConnections.Proven");
    }
}
