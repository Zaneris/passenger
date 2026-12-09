using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Runtime;
using Microsoft.Diagnostics.Runtime.DataReaders.Implementation;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A kind of GC root.</summary>
public enum RootKind
{
    StaticReference,
    Handle,
    PinningHandle,
    AsyncPinningHandle,
    RefCountedHandle,
    SizedRefHandle,
    LocalVariable,
    FReachableQueue,
    Runtime,
}

/// <summary>A GC root: its kind, and what names it (a static field, the method whose local it is).</summary>
public sealed record GcRoot(RootKind Kind, string Name, int Thread = 0)
{
    /// <summary>What names it in the person's language: a static field's name, one of a thread's own (<see cref="Thread"/>
    /// -1), a method whose local it is on a managed thread by its id (<see cref="Thread"/> above 0).</summary>
    public Words NameWords => Thread switch
    {
        0 => Words.Verbatim(Name),
        < 0 => ProfilerWords.ThreadStatic(Name),
        _ => ProfilerWords.OnThread(Name, ThreadWords.Numbered(Words.Verbatim(Thread.ToString(CultureInfo.InvariantCulture)))),
    };

    /// <summary>The kind as shown, with a handle's flag, in English as an agent reads it.</summary>
    public string KindName => KindWords.English;

    /// <summary>The kind as shown, said in the person's language.</summary>
    public Words KindWords => Kind switch
    {
        RootKind.StaticReference => ProfilerWords.RootStatic,
        RootKind.Handle => ProfilerWords.RootHandle,
        RootKind.PinningHandle => ProfilerWords.RootPinningHandle,
        RootKind.AsyncPinningHandle => ProfilerWords.RootAsyncPinningHandle,
        RootKind.RefCountedHandle => ProfilerWords.RootRefCountedHandle,
        RootKind.SizedRefHandle => ProfilerWords.RootSizedRefHandle,
        RootKind.LocalVariable => ProfilerWords.RootLocal,
        RootKind.Runtime => ProfilerWords.RootRuntime,
        _ => ProfilerWords.RootFinalizerQueue,
    };

    public string Text => TextWords.English;

    /// <summary>The root as a step of a path says it, in the person's language.</summary>
    public Words TextWords => Name.Length == 0 ? KindWords : ProfilerWords.RootNamed(KindWords, NameWords);
}

/// <summary>A type on the heap and the names of its reference fields by offset, kept while the dump is read since the
/// dump goes once it has been.</summary>
internal sealed class HeapTypeInfo(string name, ulong methodTable, int componentSize, bool isVector)
{
    public string Name { get; } = name;
    public ulong MethodTable { get; } = methodTable;
    public int ComponentSize { get; } = componentSize;

    /// <summary>A one-dimensional array, whose elements are named by index.</summary>
    public bool IsVector { get; } = isVector;

    public Dictionary<int, string> Fields { get; } = [];
}

/// <summary>What a dump's heap held: every object reachable from a GC root, in address order, with its references and
/// the roots; for each object the shortest path that keeps it (a breadth-first walk from the roots, statics first) and
/// what it retains (the dominator tree, Lengauer and Tarjan's). Read with ClrMD; arrays rather than objects, since a
/// heap has millions.</summary>
internal sealed class HeapGraph
{
    /// <summary>A reference held by a dependent handle (ConditionalWeakTable) rather than a field.</summary>
    public const int DependentOffset = -1;

    /// <summary>A reference whose field or element is not known: the runtime's GC heap dump tells only what an object refers to.</summary>
    public const int UnnamedOffset = -2;

    public required ulong[] Address { get; init; }
    public required int[] Type { get; init; }
    public required long[] Size { get; init; }

    /// <summary>The references, each object's from <c>EdgeStart[i]</c> to <c>EdgeStart[i + 1]</c>: the object referred to
    /// and the offset of the field or element that holds it.</summary>
    public required int[] EdgeStart { get; init; }
    public required int[] EdgeTarget { get; init; }
    public required int[] EdgeOffset { get; init; }

    public required HeapTypeInfo[] Types { get; init; }
    public required GcRoot[] Roots { get; init; }

    /// <summary>Per object, the root its shortest path starts at, the object before it on that path (-1 for a root's own
    /// object), the field of that object which holds it, and the path's length.</summary>
    public required int[] Root { get; init; }
    public required int[] Parent { get; init; }
    public required int[] ParentOffset { get; init; }
    public required int[] Depth { get; init; }

    /// <summary>Per object, its retained size: its own and that of every object only it keeps alive.</summary>
    public required long[] Retained { get; init; }

    /// <summary>Per object, where it enters and leaves the dominator tree's walk: one dominates another when its span
    /// holds the other's.</summary>
    public required int[] Enter { get; init; }
    public required int[] Leave { get; init; }

    /// <summary>Per type, the bytes its objects together retain: what would be freed with all of them, those only several
    /// of them keep alive included.</summary>
    public required long[] TypeRetained { get; init; }

    public required int PointerSize { get; init; }

    /// <summary>How long the dump's walk took, and the analysis after it.</summary>
    public TimeSpan Walked { get; internal set; }

    /// <summary>How many objects the dump's walk read with their fields' names, which costs ClrMD's objects per reference:
    /// the rest are read as their references alone.</summary>
    public int NamedFrom { get; internal set; }
    public TimeSpan Analysed { get; internal set; }

    public int Count => Address.Length;

    /// <summary>The object at an address, or -1.</summary>
    public int IndexOf(ulong address) => Array.BinarySearch(Address, address) is var at and >= 0 ? at : -1;

