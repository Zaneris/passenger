using System.Buffers;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A node of the call tree: a method called along one path from a thread's first frame, with how many samples
/// found the thread in it (Total) and in it and no deeper (Self). Callees are told apart by what they are, their name,
/// module and code (overloads that read alike, or one name in two modules, are two); most nodes have one, which is kept
/// without a table; the callees are listed once, when first asked for, the tree being whole by then.</summary>
public sealed class CallNode(string name, string module, CallNode? parent, MethodCode? code = null, ProfiledName? called = null)
{
    /// <summary>The callee while there is one.</summary>
    private CallNode? only;

    /// <summary>The callees by what they are, once there are two.</summary>
    private Dictionary<(string Name, string Module, MethodCode? Code), CallNode>? children;

    /// <summary>The callees as <see cref="Ordered"/> lists them, once asked for.</summary>
    private CallNode[]? ordered;

    /// <summary>Its method's name as the trace gives it, or a thread's in English.</summary>
    public string Name { get; internal set; } = name;

    /// <summary>A thread's name in words, said in the person's language (<see cref="ThreadWords.Main"/>), a type's as C#
    /// writes it, or a game's kind of work; null for a method, whose name is its code's.</summary>
    public Words? NameWords { get; internal set; }

    /// <summary>Its method as its code names it (<see cref="ProfiledNames"/>); null for what is no .NET method: a thread, a
    /// type, a native frame, a GDScript function.</summary>
    public ProfiledName? Called { get; } = called;

    /// <summary>Its whole name as a person reads it: a thread's in their language, a method's with its type's namespace.</summary>
    public Words Whole => NameWords ?? Called?.Whole ?? Words.Verbatim(Name);

    /// <summary>Its name as an agent reads it: a thread's or a method's as its code names it, whole and in English.</summary>
    public string NameSaid => Called?.Whole.English ?? Name;

    /// <summary>Whether it is the thread that runs the program's entry point.</summary>
    public bool RunsMain { get; internal set; }

    public string Module { get; } = module;

    /// <summary>Where its method is, as <see cref="HotSpot.Code"/> says it; none for a thread, a type or a native frame.</summary>
    public MethodCode? Code { get; } = code;

    /// <summary>The GDScript function it stands for, as Godot's profiler measured it beside the samples
    /// (<see cref="GameProfile.CallRoots"/>); none for a sampled frame.</summary>
    public ScriptFunction? Script { get; internal set; }
    public CallNode? Parent { get; } = parent;

    /// <summary>Where in its method its samples were, as <see cref="HotSpot.Offsets"/> says it, of this call of it alone.</summary>
    public IReadOnlyDictionary<int, int> Offsets => offsets ?? (IReadOnlyDictionary<int, int>)None;

    private static readonly Dictionary<int, int> None = [];
    private Dictionary<int, int>? offsets;

    /// <summary>Counts samples at an offset of its method; none for -1.</summary>
    internal void At(int il, int samples)
    {
        if (il >= 0)
        {
            offsets ??= [];
            offsets[il] = offsets.GetValueOrDefault(il) + samples;
        }
    }

    public int Total { get; internal set; }
    public int Self { get; internal set; }

    /// <summary>What its share is worked out from, and its place among its caller's others: all its time, or a GDScript
    /// function's own alone, as the functions it called stand beside it, never under it.</summary>
    public int Shared => Script is null ? Total : Self;

    public IReadOnlyCollection<CallNode> Children => children is not null ? children.Values : Ordered;

    /// <summary>The children, the heaviest first, as the call tree lists them.</summary>
    public IReadOnlyList<CallNode> Ordered => ordered ??= children is not null ? Sorted(children) : only is not null ? [only] : [];

    /// <summary>What it calls that is no .NET method: a thread under them all, a GDScript function.</summary>
    internal CallNode Child(string method, string module, MethodCode? code) => Callee(new ProfiledFrame(method, module, code, null, -1, 0));

    /// <summary>The method it calls, a node made the first time.</summary>
    internal CallNode Callee(ProfiledFrame called)
    {
        (string method, string module, MethodCode? code) = (called.Method, called.Module, called.Code);
        if (children is null && (only is null || (only.Name == method && only.Module == module && only.Code == code)))
        {
            return only ??= new CallNode(method, module, this, code, called.Called);
        }
        if (children is null)
        {
            children = new() { [(only!.Name, only.Module, only.Code)] = only };
            only = null;
        }
        if (!children.TryGetValue((method, module, code), out CallNode? child))
        {
            children[(method, module, code)] = child = new CallNode(method, module, this, code, called.Called);
            ordered = null;
        }
        return child;
    }

    private static CallNode[] Sorted(Dictionary<(string Name, string Module, MethodCode? Code), CallNode> children)
    {
        CallNode[] sorted = [.. children.Values];
        Array.Sort(sorted, static (a, b) => a.Shared != b.Shared ? b.Shared.CompareTo(a.Shared)
            : string.CompareOrdinal(a.Name, b.Name) is var named and not 0 ? named
            : string.CompareOrdinal(a.Module, b.Module) is var moduled and not 0 ? moduled
            : (a.Code?.Token ?? 0).CompareTo(b.Code?.Token ?? 0));
        return sorted;
    }
}

/// <summary>A stretch's call tree: its top rows (<see cref="Snapshot.Calls"/>), and each row's share of all their time
/// together, so the shares of one caller's rows never add up to more than its own.</summary>
public sealed class CallTree(IReadOnlyList<CallNode> tops)
{
    private readonly int whole = tops.Sum(t => t.Total);

    public IReadOnlyList<CallNode> Tops { get; } = tops;

    /// <summary>A row's share, from 0 to 1.</summary>
    public double Share(CallNode node) => whole > 0 ? (double)node.Shared / whole : 0;
}

/// <summary>A method's share of the run, all threads together: samples in it and no deeper (Self), and samples with it
/// anywhere on the stack, counted once however deep it recurses (Total).</summary>
public sealed record HotSpot(string Name, string Module, int Self, int Total)
{
    /// <summary>The method as its code names it (<see cref="ProfiledNames"/>); null for a native frame.</summary>
    public ProfiledName? Called { get; init; }

    /// <summary>Its name as an agent reads it: as its code names it, whole and in English.</summary>
    public string NameSaid => Called?.Whole.English ?? Name;

    /// <summary>Where the method is: its module's file and its metadata token, which <see cref="MethodSources"/> finds
    /// its source by; none for a native frame.</summary>
    public MethodCode? Code { get; init; }

    /// <summary>Where in the method the samples were, by the IL offset each frame of it was at, with how many; none for the
    /// framework's code and what no map places (<see cref="CodeMaps"/>).</summary>
    public IReadOnlyDictionary<int, int> Offsets { get; init; } = new Dictionary<int, int>();
}

/// <summary>A line of the person's own code by its file and number (from one), with its method and its samples: in it and
/// in what it called of no code of theirs (Self), and with it anywhere on the stack (Total).</summary>
public sealed record OwnLine(HotSpot Spot, string File, int Line)
{
    /// <summary>Whether its method's lines are told apart (<see cref="MethodLines.Exact"/>), else the line its method begins at.</summary>
    public required bool Exact { get; init; }

    /// <summary>The hash of its file's text as it was built, whose lines its line counts (<see cref="MethodLines.Checksum"/>); null for none.</summary>
    public (string Algorithm, string Hash)? Checksum { get; init; }
}

/// <summary>A managed method by its module's file and metadata token, with the build of the module the trace ran, as its
/// PDB's id names it, none where the trace tells none: the file may have been built again since.</summary>
public readonly record struct MethodCode(string ModuleFile, int Token, Guid Build = default);

/// <summary>A frame the run's stacks hold: its method as the trace names it (<see cref="Snapshot.Pretty"/>), its module's
/// name, where its code is, and the method as its code names it, neither of these for a native frame; the IL offset it was
/// at, -1 where that is not told; and the number of the method's first frame, which stands for all of its frames.</summary>
internal readonly record struct ProfiledFrame(string Method, string Module, MethodCode? Code, ProfiledName? Called, int Il, int Of);

