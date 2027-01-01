namespace Passenger.Dap;

/// <summary>The requests the IDE and Passenger's debug adapter make of each other, by the protocol's names, each written once
/// for both ends, so a name one end misspells is a build error rather than a request the other never answers. Passenger's
/// own extend the protocol: <see cref="ResolveStackFrame"/>, <see cref="HotReloadState"/>, <see cref="ApplyChanges"/>,
/// <see cref="HotReloadRelease"/>, <see cref="Input"/>, <see cref="MarkObject"/>, <see cref="UnmarkObject"/>, <see cref="Record"/>,
/// <see cref="Timeline"/>, <see cref="Moment"/>, <see cref="Lines"/>, <see cref="BuiltTexts"/>, <see cref="WhenChanged"/>, <see cref="Calls"/>, <see cref="TimelineBins"/>, <see cref="Trend"/>, <see cref="Ahead"/> and
/// <see cref="JustMyCode"/>.</summary>
[IdentifierHome]
public static class DapCommands
{
    public const string Initialize = "initialize";
    public const string Launch = "launch";
    public const string Attach = "attach";
    public const string ConfigurationDone = "configurationDone";
    public const string SetBreakpoints = "setBreakpoints";
    public const string SetFunctionBreakpoints = "setFunctionBreakpoints";
    public const string SetExceptionBreakpoints = "setExceptionBreakpoints";
    public const string DataBreakpointInfo = "dataBreakpointInfo";
    public const string SetDataBreakpoints = "setDataBreakpoints";
    public const string Threads = "threads";
    public const string StackTrace = "stackTrace";
    public const string Scopes = "scopes";
    public const string Variables = "variables";
    public const string Evaluate = "evaluate";
    public const string ReadMemory = "readMemory";
    public const string ResolveMemory = "passenger/resolveMemory";
    public const string SetExpression = "setExpression";
    public const string GotoTargets = "gotoTargets";
    public const string Goto = "goto";
    public const string Continue = "continue";
    public const string Next = "next";
    public const string StepIn = "stepIn";
    public const string StepInTargets = "stepInTargets";
    public const string StepOut = "stepOut";
    public const string Pause = "pause";
    public const string Disconnect = "disconnect";
    public const string Terminate = "terminate";
    public const string ExceptionInfo = "exceptionInfo";

    /// <summary>A document's text the debugger holds (<see cref="SourceArguments"/>).</summary>
    public const string Source = "source";

    /// <summary>The adapter's request of the client: start the program in its terminal.</summary>
    public const string RunInTerminal = "runInTerminal";

    /// <summary>Passenger's own: a frame without source given its assembly's decompiled symbols.</summary>
    public const string ResolveStackFrame = "resolveStackFrame";

    /// <summary>Passenger's own: what the language's Edit and Continue needs of the program.</summary>
    public const string HotReloadState = "hotReloadState";

    /// <summary>Passenger's own: Hot Reload's updates applied to the program.</summary>
    public const string ApplyChanges = "applyChanges";

    /// <summary>Passenger's own: a program held for an update (<see cref="HotReloadState"/>'s hold) let go.</summary>
    public const string HotReloadRelease = "hotReloadRelease";

    /// <summary>Passenger's own: text for the program's standard input, or its input closed.</summary>
    public const string Input = "input";

    /// <summary>Passenger's own: an object marked, to be known again at every stop and named by its label.</summary>
    public const string MarkObject = "markObject";

    /// <summary>Passenger's own: a marked object let go of.</summary>
    public const string UnmarkObject = "unmarkObject";

    /// <summary>Passenger's own: the program's calls recorded from now on, or no longer (<see cref="RecordArguments"/>).</summary>
    public const string Record = "record";

    /// <summary>Passenger's own: Just My Code turned on or off for the session from now on (<see cref="JustMyCodeArguments"/>).</summary>
    public const string JustMyCode = "justMyCode";

    /// <summary>Passenger's own: the recording's moments on a thread (<see cref="TimelineResponse"/>).</summary>
    public const string Timeline = "timeline";

    /// <summary>Passenger's own: a recorded moment as a past stop, its frames and values (<see cref="SnapshotEvent"/>'s).</summary>
    public const string Moment = "moment";

    /// <summary>Passenger's own: the lines a recorded call came to (<see cref="LinesResponse"/>).</summary>
    public const string Lines = "lines";

