using System.Diagnostics;
using System.Globalization;
using Passenger.App;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>Attaching, as the IDE's Debug Test does: the debugger has hold of the program by the time configurationDone
/// answers, whether it was running or held at its start (which the attach lets go once the debugger is there), so a
/// breakpoint set before then sees the program's every pass; an attach that cannot be done answers with why.</summary>
[Collection(DebugSession.Collection)]
public class AttachTests(ITestOutputHelper testOutputHelper)
{
    private static readonly int AfterCount = Debuggees.Line("DebuggableConsoleApp", "HitConditionClass.cs", "// breakpoint here");

    /// <summary>The gate's attaches as one flow: a program held at its start let go and its breakpoint's first pass
    /// seen, a running program stopped by a pause at once, a program left running when the client goes and attached to
    /// again, an attached program's end saying only the exit code the system tells, a held program running on when its
    /// attach ends first, and an attach to a program that is not .NET refused saying why.</summary>
    [Gate]
    [Fact]
    public Task The_gates_attaches_hold_as_one_flow() => Flow.ApartAllAsync(4, () => new AttachTests(testOutputHelper),
        ("a program held at its start is let go by the attach and its breakpoints first pass is seen", t => t.A_program_held_at_its_start_is_let_go_by_the_attach_and_its_breakpoints_first_pass_is_seen()),
        ("a program attached to runs on when the client goes without disconnecting and can be attached to again", t => t.A_program_attached_to_runs_on_when_the_client_goes_without_disconnecting_and_can_be_attached_to_again()),
        ("a running program is the debuggers once configurationDone answers so a pause at once stops it", t => t.A_running_program_is_the_debuggers_once_configurationDone_answers_so_a_pause_at_once_stops_it()),
        ("an attached programs end says its exit code where the system tells it and makes none up", t => t.An_attached_programs_end_says_its_exit_code_where_the_system_tells_it_and_makes_none_up()),
        ("a program held at its start runs on when its attach ends before taking hold of it", t => t.A_program_held_at_its_start_runs_on_when_its_attach_ends_before_taking_hold_of_it()),
        ("an attach to a program that is not dotnet fails its configurationDone saying why", t => t.An_attach_to_a_program_that_is_not_dotnet_fails_its_configurationDone_saying_why()));

    private async Task A_program_held_at_its_start_is_let_go_by_the_attach_and_its_breakpoints_first_pass_is_seen()
    {
        await using DebugSession host = DebugSession.ForAttach(testOutputHelper, startSuspended: true, out Process debuggee);
        await host
            .InitializeAsync()
            .AttachAsync(debuggee.Id)
            .WaitForInitializedEvent();
        // The test never lets the program go itself: the attach does, once the debugger is registered for its runtime.
        await host
            .BreakpointsAsync(AfterCount, Debuggees.Source("DebuggableConsoleApp", "HitConditionClass.cs"))
            .ConfigurationDoneAsync();

        StoppedEvent stopped = await host.WaitForStoppedEvent();
        EvaluateResponse passes = await host.EvaluateAsync((await host.TopFrameAsync(stopped.ThreadId!.Value)).Id, "_count");
        Assert.True(passes.Result == "1",
            $"The first stop came on the breakpoint's pass {passes.Result}: the program ran past it before the debugger had hold of it");
    }

    private async Task A_program_attached_to_runs_on_when_the_client_goes_without_disconnecting_and_can_be_attached_to_again()
    {
        string counted = Debuggees.Source("DebuggableConsoleApp", "HitConditionClass.cs");
        await using DebugSession first = DebugSession.ForAttach(testOutputHelper, startSuspended: true, out Process debuggee);
        await first
            .InitializeAsync()
            .AttachAsync(debuggee.Id)
            .WaitForInitializedEvent();
        await first.BreakpointsAsync(AfterCount, counted).ConfigurationDoneAsync();
        StoppedEvent stopped = await first.WaitForStoppedEvent();
        EvaluateResponse before = await first.EvaluateAsync((await first.TopFrameAsync(stopped.ThreadId!.Value)).Id, "_count");

        // Held at its breakpoint as the IDE crashes or is ended, before any disconnect.
        first.GoWithoutDisconnecting();
        Assert.True(DotnetProcesses.Runs(debuggee), "The adapter ended the program it had only attached to when its client went without disconnecting");

        // Held by its handle while it runs, so the second session's end takes no other process given its id.
        Process found = Process.GetProcessById(debuggee.Id);
        _ = found.SafeHandle;

        // Let go whole: it runs on, and another debugger can take hold of it.
        await using DebugSession second = DebugSession.ForAttach(testOutputHelper, found);
        await second
            .InitializeAsync()
            .AttachAsync(debuggee.Id)
            .WaitForInitializedEvent();
        await second.BreakpointsAsync(AfterCount, counted).ConfigurationDoneAsync();
        StoppedEvent again = await second.WaitForStoppedEvent();
        EvaluateResponse after = await second.EvaluateAsync((await second.TopFrameAsync(again.ThreadId!.Value)).Id, "_count");
        Assert.True(int.Parse(after.Result, System.Globalization.CultureInfo.InvariantCulture) > int.Parse(before.Result, System.Globalization.CultureInfo.InvariantCulture),
            $"The program let go at pass {before.Result} had not run on when attached to again (pass {after.Result})");
    }

