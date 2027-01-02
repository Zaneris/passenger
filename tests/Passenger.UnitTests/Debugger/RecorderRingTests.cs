using Passenger.Core;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.UnitTests.Debugger;

/// <summary>The recorder's ring as the debugger reads it at a stop, written by a stand-in of the recorder's writer
/// (src/Passenger.Recorder's ring.rs, whose own tests hold it): each record whole and in order, none crossing a chunk, the
/// newest whole chunks read once the ring has wrapped past what was read, and about how many records were lost said; and
/// what the debugger keeps of more than fits, the methods sharing the room alike.</summary>
public sealed class RecorderRingTests
{
    [Fact]
    public void The_ring_reads_back_in_order_its_newest_whole_records_and_says_how_many_it_lost() => Cases.All(
        ("records written read back in order with their values", () =>
        {
            using RecorderRegion region = RecorderRegion.Make(ringSize: 1 << 16)!;
            StandIn writer = new(region);
            List<ulong> written = [.. Enumerable.Range(0, 100).Select(i => writer.Write(RecorderLayout.RecordKind.Call, (uint)i, [BitConverter.GetBytes(i)]))];
            List<RingRecord> read = RingRecords.Read(region, 0, writer.Head, out ulong lost);
            Assert.True(lost == 0 && read.Select(r => r.Position).SequenceEqual(written), $"{read.Count} records read back, {lost} lost, where 100 were written");
            Assert.Equal(42, BitConverter.ToInt32(read[42].Values(region)[0].Bytes));
        }),
        ("a ring wrapped past what was read gives its newest whole chunks and says it lost the rest", () =>
        {
            using RecorderRegion region = RecorderRegion.Make(ringSize: 1 << 16)!;
            StandIn writer = new(region);
            List<ulong> written = [.. Enumerable.Range(0, 5000).Select(i => writer.Write(RecorderLayout.RecordKind.Return, (uint)i, [new byte[40]]))];
            List<RingRecord> read = RingRecords.Read(region, 0, writer.Head, out ulong lost);
            ulong chunk = RecorderLayout.DefaultChunkSize;
            ulong oldest = (writer.Head - (1 << 16) + chunk - 1) / chunk * chunk;
            Assert.True(read.Select(r => r.Position).SequenceEqual(written.Where(p => p >= oldest)) && lost > 0,
                $"{read.Count} records read from position {read.FirstOrDefault().Position}, {lost} said lost, where the ring holds those from {oldest}");
        }));

    [Fact]
    public void Past_the_room_each_method_keeps_its_newest_within_a_share_so_one_called_thousands_of_times_leaves_those_called_a_few() => Cases.All(
        ("moments that fit are all kept", () =>
        {
            Assert.Equal(int.MaxValue, RecordedShares.Cap([3, 5, 2], 10));
            Assert.All(RecordedShares.Kept([1, 2, 2, 3], 4), Assert.True);
        }),
        ("a query's lambda and a loop's helper share what two methods called twice leave, each its newest", () =>
        {
            // Load twice, then a helper 3,000 times, a lambda 5,000 times and Report twice, into room for 1,000.
            long[] methods = [1, 1, .. Enumerable.Repeat(3L, 3000), .. Enumerable.Repeat(2L, 5000), 4, 4];
            bool[] kept = RecordedShares.Kept(methods, 1000);
            int[] counts = [.. new long[] { 1, 2, 3, 4 }.Select(method => methods.Index().Count(at => at.Item == method && kept[at.Index]))];
            Assert.True(counts.SequenceEqual([2, 498, 498, 2]) && kept[0] && kept[2 + 3000 - 1] && !kept[2 + 3000 - 499] && kept[^3],
                $"Load, the lambda, the helper and Report kept {string.Join(", ", counts)} moments, where the two called twice keep both and the others "
                + "share what is left alike, each keeping its newest");
        }),
        ("no room keeps nothing", () => Assert.DoesNotContain(true, RecordedShares.Kept([1, 2], 0))));

