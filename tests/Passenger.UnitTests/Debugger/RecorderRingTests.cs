using Passenger.Core;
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