    /// <summary>Passenger's own: what the program's symbols record of files' texts (<see cref="BuiltTextsResponse"/>).</summary>
    public const string BuiltTexts = "builtTexts";

    /// <summary>Passenger's own: where a value shown at a stop last changed (<see cref="WhenChangedResponse"/>).</summary>
    public const string WhenChanged = "whenChanged";

    /// <summary>Passenger's own: one method's recorded calls, a row each (<see cref="CallsResponse"/>).</summary>
    public const string Calls = "calls";

    /// <summary>Passenger's own: a run's moments counted by stretch, for its overview (<see cref="TimelineBinsResponse"/>).</summary>
    public const string TimelineBins = "timelineBins";

    /// <summary>Passenger's own: one numeric column of a method's calls along a run (<see cref="TrendResponse"/>).</summary>
    public const string Trend = "trend";

    /// <summary>Passenger's own: the code a stop's frame won't run and the values ahead, from its values (<see cref="AheadResponse"/>).</summary>
    public const string Ahead = "ahead";
}

/// <summary>The events Passenger's debug adapter tells the IDE, by the protocol's names, each written once for both ends.</summary>
[IdentifierHome]
public static class DapEvents
{
    public const string Initialized = "initialized";
    public const string Stopped = "stopped";
    public const string Breakpoint = "breakpoint";
    public const string Exited = "exited";
    public const string Terminated = "terminated";
    public const string Thread = "thread";
    public const string Module = "module";
    public const string Process = "process";
    public const string Output = "output";
    public const string Continued = "continued";

    /// <summary>Long work of the debugger's begins (<see cref="ProgressStartEvent"/>).</summary>
    public const string ProgressStart = "progressStart";

    /// <summary>Long work of the debugger's ends (<see cref="ProgressEndEvent"/>).</summary>
    public const string ProgressEnd = "progressEnd";

    /// <summary>Passenger's own: a snapshot point's capture (<see cref="SnapshotEvent"/>).</summary>
    public const string Snapshot = "snapshot";

    /// <summary>Passenger's own: what was to be done at the program's first call failed (<see cref="FirstCallFailedEvent"/>).</summary>
    public const string FirstCallFailed = "firstCallFailed";
}

/// <summary>Why the program stopped, the stopped event's reason, by the protocol's names: what the engine reports, what the
/// adapter passes on and what the IDE tells apart, each written once.</summary>
[IdentifierHome]
public static class StopReasons
{
    public const string Step = "step";
    public const string Breakpoint = "breakpoint";
    public const string Exception = "exception";
    public const string Pause = "pause";
    public const string Entry = "entry";
    public const string Goto = "goto";
    public const string FunctionBreakpoint = "function breakpoint";
    public const string DataBreakpoint = "data breakpoint";
    public const string InstructionBreakpoint = "instruction breakpoint";

    /// <summary>A reason the protocol has no name for.</summary>
    public const string Unknown = "unknown";
}

/// <summary>Why a breakpoint is not verified, its reason by the protocol's names: what the adapters say and the IDE tells
/// apart, each written once.</summary>
[IdentifierHome]
public static class BreakpointReasons
{
    /// <summary>One the debugger refused, and will not take as it is.</summary>
    public const string Failed = "failed";

    /// <summary>One that may yet bind.</summary>
    public const string Pending = "pending";
}

/// <summary>Where an evaluation is asked from, evaluate's context by the protocol's names: what the IDE asks with and the
/// adapter tells apart, each written once.</summary>
[IdentifierHome]
public static class EvaluateContexts
{
    /// <summary>A value the pointer rests on in the editor.</summary>
    public const string Hover = "hover";

    /// <summary>A value of the Variables view.</summary>
    public const string Variables = "variables";

    /// <summary>A watch's expression.</summary>
    public const string Watch = "watch";

    /// <summary>An expression the person or an agent runs as it is written, calls and all.</summary>
    public const string Repl = "repl";
}

/// <summary>What a breakpoint, thread or module event tells of its subject, its reason by the protocol's names: what the
/// adapters tell and the IDE reads, each written once.</summary>
[IdentifierHome]
public static class EventReasons
{
    /// <summary>A breakpoint bound, moved or given a message; a module's symbols loaded.</summary>
    public const string Changed = "changed";

    /// <summary>A module loaded.</summary>
    public const string New = "new";

