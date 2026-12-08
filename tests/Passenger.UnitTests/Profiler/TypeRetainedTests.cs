using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>A type's retained bytes are what would be freed with all its objects: their own retained bytes, and those of
/// each object several of them keep alive together and nothing else reaches, however deep under them, whichever roots
/// hold them, and when what they keep refers back to itself, as a walk without the type's objects finds in heaps made at
/// random; found in steps that grow with the heap, whatever its shape, and stopped at once by Stop.</summary>
public sealed class TypeRetainedTests
{
    private const int Holder = 0;
    private const int Entry = 1;
    private const int Payload = 2;
    private const int Wrapper = 3;

    [Fact]
    public void A_types_retained_bytes_are_what_would_be_freed_with_all_its_objects_found_in_steps_that_grow_with_the_heap_and_stopped_at_once() => Cases.All(
        ("two entries sharing a payload retain it together", () =>
        {
            // A list (0) of two entries (1, 2), both holding one payload (3).
            long[] retained = TypeRetained(4, [(0, 1), (0, 2), (1, 3), (2, 3)], [0], [Holder, Entry, Entry, Payload], [32, 24, 24, 10_000_000]);

            Assert.Equal(24 + 24 + 10_000_000, retained[Entry]);
            Assert.Equal(32 + 24 + 24 + 10_000_000, retained[Holder]);
        }),
        ("a payload something else holds too is retained by no entry", () =>
        {
            long[] retained = TypeRetained(4, [(0, 1), (0, 2), (1, 3), (2, 3), (0, 3)], [0], [Holder, Entry, Entry, Payload], [32, 24, 24, 10_000_000]);

            Assert.Equal(48, retained[Entry]);
        }),
        ("a payload shared under wrappers is retained by the entries and by the wrappers", () =>
        {
            // Each entry (1, 2) holds a wrapper (3, 4) of its own, and both wrappers the payload (5).
            long[] retained = TypeRetained(6, [(0, 1), (0, 2), (1, 3), (2, 4), (3, 5), (4, 5)], [0], [Holder, Entry, Entry, Wrapper, Wrapper, Payload],
                [32, 24, 24, 16, 16, 1000]);

            Assert.Equal(24 + 16 + 24 + 16 + 1000, retained[Entry]);
            Assert.Equal(16 + 16 + 1000, retained[Wrapper]);
        }),
        ("a payload two roots entries share is retained by the entries", () =>
        {
            // Two root objects (0, 1), each an entry, both holding the payload (2).
            long[] retained = TypeRetained(3, [(0, 2), (1, 2)], [0, 1], [Entry, Entry, Payload], [24, 24, 1000]);

            Assert.Equal(24 + 24 + 1000, retained[Entry]);
        }),
        ("payloads that refer to each other are retained by the entries holding them", () =>
        {
            // Two entries (1, 2) each holding a payload (3, 4); the payloads refer to each other.
            long[] retained = TypeRetained(5, [(0, 1), (0, 2), (1, 3), (2, 4), (3, 4), (4, 3)], [0], [Holder, Entry, Entry, Payload, Payload],
                [32, 24, 24, 500, 700]);

            Assert.Equal(24 + 24 + 500 + 700, retained[Entry]);
            Assert.Equal(500 + 700, retained[Payload]);
        }),
        ("a long chain sharing an object another root holds is walked in steps that grow with its length", () =>
        {
            (long half, long[] _) = Chain(50_000, new HeapGraph.Steps(TestContext.Current.CancellationToken));
            (long walked, long[] retained) = Chain(100_000, new HeapGraph.Steps(TestContext.Current.CancellationToken));

            // The entries retain themselves alone: the payload they all refer to is held by the second root too.
            Assert.Equal(100_000 * 24, retained[Entry]);
            Assert.True(walked <= half * 21 / 10 && walked < 20L * 100_000,
                $"A 100,000-node chain took {walked:N0} steps to a 50,000-node one's {half:N0}: a snapshot of a long list held from outside "
                + "too takes minutes to find its types' retained sizes");
        }),
        ("a cache's linked list whose nodes its dictionary names too is walked in steps that grow with its length", () =>
        {
            (long half, long[] _) = Cache(20_000, new HeapGraph.Steps(TestContext.Current.CancellationToken));
            (long walked, long[] retained) = Cache(40_000, new HeapGraph.Steps(TestContext.Current.CancellationToken));

            // Neither the list nor the dictionary's entries keep a node alone or together: the cache holding both does.
            Assert.Equal((40_000 * 24, 24, 24, (40_000 + 3) * 24), (retained[Entry], retained[Wrapper], retained[Payload], retained[Holder]));
            Assert.True(walked <= half * 21 / 10 && walked < 60L * 40_000,
                $"A cache of 40,000 nodes took {walked:N0} steps to one of 20,000's {half:N0}: each node's types settle a walk of the whole heap after "
                + "its neighbour's, so a snapshot of a program with such a cache takes hours to find its types' retained sizes");
        }),
        ("a type's retained bytes are those no root reaches without its objects in heaps made at random", () =>
        {
            Random random = new(2833);
            for (int heap = 0; heap < 400; heap++)
            {
                int count = random.Next(2, 40);
                int typeCount = random.Next(1, 6);
                int[] types = [.. Enumerable.Range(0, count).Select(_ => random.Next(typeCount))];
                long[] sizes = [.. Enumerable.Range(0, count).Select(_ => (long)random.Next(1, 100))];
                (int From, int To)[] edges = [.. Enumerable.Range(0, random.Next(count, count * 3)).Select(_ => (random.Next(count), random.Next(count)))];
                int[] roots = [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => random.Next(count)).Distinct()];
                // Only what the roots reach is in a snapshot's graph.
                bool[] reached = Reached(count, edges, roots, _ => false);
                int[] kept = new int[count];
                int live = 0;
                for (int i = 0; i < count; i++)
                {
                    kept[i] = reached[i] ? live++ : -1;
                }
                int[] liveTypes = [.. Enumerable.Range(0, count).Where(i => reached[i]).Select(i => types[i])];
                long[] liveSizes = [.. Enumerable.Range(0, count).Where(i => reached[i]).Select(i => sizes[i])];
                (int From, int To)[] liveEdges = [.. edges.Where(e => reached[e.From]).Select(e => (kept[e.From], kept[e.To]))];
                int[] liveRoots = [.. roots.Select(r => kept[r])];

                long[] retained = TypeRetained(live, liveEdges, liveRoots, liveTypes, liveSizes, typeCount: typeCount);

                for (int t = 0; t < typeCount; t++)
                {
                    bool[] without = Reached(live, liveEdges, liveRoots, i => liveTypes[i] == t);
                    long freed = Enumerable.Range(0, live).Where(i => !without[i]).Sum(i => liveSizes[i]);
                    Assert.True(retained[t] == freed,
                        $"Heap {heap}: type {t} is said to retain {retained[t]} bytes where {freed} would be freed with its objects, of {live} objects typed "
                        + $"[{string.Join(',', liveTypes)}] sized [{string.Join(',', liveSizes)}], rooted at [{string.Join(',', liveRoots)}], with references "
                        + string.Join(' ', liveEdges.Select(e => $"{e.From}>{e.To}")));
                }
            }
        }),
        ("stop heard while a pass walks ends it at that check", () =>
        {
            (long whole, long[] _) = Chain(100_000, new HeapGraph.Steps(TestContext.Current.CancellationToken));
            using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            long heardAt = 0;
            HeapGraph.Steps steps = new(stop.Token)
            {
                Hearing = walked =>
                {
                    if (walked > whole / 4 && heardAt == 0)
                    {
                        heardAt = walked;
                        stop.Cancel();
                    }
                },
            };

            Assert.Throws<OperationCanceledException>(() => Chain(100_000, steps));
            Assert.True(heardAt > 0 && steps.Count == heardAt,
                $"Stop asked {heardAt:N0} steps into a walk of {whole:N0} ended it at {steps.Count:N0}: Stop leaves a snapshot's analysis running on");
        }));

    /// <summary>A chain of entries under a holder, each referring to one payload that a second root holds too: the steps
    /// its types' retained bytes took, and those bytes.</summary>
    private static (long Steps, long[] Retained) Chain(int length, HeapGraph.Steps steps)
    {
        // The holder (0), the entries (1 to length), the payload and the second root.
        int payload = length + 1;
        int count = length + 3;
        List<(int From, int To)> edges = [(0, 1)];
        for (int i = 1; i <= length; i++)
        {
            if (i < length)
            {
                edges.Add((i, i + 1));
            }
            edges.Add((i, payload));
        }
        edges.Add((payload + 1, payload));
        int[] types = new int[count];
        Array.Fill(types, Entry, 1, length);
        types[payload] = Payload;
        types[payload + 1] = Wrapper;
        long[] retained = TypeRetained(count, [.. edges], [0, payload + 1], types, [.. Enumerable.Repeat(24L, count)], steps);
        return (steps.Count, retained);
    }

    /// <summary>A cache of nodes in use order: the cache (0) holds a list (1) and its dictionary's entries (2); the list holds
    /// its first node, each node its neighbours both ways around and the list, and the entries every node. The steps its
    /// types' retained bytes took, and those bytes.</summary>
    private static (long Steps, long[] Retained) Cache(int length, HeapGraph.Steps steps)
    {
        const int First = 3;
        int count = length + First;
        List<(int From, int To)> edges = [(0, 1), (0, 2), (1, First)];
        for (int i = 0; i < length; i++)
        {
            edges.Add((2, First + i));
            edges.Add((First + i, First + (i + 1) % length));
            edges.Add((First + i, First + (i + length - 1) % length));
            edges.Add((First + i, 1));
        }
        int[] types = new int[count];
        Array.Fill(types, Entry, First, length);
        types[0] = Holder;
        types[1] = Wrapper;
        types[2] = Payload;
        long[] retained = TypeRetained(count, [.. edges], [0], types, [.. Enumerable.Repeat(24L, count)], steps);
        return (steps.Count, retained);
    }

    /// <summary>The objects the roots reach by these edges without passing one that is <paramref name="gone"/>.</summary>
    private static bool[] Reached(int count, (int From, int To)[] edges, int[] roots, Func<int, bool> gone)
    {
        bool[] reached = new bool[count];
        Stack<int> next = new(roots.Where(r => !gone(r)));
        while (next.TryPop(out int at))
        {
            if (reached[at])
            {
                continue;
            }
            reached[at] = true;
            foreach ((int from, int to) in edges)
            {
                if (from == at && !reached[to] && !gone(to))
                {
                    next.Push(to);
                }
            }
        }
        return reached;
    }

    /// <summary>Each type's retained bytes in a graph of these edges, root objects, types and sizes.</summary>
    private static long[] TypeRetained(int count, (int From, int To)[] edges, int[] roots, int[] types, long[] sizes, HeapGraph.Steps? steps = null, int typeCount = 4)
    {
        int[] edgeStart = new int[count + 1];
        foreach ((int from, int _) in edges)
        {
            edgeStart[from + 1]++;
        }
        for (int i = 0; i < count; i++)
        {
            edgeStart[i + 1] += edgeStart[i];
        }
        int[] edgeTarget = new int[edges.Length];
        int[] filled = new int[count];
        foreach ((int from, int to) in edges)
        {
            edgeTarget[edgeStart[from] + filled[from]++] = to;
        }
        return HeapGraph.Dominators.Of(count, edgeStart, edgeTarget, roots, sizes, types, typeCount, CancellationToken.None, steps).TypeRetained;
    }
}
