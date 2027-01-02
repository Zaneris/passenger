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
/// callers'; at the live stop, which of the recorded calls running still the frame shown is, the stopped one 0; and, for a call's
/// moment and its own frame, the line of the call's it stands at (<see cref="LinesResponse"/>), null for its start.</summary>
public readonly record struct MomentPlace(int At, int Frame, int? Line = null);

/// <summary>The steps through a thread's recorded moments, oldest first, one at a time on the shown method's own lines: its
/// start with its arguments, each thing recorded at its lines (a call it made, at the line making it, with what the call
/// returned; an exception thrown or caught; a breakpoint passed), its return at its last line; past its start, the line of
/// its caller that called it. Forward passes over a call made at a line but goes into one running still at the stop, the way
/// to the live stop past the newest; past a method's end it comes back to the line that called it. A call of code not the
/// person's holding nothing recorded (a loop's turn: Console.ReadLine) has no steps of its own: its line alone stands for it.
/// Where a call's lines are told (<see cref="Take"/>), its steps are they, in the order it ran them, and a call it made is a step
/// of its own only where its line isn't known.</summary>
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

    /// <summary>Each call standing at its line alone: one of code not the person's holding nothing recorded.</summary>
    private readonly bool[] alone;

    /// <summary>The lines told of each call, by its place among the moments.</summary>
    private readonly Dictionary<int, LinesResponse> lines = [];

    /// <summary>Where each call's lines stand among its steps.</summary>
    private readonly Dictionary<(int Call, int Line), int> lineSteps = [];

    /// <param name="moments">A thread's moments, oldest first.</param>
    /// <param name="stopDepth">The depth the stopped thread stands at (<see cref="TimelineResponse.StopDepth"/>).</param>
    public MomentSteps(IReadOnlyList<DapMoment> moments, int stopDepth)
    {
        this.moments = moments;
        calls = new RecordedCalls(moments, stopDepth, _ => null);
        steps[Root] = [];
        alone = new bool[moments.Count];
        for (int at = 0; at < moments.Count; at++)
        {
            alone[at] = moments[at].Kind == DapMomentKinds.Call && moments[at].Place.PresentationHint == FrameHints.Subtle;
        }
        for (int at = 0; at < moments.Count; at++)
        {
            if (moments[at].Kind != DapMomentKinds.Return && calls.HolderOf(at) is int holding and >= 0)
            {
                alone[holding] = false;
            }
        }
        for (int at = 0; at < moments.Count; at++)
        {
            int holder = calls.HolderOf(at);
            if (moments[at].Kind == DapMomentKinds.Return && calls.PairOf(at) is int call and >= 0)
            {
                own[at] = alone[call] ? site[call] : Add(call, new Step(StepKind.End, at));
                continue;
            }
            if (moments[at].Kind != DapMomentKinds.Call)
            {
                own[at] = Add(holder, new Step(StepKind.Own, at));
                continue;
            }
            if (alone[at])
            {
                own[at] = site[at] = Add(holder, new Step(StepKind.Site, at));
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

    /// <summary>The call whose own steps a step from <paramref name="from"/> goes through first, by its place among the moments, where its
    /// lines weren't told yet; null for none.</summary>
    public int? Untold(MomentPlace from)
    {
        Place at = PlaceOf(from);
        int call = at.Call != Live ? at.Call : path.Count > 0 ? path[0] : Root;
        return call == Root || alone[call] || lines.ContainsKey(call) ? null : call;
    }

    /// <summary>Takes the lines of the call at <paramref name="call"/>: its steps are they from now on, each thing recorded in it at
    /// the line it came in.</summary>
    public void Take(int call, LinesResponse told)
    {
        lines[call] = told;
        inTurn = null;
        turnOf.Clear();
        if (told.At.Count == 0)
        {
            return;
        }
        List<Step> before = steps[call];
        List<Step> after = [];
        Dictionary<int, LinesGap> gaps = told.Gaps.ToDictionary(gap => gap.Line);
        // The start stands at the first line; where the call runs still, its last is the line it stands at.
        bool begins = !gaps.ContainsKey(0) && Stands(told.Places[told.At[0]], moments[call].Place);
        bool stands = calls.EndOf(call) == DapCallEnds.Running && !gaps.ContainsKey(told.At.Count);
        bool ends = before[^1].Kind == StepKind.End && !gaps.ContainsKey(told.At.Count) && Stands(told.Places[told.At[^1]], moments[before[^1].At].Place);
        int next = 0;
        void Recorded(int line)
        {
            for (; next < before.Count && before[next].Kind != StepKind.End && LineOf(before[next].At) <= line; next++)
            {
                // One running still is the way to the live stop, its line where the call stands.
                bool known = line >= 0 && before[next].Kind == StepKind.Site && calls.EndOf(before[next].At) != DapCallEnds.Running && Where(new Place(call, next), before) is (_, int at) && told.Places[told.At[line]].Line == at
                    // Past the line's first, where lines after it aren't known, it may be a later turn's.
                    && (!gaps.ContainsKey(line + 1) || told.Moments.Any(each => each.Line == line && each.Moment == moments[before[next].At].Index));
                after.Add(before[next] with { Aside = known, Line = line });
            }
        }
        int LineOf(int moment) => before[next].Kind == StepKind.Start ? -1
            : Sorted.FirstAtOrAfter(told.Moments, static each => each.Moment, moments[moment].Index + 1) - 1 is >= 0 and int found ? told.Moments[found].Line : -1;
        Recorded(-1);
        for (int line = 0; line < told.At.Count; line++)
        {
            if ((line > 0 || !begins) && !(line == told.At.Count - 1 && (stands || ends)))
            {
                lineSteps[(call, line)] = after.Count;
                after.Add(new Step(StepKind.Line, call, line));
            }
            Recorded(line);
        }
        Recorded(int.MaxValue - 1);
        after.AddRange(before.Skip(next));
        steps[call] = after;
        for (int step = 0; step < after.Count; step++)
        {
            Place here = new(call, step);
            switch (after[step].Kind)
            {
                case StepKind.Site:
                    site[after[step].At] = here;
                    if (alone[after[step].At])
                    {
                        own[after[step].At] = here;
                    }
                    break;
                case StepKind.Line:
                    break;
                default:
                    own[after[step].At] = here;
                    break;
            }
        }
    }

    private static bool Stands(DapStackFrame line, DapStackFrame place) => line.Line == place.Line && line.Column == place.Column;

    /// <summary>Why the lines between where <paramref name="from"/> stands and where a step to <paramref name="to"/> went aren't known
    /// (<see cref="DapLineGaps"/>); null where none ran between, or they are of no one call whose lines were told.</summary>
    public string? Between(MomentPlace from, MomentPlace to)
    {
        Place a = PlaceOf(from);
        Place b = PlaceOf(to);
        int call = a.Call != Live ? a.Call : b.Call;
        if (call < 0 || a.Call != Live && a.Call != b.Call && b.Call != Live || !lines.TryGetValue(call, out LinesResponse? told) || told.At.Count == 0)
        {
            return null;
        }
        int LineAt(Place place) => place.Call == Live ? told.At.Count : StepAt(place) switch
        {
            { Kind: StepKind.Start } => 0,
            { Kind: StepKind.End } => told.At.Count,
            { Line: int line } => line,
            _ => 0,
        };
        (int first, int last) = (Math.Min(LineAt(a), LineAt(b)), Math.Max(LineAt(a), LineAt(b)));
        return told.Gaps.FirstOrDefault(gap => gap.Line > first && gap.Line <= last)?.Why;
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
            MomentStep.Into => at.Call != Live && MadeAt(at) is int made ? new Place(made, 0) : After(at),
            _ => at.Call == Live ? null : PastEnd(at.Call),
        };
        return to is { } place ? Shown(place) : null;
    }

    /// <summary>Where a step back from <paramref name="from"/> goes, for words to name it before it is taken; null where it
    /// goes nowhere.</summary>
    public BackStep? Back(MomentPlace from)
    {
        Place at = PlaceOf(from);
        if (Before(at) is not { } to)
        {
            return null;
        }
        Step step = StepAt(to);
        DapMoment goes = moments[Shown(to).At];
        int method = at.Call != Live ? at.Call : path.Count > 0 ? path[0] : Root;
        return new BackStep(goes, step.Kind == StepKind.Site ? moments[step.At] : goes,
            step.Kind == StepKind.Line ? BackTo.Line : step.Kind == StepKind.Start && to.Call == method ? BackTo.Start : at.Call >= 0 && to == site[at.Call] ? BackTo.Caller : BackTo.Moment);
    }

    /// <summary>The first call of the person's code recorded at the line a step stands at, by its place among the moments; null for none.</summary>
    private int? MadeAt(Place at)
    {
        Step step = StepAt(at);
        if (step.Kind == StepKind.Site)
        {
            return alone[step.At] ? null : step.At;
        }
        if (step.Line is not int line && step.Kind != StepKind.Start)
        {
            return null;
        }
        int asked = step.Line ?? 0;
        foreach (Step made in steps[at.Call].Skip(at.Step + 1).TakeWhile(each => each.Line == asked && each.Kind != StepKind.Line))
        {
            if (made is { Kind: StepKind.Site, Aside: true } && !alone[made.At])
            {
                return made.At;
            }
        }
        return null;
    }

    /// <summary>The call the return at <paramref name="at"/> returned from; null for another moment or a return of no call kept.</summary>
    public DapMoment? CallOf(int at) => moments[at].Kind == DapMomentKinds.Return && calls.PairOf(at) is int call and >= 0 ? moments[call] : null;

    /// <summary>Where the steps stand at the moment at <paramref name="at"/>: a return at the line that called it, as a step
    /// over its call shows it, where that line was kept, as a call standing at its line alone; any other moment at its own place.</summary>
    public MomentPlace Placed(int at) =>
        (moments[at].Kind == DapMomentKinds.Return ? calls.PairOf(at) : alone[at] ? at : -1) is int call and >= 0 && StepAt(site[call]).Kind == StepKind.Site
            ? new MomentPlace(at, 1) : new MomentPlace(at, 0);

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

    /// <summary>The next call ahead of <paramref name="from"/>, by its place among the moments, whose lines weren't told and may be at a
    /// place <paramref name="at"/> takes, its method in that file from its first line to its last; before
    /// <paramref name="found"/>, where Run to Cursor goes as far as is told. Null for none.</summary>
    public int? UntoldAhead(MomentPlace from, Func<string, int, bool> at, MomentPlace? found)
    {
        Place start = PlaceOf(from);
        if (start.Call == Live)
        {
            return null;
        }
        List<Place> turn = InTurn();
        int until = found is { } goes && PlaceOf(goes) is { Call: not Live } ahead ? turnOf[ahead] : turn.Count;
        // The one stepped through now, then each begun after it.
        foreach (int call in turn.Skip(turnOf[start] + 1).Take(until - turnOf[start] - 1).Select(place => place.Call).Prepend(start.Call).Distinct())
        {
            if (call >= 0 && !lines.ContainsKey(call) && !alone[call] && moments[call].Place is { Source.Path: { } path } first
                && (calls.PairOf(call) is int end and >= 0 ? moments[end].Place.Line : first.Line + MostLines) is int last
                && Enumerable.Range(first.Line, Math.Clamp(last - first.Line + 1, 1, MostLines)).Any(line => at(path, line)))
            {
                return call;
            }
        }
        return null;
    }

    /// <summary>The most lines a method is taken to have, where its last isn't told.</summary>
    private const int MostLines = 2_000;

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
        // A line's own calls stand after it, a start's after the start.
        if (lines.ContainsKey(shown.Call) && StepAt(shown).Kind is StepKind.Line or StepKind.Start && first + 1 < own.Count && own[first + 1].Kind == StepKind.Site)
        {
            first++;
        }
        while (first > 0 && own[first] is { Kind: StepKind.Site } && own[first - 1].Kind == StepKind.Site && Where(new Place(shown.Call, first - 1)) is (_, int before) && before == line)
        {
            first--;
        }
        List<(MomentPlace, DapMoment)> made = [];
        HashSet<(string? Path, int Line, string Name)> methods = [];
        for (int at = first; at < own.Count && Where(new Place(shown.Call, at)) is (_, int here) && here == line; at++)
        {
            if (own[at].Kind != StepKind.Site || alone[own[at].At])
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

    /// <summary>Every step in the order the program ran through them, made once.</summary>
    private List<Place>? inTurn;

    /// <summary>Each step's place among them; one standing beside a known line, which is none of them, has that of the last before it.</summary>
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
            else if (step.Kind == StepKind.Site && calls.EndOf(step.At) == DapCallEnds.Running && !alone[step.At])
            {
                Ran(here);
                open.Push((step.At, 0, null));
            }
            else
            {
                if (step.Kind == StepKind.Site && !alone[step.At])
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
            bool aside = StepAt(step).Aside;
            turnOf[step] = aside ? turn.Count - 1 : turn.Count;
            if (!aside)
            {
                turn.Add(step);
            }
        }
    }

    /// <summary>The file and line (from one) a step stands at: a call's line in its caller's file, any other its moment's own
    /// place; null where neither is known.</summary>
    private (string Path, int Line)? Where(Place at) => Where(at, steps[at.Call]);

    private (string Path, int Line)? Where(Place at, List<Step> of)
    {
        Step step = of[at.Step];
        if (step is { Kind: StepKind.Line, Line: int its })
        {
            LinesResponse told = lines[at.Call];
            DapStackFrame place = told.Places[told.At[its]];
            return place.Source?.Path is { } source ? (source, place.Line) : null;
        }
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
            return from.Line is int line && lineSteps.TryGetValue((at, line), out int step) ? new Place(at, step) : own[at];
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
            return Beside(stopped, steps[stopped].Count - 1, back: true);
        }
        // From a line's own call, and what it returned, the line before it: the line's beginning would look the same.
        int from = StepAt(at) is { Aside: true, Line: int line } && lineSteps.TryGetValue((at.Call, line), out int its) ? its : at.Step;
        if (Beside(at.Call, from - 1, back: true) is { } earlier)
        {
            return earlier;
        }
        if (at.Call == Root)
        {
            return null;
        }
        // Past a method's start, the line that called it; past a first call's, what came before it with no caller kept.
        Place called = site[at.Call];
        return StepAt(called).Kind == StepKind.Site ? called : called.Step > 0 ? Landing(Root, called.Step - 1, back: true) : null;
    }

    /// <summary>The nearest step of a call's from <paramref name="step"/> on that is one of its own, those standing beside a known line
    /// passed over; null for none.</summary>
    private Place? Beside(int call, int step, bool back)
    {
        List<Step> own = steps[call];
        for (; step >= 0 && step < own.Count; step += back ? -1 : 1)
        {
            if (!own[step].Aside)
            {
                return Landing(call, step, back);
            }
        }
        return null;
    }

    private Place? After(Place at)
    {
        if (at.Call == Live)
        {
            return null;
        }
        Step step = StepAt(at);
        if (step.Kind == StepKind.Site && calls.EndOf(step.At) == DapCallEnds.Running && !alone[step.At])
        {
            return new Place(step.At, 0);
        }
        return Beside(at.Call, at.Step + 1, back: false) ?? PastEnd(at.Call);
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
        return step.Kind != StepKind.Site ? new MomentPlace(step.At, 0, step.Kind == StepKind.Line ? step.Line : null)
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
    /// the newest throw, unless a catch came after it (the exception stopped on was then thrown where nothing records), or,
    /// for one a catch threw again, its first throw where the moments hold it; and the call holding it; null where no throw
    /// of it is recorded.</summary>
    public static (int Thrown, int? Call)? Throw(IReadOnlyList<DapMoment> moments)
    {
        for (int at = moments.Count - 1; at >= 0; at--)
        {
            switch (moments[at].Kind)
            {
                case DapMomentKinds.Caught:
                    return null;
                case DapMomentKinds.Thrown:
                    int first = moments[at].FirstThrown is int index && Sorted.FirstAtOrAfter(moments, static moment => moment.Index, index) is var found
                        && found < at && moments[found] is { Index: var number, Kind: DapMomentKinds.Thrown } && number == index ? found : at;
                    return (first, HolderOf(moments, first));
            }
        }
        return null;
    }

    /// <summary>Where the moment at <paramref name="at"/> stands to be told: a call of code not the person's (a loop's turn) and
    /// its return at the line of the person's call holding them that made it, in that call's file; any other at its own
    /// place, as one whose holder was not among <paramref name="moments"/>.</summary>
    public static DapStackFrame Standing(IReadOnlyList<DapMoment> moments, int at)
    {
        DapMoment moment = moments[at];
        if (moment.Place.PresentationHint != FrameHints.Subtle || moment.CalledAt is not int line)
        {
            return moment.Place;
        }
        for (int before = at - 1; before >= 0; before--)
        {
            if (moments[before].Depth < moment.Depth)
            {
                return moments[before] is { Kind: DapMomentKinds.Call, Place.Source: { } file } ? moment.Place with { Source = file, Line = line } : moment.Place;
            }
        }
        return moment.Place;
    }

    /// <summary>At a live stop in <paramref name="top"/>, the person's code standing in its recorded call running still
    /// <paramref name="stopDepth"/> deep, the newest step recorded in that call, which a step back goes to, read from the newest
    /// of <paramref name="moments"/> (a thread's, oldest first, as many as were read); null at a stop outside the person's code,
    /// or where a call of another method stands where the stop's should.</summary>
    public static QuietFrame? Quiet(IReadOnlyList<DapMoment> moments, int stopDepth, DapStackFrame top)
    {
        if (top.PresentationHint == FrameHints.Subtle || stopDepth < 1)
        {
            return null;
        }
        int step = -1;
        for (int at = moments.Count - 1; at >= 0; at--)
        {
            DapMoment moment = moments[at];
            if (moment.Depth >= stopDepth)
            {
                step = step < 0 && moment.Depth == stopDepth ? at : step;
                continue;
            }
            // The first shallower is the call the stop stands in.
            if (moment.Depth != stopDepth - 1 || moment.Kind != DapMomentKinds.Call || !SameMethod(top, moment.Place))
            {
                return null;
            }
            return step < 0 ? new QuietFrame(moment, moment, moment, null) : Stepped(moments, step, at, moment);
        }
        // The call began before the moments read, every one of them inside it.
        return step < 0 ? null : Stepped(moments, step, -1, null);
    }

    /// <summary>The newest step at <paramref name="step"/> in the call at <paramref name="call"/> (-1 for one not read): a
    /// return said by its call where that was read; null for a step whose line is not known.</summary>
    private static QuietFrame? Stepped(IReadOnlyList<DapMoment> moments, int step, int call, DapMoment? holding)
    {
        DapMoment newest = moments[step];
        DapMoment said = newest;
        for (int before = step - 1; newest.Kind == DapMomentKinds.Return && before > call; before--)
        {
            if (moments[before].Depth == newest.Depth)
            {
                said = moments[before].Kind == DapMomentKinds.Call ? moments[before] : newest;
                break;
            }
        }
        int? line = newest.Kind is DapMomentKinds.Call or DapMomentKinds.Return ? newest.CalledAt : newest.Place.Line;
        return line is null ? null : new QuietFrame(holding, newest, said, line);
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

        /// <summary>A line of a call's, as it began: its call's own frame.</summary>
        Line,

        /// <summary>A call with no caller kept, never stood at: its start or its last step stands for it.</summary>
        Enter,
    }

    /// <summary>A step: its moment, the line of its call's it stands at where the lines are told, and whether that line stands for it.</summary>
    private readonly record struct Step(StepKind Kind, int At, int? Line = null, bool Aside = false);

    /// <summary>A step by the call whose steps hold it (<see cref="Root"/>, or <see cref="Live"/> for the live stop) and its turn.</summary>
    private readonly record struct Place(int Call, int Step);
}

/// <summary>Where a step back from a live stop goes in the recorded call the stop stands in (<see cref="MomentSteps.Quiet"/>):
/// the call (null where it began before the moments read), the moment the step goes to and the one that says it (a call for
/// its return), and that step's line in the call's file (from one, as built), null where the step goes to the call's own
/// start, nothing recorded in it since.</summary>
public sealed record QuietFrame(DapMoment? Call, DapMoment Goes, DapMoment Said, int? Line)
{
    /// <summary>The least a loop or a method ran with nothing recorded in it for a step back past all of it to surprise: a
    /// person who stopped sooner saw it begin a moment ago.</summary>
    public static readonly TimeSpan LongUnderWay = TimeSpan.FromSeconds(1);

    /// <summary>Whether nothing was recorded in the call since it began.</summary>
    public bool SinceStart => Line is null;

    /// <summary>Whether a step back from a stop at <paramref name="stopped"/> (<see cref="TimelineResponse.Stopped"/>) goes
    /// further than it looks: past all of a loop long under way (<paramref name="sinceLoop"/>, nothing recorded since it
    /// began), whose turns its lines never tell, or to the start of a method long under way, unless that start is
    /// <paramref name="startInSight"/>, asked only where it decides.</summary>
    public bool Surprises(double stopped, bool sinceLoop, Func<bool> startInSight) =>
        Goes.Before(stopped) >= LongUnderWay && (sinceLoop || (SinceStart && !startInSight()));
}

/// <summary>What a step back goes to, as its words name it.</summary>
public enum BackTo
{
    /// <summary>A moment recorded in the method shown, or before it where it has no caller kept.</summary>
    Moment,

    /// <summary>The start of the method shown.</summary>
    Start,

    /// <summary>The line that called the method shown, from its start.</summary>
    Caller,

    /// <summary>The line the method shown ran before.</summary>
    Line,
}

/// <summary>Where a step back goes (<see cref="MomentSteps.Back"/>): the moment it shows, the one that says it (a call for its
/// return), and which of the method shown's places it is.</summary>
public sealed record BackStep(DapMoment Goes, DapMoment Said, BackTo To);
