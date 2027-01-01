using System.Text.Json.Serialization;
using Passenger.Core;

namespace Passenger.Dap;

// The Debug Adapter Protocol, as much of it as Passenger's debugger speaks, in the protocol's own field
// names (serialized camelCase). Types the protocol names after things that are everywhere in .NET
// (Thread, StackFrame, Source, Module, Breakpoint) carry Dap in front. Lines and columns count from one,
// which the client asks for at initialize. A few fields are this debugger's own, and say so.

public sealed record InitializeArguments
{
    public string? ClientId { get; init; }
    public string? ClientName { get; init; }
    public string AdapterId { get; init; } = "coreclr";
    public string? Locale { get; init; }
    public bool? LinesStartAt1 { get; init; }
    public bool? ColumnsStartAt1 { get; init; }
    public string? PathFormat { get; init; }
    public bool? SupportsVariableType { get; init; }
    public bool? SupportsVariablePaging { get; init; }
    public bool? SupportsMemoryReferences { get; init; }
    public bool? SupportsRunInTerminalRequest { get; init; }

    /// <summary>Whether the client shows the debugger's long work (<see cref="ProgressStartEvent"/>).</summary>
    public bool? SupportsProgressReporting { get; init; }
}

public sealed record DapCapabilities
{
    public bool? SupportsConfigurationDoneRequest { get; init; }
    public bool? SupportsFunctionBreakpoints { get; init; }
    public bool? SupportsConditionalBreakpoints { get; init; }
    public bool? SupportsHitConditionalBreakpoints { get; init; }
    public bool? SupportsLogPoints { get; init; }
    public bool? SupportsEvaluateForHovers { get; init; }
    public bool? SupportsStepBack { get; init; }
    public bool? SupportsSetVariable { get; init; }
    public bool? SupportsSetExpression { get; init; }
    public bool? SupportsRestartFrame { get; init; }
    public bool? SupportsTerminateRequest { get; init; }
    public bool? SupportsExceptionInfoRequest { get; init; }
    public bool? SupportsExceptionFilterOptions { get; init; }
    public bool? SupportsExceptionOptions { get; init; }
    public bool? SupportsStepInTargetsRequest { get; init; }
    public bool? SupportsGotoTargetsRequest { get; init; }
    public bool? SupportsDataBreakpoints { get; init; }
    public bool? SupportsReadMemoryRequest { get; init; }

    /// <summary>Passenger's own: why the debugger can set no data breakpoint where it runs, when it cannot.</summary>
    public DapMessage? DataBreakpointsUnavailable { get; init; }

    /// <summary>Passenger's own: whether the debugger marks objects (<see cref="DapCommands.MarkObject"/>).</summary>
    public bool? SupportsMarkObject { get; init; }

    /// <summary>Passenger's own: whether the debugger forces a step or a continue (<see cref="StepInArguments.Force"/>),
    /// stepping without Just My Code and passing every breakpoint by but Run to Cursor's.</summary>
    public bool? SupportsForcedSteps { get; init; }
    public IReadOnlyList<DapExceptionFilter>? ExceptionBreakpointFilters { get; init; }
}

public sealed record DapExceptionFilter(string Filter, string Label, bool? Default = null, bool? SupportsCondition = null);

/// <summary>What a .NET adapter's session takes, launched or attached: Just My Code, how values are shown, which modules are
/// the user's code and where a library's symbols come from.</summary>
public abstract record SessionArguments
{
    public bool? JustMyCode { get; init; }

    /// <summary>Passenger's own: the symbol servers, by their addresses, a library with no symbols of its own has its PDB
    /// fetched from before it is decompiled; none where the person allows none.</summary>
    public IReadOnlyList<string>? SymbolServers { get; init; }

    /// <summary>Passenger's own: the program's code may be changed as it runs (Hot Reload, applyChanges): each of the user's
    /// modules gets Edit and Continue as it loads, the runtime told DOTNET_MODIFIABLE_ASSEMBLIES=debug at a launch, an
    /// attached program started held with it.</summary>
    public bool? HotReload { get; init; }

    /// <summary>Passenger's own: how the values of types that carry no debugger attributes of their own are shown.</summary>
    public IReadOnlyList<DapTypePresentation>? Presentations { get; init; }

    /// <summary>Passenger's own: the assemblies, by name, that Passenger carries into the program (its inspectors, its Hot
    /// Reload and test hooks), which the debugger never takes for the user's code, however they were built.</summary>
    public IReadOnlyList<string>? Carried { get; init; }

    /// <summary>Passenger's own: the folders whose source the user writes (the open folder and the projects lent beside it): a
    /// module whose symbols name a file under one of them is the user's code however it was built, a Release build's
    /// compiled unoptimized as it loads where the runtime still lets it be, so steps stop in it as in a Debug build.</summary>
    public IReadOnlyList<string>? Own { get; init; }

    /// <summary>Passenger's own: a module is the user's code only where its symbols name a file under <see cref="Own"/>,
    /// however it was built, as in a program that runs its own code unoptimized (an engine's editor or player).</summary>
    public bool? OwnAlone { get; init; }

    /// <summary>Passenger's own: folders under <see cref="Own"/> whose files are not the user's (a game engine's cache, where
    /// its build writes the code it generates); with <see cref="OwnAlone"/>, a method its symbols place only in files that are
    /// not the user's is not the user's code either.</summary>
    public IReadOnlyList<string>? OwnApart { get; init; }

    /// <summary>Passenger's own: what the debugger evaluates once, unseen, as the program first calls a method it runs
    /// before any code of the program's own (a Godot game's, whose engine runs no startup hook), the program going on once
    /// it has.</summary>
    public DapFirstCall? FirstCall { get; init; }

    /// <summary>Passenger's own: what the console says to do where the user's code was compiled optimized before the
    /// debugger came, in place of the debugger's own advice (how the program's host compiles it for debugging).</summary>
    public string? OptimizedAdvice { get; init; }

    /// <summary>Passenger's own: the folder the program's builds name relative paths from (an engine's editor compiling its
    /// project's code there): a module loaded from memory finds its symbols at a relative path its image names under it, and a
    /// document its symbols name relative is that folder's file.</summary>
    public string? PathsFrom { get; init; }
}

/// <summary>Passenger's own: the C# <see cref="Expression"/> the debugger evaluates in the frame of the first call of
/// <see cref="Type"/>'s <see cref="Method"/> (the type's full name), declared in the assembly <see cref="Assembly"/>, where
/// the program runs on one of the .NET majors <see cref="Runtimes"/> names.</summary>
public sealed record DapFirstCall(string Assembly, string Type, string Method, string Expression, IReadOnlyList<int> Runtimes);

/// <summary>The launch configuration a .NET adapter takes: a program (an apphost or a .dll, which runs
/// under <c>dotnet</c>), its arguments, folder and environment.</summary>
public sealed record LaunchArguments : SessionArguments
{
    public string? Program { get; init; }
    public IReadOnlyList<string>? Args { get; init; }
    public string? Cwd { get; init; }
    public IReadOnlyDictionary<string, string>? Env { get; init; }
    public bool? StopAtEntry { get; init; }

    /// <summary>Where the program reads and writes (<see cref="ConsoleKinds"/>), the debug console where none is given.</summary>
    [IdentifierOf(typeof(ConsoleKinds))]
    public string? Console { get; init; }

    /// <summary>Passenger's own: no one is to see the program's windows (an agent's Godot game, drawn for its frames, or a
    /// desktop app a Passenger nobody sees runs): on Windows it runs on a desktop of its own, which nobody switches to.</summary>
    public bool? Unseen { get; init; }

    /// <summary>Passenger's own: the program is a native one that loads .NET Framework 4 itself, as its header doesn't say
    /// (IIS Express): it starts under that runtime's debugger, which has hold of it before its first managed code.</summary>
    public bool? HostsNetFramework { get; init; }
}

/// <summary>The attach configuration a .NET adapter takes: a running process, or an app on a device reached through
/// Passenger's relay.</summary>
public sealed record AttachArguments : SessionArguments
{
    public int? ProcessId { get; init; }

