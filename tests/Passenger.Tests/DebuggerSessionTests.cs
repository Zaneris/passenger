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

/// <summary>A debug session as it runs: Run and Debug of one configuration with the same arguments and one copy left
/// running, and the program's console, its input and its terminal. Debugged, and the console's answers timed, so run
/// alone.</summary>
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
}