/// <summary>A type the program allocated: about how many bytes and objects (the runtime reports an allocation tick each
/// 100 KB or so, naming the type and stack that crossed it), and the stacks that allocated it, the allocating method
/// first and its callers below, weighed in kilobytes.</summary>
public sealed record AllocatedType(string Name, long Bytes, int Ticks, CallNode BackTraces)
{
    /// <summary>What stands for a type the runtime named none for.</summary>
    internal static Words Unknown => ProfilerWords.UnknownType;

    /// <summary>The type as C# writes it, whole: "System.Collections.Generic.List&lt;string&gt;".</summary>
    public Words Whole { get; } = Name == Unknown.English ? Unknown : Words.Verbatim(ProfiledNames.TypeOf(Name));

    /// <summary>The type by its own name: "List&lt;string&gt;".</summary>
    public Words Written { get; } = WrittenOf(Name);

    internal static Words WrittenOf(string traced) => traced == Unknown.English ? Unknown : Words.Verbatim(TypeNames.Short(ProfiledNames.TypeOf(traced)));
}

/// <summary>A garbage collection: its number, generation, why, when it began and how long the program was paused.</summary>
public sealed record Collection(int Number, int Generation, string Reason, double AtMs, double PauseMs);

/// <summary>A thread's samples in a row that caught it at one stack (a number into the snapshot's table of stacks): when
/// the first and the last were taken, in milliseconds from the trace's start, and how many, evenly spaced between. A
/// thread waiting all run long is one; one busy, a run per change of where it was caught. Sixteen bytes: its times are
/// kept as floats, to a sixteenth of a millisecond ten minutes in and a quarter of one an hour in.</summary>
public readonly struct SampleRun(double fromMs, double toMs, int stack, int count)
{
    private readonly float from = (float)fromMs;
    private readonly float length = (float)(toMs - fromMs);

    public double FromMs => from;

    public double ToMs => (double)from + length;

    public int Stack { get; } = stack;

    public int Count { get; } = count;

    /// <summary>How many of its samples were taken from one time to another.</summary>
    public int Within(double fromMs, double toMs)
    {
        if (ToMs < fromMs || FromMs > toMs)
        {
            return 0;
        }
        if (FromMs >= fromMs && ToMs <= toMs)
        {
            return Count;
        }
        // Partly inside, so at least two samples a step apart: those whose times fall within.
        double step = (ToMs - FromMs) / (Count - 1);
        int first = Math.Max(0, (int)Math.Ceiling(((fromMs - FromMs) / step) - 1e-9));
        int last = Math.Min(Count - 1, (int)Math.Floor(((toMs - FromMs) / step) + 1e-9));
        return Math.Max(0, last - first + 1);
    }
}

/// <summary>An allocation tick: when, the type, the bytes it stands for, and the allocating stack (a number into the
/// snapshot's table of stacks).</summary>
public readonly record struct AllocationTick(double AtMs, string Type, long Bytes, int Stack);

/// <summary>A thread's row of the timeline: its name (its English and its words), how many samples it had, and the runs of
/// them in time; <see cref="Label"/> what the row's start names it by.</summary>
public sealed record ThreadLine(int Id, string Name, int Samples, IReadOnlyList<SampleRun> Runs)
{
    /// <summary>The thread's name in words, in the person's language.</summary>
    public required Words NameWords { get; init; }

    /// <summary>The row's name where it is short of room: the main thread's by what it is, any other's whole.</summary>
    public required Words Label { get; init; }
}

/// <summary>What a profiling run found, or a stretch of it: per thread, the call tree of its samples; the hot spots across
/// them all; the allocations and collections; and when each thread was sampled, for the timeline. A sample is a thread
/// caught at one stack, about once a millisecond (<see cref="SampleMs"/> says how often). Each distinct stack is kept
/// once and a thread's samples as runs at one stack, so what a run holds grows with where its threads went rather than
/// with how long they were watched; any interval of it (<see cref="Within"/>) has the same views.</summary>
public sealed partial class Snapshot
{
    /// <summary>EventPipe's sampler: every managed thread's stack, each millisecond.</summary>
    public const string SampleProvider = "Microsoft-DotNETCore-SampleProfiler";

    /// <summary>The runtime's own events: method loads, which name the frames, and the GC's.</summary>
    public const string RuntimeProvider = "Microsoft-Windows-DotNETRuntime";

    /// <summary>The longest a thread may go unsampled with its samples still one run, past which a stretch would count
    /// samples into the gap: many times the sampler's period, even on a machine that slows it.</summary>
    private const double LongestGap = 50;

    /// <summary>Each thread's runs, in time.</summary>
    private readonly IReadOnlyList<(int Thread, SampleRun[] Runs)> runs;
    private readonly IReadOnlyList<int[]> stacks;
    private readonly IReadOnlyList<ProfiledFrame> frames;

    /// <summary>What the runtime says of each thread it named (".NET Finalizer"), by the thread's id.</summary>
    private readonly IReadOnlyDictionary<int, string> threadNames;
    private readonly IReadOnlyList<AllocationTick> ticks;
    private readonly IReadOnlyList<Collection> allCollections;
    private readonly IReadOnlyList<UiFrame> allUiFrames;
    private readonly GameProfile? game;
    private readonly AsyncRecord? tasks;
    private readonly Lazy<IReadOnlyList<ThreadLine>> timeline;

    /// <summary>The thread Unity runs a game's C# on, which leads the threads: the editor's own, waiting, are sampled far oftener.</summary>
    private readonly int? engineMain;

    private Snapshot(IReadOnlyList<(int Thread, SampleRun[] Runs)> runs, IReadOnlyList<int[]> stacks, IReadOnlyList<ProfiledFrame> frames,
        IReadOnlyDictionary<int, string> threadNames, IReadOnlyList<AllocationTick> ticks, IReadOnlyList<Collection> collections,
        IReadOnlyList<UiFrame> uiFrames, GameProfile? game, AsyncRecord? tasks, double sampleMs, double startMs, double endMs, string trace, Snapshot? whole)
    {
        this.runs = runs;
        this.stacks = stacks;
        this.frames = frames;
        this.threadNames = threadNames;
        this.ticks = ticks;
        allCollections = collections;
        allUiFrames = uiFrames;
        this.game = game;
        this.tasks = tasks;
        StartMs = startMs;
        EndMs = endMs;
        TracePath = trace;
        Whole = whole ?? this;
        // A thread's samples at a stack inside the stretch, counted once a pair however many runs they came in.
        Dictionary<(int Thread, int Stack), int> counted = [];
        int samples = 0;
        foreach ((int thread, SampleRun[] taken) in runs)
        {
            foreach (SampleRun run in taken)
            {
                int inside = run.Within(startMs, endMs);
                if (inside > 0)
                {
                    counted[(thread, run.Stack)] = counted.GetValueOrDefault((thread, run.Stack)) + inside;
                    samples += inside;
                }
            }
        }
        Samples = samples;
        SampleMs = sampleMs;
        engineMain = whole is not null ? whole.engineMain : game is { Kind: FrameEngine.Unity } ? EngineMain() : null;
        (All, Methods, IReadOnlyDictionary<int, CallNode> byId) = Build(counted);
        HotSpots = [.. Methods.Where(m => m.Self > 0)];
        Threads = engineMain is null ? All.Ordered : [.. All.Ordered.OrderByDescending(t => t.RunsMain)];
        Collections = [.. collections.Where(c => c.AtMs >= startMs && c.AtMs <= endMs)];
        UiFrames = whole is null ? uiFrames : [.. uiFrames.Where(f => f.StartMs >= startMs && f.StartMs <= endMs)];
        GameFrames = game is null ? [] : whole is null ? game.Frames : [.. game.Frames.Where(f => f.EndMs > startMs && f.StartMs < endMs)];
        Allocations = Allocated([.. ticks.Where(t => t.AtMs >= startMs && t.AtMs <= endMs)]);
        Async = tasks?.Within(startMs, endMs) ?? [];
        timeline = new(() => Lines(byId));
    }