    /// <summary>Passenger's own: the name of the region the program's recorder was started with (step back debugging),
    /// made by what started it before it did.</summary>
    public string? Recorder { get; init; }

    /// <summary>Passenger's own: an app on a device or simulator, reached through Passenger's relay inside it at this
    /// host:port, in place of <see cref="ProcessId"/>.</summary>
    public string? Relay { get; init; }

    /// <summary>Passenger's own: the host's folder of the assemblies (and their PDBs) the app on the device loads.</summary>
    public string? RelayModules { get; init; }

    /// <summary>Passenger's own: the token the relay at <see cref="Relay"/> takes a client by, which the app's environment
    /// gave it.</summary>
    public string? RelayToken { get; init; }
}

/// <summary>Passenger's own: how the debugger shows the values of a type (<see cref="Type"/>, its full name, declared in
/// <see cref="Assembly"/>) and of the types deriving from it that carry no [DebuggerDisplay] of their own, as a client
/// that knows a library tells it. Its value is <see cref="Value"/>, a [DebuggerDisplay] format on it. A value with
/// <see cref="Rows"/> opens to the members the types deriving from it declare, those carrying the attribute
/// <see cref="First"/> names first, then its rows (or its rows first, <see cref="PublicDeriving"/>), its type's own
/// members and its bases' under Raw View; one without opens to its members.</summary>
public sealed record DapTypePresentation
{
    public required string Type { get; init; }

    /// <summary>The name of the assembly that declares the type.</summary>
    public required string Assembly { get; init; }

    public string? Value { get; init; }

    /// <summary>The rows it opens to after its deriving types' members, each a name and an expression on the value.</summary>
    public IReadOnlyList<DapPresentedRow>? Rows { get; init; }

    /// <summary>The full name of an attribute whose members are listed first.</summary>
    public string? First { get; init; }

    /// <summary>Whether it opens to its rows first, then the public members of every type deriving from it, wherever that is
    /// declared, rather than to the program's own deriving types' members, then its rows.</summary>
    public bool? PublicDeriving { get; init; }
}

/// <summary>A row a <see cref="DapTypePresentation"/> opens its value to: its name and the C# on the value it shows.</summary>
public sealed record DapPresentedRow(string Name, string Expression);

public sealed record DapSource
{
    public string? Name { get; init; }
    public string? Path { get; init; }

    /// <summary>Where the debugger gives the document's text itself (<see cref="DapCommands.Source"/>): its symbols carry it,
    /// as a decompile's always do; 0 or none where they do not.</summary>
    public int? SourceReference { get; init; }

    /// <summary>The document's text's hash as its symbols record it, which tells one version of a library's file from another.</summary>
    public IReadOnlyList<DapChecksum>? Checksums { get; init; }

    /// <summary>Passenger's own: the address the library's Source Link maps the document to, where its symbols have one.</summary>
    public string? SourceLink { get; init; }

    /// <summary>Passenger's own: the name of the assembly whose code the document is, where the debugger gives its text or
    /// its Source Link.</summary>
    public string? Assembly { get; init; }

    /// <summary>Passenger's own, of a file breakpoints are set in: the document the debugger decompiles of the same type
    /// (<see cref="DecompiledDocuments"/>), where the file is another program's decompile of it, <see cref="Text"/> its text, by
    /// which a line of it is found in the debugger's.</summary>
    public string? Decompiled { get; init; }

    /// <summary>Passenger's own: the file's text, beside <see cref="Decompiled"/>.</summary>
    public string? Text { get; init; }
}

/// <summary>A document's hash, by the protocol's name of its algorithm (SHA256, SHA1, MD5) and in hex.</summary>
public sealed record DapChecksum(string Algorithm, string Checksum);

/// <summary>A document's text the debugger holds, by the reference a frame's source gave (<see cref="DapSource.SourceReference"/>).</summary>
public sealed record SourceArguments(int SourceReference, DapSource? Source = null);

public sealed record SourceResponse(string Content, string? MimeType = null);

/// <summary>A line breakpoint as asked for. <c>Suspend</c> is Passenger's own: whether a hit stops the program, so a
/// breakpoint can log and stop, or neither stop nor log a message of its own ("Breakpoint reached"); without it,
/// a log message alone means no stop, as the protocol has it. <c>RunTo</c> is Passenger's own too: Run to Cursor's line,
/// whose next hit stops whatever the condition, hit count and Suspend say, tried as the breakpoint's own hit all the same.
/// So are <c>Key</c>, <c>WaitFor</c>, <c>Temporary</c>, <c>Snapshot</c>, <c>Captures</c> and <c>CaptureLimit</c>
/// (<see cref="IHitBreakpoint"/>).</summary>
public sealed record DapSourceBreakpoint(int Line, int? Column = null, string? Condition = null, string? HitCondition = null, string? LogMessage = null, bool? Suspend = null,
    bool? RunTo = null, int? Key = null, int? WaitFor = null, bool? Temporary = null, bool? Snapshot = null, string? Captures = null, int? CaptureLimit = null) : IAskedBreakpoint;

public sealed record SetBreakpointsArguments(DapSource Source, IReadOnlyList<DapSourceBreakpoint>? Breakpoints);

public sealed record SetBreakpointsResponse(IReadOnlyList<DapBreakpoint> Breakpoints);

public sealed record DapBreakpoint
{
    public int? Id { get; init; }
    public bool Verified { get; init; }

    /// <summary>Why it is not verified, or what the debugger says of it, in English: said from <see cref="MessageWords"/>
    /// where the debugger gave words, as written where a client's adapter gave a string.</summary>
    [JsonInclude]
    public string? Message { get => MessageWords?.Format ?? field; private init; }

    /// <summary>Passenger's own: <see cref="Message"/> as words, which the IDE says in the person's language.</summary>
    public DapMessage? MessageWords { get; init; }

    /// <summary>Why one is not verified: <see cref="BreakpointReasons.Failed"/> or <see cref="BreakpointReasons.Pending"/>.</summary>
    [IdentifierOf(typeof(BreakpointReasons))]
    public string? Reason { get; init; }
    public DapSource? Source { get; init; }
    public int? Line { get; init; }
    public int? Column { get; init; }
    public int? EndLine { get; init; }
    public int? EndColumn { get; init; }
    public int? Offset { get; init; }
}

/// <summary>A function breakpoint as asked for; <c>Suspend</c>, <c>Key</c>, <c>WaitFor</c>, <c>Temporary</c>,
/// <c>Snapshot</c>, <c>Captures</c> and <c>CaptureLimit</c> are Passenger's own, as a line breakpoint's are.</summary>
public sealed record DapFunctionBreakpoint(string Name, string? Condition = null, string? HitCondition = null, string? LogMessage = null, bool? Suspend = null,
    int? Key = null, int? WaitFor = null, bool? Temporary = null, bool? Snapshot = null, string? Captures = null, int? CaptureLimit = null);

public sealed record SetFunctionBreakpointsArguments(IReadOnlyList<DapFunctionBreakpoint>? Breakpoints);

/// <summary>Whether a data breakpoint can watch a member of a container (an object's field or property, an array's element)
/// by the container's variables reference and the member's name as the variables request named it.</summary>
public sealed record DataBreakpointInfoArguments(string Name, int? VariablesReference = null, int? FrameId = null);

/// <summary>Passenger's own request: the object an expression's value is in a frame, marked so that it is known again at every
/// stop and named by its label (<c>$1</c>) in any expression until it is unmarked or collected.</summary>
public sealed record MarkObjectArguments(string Expression, int? FrameId = null);

/// <summary>The label the object was marked with, the one it had where it was marked already.</summary>
public sealed record MarkObjectResponse(string Label);

/// <summary>Passenger's own request: a marked object let go of, its label named by no expression from then on.</summary>
public sealed record UnmarkObjectArguments(string Label);

public sealed record DataBreakpointInfoResponse
{
    /// <summary>What a data breakpoint on it would watch, or null when none can: <see cref="Description"/> says why.</summary>
    public string? DataId { get; init; }

    /// <summary>What it is, or why no data breakpoint can watch it, in English: said from <see cref="DescriptionWords"/>
    /// where the debugger gave words.</summary>
    [JsonInclude]
    public string Description { get => DescriptionWords?.Format ?? field; private init; } = string.Empty;

