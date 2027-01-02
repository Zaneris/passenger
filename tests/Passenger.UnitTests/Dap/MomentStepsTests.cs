using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>The steps through a recording's moments, one at a time on the shown method's own lines: its start, each call it
/// made at its line, its return; past its start the line that called it; into a call made at a line, out to the line that
/// called the method shown; forward into the calls running still at the stop, to the live stop past the newest.</summary>
public class MomentStepsTests
{
    /// <summary>A top-level program's Main calling Twice twice, then Outer, which calls Middle, stopped in Middle after its
    /// first call of Inner, before its second: the deep stop's moments, the stop three recorded calls deep.</summary>
    private static readonly DapMoment[] Deep =
    [
        Moment(DapMomentKinds.Call, 0, "Main()", 1),
        Moment(DapMomentKinds.Call, 1, "Twice(3)", 30),
        Moment(DapMomentKinds.Return, 1, "Twice() returned 6", 32),
        Moment(DapMomentKinds.Call, 1, "Twice(6)", 30),
        Moment(DapMomentKinds.Return, 1, "Twice() returned 12", 32),
        Moment(DapMomentKinds.Call, 1, "Outer(5)", 10),
        Moment(DapMomentKinds.Call, 2, "Middle(6)", 16),
        Moment(DapMomentKinds.Call, 3, "Inner(6, 2)", 23),
        Moment(DapMomentKinds.Return, 3, "Inner() returned 12", 24),
    ];

    /// <summary>Main's loop of two Price calls, the first calling Discount, the second throwing and catching inside itself,
    /// and the live stop in Main after the loop.</summary>
    private static readonly DapMoment[] Loop =
    [
        Moment(DapMomentKinds.Call, 0, "Main()", 1),
        Moment(DapMomentKinds.Call, 1, "Price(1)", 10),
        Moment(DapMomentKinds.Call, 2, "Discount(1)", 12),
        Moment(DapMomentKinds.Return, 2, "Discount() returned 0", 12),
        Moment(DapMomentKinds.Return, 1, "Price() returned 10", 10),
        Moment(DapMomentKinds.Call, 1, "Price(2)", 10),
        Moment(DapMomentKinds.Thrown, 2, "thrown", 11),
        Moment(DapMomentKinds.Caught, 2, "caught", 11),
        Moment(DapMomentKinds.Return, 1, "Price() returned 20", 10),
    ];