    /// <summary>The whole run this is a stretch of (itself when it is the whole).</summary>
    public Snapshot Whole { get; }

    /// <summary>Where the snapshot begins and ends, in milliseconds from the trace's start.</summary>
    public double StartMs { get; }
    public double EndMs { get; }

    /// <summary>The types allocated, the most bytes first.</summary>
    public IReadOnlyList<AllocatedType> Allocations { get; }

    /// <summary>The garbage collections, in order.</summary>
    public IReadOnlyList<Collection> Collections { get; }

    /// <summary>An Avalonia app's frames, in order, as its inspector recorded them (<see cref="Profiler.UiFrames"/>); none for
    /// any other program.</summary>
    public IReadOnlyList<UiFrame> UiFrames { get; }

    /// <summary>A game's own frame profile, the whole run's, recorded beside the samples (<see cref="GameRecording"/>);
    /// null for any other program.</summary>
    public GameProfile? Game => game;

    /// <summary>Whether the run is a Godot game's frames alone, no samples taken: a game of GDScript alone, which runs no .NET
    /// code to sample (its trace kept empty, its name the run's).</summary>
    public bool FramesAlone => Whole.framesAlone;

    private bool framesAlone;

    /// <summary>Why the run's trace stops short of its end, as its reading found it, or null for a whole trace: one whose
    /// program ended before its session did (crashed, or killed) holds only what was written before, and lacks the end a
    /// stopped session writes.</summary>
    public string? CutShort => Whole.cutShort;

    private string? cutShort;

    /// <summary>How many events the runtime dropped from the trace, its buffers full faster than they were written out: what
    /// they were (an operation's start or end, a sample) is missing from the snapshot.</summary>
    public long LostEvents => Whole.lostEvents;

    private long lostEvents;

    /// <summary>The async operations whose runs overlap the stretch, by method, the longest run first, read from the
    /// runtime's task events (<see cref="AsyncReader"/>); none where the trace held none.</summary>
    public IReadOnlyList<AsyncNode> Async { get; }

    /// <summary>Whether the run asked for the runtime's task events (<see cref="ProfilingSession.RecordsAsync"/>); null for a
    /// snapshot opened from its file, which does not say.</summary>
    public bool? AsyncRecorded
    {
        get => ReferenceEquals(Whole, this) ? asyncRecorded : Whole.AsyncRecorded;
        internal set => asyncRecorded = value;
    }

    private bool? asyncRecorded;

    /// <summary>The program that ran, by its assembly's name, and the runtime configuration it was started on, which says what
    /// its build had turned off; null where it is not known: a snapshot opened from its file, a program in a container.</summary>
    public (string Program, RuntimeConfig On)? Configured
    {
        get => ReferenceEquals(Whole, this) ? configured : Whole.Configured;
        internal set => configured = value;
    }

    private (string Program, RuntimeConfig On)? configured;

    /// <summary>What the program's own assembly was built as; null where it is not known: a snapshot opened from its file, a
    /// program in a container.</summary>
    public ProfiledBuild? BuiltAs
    {
        get => ReferenceEquals(Whole, this) ? builtAs : Whole.BuiltAs;
        internal set => builtAs = value;
    }

    private ProfiledBuild? builtAs;

    /// <summary>Whether it is the program's whole run, from its start to its own end, no one stopping it; null for a snapshot
    /// opened from its file, which does not say.</summary>
    public bool? RanWhole
    {
        get => ReferenceEquals(Whole, this) ? ranWhole : Whole.RanWhole;
        internal set => ranWhole = value;
    }

    private bool? ranWhole;

    /// <summary>What is kept of it beside its trace, under a name the person gave it.</summary>
    public SnapshotFacts Facts(string? name) => new()
    {
        Name = name,
        LengthMs = Whole.Duration.TotalMilliseconds,
        Configuration = BuiltAs?.Configuration,
        Optimized = BuiltAs?.Optimized,
        Whole = RanWhole,
    };

    /// <summary>Told what was kept of it as it was recorded, for one opened from its file.</summary>
    public void Recall(SnapshotFacts kept)
    {
        BuiltAs ??= kept.Optimized is bool optimized ? new ProfiledBuild(kept.Configuration, optimized) : null;
        RanWhole ??= kept.Whole;
    }

    /// <summary>Whether the profiler was attached to the program as it ran, rather than having started it.</summary>
    public bool Attached
    {
        get => ReferenceEquals(Whole, this) ? attached : Whole.Attached;
        internal set => attached = value;
    }

    private bool attached;

    /// <summary>What the read of the async operations left out past its room, the whole run's; null where it kept them all.</summary>
    public AsyncCut? AsyncLeftOut => Whole.tasks?.Cut;

    /// <summary>A game's frames in the stretch, in order, as its engine's own profiler measured them, one that only ends as it
    /// begins or begins as it ends left out; none for any other program.</summary>
    public IReadOnlyList<GameFrame> GameFrames { get; }

    /// <summary>The call tree of the stretch: a root per thread, then, for a Godot game, its GDScript and Godot's own work in
    /// the stretch's frames (<see cref="GameProfile.CallRoots"/>). Unity's frames stay apart, as Unity times the same C# the
    /// threads' samples hold.</summary>
    public CallTree Calls() => new(game is not { Kind: FrameEngine.Godot } || GameFrames.Count == 0 ? Threads
        : [.. Threads, .. game.CallRoots(GameFrames, Samples > 0 ? Joined(GameFrames).FrameMs : [], SampleMs)]);

    /// <summary>Every thread under one root, whose total is every sample: what the flame graph spans.</summary>
    public CallNode All { get; }

    /// <summary>A root per thread (named for it), the heaviest first.</summary>
    public IReadOnlyList<CallNode> Threads { get; }

    /// <summary>The methods by their own samples, the heaviest first.</summary>
    public IReadOnlyList<HotSpot> HotSpots { get; }

    /// <summary>Every method caught, those with no samples of their own after the <see cref="HotSpots"/>.</summary>
    public IReadOnlyList<HotSpot> Methods { get; }

    /// <summary>Each thread's samples in time, the busiest thread first.</summary>
    public IReadOnlyList<ThreadLine> Timeline => timeline.Value;

    public TimeSpan Duration => TimeSpan.FromMilliseconds(Math.Max(0, EndMs - StartMs));

    public int Samples { get; }

    /// <summary>The distinct stacks the whole run's samples and allocation ticks caught, each kept once.</summary>
    public int Stacks => stacks.Count;

    /// <summary>The runs the whole run's samples are kept as (<see cref="SampleRun"/>): what it holds grows with these
    /// rather than with its samples.</summary>
    public int Runs => runs.Sum(t => t.Runs.Length);

    /// <summary>How long a sample stands for: the time between the sampler's passes, the whole run's (<see cref="Passes"/>).
    /// The runtime asks for one a millisecond, but a loaded machine, or a program run at background priority (whose
    /// timers macOS coalesces), gets fewer, so a count is turned into time by this rather than read as milliseconds.</summary>
    public double SampleMs { get; }

    /// <summary>The time some samples of this run stand for, in milliseconds.</summary>
    public double Milliseconds(int samples) => samples * SampleMs;

    /// <summary>The .nettrace file the run was written to.</summary>
    public string TracePath { get; }

    /// <summary>Where the program ran when not on this machine (its container), whose modules' PDBs are read there
    /// (<see cref="MethodSources.FindAsync"/>); null for a program of this machine's, or a snapshot opened from its file.</summary>
    public ProfilePlace? Place
    {
        get => ReferenceEquals(Whole, this) ? place : Whole.Place;
        internal set => place = value;
    }

    private ProfilePlace? place;

    /// <summary>The same views over a stretch of the run. Its work grows with the run's stacks and runs, and it reads
    /// the run without changing it, so any thread may ask.</summary>
    public Snapshot Within(double fromMs, double toMs)
    {
        Snapshot whole = Whole;
        double from = Math.Max(whole.StartMs, Math.Min(fromMs, toMs));
        double to = Math.Min(whole.EndMs, Math.Max(fromMs, toMs));
        return new Snapshot(whole.runs, whole.stacks, whole.frames, whole.threadNames, whole.ticks, whole.allCollections, whole.allUiFrames, whole.game, whole.tasks, whole.SampleMs, from, to, whole.TracePath, whole);
    }

