using System.Buffers.Binary;
using System.Net.Sockets;

namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>Several questions over one connection, as a client asks them that reads one answer while it still reads another
/// (MultipleActiveResultSets): each goes in frames of a lane of its own ([MC-SMP]). They are answered one after another, each whole, and an
/// answer waits here until its client has room for it. So a reader goes on with what it was given, whatever is written meanwhile.</summary>
internal sealed class Lanes(NetworkStream stream, Socket client)
{
    private const byte Mark = 0x53, Opens = 1, Takes = 2, Ends = 4, Holds = 8;

    /// <summary>How many frames a lane takes at a time before its other end says that there is room again.</summary>
    private const int Head = 16, Room = 4, Longest = 0x10000;

    private readonly Dictionary<int, Lane> open = [];
    private readonly Queue<Frame> waiting = [];
    private Lane? asked;
    private bool isGone;

    private readonly record struct Frame(byte Kind, int Lane, uint Number, uint Limit, byte[] Holds);

    /// <summary>One of them, written to a packet at a time.</summary>
    private sealed class Lane(Lanes lanes, int id) : Stream
    {
        private readonly Queue<byte[]> left = [];
        private uint sent, told = Room;

        public Writer Answer { get => field ??= new Writer(this); private set; }

        /// <summary>What has come of a question that isn't whole yet.</summary>
        public MemoryStream Question { get; } = new();

        /// <summary>The last frame the other end has room for, and the last that came from it.</summary>
        public uint Limit { get; set; }

        public uint Taken { get; set; }

        public bool IsStopped { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            left.Enqueue(buffer.AsSpan(offset, count).ToArray());
            Go();
        }

        /// <summary>Sends what waits, as far as there is room.</summary>
        public void Go()
        {
            while (left.Count > 0 && (int)(Limit - sent) > 0)
            {
                sent++;
                Send(Holds, left.Dequeue());
            }
        }

        /// <summary>Says that there is room again, before the other end has none.</summary>
        public void Tell()
        {
            if (Taken + Room - told >= Room / 2)
            {
                Send(Takes, []);
            }
        }

        public void Send(byte kind, byte[] holds)
        {
            byte[] frame = new byte[Head + holds.Length];
            (frame[0], frame[1]) = (Mark, kind);
            told = Taken + Room;
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), (ushort)id);
            BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), frame.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(8), sent);
            BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(12), told);
            holds.CopyTo(frame, Head);
            lanes.Write(frame);
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }

    private void Write(byte[] frame) => stream.Write(frame);

    /// <summary>Whether something has come already that is still to be looked at.</summary>
    public bool HasMore => waiting.Count > 0;

    /// <summary>The next question that is whole, whichever lane it is of, in its packets, and what its answer is written to; null once the client is gone.</summary>
    public (byte[] Question, Writer Answer)? Next()
    {
        while ((waiting.TryDequeue(out Frame known) ? known : Read()) is { } frame)
        {
            if (Met(frame) is { } lane)
            {
                byte[] question = lane.Question.ToArray();
                lane.Question.SetLength(0);
                (asked, lane.IsStopped) = (lane, false);
                return (question, lane.Answer);
            }
        }
        return null;
    }

    /// <summary>Whether the client has asked for the question that is answered now to be stopped, or is gone. What else has come waits for its turn.</summary>
    public bool IsStopped()
    {
        while (!isGone && client.Poll(0, SelectMode.SelectRead))
        {
            if (Read() is not { } frame)
            {
                isGone = true;
                break;
            }
            if (frame.Kind == Takes)
            {
                _ = Met(frame);
                continue;
            }
            waiting.Enqueue(frame);
            if (asked is not null && open.GetValueOrDefault(frame.Lane) == asked && frame.Kind == Holds && frame.Holds is [Token.Attention, ..])
            {
                asked.IsStopped = true;
            }
        }
        return isGone || asked?.IsStopped == true;
    }

    /// <summary>Takes a frame in; the lane whose question is whole with it.</summary>
    private Lane? Met(Frame frame)
    {
        if (frame.Kind == Opens)
        {
            open[frame.Lane] = new Lane(this, frame.Lane) { Limit = frame.Limit };
            return null;
        }
        if (!open.TryGetValue(frame.Lane, out Lane? lane))
        {
            return null;
        }
        lane.Limit = frame.Limit;
        switch (frame.Kind)
        {
            case Takes:
                lane.Go();
                return null;
            case Ends:
                lane.Send(Ends, []);
                open.Remove(frame.Lane);
                return null;
            case Holds when frame.Holds.Length > 1:
                lane.Taken = frame.Number;
                lane.Go();
                lane.Tell();
                lane.Question.Write(frame.Holds);
                return (frame.Holds[1] & Token.Last) != 0 ? lane : null;
            default:
                throw new InvalidDataException("a frame of no known kind");
        }
    }

    private Frame? Read()
    {
        byte[] head = new byte[Head];
        if (stream.ReadAtLeast(head, Head, throwOnEndOfStream: false) < Head)
        {
            return null;
        }
        int length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4));
        if (head[0] != Mark || length is < Head or > Longest)
        {
            throw new InvalidDataException("no frame of a lane");
        }
        byte[] holds = new byte[length - Head];
        stream.ReadExactly(holds);
        return new Frame(head[1], BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2)), BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(head.AsSpan(12)), holds);
    }
}