    /// <summary>Passenger's own: <see cref="Description"/> as words, which the IDE says in the person's language.</summary>
    public DapMessage? DescriptionWords { get; init; }

    /// <summary>read, write or readWrite: this debugger stops at a write alone.</summary>
    public IReadOnlyList<string>? AccessTypes { get; init; }

    /// <summary>Whether it could outlive the session: a member of one object never can.</summary>
    public bool? CanPersist { get; init; }
}

/// <summary>A data breakpoint as asked for: the data it watches (a dataBreakpointInfo's dataId), a condition and hit count, and,
/// Passenger's own as on a line breakpoint, a message to log and whether a hit stops the program.</summary>
public sealed record DapDataBreakpoint(string DataId, string? AccessType = null, string? Condition = null, string? HitCondition = null, string? LogMessage = null, bool? Suspend = null);

/// <summary>Every data breakpoint there is to be: those not named any more are let go.</summary>
public sealed record SetDataBreakpointsArguments(IReadOnlyList<DapDataBreakpoint>? Breakpoints);

/// <summary>What the debugger made of each data breakpoint, in the order asked.</summary>
public sealed record SetDataBreakpointsResponse(IReadOnlyList<DapBreakpoint> Breakpoints);

/// <summary>The exception breakpoints: filters, filters with a condition (a list of types, ! before it for every type
/// but those), and exception options, one for each CLR exception breakpoint. A client that sends exception options,
/// even none, has an unhandled exception stop only where one of them says so; without, every unhandled exception
/// stops.</summary>
public sealed record SetExceptionBreakpointsArguments(
    IReadOnlyList<string>? Filters, IReadOnlyList<DapExceptionFilterOptions>? FilterOptions = null, IReadOnlyList<DapExceptionOptions>? ExceptionOptions = null);

public sealed record DapExceptionFilterOptions(string FilterId, string? Condition = null) : IAskedBreakpoint
{
    /// <summary>Passenger's own: a hit count, a message logged at each hit, and whether a hit stops, as a line breakpoint has.</summary>
    public string? HitCondition { get; init; }

    public string? LogMessage { get; init; }

    public bool? Suspend { get; init; }
}

/// <summary>Exceptions by their path ("CLR", then the types' full names; "CLR" alone is every exception) and when to
/// stop (a <see cref="DapBreakModes"/>). The rest is Passenger's own: scenarios in place of the break mode,
/// and a condition, hit count and log message as a line breakpoint has.</summary>
public sealed record DapExceptionOptions(IReadOnlyList<DapExceptionPathSegment>? Path, [IdentifierOf(typeof(DapBreakModes))] string BreakMode)
{
    /// <summary>Where the exception was thrown and where it is handled, by <see cref="ExceptionScenarioNames"/>.</summary>
    public IReadOnlyList<string>? Scenarios { get; init; }

    public string? Condition { get; init; }
    public string? HitCondition { get; init; }
    public string? LogMessage { get; init; }

    /// <summary>Whether a hit stops the program, as a line breakpoint's <c>suspend</c>.</summary>
    public bool? Suspend { get; init; }
}

public sealed record DapExceptionPathSegment(IReadOnlyList<string> Names, bool? Negate = null);

/// <summary>What the debugger made of each filter, filter option and exception option, in that order.</summary>
public sealed record SetExceptionBreakpointsResponse(IReadOnlyList<DapBreakpoint>? Breakpoints = null);

/// <summary>When a CLR exception breakpoint stops: where the exception was thrown (the user's code or code outside it)
/// and where it is handled (the user's code, code outside it, or nowhere). A breakpoint stops when one of each
/// holds.</summary>
[Flags]
public enum ExceptionScenarios
{
    None = 0,
    ThrownInUserCode = 1,
    ThrownInExternalCode = 2,
    HandledInUserCode = 4,
    HandledInExternalCode = 8,
    Unhandled = 16,
    Thrown = ThrownInUserCode | ThrownInExternalCode,
    All = Thrown | HandledInUserCode | HandledInExternalCode | Unhandled,
}

/// <summary>The scenarios as the protocol and an agent name them.</summary>
public static class ExceptionScenarioNames
{
    private static readonly (ExceptionScenarios Scenario, string Name)[] Names =
    [
        (ExceptionScenarios.ThrownInUserCode, "thrownInUserCode"),
        (ExceptionScenarios.ThrownInExternalCode, "thrownInExternalCode"),
        (ExceptionScenarios.HandledInUserCode, "handledInUserCode"),
        (ExceptionScenarios.HandledInExternalCode, "handledInExternalCode"),
        (ExceptionScenarios.Unhandled, "unhandled"),
    ];

    public static IReadOnlyList<string> All { get; } = [.. Names.Select(n => n.Name)];

    public static IReadOnlyList<string> Of(ExceptionScenarios scenarios) => [.. Names.Where(n => scenarios.HasFlag(n.Scenario)).Select(n => n.Name)];

    /// <summary>The scenarios named, or the name that is none of them.</summary>
    public static ExceptionScenarios Parse(IEnumerable<string> names)
    {
        ExceptionScenarios scenarios = ExceptionScenarios.None;
        foreach (string name in names)
        {
            scenarios |= Names.FirstOrDefault(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase)) is { Name: not null } known
                ? known.Scenario
                : throw new ArgumentException($"No exception scenario '{name}': they are {string.Join(", ", All)}");
        }
        return scenarios;
    }

    /// <summary>A break mode's scenarios: always is every one, userUnhandled those handled outside the user's code or
    /// not at all, unhandled only the last.</summary>
    public static ExceptionScenarios OfBreakMode([IdentifierOf(typeof(DapBreakModes))] string breakMode) => breakMode switch
    {
        DapBreakModes.Always => ExceptionScenarios.All,
        DapBreakModes.UserUnhandled => ExceptionScenarios.Thrown | ExceptionScenarios.HandledInExternalCode | ExceptionScenarios.Unhandled,
        DapBreakModes.Unhandled => ExceptionScenarios.Thrown | ExceptionScenarios.Unhandled,
        DapBreakModes.Never => ExceptionScenarios.None,
        _ => throw new ArgumentException($"No exception break mode '{breakMode}': it is {DapBreakModes.Never}, {DapBreakModes.Always}, {DapBreakModes.Unhandled} or {DapBreakModes.UserUnhandled}"),
    };
}

public sealed record ThreadsResponse(IReadOnlyList<DapThread> Threads);

public sealed record DapThread(int Id, string Name)
{
    /// <summary>Passenger's own: the name a debugger gave a thread the program named nothing (its main thread), in words the
    /// IDE says in the person's language, <see cref="Name"/> their English; null for a name the program gave.</summary>
    public DapMessage? NameWords { get; init; }

    /// <summary>A thread a debugger names in words of its own, its name their English.</summary>
    public static DapThread Named(int id, Words name) => new(id, name.English) { NameWords = name };

    /// <summary>Passenger's own: true for the thread that runs Main (the first the runtime told of, or on a launch on Windows
    /// the one the program was started on), whatever the program named it; a desktop app's UI thread.</summary>
    public bool? IsMain { get; init; }
}

public sealed record StackTraceArguments(int ThreadId, int? StartFrame = null, int? Levels = null);

public sealed record StackTraceResponse(IReadOnlyList<DapStackFrame> StackFrames, int? TotalFrames = null);