    /// <summary>A run of one thread built without a trace, from the stacks it was caught at, each frame a method's full name
    /// as the runtime writes it (its parameters' types in full) with its module and code, from where it was caught to the
    /// thread's first, and how many samples caught it there, one a millisecond; no frames for passes of the sampler that
    /// caught no .NET code. A Godot game's has its frames beside them (<paramref name="game"/>). <paramref name="offsetOf"/> says the IL
    /// offset a frame was at, by its stack's place among those of any frames and its own in it.</summary>
    internal static Snapshot Of(IReadOnlyList<((string Method, string Module, MethodCode? Code)[] Frames, int Samples)> caught, GameProfile? game = null,
        Func<int, int, int>? offsetOf = null)
    {
        using DeclaredMethods declared = new();
        FrameTable table = new(declared);
        List<int[]> stacks = [];
        List<SampleRun> taken = [];
        Passes passes = default;
        foreach (((string Method, string Module, MethodCode? Code)[] frames, int samples) in caught)
        {
            double at = passes.Count;
            if (frames.Length > 0)
            {
                stacks.Add([.. frames.Select((f, i) => table.Number(f.Method, f.Module, f.Code, Pretty(f.Method), offsetOf?.Invoke(stacks.Count, i) ?? -1))]);
                taken.Add(new SampleRun(at, at + samples - 1, stacks.Count - 1, samples));
            }
            passes = new Passes(passes.Count + samples, 0, at + samples - 1);
        }
        (int, SampleRun[])[] runs = [(1, [.. taken])];
        return new Snapshot(runs, stacks, table.Frames, new Dictionary<int, string>(), [], [], [], game, null, Period(runs, passes), 0, passes.LastMs, string.Empty, null);
    }

    /// <summary>When a method was on a sampled stack, first to last, or null when it never was: what the timeline shows
    /// to say where a method ran.</summary>
    public (double From, double To)? Span(string method)
    {
        bool[] named = [.. frames.Select(f => f.Method.Contains(method, StringComparison.Ordinal))];
        bool[] holding = [.. stacks.Select(s => s.Any(f => named[f]))];
        double first = double.MaxValue;
        double last = double.MinValue;
        foreach (SampleRun run in runs.SelectMany(t => t.Runs))
        {
            if (holding[run.Stack] && run.Within(StartMs, EndMs) > 0)
            {
                first = Math.Min(first, Math.Max(run.FromMs, StartMs));
                last = Math.Max(last, Math.Min(run.ToMs, EndMs));
            }
        }
        return first <= last ? (first, last) : null;
    }

    /// <summary>The C# the engine called in some frames of a game, in order and apart, joined to them by time: the samples
    /// within each frame on a stack the engine entered (<see cref="GameProfile.EntersFromEngine"/>), from the outermost entry to
    /// where each was caught, as hot spots (a call back into the engine its native frame, which holds the script functions
    /// that C# called), and each frame's C# time.</summary>
    public GameJoin Joined(IReadOnlyList<GameFrame> played)
    {
        int[] entered = new int[stacks.Count];
        for (int s = 0; s < stacks.Count; s++)
        {
            entered[s] = Array.FindLastIndex(stacks[s], f => GameProfile.EntersFromEngine(frames[f].Method));
        }
        double[] perFrame = new double[played.Count];
        Dictionary<int, int> counted = [];
        int samples = 0;
        foreach (SampleRun run in runs.SelectMany(t => t.Runs))
        {
            if (entered[run.Stack] < 0)
            {
                continue;
            }
            for (int at = Sorted.FirstAtOrAfter(played, static f => f.PlayedToMs, run.FromMs); at < played.Count && played[at].StartMs <= run.ToMs; at++)
            {
                // A frame's end is the next one's start at the soonest: a sample there is the next one's. The editor's part is no game's.
                int inside = run.Within(played[at].StartMs, played[at].PlayedToMs - Apart);
                perFrame[at] += inside * SampleMs;
                counted[run.Stack] = counted.GetValueOrDefault(run.Stack) + inside;
                samples += inside;
            }
        }
        Dictionary<int, (int Self, int Total)> spots = [];
        foreach ((int stack, int count) in counted)
        {
            int[] caught = stacks[stack];
            HashSet<int> once = [];
            for (int i = 0; i <= entered[stack]; i++)
            {
                int method = frames[caught[i]].Of;
                (int Self, int Total) spot = spots.GetValueOrDefault(method);
                spots[method] = (spot.Self + (i == 0 ? count : 0), spot.Total + (once.Add(method) ? count : 0));
            }
        }
        IReadOnlyList<HotSpot> called = [.. spots
            .Where(s => !GameProfile.EntersFromEngine(frames[s.Key].Method))
            .Select(s => new HotSpot(frames[s.Key].Method, frames[s.Key].Module, s.Value.Self, s.Value.Total) { Code = frames[s.Key].Code, Called = frames[s.Key].Called })
            .OrderByDescending(s => s.Self)
            .ThenByDescending(s => s.Total)
            .ThenBy(s => s.Name, StringComparer.Ordinal)];
        return new GameJoin(called, perFrame, samples, SampleMs);
    }

    /// <summary>The time of the stretch by the lines of the person's own code (<paramref name="own"/>, its methods' lines): in
    /// each line, a library's time counted to the line that called it, and with the line anywhere on the stack; the most
    /// first.</summary>
    public IReadOnlyList<OwnLine> LinesOf(IReadOnlyDictionary<MethodCode, MethodLines> own)
    {
        Dictionary<(int Method, int Line), (int Self, int Total)> lines = [];
        HashSet<(int, int)> once = [];
        foreach ((int stack, int count) in Caught())
        {
            once.Clear();
            foreach (int caught in stacks[stack])
            {
                ProfiledFrame frame = frames[caught];
                if (frame.Code is not { } code || !own.TryGetValue(code, out MethodLines? written))
                {
                    continue;
                }
                (int, int) line = (frame.Of, written.LineAt(frame.Il));
                if (once.Add(line))
                {
                    (int Self, int Total) so = lines.GetValueOrDefault(line);
                    lines[line] = (so.Self + (once.Count == 1 ? count : 0), so.Total + count);
                }
            }
        }
        return [.. lines.Select(l => (Frame: frames[l.Key.Method], l.Key.Line, l.Value.Self, l.Value.Total))
            .Select(l => new OwnLine(new HotSpot(l.Frame.Method, l.Frame.Module, l.Self, l.Total) { Code = l.Frame.Code, Called = l.Frame.Called }, own[l.Frame.Code!.Value].File, l.Line) { Exact = own[l.Frame.Code!.Value].Exact, Checksum = own[l.Frame.Code!.Value].Checksum })
            .OrderByDescending(l => l.Spot.Self).ThenByDescending(l => l.Spot.Total).ThenBy(l => l.File, StringComparer.Ordinal).ThenBy(l => l.Line)];
    }

    /// <summary>The methods of some modules the stretch caught, with their samples: in each and in what it called of none of
    /// theirs (Self), and with it anywhere on the stack (Total); the modules by their files, in any letter case.</summary>
    internal IReadOnlyList<HotSpot> MethodsOf(IReadOnlySet<string> modules)
    {
        Dictionary<int, (int Self, int Total)> spots = [];
        HashSet<int> once = [];
        foreach ((int stack, int count) in Caught())
        {
            once.Clear();
            foreach (int caught in stacks[stack])
            {
                ProfiledFrame frame = frames[caught];
                if (frame.Code is { } code && modules.Contains(code.ModuleFile) && once.Add(frame.Of))
                {
                    (int Self, int Total) so = spots.GetValueOrDefault(frame.Of);
                    spots[frame.Of] = (so.Self + (once.Count == 1 ? count : 0), so.Total + count);
                }
            }
        }
        return [.. spots.Select(s => new HotSpot(frames[s.Key].Method, frames[s.Key].Module, s.Value.Self, s.Value.Total) { Code = frames[s.Key].Code, Called = frames[s.Key].Called })];
    }