    [Fact]
    public void A_step_goes_one_step_on_the_shown_methods_own_lines() => Cases.All(
        ("a top-level program stopped before any call of its own steps back to Main's start, which the stop follows, and forward to the stop", () =>
        {
            MomentSteps owner = new([Deep[0]], 1);
            Assert.Equal(new MomentPlace(0, 0), owner.Go(Live(1), MomentStep.Back));
            Assert.True(owner.StartsTheStop(new MomentPlace(0, 0)));
            Assert.Null(owner.Go(new MomentPlace(0, 0), MomentStep.Back));
            Assert.Equal(Live(1), owner.Go(new MomentPlace(0, 0), MomentStep.Forward));
        }),
        ("a deep stop steps back through the method's calls, its start, its caller's line, up to Main's start, and forward again", () =>
        {
            string[] back = ["Inner() returned 12 at Middle", "Middle(6)", "Middle(6) at Outer", "Outer(5)", "Outer(5) at Main", "Twice() returned 12 at Main",
                "Twice() returned 6 at Main", "Main()"];
            Assert.Equal(back, Walk(Deep, 3, Live(Deep.Length), MomentStep.Back));
            Assert.Equal([.. back.Reverse().Skip(1), "the live stop"], Walk(Deep, 3, new MomentPlace(0, 0), MomentStep.Forward));
            Assert.False(new MomentSteps(Deep, 3).StartsTheStop(new MomentPlace(6, 0)));
        }),
        ("into a call made at a line goes to its start, forward through it to its return, then back to the line that called it", () =>
        {
            MomentSteps deep = new(Deep, 3);
            MomentPlace twice = new(2, 1);
            Assert.Equal(new MomentPlace(1, 0), deep.Go(twice, MomentStep.Into));
            Assert.Equal(["Twice() returned 6", "Twice() returned 6 at Main", "Twice() returned 12 at Main"], Walk(Deep, 3, new MomentPlace(1, 0), MomentStep.Forward).Take(3));
            Assert.Equal(twice, deep.Go(new MomentPlace(1, 0), MomentStep.Back));
            Assert.Equal(twice, deep.Go(new MomentPlace(1, 0), MomentStep.Out));
        }),
        ("out of a method running still at the stop goes to the live stop, and into where no call is made goes forward", () =>
        {
            MomentSteps deep = new(Deep, 3);
            Assert.Equal(Live(Deep.Length), deep.Go(new MomentPlace(5, 0), MomentStep.Out));
            Assert.Equal(new MomentPlace(2, 1), deep.Go(new MomentPlace(0, 0), MomentStep.Into));
        }),
        ("an exception thrown and caught inside a call is a step of its own on that call's lines", () =>
            Assert.Equal(["Price(2)", "thrown", "caught", "Price() returned 20", "Price() returned 20 at Main", "the live stop"],
                Walk(Loop, 1, new MomentSteps(Loop, 1).Go(new MomentPlace(8, 1), MomentStep.Into)!.Value, MomentStep.Forward, first: true))),
        ("a caller's frame chosen at the live stop steps back from its line calling the next", () =>
        {
            MomentSteps deep = new(Deep, 3);
            Assert.Equal(new MomentPlace(5, 0), deep.Go(Live(Deep.Length, frame: 1), MomentStep.Back));
            Assert.Equal(new MomentPlace(4, 1), deep.Go(new MomentPlace(8, 3), MomentStep.Back));
        }),
        ("with the outermost call let go, the steps begin at its first call kept, at the line calling it", () =>
            Assert.Equal(["Inner() returned 12 at Middle", "Middle(6)", "Middle(6) at Outer", "Outer(5)", "Outer(5) at a caller let go", "Twice() returned 12 at a caller let go"],
                Walk(Deep[3..], 3, Live(6), MomentStep.Back))),
        ("an exception's stop steps back to its throw and the call it was thrown in, none where a catch came after the newest throw", () =>
        {
            Assert.Equal(((int, int?)?)(6, 5), MomentSteps.Throw(Loop[..7]));
            Assert.Equal(((int, int?)?)(0, null), MomentSteps.Throw(Loop[6..7]));
            Assert.Null(MomentSteps.Throw(Loop));
            Assert.Null(MomentSteps.Throw(Loop[..6]));
        }),
        ("an exception a catch threw again steps back to its first throw and the call that threw it, the catch's throw where the first was let go", () =>
        {
            Assert.Equal(((int, int?)?)(2, 1), MomentSteps.Throw(Rethrown));
            Assert.Equal(((int, int?)?)(1, null), MomentSteps.Throw(Rethrown[3..]));
        }));

    /// <summary>Main calling Fail, which throws at line 8, and Main's catch at line 12 throwing it again, by their numbers.</summary>
    private static readonly DapMoment[] Rethrown =
    [
        Moment(DapMomentKinds.Call, 0, "Main()", 1) with { Index = 1 },
        Moment(DapMomentKinds.Call, 1, "Fail()", 8) with { Index = 2 },
        Moment(DapMomentKinds.Thrown, 2, "thrown", 8) with { Index = 3 },
        Moment(DapMomentKinds.Caught, 1, "caught", 12) with { Index = 4 },
        Moment(DapMomentKinds.Thrown, 1, "thrown again", 12) with { Index = 5, FirstThrown = 3 },
    ];

