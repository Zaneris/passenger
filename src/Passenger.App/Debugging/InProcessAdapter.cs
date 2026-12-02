using System.Diagnostics;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>What a debug adapter inside the IDE shares (<see cref="WebAssemblyAdapter"/>, <see cref="Godot.GodotScriptAdapter"/>):
/// its connection to its session over an <see cref="InProcessEnd"/>, the capabilities both answer, the program it launched
/// and the input typed for it, the references a stop's values are read through until it goes on, a long run of values in
/// ranges, and its line breakpoints, asked for again and hit as every debugger's are (<see cref="BreakpointHits"/>).</summary>
public abstract class InProcessAdapter
{
    private readonly Dictionary<int, Func<Task<IReadOnlyList<DapVariable>>>> inside = [];

    /// <summary>The last reference given, never given again, so one of a stop gone names nothing.</summary>
    private int lastReference;

    protected InProcessAdapter(InProcessEnd end)
    {
        End = end;
        Connection = new DapConnection(end.AdapterInput, end.AdapterOutput, line => IdeLog.Write(IdeLog.Debugger, $"[{end.Name}] {line}")) { Name = end.Name };
    }

    protected InProcessEnd End { get; }

    protected DapConnection Connection { get; }

    /// <summary>The program this adapter launched, whose standard input takes what is typed in the session's console.</summary>
    protected Process? Launched { get; set; }

    /// <summary>Why the values of a stop are not read: the page, the game, went on from it.</summary>
    protected abstract Words StopGone { get; }

    /// <summary>Why nothing typed in the session's console reaches the program, where this adapter launched none.</summary>
    protected abstract Words NoInput { get; }

    /// <summary>Why what is typed no longer reaches the program this adapter launched: <paramref name="why"/>, the system's.</summary>
    protected abstract Words InputEnded(Words why);

    /// <summary>Starts answering its session.</summary>
    public void Start() => Connection.Start();

    /// <summary>What both answer the session's initialize with, data breakpoints refused saying <paramref name="noData"/>.</summary>
    protected static DapCapabilities Capabilities(Words noData) => new()
    {
        SupportsConfigurationDoneRequest = true,
        SupportsConditionalBreakpoints = true,
        SupportsHitConditionalBreakpoints = true,
        SupportsLogPoints = true,
        SupportsEvaluateForHovers = true,
        SupportsExceptionInfoRequest = true,
        SupportsDataBreakpoints = false,
        DataBreakpointsUnavailable = noData,
    };

    /// <summary>Text typed into the console of the program launched, for its standard input; its end closes that input.</summary>
    protected async Task<bool> InputAsync(InputArguments arguments)
    {
        if (Launched is not { } process)
        {
            throw new DapException(DapCommands.Input, NoInput);
        }
        try
        {
            if (arguments.Close == true)
            {
                process.StandardInput.Close();
            }
            else
            {
                await process.StandardInput.WriteAsync(arguments.Text);
                await process.StandardInput.FlushAsync();
            }
        }
        catch (Exception gone) when (gone is IOException or InvalidOperationException or ObjectDisposedException)
        {
            throw new DapException(DapCommands.Input, InputEnded(RefusedException.Of(gone)));
        }
        return true;
    }

    /// <summary>A reference to what a row holds, read as it is opened, until the stop is left.</summary>
    protected int Reference(Func<Task<IReadOnlyList<DapVariable>>> read)
    {
        int reference = ++lastReference;
        inside[reference] = read;
        return reference;
    }

    /// <summary>The rows of a run of <paramref name="count"/> values from <paramref name="first"/>: each value's own
    /// (<paramref name="row"/>), or, past <see cref="ValueRanges.Most"/>, ranges of them named by their first and last
    /// values' <paramref name="index"/>, each opening to its own as <see cref="ValueRanges"/> nests them.</summary>
    protected IReadOnlyList<DapVariable> InRanges(int first, int count, Func<int, string> index, Func<int, DapVariable> row) => count <= ValueRanges.Most
        ? [.. Enumerable.Range(first, count).Select(row)]
        : [.. ValueRanges.Of((ulong)first, (ulong)count).Select(range => new DapVariable
        {
            Name = ValueRanges.Name(index((int)range.First), index((int)(range.First + range.Count - 1))),
            PresentationHint = new DapPresentationHint(Kind: PresentationHintKinds.Virtual),
            VariablesReference = Reference(() => Task.FromResult(InRanges((int)range.First, (int)range.Count, index, row))),
        })];