    private async Task A_running_program_is_the_debuggers_once_configurationDone_answers_so_a_pause_at_once_stops_it()
    {
        await using DebugSession host = DebugSession.ForAttach(testOutputHelper, startSuspended: false, out Process debuggee);
        await host
            .InitializeAsync()
            .AttachAsync(debuggee.Id)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        // Before any event of the program's could say the attach was done.
        await host.RequestAsync(DapCommands.Pause, new ThreadArguments(0));
        Assert.Equal(StopReasons.Pause, (await host.WaitForStoppedEvent()).Reason);
    }

    /// <summary>A runtime takes one debugger. A second one's attach, which on macOS and Linux took the runtime's pipes from the
    /// first and from every later one, and on Windows ended its own adapter, is refused saying so: the first goes on, and
    /// once it has let the program go the next attach takes hold of it.</summary>
    private async Task A_second_debuggers_attach_is_refused_and_leaves_the_program_to_the_first()
    {
        await using DebugSession first = DebugSession.ForAttach(testOutputHelper, startSuspended: false, out Process debuggee);
        await AttachedAsync(first);
        // Its end asks to end what it debugs, as the IDE does of an attach that failed, which is nothing.
        await using (DebugSession second = DebugSession.ForLaunch(testOutputHelper))
        {
            await second.InitializeAsync().AttachAsync(debuggee.Id).WaitForInitializedEvent();
            DapException refused = await Assert.ThrowsAsync<DapException>(() => second.ConfigurationDoneAsync());
            // What the rig quotes of the adapter follows its words.
            Assert.StartsWith(DebuggerWords.CouldNotAttach(process: debuggee.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), why: DebuggerWords.DebuggedAlready).English, refused.Reason, StringComparison.Ordinal);
            // The first's still, while the refused one is there and as it goes.
            await StopsAsync(first);
            Assert.True(await second.DisconnectAsync(DebugSession.RequestLimit), "The refused debugger's disconnect was not answered");
        }
        Assert.True(DotnetProcesses.Runs(debuggee), "The refused debugger's end ended the first one's program");
        await StopsAsync(first);
        Assert.True(await first.DisconnectAsync(DebugSession.RequestLimit), "The first debugger's disconnect was not answered");

        // Held by its handle while it runs, so the session's end takes no other process given its id.
        Process found = Process.GetProcessById(debuggee.Id);
        _ = found.SafeHandle;
        await using DebugSession next = DebugSession.ForAttach(testOutputHelper, found);
        await AttachedAsync(next);
        await StopsAsync(next);

        async Task AttachedAsync(DebugSession session)
        {
            await session.InitializeAsync().AttachAsync(debuggee.Id).WaitForInitializedEvent();
            await session.ConfigurationDoneAsync();
        }