    /// <summary>Main calling Price at line 3 twice, the first calling Discount from its own line 10, the second throwing and
    /// catching at line 11; then Rate and AddTax called at line 4, one statement: each call and return knowing its caller's line.</summary>
    private static readonly DapMoment[] Lines =
    [
        Moment(DapMomentKinds.Call, 0, "Main()", 1),
        Moment(DapMomentKinds.Call, 1, "Price(1)", 10) with { CalledAt = 3 },
        Moment(DapMomentKinds.Call, 2, "Discount(1)", 12) with { CalledAt = 10 },
        Moment(DapMomentKinds.Return, 2, "Discount(1) returned 0", 13) with { CalledAt = 10 },
        Moment(DapMomentKinds.Return, 1, "Price(1) returned 10", 11) with { CalledAt = 3 },
        Moment(DapMomentKinds.Call, 1, "Price(2)", 10) with { CalledAt = 3 },
        Moment(DapMomentKinds.Thrown, 2, "thrown", 11),
        Moment(DapMomentKinds.Caught, 2, "caught", 11),
        Moment(DapMomentKinds.Return, 1, "Price(2) returned 20", 11) with { CalledAt = 3 },
        Moment(DapMomentKinds.Call, 1, "Rate(CA)", 20) with { CalledAt = 4 },
        Moment(DapMomentKinds.Return, 1, "Rate(CA) returned 0.05", 22) with { CalledAt = 4 },
        Moment(DapMomentKinds.Call, 1, "AddTax(30, 0.05)", 30) with { CalledAt = 4 },
        Moment(DapMomentKinds.Return, 1, "AddTax(30, 0.05) returned 31.5", 32) with { CalledAt = 4 },
    ];

    [Fact]
    public void Run_to_cursor_smart_step_into_and_a_moment_chosen_stand_where_the_steps_do() => Cases.All(
        ("run to cursor goes to the next step ahead at the line in the order the program ran, through calls, never back", () =>
        {
            MomentSteps lines = new(Lines, 1);
            Assert.Equal(new MomentPlace(8, 1), lines.RunTo(new MomentPlace(4, 1), (_, line) => line == 3));
            Assert.Equal(new MomentPlace(4, 0), lines.RunTo(new MomentPlace(0, 0), (_, line) => line == 11));
            Assert.Equal(new MomentPlace(6, 0), lines.RunTo(new MomentPlace(5, 0), (_, line) => line == 11));
            Assert.Equal(new MomentPlace(3, 1), lines.RunTo(new MomentPlace(1, 0), (_, line) => line == 10));
            Assert.Null(lines.RunTo(new MomentPlace(8, 1), (_, line) => line == 3));
            Assert.Null(lines.RunTo(Live(Lines.Length), (_, line) => line == 1));
        }),
        ("smart step into offers the calls one statement made at the line, in the order they ran, a second pass's apart", () =>
        {
            MomentSteps lines = new(Lines, 1);
            Assert.Equal(["Rate(CA)", "AddTax(30, 0.05)"], lines.CallsAt(new MomentPlace(10, 1)).Select(c => c.Call.Said.Format));
            Assert.Equal([new MomentPlace(9, 0), new MomentPlace(11, 0)], lines.CallsAt(new MomentPlace(12, 1)).Select(c => c.Into));
            Assert.Equal(["Price(1)"], lines.CallsAt(new MomentPlace(4, 1)).Select(c => c.Call.Said.Format));
            Assert.Empty(lines.CallsAt(new MomentPlace(6, 0)));
        }),
        ("a moment chosen stands where the steps stand at it: a return at the line that called it, a call at its start", () =>
        {
            MomentSteps lines = new(Lines, 1);
            Assert.Equal([new MomentPlace(1, 0), new MomentPlace(4, 1), new MomentPlace(3, 1), new MomentPlace(6, 0)], new[] { 1, 4, 3, 6 }.Select(lines.Placed));
            Assert.Equal(new MomentPlace(4, 1), lines.Go(new MomentPlace(1, 0), MomentStep.Out));
        }));

