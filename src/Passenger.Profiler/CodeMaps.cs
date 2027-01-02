using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>Where in a method's IL each address of its machine code is, from the maps the runtime writes of each method as
/// it compiles it, and again of all of them as a recording ends. A caller's frame holds the address its callee returns to,
/// which a call that ends its statement leaves in the next one, so it is read a byte before: TraceEvent's own answer is
/// the next statement's then, whose line never ran. Code compiled ahead of time (the framework's) has no map.</summary>
internal sealed class CodeMaps
{
    /// <summary>Each version of a method's code (its tiers, each with code and a map of its own) by the runtime's ids, where
    /// it is and its map, whichever is told first: a map comes after its code as it is compiled, before it at a recording's end.</summary>
    private readonly Dictionary<(long Method, long Version), (ulong Start, int Size)> loaded = [];
    private readonly Dictionary<(long Method, long Version), (int[] Native, int[] Il)> unplaced = [];

    private readonly Dictionary<ulong, Mapped> maps = [];
    private Mapped[]? ordered;

    /// <summary>Hears a trace's maps as it is read through.</summary>
    public void Hear(EventPipeEventSource source)
    {
        source.Clr.MethodLoadVerbose += Loaded;
        source.Clr.MethodILToNativeMap += Mapping;
        ClrRundownTraceEventParser rundown = new(source);
        rundown.MethodDCStopVerbose += Loaded;
        rundown.MethodILToNativeMapDCStop += Mapping;
    }

    /// <summary>The stretch of IL an address is in, <paramref name="returns"/> where it is one a call returns to: where it
    /// begins, and where the next the map tells begins; null for code with no map.</summary>
    public (int Il, int Next)? IlAt(ulong address, bool returns)
    {
        ordered ??= [.. maps.Values.OrderBy(m => m.Start)];
        ulong at = returns && address > 0 ? address - 1 : address;
        int after = Sorted.FirstAfter(ordered, static m => m.Start, at);
        return after > 0 && ordered[after - 1] is var method && at < method.Start + (ulong)method.Size ? method.IlAt((int)(at - method.Start)) : null;
    }

    private void Loaded(MethodLoadUnloadVerboseTraceData method)
    {
        (long, long) version = (method.MethodID, method.ReJITID);
        loaded[version] = (method.MethodStartAddress, method.MethodSize);
        if (unplaced.Remove(version, out (int[] Native, int[] Il) map))
        {
            Place(loaded[version], map);
        }
    }

    private void Mapping(MethodILToNativeMapTraceData map)
    {
        if (map.CountOfMapEntries == 0)
        {
            return;
        }
        // In the order told where two stand at one address, as the first of them is of no code.
        (int Native, int Il)[] entries = [.. Enumerable.Range(0, map.CountOfMapEntries).Select(i => (Native: map.NativeOffset(i), Il: map.ILOffset(i))).OrderBy(e => e.Native)];
        (int[], int[]) read = ([.. entries.Select(e => e.Native)], [.. entries.Select(e => e.Il)]);
        (long, long) version = (map.MethodID, map.ReJITID);
        if (loaded.TryGetValue(version, out (ulong Start, int Size) code))
        {
            Place(code, read);
        }
        else
        {
            unplaced[version] = read;
        }
    }

    private void Place((ulong Start, int Size) code, (int[] Native, int[] Il) map)
    {
        maps.TryAdd(code.Start, new Mapped(code.Start, code.Size, map.Native, map.Il));
        ordered = null;
    }

    /// <summary>A method's compiled code and its map: where each stretch of it begins, and the IL it is of, negative for the
    /// compiler's own (a prolog, an epilog, what it maps to no IL).</summary>
    private sealed record Mapped(ulong Start, int Size, int[] Native, int[] Il)
    {
        public (int Il, int Next) IlAt(int offset)
        {
            int il = 0;
            // Of an entry the compiler maps to no IL, the last of the code's own before it.
            for (int i = Sorted.FirstAfter<int>(Native, offset) - 1; i >= 0; i--)
            {
                if (Il[i] >= 0)
                {
                    il = Il[i];
                    break;
                }
            }
            return (il, Il.Where(next => next > il).DefaultIfEmpty(int.MaxValue).Min());
        }
    }
}
