using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Tests.Debugging.Helpers;

/// <summary>The debug adapter run as the IDE runs it, in its own process from the app's debugger/
/// folder, and the requests the tests make of it, each answered before the next is sent. Stops and
/// breakpoint changes queue in the order they came, for the tests to wait on one at a time.</summary>
public sealed class DebugSession : IAsyncDisposable
{
    /// <summary>The debug adapter's protocol tests run one at a time: each debuggee waits on timings (a suspended
    /// start, a breakpoint's binding) that a machine busy with others stretches. Beside the window tests, one at a time
    /// themselves, their adapter and small debuggee are what the run can bear; a protocol test that holds the engine to
    /// a time runs alone (<see cref="Alone"/>).</summary>
    public const string Collection = "Debugger";

    private static readonly TimeSpan EventLimit = TimeSpan.FromSeconds(60).Scaled();

    private readonly Process adapter;
    private readonly Process? debuggee;
    private readonly bool terminateDebuggee;
    private readonly Channel<(string Name, JsonElement Body)> events = Channel.CreateUnbounded<(string, JsonElement)>();
    private readonly TaskCompletionSource initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<int> launched = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The adapter's latest events and standard error, which a wait that fails quotes.</summary>
    private readonly Queue<string> heard = new();

    /// <summary>The debugger's long work it told of, each begun as its title and ended as "ended", in order.</summary>
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> progress = new();
    private readonly string engineLog;
    private readonly bool ownLog;

    /// <summary>Where this session's part of the engine's log begins: a log kept for every session has the earlier ones'
    /// above it, which a test reading what its own session did must not take for its own.</summary>
    private readonly long engineLogStart;

