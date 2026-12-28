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

/// <summary>A debug session from its start to its end: Run and Debug of one configuration, the program's console and
/// terminal, Attach to Process, and every way it ends leaving nothing running. Debugged, and the console's answers
/// timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerSessionTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerSessionTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerSessionTests Again() => new(Shared, Restored);

    /// <summary>What is typed into the Debug console is the program's input and Pause stops it in its loop; 100,000
    /// coloured lines show in their colours within the console's limit; debugged in the terminal a program stops on
    /// Main's first line, reads what is typed there and Stop ends it and what it started; a program needing a terminal
    /// is offered one at its exception's stop.</summary>
    [AvaloniaFact]
    public async Task A_debugged_programs_console_takes_its_input_and_shows_its_output_and_a_terminal_is_offered_where_it_needs_one()
    {
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("what is typed into the debug console is the program's input and pause stops it where it is in its loop", () => What_is_typed_into_the_debug_console_is_the_programs_input_and_pause_stops_it_where_it_is_in_its_loop(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("debugging a program that prints 100000 coloured lines shows them in their colours free of colour codes within its limit", () => Debugging_a_program_that_prints_100000_coloured_lines_shows_them_in_their_colours_free_of_colour_codes_within_its_limit(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("what a program tells its debugger through Debug Trace and Debugger.Log shows faint in its console a burst of 10000 whole", () => What_a_program_tells_its_debugger_through_Debug_Trace_and_Debugger_Log_shows_faint_in_its_console_a_burst_of_10000_whole(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a program debugged needing a terminal is offered one at its stop on the exception and reads a key there", () => A_program_debugged_needing_a_terminal_is_offered_one_at_its_stop_on_the_exception_and_reads_a_key_there(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("debugged in the terminal a program stops on Main's first line reads what is typed there and stop ends it and what it started", Again, t =>
        {
            t.Debugged_in_the_terminal_a_program_stops_on_Mains_first_line_reads_what_is_typed_there_and_stop_ends_it_and_what_it_started();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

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
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("a debugger that dies with an exception leaves the window up with its words in the console and the log", Again, t =>
        {
            t.A_debugger_that_dies_with_an_exception_leaves_the_window_up_with_its_words_in_the_console_and_the_log();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("a debugger killed while its program is paused takes the program with it", Again, t =>
        {
            t.A_debugger_killed_while_its_program_is_paused_takes_the_program_with_it();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("closing the window while debugging leaves no program debugger or language server running", Again, t =>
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
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("attach to process lists dotnet programs alone", Again, t =>
        {
            t.Attach_to_process_lists_dotnet_programs_alone();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("attach to process stops a program started outside passenger at a breakpoint it then reaches and detach leaves it running to its end", Again, t =>
        {
            t.Attach_to_process_stops_a_program_started_outside_passenger_at_a_breakpoint_it_then_reaches_and_detach_leaves_it_running_to_its_end();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("closing the window while attached lets go of the program which runs on", Again, t =>
        {
            t.Closing_the_window_while_attached_lets_go_of_the_program_which_runs_on();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    /// <summary>A configuration is run, debugged and profiled with the same arguments, variable and working folder, and one
    /// loading a profiler of its own is told it records nothing; Run of a debugged configuration and Debug of a run one end
    /// the other first, as does either pressed while the other's start is under way, leaving one copy.</summary>
    [AvaloniaFact]
    public async Task Run_and_Debug_of_one_configuration_take_the_same_arguments_and_leave_one_copy_running()
    {
        string started = Path.Combine(TestFolders.Create("debuggee-"), "program.pid");
        MainWindow window = OpenSleeper(started, languageServer: false);
        try
        {
            Flow.Step("run of a debugged configuration and Debug of a run one each end it first leaving one copy", () => Run_of_a_debugged_configuration_and_Debug_of_a_run_one_each_end_it_first_leaving_one_copy(window, started));
            if (File.Exists(started))
            {
                File.Delete(started);
            }
            Flow.Step("run or Debug pressed as the other's start of a configuration is under way stops that start leaving one copy", () => Run_or_Debug_pressed_as_the_others_start_of_a_configuration_is_under_way_stops_that_start_leaving_one_copy(window, started));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerSessionTests>("a configuration is run debugged and profiled with the same arguments variable and working folder and one loading a profiler of its own records nothing saying why", Again, t =>
        {
            t.A_configuration_is_run_debugged_and_profiled_with_the_same_arguments_variable_and_working_folder();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    private void A_configuration_is_run_debugged_and_profiled_with_the_same_arguments_variable_and_working_folder()
    {
        string program = Write("Program.cs", "Console.WriteLine($\"seen [{string.Join(\"|\", args)}] {Environment.GetEnvironmentVariable(\"PASSENGER_SEEN\")} in {Environment.CurrentDirectory}\");\n");
        Write("Properties/launchSettings.json", """
            { "profiles": { "Seen": { "commandName": "Project", "commandLineArgs": "first \"second word\"", "workingDirectory": "work dir",
              "environmentVariables": { "PASSENGER_SEEN": "yes, seen" } },
              "Profiled": { "commandName": "Project", "environmentVariables": { "CORECLR_ENABLE_PROFILING": "1", "CORECLR_PROFILER": "{6F1C9A4E-2B7D-4E31-9C58-0A7B3D2E1F60}" } } } }
            """);
        string work = Path.GetDirectoryName(Write("work dir/.keep", string.Empty))!;
        string settings = TestFolders.Create("settings-");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(Folder);
        Ui.Settle();
        try
        {
            Assert.Equal("Sum: Seen", window.Configuration?.Name);
            string seen = $"seen [first|second word] yes, seen in {PathNames.Canonical(work)}";

            Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the run to end");
            string ran = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(ran.Contains(seen, StringComparison.Ordinal), $"Run did not give the program what Debug and Profile give it, {seen}:\n{ran}");

            Ui.Launched(window, window.DebugAsync(), "the debug session to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugged program to end");
            string debugged = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.True(debugged.Contains(seen, StringComparison.Ordinal), $"Debug did not give the program what Run and Profile give it, {seen}:\n{debugged}");

            Ui.Launched(window, window.ProfileAsync(), "the profiled run to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.ProfilerView.Snapshot is not null, "the profiled program to end", TimeSpan.FromMinutes(2));
            string profiled = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(profiled.Contains(seen, StringComparison.Ordinal), $"Profile did not give the program what Run and Debug give it, {seen}:\n{profiled}");

            // One whose variables load a .NET profiler of its own records nothing: its stop's Timeline and a step back say why.
            Assert.True(window.SelectConfiguration("Sum: Profiled"));
            window.OpenFile(program);
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Launched(window, window.DebugAsync(), "the debug session loading a profiler of its own to start", TimeSpan.FromMinutes(2));
            WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused }, "the stop at the breakpoint of the program loading a profiler of its own");
            Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
            EmptyState noMoments = ((Panel)window.DebugWindow.MomentsList.Parent!).Children.OfType<EmptyState>().Single();
            Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == Refusals.RecordsBesideProfiler.Shown && noMoments.Offered is null,
                () => $"the Timeline to say the program records nothing beside its own profiler, offering nothing, where it says {noMoments.Text} offering {noMoments.Offered}");
            Assert.Equal(Refusals.RecordsBesideProfiler.Shown, window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program loading a profiler of its own to end");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(settings);
        }
    }

    /// <summary>What is typed into the Debug console is the program's input; and Pause stops the program where it runs on in
    /// its loop, shown there.</summary>
    private void What_is_typed_into_the_debug_console_is_the_programs_input_and_pause_stops_it_where_it_is_in_its_loop(MainWindow window)
    {
        // Said by another thread once the loop has turned: said before it, a pause could find the program in its write.
        string file = SelectCase(window, "console-input-pause", "ConsoleInputPause.cs");
        int loopLine = LineIn(file, "while (true)");
        try
        {
            StartDebugging(window);
            Passenger.App.ToolWindows.OutputView console = window.BottomPanel.Debug.Console;
            Ui.WaitFor(() => console.Document.Snapshot.ToString().Contains("Name? ", StringComparison.Ordinal), "the program to ask");
            Ui.TypeToDebugged(window, "Ada");
            WaitDebugging(window, () => console.Document.Snapshot.ToString().Contains("looping", StringComparison.Ordinal), "the program to read the line and go on to its loop");
            Assert.Contains("Name? Ada\nread: Ada\n", console.Document.Snapshot.ToString(), StringComparison.Ordinal);

            window.Perform(AppActions.Pause);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the pause to be shown");
            Assert.InRange(window.BottomPanel.Debug.Frames[0].Line, loopLine + 1, loopLine + 5);
            Assert.Contains(window.EditorArea.CodeEditor.LineMarks, m => m.Kind == LineMarkKind.ExecutionPoint && m.Line >= loopLine && m.Line <= loopLine + 4);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
    }

    /// <summary>A program debugged prints 100,000 lines each in a colour of its own, then a line in .NET's console colour
    /// (with TERM set, as an IDE started from a terminal passes on): the Debug console keeps the end of them within its
    /// limit, free of colour codes, each line in its colour, .NET's too where it writes colours into a pipe once told.</summary>
    private void Debugging_a_program_that_prints_100000_coloured_lines_shows_them_in_their_colours_free_of_colour_codes_within_its_limit(MainWindow window)
    {
        SelectCase(window, "coloured-lines", "ColouredLines.cs");
        Passenger.App.ToolWindows.OutputView console = window.BottomPanel.Debug.Console;
        string Text() => console.Document.Snapshot.ToString();
        try
        {
            window.Perform(AppActions.Debug);
            Ui.PumpUntil(() => Text().Contains("printed", StringComparison.Ordinal), "the program to print its last line", TimeSpan.FromMinutes(2));

            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end");
            string text = Text();
            Assert.DoesNotContain("\u001b", text, StringComparison.Ordinal);
            Assert.DoesNotContain("[0m", text, StringComparison.Ordinal);
            Assert.Contains("\nline 99999\nprinted\n", text, StringComparison.Ordinal);
            Assert.True(text.Length <= Passenger.App.ToolWindows.OutputView.DefaultLimitKb * 1024, $"The console kept {text.Length} characters");
            Assert.Equal(TokenKeys.Terminal_Ansi5, ConsoleColoursTests.LookAt(console, "line 99999")?.Fore.Token);
            Assert.Equal(TokenKeys.Terminal_Ansi4, ConsoleColoursTests.LookAt(console, "line 99998")?.Fore.Token);
            if (!OperatingSystem.IsWindows())
            {
                // Windows' .NET sets a console's colours through the console alone, writing none into a pipe.
                Assert.Equal(TokenKeys.Terminal_Ansi6, ConsoleColoursTests.LookAt(console, "printed")?.Fore.Token);
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
    }

    /// <summary>What a program debugged in the Debug window tells its debugger (Debug, Trace, Debugger.Log) shows in its
    /// console faint and upright, apart from what it writes there itself and from a tracepoint's lines: a line for each
    /// message, its category before it where it gives one; a burst of 10,000 of them comes whole and in order by its end.</summary>
    private void What_a_program_tells_its_debugger_through_Debug_Trace_and_Debugger_Log_shows_faint_in_its_console_a_burst_of_10000_whole(MainWindow window)
    {
        // Its console's one line written once the debugger has had every message, so none comes between them.
        SelectCase(window, "debug-trace-burst", "DebugTraceBurst.cs");
        OutputView console = window.BottomPanel.Debug.Console;
        string Text() => console.Document.Snapshot.ToString();
        try
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended && Text().Contains("burst 9999\n", StringComparison.Ordinal)
                && Text().Contains("done\n", StringComparison.Ordinal), "the program to end with every line it told its debugger shown");
            string text = Text();
            Assert.True(text.Contains("Debug: to its debugger\ntraced\nSwitch: logged\nin two lines\n", StringComparison.Ordinal),
                $"The lines the program told its debugger are not each a line of the console, their category before them:\n{text[..Math.Min(text.Length, 2000)]}");
            int burst = text.IndexOf("burst 0\n", StringComparison.Ordinal);
            string expected = string.Concat(Enumerable.Range(0, 10_000).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"burst {i}\n")));
            Assert.True(burst >= 0 && string.CompareOrdinal(text, burst, expected, 0, expected.Length) == 0,
                $"The burst of 10,000 lines did not come whole and in order: {(burst < 0 ? "no first line" : $"from its first line the console shows \"{text[burst..Math.Min(text.Length, burst + 300)]}\"")}");
            Assert.True(ConsoleColoursTests.LookAt(console, "burst 9999") is { Opacity: < 1, Style: LookStyle.None } && ConsoleColoursTests.LookAt(console, "done") is null,
                $"A line told the debugger was drawn {ConsoleColoursTests.LookAt(console, "burst 9999")}, the program's own {ConsoleColoursTests.LookAt(console, "done")}");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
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

    /// <summary>A configuration started again ends what runs of it first, whichever of Run and Debug started it: Run of the
    /// one debugged ends the debugged program and its session, Debug of the one Run runs ends that run, one copy running
    /// after each.</summary>
    private static void Run_of_a_debugged_configuration_and_Debug_of_a_run_one_each_end_it_first_leaving_one_copy(MainWindow window, string started)
    {
        List<OwnProcess> programs = [];
        try
        {
            StartDebugging(window);
            int debugged = Running(window, started);
            programs.Add(OwnProcess.Of(debugged));
            File.Delete(started);

            Ui.Launched(window, window.RunAsync(), "Run of the configuration debugged");
            int run = Processes.WrittenId(started, "Run's program to start");
            programs.Add(OwnProcess.Of(run));
            Assert.True(Processes.Gone(debugged), $"Run of the configuration debugged left the debugged program running beside its own: {Processes.Describe(debugged)}");
            Assert.False(window.Debugger.IsDebugging, "Run of the configuration debugged left its session going");
            File.Delete(started);

            StartDebugging(window);
            int again = Running(window, started);
            programs.Add(OwnProcess.Of(again));
            Assert.True(Processes.Gone(run), $"Debug of the configuration Run runs left Run's program running beside the debugged one: {Processes.Describe(run)}");
            Assert.False(window.Runner.IsRunning, "Debug of the configuration Run runs left Run's program holding the Run console");
        }
        finally
        {
            Ui.Run(window, AppActions.Stop);
            programs.ForEach(program => program.Kill());
            Ui.WaitFor(() => !window.Debugger.IsDebugging && !window.Runner.IsRunning && programs.All(program => Processes.Gone(program.Id)), "the sleeper processes to end");
        }
    }

    /// <summary>Run or Debug pressed as the other's start of the same configuration is under way, its program not started
    /// yet, stops that start first, as it ends one that runs: Run as Debug's start begins leaves Run's program running alone
    /// and no session open, and Debug as Run's start begins leaves the debugged program alone and the Run console free.</summary>
    private static void Run_or_Debug_pressed_as_the_others_start_of_a_configuration_is_under_way_stops_that_start_leaving_one_copy(MainWindow window, string started)
    {
        List<OwnProcess> programs = [];
        try
        {
            Task<Words?> debugging = window.DebugAsync();
            Task<Words?> running = window.RunAsync();
            Ui.Launched(window, running, "Run, pressed as Debug's start of the configuration began");
            string? debugged = Ui.Await(debugging, "Debug's start, which Run was to stop")?.English;
            int run = Processes.WrittenId(started, "Run's program to start");
            programs.Add(OwnProcess.Of(run));
            Assert.True(debugged is not null && !window.Debugger.IsDebugging && window.Runner.IsRunning,
                $"Run pressed as Debug's start began left two copies: Debug's start came to \"{debugged ?? "a session open"}\", Run's program "
                + $"{(window.Runner.IsRunning ? "runs" : "does not run")}");
            Assert.True(Copies(started) is not { } copies || copies.SequenceEqual([run]), $"Run pressed as Debug's start began left these copies running: {Listed(Copies(started))}");

            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning && Processes.Gone(run), "Run's program to end");
            File.Delete(started);

            running = window.RunAsync();
            debugging = window.DebugAsync();
            Ui.Launched(window, debugging, "Debug, pressed as Run's start of the configuration began");
            string? ran = Ui.Await(running, "Run's start, which Debug was to stop")?.English;
            int again = Running(window, started);
            programs.Add(OwnProcess.Of(again));
            Assert.True(ran is not null && window.Debugger.IsDebugging && !window.Runner.IsRunning,
                $"Debug pressed as Run's start began left two copies: Run's start came to \"{ran ?? "its program running"}\", the session is "
                + $"{(window.Debugger.IsDebugging ? "open" : "not open")}");
            Assert.True(Copies(started) is not { } left || left.SequenceEqual([again]), $"Debug pressed as Run's start began left these copies running: {Listed(Copies(started))}");
        }
        finally
        {
            Ui.Run(window, AppActions.Stop);
            programs.ForEach(program => program.Kill());
        }

        // The sleepers running that were given this file, by id, as ps lists them; null on Windows, which has no ps.
        static int[]? Copies(string file) => OperatingSystem.IsWindows() ? null
            : [.. Processes.Listed().Where(p => p.Value.Contains(file, StringComparison.Ordinal)).Select(p => p.Key).Order()];

        static string Listed(int[]? ids) => ids is null ? "unknown" : string.Join(", ", ids.Select(Processes.Describe));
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

    /// <summary>A configuration that uses the terminal is debugged there: the program starts in a tab of the Terminal
    /// window held until the debugger has hold of it, so a breakpoint on Main's first line stops it before any of it
    /// runs; let go, it reads the key and the line typed into its tab, and its end is told there and in the status bar
    /// with its exit code. Debugged again, starting a child, Stop ends it with what it started, and its tab says it was
    /// ended.</summary>
    private void Debugged_in_the_terminal_a_program_stops_on_Mains_first_line_reads_what_is_typed_there_and_stop_ends_it_and_what_it_started()
    {
        Write("Program.cs", File.ReadAllText(Debugging.Helpers.Debuggees.Source("TerminalConsoleApp", "Program.cs")));
        MainWindow window = InTerminal(string.Empty);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.Focus();
        Ui.Run(window, AppActions.Debug);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused or DebugState.Ended }, "the debugged program to stop at the breakpoint");
        DebugSession going = window.Debugger.Session!;
        Assert.True(going.State == DebugState.Paused, $"Debugged in the terminal, the program ended without stopping at the breakpoint on Main's first line: {window.Status}");
        Ui.WaitFor(() => window.BottomPanel.Debug.Frames.Count > 0, "the stop's frames");
        Assert.True(window.BottomPanel.Debug.Frames[0].Line == 1, $"The program stopped at line {window.BottomPanel.Debug.Frames[0].Line}, not on Main's first line");
        Passenger.App.Run.TerminalRun program = Assert.IsType<Passenger.App.Run.TerminalRun>(going.Terminal);
        Assert.True(program.IsRunning && window.TerminalPanel.Tabs.Any(t => t.Run == program && t.Name == "Sum in the terminal"),
            "The program debugged is not running in a tab of the Terminal window named for its configuration");
        Assert.DoesNotContain("started", TerminalText(program), StringComparison.Ordinal);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => TerminalText(program).Contains("key?", StringComparison.Ordinal), "the program to ask for a key in its tab");
        window.ShowToolWindow(ToolWindowIds.Terminal);
        window.TerminalPanel.FocusView();
        Ui.WaitFor(() => window.TerminalPanel.View.IsFocused && window.TerminalPanel.ActiveTab?.Run == program, "the keys to go to the program's tab");
        window.KeyTextInput("q");
        window.KeyTextInput("hello");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => going.State == DebugState.Ended && program.Ended.IsCompleted, "the program's end");
        string shown = TerminalText(program);
        // A key typed before ReadKey takes the terminal is echoed by the terminal's own line discipline, as anywhere.
        Assert.True((shown.Contains("key? key q", StringComparison.Ordinal) || shown.Contains("key? qkey q", StringComparison.Ordinal)) && shown.Contains("line hello", StringComparison.Ordinal)
            && shown.Contains("Process finished with exit code 3.", StringComparison.Ordinal), $"The program's tab shows:\n{shown}");
        Assert.Equal(3, going.ExitCode);
        Ui.WaitFor(() => window.Status == "Debugging Sum in the terminal ended with exit code 3", $"the status bar to say how it ended, not \"{window.Status}\"");
        // What it told its debugger through Debug and Trace shows in its Debug tab, faint and upright, never in its terminal.
        OutputView debugConsole = window.BottomPanel.Debug.Console;
        Ui.WaitFor(() => debugConsole.Document.Snapshot.ToString().Contains("Debug: read hello\ntraced as it ends\n", StringComparison.Ordinal),
            () => $"the lines it told its debugger in its Debug tab, which shows:\n{debugConsole.Document.Snapshot}");
        Assert.True(ConsoleColoursTests.LookAt(debugConsole, "Debug: read hello") is { Opacity: < 1, Style: LookStyle.None } && !shown.Contains("read hello", StringComparison.Ordinal),
            $"Its Debug line was drawn {ConsoleColoursTests.LookAt(debugConsole, "Debug: read hello")}, where it should be faint and upright, apart from the program's own in its terminal");

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.Empty(window.Debugger.Breakpoints.In(Program));
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum in the terminal",
            Project = Path.Combine(PathNames.Canonical(Folder), "Sum.csproj"),
            Arguments = "child",
            Console = Passenger.App.Run.ConsoleKind.Terminal,
        }], "Sum in the terminal");
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session is { } next && next != going && next.Terminal is { } started && TerminalText(started).Contains("key?", StringComparison.Ordinal),
            "the program to start its child and ask for a key");
        Passenger.App.Run.TerminalRun run = window.Debugger.Session!.Terminal!;
        string said = TerminalText(run).Split('\n').First(l => l.StartsWith("child ", StringComparison.Ordinal));
        int child = int.Parse(said["child ".Length..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(Processes.IsRunning(child), "The program's child is not running");

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging && run.Ended.IsCompleted, "the session to end");
        Assert.True(Processes.Gone(run.ProcessId), $"Stop left the program running: {Processes.Describe(run.ProcessId)}");
        Assert.True(Processes.Gone(child), $"Stop left the program's child running: {Processes.Describe(child)}");
        Assert.Contains("Process finished with exit code ", TerminalText(run), StringComparison.Ordinal);
        Assert.False(window.FindControl<Avalonia.Controls.Button>("StopButton")!.IsEnabled, "The toolbar's Stop could still be clicked once the session ended");
        window.Close();
    }

    /// <summary>A program debugged with the Debug window's console that needs a terminal (Console.ReadKey refusing the
    /// console's pipe) is offered one at the debugger's stop on the exception, read from the exception the debugger has
    /// before the runtime writes it: the Debugger tab and the console say so, and Debug in the Terminal debugs it again in a
    /// tab of the Terminal window, where it reads a key typed there, the configuration using the terminal from then on.</summary>
    private void A_program_debugged_needing_a_terminal_is_offered_one_at_its_stop_on_the_exception_and_reads_a_key_there(MainWindow window)
    {
        SelectCase(window, "needs-terminal", "NeedsTerminal.cs");
        try
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused or DebugState.Ended }, "the program to stop at ReadKey's exception");
            DebugSession stopped = window.Debugger.Session!;
            Assert.True(stopped.State == DebugState.Paused, $"The program did not stop at ReadKey's exception: {window.Status}");
            DebugView debug = window.DebugWindow;
            Ui.WaitFor(() => debug.Offered is not null, () => $"the Debugger tab to offer a terminal at the stop: {window.Status}");
            const string said = "Sum needs a terminal for Console.ReadKey: the Debug window gives it pipes";
            Assert.Equal(said, debug.Offered);
            OutputView console = window.BottomPanel.Debug.Console;
            Assert.True(stopped.State == DebugState.Paused && console.Offered == said,
                $"The offer did not come at the stop, over the console too: {stopped.State}, the console offering {console.Offered ?? "nothing"}");
            console.Flush();
            Assert.DoesNotContain("Unhandled exception", console.Document.Snapshot.ToString(), StringComparison.Ordinal);

            Ui.ClickButton(debug, "Debug in the Terminal");
            WaitDebugging(window, () => window.Debugger.Session is { } next && next != stopped && next.Terminal is { } started && TerminalText(started).Contains("key?", StringComparison.Ordinal),
                "the program debugged again in the terminal to ask for a key");
            Passenger.App.Run.TerminalRun program = window.Debugger.Session!.Terminal!;
            Assert.Equal(Passenger.App.Run.ConsoleKind.Terminal, window.Configuration?.Console);
            Assert.True(debug.Offered is null && console.Offered is null, $"The offer taken is still made: {debug.Offered ?? console.Offered}");
            window.ShowToolWindow(ToolWindowIds.Terminal);
            window.TerminalPanel.FocusView();
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused && window.TerminalPanel.ActiveTab?.Run == program, "the keys to go to the program's tab");
            // The debugger's keys stay the IDE's in the program's tab: Step Back says why it can't, and the program reads nothing.
            window.ApplySettings(window.Settings.WithOwnShortcuts(new() { [AppActions.StepBack] = ["alt OPEN_BRACKET"] }));
            Ui.Settle();
            Ui.Press(window, "alt OPEN_BRACKET");
            Ui.WaitFor(() => Ui.Said(window)?.Contains(Refusals.NotPaused.Shown, StringComparison.Ordinal) == true,
                () => $"Step Back's keys to reach the IDE, which says {Ui.Said(window)}; the program's tab shows:\n{TerminalText(program)}");
            window.ApplySettings(window.Settings.WithOwnShortcuts([]));
            Ui.Settle();
            window.KeyTextInput("q");
            Ui.WaitFor(() => TerminalText(program).Contains("key q", StringComparison.Ordinal), () => $"the program to read the key typed in the terminal; its tab shows:\n{TerminalText(program)}");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end once it read its key");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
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

    /// <summary>The window over the folder, its configuration "Sum in the terminal" debugging Sum in the terminal with these
    /// arguments, and chosen.</summary>
    private MainWindow InTerminal(string arguments)
    {
        MainWindow window = Open();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum in the terminal",
            Project = Path.Combine(PathNames.Canonical(Folder), "Sum.csproj"),
            Arguments = arguments,
            Console = Passenger.App.Run.ConsoleKind.Terminal,
        }], "Sum in the terminal");
        return window;
    }

    /// <summary>A program's tab of the Terminal window as it reads, scrollback and screen.</summary>
    private static string TerminalText(Passenger.App.Run.TerminalRun run) =>
        string.Join('\n', run.Session.Screen.Scrollback.Select(l => l.Text()).Concat(run.Session.Screen.Lines.Select(l => l.Text())));

    /// <summary>A window on <see cref="Sleeper"/> with its Program.cs open, which never saves what the test types, a
    /// configuration of its own (named apart from the project's generated one) giving the program the file to write its id
    /// to; with a C# language server of its own that ends with the window (<paramref name="languageServer"/>), or none.</summary>
    private MainWindow OpenSleeper(string started, bool languageServer)
    {
        Shared.Sleeper.MarkUsed();
        string project = PathNames.Canonical(Shared.Sleeper.Folder);
        MainWindow window = Ui.OpenFolder(Shared.Sleeper.Folder, autosaves: false, languageServer: languageServer);
        window.OpenFile(Path.Combine(project, "Program.cs"));
        Ui.Settle();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration { Name = "Sleeper writing its id", Project = Path.Combine(project, "Sleeper.csproj"), Arguments = $"\"{started}\"" }], "Sleeper writing its id");
        return window;
    }
}