    /// <summary>How the field or element at an offset in an object is said: "_items", "at [3]".</summary>
    public Words Holder(int holder, int offset)
    {
        HeapTypeInfo type = Types[Type[holder]];
        if (offset == DependentOffset)
        {
            return ProfilerWords.DependentHandle;
        }
        if (offset == UnnamedOffset)
        {
            return type.IsVector ? ProfilerWords.AnElement : ProfilerWords.AField;
        }
        if (ElementIndex(holder, offset) is { } index)
        {
            return ProfilerWords.AtIndex(Words.Verbatim(index.ToString(CultureInfo.InvariantCulture)));
        }
        return Words.Verbatim(type.Fields.TryGetValue(offset, out string? field) ? field : "+" + offset.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The index of the element at an offset in an array; null where the holder is no array or names no element.</summary>
    public int? ElementIndex(int holder, int offset)
    {
        HeapTypeInfo type = Types[Type[holder]];
        return offset != DependentOffset && offset != UnnamedOffset && type.IsVector && type.ComponentSize > 0 ? (offset - PointerSize) / type.ComponentSize : null;
    }

    /// <summary>What some objects keep alive together: their bytes, and those of every object no root reaches without them
    /// (one only several of them hold too). A walk of the whole heap.</summary>
    public long RetainedTogether(IReadOnlyList<int> members)
    {
        // The members are marked as reached already, so the walk never passes them.
        bool[] reached = new bool[Count];
        foreach (int member in members)
        {
            reached[member] = true;
        }
        int[] queue = new int[Count];
        int tail = 0;
        for (int i = 0; i < Count; i++)
        {
            if (Parent[i] < 0 && !reached[i])
            {
                reached[i] = true;
                queue[tail++] = i;
            }
        }
        long all = 0;
        foreach (long bytes in Size)
        {
            all += bytes;
        }
        long kept = 0;
        for (int head = 0; head < tail; head++)
        {
            int from = queue[head];
            kept += Size[from];
            for (int e = EdgeStart[from]; e < EdgeStart[from + 1]; e++)
            {
                if (!reached[EdgeTarget[e]])
                {
                    reached[EdgeTarget[e]] = true;
                    queue[tail++] = EdgeTarget[e];
                }
            }
        }
        return all - kept;
    }

    /// <summary>The kind of holder an offset is, the same for every element of an array: what paths are merged by.</summary>
    public int HolderKey(int holder, int offset) => Types[Type[holder]].IsVector && offset != DependentOffset ? int.MinValue : offset;

    /// <summary>Reads a dump of a .NET program's heap. Throws <see cref="HeapUnreadableException"/> when the dump caught the
    /// GC mid-collection, which another dump will not.</summary>
    public static HeapGraph Read(string dump, CancellationToken cancel = default)
    {
        Stopwatch clock = Stopwatch.StartNew();
        using DataTarget target = DataTarget.LoadDump(dump, new DataTargetOptions
        {
            FileLocator = NothingDownloaded.Locator,
            CacheOptions = new CacheOptions { MaxDumpCacheSize = Room.DumpCache },
        });
        if (target.DataReader is IThreadReader threads)
        {
            // First: ClrMD reads a minidump's threads on a task of its own, through the file the dump's memory is read from.
            threads.EnumerateOSThreadIds();
        }
        if (target.ClrVersions.Length == 0)
        {
            throw new ProfilerFailure(ProfilerWords.DumpWithoutRuntime);
        }
        ClrInfo clr = target.ClrVersions[0];
        using ClrRuntime runtime = ProgramRuntimes.Open(clr);
        ClrHeap heap;
        try
        {
            heap = runtime.Heap;
        }
        catch (NotSupportedException)
        {
            // ClrMD reads no runtime newer than it knows (.NET 11's for ClrMD 3).
            throw new ProfilerFailure(ProfilerWords.RuntimeTooNew(Words.Verbatim(clr.Version.Major.ToString(CultureInfo.InvariantCulture) + "." + clr.Version.Minor.ToString(CultureInfo.InvariantCulture))));
        }
        if (!heap.CanWalkHeap)
        {
            throw new HeapUnreadableException();
        }
        Reading reading = new(runtime, target.DataReader.PointerSize);
        reading.Walk(cancel);
        reading.FindRoots();
        TimeSpan walked = clock.Elapsed;
        HeapGraph graph = reading.Analyse(cancel);
        graph.NamedFrom = reading.NamedFrom;
        graph.Walked = walked;
        graph.Analysed = clock.Elapsed - walked;
        return graph;
    }

    /// <summary>ClrMD's file locator for what a dump lacks, which finds nothing: a program run here never needs
    /// downloads from symbol servers, nor the symbol cache and sign-in they would bring.</summary>
    private sealed class NothingDownloaded : IFileLocator
    {
        public static readonly NothingDownloaded Locator = new();

        public string? FindPEImage(string fileName, int buildTimeStamp, int imageSize, bool checkProperties) => null;

        public string? FindPEImage(string fileName, SymbolProperties archivedUnder, ImmutableArray<byte> buildIdOrUUID, OSPlatform originalPlatform, bool checkProperties) => null;
    }

    /// <summary>A heap's objects and references as a reader finds them, each object's references after it, then its roots;
    /// then what is reachable from them (<see cref="Analyse"/>). What is found is kept in blocks, each pass's arrays let go
    /// as the next takes their place, and a heap whose objects need more than the read may hold (<see cref="Room"/>) is
    /// refused as soon as those found say so.</summary>
    internal class Building(Room? room = null)
    {
        private readonly Room room = room ?? Room.AtHand();
        private readonly Dictionary<ulong, int> typeOf = [];
        private readonly Blocks<ulong> addresses = new();
        private readonly Blocks<int> objectTypes = new();
        private readonly Blocks<long> sizes = new();
        private readonly Blocks<int> edgeStarts = new();
        private readonly Blocks<ulong> edgeTargets = new();
        private readonly Blocks<int> edgeOffsets = new();
        private readonly List<GcRoot> roots = [];
        private readonly Dictionary<GcRoot, int> rootIds = [];
        private readonly List<(ulong Object, int Root)> rooted = [];

        /// <summary>The addresses as the walk found them, once it has ended.</summary>
        private ulong[]? walked;

        /// <summary>The addresses sorted, and beside each its object's place in the walk, only when the walk found them out
        /// of order: in order, they are looked up where the walk wrote them.</summary>
        private ulong[]? sorted;
        private int[]? order;

        /// <summary>The types found, by their index.</summary>
        public List<HeapTypeInfo> Found { get; } = [];

        /// <summary>How many objects have been found.</summary>
        public int Objects => addresses.Count;

        /// <summary>The index of the type of a method table, made the first time it is found.</summary>
        public int TypeOf(ulong methodTable, Func<HeapTypeInfo> made)
        {
            if (!typeOf.TryGetValue(methodTable, out int index))
            {
                index = Found.Count;
                typeOf[methodTable] = index;
                Found.Add(made());
            }
            return index;
        }

        /// <summary>An object found, its references to follow.</summary>
        public void Add(ulong address, int type, long size)
        {
            if ((addresses.Count & 0xFFF) == 0)
            {
                room.Holds(addresses.Count, edgeTargets.Count);
            }
            addresses.Add(address);
            objectTypes.Add(type);
            sizes.Add(size);
            edgeStarts.Add(edgeTargets.Count);
        }

        /// <summary>A reference of the object found last, and where in it it is held.</summary>
        public void Refers(ulong target, int offset)
        {
            if ((edgeTargets.Count & 0xFFFF) == 0xFFFF)
            {
                room.Holds(addresses.Count, edgeTargets.Count);
            }
            edgeTargets.Add(target);
            edgeOffsets.Add(offset);
        }

        /// <summary>The objects all found: what the rest looks up by address is put in address order.</summary>
        public void EndObjects()
        {
            room.Holds(addresses.Count, edgeTargets.Count);
            edgeStarts.Add(edgeTargets.Count);
            walked = addresses.Settled();
            // Regions need not come in address order; what the rest looks up by address must.
            bool ascending = true;
            for (int i = 1; i < walked.Length && ascending; i++)
            {
                ascending = walked[i] > walked[i - 1];
            }
            if (!ascending)
            {
                sorted = (ulong[])walked.Clone();
                order = new int[sorted.Length];
                for (int i = 0; i < order.Length; i++)
                {
                    order[i] = i;
                }
                Array.Sort(sorted, order);
            }
        }

        /// <summary>A root of an object.</summary>
        public void Root(ulong address, GcRoot root)
        {
            if (!rootIds.TryGetValue(root, out int id))
            {
                id = roots.Count;
                rootIds[root] = id;
                roots.Add(root);
            }
            rooted.Add((address, id));
        }

        private int Find(ulong address)
        {
            if (sorted is null)
            {
                return Array.BinarySearch(walked!, address) is var found and >= 0 ? found : -1;
            }
            int at = Array.BinarySearch(sorted, address);
            return at >= 0 ? order![at] : -1;
        }

        /// <summary>The reachable objects, their shortest paths, and their retained sizes; where <paramref name="unrooted"/> is
        /// given, an object no root reaches is its root's own, kept, else it is passed over.</summary>
        public HeapGraph Analyse(int pointerSize, CancellationToken cancel, GcRoot? unrooted = null)
        {
            int count = walked!.Length;
            int[]? starts = edgeStarts.Settled();
            int[]? offsets = edgeOffsets.Settled();
            // Each reference's object by its place in the walk, the addresses let go block by block as they are found.
            int[]? targetIndex = new int[edgeTargets.Count];
            int found = 0;
            while (edgeTargets.TryTake(out ArraySegment<ulong> targets))
            {
                foreach (ulong target in targets)
                {
                    targetIndex[found++] = Find(target);
                }
                cancel.ThrowIfCancellationRequested();
            }
            Paths? paths = Shortest(count, starts, targetIndex, offsets, unrooted, cancel);
            sorted = null;

            // Only what is reachable is kept, in address order, each array let go once what is kept of it is taken.
            int[]? kept = new int[count];
            int live = 0;
            for (int at = 0; at < count; at++)
            {
                int old = order is null ? at : order[at];
                kept[old] = paths.Root[old] >= 0 ? live++ : -1;
            }
            ulong[] address = Kept(ref walked, kept, live);
            int[] type = objectTypes.Kept(kept, live);
            long[] size = sizes.Kept(kept, live);
            int[]? root = paths.Root;
            int[]? parent = paths.Parent;
            int[]? parentOffset = paths.ParentOffset;
            int[]? depth = paths.Depth;
            int[] rootObjects = paths.RootObjects;
            paths = null;
            int[] newRoot = Kept(ref root, kept, live);
            for (int old = 0; old < count; old++)
            {
                parent[old] = parent[old] < 0 ? -1 : kept[parent[old]];
            }
            int[] newParent = Kept(ref parent, kept, live);
            int[] newParentOffset = Kept(ref parentOffset, kept, live);
            int[] newDepth = Kept(ref depth, kept, live);
            cancel.ThrowIfCancellationRequested();
            int[] edgeStart = new int[live + 1];
            int edgeCount = 0;
            for (int at = 0; at < count; at++)
            {
                int old = order is null ? at : order[at];
                if (kept[old] < 0)
                {
                    continue;
                }
                edgeStart[kept[old]] = edgeCount;
                for (int e = starts[old]; e < starts[old + 1]; e++)
                {
                    edgeCount += targetIndex[e] >= 0 ? 1 : 0;
                }
            }
            edgeStart[live] = edgeCount;
            int[] edgeOffset = new int[edgeCount];
            int edge = 0;
            for (int at = 0; at < count; at++)
            {
                int old = order is null ? at : order[at];
                for (int e = starts[old]; kept[old] >= 0 && e < starts[old + 1]; e++)
                {
                    if (targetIndex[e] >= 0)
                    {
                        edgeOffset[edge++] = offsets[e];
                    }
                }
            }
            offsets = null;
            int[] edgeTarget = new int[edgeCount];
            edge = 0;
            for (int at = 0; at < count; at++)
            {
                int old = order is null ? at : order[at];
                for (int e = starts[old]; kept[old] >= 0 && e < starts[old + 1]; e++)
                {
                    if (targetIndex[e] >= 0)
                    {
                        edgeTarget[edge++] = kept[targetIndex[e]];
                    }
                }
            }
            targetIndex = null;
            starts = null;
            for (int i = 0; i < rootObjects.Length; i++)
            {
                rootObjects[i] = kept[rootObjects[i]];
            }
            kept = null;
            order = null;
            cancel.ThrowIfCancellationRequested();

            Dominators dominators = Dominators.Of(live, edgeStart, edgeTarget, rootObjects, size, type, Found.Count, cancel);
            return new HeapGraph
            {
                Address = address,
                Type = type,
                Size = size,
                EdgeStart = edgeStart,
                EdgeTarget = edgeTarget,
                EdgeOffset = edgeOffset,
                Types = [.. Found],
                Roots = [.. roots],
                Root = newRoot,
                Parent = newParent,
                ParentOffset = newParentOffset,
                Depth = newDepth,
                Retained = dominators.Retained,
                Enter = dominators.Enter,
                Leave = dominators.Leave,
                TypeRetained = dominators.TypeRetained,
                PointerSize = pointerSize,
            };
        }

        /// <summary>What is kept of an array of the walk's objects, in the order kept, the array let go.</summary>
        private T[] Kept<T>(ref T[]? all, int[] kept, int live)
        {
            T[] made = new T[live];
            for (int old = 0; old < kept.Length; old++)
            {
                if (kept[old] >= 0)
                {
                    made[kept[old]] = all![old];
                }
            }
            all = null;
            return made;
        }

        /// <summary>Breadth first from the roots, statics first: each object's shortest path, by its place in the walk.</summary>
        private Paths Shortest(int count, int[] starts, int[] targetIndex, int[] offsets, GcRoot? unrooted, CancellationToken cancel)
        {
            int[] root = new int[count];
            Array.Fill(root, -1);
            int[] parent = new int[count];
            Array.Fill(parent, -1);
            int[] parentOffset = new int[count];
            int[] depth = new int[count];
            int[] queue = new int[count];
            int tail = 0;
            int head = 0;
            List<int> rootObjects = [];
            foreach ((ulong rootObject, int id) in rooted.OrderBy(r => roots[r.Root].Kind))
            {
                if (Find(rootObject) is var at and >= 0 && root[at] < 0)
                {
                    root[at] = id;
                    queue[tail++] = at;
                    rootObjects.Add(at);
                }
            }
            Spread();
            if (unrooted is not null)
            {
                int id = -1;
                for (int at = 0; at < count; at++)
                {
                    if (root[at] < 0)
                    {
                        if (id < 0)
                        {
                            id = roots.Count;
                            roots.Add(unrooted);
                        }
                        root[at] = id;
                        queue[tail++] = at;
                        rootObjects.Add(at);
                        Spread();
                    }
                }
            }
            return new Paths(root, parent, parentOffset, depth, [.. rootObjects]);

            void Spread()
            {
                for (; head < tail; head++)
                {
                    int from = queue[head];
                    for (int e = starts[from]; e < starts[from + 1]; e++)
                    {
                        int to = targetIndex[e];
                        if (to >= 0 && root[to] < 0)
                        {
                            root[to] = root[from];
                            parent[to] = from;
                            parentOffset[to] = offsets[e];
                            depth[to] = depth[from] + 1;
                            queue[tail++] = to;
                        }
                    }
                    if ((head & 0xFFFF) == 0)
                    {
                        cancel.ThrowIfCancellationRequested();
                    }
                }
            }
        }

        /// <summary>Per object of the walk, the root its shortest path starts at (-1 for one no root reaches), the object
        /// before it on that path, the field of that object which holds it and the path's length; and the roots' own objects.</summary>
        private sealed record Paths(int[] Root, int[] Parent, int[] ParentOffset, int[] Depth, int[] RootObjects);
    }

    /// <summary>A dump's walk through ClrMD: the objects and references as found, then the roots.</summary>
    private sealed class Reading(ClrRuntime runtime, int pointerSize) : Building
    {
        private readonly ClrHeap heap = runtime.Heap;

        /// <summary>An object's bytes as last read, kept for the next: its references are read from them.</summary>
        private byte[] bytes = new byte[4096];

        /// <summary>The offsets of the last object's references whose fields its type has not named yet (<see cref="References"/>).</summary>
        private readonly List<int> unnamed = [];

        /// <summary>How many objects were read with their fields' names (<see cref="Named"/>).</summary>
        public int NamedFrom { get; private set; }

        public void Walk(CancellationToken cancel)
        {
            (ulong Key, ulong Value)[] dependents = Dependents();
            foreach (ClrObject item in heap.EnumerateObjects())
            {
                if (item.IsFree || item.Type is not { } type)
                {
                    continue;
                }
                int index = TypeIndex(type);
                ulong size = item.Size;
                Add(item.Address, index, (long)size);
                if (type.ContainsPointers && type.GCDesc is { IsEmpty: false } layout && size <= int.MaxValue && References(item, layout, (int)size, index, type.IsArray))
                {
                    Named(type, index);
                }
                // What a ConditionalWeakTable keeps alive for a key, whatever the key's type holds.
                for (int at = FirstDependent(dependents, item.Address); at < dependents.Length && dependents[at].Key == item.Address; at++)
                {
                    Refers(dependents[at].Value, DependentOffset);
                }
                if ((Objects & 0xFFFF) == 0)
                {
                    cancel.ThrowIfCancellationRequested();
                }
            }
            // As large as the largest object read, and read from no more.
            bytes = [];
            EndObjects();
        }

        /// <summary>An object's references from its bytes and its type's layout, each with where it is held: no reference is
        /// made of them, nor its object's type looked up, which a million objects would pay for. True where a field holds one
        /// whose name its type has not been given yet, its offset kept (<see cref="unnamed"/>).</summary>
        private bool References(ClrObject item, GCDesc layout, int size, int index, bool array)
        {
            if (bytes.Length < size)
            {
                bytes = new byte[Math.Max(size, bytes.Length * 2)];
            }
            int read = runtime.DataTarget.DataReader.Read(item.Address, bytes.AsSpan(0, size));
            if (read <= pointerSize)
            {
                return false;
            }
            unnamed.Clear();
            foreach ((ulong target, int at) in layout.WalkObject(bytes, read))
            {
                // The layout counts from the object's method table, a reference's offset from its first field.
                int offset = at - pointerSize;
                Refers(target, offset);
                if (!array && !Found[index].Fields.ContainsKey(offset))
                {
                    unnamed.Add(offset);
                }
            }
            return unnamed.Count > 0;
        }

        /// <summary>The names of the fields an object holds references in that its type has not been given yet (a type's first
        /// object's, and one holding a field none before it did), read from its type's fields at their offsets (<see
        /// cref="FieldAt"/>), what each refers to never looked at.</summary>
        private void Named(ClrType type, int index)
        {
            NamedFrom++;
            ImmutableArray<ClrInstanceField> fields = type.Fields;
            foreach (int offset in unnamed)
            {
                if (FieldName(fields, offset) is { } name)
                {
                    Found[index].Fields.TryAdd(offset, name);
                }
            }
        }

        /// <summary>The runtime's dependent handles (a ConditionalWeakTable's entries), each key and the object it keeps alive,
        /// in the keys' order.</summary>
        private (ulong Key, ulong Value)[] Dependents()
        {
            List<(ulong Key, ulong Value)> found = [];
            foreach (ClrHandle handle in runtime.EnumerateHandles())
            {
                if (handle.HandleKind == ClrHandleKind.Dependent && handle.Object.Address != 0 && handle.Dependent.Address != 0)
                {
                    found.Add((handle.Object.Address, handle.Dependent.Address));
                }
            }
            found.Sort();
            return [.. found];
        }

        /// <summary>Where a key's dependent handles begin among them, or past their end when it has none.</summary>
        private static int FirstDependent((ulong Key, ulong Value)[] dependents, ulong key) =>
            Passenger.Core.Sorted.FirstAtOrAfter<(ulong Key, ulong Value), ulong>(dependents, static d => d.Key, key);

        /// <summary>The name of the field holding a reference at an offset of an object's data: a struct field's with its own
        /// field's within it (a primitive's value field, which is its own type's, passed over); null where no field is there.</summary>
        private static string? FieldName(ImmutableArray<ClrInstanceField> fields, int offset)
        {
            if (FieldAt(fields, offset) is not { } outer)
            {
                return null;
            }
            string name = outer.Name ?? "?";
            return outer.IsValueType && outer.Type is { IsValueType: true } held && FieldAt(held.Fields, offset - outer.Offset) is { Name: { } inner } within
                && !(within == outer && inner == "m_value") ? $"{name}.{inner}" : name;
        }

        /// <summary>The field an offset of an object's data lies in: the last to begin at or before it (the first of those
        /// beginning there), by offsets alone, as a field's size is its type's, which a dump answers in milliseconds.</summary>
        private static ClrInstanceField? FieldAt(ImmutableArray<ClrInstanceField> fields, int offset)
        {
            ClrInstanceField? at = null;
            foreach (ClrInstanceField field in fields)
            {
                if (field.Offset <= offset && (at is null || at.Offset < field.Offset))
                {
                    at = field;
                }
            }
            return at;
        }

        private int TypeIndex(ClrType type) => TypeOf(type.MethodTable, () =>
            new HeapTypeInfo(type.Name ?? "(unnamed)", type.MethodTable, type.ComponentSize, type.IsArray && (type.Name?.EndsWith("[]", StringComparison.Ordinal) ?? false)));

        /// <summary>Statics first, named by their field, then what the runtime itself counts as roots.</summary>
        public void FindRoots()
        {
            foreach (ClrModule module in runtime.EnumerateModules())
            {
                foreach ((ulong methodTable, int _) in module.EnumerateTypeDefToMethodTableMap())
                {
                    if (runtime.GetTypeByMethodTable(methodTable) is not { } type || type.StaticFields.Length == 0)
                    {
                        continue;
                    }
                    foreach (ClrStaticField field in type.StaticFields)
                    {
                        if (field.IsObjectReference && StaticSlot(field) is var slot and not 0
                            && runtime.DataTarget.DataReader.ReadPointer(slot) is var value and not 0)
                        {
                            Root(value, new GcRoot(RootKind.StaticReference, $"{type.Name}.{field.Name}"));
                        }
                    }
                }
            }
            foreach (ClrRoot root in heap.EnumerateRoots())
            {
                Root(root.Object.Address, root.RootKind switch
                {
                    ClrRootKind.Stack when root is ClrStackRoot { StackFrame: { } frame } => new GcRoot(RootKind.LocalVariable, Method(frame), frame.Thread?.ManagedThreadId ?? 0),
                    ClrRootKind.Stack => new GcRoot(RootKind.LocalVariable, string.Empty),
                    ClrRootKind.PinnedHandle => new GcRoot(RootKind.PinningHandle, string.Empty),
                    ClrRootKind.AsyncPinnedHandle => new GcRoot(RootKind.AsyncPinningHandle, string.Empty),
                    ClrRootKind.RefCountedHandle => new GcRoot(RootKind.RefCountedHandle, string.Empty),
                    ClrRootKind.SizedRefHandle => new GcRoot(RootKind.SizedRefHandle, string.Empty),
                    ClrRootKind.FinalizerQueue => new GcRoot(RootKind.FReachableQueue, string.Empty),
                    _ => new GcRoot(RootKind.Handle, string.Empty),
                });
            }
        }

        private static string Method(ClrStackFrame frame)
        {
            return frame.Method is { } m ? $"{m.Type?.Name}.{m.Name}" : frame.FrameName ?? "?";
        }

        /// <summary>Where a static reference is kept, once its type's statics are made.</summary>
        private ulong StaticSlot(ClrStaticField field)
        {
            foreach (ClrAppDomain domain in runtime.AppDomains)
            {
                if (field.IsInitialized(domain) && field.GetAddress(domain) is var address and not 0)
                {
                    return address;
                }
            }
            return 0;
        }

        /// <summary>The reachable objects, their shortest paths, and their retained sizes.</summary>
        public HeapGraph Analyse(CancellationToken cancel) => Analyse(pointerSize, cancel);
    }

    /// <summary>The dominator tree of the reachable graph under a root of its own that refers to every root object
    /// (Lengauer and Tarjan's, path compression without balancing), and what it gives: each object's retained size, its
    /// span in the tree's walk, and each type's retained bytes.</summary>
    internal sealed class Dominators
    {
        public required long[] Retained { get; init; }
        public required int[] Enter { get; init; }
        public required int[] Leave { get; init; }
        public required long[] TypeRetained { get; init; }

        public static Dominators Of(int count, int[] edgeStart, int[] edgeTarget, int[] rootObjects, long[] size, int[] type, int typeCount, CancellationToken cancel,
            Steps? steps = null)
        {
            steps ??= new Steps(cancel);
            int nodes = count + 1;
            int top = count;
            int[] idom = Immediate(count, edgeStart, edgeTarget, rootObjects, cancel, out int[]? vertex, out int numbered, out int[]? finished, out int left);

            // Retained sizes, children before their dominators; the root of its own retains everything, kept nowhere.
            long[] retained = new long[count];
            size.AsSpan().CopyTo(retained);
            for (int i = numbered - 1; i > 0; i--)
            {
                int n = vertex[i];
                if (idom[n] != top)
                {
                    retained[idom[n]] += retained[n];
                }
            }

            // The dominator tree's walk: each object's span.
            int[] childStart = new int[nodes + 1];
            for (int i = 1; i < numbered; i++)
            {
                childStart[idom[vertex[i]] + 1]++;
            }
            vertex = null;
            for (int i = 0; i < nodes; i++)
            {
                childStart[i + 1] += childStart[i];
            }
            // Siblings in reverse of the order the numbering walk left them, so those referring to an object mostly come before it.
            int[] children = new int[childStart[nodes]];
            int[] next = new int[nodes];
            for (int i = left - 1; i >= 0; i--)
            {
                int n = finished[i];
                if (n != top)
                {
                    children[childStart[idom[n]] + next[idom[n]]++] = n;
                }
            }
            finished = null;
            // The root of its own enters first and leaves last, its span kept nowhere.
            int[] enter = new int[count];
            int[] leave = new int[count];
            int[] stack = new int[nodes];
            Array.Clear(next);
            int sp = 0;
            int clock = 1;
            stack[sp++] = top;
            while (sp > 0)
            {
                int v = stack[sp - 1];
                if (childStart[v] + next[v] < childStart[v + 1])
                {
                    int child = children[childStart[v] + next[v]++];
                    enter[child] = clock++;
                    stack[sp++] = child;
                    continue;
                }
                if (v != top)
                {
                    leave[v] = clock++;
                }
                sp--;
            }
            cancel.ThrowIfCancellationRequested();

            // Each type's retained bytes: those of its outermost objects, and of each object only its objects together keep.
            Dictionary<int, int[]> together = Together(count, idom, childStart, children, rootObjects, enter, leave, edgeStart, edgeTarget, type, typeCount, stack, next, steps);
            long[] typeRetained = new long[typeCount];
            int[] open = new int[typeCount];
            Array.Clear(next);
            sp = 0;
            stack[sp++] = top;
            while (sp > 0)
            {
                int v = stack[sp - 1];
                if (childStart[v] + next[v] < childStart[v + 1])
                {
                    int child = children[childStart[v] + next[v]++];
                    if (open[type[child]]++ == 0)
                    {
                        typeRetained[type[child]] += retained[child];
                    }
                    foreach (int t in together.GetValueOrDefault(child, []))
                    {
                        if (open[t]++ == 0)
                        {
                            typeRetained[t] += retained[child];
                        }
                    }
                    stack[sp++] = child;
                    continue;
                }
                if (v != top)
                {
                    open[type[v]]--;
                    foreach (int t in together.GetValueOrDefault(v, []))
                    {
                        open[t]--;
                    }
                }
                sp--;
            }
            return new Dominators
            {
                Retained = retained,
                Enter = enter,
                Leave = leave,
                TypeRetained = typeRetained,
            };
        }

        /// <summary>Each object's immediate dominator under the root of its own, with the objects in the order a depth-first
        /// walk from that root numbered them (<paramref name="vertex"/>) and the order it left them in
        /// (<paramref name="finished"/>). The references turned around and every other working array go as it returns.</summary>
        private static int[] Immediate(int count, int[] edgeStart, int[] edgeTarget, int[] rootObjects, CancellationToken cancel,
            out int[] vertex, out int numbered, out int[] finished, out int left)
        {
            int nodes = count + 1;
            int top = count;
            // Successors of the root of its own are the root objects; predecessors are counted from both.
            int[] predecessorStart = new int[nodes + 1];
            for (int e = 0; e < edgeTarget.Length; e++)
            {
                predecessorStart[edgeTarget[e] + 1]++;
            }
            foreach (int r in rootObjects)
            {
                predecessorStart[r + 1]++;
            }
            for (int i = 0; i < nodes; i++)
            {
                predecessorStart[i + 1] += predecessorStart[i];
            }
            int[] predecessors = new int[predecessorStart[nodes]];
            int[] filled = new int[nodes];
            for (int from = 0; from < count; from++)
            {
                for (int e = edgeStart[from]; e < edgeStart[from + 1]; e++)
                {
                    int to = edgeTarget[e];
                    predecessors[predecessorStart[to] + filled[to]++] = from;
                }
            }
            foreach (int r in rootObjects)
            {
                predecessors[predecessorStart[r] + filled[r]++] = top;
            }

            // Depth-first numbering from the root of its own, and the order the walk leaves the objects in.
            int[] number = new int[nodes];
            Array.Fill(number, -1);
            int[] order = new int[nodes];
            int[] dfsParent = new int[nodes];
            int[] done = new int[nodes];
            int found = 0;
            int ended = 0;
            int[] stack = new int[nodes];
            int[] next = new int[nodes];
            int sp = 0;
            number[top] = found;
            order[found++] = top;
            dfsParent[top] = -1;
            stack[sp++] = top;
            while (sp > 0)
            {
                int v = stack[sp - 1];
                int successor = -1;
                if (v == top)
                {
                    while (next[v] < rootObjects.Length && successor < 0)
                    {
                        int w = rootObjects[next[v]++];
                        successor = number[w] < 0 ? w : -1;
                    }
                }
                else
                {
                    while (edgeStart[v] + next[v] < edgeStart[v + 1] && successor < 0)
                    {
                        int w = edgeTarget[edgeStart[v] + next[v]++];
                        successor = number[w] < 0 ? w : -1;
                    }
                }
                if (successor < 0)
                {
                    done[ended++] = v;
                    sp--;
                    continue;
                }
                number[successor] = found;
                order[found++] = successor;
                dfsParent[successor] = v;
                stack[sp++] = successor;
            }
            cancel.ThrowIfCancellationRequested();

            // The numbering's arrays serve again: its stack links the buckets, its places head them, the fill's counts hold a path.
            int[] bucketNext = stack;
            int[] bucketHead = next;
            int[] path = filled;
            Array.Fill(bucketHead, -1);
            int[] semi = new int[nodes];
            int[] ancestor = new int[nodes];
            int[] best = new int[nodes];
            int[] idom = new int[nodes];
            Array.Fill(ancestor, -1);
            for (int i = 0; i < nodes; i++)
            {
                semi[i] = i;
                best[i] = i;
            }
            for (int i = found - 1; i > 0; i--)
            {
                int n = order[i];
                int p = dfsParent[n];
                int s = p;
                for (int k = predecessorStart[n]; k < predecessorStart[n + 1]; k++)
                {
                    int v = predecessors[k];
                    if (number[v] < 0)
                    {
                        continue;
                    }
                    int candidate = number[v] <= number[n] ? v : semi[Lowest(v)];
                    if (number[candidate] < number[s])
                    {
                        s = candidate;
                    }
                }
                semi[n] = s;
                bucketNext[n] = bucketHead[s];
                bucketHead[s] = n;
                ancestor[n] = p;
                best[n] = n;
                for (int v = bucketHead[p]; v >= 0; v = bucketNext[v])
                {
                    // Dominated by its semidominator, or as another object is, whose own dominator is taken once all are found.
                    int y = Lowest(v);
                    idom[v] = semi[y] == semi[v] ? p : y;
                }
                bucketHead[p] = -1;
                if ((i & 0xFFFF) == 0)
                {
                    cancel.ThrowIfCancellationRequested();
                }
            }
            for (int i = 1; i < found; i++)
            {
                int n = order[i];
                if (idom[n] != semi[n])
                {
                    idom[n] = idom[idom[n]];
                }
            }
            vertex = order;
            numbered = found;
            finished = done;
            left = ended;
            return idom;

            // The ancestor of v, on the forest built so far, whose semidominator is numbered lowest; compresses the path.
            int Lowest(int v)
            {
                if (ancestor[v] < 0)
                {
                    return v;
                }
                int length = 0;
                for (int a = v; ancestor[ancestor[a]] >= 0; a = ancestor[a])
                {
                    path[length++] = a;
                }
                for (int i = length - 1; i >= 0; i--)
                {
                    int a = path[i];
                    int up = ancestor[a];
                    if (number[semi[best[up]]] < number[semi[best[a]]])
                    {
                        best[a] = best[up];
                    }
                    ancestor[a] = ancestor[up];
                }
                return best[v];
            }
        }

        /// <summary>The types whose objects together, and none alone, keep an object alive, by object (only those with any):
        /// every path from the roots to it passes one of them. An object is so kept by a type when each object referring to
        /// it (but those it dominates) is of the type or so kept, down the dominator tree to its own dominator. Found in a
        /// walk of the tree, an object not yet found counting as kept by every type, then in walks of only what lies under
        /// an object whose types changed after its walk: each settles on the most types it can be kept by.</summary>
        private static Dictionary<int, int[]> Together(int count, int[] idom, int[] childStart, int[] children, int[] rootObjects,
            int[] enter, int[] leave, int[] edgeStart, int[] edgeTarget, int[] type, int typeCount, int[] stack, int[] next, Steps steps)
        {
            const byte Held = 0;
            const byte Found = 1;
            const byte Unfound = 2;
            int top = count;
            // Only an object no edge from its dominator reaches can be kept by objects together; the rest are held.
            byte[] shared = new byte[count];
            for (int v = 0; v < count; v++)
            {
                shared[v] = enter[v] == 0 ? Held : Unfound;
            }
            // The root of its own dominates its objects and refers to each.
            foreach (int r in rootObjects)
            {
                shared[r] = Held;
            }
            steps.Take(rootObjects.Length);
            for (int a = 0; a < count; a++)
            {
                for (int e = edgeStart[a]; e < edgeStart[a + 1]; e++)
                {
                    if (idom[edgeTarget[e]] == a)
                    {
                        shared[edgeTarget[e]] = Held;
                    }
                }
                steps.Take(1 + edgeStart[a + 1] - edgeStart[a]);
            }
            bool any = shared.AsSpan().Contains(Unfound);

            Dictionary<int, int[]> together = [];
            if (!any)
            {
                return together;
            }
            // Per type, its deepest object on the way down; the types with one, deepest first, linked around head.
            int[] near = new int[typeCount];
            Array.Fill(near, -1);
            int head = typeCount;
            int[] previous = new int[typeCount + 1];
            int[] following = new int[typeCount + 1];
            previous[head] = head;
            following[head] = head;
            // What each object on the way down changed, after a mark (Type -1) holding the deepest unfound object above it.
            List<(int Type, int Near, int Previous, int Following)> undo = [];
            int unfound = -1;
            // Per shared object, where kept holds its types so far, their count first (-1, not found yet), its own type left out.
            int[] keptAt = new int[count];
            Array.Fill(keptAt, -1);
            List<int> kept = [];
            // The objects whose types changed since what lies under them was walked, which that walk went by.
            bool[] stale = new bool[count];
            List<int> changed = [];
            // Per object, the walk it last lay on the way to a stale one in, and those of its children that do, linked.
            int[] onWay = new int[count + 1];
            int[] firstOn = new int[count + 1];
            int[] nextOn = new int[count + 1];
            int walk = 1;
            // Every object first, from the root of its own.
            Walk(whole: true);
            List<int> work = [];
            while (changed.Count > 0)
            {
                (work, changed) = (changed, work);
                changed.Clear();
                walk++;
                bool some = false;
                foreach (int a in work)
                {
                    if (!stale[a])
                    {
                        continue;
                    }
                    some = true;
                    int walked = 1;
                    for (int v = a; v != top && onWay[v] != walk; v = idom[v], walked++)
                    {
                        onWay[v] = walk;
                        int p = idom[v];
                        if (onWay[p] != walk)
                        {
                            firstOn[p] = -1;
                        }
                        nextOn[v] = firstOn[p];
                        firstOn[p] = v;
                    }
                    onWay[top] = walk;
                    steps.Take(walked);
                }
                if (some)
                {
                    Walk(whole: false);
                }
            }
            for (int v = 0; v < count; v++)
            {
                if (keptAt[v] >= 0 && kept[keptAt[v]] > 0)
                {
                    together[v] = [.. kept.GetRange(keptAt[v] + 1, kept[keptAt[v]])];
                }
            }
            return together;

            bool Dominates(int v, int p) => enter[v] <= enter[p] && leave[p] <= leave[v];

            // The dominator tree walked from the root of its own: whole, or only down to each stale object and all under it.
            void Walk(bool whole)
            {
                // The depth on the stack below which every object is walked; -1 on the way to the stale ones.
                int wholeFrom = whole ? 0 : -1;
                int sp = 0;
                stack[sp++] = top;
                next[top] = whole ? 0 : firstOn[top];
                while (sp > 0)
                {
                    int v = stack[sp - 1];
                    int child = -1;
                    if (wholeFrom >= 0)
                    {
                        if (childStart[v] + next[v] < childStart[v + 1])
                        {
                            child = children[childStart[v] + next[v]++];
                        }
                    }
                    else if (next[v] >= 0)
                    {
                        child = next[v];
                        next[v] = nextOn[child];
                    }
                    if (child >= 0)
                    {
                        if (wholeFrom < 0 && stale[child])
                        {
                            wholeFrom = sp;
                        }
                        stack[sp++] = child;
                        next[child] = wholeFrom >= 0 ? 0 : onWay[child] == walk ? firstOn[child] : -1;
                        Enter(child, wholeFrom >= 0);
                        continue;
                    }
                    if (v != top)
                    {
                        Leave();
                    }
                    sp--;
                    if (wholeFrom == sp)
                    {
                        wholeFrom = -1;
                    }
                }
            }

            void Enter(int a, bool whole)
            {
                undo.Add((-1, unfound, 0, 0));
                Touch(type[a], a);
                int walked = 2;
                if (shared[a] == Unfound)
                {
                    unfound = a;
                }
                else if (keptAt[a] >= 0)
                {
                    int at = keptAt[a];
                    int types = kept[at];
                    for (int i = 1; i <= types; i++)
                    {
                        Touch(kept[at + i], a);
                    }
                    walked += types;
                }
                if (whole)
                {
                    stale[a] = false;
                    for (int e = edgeStart[a]; e < edgeStart[a + 1]; e++)
                    {
                        int w = edgeTarget[e];
                        if (shared[w] != Held && !Dominates(w, a))
                        {
                            Reach(w);
                        }
                    }
                    walked += edgeStart[a + 1] - edgeStart[a];
                }
                steps.Take(walked);
            }

            void Leave()
            {
                int walked = 0;
                while (undo[^1] is var (t, wasNear, wasPrevious, wasFollowing) && t >= 0)
                {
                    undo.RemoveAt(undo.Count - 1);
                    following[head] = following[t];
                    previous[following[t]] = head;
                    if (wasNear >= 0)
                    {
                        previous[t] = wasPrevious;
                        following[t] = wasFollowing;
                        following[wasPrevious] = t;
                        previous[wasFollowing] = t;
                    }
                    near[t] = wasNear;
                    walked++;
                }
                unfound = undo[^1].Near;
                undo.RemoveAt(undo.Count - 1);
                steps.Take(walked + 1);
            }

            // The type's deepest object on the way down is now a, first in the list.
            void Touch(int t, int a)
            {
                undo.Add((t, near[t], previous[t], following[t]));
                if (near[t] >= 0)
                {
                    following[previous[t]] = following[t];
                    previous[following[t]] = previous[t];
                }
                previous[t] = head;
                following[t] = following[head];
                previous[following[head]] = t;
                following[head] = t;
                near[t] = a;
            }

            // A reference from the object entered last to a shared one: the types between them and its dominator bound it.
            void Reach(int w)
            {
                int floor = idom[w] == top ? 0 : enter[idom[w]];
                // An object not yet found between them, kept by every type, bounds nothing.
                if (unfound >= 0 && enter[unfound] > floor)
                {
                    return;
                }
                if (keptAt[w] < 0)
                {
                    int at = kept.Count;
                    keptAt[w] = at;
                    kept.Add(0);
                    for (int t = following[head]; t != head && enter[near[t]] > floor; t = following[t])
                    {
                        if (t != type[w])
                        {
                            kept.Add(t);
                        }
                    }
                    kept[at] = kept.Count - at - 1;
                    shared[w] = Found;
                    steps.Take(1 + kept[at]);
                    Changed(w);
                    return;
                }
                int from = keptAt[w];
                int had = kept[from];
                int still = 0;
                for (int i = 1; i <= had; i++)
                {
                    int t = kept[from + i];
                    if (near[t] >= 0 && enter[near[t]] > floor)
                    {
                        kept[from + 1 + still++] = t;
                    }
                }
                steps.Take(1 + had);
                if (still != had)
                {
                    kept[from] = still;
                    Changed(w);
                }
            }

            // The object's types changed: what lies under it, walked by what they were, is walked again; nothing lies under a leaf.
            void Changed(int w)
            {
                if (!stale[w] && (edgeStart[w] != edgeStart[w + 1] || childStart[w] != childStart[w + 1]))
                {
                    stale[w] = true;
                    changed.Add(w);
                }
            }
        }
    }

    /// <summary>The steps a retained-size pass walks, counted so its cost is held by a count rather than a clock, and
    /// Stop, heard every 4096th step.</summary>
    internal sealed class Steps(CancellationToken cancel)
    {
        public long Count { get; private set; }

        /// <summary>Told the steps walked each time Stop is heard, before it is: what a test stops a pass under way with.</summary>
        public Action<long>? Hearing { get; init; }

        public void Take(long steps)
        {
            long was = Count;
            Count += steps;
            if (was >> 12 != Count >> 12)
            {
                Hearing?.Invoke(Count);
                cancel.ThrowIfCancellationRequested();
            }
        }
    }

    /// <summary>What is added one by one, kept in blocks of one size: nothing is copied as it grows, nor more held than a
    /// block past what was added, and whoever reads it takes its blocks from the first on, each let go as it is taken.</summary>
    private sealed class Blocks<T>
    {
        private const int Shift = 16;
        private const int Mask = (1 << Shift) - 1;

        private T[]?[] blocks = new T[]?[64];
        private int taken;

        public int Count { get; private set; }

        public void Add(T item)
        {
            int block = Count >> Shift;
            if ((Count & Mask) == 0)
            {
                if (block == blocks.Length)
                {
                    Array.Resize(ref blocks, blocks.Length * 2);
                }
                blocks[block] = new T[1 << Shift];
            }
            blocks[block]![Count++ & Mask] = item;
        }

        /// <summary>The next block not yet taken, what was added of it, let go of here; false once all are taken.</summary>
        public bool TryTake(out ArraySegment<T> items)
        {
            int from = taken << Shift;
            if (from >= Count)
            {
                items = default;
                return false;
            }
            items = new ArraySegment<T>(blocks[taken]!, 0, Math.Min(1 << Shift, Count - from));
            blocks[taken++] = null;
            return true;
        }

        /// <summary>What is kept of all that was added, each item in the place <paramref name="kept"/> gives it (below zero,
        /// nowhere), the blocks let go one by one as they are read.</summary>
        public T[] Kept(int[] kept, int live)
        {
            T[] made = new T[live];
            int at = 0;
            while (TryTake(out ArraySegment<T> items))
            {
                foreach (T item in items)
                {
                    if (kept[at++] is var place and >= 0)
                    {
                        made[place] = item;
                    }
                }
            }
            return made;
        }

        /// <summary>All that was added as one array of its length, the blocks let go one by one as they are copied.</summary>
        public T[] Settled()
        {
            T[] all = new T[Count];
            int at = 0;
            while (TryTake(out ArraySegment<T> items))
            {
                items.CopyTo(all, at);
                at += items.Count;
            }
            return all;
        }
    }

    /// <summary>The bytes a read of a heap may hold at its most, and what its objects and references need of them: for each
    /// object the graph kept (56 bytes, and 8 a reference) and over it the dominator tree's working arrays, the read's
    /// most, with what ClrMD keeps of the dump. A heap needing more is refused in words as soon as the objects found say so.</summary>
    internal sealed class Room(long bytes)
    {
        public const int BytesAnObject = 92;
        public const int BytesAReference = 12;

        /// <summary>The bytes of the dump ClrMD may keep while it is read, counted in what a heap needs: none, so a dump is
        /// read through its file on every system, a Windows minidump too, none of it mapped into the read's memory or
        /// copied into its heap, and a read holds what its own arrays need.</summary>
        public const long DumpCache = 0;

        public long Bytes { get; } = bytes;

        /// <summary>Half the memory the runtime may use (a limit set for it, a container's, else the machine's), less what
        /// the process holds now.</summary>
        public static Room AtHand() => new((GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 2) - GC.GetTotalMemory(forceFullCollection: false));

        /// <summary>The bytes a heap of so many objects and references needs read.</summary>
        public static long Needed(long objects, long references) => DumpCache + (objects * BytesAnObject) + (references * BytesAReference);

        /// <summary>Refuses a heap in which so many objects and references are found already, where they need more than this.</summary>
        public void Holds(long objects, long references)
        {
            if (Needed(objects, references) > Bytes)
            {
                throw new ProfilerFailure(ProfilerWords.HeapTooLarge(objects: Numbers.Words(objects), needed: Sizes.Words(Needed(objects, references)), room: Sizes.Words(Math.Max(0, Bytes))));
            }
        }
    }
}

/// <summary>A dump that caught the GC mid-collection, whose heap cannot be walked.</summary>
public sealed class HeapUnreadableException() : Exception("The dump caught the program mid-collection");
