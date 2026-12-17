using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Passenger.Tests;

/// <summary>A loopback TDS peer for SqlClient's real federated authentication exchange over TLS:
/// only prelogin, LOGIN7, FEDAUTHINFO, the client's token and login's answer. Wire layouts checked against
/// https://github.com/dotnet/SqlClient/blob/main/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/Parser/TdsParser.cs
/// (TryProcessFedAuthInfo, SendFedAuthToken, TryProcessLoginAck). Queries return DONE with no rows.</summary>
public sealed class StandInSqlEntra : IDisposable
{
    public const string Tenant = "01aa0000-0000-4000-8000-000000000001";
    private readonly X509Certificate2 certificate = StandInSignIn.Certificate("localhost", "localhost");
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource end = new();
    private readonly Task accepting;
    private readonly ConcurrentQueue<Task> serving = new();
    private volatile bool rejectLogin;

    public ConcurrentQueue<string> Tokens { get; } = new();
    public ConcurrentQueue<string> Heard { get; } = new();
    public bool RejectLogin { get => rejectLogin; set => rejectLogin = value; }
    public string ConnectionString { get; }

    public StandInSqlEntra()
    {
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        ConnectionString = $"Server=127.0.0.1,{port};Database=shop;Encrypt=True;TrustServerCertificate=True;Pooling=False;Connect Timeout=30;ConnectRetryCount=0";
        accepting = Waiting.Apart(AcceptAsync);
    }

    public void Dispose()
    {
        end.Cancel();
        listener.Stop();
        Ui.AwaitPumped(accepting, "the SQL stand-in stopped accepting");
        Ui.AwaitPumped(Task.WhenAll(serving), "the SQL stand-in's clients stopped");
        end.Dispose();
        certificate.Dispose();
    }

    private async Task AcceptAsync()
    {
        try
        {
            while (!end.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(end.Token);
                serving.Enqueue(Waiting.Apart(() => ServeAsync(client)));
            }
        }
        catch (Exception stopped) when (end.IsCancellationRequested && stopped is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                Stream stream = client.GetStream();
                (byte type, _) = await ReadAsync(stream);
                if (type != 0x12)
                {
                    throw new InvalidOperationException($"Expected prelogin, got {type:X2}");
                }
                // VERSION, ENCRYPTION=REQUIRED, MARS=off, FEDAUTHREQUIRED=yes. Offsets are big endian.
                await ReplyAsync(stream, [0, 0, 21, 0, 6, 1, 0, 27, 0, 1, 4, 0, 28, 0, 1, 6, 0, 29, 0, 1, 0xff,
                    16, 0, 0, 0, 0, 0, 3, 0, 1]);
                StandInSignIn.Handshake within = new(stream);
                using SslStream encrypted = new(within);
                await encrypted.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate, EnabledSslProtocols = SslProtocols.Tls12,
                }, end.Token);
                within.Ended = true;
                stream = encrypted;
                (type, _) = await ReadAsync(stream);
                if (type != 0x10)
                {
                    throw new InvalidOperationException($"Expected LOGIN7, got {type:X2}");
                }
                await ReplyAsync(stream, FedAuthInfo());
                (type, byte[] token) = await ReadAsync(stream);
                if (type != 8 || token.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(token.AsSpan(4)) != token.Length - 8)
                {
                    throw new InvalidOperationException("Expected the client's FEDAUTH token");
                }
                string access = Encoding.Unicode.GetString(token, 8, token.Length - 8);
                Tokens.Enqueue(access);
                if (RejectLogin || access != StandInEntra.TokenOf("ann", "sql"))
                {
                    await ReplyAsync(stream, LoginFailure());
                    return;
                }
                await ReplyAsync(stream, [0xad, 10, 0, 1, 0x74, 0, 0, 4, 0, 16, 0, 0, 1,
                    0xae, 2, 0, 0, 0, 0, 0xff, .. Done()]);
                while (!end.IsCancellationRequested)
                {
                    (type, _) = await ReadAsync(stream);
                    Heard.Enqueue($"command {type:X2}");
                    await ReplyAsync(stream, Done());
                }
            }
        }
        catch (Exception gone) when (gone is OperationCanceledException or IOException or SocketException or ObjectDisposedException or AuthenticationException)
        {
            Heard.Enqueue(gone.Message);
        }
    }

    private async Task<(byte Type, byte[] Body)> ReadAsync(Stream stream)
    {
        using MemoryStream body = new();
        byte[] header = new byte[8];
        byte type;
        do
        {
            await stream.ReadExactlyAsync(header, end.Token);
            type = header[0];
            int length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2)) - 8;
            if (length < 0)
            {
                throw new InvalidOperationException("TDS packet shorter than its header");
            }
            byte[] part = new byte[length];
            await stream.ReadExactlyAsync(part, end.Token);
            body.Write(part);
        }
        while ((header[1] & 1) == 0);
        return (type, body.ToArray());
    }

    private async Task ReplyAsync(Stream stream, byte[] body)
    {
        byte[] header = [4, 1, 0, 0, 0, 0, 1, 0];
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), checked((ushort)(body.Length + 8)));
        await stream.WriteAsync(header, end.Token);
        await stream.WriteAsync(body, end.Token);
    }

    internal static byte[] FedAuthInfo(string tenant = Tenant)
    {
        byte[] authority = Encoding.Unicode.GetBytes($"https://login.windows.net/{tenant}/");
        byte[] resource = Encoding.Unicode.GetBytes("https://database.windows.net/");
        using MemoryStream body = new();
        using BinaryWriter write = new(body);
        write.Write((byte)0xee);
        write.Write(22 + authority.Length + resource.Length);
        write.Write(2);
        write.Write((byte)1);
        write.Write(authority.Length);
        write.Write(22);
        write.Write((byte)2);
        write.Write(resource.Length);
        write.Write(22 + authority.Length);
        write.Write(authority);
        write.Write(resource);
        return body.ToArray();
    }

    private static byte[] LoginFailure()
    {
        const string Message = "Login failed for the test token.";
        using MemoryStream body = new();
        using BinaryWriter write = new(body);
        write.Write((byte)0xaa);
        write.Write((ushort)(14 + Message.Length * 2));
        write.Write(18456);
        write.Write((byte)1);
        write.Write((byte)14);
        write.Write((ushort)Message.Length);
        write.Write(Encoding.Unicode.GetBytes(Message));
        write.Write((byte)0);
        write.Write((byte)0);
        write.Write(1);
        write.Write(Done(error: true));
        return body.ToArray();
    }

    private static byte[] Done(bool error = false) => [0xfd, (byte)(error ? 2 : 0), 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
}
