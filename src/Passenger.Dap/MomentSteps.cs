using Passenger.Core;

namespace Passenger.Dap;

/// <summary>A step through a recording from the place shown: back or forward one step on the shown method's own lines, into
/// the call made at the line shown, or out of the method shown to the line that called it.</summary>
public enum MomentStep
{
    Back,
    Forward,
    Into,
    Out,
}

/// <summary>Where a step through a recording stands: the moment at <see cref="At"/> among a thread's moments (their count for
/// the live stop) and which of its frames is the method shown, 0 its own, 1 the one its call was made from, on through its
/// callers'; at the live stop, which of the recorded calls running still the frame shown is, the stopped one 0.</summary>
public readonly record struct MomentPlace(int At, int Frame);

/// <summary>The steps through a thread's recorded moments, oldest first, one at a time on the shown method's own lines: its
/// start with its arguments, each thing recorded at its lines (a call it made, at the line making it, with what the call
/// returned; an exception thrown or caught; a breakpoint passed), its return at its last line; past its start, the line of
/// its caller that called it. Forward passes over a call made at a line but goes into one running still at the stop, the way
/// to the live stop past the newest; past a method's end it comes back to the line that called it.</summary>
public sealed class MomentSteps
{
    /// <summary>The steps of no call kept: those whose call began before the recording or was let go.</summary>
    private const int Root = -1;

    private readonly IReadOnlyList<DapMoment> moments;
    private readonly RecordedCalls calls;

    /// <summary>Each call's steps, by its place among the moments (<see cref="Root"/>'s too), in turn.</summary>
    private readonly Dictionary<int, List<Step>> steps = [];

    /// <summary>Where each moment's own step stands: a call's start, a return's end, an exception's or a breakpoint's.</summary>
    private readonly Dictionary<int, Place> own = [];

    /// <summary>Where each call's line in its caller stands, among its caller's steps.</summary>
    private readonly Dictionary<int, Place> site = [];

    /// <summary>The calls running still at the stop, the stopped one first.</summary>
    private readonly List<int> path = [];

    /// <param name="moments">A thread's moments, oldest first.</param>
    /// <param name="stopDepth">The depth the stopped thread stands at (<see cref="TimelineResponse.StopDepth"/>).</param>
    public MomentSteps(IReadOnlyList<DapMoment> moments, int stopDepth)
    {
        this.moments = moments;
        calls = new RecordedCalls(moments, stopDepth, _ => null);
        steps[Root] = [];
        for (int at = 0; at < moments.Count; at++)
        {
            int holder = calls.HolderOf(at);
            if (moments[at].Kind == DapMomentKinds.Return && calls.PairOf(at) is int call and >= 0)
            {
                own[at] = Add(call, new Step(StepKind.End, at));
                continue;
            }
            if (moments[at].Kind != DapMomentKinds.Call)
            {
                own[at] = Add(holder, new Step(StepKind.Own, at));
                continue;
            }
            steps[at] = [];
            own[at] = Add(at, new Step(StepKind.Start, at));
            // A call with no recorded caller (Main's, a thread's first) has no line of its caller to stand at.
            site[at] = Add(holder, new Step(holder == Root && moments[at].Depth == 0 ? StepKind.Enter : StepKind.Site, at));
            if (calls.EndOf(at) == DapCallEnds.Running)
            {
                path.Insert(0, at);
            }
        }
    }

    /// <summary>Where a step goes from <paramref name="from"/>; null where the recording keeps nothing it goes to: back from
    /// the earliest start kept, or forward from the live stop.</summary>
    public MomentPlace? Go(MomentPlace from, MomentStep step)
    {
        Place at = PlaceOf(from);
        Place? to = step switch
        {
            MomentStep.Back => Before(at),
            MomentStep.Forward => After(at),
            MomentStep.Into => at.Call != Live && StepAt(at) is { Kind: StepKind.Site } made ? new Place(made.At, 0) : After(at),
            _ => at.Call == Live ? null : PastEnd(at.Call),
        };
        return to is { } place ? Shown(place) : null;
    }

    /// <summary>The call the return at <paramref name="at"/> returned from; null for another moment or a return of no call kept.</summary>
    public DapMoment? CallOf(int at) => moments[at].Kind == DapMomentKinds.Return && calls.PairOf(at) is int call and >= 0 ? moments[call] : null;

