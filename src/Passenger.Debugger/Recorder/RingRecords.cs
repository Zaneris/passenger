using Passenger.Core;
using Passenger.Debugger.Models.Response;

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
    /// about how many records it let go before, by the size of those it holds.</summary>
    public static List<RingRecord> Read(RecorderRegion region, ulong from, ulong head, out ulong lost)
    {
        long ring = (long)region.Read64(RecorderLayout.Header.RingOffset);
        ulong size = region.Read64(RecorderLayout.Header.RingSize);
        ulong chunk = region.Read32(RecorderLayout.Header.ChunkSize);
        ulong oldest = head > size ? (head - size + chunk - 1) / chunk * chunk : 0;
        lost = 0;
        ulong passed = 0;
        if (from < oldest)
        {
            passed = oldest - from;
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
        // The records let go were written as those after them, whose size says how many a stretch held.
        lost = passed / (records.Count > 0 ? Math.Max(8, (head - from) / (ulong)records.Count) : AverageRecord);
        return records;
    }

    /// <summary>About how many bytes a record takes, where none read says how many a lost stretch of the ring held.</summary>
    private const ulong AverageRecord = 96;
}

/// <summary>Each thread's open calls as its slot holds them at a stop.</summary>
internal static class RecorderSlots
{
    /// <summary>An open call: its call record's position, its function, the recorded calls it runs inside, whether it was recorded.</summary>
    internal readonly record struct OpenCall(ulong Position, uint Function, int Depth, bool Recorded);

    /// <summary>The OS threads with a call of the method planned at <paramref name="plan"/> open, or with more open than their slots
    /// tell: asked while they run, so of a call begun before and not ended yet alone.</summary>
    public static IReadOnlyList<uint> Running(RecorderRegion region, long plan)
    {
        long threads = (long)region.Read64(RecorderLayout.Header.ThreadsOffset);
        int frames = (int)region.Read32(RecorderLayout.Header.FramesPerThread);
        uint offset = (uint)(plan - (long)region.Read64(RecorderLayout.Header.PlansOffset));
        long functions = (long)region.Read64(RecorderLayout.Header.FunctionsOffset);
        uint used = Math.Min(region.Read32(RecorderLayout.Header.ThreadsUsed), region.Read32(RecorderLayout.Header.ThreadsCapacity));
        List<uint> running = [];
        for (uint index = 0; index < used; index++)
        {
            long slot = threads + index * RecorderLayout.ThreadSize(frames);
            if (region.Read32(slot + RecorderLayout.Thread.Taken) != 1)
            {
                continue;
            }
            uint depth = Math.Min(region.Read32(slot + RecorderLayout.Thread.Depth), (uint)frames);
            bool runs = region.Read32(slot + RecorderLayout.Thread.Deeper) != 0;
            for (uint i = 0; i < depth && !runs; i++)
            {
                uint function = region.Read32(slot + RecorderLayout.Thread.HeaderSize + i * (long)RecorderLayout.Frame.Size + RecorderLayout.Frame.Function);
                runs = region.Read32(functions + function * (long)RecorderLayout.Function.Size + RecorderLayout.Function.Plan) == offset;
            }
            if (runs)
            {
                running.Add(region.Read32(slot + RecorderLayout.Thread.OsThread));
            }
        }
        return running;
    }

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

/// <summary>The recorder's clock against the wall clock, read as it loaded, and against the debugger's holds of the program:
/// a record's time as the moment it was, and as the program's own. A record's ticks are those of the clock
/// <see cref="System.Diagnostics.Stopwatch"/> reads on each system (QueryPerformanceCounter, CLOCK_MONOTONIC, and
/// mach_absolute_time, which is CLOCK_UPTIME_RAW) in <see cref="Frequency"/>'s unit, so the holds the debugger times on the
/// program's machine stand on the records' clock.</summary>
internal readonly record struct RecorderClock(ulong Frequency, ulong AtLoad, long WallAtLoad, ProgramHolds Holds)
{
    public static RecorderClock Of(RecorderRegion region, ProgramHolds holds) =>
        new(Math.Max(1, region.Read64(RecorderLayout.Header.ClockFrequency)), region.Read64(RecorderLayout.Header.ClockAtLoad), (long)region.Read64(RecorderLayout.Header.WallAtLoad),
            holds);

    /// <summary>When a record stamped <paramref name="ticks"/> was: by the wall clock, and on the program's own clock.</summary>
    public MomentTime At(ulong ticks)
    {
        long since = ticks >= AtLoad ? (long)((UInt128)(ticks - AtLoad) * 1_000_000 / Frequency) : -(long)((UInt128)(AtLoad - ticks) * 1_000_000 / Frequency);
        DateTimeOffset wall = DateTimeOffset.UnixEpoch.AddTicks((WallAtLoad + since) * 10).ToLocalTime();
        return Own(Timestamp(ticks), wall);
    }

    /// <summary>Whether a record stamped <paramref name="ticks"/> on <paramref name="thread"/> was written while the debugger
    /// held the program, or that thread apart, so by a call an evaluation of its own made, none of the program's.</summary>
    public bool Held(ulong ticks, uint thread) => Holds.HeldAt(Timestamp(ticks), (int)thread);

    /// <summary>When the program stopped at <paramref name="timestamp"/> (a <see cref="System.Diagnostics.Stopwatch"/> one) was,
    /// as a record then would say it.</summary>
    public MomentTime AtTimestamp(long timestamp) =>
        Own(timestamp, DateTimeOffset.Now - System.Diagnostics.Stopwatch.GetElapsedTime(timestamp));

    /// <summary>A time on the program's own clock: from the recorder's load, less what the debugger held it before.</summary>
    private MomentTime Own(long timestamp, DateTimeOffset wall)
    {
        TimeSpan held = System.Diagnostics.Stopwatch.GetElapsedTime(0, Holds.HeldBefore(timestamp));
        return new MomentTime(wall, System.Diagnostics.Stopwatch.GetElapsedTime(Timestamp(AtLoad), timestamp) - held, held);
    }

    /// <summary>The <see cref="System.Diagnostics.Stopwatch"/> timestamp the recorder's <paramref name="ticks"/> are.</summary>
    private long Timestamp(ulong ticks) => (long)((UInt128)ticks * (ulong)System.Diagnostics.Stopwatch.Frequency / Frequency);
}