        static async Task StopsAsync(DebugSession session)
        {
            await session.RequestAsync(DapCommands.Pause, new ThreadArguments(0));
            Assert.Equal(StopReasons.Pause, (await session.WaitForStoppedEvent()).Reason);
            await session.ContinueAsync();
        }
    }

    private async Task An_attached_programs_end_says_its_exit_code_where_the_system_tells_it_and_makes_none_up()
    {
        // Held at its start until the attach lets it go, so it cannot end before the debugger has it; its output is read.
        ProcessStartInfo start = Passenger.Core.ChildProcesses.Command(Debuggees.Apphost("PassengerCases"), ["flood"]);
        start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
        start.RedirectStandardOutput = true;
        Process program = Passenger.Core.ChildProcesses.Start(start);
        _ = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await using DebugSession host = DebugSession.ForAttach(testOutputHelper, program);
        await host
            .InitializeAsync()
            .AttachAsync(program.Id)
            .WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();

        (_, int? exitCode) = await host.WaitForEnd();
        // Windows tells whoever holds a process's handle how it ended; macOS and Linux tell its parent alone.
        int? told = OperatingSystem.IsWindows() ? 42 : null;
        Assert.True(exitCode == told, $"The attached program ended with 42, and the debugger said {(exitCode is int code ? code.ToString() : "nothing")}");
    }

    /// <summary>An attach to a program held at its start that ends before the debugger takes hold of it (Stop or Detach as it
    /// starts, Run Service without Debugger, an agent's stop) lets the program go, which runs on undebugged rather than wait
    /// for good for a debugger that is not coming.</summary>
    private async Task A_program_held_at_its_start_runs_on_when_its_attach_ends_before_taking_hold_of_it()
    {
        ProcessStartInfo start = Passenger.Core.ChildProcesses.Command(Debuggees.Apphost("PassengerCases"), ["child"]);
        start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
        start.RedirectStandardOutput = true;
        using Process program = Passenger.Core.ChildProcesses.Start(start);
        Task<string> written = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await using DebugSession host = DebugSession.ForAttach(testOutputHelper, program);
        await host
            .InitializeAsync()
            .AttachAsync(program.Id)
            .WaitForInitializedEvent();

        // Disconnected before configurationDone, which would have taken hold of it and let it go.
        Assert.True(await host.DisconnectAsync(DebugSession.RequestLimit), "The disconnect was not answered");
        Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30).Scaled()), "The program held at its start was left held when its attach ended before it took hold");
        Assert.Equal("child ran", Debuggees.HeldWrote(await written));
    }

    /// <summary>A program held at its start whose runtime starts after its attach ended runs on; one its attach's end
    /// could not let go is told as still waiting; an attach whose diagnostic port fails as it is asked says why and
    /// that the program was not let go.</summary>
    [Fact]
    public Task A_program_held_at_its_start_is_let_go_or_told_as_waiting_however_its_attach_ends() => Flow.ApartAllAsync(4, () => new AttachTests(testOutputHelper),
        ("a second debuggers attach is refused and leaves the program to the first", t => t.A_second_debuggers_attach_is_refused_and_leaves_the_program_to_the_first()),
        ("a program held at its start whose runtime starts after its attach ended runs on", t => t.A_program_held_at_its_start_whose_runtime_starts_after_its_attach_ended_runs_on()),
        ("a program held at its start that its attach's end could not let go is told as still waiting", t => t.A_program_held_at_its_start_that_its_attachs_end_could_not_let_go_is_told_as_still_waiting()),
        ("an attach whose diagnostic port fails as it is asked says why and that the program was not let go", t => t.An_attach_whose_diagnostic_port_fails_as_it_is_asked_says_why_and_that_the_program_was_not_let_go()),
        ("an attach to a program whose runtimes debugging library will not load says why with the loaders reason", t => t.An_attach_to_a_program_whose_runtimes_debugging_library_will_not_load_says_why_with_the_loaders_reason()));

    /// <summary>A program on a .NET whose own debugging library the loader refuses (a stand-in runtime, its DBI cut short) is
    /// refused at configurationDone in Passenger's words, naming the library and the loader's reason, which the Debug window
    /// and an agent read, never as dbgshim's debug component missing (#3250).</summary>
    private async Task An_attach_to_a_program_whose_runtimes_debugging_library_will_not_load_says_why_with_the_loaders_reason()
    {
        string root = PathNames.Canonical(TestFolders.Create("standin-dotnet-"));
        try
        {
            string real = Dotnet.Root();
            string shared = Path.Combine(real, "shared", "Microsoft.NETCore.App");
            string version = Path.GetFileName(VersionOrder.Newest(Directory.GetDirectories(shared).Where(d => Path.GetFileName(d).StartsWith("10.", StringComparison.Ordinal)))
                ?? throw new Xunit.Sdk.XunitException($"{shared} holds no .NET 10, which the program runs on"));
            string fxr = VersionOrder.Newest(Directory.GetDirectories(Path.Combine(real, "host", "fxr")))!;
            string runtime = Path.Combine(root, "shared", "Microsoft.NETCore.App", version);
            CopyFolder(Path.Combine(shared, version), runtime);
            CopyFolder(fxr, Path.Combine(root, "host", "fxr", Path.GetFileName(fxr)));
            string dbi = PathNames.Canonical(Assert.Single(Directory.GetFiles(runtime), f => Path.GetFileName(f) is "mscordbi.dll" or "libmscordbi.dylib" or "libmscordbi.so"));
            File.Delete(dbi);
            File.WriteAllText(dbi, "not a library\n");

            ProcessStartInfo start = ChildProcesses.Command(Debuggees.Apphost("PassengerCases"), ["flood"]);
            foreach (string variable in start.Environment.Keys.Where(k => k.StartsWith(RuntimeVariables.Root, StringComparison.Ordinal)).ToList())
            {
                start.Environment.Remove(variable);
            }
            start.Environment[RuntimeVariables.Root] = root;
            start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
            start.RedirectStandardOutput = true;
            Process program = ChildProcesses.Start(start);
            try
            {
                _ = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
                await using DebugSession host = DebugSession.ForAttach(testOutputHelper, program);
                await host
                    .InitializeAsync()
                    .AttachAsync(program.Id)
                    .WaitForInitializedEvent();
                DapException failed = await Assert.ThrowsAsync<DapException>(() => host.ConfigurationDoneAsync());
                // The refusal's own words around the loader's reason, which only the system words.
                string[] around = DebuggerWords.DebuggingLibraryRefused(library: dbi, why: Words.Verbatim("\n")).English.Split('\n');
                Assert.True(around.Length == 2 && around.All(part => failed.Reason.Contains(part, StringComparison.Ordinal))
                    && failed.Reason.IndexOf(around[0], StringComparison.Ordinal) < failed.Reason.LastIndexOf(around[1], StringComparison.Ordinal),
                    $"An attach to a program whose runtime's DBI the loader refuses failed saying \"{failed.Reason}\", not which library and why");
            }
            finally
            {
                ChildProcesses.Kill(program);
            }
        }
        finally
        {
            TestFolders.Delete(root);
        }

        static void CopyFolder(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
            {
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            }
            foreach (string folder in Directory.GetDirectories(from))
            {
                CopyFolder(folder, Path.Combine(to, Path.GetFileName(folder)));
            }
        }
    }

    /// <summary>As above, for a program whose runtime opens its diagnostic port only after the attach has ended, as one a
    /// busy machine starts late does: the end waits for the port and lets the program go once it is there.</summary>
    private async Task A_program_held_at_its_start_whose_runtime_starts_after_its_attach_ended_runs_on()
    {
        // A second after it starts, so the attach ends before the runtime is there.
        (Process program, StreamReader output) = StartedLate(TimeSpan.FromSeconds(1));
        using Process ends = program;
        try
        {
            Task<string> written = output.ReadToEndAsync(TestContext.Current.CancellationToken);
            await using DebugSession host = DebugSession.ForAttach(testOutputHelper, program);
            await host
                .InitializeAsync()
                .AttachAsync(program.Id)
                .WaitForInitializedEvent();

            Assert.True(await host.DisconnectAsync(DebugSession.RequestLimit), "The disconnect was not answered");
            Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30).Scaled()), "The program whose runtime started after its attach ended was left held at its start");
            Assert.Equal("child ran", Debuggees.HeldWrote(await written));
        }
        finally
        {
            ChildProcesses.Kill(program);
        }
    }

    /// <summary>A program held at its start whose runtime has not opened its diagnostic port by the time its let-go gives up
    /// (here as long as the test lasts, the adapter's waits a tenth as long) is told in the console as left
    /// waiting, with what ends the wait, rather than left held unsaid.</summary>
    private async Task A_program_held_at_its_start_that_its_attachs_end_could_not_let_go_is_told_as_still_waiting()
    {
        (Process program, _) = StartedLate(late: null);
        using Process ends = program;
        try
        {
            await using DebugSession host = DebugSession.ForAttach(testOutputHelper, program, new Dictionary<string, string> { [Passenger.Core.Waits.ScaleVariable] = "0.1" });
            await host
                .InitializeAsync()
                .AttachAsync(program.Id)
                .WaitForInitializedEvent();

            Assert.True(await host.DisconnectAsync(DebugSession.RequestLimit), "The disconnect was not answered");
            OutputEvent told = await host.WaitForEvent<OutputEvent>(o => o.Output.Contains($"Process {program.Id} was not let go", StringComparison.Ordinal));
            Assert.True(told.Category == DapOutputCategories.Console && told.Output.Contains("waits there until a debugger attaches to it or it is stopped", StringComparison.Ordinal),
                $"The program left held was told as: {told.Category}: {told.Output}");
        }
        finally
        {
            Passenger.Core.ChildProcesses.Kill(program);
        }
    }

    /// <summary>PassengerCases started to be held at its start, whose runtime starts only after <paramref name="late"/> in the
    /// process attached to, or not while the test lasts: a shell that becomes it then, and on Windows, which has no exec, its
    /// own first thread held till then. The caller ends it.</summary>
    private static (Process Program, StreamReader Output) StartedLate(TimeSpan? late)
    {
        string program = Debuggees.Apphost("PassengerCases");
        ProcessStartInfo start = OperatingSystem.IsWindows() ? ChildProcesses.Command(program, ["child"])
            : ChildProcesses.Command("/bin/sh", ["-c", string.Create(CultureInfo.InvariantCulture, $"sleep {late?.TotalSeconds ?? 60} && exec \"$0\" child"), program]);
        start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
        start.RedirectStandardOutput = true;
        if (!OperatingSystem.IsWindows())
        {
            Process shell = ChildProcesses.Start(start);
            return (shell, shell.StandardOutput);
        }
        PipedProcess held = OwnDesktop.Start(start, suspended: true);
        if (late is { } until)
        {
            IdeErrors.Observe(Waiting.Apart(() =>
            {
                Waiting.For(until, "the runtime of the program attached to is to start late");
                held.Resume();
            }));
        }
        return (held.Process, held.Output!);
    }

    private async Task An_attach_to_a_program_that_is_not_dotnet_fails_its_configurationDone_saying_why()
    {
        Process other = Debuggees.NotDotnet();
        await using DebugSession host = DebugSession.ForAttach(testOutputHelper, other);
        await host
            .InitializeAsync()
            .AttachAsync(other.Id)
            .WaitForInitializedEvent();

        DapException failed = await Assert.ThrowsAsync<DapException>(() => host.ConfigurationDoneAsync());
        Assert.Contains($"Could not attach to process {other.Id}", failed.Reason, StringComparison.Ordinal);
        Assert.Contains("not a .NET program", failed.Reason, StringComparison.Ordinal);
        Assert.True(DotnetProcesses.Runs(other), "The attach that failed ended the program it could not take hold of");
    }

    /// <summary>An attach whose let-go meets a diagnostic port that fails as it is asked (here a socket at a path longer than
    /// an address holds, which the diagnostics client throws for as it names it) fails its configurationDone saying why, and
    /// its end tells the program was not let go, rather than the port's fault passing both.</summary>
    private async Task An_attach_whose_diagnostic_port_fails_as_it_is_asked_says_why_and_that_the_program_was_not_let_go()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' diagnostic port is a named pipe, with no socket path to be too long");
        Process other = Debuggees.NotDotnet();
        string socket = Path.Combine(Path.GetTempPath(), $"dotnet-diagnostic-{other.Id}-{new string('7', 120)}-socket");
        File.WriteAllBytes(socket, []);
        try
        {
            await using DebugSession host = DebugSession.ForAttach(testOutputHelper, other);
            await host
                .InitializeAsync()
                .AttachAsync(other.Id)
                .WaitForInitializedEvent();

            DapException failed = await Assert.ThrowsAsync<DapException>(() => host.ConfigurationDoneAsync());
            Assert.Contains($"Could not attach to process {other.Id}", failed.Reason, StringComparison.Ordinal);
            OutputEvent told = await host.WaitForEvent<OutputEvent>(o => o.Output.Contains($"Process {other.Id} was not let go", StringComparison.Ordinal));
            Assert.True(told.Category == DapOutputCategories.Console, $"The program left held was told as: {told.Category}: {told.Output}");
        }
        finally
        {
            File.Delete(socket);
        }
    }
}