    /// <summary>Where the steps stand at the moment at <paramref name="at"/>: a return at the line that called it, as a step
    /// over its call shows it, where that line was kept; any other moment at its own place.</summary>
    public MomentPlace Placed(int at) =>
        moments[at].Kind == DapMomentKinds.Return && calls.PairOf(at) is int call and >= 0 && StepAt(site[call]).Kind == StepKind.Site ? new MomentPlace(at, 1) : new MomentPlace(at, 0);

    /// <summary>Where Run to Cursor goes from <paramref name="from"/> through the recording: the next step ahead, in the order
    /// the program ran them, standing at a place <paramref name="at"/> takes (a file and a line from one); null where none
    /// ahead does.</summary>
    public MomentPlace? RunTo(MomentPlace from, Func<string, int, bool> at)
    {
        Place start = PlaceOf(from);
        if (start.Call == Live)
        {
            return null;
        }
        List<Place> turn = InTurn();
        for (int next = turnOf[start] + 1; next < turn.Count; next++)
        {
            if (Where(turn[next]) is (string path, int line) && at(path, line))
            {
                return Shown(turn[next]);
            }
        }
        return null;
    }

    /// <summary>The calls recorded at the line <paramref name="from"/> stands at, in the order they ran, each where a step into
    /// it goes (its start) and its moment: those made one after another at that line in the method shown, up to a second
    /// call of a method already among them, which is the line run again. None where the line made no recorded call.</summary>
    public IReadOnlyList<(MomentPlace Into, DapMoment Call)> CallsAt(MomentPlace from)
    {
        Place shown = PlaceOf(from);
        if (shown.Call == Live || Where(shown) is not (_, int line))
        {
            return [];
        }
        List<Step> own = steps[shown.Call];
        int first = shown.Step;
        while (first > 0 && StepAt(shown) is { Kind: StepKind.Site } && own[first - 1].Kind == StepKind.Site && Where(new Place(shown.Call, first - 1)) is (_, int before) && before == line)
        {
            first--;
        }
        List<(MomentPlace, DapMoment)> made = [];
        HashSet<(string? Path, int Line, string Name)> methods = [];
        for (int at = first; at < own.Count && Where(new Place(shown.Call, at)) is (_, int here) && here == line; at++)
        {
            if (own[at].Kind != StepKind.Site)
            {
                continue;
            }
            DapMoment call = moments[own[at].At];
            if (!methods.Add((call.Place.Source?.Path, call.Place.Line, call.Place.Name)))
            {
                break;
            }
            made.Add((new MomentPlace(own[at].At, 0), call));
        }
        return made;
    }

    /// <summary>Every step in the order the program ran through them, made once; each step's place among them.</summary>
    private List<Place>? inTurn;

    private readonly Dictionary<Place, int> turnOf = [];

    /// <summary>The steps in the order the program ran through them: a call's own steps, then the line that called it with
    /// its return beside it; for a call running still at the stop, the line calling it first.</summary>
    private List<Place> InTurn()
    {
        if (inTurn is not null)
        {
            return inTurn;
        }
        List<Place> turn = [];
        Stack<(int Call, int Next, Place? Then)> open = new();
        open.Push((Root, 0, null));
        while (open.TryPop(out (int Call, int Next, Place? Then) at))
        {
            if (at.Next >= steps[at.Call].Count)
            {
                if (at.Then is { } then)
                {
                    Ran(then);
                }
                continue;
            }
            open.Push((at.Call, at.Next + 1, at.Then));
            Step step = steps[at.Call][at.Next];
            Place here = new(at.Call, at.Next);
            if (step.Kind == StepKind.Enter)
            {
                open.Push((step.At, 0, null));
            }
            else if (step.Kind == StepKind.Site && calls.EndOf(step.At) == DapCallEnds.Running)
            {
                Ran(here);
                open.Push((step.At, 0, null));
            }
            else
            {
                if (step.Kind == StepKind.Site)
                {
                    open.Push((step.At, 0, here));
                    continue;
                }
                Ran(here);
            }
        }
        return inTurn = turn;

        void Ran(Place step)
        {
            turnOf[step] = turn.Count;
            turn.Add(step);
        }
    }