    private DebugSession(ITestOutputHelper output, Process? debuggee, bool terminateDebuggee, string? symbolCache = null, IReadOnlyDictionary<string, string>? environment = null,
        string? host = null)
    {
        this.debuggee = debuggee;
        this.terminateDebuggee = terminateDebuggee;
        string path = Passenger.App.Debugging.DebugSession.AdapterPath;
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("The debug adapter is not beside the tests", path);
        }
        // PASSENGER_ENGINE_LOG=FILE keeps every session's log; else one is kept for a failed wait to quote.
        string? kept = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable) is { Length: > 0 } named ? named : null;
        ownLog = kept is null;
        engineLog = kept ?? Path.Combine(TestRun.Root, $"engine-{Guid.NewGuid():N}.log");
        engineLogStart = kept is not null && File.Exists(kept) ? new FileInfo(kept).Length : 0;
        // The symbols it decompiles go where the run's IDE keeps them (its state folder's), unless a test names a folder.
        string symbols = symbolCache ?? Passenger.App.Debugging.DebugSession.SymbolCache;
        List<string> arguments = [AdapterFlags.Interpreter, AdapterFlags.EngineLogging + engineLog, AdapterFlags.SymbolCache + symbols];
        // Started as the IDE starts it, so a test run that is killed leaves no adapter or program behind.
        ProcessStartInfo start = ChildProcesses.HelperCommand(path, arguments, host: host);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        foreach ((string variable, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[variable] = value;
        }
        adapter = ChildProcesses.Start(start);
        Passenger.App.IdeErrors.Observe(ChildProcesses.Hear(adapter, errors: line =>
        {
            Log(output, $"adapter: {line}");
            Hear($"standard error: {line}");
        }));
        Connection = new DapConnection(adapter.StandardOutput.BaseStream, adapter.StandardInput.BaseStream, message => Log(output, message));
        Connection.EventReceived += (name, body) =>
        {
            if (name is not (DapEvents.Module or DapEvents.Thread))
            {
                Hear(body.ValueKind != JsonValueKind.Object ? name
                    : name == DapEvents.Output && body.TryGetProperty("output", out JsonElement text) ? $"output: {text.GetString()?.TrimEnd()}"
                    : $"{name}: {body.GetRawText()}");
            }
            if (name == DapEvents.Initialized)
            {
                initialized.TrySetResult();
            }
            else if (name == DapEvents.ProgressStart && body.ValueKind == JsonValueKind.Object && body.Deserialize<ProgressStartEvent>(DapConnection.Options) is { } begun)
            {
                progress.Enqueue(begun.Title);
            }
            else if (name == DapEvents.ProgressEnd)
            {
                progress.Enqueue(ProgressEnded);
            }
            else if (name == DapEvents.Process && body.ValueKind == JsonValueKind.Object && body.TryGetProperty("systemProcessId", out JsonElement id) && id.TryGetInt32(out int process))
            {
                launched.TrySetResult(process);
            }
            else if (name == DapEvents.Module && body.Deserialize<ModuleEvent>(DapConnection.Options) is { Reason: EventReasons.Removed } gone)
            {
                Unloaded.Enqueue(gone.Module);
            }
            else if (name is DapEvents.Stopped or DapEvents.Breakpoint or DapEvents.Output or DapEvents.Exited or DapEvents.Terminated or DapEvents.Snapshot)
            {
                events.Writer.TryWrite((name, body.Clone()));
            }
        };
        Connection.Start();
    }

    public DapConnection Connection { get; }

    /// <summary>The modules told of as unloaded, in turn.</summary>
    public System.Collections.Concurrent.ConcurrentQueue<DapModule> Unloaded { get; } = new();

    /// <summary>The adapter's process.</summary>
    public int AdapterId => adapter.Id;

    /// <summary>What <see cref="Progress"/> holds for the end of the debugger's long work.</summary>
    public const string ProgressEnded = "ended";

    /// <summary>The debugger's long work it told of so far, each begun as its title, each end as <see cref="ProgressEnded"/>.</summary>
    public IReadOnlyList<string> Progress => [.. progress];

    /// <summary>The process the adapter started, as its process event names it.</summary>
    public Task<int> LaunchedProcess => launched.Task;

    /// <summary>The adapter with DebuggableConsoleApp started for it to attach to; suspended, the
    /// program waits at startup until the attach lets it go, in configurationDone. The program has
    /// <paramref name="programEnvironment"/> over the run's.</summary>
    public static DebugSession ForAttach(ITestOutputHelper output, bool startSuspended, out Process debuggee, string? symbolCache = null,
        IReadOnlyDictionary<string, string>? programEnvironment = null)
    {
        debuggee = StartDebuggee(startSuspended, programEnvironment);
        return new DebugSession(output, debuggee, terminateDebuggee: false, symbolCache);
    }

    /// <summary>The adapter, to attach to a program the test started; the program ends with the session. The adapter has
    /// <paramref name="environment"/> over the run's.</summary>
    public static DebugSession ForAttach(ITestOutputHelper output, Process program, IReadOnlyDictionary<string, string>? environment = null) =>
        new(output, program, terminateDebuggee: false, environment: environment);

    /// <summary>The adapter alone, to launch a program itself; the program ends with the session. Decompiled symbols go to
    /// <paramref name="symbolCache"/> when given, and the adapter has <paramref name="environment"/> over the run's.</summary>
    public static DebugSession ForLaunch(ITestOutputHelper output, string? symbolCache = null, IReadOnlyDictionary<string, string>? environment = null) =>
        new(output, null, terminateDebuggee: true, symbolCache, environment);

    /// <summary>The adapter for DebuggableConsoleApp as a build of it runs, in the debugger's host for its processor, and the
    /// program held from its start as the session takes hold of it (<see cref="HeldAsync"/>): .NET's started waiting for
    /// the attach that lets it go, .NET Framework's, which waits for none, launched by the adapter. A build that does not run
    /// here skips. <paramref name="copy"/>, a copy of the build in a folder of the test's own, is launched in its place.</summary>
    public static DebugSession ForHeld(ITestOutputHelper output, DebuggeeBuild build, string? symbolCache = null, IReadOnlyDictionary<string, string>? programEnvironment = null,
        string? copy = null)
    {
        if (build == DebuggeeBuild.Dotnet)
        {
            return copy is not null ? new DebugSession(output, null, terminateDebuggee: true, symbolCache) { launches = copy } : ForAttach(output, startSuspended: true, out _, symbolCache, programEnvironment: programEnvironment);
        }
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs on Windows alone");
        string program = copy ?? Debuggees.Program(build);
        // For any processor it runs as an x64 program, on Arm64 Windows too.
        System.Runtime.InteropServices.Architecture runsAs = build == DebuggeeBuild.NetFrameworkX86
            ? System.Runtime.InteropServices.Architecture.X86 : System.Runtime.InteropServices.Architecture.X64;
        string? host = Passenger.App.Debugging.DebuggerHosts.Wanted(runsAs) is not { } processor ? null
            : Passenger.App.Debugging.DebuggerHosts.Default(Passenger.App.Updates.ReleaseFeed.Default).Here(processor)
                ?? throw new DirectoryNotFoundException($"This build carries no debugger's host for {processor}, which {program} runs as");
        return new DebugSession(output, null, terminateDebuggee: true, symbolCache, host: host) { launches = program };
    }

    /// <summary>The program <see cref="ForHeld"/> made the adapter for, where the adapter is to launch it itself.</summary>
    private string? launches;

    /// <summary>Takes hold of the program <see cref="ForHeld"/> made the adapter for, from its start.</summary>
    public Task<DebugSession> HeldAsync(bool justMyCode = true) =>
        launches is { } program ? LaunchAsync(program, stopAtEntry: false, justMyCode) : AttachAsync(debuggee!.Id, justMyCode);

    /// <summary>An adapter's environment giving it the run's evaluation limit scaled for the machine, for a session whose
    /// first evaluation pays a cold cost (a library loading, or the debugger's own code loaded into the program) that a
    /// loaded machine may take most of the run's short limit over.</summary>
    public static IReadOnlyDictionary<string, string> ScaledEvaluations => new Dictionary<string, string>
    {
        [AdapterEnvironment.EvaluationTimeoutVariable] = ((int)(AdapterEnvironment.EvaluationTimeout.TotalMilliseconds * TestRun.TimeScale))
            .ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>Kills the adapter and the program it launched, as a crash or the IDE's own kill of an adapter that never
    /// answered a disconnect does.</summary>
    public void Kill()
    {
        ChildProcesses.Kill(adapter);
        if (!adapter.WaitForExit(TimeSpan.FromSeconds(10)))
        {
            throw new TimeoutException($"The adapter (process {adapter.Id}) was still running 10 s after it was killed");
        }
    }

    /// <summary>Closes the client's end of the protocol with no disconnect, as an IDE that crashed or was ended leaves it, and
    /// waits for the adapter to see it and end of itself.</summary>
    public void GoWithoutDisconnecting()
    {
        adapter.StandardInput.Close();
        if (!adapter.WaitForExit(EventLimit))
        {
            throw new TimeoutException($"The adapter (process {adapter.Id}) was still running {EventLimit.TotalSeconds:0} s after its client went. {Heard()}");
        }
    }

    /// <summary>A debuggee launched with a breakpoint on one line of its Program.cs and the exception
    /// filters given, running.</summary>
    public static async Task<DebugSession> LaunchToBreakpoint(ITestOutputHelper output, string debuggee, int line, IReadOnlyList<string> exceptionFilters)
    {
        DebugSession host = ForLaunch(output);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program(debuggee), stopAtEntry: false, justMyCode: true)
            .WaitForInitializedEvent();
        await host.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments(exceptionFilters));
        await host.BreakpointsAsync(line, Debuggees.Source(debuggee, "Program.cs")).ConfigurationDoneAsync();
        return host;
    }




    /// <summary>A request sent without waiting for its answer, for the test to await when it wants it; one it never awaits
    /// (the adapter gone first) fails unseen by the window tests beside.</summary>
    public Task<T> Send<T>(string command, object? arguments = null)
    {
        Task<T> answer = Connection.RequestAsync<T>(command, arguments ?? new DapEmpty(), TestContext.Current.CancellationToken);
        Observe(answer);
        return answer;
    }

    /// <summary>A request with no answer's body, sent without waiting for its answer.</summary>
    public Task Send(string command, object? arguments = null)
    {
        Task answer = Connection.RequestAsync(command, arguments ?? new DapEmpty(), TestContext.Current.CancellationToken);
        Observe(answer);
        return answer;
    }

    /// <summary>Bytes written to the adapter's input as they are, not as a message of the protocol's: what a client that does
    /// not speak it sends. False when the adapter closed its input before they were all written, as one that stopped
    /// reading them may: Windows' pipe ends under the write, where macOS's and Linux's take what fits their buffer.</summary>
    public bool SendRaw(byte[] bytes)
    {
        Stream input = adapter.StandardInput.BaseStream;
        try
        {
            input.Write(bytes);
            input.Flush();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Whether the adapter has ended within the time given (scaled), its input still open.</summary>
    public bool Ended(TimeSpan within) => adapter.WaitForExit(within.Scaled());

    /// <summary>The adapter's exit code once it has ended: 0, or how it crashed.</summary>
    public int AdapterCode => adapter.ExitCode;

    /// <summary>Whether the engine is decompiling an assembly's symbols, by its log: begun and not yet said to have made
    /// them or none. A stop in code without symbols, Just My Code off, comes only once that ends.</summary>
    private bool Decompiling()
    {
        string log = EngineLog();
        return Count(log, " for its symbols, off the engine's lock") > Count(log, " made its symbols in ") + Count(log, " made none in ");
    }

    /// <summary>How many hits of a breakpoint the engine has passed over so far as its condition did not hold, by its log.</summary>
    private int PassedOver() => Count(EngineLog(), ": condition not met: ");

    private static int Count(string log, string said)
    {
        int count = 0;
        for (int at = log.IndexOf(said, StringComparison.Ordinal); at >= 0; at = log.IndexOf(said, at + said.Length, StringComparison.Ordinal))
        {
            count++;
        }
        return count;
    }

    /// <summary>The time a wait for the adapter's events has, from its start (<see cref="EventLimit"/>), begun again where it
    /// runs out while the engine does the IDE's work the stop waits for: decompiles symbols (<see cref="Decompiling"/>), or
    /// tries a condition at a loop's turn after turn (<see cref="PassedOver"/>), slow on a loaded machine; one whose
    /// evaluation never came back passes over no more. Begun again <see cref="MostAgain"/> times at most, as a condition a
    /// program's loop never meets is tried for as long as the program runs.</summary>
    private sealed class EventWait(DebugSession session) : IDisposable
    {
        private const int MostAgain = 4;

        private CancellationTokenSource limit = Limited();
        private int again;
        private int passed = session.PassedOver();

        /// <summary>The next event, or null once the wait's time has run out with none of that work done in it.</summary>
        public async Task<(string Name, JsonElement Body)?> NextAsync()
        {
            while (true)
            {
                try
                {
                    return await session.events.Reader.ReadAsync(limit.Token);
                }
                catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
                {
                    int now = session.PassedOver();
                    if (again == MostAgain || (!session.Decompiling() && now == passed))
                    {
                        return null;
                    }
                    again++;
                    passed = now;
                    limit.Dispose();
                    limit = Limited();
                }
            }
        }

        public void Dispose() => limit.Dispose();

        private static CancellationTokenSource Limited()
        {
            CancellationTokenSource made = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            made.CancelAfter(EventLimit);
            return made;
        }
    }

    /// <summary>The engine's own log of this session as written so far.</summary>
    public string EngineLog()
    {
        try
        {
            using FileStream file = new(engineLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            file.Seek(Math.Min(engineLogStart, file.Length), SeekOrigin.Begin);
            using StreamReader reader = new(file);
            return reader.ReadToEnd();
        }
        catch (IOException error)
        {
            return $"(not readable: {error.Message})";
        }
    }


    private static async Task<bool> Answered(Task request)
    {
        await request;
        return true;
    }

    /// <summary>The longest a request may go unanswered: launch and configurationDone start the program, and an evaluation
    /// may run a method of it.</summary>
    public static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(60).Scaled();


    /// <summary>A request's answer, awaited no longer than <see cref="RequestLimit"/> (or the limit given): one the adapter
    /// never answers fails the test naming the command, with what the adapter said last and where it waits.</summary>
    public Task<T> RequestAsync<T>(string command, object? arguments = null, TimeSpan? limit = null) =>
        AnswerAsync(command, Connection.RequestAsync<T>(command, arguments ?? new DapEmpty(), TestContext.Current.CancellationToken), limit);

    /// <inheritdoc cref="RequestAsync{T}(string, object?, TimeSpan?)"/>
    public Task RequestAsync(string command, object? arguments = null, TimeSpan? limit = null) =>
        AnswerAsync(command, Answered(Connection.RequestAsync(command, arguments ?? new DapEmpty(), TestContext.Current.CancellationToken)), limit);

    private async Task<T> AnswerAsync<T>(string command, Task<T> answer, TimeSpan? limit)
    {
        TimeSpan most = limit?.Scaled() ?? RequestLimit;
        Observe(answer);
        try
        {
            return await answer.WaitAsync(most, TestContext.Current.CancellationToken);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The adapter left {command} unanswered for {most.TotalSeconds:0} s. {Heard()}");
        }
    }

    /// <summary>A disconnect, answered or not within <paramref name="limit"/>: true when it was, the adapter then on its way out.</summary>
    public async Task<bool> DisconnectAsync(TimeSpan limit)
    {
        Task disconnect = Connection.RequestAsync(DapCommands.Disconnect, new DisconnectArguments(TerminateDebuggee: terminateDebuggee));
        Observe(disconnect);
        if (!await Waiting.Within(disconnect, limit, TestContext.Current.CancellationToken, scaled: false))
        {
            return false;
        }
        await disconnect;
        return true;
    }

    /// <summary>The top frame's variables at a stop, by name; a failure quotes the engine's log, which says what the program
    /// was doing meanwhile.</summary>
    public async Task<List<DapVariable>> LocalsAsync(StoppedEvent stop)
    {
        try
        {
            DapStackFrame top = await TopFrameAsync(stop.ThreadId!.Value);
            ScopesResponse scopes = await ScopesAsync(top.Id);
            if (scopes.Scopes.Count != 1)
            {
                Assert.Fail($"The stopped thread's top frame, {top.Name} at line {top.Line}, has {scopes.Scopes.Count} scopes, so Variables shows it nothing. {Heard()}");
            }
            return await VariablesAsync(scopes.Scopes[0].VariablesReference);
        }
        catch (DapException failed)
        {
            throw new DapException(failed.Command, $"{failed.Reason}\n{Heard()}");
        }
    }

    public async Task<DebugSession> InitializeAsync()
    {
        await RequestAsync<DapCapabilities>(DapCommands.Initialize, InitializeArguments);
        return this;
    }

    /// <summary>Attaches to a process, the user's code that named in <paramref name="own"/> (alone where <paramref name="ownAlone"/>).</summary>
    public async Task<DebugSession> AttachAsync(int processId, bool justMyCode = true, IReadOnlyList<string>? own = null, bool ownAlone = false)
    {
        await RequestAsync(DapCommands.Attach, new AttachArguments { ProcessId = processId, JustMyCode = justMyCode, Own = own, OwnAlone = ownAlone ? true : null });
        return this;
    }

    /// <summary>Launches a program, its relative paths named from <paramref name="pathsFrom"/> where given.</summary>
    public async Task<DebugSession> LaunchAsync(string program, bool stopAtEntry, bool justMyCode, IReadOnlyList<string>? arguments = null, string console = "internalConsole",
        IReadOnlyDictionary<string, string>? environment = null, IReadOnlyList<DapTypePresentation>? presentations = null, IReadOnlyList<string>? symbolServers = null,
        string? pathsFrom = null)
    {
        await RequestAsync(DapCommands.Launch, new LaunchArguments
        {
            Program = program,
            Args = arguments,
            Cwd = Path.GetDirectoryName(program),
            Env = environment,
            Console = console,
            JustMyCode = justMyCode,
            StopAtEntry = stopAtEntry,
            Presentations = presentations,
            SymbolServers = symbolServers,
            PathsFrom = pathsFrom,
        });
        return this;
    }

    /// <summary>A breakpoint on MyClass.MyMethod's last line (<see cref="Debuggees.MyMethodEnd"/>).</summary>
    public Task<DebugSession> BreakpointsAsync() => BreakpointsAsync(Debuggees.MyMethodEnd);

    /// <summary>A breakpoint on a line of DebuggableConsoleApp's MyClass.cs.</summary>
    public Task<DebugSession> BreakpointsAsync(int line) => BreakpointsAsync(line, Debuggees.Source("DebuggableConsoleApp", "MyClass.cs"));

    public Task<DebugSession> BreakpointsAsync(int line, string filePath) => BreakpointsAsync([line], filePath);

    public Task<DebugSession> BreakpointsAsync(int[] lines, string filePath) => BreakpointsAsync(filePath, [.. lines.Select(line => new DapSourceBreakpoint(line))]);

    public async Task<DebugSession> BreakpointsAsync(string filePath, List<DapSourceBreakpoint> breakpoints)
    {
        await SetBreakpointsAsync(filePath, breakpoints);
        return this;
    }

    /// <summary>The breakpoints of a file set, each answered for.</summary>
    public async Task<SetBreakpointsResponse> SetBreakpointsAsync(string filePath, List<DapSourceBreakpoint> breakpoints)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("Source file for breakpoint not found", filePath);
        }
        SetBreakpointsResponse response = await RequestAsync<SetBreakpointsResponse>(DapCommands.SetBreakpoints, new SetBreakpointsArguments(new DapSource { Path = filePath }, breakpoints));
        Assert.Equal(breakpoints.Count, response.Breakpoints.Count);
        return response;
    }

    public Task<DebugSession> ClearBreakpointsAsync(string filePath) => BreakpointsAsync(filePath, []);

    /// <summary>configurationDone, which launches or attaches; a failure quotes the engine's log, which says what failed where
    /// (on CI, the only word of it).</summary>
    public async Task<DebugSession> ConfigurationDoneAsync()
    {
        try
        {
            await RequestAsync(DapCommands.ConfigurationDone);
        }
        catch (DapException failed)
        {
            throw new DapException(failed.Command, $"{failed.Reason}\n{Heard()}");
        }
        return this;
    }

    /// <summary>Lets a program started suspended go on, as a client that held it does once configurationDone has answered.
    /// The attach has let it go already, having taken hold of it first, so a breakpoint set before sees its every pass.</summary>
    public async Task<DebugSession> ResumeRuntimeAsync(int processId, bool startSuspended)
    {
        if (!startSuspended)
        {
            return this;
        }
        string? why = (await HeldStart.LetGoAsync(processId))?.English;
        return why is null ? this : throw new TimeoutException($"The program started suspended (process {processId}) could not be let go: {why}. {Heard()}");
    }

    public async Task<DapStackFrame> TopFrameAsync(int threadId) =>
        Assert.Single((await RequestAsync<StackTraceResponse>(DapCommands.StackTrace, new StackTraceArguments(threadId, 0, 1))).StackFrames);

    public Task<StackTraceResponse> StackTraceAsync(int threadId, int? levels = 1) =>
        RequestAsync<StackTraceResponse>(DapCommands.StackTrace, new StackTraceArguments(threadId, 0, levels));

    public Task<ScopesResponse> ScopesAsync(int frameId) => RequestAsync<ScopesResponse>(DapCommands.Scopes, new ScopesArguments(frameId));

    public async Task<List<DapVariable>> VariablesAsync(int variablesReference) =>
        [.. (await RequestAsync<VariablesResponse>(DapCommands.Variables, new VariablesArguments(variablesReference))).Variables];

    /// <summary>An expression's answer in a frame. One past its time fails the test here, with the whole answer, where the
    /// engine found the program's threads and their native stacks, which a comparison of the answer would cut off, unless
    /// the test is of such an evaluation (<paramref name="mayStand"/>).</summary>
    public async Task<EvaluateResponse> EvaluateAsync(int frameId, string expression, bool letThreadsRun = false, bool mayStand = false)
    {
        EvaluateResponse answer = await RequestAsync<EvaluateResponse>(DapCommands.Evaluate, new EvaluateArguments(expression, frameId, EvaluateContexts.Repl, letThreadsRun ? true : null));
        if (!mayStand && (answer.Result.Contains("The evaluation took longer than", StringComparison.Ordinal) || answer.Result.Contains("The expression took too long to evaluate", StringComparison.Ordinal)))
        {
            string log = EngineLog();
            Assert.Fail($"{expression} was answered: {answer.Result}\nThe engine's log from it:\n{log[Math.Max(0, log.LastIndexOf($"Evaluate: {expression}", StringComparison.Ordinal))..]}{ProgramStacks()}");
        }
        return answer;
    }

    public async Task<DebugSession> ContinueAsync()
    {
        await RequestAsync<ContinueResponse>(DapCommands.Continue, new ThreadArguments(0));
        return this;
    }

    public Task<DebugSession> StepInAsync(int threadId) => StepAsync(DapCommands.StepIn, threadId);

    public Task<DebugSession> StepOutAsync(int threadId) => StepAsync(DapCommands.StepOut, threadId);

    public Task<DebugSession> StepOverAsync(int threadId) => StepAsync(DapCommands.Next, threadId);

    private async Task<DebugSession> StepAsync(string command, int threadId)
    {
        await RequestAsync(command, new ThreadArguments(threadId));
        return this;
    }


    public static InitializeArguments InitializeArguments => new()
    {
        ClientId = "passenger",
        ClientName = "Passenger",
        AdapterId = "coreclr",
        Locale = "en-us",
        LinesStartAt1 = true,
        ColumnsStartAt1 = true,
        PathFormat = "path",
        SupportsVariableType = true,
        SupportsMemoryReferences = true,
        SupportsVariablePaging = true,
        SupportsRunInTerminalRequest = true,
        SupportsProgressReporting = true,
    };



    public async Task<DebugSession> WaitForInitializedEvent()
    {
        await initialized.Task.WaitAsync(EventLimit, TestContext.Current.CancellationToken);
        return this;
    }









    /// <summary>What <see cref="WaitForStopOrEnd"/> heard the program ended with; null until then.</summary>
    public int? ExitCode { get; private set; }

    /// <summary>The next stop, or null where the session ends first, with what the program wrote to its standard output
    /// meanwhile: for a step after which the program is to run on to its end.</summary>
    public async Task<(StoppedEvent? Stop, string Output)> WaitForStopOrEnd()
    {
        using EventWait wait = new(this);
        StringBuilder output = new();
        while (true)
        {
            (string Name, JsonElement Body) next = await wait.NextAsync()
                ?? throw new TimeoutException($"Neither a stop nor the session's end came in {EventLimit.TotalSeconds:0} s. {Heard()}");
            if (next.Name == DapEvents.Terminated)
            {
                return (null, output.ToString());
            }
            if (next.Name == DapEvents.Stopped)
            {
                return (next.Body.Deserialize<StoppedEvent>(DapConnection.Options)!, output.ToString());
            }
            if (next.Name == DapEvents.Exited)
            {
                ExitCode = next.Body.Deserialize<ExitedEvent>(DapConnection.Options)!.ExitCode;
            }
            if (next.Name == DapEvents.Output && next.Body.Deserialize<OutputEvent>(DapConnection.Options) is { Category: DapOutputCategories.Stdout } written)
            {
                output.Append(written.Output);
            }
        }
    }

    /// <summary>The next stop, or null where the session ends first, with what breakpoints did meanwhile, in order: a message
    /// logged as it says, a snapshot by its first expression, a breakpoint gone as <see cref="EventReasons.Removed"/>.</summary>
    public async Task<(StoppedEvent? Stop, List<string> Did)> WaitForStopOrEndHearingBreakpoints()
    {
        using EventWait wait = new(this);
        List<string> did = [];
        while (true)
        {
            (string Name, JsonElement Body) next = await wait.NextAsync()
                ?? throw new TimeoutException($"Neither a stop nor the session's end came in {EventLimit.TotalSeconds:0} s. {Heard()}");
            switch (next.Name)
            {
                case DapEvents.Terminated:
                    return (null, did);
                case DapEvents.Stopped:
                    return (next.Body.Deserialize<StoppedEvent>(DapConnection.Options)!, did);
                case DapEvents.Output when next.Body.Deserialize<OutputEvent>(DapConnection.Options) is { Category: DapOutputCategories.Console } logged:
                    did.Add(logged.Output.TrimEnd());
                    break;
                case DapEvents.Snapshot:
                    did.Add($"took {next.Body.Deserialize<SnapshotEvent>(DapConnection.Options)!.Asked[0].Value}");
                    break;
                case DapEvents.Breakpoint when next.Body.Deserialize<BreakpointEvent>(DapConnection.Options)!.Reason == EventReasons.Removed:
                    did.Add(EventReasons.Removed);
                    break;
            }
        }
    }

    /// <summary>What the program wrote to its standard output and how it ended (no exit code when none was told), read
    /// from the events to the session's end.</summary>
    public async Task<(string Output, int? ExitCode)> WaitForEnd()
    {
        using EventWait wait = new(this);
        StringBuilder output = new();
        int? exitCode = null;
        while (true)
        {
            (string Name, JsonElement Body) next = await wait.NextAsync()
                ?? throw new TimeoutException($"The session had not ended after {EventLimit.TotalSeconds:0} s. {Heard()}");
            if (next.Name == DapEvents.Terminated)
            {
                return (output.ToString(), exitCode);
            }
            if (next.Name == DapEvents.Exited)
            {
                exitCode = next.Body.Deserialize<ExitedEvent>(DapConnection.Options)!.ExitCode;
            }
            else if (next.Name == DapEvents.Output && next.Body.Deserialize<OutputEvent>(DapConnection.Options) is { Category: DapOutputCategories.Stdout } written)
            {
                output.Append(written.Output);
            }
        }
    }











    /// <summary>The next stop, with where it is: a stop at a breakpoint or a step says so itself, any
    /// other (an exception, a pause) is wherever its thread's top frame is, if that has source.</summary>
    public async Task<StoppedEvent> WaitForStoppedEvent()
    {
        StoppedEvent stopped = await WaitForEvent<StoppedEvent>();
        if (stopped.Source is null && stopped.ThreadId is int threadId && await TopFrameAsync(threadId) is { Source: { } source } top)
        {
            stopped = stopped with { Source = new DapSource { Path = source.Path }, Line = top.Line, Column = top.Column };
        }
        return stopped;
    }

    /// <summary>The next stop, breakpoint change, output or snapshot of type <typeparamref name="T"/> that meets the
    /// condition; the other events before it are passed over.</summary>
    public async Task<T> WaitForEvent<T>(Predicate<T>? condition = null)
    {
        string name = typeof(T) == typeof(StoppedEvent) ? DapEvents.Stopped
            : typeof(T) == typeof(BreakpointEvent) ? DapEvents.Breakpoint
            : typeof(T) == typeof(OutputEvent) ? DapEvents.Output
            : typeof(T) == typeof(SnapshotEvent) ? DapEvents.Snapshot
            : throw new ArgumentException($"Only stops, breakpoint changes, output and snapshots are queued, not {typeof(T).Name}");
        using EventWait wait = new(this);
        while (true)
        {
            (string Name, JsonElement Body) next = await wait.NextAsync()
                ?? throw new TimeoutException($"No {name} event came in {EventLimit.TotalSeconds:0} s. {Heard()}");
            if (next.Name == DapEvents.Terminated)
            {
                throw new InvalidOperationException($"The session ended while a {name} event was awaited. {Heard()}");
            }
            if (next.Name != name)
            {
                continue;
            }
            T body = next.Body.Deserialize<T>(DapConnection.Options)!;
            if (condition is null || condition(body))
            {
                return body;
            }
        }
    }

    /// <summary>A request given up on (its wait ran out, or the session ended first) fails when the adapter goes: seen here,
    /// that failure never reaches the IDE's catcher of tasks nobody awaited, which would fail the window test beside.</summary>
    private static void Observe(Task request) => request.ContinueWith(failed => _ = failed.Exception, CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /// <summary>The adapter disconnected (10 s at most), ended, and the program it launched with it.</summary>
    public async ValueTask DisposeAsync()
    {
        Task disconnect = Connection.RequestAsync(DapCommands.Disconnect, new DisconnectArguments(TerminateDebuggee: terminateDebuggee));
        Observe(disconnect);
        // An adapter that is gone already has nothing to disconnect, and its fault is observed.
        await Waiting.Within(disconnect, TimeSpan.FromSeconds(10), CancellationToken.None, scaled: false);
        if (!adapter.WaitForExit(TimeSpan.FromSeconds(10)))
        {
            ChildProcesses.Kill(adapter);
        }
        adapter.Dispose();
        if (debuggee is not null)
        {
            if (DotnetProcesses.Runs(debuggee))
            {
                ChildProcesses.Kill(debuggee);
            }
            debuggee.Dispose();
        }
        Task closed = Connection.DisposeAsync().AsTask();
        if (await Waiting.Within(closed, TimeSpan.FromSeconds(5), CancellationToken.None, scaled: false))
        {
            await closed;
        }
        DeleteLog();
    }


    private void DeleteLog()
    {
        if (ownLog)
        {
            try
            {
                File.Delete(engineLog);
            }
            catch (IOException)
            {
                // Left in the temporary folder.
            }
        }
    }

    private void Hear(string said)
    {
        lock (heard)
        {
            heard.Enqueue(said.Length > 400 ? said[..400] + "…" : said);
            while (heard.Count > 30)
            {
                heard.Dequeue();
            }
        }
    }

    /// <summary>What the adapter said last and how the engine's log ends: the cause of a wait that failed. On macOS it samples
    /// the adapter and the program for a second each (<see cref="Stacks"/>), so only a test that has failed asks for it.</summary>
    private string Heard()
    {
        string said;
        lock (heard)
        {
            said = string.Join("\n  ", heard);
        }
        IEnumerable<string> logged;
        try
        {
            using FileStream file = new(engineLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(file);
            logged = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(40);
        }
        catch (IOException error)
        {
            logged = [$"(not readable: {error.Message})"];
        }
        return $"What the adapter said last:\n  {said}\nThe engine's log ends:\n  {string.Join("\n  ", logged)}{Stacks()}";
    }

    /// <summary>On macOS, where a program the test started stands inside its runtime, which the engine sees no frame of: every
    /// thread that has entered managed code, and the runtime's tiering worker.</summary>
    private string ProgramStacks() => debuggee is { } program
        ? NativeStacks.Describe("Where the program's threads stood", program.Id, "CallDescrWorkerInternal", "TieredCompilationManager")
        : string.Empty;

    /// <summary>On macOS, where the adapter's debugger and the debuggee's runtime were waiting: the engine's log says which
    /// step never ended, this says in which call.</summary>
    private string Stacks()
    {
        string stacks = !DotnetProcesses.Runs(adapter) ? string.Empty : NativeStacks.Describe("Where the adapter's debugger was", adapter.Id, "libmscordbi", "libdbgshim");
        if (debuggee is { } running && DotnetProcesses.Runs(running))
        {
            stacks += NativeStacks.Describe("Where the debuggee's runtime was", running.Id, "Debugger", "DbgTransport", "TwoWayPipe");
        }
        return stacks;
    }


    private static Process StartDebuggee(bool startSuspended, IReadOnlyDictionary<string, string>? environment)
    {
        string path = Debuggees.Apphost("DebuggableConsoleApp");
        ProcessStartInfo start = ChildProcesses.Command(path, []);
        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }
        if (startSuspended)
        {
            foreach ((string name, string value) in HeldStart.Variables(changeable: false))
            {
                start.Environment[name] = value;
            }
        }
        // A test runner under a debugger hands these on, and they change the debuggee's stacks (ReadyToRun code).
        foreach (string variable in (string[])["COMPLUS_FORCEENC", "COMPLUS_ReadyToRun", "COMPLUS_ZapDisable", RuntimeVariables.ConserveMemory, "DOTNET_GCHeapCount", "DOTNET_GCNoAffinitize", RuntimeVariables.ModifiableAssemblies, "DOTNET_MULTILEVEL_LOOKUP", "DOTNET_TieredPGO", RuntimeVariables.GcServer, "_NO_DEBUG_HEAP"])
        {
            start.Environment.Remove(variable);
        }
        return ChildProcesses.Start(start);
    }

    private static void Log(ITestOutputHelper output, string message)
    {
        try
        {
            output.WriteLine(message);
        }
        catch (InvalidOperationException)
        {
            // The test has ended; what the adapter says after it goes nowhere.
        }
    }
}

public static class StoppedEventExtensions
{
    /// <summary>The frames without what says whether each has source yet, what the build's symbols record of a frame's
    /// document (its checksum, its Source Link), which follows the checkout it was built in, the short name the Frames list
    /// begins with, and the lines its method's code reaches, for comparing with frames written out by hand.</summary>
    public static List<DapStackFrame> WithoutResolution(this IEnumerable<DapStackFrame> frames) =>
        [.. frames.Select(frame => frame with
        {
            IsResolved = null,
            DecompiledSourceInfo = null,
            ShortName = null,
            MethodLines = null,
            Source = frame.Source is { } source ? source with { Checksums = null, SourceLink = null } : null,
        })];

    /// <summary>Where a stop is, which this adapter puts in the event itself.</summary>
    public static (string filePath, int line, int column) ReadStopInfo(this StoppedEvent stopped) =>
        (stopped.Source?.Path ?? throw new InvalidOperationException("The stop has no source"), stopped.Line ?? 0, stopped.Column ?? 0);
}

/// <summary>How DebuggableConsoleApp is built for a test: for .NET, or its same sources for .NET Framework, for any processor
/// with a portable PDB, or 32-bit with a Windows one.</summary>
public enum DebuggeeBuild
{
    Dotnet,
    NetFramework,
    NetFrameworkX86,
}

/// <summary>The programs the tests debug: their sources under tests/Debuggees, their builds under
/// artifacts/bin, where their own Directory.Build.props puts them.</summary>
public static class Debuggees
{
    private static readonly Lazy<string> Repository = new(() =>
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Passenger.slnx")))
            {
                return folder.FullName;
            }
        }
        throw new DirectoryNotFoundException($"No Passenger.slnx above {AppContext.BaseDirectory}");
    });

    /// <summary>DebuggableConsoleApp's MyClass.MyMethod's last line, its empty statement once every local is set.</summary>
    public static readonly int MyMethodEnd = Line("DebuggableConsoleApp", "MyClass.cs", "string anotherVar = \"asdf\";") + 1;

    /// <summary>The repository the tests were built from, its Passenger.slnx at the top.</summary>
    public static string Root => Repository.Value;

    public static string Source(params string[] path) => Path.Combine([Repository.Value, "tests", "Debuggees", .. path]);

    /// <summary>A debuggee's built assembly, for a test to run: one skips where the machine has no .NET it runs on.</summary>
    public static string Program(string name)
    {
        MachineNeeds.TestedDotnet();
        return Path.Combine(Repository.Value, "artifacts", "bin", name, "debug", $"{name}.dll");
    }

    /// <summary>DebuggableConsoleApp's built program, as one of its builds.</summary>
    public static string Program(DebuggeeBuild build) => build switch
    {
        DebuggeeBuild.Dotnet => Apphost("DebuggableConsoleApp"),
        DebuggeeBuild.NetFramework => Built("DebuggableConsoleAppNetFramework"),
        DebuggeeBuild.NetFrameworkX86 => Built("DebuggableConsoleAppNetFrameworkX86"),
        _ => throw new ArgumentOutOfRangeException(nameof(build)),
    };

    private static string Built(string project) => Path.Combine(Repository.Value, "artifacts", "bin", project, "debug", "DebuggableConsoleApp.exe");

    /// <summary>Steps that take a build of DebuggableConsoleApp, each a step for each of its builds for .NET Framework, for
    /// <see cref="Flow.ApartAllAsync{TTest}(int, Func{TTest}, ValueTuple{string, Func{TTest, Task}}[])"/>; the test skips off
    /// Windows, where none runs.</summary>
    public static (string Name, Func<TTest, Task> Step)[] OnNetFramework<TTest>(params (string Name, Func<TTest, DebuggeeBuild, Task> Step)[] steps)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), ".NET Framework runs on Windows alone");
        return [.. steps.SelectMany(step => ((DebuggeeBuild[])[DebuggeeBuild.NetFramework, DebuggeeBuild.NetFrameworkX86])
            .Select(build => ($"{step.Name}, built for {build}", (Func<TTest, Task>)(test => step.Step(test, build)))))];
    }

    /// <summary>What a frame of DebuggableConsoleApp's names its module as in one of its builds.</summary>
    public static string Module(DebuggeeBuild build) => build == DebuggeeBuild.Dotnet ? "DebuggableConsoleApp.dll" : "DebuggableConsoleApp.exe";

    /// <summary>What runs a debuggee on the newest .NET installed rather than the one it targets: from .NET 11 on, the
    /// runtime leaves its own exception dispatch among a stop's frames for the debugger to hide.</summary>
    public static IReadOnlyDictionary<string, string> NewestRuntime { get; } = new Dictionary<string, string> { [Passenger.Core.RuntimeVariables.RollForward] = "LatestMajor" };

    /// <summary>The environment of a program recorded through the adapter alone, the App's guard in it (UpdateHandlerHook.Placing): without
    /// it .NET 9's and 10's own debugger ends one, now and then, as it starts a thread.</summary>
    public static IReadOnlyDictionary<string, string> Recorded(string program, IReadOnlyDictionary<string, string>? environment = null) =>
        Passenger.App.Debugging.UpdateHandlerHook.Placing(Passenger.Core.RuntimeConfig.Read(program)?.TargetFramework, environment ?? new Dictionary<string, string>());

    /// <summary>What a debuggee asked to run on the newest .NET evaluates in a frame to show it does: true on .NET 11 or later.</summary>
    public const string RunsOnNewestRuntime = "System.Environment.Version.Major >= 11";

    /// <summary>The line (from one) of a debuggee's Program.cs that holds some code, so a test names
    /// what it stops at rather than a number that moves when a case is added above it.</summary>
    public static int Line(string name, string code) => Line(name, "Program.cs", code);

    /// <summary>The line (from one) of a debuggee's file (its path in the debuggee's folder) that first holds some code.</summary>
    public static int Line(string name, string file, string code)
    {
        string[] lines = File.ReadAllLines(Source(name, file));
        int index = Array.FindIndex(lines, l => l.Contains(code, StringComparison.Ordinal));
        return index >= 0 ? index + 1 : throw new InvalidOperationException($"No line of {name}'s {file} holds '{code}'");
    }

    public static string Apphost(string name) => Path.ChangeExtension(Program(name), OperatingSystem.IsWindows() ? ".exe" : null);

    /// <summary>A debuggee as a project of a test's own folder, its project file and Program.cs copied there with the files
    /// <paramref name="alongside"/> (its own projects' among them, by their paths in its folder), for the window to build, run
    /// and debug; the project file's path. The caller restores it.</summary>
    public static string CopyTo(string name, string folder, params string[] alongside)
    {
        string project = Path.Combine(folder, $"{name}.csproj");
        File.Copy(Source(name, $"{name}.csproj"), project, overwrite: true);
        foreach (string file in alongside.Prepend("Program.cs"))
        {
            string to = Path.Combine(folder, file);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Source([name, .. file.Split('/')]), to, overwrite: true);
        }
        return project;
    }

    /// <summary>What a program held at its start wrote, less the notice its runtime writes once it has waited there 5 s (its
    /// attach slow to come on a busy machine): the notice's line, then the two variables that held it.</summary>
    public static string HeldWrote(string written) => string.Join('\n', written.Split('\n').Select(line => line.TrimEnd('\r'))
        .Where(line => !line.StartsWith("The runtime has been configured to pause during startup", StringComparison.Ordinal)
            && !line.StartsWith("DOTNET_DiagnosticPorts=", StringComparison.Ordinal) && !line.StartsWith("DOTNET_DefaultDiagnosticPortSuspend=", StringComparison.Ordinal))).Trim();

    /// <summary>A program with no .NET in it, running a minute unless ended first: what an attach cannot take hold of.</summary>
    public static Process NotDotnet()
    {
        ProcessStartInfo start = OperatingSystem.IsWindows()
            ? ChildProcesses.Command("ping", ["-n", "60", "127.0.0.1"])
            : ChildProcesses.Command("/bin/sleep", ["60"]);
        start.RedirectStandardOutput = true;
        return ChildProcesses.Start(start);
    }
}

