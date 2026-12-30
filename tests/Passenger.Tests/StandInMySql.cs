using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Passenger.Tests;

/// <summary>A MySQL server on a loopback port of its own, far enough into its protocol for its driver to sign in over TLS
/// and be asked for a file in a statement's answer, as LOAD DATA LOCAL has its client send one, whatever the statement; what
/// the client sends of it is kept, and how many clients sent a login.</summary>
internal sealed class StandInMySql : IAsyncDisposable
{
    /// <summary>TLS, the 4.1 protocol, transactions, its secure sign-in and the plugin's name, a database named, and files asked of the client.</summary>
    private const uint Capabilities = 0x0000_0001 | 0x0000_0008 | 0x0000_0080 | 0x0000_0200 | 0x0000_0800 | 0x0000_2000 | 0x0000_8000 | 0x0008_0000;

    private const byte Query = 3;
    private const byte Quit = 1;

    private static readonly byte[] Ok = [0, 0, 0, 2, 0, 0, 0];

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource end = new();
    private readonly SslStreamCertificateContext certificate;
    private readonly string? asks;
    private readonly Task accepting;
    private readonly StringBuilder sent = new();

    /// <param name="certificate">The certificate it presents, its key with it.</param>
    /// <param name="asks">The file it asks of each client, in the answer to a statement beginning SELECT or EXECUTE; none where null.</param>
    /// <param name="signers">The certificates it sends with its own, of those that signed it.</param>
    public StandInMySql(X509Certificate2 certificate, string? asks, params X509Certificate2[] signers)
    {
        this.certificate = StandInSignIn.Presented(certificate, signers);
        this.asks = asks;
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        accepting = Waiting.Apart(AcceptAsync);
    }

    public int Port { get; }

    /// <summary>How many times it asked for the file.</summary>
    public int Asked { get; private set; }

    /// <summary>How many clients sent a login.</summary>
    public int SignIns => Volatile.Read(ref signIns);

    private int signIns;

    /// <summary>What clients sent of the file.</summary>
    public string Sent
    {
        get
        {
            lock (sent)
            {
                return sent.ToString();
            }
        }
    }

    private async Task AcceptAsync()
    {
        List<Task> serving = [];
        while (!end.IsCancellationRequested)
        {
            try
            {
                serving.Add(ServeAsync(await listener.AcceptTcpClientAsync(end.Token)));
            }
            catch (Exception gone) when (gone is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }
        }
        await Task.WhenAll(serving);
    }

    private async Task ServeAsync(TcpClient accepted)
    {
        using TcpClient held = accepted;
        try
        {
            Stream plain = held.GetStream();
            byte[] salt = [.. Enumerable.Range(1, 20).Select(n => (byte)n)];
            await WriteAsync(plain, 0,
            [
                10, .. "8.4.0\0"u8, 1, 0, 0, 0, .. salt[..8], 0, (byte)(Capabilities & 0xFF), (byte)(Capabilities >> 8 & 0xFF), 255, 2, 0, (byte)(Capabilities >> 16 & 0xFF), (byte)(Capabilities >> 24), 21,
                .. new byte[10], .. salt[8..], 0, .. "mysql_native_password\0"u8,
            ]);
            // The client's wish for TLS, then its sign-in over it.
            await ReadAsync(plain);
            await using SslStream stream = new(plain);
            await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificateContext = certificate }, end.Token);
            (byte number, _) = await ReadAsync(stream);
            Interlocked.Increment(ref signIns);
            await WriteAsync(stream, (byte)(number + 1), Ok);
            while (true)
            {
                (byte at, byte[] command) = await ReadAsync(stream);
                if (command.Length == 0 || command[0] == Quit)
                {
                    return;
                }
                if (asks is not null && command[0] == Query && Encoding.UTF8.GetString(command).TrimStart((char)Query, '\0', '\u0001') is var text
                    && (text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("EXECUTE", StringComparison.OrdinalIgnoreCase)))
                {
                    Asked++;
                    await WriteAsync(stream, ++at, [0xFB, .. Encoding.UTF8.GetBytes(asks)]);
                    while (true)
                    {
                        (at, byte[] part) = await ReadAsync(stream);
                        if (part.Length == 0)
                        {
                            break;
                        }
                        lock (sent)
                        {
                            sent.Append(Encoding.UTF8.GetString(part));
                        }
                    }
                }
                await WriteAsync(stream, (byte)(at + 1), Ok);
            }
        }
        catch (Exception gone) when (gone is IOException or SocketException or ObjectDisposedException or OperationCanceledException or System.Security.Authentication.AuthenticationException)
        {
            // The client left, or took no certificate of this one's.
        }
    }

    /// <summary>A packet: its length in three bytes, its number, its content.</summary>
    private Task WriteAsync(Stream stream, byte number, byte[] content) =>
        stream.WriteAsync((byte[])[(byte)content.Length, (byte)(content.Length >> 8), (byte)(content.Length >> 16), number, .. content], end.Token).AsTask();

    private async Task<(byte Number, byte[] Content)> ReadAsync(Stream stream)
    {
        byte[] head = new byte[4];
        await stream.ReadExactlyAsync(head, end.Token);
        byte[] content = new byte[head[0] | head[1] << 8 | head[2] << 16];
        await stream.ReadExactlyAsync(content, end.Token);
        return (head[3], content);
    }

    public async ValueTask DisposeAsync()
    {
        await end.CancelAsync();
        listener.Stop();
        await accepting;
        end.Dispose();
    }
}
