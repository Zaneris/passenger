namespace Passenger.Profiler;

/// <summary>What is kept of a recording beside its trace: the name the person gave it, how long it ran, what its program was
/// built as, and whether it is the program's whole run, from its start to its own end; each null where it is not known.</summary>
public sealed record SnapshotFacts
{
    public string? Name { get; init; }

    public double? LengthMs { get; init; }

    public string? Configuration { get; init; }

    public bool? Optimized { get; init; }

    public bool? Whole { get; init; }
}

/// <summary>A method in two recordings: what the samples found of it in each, null in the one that never caught it.</summary>
public sealed record MethodChange(HotSpot? Before, HotSpot? After)
{
    /// <summary>The method, as the later recording that holds it has it.</summary>
    public HotSpot Method => After ?? Before!;

    /// <summary>Whether a recording caught it too few times for its change in percent to tell more than chance; one caught
    /// often in one and never in the other did come or go.</summary>
    public bool RestsOnFew => Noise || (Was is > 0 and < RunComparison.Few) || (Is is > 0 and < RunComparison.Few);

    /// <summary>Whether neither recording caught it often enough to say it changed at all.</summary>
    public bool Noise => Was < RunComparison.Few && Is < RunComparison.Few;

    private int Was => Before?.Self ?? 0;

    private int Is => After?.Self ?? 0;
}

/// <summary>Two recordings compared method by method, a method the same in both by its module and by how its code names it,
/// so a build between them changes nothing. Their times say what a change did only where both programs ran from their
/// start to their own end; one a person stopped ran as long as they let it, so its methods are compared by their shares of
/// their recordings.</summary>
public sealed class RunComparison(Snapshot before, Snapshot after, IReadOnlySet<string> ownModules)
{
    /// <summary>The samples below which a count is as much chance as time.</summary>
    public const int Few = 10;

    private readonly IReadOnlyList<MethodChange> every = Joined(before.Methods, after.Methods);

    private readonly IReadOnlyList<MethodChange> own = Joined(before.MethodsOf(ownModules), after.MethodsOf(ownModules));

    public Snapshot Before { get; } = before;

    public Snapshot After { get; } = after;

    /// <summary>Whether times are what to compare: both programs ran to their own end.</summary>
    public bool ByTime => Before.RanWhole == true && After.RanWhole == true;

    /// <summary>Whether one of the programs was built otherwise than the other.</summary>
    public bool BuiltApart => Before.BuiltAs is { } one && After.BuiltAs is { } other && one != other;

    /// <summary>Whether either recording holds any of the person's own code.</summary>
    public bool HoldsOwn => own.Count > 0;

    /// <summary>The methods with time of their own in either, or the person's own alone (<paramref name="ownAlone"/>), each
    /// with the time of what it called of a library's; the biggest change first, by time or by share, those caught too few
    /// times to say after the rest.</summary>
    public IReadOnlyList<MethodChange> Changes(bool ownAlone, bool byShare) =>
    [
        .. (ownAlone ? own : every).Where(m => m.Before?.Self > 0 || m.After?.Self > 0)
            .OrderBy(m => m.Noise)
            .ThenByDescending(m => Math.Abs(Of(After, m.After?.Self, byShare) - Of(Before, m.Before?.Self, byShare)))
            .ThenByDescending(m => Math.Abs(Of(After, m.After?.Total, byShare) - Of(Before, m.Before?.Total, byShare)))
            .ThenBy(m => m.Method.Name, StringComparer.Ordinal),
    ];

    /// <summary>What samples of a recording come to: milliseconds, or a share of it in percent.</summary>
    public static double Of(Snapshot recording, int? samples, bool byShare) =>
        samples is not int count ? 0 : byShare ? recording.Samples > 0 ? 100.0 * count / recording.Samples : 0 : recording.Milliseconds(count);

    private static IReadOnlyList<MethodChange> Joined(IReadOnlyList<HotSpot> before, IReadOnlyList<HotSpot> after)
    {
        Dictionary<(string Module, string Name), HotSpot> was = Named(before);
        Dictionary<(string Module, string Name), HotSpot> now = Named(after);
        return [.. was.Keys.Union(now.Keys).Select(key => new MethodChange(was.GetValueOrDefault(key), now.GetValueOrDefault(key)))];
    }

    /// <summary>A recording's methods by their module and name, two that read alike (a generic's instances) taken together.</summary>
    private static Dictionary<(string Module, string Name), HotSpot> Named(IReadOnlyList<HotSpot> methods)
    {
        Dictionary<(string Module, string Name), HotSpot> named = [];
        foreach (HotSpot method in methods)
        {
            (string, string) key = (method.Module.ToLowerInvariant(), method.NameSaid);
            named[key] = named.TryGetValue(key, out HotSpot? so) ? so with { Self = so.Self + method.Self, Total = so.Total + method.Total } : method;
        }
        return named;
    }
}