public record DapStackFrame
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;

    /// <summary>Passenger's own: its method in words the IDE says in the person's language, where they say more than its code
    /// as written (a program's top-level statements), its module left out; <see cref="Name"/> holds their English.</summary>
    public DapMessage? NameWords { get; init; }

    /// <summary>Passenger's own: its method as a list of frames names it, by its type and name, without its namespace or
    /// parameters ("OrderBook.TotalOn"); null where the debugger gives none.</summary>
    public DapMessage? ShortName { get; init; }

    public DapSource? Source { get; init; }
    public int Line { get; init; }
    public int Column { get; init; }
    public int? EndLine { get; init; }
    public int? EndColumn { get; init; }

    /// <summary>Passenger's own: the stretches of its source's lines its method's code reaches, in order, any other method's
    /// within them left out; null where the debugger does not say.</summary>
    public IReadOnlyList<DapLines>? MethodLines { get; init; }

    /// <summary><see cref="FrameHints.Subtle"/> for a frame outside the user's code.</summary>
    [IdentifierOf(typeof(FrameHints))]
    public string? PresentationHint { get; init; }

    /// <summary>This debugger's own: false for a frame with no source yet, which resolveStackFrame
    /// decompiles; <see cref="DecompiledSourceInfo"/> says what it would decompile.</summary>
    public bool? IsResolved { get; init; }

    public DapDecompiledSource? DecompiledSourceInfo { get; init; }
}

public sealed record DapDecompiledSource(string TypeFullName, DapAssembly Assembly, string CallingUserCodeAssemblyPath);

public sealed record DapAssembly(string AssemblyPath, Guid Mvid);

/// <summary>This debugger's own request: a frame's source decompiled, for a frame without one.</summary>
public sealed record ResolveStackFrameArguments(int StackFrameId);

public sealed record ResolveStackFrameResponse(DapStackFrame StackFrame);

public sealed record ScopesArguments(int FrameId);

public sealed record ScopesResponse(IReadOnlyList<DapScope> Scopes);

public sealed record DapScope(string Name, int VariablesReference, bool Expensive);

public sealed record VariablesArguments(int VariablesReference);

public sealed record VariablesResponse(IReadOnlyList<DapVariable> Variables);

public sealed record ReadMemoryArguments(string MemoryReference, int Count, long? Offset = null);

public sealed record ReadMemoryResponse(string Address, byte[] Data, int? UnreadableBytes = null, int PointerSize = 8, bool LittleEndian = true);

public sealed record ResolveMemoryArguments(string Expression, int FrameId);

public sealed record ResolveMemoryResponse(string Address);

public sealed record DapVariable
{
    public string? MemoryReference { get; init; }

    /// <summary>The row's name, in English where the debugger names it in words of its own: said from <see cref="NameWords"/>.</summary>
    public string Name { get => NameWords?.Format ?? field; init; } = string.Empty;

    /// <summary>Passenger's own: the debugger's words in the name's place (what a call returned), which the IDE says in the
    /// person's language; null for a name the program's code gives.</summary>
    public DapMessage? NameWords { get; init; }

    /// <summary>The value as the debugger shows it, or, where it could not be read (<see cref="DapAttributes.FailedEvaluation"/>),
    /// why, in English: said from <see cref="ValueWords"/> where the debugger gave words.</summary>
    public string Value { get => ValueWords?.Format ?? field; init; } = string.Empty;

    /// <summary>Passenger's own: the debugger's words in the value's place (why it could not be read, a group row's count), which
    /// the IDE says in the person's language; null for a value read, which is the program's.</summary>
    public DapMessage? ValueWords { get; init; }
    [JsonConverter(typeof(SharedNames))]
    public string? Type { get; init; }
    public string? EvaluateName { get; init; }
    public int VariablesReference { get; init; }
    public DapPresentationHint? PresentationHint { get; init; }

    /// <summary>Passenger's own: why the debugger cannot set this value (a frame's local Godot's debugger sets none of), where
    /// it cannot though an expression reaches it, in words.</summary>
    public DapMessage? Unsettable { get; init; }

    /// <summary>Passenger's own: the label of the marked object this value is (<c>$1</c>); null for any other.</summary>
    public string? Mark { get; init; }
}

/// <summary>How a variable shows: its kind (<see cref="PresentationHintKinds"/>: a member's, a field's or a property's), its
/// attributes (<see cref="DapAttributes"/>), a member's visibility (<see cref="DapVisibilities"/>), and whether it is lazy,
/// its value read only as it is opened (its reference then names one variable, the value in its place).</summary>
public sealed record DapPresentationHint(
    [IdentifierOf(typeof(PresentationHintKinds))][property: IdentifierOf(typeof(PresentationHintKinds))] string? Kind = null,
    IReadOnlyList<string>? Attributes = null,
    [IdentifierOf(typeof(DapVisibilities))][property: IdentifierOf(typeof(DapVisibilities))] string? Visibility = null, bool? Lazy = null)
{
    /// <summary>Whether it carries an attribute.</summary>
    public bool Has([IdentifierOf(typeof(DapAttributes))] string attribute) => Attributes?.Contains(attribute) == true;
}

/// <summary>An evaluation; Passenger's own <paramref name="LetThreadsRun"/> runs it with every thread of the program let go,
/// which the person asks for where one with the others held did not end (<see cref="DapAttributes.NeedsThreads"/>).</summary>
public sealed record EvaluateArguments(string Expression, int? FrameId = null,
    [IdentifierOf(typeof(EvaluateContexts))][property: IdentifierOf(typeof(EvaluateContexts))] string? Context = null, bool? LetThreadsRun = null);

public sealed record EvaluateResponse
{
    public string? MemoryReference { get; init; }

    /// <summary>The value as the debugger shows it, or, where the evaluation failed (<see cref="DapAttributes.FailedEvaluation"/>),
    /// why, in English: said from <see cref="ResultWords"/> where the debugger gave words.</summary>
    public string Result { get => ResultWords?.Format ?? field; init; } = string.Empty;

    /// <summary>Passenger's own: why the evaluation failed, as words the IDE says in the person's language; null for a value,
    /// which is the program's.</summary>
    public DapMessage? ResultWords { get; init; }
    public string? Type { get; init; }
    public int VariablesReference { get; init; }
    public DapPresentationHint? PresentationHint { get; init; }

    /// <summary>Passenger's own: what other threads met and passed over while an evaluation ran with every thread let go
    /// (a breakpoint, an exception), said in words; null where they met none.</summary>
    public DapMessage? PassedOver { get; init; }

    /// <summary>Passenger's own: why implicit evaluation stays off once an evaluation with every thread let go has ended, in
    /// words; null where it is on, or the others were held.</summary>
    public DapMessage? ImplicitOff { get; init; }

    /// <summary>Passenger's own: the label of the marked object the value is; null for any other.</summary>
    public string? Mark { get; init; }
}

/// <summary>Where a paused thread could go on from in a source at a line (Set Next Statement's question): Passenger's own
/// <paramref name="ThreadId"/>, by default the thread stopped last.</summary>
public sealed record GotoTargetsArguments(DapSource Source, int Line, int? Column = null, int? ThreadId = null);

public sealed record GotoTarget(int Id, string Label, int Line, int? Column = null);

public sealed record GotoTargetsResponse
{
    public IReadOnlyList<GotoTarget> Targets { get; init; } = [];
}

/// <summary>Set Next Statement: the thread goes on from a target gotoTargets gave.</summary>
public sealed record GotoArguments(int ThreadId, int TargetId);

/// <summary>Assign a value to what an expression names in a frame (a local, a member, an element): Set Value.</summary>
public sealed record SetExpressionArguments(string Expression, string Value, int? FrameId = null);

public sealed record SetExpressionResponse
{
    public string Value { get; init; } = string.Empty;
    public string? Type { get; init; }
    public int VariablesReference { get; init; }
}

public sealed record ThreadArguments(int ThreadId);

/// <summary>Step Into: the thread, and the call to step straight into (a target stepInTargets gave), Smart Step Into's;
/// <paramref name="Force"/> is Passenger's own, Force Step Into's (<see cref="DapCapabilities.SupportsForcedSteps"/>).</summary>
public sealed record StepInArguments(int ThreadId, int? TargetId = null, bool? Force = null);

/// <summary>Step Over and Continue: the thread, and Passenger's own <paramref name="Force"/>, Force Step Over's and Force
/// Run to Cursor's (<see cref="DapCapabilities.SupportsForcedSteps"/>).</summary>
public sealed record GoingArguments(int ThreadId, bool? Force = null);

/// <summary>The calls a frame's statement can step into, in the order they run (Smart Step Into's question), its source read
/// as its project compiles it: with these preprocessor symbols, at this C# version ("12.0", "preview"); with neither, with
/// no symbols at the newest C# the parser reads.</summary>
public sealed record StepInTargetsArguments(int FrameId, IReadOnlyList<string>? PreprocessorSymbols = null, string? LanguageVersion = null);