    /// <summary>A module unloaded, or a temporary breakpoint went at its hit.</summary>
    public const string Removed = "removed";

    /// <summary>A thread started.</summary>
    public const string Started = "started";

    /// <summary>A thread ended.</summary>
    public const string Exited = "exited";
}

/// <summary>The rows Passenger's debug adapter adds to a frame's values and among a value's members, by their names, which
/// the IDE tells apart and an expression may name (<see cref="Exception"/>, <see cref="ReturnValue"/>): each written once
/// for both ends. A group row's is the English of the debugger's words for it (DebuggerWords.RawViewRow), which its row
/// says in the person's language.</summary>
[IdentifierHome]
public static class DapRows
{
    /// <summary>An EF Core query's SQL: a lazy row, read only as it is opened.</summary>
    public const string QuerySql = "SQL";

    /// <summary>A value's own members, beneath the rows its debugger view or enumeration shows in their place.</summary>
    public const string RawView = "Raw View";

    /// <summary>The static fields and properties of a value's type and the types it derives from.</summary>
    public const string StaticMembers = "Static members";

    /// <summary>What a sequence yields, enumerated in the program as the row is opened.</summary>
    public const string Results = "Results";

    /// <summary>The exception the thread stopped with, as its row and an expression name it.</summary>
    public const string Exception = "$exception";

    /// <summary>The value the last step's last call returned, as an expression names it; the calls before it are this name
    /// followed by their place from one, in the order they returned.</summary>
    public const string ReturnValue = "$ReturnValue";
}

/// <summary>A value's presentation hint kinds, by the protocol's names, each written once for both ends.</summary>
[IdentifierHome]
public static class PresentationHintKinds
{
    public const string Property = "property";
    public const string Method = "method";
    public const string Event = "event";
    public const string Class = "class";
    public const string Data = "data";

    /// <summary>A row the adapter adds of its own (Raw View, Static members, a node's children), no member of the value.</summary>
    public const string Virtual = "virtual";
}

/// <summary>A value's presentation hint visibility, by the protocol's names, each written once for both ends: whether code
/// outside the type declaring a member reads it.</summary>
[IdentifierHome]
public static class DapVisibilities
{
    public const string Public = "public";
    public const string Private = "private";
}

/// <summary>A value's presentation hint attributes, the protocol's and Passenger's own, each written once for both ends.</summary>
[IdentifierHome]
public static class DapAttributes
{
    /// <summary>The value is why its evaluation failed, shown as an error.</summary>
    public const string FailedEvaluation = "failedEvaluation";

    /// <summary>The value cannot be set: a copy the evaluation made, or a value the debugger holds no home for.</summary>
    public const string ReadOnly = "readOnly";

    /// <summary>A failed evaluation that timed out with every other thread held, which probably needs another thread to run:
    /// the person may run it again with every thread let go (evaluate's letThreadsRun).</summary>
    public const string NeedsThreads = "needsThreads";
}

/// <summary>A stack frame's presentation hints, by the protocol's names, written once for both ends.</summary>
[IdentifierHome]
public static class FrameHints
{
    /// <summary>A frame outside the user's code, shown dimmed.</summary>
    public const string Subtle = "subtle";
}

/// <summary>Where a launch's program reads and writes, a launch's console by the protocol's names, each written once for
/// both ends.</summary>
[IdentifierHome]
public static class ConsoleKinds
{
    /// <summary>The debug console, the program's output coming as output events.</summary>
    public const string InternalConsole = "internalConsole";

    /// <summary>A terminal of the client's own, asked for through runInTerminal.</summary>
    public const string IntegratedTerminal = "integratedTerminal";

    /// <summary>A terminal window of the system's, asked for through runInTerminal.</summary>
    public const string ExternalTerminal = "externalTerminal";
}

/// <summary>Where a runInTerminal request asks the client to start a program, by the protocol's names, written once for
/// both ends.</summary>
[IdentifierHome]
public static class RunInTerminalKinds
{
    public const string Integrated = "integrated";
    public const string External = "external";
}

/// <summary>When an exception stops the program, an exception option's and an exceptionInfo answer's break mode, by the
/// protocol's names: each written once for both ends.</summary>
[IdentifierHome]
public static class DapBreakModes
{
    public const string Never = "never";
    public const string Always = "always";
    public const string Unhandled = "unhandled";
    public const string UserUnhandled = "userUnhandled";
}

