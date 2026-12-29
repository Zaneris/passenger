using Passenger.Core;

namespace Passenger.Debugger.Recorder;

/// <summary>A value a method's code read as the recorder kept it: where in the method's IL, how it was copied, its words, and how
/// many collections had begun, which an address in it holds until the next, and the newest record of a call its thread had written,
/// by its position; <see cref="Thrown"/> says none, but that an exception came to the call there.</summary>
internal sealed record KeptRead(int Offset, RecorderLayout.ReadKind Kind, ulong[] Words, uint Collections, ulong After = 0)
{
    public bool Thrown => Kind == RecorderLayout.ReadKind.Back && Words.Length == 0;
}

/// <summary>What one call read, in its order; <paramref name="Cut"/> where the ring may have let go of its first, having come
/// round.</summary>
internal sealed record CallReads(List<KeptRead> Reads, bool Cut);

/// <summary>How far a thread had written its reads: its newest chunk's position, and how many of its bytes; none for one that has none.</summary>
internal readonly record struct ReadsMark(ulong Position, uint Used);

/// <summary>What the ring of reads holds as the program is held: where each call's lie, found in one reading of it however many calls
/// are asked for after, and, where it came round, the first call each thread's oldest chunk speaks of.</summary>
internal sealed class KeptReads
{
    /// <summary>Records of one call's that follow one another in a chunk: from where to where, how many collections had begun, and the newest
    /// record of a call their thread had written.</summary>
    private readonly record struct Stretch(long From, long End, uint Collections, ulong After);

    private readonly RecorderRegion _region;
    private readonly Dictionary<ulong, List<Stretch>> _calls = [];
    private readonly Dictionary<uint, ulong> _oldest = [];
    private readonly HashSet<ulong> _cut = [];
    private readonly bool _wrapped;

    private KeptReads(RecorderRegion region)
    {
        _region = region;
        Head = region.Read64(RecorderLayout.Header.ReadsHead);
        _wrapped = Head > region.Read64(RecorderLayout.Header.ReadsSize);
        foreach ((long chunk, _) in Chunks(region))
        {
            uint thread = region.Read32(chunk + RecorderLayout.Read.Thread);
            foreach ((ulong call, Stretch stretch) in Stretches(region, chunk))
            {
                // That call, and any begun before it, may have read in a chunk that is gone, a caller again after its callee.
                _oldest.TryAdd(thread, call);
                if (!_calls.TryGetValue(call, out List<Stretch>? all))
                {
                    _calls[call] = all = [];
                    if (_wrapped && call <= _oldest[thread])
                    {
                        _cut.Add(call);
                    }
                }
                all.Add(stretch);
            }
        }
    }

    public static KeptReads Of(RecorderRegion region) => new(region);

    /// <summary>Where the next chunk was to be begun as it was read.</summary>
    public ulong Head { get; }

    /// <summary>The calls it holds reads of, by their records' positions.</summary>
    public IReadOnlyCollection<ulong> Calls => _calls.Keys;

    /// <summary>What a call of a thread's read: nothing where the ring holds none of it, and may have let go of it.</summary>
    public CallReads For(ulong call, uint thread) => _calls.TryGetValue(call, out List<Stretch>? all)
        ? new CallReads([.. all.SelectMany(stretch => Records(_region, stretch))], _cut.Contains(call))
        : new CallReads([], _wrapped && (!_oldest.TryGetValue(thread, out ulong oldest) || call <= oldest));

    /// <summary>How far <paramref name="thread"/> has written its reads.</summary>
    public static ReadsMark MarkOf(RecorderRegion region, uint thread)
    {
        ReadsMark newest = default;
        foreach ((long chunk, ulong position) in Chunks(region))
        {
            if (region.Read32(chunk + RecorderLayout.Read.Thread) == thread)
            {
                newest = new ReadsMark(position, region.Read32(chunk + RecorderLayout.Read.Used));
            }
        }
        return newest;
    }

    /// <summary>What <paramref name="call"/> read on <paramref name="thread"/> since <paramref name="mark"/>.</summary>
    public static IReadOnlyList<KeptRead> Since(RecorderRegion region, uint thread, ReadsMark mark, ulong call)
    {
        List<KeptRead> reads = [];
        foreach ((long chunk, ulong position) in Chunks(region))
        {
            if (position < mark.Position || region.Read32(chunk + RecorderLayout.Read.Thread) != thread)
            {
                continue;
            }
            long from = position == mark.Position ? chunk + mark.Used : 0;
            foreach ((_, Stretch stretch) in Stretches(region, chunk).Where(each => each.Call == call && each.Stretch.End > from))
            {
                reads.AddRange(Records(region, stretch with { From = Math.Max(stretch.From, from) }));
            }
        }
        return reads;
    }

    /// <summary>The chunks written, from the oldest, each with its position.</summary>
    private static IEnumerable<(long Chunk, ulong Position)> Chunks(RecorderRegion region)
    {
        long ring = (long)region.Read64(RecorderLayout.Header.ReadsOffset);
        ulong size = region.Read64(RecorderLayout.Header.ReadsSize);
        ulong head = region.Read64(RecorderLayout.Header.ReadsHead);
        for (ulong position = head > size ? head - size : 0; ring != 0 && size != 0 && position < head; position += RecorderLayout.Read.Chunk)
        {
            long chunk = ring + (long)(position & (size - 1));
            // One taken and not written yet still holds what lay there before.
            if (region.Read64(chunk + RecorderLayout.Read.Position) == position)
            {
                yield return (chunk, position);
            }
        }
    }

    /// <summary>A chunk's stretches in turn, each with its call.</summary>
    private static List<(ulong Call, Stretch Stretch)> Stretches(RecorderRegion region, long chunk)
    {
        List<(ulong Call, Stretch Stretch)> all = [];
        long end = chunk + Math.Min(region.Read32(chunk + RecorderLayout.Read.Used), RecorderLayout.Read.Chunk);
        long at = chunk + RecorderLayout.Read.ChunkHeader;
        while (at + RecorderLayout.Read.Header <= end)
        {
            long next = at + RecorderLayout.Read.Header + region.Read32(at + RecorderLayout.Read.Words) * 8L;
            if (next > end)
            {
                break;
            }
            if (region.Read32(at + RecorderLayout.Read.What) == RecorderLayout.Read.OfCall)
            {
                long words = at + RecorderLayout.Read.Header;
                all.Add((region.Read64(words), new Stretch(next, next, (uint)region.Read64(words + 8), region.Read64(words + 16))));
            }
            else if (all.Count > 0)
            {
                all[^1] = (all[^1].Call, all[^1].Stretch with { End = next });
            }
            at = next;
        }
        return all;
    }

    private static IEnumerable<KeptRead> Records(RecorderRegion region, Stretch stretch)
    {
        for (long at = stretch.From; at < stretch.End;)
        {
            uint what = region.Read32(at + RecorderLayout.Read.What);
            ulong[] words = new ulong[region.Read32(at + RecorderLayout.Read.Words)];
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = region.Read64(at + RecorderLayout.Read.Header + i * 8L);
            }
            yield return new KeptRead((int)(what >> 2), (RecorderLayout.ReadKind)(what & 3), words, stretch.Collections, stretch.After);
            at += RecorderLayout.Read.Header + words.Length * 8L;
        }
    }
}
