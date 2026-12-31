using System.Diagnostics;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

[Collection(DebugSession.Collection)]
public class LaunchTests(ITestOutputHelper testOutputHelper)
{
    /// <summary>The gate's launches as one flow: a program stopped at its entry however its Main is written, reading
    /// its own input, writing all it writes with its own exit code and starting another as it would undebugged, started
    /// in the client's terminal or refused there saying why, and a runtime starting late, a launch stopped while it
    /// starts and a program ending before it.</summary>
    [Gate]
    [Fact]
    public Task The_gates_launches_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new LaunchTests(testOutputHelper),
        ("Stop at entry stops in Main saying so", t => t.Stop_at_entry_stops_in_Main_saying_so()),
        ("Stop at entry in top level statements stops at their first saying so", t => t.Stop_at_entry_in_top_level_statements_stops_at_their_first_saying_so()),
        ("Stop at entry in an async Main stops at its start saying so", t => t.Stop_at_entry_in_an_async_Main_stops_at_its_start_saying_so()),
        ("Stop at entry in async top level statements stops at their first saying so", t => t.Stop_at_entry_in_async_top_level_statements_stops_at_their_first_saying_so()),
        ("a launched program reads its own input never the adapters", t => t.A_launched_program_reads_its_own_input_never_the_adapters()),
        ("a dotnet program the debugged one starts runs as it would undebugged", t => t.A_dotnet_program_the_debugged_one_starts_runs_as_it_would_undebugged()),
        ("a program writing 64 KB runs to its end with all it wrote and its own exit code", t => t.A_program_writing_64_KB_runs_to_its_end_with_all_it_wrote_and_its_own_exit_code()),
        ("a program started in the clients terminal stops at a breakpoint on Mains first line every time", t => t.A_program_started_in_the_clients_terminal_stops_at_a_breakpoint_on_Mains_first_line_every_time()),
        ("a client that cannot start the program in its terminal fails the launch saying why", t => t.A_client_that_cannot_start_the_program_in_its_terminal_fails_the_launch_saying_why()),
        ("a program whose runtime starts late is still debugged", t => t.A_program_whose_runtime_starts_late_is_still_debugged()),
        ("a launch stopped while its runtime starts ends at once with its program", t => t.A_launch_stopped_while_its_runtime_starts_ends_at_once_with_its_program()),
        ("a program that ends before its runtime starts fails configurationDone saying how it ended", t => t.A_program_that_ends_before_its_runtime_starts_fails_configurationDone_saying_how_it_ended()));

    /// <summary>A program that loads an assembly into a collectible context and unloads it, a hundred times, runs to its end,
    /// the assembly one whose memory goes back to the system as it is let go of, so a read of it after ends the debugger;
    /// the debugger telling of each unloaded module by its name, path and version.</summary>
    [Fact]
    public async Task A_program_that_unloads_an_assembly_a_hundred_times_runs_to_its_end_each_unload_told()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["unloads"])
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();
        (string output, int? exitCode) = await host.WaitForEnd();
        Assert.True(exitCode == 0, $"The program ended with {exitCode?.ToString() ?? "no exit code"}, or its debugger before it, having written: {output}");
        DapModule[] unloaded = [.. host.Unloaded.Where(module => module.Name == "System.Private.Xml.dll")];
        Assert.True(unloaded.Length == 100, $"{unloaded.Length} of the assembly's 100 unloads were told of");
        Assert.All(unloaded, module => Assert.True(module.Path == unloaded[0].Path && module.Version is not null, $"An unload was told of as {module.Path} {module.Version}"));
    }

    private async Task Stop_at_entry_stops_in_Main_saying_so()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string program = Debuggees.Program("DebuggableConsoleApp");

        await host
            .InitializeAsync()
            .LaunchAsync(program, stopAtEntry: true, justMyCode: true)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await host.WaitForStoppedEvent();
        Assert.Equal(StopReasons.Entry, stoppedEvent.Reason);
        Assert.NotNull(stoppedEvent.ThreadId);
        DapStackFrame topFrame = await host.TopFrameAsync(stoppedEvent.ThreadId!.Value);
        Assert.Contains("Main", topFrame.Name);
        Assert.EndsWith("Program.cs", topFrame.Source?.Path);
    }

    private async Task Stop_at_entry_in_top_level_statements_stops_at_their_first_saying_so()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string program = Debuggees.Program("TopLevelStatementsConsoleApp");

        await host
            .InitializeAsync()
            .LaunchAsync(program, stopAtEntry: true, justMyCode: true)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await host.WaitForStoppedEvent();
        Assert.Equal(StopReasons.Entry, stoppedEvent.Reason);
        Assert.NotNull(stoppedEvent.ThreadId);
        DapStackFrame topFrame = await host.TopFrameAsync(stoppedEvent.ThreadId!.Value);
        Assert.Contains("Program (top-level statements)", topFrame.Name);
        Assert.EndsWith("Program.cs", topFrame.Source?.Path);
        Assert.Equal(Debuggees.Line("TopLevelStatementsConsoleApp", "int test = 4;"), topFrame.Line);
        ScopesResponse? scopesResponse = await host.ScopesAsync(topFrame.Id);
        List<DapVariable>? variables = await host.VariablesAsync(scopesResponse.Scopes.Single().VariablesReference);
        Assert.Contains(variables, variable => variable.Name == "test");
    }

    private async Task Stop_at_entry_in_an_async_Main_stops_at_its_start_saying_so()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string program = Debuggees.Program("AsyncEntryConsoleApp");

        await host
            .InitializeAsync()
            .LaunchAsync(program, stopAtEntry: true, justMyCode: true)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await host.WaitForStoppedEvent();
        Assert.Equal(StopReasons.Entry, stoppedEvent.Reason);
        Assert.NotNull(stoppedEvent.ThreadId);
        DapStackFrame topFrame = await host.TopFrameAsync(stoppedEvent.ThreadId!.Value);
        Assert.Contains("Main", topFrame.Name);
        Assert.EndsWith("Program.cs", topFrame.Source?.Path);
        Assert.Equal(Debuggees.Line("AsyncEntryConsoleApp", "static async Task Main(") + 1, topFrame.Line);
        ScopesResponse? scopesResponse = await host.ScopesAsync(topFrame.Id);
        List<DapVariable>? variables = await host.VariablesAsync(scopesResponse.Scopes.Single().VariablesReference);
        Assert.Contains(variables, variable => variable.Name == "test");
    }

    private async Task Stop_at_entry_in_async_top_level_statements_stops_at_their_first_saying_so()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string program = Debuggees.Program("AsyncTopLevelStatementsConsoleApp");

        await host
            .InitializeAsync()
            .LaunchAsync(program, stopAtEntry: true, justMyCode: true)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        StoppedEvent stoppedEvent = await host.WaitForStoppedEvent();
        Assert.Equal(StopReasons.Entry, stoppedEvent.Reason);
        Assert.NotNull(stoppedEvent.ThreadId);
        DapStackFrame topFrame = await host.TopFrameAsync(stoppedEvent.ThreadId!.Value);
        Assert.Contains("Program (top-level statements)", topFrame.Name);
        Assert.EndsWith("Program.cs", topFrame.Source?.Path);
        Assert.Equal(Debuggees.Line("AsyncTopLevelStatementsConsoleApp", "int test = 4;"), topFrame.Line);
        ScopesResponse? scopesResponse = await host.ScopesAsync(topFrame.Id);
        List<DapVariable>? variables = await host.VariablesAsync(scopesResponse.Scopes.Single().VariablesReference);
        Assert.Contains(variables, variable => variable.Name == "test");
    }

    private async Task A_launched_program_reads_its_own_input_never_the_adapters()
    {
        int written = Debuggees.Line("ReadsInputConsoleApp", "Console.WriteLine($\"read:");
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        string source = Debuggees.Source("ReadsInputConsoleApp", "Program.cs");

        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("ReadsInputConsoleApp"), stopAtEntry: false, justMyCode: true)
            .WaitForInitializedEvent();
        await host
            .BreakpointsAsync(written, source)
            .ConfigurationDoneAsync();
        // While it waits on its console, every request still reaches the debugger.
        await host.RequestAsync(DapCommands.SetExceptionBreakpoints, new SetExceptionBreakpointsArguments([]));
        await host.RequestAsync(DapCommands.Input, new InputArguments("hello\n"));

        StoppedEvent stopped = await host.WaitForStoppedEvent();
        Assert.Equal(written, stopped.ReadStopInfo().line);
        StackTraceResponse stack = await host.StackTraceAsync(stopped.ThreadId!.Value);
        EvaluateResponse line = await host.EvaluateAsync(stack.StackFrames[0].Id, "line");
        Assert.Equal("\"hello\"", line.Result);
    }

    private async Task A_dotnet_program_the_debugged_one_starts_runs_as_it_would_undebugged()
    {
        // Nothing that holds the debugged program at its start may reach the programs it starts in turn.
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases",
            Debuggees.Line("PassengerCases", "Console.WriteLine($\"child said: {said}\");"), []);
        StoppedEvent stopped = await host.WaitForStoppedEvent();
        StackTraceResponse stack = await host.StackTraceAsync(stopped.ThreadId!.Value);
        EvaluateResponse said = await host.EvaluateAsync(stack.StackFrames[0].Id, "said");
        EvaluateResponse hold = await host.EvaluateAsync(stack.StackFrames[0].Id, "Environment.GetEnvironmentVariable(\"DOTNET_DefaultDiagnosticPortSuspend\")");
        Assert.Equal("\"child ran\"", said.Result);
        Assert.True(hold.Result == "null", $"The program was held at its start by DOTNET_DefaultDiagnosticPortSuspend, which is still in its environment ({hold.Result}) for every .NET program it starts");
    }

    private async Task A_program_writing_64_KB_runs_to_its_end_with_all_it_wrote_and_its_own_exit_code()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments: ["flood"])
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        (string output, int? exitCode) = await host.WaitForEnd();
        string expected = string.Concat(Enumerable.Range(0, 1024).Select(i => $"{i:D5} {new string((char)('a' + i % 26), 57)}\n"));
        Assert.True(output == expected, $"The program's 64 KB of output came {output.Length} characters long, ending \"{output[Math.Max(0, output.Length - 70)..]}\"");
        Assert.True(exitCode == 42, $"The program exited with 42, and the debugger said {(exitCode is int code ? code.ToString() : "nothing")}");
    }

    /// <summary>A launched program stopped at its start, then run to its end writing 64 KB, in an adapter whose thread pool
    /// keeps to two threads and cannot grow: what the session waits on for as long as it lasts (the program's end, its
    /// output and errors, the protocol's next message) waits on threads of its own, leaving the pool to its requests.</summary>
    [Fact]
    public async Task A_launched_session_stops_answers_and_hears_its_programs_output_in_an_adapter_whose_thread_pool_keeps_to_two_threads()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper, environment: new Dictionary<string, string>
        {
            ["DOTNET_PROCESSOR_COUNT"] = "2",
            // Read in hex, which 2 is written alike in.
            ["DOTNET_ThreadPool_ForceMaxWorkerThreads"] = "2",
        });
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: true, justMyCode: true, arguments: ["flood"])
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.NotEmpty((await host.RequestAsync<ThreadsResponse>(DapCommands.Threads)).Threads);
        Assert.Contains("Program (top-level statements)", (await host.TopFrameAsync(stop.ThreadId!.Value)).Name);
        await host.ContinueAsync();
        (string output, int? exitCode) = await host.WaitForEnd();
        Assert.True(output.Length == 1024 * 64 && exitCode == 42,
            $"The program wrote {output.Length} of its 65,536 characters and the debugger said it exited with {(exitCode is int code ? code.ToString() : "nothing")}, not 42");
    }

    /// <summary>A program the client starts in its terminal starts held, and the debugger has hold of it before any of it
    /// runs: a breakpoint on Main's very first line stops it there, launch after launch, never missed by a Main that ran on.</summary>
    private async Task A_program_started_in_the_clients_terminal_stops_at_a_breakpoint_on_Mains_first_line_every_time()
    {
        string source = Debuggees.Source("TerminalConsoleApp", "Program.cs");
        int first = Debuggees.Line("TerminalConsoleApp", "// Main's first line");
        for (int launch = 1; launch <= 5; launch++)
        {
            await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
            using Terminal terminal = new(host);
            await host
                .InitializeAsync()
                .LaunchAsync(Debuggees.Program("TerminalConsoleApp"), stopAtEntry: false, justMyCode: true, console: "integratedTerminal")
                .WaitForInitializedEvent();
            await host.BreakpointsAsync(first, source).ConfigurationDoneAsync();

            StoppedEvent stopped = await host.WaitForStoppedEvent();
            Assert.True((stopped.Reason, stopped.Line) == (StopReasons.Breakpoint, first),
                $"Launch {launch} in the terminal stopped for {stopped.Reason} at line {stopped.Line}, not at the breakpoint on Main's first line ({first})");
            Assert.True(terminal.Program is { } program && DotnetProcesses.Runs(program) && (await host.TopFrameAsync(stopped.ThreadId!.Value)).Name.Contains("Program (top-level statements)", StringComparison.Ordinal),
                $"Launch {launch} stopped somewhere other than in the program the terminal started");
        }
    }

    /// <summary>A client that cannot start the program in its terminal fails configurationDone saying so, and the debugger
    /// goes on answering: the request never holds the engine.</summary>
    private async Task A_client_that_cannot_start_the_program_in_its_terminal_fails_the_launch_saying_why()
    {
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        host.Connection.Handle<RunInTerminalArguments, RunInTerminalResponse>(DapCommands.RunInTerminal,
            _ => Task.FromException<RunInTerminalResponse>(new InvalidOperationException("no terminal here")));
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("TerminalConsoleApp"), stopAtEntry: false, justMyCode: true, console: "integratedTerminal")
            .WaitForInitializedEvent();

        DapException refused = await Assert.ThrowsAsync<DapException>(() => host.RequestAsync(DapCommands.ConfigurationDone));
        Assert.Contains("could not start TerminalConsoleApp.dll in its terminal: no terminal here", refused.Reason, StringComparison.Ordinal);
        Assert.Empty((await host.RequestAsync<ThreadsResponse>(DapCommands.Threads, limit: TimeSpan.FromSeconds(10))).Threads);
    }

    /// <summary>A program whose runtime is slow to start (its first start on a machine reads it from a cold disk) is
    /// still the debugger's, however late its runtime answers: held here 6 s at its start.</summary>
    private async Task A_program_whose_runtime_starts_late_is_still_debugged()
    {
        using StartHold hold = new();
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("DebuggableConsoleApp"), stopAtEntry: false, justMyCode: true, environment: hold.Environment)
            .WaitForInitializedEvent();
        await host.BreakpointsAsync();
        Task configured = host.Send(DapCommands.ConfigurationDone);
        await hold.Held();

        // Six seconds in which the runtime is held, and the debugger must not give up on it.
        Assert.False(await Waiting.Within(configured, TimeSpan.FromSeconds(6), TestContext.Current.CancellationToken, scaled: false), $"The debugger gave up on the program while its runtime was still starting: {configured.Exception?.InnerException?.Message}");
        await hold.LetGo();
        await configured.WaitAsync(DebugSession.RequestLimit, TestContext.Current.CancellationToken);
        StoppedEvent stopped = await host.WaitForStoppedEvent();
        Assert.True((stopped.Reason, stopped.Line) == (StopReasons.Breakpoint, Debuggees.MyMethodEnd), $"The program that started late stopped for {stopped.Reason} at line {stopped.Line}, not at its breakpoint");
    }

    /// <summary>A launch stopped while its program's runtime is still starting ends at once, the program with it, and says why:
    /// the debugger waits for a runtime as long as the session lasts, no longer.</summary>
    private async Task A_launch_stopped_while_its_runtime_starts_ends_at_once_with_its_program()
    {
        using StartHold hold = new();
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(Debuggees.Program("DebuggableConsoleApp"), stopAtEntry: false, justMyCode: true, environment: hold.Environment)
            .WaitForInitializedEvent();
        Task configured = host.Send(DapCommands.ConfigurationDone);
        int program = await hold.Held();

        Assert.True(await host.DisconnectAsync(TimeSpan.FromSeconds(10)), "The disconnect went unanswered 10 s while the program's runtime was starting");
        DapException failed = await Assert.ThrowsAsync<DapException>(() => configured);
        Assert.Contains("the session ended before its runtime told the debugger it had started", failed.Reason, StringComparison.Ordinal);
        await Waiting.UntilAsync(() => !Processes.IsRunning(program), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(100));
        Assert.False(Processes.IsRunning(program), $"The program (process {program}) outlived the session that was stopped as it started");
    }

    /// <summary>A program that ends before any runtime in it starts fails configurationDone as it ends, saying so and how it
    /// ended, rather than once a wait runs out.</summary>
    private async Task A_program_that_ends_before_its_runtime_starts_fails_configurationDone_saying_how_it_ended()
    {
        (string program, string[] arguments) = OperatingSystem.IsWindows() ? ("cmd", (string[])["/c", "exit 3"]) : ("/bin/sh", ["-c", "exit 3"]);
        await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
        await host
            .InitializeAsync()
            .LaunchAsync(program, stopAtEntry: false, justMyCode: true, arguments)
            .WaitForInitializedEvent();

        DapException failed = await Assert.ThrowsAsync<DapException>(() => host.ConfigurationDoneAsync());
        Assert.Contains("it ended before its runtime told the debugger it had started (the program had ended, with exit code 3)", failed.Reason, StringComparison.Ordinal);
    }

    /// <summary>The memory a recorded program shares with its debugger is let go of however the two end before the program
    /// opened it, which held it until the machine restarted (#3553): a session stopped as the program's runtime starts, one
    /// whose client went, a program with no runtime that ends at once; and what a debugger killed there leaves goes at the
    /// next look, as Passenger starts, one a running process made staying.</summary>
    [Fact]
    public async Task A_recorders_region_goes_however_its_session_ends_before_the_program_opened_it()
    {
        Assert.SkipWhen(RecorderRegion.Names() is null, "Windows' sections go with the last process holding them");
        int adapter;
        int program;
        using (StartHold hold = new())
        {
            await using DebugSession stopped = DebugSession.ForLaunch(testOutputHelper);
            (adapter, program) = await RecordedAsync(stopped, Debuggees.Program("DebuggableConsoleApp"), hold);
            Assert.True(await stopped.DisconnectAsync(TimeSpan.FromSeconds(10)), "The disconnect went unanswered 10 s while the program's runtime was starting");
        }
        Assert.True(Regions(adapter) is [], $"A session stopped as its program started left {string.Join(", ", Regions(adapter))}");

        using (StartHold hold = new())
        {
            await using DebugSession left = DebugSession.ForLaunch(testOutputHelper);
            (adapter, program) = await RecordedAsync(left, Debuggees.Program("DebuggableConsoleApp"), hold);
            left.GoWithoutDisconnecting();
        }
        Assert.True(Regions(adapter) is [], $"A session whose client went as its program started left {string.Join(", ", Regions(adapter))}");

        await using (DebugSession ended = DebugSession.ForLaunch(testOutputHelper))
        {
            adapter = ended.AdapterId;
            await ended.InitializeAsync().LaunchAsync("/bin/sh", stopAtEntry: false, justMyCode: true, ["-c", "exit 3"]).WaitForInitializedEvent();
            await ended.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
            await Assert.ThrowsAsync<DapException>(() => ended.ConfigurationDoneAsync());
        }
        Assert.True(Regions(adapter) is [], $"A program that ended before any runtime started left {string.Join(", ", Regions(adapter))}");

        using RecorderRegion running = RecorderRegion.Make(ringSize: RecorderRegion.SmallestRingSize)!;
        using (StartHold hold = new())
        {
            await using DebugSession killed = DebugSession.ForLaunch(testOutputHelper);
            (adapter, program) = await RecordedAsync(killed, Debuggees.Program("DebuggableConsoleApp"), hold);
            killed.Kill();
        }
        // The runtime's start is told over two FIFOs dbgshim makes on macOS, which a debugger killed cannot take away.
        await Waiting.UntilAsync(() => !Processes.IsRunning(program), TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken, TimeSpan.FromMilliseconds(100));
        foreach (string pipe in Directory.EnumerateFiles(Path.GetTempPath(), $"clr-debug-pipe-{program}-*"))
        {
            File.Delete(pipe);
        }
        string name = "/" + Assert.Single(Regions(adapter));
        RecorderRegion.LetGoOfLeft();
        using RecorderRegion? opened = RecorderRegion.Open(name);
        Assert.True(Regions(adapter) is [] && opened is null, $"The next look left the region {name} of a debugger that was killed, its memory held until a restart");
        using RecorderRegion? kept = RecorderRegion.Open(running.Name);
        Assert.True(kept is not null, "A look for regions left took one whose maker runs");

        static async Task<(int Adapter, int Program)> RecordedAsync(DebugSession host, string started, StartHold hold)
        {
            await host.InitializeAsync().LaunchAsync(started, stopAtEntry: false, justMyCode: true, environment: Debuggees.Recorded(started, hold.Environment)).WaitForInitializedEvent();
            await host.RequestAsync(DapCommands.Record, new RecordArguments(true, Passenger.App.Settings.AppSettings.DefaultRecordedCallsASecond));
            _ = host.Send(DapCommands.ConfigurationDone);
            int held = await hold.Held();
            Assert.True(Regions(host.AdapterId) is [_], $"The debugger of a program started to record made {Regions(host.AdapterId).Length} regions before its runtime ran, not 1");
            return (host.AdapterId, held);
        }

        static string[] Regions(int maker) => Directory.Exists(RecorderRegion.Names()) ? [.. Directory.EnumerateFiles(RecorderRegion.Names()!, $"psr-{maker}-*").Select(f => Path.GetFileName(f))] : [];
    }

    /// <summary>A program asked to end that the runtime holds for an event by the time the debugger lets it run on (on Windows
    /// its word of the Ctrl+Break itself), or that has ended by then, is answered as asked and ends of itself: the debugger
    /// once let it go in that event's place, which failed as the program went, so its client took it for one not asked.</summary>
    [Fact]
    public async Task A_program_held_for_an_event_or_gone_as_it_is_asked_to_end_was_asked()
    {
        for (int round = 1; round <= 6; round++)
        {
            await using DebugSession host = DebugSession.ForLaunch(testOutputHelper, environment: new Dictionary<string, string> { [AdapterEnvironment.HoldAskedVariable] = "1" });
            await host
                .InitializeAsync()
                .LaunchAsync(Debuggees.Program("LoopingConsoleApp"), stopAtEntry: false, justMyCode: true, ["asleep"])
                .WaitForInitializedEvent();
            await host.ConfigurationDoneAsync();
            await host.WaitForEvent<OutputEvent>(written => written.Category == DapOutputCategories.Stdout);

            TerminateResponse answer = await host.RequestAsync<TerminateResponse>(DapCommands.Terminate, new TerminateArguments());
            await host.WaitForEnd();
            string log = host.EngineLog();
            Assert.True(answer.Asked && !log.Contains("Error handling event", StringComparison.Ordinal),
                $"Round {round}: the program asked to end was {(answer.Asked ? "let go by more than the event that held it" : "said not to be asked")}; the engine's log:\n{log}");
        }
    }

    /// <summary>The client's terminal, as the tests' client keeps one: it starts what runInTerminal asks for, with the
    /// variables asked for, its output read and dropped, and ends it with the test.</summary>
    private sealed class Terminal : IDisposable
    {
        public Terminal(DebugSession host) => host.Connection.Handle<RunInTerminalArguments, RunInTerminalResponse>(DapCommands.RunInTerminal, arguments =>
        {
            string program = arguments.Args[0] is "dotnet" ? Dotnet.Host() : arguments.Args[0];
            ProcessStartInfo start = ChildProcesses.Command(program, arguments.Args.Skip(1), arguments.Cwd);
            foreach ((string name, string value) in arguments.Env ?? new Dictionary<string, string>())
            {
                start.Environment[name] = value;
            }
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            Process started = ChildProcesses.Start(start);
            _ = started.StandardOutput.ReadToEndAsync();
            _ = started.StandardError.ReadToEndAsync();
            Program = started;
            return Task.FromResult(new RunInTerminalResponse(started.Id));
        });

        public Process? Program { get; private set; }

        public void Dispose()
        {
            if (Program is { } program)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }
}