public sealed record StepInTargetsResponse
{
    public IReadOnlyList<StepInTarget> Targets { get; init; } = [];
}

/// <summary>A call a step can go straight into: its label, and where it is written, when the debugger can say.</summary>
public sealed record StepInTarget
{
    public int Id { get; init; }
    public string Label { get; init; } = string.Empty;
    public int? Line { get; init; }
    public int? Column { get; init; }
    public int? EndLine { get; init; }
    public int? EndColumn { get; init; }
}

public sealed record ContinueResponse(bool? AllThreadsContinued = null);

/// <summary>A disconnect; Passenger's own <paramref name="LetGoWithin"/> is how long, in milliseconds, the client waits
/// for a program let go (not terminated) to be run off its stop and detached, which the adapter keeps its let-go
/// within.</summary>
public sealed record DisconnectArguments(bool? Restart = null, bool? TerminateDebuggee = null, int? LetGoWithin = null);

/// <summary>Asks the program to end by itself, as Ctrl+C in its console does, let run on from any stop and stopped by nothing
/// from then on. Passenger's own <paramref name="AskedByClient"/>: only let run so, as the client, which started it, asks it
/// itself.</summary>
public sealed record TerminateArguments(bool? Restart = null, bool? AskedByClient = null);

/// <summary>Whether the program was asked to end and runs on to it; Passenger's own, false where nothing in it was there to
/// hear it, or the session did not launch it: only a disconnect ends it then.</summary>
public sealed record TerminateResponse(bool Asked);

public sealed record ExceptionInfoResponse
{
    public string ExceptionId { get; init; } = string.Empty;

    /// <summary>The exception as the debugger describes it, in English: said from <see cref="DescriptionWords"/> where the
    /// debugger gave words, as written where it gave the runtime's or a game's own.</summary>
    public string? Description { get => DescriptionWords?.Format ?? field; init; }

    /// <summary>Passenger's own: <see cref="Description"/> as words, which the IDE says in the person's language, the
    /// program's names and message in them as written.</summary>
    public DapMessage? DescriptionWords { get; init; }

    /// <summary>When the exception stopped the program, by <see cref="DapBreakModes"/>.</summary>
    [IdentifierOf(typeof(DapBreakModes))]
    public string BreakMode { get; init; } = DapBreakModes.Unhandled;

    /// <summary>Passenger's own: where the exception is caught, for one that stopped the program as its handler was found;
    /// null where nothing catches it, or the debugger cannot say.</summary>
    public DapExceptionCatch? CaughtIn { get; init; }

    /// <summary>The exception's HRESULT.</summary>
    public int? Code { get; init; }

    public DapExceptionDetails? Details { get; init; }
}

/// <summary>Passenger's own: the handler that catches an exception, its method as a sentence names it ("Bank.Close"), and the
/// catch's file and line, from 1, where the debugger can place it.</summary>
public sealed record DapExceptionCatch(string Method, string? Path = null, int? Line = null)
{
    /// <summary>Its method in words the IDE says in the person's language, where they say more than its code as written (a
    /// program's top-level statements); <see cref="Method"/> holds their English.</summary>
    public DapMessage? MethodWords { get; init; }
}

public sealed record DapExceptionDetails
{
    public string? Message { get; init; }
    public string? TypeName { get; init; }
    public string? FullTypeName { get; init; }
    public string? EvaluateName { get; init; }
    public string? StackTrace { get; init; }
    public IReadOnlyList<DapExceptionDetails>? InnerException { get; init; }
    public string? FormattedDescription { get; init; }
    public int? HResult { get; init; }
    public string? Source { get; init; }
}

/// <summary>The adapter's request to the client, to start the program in a terminal.</summary>
public sealed record RunInTerminalArguments([IdentifierOf(typeof(RunInTerminalKinds))][property: IdentifierOf(typeof(RunInTerminalKinds))] string Kind, string Title, string? Cwd, IReadOnlyList<string> Args, IReadOnlyDictionary<string, string>? Env);

public sealed record RunInTerminalResponse(int? ProcessId = null, int? ShellProcessId = null);

/// <summary>This debugger's own request: text for the launched program's standard input, and whether
/// its input then ends.</summary>
public sealed record InputArguments(string Text, bool? Close = null);

/// <summary>An empty body: requests with no arguments, responses with nothing to say.</summary>
public sealed record DapEmpty;

// Events

public sealed record StoppedEvent
{
    /// <summary>step, breakpoint, exception, pause, entry, goto, function breakpoint, data breakpoint.</summary>
    public string Reason { get; init; } = StopReasons.Unknown;

    /// <summary>The stop as the debugger describes it, in English: said from <see cref="DescriptionWords"/> where the
    /// debugger gave words, as written where it gave a page's or a game's own.</summary>
    public string? Description { get => DescriptionWords?.Format ?? field; init; }

    /// <summary>Passenger's own: <see cref="Description"/> as words, which the IDE says in the person's language.</summary>
    public DapMessage? DescriptionWords { get; init; }

    /// <summary>More on the stop, in English: at a data breakpoint, the value it watches before and after the write; at a
    /// stop made of an event the debugger failed to handle, why. Said from <see cref="TextWords"/> where the debugger gave
    /// words, as written where it gave a page's or a game's own.</summary>
    public string? Text { get => TextWords?.Format ?? field; init; }

    /// <summary>Passenger's own: <see cref="Text"/> as words, which the IDE says in the person's language, the program's
    /// values in them as written.</summary>
    public DapMessage? TextWords { get; init; }
    public int? ThreadId { get; init; }
    public bool? AllThreadsStopped { get; init; }
    public IReadOnlyList<int>? HitBreakpointIds { get; init; }

    /// <summary>This debugger's own: where it stopped, so the client need not ask before showing it.</summary>
    public DapSource? Source { get; init; }

    /// <summary>This debugger's own: why no step goes on from this stop (a Godot script error, which only a continue leaves),
    /// in words.</summary>
    public DapMessage? NoSteps { get; init; }

    public int? Line { get; init; }
    public int? Column { get; init; }

    /// <summary>This debugger's own: how long the program ran of its own since it was last set going (its start, a continue,
    /// a step), the time the debugger held it meanwhile left out; null where the debugger did not time its holds.</summary>
    public double? RanMilliseconds { get; init; }

    /// <summary>This debugger's own: how long the debugger held the program meanwhile, beside <see cref="RanMilliseconds"/>.</summary>
    public double? HeldMilliseconds { get; init; }
}

public sealed record ExitedEvent(int ExitCode);

/// <summary>The debugging ended; this debugger's own <paramref name="Failure"/> says why, in words, where nothing the client
/// did and no end of the program did it (the runtime's debugging of the program failed).</summary>
public sealed record TerminatedEvent(bool? Restart = null, DapMessage? Failure = null);

/// <summary>A launch's <see cref="DapFirstCall"/> did not take, for why; the program runs on without it.</summary>
public sealed record FirstCallFailedEvent(DapMessage Why);

/// <summary>The program went on from a stop that no continue or step of the client's left.</summary>
public sealed record ContinuedEvent(int ThreadId, bool? AllThreadsContinued = null);

/// <summary>A thread started or exited.</summary>
public sealed record ThreadEvent([IdentifierOf(typeof(EventReasons))][property: IdentifierOf(typeof(EventReasons))] string Reason, int ThreadId);

/// <summary>Output, of a category <see cref="DapOutputCategories"/> names.</summary>
public sealed record OutputEvent(string Output, string? Category = null)
{
    /// <summary>Passenger's own: the breakpoint whose log message this is (a tracepoint's), by the debugger's id for it;
    /// null for any other output.</summary>
    public int? LoggedBy { get; init; }

    /// <summary>Passenger's own: a page's own failure in the browser, an exception none of its code took or one .NET logs as
    /// critical, which leaves the page not working; null for any other output.</summary>
    public bool? Failed { get; init; }
}

