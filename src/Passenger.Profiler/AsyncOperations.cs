using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>What an await waited for: another of the operations the runtime traced (an async method's, Task.Delay's, a
/// delegate Task.Run ran), a task the runtime named no operation of (I/O's, a lock's, a runtime-async method's), or no task
/// at all (a ValueTask's own source: a socket's, a pipe's, a channel's).</summary>
public enum AwaitedKind
{
    Operation,
    Task,
    NoTask,
}

/// <summary>An async method, or an operation the runtime names for itself ("Task.Delay"), as the Async page lists it: its
/// name as its code names it, one the compiler made of a lambda as its code names that, and for a method the state
/// machine's MoveNext the trace caught it in, whose code its source is found by.</summary>
public sealed class AsyncMethod(string name, Words? written, string? traced, MethodCode? code)
{
    /// <summary>Its name: "Shop.Orders.GetAsync" for a method, as the runtime names any other ("Task.Delay").</summary>
    public string Name { get; } = name;

    /// <summary>A lambda's or a local function's name as its code names it (<see cref="ProfiledNames"/>); null for any other.</summary>
    public Words? Written { get; } = written;

    /// <summary>Its name as an agent reads it: as its code names it, in English.</summary>
    public string NameSaid => Written?.English ?? Name;

    /// <summary>The state machine's MoveNext as the trace names it, which its source is looked for by where its code has
    /// none; null for an operation of the runtime's own.</summary>
    public string? Traced { get; } = traced;

    public MethodCode? Code { get; } = code;
}

/// <summary>A run's or an await's stretch of the trace, in milliseconds from its start.</summary>
public readonly record struct AsyncStretch(double FromMs, double ToMs);

/// <summary>The async operations a trace held, read from the runtime's task events (TplEventSource): each run from the moment
/// it first awaited, when the runtime first traces it, to its end, the time it ran (its continuations, less what ran inline
/// inside them), and its awaits in turn, each of what it waited for. Kept as arrays of runs and awaits, an await naming the
/// run it waited for by its place, so what a run holds grows with the operations rather than with the events.</summary>
internal sealed class AsyncRecord(AsyncMethod[] methods, AsyncRecord.Run[] runs, AsyncRecord.Await[] awaits)
{
    /// <summary>What an await names in place of a run: a task of no operation, or no task.</summary>
    public const int UnnamedTask = -1;
    public const int NoTask = -2;

    public AsyncMethod[] Methods { get; } = methods;

    public Run[] Runs { get; } = runs;

    public Await[] Awaits { get; } = awaits;

    /// <summary>A run of a method: when it was first traced and ended (the trace's end for one still going), the time it ran,
    /// and its first and last awaits, -1 for none.</summary>
    public struct Run
    {
        public int Method;
        public double StartMs;
        public double EndMs;
        public double RunningMs;
        public bool Ended;
        public int FirstAwait;
        public int LastAwait;

        /// <summary>What it awaits now: a run, <see cref="UnnamedTask"/>, or <see cref="NoTask"/> while it has told of no task.</summary>
        internal int Awaiting;

        /// <summary>When it last stopped running, which its next await is from.</summary>
        internal double StoppedMs;
    }

    /// <summary>An await: what it waited for (a run's place, <see cref="UnnamedTask"/> or <see cref="NoTask"/>), from its run's
    /// stop to its going on, and its run's next await, -1 for none.</summary>
    public struct Await
    {
        public int Of;
        public double FromMs;
        public double ToMs;
        public int Next;
    }

    /// <summary>The operations whose runs overlap a stretch, by method, the longest run first.</summary>
    public IReadOnlyList<AsyncNode> Within(double fromMs, double toMs)
    {
        Dictionary<int, List<int>> byMethod = [];
        for (int run = 0; run < Runs.Length; run++)
        {
            if (Runs[run].EndMs >= fromMs && Runs[run].StartMs <= toMs)
            {
                int method = Runs[run].Method;
                if (!byMethod.TryGetValue(method, out List<int>? of))
                {
                    byMethod[method] = of = [];
                }
                of.Add(run);
            }
        }
        return Ordered([.. byMethod.Select(m => AsyncNode.OfRuns(this, Methods[m.Key], [.. m.Value]))]);
    }

    /// <summary>Nodes the longest first, then the most time in all, then by name.</summary>
    internal static IReadOnlyList<AsyncNode> Ordered(List<AsyncNode> nodes)
    {
        nodes.Sort(static (a, b) => a.LongestMs != b.LongestMs ? b.LongestMs.CompareTo(a.LongestMs)
            : a.TotalMs != b.TotalMs ? b.TotalMs.CompareTo(a.TotalMs)
            : string.CompareOrdinal(a.Method?.Name, b.Method?.Name));
        return nodes;
    }
}

/// <summary>An async method's runs taken together, or one kind of what they awaited: how many, how many had not ended when
/// the trace did, their time from start to end in all and at the longest, and how much of it they ran and awaited; their
/// stretches, for the timeline to mark; and, opened, what they awaited in turn, each awaited operation's own runs under it,
/// so a slow run reads down to the await that made it slow. What it awaited is worked out the first time it is asked for.</summary>
public sealed class AsyncNode
{
    private readonly AsyncRecord record;

    /// <summary>The runs it stands for (an operation's), or the awaits (a task's or no task's).</summary>
    private readonly int[] taken;
    private IReadOnlyList<AsyncNode>? awaited;
    private IReadOnlyList<AsyncStretch>? stretches;

    private AsyncNode(AsyncRecord record, AwaitedKind kind, AsyncMethod? method, int[] taken)
    {
        this.record = record;
        this.taken = taken;
        Kind = kind;
        Method = method;
        Count = taken.Length;
        foreach (int at in taken)
        {
            (double from, double to, double running, bool ended) = kind == AwaitedKind.Operation
                ? (record.Runs[at].StartMs, record.Runs[at].EndMs, record.Runs[at].RunningMs, record.Runs[at].Ended)
                : (record.Awaits[at].FromMs, record.Awaits[at].ToMs, 0, true);
            double length = Math.Max(0, to - from);
            TotalMs += length;
            LongestMs = Math.Max(LongestMs, length);
            RunningMs += Math.Min(running, length);
            Unended += ended ? 0 : 1;
            AwaitsAny |= kind == AwaitedKind.Operation && record.Runs[at].FirstAwait >= 0;
        }
        AwaitingMs = Math.Max(0, TotalMs - RunningMs);
    }

    internal static AsyncNode OfRuns(AsyncRecord record, AsyncMethod method, int[] runs) => new(record, AwaitedKind.Operation, method, runs);

    public AwaitedKind Kind { get; }

    /// <summary>The method, for an operation; null for a task of no operation or no task.</summary>
    public AsyncMethod? Method { get; }

    /// <summary>Its runs, or its awaits.</summary>
    public int Count { get; }

    /// <summary>Its runs still going as the trace ended, timed to that end.</summary>
    public int Unended { get; }

    public double TotalMs { get; }

    public double LongestMs { get; }

    /// <summary>The time its runs ran, their continuations less what ran inline inside them; none for what is no operation.</summary>
    public double RunningMs { get; }

    public double AwaitingMs { get; }

    /// <summary>Whether any of its runs awaited, so opening it shows what: known without working out what.</summary>
    public bool AwaitsAny { get; }

    /// <summary>Its runs' stretches, or its awaits', in the order they began; worked out once, as each choice asks again.</summary>
    public IReadOnlyList<AsyncStretch> Stretches => stretches ??=
    [
        .. taken.Select(at => Kind == AwaitedKind.Operation ? new AsyncStretch(record.Runs[at].StartMs, record.Runs[at].EndMs)
            : new AsyncStretch(record.Awaits[at].FromMs, record.Awaits[at].ToMs)).OrderBy(s => s.FromMs),
    ];

    /// <summary>What its runs awaited, by what it was, in the turn they first awaited it, the most time first where two came
    /// at once; none for what is no operation.</summary>
    public IReadOnlyList<AsyncNode> Awaited => awaited ??= Kind == AwaitedKind.Operation ? Group() : [];

    private List<AsyncNode> Group()
    {
        // What was awaited, a method's place or the kind's: its runs or awaits, and the earliest turn it came in.
        Dictionary<(AwaitedKind Kind, int Method), (List<int> Taken, int Turn)> found = [];
        foreach (int run in taken)
        {
            int turn = 0;
            for (int at = record.Runs[run].FirstAwait; at >= 0; at = record.Awaits[at].Next, turn++)
            {
                int of = record.Awaits[at].Of;
                (AwaitedKind Kind, int Method) key = of switch
                {
                    AsyncRecord.UnnamedTask => (AwaitedKind.Task, -1),
                    AsyncRecord.NoTask => (AwaitedKind.NoTask, -1),
                    _ => (AwaitedKind.Operation, record.Runs[of].Method),
                };
                ref (List<int> Taken, int Turn) so = ref CollectionsMarshal.GetValueRefOrAddDefault(found, key, out bool had);
                if (!had)
                {
                    so = ([], turn);
                }
                so.Taken.Add(key.Kind == AwaitedKind.Operation ? of : at);
                so.Turn = Math.Min(so.Turn, turn);
            }
        }
        return [.. found
            .Select(f => (Node: new AsyncNode(record, f.Key.Kind, f.Key.Kind == AwaitedKind.Operation ? record.Methods[f.Key.Method] : null, [.. f.Value.Taken.Distinct()]), f.Value.Turn))
            .OrderBy(f => f.Turn)
            .ThenByDescending(f => f.Node.TotalMs)
            .Select(f => f.Node)];
    }
}

/// <summary>Each thread's work under way as the runtime's synchronous-work events begin and end it, innermost last: the
/// run each piece is (-1 for work no operation counts as its own: another task's continuation, a completion's callbacks),
/// when it began, and the time inside it that runs counted as their own. A run ran for its piece less that time; work no
/// run counts keeps its own time in the piece around it and passes out only what runs inside it counted, so the runs
/// around and inside it count each moment once.</summary>
internal sealed class ThreadWork
{
    private readonly Dictionary<int, List<(int Run, double From, double Inside)>> working = [];

    /// <summary>A piece of <paramref name="run"/>'s work (or -1 for none's) begun on <paramref name="thread"/> at <paramref name="at"/>.</summary>
    public void Begin(int thread, int run, double at)
    {
        if (!working.TryGetValue(thread, out List<(int Run, double From, double Inside)>? under))
        {
            working[thread] = under = [];
        }
        under.Add((run, at, 0));
    }

    /// <summary>The innermost piece under way on <paramref name="thread"/> ended at <paramref name="at"/>: its run and the time
    /// that run ran in it; null for a piece no run counts, or where none was under way (begun before the trace).</summary>
    public (int Run, double RanMs)? End(int thread, double at)
    {
        if (!working.TryGetValue(thread, out List<(int Run, double From, double Inside)>? under) || under.Count == 0)
        {
            return null;
        }
        (int run, double from, double inside) = under[^1];
        under.RemoveAt(under.Count - 1);
        double length = Math.Max(0, at - from);
        if (under.Count > 0)
        {
            under[^1] = under[^1] with { Inside = under[^1].Inside + (run >= 0 ? length : inside) };
        }
        return run >= 0 ? (run, Math.Max(0, length - inside)) : null;
    }
}

/// <summary>The runtime's task events read in time as a trace gives them: an operation begins at its first await
/// (TraceOperationBegin, with the stack that names its method), runs in continuations (TraceSynchronousWork, nested on a
/// thread where one runs another inline), tells what it awaits (TaskWaitBegin, which names the awaiting operation's task)
/// and ends (TraceOperationEnd). An await told of no task is one of no task at all.</summary>
internal sealed class AsyncReader(Func<TraceEvent, ReadOnlySpan<int>> stackOf, IReadOnlyList<(string Method, string Module)> frames, IReadOnlyList<MethodCode?> codes)
{
    /// <summary>The runtime's task events.</summary>
    public const string Provider = "System.Threading.Tasks.TplEventSource";

    private const int WaitBegin = 10;
    private const int OperationBegin = 14;
    private const int OperationEnd = 15;
    private const int WorkBegin = 17;
    private const int WorkEnd = 18;

    /// <summary>A continuation's work, as CausalitySynchronousWork numbers it; the rest (a completion's) runs others.</summary>
    private const int Execution = 2;

    /// <summary>An await, as TaskWaitBehavior numbers it; the rest block a thread.</summary>
    private const int Asynchronous = 2;

    /// <summary>What prefixes an async method's operation, before its state machine's name.</summary>
    private const string AsyncPrefix = "Async: ";

    /// <summary>What prefixes a task the runtime runs a delegate in (Task.Run's), before the delegate's method's name.</summary>
    private const string TaskPrefix = "Task: ";

    private readonly List<AsyncMethod> methods = [];
    private readonly Dictionary<string, int> byName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, int> byFrame = [];
    private readonly Dictionary<(int Frame, string Method), int> byDelegate = [];
    private readonly List<AsyncRecord.Run> runs = [];
    private readonly List<AsyncRecord.Await> awaits = [];

    /// <summary>Each task's run while it goes, by the task's id.</summary>
    private readonly Dictionary<int, int> going = [];

    private readonly ThreadWork working = new();

    /// <summary>Takes one of the provider's events; false for any other provider's.</summary>
    public bool Take(TraceEvent data)
    {
        if (data.ProviderName != Provider)
        {
            return false;
        }
        double at = data.TimeStampRelativeMSec;
        Span<AsyncRecord.Run> all = CollectionsMarshal.AsSpan(runs);
        switch ((int)data.ID)
        {
            case OperationBegin:
                int method = MethodOf(data, data.PayloadByName("OperationName") as string ?? string.Empty);
                going[Number(data, "TaskID")] = runs.Count;
                runs.Add(new AsyncRecord.Run { Method = method, StartMs = at, EndMs = at, FirstAwait = -1, LastAwait = -1, Awaiting = AsyncRecord.NoTask, StoppedMs = at });
                break;
            case OperationEnd:
                if (going.Remove(Number(data, "TaskID"), out int ended))
                {
                    all[ended].EndMs = at;
                    all[ended].Ended = true;
                }
                break;
            case WaitBegin:
                if (Number(data, "Behavior") == Asynchronous && going.TryGetValue(Number(data, "ContinueWithTaskID"), out int waiting))
                {
                    all[waiting].Awaiting = going.TryGetValue(Number(data, "TaskID"), out int awaited) ? awaited : AsyncRecord.UnnamedTask;
                }
                break;
            case WorkBegin:
                bool executes = Number(data, "Work") == Execution;
                int run = going.TryGetValue(Number(data, "TaskID"), out int found) ? found : -1;
                if (executes && run >= 0)
                {
                    Awaited(run, at);
                }
                working.Begin(data.ThreadID, executes ? run : -1, at);
                break;
            case WorkEnd:
                if (working.End(data.ThreadID, at) is (int ran, double ranMs))
                {
                    all[ran].RunningMs += ranMs;
                    all[ran].StoppedMs = at;
                }
                break;
        }
        return true;
    }

    /// <summary>The runs' await before a continuation of <paramref name="run"/> begins at <paramref name="at"/>: from its last
    /// stop, of what it told it awaited, or of no task.</summary>
    private void Awaited(int run, double at)
    {
        Span<AsyncRecord.Run> all = CollectionsMarshal.AsSpan(runs);
        ref AsyncRecord.Run going = ref all[run];
        if (at > going.StoppedMs)
        {
            int added = awaits.Count;
            awaits.Add(new AsyncRecord.Await { Of = going.Awaiting, FromMs = going.StoppedMs, ToMs = at, Next = -1 });
            if (going.LastAwait >= 0)
            {
                CollectionsMarshal.AsSpan(awaits)[going.LastAwait].Next = added;
            }
            else
            {
                going.FirstAwait = added;
            }
            going.LastAwait = added;
        }
        going.Awaiting = AsyncRecord.NoTask;
    }

    /// <summary>The runs and awaits read, or null where the trace held none; a run still going timed to the trace's end
    /// (<paramref name="endMs"/>), its last await with it.</summary>
    public AsyncRecord? Finish(double endMs)
    {
        if (runs.Count == 0)
        {
            return null;
        }
        Span<AsyncRecord.Run> all = CollectionsMarshal.AsSpan(runs);
        foreach (int run in going.Values)
        {
            Awaited(run, endMs);
            all[run].EndMs = Math.Max(all[run].StartMs, endMs);
        }
        return new AsyncRecord([.. methods], [.. runs], [.. awaits]);
    }

    /// <summary>When the runs began and ended, for the trace's span.</summary>
    public IEnumerable<double> Marks => runs.Select(r => r.StartMs).Concat(runs.Where(r => r.Ended).Select(r => r.EndMs));

    /// <summary>The method an operation is of, numbered once: an async method's by its state machine's MoveNext on the stack
    /// that began it, so two types' methods of one name are two; any other by the runtime's name for it.</summary>
    private int MethodOf(TraceEvent data, string operation)
    {
        if (operation.StartsWith(AsyncPrefix, StringComparison.Ordinal))
        {
            string machine = operation[AsyncPrefix.Length..];
            string nested = "+" + machine;
            foreach (int frame in stackOf(data))
            {
                if (frame < frames.Count && OfMachine(frames[frame].Method, nested))
                {
                    if (!byFrame.TryGetValue(frame, out int known))
                    {
                        byFrame[frame] = known = methods.Count;
                        (string name, Words? written) = Named(frames[frame].Method, machine);
                        methods.Add(new AsyncMethod(name, written, frames[frame].Method, codes[frame]));
                    }
                    return known;
                }
            }
        }
        else if (operation.StartsWith(TaskPrefix, StringComparison.Ordinal) && DelegateOf(data, operation[TaskPrefix.Length..]) is int ran)
        {
            return ran;
        }
        if (!byName.TryGetValue(operation, out int named))
        {
            byName[operation] = named = methods.Count;
            string machine = operation.StartsWith(AsyncPrefix, StringComparison.Ordinal) ? operation[AsyncPrefix.Length..] : string.Empty;
            methods.Add(new AsyncMethod(CompilerNames.MachineOf(machine) ?? operation, null, null, null));
        }
        return named;
    }

    /// <summary>The method a task runs a lambda's or a local function's delegate of, named as its code names it, its type
    /// read from the frame on the stack that began the task of the member it is written in (that member, its state machine
    /// or a local function written in it); null for a delegate of any other method, or where no such frame is on the stack,
    /// whose task keeps the runtime's name.</summary>
    private int? DelegateOf(TraceEvent data, string method)
    {
        if (CompilerNames.WrittenIn(method) is not (string enclosing, _))
        {
            return null;
        }
        string[] writtenIn = ["." + enclosing + "(", "+<" + enclosing + ">", ".<" + enclosing + ">g__", "+<<" + enclosing + ">g__"];
        foreach (int frame in stackOf(data))
        {
            if (frame >= frames.Count)
            {
                continue;
            }
            foreach (string written in writtenIn)
            {
                if (frames[frame].Method.IndexOf(written, StringComparison.Ordinal) is not (> 0 and int at))
                {
                    continue;
                }
                if (!byDelegate.TryGetValue((frame, method), out int known))
                {
                    byDelegate[(frame, method)] = known = methods.Count;
                    Words? named = ProfiledNames.Written($"{frames[frame].Method[..at]}.{method}()");
                    methods.Add(new AsyncMethod(TaskPrefix + method, named is null ? null : ProfilerWords.TaskOf(named), null, null));
                }
                return known;
            }
        }
        return null;
    }

    /// <summary>Whether a frame is a state machine's MoveNext, the machine named as the runtime names its operation and
    /// nested in the type its method is written in ("+&lt;LoadAsync&gt;d__1"), perhaps with its generic arguments.</summary>
    private static bool OfMachine(string frame, string nested)
    {
        int at = frame.IndexOf(nested, StringComparison.Ordinal);
        if (at < 0)
        {
            return false;
        }
        int after = at + nested.Length;
        return after < frame.Length && frame[after] is '.' or '[' && frame.AsSpan(after).Contains(".MoveNext(", StringComparison.Ordinal);
    }

    /// <summary>A state machine's method named as its code names it: "Store.LoadAsync", or a lambda's by the method it is
    /// written in (<see cref="ProfiledNames"/>).</summary>
    private static (string Name, Words? Written) Named(string frame, string machine)
    {
        string type = frame[..frame.IndexOf("+" + machine, StringComparison.Ordinal)];
        string method = CompilerNames.MachineOf(machine) ?? machine;
        return method.StartsWith('<') && ProfiledNames.Written($"{type}.{method}()") is { } written
            ? (written.English, written)
            : ($"{type.Replace('+', '.')}.{method}", null);
    }

    /// <summary>A number the event gives by name, an enumeration's by its value whether TraceEvent's parser gives it as one,
    /// as its name or as a number; 0 where it gives none.</summary>
    private static int Number(TraceEvent data, string name) => data.PayloadByName(name) switch
    {
        string named => named switch
        {
            "Execution" or "Asynchronous" => 2,
            "Synchronous" or "ProgressNotification" => 1,
            _ => int.TryParse(named, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0,
        },
        IConvertible value => value.ToInt32(CultureInfo.InvariantCulture),
        _ => 0,
    };
}
