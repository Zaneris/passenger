using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Passenger.Tests;

/// <summary>A loopback TDS peer for SqlClient's real federated authentication exchange, with no SQL engine: prelogin, LOGIN7,
/// FEDAUTHINFO, the client's token and login's answer, then DONE with no rows to each query. It speaks TDS 8, its certificate
/// pinned by <see cref="ConnectionString"/>. Wire layouts checked against https://github.com/dotnet/SqlClient/blob/main/src/Microsoft.Data.SqlClient/src/Microsoft/Data/SqlClient/Parser/TdsParser.cs
/// (TryProcessFedAuthInfo, SendFedAuthToken, TryProcessLoginAck).</summary>
public sealed class StandInSqlEntra : IDisposable
{
    /// <summary>The server's own tenant, and the service Azure SQL names for its tokens.</summary>
    public const string Tenant = "01aa0000-0000-4000-8000-000000000001";
    public const string AzureSql = "https://database.windows.net/";

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource end = new();
    private readonly X509Certificate2 certificate;
    private readonly Task accepting;
    private readonly ConcurrentQueue<Task> serving = new();
    private volatile bool rejectLogin;
    private volatile string named = Tenant;
    private volatile string resource = AzureSql;
    private int open;

    public ConcurrentQueue<string> Tokens { get; } = new();
    public ConcurrentQueue<string> Heard { get; } = new();
    public bool RejectLogin { get => rejectLogin; set => rejectLogin = value; }

    /// <summary>The tenant and the service it names as a login begins.</summary>
    public string NamedTenant { get => named; set => named = value; }
    public string NamedResource { get => resource; set => resource = value; }

    /// <summary>The connections clients have open to it.</summary>
    public int Open => Volatile.Read(ref open);

    public string ConnectionString { get; }

    /// <summary>Listens, its certificate written into <paramref name="folder"/> for the connection string to pin.</summary>
    public StandInSqlEntra(string folder)
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest asked = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 made = asked.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        // Windows serves TLS by no key held in memory alone.
        certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null);
        TestFolders.Write(folder, "sql.crt", made.ExportCertificatePem());
        listener.Start();
        ConnectionString = $"Server=127.0.0.1,{((IPEndPoint)listener.LocalEndpoint).Port};Database=shop;Pooling=False;Connect Timeout=30;ConnectRetryCount=0;"
            + $"Encrypt=Strict;Server Certificate={Path.Combine(folder, "sql.crt")}";
        accepting = Waiting.Apart(AcceptAsync);
    }

    public void Dispose()
    {
        end.Cancel();
        listener.Stop();
        Ui.AwaitPumped(accepting, "the SQL stand-in stopped accepting");
        Ui.AwaitPumped(Task.WhenAll(serving), "the SQL stand-in's clients stopped");
        certificate.Dispose();
        end.Dispose();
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
        Interlocked.Increment(ref open);
        try
        {
            using (client)
            {
                await using Stream stream = await EncryptedAsync(client.GetStream());
                (byte type, _) = await ReadAsync(stream);
                if (type != 0x12)
                {
                    throw new InvalidOperationException($"Expected prelogin, got {type:X2}");
                }
                // VERSION, ENCRYPTION=NOT_SUPPORTED, MARS=off, FEDAUTHREQUIRED=yes. Offsets are big endian.
                await ReplyAsync(stream, [0, 0, 21, 0, 6, 1, 0, 27, 0, 1, 4, 0, 28, 0, 1, 6, 0, 29, 0, 1, 0xff,
                    16, 0, 0, 0, 0, 0, 2, 0, 1]);
                (type, _) = await ReadAsync(stream);
                if (type != 0x10)
                {
                    throw new InvalidOperationException($"Expected LOGIN7, got {type:X2}");
                }
                await ReplyAsync(stream, FedAuthInfo(NamedTenant, NamedResource));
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
        catch (Exception gone) when (gone is OperationCanceledException or IOException or SocketException or ObjectDisposedException
            or System.Security.Authentication.AuthenticationException)
        {
            Heard.Enqueue(gone.Message);
        }
        finally
        {
            Interlocked.Decrement(ref open);
        }
    }

    private async Task<Stream> EncryptedAsync(NetworkStream network)
    {
        SslStream encrypted = new(network);
        await encrypted.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate, ApplicationProtocols = [new("tds/8.0")] }, end.Token);
        return encrypted;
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

    /// <summary>What a server asks a login's token by: the authority of its tenant, and the service the token is for.</summary>
    public static byte[] FedAuthInfo(string tenant, string service)
    {
        byte[] authority = Encoding.Unicode.GetBytes($"https://login.windows.net/{tenant}/");
        byte[] resource = Encoding.Unicode.GetBytes(service);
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
