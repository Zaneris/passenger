using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Every way a debug session ends leaving nothing running: Stop, the window's close, a debugger that dies or
/// is killed; and Attach to Process, whose program runs on once let go. Debugged, and the console's answers timed, so
/// run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerSessionEndTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerSessionEndTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerSessionEndTests Again() => new(Shared, Restored);

    /// <summary>A debugger dying with an exception leaves the window up with its words; one killed while its program
    /// is paused takes the program with it; closing the window while debugging leaves no program, debugger or language
    /// server; Debug Tests whose host the debugger cannot attach to ends saying why; Stop ends a session whose program
    /// is still starting; Debug again and Stop end what a debugged program started with it.</summary>
    [AvaloniaFact]
    public async Task A_debug_session_ends_whole_however_it_ends_leaving_nothing_running()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("debug tests with a test host the debugger cannot attach to ends the session saying why", () => Debug_tests_with_a_test_host_the_debugger_cannot_attach_to_ends_the_session_saying_why(window));
            ResetWindow(window);
            Flow.Step("stop ends a debug session whose program is still starting and the program with it", () => Stop_ends_a_debug_session_whose_program_is_still_starting_and_the_program_with_it(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("a debugger that dies with an exception leaves the window up with its words in the console and the log", Again, t =>
        {
            t.A_debugger_that_dies_with_an_exception_leaves_the_window_up_with_its_words_in_the_console_and_the_log();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("a debugger killed while its program is paused takes the program with it", Again, t =>
        {
            t.A_debugger_killed_while_its_program_is_paused_takes_the_program_with_it();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("closing the window while debugging leaves no program debugger or language server running", Again, t =>
        {
            t.Closing_the_window_while_debugging_leaves_no_program_debugger_or_language_server_running();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("debug again and stop end what a debugged program started with it", () => Debug_again_and_stop_end_what_a_debugged_program_started_with_it(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>Attach to Process lists .NET programs alone, stops one started outside Passenger at a breakpoint it
    /// then reaches and Detach leaves it running to its end; closing the window while attached lets go of the program,
    /// which runs on.</summary>
    [AvaloniaFact]
    public async Task Attach_to_Process_stops_a_program_started_elsewhere_and_lets_it_go_running()
    {
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("attach to process lists dotnet programs alone", Again, t =>
        {
            t.Attach_to_process_lists_dotnet_programs_alone();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("attach to process stops a program started outside passenger at a breakpoint it then reaches and detach leaves it running to its end", Again, t =>
        {
            t.Attach_to_process_stops_a_program_started_outside_passenger_at_a_breakpoint_it_then_reaches_and_detach_leaves_it_running_to_its_end();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionEndTests>("closing the window while attached lets go of the program which runs on", Again, t =>
        {
            t.Closing_the_window_while_attached_lets_go_of_the_program_which_runs_on();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    private void A_debugger_that_dies_with_an_exception_leaves_the_window_up_with_its_words_in_the_console_and_the_log()
    {
        // A folder in the engine log's place kills the adapter as it starts, its stack trace on standard error.
        string folderForLog = TestFolders.Create("engine-log-");
        string? engineLog = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable);
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, folderForLog);
        try
        {
            MainWindow window = Open();
            // This session's debugger, by its process: another test's may have ended in the run's log before.
            int adapter = 0;
            window.Debugger.StateChanged += (_, _) => adapter = window.Debugger.Session?.AdapterProcessId ?? adapter;
            Ui.Run(window, AppActions.Debug);
            Assert.True(adapter != 0, $"Debug started no debugger: {window.Status}");
            string ended = $"Passenger's debugger (process {adapter}) stopped";
            Ui.WaitFor(() => Ui.IdeLog().Contains(ended, StringComparison.Ordinal), "the debugger's end in the IDE's log");

            Assert.True(window.IsVisible, "The IDE went down with its debugger");
            Assert.False(window.Debugger.IsDebugging);
            Assert.Contains("Could not debug", window.Status, StringComparison.Ordinal);
            // Every line of the stack trace, to its last frame: a line that failed on the wrong thread would end the reading.
            string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.Contains("Unhandled exception. System.UnauthorizedAccessException", console, StringComparison.Ordinal);
            Assert.Contains("at Program.<Main>", console, StringComparison.Ordinal);
            Assert.True(console.Contains(window.Status!, StringComparison.Ordinal), $"Why the program could not be debugged is in the status bar alone, which cuts it short: {window.Status}\n{console}");
            string log = Ui.IdeLog();
            log = log[log.IndexOf(ended, StringComparison.Ordinal)..];
            Assert.Contains("UnauthorizedAccessException", log, StringComparison.Ordinal);
            Assert.Contains("at Program.<Main>", log, StringComparison.Ordinal);
            string debuggerLog = Ui.Shared(Path.Combine(IdeErrors.LogFolder, "dap.log"));
            Assert.Contains("Unhandled exception. System.UnauthorizedAccessException", debuggerLog, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, engineLog);
        }
    }

    private void A_debugger_killed_while_its_program_is_paused_takes_the_program_with_it()
    {
        string started = Path.Combine(TestFolders.Create("debuggee-"), "program.pid");
        MainWindow window = OpenSleeper(started, languageServer: false);
        OwnProcess debuggee = default;
        OwnProcess adapter = default;
        try
        {
            window.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the program to stop at the breakpoint");
            debuggee = OwnProcess.Of(Running(window, started));
            adapter = OwnProcess.Of(window.Debugger.Session!.AdapterProcessId);

            // The debugger alone, as a crash ends it: what it started is left to whatever ends it next.
            adapter.Kill(alone: true);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end with its debugger");
            Assert.True(Processes.Gone(debuggee.Id), "The debugger died and the IDE left the program it launched running, held at its breakpoint, until the IDE closed");
            Assert.Contains("the debugger itself stopped", window.Status, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            debuggee.Kill();
            adapter.Kill();
        }
    }

    private void Closing_the_window_while_debugging_leaves_no_program_debugger_or_language_server_running()
    {
        string started = Path.Combine(TestFolders.Create("debuggee-"), "program.pid");
        // A server of the window's own, which its close is to end, not one it would leave for the next window.
        MainWindow window = OpenSleeper(started, languageServer: true);
        OwnProcess debuggee = default;
        OwnProcess adapter = default;
        int server = window.CSharpService?.Session?.Server.ProcessId ?? throw new InvalidOperationException("The language server did not start");
        try
        {
            StartDebugging(window);
            debuggee = OwnProcess.Of(Running(window, started));
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, "the session to say the program runs");
            adapter = OwnProcess.Of(window.Debugger.Session!.AdapterProcessId);
            window.Close();

            // The IDE's process waits for these before it ends, a few seconds at most.
            Assert.True(Ui.Ended(window), "The window closed without ending what it started within its limit, so the IDE's process would not end");
            Assert.True(Processes.Gone(debuggee.Id), "After the window closed, the program being debugged went on running");
            Assert.True(Processes.Gone(adapter.Id), "After the window closed, the debugger went on running");
            Assert.True(Processes.Gone(server), "After the window closed, the language server went on running until the IDE's own end");
        }
        finally
        {
            debuggee.Kill();
            adapter.Kill();
        }
    }

    /// <summary>Run as a window test is, on a dispatcher that goes when its run ends, and looked at after: whatever the
    /// window left waiting on that dispatcher is never come back to, and a request it waited on that failed later would be
    /// an error for the finalizer to report into whichever test ran then.</summary>
    [Fact]
    public async Task Stop_and_the_windows_close_on_a_program_the_debugger_cannot_end_leave_no_failed_request_once_the_windows_loop_is_gone()
    {
        string started = Path.Combine(TestFolders.Create("debuggee-"), "program.pid");
        List<DapException> unheard = [];
        EventHandler<UnobservedTaskExceptionEventArgs> finalized = (_, e) =>
        {
            lock (unheard)
            {
                unheard.AddRange(e.Exception.InnerExceptions.OfType<DapException>());
            }
        };
        TaskScheduler.UnobservedTaskException += finalized;
        OwnProcess debuggee = default;
        OwnProcess adapter = default;
        try
        {
            Task? ends = null;
            await OpenWindows.InAppApartAsync(() =>
            {
                // No language server: nothing it starts on this dispatcher is left for a later window to take up.
                MainWindow window = OpenSleeper(started, languageServer: false);
                StartDebugging(window);
                debuggee = OwnProcess.Of(Running(window, started));
                Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, "the session to say the program runs");
                adapter = OwnProcess.Of(window.Debugger.Session!.AdapterProcessId);
                // Stopped where it stands, it answers neither Stop nor the close, which kills both after its limit.
                debuggee.Suspend("The program");
                window.Perform(AppActions.Stop);
                window.Close();
                ends = window.Ended;
            });
            Task ended = ends ?? throw new InvalidOperationException("The window closed with no end to wait for");

            Assert.True(await Waiting.Within(ended, MainWindow.EndLimit + TimeSpan.FromSeconds(5).Scaled(), TestContext.Current.CancellationToken, scaled: false),
                "The window closed without ending what it started within its limit, so the IDE's process would not end");
            Assert.True(Processes.Gone(adapter.Id), "After the window closed, the debugger went on running");
            Assert.True(Processes.Gone(debuggee.Id), "After the window closed, the program being debugged went on running");
            // A task nobody came back for is heard of when the collector finalizes it.
            for (int i = 0; i < 20; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Waiting.For(TimeSpan.FromMilliseconds(100), "for a task nobody came back for to be finalized and heard of, were there one");
            }
            lock (unheard)
            {
                Assert.True(unheard.Count == 0, "A request to the debugger failed once the window's loop was gone, with nothing left to hear it, so the IDE "
                    + $"would report it as an error into whatever ran next: {string.Join("; ", unheard.Select(e => e.Message))}");
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= finalized;
            debuggee.Kill();
            adapter.Kill();
        }
    }

    private static void Debug_tests_with_a_test_host_the_debugger_cannot_attach_to_ends_the_session_saying_why(MainWindow window)
    {
        // What VSTest hands the IDE to attach to, here a host with no .NET in it.
        using Process host = Debugging.Helpers.Debuggees.NotDotnet();
        try
        {
            Task<bool> attached = window.Tests.AttachDebugger!(host.Id, null, null);
            Assert.False(Ui.Await(attached, "the attach to give up", TimeSpan.FromSeconds(30)), "The IDE told VSTest the debugger had hold of a test host it could not attach to");
            Assert.False(window.Debugger.IsDebugging, "The session went on after its attach failed, saying the tests run");
            Assert.Contains($"Could not debug Tests: Could not attach to process {host.Id}", window.Status, StringComparison.Ordinal);
            Assert.Contains("not a .NET program", window.Status, StringComparison.Ordinal);
        }
        finally
        {
            ChildProcesses.Kill(host);
        }
    }

    /// <summary>A program started outside Passenger, as a terminal starts one, waiting for a line: Attach to Process
    /// lists it, its process id typed narrows the list to the programs that show it (its own, and any whose id or
    /// command line has it inside), its row chosen and Enter attaches; Detach lets it go still waiting, and Reattach to
    /// Process takes hold of it again; then the line it reads brings it to the breakpoint, and Detach leaves it running
    /// on past the breakpoint to its end, reading and writing as it would have undebugged.</summary>
    private void Attach_to_process_stops_a_program_started_outside_passenger_at_a_breakpoint_it_then_reaches_and_detach_leaves_it_running_to_its_end()
    {
        string source = PathNames.Canonical(Debugging.Helpers.Debuggees.Source("ReadsInputConsoleApp", "Program.cs"));
        int line = Debugging.Helpers.Debuggees.Line("ReadsInputConsoleApp", "Console.WriteLine") - 1;
        ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost("ReadsInputConsoleApp"), []);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        using Process program = ChildProcesses.Start(start);
        Task<string> output = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            // Running, as a program a person attaches to is: its runtime has opened what a debugger attaches through.
            Ui.WaitFor(() => DotnetProcesses.List().Any(p => p.Id == program.Id), "the program's runtime to start");
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFile(source);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(line, 4));
            Ui.Run(window, AppActions.ToggleBreakpoint);

            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            DotnetProcess listed = Assert.Single(dialog.Shown, p => p.Id == program.Id);
            Assert.Equal(OperatingSystem.IsWindows() ? "ReadsInputConsoleApp.exe" : "ReadsInputConsoleApp", listed.Name);
            Assert.Contains("ReadsInputConsoleApp", listed.CommandLine, StringComparison.Ordinal);
            Assert.True(listed.IsMine && listed.User.Length > 0, $"The program the person started was listed as {(listed.IsMine ? "theirs" : "another user's")}, user '{listed.User}'");
            ChooseById(dialog, program.Id);
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, "the debugger to attach to the program");
            Assert.Empty(window.OwnedWindows.OfType<AttachToProcessDialog>());
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Debug), "Attaching left the Debug window closed");
            Assert.Equal("ReadsInputConsoleApp: running", window.Status);

            Assert.True(window.Perform(AppActions.Detach), "Detach could not run on the program attached to");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go of the program");
            Assert.Equal("Detached from ReadsInputConsoleApp, which runs on", window.Status);
            Assert.True(DotnetProcesses.Runs(program), "Detach ended the program it let go of");
            Ui.Run(window, AppActions.ReattachToProcess);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, "Reattach to Process to attach to the program again");

            program.StandardInput.WriteLine("hello");
            program.StandardInput.Flush();
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Value(window, "line") is not null, "the program to stop at the breakpoint");
            Assert.Equal("\"hello\"", Value(window, "line"));
            Assert.Contains(new LineMark(line, LineMarkKind.ExecutionPoint), editor.LineMarks);

            Assert.True(window.Perform(AppActions.Detach), "Detach could not run on the paused program");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugger to let go of the paused program");
            Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30)), "The program let go of at its breakpoint never ran on to its end");
            if (program.ExitCode != 0 && OperatingSystem.IsWindows() && System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.X64)
            {
                // Its copy with CET's shadow stacks off, let go the same way, says whether they are what ended it.
                string unshadowed = LetGoAtBreakpoint(window, "ReadsInputConsoleAppNoCet");
                Assert.Fail($"The program let go of at its breakpoint ended with exit code 0x{program.ExitCode:X8}; its copy built with CetCompat=false, let go the same way, {unshadowed}");
            }
            Assert.Equal(0, program.ExitCode);
            Assert.Equal("read: hello", Ui.Await(output, "the program's output to its end").Trim());
            Assert.DoesNotContain(editor.LineMarks, m => m.Kind == LineMarkKind.ExecutionPoint);
            window.Close();
        }
        finally
        {
            ChildProcesses.Kill(program);
        }
    }

    /// <summary>Attach to Process lists the .NET programs running and nothing else: not a program with no .NET in it, not
    /// Passenger itself, and not a process that took the number of a .NET program which crashed and left its debugger
    /// pipes behind; a program's command line shows with its secrets masked, and what the search finds of none says so.</summary>
    private void Attach_to_process_lists_dotnet_programs_alone()
    {
        using Process other = Debugging.Helpers.Debuggees.NotDotnet();
        ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost("LoopingConsoleApp"), ["sleep", "--Password=hunter2-in-a-row", "--ApiKey=sk-live-123456"]);
        start.RedirectStandardOutput = true;
        using Process looping = ChildProcesses.Start(start);
        // What a .NET program that crashed would leave in the temporary folder, under a number the other has since.
        string left = Path.Combine(Path.GetTempPath(), $"clr-debug-pipe-{other.Id}-1-in");
        if (!OperatingSystem.IsWindows())
        {
            File.WriteAllText(left, string.Empty);
        }
        try
        {
            Assert.Equal("looping", looping.StandardOutput.ReadLine());
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            Ui.Settle();
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            Assert.Contains(dialog.Shown, p => p.Id == looping.Id && p.Program == "LoopingConsoleApp");
            Assert.DoesNotContain(dialog.Shown, p => p.Id == other.Id);
            Assert.DoesNotContain(dialog.Shown, p => p.Id == Environment.ProcessId);

            // Other programs may show its id, so the search's word for none is asked with words no program shows.
            dialog.KeyTextInput(other.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Ui.Settle();
            Assert.DoesNotContain(dialog.Shown, p => p.Id == other.Id);

            dialog.Search.SelectAll();
            dialog.KeyTextInput("--ApiKey");
            Ui.Settle();
            Control row = Ui.Row(dialog.GetVisualDescendants().OfType<ListBox>().Single(), Assert.Single(dialog.Rows, r => r.Process?.Id == looping.Id));
            TextBlock line = row.GetVisualDescendants().OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 3);
            string masked = $" sleep --Password={Passenger.App.Containers.ContainerSecrets.Masked} --ApiKey={Passenger.App.Containers.ContainerSecrets.Masked}";
            string shown = $"{line.Text}\n{ToolTip.GetTip(line)}";
            Assert.True(line.Text?.Contains(masked, StringComparison.Ordinal) == true && ToolTip.GetTip(line) is string tip && tip.Contains(masked, StringComparison.Ordinal)
                && !shown.Contains("hunter2", StringComparison.Ordinal) && !shown.Contains("sk-live", StringComparison.Ordinal),
                $"Attach to Process showed the program's command line in its row and tip as:\n{shown}");
            string nothing = $"no-program-{Guid.NewGuid():N}";
            dialog.Search.SelectAll();
            dialog.KeyTextInput(nothing);
            Ui.Settle();
            Assert.Empty(dialog.Shown);
            Assert.Equal($"No .NET process matches '{nothing}'", dialog.Placeholder);
            // The first Escape empties the search, the second cancels.
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.Settle();
            Assert.True(dialog.IsVisible && string.IsNullOrEmpty(dialog.Search.Text), "Escape with a search typed in Attach to Process cancelled it, or left the search");
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.Settle();
            Assert.Empty(window.OwnedWindows.OfType<AttachToProcessDialog>());
            Assert.False(window.Debugger.IsDebugging, "Cancelling Attach to Process attached to something");
            window.Close();
        }
        finally
        {
            File.Delete(left);
            ChildProcesses.Kill(looping);
            ChildProcesses.Kill(other);
        }
    }

    /// <summary>A program attached to ran before Passenger did: closing the window lets go of it, as Detach does, and it
    /// runs on, where a program the debugger started ends with the window.</summary>
    private void Closing_the_window_while_attached_lets_go_of_the_program_which_runs_on()
    {
        ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost("LoopingConsoleApp"), ["sleep"]);
        start.RedirectStandardOutput = true;
        using Process looping = ChildProcesses.Start(start);
        OwnProcess adapter = default;
        try
        {
            Assert.Equal("looping", looping.StandardOutput.ReadLine());
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            Ui.Settle();
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            dialog.Choose(looping.Id);
            dialog.Attach();
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, "the debugger to attach to the program");
            adapter = OwnProcess.Of(window.Debugger.Session!.AdapterProcessId);
            window.Close();

            Assert.True(Ui.Ended(window), "The window closed without letting go of what it attached to within its limit");
            Assert.True(Processes.Gone(adapter.Id), "After the window closed, the debugger went on running");
            Assert.False(looping.WaitForExit(TimeSpan.FromSeconds(2)), "Closing the window ended a program it had only attached to");
        }
        finally
        {
            ChildProcesses.Kill(looping);
            adapter.Kill();
        }
    }

    /// <summary>A debuggee built from ReadsInputConsoleApp's Program.cs, started outside Passenger, attached to through
    /// Attach to Process, brought by a line to the breakpoint the window has on its source and let go there with
    /// Detach: how it ended, in words for a failure message.</summary>
    private static string LetGoAtBreakpoint(MainWindow window, string debuggee)
    {
        ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost(debuggee), []);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        using Process program = ChildProcesses.Start(start);
        Task<string> output = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            Ui.WaitFor(() => DotnetProcesses.List().Any(p => p.Id == program.Id), $"{debuggee}'s runtime to start");
            AttachToProcessDialog dialog = OpenAttachToProcess(window);
            ChooseById(dialog, program.Id);
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running }, $"the debugger to attach to {debuggee}");
            program.StandardInput.WriteLine("hello");
            program.StandardInput.Flush();
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, $"{debuggee} to stop at the breakpoint");
            Assert.True(window.Perform(AppActions.Detach), $"Detach could not run on {debuggee}");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, $"the debugger to let go of {debuggee}");
            return program.WaitForExit(TimeSpan.FromSeconds(30))
                ? $"ended with exit code 0x{program.ExitCode:X8}, having written '{Ui.Await(output, $"{debuggee}'s output to its end").Trim()}'"
                : "never ran on to its end";
        }
        finally
        {
            ChildProcesses.Kill(program);
        }
    }

    /// <summary>A program's process id typed into Attach to Process's search, as a person finds it: the rows left are those
    /// that show it, its own among them and any other whose id or command line has it inside (10328 for 328), so its own is
    /// chosen by its id, as a person clicks it.</summary>
    private static void ChooseById(AttachToProcessDialog dialog, int processId)
    {
        dialog.KeyTextInput(processId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Ui.Settle();
        Assert.Contains(processId, dialog.Shown.Select(p => p.Id));
        dialog.Choose(processId);
        Assert.Equal(processId, dialog.Chosen?.Id);
    }

    /// <summary>Attach to Process from its keys, once it has listed the programs.</summary>
    private static AttachToProcessDialog OpenAttachToProcess(MainWindow window)
    {
        Ui.Run(window, AppActions.AttachToProcess);
        AttachToProcessDialog dialog = Assert.Single(window.OwnedWindows.OfType<AttachToProcessDialog>());
        Ui.WaitFor(() => dialog.Listed.IsCompleted, "Attach to Process to list the .NET programs");
        Assert.Same(dialog.Search, dialog.FocusManager?.GetFocusedElement());
        return dialog;
    }

    /// <summary>A program debugged in the Debug window's console that started another has it ended with it, by Debug again
    /// before the next starts, then by Stop, as Run's Stop ends what a program started: the debugger ends the program
    /// alone, and what it started would run on, holding the port an app's dev server holds.</summary>
    private void Debug_again_and_stop_end_what_a_debugged_program_started_with_it(MainWindow window)
    {
        SelectCase(window, "child-process", "ChildProcess.cs");
        window.ApplySettings(window.Settings with { AskBeforeRerun = false });
        string Said() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        int? Child(DebugSession? past) => window.Debugger.Session is { } now && now != past
            && Said().Split('\n').LastOrDefault(l => l.StartsWith("child ", StringComparison.Ordinal)) is { } line ? int.Parse(line["child ".Length..], System.Globalization.CultureInfo.InvariantCulture) : null;
        OwnProcess first = default;
        OwnProcess second = default;
        try
        {
            StartDebugging(window);
            WaitDebugging(window, () => Child(null) is not null, "the debugged program to start its child");
            DebugSession going = window.Debugger.Session!;
            first = OwnProcess.Of(Child(null)!.Value);
            Assert.True(Processes.IsRunning(first.Id), "The debugged program's child is not running");

            StartDebugging(window);
            WaitDebugging(window, () => Child(going) is { } next && next != first.Id, "the program debugged again to start its child");
            second = OwnProcess.Of(Child(going)!.Value);
            Assert.False(Processes.IsRunning(first.Id), $"Debug again started the program while the child its last run started still ran: {Processes.Describe(first.Id)}");

            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            Assert.True(Processes.Gone(second.Id), $"Stop left the debugged program's child running: {Processes.Describe(second.Id)}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { AskBeforeRerun = new AppSettings().AskBeforeRerun });
            first.Kill();
            second.Kill();
        }
    }

    /// <summary>A debug session is Stop's from its first moment: one whose program's runtime is slow to start (here
    /// held at its start, a diagnostic port of the test's own) shows Stop on the toolbar and in the Debug window while
    /// the debugger waits, and Stop ends it at once, the program and the debugger with it, the Debug window and the
    /// status bar saying it was stopped.</summary>
    private void Stop_ends_a_debug_session_whose_program_is_still_starting_and_the_program_with_it(MainWindow window)
    {
        using Debugging.Helpers.StartHold hold = new();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum held",
            Project = Path.Combine(PathNames.Canonical(Folder), "Sum.csproj"),
            Environment = new Dictionary<string, string>(hold.Environment),
        }], "Sum held");
        Task<int> held = hold.Held(TimeSpan.FromMinutes(3));
        OwnProcess program = default;
        OwnProcess adapter = default;
        try
        {
            // Not settled: the start holds the window's background work for as long as the debugger waits for the program.
            Assert.True(window.Perform(AppActions.Debug), $"Debug did not start: {Ui.Said(window)}");
            program = OwnProcess.Of(Ui.AwaitPumped(held, "the build, then the program's runtime to come to the hold", TimeSpan.FromMinutes(3)));
            Assert.True(window.Debugger.Session is not null, $"The debugger waited for the program to start with no session for Stop to end: the status bar said \"{window.Status}\"");
            DebugSession starting = window.Debugger.Session!;
            adapter = OwnProcess.Of(starting.AdapterProcessId);
            Assert.Equal(DebugState.Starting, starting.State);
            Assert.True(window.FindControl<Button>("StopButton")!.IsEnabled, "The toolbar's Stop could not be clicked while the debugger waited for the program to start");
            Button stop = window.DebugWindow.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) is string tip && tip.StartsWith("Stop", StringComparison.Ordinal));
            Assert.True(stop.IsEnabled, "The Debug window's Stop was greyed while the debugger waited for the program to start");

            // Not settled: without Stop the start would hold the background work for good.
            Ui.Click(stop, settle: false);
            try
            {
                Ui.PumpUntil(() => window.Debugger.Session is null && !Processes.IsRunning(program.Id), "Stop to end the starting session and its program", TimeSpan.FromSeconds(15));
            }
            catch (TimeoutException waited)
            {
                throw new TimeoutException($"{waited.Message}. {Debugged(window)}", waited);
            }
            Assert.True(Processes.Gone(adapter.Id), $"Stop left the debugger running: {Processes.Describe(adapter.Id)}");
            Assert.Equal("Debugging Sum held was stopped as it started", window.Status);
            Assert.Contains("Debugging Sum held was stopped as it started", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
            Assert.False(window.FindControl<Button>("StopButton")!.IsEnabled, "The toolbar's Stop could still be clicked once the session ended");
            Assert.False(stop.IsEnabled, "The Debug window's Stop stayed once the session ended");
        }
        finally
        {
            program.Kill();
            adapter.Kill();
        }
    }
}