    /// <summary>How many samples of the stretch caught each stack, whichever thread was at it.</summary>
    private Dictionary<int, int> Caught()
    {
        Dictionary<int, int> counted = [];
        foreach (SampleRun run in runs.SelectMany(t => t.Runs))
        {
            if (run.Within(StartMs, EndMs) is > 0 and int inside)
            {
                counted[run.Stack] = counted.GetValueOrDefault(run.Stack) + inside;
            }
        }
        return counted;
    }

    /// <summary>The modules' methods the stretch's stacks hold that may be the person's own, none of the framework's.</summary>
    public IEnumerable<MethodCode> Candidates => frames.Select(f => f.Code).OfType<MethodCode>().Distinct().Where(c => !MethodSources.OfFramework(c.ModuleFile));

    /// <summary>How far short of a frame's end its samples stop, in milliseconds: past <see cref="SampleRun.Within"/>'s
    /// tolerance, far short of a sample's step.</summary>
    private const double Apart = 1e-6;

    /// <summary>The sampler's passes over a run: how many, and when the first and the last were. Each stops the program a
    /// moment, which the runtime tells, and catches the threads in .NET code then: a game's one thread, in the engine's own
    /// code most of its time, is passed over far more often than it is caught.</summary>
    private readonly record struct Passes(int Count, double FirstMs, double LastMs);

    /// <summary>The mean time between the sampler's passes; in a trace that tells none, between the busiest thread's
    /// samples; a millisecond, as asked for, when there are too few to measure.</summary>
    private static double Period(IReadOnlyList<(int Thread, SampleRun[] Runs)> taken, Passes passes)
    {
        if (passes.Count >= 2 && passes.LastMs > passes.FirstMs)
        {
            return (passes.LastMs - passes.FirstMs) / (passes.Count - 1);
        }
        if (taken.Count == 0)
        {
            return 1;
        }
        SampleRun[] busiest = taken.MaxBy(t => t.Runs.Sum(r => r.Count)).Runs;
        int count = busiest.Sum(r => r.Count);
        double first = busiest.Min(r => r.FromMs);
        double last = busiest.Max(r => r.ToMs);
        return count >= 2 && last > first ? (last - first) / (count - 1) : 1;
    }

    /// <summary>The call trees (a root per thread under one for all) and hot spots of each thread's samples at each stack.</summary>
    private (CallNode All, IReadOnlyList<HotSpot> Methods, IReadOnlyDictionary<int, CallNode> Threads) Build(Dictionary<(int Thread, int Stack), int> counted)
    {
        CallNode all = new(ProfilerWords.AllThreads.English, string.Empty, null) { NameWords = ProfilerWords.AllThreads };
        Dictionary<int, CallNode> threads = [];
        Dictionary<int, (int Self, int Total)> spots = [];
        Dictionary<int, Dictionary<int, int>?> offsets = [];
        // The stack a frame was last counted for, so a recursive method's total counts each stack once.
        int[] countedFor = new int[frames.Count];
        int stamp = 0;
        foreach (((int thread, int stack), int count) in counted)
        {
            if (!threads.TryGetValue(thread, out CallNode? node))
            {
                Words named = NamedThread(thread);
                threads[thread] = node = all.Child(named.English, string.Empty, null);
                node.NameWords = named;
            }
            int[] caught = stacks[stack];
            all.Total += count;
            node.Total += count;
            // From the thread's first frame to where it was caught.
            for (int i = caught.Length - 1; i >= 0; i--)
            {
                node = node.Callee(frames[caught[i]]);
                node.Total += count;
                node.At(frames[caught[i]].Il, count);
            }
            node.Self += count;
            stamp++;
            for (int i = 0; i < caught.Length; i++)
            {
                ProfiledFrame at = frames[caught[i]];
                int frame = at.Of;
                (int Self, int Total) spot = spots.GetValueOrDefault(frame);
                bool first = countedFor[frame] != stamp;
                countedFor[frame] = stamp;
                spots[frame] = (spot.Self + (i == 0 ? count : 0), spot.Total + (first ? count : 0));
                if (at.Il >= 0 && first)
                {
                    ref Dictionary<int, int>? within = ref CollectionsMarshal.GetValueRefOrAddDefault(offsets, frame, out _);
                    within ??= [];
                    within[at.Il] = within.GetValueOrDefault(at.Il) + count;
                }
            }
        }
        // The thread the program's entry point runs on is named its main thread, as is the one Unity runs a game's C# on.
        CallNode? played = engineMain is int main ? threads.GetValueOrDefault(main) : null;
        foreach (CallNode thread in all.Children)
        {
            if ((played is null ? RunsEntryPoint(thread, 4) : thread == played) && thread.NameWords is { } named)
            {
                thread.NameWords = ThreadWords.Told(ThreadWords.Main, named);
                thread.Name = thread.NameWords.English;
                thread.RunsMain = true;
            }
        }
        IReadOnlyList<HotSpot> methods = [.. spots
            .Select(s => new HotSpot(frames[s.Key].Method, frames[s.Key].Module, s.Value.Self, s.Value.Total)
            {
                Code = frames[s.Key].Code,
                Called = frames[s.Key].Called,
                Offsets = offsets.GetValueOrDefault(s.Key) ?? [],
            })
            .OrderByDescending(s => s.Self)
            .ThenBy(s => s.Name, StringComparer.Ordinal)];
        return (all, methods, threads);
    }

    /// <summary>The thread the engine entered C# on the most, by its samples; null where it was caught on none.</summary>
    private int? EngineMain()
    {
        bool[] entered = [.. stacks.Select(s => s.Any(f => GameProfile.EntersFromEngine(frames[f].Method)))];
        (int Thread, int Samples) most = runs.Select(t => (t.Thread, Samples: t.Runs.Where(r => entered[r.Stack]).Sum(r => r.Count))).OrderByDescending(t => t.Samples).FirstOrDefault();
        return most.Samples > 0 ? most.Thread : null;
    }

    /// <summary>A thread's name in words: by its id, and by what the runtime calls it where it named it.</summary>
    private Words NamedThread(int thread)
    {
        Words numbered = ThreadWords.Numbered(Words.Verbatim(thread.ToString(System.Globalization.CultureInfo.InvariantCulture))).Capitalized();
        return threadNames.TryGetValue(thread, out string? info) ? ThreadWords.Told(numbered, Words.Verbatim(info)) : numbered;
    }

    /// <summary>The timeline's rows: each thread sampled in the stretch, with its runs there, the busiest first, after Unity's
    /// main thread.</summary>
    private IReadOnlyList<ThreadLine> Lines(IReadOnlyDictionary<int, CallNode> byId)
    {
        List<ThreadLine> lines = [];
        foreach ((int thread, SampleRun[] taken) in runs)
        {
            int samples = taken.Sum(r => r.Within(StartMs, EndMs));
            if (samples > 0)
            {
                // The whole run's rows are its own runs; a stretch's, those it holds.
                IReadOnlyList<SampleRun> held = ReferenceEquals(Whole, this) ? taken : [.. taken.Where(r => r.Within(StartMs, EndMs) > 0)];
                Words name = byId.TryGetValue(thread, out CallNode? named) && named.NameWords is { } words ? words : NamedThread(thread);
                lines.Add(new ThreadLine(thread, name.English, samples, held) { NameWords = name, Label = named is { RunsMain: true } ? ThreadWords.Main : name });
            }
        }
        return [.. lines.OrderByDescending(t => t.Id == engineMain).ThenByDescending(t => t.Samples)];
    }