/// <summary>Passenger's own event: a snapshot point's capture, the program's state where one of its threads took the point's
/// hit, read as a stop's frames and values are and copied whole, so it reads alike once the program has run on. The
/// program was held <see cref="Paused"/> for it and then went on; <see cref="Values"/> holds each frame's locals and each
/// row's members read, by the reference that names them (a row's own <see cref="DapVariable.VariablesReference"/>), and
/// <see cref="Asked"/> the point's own expressions, read in its top frame.</summary>
public sealed record SnapshotEvent
{
    /// <summary>The snapshot point, by the id the debugger gave it.</summary>
    public int BreakpointId { get; init; }

    public int ThreadId { get; init; }
    public string? ThreadName { get; init; }

    /// <summary>Passenger's own: the thread's name in the debugger's words where it gave it one (its main thread), said in
    /// the person's language; null for a name the program gave.</summary>
    public DapMessage? ThreadNameWords { get; init; }

    /// <summary>When it was taken, by the machine's clock.</summary>
    public DateTimeOffset At { get; init; }

    /// <summary>How long the program was held for it, from the hit to its going on, in milliseconds.</summary>
    public double PausedMilliseconds { get; init; }

    public IReadOnlyList<DapSnapshotFrame> Frames { get; init; } = [];
    public IReadOnlyDictionary<int, IReadOnlyList<DapVariable>> Values { get; init; } = new Dictionary<int, IReadOnlyList<DapVariable>>();
    public IReadOnlyList<DapVariable> Asked { get; init; } = [];

    /// <summary>What the capture left unread, in words, where it read less than the frames and values asked of it; null for
    /// none.</summary>
    public DapMessage? Cut { get; init; }
}

/// <summary>A frame of a snapshot, its locals by their reference among the snapshot's values, 0 where they were not read.</summary>
public sealed record DapSnapshotFrame(DapStackFrame Frame, int Locals);

/// <summary>Passenger's own request: whether the debugger records the program's calls from now on (step back debugging), and
/// the calls a second each method records at most (0 for no limit).</summary>
public sealed record RecordArguments(bool On, int CallsASecond);

/// <summary>Passenger's own request: whether steps and stops keep to the user's code from now on (Just My Code), or go into
/// every library's, shown from its symbols or decompiled.</summary>
public sealed record JustMyCodeArguments(bool On);

/// <summary>Work of the debugger's that holds what was asked a while (an assembly decompiled for a stop's source), from its
/// start until <see cref="ProgressEndEvent"/> with the same id: <see cref="Title"/> is the English, said from
/// <see cref="TitleWords"/>.</summary>
public sealed record ProgressStartEvent
{
    public required string ProgressId { get; init; }

    [JsonInclude]
    public string Title { get => TitleWords?.Format ?? field; private init; } = string.Empty;

    /// <summary>Passenger's own: <see cref="Title"/> as words, which the IDE says in the person's language.</summary>
    public DapMessage? TitleWords { get; init; }

    public bool? Cancellable { get; init; }
}

/// <summary>The end of a <see cref="ProgressStartEvent"/>'s work.</summary>
public sealed record ProgressEndEvent(string ProgressId);

/// <summary>Passenger's own request: the recording's moments on a thread, every thread's without one; all of them, or with
/// <see cref="Count"/> at most that many: from the one at <see cref="From"/> (the oldest 0), round the moment numbered
/// <see cref="Around"/>, else the newest.</summary>
public sealed record TimelineArguments(int? ThreadId = null, int? Count = null, int? From = null, int? Around = null)
{
    /// <summary>Where the moments asked for begin among <paramref name="total"/> kept, and how many, a moment's number at
    /// each place given by <paramref name="numberAt"/> (rising, oldest first).</summary>
    public (int First, int Count) WindowOf(int total, Func<int, int> numberAt)
    {
        if (Count is not int most)
        {
            return (0, total);
        }
        most = Math.Clamp(most, 0, total);
        int first = From is int from ? Math.Clamp(from, 0, total)
            : Around is int number ? Math.Clamp(Sorted.FirstAtOrAfter(total, numberAt, static (key, at) => key(at), number) - most / 2, 0, total - most)
            : total - most;
        return (first, Math.Min(most, total - first));
    }
}

/// <summary>What a recording kept: whether it records now, its moments oldest first, how many older ones it let go to keep
/// within <see cref="MostMoments"/> and <see cref="MostBytes"/> of values, how many it recorded in all, and the depth the
/// stopped thread stands at (<see cref="DapMoment.Depth"/> of a moment kept there).</summary>
public sealed record TimelineResponse(bool Recording, IReadOnlyList<DapMoment> Moments, int Dropped, int Recorded, int MostMoments, long MostBytes, int StopDepth = 0)
{
    /// <summary>Whether what each method's code reads is recorded too, from which a call's lines are told (<see cref="LinesResponse"/>).</summary>
    public bool TellsLines { get; init; }

    /// <summary>The calls the program left unrecorded past each method's limit of <see cref="CallsASecond"/> a second.</summary>
    public long LeftOut { get; init; }

    /// <summary>The calls a second a method records at most; 0 for no limit.</summary>
    public int CallsASecond { get; init; }

    /// <summary>The method that left out the most calls, by its name; null where none did.</summary>
    public string? LeftOutMost { get; init; }

    /// <summary>The calls left unrecorded, none of them listed, as deeper than a thread's are followed (<see cref="DeepestFollowed"/>).</summary>
    public long LeftOutDeep { get; init; }

    /// <summary>How deep a thread's calls are followed, one inside another.</summary>
    public int DeepestFollowed { get; init; }

    /// <summary>The methods none of whose calls were recorded, compiled past the <see cref="MostMethods"/> a recording follows.</summary>
    public long Unhooked { get; init; }

    /// <summary>How many methods a recording follows.</summary>
    public int MostMethods { get; init; }

    /// <summary>Where <see cref="Moments"/> begin among those the run keeps, from the oldest (0).</summary>
    public int First { get; init; }

    /// <summary>How many moments the run keeps, of which <see cref="Moments"/> are those asked for.</summary>
    public int Total { get; init; }

    /// <summary>When the program stopped, on its own clock as <see cref="DapMoment.Ran"/> says a moment's time; null where
    /// that is not known.</summary>
    public double? Stopped { get; init; }

    /// <summary>Why a program started to record records none of its calls, as the debugger found as it started it; null
    /// where it records, or was not started to.</summary>
    public DapMessage? Unrecorded { get; init; }
}

/// <summary>A recorded moment: its number in the session's recording, what it is (<see cref="DapMomentKinds"/>), its
/// thread, when on the program's own clock (<see cref="Ran"/>), its method's frame where it stood, how many recorded calls it
/// ran inside, and what happened, in words.</summary>
/// <param name="Ran">The milliseconds the program had run to it, the time the debugger held it left out (a stop, a condition's
/// or a tracepoint's hit, an evaluation): two moments' difference is the time it ran between them.</param>
public sealed record DapMoment(int Index, [property: IdentifierOf(typeof(DapMomentKinds))] string Kind, int ThreadId, double Ran, DapStackFrame Place, int Depth, DapMessage Said)
{
    /// <summary>The milliseconds the debugger had held the program before it: two moments' difference is the time it held the
    /// program between them, left out of their <see cref="Ran"/>.</summary>
    public double Held { get; init; }

    /// <summary>For a call or its return, the line of its caller's frame the call was made at, in the file of the recorded
    /// call it ran in; null where no caller was kept.</summary>
    public int? CalledAt { get; init; }

    /// <summary>For an exception a catch took thrown again (its throw;), the <see cref="Index"/> of the moment it was first
    /// thrown at; null for any other moment.</summary>
    public int? FirstThrown { get; init; }

    /// <summary>How long before a stop at <paramref name="stopped"/> (<see cref="TimelineResponse.Stopped"/>) it was, the
    /// program's own time.</summary>
    public TimeSpan Before(double stopped) => TimeSpan.FromMilliseconds(Math.Max(0, stopped - Ran));
}

/// <summary>Passenger's own request: a recorded moment, by its number, as a past stop; a call's at one of its lines where
/// <see cref="Line"/> says which (<see cref="LinesResponse"/>).</summary>
public sealed record MomentArguments(int Index, int? Line = null);