/// <summary>A session's requests chained as they are sent, each once the one before it was answered: the chain's await
/// surfaces the first that failed, where the session's own call would have thrown it.</summary>
public static class DebugSessionChain
{
    public static async Task<DebugSession> AttachAsync(this Task<DebugSession> chain, int processId, bool justMyCode = true, IReadOnlyList<string>? own = null,
        bool ownAlone = false) =>
        await (await chain).AttachAsync(processId, justMyCode, own, ownAlone);

    public static async Task<DebugSession> HeldAsync(this Task<DebugSession> chain, bool justMyCode = true) => await (await chain).HeldAsync(justMyCode);

    public static async Task<DebugSession> LaunchAsync(this Task<DebugSession> chain, string program, bool stopAtEntry, bool justMyCode,
        IReadOnlyList<string>? arguments = null, string console = "internalConsole", IReadOnlyDictionary<string, string>? environment = null,
        IReadOnlyList<DapTypePresentation>? presentations = null, IReadOnlyList<string>? symbolServers = null, string? pathsFrom = null) =>
        await (await chain).LaunchAsync(program, stopAtEntry, justMyCode, arguments, console, environment, presentations, symbolServers, pathsFrom);

    public static async Task<DebugSession> BreakpointsAsync(this Task<DebugSession> chain) => await (await chain).BreakpointsAsync();