/// <summary>The exception filters Passenger's debug adapter offers, by their ids: what initialize's answer lists, what
/// setExceptionBreakpoints names and what the adapter reads back, each written once.</summary>
[IdentifierHome]
public static class DapExceptionFilters
{
    /// <summary>Every exception, handled or not, as it is thrown.</summary>
    public const string All = "all";

    /// <summary>An exception user code leaves unhandled.</summary>
    public const string UserUnhandled = "user-unhandled";
}

/// <summary>An output event's categories, by the protocol's names: what the adapter tells and the IDE sorts into its
/// console's streams, each written once.</summary>
[IdentifierHome]
public static class DapOutputCategories
{
    /// <summary>What the program writes to its standard output.</summary>
    public const string Stdout = "stdout";

    /// <summary>What the program writes to its standard error.</summary>
    public const string Stderr = "stderr";

    /// <summary>The debugger's own words: a logpoint's message, a breakpoint reached, why it could not do as asked.</summary>
    public const string Console = "console";

    /// <summary>Passenger's own: what the program logged for its debugger (Debug's and Trace's lines, Debugger.Log's
    /// messages), a line for each message, apart from what it writes to its console.</summary>
    public const string ProgramLog = "programLog";

    /// <summary>Data for the client to keep, never shown.</summary>
    public const string Telemetry = "telemetry";
}

/// <summary>The debug adapter's command line, as it reads it and as the IDE and the tests start it, each flag written once:
/// netcoredbg's, so a client written for that runs this.</summary>
[IdentifierHome]
public static class AdapterFlags
{
    /// <summary>The protocol spoken on standard input and output, the only one the adapter speaks.</summary>
    public const string Interpreter = "--interpreter=vscode";

    /// <summary>What every other interpreter flag begins with, refused.</summary>
    public const string AnyInterpreter = "--interpreter=";

    /// <summary>Followed by a file, which the engine's log is written to.</summary>
    public const string EngineLogging = "--engineLogging=";

    /// <summary>Followed by a folder, which keeps the symbols decompiled for assemblies that ship none.</summary>
    public const string SymbolCache = "--symbolCache=";

    /// <summary>The client is on another machine (the adapter in a container): the processes it tells of are not local.</summary>
    public const string Remote = "--remote";

    /// <summary>Followed by a pipe's name: no adapter, but one's stand-in in a terminal, for a program it starts there itself.</summary>
    public const string KeepTerminal = "--keepTerminal=";
}

/// <summary>Why lines of a recorded call aren't known (<see cref="LinesGap.Why"/>), written once for both ends.</summary>
[IdentifierHome]
public static class DapLineGaps
{
    /// <summary>The method read more in a second than a recording keeps whole.</summary>
    public const string TooOften = "tooOften";

    /// <summary>What it read was let go, to make room for newer.</summary>
    public const string LetGo = "letGo";

    /// <summary>What the code did hung on what isn't recorded, or an exception came.</summary>
    public const string Untold = "untold";
}

/// <summary>What a recorded moment is (<see cref="DapMoment.Kind"/>), written once for both ends.</summary>
[IdentifierHome]
public static class DapMomentKinds
{
    /// <summary>A call of the user's code entered, its arguments read.</summary>
    public const string Call = "call";

    /// <summary>A call returning to its caller, the value it returned read.</summary>
    public const string Return = "return";

    /// <summary>An exception thrown in the user's code, or reaching it from code that is not.</summary>
    public const string Thrown = "thrown";

    /// <summary>An exception caught in the user's code.</summary>
    public const string Caught = "caught";

    /// <summary>One of the person's breakpoints passed by: its condition false, its hit count not reached, a tracepoint's
    /// message logged, a snapshot taken.</summary>
    public const string Passed = "passed";
}

/// <summary>How a recorded call ended (<see cref="DapCall.Ended"/>), written once for both ends.</summary>
[IdentifierHome]
public static class DapCallEnds
{
    /// <summary>It returned, its return recorded.</summary>
    public const string Returned = "returned";

    /// <summary>An exception thrown inside it went out of it.</summary>
    public const string Threw = "threw";

    /// <summary>It runs still at the stop, the stopped thread inside it.</summary>
    public const string Running = "running";

    /// <summary>It ended with no end recorded (a method returning nothing, or one whose return the recording let go).</summary>
    public const string Unrecorded = "unrecorded";
}
