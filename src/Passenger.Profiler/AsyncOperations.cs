using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Diagnostics.Tracing;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>What an await waited for: another of the operations the runtime traced (an async method's, Task.Delay's, a
/// delegate Task.Run ran), a task the runtime named no operation of (I/O's, a lock's, a runtime-async method's), no task
/// at all (a ValueTask's own source: a socket's, a pipe's, a channel's), or an operation whose run a read past its room
/// left out (<see cref="AsyncCut"/>), known by its method and timed by the awaits alone.</summary>
public enum AwaitedKind
{
    Operation,
    Task,
    NoTask,
    LeftOut,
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

/// <summary>What a read of a trace's async operations past its room (<see cref="Room"/> bytes) left out to keep the longest:
/// the runs and the awaits shorter than <see cref="ShorterThanMs"/>, so every run and await kept is at least that long but
/// a run still going, and the runs and awaits that came once the room was full (<see cref="Late"/>), whatever their length.</summary>
public sealed record AsyncCut(int Runs, int Awaits, double ShorterThanMs, int Late, long Room);

/// <summary>The async operations a trace held, read from the runtime's task events (TplEventSource): each run from the moment
/// it first awaited, when the runtime first traces it, to its end, the time it ran (its continuations, less what ran inline
/// inside them), and its awaits in turn, each of what it waited for. Kept in blocks of runs and awaits, an await naming the
/// run it waited for by its place, so what a run holds grows with the operations rather than with the events, and held to
/// a room (<see cref="Building"/>), past which what it left out is its <see cref="Cut"/>.</summary>
internal sealed class AsyncRecord(AsyncMethod[] methods, Blocks<AsyncRecord.Run> runs, Blocks<AsyncRecord.Await> awaits, IReadOnlySet<int> unended, AsyncCut? cut)
{
    /// <summary>What an await names in place of a run: a task of no operation, or no task; at or below
    /// <see cref="LeftOutFirst"/>, a run left out, by its method (<see cref="LeftOutOf"/>).</summary>
    public const int UnnamedTask = -1;
    public const int NoTask = -2;
    public const int LeftOutFirst = -3;

    public AsyncMethod[] Methods { get; } = methods;

    public Blocks<Run> Runs { get; } = runs;

    public Blocks<Await> Awaits { get; } = awaits;

    /// <summary>The runs still going as the trace ended, timed to its end.</summary>
    public IReadOnlySet<int> Unended { get; } = unended;

    /// <summary>What the read left out past its room; null where it kept every run.</summary>
    public AsyncCut? Cut { get; } = cut;

    /// <summary>What an await names for a run of <paramref name="method"/> left out, and back.</summary>
    public static int LeftOutOf(int method) => LeftOutFirst - method;

    public static int MethodLeftOut(int of) => LeftOutFirst - of;

    /// <summary>A run of a method: when it was first traced and ended (the trace's end for one still going), the time it ran,
    /// and its first await, -1 for none.</summary>
    public struct Run
    {
        public double StartMs;
        public double EndMs;
        public double RunningMs;
        public int Method;
        public int FirstAwait;
    }

    /// <summary>An await: what it waited for (a run's place, <see cref="UnnamedTask"/>, <see cref="NoTask"/> or a run left
    /// out), from its run's stop to its going on, and its run's next await, -1 for none.</summary>
    public struct Await
    {
        public int Of;
        public int Next;
        public double FromMs;
        public double ToMs;
    }

    /// <summary>The operations whose runs overlap a stretch, by method, the longest run first.</summary>
    public IReadOnlyList<AsyncNode> Within(double fromMs, double toMs)
    {
        Dictionary<int, List<int>> byMethod = [];
        for (int run = 0; run < Runs.Count; run++)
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

    /// <summary>The record as a trace's task events build it, by the runtime's task ids, held to <paramref name="room"/>
    /// bytes: past it, the record is cut to half its room, keeping the runs still going and the longest runs ended and
    /// awaits (a server's loops hold most of its awaits), all shorter than the cut's length left out from then on, so what
    /// is kept is the longest whatever came first. An await of a run left out keeps the run's method. A cut that cannot
    /// reach half its room leaves the record full, what comes later left out. What is left out is counted (<see cref="AsyncCut"/>).</summary>
    internal sealed class Building(long room)
    {
        /// <summary>What a run and an await need at the most: each kept (32 and 24 bytes) and its place in a cut's map.</summary>
        public const int BytesARun = 36;
        public const int BytesAnAwait = 28;

        /// <summary>Where work counts as a run's that was left out: its time is no run around it's, nor kept.</summary>
        public const int LeftOutRun = int.MaxValue;

        /// <summary>A cut's lengths, in steps of an eighth of an octave from a tenth of a microsecond.</summary>
        private const int Steps = 512;
        private const int StepsAnOctave = 8;
        private const double ShortestStepMs = 1e-4;

        private readonly Blocks<Run> runs = new(10);
        private readonly Blocks<Await> awaits = new(10);

        /// <summary>Each task's run while it goes, by the task's id; a run left out as it began, by its method (<see cref="LeftOutOf"/>).</summary>
        private Dictionary<int, int> going = [];

        /// <summary>What a run going awaits now, its last await and when it last stopped running, by its place.</summary>
        private Dictionary<int, Going> state = [];

        private readonly ThreadWork working = new();

        /// <summary>The step of length below which runs and awaits are left out; 0 before a cut.</summary>
        private int cutAt;
        private int shorterRuns;
        private int shorterAwaits;
        private int late;
        private bool full;
        private double first = double.MaxValue;
        private double last = double.MinValue;

        public int Runs => runs.Count;

        public int Awaits => awaits.Count;

        /// <summary>When the first run began and the last one began or ended, for the trace's span; none before any run.</summary>
        public IEnumerable<double> Marks => first <= last ? [first, last] : [];

        /// <summary>The bytes so many runs and awaits need at the most.</summary>
        public static long Needed(long runs, long awaits) => (runs * BytesARun) + (awaits * BytesAnAwait);

        /// <summary>An operation's run began, at its first await.</summary>
        public void Begin(int task, int method, double at)
        {
            Mark(at);
            if (!Takes(1, 0))
            {
                late++;
                going[task] = LeftOutOf(method);
                return;
            }
            runs.Add(new Run { Method = method, StartMs = at, EndMs = at, FirstAwait = -1 });
            going[task] = runs.Count - 1;
            state[runs.Count - 1] = new Going(NoTask, -1, at);
        }

        public void End(int task, double at)
        {
            Mark(at);
            if (going.Remove(task, out int ended) && ended >= 0)
            {
                runs[ended].EndMs = at;
                state.Remove(ended);
            }
        }

        /// <summary>A task's operation awaits another task: an operation's run, or a task of none.</summary>
        public void Waits(int task, int awaited)
        {
            if (going.TryGetValue(task, out int waiting) && waiting >= 0)
            {
                CollectionsMarshal.GetValueRefOrNullRef(state, waiting).Awaiting = going.TryGetValue(awaited, out int run) ? run : UnnamedTask;
            }
        }

        /// <summary>A piece of work began on a thread: a continuation of <paramref name="task"/>'s run where it
        /// <paramref name="executes"/> one, its await ending; else work no run counts as its own.</summary>
        public void WorkBegins(int thread, int task, bool executes, double at)
        {
            if (executes && going.ContainsKey(task))
            {
                Resumes(task, at);
            }
            int run = executes && going.TryGetValue(task, out int found) ? found >= 0 ? found : LeftOutRun : -1;
            working.Begin(thread, run, at);
        }

        public void WorkEnds(int thread, double at)
        {
            if (working.End(thread, at) is (int ran, double ranMs) && ran < runs.Count)
            {
                runs[ran].RunningMs += ranMs;
                if (state.ContainsKey(ran))
                {
                    CollectionsMarshal.GetValueRefOrNullRef(state, ran).StoppedMs = at;
                }
            }
        }

        /// <summary>The record, or null where the trace held no run, kept or left out; a run still going timed to the trace's
        /// end (<paramref name="endMs"/>), its last await with it, and, once cut, held to the cut's length too.</summary>
        public AsyncRecord? Finish(IReadOnlyList<AsyncMethod> methods, double endMs)
        {
            if (runs.Count == 0 && cutAt == 0 && late == 0)
            {
                return null;
            }
            foreach (int task in going.Where(g => g.Value >= 0).Select(g => g.Key).ToList())
            {
                Resumes(task, endMs);
                int run = going[task];
                runs[run].EndMs = Math.Max(runs[run].StartMs, endMs);
            }
            HashSet<int> unended = [.. going.Values.Where(r => r >= 0)];
            going.Clear();
            state.Clear();
            if (cutAt > 0)
            {
                int[] places = Cut(cutAt);
                unended = [.. unended.Select(r => places[r]).Where(r => r >= 0)];
            }
            AsyncCut? cut = shorterRuns + shorterAwaits + late > 0 ? new AsyncCut(shorterRuns, shorterAwaits, StepFloor(cutAt), late, room) : null;
            return new AsyncRecord([.. methods], runs, awaits, unended, cut);
        }

        private void Mark(double at)
        {
            first = Math.Min(first, at);
            last = Math.Max(last, at);
        }

        /// <summary>The await a continuation of <paramref name="task"/>'s run at <paramref name="at"/> ends: from the run's last
        /// stop, of what it told it awaited, or of no task; left out once the record is full.</summary>
        private void Resumes(int task, double at)
        {
            if (going[task] < 0)
            {
                return;
            }
            if (at > state[going[task]].StoppedMs && !Takes(0, 1))
            {
                late++;
            }
            else if (at > state[going[task]].StoppedMs)
            {
                // Taken after the room is made, as a cut moves the run.
                int run = going[task];
                ref Going now = ref CollectionsMarshal.GetValueRefOrNullRef(state, run);
                awaits.Add(new Await { Of = now.Awaiting, FromMs = now.StoppedMs, ToMs = at, Next = -1 });
                if (now.LastAwait >= 0)
                {
                    awaits[now.LastAwait].Next = awaits.Count - 1;
                }
                else
                {
                    runs[run].FirstAwait = awaits.Count - 1;
                }
                now.LastAwait = awaits.Count - 1;
            }
            CollectionsMarshal.GetValueRefOrNullRef(state, going[task]).Awaiting = NoTask;
        }

        /// <summary>Whether the record takes so many more runs and awaits: past its room it is cut first, and left full where
        /// the cut cannot bring it to half.</summary>
        private bool Takes(int moreRuns, int moreAwaits)
        {
            if (full || Needed(runs.Count + moreRuns, awaits.Count + moreAwaits) <= room)
            {
                return !full;
            }
            Cut(null);
            full = Needed(runs.Count + moreRuns, awaits.Count + moreAwaits) > room / 2;
            return !full;
        }

        /// <summary>Cuts the record to the runs going, the runs ended and the awaits no shorter than the step <paramref name="at"/>
        /// gives, or where none is given, the longest that half the room holds (never shorter than an earlier cut's), every
        /// place moved. The old places' new ones (a run left out's by its method).</summary>
        private int[] Cut(int? at)
        {
            int count = runs.Count;
            cutAt = Math.Max(cutAt, at ?? Threshold());
            int[] places = new int[count];
            int kept = 0;
            for (int run = 0; run < count; run++)
            {
                places[run] = state.ContainsKey(run) || Step(runs[run].EndMs - runs[run].StartMs) >= cutAt ? kept++ : LeftOutOf(runs[run].Method);
            }
            // The awaits kept, the long ones of the runs kept, each run's linked again in turn; then each to its new place.
            int[] moved = new int[awaits.Count];
            Array.Fill(moved, -1);
            for (int run = 0; run < count; run++)
            {
                int last = -1;
                for (int each = places[run] >= 0 ? runs[run].FirstAwait : -1; each >= 0; each = awaits[each].Next)
                {
                    if (Step(awaits[each].ToMs - awaits[each].FromMs) >= cutAt)
                    {
                        moved[each] = 0;
                        if (last >= 0)
                        {
                            awaits[last].Next = each;
                        }
                        else
                        {
                            runs[run].FirstAwait = each;
                        }
                        last = each;
                    }
                }
                if (last >= 0)
                {
                    awaits[last].Next = -1;
                }
                else if (places[run] >= 0)
                {
                    runs[run].FirstAwait = -1;
                }
                if (state.ContainsKey(run))
                {
                    CollectionsMarshal.GetValueRefOrNullRef(state, run).LastAwait = last;
                }
            }
            int awaitsKept = 0;
            for (int each = 0; each < moved.Length; each++)
            {
                moved[each] = moved[each] == 0 ? awaitsKept++ : -1;
            }
            shorterRuns += count - kept;
            shorterAwaits += moved.Length - awaitsKept;
            // Each moves to a place no later than its own, so what it moves over has moved already.
            for (int each = 0; each < moved.Length; each++)
            {
                if (moved[each] >= 0)
                {
                    Await moving = awaits[each];
                    awaits[moved[each]] = moving with { Of = moving.Of >= 0 ? places[moving.Of] : moving.Of, Next = moving.Next >= 0 ? moved[moving.Next] : -1 };
                }
            }
            for (int run = 0; run < count; run++)
            {
                if (places[run] >= 0)
                {
                    Run moving = runs[run];
                    runs[places[run]] = moving with { FirstAwait = moving.FirstAwait >= 0 ? moved[moving.FirstAwait] : -1 };
                }
            }
            runs.Cut(kept);
            awaits.Cut(awaitsKept);
            going = going.ToDictionary(g => g.Key, g => g.Value >= 0 ? places[g.Value] : g.Value);
            state = state.ToDictionary(s => places[s.Key], s => s.Value with
            {
                Awaiting = s.Value.Awaiting >= 0 ? places[s.Value.Awaiting] : s.Value.Awaiting,
                LastAwait = s.Value.LastAwait >= 0 ? moved[s.Value.LastAwait] : -1,
            });
            working.Move(run => run < 0 || run >= count ? run : places[run] >= 0 ? places[run] : LeftOutRun);
            return places;
        }

        /// <summary>The step of the shortest runs ended and awaits that half the room holds beside the runs going, the
        /// longest first (an await of a run left out going with it); past the longest where the runs going leave none.</summary>
        private int Threshold()
        {
            long[] needed = new long[Steps];
            long budget = room / 2;
            int longest = 0;
            for (int run = 0; run < runs.Count; run++)
            {
                bool goes = state.ContainsKey(run);
                int step = goes ? Steps - 1 : Step(runs[run].EndMs - runs[run].StartMs);
                if (goes)
                {
                    budget -= BytesARun;
                }
                else
                {
                    needed[step] += BytesARun;
                    longest = Math.Max(longest, step);
                }
                for (int each = runs[run].FirstAwait; each >= 0; each = awaits[each].Next)
                {
                    int kept = Math.Min(step, Step(awaits[each].ToMs - awaits[each].FromMs));
                    needed[kept] += BytesAnAwait;
                    longest = Math.Max(longest, kept);
                }
            }
            for (int step = longest; step >= 0; step--)
            {
                budget -= needed[step];
                if (budget < 0)
                {
                    return step + 1;
                }
            }
            return budget < 0 ? longest + 1 : 0;
        }

        /// <summary>The step a run of so long falls in, and the shortest length of a step.</summary>
        private static int Step(double ms) => ms <= ShortestStepMs ? 0 : Math.Min(Steps - 1, 1 + (int)(Math.Log2(ms / ShortestStepMs) * StepsAnOctave));

        private static double StepFloor(int step) => step == 0 ? 0 : ShortestStepMs * Math.Pow(2, (step - 1) / (double)StepsAnOctave);

        /// <summary>What a run going awaits now (a run, <see cref="UnnamedTask"/>, a run left out, or <see cref="NoTask"/>
        /// while it has told of none), its last await, -1 for none, and when it last stopped running, which its next await
        /// is from.</summary>
        private struct Going(int awaiting, int lastAwait, double stoppedMs)
        {
            public int Awaiting = awaiting;
            public int LastAwait = lastAwait;
            public double StoppedMs = stoppedMs;
        }
    }
}

/// <summary>An async method's runs taken together, or one kind of what they awaited: how many, how many had not ended when
/// the trace did, their time from start to end in all and at the longest, and how much of it they ran and awaited; their
/// stretches, for the timeline to mark; and, opened, what they awaited in turn, each awaited operation's own runs under it,
/// so a slow run reads down to the await that made it slow. What it awaited is worked out the first time it is asked for.</summary>
public sealed class AsyncNode
{
    private readonly AsyncRecord record;

    /// <summary>The runs it stands for (an operation's), or the awaits (a task's, no task's or a run's left out).</summary>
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
                ? (record.Runs[at].StartMs, record.Runs[at].EndMs, record.Runs[at].RunningMs, !record.Unended.Contains(at))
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

    /// <summary>The method, for an operation or one whose runs were left out; null for a task of no operation or no task.</summary>
    public AsyncMethod? Method { get; }

    /// <summary>Its runs, or its awaits (of what is no operation, or of runs left out).</summary>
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
                    <= AsyncRecord.LeftOutFirst => (AwaitedKind.LeftOut, AsyncRecord.MethodLeftOut(of)),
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
            .Select(f => (Node: new AsyncNode(record, f.Key.Kind, f.Key.Method >= 0 ? record.Methods[f.Key.Method] : null, [.. f.Value.Taken.Distinct()]), f.Value.Turn))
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

    /// <summary>Each piece's run moved to the place <paramref name="place"/> gives it, as a cut moves the runs.</summary>
    public void Move(Func<int, int> place)
    {
        foreach (List<(int Run, double From, double Inside)> under in working.Values)
        {
            for (int at = 0; at < under.Count; at++)
            {
                under[at] = under[at] with { Run = place(under[at].Run) };
            }
        }
    }
}

/// <summary>The runtime's task events read in time as a trace gives them: an operation begins at its first await
/// (TraceOperationBegin, with the stack that names its method), runs in continuations (TraceSynchronousWork, nested on a
/// thread where one runs another inline), tells what it awaits (TaskWaitBegin, which names the awaiting operation's task)
/// and ends (TraceOperationEnd). An await told of no task is one of no task at all. What it reads is held to
/// <paramref name="room"/> bytes (<see cref="AsyncRecord.Building"/>).</summary>
internal sealed class AsyncReader(Func<TraceEvent, ReadOnlySpan<int>> stackOf, IReadOnlyList<(string Method, string Module)> frames, IReadOnlyList<MethodCode?> codes, long room)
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
    private readonly AsyncRecord.Building record = new(room);

    /// <summary>Takes one of the provider's events; false for any other provider's.</summary>
    public bool Take(TraceEvent data)
    {
        if (data.ProviderName != Provider)
        {
            return false;
        }
        double at = data.TimeStampRelativeMSec;
        switch ((int)data.ID)
        {
            case OperationBegin:
                record.Begin(Number(data, "TaskID"), MethodOf(data, data.PayloadByName("OperationName") as string ?? string.Empty), at);
                break;
            case OperationEnd:
                record.End(Number(data, "TaskID"), at);
                break;
            case WaitBegin when Number(data, "Behavior") == Asynchronous:
                record.Waits(Number(data, "ContinueWithTaskID"), Number(data, "TaskID"));
                break;
            case WorkBegin:
                record.WorkBegins(data.ThreadID, Number(data, "TaskID"), Number(data, "Work") == Execution, at);
                break;
            case WorkEnd:
                record.WorkEnds(data.ThreadID, at);
                break;
        }
        return true;
    }

    /// <summary>The runs and awaits read, or null where the trace held none; a run still going timed to the trace's end
    /// (<paramref name="endMs"/>), its last await with it.</summary>
    public AsyncRecord? Finish(double endMs) => record.Finish(methods, endMs);

    /// <summary>When the first run began and the last one began or ended, for the trace's span.</summary>
    public IEnumerable<double> Marks => record.Marks;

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