/// <summary>Passenger's own request: the lines the recorded call of a moment came to.</summary>
public sealed record LinesArguments(int Moment);

/// <summary>The lines a recorded call came to, in turn, none where the recording can't tell them: the places they stand at, and of each
/// line which; the lines, by their turn, before which what ran isn't known, one past the last for what followed them; and the
/// moments recorded in the call, each beside the line it came in, that line's first alone.</summary>
public sealed record LinesResponse(IReadOnlyList<DapStackFrame> Places, IReadOnlyList<int> At, IReadOnlyList<LinesGap> Gaps, IReadOnlyList<LineMoment> Moments);

/// <summary>Lines of a call's that aren't known, before the one of a turn, and why (<see cref="DapLineGaps"/>).</summary>
public sealed record LinesGap(int Line, string Why);

/// <summary>The first moment recorded at a line of a call's.</summary>
public sealed record LineMoment(int Line, int Moment);

/// <summary>Passenger's own request: what the symbols of the modules loaded record of the texts of files, by their paths as breakpoints
/// are set in them.</summary>
public sealed record BuiltTextsArguments(IReadOnlyList<string> Paths);

/// <summary>Each file asked after, in turn.</summary>
public sealed record BuiltTextsResponse(IReadOnlyList<BuiltText> Texts);

/// <summary>The hashes recorded of a file's text, one for each text modules were built from, none where no module knows the file; and
/// the text, where the symbols carry it.</summary>
public sealed record BuiltText(IReadOnlyList<DapChecksum> Checksums, string? Text = null);

/// <summary>Passenger's own request: where the value an expression has at a stop last changed, as the recording tells it: in the
/// live stop's frame <see cref="FrameId"/>, or in frame <see cref="MomentFrame"/> (0 its own) of the recorded
/// <see cref="Moment"/>. What a step's call, or a recorded return, gave is asked about by its row's name for an expression.</summary>
/// <param name="Line">Which of the call's lines <see cref="Moment"/> is shown at, null for its start.</param>
public sealed record WhenChangedArguments(string Expression, int? FrameId = null, int? Moment = null, int MomentFrame = 0, int? Line = null);

/// <summary>Where a value last changed: the moment to go to, none where the recording can't tell, and what is said of it there,
/// or why it can't; and, for a value a line set, which of the moment's call's lines it is.</summary>
public sealed record WhenChangedResponse(DapMoment? Moment, DapMessage Said, int? Line = null);

/// <summary>The method whose recorded calls a request asks after: the one recorded first between <see cref="Line"/> and
/// <see cref="EndLine"/> (from one, the build's) of the file at <see cref="Path"/> outside <see cref="Apart"/>, the member a
/// caret is in; or the one the moment numbered <see cref="Moment"/> is of (its own call's for a call or a return, else the
/// call it ran in).</summary>
public sealed record CallsOf(string? Path = null, int Line = 0, int EndLine = 0, int? Moment = null)
{
    /// <summary>The methods written inside the member, each another method's place (its lambdas and local functions).</summary>
    public IReadOnlyList<DapSpan> Apart { get; init; } = [];

    /// <summary>Whether a method beginning at a place is the member's own: in its file, between its lines, in none apart.</summary>
    public bool Holds(DapStackFrame place) => Path is { } path && place.Source?.Path is { } file && PathNames.Same(file, path)
        && place.Line >= Line && place.Line <= Math.Max(Line, EndLine) && !Apart.Any(span => span.Holds(place.Line, place.Column));

    public bool Equals(CallsOf? other) => other is not null && (Path, Line, EndLine, Moment) == (other.Path, other.Line, other.EndLine, other.Moment)
        && Apart.SequenceEqual(other.Apart);

    public override int GetHashCode() => HashCode.Combine(Path, Line, EndLine, Moment, Apart.Count);
}

/// <summary>Passenger's own request: the recorded calls of one method in a thread's run, oldest first: all of them, or with
/// <see cref="Count"/> at most that many, from the one at <see cref="From"/>, round the call whose moment is numbered
/// <see cref="Around"/>, else the newest (<see cref="TimelineArguments.WindowOf"/>).</summary>
public sealed record CallsArguments(CallsOf Of, int? ThreadId = null, int? Count = null, int? From = null, int? Around = null);

/// <summary>A method's recorded calls: the method (none where nothing recorded is of it), its values' columns (its arguments
/// in order, <c>this</c> left out), whether what it returned reads as numbers, and the calls asked for.</summary>
public sealed record CallsResponse(DapCalledMethod? Method, IReadOnlyList<DapCallColumn> Columns, bool ReturnsNumbers, IReadOnlyList<DapCall> Calls)
{
    /// <summary>Where <see cref="Calls"/> begin among the method's calls in the run, from the oldest (0).</summary>
    public int First { get; init; }

    /// <summary>How many calls of it the run keeps.</summary>
    public int Total { get; init; }

    /// <summary>How many moments the run keeps, the axis a call's <see cref="DapCall.Position"/> stands on.</summary>
    public int Moments { get; init; }
}

/// <summary>A method recorded: its short name (<c>PriceAsync</c>, <see cref="RecordedCalls.NameOf"/>) and its frame where it
/// begins, which tells it from any other.</summary>
public sealed record DapCalledMethod(string Name, DapStackFrame Place)
{
    /// <summary>Its name in the person's language (<see cref="RecordedCalls.Said"/>).</summary>
    [JsonIgnore]
    public Words Said => RecordedCalls.Said(Name);
}

/// <summary>A column of a method's calls: an argument's name, and whether every value it holds reads as a number.</summary>
public sealed record DapCallColumn(string Name, bool Numeric);

/// <summary>A recorded call: its moment, its place among the run's moments (from the oldest, 0), the frame it was called from
/// (none where not read), its arguments as their columns order them (null where one was not read), how it ended
/// (<see cref="DapCallEnds"/>), what it returned or the words of what it threw, the moment of that end, and how long it ran
/// in milliseconds, the program's own time (none where its end was not recorded).</summary>
public sealed record DapCall(DapMoment Moment, int Position, DapStackFrame? Caller, IReadOnlyList<string?> Values, [property: IdentifierOf(typeof(DapCallEnds))] string Ended,
    string? Result, DapMessage? Threw, int? EndMoment, double? Milliseconds)
{
    /// <summary>The milliseconds the debugger held the program while it ran, left out of <see cref="Milliseconds"/>.</summary>
    public double Held { get; init; }
}

/// <summary>Passenger's own request: a thread's run's moments counted in <see cref="Bins"/> even stretches, oldest first: the
/// calls of the method <see cref="Of"/> names (every call's without it), the breakpoints passed, the exceptions thrown or
/// caught; and where the moment numbered <see cref="Marked"/> stands.</summary>
public sealed record TimelineBinsArguments(int Bins, CallsOf? Of = null, int? ThreadId = null, int? Marked = null);

/// <summary>A run's moments counted by stretch (<see cref="TimelineBinsArguments"/>): how many it keeps, each lane's counts,
/// the number of each stretch's first call counted (0 for none), and the marked moment's place among them (none where it is
/// not kept there).</summary>
public sealed record TimelineBinsResponse(int Moments, IReadOnlyList<int> Calls, IReadOnlyList<int> Passed, IReadOnlyList<int> Errors, IReadOnlyList<int> FirstCalls,
    int? MarkedAt);

/// <summary>Passenger's own request: one numeric column of a method's calls (<see cref="Column"/> among its
/// <see cref="CallsResponse.Columns"/>, -1 for what it returned) along a thread's run's moments in <see cref="Bins"/> even
/// stretches, as <see cref="TimelineBinsArguments"/> counts them.</summary>
public sealed record TrendArguments(CallsOf Of, int Column, int Bins, int? ThreadId = null);

/// <summary>A column's values along the run (<see cref="TrendArguments"/>): how many moments the run keeps, the least and
/// greatest value, and each stretch holding any.</summary>
public sealed record TrendResponse(int Moments, double Least, double Greatest, IReadOnlyList<DapTrendBin> Bins);

