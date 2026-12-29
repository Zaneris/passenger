using Passenger.Core;
using Passenger.Debugger.Recorder;

namespace Passenger.UnitTests.Debugger;

/// <summary>What methods read, as the debugger reads the recorder's ring of it: each call's own, in order, and which calls may have
/// lost their first to the ring coming round.</summary>
public sealed class KeptReadsTests
{
    [Fact]
    public void Each_call_has_its_own_reads_in_order_across_the_chunks_of_its_thread()
    {
        using RecorderRegion region = RecorderRegion.Make(ringSize: 1 << 16, functions: 16, readsSize: 4 * RecorderLayout.Read.Chunk)!;
        Writer one = new(region, 1), other = new(region, 2);
        one.Call(100, 0).Read(4, RecorderLayout.ReadKind.Whole, 7);
        other.Call(300, 0).Read(9, RecorderLayout.ReadKind.Reference);
        one.Call(200, 0).Read(5, RecorderLayout.ReadKind.Bytes, 1, 2).NewChunk().Call(100, 3).Read(6, RecorderLayout.ReadKind.Whole, 8);

        KeptReads kept = KeptReads.Of(region);
        Assert.Equal<ulong>([100, 200, 300], kept.Calls.Order());
        Dictionary<ulong, CallReads> calls = kept.Calls.ToDictionary(call => call, call => kept.For(call, call == 300 ? 2u : 1));
        Assert.All(calls.Values, call => Assert.False(call.Cut));
        Assert.Equal([(4, 7ul, 0u), (6, 8ul, 3u)], calls[100].Reads.Select(read => (read.Offset, read.Words[0], read.Collections)));
        Assert.Equal<ulong>([1, 2], Assert.Single(calls[200].Reads).Words);
        Assert.True(Assert.Single(calls[300].Reads) is { Kind: RecorderLayout.ReadKind.Reference, Words: [] });

        // Since a mark, what a call read past it alone, in its chunk and the next.
        ReadsMark mark = KeptReads.MarkOf(region, 1);
        one.Read(7, RecorderLayout.ReadKind.Whole, 9).Call(200, 3).Read(8, RecorderLayout.ReadKind.Whole, 1).NewChunk().Call(100, 4).Read(6, RecorderLayout.ReadKind.Whole, 10);
        Assert.Equal([(7, 9ul, 3u), (6, 10ul, 4u)], KeptReads.Since(region, 1, mark, 100).Select(read => (read.Offset, read.Words[0], read.Collections)));
        Assert.Empty(KeptReads.Since(region, 2, KeptReads.MarkOf(region, 2), 300));
    }

    [Fact]
    public void A_call_that_may_have_read_before_the_oldest_chunk_kept_is_said_to_be_cut()
    {
        using RecorderRegion region = RecorderRegion.Make(ringSize: 1 << 16, functions: 16, readsSize: 4 * RecorderLayout.Read.Chunk)!;
        Writer one = new(region, 1);
        // The caller's first read goes with the first chunk; its callee's reads begin the oldest one kept.
        one.Call(100, 0).Read(1, RecorderLayout.ReadKind.Whole, 1).NewChunk().Call(200, 0).Read(2, RecorderLayout.ReadKind.Whole, 2);
        one.NewChunk().Call(100, 0).Read(3, RecorderLayout.ReadKind.Whole, 3).NewChunk().Call(400, 0).Read(4, RecorderLayout.ReadKind.Whole, 4).NewChunk().Call(500, 0).Read(5, RecorderLayout.ReadKind.Whole, 5);

        KeptReads kept = KeptReads.Of(region);
        Dictionary<ulong, CallReads> calls = kept.Calls.ToDictionary(call => call, call => kept.For(call, 1));
        Assert.Equal([(100, true, 3), (200, true, 2), (400, false, 4), (500, false, 5)], calls.OrderBy(call => call.Key).Select(call => ((int)call.Key, call.Value.Cut, call.Value.Reads[0].Offset)));
    }

    /// <summary>Writes chunks as the recorder does, for one thread.</summary>
    private sealed class Writer(RecorderRegion region, uint thread)
    {
        private long _chunk;
        private uint _used;

        public Writer NewChunk()
        {
            ulong position = region.Read64(RecorderLayout.Header.ReadsHead);
            region.Write64(RecorderLayout.Header.ReadsHead, position + RecorderLayout.Read.Chunk);
            _chunk = (long)(region.Read64(RecorderLayout.Header.ReadsOffset) + (position & (region.Read64(RecorderLayout.Header.ReadsSize) - 1)));
            region.Write64(_chunk + RecorderLayout.Read.Position, position);
            region.Write32(_chunk + RecorderLayout.Read.Thread, thread);
            _used = RecorderLayout.Read.ChunkHeader;
            return this;
        }

        public Writer Call(ulong call, ulong collections) => Record(RecorderLayout.Read.OfCall, call, collections, 0);

        public Writer Read(int offset, RecorderLayout.ReadKind kind, params ulong[] words) => Record((uint)offset << 2 | (uint)kind, words);

        private Writer Record(uint what, params ulong[] words)
        {
            if (_chunk == 0)
            {
                NewChunk();
            }
            region.Write32(_chunk + _used + RecorderLayout.Read.What, what);
            region.Write32(_chunk + _used + RecorderLayout.Read.Words, (uint)words.Length);
            for (int i = 0; i < words.Length; i++)
            {
                region.Write64(_chunk + _used + RecorderLayout.Read.Header + i * 8, words[i]);
            }
            _used += (uint)(RecorderLayout.Read.Header + words.Length * 8);
            region.Write32(_chunk + RecorderLayout.Read.Used, _used);
            return this;
        }
    }
}
