using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Whose a connection on loopback is, as the system says: this process's own is told from every other's.</summary>
[Collection(Beside.Name)]
public sealed class TcpPeersTests
{
    [Fact]
    public async Task A_connection_is_of_the_process_that_made_it_alone()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        using TcpClient made = new(AddressFamily.InterNetwork);
        await made.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cancel);
        using TcpClient taken = await listener.AcceptTcpClientAsync(cancel);
        IPEndPoint peer = (IPEndPoint)taken.Client.RemoteEndPoint!, here = (IPEndPoint)taken.Client.LocalEndPoint!;
        Assert.True(await TcpPeers.IsOfAsync(Environment.ProcessId, peer, here, cancel), "This process's own connection is taken for another's");

        using Process other = await ChildProcesses.StartAsync(OperatingSystem.IsWindows()
            ? ChildProcesses.Command("PING.EXE", ["-n", "600", "127.0.0.1"]) : ChildProcesses.Command("sleep", ["600"]));
        bool? others = await TcpPeers.IsOfAsync(other.Id, peer, here, cancel);
        ChildProcesses.Kill(other);
        Assert.True(others == false, $"Of a running process that did not make the connection the system is taken to say {others?.ToString() ?? "nothing"}");
    }
}
