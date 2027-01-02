using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Passenger.Tests;

/// <summary>IBM Netezza's server on a loopback port of its own, far enough into its protocol for its driver to sign in, run
/// statements and cancel one: the driver's own statements as it opens end with no rows, and each other is the test's to
/// answer, with rows, or with the messages of an external table's transfer, by which a server has its client write or read a
/// file, whose every answering byte is kept (<see cref="SentBackAsync"/>).</summary>
internal sealed class StandInNetezza : IAsyncDisposable
{
    /// <summary>The handshake's last message, after which the server says whether the sign-in stands.</summary>
    private const short ClientDone = 1000;

    /// <summary>The handshake's messages that ask whether the server takes TLS, and have it begin.</summary>
    private const short AsksForTls = 11;
    private const short BeginsTls = 12;

    private const int Data = 1;
    private const int Done = 3;

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource end = new();
    private readonly Func<Client, string, Task> answer;
    private readonly X509Certificate2? certificate;
    private readonly TaskCompletionSource<byte[]> left = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task accepting;

    /// <param name="answer">Answers a statement, given the client that sent it; the statement's end is said after it.</param>
    /// <param name="setup">Whether the driver's own statements as it opens are the test's to answer too.</param>
    /// <param name="certificate">The certificate it takes TLS with; none where null, as it then takes none.</param>
    public StandInNetezza(Func<Client, string, Task> answer, bool setup = false, X509Certificate2? certificate = null)
    {
        this.answer = answer;
        this.certificate = certificate;
        Setup = setup;
        listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        accepting = Waiting.Apart(AcceptAsync);
    }

    public int Port { get; }

    /// <summary>A connection string to it, with a password that is no one's.</summary>
    public string ConnectionString => $"Host=127.0.0.1;Port={Port};Database=SALES;User=standin;Password=made-up";

    private bool Setup { get; }

    /// <summary>What the client asked for a transfer sent from then until it left, once it has.</summary>
    public Task<byte[]> SentBackAsync() => left.Task;

    private async Task AcceptAsync()
    {
        List<Task> serving = [];
        while (!end.IsCancellationRequested)
        {
            try
            {
                TcpClient client = await listener.AcceptTcpClientAsync(end.Token);
                serving.Add(ServeAsync(client));
            }
            catch (Exception gone) when (gone is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                break;
            }
        }
        await Task.WhenAll(serving);
    }

    /// <summary>One client from its handshake to its leaving: each part of the handshake taken as given, the sign-in too.</summary>
    private async Task ServeAsync(TcpClient accepted)
    {
        using TcpClient held = accepted;
        Client client = new(held.GetStream(), end.Token);
        try
        {
            while (true)
            {
                byte[] part = await client.ReadAsync(await client.ReadNumberAsync() - 4);
                short asked = BinaryPrimitives.ReadInt16BigEndian(part);
                if (asked == ClientDone)
                {
                    break;
                }
                if (asked == BeginsTls)
                {
                    await client.EncryptAsync(certificate!);
                }
                await client.SendAsync(asked == AsksForTls && certificate is not null ? "S"u8.ToArray() : "N"u8.ToArray());
            }
            // The sign-in taken, the session's number and key, by which one of its statements is cancelled, and its first end.
            await client.SendAsync([(byte)'R', 0, 0, 0, 0, (byte)'K', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 2, (byte)'Z', 0, 0, 0, 0, 0, 0, 0, 0]);
            for (int nth = 0; ; nth++)
            {
                string statement = await client.ReadStatementAsync();
                if (Setup || !Own(statement))
                {
                    await answer(client, statement);
                }
                await client.SendAsync(Client.Message('C', "SELECT"u8), [(byte)'Z', 0, 0, 0, 0]);
            }
        }
        catch (Exception gone) when (gone is IOException or SocketException or ObjectDisposedException or OperationCanceledException or AuthenticationException)
        {
            // The client left, or the stand-in ended.
        }
        finally
        {
            if (client.SentBack is { } sent)
            {
                left.TrySetResult([.. sent]);
            }
        }
    }

    /// <summary>Whether a statement is one the driver sends of its own accord as it opens, or to begin or end a transaction.</summary>
    private static bool Own(string statement) =>
        statement.StartsWith("set ", StringComparison.OrdinalIgnoreCase) || statement.StartsWith("select version()", StringComparison.Ordinal)
        || statement.StartsWith("select ascii(' ')", StringComparison.Ordinal) || statement.StartsWith("select feature ", StringComparison.Ordinal)
        || statement.StartsWith("select identifier_case", StringComparison.Ordinal) || statement is "BEGIN" or "begin" or "COMMIT" or "commit" or "ROLLBACK" or "rollback";

