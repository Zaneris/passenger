using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Passenger.App.Database;

namespace Passenger.Tests;

/// <summary>A PostgreSQL, MySQL or SQL Server on a loopback port that takes a client as far as the password or token it signs
/// in with and then turns it away, keeping what came: every byte as it crossed the network, and what the server itself read,
/// within SSL where it has a certificate. It asks PostgreSQL's and MySQL's clients for the password as it is, as the clouds'
/// servers do.</summary>
public sealed class StandInSignIn : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource end = new();
    private readonly DatabaseKind kind;
    private readonly SslStreamCertificateContext? certificate;
    private readonly Lock gate = new();
    private readonly List<byte> crossed = [];
    private readonly List<byte> read = [];
    private readonly Task accepting;

    /// <summary>Whether a SQL Server asks a login for a Microsoft Entra ID token, as Azure's does.</summary>
    public bool AsksForToken { get; init; }

    /// <summary>Listens, with SSL where <paramref name="chain"/> gives its certificate, then those that signed it.</summary>
    public StandInSignIn(DatabaseKind kind, params X509Certificate2[] chain)
    {
        this.kind = kind;
        certificate = chain.Length == 0 ? null : Presented(chain[0], chain[1..]);
        listener.Start();
        accepting = Waiting.Apart(AcceptAsync);
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>How many clients have come.</summary>
    public int Times => Volatile.Read(ref times);

    private int times;

    /// <summary>Whether a secret crossed the network as it is, for anyone on the way to read.</summary>
    public bool Crossed(string secret) => Holds(crossed, secret);

    /// <summary>Whether the server was given a secret, within SSL or not.</summary>
    public bool Given(string secret) => Holds(read, secret);

    public void Dispose()
    {
        end.Cancel();
        listener.Stop();
        Assert.True(Ui.Pumped(() => accepting.IsCompleted, TimeSpan.FromSeconds(10), scaled: false), "The server a sign-in went to did not stop");
        end.Dispose();
        LeavesNoCertificate();
    }

    /// <summary>An authority's name, this run's own.</summary>
    public static string Authority { get; } = "Passenger Test Authority " + Guid.NewGuid().ToString("N")[..8];

    /// <summary>What a server presents: its certificate, with those that signed it, but on Windows, where .NET would put them in
    /// the person's certificate store to send them, and leave them there.</summary>
    public static SslStreamCertificateContext Presented(X509Certificate2 certificate, X509Certificate2[] signers) =>
        SslStreamCertificateContext.Create(certificate, OperatingSystem.IsWindows() ? null : [.. signers], offline: true);

    /// <summary>Holds Windows' certificate stores, this person's and this machine's, to none of a certificate this run made.</summary>
    public static void LeavesNoCertificate()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        foreach ((StoreLocation place, StoreName name) in from place in Enum.GetValues<StoreLocation>() from name in Enum.GetValues<StoreName>() select (place, name))
        {
            using X509Store store = new(name, place);
            try
            {
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            }
            catch (CryptographicException)
            {
                // No such store here.
                continue;
            }
            string[] left = [.. store.Certificates.Where(c => c.Subject.Contains(Authority, StringComparison.Ordinal) || c.Issuer.Contains(Authority, StringComparison.Ordinal)).Select(c => $"{c.Subject} ({c.Thumbprint})")];
            Assert.True(left.Length == 0, $"A test left its certificates in Windows' store {place}\\{name}, whose owner never asked for them: {string.Join(", ", left)}");
        }
    }

    /// <summary>A certificate for a host, signed by <paramref name="by"/> (itself where none is given), an authority's where
    /// <paramref name="host"/> is null; one past its time where <paramref name="expired"/>, and one that names
    /// <paramref name="by"/> as its signer but is signed by another key where <paramref name="forged"/>;
    /// a client's, no server's, where <paramref name="forClients"/>.</summary>
    public static X509Certificate2 Certificate(string name, string? host, X509Certificate2? by = null, bool expired = false, bool forged = false, bool forClients = false)
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest asked = new($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        asked.CertificateExtensions.Add(new X509BasicConstraintsExtension(host is null, false, 0, true));
        asked.CertificateExtensions.Add(new X509KeyUsageExtension(host is null ? X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign
            : X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        if (host is not null)
        {
            SubjectAlternativeNameBuilder names = new();
            names.AddDnsName(host);
            asked.CertificateExtensions.Add(names.Build());
            asked.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(forClients ? "1.3.6.1.5.5.7.3.2" : "1.3.6.1.5.5.7.3.1")], false));
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using X509Certificate2 made = by is null ? asked.CreateSelfSigned(now.AddDays(-2), now.AddDays(90)) : Signed();
        // Windows serves SSL by no key held in memory alone.
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);

        X509Certificate2 Signed()
        {
            using RSA signs = forged ? RSA.Create(2048) : by!.GetRSAPrivateKey()!;
            using X509Certificate2 alone = asked.Create(by!.SubjectName, X509SignatureGenerator.CreateForRSA(signs, RSASignaturePadding.Pkcs1),
                expired ? by.NotBefore : now.AddHours(-1), expired ? by.NotBefore.AddMinutes(10) : by.NotAfter.AddHours(-1), RandomNumberGenerator.GetBytes(8));
            return alone.CopyWithPrivateKey(key);
        }
    }

    /// <summary>A password is UTF-8 text but in SQL Server's login, which holds it as UTF-16, a password's bytes each turned.</summary>
    private bool Holds(List<byte> bytes, string secret)
    {
        byte[] text = kind == DatabaseKind.SqlServer ? Encoding.Unicode.GetBytes(secret) : Encoding.UTF8.GetBytes(secret);
        byte[] turned = [.. text.Select(b => (byte)(((b << 4) | (b >> 4)) ^ 0xa5))];
        lock (gate)
        {
            byte[] all = [.. bytes];
            return all.AsSpan().IndexOf(text) >= 0 || kind == DatabaseKind.SqlServer && all.AsSpan().IndexOf(turned) >= 0;
        }
    }

    private void Keep(List<byte> into, byte[] bytes)
    {
        lock (gate)
        {
            into.AddRange(bytes);
        }
    }

    /// <summary>Takes each client as it comes, beside one that says nothing yet.</summary>
    private async Task AcceptAsync()
    {
        List<Task> serving = [];
        try
        {
            while (!end.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(end.Token);
                Interlocked.Increment(ref times);
                serving.Add(Waiting.Apart(() => ServeAsync(client)));
            }
        }
        catch (Exception stopped) when (stopped is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // The test is over.
        }
        await Task.WhenAll(serving);
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                await using Network network = new(client.GetStream(), bytes => Keep(crossed, bytes));
                await (kind switch
                {
                    DatabaseKind.SqlServer => SqlServerAsync(network),
                    DatabaseKind.MySql => MySqlAsync(network),
                    _ => PostgresAsync(network),
                });
            }
            catch (Exception gone) when (gone is OperationCanceledException or IOException or SocketException or ObjectDisposedException or AuthenticationException)
            {
                // The client went, as one refusing the server does.
            }
        }
    }

    private async Task<SslStream> EncryptedAsync(Stream within)
    {
        SslStream encrypted = new(within);
        await encrypted.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificateContext = certificate, EnabledSslProtocols = SslProtocols.Tls12 }, end.Token);
        return encrypted;
    }

    private async Task PostgresAsync(Stream network)
    {
        const int AskSsl = 80877103, AskGss = 80877104;
        Stream stream = network;
        while (true)
        {
            byte[] startup = await ReadAsync(stream, BinaryPrimitives.ReadInt32BigEndian(await ReadAsync(stream, 4)) - 4);
            int asked = BinaryPrimitives.ReadInt32BigEndian(startup);
            if (asked is not (AskSsl or AskGss))
            {
                break;
            }
            bool takes = asked == AskSsl && certificate is not null;
            await stream.WriteAsync(takes ? "S"u8.ToArray() : "N"u8.ToArray(), end.Token);
            stream = takes ? await EncryptedAsync(stream) : stream;
        }
        // AuthenticationCleartextPassword, then the client's PasswordMessage.
        await stream.WriteAsync(new byte[] { (byte)'R', 0, 0, 0, 8, 0, 0, 0, 3 }, end.Token);
        byte[] head = await ReadAsync(stream, 5);
        Keep(read, await ReadAsync(stream, BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(1)) - 4));
        byte[] refused = [.. "SFATAL\0VFATAL\0C28P01\0Mturned away\0\0"u8];
        byte[] length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, refused.Length + 4);
        await stream.WriteAsync((byte[])[(byte)'E', .. length, .. refused], end.Token);
    }

    private async Task MySqlAsync(Stream network)
    {
        const int Ssl = 0x0800, Protocol41 = 0x0200, Secure = 0x8000, Plugin = 0x0008;
        int low = 0x0001 | Protocol41 | Secure | 0x0008 | 0x2000 | (certificate is null ? 0 : Ssl);
        byte[] zeros = new byte[10];
        await PacketAsync(network, 0, [10, .. "8.4.0\0"u8, 1, 0, 0, 0, .. "abcdefgh"u8, 0, (byte)low, (byte)(low >> 8), 45, 2, 0, Plugin, 0, 21, .. zeros, .. "ijklmnopqrst\0"u8, .. "caching_sha2_password\0"u8]);
        Stream stream = network;
        (byte turn, byte[] answer) = await PacketAsync(stream);
        if (answer.Length == 32 && certificate is not null)
        {
            stream = await EncryptedAsync(network);
            (turn, answer) = await PacketAsync(stream);
        }
        Keep(read, answer);
        await PacketAsync(stream, (byte)(turn + 1), [0xfe, .. "mysql_clear_password\0"u8, 0]);
        (turn, answer) = await PacketAsync(stream);
        Keep(read, answer);
        await PacketAsync(stream, (byte)(turn + 1), [0xff, 0x15, 0x04, .. "#28000turned away"u8]);
    }

    private async Task<(byte Turn, byte[] Body)> PacketAsync(Stream stream)
    {
        byte[] head = await ReadAsync(stream, 4);
        return (head[3], await ReadAsync(stream, head[0] | head[1] << 8 | head[2] << 16));
    }

    private async Task PacketAsync(Stream stream, byte turn, byte[] body) =>
        await stream.WriteAsync((byte[])[(byte)body.Length, (byte)(body.Length >> 8), (byte)(body.Length >> 16), turn, .. body], end.Token);

    private async Task SqlServerAsync(Stream network)
    {
        await TdsAsync(network);
        // VERSION, ENCRYPTION (required, or not supported), MARS off, FEDAUTHREQUIRED, their offsets big endian.
        await TdsAsync(network, [0, 0, 21, 0, 6, 1, 0, 27, 0, 1, 4, 0, 28, 0, 1, 6, 0, 29, 0, 1, 0xff, 16, 0, 0, 0, 0, 0, (byte)(certificate is null ? 2 : 3), 0, 1]);
        Stream stream = network;
        if (certificate is not null)
        {
            Handshake within = new(network);
            stream = await EncryptedAsync(within);
            within.Ended = true;
        }
        Keep(read, await TdsAsync(stream));
        if (AsksForToken)
        {
            await TdsAsync(stream, StandInSqlEntra.FedAuthInfo(StandInSqlEntra.Tenant, StandInSqlEntra.AzureSql));
            Keep(read, await TdsAsync(stream));
        }
        await TdsAsync(stream, [0xaa, 36, 0, .. BitConverter.GetBytes(18456), 1, 14, 11, 0, .. Encoding.Unicode.GetBytes("turned away"), 0, 0, 1, 0, 0, 0, 0xfd, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
    }

    private async Task<byte[]> TdsAsync(Stream stream)
    {
        List<byte> whole = [];
        byte[] head;
        do
        {
            head = await ReadAsync(stream, 8);
            whole.AddRange(await ReadAsync(stream, BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(2)) - 8));
        }
        while ((head[1] & 1) == 0);
        return [.. whole];
    }

    private async Task TdsAsync(Stream stream, byte[] body) => await stream.WriteAsync(Handshake.Packet(4, body), end.Token);

    private async Task<byte[]> ReadAsync(Stream stream, int count)
    {
        byte[] bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes, end.Token);
        return bytes;
    }

    /// <summary>A client's connection, each byte read of it told as it came.</summary>
    private class Network(Stream inner, Action<byte[]> came) : Stream
    {
        protected Stream Inner => inner;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancel) => inner.FlushAsync(cancel);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancel = default) => inner.WriteAsync(buffer, cancel);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            int got = await inner.ReadAsync(buffer, cancel);
            came(buffer[..got].ToArray());
            return got;
        }
    }

    /// <summary>SSL's handshake as SQL Server carries it, within prelogin packets until it has ended.</summary>
    private sealed class Handshake(Stream inner) : Network(inner, _ => { })
    {
        private int left;

        public bool Ended { get; set; }

        public static byte[] Packet(byte type, byte[] body)
        {
            byte[] packet = [type, 1, 0, 0, 0, 0, 1, 0, .. body];
            BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), checked((ushort)packet.Length));
            return packet;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancel = default)
        {
            if (Ended)
            {
                return await Inner.ReadAsync(buffer, cancel);
            }
            if (left == 0)
            {
                byte[] head = new byte[8];
                await Inner.ReadExactlyAsync(head, cancel);
                left = BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(2)) - 8;
            }
            int got = await Inner.ReadAsync(buffer[..Math.Min(left, buffer.Length)], cancel);
            left -= got;
            return got;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancel = default) =>
            Inner.WriteAsync(Ended ? buffer : Packet(0x12, buffer.ToArray()), cancel);
    }
}
