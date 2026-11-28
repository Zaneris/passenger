using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Debugger.Relay;

/// <summary>One argument of a call through the relay: a number, bytes the callee reads, room it writes, both, or room
/// for interface pointers it hands back (each with its object's identity).</summary>
internal readonly record struct RelayArg(RelayArgKind Kind, ulong Value, byte[]? Bytes, int Size)
{
    public static RelayArg Number(ulong value) => new(RelayArgKind.Number, value, null, 0);
    public static RelayArg Out(int size) => new(RelayArgKind.Out, 0, null, size);
    public static RelayArg In(byte[] bytes) => new(RelayArgKind.In, 0, bytes, bytes.Length);
    public static RelayArg InOut(byte[] bytes) => new(RelayArgKind.InOut, 0, bytes, bytes.Length);
    public static RelayArg Objects(int count) => new(RelayArgKind.Objects, 0, null, count);
}

internal enum RelayArgKind : byte
{
    Number = 0,
    Out = 1,
    In = 2,
    InOut = 3,
    Objects = 4,
}

/// <summary>An interface pointer in the app, and the pointer to its IUnknown, which is its identity.</summary>
internal readonly record struct RemotePointer(ulong Pointer, ulong Identity);

/// <summary>A call's answer: its HRESULT, and what came back for each argument that brings something back, in order.</summary>
internal sealed record RelayReply(int Hr, IReadOnlyList<byte[]> Outs, IReadOnlyList<RemotePointer[]> Objects);

/// <summary>A managed callback the runtime made in the app: which callback interface (1 to 4), its method's place, and
/// its arguments as the relay sent them.</summary>
internal sealed record RelayEvent(int Interface, int Slot, byte[] Body, int Offset);

/// <summary>What the stand-ins need of the relay: calls answered in turn, and releases of the app's objects, which need no
/// answer.</summary>
internal interface IRelayLink
{
    ulong Callback { get; }

    BlockingCollection<RelayEvent> Events { get; }

    RelayReply Call(ulong obj, uint slot, IReadOnlyList<RelayArg> args);

    /// <summary>Lets go of one reference to an object in the app, sent with the next call or once enough wait.</summary>
    void Release(ulong pointer);

    /// <summary>Ends the link to a relay that said what no relay of Passenger's says, saying why: nothing more of it is
    /// read, and the session ends as at the app's end.</summary>
    void Broken(string why);

    /// <summary>The round trips and the time waited for their answers since the last tally.</summary>
    (int Trips, double WaitedMs) TakeTally();
}

/// <summary>The stream to Passenger's relay inside an app: calls, each answered in turn, and the runtime's callbacks,
/// which come whenever the app makes them and are handed on in order. Releases go unanswered, in batches written just
/// before a call, so letting go costs no round trip.</summary>
internal sealed class RelayConnection : IDisposable, IRelayLink
{
    private const int ReleasesSentAlone = 256;

    /// <summary>The longest frame the relay sends: a call's answer brings back no more than the call made room for.</summary>
    internal const int LongestFrame = 64 << 20;
    private readonly Stream _stream;
    private readonly Lock _writing = new();
    private readonly PendingRequests<string, byte[]> _pending = new();
    private readonly BlockingCollection<RelayEvent> _events = new();
    private readonly Action<string>? _log;
    private long _waited;
    private int _answered;
    private int _tallied;
    private readonly List<ulong> _releases = [];
    private long _talliedWait;
    private volatile bool _ended;

    public uint ProcessId { get; }
    public ulong CorDebug { get; }
    public ulong Callback { get; }

    /// <summary>The runtime's callbacks, as they come; done once the connection ends.</summary>
    public BlockingCollection<RelayEvent> Events => _events;

