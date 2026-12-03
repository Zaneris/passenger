using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>A record of the ring as the debugger reads it at a stop, where no thread of the program writes.</summary>
internal readonly record struct RingRecord(ulong Position, long Offset, RecorderLayout.RecordKind Kind, ushort Depth, uint Function, uint Thread, ulong Time, ulong Link,
    ulong Frame, uint Collections, int ValueCount, RecorderLayout.RecordFlags Flags = RecorderLayout.RecordFlags.None)
{
    /// <summary>Its values, each its kind, what it says of its bytes, the address it holds (none for bytes) and its bytes.</summary>
    public IReadOnlyList<RingValue> Values(RecorderRegion region)
    {
        List<RingValue> values = new(ValueCount);
        long at = Offset + RecorderLayout.Record.HeaderSize;
        for (int i = 0; i < ValueCount; i++)
        {
            RecorderLayout.ValueKind kind = (RecorderLayout.ValueKind)region.Read8(at + RecorderLayout.Value.Kind);
            RecorderLayout.ValueFlags flags = (RecorderLayout.ValueFlags)region.Read8(at + RecorderLayout.Value.Flags);
            int length = region.Read16(at + RecorderLayout.Value.Length);
            long bytes = at + RecorderLayout.Value.HeaderSize;
            ulong? address = null;
            if (kind is RecorderLayout.ValueKind.Object or RecorderLayout.ValueKind.Pointee or RecorderLayout.ValueKind.ThisValue)
            {
                address = region.Read64(bytes);
                bytes += RecorderLayout.Value.AddressSize;
            }
            values.Add(new RingValue(kind, flags, address, region.Bytes(bytes, length).ToArray()));
            at += RecorderLayout.Aligned((int)(bytes - at) + length);
        }
        return values;
    }
}

/// <summary>One of a record's values.</summary>
internal sealed record RingValue(RecorderLayout.ValueKind Kind, RecorderLayout.ValueFlags Flags, ulong? Address, byte[] Bytes)
{
    /// <summary>Whether the object or the bytes were longer than kept.</summary>
    public bool Cut => (Flags & RecorderLayout.ValueFlags.Cut) != 0;
}

/// <summary>The ring's records between two positions.</summary>
internal static class RingRecords
{
    /// <summary>The records from <paramref name="from"/> to <paramref name="head"/>, those the ring still holds whole: from
    /// the first chunk's start it holds where it has wrapped past <paramref name="from"/>, saying in <paramref name="lost"/>
    /// about how many records it let go before.</summary>
    public static List<RingRecord> Read(RecorderRegion region, ulong from, ulong head, out ulong lost)
    {
        long ring = (long)region.Read64(RecorderLayout.Header.RingOffset);
        ulong size = region.Read64(RecorderLayout.Header.RingSize);
        ulong chunk = region.Read32(RecorderLayout.Header.ChunkSize);
        ulong oldest = head > size ? (head - size + chunk - 1) / chunk * chunk : 0;
        lost = 0;
        if (from < oldest)
        {
            lost = (oldest - from) / AverageRecord;
            from = oldest;
        }
        List<RingRecord> records = [];
        ulong position = from;
        while (position < head)
        {
            long at = ring + (long)(position & (size - 1));
            uint length = region.Read32(at + RecorderLayout.Record.Size);
            if (length < 8 || length % 8 != 0 || length > chunk)
            {
                // No record is written so: what follows to the chunk's end is passed over.
                position = (position / chunk + 1) * chunk;
                continue;
            }
            RecorderLayout.RecordKind kind = (RecorderLayout.RecordKind)region.Read8(at + RecorderLayout.Record.Kind);
            if (kind != RecorderLayout.RecordKind.Filler && length >= RecorderLayout.Record.HeaderSize)
            {
                records.Add(new RingRecord(position, at, kind, region.Read16(at + RecorderLayout.Record.Depth), region.Read32(at + RecorderLayout.Record.Function),
                    region.Read32(at + RecorderLayout.Record.Thread), region.Read64(at + RecorderLayout.Record.Time), region.Read64(at + RecorderLayout.Record.Link),
                    region.Read64(at + RecorderLayout.Record.Frame), region.Read32(at + RecorderLayout.Record.Collections), region.Read8(at + RecorderLayout.Record.Values),
                    (RecorderLayout.RecordFlags)region.Read32(at + RecorderLayout.Record.Flags)));
            }
            position += length;
        }
        return records;
    }

    /// <summary>About how many bytes a record takes, to say how many a lost stretch of the ring held.</summary>
    private const ulong AverageRecord = 96;
}

/// <summary>Each thread's open calls as its slot holds them at a stop.</summary>
internal static class RecorderSlots
{
    /// <summary>An open call: its call record's position, its function, the recorded calls it runs inside, whether it was recorded.</summary>
    internal readonly record struct OpenCall(ulong Position, uint Function, int Depth, bool Recorded);

    /// <summary>The open calls of OS thread <paramref name="thread"/>, the outermost first; none where it has no slot.</summary>
    public static IReadOnlyList<OpenCall> Open(RecorderRegion region, uint thread)
    {
        long threads = (long)region.Read64(RecorderLayout.Header.ThreadsOffset);
        int frames = (int)region.Read32(RecorderLayout.Header.FramesPerThread);
        long size = RecorderLayout.ThreadSize(frames);
        uint used = Math.Min(region.Read32(RecorderLayout.Header.ThreadsUsed), region.Read32(RecorderLayout.Header.ThreadsCapacity));
        for (uint index = 0; index < used; index++)
        {
            long slot = threads + index * size;
            if (region.Read32(slot + RecorderLayout.Thread.Taken) != 1 || region.Read32(slot + RecorderLayout.Thread.OsThread) != thread)
            {
                continue;
            }
            int depth = (int)Math.Min(region.Read32(slot + RecorderLayout.Thread.Depth), (uint)frames);
            List<OpenCall> open = new(depth);
            for (int i = 0; i < depth; i++)
            {
                long frame = slot + RecorderLayout.Thread.HeaderSize + i * (long)RecorderLayout.Frame.Size;
                open.Add(new OpenCall(region.Read64(frame + RecorderLayout.Frame.Position), region.Read32(frame + RecorderLayout.Frame.Function),
                    region.Read16(frame + RecorderLayout.Frame.Depth), region.Read8(frame + RecorderLayout.Frame.Recorded) != 0));
            }
            return open;
        }
        return [];
    }
}

/// <summary>The recorder's clock against the wall clock, read as it loaded: a record's time as the moment it was.</summary>
internal readonly record struct RecorderClock(ulong Frequency, ulong AtLoad, long WallAtLoad)
{
    public static RecorderClock Of(RecorderRegion region) =>
        new(Math.Max(1, region.Read64(RecorderLayout.Header.ClockFrequency)), region.Read64(RecorderLayout.Header.ClockAtLoad), (long)region.Read64(RecorderLayout.Header.WallAtLoad));

    public DateTimeOffset At(ulong ticks)
    {
        long since = ticks >= AtLoad ? (long)((UInt128)(ticks - AtLoad) * 1_000_000 / Frequency) : -(long)((UInt128)(AtLoad - ticks) * 1_000_000 / Frequency);
        return DateTimeOffset.UnixEpoch.AddTicks((WallAtLoad + since) * 10).ToLocalTime();
    }
}