    public static async Task<DebugSession> BreakpointsAsync(this Task<DebugSession> chain, int line) => await (await chain).BreakpointsAsync(line);

    public static async Task<DebugSession> BreakpointsAsync(this Task<DebugSession> chain, int line, string filePath) =>
        await (await chain).BreakpointsAsync(line, filePath);

    public static async Task<DebugSession> BreakpointsAsync(this Task<DebugSession> chain, int[] lines, string filePath) =>
        await (await chain).BreakpointsAsync(lines, filePath);

    public static async Task<DebugSession> BreakpointsAsync(this Task<DebugSession> chain, string filePath, List<DapSourceBreakpoint> breakpoints) =>
        await (await chain).BreakpointsAsync(filePath, breakpoints);

    public static async Task<DebugSession> ClearBreakpointsAsync(this Task<DebugSession> chain, string filePath) => await (await chain).ClearBreakpointsAsync(filePath);

    public static async Task<DebugSession> ConfigurationDoneAsync(this Task<DebugSession> chain) => await (await chain).ConfigurationDoneAsync();

    public static async Task<DebugSession> ResumeRuntimeAsync(this Task<DebugSession> chain, int processId, bool startSuspended) =>
        await (await chain).ResumeRuntimeAsync(processId, startSuspended);

    public static async Task<DebugSession> ContinueAsync(this Task<DebugSession> chain) => await (await chain).ContinueAsync();