    public async ValueTask DisposeAsync()
    {
        await end.CancelAsync();
        listener.Stop();
        await accepting;
        end.Dispose();
    }

    /// <summary>A client signed in, as a statement's answer speaks to it.</summary>
    internal sealed class Client(NetworkStream plain, CancellationToken end)
    {
        private Stream stream = plain;

        /// <summary>Whether what it sends goes through TLS.</summary>
        public bool Encrypted => stream is SslStream;

        internal async Task EncryptAsync(X509Certificate2 certificate)
        {
            SslStream encrypted = new(stream);
            await encrypted.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, end);
            stream = encrypted;
        }

        /// <summary>The bytes the client sent since it was asked for a transfer, null before.</summary>
        public List<byte>? SentBack { get; private set; }

        /// <summary>Has the client make a file at <paramref name="path"/> and write <paramref name="content"/> into it, as an
        /// external table unloaded to its client does.</summary>
        public async Task WriteFileAsync(string path, string content)
        {
            byte[] name = Encoding.UTF8.GetBytes(path);
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            SentBack = [];
            await SendAsync([(byte)'u'], new byte[4 + 10 + 16], Number(name.Length), name);
            // The client's word that its file is open.
            await ReadAsync(4);
            await SendAsync([(byte)'U'], new byte[4 + 4], Number(Data), Number(bytes.Length), bytes, Number(Done));
        }

        /// <summary>Has the client send the file at <paramref name="path"/>, as an external table loaded from its client does.</summary>
        public async Task<string> ReadFileAsync(string path)
        {
            SentBack = [];
            await SendAsync([(byte)'l'], new byte[4 + 4], Encoding.Latin1.GetBytes(path), [0], Number(1));
            // The client's version of the transfer, then the rows' form and how much it sends at a time.
            await ReadAsync(4);
            await SendAsync(Number(1), Number(4096));
            StringBuilder sent = new();
            while (await ReadNumberAsync() == Data)
            {
                sent.Append(Encoding.UTF8.GetString(await ReadAsync(await ReadNumberAsync())));
            }
            return sent.ToString();
        }

        /// <summary>Has the client write a load's log, <paramref name="name"/>.nzlog in <paramref name="folder"/>.</summary>
        public Task WriteLogAsync(string folder, string name, string content)
        {
            byte[] into = Encoding.UTF8.GetBytes(folder);
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            SentBack = [];
            return SendAsync([(byte)'e'], new byte[4], Number(into.Length + 1), into, [0], Encoding.UTF8.GetBytes(name), [0], Number(1), Number(bytes.Length), bytes, Number(0));
        }

        /// <summary>The end of one statement's rows, where another's of the same text follow.</summary>
        public Task EndRowsAsync() => SendAsync(Message('C', "SELECT"u8));

        /// <summary>One column's rows of text.</summary>
        public async Task WriteRowsAsync(string column, params string[] rows)
        {
            byte[] name = Encoding.UTF8.GetBytes(column);
            // One column: its name, its type (varchar's), its size, its modifier and its format.
            await SendAsync(Message('T', [0, 1, .. name, 0, .. Number(1043), 0, 64, .. Number(-1), 0]));
            foreach (string row in rows)
            {
                byte[] value = Encoding.UTF8.GetBytes(row);
                await SendAsync(Message('D', [0x80, .. Number(value.Length + 4), .. value]));
            }
        }

        internal static byte[] Message(char kind, ReadOnlySpan<byte> content) => [(byte)kind, 0, 0, 0, 0, .. Number(content.Length), .. content];

        private static byte[] Number(int value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(bytes, value);
            return bytes;
        }

        internal Task SendAsync(params byte[][] parts) => stream.WriteAsync(parts.SelectMany(part => part).ToArray(), end).AsTask();

        internal async Task<byte[]> ReadAsync(int count)
        {
            byte[] bytes = new byte[count];
            for (int at = 0; at < count;)
            {
                int read = await stream.ReadAsync(bytes.AsMemory(at), end);
                if (read == 0)
                {
                    throw new EndOfStreamException();
                }
                SentBack?.AddRange(bytes.AsSpan(at, read));
                at += read;
            }
            return bytes;
        }

        internal async Task<int> ReadNumberAsync() => BinaryPrimitives.ReadInt32BigEndian(await ReadAsync(4));

        /// <summary>A statement as the driver sends it: its letter and number, then its text to a zero.</summary>
        internal async Task<string> ReadStatementAsync()
        {
            await ReadAsync(5);
            List<byte> text = [];
            while ((await ReadAsync(1))[0] is > 0 and byte next)
            {
                text.Add(next);
            }
            return Encoding.UTF8.GetString([.. text]);
        }
    }
}