    [Fact]
    public void A_recorded_time_is_the_programs_own_the_time_the_debugger_held_it_left_out() => Cases.All(
        ("what the program ran leaves out each hold before a time and of one under way at it the part before", () =>
        {
            ProgramHolds holds = Held((100, 300), (500, 600));
            holds.Stopped(900);
            long[] held = [.. new long[] { 50, 200, 400, 550, 700, 1000 }.Select(holds.HeldBefore)];
            Assert.True(held.SequenceEqual([0, 100, 200, 250, 300, 400]) && holds.Since == 900,
                $"Held before 50, 200, 400, 550, 700 and 1000: {string.Join(", ", held)}, the hold under way since {holds.Since}, where two holds of 200 and 100 ended and one began at 900");
        }),
        ("a stop heard after the continue that ends a hold was asked holds the program from it, and a continue asked before a hold ends none", () =>
        {
            ProgramHolds holds = new();
            holds.Stopped(100);
            holds.Stopped(250);
            Assert.True(holds.StoppedSince(200) && !holds.StoppedSince(250), "A stop heard at 250 is not one heard after 200 and before none after 250");
            holds.Went(200);
            Assert.True(holds.Since == 250 && holds.HeldBefore(300) == 150, $"The next hold began at {holds.Since}, {holds.HeldBefore(300)} held before 300, where the event heard at 250 holds from it");
            holds.Went(240);
            Assert.True(holds.Since == 250, $"A continue asked at 240 ended the hold begun at 250, which it never let go: it stands since {holds.Since}");
        }),
        ("a continue the program was not seen running after ends its hold where it was asked once an event is heard, and where another continue lets it go first there", () =>
        {
            // The program ran from the continue at 200 to an event it answered after, heard at 300: its records at 250 are its own.
            ProgramHolds ran = new();
            ran.Stopped(100, heard: true);
            ran.Unseen(200, []);
            ran.Stopped(300, heard: true);
            Assert.True(!ran.HeldAt(250, 1) && ran.Since == 300 && ran.HeldBefore(300) == 100,
                $"A record at 250 was {(ran.HeldAt(250, 1) ? "held" : "the program's")}, {ran.HeldBefore(300)} held before 300 and the hold since {ran.Since}, where the program ran "
                + "from the continue at 200 to the event heard at 300, its calls there its own, not the debugger's");
            // The event it ran to heard on the runtime's callback thread before the continue was found unseen: the same.
            ProgramHolds raced = new();
            raced.Stopped(100, heard: true);
            raced.Stopped(300, heard: true);
            raced.Unseen(200, []);
            Assert.True(!raced.HeldAt(250, 1) && raced.Since == 300 && raced.HeldBefore(300) == 100,
                $"A record at 250 was {(raced.HeldAt(250, 1) ? "held" : "the program's")}, the hold since {raced.Since}, where the event heard at 300 beside the continue at 200 ended "
                + "the hold there: Main's first call, made between them, taken for the debugger's own");
            // Another stop held it past the continue at 200, which let nothing go: a stop asked settles nothing, the continue at 400 ends it.
            ProgramHolds nested = new();
            nested.Stopped(100, heard: true);
            nested.Unseen(200, []);
            nested.Stopped(250);
            nested.Went(400);
            nested.Stopped(500, heard: true);
            Assert.True(nested.HeldAt(300, 1) && nested.HeldBefore(500) == 300,
                $"Held at 300: {nested.HeldAt(300, 1)}, {nested.HeldBefore(500)} held before 500, where the program stood held from 100 to the continue at 400 that let it go");
            // An evaluation's continue let none of the program's code run: its end, heard, ends no hold at the continue before it.
            ProgramHolds evaluated = new();
            evaluated.Stopped(100, heard: true);
            evaluated.Unseen(200, []);
            evaluated.StillHeld();
            evaluated.Stopped(300, heard: true);
            Assert.True(evaluated.Since == 100 && evaluated.HeldAt(250, 1),
                $"The hold stands since {evaluated.Since}, a record at 250 {(evaluated.HeldAt(250, 1) ? "held" : "the program's")}, where an evaluation ran between, the program held throughout");
        }),
        ("a record written within a hold, ended or under way, is the debugger's own evaluation's, one between holds the program's", () =>
        {
            ProgramHolds holds = Held((100, 300), (500, 600));
            holds.Stopped(900);
            bool[] held = [.. new long[] { 50, 100, 200, 300, 400, 550, 700, 900, 1000 }.Select(at => holds.HeldAt(at, 1))];
            Assert.True(held.SequenceEqual([false, true, true, false, false, true, false, true, true]),
                $"Held at 50, 100, 200, 300, 400, 550, 700, 900 and 1000: {string.Join(", ", held)}, where holds ran from 100 to 300 and 500 to 600 and one from 900 is under way");
        }),
        ("an evaluation run with every thread let go holds its own thread alone, the others running the program's own code and time", () =>
        {
            // Stopped at 100; an evaluation on thread 7 lets every thread go at 200 and ends at 400, held there until 600.
            ProgramHolds holds = new();
            holds.Stopped(100);
            holds.WentBut(7, 200);
            holds.Returned(7, 400);
            holds.Stopped(400);
            holds.Went(600);
            long[] times = [150, 300, 500, 700];
            bool[] evaluating = [.. times.Select(at => holds.HeldAt(at, 7))];
            bool[] other = [.. times.Select(at => holds.HeldAt(at, 8))];
            Assert.True(evaluating.SequenceEqual([true, true, true, false]) && other.SequenceEqual([true, false, true, false]) && holds.HeldBefore(700) == 300,
                $"Held at 150, 300, 500 and 700: on the evaluation's thread {string.Join(", ", evaluating)}, on another {string.Join(", ", other)}, {holds.HeldBefore(700)} "
                + "held before 700, where the other thread ran its own code from 200 to 400, the program's own time, and the evaluation's thread did not");
            holds.WentBut(9, 800);
            holds.Fold();
            Assert.True(holds.HeldAt(900, 9) && !holds.HeldAt(900, 8), "A thread still held apart for an evaluation running on was let go as the holds were folded");
            // The same thread's evaluations one after another, none folded between.
            ProgramHolds many = new();
            for (int round = 0; round < 1_000; round++)
            {
                many.Stopped(10 * round);
                many.WentBut(7, 10 * round + 2);
                many.Returned(7, 10 * round + 4);
            }
            Assert.True(many.HeldAt(5_003, 7) && !many.HeldAt(5_006, 7) && !many.HeldAt(5_003, 8) && many.HeldAt(5_001, 8),
                "Of a thousand evaluations on a thread, one is taken for the program's own time or the program's time for one");
        }),
        ("holds folded still count before every time after them", () =>
        {
            ProgramHolds holds = Held((100, 300), (500, 600));
            holds.Fold();
            holds.Stopped(900);
            Assert.True((holds.HeldBefore(700), holds.HeldBefore(1000)) == (300, 400), $"Held before 700 and 1000 once folded: {holds.HeldBefore(700)}, {holds.HeldBefore(1000)}");
        }),
        ("a call's time between its records leaves out a hold during it, the recorder's ticks read on the debugger's clock", () =>
        {
            using RecorderRegion region = RecorderRegion.Make(ringSize: 1 << 16)!;
            // The recorder's clock ticks at twice the debugger's here, whatever its frequency: two of a record's ticks are one of the holds'.
            region.Write64(RecorderLayout.Header.ClockFrequency, (ulong)System.Diagnostics.Stopwatch.Frequency * 2);
            region.Write64(RecorderLayout.Header.ClockAtLoad, 1000);
            RecorderClock clock = RecorderClock.Of(region, Held((3000, 8000)));
            (MomentTime call, MomentTime returned) = (clock.At(4000), clock.At(20000));
            // Each moment's time is read as its own span from the load, so two moments' difference may be a tick off one span's.
            TimeSpan Ticks(long from, long to) => System.Diagnostics.Stopwatch.GetElapsedTime(from, to);
            Assert.True((call.Ran, call.Held, returned.Ran, returned.Held) == (Ticks(500, 2000), TimeSpan.Zero, Ticks(500, 10000) - Ticks(0, 5000), Ticks(0, 5000)),
                $"A call recorded at 2,000 returning at 10,000 of the debugger's ticks ran {call.Ran} after the load, {call.Held} held, and returned {returned.Ran} after it, "
                + $"{returned.Held} held, where it was called {Ticks(500, 2000)} after the load with none held and returned {Ticks(500, 10000) - Ticks(0, 5000)} after it, "
                + $"the {Ticks(0, 5000)} held during it left out");
        }));

    /// <summary>Holds that ended, each its start and end.</summary>
    private static ProgramHolds Held(params (long Start, long End)[] ended)
    {
        ProgramHolds holds = new();
        foreach ((long start, long end) in ended)
        {
            holds.Stopped(start);
            holds.Went(end);
        }
        return holds;
    }

    /// <summary>The recorder's writer as ring.rs writes, one thread: a record reserved in one chunk, filler left where it would cross.</summary>
    private sealed class StandIn(RecorderRegion region)
    {
        public ulong Head => region.Read64(RecorderLayout.Header.Head);

        public ulong Write(RecorderLayout.RecordKind kind, uint function, IReadOnlyList<byte[]> values)
        {
            int length = RecorderLayout.Record.HeaderSize + values.Sum(v => RecorderLayout.Aligned(RecorderLayout.Value.HeaderSize + v.Length));
            ulong chunk = region.Read32(RecorderLayout.Header.ChunkSize);
            ulong position = Head;
            ulong end = (position | (chunk - 1)) + 1;
            if (position + (ulong)length > end)
            {
                Fill(position, (int)(end - position));
                position = end;
            }
            long at = Offset(position);
            region.Write32(at + RecorderLayout.Record.Size, (uint)length);
            region.Write8(at + RecorderLayout.Record.Kind, (byte)kind);
            region.Write8(at + RecorderLayout.Record.Values, (byte)values.Count);
            region.Write32(at + RecorderLayout.Record.Function, function);
            long cursor = at + RecorderLayout.Record.HeaderSize;
            foreach (byte[] value in values)
            {
                region.Write8(cursor + RecorderLayout.Value.Kind, (byte)RecorderLayout.ValueKind.Bytes);
                region.Write8(cursor + RecorderLayout.Value.Flags, 0);
                region.Write16(cursor + RecorderLayout.Value.Length, (ushort)value.Length);
                region.Write(cursor + RecorderLayout.Value.HeaderSize, value);
                cursor += RecorderLayout.Aligned(RecorderLayout.Value.HeaderSize + value.Length);
            }
            region.Write64(RecorderLayout.Header.Head, position + (ulong)length);
            return position;
        }

        private void Fill(ulong position, int length)
        {
            region.Write32(Offset(position) + RecorderLayout.Record.Size, (uint)length);
            region.Write8(Offset(position) + RecorderLayout.Record.Kind, (byte)RecorderLayout.RecordKind.Filler);
        }

        private long Offset(ulong position) => (long)region.Read64(RecorderLayout.Header.RingOffset) + (long)(position & (region.Read64(RecorderLayout.Header.RingSize) - 1));
    }
}
