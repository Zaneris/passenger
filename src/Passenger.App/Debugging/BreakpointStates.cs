using System.Globalization;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.App.Debugging;

/// <summary>How a breakpoint shows and is said wherever it is: its mark as the gutter draws it, why it will not stop or what the
/// debugger said of it (null for nothing), and all its words, a line each, its state first.</summary>
public readonly record struct BreakpointLook(LineMark Mark, Words? Why, IReadOnlyList<Words> Said);

/// <summary>A breakpoint's state, its mark and its words, the same wherever they are (the gutter and its hover, the Breakpoints
/// window, Problems, an agent's debug_breakpoint and debug_state): off, muted, set while nothing is debugged (where a C# line runs no code, the line it
/// moves to), bound, moved to the nearest line with code, pending until a module holding its code loads, or not bound and
/// why, the debugger's words saying how to put it right; then the condition, hit count and message it carries, what it
/// captures as a snapshot point, and whether it is temporary or waits for another.</summary>
public static class BreakpointStates
{
    /// <summary>A breakpoint's state in a word or two: "bound", "moved to line 14", "pending", "not bound", "off", "muted"
    /// or "set" (nothing debugged).</summary>
    public static string StateOf(Breakpoint breakpoint, bool debugging, bool muted) => breakpoint switch
    {
        { Enabled: false } => "off",
        _ when muted => "muted",
        _ when !debugging => "set",
        LineBreakpoint { Status: BreakpointStatus.Bound, MovedBy: int by and not 0 } line => string.Create(CultureInfo.InvariantCulture, $"moved to line {line.Line + by + 1}"),
        { Status: BreakpointStatus.Bound } => "bound",
        { Status: BreakpointStatus.Invalid } => "not bound",
        _ => "pending",
    };

    /// <summary>What a list of the breakpoints calls one: its name, a line's told apart from one in another file of that name.</summary>
    public static Words NameOf(Breakpoint breakpoint, BreakpointStore store) =>
        breakpoint is LineBreakpoint { Path: { } path } ? Navigation.FilePlace.Told(breakpoint.Named, path, NamesApart.OfEach(store.Files, null)) : breakpoint.Named;

    /// <summary>A breakpoint's mark as its state has it, muted grey whatever the debugger said, tinting <paramref name="range"/> where
    /// it is on part of its line.</summary>
    public static LineMark MarkOf(Breakpoint breakpoint, bool debugging, bool muted, TextRange? range = null)
    {
        CodeBreakpoint? code = breakpoint as CodeBreakpoint;
        LineMarkKind kind = StateOf(breakpoint, debugging, muted) switch
        {
            "off" => LineMarkKind.BreakpointDisabled,
            "not bound" => LineMarkKind.BreakpointInvalid,
            "set" or "muted" or "pending" => LineMarkKind.Breakpoint,
            _ => LineMarkKind.BreakpointBound,
        };
        return new LineMark(breakpoint switch { LineBreakpoint on => on.Line, MethodBreakpoint method => method.Line, _ => 0 }, kind,
            Conditional: breakpoint.Condition is not null || breakpoint.HitCondition is not null, Tracepoint: !breakpoint.Suspend || code?.Snapshot is not null, Muted: muted,
            Range: range, Temporary: code is { Temporary: true }, Waiting: code?.WaitsFor is not null, Method: breakpoint is MethodBreakpoint, Snapshot: code?.Snapshot is not null);
    }

    /// <summary>A breakpoint's mark, why and words together, for what shows it apart from its line.</summary>
    public static BreakpointLook LookOf(Breakpoint breakpoint, bool debugging, bool muted, Unrun? unrun) =>
        new(MarkOf(breakpoint, debugging, muted), WhyNot(breakpoint, debugging, muted) ?? Said(breakpoint, debugging, muted)?.WithoutFullStop(), Words(breakpoint, debugging, muted, unrun));

    /// <summary>A C# line no code runs on, as its file's parse reads it, and the next line that may (from zero), null where
    /// none does to the file's end.</summary>
    public readonly record struct Unrun(int? Next);

    /// <summary>A line breakpoint's line as its C# file's parse reads it: null where code may run there, the breakpoint is
    /// inside a lambda, or there is no parse (a file not C#).</summary>
    public static Unrun? UnrunAt(ParsedText? parsed, LineBreakpoint breakpoint) =>
        parsed is not null && breakpoint.Column is null && !RunningLines.Runs(parsed, breakpoint.Line) ? new Unrun(RunningLines.NextAfter(parsed, breakpoint.Line)) : null;

    /// <summary>What is said of a breakpoint set on a line no code runs on while nothing is debugged: where the debugger will
    /// move it; null for any other.</summary>
    public static Words? Moves(Breakpoint breakpoint, bool debugging, bool muted, Unrun? unrun) =>
        unrun is { } none && StateOf(breakpoint, debugging, muted) == "set"
            ? none.Next is int next
                ? DebuggingWords.BreakpointMovesTo(Named(breakpoint), LineNumber(next))
                : DebuggingWords.BreakpointMovesNowhere(Named(breakpoint), Captures(breakpoint))
            : null;