    /// <summary>The steps through <see cref="Lines"/>, each moment numbered from one, stopped in Main at line 5, with Main's own lines
    /// told: 1, 3 twice, 4 and 5, or its first two and 5, those between not known.</summary>
    private static MomentSteps Told(bool gap)
    {
        MomentSteps steps = new([.. Lines.Select((moment, at) => moment with { Index = at + 1 })], 1);
        Assert.Equal(0, steps.Untold(Live(Lines.Length)));
        DapStackFrame[] places = [.. new[] { 1, 3, 4, 5 }.Select(line => Place("Main", line))];
        steps.Take(0, gap ? new LinesResponse(places, [0, 1, 3], [new LinesGap(2, DapLineGaps.TooOften)], [new LineMoment(1, 2)])
            : new LinesResponse(places, [0, 1, 1, 2, 3], [], [new LineMoment(1, 2), new LineMoment(2, 6), new LineMoment(3, 10)]));
        Assert.Null(steps.Untold(Live(Lines.Length)));
        return steps;
    }

    [Fact]
    public void A_call_whose_lines_are_told_is_stepped_through_line_by_line() => Cases.All(
        ("back and forward go through its lines, one a turn of its loop, from the stop to its start, its calls passed over", () =>
        {
            MomentSteps told = Told(gap: false);
            MomentPlace[] back = [new(0, 0, 3), new(0, 0, 2), new(0, 0, 1), new(0, 0)];
            Assert.Equal(back, Walked(told, Live(Lines.Length), MomentStep.Back));
            Assert.Equal([.. back.Reverse().Skip(1), Live(Lines.Length)], Walked(told, new MomentPlace(0, 0), MomentStep.Forward));
            Assert.Equal(BackTo.Line, told.Back(Live(Lines.Length))?.To);
            Assert.Null(told.Between(new MomentPlace(0, 0), Live(Lines.Length)));
        }),
        ("into goes into the first call made at the line, out of it back to the line, and on from there to the lines beside it", () =>
        {
            MomentSteps told = Told(gap: false);
            Assert.Equal(new MomentPlace(5, 0), told.Go(new MomentPlace(0, 0, 2), MomentStep.Into));
            Assert.Equal(["Rate(CA)", "AddTax(30, 0.05)"], told.CallsAt(new MomentPlace(0, 0, 3)).Select(call => call.Call.Said.Format));
            MomentPlace after = told.Go(new MomentPlace(5, 0), MomentStep.Out)!.Value;
            Assert.Equal(new MomentPlace(8, 1), after);
            Assert.Equal((new MomentPlace(0, 0, 1), new MomentPlace(0, 0, 3)), (told.Go(after, MomentStep.Back), told.Go(after, MomentStep.Forward)));
            Assert.Equal(after, told.Go(new MomentPlace(5, 0), MomentStep.Back));
        }),
        ("where lines aren't known the steps go by the calls made there, saying why where they pass it", () =>
        {
            MomentSteps told = Told(gap: true);
            MomentPlace[] back = [new(12, 1), new(10, 1), new(8, 1), new(0, 0, 1), new(0, 0)];
            Assert.Equal(back, Walked(told, Live(Lines.Length), MomentStep.Back));
            Assert.Equal(DapLineGaps.TooOften, told.Between(Live(Lines.Length), back[0]));
            Assert.Null(told.Between(back[0], back[1]));
        }),
        ("run to cursor stops at a line, once the calls ahead that may hold it have told theirs", () =>
        {
            MomentSteps told = Told(gap: false);
            Assert.Equal(new MomentPlace(0, 0, 3), told.RunTo(new MomentPlace(0, 0), (_, line) => line == 4));
            Assert.Equal(1, told.UntoldAhead(new MomentPlace(0, 0), (_, line) => line == 11, null));
            Assert.Null(told.UntoldAhead(new MomentPlace(0, 0), (_, line) => line == 4, new MomentPlace(0, 0, 3)));
        }),
        ("run to cursor goes on from a caller's line that made a call, one of the person's code or of a library's", () =>
        {
            MomentSteps told = Told(gap: false);
            Assert.Equal((new MomentPlace(0, 0, 3), 5), (told.RunTo(new MomentPlace(5, 1), (_, line) => line == 4), told.UntoldAhead(new MomentPlace(1, 1), (_, line) => line == 11, null)));
            Assert.Null(told.RunTo(new MomentPlace(5, 1), (_, line) => line == 1));
            MomentSteps turns = new([.. Turns.Select((moment, at) => moment with { Index = at + 1 })], 1);
            turns.Take(0, new LinesResponse([.. new[] { 1, 3, 5, 9 }.Select(line => Place("Main", line))], [0, 1, 1, 2, 3], [], [new LineMoment(1, 3), new LineMoment(2, 5), new LineMoment(3, 7), new LineMoment(4, 7)]));
            Assert.Equal((new MomentPlace(0, 0, 2), new MomentPlace(0, 0, 3)), (turns.RunTo(new MomentPlace(3, 1), (_, line) => line == 3), turns.RunTo(new MomentPlace(5, 1), (_, line) => line == 5)));
        }));