    public static async Task<DebugSession> StepInAsync(this Task<DebugSession> chain, int threadId) => await (await chain).StepInAsync(threadId);

    public static async Task<DebugSession> StepOutAsync(this Task<DebugSession> chain, int threadId) => await (await chain).StepOutAsync(threadId);

    public static async Task<DebugSession> StepOverAsync(this Task<DebugSession> chain, int threadId) => await (await chain).StepOverAsync(threadId);

    public static async Task RequestAsync(this Task<DebugSession> chain, string command, object? arguments = null, TimeSpan? limit = null) =>
        await (await chain).RequestAsync(command, arguments, limit);

    public static async Task<DebugSession> WaitForInitializedEvent(this Task<DebugSession> chain) => await (await chain).WaitForInitializedEvent();

    public static async Task<StoppedEvent> WaitForStoppedEvent(this Task<DebugSession> chain) => await (await chain).WaitForStoppedEvent();

    public static async Task<T> WaitForEvent<T>(this Task<DebugSession> chain, Predicate<T>? condition = null) => await (await chain).WaitForEvent(condition);

    public static async Task<(string Output, int? ExitCode)> WaitForEnd(this Task<DebugSession> chain) => await (await chain).WaitForEnd();

    public static async Task<(StoppedEvent? Stop, string Output)> WaitForStopOrEnd(this Task<DebugSession> chain) => await (await chain).WaitForStopOrEnd();
}