    /// <summary>The relay at the other end of <paramref name="stream"/>, which the connection owns: given
    /// <paramref name="token"/>, its hello read, and its frames read from then on.</summary>
    internal RelayConnection(Stream stream, string? token, Action<string>? log)
    {
        _stream = stream;
        _log = log;
        if (token is not null)
        {
            // The relay says nothing to a client that does not first give the token the app's environment gave it.
            byte[] said = [4, .. System.Text.Encoding.ASCII.GetBytes(token)];
            byte[] header = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)said.Length + 4);
            _stream.Write(header);
            _stream.Write(said);
        }
        byte[] hello = ReadFrame(out uint id) ?? throw new LinkBrokenException(DebuggerWords.RelayClosedBeforeHello);
        if (id != 0 || hello[0] != 0x80)
        {
            throw new LinkBrokenException(DebuggerWords.RelayNoHello);
        }
        ProcessId = BinaryPrimitives.ReadUInt32LittleEndian(hello.AsSpan(1));
        CorDebug = BinaryPrimitives.ReadUInt64LittleEndian(hello.AsSpan(5));
        Callback = BinaryPrimitives.ReadUInt64LittleEndian(hello.AsSpan(13));
        Thread reader = new(ReadAll) { IsBackground = true, Name = "Passenger relay reader" };
        reader.Start();
    }

    /// <summary>Connects to a relay at host:port (adb forwards a local port to the app's socket), or at the Unix socket a
    /// path names (a Mac Catalyst app's, in its container), giving it <paramref name="token"/>, waiting up to
    /// <paramref name="within"/> for the app to start listening.</summary>
    public static RelayConnection Connect(string address, string? token, TimeSpan within, Action<string>? log)
    {
        EndPoint at = EndPointOf(address);
        Deadline deadline = Deadline.In(within);
        while (true)
        {
            Socket socket = at is UnixDomainSocketEndPoint
                ? new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
                : new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                socket.Connect(at);
                return new RelayConnection(new NetworkStream(socket, ownsSocket: true), token, log);
            }
            catch (Exception notYet) when (notYet is SocketException or IOException && !deadline.Passed)
            {
                // adb accepts the forward before the app listens, then closes it; a socket file is there only once it listens.
                socket.Dispose();
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>Where a relay is reached: a Unix socket for a path (on Windows a drive's too), else host:port, a bare port
    /// being the loopback's.</summary>
    internal static EndPoint EndPointOf(string address)
    {
        if (address.StartsWith('/') || Path.IsPathFullyQualified(address))
        {
            return new UnixDomainSocketEndPoint(address);
        }
        int colon = address.LastIndexOf(':');
        string host = colon > 0 ? address[..colon] : "127.0.0.1";
        int port = int.Parse(address[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        return IPAddress.TryParse(host, out IPAddress? ip) ? new IPEndPoint(ip, port) : new DnsEndPoint(host, port);
    }

    public RelayReply Call(ulong obj, uint slot, IReadOnlyList<RelayArg> args)
    {
        using MemoryStream body = new();
        Span<byte> number = stackalloc byte[8];
        body.WriteByte(1);
        BinaryPrimitives.WriteUInt64LittleEndian(number, obj);
        body.Write(number);
        BinaryPrimitives.WriteUInt32LittleEndian(number, slot);
        body.Write(number[..4]);
        body.WriteByte((byte)args.Count);
        foreach (RelayArg arg in args)
        {
            body.WriteByte((byte)arg.Kind);
            if (arg.Kind == RelayArgKind.Number)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(number, arg.Value);
                body.Write(number);
                continue;
            }
            BinaryPrimitives.WriteUInt32LittleEndian(number, (uint)arg.Size);
            body.Write(number[..4]);
            if (arg.Bytes is { } bytes && arg.Kind is RelayArgKind.In or RelayArgKind.InOut)
            {
                body.Write(bytes);
            }
        }
        byte[] answer = Ask("a call", body.ToArray());
        if (answer.Length < 4)
        {
            throw Refused($"it answered a call with {answer.Length} bytes, short of its HRESULT");
        }
        int hr = BinaryPrimitives.ReadInt32LittleEndian(answer);
        int at = 4;
        List<byte[]> outs = [];
        List<RemotePointer[]> objects = [];
        // A call the relay refused unmade comes back as its HRESULT alone: its rooms as they were made, empty.
        bool unmade = answer.Length == 4;
        foreach (RelayArg arg in args)
        {
            if (unmade)
            {
                if (arg.Kind is RelayArgKind.Out or RelayArgKind.InOut)
                {
                    outs.Add(new byte[arg.Size]);
                }
                else if (arg.Kind == RelayArgKind.Objects)
                {
                    objects.Add(new RemotePointer[arg.Size]);
                }
            }
            else if (arg.Kind is RelayArgKind.Out or RelayArgKind.InOut)
            {
                // The relay answers each room at the size it was asked for: any other would be written past the caller's.
                int size = Counted(answer, at);
                if (size != arg.Size || answer.Length - at - 4 < size)
                {
                    throw Refused($"it answered a room of {size} bytes, in {answer.Length - at - 4} left of its answer, where {arg.Size} were asked for");
                }
                outs.Add(answer.AsSpan(at + 4, size).ToArray());
                at += 4 + size;
            }
            else if (arg.Kind == RelayArgKind.Objects)
            {
                int count = Counted(answer, at);
                if (count < 0 || count > arg.Size || (answer.Length - at - 4) / 16 < count)
                {
                    throw Refused($"it answered {Numbers.Said(count)} objects, in {Numbers.Said(answer.Length - at - 4)} bytes left of its answer, where room was made for {Numbers.Said(arg.Size)}");
                }
                at += 4;
                RemotePointer[] pointers = new RemotePointer[count];
                for (int i = 0; i < count; i++, at += 16)
                {
                    pointers[i] = new(BinaryPrimitives.ReadUInt64LittleEndian(answer.AsSpan(at)), BinaryPrimitives.ReadUInt64LittleEndian(answer.AsSpan(at + 8)));
                }
                objects.Add(pointers);
            }
        }
        return new RelayReply(hr, outs, objects);
    }

    /// <summary>The count at <paramref name="at"/> in an answer, or the refusal of one that ends before it.</summary>
    private int Counted(byte[] answer, int at) =>
        answer.Length - at >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(answer.AsSpan(at)) : throw Refused($"its answer ends at byte {answer.Length}, short of a count");

    /// <summary>A call's answer no relay of Passenger's gives: the link ended (<see cref="Broken"/>), and the call failed.</summary>
    private LinkBrokenException Refused(string why)
    {
        Broken(why);
        return new LinkBrokenException(DebuggerWords.RelayBroken(why));
    }

    public void Broken(string why)
    {
        _log?.Invoke($"The app's relay is broken, so its session ends: {why}");
        _stream.Dispose();
    }

    /// <summary>Lets the app's runtime go on with its start: the debugger has taken hold of it.</summary>
    public void Go() => Ask("its go-ahead", [2]);

    public void Release(ulong pointer)
    {
        if (pointer == 0 || _ended)
        {
            return;
        }
        lock (_writing)
        {
            _releases.Add(pointer);
            if (_releases.Count >= ReleasesSentAlone)
            {
                WriteReleases();
            }
        }
    }

    /// <summary>Every release waiting, as one frame the relay answers nothing to: called under the write lock.</summary>
    private void WriteReleases()
    {
        if (_releases.Count == 0)
        {
            return;
        }
        byte[] frame = new byte[8 + 1 + 4 + _releases.Count * 8];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)frame.Length - 4);
        frame[8] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(9), (uint)_releases.Count);
        for (int i = 0; i < _releases.Count; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(13 + i * 8), _releases[i]);
        }
        _releases.Clear();
        try
        {
            _stream.Write(frame);
        }
        catch (Exception gone) when (gone is IOException or SocketException or ObjectDisposedException)
        {
            _log?.Invoke($"Releases could not reach the relay: {gone.Message}");
        }
    }

    /// <summary>The relay's answer to <paramref name="body"/>, the frame numbered as its request; failed at once where the
    /// relay's stream has ended, whatever a write into it still takes.</summary>
    private byte[] Ask(string what, byte[] body)
    {
        (int id, Task<byte[]> answer) = _pending.Add(what);
        if (id % 500 == 0)
        {
            _log?.Invoke($"Relay calls so far: {id}, waiting {Durations.Said(Stopwatch.GetElapsedTime(0, Interlocked.Read(ref _waited)) / Math.Max(1, _answered))} for each answer");
        }
        byte[] header = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)body.Length + 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)id);
        try
        {
            lock (_writing)
            {
                WriteReleases();
                _stream.Write(header);
                _stream.Write(body);
            }
        }
        catch (Exception gone) when (gone is IOException or SocketException or ObjectDisposedException)
        {
            _pending.Forget(id, answer);
            throw;
        }
        long asked = Stopwatch.GetTimestamp();
        // Synchronous as the engine's calls into ICorDebug are: the reader's own thread ends the answer, never one held here.
        Blocking.Until(answer);
        Interlocked.Add(ref _waited, Stopwatch.GetTimestamp() - asked);
        Interlocked.Increment(ref _answered);
        return answer.IsCompletedSuccessfully ? answer.Result : throw answer.Exception!.InnerException!;
    }

    private void ReadAll()
    {
        try
        {
            while (ReadFrame(out uint id) is { } frame)
            {
                if (id == 0 && frame.Length > 3 && frame[0] == 0x81)
                {
                    _events.Add(new RelayEvent(frame[1], frame[2], frame, 4));
                }
                else
                {
                    _pending.Answer((int)id, frame);
                }
            }
        }
        catch (Exception gone) when (gone is IOException or SocketException or ObjectDisposedException)
        {
            _log?.Invoke($"The relay's stream ended: {gone.Message}");
        }
        Action? told;
        lock (_writing)
        {
            _ended = true;
            told = _gone;
        }
        _events.CompleteAdding();
        _pending.End(asked => new LinkBrokenException(DebuggerWords.RelayWentAway(asked)));
        told?.Invoke();
    }

    private Action? _gone;

    /// <summary>Tells <paramref name="told"/> once the stream has ended (the app gone with it), at once where it has already.</summary>
    public void WhenGone(Action told)
    {
        bool already;
        lock (_writing)
        {
            _gone = told;
            already = _ended;
        }
        if (already)
        {
            told();
        }
    }

    private byte[]? ReadFrame(out uint id)
    {
        id = 0;
        byte[] header = new byte[8];
        if (!Fill(header))
        {
            return null;
        }
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        id = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        if (length is < 5 or > LongestFrame)
        {
            throw new LinkBrokenException(DebuggerWords.RelayFrameSize(length.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        byte[] body = new byte[length - 4];
        return Fill(body) ? body : null;
    }

    private bool Fill(byte[] buffer)
    {
        int at = 0;
        while (at < buffer.Length)
        {
            int read = _stream.Read(buffer, at, buffer.Length - at);
            if (read == 0)
            {
                return false;
            }
            at += read;
        }
        return true;
    }

    public bool Ended => _ended;

    public (int Trips, double WaitedMs) TakeTally()
    {
        int answered = Volatile.Read(ref _answered);
        long waited = Interlocked.Read(ref _waited);
        int trips = answered - Interlocked.Exchange(ref _tallied, answered);
        long since = waited - Interlocked.Exchange(ref _talliedWait, waited);
        return (trips, Stopwatch.GetElapsedTime(0, since).TotalMilliseconds);
    }

    public void Dispose() => _stream.Dispose();
}