    /// <summary>The types some allocation ticks name, with their back traces.</summary>
    private IReadOnlyList<AllocatedType> Allocated(IReadOnlyList<AllocationTick> taken)
    {
        Dictionary<string, (long Bytes, int Ticks, CallNode Root)> allocated = new(StringComparer.Ordinal);
        foreach (AllocationTick tick in taken)
        {
            if (!allocated.TryGetValue(tick.Type, out (long Bytes, int Ticks, CallNode Root) so))
            {
                so = (0, 0, new CallNode(tick.Type, string.Empty, null) { NameWords = AllocatedType.WrittenOf(tick.Type) });
            }
            int kilobytes = (int)Math.Max(1, tick.Bytes / 1024);
            so.Root.Total += kilobytes;
            CallNode at = so.Root;
            foreach (int frame in stacks[tick.Stack])
            {
                at = at.Callee(frames[frame]);
                at.Total += kilobytes;
            }
            at.Self += kilobytes;
            allocated[tick.Type] = (so.Bytes + tick.Bytes, so.Ticks + 1, so.Root);
        }
        return [.. allocated.Select(a => new AllocatedType(a.Key, a.Value.Bytes, a.Value.Ticks, a.Value.Root)).OrderByDescending(a => a.Bytes)];
    }

    /// <summary>Whether a program's entry point is among a thread's first frames (below native ones, the runtime's
    /// CallEntryPoint, or a Main, top-level statements' &lt;Main&gt;$ included).</summary>
    private static bool RunsEntryPoint(CallNode node, int depth) =>
        depth > 0 && node.Children.Any(c =>
            c.Name.StartsWith("System.Environment.CallEntryPoint", StringComparison.Ordinal)
            || c.Name.Contains(".Main(", StringComparison.Ordinal)
            || c.Name.Contains(".<Main>$(", StringComparison.Ordinal)
            || RunsEntryPoint(c, depth - 1));

