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

/// <summary>Breakpoints from the window: one set with F9 stopping the program with its values, what its hover and
/// Problems say of it, conditions, tracepoints, Mute, those that go once or wait for another, method and snapshot
/// points, a catch the runtime gives in no frame, and what a recording's Timeline says beside them. Debugged, and the
/// console's answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerBreakpointTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerBreakpointTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A breakpoint set with F9 stops the program with its locals, lists modules and threads, greys the code ahead
    /// it won't run, keeps to its code as lines are added and removed above it, and says in its hover and in Problems
    /// whether it is bound.</summary>
    [AvaloniaFact]
    public void A_breakpoint_stops_at_its_statement_as_lines_come_and_go_above_it_and_in_a_lambda_where_it_is_set()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("the modules window lists the stopped program's modules with their symbols and just my code's verdict", () => The_Modules_window_lists_the_stopped_programs_modules_with_their_symbols_and_Just_My_Codes_verdict(window));
            ResetWindow(window);
            Flow.Step("a breakpoint set with F9 stops the program there with its locals and the variables and frames menus copy them", () => A_breakpoint_set_with_F9_stops_the_program_there_with_its_locals_and_the_variables_and_frames_menus_copy_them(window));
            ResetWindow(window);
            Flow.Step("the program's end brings what it wrote, but from a page the person went to", () => The_programs_end_brings_what_it_wrote_but_from_a_page_the_person_went_to(window));
            ResetWindow(window);
            Flow.Step("a breakpoint keeps to its code as lines are added and removed above it", () => A_breakpoint_keeps_to_its_code_as_lines_are_added_and_removed_above_it(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("a stop greys the branches ahead its values say won't run and shows the values ahead", () => A_stop_greys_the_branches_ahead_its_values_say_wont_run_and_shows_the_values_ahead(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a breakpoint's hover says it is bound moved or not bound and why and problems lists those that will not stop", () => A_breakpoints_hover_says_it_is_bound_moved_or_not_bound_and_why_and_problems_lists_those_that_will_not_stop(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a stop on a thread other than main names it in the status bar and the threads list marks it", () => A_stop_on_a_thread_other_than_main_names_it_in_the_status_bar_and_the_threads_list_marks_it(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a Debug window that came by itself goes with nothing to read and one the person opened stays", () => A_Debug_window_that_came_by_itself_goes_with_nothing_to_read_and_one_the_person_opened_stays(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a breakpoint set while debugging starts reaches the program and stops it", () => A_breakpoint_set_while_debugging_starts_reaches_the_program_and_stops_it(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a stop in a file another program changed is at its code or says it was built from another text", () => A_stop_in_a_file_another_program_changed_is_at_its_code_or_says_it_was_built_from_another_text(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a stop is shown while the text its file was built from is looked for and goes with its lines once found", () => A_stop_is_shown_while_the_text_its_file_was_built_from_is_looked_for_and_goes_with_its_lines_once_found(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a stop at the exception ASP.NET Core throws by itself as it takes an edit says whose it is", () => A_stop_at_the_exception_ASP_NET_Core_throws_by_itself_as_it_takes_an_edit_says_whose_it_is(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>Files no editor has open changed on disk while their program is debugged, as a branch switched changes them (#4254): one
    /// with a breakpoint has it, the stop and the steps after at their code, three lines further down; one whose text from before
    /// isn't kept anywhere says over it that the program was built from another, until it is as it was.</summary>
    private void A_stop_in_a_file_another_program_changed_is_at_its_code_or_says_it_was_built_from_another_text(MainWindow window)
    {
        string followed = PathNames.Canonical(Shared.Cases.FilePath("ChangedFollowed.cs"));
        string unseen = PathNames.Canonical(Shared.Cases.FilePath("ChangedUnseen.cs"));
        string[] before = [File.ReadAllText(followed), File.ReadAllText(unseen)];
        const string Added = "// One\n// Two\n// Three\n";
        SelectCase(window, "changed", "ChangedFollowed.cs");
        int first = LineIn(followed, "int whole");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(first, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        string runner = Shared.Cases.FilePath("Changed.cs");
        int into = LineIn(runner, "ChangedUnseen.Say");
        window.OpenFile(runner);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(into, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(followed)!), "The file's tab did not close");
        try
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Breakpoints.In(followed) is [{ Status: BreakpointStatus.Bound }], "the breakpoint to be bound");
            TestFolders.Write(Path.GetDirectoryName(followed)!, Path.GetFileName(followed), Added + before[0]);
            TestFolders.Write(Path.GetDirectoryName(unseen)!, Path.GetFileName(unseen), Added + before[1]);
            WaitDebugging(window, () => window.Debugger.Breakpoints.In(followed)[0].Line == first + 3, "the closed file's breakpoint to go with its line");
            _ = window.Debugger.Session!.InputAsync("\n");
            WaitDebugging(window, () => At(followed) is not null, "the program to stop in the closed file");
            Assert.Equal(first + 3, At(followed));
            Assert.Null(window.EditorArea.Find(followed)!.Notice);
            Assert.Equal(first + 3, window.Debugger.Breakpoints.In(followed)[0].Line);
            Ui.Run(window, AppActions.StepOver);
            WaitDebugging(window, () => At(followed) == first + 4, "the step to the next line of the closed file's code");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => At(runner) == into, "the stop before the call into the other file");
            Ui.Run(window, AppActions.StepInto);
            WaitDebugging(window, () => At(unseen) is not null && window.EditorArea.Find(unseen) is not null, "the step into the other file");
            Passenger.App.Workspace.OpenDocument differs = window.EditorArea.Find(unseen)!;
            WaitDebugging(window, () => differs.Notice?.English == DebuggingWords.BuiltFromAnother.English, "the file to say that the program was built from another");

            TestFolders.Write(Path.GetDirectoryName(unseen)!, Path.GetFileName(unseen), before[1]);
            Ui.WaitFor(() => differs.Text.Snapshot.ToString() == before[1], "the file as it was taken from the disk");
            Ui.Run(window, AppActions.StepOver);
            WaitDebugging(window, () => At(unseen) == LineIn(unseen, "int whole") && differs.Notice is null, "the step at its line of the file as it was, which says no more that it isn't");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            File.WriteAllText(followed, before[0]);
            File.WriteAllText(unseen, before[1]);
        }

        int? At(string path) => ArrowIn(window, path);
    }

    /// <summary>The line the stop's arrow stands on in a file, while the program is paused.</summary>
    private static int? ArrowIn(MainWindow window, string path) => window.Debugger.Session?.State == DebugState.Paused
        ? window.EditorArea.Find(path)?.LineMarks.Where(m => m.Kind == LineMarkKind.ExecutionPoint).Select(m => (int?)m.Line).FirstOrDefault() : null;

    /// <summary>A step into a file changed on disk, whose built text is looked for in Local History and Git: its arrow and its values come
    /// with the search still under way, then the arrow, the caret and a breakpoint set meanwhile go to the lines the text found gives.</summary>
    private void A_stop_is_shown_while_the_text_its_file_was_built_from_is_looked_for_and_goes_with_its_lines_once_found(MainWindow window)
    {
        string unseen = PathNames.Canonical(Shared.Cases.FilePath("ChangedUnseen.cs"));
        string before = File.ReadAllText(unseen);
        int entered = LineIn(unseen, "Say(int half)") + 1;
        string runner = Shared.Cases.FilePath("Changed.cs");
        SelectCase(window, "changed", "Changed.cs");
        int into = LineIn(runner, "ChangedUnseen.Say");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(into, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        if (window.EditorArea.Find(unseen) is { } open)
        {
            Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, open), "The file's tab did not close");
        }
        TaskCompletionSource<byte[]?> found = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> searched = [];
        Func<string, IReadOnlyList<DapChecksum>, Task<byte[]?>> kept = window.Debugger.KeptText;
        window.Debugger.KeptText = (path, _) =>
        {
            searched.Add(path);
            return found.Task;
        };
        try
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Breakpoints.In(runner) is [{ Status: BreakpointStatus.Bound }], "the breakpoint to be bound");
            TestFolders.Write(Path.GetDirectoryName(unseen)!, Path.GetFileName(unseen), "// One\n// Two\n// Three\n" + before);
            _ = window.Debugger.Session!.InputAsync("\n");
            WaitDebugging(window, () => ArrowIn(window, runner) == into, "the stop before the call into the changed file");
            Ui.Run(window, AppActions.StepInto);
            WaitDebugging(window, () => ArrowIn(window, unseen) == entered && searched.Count > 0
                && window.BottomPanel.Debug.Tree.Rows.Any(r => r.Name == "half" && r.Value == "21"), "the step to be shown while the built text is looked for");
            Assert.Equal([unseen], searched);
            Assert.Null(window.EditorArea.Find(unseen)!.Notice);
            Assert.Equal(entered, window.EditorArea.CodeEditor.CaretPosition.Line);
            int written = LineIn(unseen, "Console.WriteLine");
            window.Debugger.Breakpoints.Toggle(unseen, written);

            found.SetResult(System.Text.Encoding.UTF8.GetBytes(before));
            WaitDebugging(window, () => ArrowIn(window, unseen) == entered + 3 && window.EditorArea.CodeEditor.CaretPosition.Line == entered + 3, "the arrow and the caret to go with the lines");
            Assert.Null(window.EditorArea.Find(unseen)!.Notice);
            WaitDebugging(window, () => window.Debugger.Breakpoints.In(unseen) is [{ Status: BreakpointStatus.Bound } bound] && bound.Line == written, "the breakpoint to be bound at its line");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => ArrowIn(window, unseen) == written, "the stop at the breakpoint set while the text was looked for");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            found.TrySetResult(null);
            window.Debugger.KeptText = kept;
            File.WriteAllText(unseen, before);
        }
    }

    /// <summary>A program whose renderer has ASP.NET Core's names throws as that does where a page ends as an edit is applied: the stop's
    /// console says once that it isn't the person's, with the restart that takes it a click away.</summary>
    private void A_stop_at_the_exception_ASP_NET_Core_throws_by_itself_as_it_takes_an_edit_says_whose_it_is(MainWindow window)
    {
        SelectCase(window, "renderer-race", "RendererRace.cs");
        StartDebugging(window);
        string said = DebuggingWords.HotReloadSaid(DebuggingWords.RendererRace(DebuggingWords.RestartLink)).Shown;
        string Console() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, StopReason: StopReasons.Exception } && Console().Contains(said, StringComparison.Ordinal),
            "the stop to say whose exception it is");
        Assert.Equal(Console().IndexOf(said, StringComparison.Ordinal), Console().LastIndexOf(said, StringComparison.Ordinal));
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>A breakpoint reached on a thread the program named, not its main one: the status bar names the thread with
    /// the stop, and the Debug window's threads list marks it as the one stopped on.</summary>
    private void A_stop_on_a_thread_other_than_main_names_it_in_the_status_bar_and_the_threads_list_marks_it(MainWindow window)
    {
        string file = SelectCase(window, "auditor", "Auditor.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "int audited = 1;"), 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "audited") is not null, "the stop on the auditor's thread");
        Ui.WaitFor(() => window.Status?.StartsWith("Sum: paused (breakpoint) on Auditor", StringComparison.Ordinal) == true,
            () => $"the status bar to name the thread stopped on, where it says {window.Status}");
        window.ShowToolWindow(ToolWindowIds.Debug);
        DebugModel view = window.BottomPanel.Debug;
        ComboBox threads = window.DebugWindow.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, view.Threads));
        Ui.WaitFor(() => threads.SelectedItem is DapThread, "the threads listed at the stop");
        Assert.True(view.StoppedThread == session.StoppedThread && (threads.SelectedItem as DapThread)?.Name == "Auditor" && view.Threads.Any(t => t.IsMain == true && t.Id != session.StoppedThread),
            $"The threads list holds {string.Join(", ", view.Threads.Select(t => t.Name))} with {(threads.SelectedItem as DapThread)?.Name} chosen, where it chooses and marks Auditor, the thread stopped on, beside the main one");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>At a stop the Modules window lists the program's modules in the order they loaded, CoreLib first: the program's
    /// own with its version, its symbols loaded from its PDB and Just My Code's verdict that it is user code, compiled
    /// unoptimized, CoreLib not user code and compiled optimized; its filter narrows them, its titles sort them, a version by
    /// its numbers. Its rows are the grid's: a click chooses one, Copy writes its cells, Shift a run whose Copy Name copies
    /// each name, and the row the keys stand on stays chosen as the titles order them anew.</summary>
    private static void The_Modules_window_lists_the_stopped_programs_modules_with_their_symbols_and_Just_My_Codes_verdict(MainWindow window)
    {
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop");
        Assert.True(window.Perform(AppActions.ShowModules), $"Modules did not show: {Ui.Said(window)}");
        ModulesView modules = window.ModulesWindow;
        Ui.WaitFor(() => modules.Rows.Any(m => m.Name == "Sum.dll"), () => $"Sum.dll listed, not {string.Join(", ", modules.Rows.Select(m => m.Name))} ({modules.Said})");
        Assert.Equal("System.Private.CoreLib.dll", modules.Rows[0].Name);
        DapModule own = modules.Rows.Single(m => m.Name == "Sum.dll");
        Assert.True(own is { Version: "1.0.0.0", SymbolStatus: DapSymbolStatus.Loaded, IsUserCode: true, IsOptimized: false }
            && own.Path?.EndsWith("Sum.dll", StringComparison.Ordinal) == true && own.SymbolFilePath?.EndsWith("Sum.pdb", StringComparison.Ordinal) == true,
            $"Sum.dll was listed as {own}, where it is version 1.0.0.0, its symbols loaded from Sum.pdb, user code and compiled unoptimized");
        DapModule coreLib = modules.Rows[0];
        Assert.True(coreLib is { IsUserCode: false, IsOptimized: true } && coreLib.Version is { Length: > 0 },
            $"CoreLib was listed as {coreLib}, where it is not user code and compiled optimized, with its version");
        modules.Filter = "Sum.dll";
        Ui.Settle();
        Assert.Equal(["Sum.dll"], modules.Rows.Select(m => m.Name));
        modules.Filter = string.Empty;
        Ui.Settle();
        modules.Sort(0);
        Assert.Equal([.. modules.Rows.Select(m => m.Name).Order(StringComparer.OrdinalIgnoreCase)], modules.Rows.Select(m => m.Name));
        // A version sorts by its numbers, so 9.0 comes before 10.0, never as text.
        modules.Sort(1);
        Assert.Equal([.. modules.Rows.Select(m => m.Version ?? string.Empty).Order(VersionOrder.Instance)], modules.Rows.Select(m => m.Version ?? string.Empty));
        CellGrid grid = modules.Grid;
        Ui.Click(grid, new Point(40, ListRow.Height * 0.5));
        Assert.Equal([0], grid.ChosenRows);
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        Table table = grid.Table!;
        Assert.Equal(string.Join('\t', Enumerable.Range(0, table.ColumnCount).Select(c => table.Cell(0, c))) + Environment.NewLine, Ui.Clipboard(window));
        // Shift takes a run of rows, whose menu's Copy Name copies each module's name.
        Ui.Press(window, "shift DOWN");
        Assert.Equal([0, 1], grid.ChosenRows);
        Ui.RightClick(grid, new Point(40, ListRow.Height * 1.5));
        Ui.Choose(grid.Menu, SharedWords.CopyName.Shown);
        Assert.Equal(modules.Rows[0].Name + Environment.NewLine + modules.Rows[1].Name, Ui.Clipboard(window));
        DapModule chosen = modules.Rows[1];
        modules.Sort(1);
        int now = modules.Rows.ToList().FindIndex(m => m.Id == chosen.Id);
        Assert.True(grid.ChosenRows.SequenceEqual([now]), $"Rows {string.Join(", ", grid.ChosenRows)} are chosen once the Version title ordered the modules the other way, not {chosen.Name}'s row {now}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Conditions typed into a breakpoint's popup, tracepoints, Run to Cursor past a false condition or a tracepoint,
    /// Mute, temporary, waiting and method breakpoints, export and import, snapshot points, unplaced catches, a long recording's
    /// timeline cost, and an unloaded recorder.</summary>
    [AvaloniaFact]
    public void A_breakpoints_condition_tracepoint_exception_type_and_mute_decide_where_a_run_stops()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("the Breakpoints window lists every breakpoint and turns one off", () => The_breakpoints_window_lists_every_breakpoint_and_turns_one_off(window));
            ResetWindow(window);
            Flow.Step("breakpoints exported to a file come back as they were when imported", () => Breakpoints_exported_to_a_file_come_back_as_they_were_when_imported(window));
            ResetWindow(window);
            Flow.Step("a condition typed into a breakpoint's popup decides where it stops", () => A_condition_typed_into_a_breakpoints_popup_decides_where_it_stops(window));
            ResetWindow(window);
            Flow.Step("a tracepoint set with shift click logs its message and the program runs on", () => A_tracepoint_set_with_shift_click_logs_its_message_and_the_program_runs_on(window));
            ResetWindow(window);
            Flow.Step("run to cursor stops at a line holding a false condition or a tracepoint each as it was after", () => Run_to_cursor_stops_at_a_line_holding_a_false_condition_or_a_tracepoint_each_as_it_was_after(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("an exception breakpoint's condition that cannot be told stops at the throw and says why on the breakpoint", () => An_exception_breakpoints_condition_that_cannot_be_told_stops_at_the_throw_and_says_why_on_the_breakpoint(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("mute Breakpoints lets a run pass a line breakpoint and an exception breakpoint and unmuting stops it again", () => Mute_breakpoints_lets_a_run_pass_a_line_breakpoint_and_an_exception_breakpoint_and_unmuting_stops_it_again(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a temporary breakpoint stops once and goes and one waiting for a tracepoint stops only after it", () => A_temporary_breakpoint_stops_once_and_goes_and_one_waiting_for_a_tracepoint_stops_only_after_it(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a method breakpoint set at its declaration stops as each call begins", () => A_method_breakpoint_set_at_its_declaration_stops_as_each_call_begins(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a line's breakpoints of every kind go and are turned off where they stand and the menu beside the code adds each kind", () => A_lines_breakpoints_of_every_kind_go_and_are_turned_off_where_they_stand_and_the_menu_beside_the_code_adds_each_kind(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a snapshot point from the gutter's menu captures each turn without a stop and a snapshot opens as a past stop", () => A_snapshot_point_from_the_gutters_menu_captures_each_turn_without_a_stop_and_a_snapshot_opens_as_a_past_stop(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a catch the runtime gives in no frame with no exception is found in the user's code kept with its type and stops nothing", () => A_catch_the_runtime_gives_in_no_frame_with_no_exception_is_found_in_the_users_code_kept_with_its_type_and_stops_nothing(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a long recording's timeline reads what it shows and a step back costs what a short one's does", () => A_long_recordings_timeline_reads_what_it_shows_and_a_step_back_costs_what_a_short_ones_does(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a recorder the program's runtime did not load is said where its Timeline and a step back look", () => A_recorder_the_programs_runtime_did_not_load_is_said_where_its_timeline_and_a_step_back_look(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>Under load the runtime gives some of an exception's catches in no frame, the thread's exception held by no
    /// object; the test's hold gives every catch so. A program catching its own exceptions, as it runs and past an await,
    /// stops only at its breakpoint, each catch found in its own code, and the Timeline keeps the catches before the stop
    /// with the type read where each was thrown.</summary>
    private void A_catch_the_runtime_gives_in_no_frame_with_no_exception_is_found_in_the_users_code_kept_with_its_type_and_stops_nothing(MainWindow window)
    {
        string file = SelectCase(window, "unplaced-catch", "UnplacedCatch.cs");
        int stopLine = LineIn(file, "try { await FailLaterAsync(); }");
        string? was = Environment.GetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable);
        Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, "1");
        try
        {
            window.Debugger.Breakpoints.Toggle(file, stopLine);
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0, "the program's first stop");
            Assert.True(debug.Frames[0].Line == stopLine + 1, $"The program first stopped at line {debug.Frames[0].Line}, {Debugged(window)}, where each catch is its own code's and it stops only at line {stopLine + 1}");
            DebugView view = window.DebugWindow;
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            string caught = DebuggerWords.MomentCaught("InvalidOperationException").English;
            Ui.WaitFor(() => debug.TimelineRead?.Moments.Count(m => m.Kind == DapMomentKinds.Caught && m.Said.Format == caught) == 3,
                () => $"the Timeline to keep the three catches as \"{caught}\", where it reads {string.Join(", ", debug.TimelineRead?.Moments.Where(m => m.Kind == DapMomentKinds.Caught).Select(m => m.Said.Format) ?? [])}");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => !window.Debugger.IsDebugging, "the program to run to its end");
            string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.True(console.Contains("caught 4", StringComparison.Ordinal), $"The program past its await did not run to its end catching all four, its console says:\n{console}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, was);
        }
    }

    /// <summary>A program started to record whose runtime does not load the recorder, a file no system loads given in its place
    /// as dyld once refused it, runs and stops as it would: its Timeline and a step back say the recorder did not load,
    /// not that nothing is recorded yet.</summary>
    private void A_recorder_the_programs_runtime_did_not_load_is_said_where_its_timeline_and_a_step_back_look(MainWindow window)
    {
        string file = SelectCase(window, "no-recorder", "NoRecorder.cs");
        int stopLine = LineIn(file, "Console.WriteLine($\"sum {sum}\");");
        string folder = TestFolders.Create("recorder-");
        TestFolders.Write(folder, "not-a-library", "a recorder no system loads\n");
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.RecorderVariable, Path.Combine(folder, "not-a-library"));
        try
        {
            window.Debugger.Breakpoints.Toggle(file, stopLine);
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.FirstOrDefault()?.Line == stopLine + 1,
                "the stop after Add's call, its recorder not loaded");
            Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
            EmptyState noMoments = ((Panel)window.DebugWindow.MomentsList.Parent!).Children.OfType<EmptyState>().Single();
            Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == DebuggerWords.RecorderNotLoaded.Shown && noMoments.Offered is null,
                () => $"the Timeline to say the program's runtime did not load the recorder, offering nothing, where it says {noMoments.Text} offering {noMoments.Offered}");
            Assert.Equal(DebuggerWords.RecorderNotLoaded.Shown, window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program whose recorder did not load to end");
            Assert.Contains("sum 5", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.RecorderVariable, null);
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A stop after thousands of recorded calls: its Timeline reads only its newest moments, an earlier row standing
    /// for the rest, which choosing reads and walks into, and says how many calls Tick left out past the 2,000 a second each
    /// method records, Tick's next call, two seconds on, recorded again; and a step back there allocates on the window's
    /// thread what one after three calls does, the rows kept and the choice moved, every moment listed or one method's calls
    /// with their overview and a column plotted.</summary>
    private void A_long_recordings_timeline_reads_what_it_shows_and_a_step_back_costs_what_a_short_ones_does(MainWindow window)
    {
        string file = SelectCase(window, "long-recording", "LongRecording.cs", callsAlone: true);
        string[] lines = File.ReadAllLines(file);
        int firstStop = Array.FindIndex(lines, text => text.Contains("Console.WriteLine(total);", StringComparison.Ordinal));
        int secondStop = Array.FindLastIndex(lines, text => text.Contains("Console.WriteLine(total);", StringComparison.Ordinal));
        int tickLine = LineIn(file, "int Tick(int i)");
        window.Debugger.Breakpoints.Toggle(file, firstStop);
        window.Debugger.Breakpoints.Toggle(file, secondStop);
        window.ApplySettings(window.Settings with { RecordedCallsASecond = 2_000 });
        try
        {
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebugView view = window.DebugWindow;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == firstStop + 1, "the stop after three calls");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            // Each of the three steps back a line of Main's calling Tick, as each is after thousands.
            long few = StepBackCost();
            long fewCalls = CallsStepBackCost(2);
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == secondStop + 1 && debug.TimelineRead is { Total: > 2000 },
                "the stop after thousands of calls, its timeline read");
            TimelineResponse read = debug.TimelineRead!;
            // 6,000 calls in well under two seconds, so at least 2,000 left out.
            Assert.True(read.LeftOut >= 2000 && view.TimelineWords?.Contains($"Past 2,000 calls a second a method records, {read.LeftOut.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} calls were left out, the most of Tick().", StringComparison.Ordinal) == true,
                $"The Timeline says {view.TimelineWords} of {read.LeftOut} calls left out, where Tick, called 6,000 times at once, left out at least 2,000 past its limit of 2,000 a second");
            Assert.True(read.Moments.TakeLast(2).Select(m => m.Said.Format).SequenceEqual(["Tick(-1)", "Tick() returned -1"]),
                $"The Timeline ends {string.Join(", ", read.Moments.TakeLast(2).Select(m => m.Said.Format))}, where Tick's call two seconds after those it left out, in a later second, is recorded with its return");
            Assert.True(read.Moments.Count == DebugModel.MomentsRead && view.MomentsList.Items.OfType<TimelineRow>().First() is { Place: TimelinePlace.Earlier } earlier
                && earlier.Count == read.Total - DebugModel.MomentsRead,
                $"The Timeline read {read.Moments.Count} of {read.Total} moments and lists {view.MomentsList.ItemCount} rows, where it reads its newest {DebugModel.MomentsRead}, an earlier row for the rest");
            long many = StepBackCost();
            Assert.True(many < few + (256 << 10),
                $"A step back among {read.Total} moments allocated {many >> 10} KB on the window's thread, where one among a few allocated {few >> 10} KB: the Timeline made its rows again");
            long manyCalls = CallsStepBackCost(2000);
            Assert.True(manyCalls < fewCalls + (256 << 10),
                $"A step back among {debug.CallsRead?.Total} calls of Tick allocated {manyCalls >> 10} KB on the window's thread, where one among two allocated {fewCalls >> 10} KB: "
                + "the calls, their overview or their plot were made again");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            // The earlier row, chosen, reads on and walks into the moment before those it had.
            int first = read.Moments[0].Index;
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First()));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Index == first - 1 && debug.TimelineRead!.First == read.First - DebugModel.MomentsRead,
                () => $"the earlier row to read on and show moment {first - 1}, where the Timeline begins at {debug.TimelineRead?.First} showing {window.Debugger.MomentShown?.Index}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

            // Tick's calls listed with i plotted, from the live stop: the least a step back allocates as they follow it.
            long CallsStepBackCost(int calls)
            {
                Ui.Click(view.Overview, new Point(view.Overview.Bounds.Width - 2, view.Overview.Bounds.Height / 2));
                Ui.WaitFor(() => window.Debugger.MomentShown is null, "the overview's right edge to show the live stop again");
                window.EditorArea.CodeEditor.GoTo(new TextPosition(tickLine, ColumnIn(file, tickLine, "Tick")));
                Ui.Click(view.TimelineViews[TimelineShows.Calls]);
                Ui.WaitFor(() => debug.CallsRead is { Method.Name: "Tick" } read && read.Total >= calls && debug.BinsRead is not null,
                    () => $"This Method to read at least {calls} calls of Tick, where it read {debug.CallsRead?.Total} of {debug.CallsRead?.Method?.Name}");
                if (debug.Plotted is null)
                {
                    Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "i")));
                }
                Ui.WaitFor(() => view.Trend.IsEffectivelyVisible && debug.TrendRead is { Bins.Count: > 0 }, "i plotted across Tick's calls");
                Ui.Settle();
                long least = long.MaxValue;
                for (int i = 0; i < 3; i++)
                {
                    DapMoment? before = window.Debugger.MomentShown;
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
                    Ui.WaitFor(() => window.Debugger.MomentShown is { } now && now.Index != before?.Index && debug.BinsRead?.MarkedAt is not null, "the moment before marked on the overview");
                    Ui.Settle();
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - allocated);
                }
                return least;
            }

            long StepBackCost()
            {
                Ui.WaitFor(() => view.MomentsList.SelectedItem is TimelineRow { Place: TimelinePlace.Live }, "the Timeline at its live stop");
                Ui.Settle();
                long least = long.MaxValue;
                for (int i = 0; i < 3; i++)
                {
                    DapMoment? before = window.Debugger.MomentShown;
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
                    Ui.WaitFor(() => window.Debugger.MomentShown is { } now && now.Index != before?.Index
                        && (view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Index == now.Index, "the moment before chosen in the Timeline");
                    Ui.Settle();
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - allocated);
                }
                return least;
            }
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordedCallsASecond = AppSettings.DefaultRecordedCallsASecond });
        }
    }

    /// <summary>Add Snapshot Point in the gutter's menu marks a loop's line with a lens; given an expression of its own in its
    /// popup, it captures each of the loop's three turns as the program runs to its end without a stop. The Snapshots tab
    /// lists them newest first, and the oldest opened shows its frame and its values as they were at the first turn (a list and
    /// a record as a stop shows them), its expression above them, Variables saying which snapshot it is, Set Value greyed; a
    /// large array keeps no more of its ranges than the snapshot's values reach.</summary>
    private void A_snapshot_point_from_the_gutters_menu_captures_each_turn_without_a_stop_and_a_snapshot_opens_as_a_past_stop(MainWindow window)
    {
        string file = SelectCase(window, "snapshot-point", "SnapshotPoint.cs");
        int atLine = LineIn(file, "Console.WriteLine($\"at {i}\");");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, atLine);
        window.MouseDown(gutter, MouseButton.Right);
        window.MouseUp(gutter, MouseButton.Right);
        Ui.Settle();
        Ui.Choose(window.OpenContextMenu, "Add Snapshot Point");
        Assert.Contains(new LineMark(atLine, LineMarkKind.Breakpoint, Tracepoint: true, Snapshot: true), editor.LineMarks);

        editor.GoTo(new TextPosition(atLine, 4));
        Ui.Run(window, AppActions.EditBreakpoint);
        BreakpointPopup popup = Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        TextBox also = popup.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText?.StartsWith("Read at each snapshot", StringComparison.Ordinal) == true);
        Ui.Click(also);
        window.KeyTextInput("total * 10");
        Ui.Click(Button(popup, "Done"));
        Assert.Equal(["total * 10"], window.Debugger.Breakpoints.In(file).Single().Snapshot!.Expressions);
        // A verbatim string's backslash ends nothing and hides no ';', and the popup left as it opened keeps both (#4137).
        foreach (string? typed in (string?[])["@\"C:\\\"; total * 10", null, "total * 10"])
        {
            Ui.Run(window, AppActions.EditBreakpoint);
            BreakpointPopup edited = Assert.IsType<BreakpointPopup>(window.Popup);
            Ui.Settle();
            if (typed is not null)
            {
                TextBox field = edited.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == DebuggingWords.CapturesPlaceholder.Shown);
                Ui.Click(field);
                field.SelectAll();
                window.KeyTextInput(typed);
            }
            Ui.Click(Button(edited, "Done"));
            Assert.Equal(typed == "total * 10" ? [typed] : ["@\"C:\\\"", "total * 10"], window.Debugger.Breakpoints.In(file).Single().Snapshot!.Expressions);
        }
        foreach ((string written, bool inVisualBasic, string[] expressions) in ((string, bool, string[])[])
            [("@\"a\"\"; b\\\"; c", false, ["@\"a\"\"; b\\\"", "c"]), ("\"a\\\"; b\"; c", false, ["\"a\\\"; b\"", "c"]), ("$\"{x};\"; ';'; F(() => { G(); })", false, ["$\"{x};\"", "';'", "F(() => { G(); })"]),
                ("\"C:\\\"; c", true, ["\"C:\\\"", "c"]), ("\"a\"\"; b\"; c", true, ["\"a\"\"; b\"", "c"])])
        {
            Assert.Equal(expressions, SnapshotPoint.Split(written, inVisualBasic));
        }
        // A limit given and then cleared is the default again.
        foreach ((string given, int? kept) in new (string, int?)[] { ("2", 2), (string.Empty, null) })
        {
            Ui.Run(window, AppActions.EditBreakpoint);
            BreakpointPopup again = Assert.IsType<BreakpointPopup>(window.Popup);
            Ui.Settle();
            TextBox most = again.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText == $"{BreakpointHits.CaptureLimit}");
            Ui.Click(most);
            most.SelectAll();
            Ui.Press(window, "BACK_SPACE");
            if (given.Length > 0)
            {
                window.KeyTextInput(given);
            }
            Ui.Click(Button(again, "Done"));
            Assert.True(window.Debugger.Breakpoints.In(file).Single().Snapshot!.Limit == kept,
                $"The snapshot point's limit given as '{given}' is {window.Debugger.Breakpoints.In(file).Single().Snapshot!.Limit}, not {kept?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "the default"}");
        }

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end without stopping");
        DebugModel debug = window.BottomPanel.Debug;
        Assert.Contains("total 6", debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal([3, 2, 1], debug.Snapshots.Select(s => s.Number));
        DebugView view = window.DebugWindow;
        Assert.True(window.Perform(AppActions.ShowDebugSnapshots), $"Snapshots did not show: {Ui.Said(window)}");
        // Each row says what its point read at that turn, so the snapshots read as a log, none opened.
        Ui.Settle();
        string[] read = [.. debug.Snapshots.Select(taken => Ui.Row(view.SnapshotsList, taken).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
            .Select(t => string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? [])).FirstOrDefault(t => t.StartsWith("total * 10: ", StringComparison.Ordinal)) ?? "nothing read")];
        Assert.True(read.SequenceEqual(["total * 10: 60", "total * 10: 30", "total * 10: 10"]),
            $"The snapshots' rows read [{string.Join(" | ", read)}], where each says its point's read as every value beside the code is said, name: value");
        Ui.Click(Ui.Row(view.SnapshotsList, debug.Snapshots[^1]));
        Ui.Press(window, "Enter");
        Assert.True((Value(window, "total * 10"), Value(window, "i"), Value(window, "total")) == ("10", "1", "1") && debug.Frames[0].Line == atLine + 1,
            $"The first turn's snapshot shows total * 10 {Value(window, "total * 10")}, i {Value(window, "i")} and total {Value(window, "total")} at line {debug.Frames[0].Line}, where they were 10, 1 and 1 at line {atLine + 1}");
        Banner over = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Snapshot", StringComparison.Ordinal) == true);
        string banner = over.Said!;
        // Over the snapshot's values as over a recorded moment's: the past's ground and its history mark.
        Assert.True(over.GetVisualDescendants().OfType<RowIcon>().Any(i => i.DataKey == IconKeys.History),
            "The snapshot's banner has no history mark, where every past stop's banner reads as the past");
        Assert.True(System.Text.RegularExpressions.Regex.IsMatch(banner, $@"^Snapshot 1 of SnapshotPoint\.cs:{atLine + 1}, taken at \d\d:\d\d:\d\d\.\d{{3}} on Main Thread\. The program was held [\d.,]+ (ms|s)\. Not read: values past its first 1,000\.$"),
            $"The first snapshot's banner says {banner}, where it says what of the million-element array it left unread");
        Assert.Equal(Refusals.SnapshotValue.Shown, Row(window, "total")!.NoSetting);
        // A list and a record read from what each stores, shown as a stop shows them.
        VariableNode seen = Row(window, "seen")!;
        VariableNode turn = Row(window, "turn")!;
        VariableNode big = Row(window, "big")!;
        Assert.True((seen.TypeLabel, seen.Value, turn.TypeLabel, turn.Value, big.TypeLabel) == ("{List<int>} ", "Count = 1", "", "Turn { Name = turn 1, Total = 1 }", ""),
            $"The snapshot shows seen as {seen.TypeLabel}{seen.Value}, turn as {turn.TypeLabel}{turn.Value} and big as {big.TypeLabel}{big.Value}, a type by its short name and a record's and an array's said once");
        // The short name's type whole in its tip, and narrower than its row, the type gives way before the value.
        Ui.Settle();
        Control seenRow = view.VariablesList.ContainerFromItem(seen)!;
        TextBlock seenType = seenRow.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "{List<int>}");
        TextBlock seenValue = seenRow.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Count = 1");
        // Its name before its value as every value shown with its name reads: "seen: {List<int>} Count = 1".
        string drawn = string.Concat(seenRow.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
        Assert.True(drawn == "seen: {List<int>}Count = 1", $"Variables draws seen's row as \"{drawn}\", not its name, a colon, its type and its value");
        Assert.Equal("System.Collections.Generic.List<int>", ToolTip.GetTip(seenType));
        ShrinkingRow narrowed = seenRow.GetVisualDescendants().OfType<ShrinkingRow>().First();
        narrowed.Measure(Size.Infinity);
        (double whole, double typeWide, double valueWide) = (narrowed.DesiredSize.Width, seenType.DesiredSize.Width, seenValue.DesiredSize.Width);
        narrowed.Measure(new Size(whole - typeWide / 2, ListRow.Height));
        Assert.True(seenValue.DesiredSize.Width >= valueWide - 0.5 && seenType.DesiredSize.Width < typeWide,
            $"Narrowed by half its type, the row cut its value to {seenValue.DesiredSize.Width} of {valueWide} and its type to {seenType.DesiredSize.Width} of {typeWide}, where the type gives way first");
        narrowed.InvalidateMeasure();
        // Opened twice before its items have come, as two presses do, it asks for them and lists them once (#4159).
        Func<int, Task<IReadOnlyList<DapVariable>>> loads = debug.Tree.Load!;
        TaskCompletionSource come = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        debug.Tree.Load = async reference =>
        {
            asked++;
            await come.Task;
            return await loads(reference);
        };
        Task twice = Task.WhenAll(debug.Tree.Toggle(seen), debug.Tree.Toggle(seen));
        come.SetResult();
        Ui.Await(twice, "seen's items to open");
        debug.Tree.Load = loads;
        Assert.Equal(1, asked);
        Assert.Equal(["1"], debug.Tree.Rows.Where(r => r.Parent == seen && r.Name.StartsWith('[')).Select(r => r.Value));
        // A million elements' ranges kept only as far as the snapshot's thousand values reach.
        Ui.Await(debug.Tree.Expand(big), "big's ranges to open");
        int ranges = debug.Tree.Rows.Count(r => r.Parent == big);
        Assert.True(ranges is > 0 and < 1_000, $"The snapshot kept {ranges} of the million-element array's ten thousand ranges, where it reads a thousand values");
    }

    /// <summary>A temporary breakpoint set by its action stops at the loop's first turn and is gone from the gutter; a
    /// breakpoint whose popup has it wait for a tracepoint that holds at the third turn passes the turns before it by and
    /// stops at the third and fourth, the tracepoint going on; the Breakpoints window names every kind of each and sits within
    /// the window at its narrowest; the tracepoint taken away, it waits no more, which the window says once.</summary>
    private void A_temporary_breakpoint_stops_once_and_goes_and_one_waiting_for_a_tracepoint_stops_only_after_it(MainWindow window)
    {
        string file = SelectCase(window, "temporary-bp", "TemporaryBp.cs");
        int addLine = LineIn(file, "total += i;");
        int atLine = LineIn(file, "Console.WriteLine($\"at {i}\");");
        int subLine = LineIn(file, "total -= 0;");
        string addLoc = $"TemporaryBp.cs:{addLine + 1}";
        string atLoc = $"TemporaryBp.cs:{atLine + 1}";
        string subLoc = $"TemporaryBp.cs:{subLine + 1}";
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(addLine, 4));
        Ui.Run(window, AppActions.ToggleTemporaryBreakpoint);
        Assert.Contains(new LineMark(addLine, LineMarkKind.Breakpoint, Temporary: true), editor.LineMarks);

        editor.GoTo(new TextPosition(atLine, 4));
        Ui.Run(window, AppActions.EditBreakpoint);
        BreakpointPopup tracepoint = Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        window.KeyTextInput("i == 3");
        Ui.Click(tracepoint.GetVisualDescendants().OfType<CheckBox>().First(c => (c.Content as string) == "Suspend execution"));
        Ui.Click(Button(tracepoint, "Done"));
        editor.GoTo(new TextPosition(subLine, 4));
        Ui.Run(window, AppActions.EditBreakpoint);
        BreakpointPopup waiting = Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        ComboBox waitFor = waiting.GetVisualDescendants().OfType<ComboBox>().Single();
        Assert.Equal([BreakpointProperties.WaitsForNone.English, addLoc, atLoc], SettingsTests.Choices(waitFor).OfType<string>());
        waitFor.SelectedItem = atLoc;
        Ui.Click(Button(waiting, "Done"));
        LineBreakpoint traced = window.Debugger.Breakpoints.In(file).Single(b => b.Line == atLine);
        Assert.Same(traced, window.Debugger.Breakpoints.In(file).Single(b => b.Line == subLine).WaitsFor);
        Assert.Contains(new LineMark(subLine, LineMarkKind.Breakpoint, Waiting: true), editor.LineMarks);
        // The Breakpoints window's rows name every kind each is.
        BreakpointsWindow listed = OpenBreakpoints(window);
        Assert.Equal(["once", "does not stop, when i == 3", $"after {atLoc}"], listed.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.Tag is LineBreakpoint)
            .Select(i => ((Panel)i.Content!).Children.OfType<TextBlock>().Where(t => t.IsVisible).ElementAt(1).Text));
        // Its foot is a dialog's footer's row, with one way to remove a breakpoint: the list's −.
        Button[] footed = [.. listed.GetVisualDescendants().OfType<Button>().Where(b => b.Parent is StackPanel row && row.Classes.Contains(StyleClasses.Footer))];
        Assert.True(footed.Select(b => b.Content as string).Order(StringComparer.Ordinal).SequenceEqual(["Done", "Export…", "Go to Source", "Import…"])
            && !listed.GetVisualDescendants().OfType<Button>().Any(b => b.Content as string == "Remove"),
            $"The Breakpoints window's footer holds {string.Join(", ", footed.Select(b => b.Content))} in DialogFooter's rows, where Go to Source, Done, Import… and Export… stand "
            + "there and no Remove button repeats the list's −");
        Ui.Press(window, "Escape");
        // At the window's narrowest the chosen breakpoint's boxes and fields stand within it, none cut or over another.
        double width = window.Width;
        window.Width = MainWindow.SmallestWidth;
        BreakpointsWindow narrow = OpenBreakpoints(window);
        Ui.Settle();
        List<string> faults = LayoutFaults.Of(window, narrow, $"At {MainWindow.SmallestWidth} wide the Breakpoints window");
        Ui.Press(window, "Escape");
        window.Width = width;
        Assert.Empty(faults);

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Value(window, "i") is not null, "the temporary breakpoint's stop");
        Assert.Equal("1", Value(window, "i"));
        Ui.WaitFor(() => window.Debugger.Breakpoints.In(file).All(b => b.Line != addLine), "the temporary breakpoint gone once it stopped");
        Assert.DoesNotContain(editor.LineMarks, m => m.Line == addLine && m.Kind != LineMarkKind.ExecutionPoint);
        foreach (string turn in new[] { "3", "4" })
        {
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Value(window, "i") is not null, $"the waiting breakpoint's stop at turn {turn}");
            Assert.True(Value(window, "i") == turn && window.BottomPanel.Debug.Frames[0].Line == subLine + 1,
                $"The program stopped at line {window.BottomPanel.Debug.Frames[0].Line} with i {Value(window, "i")}, where the breakpoint waiting for the tracepoint stops at line {subLine + 1} on turn {turn}");
        }
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("total 10", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        editor.GoTo(new TextPosition(atLine, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        LineBreakpoint freed = window.Debugger.Breakpoints.In(file).Single(b => b.Line == subLine);
        Assert.True(freed.WaitsFor is null, $"The breakpoint still waits for {freed.WaitsFor?.Location}, taken away");
        Assert.Contains(new LineMark(subLine, LineMarkKind.Breakpoint), editor.LineMarks);
        Assert.Equal($"{subLoc} waits for no other breakpoint now and stops as a plain breakpoint: {atLoc}, which it waited for, was removed", window.Status);
    }

    /// <summary>Toggle Method Breakpoint at a method's declaration marks the line with a diamond and stops as each call of the
    /// method begins, with its arguments, never listing the call before's while slow watches hold its own back, more added as
    /// those are read; at a constructor's and at an overload's taking ref string?, it stops in that constructor and that overload alone, never the
    /// overload beside it; the Breakpoints window lists each by its name, and the action again takes it away.</summary>
    private void A_method_breakpoint_set_at_its_declaration_stops_as_each_call_begins(MainWindow window)
    {
        string file = SelectCase(window, "method-bp", "MethodBp.cs");
        int addDecl = LineIn(file, "public static int Add(int a, int b)");
        int addReturn = LineIn(file, "return a + b;");
        int noMethod = LineIn(file, "static class Sum");
        int ctorDecl = LineIn(file, "public Tally(int start)");
        int refNoteDecl = LineIn(file, "public void Note(ref string? text)");
        int refNoteBody = LineIn(file, "text += \"!\";");
        string[] slow = ["Slowly.Value()", "Slowly.Value() + 1", "Slowly.Value() + 2"];
        // What the status bar says of a stop, without how much is recorded by then.
        string Stopped() => window.Status?.Split(" · ")[0] ?? string.Empty;
        void Listed(string[] watches) => Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Name).SequenceEqual(watches),
            () => $"the watches {string.Join(", ", watches)}, where {string.Join(", ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => $"{r.Name} = {r.Value}"))} are listed");
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(addDecl, ColumnIn(file, addDecl, "Add")));
            Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run: {Ui.Said(window)}");
            MethodBreakpoint add = Assert.Single(window.Debugger.Breakpoints.Methods);
            Assert.Equal(("Sum.Add(int, int)", addDecl), (add.Name, add.Line));
            Assert.Contains(new LineMark(addDecl, LineMarkKind.Breakpoint, Method: true), editor.LineMarks);
            editor.GoTo(new TextPosition(noMethod, 0));
            Assert.Equal(Refusals.NoMethodAtCaret.Shown, window.Actions.WhyNot(AppActions.ToggleMethodBreakpoint, window.Actions.Context())?.Shown);
            editor.GoTo(new TextPosition(ctorDecl, ColumnIn(file, ctorDecl, "Tally")));
            Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run at the constructor: {Ui.Said(window)}");
            editor.GoTo(new TextPosition(refNoteBody, ColumnIn(file, refNoteBody, "text")));
            Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run in Note's body: {Ui.Said(window)}");
            Assert.Equal([("Sum.Add(int, int)", addDecl), ("Tally..ctor(int)", ctorDecl), ("Tally.Note(ref string?)", refNoteDecl)], window.Debugger.Breakpoints.Methods.Select(m => (m.Name, m.Line)));

            string chord = OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter";
            int errors = IdeErrors.Errors.Count;
            StartDebugging(window);
            foreach (string a in new[] { "1", "3" })
            {
                WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Value(window, "a") is not null, $"the method breakpoint's stop with a {a}");
                Assert.True(Value(window, "a") == a && window.BottomPanel.Debug.Frames[0].Line == addDecl + 2,
                    $"The program stopped at line {window.BottomPanel.Debug.Frames[0].Line} with a {Value(window, "a")}, where Add's breakpoint stops as its call with a {a} begins");
                Assert.Contains(new LineMark(addDecl, LineMarkKind.BreakpointBound, Method: true), editor.LineMarks);
                if (a == "1")
                {
                    // Read before the stop's values at every stop, so the next call's come well after its frames (#2492).
                    Ui.Run(window, AppActions.Evaluate);
                    window.KeyTextInput("Slowly.Value()");
                    Ui.Press(window, chord);
                    Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Value == "0"), "the slow watch read at the first call's stop");
                    string paused = Stopped();

                    // Two more added while the first is read again, and one while the next stop reads them all: each is listed (#4134).
                    foreach (string more in slow[1..])
                    {
                        window.KeyTextInput(more);
                        Ui.Press(window, chord, settle: false);
                    }
                    Listed(slow);
                    Ui.Run(window, AppActions.Resume);
                    Ui.Run(window, AppActions.Evaluate);
                    window.KeyTextInput("a * 100");
                    Ui.Press(window, chord, settle: false);
                    Listed([.. slow, "a * 100"]);
                    Ui.WaitFor(() => Stopped() == paused, () => $"the status bar to say the next stop as it said the one before, \"{paused}\", where it says \"{window.Status}\"");
                    Assert.True(IdeErrors.Errors.Count == errors, $"A watch added while the watches were read was an error: {string.Join("; ", IdeErrors.Errors.Skip(errors))}");
                    editor.Focus();
                    continue;
                }
                Ui.Run(window, AppActions.Resume);
            }
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Value(window, "start") is not null, "the constructor's method breakpoint's stop");
            Assert.True(Value(window, "start") == "10" && window.BottomPanel.Debug.Frames[0].Name.Contains("Tally..ctor", StringComparison.Ordinal),
                $"The program stopped in {window.BottomPanel.Debug.Frames[0].Name} with start {Value(window, "start")}, where Tally's constructor stops as it begins with start 10");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended || (window.Debugger.Session?.State == DebugState.Paused && Value(window, "text") is not null),
                "the method breakpoint's stop in Note");
            Assert.True(window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames[0].Line == refNoteDecl + 2 && Value(window, "text")?.Contains("kept", StringComparison.Ordinal) == true,
                $"The program {window.Debugger.Session?.State} at line {window.BottomPanel.Debug.Frames.FirstOrDefault()?.Line} with text {Value(window, "text")}, where Note's overload taking ref string? stops as it begins, never the one taking string");
            RemoveWatches(window, [.. slow, "a * 100"]);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end, Note's other overload passed");

            BreakpointsWindow breakpoints = OpenBreakpoints(window);
            Assert.Contains("Sum.Add(int, int)", breakpoints.Listed.Select(b => b.Location));
            breakpoints.Close();
            editor.GoTo(new TextPosition(addReturn, ColumnIn(file, addReturn, "return")));
            Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), $"Toggle Method Breakpoint did not run: {Ui.Said(window)}");
            Assert.Equal(["Tally..ctor(int)", "Tally.Note(ref string?)"], window.Debugger.Breakpoints.Methods.Select(m => m.Name));
        }
        finally
        {
            RemoveWatches(window, [.. slow, "a * 100"]);
        }
    }

    /// <summary>A temporary line breakpoint, a method breakpoint added by its name in the Breakpoints window and a line
    /// breakpoint waiting for it, exported to a file, are each set again as they were once taken away and the file imported;
    /// imported again, it adds nothing.</summary>
    private void Breakpoints_exported_to_a_file_come_back_as_they_were_when_imported(MainWindow window)
    {
        string dir = TestFolders.Create("breakpoints-");
        string exported = Path.Combine(PathNames.Canonical(dir), "breakpoints.json");
        Func<Task<string?>> exportPicker = window.PickBreakpointsExport;
        Func<Task<string?>> importPicker = window.PickBreakpointsImport;
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            window.PickBreakpointsExport = () => Task.FromResult<string?>(exported);
            window.PickBreakpointsImport = () => Task.FromResult<string?>(exported);
            editor.GoTo(new TextPosition(3, 4));
            Ui.Run(window, AppActions.ToggleTemporaryBreakpoint);
            BreakpointsWindow breakpoints = OpenBreakpoints(window);
            Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Add Breakpoint"));
            Ui.Choose(breakpoints.AddMenu, BreakpointsWindow.AddMethod.English);
            window.KeyTextInput("Program.Main");
            Ui.Press(window, "Enter");
            MethodBreakpoint main = Assert.IsType<MethodBreakpoint>(breakpoints.Chosen);
            Assert.Equal("Program.Main", main.Name);
            breakpoints.Close();
            editor.GoTo(new TextPosition(5, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            BreakpointStore store = window.Debugger.Breakpoints;
            store.Arrange(store.In(Program).Single(b => b.Line == 5), temporary: false, main);

            breakpoints = OpenBreakpoints(window);
            Ui.Click(Button(breakpoints, "Export…"));
            Ui.WaitFor(() => File.Exists(exported), "the breakpoints exported");
            string text = File.ReadAllText(exported);
            Assert.Contains("\"file\": \"Program.cs\"", text, StringComparison.Ordinal);
            Assert.Contains("\"temporary\": true", text, StringComparison.Ordinal);
            Assert.Contains("\"method\": \"Program.Main\"", text, StringComparison.Ordinal);
            breakpoints.Close();

            foreach (CodeBreakpoint set in store.All.Concat<CodeBreakpoint>(store.Methods).ToList())
            {
                store.Remove(set);
            }
            Assert.True(window.Perform(AppActions.ImportBreakpoints), $"Import Breakpoints did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => store.Methods.Count == 1, () => $"the file's breakpoints imported: {Ui.Said(window)}");
            Assert.Equal([(3, true, null), (5, false, "Program.Main")], store.In(Program).Select(b => (b.Line, b.Temporary, b.WaitsFor?.Location)));
            Assert.True(window.Perform(AppActions.ImportBreakpoints), $"Import Breakpoints did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => Ui.Said(window).Contains("held no breakpoint that is not set already", StringComparison.Ordinal), () => $"the second import adding nothing: {Ui.Said(window)}");
            Assert.Equal(2, store.In(Program).Count);
        }
        finally
        {
            window.PickBreakpointsExport = exportPicker;
            window.PickBreakpointsImport = importPicker;
            TestFolders.Delete(dir);
        }
    }

    /// <summary>A stop above ifs and a switch whose conditions read a hidden base field, a float's sum, an unsigned value made
    /// real and a local fades each else not taken, and the switch's other sections, shows the value a local ahead will take,
    /// and leaves both branches of an if comparing or testing a method's result as they are; debug_state names the lines faded.
    /// A stop's line shows what it will give a local: after its value now where it assigns one, else in its place; in an
    /// async method a decimal's, an enum's and a nullable's too, which an agent is told.</summary>
    private void A_stop_greys_the_branches_ahead_its_values_say_wont_run_and_shows_the_values_ahead(MainWindow window)
    {
        string file = SelectCase(window, "branches", "Branches.cs");
        int Line(string code) => LineIn(file, code);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.True(window.Settings.GreyCodeAhead, "A stop does not grey the code ahead it won't run by default");
        window.Debugger.Breakpoints.Toggle(file, Line("if (hidden.Status > 0)"));
        window.Debugger.Breakpoints.Toggle(file, Line("\"coffee\""));
        window.Debugger.Breakpoints.Toggle(file, Line("int doubled"));
        window.Debugger.Breakpoints.Toggle(file, Line("decimal unit"));
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the stop above the if");
        Ui.WaitFor(() => editor.Faded.Count > 0, "the code the stop won't run faded");
        string text = editor.Document.Snapshot.ToString();
        string faded = string.Join(" | ", editor.Faded.Select(r => text.Substring(r.Start, r.Length)));
        string[] fadedWords = ["hidden", "water", "one", "many", "exact", "huge"];
        string[] runWords = ["shown", "coffee", "two", "rounded", "big", "small", "checked", "not"];
        Assert.True(fadedWords.All(w => faded.Contains(w, StringComparison.Ordinal)) && !runWords.Any(w => faded.Contains(w, StringComparison.Ordinal)),
            $"The stop faded {faded}, where it is the elses not taken ({string.Join(", ", fadedWords)}), and not {string.Join(", ", runWords)}, "
            + "the base's Status being 1, the float's sum rounding to 16777216 and the unsigned value 4294967295, nor either side of the ifs on Count's and Check's results");
        Assert.Contains(new LineAnnotation(Line("int doubled"), "doubled: 4", LineAnnotationLook.Muted), editor.LineAnnotations);
        Passenger.App.Mcp.DebugSnapshot told = (Passenger.App.Mcp.DebugSnapshot)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "the stop as an agent is told it");
        (int water, int one, int check) = (Line("\"water\"") + 1, Line("\" one\"") + 1, Line("\"checked\"") + 1);
        Assert.True(told.WontRun is { } lines && Covered(lines, water) && Covered(lines, one) && !Covered(lines, check),
            $"debug_state said the lines {string.Join(", ", told.WontRun ?? [])} won't run, where they hold line {water}'s water and line {one}'s one, not line {check}'s checked");
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && editor.Faded.Count > 0, "the code ahead faded again after the step");
        // A line assigning name shows its value now and the one it will take; one declaring doubled, the one ahead alone.
        Ahead(Line("\"coffee\""), "name: \"tea shown\" → \"coffee\"", "name", "the stop assigning name");
        Ahead(Line("int doubled"), "doubled → 4", "doubled", "the stop declaring doubled");
        // An async method's locals are its state machine's fields: a decimal, an enum and a nullable among them.
        Ahead(Line("decimal unit"), "unit → 2.50", "unit", "the stop in an async method declaring unit");
        (string, string)[] later = [("decimal total", "total: 7.50"), ("Level level", "level: High"), ("int? spare", "spare: 3")];
        Assert.True(later.All(v => editor.LineAnnotations.Contains(new LineAnnotation(Line(v.Item1), v.Item2, LineAnnotationLook.Muted))),
            $"The async method's lines show {string.Join(", ", editor.LineAnnotations.Where(a => a.Look == LineAnnotationLook.Muted).Select(a => a.Text.English))} ahead, "
            + $"where they show {string.Join(", ", later.Select(v => v.Item2))}");
        Passenger.App.Mcp.DebugSnapshot inAsync = (Passenger.App.Mcp.DebugSnapshot)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "the async stop as an agent is told it");
        string totalAhead = $"Branches.cs:{Line("decimal total") + 1}: total: 7.50";
        Assert.True(inAsync.ValuesAhead?.Contains(totalAhead) == true,
            $"debug_state's valuesAhead at the async stop are {string.Join(", ", inAsync.ValuesAhead ?? [])}, where they hold {totalAhead}");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State != DebugState.Paused && editor.Faded.Count == 0, "the faded code cleared as the program runs on");

        void Ahead(int line, string shown, string name, string what)
        {
            int stops = window.Debugger.Session!.Stops;
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } session && session.Stops > stops
                && editor.LineAnnotations.Any(a => a.Line == line && a.Text.English == shown),
                () => $"{what} to show {shown} after its line, where it shows {string.Join(", ", editor.LineAnnotations.Where(a => a.Line == line).Select(a => a.Text.English))}");
            Assert.True(editor.LineAnnotations.Count(a => a.Line == line && a.Text.English.StartsWith(name, StringComparison.Ordinal)) == 1,
                $"At {what} its line shows {string.Join(", ", editor.LineAnnotations.Where(a => a.Line == line).Select(a => a.Text.English))}, where it names {name} once");
        }

        // Whether an agent's path:line or path:first-last names a line.
        static bool Covered(IReadOnlyList<string> said, int line) => said.Any(entry => entry[(entry.LastIndexOf(':') + 1)..].Split('-') is var bounds
            && int.Parse(bounds[0], System.Globalization.CultureInfo.InvariantCulture) <= line && line <= int.Parse(bounds[^1], System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>F9 and Debug stop the program at the line with its locals, in a Debug window that shares a side pane, its
    /// next hit on Resume and the step after it, each stop's line saying how long the program ran to it, which Settings
    /// turns off as it shows the change, before Apply; the menus of Variables and Frames copy a value, watch it and copy
    /// the stack.</summary>
    private static void A_breakpoint_set_with_F9_stops_the_program_there_with_its_locals_and_the_variables_and_frames_menus_copy_them(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.Contains(new LineMark(3, LineMarkKind.Breakpoint), editor.LineMarks);
        // Before a program is debugged the Debug window offers Debug alone, its steps greyed saying why once shown.
        Ui.Run(window, AppActions.ShowDebug);
        Passenger.App.ToolWindows.DebugView before = window.DebugWindow;
        Button stepOver = before.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepOver);
        Assert.True(!stepOver.IsEnabled && ToolTip.GetTip(stepOver) is string greyed && greyed.EndsWith(Refusals.NothingDebugged.Shown, StringComparison.Ordinal),
            $"Before debugging, Step Over is {(stepOver.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(stepOver) ?? "nothing"}");
        SaysNothingDebuggedOnce(window, "before debugging");

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the program to stop at the breakpoint");
        Ui.WaitFor(() => Value(window, "i") == "1", "the locals at the first stop");
        Assert.True(stepOver.IsEnabled && ToolTip.GetTip(stepOver) is string tip && !tip.Contains(Refusals.NothingDebugged.Shown, StringComparison.Ordinal),
            $"At the stop, Step Over is {(stepOver.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(stepOver) ?? "nothing"}");
        // The toolbar's configuration says its program is paused at the stop, not running.
        Ui.WaitFor(() => window.Listed(window.Session.Configurations.Chosen!).Shown.English == "Sum (paused)",
            () => $"the toolbar to say Sum is paused, where it says {window.Listed(window.Session.Configurations.Chosen!).Shown}");
        Assert.Equal("0", Value(window, "total"));
        Assert.Contains(new LineMark(3, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineMark(3, LineMarkKind.BreakpointBound), editor.LineMarks);
        // A program's top-level statements are named as such, in the person's language too, not by the compiler's <Main>$.
        DapStackFrame top = window.BottomPanel.Debug.Frames[0];
        UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
        Assert.True(top.Name.EndsWith("!Program (top-level statements)", StringComparison.Ordinal) && top.NameWords?.Said.In(pseudo) is { } named
            && named != "Program (top-level statements)" && named.Contains("Program", StringComparison.Ordinal),
            $"The stop's frame is named {top.Name}, {top.NameWords?.Said.In(pseudo) ?? "no words"} in the pseudo-locale, where it names the top-level statements in each language");
        Assert.Equal(4, top.Line);

        Passenger.App.Docking.DockHost dock = window.DockHost;
        dock.Move(dock[ToolWindowIds.Debug], Passenger.App.Docking.ToolAnchor.RightTop);
        Ui.Settle();
        Passenger.App.ToolWindows.DebugView debug = window.DebugWindow;
        Point origin = debug.TranslatePoint(default, window)!.Value;
        ListBox[] lists = [.. debug.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible)];
        // The frames and the values, and the Timeline's list beside them while the program records.
        Assert.Equal(debug.ShowsTimeline ? 3 : 2, lists.Length);
        foreach (ListBox list in lists)
        {
            Point at = list.TranslatePoint(default, window)!.Value;
            Assert.True(list.Bounds.Width >= debug.Bounds.Width / 4 && at.X + list.Bounds.Width <= origin.X + debug.Bounds.Width + 0.5,
                $"A list of the {debug.Bounds.Width:0.#} px Debug window is {list.Bounds.Width:0.#} px wide, ending at {at.X + list.Bounds.Width:0.#} where the window ends at {origin.X + debug.Bounds.Width:0.#}");
        }
        dock.Move(dock[ToolWindowIds.Debug], Passenger.App.Docking.ToolAnchor.BottomLeft);
        Ui.Settle();
        Assert.Contains(new LineAnnotation(0, "total: 0", LineAnnotationLook.Muted), editor.LineAnnotations);
        Assert.Contains(new LineAnnotation(1, "i: 1", LineAnnotationLook.Muted), editor.LineAnnotations);
        // The stop's own line shows total now and what the line gives it as it runs from the stop, never a later turn's.
        Ui.WaitFor(() => editor.LineAnnotations.Contains(new LineAnnotation(3, "total: 0 → 1", LineAnnotationLook.Muted)),
            () => $"the stop's line to show total now and the 1 it is about to take, where it shows {string.Join(", ", editor.LineAnnotations.Where(a => a.Line == 3).Select(a => a.Text.English))}");
        Assert.DoesNotContain(editor.LineAnnotations, a => a.Line > 3);
        LineAnnotation began = Assert.Single(editor.LineAnnotations, a => a.Look == LineAnnotationLook.Chip);
        // After the line's values, a time alone; the whole of it, from where and what the debugger held, in its card.
        Assert.True(began.Line == 3 && window.Debugger.Session?.Ran is { SinceStart: true } first && began.Text.English == DebuggingWords.TimeToStop(Durations.Words(first.Time)).English
            && editor.LineAnnotations.Last(a => a.Line == 3) == began && editor.LineAnnotations.Count(a => a.Line == 3) > 1,
            $"The first stop's line 4 reads {string.Join(" | ", editor.LineAnnotations.Where(a => a.Line == 3).Select(a => a.Text.English))} of a run of {window.Debugger.Session?.Ran}, "
            + "where its values come first, then how long the program ran");
        string whole = DebugController.Elapsed(window.Debugger.Session!.Ran!.Value).Capitalized().Shown;
        Ui.Hover(editor, editor.AnnotationBox(began.Line, began.Text.Shown)!.Value.Center);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains(whole, StringComparison.Ordinal) == true,
            () => $"the card of the time beside the line to say \"{whole}\", not \"{window.Assist.HoverText}\"");
        Ui.Hover(window.DebugWindow);

        long resumed = Stopwatch.GetTimestamp();
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => Value(window, "i") == "2", "the second stop");
        TimeSpan waited = Stopwatch.GetElapsedTime(resumed);
        Assert.Equal("1", Value(window, "total"));
        // i changed since the first stop, so its value after its line is drawn as changed.
        Assert.Contains(new LineAnnotation(1, "i: 2", LineAnnotationLook.Changed), editor.LineAnnotations);
        Assert.True(window.Debugger.Session?.Ran is { } ran && !ran.SinceStart && ran.Time > TimeSpan.Zero && ran.Time <= waited
            && editor.LineAnnotations.Contains(new LineAnnotation(3, DebuggingWords.TimeToStop(Durations.Words(ran.Time)), LineAnnotationLook.Chip)),
            $"The second stop's line said {string.Join(" | ", editor.LineAnnotations.Select(a => $"{a.Line + 1}: {a.Text}"))} of a run of {window.Debugger.Session?.Ran}, "
            + $"where it says the time since the last stop, more than none and at most the {Durations.Said(waited)} the test waited");

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line != 3), "the step");
        Ui.WaitFor(() => Value(window, "total") == "3", "the values after the step");
        int stepLine = editor.LineMarks.First(m => m.Kind == LineMarkKind.ExecutionPoint).Line;
        Assert.True(editor.LineAnnotations.Count(a => a.Look == LineAnnotationLook.Chip) == 1
            && editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Chip && a.Line == stepLine && a.Text.English == DebuggingWords.TimeToStop(Durations.Words(window.Debugger.Session!.Ran!.Value.Time)).English),
            $"After the step the lines said {string.Join(" | ", editor.LineAnnotations.Select(a => $"{a.Line + 1}: {a.Text}"))}, where the step's line {stepLine + 1} alone says how long the program ran since the last stop");
        Assert.True(window.Settings.ShowElapsedAtStops, "A stop's line does not say how long the program ran by default");
        Passenger.App.Settings.SettingsDialog settingsDialog = window.ShowSettings();
        Ui.Settle();
        settingsDialog.Query = "how long the program ran";
        Ui.Settle();
        Assert.Contains("Show how long the program ran at each stop", settingsDialog.Shown);
        settingsDialog.Change(s => s with { ShowElapsedAtStops = false });
        Ui.Settle();
        Assert.True(!editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Chip) && window.Settings.ShowElapsedAtStops,
            $"Turned off in Settings, not yet applied, the stop's line still said {string.Join(" | ", editor.LineAnnotations.Select(a => a.Text))}");
        settingsDialog.Close();
        Ui.Settle();
        Assert.Contains(editor.LineAnnotations, a => a.Look == LineAnnotationLook.Chip && a.Line == stepLine);
        Assert.True(window.Debugger.LastStopTimes is { Asked: "step over", ToStop: { }, Frames: var framed, Locals: var listed }
            && framed <= listed,
            $"The step's stop was not timed cleanly: {window.Debugger.LastStopTimes}");
        Assert.Contains("Debugging Sum: step over stopped", Ui.IdeLog(), StringComparison.Ordinal);

        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        window.DebugWindow.VariablesList.SelectedItem = view.Tree.Rows.First(r => r.Depth == 0 && r.Name == "i");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Copy Value");
        Ui.WaitFor(() => Ui.Clipboard(window) == "2", "the value on the clipboard");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == "i" && r.Value == "2"), "the watch");
        ListBox frames = window.DebugWindow.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, view.FrameRows));
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Contains("Program (top-level statements)", StringComparison.Ordinal) == true, "the stack on the clipboard");
        Assert.Contains($"Program.cs:{view.Frames[0].Line}", Ui.Clipboard(window), StringComparison.Ordinal);

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        // The end the person asked for is said as such, not as the signal the system ended the program with.
        Ui.WaitFor(() => window.Status == "Sum stopped", () => $"the status bar to say the program stopped as asked, where it says {window.Status}");
        Assert.DoesNotContain(editor.LineMarks, m => m.Kind == LineMarkKind.ExecutionPoint);
        Assert.Contains(new LineMark(3, LineMarkKind.Breakpoint), editor.LineMarks);
        Assert.Empty(editor.LineAnnotations);
        // Asked to end it runs on to its end, and what it may still write by then brings the Console page.
        window.BottomPanel.Debug.ShowTab(console: false);
        // Its run recorded, the ended program's Debug window says as much as before it began, at any display scale.
        SaysNothingDebuggedOnce(window, "once Sum stopped");
        try
        {
            window.ApplySettings(window.Settings with { DisplayScale = 0.75 });
            SaysNothingDebuggedOnce(window, "once Sum stopped, at a 75% display scale,");
        }
        finally
        {
            window.ApplySettings(window.Settings with { DisplayScale = 1 });
        }
    }

    /// <summary>As the program debugged ends the Console page comes to the front, what the program wrote being all there is to
    /// read, unless the person went to another page since the stop (#3591).</summary>
    private static void The_programs_end_brings_what_it_wrote_but_from_a_page_the_person_went_to(MainWindow window)
    {
        Passenger.App.ToolWindows.DebugModel debug = window.BottomPanel.Debug;
        window.DockHost.Hide(ToolWindowIds.Debug);
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        foreach (bool goes in (bool[])[false, true])
        {
            Stopped();
            if (goes)
            {
                Ui.Click(window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "debugMemoryTab"));
            }
            window.Debugger.Breakpoints.Clear();
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => !window.Debugger.IsDebugging, "the program to run to its end");
            Ui.Settle();
            Assert.True(debug.Console.Document.Snapshot.ToString().Contains("total 6", StringComparison.Ordinal) && window.DockHost.IsShown(ToolWindowIds.Debug), "What the program wrote is not in a Debug window left open");
            Assert.True(debug.IsConsoleShown != goes && debug.IsMemoryShown == goes, $"The program's end {(goes ? "took the person from the Memory page they went to" : "left an empty Debugger page before what the program wrote")}");
            Ui.Run(window, AppActions.ToggleBreakpoint);
        }

        void Stopped()
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && window.DockHost.IsShown(ToolWindowIds.Debug), "the program to stop at the breakpoint, in the Debug window");
            Ui.Settle();
            Assert.False(debug.IsConsoleShown, "The stop did not bring the Debugger page");
        }
    }

    /// <summary>The Debug window that came for a program that writes nothing goes back as it is stopped, by the window's own Stop
    /// too, which makes it no one's to keep; one the person opened stays (#3686). Modules and Performance Profiler have their
    /// icons while it is debugged, moving none of the others', and after it only where the person opened one (#3779).</summary>
    private void A_Debug_window_that_came_by_itself_goes_with_nothing_to_read_and_one_the_person_opened_stays(MainWindow window)
    {
        string file = SelectCase(window, "silent", "Silent.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "turns++;"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        window.DockHost.Hide(ToolWindowIds.Debug);
        window.DockHost.RestoreDefault();
        Ui.Settle();
        string[] before = Icons();
        Assert.True(Named(before, ToolWindowIds.Run) && Named(before, ToolWindowIds.NuGet) && !Named(before, ToolWindowIds.Modules) && !Named(before, ToolWindowIds.Profiler),
            $"Before anything is debugged the stripe has {string.Join(", ", before)}");
        Stopped();
        string[] during = Icons();
        Assert.True(Named(during, ToolWindowIds.Modules) && Named(during, ToolWindowIds.Profiler) && !before.Except(during).Any(),
            $"While a program is debugged the stripe has {string.Join(", ", during)}, where it had {string.Join(", ", before)}: Modules or Performance Profiler is missing, or another icon moved");
        Button stop = window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DebugWindowStop);
        Words says = LaunchWords.StopNamed(window.Debugger.Chosen!.Name);
        Assert.Equal((says.Shown, ActionTips.Named(says, ActionTips.Keys(AppActions.DebugWindowStop)).Shown), (AutomationProperties.GetName(stop), ActionTips.Of(stop)));
        Ui.Click(stop);
        WaitDebugging(window, () => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => !window.DockHost.IsShown(ToolWindowIds.Debug), () => $"the Debug window, which came by itself and has nothing to read, to go, its console saying \"{window.BottomPanel.Debug.Console.Document.Snapshot}\"");
        Ui.WaitFor(() => Icons().SequenceEqual(before), () => $"the stripe as it was once nothing is debugged, where it has {string.Join(", ", Icons())}, not {string.Join(", ", before)}");
        window.DockHost.Show(ToolWindowIds.Debug);
        Stopped();
        window.DockHost.Show(ToolWindowIds.Modules);
        window.DockHost.Show(ToolWindowIds.Debug);
        Ui.Run(window, AppActions.Stop);
        WaitDebugging(window, () => !window.Debugger.IsDebugging, "the session to end");
        Ui.Settle();
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Debug), "The Debug window the person opened went as the session ended");
        string[] after = Icons();
        Assert.True(Named(after, ToolWindowIds.Modules) && !Named(after, ToolWindowIds.Profiler) && !before.Except(after).Any(),
            $"Modules, opened while a program was debugged, and Performance Profiler, which came by itself, left the stripe with {string.Join(", ", after)}");
        window.DockHost.RestoreDefault();

        // The left stripe's icons, each with where it stands.
        string[] Icons() => [.. window.DockHost.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Where(b => b.Tag is string && b.IsEffectivelyVisible)
            .Select(b => (Id: (string)b.Tag!, At: Ui.Centre(b, window))).Where(b => b.At.X < 40).OrderBy(b => b.At.Y).Select(b => $"{b.Id} at {b.At.Y:0}")];

        static bool Named(string[] icons, string id) => icons.Any(i => i.StartsWith($"{id} at ", StringComparison.Ordinal));

        void Stopped()
        {
            StartDebugging(window);
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && window.DockHost.IsShown(ToolWindowIds.Debug), "the program to stop at the breakpoint, in the Debug window");
            Ui.Settle();
        }
    }

    private void A_breakpoint_keeps_to_its_code_as_lines_are_added_and_removed_above_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        Ui.Press(window, "Enter");
        Assert.Equal(5, Assert.Single(window.Debugger.Breakpoints.In(Program)).Line);
        Assert.Contains(new LineMark(5, LineMarkKind.Breakpoint), editor.LineMarks);

        Ui.Press(window, "Back");
        Assert.Equal(4, Assert.Single(window.Debugger.Breakpoints.In(Program)).Line);

        editor.GoTo(new TextPosition(4, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.Empty(window.Debugger.Breakpoints.In(Program));
        Assert.Empty(editor.LineMarks);
    }

    /// <summary>A breakpoint says its state where a person looks: the gutter's hover over one before debugging, one bound, one
    /// the debugger moved to the nearest line with code, one on a line with no code and one on a line written after the build,
    /// the last two with why and how to put it right; Problems' Breakpoints lists those two at their lines, and the hover
    /// says what a breakpoint carries. In the pseudo-locale the debugger's words of the line with no code, and of a watch it
    /// refused, read in the person's language, their English kept for an agent.</summary>
    private void A_breakpoints_hover_says_it_is_bound_moved_or_not_bound_and_why_and_problems_lists_those_that_will_not_stop(MainWindow window)
    {
        string file = SelectCase(window, "hover", "Hover.cs");
        int bound = LineIn(file, "total += i;");
        int writeLine = LineIn(file, "Console.WriteLine");
        int blank = writeLine - 1;
        int noCodeLine = LineIn(file, "// Nothing runs here.");
        CodeEditor editor = window.EditorArea.CodeEditor;
        foreach (int line in (int[])[bound, blank, noCodeLine])
        {
            editor.GoTo(new TextPosition(line, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
        }
        LineBreakpoint carrying = window.Debugger.Breakpoints.In(file).Single(b => b.Line == bound);
        window.Debugger.Breakpoints.Update(carrying, enabled: true, suspend: true, "i > 0", null, null);
        Assert.Equal("Breakpoint: it binds as the program is debugged\nCondition: i > 0", Hovered(window, editor, bound));

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the program to stop at the bound breakpoint");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(noCodeLine, LineMarkKind.BreakpointInvalid)), "the breakpoint on the line with no code refused");
        Assert.Equal("Breakpoint, bound: the program stops here\nCondition: i > 0", Hovered(window, editor, bound));
        Assert.Equal($"Breakpoint, moved to line {writeLine + 1}, the nearest line with code: the program stops there", Hovered(window, editor, blank));
        string noCode = Hovered(window, editor, noCodeLine);
        Assert.StartsWith("Breakpoint, not bound: it will not stop the program\nIts line has no code to stop at", noCode, StringComparison.Ordinal);
        Assert.EndsWith("put the breakpoint on a line with a statement", noCode, StringComparison.Ordinal);
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        // The window made for breakpoints marks the one refused as its line is, and says why in its row and its tip.
        LineBreakpoint without = window.Debugger.Breakpoints.In(file).Single(b => b.Line == noCodeLine);
        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow listed = Assert.IsType<BreakpointsWindow>(window.Popup);
        ListBoxItem refusedRow = listed.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.Tag == without);
        Assert.Equal(LineMarkKind.BreakpointInvalid, Assert.Single(refusedRow.GetVisualDescendants().OfType<BreakpointMark>()).Mark.Kind);
        Assert.Contains(refusedRow.GetVisualDescendants().OfType<TextBlock>(), t => t.IsVisible && t.Text == without.Message!.WithoutFullStop().Shown);
        Assert.Equal(noCode, ToolTip.GetTip((Control)refusedRow.Content!) as string);
        Ui.Press(window, "Escape");
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            string pseudo = Hovered(window, editor, noCodeLine);
            Assert.True(pseudo.Contains("ñöţ ƀöûñđ: îţ ŵîļļ ñöţ šţöþ ţĥé þŕöĝŕåɱ", StringComparison.Ordinal)
                && pseudo.Contains("Îţš ļîñé ĥåš ñö çöđé ţö šţöþ åţ", StringComparison.Ordinal) && !pseudo.Contains("no code", StringComparison.Ordinal),
                $"The hover of a breakpoint the debugger would not bind did not read its words and the debugger's in the person's language: {pseudo}");
            Ui.Settle();
            string[] threads = [.. window.DebugWindow.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
            Assert.True(threads.Any(t => t.Contains("Ṁåîñ Ţĥŕéåđ", StringComparison.Ordinal)) && !threads.Any(t => t.Contains("Main Thread", StringComparison.Ordinal)),
                $"The thread the program stopped on was not named in the person's language: {string.Join(" | ", threads.Where(t => t.Length > 0))}");
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput(string.Concat(Enumerable.Repeat("$\"{", 5_000)) + "0" + string.Concat(Enumerable.Repeat("}\"", 5_000)));
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Value.Contains("The expression nests deeper than the debugger reads", StringComparison.Ordinal)),
                () => $"the watch too deep to read refused: {string.Join("; ", view.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Value))}");
            VariableNode refused = view.Tree.Rows.First(r => r.Role == VariableRole.Watch && r.Value.Contains("nests deeper", StringComparison.Ordinal));
            Assert.True(refused.Shown.Contains("Ţĥé éẋþŕéššîöñ ñéšţš đééþéŕ ţĥåñ ţĥé đéƀûĝĝéŕ ŕéåđš", StringComparison.Ordinal) && refused.Value.StartsWith("error: ", StringComparison.Ordinal),
                $"The watch the debugger refused did not show its words in the person's language, their English kept: {refused.Shown} / {refused.Value}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        window.DebugWindow.VariablesList.SelectedItem = view.Tree.Rows.First(r => r.Role == VariableRole.Watch);
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Remove Watch");
        Ui.WaitFor(() => !view.Tree.Rows.Any(r => r.Role == VariableRole.Watch), "the refused watch removed");

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(0, LineMarkKind.BreakpointInvalid)), "the new line's breakpoint refused");
        Assert.Equal("Breakpoint, not bound: it will not stop the program\nIts line was written after the program being debugged was built: restart debugging to build it",
            Hovered(window, editor, 0));

        Ui.WaitFor(() => window.BottomPanel.Problems.BreakpointProblems.Count == 2, () => $"Problems' Breakpoints listing the two that will not stop; it lists {string.Join("; ", window.BottomPanel.Problems.BreakpointProblems.Select(p => p.Message))}");
        Assert.Equal([0, noCodeLine + 1], window.BottomPanel.Problems.BreakpointProblems.Select(p => p.Position.Line));
        Assert.All(window.BottomPanel.Problems.BreakpointProblems, p => Assert.Equal(file, p.Path));
        Assert.StartsWith("Breakpoint not bound: Its line was written after", window.BottomPanel.Problems.BreakpointProblems[0].Message, StringComparison.Ordinal);
        Assert.StartsWith("Breakpoint not bound: Its line has no code to stop at", window.BottomPanel.Problems.BreakpointProblems[1].Message, StringComparison.Ordinal);
        window.BottomPanel.Problems.Shown = ProblemsTab.Breakpoints;
        Assert.Contains(window.BottomPanel.Problems.Rows, r => r.Problem?.Position.Line == noCodeLine + 1);

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => window.BottomPanel.Problems.BreakpointProblems.Count == 0, "Problems' Breakpoints emptied as the session ended");
    }

    /// <summary>What the hover card says with the pointer rested on the gutter beside a line (from zero).</summary>
    private static string Hovered(MainWindow window, CodeEditor editor, int line)
    {
        window.MouseMove(new Point(0, 0), RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the last card gone as the pointer left the editor");
        Point at = editor.PointOf(editor.Document.Snapshot.GetLineStart(line));
        window.MouseMove(editor.TranslatePoint(new Point(4, at.Y + editor.LineHeight / 2), window)!.Value, RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card of the gutter beside line {line + 1}");
        return window.Assist.HoverText!;
    }

    /// <summary>Run to Cursor stops at its line whatever breakpoint stands there, one whose condition is false and a
    /// tracepoint alike, each as it was once the stop is made: the condition passed by on the loop's later turns.</summary>
    private static void Run_to_cursor_stops_at_a_line_holding_a_false_condition_or_a_tracepoint_each_as_it_was_after(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.EditBreakpoint);
        Ui.Settle();
        window.KeyTextInput("total > 100");
        Ui.Press(window, "Enter");
        Point gutter = Gutter(window, editor, 5);
        window.MouseDown(gutter, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(gutter, MouseButton.Left, RawInputModifiers.Shift);
        Ui.Settle();
        Assert.Contains(new LineMark(3, LineMarkKind.Breakpoint, Conditional: true), editor.LineMarks);
        Assert.Contains(new LineMark(5, LineMarkKind.Breakpoint, Tracepoint: true), editor.LineMarks);

        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 }, "the stop at the first line");
        // A breakpoint on its way cuts Run to Cursor short, which the status bar says, naming the line it ran for.
        editor.GoTo(new TextPosition(1, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 }, "Run to Cursor's stop at the breakpoint on its way");
        Assert.Contains(new LineMark(1, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.WaitFor(() => window.Status?.StartsWith("Sum: paused (breakpoint) before Run to Cursor reached line 4", StringComparison.Ordinal) == true,
            () => $"the status bar to say Run to Cursor stopped short of line 4, where it says {window.Status}");
        editor.GoTo(new TextPosition(1, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 3 }, "Run to Cursor's stop at the line whose condition is false");
        Assert.Contains(new LineMark(3, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.WaitFor(() => window.Status?.StartsWith("Sum: paused", StringComparison.Ordinal) == true && !window.Status.Contains("Run to Cursor", StringComparison.Ordinal),
            () => $"the status bar to say the program paused where Run to Cursor ran for, where it says {window.Status}");
        Ui.WaitFor(() => (Value(window, "i"), Value(window, "total")) == ("1", "0"),
            () => $"the stop's locals as the loop's first turn left them, where i is {Value(window, "i") ?? "not listed"} and total {Value(window, "total") ?? "not listed"}");

        editor.GoTo(new TextPosition(5, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 4 }, "Run to Cursor's stop at the tracepoint");
        Assert.Contains(new LineMark(5, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.WaitFor(() => Value(window, "total") == "6", () => $"the tracepoint's stop's total, listed as {Value(window, "total") ?? "nothing"}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("total 6", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
    }

    private void A_condition_typed_into_a_breakpoints_popup_decides_where_it_stops(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.EditBreakpoint);
        Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        window.KeyTextInput("i == 2");
        Ui.Press(window, "Enter");
        Assert.Null(window.Popup);
        LineBreakpoint breakpoint = Assert.Single(window.Debugger.Breakpoints.In(Program));
        Assert.Equal("i == 2", breakpoint.Condition);
        Assert.Contains(new LineMark(3, LineMarkKind.Breakpoint, Conditional: true), editor.LineMarks);

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Value(window, "i") is not null, "the stop the condition allows");
        Assert.Equal("2", Value(window, "i"));

        // The Breakpoints window open over the code as the program stops again steps aside, keeping the condition typed in it.
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        TextBox condition = breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true);
        Ui.Click(condition);
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta A" : "control A");
        window.KeyTextInput("i == 3");
        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 2 }, "the step's stop");
        Ui.WaitFor(() => window.Popup is null, "the Breakpoints window to step aside at the stop");
        Assert.Equal("i == 3", breakpoint.Condition);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 3 } && Value(window, "i") is not null, "the stop the condition kept allows");
        Assert.Equal("3", Value(window, "i"));
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    private void A_tracepoint_set_with_shift_click_logs_its_message_and_the_program_runs_on(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, 3);
        window.MouseDown(gutter, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseUp(gutter, MouseButton.Left, RawInputModifiers.Shift);
        Ui.Settle();
        Assert.Contains(new LineMark(3, LineMarkKind.Breakpoint, Tracepoint: true), editor.LineMarks);

        // The log message is two fields on from the condition.
        window.MouseDown(gutter, MouseButton.Right);
        window.MouseUp(gutter, MouseButton.Right);
        Ui.Settle();
        Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Press(window, "Tab");
        Ui.Press(window, "Tab");
        window.KeyTextInput("i is {i}, total {total}");
        Ui.Press(window, "Enter");
        Assert.Equal("i is {i}, total {total}", Assert.Single(window.Debugger.Breakpoints.In(Program)).LogMessage);

        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end without stopping");
        string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        // Each logged line says the tracepoint's place after it.
        string place = $"{ConsoleSink.PlaceApart}Program.cs:4";
        Assert.Contains($"i is 1, total 0{place}\ni is 2, total 1{place}\ni is 3, total 3{place}\n", console, StringComparison.Ordinal);
        Assert.Contains("total 6", console, StringComparison.Ordinal);
        // The tracepoint's lines are the debugger's, faint and in italics, never read as the program's own.
        window.ShowToolWindow(ToolWindowIds.Debug);
        window.BottomPanel.Debug.ShowTab(console: true);
        Ui.Settle();
        OutputView debugConsole = window.BottomPanel.Debug.Console;
        Assert.True(ConsoleColoursTests.LookAt(debugConsole, "i is 2, total 1") is { Opacity: < 1, Style: LookStyle.Italic } && ConsoleColoursTests.LookAt(debugConsole, "total 6") is null,
            $"The tracepoint's line was drawn {ConsoleColoursTests.LookAt(debugConsole, "i is 2, total 1")}, the program's {ConsoleColoursTests.LookAt(debugConsole, "total 6")}");
        // Its Rerun and Stop are the Debug window's, never the console's beside them.
        Assert.DoesNotContain(debugConsole.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible
            && b.Name is AppActions.RunWindowRerun or AppActions.RunWindowStop or AppActions.Rerun or AppActions.Stop);
        // Its place links to the tracepoint, which a click shows chosen in the Breakpoints window.
        Breakpoint tracepoint = Assert.Single(window.Debugger.Breakpoints.In(Program));
        FoundLink placeLink = Assert.Single(Ui.LinksIn(debugConsole.Links, $"i is 2, total 1{place}"));
        Assert.True(placeLink.Target is BreakpointLink { Breakpoint: var linked } && linked == tracepoint && placeLink.Start == "i is 2, total 1".Length + ConsoleSink.PlaceApart.Length,
            $"The tracepoint's line links {placeLink.Target} at {placeLink.Start}, where its place should lead to its breakpoint");
        Ui.ClickLink(debugConsole, $"i is 2, total 1{place}", link => link.Target is BreakpointLink);
        Assert.True(window.Popup is BreakpointsWindow { Chosen: var chosen } && chosen == tracepoint,
            $"A click on the tracepoint's place showed {window.Popup}, where the Breakpoints window should show the tracepoint chosen");
    }

    /// <summary>A method's breakpoint is acted on where it stands as a line's is: Enable or Disable turns it off, a click on its mark
    /// or Toggle takes it away, and none of them sets a line's beside it; beside a line's own the menu names both, ticked. The menu
    /// of a line with none adds each kind.</summary>
    private void A_lines_breakpoints_of_every_kind_go_and_are_turned_off_where_they_stand_and_the_menu_beside_the_code_adds_each_kind(MainWindow window)
    {
        string file = SelectCase(window, "method-bp", "MethodBp.cs");
        int line = LineIn(file, "public static int Add(int a, int b)");
        BreakpointStore store = window.Debugger.Breakpoints;
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(line, ColumnIn(file, line, "Add")));
        Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), window.Status);
        Ui.Settle();
        MethodBreakpoint method = Assert.Single(store.Methods);
        Ui.Run(window, AppActions.ToggleBreakpointEnabled);
        Assert.True(!method.Enabled && store.In(file).Count == 0, "Disable on a method breakpoint's line acted on another set beside it");
        Ui.Run(window, AppActions.ToggleBreakpointEnabled);
        Ui.Run(window, AppActions.EditBreakpoint);
        Assert.True(window.Popup is BreakpointPopup { Properties.Breakpoint: var edited } && edited == method, "Edit on a method breakpoint's line edits another");
        Ui.Press(window, "Escape");
        Ui.Click(editor, Beside());
        Assert.True(store.Methods.Count == 0 && store.In(file).Count == 0, "A click on a method breakpoint's mark did not take it away, or set a line's beside it");

        Assert.Equal([DebuggingWords.AddBreakpoint.Shown, DebuggingWords.AddTracepoint.Shown, DebuggingWords.AddTemporaryBreakpoint.Shown, Passenger.App.Vcs.VcsWords.AddSnapshotPoint.Shown], Offered().Take(4).Select(i => i.Header as string));
        Ui.Choose(window.OpenContextMenu, DebuggingWords.AddTracepoint.Shown);
        Assert.False(Assert.Single(store.In(file)).Suspend);
        Assert.True(window.Perform(AppActions.ToggleMethodBreakpoint), window.Status);
        Ui.Settle();
        Assert.Equal([(WindowWords.LineBreakpointChoice.Shown, true), (DebuggingWords.KindMethodBreakpoint.Shown, true)], Offered().Take(2).Select(i => (i.Header as string, i.IsChecked)));
        window.OpenContextMenu!.Close();
        Ui.Click(editor, Beside());
        Assert.True(store.On(file, line).Count == 0, "A click beside a line holding two breakpoints left one there");

        Point Beside() => new(8, editor.PointOf(editor.Document.Snapshot.GetLineStart(line)).Y + (editor.LineHeight / 2));

        MenuItem[] Offered()
        {
            Ui.RightClick(editor, Beside());
            return [.. (window.OpenContextMenu ?? throw new Xunit.Sdk.XunitException("A right click beside the line opened no menu")).Items.OfType<MenuItem>()];
        }
    }

    /// <summary>The Breakpoints window's rows' marks, in its order.</summary>
    private static LineMark[] Marks(BreakpointsWindow breakpoints) => [.. breakpoints.GetVisualDescendants().OfType<BreakpointMark>().Select(m => m.Mark)];

    private void The_breakpoints_window_lists_every_breakpoint_and_turns_one_off(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(5, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal(["Program.cs:4", "Program.cs:6", ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        // Each line breakpoint beside its line's code, and the runtime's one name over every kind of its breakpoints.
        Ui.WaitFor(() => breakpoints.CodeShown.SequenceEqual(["total += i;", "Console.WriteLine($\"total {total}\");"]),
            () => $"each line breakpoint's row beside its code: [{string.Join(", ", breakpoints.CodeShown)}]");
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == ".NET Exception Breakpoints");
        Assert.DoesNotContain(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("CLR", StringComparison.Ordinal) == true);
        CheckBox first = breakpoints.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content is null);
        first.IsChecked = false;
        Assert.False(window.Debugger.Breakpoints.In(Program)[0].Enabled);
        Assert.Contains(new LineMark(3, LineMarkKind.BreakpointDisabled), editor.LineMarks);
        // Its rows are marked as the lines are, and it says at its top that all are muted, with the way back.
        Assert.Equal([LineMarkKind.BreakpointDisabled, LineMarkKind.Breakpoint], Marks(breakpoints).Take(2).Select(m => m.Kind));
        window.Debugger.Breakpoints.SetMuted(true);
        Ui.Settle();
        Passenger.App.Banner notice = Assert.Single(breakpoints.GetVisualDescendants().OfType<Passenger.App.Banner>());
        Assert.Equal(DebuggingWords.AllMuted.Shown, notice.Said);
        Assert.All(Marks(breakpoints), m => Assert.True(m.Muted, "A row of the Breakpoints window is not marked muted while every breakpoint is"));
        Ui.Click(Assert.Single(notice.GetVisualDescendants().OfType<Button>()));
        Assert.True(!window.Debugger.Breakpoints.Muted && notice.Said is null && Marks(breakpoints).All(m => !m.Muted), "Unmute left breakpoints muted, or the window saying so");
        Ui.Press(window, "Escape");
        Assert.Null(window.Popup);
    }

    /// <summary>An exception breakpoint whose condition cannot be told stops where its type is thrown, and the breakpoint
    /// says why, as a line breakpoint does.</summary>
    private void An_exception_breakpoints_condition_that_cannot_be_told_stops_at_the_throw_and_says_why_on_the_breakpoint(MainWindow window)
    {
        string file = SelectCase(window, "bad-ex-cond", "Program.cs");
        int throwLine = LineIn(file, "throw new InvalidOperationException($\"operation {turn}\");");
        CodeEditor editor = window.EditorArea.CodeEditor;
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        ExceptionBreakpoint operation = AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        Ui.Click(breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true));
        window.KeyTextInput("noSuchName == 2");
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Equal("noSuchName == 2", operation.Condition);

        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the stop at the exception breakpoint");
        Assert.True(Thrown(editor) is (int line, _) && line == throwLine && Caught(window, "operation 1"), $"The stop was {Thrown(editor)}, where the program's own catch takes operation 1 at line {throwLine}");
        Ui.WaitFor(() => operation.Message is not null, () => $"the exception breakpoint to say why it stopped, its condition not told (it is {operation.Status})");
        Assert.StartsWith("The condition 'noSuchName == 2' could not be evaluated", operation.Message!.English, StringComparison.Ordinal);
        Assert.Equal(BreakpointStatus.Bound, operation.Status);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    private void Mute_breakpoints_lets_a_run_pass_a_line_breakpoint_and_an_exception_breakpoint_and_unmuting_stops_it_again(MainWindow window)
    {
        string file = SelectCase(window, "mute", "Program.cs");
        int turnLine = LineIn(file, "Console.WriteLine($\"turn {turn}\");");
        int throwLine = LineIn(file, "throw new InvalidOperationException($\"turn {turn}\");");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(turnLine, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        Ui.Click(Button(breakpoints, "Done"));

        Assert.False(MuteItem(window).IsChecked);
        MuteItem(window).Command!.Execute(null);
        Ui.Settle();
        Assert.True(window.Debugger.Breakpoints.Muted);
        Assert.True(MuteItem(window).IsChecked, "Run > Mute Breakpoints shows no check while the breakpoints are muted");
        Assert.Contains(new LineMark(turnLine, LineMarkKind.Breakpoint, Muted: true), editor.LineMarks);
        Assert.True(window.BottomPanel.Debug.ShowsMuted, "The Debug window's Mute Breakpoints does not show pressed while they are muted");
        Assert.Single(window.Debugger.Breakpoints.In(file));
        Assert.Equal(2, window.Debugger.Breakpoints.Exceptions.Count);

        StartDebugging(window);
        Passenger.App.ToolWindows.OutputView console = window.BottomPanel.Debug.Console;
        Ui.WaitFor(() => console.Document.Snapshot.ToString().Contains("passed 1", StringComparison.Ordinal) || window.Debugger.Session?.State is DebugState.Paused or DebugState.Ended,
            "the first turn to run past both breakpoints");
        Assert.True(window.Debugger.Session?.State == DebugState.Running, $"Muted, the program still stopped: {window.Status}");

        Ui.Run(window, AppActions.MuteBreakpoints);
        Assert.False(window.BottomPanel.Debug.ShowsMuted);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(turnLine, LineMarkKind.BreakpointBound)), "the breakpoint bound again once unmuted");
        _ = window.Debugger.Session!.InputAsync("\n");
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Value(window, "turn") is not null, "the stop at the line breakpoint");
        Assert.Equal("2", Value(window, "turn"));
        Assert.Contains(new LineMark(turnLine, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the stop at the exception breakpoint");
        Assert.True(Thrown(editor) is (int line, _) && line == throwLine && Caught(window, "turn 2"), $"The stop was {Thrown(editor)}, where the program's own catch takes turn 2 at line {throwLine}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Run > Mute Breakpoints as the menu bar has it when it opens.</summary>
    private static NativeMenuItem MuteItem(MainWindow window) =>
        Ui.Submenu(window.MenuBar, "Run").Items.OfType<NativeMenuItem>().First(i => i.Header == "Mute Breakpoints");

    /// <summary>A breakpoint set while the debugger still waits for the program's runtime (here held at its start, a
    /// diagnostic port of the test's own), the first in a file of its own, reaches the program once it runs and stops
    /// it.</summary>
    private void A_breakpoint_set_while_debugging_starts_reaches_the_program_and_stops_it(MainWindow window)
    {
        SelectCase(window, "held-start", "HeldStart.cs");
        string other = Shared.Cases.FilePath("HeldStartOther.cs");
        int otherLine = LineIn(other, "Console.WriteLine");
        using Debugging.Helpers.StartHold hold = new();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum held",
            Project = Shared.Cases.ProjectPath,
            Arguments = "held-start",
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
            DebugSession starting = window.Debugger.Session ?? throw new InvalidOperationException($"No session while the program was held: {window.Status}");
            adapter = OwnProcess.Of(starting.AdapterProcessId);
            Assert.Equal(DebugState.Starting, starting.State);
            window.OpenFile(other);
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(otherLine, 8));
            Assert.True(window.Perform(AppActions.ToggleBreakpoint), $"Toggle Breakpoint was refused: {window.Status}");

            Task letGo = hold.LetGo();
            Ui.PumpUntil(() => letGo.IsCompleted && starting.State != DebugState.Starting, "the program to run", TimeSpan.FromSeconds(60));
            WaitDebugging(window, () => editor.LineMarks.Contains(new LineMark(otherLine, LineMarkKind.BreakpointBound)),
                "the breakpoint set while the debugger started to be bound in the program");
            _ = starting.InputAsync("go\n");
            WaitDebugging(window, () => starting.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(otherLine, LineMarkKind.ExecutionPoint)),
                "the program to stop at the breakpoint set while it started");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            program.Kill();
            adapter.Kill();
        }
    }
}