    /// <summary>The file and line (from one) a step stands at: a call's line in its caller's file, any other its moment's own
    /// place; null where neither is known.</summary>
    private (string Path, int Line)? Where(Place at)
    {
        Step step = StepAt(at);
        if (step.Kind == StepKind.Site)
        {
            int? line = moments[step.At].CalledAt ?? (calls.PairOf(step.At) is int end and >= 0 ? moments[end].CalledAt : null);
            return at.Call != Root && line is int called && moments[at.Call].Place.Source?.Path is { } file ? (file, called) : null;
        }
        return moments[step.At].Place.Source?.Path is { } path ? (path, moments[step.At].Place.Line) : null;
    }

    /// <summary>Whether <paramref name="shown"/> is a method's start the live stop follows in the same method, no call of the
    /// person's code made between them.</summary>
    public bool StartsTheStop(MomentPlace shown) => PlaceOf(shown) is { Call: not Live } at && StepAt(at).Kind == StepKind.Start && After(at) is { Call: Live };

    /// <summary>Which of the recorded calls running still at the stop <paramref name="frames"/>' frame at <paramref name="chosen"/>
    /// is (the stopped one 0), the frames of the stopped thread from its top: each matched to the calls, the deepest first, by
    /// its method; a frame of no recorded call stands with the nearest recorded below it. Null for one below them all.</summary>
    public int? Running(IReadOnlyList<DapStackFrame> frames, int chosen)
    {
        if (path.Count == 0)
        {
            return 0;
        }
        int next = 0;
        for (int at = 0; at < frames.Count && next < path.Count; at++)
        {
            if (!SameMethod(frames[at], moments[path[next]].Place))
            {
                continue;
            }
            if (at >= chosen)
            {
                return next;
            }
            next++;
        }
        return null;
    }

    /// <summary>The place for the live stop.</summary>
    private const int Live = int.MinValue;

    private Place PlaceOf(MomentPlace from)
    {
        if (from.At >= moments.Count || from.At < 0)
        {
            // A caller's frame at the stop stands at the line calling the next call running still.
            return from.Frame > 0 && from.Frame < path.Count ? site[path[from.Frame - 1]] : new Place(Live, 0);
        }
        int at = from.At;
        int method = moments[at].Kind switch
        {
            DapMomentKinds.Call => at,
            DapMomentKinds.Return => calls.PairOf(at),
            _ => calls.HolderOf(at),
        };
        if (from.Frame == 0 || method < 0)
        {
            return own[at];
        }
        // The frame below a method's own is the one its call was made from, at the line making it.
        for (int frame = 1; frame < from.Frame; frame++)
        {
            int caller = calls.HolderOf(method);
            if (caller < 0)
            {
                return own[at];
            }
            method = caller;
        }
        return StepAt(site[method]).Kind == StepKind.Site ? site[method] : own[method];
    }

    private Place? Before(Place at)
    {
        if (at.Call == Live)
        {
            int stopped = path.Count > 0 ? path[0] : Root;
            return steps[stopped].Count > 0 ? Landing(stopped, steps[stopped].Count - 1, back: true) : null;
        }
        if (at.Step > 0)
        {
            return Landing(at.Call, at.Step - 1, back: true);
        }
        if (at.Call == Root)
        {
            return null;
        }
        // Past a method's start, the line that called it; past a first call's, what came before it with no caller kept.
        Place called = site[at.Call];
        return StepAt(called).Kind == StepKind.Site ? called : called.Step > 0 ? Landing(Root, called.Step - 1, back: true) : null;
    }

    private Place? After(Place at)
    {
        if (at.Call == Live)
        {
            return null;
        }
        Step step = StepAt(at);
        if (step.Kind == StepKind.Site && calls.EndOf(step.At) == DapCallEnds.Running)
        {
            return new Place(step.At, 0);
        }
        return at.Step + 1 < steps[at.Call].Count ? Landing(at.Call, at.Step + 1, back: false) : PastEnd(at.Call);
    }