    /// <summary>A method written with its parameters by their types' own names ("Main(String[])"), not IL's
    /// ("Main(class System.String[])"), in one string made from a buffer on the stack (or the pool's, for a long one).</summary>
    public static string Pretty(string method)
    {
        int open = method.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !method.EndsWith(')'))
        {
            return method;
        }
        // Each parameter only loses characters, and its ", " is a character more than its comma: twice the name holds it.
        int most = (method.Length * 2) + 2;
        char[]? rented = most > 512 ? ArrayPool<char>.Shared.Rent(most) : null;
        Span<char> written = rented is null ? stackalloc char[most] : rented;
        method.AsSpan(0, open + 1).CopyTo(written);
        int at = open + 1;
        bool first = true;
        ReadOnlySpan<char> parameters = method.AsSpan(open + 1, method.Length - open - 2);
        foreach (Range range in parameters.Split(','))
        {
            ReadOnlySpan<char> parameter = parameters[range].Trim();
            if (parameter.IsEmpty)
            {
                continue;
            }
            if (!first)
            {
                written[at++] = ',';
                written[at++] = ' ';
            }
            first = false;
            Span<char> type = written[at..];
            parameter.CopyTo(type);
            int length = Removed(type[..parameter.Length], "value class ");
            length = Removed(type[..length], "class ");
            ReadOnlySpan<char> bare = type[..length];
            int generic = bare.IndexOfAny(TypeSuffixes);
            int dot = (generic < 0 ? bare : bare[..generic]).LastIndexOf('.');
            bare[(dot + 1)..].CopyTo(type);
            at += length - dot - 1;
        }
        written[at++] = ')';
        string pretty = new(written[..at]);
        if (rented is not null)
        {
            ArrayPool<char>.Shared.Return(rented);
        }
        return pretty;
    }

    /// <summary>What starts a type's generic arguments, arity, array, reference or pointer, which keep their namespaces.</summary>
    private static readonly SearchValues<char> TypeSuffixes = SearchValues.Create("<`[&*");

    /// <summary>Takes every occurrence of a word out of some text in place, found left to right and never overlapping, and
    /// says how long the text is now.</summary>
    private static int Removed(Span<char> text, ReadOnlySpan<char> word)
    {
        int kept = 0;
        int read = 0;
        while (text[read..].IndexOf(word) is var found and >= 0)
        {
            text.Slice(read, found).CopyTo(text[kept..]);
            kept += found;
            read += found + word.Length;
        }
        text[read..].CopyTo(text[kept..]);
        return kept + text.Length - read;
    }

    /// <summary>Reads a snapshot's file: the recording of a program on .NET Framework (<see cref="Snapshots.IsHeld"/>), else a
    /// .nettrace file EventPipe wrote, its stacks named from the run's own method load events, its async operations held to
    /// <paramref name="asyncRoom"/> bytes (a test's own), else to what <see cref="HeapGraph.Room"/> gives once the trace's index is
    /// open. One cut short holds what was written before its break (<see cref="CutShort"/>); one TraceEvent cannot read at all
    /// throws what <see cref="TraceFailures.Of"/> names.</summary>
    public static Snapshot Read(string nettrace, long? asyncRoom = null)
    {
        if (Snapshots.IsHeld(nettrace))
        {
            return ReadHeld(nettrace);
        }
        if (new FileInfo(nettrace).Length == 0)
        {
            return OfFrames(nettrace);
        }
        ReadThrough through = ReadThroughOnce(nettrace);
        if (through is { CutShort: { } cut, AnyEvent: false })
        {
            return OfNoEvents(nettrace, cut, through.Began);
        }
        string? cutShort = through.CutShort;
        // Each read's index of its own, never beside the trace: a folder it cannot write, or another read of it, is no matter.
        string etlx = Path.Combine(Path.GetTempPath(), $"passenger-{Guid.NewGuid():N}.etlx");
        try
        {
            using (FileStream trace = Opened(nettrace))
            using (EventPipeEventSource source = new(trace))
            {
                TraceLog.CreateFromEventTraceLogFile(source, etlx, new TraceLogOptions { ContinueOnError = true });
            }
            using TraceLog log = new(etlx);
            using DeclaredMethods declared = new();
            FrameNames names = new(log, declared, through.Maps);
            List<int[]> stacks = [];
            Dictionary<int[], int> distinct = new(StackComparer.Instance);
            Dictionary<int[], int>.AlternateLookup<ReadOnlySpan<int>> found = distinct.GetAlternateLookup<ReadOnlySpan<int>>();
            // Per stack the trace numbers, the one kept for it and one more: none until an event caught it.
            int[] numbered = new int[log.CallStacks.Count];
            // Each thread's runs, the last of which its next sample at the same stack lengthens.
            Dictionary<int, List<SampleRun>> runs = [];
            Dictionary<int, string> threads = [];
            Dictionary<string, string> types = new(StringComparer.Ordinal);
            List<AllocationTick> ticks = [];
            List<Collection> collections = [];
            Profiler.UiFrames.Reader uiFrames = new();
            AsyncReader tasks = new(data => stacks[Stack(data)], names.Frames, asyncRoom ?? HeapGraph.Room.AtHand().Bytes);
            (int Number, int Generation, string Reason, double At)? collecting = null;
            double? suspended = null;
            Passes passes = default;
            // An index of no events is never walked: TraceEvent reads on past its end, making events up as it goes.
            IEnumerable<TraceEvent> events = log.EventCount == 0 ? [] : log.Events;
            foreach (TraceEvent data in events)
            {
                if (data.ProviderName == RuntimeProvider)
                {
                    switch (data.EventName)
                    {
                        case "GC/AllocationTick":
                            string type = data.PayloadByName("TypeName") as string is { Length: > 0 } typed ? typed : AllocatedType.Unknown.English;
                            if (!types.TryGetValue(type, out string? known))
                            {
                                types[type] = known = type;
                            }
                            long bytes = Convert.ToInt64(data.PayloadByName("AllocationAmount64") ?? data.PayloadByName("AllocationAmount") ?? 0L, System.Globalization.CultureInfo.InvariantCulture);
                            ticks.Add(new AllocationTick(data.TimeStampRelativeMSec, known, bytes, Stack(data)));
                            break;
                        case "GC/Start":
                            collecting = (Convert.ToInt32(data.PayloadByName("Count") ?? 0, System.Globalization.CultureInfo.InvariantCulture),
                                Convert.ToInt32(data.PayloadByName("Depth") ?? 0, System.Globalization.CultureInfo.InvariantCulture),
                                data.PayloadByName("Reason")?.ToString() ?? string.Empty,
                                data.TimeStampRelativeMSec);
                            break;
                        case "GC/SuspendEEStart":
                            suspended = data.TimeStampRelativeMSec;
                            // Neither a GC nor any other of the runtime's named reasons: the sampler's.
                            if (data.PayloadByName("Reason") is GCSuspendEEReason.SuspendOther)
                            {
                                passes = new Passes(passes.Count + 1, passes.Count == 0 ? suspended.Value : passes.FirstMs, suspended.Value);
                            }
                            break;
                        case "GC/RestartEEStop" when collecting is { } gc:
                            collections.Add(new Collection(gc.Number, gc.Generation, gc.Reason, gc.At, suspended is { } from ? data.TimeStampRelativeMSec - from : 0));
                            collecting = null;
                            suspended = null;
                            break;
                    }
                    continue;
                }
                if (uiFrames.Take(data) || tasks.Take(data) || data.ProviderName != SampleProvider || data.CallStackIndex() == CallStackIndex.Invalid)
                {
                    continue;
                }
                int threadId = data.ThreadID;
                if (!runs.TryGetValue(threadId, out List<SampleRun>? taken))
                {
                    runs[threadId] = taken = [];
                    if (data.Thread()?.ThreadInfo is { Length: > 0 } info)
                    {
                        threads[threadId] = info;
                    }
                }
                AddSample(taken, data.TimeStampRelativeMSec, Stack(data));
            }
            IReadOnlyList<UiFrame> drawn = uiFrames.Frames();
            DateTime began = log.SessionStartTime.ToUniversalTime();
            GameProfile? game = GameProfile.ReadBeside(nettrace, at => (at - began).TotalMilliseconds);
            if (game is { Kind: FrameEngine.Unity })
            {
                // Passenger's own package in the editor, reading Unity's frames among it, is none of the game's work.
                bool[] ours = [.. stacks.Select(s => s.Any(f => names.Frames[f].Method.StartsWith(GameProfile.UnityPackage, StringComparison.Ordinal)))];
                foreach (List<SampleRun> taken in runs.Values)
                {
                    taken.RemoveAll(r => ours[r.Stack]);
                }
                ticks.RemoveAll(t => ours[t.Stack]);
            }
            (int Thread, SampleRun[] Runs)[] kept = [.. runs.Where(t => t.Value.Count > 0).Select(t => (t.Key, t.Value.ToArray()))];
            // The run spans every kind of event it holds, so one of few samples or none still holds its frames, allocations and GCs.
            IEnumerable<double> marks = ticks.Select(t => t.AtMs).Concat(collections.Select(c => c.AtMs)).Concat(tasks.Marks);
            IEnumerable<GameFrame> played = game?.Frames ?? [];
            IEnumerable<double> starts = kept.Select(t => t.Runs.Min(r => r.FromMs)).Concat(drawn.Select(f => f.StartMs)).Concat(played.Select(f => f.StartMs)).Concat(marks);
            IEnumerable<double> ends = kept.Select(t => t.Runs.Max(r => r.ToMs)).Concat(drawn.Select(f => f.EndMs)).Concat(played.Select(f => f.EndMs)).Concat(marks);
            double first = starts.DefaultIfEmpty(0).Min();
            double end = ends.DefaultIfEmpty(0).Max();
            return new Snapshot(kept, stacks, names.Frames, threads, ticks, collections, drawn, game, tasks.Finish(end), Period(kept, passes), first, end, nettrace, null)
            {
                cutShort = cutShort,
                lostEvents = through.Lost,
            };

            // The event's stack as a number into the table, each the trace numbers named once and each distinct one kept once.
            int Stack(TraceEvent data)
            {
                CallStackIndex index = data.CallStackIndex();
                bool numberable = index != CallStackIndex.Invalid && (int)index < numbered.Length;
                if (numberable && numbered[(int)index] > 0)
                {
                    return numbered[(int)index] - 1;
                }
                ReadOnlySpan<int> caught = names.Walk(index);
                if (!found.TryGetValue(caught, out int number))
                {
                    int[] stack = caught.ToArray();
                    distinct[stack] = number = stacks.Count;
                    stacks.Add(stack);
                }
                if (numberable)
                {
                    numbered[(int)index] = number + 1;
                }
                return number;
            }
        }
        finally
        {
            try
            {
                File.Delete(etlx);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>A sample added to its thread's runs: the last one longer where it caught the same stack soon after.</summary>
    private static void AddSample(List<SampleRun> taken, double at, int stack, double longestGap = LongestGap)
    {
        if (taken.Count > 0 && taken[^1] is { } run && run.Stack == stack && at >= run.FromMs && at - run.ToMs <= longestGap)
        {
            taken[^1] = new SampleRun(run.FromMs, Math.Max(run.ToMs, at), stack, run.Count + 1);
        }
        else
        {
            taken.Add(new SampleRun(at, at, stack, 1));
        }
    }

    /// <summary>What a trace's read through once, with only a mark listening, found: why it stops short of its end, or null
    /// for a whole one; whether it gave any event; when it began; its maps of compiled code; and how many events the runtime dropped from it.</summary>
    private readonly record struct ReadThrough(string? CutShort, bool AnyEvent, DateTime Began, CodeMaps Maps, long Lost = 0);

    /// <summary>A trace read through once: TraceEvent's index of it holds what came before a break and says nothing of one.
    /// A trace cut within its header, its Trace block unread (its pointer size unknown), is no snapshot: what TraceEvent
    /// threw for it goes on to the caller, no index made of it.</summary>
    private static ReadThrough ReadThroughOnce(string nettrace)
    {
        using FileStream trace = Opened(nettrace);
        using EventPipeEventSource source = new(trace);
        bool anyEvent = false;
        source.AllEvents += _ => anyEvent = true;
        CodeMaps maps = new();
        maps.Hear(source);
        try
        {
            source.Process();
            return new ReadThrough(null, anyEvent, source.SessionStartTime.ToUniversalTime(), maps, source.EventsLost);
        }
        catch (Exception broken) when (TraceFailures.Broken(broken) && source.PointerSize != 0)
        {
            return new ReadThrough(broken.Message, anyEvent, source.SessionStartTime.ToUniversalTime(), maps, source.EventsLost);
        }
    }

    /// <summary>A trace opened for TraceEvent's reading, which closes it however the read ends: shared with every other
    /// reader and writer and with its deletion, so the person may write over, move or delete it as it is read.</summary>
    private static FileStream Opened(string nettrace) =>
        new(nettrace, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>A run of a Godot game's frames alone (<see cref="FramesAlone"/>): its trace empty, its frames beside it, timed
    /// from the first one's arrival.</summary>
    private static Snapshot OfFrames(string nettrace)
    {
        Snapshot frames = OfFramesBeside(nettrace, null);
        frames.framesAlone = true;
        return frames;
    }

    /// <summary>A run whose trace was cut short before it gave any event, perhaps at its header's last byte, short of which
    /// an index of it knows no start: nothing an index would hold, so read with none, a game's frames beside it timed from
    /// the trace's start.</summary>
    private static Snapshot OfNoEvents(string nettrace, string cutShort, DateTime began)
    {
        Snapshot none = OfFramesBeside(nettrace, at => (at - began).TotalMilliseconds);
        none.cutShort = cutShort;
        return none;
    }

    /// <summary>A run of no events: the game's frames beside its trace, if any, and nothing else.</summary>
    private static Snapshot OfFramesBeside(string nettrace, Func<DateTime, double>? traceMs)
    {
        GameProfile? game = GameProfile.ReadBeside(nettrace, traceMs);
        IReadOnlyList<GameFrame> played = game?.Frames ?? [];
        double first = played.Select(f => f.StartMs).DefaultIfEmpty(0).Min();
        double end = played.Select(f => f.EndMs).DefaultIfEmpty(0).Max();
        return new Snapshot([], [], [], new Dictionary<int, string>(), [], [], [], game, null, Period([], default), first, end, nettrace, null);
    }

    /// <summary>Stacks compared by their frames, so one caught again is the one kept, and looked up by a walk's frames
    /// before an array is made of them.</summary>
    private sealed class StackComparer : IEqualityComparer<int[]>, IAlternateEqualityComparer<ReadOnlySpan<int>, int[]>
    {
        public static readonly StackComparer Instance = new();

        public bool Equals(int[]? x, int[]? y) => x is not null && y is not null ? x.AsSpan().SequenceEqual(y) : x == y;

        public int GetHashCode(int[] stack) => Hash(stack);

        public bool Equals(ReadOnlySpan<int> alternate, int[] other) => alternate.SequenceEqual(other);

        public int GetHashCode(ReadOnlySpan<int> alternate) => Hash(alternate);

        public int[] Create(ReadOnlySpan<int> alternate) => alternate.ToArray();

        private static int Hash(ReadOnlySpan<int> stack)
        {
            HashCode hash = new();
            hash.AddBytes(MemoryMarshal.AsBytes(stack));
            return hash.ToHashCode();
        }
    }

    /// <summary>The frames a run's stacks are numbered into, each method once, or once for each place in it, by what it is, its full name (its parameters'
    /// types in full) in its module, and shown by its short name (<see cref="Pretty"/>): overloads that read alike stay two.
    /// A trace can name one module in lower case for some of its code and as written for the rest, so a module is told
    /// apart ignoring case, and named as written where the trace ever does.</summary>
    internal sealed class FrameTable(DeclaredMethods declared)
    {
        private readonly Dictionary<(string Method, string Module), int> numbers = new(FrameKeys.Instance);
        private readonly Dictionary<(int Of, int Il), int> places = [];

        public List<ProfiledFrame> Frames { get; } = [];

        /// <summary>The number of a method's frame at an IL offset (-1 for one not told), by its full name and module, numbered
        /// the first time.</summary>
        public int Number(string full, string module, MethodCode? code, string shown, int il)
        {
            if (!numbers.TryGetValue((full, module), out int number))
            {
                numbers[(full, module)] = number = Frames.Count;
                Frames.Add(new ProfiledFrame(shown, module, code, ProfiledNames.Of(full, code is { } at ? declared.Of(at) : null), il, number));
                places[(number, il)] = number;
                return number;
            }
            else if (Frames[number] is var known && known.Module != module && known.Module == known.Module.ToLowerInvariant())
            {
                for (int i = 0; i < Frames.Count; i++)
                {
                    Frames[i] = Frames[i].Of == number ? Frames[i] with { Module = module, Code = code ?? Frames[i].Code } : Frames[i];
                }
            }
            if (!places.TryGetValue((number, il), out int placed))
            {
                places[(number, il)] = placed = Frames.Count;
                Frames.Add(Frames[number] with { Il = il });
            }
            return placed;
        }

        /// <summary>A frame's key: its method's full name exactly, its module's name ignoring case.</summary>
        private sealed class FrameKeys : IEqualityComparer<(string Method, string Module)>
        {
            public static readonly FrameKeys Instance = new();

            public bool Equals((string Method, string Module) x, (string Method, string Module) y) =>
                string.Equals(x.Method, y.Method, StringComparison.Ordinal) && string.Equals(x.Module, y.Module, StringComparison.OrdinalIgnoreCase);

            public int GetHashCode((string Method, string Module) key) =>
                HashCode.Combine(StringComparer.Ordinal.GetHashCode(key.Method), StringComparer.OrdinalIgnoreCase.GetHashCode(key.Module));
        }
    }

    /// <summary>The trace's stacks as numbers into a table of frames, walked down the trace's own table of callers: each
    /// code address is numbered once, each method's name made once, and a walk's frames are written into a buffer it keeps.
    /// A frame is a method and its module; runs of unnamed native frames are one, and the runtime's GC poll at the leaf
    /// (where the sampler stops a busy loop) is left to its caller.</summary>
    private sealed class FrameNames(TraceLog log, DeclaredMethods declared, CodeMaps maps)
    {
        private readonly TraceCallStacks callStacks = log.CallStacks;
        private readonly TraceCodeAddresses addresses = log.CodeAddresses;
        private readonly FrameTable table = new(declared);
        private readonly Dictionary<string, string> natives = new(StringComparer.Ordinal);

        /// <summary>Per code address, its frame's number and one more, as the place a call returns to and, apart, as the one
        /// a thread was caught at: none until a walk came to it.</summary>
        private readonly int[][] byAddress = [new int[log.CodeAddresses.Count], new int[log.CodeAddresses.Count]];

        /// <summary>Per method, its name as shown.</summary>
        private string?[] byMethod = new string?[log.CodeAddresses.Methods.Count];

        private int[] walked = new int[128];

        public List<ProfiledFrame> Frames => table.Frames;

        /// <summary>A stack's frames from where it was caught to its thread's first, good until the next walk.</summary>
        public ReadOnlySpan<int> Walk(CallStackIndex stack)
        {
            int count = 0;
            string? previous = null;
            string? called = null;
            for (CallStackIndex at = stack; at != CallStackIndex.Invalid; at = callStacks.Caller(at))
            {
                int frame = Frame(callStacks.CodeAddressIndex(at), returns: at != stack, called);
                string method = Frames[frame].Method;
                if ((previous == method && method.StartsWith('[')) || (count == 0 && method.Contains("<PollGC>", StringComparison.Ordinal)))
                {
                    continue;
                }
                called = method;
                if (count == walked.Length)
                {
                    Array.Resize(ref walked, walked.Length * 2);
                }
                walked[count++] = frame;
                previous = method;
            }
            return walked.AsSpan(0, count);
        }

        /// <summary>The number of a code address's frame, named and numbered into the table the first time; where a call
        /// <paramref name="returns"/> there, at the call of what it <paramref name="called"/>.</summary>
        private int Frame(CodeAddressIndex address, bool returns, string? called)
        {
            int index = (int)address;
            ref int[] numbered = ref byAddress[returns ? 0 : 1];
            if (index >= numbered.Length)
            {
                Array.Resize(ref numbered, Math.Max(index + 1, numbered.Length * 2));
            }
            if (numbered[index] > 0)
            {
                return numbered[index] - 1;
            }
            MethodIndex methodIndex = addresses.MethodIndex(address);
            TraceModuleFile? moduleFile = addresses.ModuleFile(address);
            string module = moduleFile?.Name ?? string.Empty;
            string? full = addresses.Methods.FullMethodName(methodIndex) is { Length: > 0 } named ? named : null;
            string method = full is null ? Native(module) : Method(methodIndex, full);
            int token = full is null ? 0 : addresses.Methods.MethodToken(methodIndex);
            TraceModuleFile? loaded = methodIndex != MethodIndex.Invalid && token != 0 ? addresses.ModuleFiles[addresses.Methods.MethodModuleFileIndex(methodIndex)] ?? moduleFile : null;
            MethodCode? code = loaded is { FilePath.Length: > 0 } ? new MethodCode(loaded.FilePath, token, loaded.PdbSignature) : null;
            int il = code is not { } own || MethodSources.OfFramework(own.ModuleFile) || maps.IlAt(addresses.Address(address), returns) is not { } stretch ? -1
                : returns ? declared.CallIn(own, stretch, called is null ? null : FrameName.Of(called)?.Method) : stretch.Il;
            int number = table.Number(full ?? method, module, code, method, il);
            numbered[index] = number + 1;
            return number;
        }

        private string Method(MethodIndex method, string full)
        {
            int index = (int)method;
            if (index >= byMethod.Length)
            {
                Array.Resize(ref byMethod, Math.Max(index + 1, byMethod.Length * 2));
            }
            return byMethod[index] ??= Pretty(full);
        }

        private string Native(string module)
        {
            if (!natives.TryGetValue(module, out string? name))
            {
                natives[module] = name = $"[{(module.Length > 0 ? module : "native")}]";
            }
            return name;
        }
    }
}