    /// <summary>The places each step in turn goes to, up to the live stop or where it goes nowhere.</summary>
    private static List<MomentPlace> Walked(MomentSteps steps, MomentPlace from, MomentStep step)
    {
        List<MomentPlace> went = [];
        while (steps.Go(from, step) is { } to)
        {
            went.Add(to);
            if (to.At >= Lines.Length)
            {
                break;
            }
            from = to;
        }
        return went;
    }

    [Fact]
    public void A_frame_at_the_stop_is_the_recorded_call_of_its_method() => Cases.All(
        ("each frame is its call's, the deepest first, a generic one by its method whatever its type arguments", () =>
        {
            MomentSteps deep = new(Deep, 3);
            DapStackFrame[] frames = [Frame("Middle", 17), Frame("Outer", 10), Frame("Main", 5)];
            Assert.Equal([0, 1, 2], Enumerable.Range(0, 3).Select(at => deep.Running(frames, at)));
            DapMoment[] generic = [.. Deep[..6], Moment(DapMomentKinds.Call, 2, "Middle<T>(6)", 16) with { Place = Place("Box<T>.Middle", 16) }];
            Assert.Equal(0, new MomentSteps(generic, 3).Running([Frame("Box<int>.Middle", 17), Frame("Outer", 10)], 0));
        }),
        ("a frame of no recorded call stands with the nearest recorded below it, none below them all", () =>
        {
            MomentSteps deep = new(Deep, 3);
            DapStackFrame[] frames = [Frame("List.ForEach", 0, file: null), Frame("Middle", 17), Frame("Outer", 10), Frame("Main", 5), Frame("Start", 0, file: null)];
            Assert.Equal(0, deep.Running(frames, 0));
            Assert.Null(deep.Running(frames, 4));
        }));

    /// <summary>Main calling SetUp, then reading two lines in a loop, each Console.ReadLine's call and return, then sleeping:
    /// calls of code not the person's holding nothing recorded, each a loop's turn.</summary>
    private static readonly DapMoment[] Turns =
    [
        Moment(DapMomentKinds.Call, 0, "Main()", 1),
        Moment(DapMomentKinds.Call, 1, "SetUp()", 20) with { CalledAt = 1 },
        Library(DapMomentKinds.Call, 1, "Console.ReadLine()") with { CalledAt = 3 },
        Library(DapMomentKinds.Return, 1, "Console.ReadLine() returned \"add 5\"") with { CalledAt = 3 },
        Library(DapMomentKinds.Call, 1, "Console.ReadLine()") with { CalledAt = 3 },
        Library(DapMomentKinds.Return, 1, "Console.ReadLine() returned \"quit\"") with { CalledAt = 3 },
        Library(DapMomentKinds.Call, 1, "Thread.Sleep(1)") with { CalledAt = 9 },
    ];