    /// <summary>A line's number (from zero) as a breakpoint's words write it, from one.</summary>
    private static Words LineNumber(int line) => Core.Words.Verbatim((line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>A breakpoint's kind as its words begin: a snapshot point, a breakpoint that stops, or a tracepoint.</summary>
    private static Words Named(Breakpoint breakpoint) =>
        (breakpoint as CodeBreakpoint)?.Snapshot is not null ? DebuggingWords.KindSnapshotPoint : breakpoint.Suspend ? DebuggingWords.KindBreakpoint : DebuggingWords.KindTracepoint;

    /// <summary>Whether a breakpoint captures its hits (a snapshot point) rather than stopping, as a select of its words reads it.</summary>
    private static string Captures(Breakpoint breakpoint) => (breakpoint as CodeBreakpoint)?.Snapshot is null ? "stops" : "captures";

    /// <summary>The debugger's own words of a breakpoint while it is on and not muted: why it is not bound, or what a hit came
    /// to (a condition it could not evaluate, a snapshot point's limit reached); null where it said nothing.</summary>
    public static Words? Said(Breakpoint breakpoint, bool debugging, bool muted) =>
        debugging && !muted && breakpoint.Enabled && breakpoint.Message is { IsEmpty: false } why ? why : null;

    /// <summary>What the hover says of a breakpoint, a line each: its kind and state (for one set on a line no code runs on,
    /// where it moves), the debugger's words of it (why it is not bound, or where it stops), then what it carries.</summary>
    public static IReadOnlyList<Words> Words(Breakpoint breakpoint, bool debugging, bool muted, Unrun? unrun = null)
    {
        SnapshotPoint? snapshot = (breakpoint as CodeBreakpoint)?.Snapshot;
        Words kind = breakpoint is MethodBreakpoint
            ? snapshot is not null ? DebuggingWords.KindMethodSnapshotPoint : breakpoint.Suspend ? DebuggingWords.KindMethodBreakpoint : DebuggingWords.KindMethodTracepoint
            : Named(breakpoint);
        string state = StateOf(breakpoint, debugging, muted);
        string captures = Captures(breakpoint);
        List<Words> words = [state switch
        {
            "off" => DebuggingWords.BreakpointOff(kind, captures),
            "muted" => DebuggingWords.BreakpointMuted(kind, captures),
            "set" when Moves(breakpoint, debugging, muted, unrun) is { } moves => moves,
            "set" => DebuggingWords.BreakpointSet(kind),
            "bound" => DebuggingWords.BreakpointBound(kind, captures),
            "pending" => DebuggingWords.BreakpointPending(kind),
            "not bound" => DebuggingWords.BreakpointNotBound(kind, captures),
            _ => DebuggingWords.BreakpointMoved(kind, LineNumber(breakpoint is LineBreakpoint { MovedBy: int by } line ? line.Line + by : 0), captures),
        }];
        if (Said(breakpoint, debugging, muted) is { } why)
        {
            words.Add(why.WithoutFullStop());
        }
        if (breakpoint.Condition is { } condition)
        {
            words.Add(DebuggingWords.BreakpointCondition(condition));
        }
        if (breakpoint.HitCondition is { } hits)
        {
            words.Add(DebuggingWords.BreakpointHitCount(hits));
        }
        if (snapshot is not null)
        {
            words.Add(snapshot.Expressions.Count > 0
                ? DebuggingWords.SnapshotCapturesWith(Core.Words.Verbatim(string.Join(", ", snapshot.Expressions)), snapshot.Takes)
                : DebuggingWords.SnapshotCaptures(snapshot.Takes));
        }
        if (breakpoint.LogMessage is { } message)
        {
            words.Add(DebuggingWords.BreakpointLogs(message));
        }
        else if (!breakpoint.Suspend && snapshot is null)
        {
            words.Add(DebuggingWords.BreakpointLogsReached);
        }
        if (breakpoint is CodeBreakpoint { WaitsFor: { } waited })
        {
            words.Add(DebuggingWords.BreakpointWaitsFor(waited.Location));
        }
        if (breakpoint is CodeBreakpoint { Temporary: true })
        {
            words.Add(DebuggingWords.BreakpointTemporary);
        }
        return words;
    }

    /// <summary>Why a breakpoint will not stop the program, as Problems lists it: the debugger's words, which say how to put it
    /// right; null for one that is bound or may yet bind.</summary>
    public static Words? Problem(Breakpoint breakpoint, bool debugging, bool muted) =>
        WhyNot(breakpoint, debugging, muted) is { } why ? DebuggingWords.BreakpointProblem(why) : null;

    /// <summary>Why the debugger refused a breakpoint, in its words or saying that it gave none; null for one it did not refuse.</summary>
    private static Words? WhyNot(Breakpoint breakpoint, bool debugging, bool muted) => StateOf(breakpoint, debugging, muted) == "not bound"
        ? breakpoint.Message is { IsEmpty: false } why ? why.WithoutFullStop() : DebuggingWords.DebuggerSaidNoWhy
        : null;
}