    /// <summary>Where a step goes past a method's last step: the line that called it, its return beside it, or the live stop
    /// for one running still (and for the steps of no call kept).</summary>
    private Place PastEnd(int call)
    {
        if (call == Root || calls.EndOf(call) == DapCallEnds.Running)
        {
            return new Place(Live, 0);
        }
        Place called = site[call];
        if (StepAt(called).Kind == StepKind.Site)
        {
            return called;
        }
        return called.Step + 1 < steps[Root].Count ? Landing(Root, called.Step + 1, back: false) : new Place(Live, 0);
    }

    /// <summary>A step landed on: a call with no caller kept stands at its start going forward, at its last step going back.</summary>
    private Place Landing(int call, int step, bool back)
    {
        Step landed = steps[call][step];
        return landed.Kind != StepKind.Enter ? new Place(call, step) : back ? new Place(landed.At, steps[landed.At].Count - 1) : new Place(landed.At, 0);
    }

    private MomentPlace Shown(Place at)
    {
        if (at.Call == Live)
        {
            return new MomentPlace(moments.Count, 0);
        }
        Step step = StepAt(at);
        return step.Kind != StepKind.Site ? new MomentPlace(step.At, 0)
            : new MomentPlace(calls.EndOf(step.At) == DapCallEnds.Returned ? calls.PairOf(step.At) : step.At, 1);
    }

    private Step StepAt(Place at) => steps[at.Call][at.Step];

    private Place Add(int call, Step step)
    {
        List<Step> of = steps[call];
        of.Add(step);
        return new Place(call, of.Count - 1);
    }

    /// <summary>Whether a frame is a recorded call's method: in its file, named alike (type arguments aside), at or past its
    /// first line; by its name alone where neither has a file.</summary>
    private static bool SameMethod(DapStackFrame frame, DapStackFrame place) =>
        place.Source?.Path is { } path ? frame.Source?.Path is { } file && PathNames.Same(path, file) && frame.Line >= place.Line && Unbound(frame.Name) == Unbound(place.Name)
            : frame.Source?.Path is null && Unbound(frame.Name) == Unbound(place.Name);

    /// <summary>A method's name without its type arguments, as a running frame names them and a recorded call does not.</summary>
    private static string Unbound(string name)
    {
        System.Text.StringBuilder kept = new(name.Length);
        int depth = 0;
        foreach (char c in name)
        {
            depth += c == '<' ? 1 : 0;
            if (depth == 0)
            {
                kept.Append(c);
            }
            depth -= c == '>' && depth > 0 ? 1 : 0;
        }
        return kept.ToString();
    }

    /// <summary>Where the exception a thread stopped on was thrown, and the call it was thrown in, among the thread's moments:
    /// the newest throw, unless a catch came after it (the exception stopped on was then thrown where nothing records), and
    /// the call holding it; null where no throw of it is recorded.</summary>
    public static (int Thrown, int? Call)? Throw(IReadOnlyList<DapMoment> moments)
    {
        for (int at = moments.Count - 1; at >= 0; at--)
        {
            switch (moments[at].Kind)
            {
                case DapMomentKinds.Caught:
                    return null;
                case DapMomentKinds.Thrown:
                    return (at, HolderOf(moments, at));
            }
        }
        return null;
    }

    /// <summary>The call holding the moment at <paramref name="at"/>: the first moment before it shallower than it, unless
    /// that call was let go.</summary>
    private static int? HolderOf(IReadOnlyList<DapMoment> moments, int at)
    {
        for (int before = at - 1; before >= 0; before--)
        {
            if (moments[before].Depth < moments[at].Depth)
            {
                return moments[before].Kind == DapMomentKinds.Call ? before : null;
            }
        }
        return null;
    }

    private enum StepKind
    {
        /// <summary>A method's start: its call's moment, its own frame.</summary>
        Start,

        /// <summary>A call made at a line: the line, the caller's frame of the call's return, else its call.</summary>
        Site,

        /// <summary>A moment in the method at its line: an exception thrown or caught, a breakpoint passed.</summary>
        Own,

        /// <summary>A method's return at its last line.</summary>
        End,

        /// <summary>A call with no caller kept, never stood at: its start or its last step stands for it.</summary>
        Enter,
    }

    private readonly record struct Step(StepKind Kind, int At);

    /// <summary>A step by the call whose steps hold it (<see cref="Root"/>, or <see cref="Live"/> for the live stop) and its turn.</summary>
    private readonly record struct Place(int Call, int Step);
}