    [Fact]
    public void A_loops_turn_stands_at_the_line_calling_it_and_a_stop_says_where_a_step_back_goes() => Cases.All(
        ("a step back goes turn by turn through the library calls a loop made, each at its line, then to the calls before it", () =>
        {
            string[] back = ["Thread.Sleep(1) at Main", "Console.ReadLine() returned \"quit\" at Main", "Console.ReadLine() returned \"add 5\" at Main", "SetUp() at Main", "Main()"];
            Assert.Equal(back, Walk(Turns, 1, Live(Turns.Length), MomentStep.Back));
            Assert.Equal([.. back.Reverse().Skip(1), "the live stop"], Walk(Turns, 1, new MomentPlace(0, 0), MomentStep.Forward));
        }),
        ("into a library call goes on to the next step, smart step into offers none, and a library call stands at its line", () =>
        {
            MomentSteps turns = new(Turns, 1);
            Assert.Equal(new MomentPlace(6, 1), turns.Go(new MomentPlace(5, 1), MomentStep.Into));
            Assert.Empty(turns.CallsAt(new MomentPlace(5, 1)));
            Assert.Equal([new MomentPlace(2, 1), new MomentPlace(3, 1), new MomentPlace(6, 1)], new[] { 2, 3, 6 }.Select(turns.Placed));
            Assert.Equal([("/p/Program.cs", 3), ("/p/Program.cs", 9), ("/p/Program.cs", 20)],
                new[] { 3, 6, 1 }.Select(at => MomentSteps.Standing(Turns, at)).Select(place => (place.Source?.Path, place.Line)));
        }),
        ("paused inside a library call, the stop stands in the person's frame calling it, a step back at that call", () =>
        {
            MomentSteps paused = new(Turns, 2);
            Assert.Equal(0, paused.Running([Frame("Main", 9)], 0));
            Assert.Equal(new MomentPlace(6, 1), paused.Go(Live(Turns.Length), MomentStep.Back));
        }),
        ("a stop says the newest step in its frame, a return by its call, its start where nothing came since, none outside its call", () =>
        {
            DapStackFrame main = Frame("Main", 12);
            Assert.True(MomentSteps.Quiet(Turns, 1, main) is { Call.Index: 0, Goes: var slept, Said: var said, Line: 9 } && slept == Turns[6] && said == Turns[6]);
            Assert.True(MomentSteps.Quiet(Turns[..6], 1, main) is { Goes: var read, Said: var reading, Line: 3, SinceStart: false } && read == Turns[5] && reading == Turns[4]);
            Assert.True(MomentSteps.Quiet(Turns[..1], 1, main) is { SinceStart: true, Call: var call } && call == Turns[0]);
            Assert.True(MomentSteps.Quiet(Turns[2..], 1, main) is { Call: null, Line: 9 }, "a frame whose call began before the moments read found no step in them");
            Assert.Null(MomentSteps.Quiet(Turns, 1, Frame("Other", 12)));
            Assert.Null(MomentSteps.Quiet(Turns, 1, main with { PresentationHint = FrameHints.Subtle }));
        }),
        ("a step back is named before it is taken: a call by itself, a method's own start, the line that called it, none past the earliest", () =>
        {
            MomentSteps deep = new(Deep, 3);
            Assert.Equal(new BackStep(Deep[8], Deep[7], BackTo.Moment), deep.Back(Live(Deep.Length)));
            Assert.Equal(new BackStep(Deep[6], Deep[6], BackTo.Start), deep.Back(new MomentPlace(8, 1)));
            Assert.Equal(new BackStep(Deep[6], Deep[6], BackTo.Caller), deep.Back(new MomentPlace(6, 0)));
            Assert.Equal(new BackStep(Deep[5], Deep[5], BackTo.Start), deep.Back(Live(Deep.Length, frame: 1)));
            Assert.Null(deep.Back(new MomentPlace(0, 0)));
        }),
        ("a thread's method that returned nothing before the one stopped in is a moment of its own, never the stopped one's start", () =>
        {
            DapMoment[] apart = [Moment(DapMomentKinds.Call, 0, "First()", 10), Moment(DapMomentKinds.Call, 0, "Second()", 20)];
            Assert.Equal(BackTo.Start, new MomentSteps(apart, 1).Back(Live(2))?.To);
            Assert.Equal(new BackStep(apart[0], apart[0], BackTo.Moment), new MomentSteps(apart, 1).Back(new MomentPlace(1, 0)));
        }),
        ("a step back surprises past a loop long under way, or to a method's start long ago and out of sight, never past what has only just begun", () =>
        {
            double longAgo = QuietFrame.LongUnderWay.TotalMilliseconds;
            QuietFrame start = MomentSteps.Quiet(Turns[..1], 1, Frame("Main", 12))!;
            QuietFrame turn = MomentSteps.Quiet(Turns, 1, Frame("Main", 12))!;
            Assert.True(start.Surprises(longAgo, sinceLoop: false, () => false));
            Assert.False(start.Surprises(longAgo, sinceLoop: false, () => true));
            Assert.False(start.Surprises(longAgo - 1, sinceLoop: false, () => false));
            Assert.True(start.Surprises(longAgo, sinceLoop: true, () => true));
            Assert.True(turn.Surprises(longAgo, sinceLoop: true, () => true));
            Assert.False(turn.Surprises(longAgo - 1, sinceLoop: true, () => false));
            Assert.False(turn.Surprises(longAgo, sinceLoop: false, () => false));
        }));