    protected async Task<VariablesResponse> VariablesAsync(int reference) => inside.TryGetValue(reference, out Func<Task<IReadOnlyList<DapVariable>>>? read)
        ? new VariablesResponse(await read())
        : throw new DapException(DapCommands.Variables, StopGone);

    /// <summary>The stop is over, or another came: what was read of it goes.</summary>
    protected virtual void Left() => inside.Clear();

    /// <summary>A line for the session's console.</summary>
    protected void Say(string line) => Tell(DapEvents.Output, new OutputEvent($"{line}\n", DapOutputCategories.Console));

    /// <summary>A breakpoint's log message for the session's console, said as that breakpoint's.</summary>
    protected void SayLogged(string line, IHitBreakpoint by) =>
        Tell(DapEvents.Output, new OutputEvent($"{line}\n", DapOutputCategories.Console) { LoggedBy = by.Id });

    /// <summary>An event for the session, unless it has gone: the program's last output, or its end, may come as the adapter ends.</summary>
    protected void Tell(string eventName, object? body) => End.SendEvent(Connection, eventName, body);

    protected void Stopped(string reason, Words? text, IReadOnlyList<int>? hit, int thread, bool allThreads, Words? noSteps = null) => Tell(DapEvents.Stopped, new StoppedEvent
    {
        Reason = reason,
        TextWords = text,
        DescriptionWords = text,
        ThreadId = thread,
        AllThreadsStopped = allThreads,
        HitBreakpointIds = hit,
        NoSteps = noSteps,
    });

    /// <summary>A breakpoint refused as asked for, for a hit count the debugger cannot read or a log message it would misread,
    /// or as a snapshot point, which only Passenger's .NET debugger takes; null where it is taken.</summary>
    protected static DapBreakpoint? Refused(DapSourceBreakpoint breakpoint) =>
        (breakpoint.Snapshot == true ? Refusals.SnapshotsOfDotnet : BreakpointHits.Unreadable(breakpoint.HitCondition) ?? DisplayFormat.Misread(breakpoint.LogMessage)) is { } problem
        ? new DapBreakpoint { Verified = false, Reason = BreakpointReasons.Failed, MessageWords = problem, Line = breakpoint.Line }
        : null;

    /// <summary>What the session's breakpoints have come to between them: those hit, those temporary gone.</summary>
    protected SessionHits Hits { get; } = new();

    /// <summary>The session told that a temporary breakpoint went at the hit it took.</summary>
    protected void Removed(IHitBreakpoint breakpoint) =>
        Tell(DapEvents.Breakpoint, new BreakpointEvent { Reason = EventReasons.Removed, Breakpoint = new DapBreakpoint { Id = breakpoint.Id } });

    /// <summary>The session told of a breakpoint's message, written at a hit, at its line of <paramref name="path"/>.</summary>
    protected void Told(IHitBreakpoint breakpoint, string path, int line) => Tell(DapEvents.Breakpoint, new BreakpointEvent
    {
        Reason = EventReasons.Changed,
        Breakpoint = new DapBreakpoint { Id = breakpoint.Id, Verified = true, MessageWords = breakpoint.Message, Line = line, Source = new DapSource { Path = path, Name = Path.GetFileName(path) } },
    });

    /// <summary>A line breakpoint as its session asked for it, with its hits so far and the debugger's word on it.</summary>
    protected class AskedLine(int id, DapSourceBreakpoint request) : IHitBreakpoint
    {
        public int Id { get; } = id;

        public DapSourceBreakpoint Request { get; } = request;

        public string? Condition => Request.Condition;

        public string? HitCondition => Request.HitCondition;

        public string? LogMessage => Request.LogMessage;

        /// <summary>Whether a hit stops: as asked, else unless it logs, as the protocol has it.</summary>
        public bool Suspend => Request.Suspend ?? Request.LogMessage is null;

        public bool RunTo => Request.RunTo == true;

        public int? Key => Request.Key;

        public int? WaitFor => Request.WaitFor;

        public bool Temporary => Request.Temporary == true;

        public int HitCount { get; set; }

        public Words? Message { get; set; }
    }
}
