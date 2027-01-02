using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Passenger.Tests.Forms;

/// <summary>A print server that prints nothing: as much of IPP (RFC 8010 and 8011) as CUPS' own library asks of the system's, on this machine alone. It has one queue,
/// takes each document sent there and keeps it, or refuses it in words of its own.</summary>
internal sealed class StandInCups : IAsyncDisposable
{
    public const string Queue = "stand-in";

    /// <summary>What it says of a document it won't take.</summary>
    public const string Refusal = "The stand-in is out of paper";

    private const byte OperationGroup = 1, JobGroup = 2, EndOfGroups = 3, PrinterGroup = 4, Integer = 0x21, Truth = 0x22, Choice = 0x23, Range = 0x33, Words = 0x41, Name = 0x42, Keyword = 0x44, Uri = 0x45, Charset = 0x47, Language = 0x48, MediaType = 0x49;

    private const int PrintJob = 0x2, ValidateJob = 0x4, CreateJob = 0x5, SendDocument = 0x6, JobAttributes = 0x9, PrinterAttributes = 0xB, DefaultPrinter = 0x4001, Printers = 0x4002, NotFound = 0x406, NotAccepting = 0x506;

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource ended = new();
    private readonly Task serves;

    public StandInCups()
    {
        listener.Start();
        serves = ServeAsync();
    }