    /// <summary>What each step in turn shows from <paramref name="from"/>, a caller's line as the moment shown there and its
    /// method ("Twice() returned 6 at Main"), until it goes nowhere or past the live stop; with <paramref name="first"/>, the
    /// place it begins at too.</summary>
    private static List<string> Walk(DapMoment[] moments, int stopDepth, MomentPlace from, MomentStep step, bool first = false)
    {
        MomentSteps steps = new(moments, stopDepth);
        List<string> shown = first ? [Said(moments, from)] : [];
        while (steps.Go(from, step) is { } to)
        {
            shown.Add(Said(moments, to));
            if (to.At >= moments.Length)
            {
                break;
            }
            from = to;
        }
        return shown;
    }

    private static string Said(DapMoment[] moments, MomentPlace place) => place.At >= moments.Length ? "the live stop"
        : place.Frame == 0 ? moments[place.At].Said.Format
        : $"{moments[place.At].Said.Format} at {CallerOf(moments, place.At)}";

    /// <summary>The method a moment's call was made from: the call holding it.</summary>
    private static string CallerOf(DapMoment[] moments, int at)
    {
        int depth = moments[at].Depth;
        for (int before = at - 1; before >= 0; before--)
        {
            if (moments[before].Depth < depth && moments[before].Kind == DapMomentKinds.Call)
            {
                return moments[before].Place.Name;
            }
        }
        return "a caller let go";
    }

    private static MomentPlace Live(int count, int frame = 0) => new(count, frame);

    private static DapMoment Moment(string kind, int depth, string said, int line) =>
        new(0, kind, 1, 0, Place(said.IndexOfAny(['(', '<']) is int name and > 0 ? said[..name] : said, line), depth, new DapMessage(0, said));

    /// <summary>A moment of a library's method, outside the person's code, with no file.</summary>
    private static DapMoment Library(string kind, int depth, string said) =>
        Moment(kind, depth, said, 0) with { Place = new DapStackFrame { Name = said[..said.IndexOf('(')], PresentationHint = FrameHints.Subtle } };

    private static DapStackFrame Place(string name, int line) => new() { Name = name, Line = line, Source = new DapSource { Path = "/p/Program.cs" } };

    private static DapStackFrame Frame(string name, int line, string? file = "/p/Program.cs") =>
        new() { Name = name, Line = line, Source = file is null ? null : new DapSource { Path = file } };
}