/// <summary>The calls of one stretch of a trend: which stretch, how many, and its lowest and highest value with each one's
/// call's moment and place among the run's moments.</summary>
public sealed record DapTrendBin(int Bin, int Count, double Low, int LowMoment, int LowPosition, double High, int HighMoment, int HighPosition);

/// <summary>Passenger's own request: what a stopped frame's method will do from where it stands.</summary>
public sealed record AheadArguments(int FrameId);

/// <summary>The code a stopped frame's method won't run, from the values it stands with, running none of the program's code
/// (lines and columns from one); the values its locals will take on the lines ahead; and the line from which it could no
/// longer tell, none where it read on to the method's end. Empty for a frame not read (not the top one, or without symbols).</summary>
public sealed record AheadResponse(IReadOnlyList<DapSpan> WontRun, IReadOnlyList<DapAheadValue> Values, int? UnsureFrom);

/// <summary>A stretch of a source file's whole lines, by its first and last (from one), and whether it is a lambda's or local
/// function's written in the method whose lines these are.</summary>
public sealed record DapLines(int First, int Last, bool? Nested = null);

/// <summary>A stretch of a source file: its first line and column and its last (from one).</summary>
public sealed record DapSpan(int Line, int Column, int EndLine, int EndColumn)
{
    /// <summary>Whether a place (from one) lies in it, at either end too.</summary>
    public bool Holds(int line, int column) => (line, column).CompareTo((Line, Column)) >= 0 && (line, column).CompareTo((EndLine, EndColumn)) <= 0;
}

public sealed record DapAheadValue(int Line, string Name, string Value);

/// <summary>A breakpoint changed (bound, or moved), new or removed.</summary>
public sealed record BreakpointEvent
{
    [IdentifierOf(typeof(EventReasons))]
    public string Reason { get; init; } = EventReasons.Changed;
    public DapBreakpoint Breakpoint { get; init; } = new();
}

public sealed record ModuleEvent([IdentifierOf(typeof(EventReasons))][property: IdentifierOf(typeof(EventReasons))] string Reason, DapModule Module);

/// <summary>A module the program loaded, its id the debugger's own for the one load of it (one assembly in two load contexts
/// is two modules); with the protocol's version, Just My Code's verdict (<see cref="IsUserCode"/>), whether it is the
/// person's own (<see cref="IsOwn"/>), whether its code runs optimized, where its symbols came from and its address.</summary>
public sealed record DapModule(string Id, string Name, string? Path = null)
{
    public string? Version { get; init; }
    public bool? IsUserCode { get; init; }

    /// <summary>Passenger's own: the person's own code, however the runtime compiles it, as their frames are shown (a
    /// Release build's attached to keeps its optimized code, which Just My Code passes over).</summary>
    public bool? IsOwn { get; init; }

    public bool? IsOptimized { get; init; }

    /// <summary>Whether its symbols are loaded, in words (<see cref="DapSymbolStatus"/>).</summary>
    [IdentifierOf(typeof(DapSymbolStatus))]
    public string? SymbolStatus { get; init; }

    /// <summary>The file its symbols were read from, or where they lie (in the assembly), where it has any.</summary>
    public string? SymbolFilePath { get; init; }

    public string? AddressRange { get; init; }

    /// <summary>Passenger's own: made as the program runs (System.Reflection.Emit), with no file.</summary>
    public bool? IsDynamic { get; init; }
}

/// <summary>Whether a module's symbols are loaded, its symbolStatus as Passenger's debug adapter says it and the IDE reads it,
/// each written once.</summary>
[IdentifierHome]
public static class DapSymbolStatus
{
    /// <summary>Its own symbols, from a PDB beside it or inside it.</summary>
    public const string Loaded = "Loaded";

    /// <summary>Symbols the debugger made by decompiling it, which it had none of.</summary>
    public const string Decompiled = "Decompiled";

    /// <summary>None yet: a frame in it shows no source until it is decompiled.</summary>
    public const string None = "Not loaded";
}

public sealed record ProcessEvent(string Name, int? SystemProcessId = null, bool? IsLocalProcess = null, string? StartMethod = null)
{
    /// <summary>This debugger's own: why the program just started records none of its calls, where that is known already, as of
    /// one on .NET Framework; null otherwise.</summary>
    public DapMessage? Unrecorded { get; init; }
}

/// <summary>This debugger's own request for what Hot Reload needs of the program: <paramref name="Hold"/> stops a running
/// program for the update being made, until <see cref="DapCommands.HotReloadRelease"/> lets it go.</summary>
public sealed record HotReloadStateArguments(bool? Hold = null);

/// <summary>This debugger's own request: what Hot Reload needs of the program. The edits its runtime can take, as its own
/// CoreLib names them (System.Reflection.Metadata.MetadataUpdater's capabilities), or why they are unknown; the modules it
/// has loaded, each with whether the runtime lets it be edited; and, paused or held, the statements its threads are in.</summary>
public sealed record HotReloadStateResponse
{
    /// <summary>Whether the program, running, is now held for the update, until it is let go.</summary>
    public bool Held { get; init; }

    public IReadOnlyList<string>? Capabilities { get; init; }

    /// <summary>Why the runtime's capabilities could not be read, in words, when they could not.</summary>
    public DapMessage? CapabilitiesUnknown { get; init; }

    public IReadOnlyList<DapHotReloadModule> Modules { get; init; } = [];

    public IReadOnlyList<DapActiveStatement> ActiveStatements { get; init; } = [];
}

/// <summary>A module loaded: its MVID, name and file, and whether its code can be edited (the runtime's Edit and Continue on
/// for it), else why not, in words.</summary>
public sealed record DapHotReloadModule(Guid Mvid, string Name, string? Path, bool Editable, DapMessage? WhyNot = null);

/// <summary>A statement a thread is in: its method (module, token, the version of its code the frame runs), the IL offset,
/// its sequence point's document and place (lines and columns from zero), and Roslyn's ActiveStatementFlags.</summary>
public sealed record DapActiveStatement(Guid Module, int Token, int Version, int ILOffset, string? Document,
    int StartLine, int StartColumn, int EndLine, int EndColumn, int Flags);

/// <summary>This debugger's own request: the updates the language's Edit and Continue made, applied to the program, paused
/// or running (a running one is stopped for it and goes on).</summary>
public sealed record ApplyChangesArguments(IReadOnlyList<DapModuleUpdate> Updates);

/// <summary>One module's update: the metadata, IL and PDB deltas, the methods and types it changes, the lines that moved in
/// each document (a line from zero, from which on the lines move to the new one's), where each active statement went, and
/// the first line it changed in each document it edits.</summary>
public sealed record DapModuleUpdate(Guid Module, string Name, byte[] Metadata, byte[] IL, byte[] Pdb,
    IReadOnlyList<int> UpdatedMethods, IReadOnlyList<int> UpdatedTypes, IReadOnlyList<DapLineUpdates> Lines,
    IReadOnlyList<DapStatementUpdate> ActiveStatements, IReadOnlyList<DapFirstChange> FirstChanges);

/// <summary>A document an update edits, lines from zero: the first of its lines the edit changed, as it read before, and the
/// text below the change, which reads as it did, from line TailWas before and TailNow now.</summary>
public sealed record DapFirstChange(string Document, int Line, int TailWas, int TailNow);

public sealed record DapLineUpdates(string Document, IReadOnlyList<DapLineUpdate> Updates);

public sealed record DapLineUpdate(int OldLine, int NewLine);

/// <summary>Where an active statement of a method's version is in the new version's source (lines and columns from zero).</summary>
public sealed record DapStatementUpdate(int Token, int Version, int ILOffset, int StartLine, int StartColumn, int EndLine, int EndColumn);

/// <summary>What became of each module's update, in the order given: applied, or why not. Once one fails, the program
/// may hold part of it, so Hot Reload stops for the session.</summary>
public sealed record ApplyChangesResponse(IReadOnlyList<DapModuleApplied> Modules);

/// <summary>What became of one module's update: applied, or why not, in words (or what of it waits, a module not loaded yet).</summary>
public sealed record DapModuleApplied(Guid Module, string Name, bool Applied, DapMessage? Message = null);