    public string Address => $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture)}";

    public bool Refuses { get; set; }

    /// <summary>The documents sent, and what each job was asked with: an attribute's name and its value.</summary>
    public ConcurrentQueue<byte[]> Documents { get; } = new();

    public ConcurrentQueue<Dictionary<string, string>> Jobs { get; } = new();

    private async Task ServeAsync()
    {
        List<Task> each = [];
        try
        {
            while (true)
            {
                each.Add(AnswerAsync(await listener.AcceptTcpClientAsync(ended.Token)));
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            await Task.WhenAll(each);
        }
    }

    /// <summary>One connection's requests, one after another, until the other end lets go.</summary>
    private async Task AnswerAsync(TcpClient client)
    {
        using TcpClient held = client;
        try
        {
            await using NetworkStream answers = client.GetStream();
            await using BufferedStream stream = new(answers);
            while (await HeadAsync(stream) is { } head)
            {
                if (head.Contains("expect: 100-continue", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteAsync(answers, Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"));
                }
                byte[] answer = Answer(await BodyAsync(stream, head));
                await WriteAsync(answers, [.. Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/ipp\r\nContent-Length: {answer.Length.ToString(CultureInfo.InvariantCulture)}\r\n\r\n"), .. answer]);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException)
        {
            // The program let go in the middle of a word, or the test is over.
        }
    }

    private async Task WriteAsync(Stream stream, byte[] bytes)
    {
        await stream.WriteAsync(bytes, ended.Token);
        await stream.FlushAsync(ended.Token);
    }

    private async Task<string?> LineAsync(Stream stream)
    {
        List<byte> line = [];
        byte[] one = new byte[1];
        while (await stream.ReadAsync(one, ended.Token) == 1)
        {
            if (one[0] == '\n')
            {
                return Encoding.ASCII.GetString([.. line]).TrimEnd('\r');
            }
            line.Add(one[0]);
        }
        return null;
    }

    private async Task<string?> HeadAsync(Stream stream)
    {
        StringBuilder head = new();
        while (await LineAsync(stream) is { } line)
        {
            if (line.Length == 0 && head.Length > 0)
            {
                return head.ToString();
            }
            head.Append(line).Append('\n');
        }
        return null;
    }

    private async Task<byte[]> BodyAsync(Stream stream, string head)
    {
        const string Length = "content-length:";
        if (head.Split('\n').FirstOrDefault(line => line.StartsWith(Length, StringComparison.OrdinalIgnoreCase)) is { } sized)
        {
            return await ExactlyAsync(stream, int.Parse(sized[Length.Length..], CultureInfo.InvariantCulture));
        }
        List<byte> body = [];
        while (await LineAsync(stream) is { } chunk && int.Parse(chunk, NumberStyles.HexNumber, CultureInfo.InvariantCulture) is > 0 and int size)
        {
            body.AddRange(await ExactlyAsync(stream, size));
            await LineAsync(stream);
        }
        await LineAsync(stream);
        return [.. body];
    }

    private async Task<byte[]> ExactlyAsync(Stream stream, int size)
    {
        byte[] bytes = new byte[size];
        await stream.ReadExactlyAsync(bytes, ended.Token);
        return bytes;
    }

    private byte[] Answer(byte[] asked)
    {
        int operation = BinaryPrimitives.ReadUInt16BigEndian(asked.AsSpan(2)), at = 8;
        Dictionary<string, string> given = Read(asked, ref at);
        if (operation is PrinterAttributes && !given.GetValueOrDefault("printer-uri", string.Empty).EndsWith(Queue, StringComparison.Ordinal))
        {
            return Said(NotFound, asked, []);
        }
        switch (operation)
        {
            case DefaultPrinter or Printers or PrinterAttributes:
                return Said(0, asked, [PrinterGroup, .. Described()]);
            case CreateJob or PrintJob when Refuses:
                return Said(NotAccepting, asked, []);
            case CreateJob or PrintJob:
                Jobs.Enqueue(given);
                break;
            case not (SendDocument or ValidateJob or JobAttributes):
                return Said(NotFound, asked, []);
        }
        if (operation is SendDocument or PrintJob)
        {
            Documents.Enqueue(asked[at..]);
        }
        const int Pending = 3;
        return Said(0, asked, [JobGroup, .. Value(Integer, "job-id", 7), .. Value(Uri, "job-uri", $"ipp://{Address}/jobs/7"), .. Value(Choice, "job-state", Pending), .. Value(Keyword, "job-state-reasons", "none")]);
    }

    /// <summary>The attributes of a request by their names, the last of a name that has several; what comes after them begins at <paramref name="at"/>.</summary>
    private static Dictionary<string, string> Read(byte[] asked, ref int at)
    {
        const byte FirstValue = 0x10;
        Dictionary<string, string> read = [];
        string name = string.Empty;
        while (asked[at] is var tag && tag != EndOfGroups)
        {
            at++;
            if (tag < FirstValue)
            {
                continue;
            }
            string named = Encoding.UTF8.GetString(Counted(asked, ref at));
            name = named.Length > 0 ? named : name;
            byte[] value = Counted(asked, ref at);
            read[name] = tag is Integer or Choice ? BinaryPrimitives.ReadInt32BigEndian(value).ToString(CultureInfo.InvariantCulture) : Encoding.UTF8.GetString(value);
        }
        at++;
        return read;
    }

    private static byte[] Counted(byte[] asked, ref int at)
    {
        int length = BinaryPrimitives.ReadUInt16BigEndian(asked.AsSpan(at));
        at += 2 + length;
        return asked[(at - length)..at];
    }

    private static byte[] Said(int status, byte[] asked, byte[] groups) =>
    [
        2, 0, (byte)(status >> 8), (byte)status, .. asked[4..8], OperationGroup, .. Value(Charset, "attributes-charset", "utf-8"), .. Value(Language, "attributes-natural-language", "en"),
        .. status == 0 ? [] : Value(Words, "status-message", Refusal), .. groups, EndOfGroups,
    ];

    /// <summary>The queue: two papers and one of its own, in color, on both sides unless somebody says otherwise.</summary>
    private byte[] Described()
    {
        const int Idle = 3, Local = 0x4 | 0x8, Most = 99;
        byte[] copies = new byte[8], yes = [1];
        BinaryPrimitives.WriteInt32BigEndian(copies, 1);
        BinaryPrimitives.WriteInt32BigEndian(copies.AsSpan(4), Most);
        return
        [
            .. Value(Name, "printer-name", Queue), .. Value(Uri, "printer-uri-supported", $"ipp://{Address}/printers/{Queue}"), .. Value(Uri, "device-uri", $"ipp://{Address}/printers/{Queue}"), .. Value(Words, "printer-info", "A stand-in"),
            .. Value(Words, "printer-make-and-model", "None"), .. Value(Choice, "printer-state", Idle), .. Value(Keyword, "printer-state-reasons", "none"), .. Value(Truth, "printer-is-accepting-jobs", yes), .. Value(Choice, "printer-type", Local),
            .. Value(Keyword, "ipp-versions-supported", "2.0"), .. Value(MediaType, "document-format-supported", "application/pdf"), .. Value(MediaType, "document-format-default", "application/pdf"),
            .. Value(Keyword, "media-supported", "iso_a4_210x297mm", "na_letter_8.5x11in", "custom_slip_100x150mm"), .. Value(Keyword, "media-default", "iso_a4_210x297mm"),
            .. Value(Keyword, "sides-supported", "one-sided", "two-sided-long-edge", "two-sided-short-edge"), .. Value(Keyword, "sides-default", "two-sided-long-edge"),
            .. Value(Keyword, "print-color-mode-supported", "monochrome", "color"), .. Value(Keyword, "print-color-mode-default", "color"), .. Value(Range, "copies-supported", copies),
            .. Value(Keyword, "job-creation-attributes-supported", "copies", "media", "sides", "print-color-mode", "multiple-document-handling"), .. Value(Choice, "operations-supported", PrintJob, ValidateJob, CreateJob, SendDocument, JobAttributes, PrinterAttributes),
        ];
    }

    private static byte[] Value(byte tag, string name, params string[] values) => [.. values.SelectMany((value, i) => Value(tag, i == 0 ? name : string.Empty, Encoding.UTF8.GetBytes(value)))];

    private static byte[] Value(byte tag, string name, params int[] values) =>
        [.. values.SelectMany((value, i) => Value(tag, i == 0 ? name : string.Empty, [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]))];

    private static byte[] Value(byte tag, string name, byte[] value)
    {
        byte[] named = Encoding.UTF8.GetBytes(name);
        return [tag, (byte)(named.Length >> 8), (byte)named.Length, .. named, (byte)(value.Length >> 8), (byte)value.Length, .. value];
    }

    public async ValueTask DisposeAsync()
    {
        await ended.CancelAsync();
        listener.Stop();
        await serves;
        ended.Dispose();
    }
}
