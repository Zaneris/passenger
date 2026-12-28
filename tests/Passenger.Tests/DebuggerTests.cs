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

/// <summary>Debugging from the window, as a person does it: F9 on a line, Alt+F5, the stop shown where
/// it is with its values, then stepping, resuming and stopping with the keys Rider's keymap gives
/// them. The tests on Sum as written share it (<see cref="Sum"/>): restored once, and the build the last test left, so each
/// one's Debug finds nothing to compile; those that end a program that would run for ever share <see cref="Sleeper"/>
/// likewise; a test that changes the program takes a folder of its own (<see cref="Fresh"/>). A window starts no C#
/// language server unless the test's edits go into the program debugged (Hot Reload works them out in the server), the
/// debugger and the file's own parse answering the rest. Debugged, and the console's answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class DebuggerTests : IClassFixture<DebuggerTests.Fixtures>, IClassFixture<RestoredFolders>, IAsyncLifetime
{
    private readonly Fixtures fixtures;
    private readonly Sum sum;
    private readonly Sleeper sleeper;
    private readonly Scratch scratch;
    private readonly Cases cases;
    private readonly RestoredFolders folders;

    /// <summary>The test's own folder, once it has taken one.</summary>
    private string? fresh;
    private string? scratchFolder;

    public DebuggerTests(Fixtures fixtures, RestoredFolders folders)
    {
        this.fixtures = fixtures;
        sum = fixtures.Sum;
        sleeper = fixtures.Sleeper;
        scratch = fixtures.Scratch;
        cases = fixtures.Cases;
        this.folders = folders;
    }

    /// <summary>The shared projects as written for the test, on whichever thread it runs (a window test's, or one of its own).</summary>
    public async ValueTask InitializeAsync()
    {
        await sum.ResetIfUsedAsync();
        await sleeper.ResetIfUsedAsync();
        await cases.ResetIfUsedAsync();
    }

    public ValueTask DisposeAsync()
    {
        if (fresh is not null)
        {
            TestFolders.Delete(fresh);
        }
        return ValueTask.CompletedTask;
    }

    /// <summary>The folder the test debugs: its own once it has taken one, else the shared scratch or Sum.</summary>
    private string Folder => fresh ?? scratchFolder ?? sum.Folder;

    /// <summary>The folder's Program.cs, as the breakpoints name it.</summary>
    private string Program => Path.Combine(PathNames.Canonical(Folder), "Program.cs");

    /// <summary>A folder of the test's own, Sum as written and restored, for a test that changes Sum.csproj: taken the
    /// first time it is asked for, and removed as the test ends.</summary>
    private string Fresh() => fresh ??= folders.Take("debug-", made =>
    {
        Sum.WriteTo(made);
        return made;
    });

    /// <summary>Runs a step on a fresh <see cref="DebuggerTests"/> instance sharing fixtures, closing any open windows after.</summary>
    private Task StepApartAsync(string name, Action<DebuggerTests> step) =>
        Flow.StepApartLivedAsync<DebuggerTests>(name, () => new DebuggerTests(fixtures, folders), t =>
        {
            step(t);
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });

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
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>A breakpoint keeps to its code while paused, near the top of a long file, and below line breaks only the
    /// compiler counts, and on a line holding a lambda acts on the statement or inside the lambda as it is set.</summary>
    [AvaloniaFact]
    public async Task A_breakpoint_tracks_edits_line_breaks_and_lambdas_at_each_stop()
    {
        await StepApartAsync("a line typed above a bound breakpoint while paused leaves it stopping at its statement",
            t => t.A_line_typed_above_a_bound_breakpoint_while_paused_leaves_it_stopping_at_its_statement());
        await StepApartAsync("a key near the top of a long debugged file costs what it does in a short one and its breakpoint and stop go with their code",
            t => t.A_key_near_the_top_of_a_long_debugged_file_costs_what_it_does_in_a_short_one_and_its_breakpoint_and_stop_go_with_their_code());
        await StepApartAsync("below line breaks only the compiler counts a breakpoint its stop run to cursor and set next statement keep to the editor's lines",
            t => t.Below_line_breaks_only_the_compiler_counts_a_breakpoint_its_stop_run_to_cursor_and_set_next_statement_keep_to_the_editors_lines());
        await StepApartAsync("a breakpoint run to cursor and set next statement on a line holding a lambda act on its statement",
            t => t.A_breakpoint_run_to_cursor_and_set_next_statement_on_a_line_holding_a_lambda_act_on_its_statement());
        await StepApartAsync("a breakpoint set in a lambda on its statement's line stops inside it and the gutter's mark on that line at the statement",
            t => t.A_breakpoint_set_in_a_lambda_on_its_statements_line_stops_inside_it_and_the_gutters_on_that_line_at_the_statement());
        await StepApartAsync("a stop in a lambda or a query clause shows values within its own body and lists what it captured never its closure as this",
            t => t.A_stop_in_a_lambda_or_a_query_clause_shows_values_within_its_own_body_and_lists_what_it_captured_never_its_closure_as_this());
        await StepApartAsync("edit breakpoint in a lambda sets its own and the lambda edited away leaves the line's, which stops at the statement",
            t => t.Edit_breakpoint_in_a_lambda_sets_its_own_and_the_lambda_edited_away_leaves_the_lines_which_stops_at_the_statement());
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

    /// <summary>Forced steps, steps into a library's embedded code, exception breakpoints by type, handler and persistence,
    /// and a recording stepped back and forward through.</summary>
    [AvaloniaFact]
    public async Task Forced_steps_exception_breakpoints_and_recorded_calls_stop_and_step_back_as_asked()
    {
        await StepApartAsync("forced steps and run to cursor pass breakpoints by and step into what just my code passes and just my code off steps into a library and stops at a breakpoint set there",
            t => t.Forced_steps_and_run_to_cursor_pass_breakpoints_by_and_step_into_what_just_my_code_passes_and_just_my_code_off_steps_into_a_library_and_stops_at_a_breakpoint_set_there());
        await StepApartAsync("a library's embedded code a step stops in is read for the project referencing its assembly",
            t => t.A_librarys_embedded_code_a_step_stops_in_is_read_for_the_project_referencing_its_assembly());
        await StepApartAsync("a breakpoint set in a library's file Go to Declaration opened stops the program there",
            t => t.A_breakpoint_set_in_a_librarys_file_Go_to_Declaration_opened_stops_the_program_there());
        await StepApartAsync("an exception breakpoint added by its type stops where that type is thrown as its condition allows and at no other type",
            t => t.An_exception_breakpoint_added_by_its_type_stops_where_that_type_is_thrown_as_its_condition_allows_and_at_no_other_type());
        await StepApartAsync("an exception breakpoint's handler options stop it where the user's code leaves the exception or where it handles it",
            t => t.An_exception_breakpoints_handler_options_stop_it_where_the_users_code_leaves_the_exception_or_where_it_handles_it());
        await StepApartAsync("the Breakpoints window adds and removes exception breakpoints and the folder keeps them",
            t => t.The_breakpoints_window_adds_and_removes_exception_breakpoints_and_the_folder_keeps_them());
        await StepApartAsync("record calls keeps a call's arguments and its return and step back shows each as it was",
            t => t.Record_calls_keeps_a_calls_arguments_and_its_return_and_step_back_shows_each_as_it_was());
    }

    /// <summary>Recorded method limits, caught exceptions while threads throw beside them, top-level and query lambdas, and
    /// an EF Core API recorded through thousands of requests.</summary>
    [AvaloniaFact]
    public async Task Recorded_calls_follow_limits_catches_lambdas_and_an_ef_core_api_under_load()
    {
        await StepApartAsync("a program compiling more methods than a recording follows records those it follows and says how many it left out",
            t => t.A_program_compiling_more_methods_than_a_recording_follows_records_those_it_follows_and_says_how_many_it_left_out());
        await StepApartAsync("a stop asked where an exception is caught comes at its catch while threads throw beside it recorded and not",
            t => t.A_stop_asked_where_an_exception_is_caught_comes_at_its_catch_while_threads_throw_beside_it_recorded_and_not());
        await StepApartAsync("this method at a lambda in top-level statements lists the lambda's own calls",
            t => t.This_method_at_a_lambda_in_top_level_statements_lists_the_lambdas_own_calls());
        await StepApartAsync("a query's lambdas run thousands of times past what a recording keeps leave the calls made before them within reach",
            t => t.A_querys_lambdas_run_thousands_of_times_past_what_a_recording_keeps_leave_the_calls_made_before_them_within_reach());
        await StepApartAsync("an EF Core API recorded through thousands of requests answers each and keeps its calls",
            t => t.An_ef_core_api_recorded_through_thousands_of_requests_answers_each_and_keeps_its_calls());
    }

    /// <summary>A thread .NET's trace reads first, a ref past a buffer's end, unloaded libraries, loops' turns, false type
    /// tables and boxed generic structs across .NET versions, and values read alike in Variables and the Timeline.</summary>
    [AvaloniaFact]
    public async Task Recorded_runs_handle_threads_unloaded_libraries_loops_and_values_across_runtimes()
    {
        await StepApartAsync("a thread started where dotnet's trace of its start reads before its entry runs recorded and unrecorded",
            t => t.A_thread_started_where_dotnets_trace_of_its_start_reads_before_its_entry_runs_recorded_and_unrecorded());
        await StepApartAsync("a ref past a buffer's end and a library loaded where an unloaded one lay record as they run alone",
            t => t.A_ref_past_a_buffers_end_and_a_library_loaded_where_an_unloaded_one_lay_record_as_they_run_alone());
        await StepApartAsync("each turn of loops calling none of the program's own code is a moment and a stop in such a loop says where step back goes",
            t => t.Each_turn_of_loops_calling_none_of_the_programs_own_code_is_a_moment_and_a_stop_in_such_a_loop_says_where_step_back_goes());
        await StepApartAsync("recorded values whose type pointers are no type of the runtime's are not read and a boxed generic struct is on each .NET",
            t => t.Recorded_values_whose_type_pointers_are_no_type_of_the_runtimes_are_not_read_and_a_boxed_generic_struct_is_on_each_net());
        await StepApartAsync("a value reads the same in Variables and the Timeline",
            t => t.A_value_reads_the_same_in_variables_and_the_timeline());
    }

    /// <summary>An async Main past a caught exception and Add(2, 3): Step Back shows Main's line calling Add with its return,
    /// Step Into Add's start, Step Forward its return; back to Main's start, into Fail's throw, forward to the live stop. In Add's
    /// second call, back to its start and its caller's line. After a loop, back a pass at a time; Smart Step Into, Run to
    /// Cursor, Into, Over and Out through the recording running nothing, Set Next Statement greyed, each tip saying so; at the
    /// stop on an exception a catch threw again, its first throw and the call that threw it, a record's own members.</summary>
    private void Record_calls_keeps_a_calls_arguments_and_its_return_and_step_back_shows_each_as_it_was()
    {
        Write("Program.cs", "Thread.CurrentThread.Name = \"Shop\"; try { Fail(); } catch (InvalidOperationException) { } int sum = Add(2, 3);\n"
            + "await Console.Out.WriteLineAsync($\"sum {sum}\");\nConsole.WriteLine(Add(sum, 1)); Show(new Pair(sum, 1));\nint Add(int a, int b)\n{\n"
            + "    return a + b;\n}\nvoid Fail() => throw new InvalidOperationException(\"no\");\nvoid Show(Pair pair) => Console.WriteLine(pair);\nint total = 0;\n"
            + "for (int i = 1; i <= 4; i++) { total += Price(i); }\nConsole.WriteLine($\"total {total}\"); for (int n = 1; n <= 2; n++) { await CostAsync(new Pair(n, 2)); } try { Fail(); } catch (InvalidOperationException) { throw; }\n"
            + "int Price(int quantity) => quantity * 10 - Discount(quantity);\nint Discount(int quantity) => quantity >= 3 ? quantity : 0;\n"
            + "async Task<decimal> CostAsync(Pair pair) { long began = System.Diagnostics.Stopwatch.GetTimestamp(); await Task.Delay(5); "
            + "Console.WriteLine($\"waited {System.Diagnostics.Stopwatch.GetElapsedTime(began).Ticks}\"); return pair.A * 1.5m; }\nrecord Pair(int A, int B);\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 1);
        // Nothing turned on: a fresh state's settings record every program debugged.
        Assert.True(new AppSettings().RecordCalls && window.Settings.RecordCalls && window.Debugger.RecordsCalls,
            "A fresh state's settings, or this window's, record no calls, so a first debug session has nothing to step back to");
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 2, "the stop after Add's call");
        Words? liveMain = debug.Frames[0].NameWords?.Said;
        // The stop says it holds a recording, its Timeline listing the calls of the caret's method, Main's one, still running.
        DebugView view = window.DebugWindow;
        Ui.WaitFor(() => window.Debugger.Summary?.English.EndsWith(" moments recorded", StringComparison.Ordinal) == true && view.ShowsTimeline
            && view.TimelineViews.Choice == TimelineShows.Calls && view.CallsList.Items.OfType<CallRow>().SingleOrDefault()?.Call?.Ended == DapCallEnds.Running,
            () => $"the stop to say how many moments it recorded and the Timeline to list Main's one call running still, where it says {window.Debugger.Summary} "
                + $"and the Timeline {(view.ShowsTimeline ? "shows" : "is hidden")} listing {string.Join(", ", view.CallsList.Items.OfType<CallRow>().Select(r => r.Call?.Moment.Said.Format))}");
        Assert.Equal("1 call of Main", view.TimelineWords);
        // All Moments lists every moment, its live stop's row chosen.
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.IsEffectivelyVisible && view.MomentsList.SelectedItem is TimelineRow { Place: TimelinePlace.Live } live
                && Drawn(view.MomentsList, live).Contains("Program.cs:2", StringComparison.Ordinal),
            () => $"All Moments to list every moment with its live stop's row chosen, where {(view.MomentsList.SelectedItem as TimelineRow)?.Place} is chosen");
        Assert.Matches(@"^\d+ moments led to this stop \(\d+ recorded in all\)\.$", view.TimelineWords ?? string.Empty);

        // Step Back goes one step on Main's own lines: its line calling Add, what Add returned beside it as a step over shows it.
        Stepped(AppActions.StepBack, "Add() returned 5", 1, "Add's call at Main's line, its return beside it");
        Assert.True((Value(window, "Add() returned"), debug.SelectedFrame?.Name == debug.Frames.ElementAtOrDefault(1)?.Name, debug.Frames[0].Line) == ("5", true, 7),
            $"Main's line calling Add shows Add() returned {Value(window, "Add() returned")} in the frame {debug.SelectedFrame?.Name} at line {debug.SelectedFrame?.Line}, above it "
            + $"{debug.Frames[0].Name} at line {debug.Frames[0].Line}, where Main's frame at line 1 is chosen with Add's 5 beside it and Add's frame at its end, line 7, above");
        // The row's name is the debugger's words, said in the person's language; its English is an agent's.
        VariableNode returnedRow = Row(window, "Add() returned")!;
        UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
        Assert.True(returnedRow.NameWords?.In(pseudo) is { } pseudoName && pseudoName != returnedRow.Name && pseudoName.Contains("Add()", StringComparison.Ordinal),
            $"Add's returned row reads {returnedRow.NameWords?.In(pseudo) ?? "no words of the debugger's"} in the pseudo-locale, where the debugger's words name it there");
        // Main's frame there, the program's top-level statements, is drawn as the live stop named it, in the person's language (#2698).
        TreeList frameRows = view.GetVisualDescendants().OfType<TreeList>().Single(list => list.ItemsSource == debug.FrameRows);
        UiLanguage.Put(pseudo);
        try
        {
            Ui.Settle();
            FrameRow pastMain = debug.FrameRows.Single(r => r.Frame?.Id == debug.Frames[1].Id);
            string drawn = Drawn(frameRows, pastMain);
            Assert.True(liveMain?.In(pseudo) is { } livePseudo && livePseudo != liveMain.English && drawn.Contains(livePseudo, StringComparison.Ordinal),
                $"In the pseudo-locale a past moment's frame of the top-level statements reads {drawn}, where the live stop named it {liveMain?.In(pseudo) ?? "in no words of the debugger's"}");
        }
        finally
        {
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
            Ui.Settle();
        }
        // The step's line is marked apart from the live stop's, which keeps its arrow, and says what the call there returned.
        CodeEditor shownIn = window.EditorArea.CodeEditor;
        Assert.True(shownIn.LineMarks.Contains(new LineMark(0, LineMarkKind.PastPoint)) && shownIn.LineMarks.Contains(new LineMark(1, LineMarkKind.ExecutionPoint)),
            $"The editor marks {string.Join(", ", shownIn.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))}, where Main's line calling Add is marked at line 1 beside the live stop's arrow at line 2");
        Assert.Contains(new LineAnnotation(0, DebuggingWords.ReturnedChip("5"), LineAnnotationLook.Chip), shownIn.LineAnnotations);
        // Over the values, which moment of how many, what it was and when, on the past's ground; the status bar keeps the stop's.
        Banner past = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
        Assert.Matches(@"^Moment \d+ of \d+ · Add\(2, 3\) returned 5 · [\d.]+ (ms|s) before the stop$", past.Said!);
        Assert.True(past.Background is Avalonia.Media.ISolidColorBrush ground && Application.Current!.TryFindResource(TokenKeys.Banner_Past, window.ActualThemeVariant, out object? token)
            && token is Avalonia.Media.ISolidColorBrush pastGround && ground.Color == pastGround.Color && Ui.Said(window) != past.Said
            && (view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format == "Add() returned 5",
            $"The past banner stands on {past.Background}, the status bar says {Ui.Said(window)} and the Timeline chooses {(view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format}, "
            + "where the banner has the past's ground, the status bar not its words, and the Timeline Add's return");
        // Its thread, the stop's (which the banner leaves unsaid), is named as the live stop names it, though no stop had yet.
        Assert.Contains(debug.Threads, t => t.Name == "Shop");
        Assert.Equal(Refusals.SnapshotValue.Shown, returnedRow.NoSetting);
        // Memory reads the program at its live stop: a recorded moment kept none of its bytes, as View Memory greyed says.
        VariablesList rows = view.VariablesList;
        rows.SelectedItem = returnedRow;
        rows.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        MenuItem viewMemory = rows.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, VariablesList.ViewMemory.Shown));
        rows.ContextMenu.Close();
        Ui.Settle();
        Assert.True(!viewMemory.IsEnabled && Equals(ToolTip.GetTip(viewMemory), Refusals.PastMemory.Shown),
            $"View Memory on a recorded value is {(viewMemory.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(viewMemory) ?? "nothing"}, where it greys saying the moment kept no memory");
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        EmptyState memorySaid = view.GetVisualDescendants().OfType<DebugMemoryView>().Single().GetVisualDescendants().OfType<EmptyState>().Single();
        Ui.WaitFor(() => memorySaid.IsEffectivelyVisible && memorySaid.Text == Refusals.PastMemory.Shown,
            () => $"Memory to say a past moment's memory was not kept, where it says {memorySaid.Text}");
        Ui.Click(view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(tab => Equals(tab.Content, "Debugger")));

        // Step Into there enters the call: Add's start, its arguments as it was called.
        Stepped(AppActions.StepInto, "Add(2, 3)", 5, "Add's start, entered from the line calling it");
        Assert.True((Value(window, "a"), Value(window, "b"), debug.Frames[0].Line, debug.Frames.ElementAtOrDefault(1)?.Line) == ("2", "3", 5, 1),
            $"Add's call shows a {Value(window, "a")} and b {Value(window, "b")} at line {debug.Frames[0].Line} above line {debug.Frames.ElementAtOrDefault(1)?.Line}, "
            + "where it was called with 2 and 3 at its first line, line 5, from line 1");
        Assert.True(window.EditorArea.CodeEditor.LineAnnotations.Any(a => a.Text.English == "a: 2"),
            $"The editor's lines show {string.Join(", ", window.EditorArea.CodeEditor.LineAnnotations.Select(a => a.Text))}, where Add's call shows a: 2 beside its line");
        // Read as Text on that line reads what the editor draws after it.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(editor.LineAnnotations.First(a => a.Text.English == "a: 2").Line, 0));
        editor.Focus();
        PlainTextView read = ReadAsTextTests.Opened(window, window, "a recorded call's line");
        Assert.Contains("a: 2", read.Text, StringComparison.Ordinal);
        ReadAsTextTests.Escaped(window, window, () => editor.IsFocused, "the editor");
        Assert.Equal(["Add(2, 3)", "Add() returned 5"], debug.Moments.TakeLast(2).Select(m => m.Said.Format));
        Assert.Equal("Add(2, 3)", (view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format);
        // A row chosen shows its moment beside the list; Left and Right close and open a call; Down walks on, keeping the keys.
        List<TimelineRow> Shown() => [.. view.MomentsList.Items.OfType<TimelineRow>()];
        TimelineRow thrown = Shown().Single(r => r.Moment?.Kind == DapMomentKinds.Thrown);
        TimelineRow fail = Shown().Take(Shown().IndexOf(thrown)).Last(r => r.Depth < thrown.Depth);
        Assert.True(fail.Moment?.Kind == DapMomentKinds.Call && fail.Moment.Said.Format.StartsWith("Fail(", StringComparison.Ordinal),
            $"The exception thrown is listed under {fail.Moment?.Said.Format}, where it ran in Fail's call");
        Ui.Click(Ui.Row(view.MomentsList, fail));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Index == fail.Moment!.Index && debug.Frames.FirstOrDefault()?.Line == 8 && view.ShowsTimeline,
            () => $"Fail's call chosen in the Timeline to show it beside the list, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Press(window, "left");
        Assert.DoesNotContain(thrown, Shown());
        Ui.Press(window, "right");
        Assert.Contains(thrown, Shown());
        Ui.Press(window, "down");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Kind == DapMomentKinds.Thrown && Row(window, DapRows.Exception) is not null && view.MomentsList.IsKeyboardFocusWithin,
            () => $"Down to show the exception thrown with the keys still in the Timeline, where it shows {window.Debugger.MomentShown?.Said.Format}");
        view.MomentsFilter = "Add";
        Ui.Settle();
        Assert.Equal(["Add(2, 3)", "Add() returned 5"], Shown().Where(r => r.Moment?.Said.Format.Contains("Add", StringComparison.Ordinal) == true).Select(r => r.Moment!.Said.Format));
        Assert.DoesNotContain(Shown(), r => r.Moment?.Kind is DapMomentKinds.Thrown or DapMomentKinds.Caught);
        // The header counts the moments the filter shows of them all, and only while it has words.
        Assert.EndsWith($" The filter shows {Shown().Count(r => r.Moment is not null)} of {debug.Moments.Count}.", view.TimelineWords, StringComparison.Ordinal);
        view.MomentsFilter = string.Empty;
        Ui.Settle();
        Assert.Contains(thrown, Shown());
        Assert.DoesNotContain("The filter shows", view.TimelineWords, StringComparison.Ordinal);
        // Each moment's row says where it ran and how long before the stop.
        Assert.Matches(@"^Program\.cs:8 · −[\d.]+ (ms|s)$", Ui.Row(view.MomentsList, thrown).GetVisualDescendants().OfType<TextBlock>().Last().Text ?? string.Empty);
        // A return chosen there stands where the steps stand at it: Main's line calling Add, as Step Back showed it, shown once the click has settled.
        Ui.Click(Ui.Row(view.MomentsList, Shown().Single(r => r.Moment?.Said.Format == "Add() returned 5")));
        Assert.True(window.Debugger.MomentShown?.Said.Format == "Add() returned 5" && debug.SelectedFrame?.Line == 1,
            $"Once the window settled after Add's return was chosen in the Timeline it showed {window.Debugger.MomentShown?.Said.Format} at line {debug.SelectedFrame?.Line}, "
            + "where the choice was the window's work until it stood at Main's line 1 calling Add");
        Ui.Click(Ui.Row(view.MomentsList, Shown().Single(r => r.Moment?.Said.Format == "Add(2, 3)")));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Add(2, 3)" && debug.SelectedFrame?.Line == 5, "Add's call chosen again in the Timeline, at its start");

        // Step Forward goes on through Add to its return at its last line, what it returned beside its arguments.
        Stepped(AppActions.StepForward, "Add() returned 5", 7, "Add's return at its end");
        Assert.True((Value(window, "Add() returned"), Value(window, "a"), Value(window, "b")) == ("5", "2", "3")
            && shownIn.LineMarks.Contains(new LineMark(6, LineMarkKind.PastPoint)) && shownIn.LineAnnotations.Contains(new LineAnnotation(6, DebuggingWords.ReturnedChip("5"), LineAnnotationLook.Chip)),
            $"Add's return shows it returned {Value(window, "Add() returned")} with a {Value(window, "a")} and b {Value(window, "b")}, the editor marking "
            + $"{string.Join(", ", shownIn.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))}, where it returned 5 from 2 and 3 at its end, line 7, marked there with its chip");
        // Back past Add's start to the line that called it, then on Main's own lines: the exception it caught, its line calling Fail, its start.
        Stepped(AppActions.StepBack, "Add(2, 3)", 5, "Add's start again");
        Stepped(AppActions.StepBack, "Add() returned 5", 1, "Main's line calling Add, past Add's start");
        Stepped(AppActions.StepBack, "InvalidOperationException caught", 1, "the exception Main caught at line 1");
        Stepped(AppActions.StepBack, "Fail()", 1, "Main's line calling Fail, which threw");
        Stepped(AppActions.StepBack, "Main(", 1, "Main's start");
        Assert.Equal(Refusals.EarliestMoment.Shown, window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown);
        // Forward to the line calling Fail, Step Into it to its start, then on to the throw at its line.
        Stepped(AppActions.StepForward, "Fail()", 1, "Main's line calling Fail again");
        Stepped(AppActions.StepInto, "Fail()", 8, "Fail's start, entered from the line calling it");
        Stepped(AppActions.StepForward, "InvalidOperationException thrown: no", 8, "the throw in Fail");
        Assert.True(Row(window, DapRows.Exception)?.Value?.Contains("InvalidOperationException", StringComparison.Ordinal) == true,
            $"The throw shows $exception {Row(window, DapRows.Exception)?.Value}, where Fail threw an InvalidOperationException");
        // Past Fail's last step, back to the line that called it, then on through Main's to the live stop.
        foreach (string said in new[] { "Fail()", "InvalidOperationException caught", "Add() returned 5" })
        {
            Stepped(AppActions.StepForward, said, 1, $"{said} at Main's line again");
        }
        Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.ShownSnapshot is null && debug.Frames.Count > 0 && debug.Frames[0].Line == 2, "the live stop shown again");
        Assert.Equal("5", Value(window, "sum"));
        Assert.Equal(TimelinePlace.Live, (view.MomentsList.SelectedItem as TimelineRow)?.Place);
        // Step Forward greys there, its tip saying why, beside Step Back, and no line is marked as a past stop's.
        Assert.Equal(Refusals.LiveStop.Shown, window.Actions.WhyNot(AppActions.StepForward, window.Actions.Context())?.Shown);
        Button forward = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepForward);
        Assert.True(!forward.IsEnabled && ToolTip.GetTip(forward) is string why && why.EndsWith(Refusals.LiveStop.Shown, StringComparison.Ordinal),
            $"Step Forward at the live stop is {(forward.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(forward) ?? "nothing"}, where it greys saying it is the live stop");
        Assert.DoesNotContain(window.EditorArea.CodeEditor.LineMarks, m => m.Kind == LineMarkKind.PastPoint);

        // The Timeline shown by its action follows the stops: read anew at the next one, and listing nothing once the program has ended.
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        Assert.True(view.MomentsList.IsKeyboardFocusWithin, "Show Timeline left the keys outside the Timeline's list");
        Ui.WaitFor(() => debug.Moments.Count >= 4, "the live stop's timeline read");
        window.Debugger.Breakpoints.Toggle(Program, 5);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 6, "the stop in Add's second call");
        Ui.WaitFor(() => debug.Moments.Count > 0 && debug.Moments[^1].Said.Format == "Add(5, 1)",
            () => $"the second stop's timeline to end with Add's second call, where it ends {string.Join(", ", debug.Moments.TakeLast(2).Select(m => m.Said.Format))}");
        // Stopped in a call, back to its start, which says nothing was called before the stop, then its caller's line, and forward again.
        Stepped(AppActions.StepBack, "Add(5, 1)", 5, "the start of the call stopped in");
        Banner start = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
        Assert.EndsWith($" · {DebuggingWords.NothingCalledBeforeStop("Program.cs:6").Shown}", start.Said, StringComparison.Ordinal);
        Stepped(AppActions.StepBack, "Add(5, 1)", 3, "Main's line calling Add, which runs still");
        Stepped(AppActions.StepForward, "Add(5, 1)", 5, "Add's start again, on the way to the stop");
        Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.Frames.FirstOrDefault()?.Line == 6, "Step Forward from Add's start to show the live stop in it");
        // After the loop, Step Back goes one pass of it at a time, each a line of Main's calling Price, its return beside it.
        window.Debugger.Breakpoints.Toggle(Program, 11);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 12, "the stop after the loop");
        DebugSession session = window.Debugger.Session!;
        int stops = session.Stops;
        // The key's step is the window's work until it has shown where it went, so the window settled after it shows that (#2689).
        foreach (string said in new[] { "Price() returned 36", "Price() returned 27" })
        {
            DapMoment? before = window.Debugger.MomentShown;
            Ui.Press(window, OperatingSystem.IsMacOS() ? "control meta OPEN_BRACKET" : "alt OPEN_BRACKET");
            Assert.True(window.Debugger.MomentShown is { } now && now.Index != before?.Index && now.Said.Format == said && debug.SelectedFrame?.Line == 11,
                $"Once the window settled after Step Back's key it showed {window.Debugger.MomentShown?.Said.Format ?? "the live stop"} at line {debug.SelectedFrame?.Line}, where the "
                + $"step was the window's work until it went back one pass to Main's line 11 calling Price, {said} beside it");
        }
        // Smart Step Into at a past moment offers the calls recorded at its line: at Main's line 3, Add's to Show's, the one taken shown.
        Stepped(AppActions.StepBack, "Price() returned 20", 11, "the second pass");
        Stepped(AppActions.StepBack, "Price() returned 10", 11, "the first pass");
        Stepped(AppActions.StepBack, "Show(", 3, "Main's line calling Show");
        CodeEditor shown = window.EditorArea.CodeEditor;
        shown.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => shown.IsChoosing, () => $"the calls recorded at line 3 to be offered, where it {Ui.Said(window)}");
        string[] offered = [.. shown.Choices.Select(r => shown.Document.Snapshot.GetText(r.Start, r.Length))];
        Assert.True(offered is ["Add", .., "Show"], $"Smart Step Into at line 3 offered {string.Join(", ", offered)}, where Add's call comes first and Show's last");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Add(5, 1)" && debug.SelectedFrame?.Line == 5,
            () => $"Add's second call taken to show its start, where it shows {window.Debugger.MomentShown?.Said.Format} at line {debug.SelectedFrame?.Line}");
        // Run to Cursor goes ahead through the recording to the caret's line, in the order the program ran: each pass's line in turn.
        foreach (string said in new[] { "Price() returned 10", "Price() returned 20", "Price() returned 27" })
        {
            shown.GoTo(new TextPosition(10, 0));
            Stepped(AppActions.RunToCursor, said, 11, $"the next pass's line calling Price, {said} beside it");
        }
        // The program's own steps go through the recording meanwhile, running nothing: into the pass's call, over, out, over.
        Stepped(AppActions.StepInto, "Price(3)", 13, "the third pass's call of Price, entered");
        Ui.WaitFor(() => Value(window, "quantity") == "3", () => $"the third pass's call to show its quantity 3, where it shows {Value(window, "quantity")}");
        Stepped(AppActions.StepOver, "Discount() returned 3", 13, "Price's line calling Discount, its return beside it");
        Stepped(AppActions.StepOut, "Price() returned 27", 11, "Main's line calling Price, its return beside it");
        // There Set Next Statement greys; each tip says what its button does there, Variables what a moment keeps, Detach why it greys.
        shown.GoTo(new TextPosition(10, 0));
        Assert.Equal(Refusals.NextStatementAtLiveStop.Shown, window.Actions.WhyNot(AppActions.SetNextStatement, window.Actions.Context())?.Shown);
        string Tip(string action) => ToolTip.GetTip(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == action)) as string ?? string.Empty;
        Button liveLink = view.GetVisualDescendants().OfType<Button>().Single(b => ActionTips.ActionOf(b) == AppActions.ShowLiveStop);
        TextBlock unrecorded = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == DebuggingWords.LocalsNotRecorded.Shown);
        Assert.True(Tip(AppActions.StepOver).Contains(DebuggingWords.PastStepOver.Shown, StringComparison.Ordinal)
            && Tip(AppActions.RunToCursor).Contains(DebuggingWords.PastRunToCursor.Shown, StringComparison.Ordinal)
            && Tip(AppActions.Resume).Contains(DebuggingWords.ResumesFromLiveStop("Program.cs:12").Shown, StringComparison.Ordinal)
            && Tip(AppActions.StepBack).Contains(DebuggingWords.RecordingKeepsCalls.Shown, StringComparison.Ordinal)
            && Tip(AppActions.Detach).EndsWith(DebuggingWords.DebuggerStartedIt.Shown, StringComparison.Ordinal)
            && liveLink.Content is string linkWords && ActionTips.Keys(AppActions.ShowExecutionPoint) is { } liveKeys
            && linkWords == ActionTips.Named(DebugView.BackToLive, liveKeys).Shown && Equals(ToolTip.GetTip(liveLink), DebuggingWords.LiveStopAbout.Shown)
            && unrecorded.IsEffectivelyVisible,
            $"At a past moment Step Over's tip reads {Tip(AppActions.StepOver)}, Run to Cursor's {Tip(AppActions.RunToCursor)}, Resume's {Tip(AppActions.Resume)}, Step Back's "
            + $"{Tip(AppActions.StepBack)}, Detach's {Tip(AppActions.Detach)}, the live stop's link {liveLink.Content} ({ToolTip.GetTip(liveLink)}), and Variables' note is "
            + $"{(unrecorded.IsEffectivelyVisible ? "shown" : "hidden")}, where each says what it does there");
        // Run to Cursor where no moment ahead stands at the caret's line greys saying so.
        shown.GoTo(new TextPosition(1, 0));
        Assert.Equal(Refusals.NoMomentAhead("2").Shown, window.Actions.WhyNot(AppActions.RunToCursor, window.Actions.Context())?.Shown);
        Stepped(AppActions.StepOver, "Price() returned 36", 11, "the next pass, at Main's line");
        Assert.True(window.Perform(AppActions.StepOut), $"Step Out did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.ShownSnapshot is null && debug.Frames.Count > 0 && debug.Frames[0].Line == 12,
            () => $"Step Out from Price's return to show the live stop after the loop, where it {Ui.Said(window)}");
        Assert.True((session.Stops, session.State, Value(window, "total")) == (stops, DebugState.Paused, "93"),
            $"Steps through the recording ran the program ({session.Stops - stops} stops, {session.State}, total {Value(window, "total")}), where they ran nothing");
        // This Method lists the caret's method's calls, Price's four, each argument in a column, what it returned after them.
        CodeEditor code = window.EditorArea.CodeEditor;
        code.GoTo(new TextPosition(12, 6));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        Ui.WaitFor(() => Calls().Count == 4 && view.Overview.IsEffectivelyVisible,
            () => $"This Method to list Price's four calls under the overview, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))}");
        Assert.True((string.Join(" ", Calls().Select(c => c.Values.Single())), string.Join(" ", Calls().Select(c => c.Result)), view.TimelineWords)
            == ("1 2 3 4", "10 20 27 36", "4 calls of Price"),
            $"Price's calls read {string.Join(" ", Calls().Select(c => c.Values.Single()))} returning {string.Join(" ", Calls().Select(c => c.Result))} under {view.TimelineWords}, "
            + "where it was called with 1 to 4, returned 10, 20, 27 and 36, and the Timeline says so");
        // The overview's lanes for breakpoints passed and exceptions take the colours their rows mark those moments in.
        Avalonia.Media.Color Token(string key) => view.TryFindResource(key, view.ActualThemeVariant, out object? found) && found is Avalonia.Media.ISolidColorBrush brush ? brush.Color : default;
        Avalonia.Media.Color[] lanes = [.. view.Overview.GetVisualDescendants().OfType<Border>().Where(b => b.Width == b.Height * 2).Select(b => (b.Background as Avalonia.Media.ISolidColorBrush)?.Color ?? default)];
        Assert.True(lanes.Length == 3 && lanes[1] == Token(DebugView.KindMark(DapMomentKinds.Passed).Colour) && lanes[2] == Token(DebugView.KindMark(DapMomentKinds.Thrown).Colour)
            && lanes[1] == Token(TokenKeys.Icon),
            $"The overview's lanes are {string.Join(", ", lanes)}, where breakpoints passed take the icons' colour their rows mark them in, {Token(TokenKeys.Icon)}, and exceptions the error's");
        // At the docked window's own height the rows come first: room for five under their titles, the overview over them.
        Assert.True(view.CallsList.Bounds.Height >= DebugView.RowsKept * ListRow.Height && view.Overview.IsEffectivelyVisible,
            $"The calls list is {view.CallsList.Bounds.Height} high with the overview {(view.Overview.IsEffectivelyVisible ? "shown" : "hidden")}, "
            + $"where it keeps room for {DebugView.RowsKept} rows of {ListRow.Height} under the overview");
        // A row chosen shows its call; the overview's keys walk on, a numeric column's title plots it, the plot's keys walk too.
        Ui.Click(Ui.Row(view.CallsList, view.CallsList.Items.OfType<CallRow>().Single(r => r.Call?.Values.Single() == "3")));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Price(3)" && Value(window, "quantity") == "3" && view.Overview.IsEffectivelyVisible,
            () => $"the third call chosen to show it, where it shows {window.Debugger.MomentShown?.Said.Format}");
        view.Overview.Focus();
        Ui.Press(window, "right");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Price(4)" && (view.CallsList.SelectedItem as CallRow)?.Call?.Values.Single() == "4",
            () => $"Right on the overview to walk on to the fourth call, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "quantity")));
        Ui.WaitFor(() => view.Trend.IsEffectivelyVisible && debug.TrendRead is { Bins.Count: 4 } plotted && (plotted.Least, plotted.Greatest) == (1, 4),
            () => $"quantity plotted across Price's calls, where it plots {debug.TrendRead?.Bins.Count} points from {debug.TrendRead?.Least} to {debug.TrendRead?.Greatest}");
        Assert.EndsWith(" · plotting quantity", view.TimelineWords, StringComparison.Ordinal);
        Assert.True(view.CallsList.Bounds.Height >= DebugView.RowsKept * ListRow.Height,
            $"The calls list is {view.CallsList.Bounds.Height} high with quantity plotted, where the plot leaves room for {DebugView.RowsKept} rows");
        // Beside the list at the docked window's height or over it maximized, the plot stands on the overview's axis (#2493).
        SharesAxis(beside: true, "at the docked window's height");
        view.Trend.Focus();
        Assert.True(window.Perform(AppActions.MaximizeToolWindow), $"Maximize Tool Window did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => !Beside(), "the plot over the list in the Debug window maximized");
        SharesAxis(beside: false, "in the Debug window maximized");
        Assert.True(window.Perform(AppActions.MaximizeToolWindow), $"Maximize Tool Window did not restore the Debug window: {Ui.Said(window)}");
        Ui.WaitFor(Beside, "the plot beside the list again at the docked window's height");
        LanesWhole("beside the calls with quantity plotted");
        // The plot's keys walk the calls as the overview's do: Home to the first, its quantity the least.
        view.Trend.Focus();
        Ui.Press(window, "home");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Index == debug.TrendRead!.Bins[0].LowMoment && Value(window, "quantity") == "1",
            () => $"Home on the plot to show the first call, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "quantity · plotted")));
        Ui.WaitFor(() => !view.Trend.IsVisible && debug.Plotted is null && view.Overview.IsEffectivelyVisible, "the plotted title pressed again to stop plotting");
        LanesWhole("over the calls");
        Ui.Click(view.Overview, new Point(view.Overview.Bounds.Width - 2, view.Overview.Bounds.Height / 2));
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.Frames.FirstOrDefault()?.Line == 12, "the overview's right edge to show the live stop again");
        // The steps, Step Back and Forward, Evaluate, then Just My Code; the stop's thread, frames and values left, the Timeline right, the smaller (#2635, #3589).
        Control[] tools = [.. view.Steps.Children];
        string[] steps = [.. tools.OfType<Button>().Select(b => b.Name).OfType<string>().Where(name => name.StartsWith("app.", StringComparison.Ordinal))];
        Avalonia.Controls.Primitives.ToggleButton justMyCode = tools.OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(t => ToolTip.GetTip(t) is string tip && tip.StartsWith(ActionTitles.JustMyCode.Shown, StringComparison.Ordinal));
        PaneSplit halves = view.TimelineSplit;
        Assert.True(steps.SequenceEqual([AppActions.StepOver, AppActions.StepInto, AppActions.SmartStepInto, AppActions.StepOut, AppActions.RunToCursor, AppActions.StepBack,
                AppActions.StepForward, AppActions.Evaluate]) && Array.IndexOf(tools, justMyCode) > Array.IndexOf(tools, tools.OfType<Button>().Single(b => b.Name == AppActions.Evaluate)) + 1
            && !halves.IsStacked && view.VariablesList.TranslatePoint(default, view)!.Value.X < view.MomentsList.TranslatePoint(default, view)!.Value.X
            && halves.ColumnDefinitions[0].ActualWidth / halves.Bounds.Width is > 0.5 and < 0.6,
            $"The Debug window's toolbar reads {string.Join(", ", steps)} with Just My Code at {Array.IndexOf(tools, justMyCode)} of {tools.Length}, its panes "
            + $"{halves.ColumnDefinitions[0].ActualWidth} and {halves.ColumnDefinitions[2].ActualWidth} wide, {(halves.IsStacked ? "one over the other" : "side by side")}, "
            + "where the steps through code come first, then Step Back and Step Forward and Evaluate, Just My Code apart after them, and the stop's panes take the left, somewhat over half");
        // At the smallest width the tools stand on one line beside the tabs; in the pseudo-locale each fixed column's title is whole (#2493).
        window.Width = MainWindow.SmallestWidth;
        Passenger.App.Docking.DockLayout laid = window.DockHost.Capture();
        try
        {
            Ui.Settle();
            Panel bar = (Panel)view.Steps.Parent!;
            Assert.True(bar.Children.All(c => c.Bounds.Y == 0) && view.Steps.Bounds.X > 0 && bar.Bounds.Height <= bar.Children.Max(c => c.Bounds.Height) + 0.5
                && view.Steps.Children.Skip(1).Take(2).All(c => !ShrinkingRow.HasGone(c)),
                $"At {window.Bounds.Width} wide the Debug window's tools stand at {view.Steps.Bounds} in a bar {bar.Bounds.Height} high, "
                + "where they stand on one line beside its tabs, Step Over and Step Into kept");
            // Variables keeps a stop's values in sight, the Timeline under it where the tab is tall enough, until the person moves the divider (#2508).
            window.DockHost.Apply(laid with { BottomHeight = 420 });
            Ui.Settle();
            PaneSplit split = view.TimelineSplit;
            double least = DebugView.ValuesKept * ListRow.Height;
            double timeline = split.RowDefinitions[2].ActualHeight;
            Assert.True(split.IsStacked && view.ShowsTimeline && view.VariablesList.Bounds.Height >= least && timeline >= ToolBars.Height - 0.5
                && (timeline <= ToolBars.Height + 1.5 || timeline >= ToolBars.Height + 2 * ListRow.Height - 1.5),
                $"At {window.Bounds.Width} wide Variables is {view.VariablesList.Bounds.Height} high over a Timeline {timeline} high, where it keeps "
                + $"{DebugView.ValuesKept} rows of the stop's values in sight, the Timeline giving way to its bar alone or its bar, titles and a row, never part of one");
            Point divider = split.Divider.TranslatePoint(new Point(split.Divider.Bounds.Width / 2, split.Divider.Bounds.Height / 2), window)!.Value;
            Ui.Drag(window, divider, divider - new Vector(0, 3 * ListRow.Height));
            Ui.Settle();
            double set = view.VariablesList.Bounds.Height;
            window.Width = 1200;
            Ui.Settle();
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            Assert.True(set < least && Math.Abs(view.VariablesList.Bounds.Height - set) < 1,
                $"Variables stood {set} high once the person moved the divider and {view.VariablesList.Bounds.Height} once the window was laid out again, where their split stands as they set it");
            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
            Ui.Settle();
            ColumnTitles titles = view.CallTitles!;
            TextBlock[] cut = [.. new[] { titles.Titles[0], titles.Titles[^1] }.Where(TrimmedTip.IsCutShort)];
            Grid row = view.CallsList.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == titles.Titles.Count && g.Height == ListRow.Height);
            Control took = row.Children.First(c => Grid.GetColumn(c) == titles.Titles.Count - 1);
            double tookEnd = took.TranslatePoint(new Point(took.Bounds.Width, 0), view)!.Value.X + took.Margin.Right;
            double titleEnd = titles.Titles[^1].TranslatePoint(new Point(titles.Titles[^1].Bounds.Width, 0), view)!.Value.X + titles.Titles[^1].Margin.Right;
            Assert.True(cut.Length == 0 && Math.Abs(tookEnd - titleEnd) < 1,
                $"In the pseudo-locale {string.Join(" and ", cut.Select(t => t.Text))} end in an ellipsis, and the time a call took ends at {tookEnd:0.#} "
                + $"under its title ending at {titleEnd:0.#}, where each fixed column is as wide as its title and its cells under it");
            // The moment's number and the time stand as every table's numbers do: in the code's face, at their columns' right.
            TextBlock[] numbers = [row.Children.OfType<TextBlock>().First(t => Grid.GetColumn(t) == 0), took.GetVisualDescendants().OfType<TextBlock>().Single()];
            Assert.True(numbers.All(n => n.Classes.Contains(StyleClasses.Code) && n.TextAlignment == Avalonia.Media.TextAlignment.Right)
                && new[] { titles.Titles[0], titles.Titles[^1] }.All(t => t.TextAlignment == Avalonia.Media.TextAlignment.Right),
                $"A call's moment and time read {string.Join(" and ", numbers.Select(n => $"'{n.Text}' {(n.Classes.Contains(StyleClasses.Code) ? "in code" : "in words")} at its {n.TextAlignment}"))}, "
                + "where every table writes a number in the code's face at its column's right, as ColumnTitles.Number does");
        }
        finally
        {
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
            window.DockHost.Apply(laid);
            window.Width = 1200;
            Ui.Settle();
        }
        // In a 1000 by 700 window, the tab too short for the Timeline's rows under the values, it shows them (#2659).
        double high = window.Height;
        (window.Width, window.Height) = (1000, 700);
        Ui.Settle();
        Assert.True(view.ShowsTimeline && view.CallsList.IsEffectivelyVisible && view.CallsList.Bounds.Height >= ListRow.Height,
            $"At 1000 by 700 the Timeline is {(view.ShowsTimeline ? "shown" : "hidden")} {(view.TimelineSplit.IsStacked ? "under" : "beside")} the values, its calls "
            + $"{view.CallsList.Bounds.Height} high, where it has room for its rows");
        (window.Width, window.Height) = (1200, high);
        Ui.Settle();
        ShownAfter(AppActions.StepBack, "Price() returned 36", "the last call Main made before the stop");
        // Resume, its title saying so, goes on from the live stop, which it says as it goes.
        Assert.Equal(ActionTitles.ResumeFromLiveStop.English, window.Actions[AppActions.Resume]!.TitleWhere(window.Actions.Context()).English);
        List<string> told = [];
        EventHandler<Words> heard = (_, words) => told.Add(words.English);
        window.Debugger.Message += heard;
        Ui.Run(window, AppActions.Resume);
        window.Debugger.Message -= heard;
        Assert.Contains(DebuggingWords.GoingOnFromLiveStop("Program.cs:12").English, told);
        // At the unhandled throw's stop: the throw, the call that threw it, a record's own members, Add's return no word of it.
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, StopReason: StopReasons.Exception }, "the stop on the exception Main's catch throws again at the end");
        void StepBackOnce()
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, debug.SelectedFrame?.Line);
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && (now.Index, debug.SelectedFrame?.Line) != before, "the step before shown");
        }
        // Main's catch threw again what Fail threw: the card offers Fail's throw and its call, where the exception began, never the catch's throw the stop stands at (#2728).
        string[] Offered() => window.ExceptionCardShown is { } card ? [.. card.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible).Select(ActionButtons.GetAction).OfType<string>()] : [];
        Ui.WaitFor(() => Offered() is [AppActions.StepBackToThrow, AppActions.StepBackToThrowingCall],
            () => $"the exception's card to offer the throw Main's catch threw again and the call that threw it, where it offers {string.Join(", ", Offered())}");
        Stepped(AppActions.StepBackToThrow, "InvalidOperationException thrown: no", 8, "Fail's throw, where the exception Main's catch threw again began");
        Stepped(AppActions.StepBackToThrowingCall, "Fail()", 8, "Fail's call, which first threw it");
        Assert.True(window.Perform(AppActions.ShowLiveStop), $"Show Live Stop did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null, "the live stop shown again");
        StepBackOnce();
        Assert.True((window.Debugger.MomentShown!.Said.Format, debug.Frames[0].Line) == ("InvalidOperationException thrown: no", 12),
            $"The moment before the unhandled exception's stop is {window.Debugger.MomentShown!.Said.Format} at line {debug.Frames[0].Line}, where "
            + "Main's catch threw again at line 12 what Fail threw");
        ShownAfter(AppActions.StepBackToThrowingCall, "Fail()", "the call that threw");
        ShownAfter(AppActions.StepBackToThrow, "InvalidOperationException thrown", "the throw again");
        while (window.Debugger.MomentShown?.Said.Format.StartsWith("Show(", StringComparison.Ordinal) != true)
        {
            StepBackOnce();
        }
        Stepped(AppActions.StepInto, "Show(", 9, "Show's start, its record as it was given");
        VariableNode pair = Row(window, "pair")!;
        Ui.Await(debug.Tree.Expand(pair), "the recorded record's members to open");
        Assert.Equal(["A", "B"], debug.Tree.Rows.Where(r => r.Parent == pair).Select(r => r.Name));
        while (window.Debugger.MomentShown?.Kind != DapMomentKinds.Return)
        {
            StepBackOnce();
        }
        string returned = window.Debugger.MomentShown!.Said.Format;
        Assert.True(returned == "Add() returned 6" && !window.EditorArea.CodeEditor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround),
            $"Add's second return ({returned}) shows {string.Join(", ", window.EditorArea.CodeEditor.LineAnnotations.Select(a => $"{a.Text} at {a.Line + 1}"))}, "
            + "where the exception thrown after it is no word of its lines");
        // An awaited async method's calls, the second completing still at this stop: a record as it prints, what each returned.
        code.GoTo(new TextPosition(14, 60));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count == 2 && Calls()[0].Moment.Said.Format.StartsWith("CostAsync(", StringComparison.Ordinal),
            () => $"This Method to list CostAsync's two calls, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))}");
        // Each call's time, what it ran and what the debugger held, spans the await it measured itself, however long the system's timer let it wait.
        double[] Waited() => [.. System.Text.RegularExpressions.Regex.Matches(window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), @"waited (\d+)")
            .Select(m => TimeSpan.FromTicks(long.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).TotalMilliseconds)];
        Ui.WaitFor(() => Waited().Length == 2, () => $"CostAsync's two calls to print how long each waited, where the console says {window.BottomPanel.Debug.Console.Document.Snapshot}");
        double[] waited = Waited();
        Assert.True((string.Join(" | ", Calls().Select(c => c.Values.Single())), string.Join(" ", Calls().Select(c => c.Result)), string.Join(" ", Calls().Select(c => c.Ended)))
            == ("Pair { A = 1, B = 2 } | Pair { A = 2, B = 2 }", "1.5 3.0", "returned returned") && waited.Length == 2
            && Calls().Zip(waited).All(c => c.First.Milliseconds + c.First.Held >= c.Second - 0.001 && c.Second > 0),
            $"CostAsync's calls read {string.Join(" | ", Calls().Select(c => $"{c.Values.Single()} returned {c.Result} ({c.Ended} after {c.Milliseconds} ms, {c.Held} ms held)"))}, "
            + $"where each was given a Pair, returned A times 1.5 and ran past its await, which took {string.Join(" and ", waited)} ms by the program's own clock");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        // Once the program has ended, its Timeline lists nothing, and Show Timeline brings the Debugger tab saying once that nothing is debugged.
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        Ui.WaitFor(() => debug.Moments.Count == 0, () => $"the ended program's Timeline to list nothing, where it lists {debug.Moments.Count}");
        SaysNothingDebuggedOnce(window, "brought by Show Timeline once the program ended");
        // A run whose start asked for no recording, as an agent's may: Step Back and the Timeline say so, never Settings (#2687).
        window.DebugSelected(record: false);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused } && debug.Frames.Count > 0, "the stop of a run started asking for no recording");
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        EmptyState? unrecordedSaid = null;
        Ui.WaitFor(() => (unrecordedSaid = view.GetVisualDescendants().OfType<EmptyState>().FirstOrDefault(e => e.IsEffectivelyVisible && e.Offered is not null)) is not null,
            () => $"the Timeline to say why the run records nothing, where the run {(window.Debugger.Session?.RecordsFromStart == true ? "records" : "records nothing")} "
                + $"stopped at line {debug.Frames.FirstOrDefault()?.Line}");
        Assert.True(window.Settings.RecordCalls && window.Debugger.Session is { RecordsFromStart: false }
            && window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == Refusals.StartedUnrecordedAsked.Shown
            && unrecordedSaid!.Text == Refusals.StartedUnrecordedAsked.Shown && unrecordedSaid.Offered?.StartsWith(ActionTitles.RestartToRecord.Shown, StringComparison.Ordinal) == true,
            $"A run started asking for no recording, {(window.Debugger.Session?.RecordsFromStart == true ? "recording all the same" : "recording nothing")}, Settings "
            + $"{(window.Settings.RecordCalls ? "recording" : "not recording")}, greys Step Back saying "
            + $"{window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"} and its Timeline says {unrecordedSaid.Text} offering {unrecordedSaid.Offered}, "
            + "where both say its start asked for no recording and the Timeline offers Restart to Record");
        Ui.Run(window, AppActions.Stop);
        WaitDebugging(window, () => !window.Debugger.IsDebugging, "the run started asking for no recording to stop");
        window.Close();

        // An action's step through the recording, read once the window settled after it: its moment's words and line (#2689).
        void Stepped(string action, string said, int line, string what)
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, debug.SelectedFrame?.Line);
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.Settle();
            Assert.True(window.Debugger.MomentShown is { } now && (now.Index, debug.SelectedFrame?.Line) != before
                && now.Said.Format.StartsWith(said, StringComparison.Ordinal) && debug.SelectedFrame?.Line == line,
                $"Once the window settled after {action} it showed {window.Debugger.MomentShown?.Said.Format ?? "the live stop"} at line {debug.SelectedFrame?.Line}, "
                + $"where it shows {what}, {said} at line {line}; {Ui.Said(window)}");
        }

        void ShownAfter(string action, string said, string what)
        {
            DapMoment? before = window.Debugger.MomentShown;
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && now.Index != before?.Index, () => $"{action} to show {what}, where it {Ui.Said(window)}");
            Assert.True(window.Debugger.MomentShown!.Said.Format.StartsWith(said, StringComparison.Ordinal),
                $"{action} showed {window.Debugger.MomentShown.Said.Format}, where it shows {what}, {said}");
        }

        // The plot standing beside the calls' list, right of it, rather than over it.
        bool Beside() => view.Trend.TranslatePoint(default, view)!.Value.X >= view.CallsList.TranslatePoint(default, view)!.Value.X + view.CallsList.Bounds.Width - 1;

        // The overview stands whole under its bar's line, a gap between, or not at all, at every height of the Debug window (#3720).
        void LanesWhole(string where)
        {
            double wide = window.Width;
            Passenger.App.Docking.DockLayout stood = window.DockHost.Capture();
            Border bar = view.TimelineViews.GetVisualAncestors().OfType<Border>().First(b => b.Parent is DockPanel);
            Control pane = (Control)bar.Parent!;
            HashSet<bool> seen = [];
            foreach (double width in new[] { wide, MainWindow.SmallestWidth })
            {
                window.Width = width;
                for (double height = 100; height <= 440; height += 20)
                {
                    window.DockHost.Apply(stood with { BottomHeight = height, Wide = null });
                    Ui.Settle();
                    seen.Add(view.Overview.IsEffectivelyVisible);
                    if (!view.Overview.IsEffectivelyVisible)
                    {
                        continue;
                    }
                    double top = view.Overview.TranslatePoint(default, pane)!.Value.Y;
                    Assert.True(top >= bar.Bounds.Bottom + 2 && top + view.Overview.Lanes.Bottom <= pane.Bounds.Height + 0.5 && view.Overview.Bounds.Height >= view.Overview.Lanes.Bottom - 0.5,
                        $"{where}, {width} wide and the Debug window {height} high, the overview's lanes stand from {top:0.#} to {top + view.Overview.Lanes.Bottom:0.#} "
                        + $"in {view.Overview.Bounds.Height:0.#}, where the bar ends at {bar.Bounds.Bottom:0.#} and the pane at {pane.Bounds.Height:0.#}");
                }
            }
            Assert.True(seen.Count == 2, $"{where} the overview was {(seen.Contains(true) ? "never hidden" : "never shown")} at any height, so its giving way was not checked");
            window.Width = wide;
            window.DockHost.Apply(stood);
            Ui.Settle();
        }

        // The plot's chart and the overview's begin and end at one place across, so a moment stands at one place on both.
        void SharesAxis(bool beside, string where)
        {
            Ui.Settle();
            Rect plot = new(view.Trend.Axis.TranslatePoint(default, view)!.Value, view.Trend.Axis.Bounds.Size);
            Rect strip = new(view.Overview.Axis.TranslatePoint(default, view)!.Value, view.Overview.Axis.Bounds.Size);
            Assert.True(Beside() == beside && view.Overview.IsEffectivelyVisible && Math.Abs(plot.X - strip.X) < 0.5 && Math.Abs(plot.Width - strip.Width) < 0.5,
                $"{where} the plot stands {(Beside() ? "beside" : "over")} the list across {plot.X:0.#} to {plot.Right:0.#}, the overview "
                + $"{(view.Overview.IsEffectivelyVisible ? "shown" : "hidden")} across {strip.X:0.#} to {strip.Right:0.#}, where the plot stands "
                + $"{(beside ? "beside" : "over")} the list on the overview's axis");
        }
    }

    /// <summary>Stopped in a lambda written in top-level statements at its third call: This Method at the lambda lists its own
    /// three calls, named as its frames name it, never Main's, a record argument as it prints; at a lambda never called it
    /// says so, and All Moments, chosen then, says nothing of it; at the program's statements around them, Main's one call.
    /// Stopped again after them, a getter the serializer read and a lambda LINQ ran stand where Main called the library.</summary>
    private void This_method_at_a_lambda_in_top_level_statements_lists_the_lambdas_own_calls()
    {
        Write("Program.cs", "int total = 0;\nFunc<Plant, int> water = plant =>\n{\n    int minutes = (int)(plant.Litres * 4);\n    if (plant.Name == \"Fern\")\n"
            + "    {\n        Console.WriteLine(minutes);\n    }\n    return minutes;\n};\nFunc<int, int> never = n => n + 1;\n"
            + "foreach (Plant plant in new Plant[] { new(\"Fig\", 1.5), new(\"Ivy\", 3), new(\"Fern\", 6) })\n{\n    total += water(plant);\n}\n"
            + "Plant rose = new(\"Rose\", 2);\nint[] doubled = [.. new[] { 1, 2 }.Select(n => n * 2)];\nstring text = System.Text.Json.JsonSerializer.Serialize(rose);\n"
            + "Console.WriteLine($\"{total} {never} {doubled.Length} {text}\");\nrecord Plant(string Name, double Litres)\n{\n    public int Days => (int)Litres;\n}\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 6);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 7, "the stop in the lambda's third call");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(3, 8));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count == 3 && view.TimelineWords == "3 calls of lambda in top-level statements",
            () => $"This Method at the lambda to list its three calls under its frames' name for it, where it lists "
                + $"{string.Join(", ", Calls().Select(c => c.Moment.Said.Format))} under {view.TimelineWords}");
        Assert.True((string.Join(" ", Calls().Select(c => c.Result)), string.Join(" ", Calls().Select(c => c.Ended)))
            == ("6 12 ", $"{DapCallEnds.Returned} {DapCallEnds.Returned} {DapCallEnds.Running}"),
            $"The lambda's calls returned {string.Join(" ", Calls().Select(c => c.Result))} and ended {string.Join(" ", Calls().Select(c => c.Ended))}, "
            + "where Fig's returned 6, Ivy's 12, and Fern's runs still at the stop");
        // A record argument reads as it prints, a member only its code gives (Days, its getter's) written as not read.
        Assert.Equal(["Plant { Name = Fig, Litres = 1.5, Days = … }", "Plant { Name = Ivy, Litres = 3, Days = … }", "Plant { Name = Fern, Litres = 6, Days = … }"],
            Calls().Select(c => c.Values.Single()));
        // At a lambda never called This Method says so, All Moments listing them says nothing of it, and This Method says it again.
        EmptyState noMoments = ((Panel)view.MomentsList.Parent!).Children.OfType<EmptyState>().Single();
        string none = ToolWindowWords.NoCallsOf(RecordedCalls.Said(RecordedCalls.Lambda)).Shown;
        code.GoTo(new TextPosition(10, 28));
        Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == none, () => $"This Method at a lambda never called to say {none}, where it says {noMoments.Text}");
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.IsEffectivelyVisible && view.MomentsList.ItemCount > 0 && !noMoments.IsVisible,
            () => $"All Moments to list the moments and say nothing of This Method's, where it says {(noMoments.IsVisible ? noMoments.Text : "nothing")} over {view.MomentsList.ItemCount} rows");
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == none, () => $"This Method chosen again to say {none}, where it says {noMoments.Text}");
        // The program's own statements around the lambda are Main's: its one call, none of the lambda's.
        code.GoTo(new TextPosition(13, 4));
        Ui.WaitFor(() => Calls().Count == 1 && view.TimelineWords == "1 call of Main",
            () => $"This Method at the program's statements to list Main's one call, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))} under {view.TimelineWords}");
        // Stopped again once the serializer read the record.
        window.Debugger.Breakpoints.Toggle(Program, 18);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 19, "the stop after the serializer read the record");
        // Cubicle's short Debug window at 960 by 880, narrow beside Problems, shows a frame and two values, its steps on the tabs' line (#2686).
        Passenger.App.Docking.DockLayout own = window.DockHost.Capture();
        AppSettings before = window.Settings;
        (double, double) size = (window.Width, window.Height);
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            (window.Width, window.Height) = (MainWindow.SmallestWidth, 880);
            Assert.True(window.Perform(AppActions.RestoreDefaultLayout), $"Restore Default Layout did not run: {Ui.Said(window)}");
            window.DockHost.Show(ToolWindowIds.Debug);
            window.DockHost.Move(window.DockHost[ToolWindowIds.Problems], Passenger.App.Docking.ToolAnchor.BottomRight);
            window.DockHost.Show(ToolWindowIds.Problems);
            Ui.Settle();
            Panel tools = (Panel)view.Steps.Parent!;
            ListBox frameList = view.GetVisualDescendants().OfType<TreeList>().Single(list => list.ItemsSource == debug.FrameRows);
            Assert.True(tools.Children.All(c => c.Bounds.Y == 0) && !ShrinkingRow.HasGone(view.Steps.Children[1]) && view.Steps.GoneWhole.Count > 0
                && view.Steps.Lister is { IsEffectivelyVisible: true, Bounds.Width: > 0 }
                && frameList.Bounds.Height >= ListRow.Height && view.VariablesList.Bounds.Height >= DebugView.ValuesLeast * ListRow.Height,
                $"In Cubicle's layout at {window.Bounds.Width} by {window.Bounds.Height} the Debug window's tools stand {(tools.Children.All(c => c.Bounds.Y == 0) ? "on one line" : "on two lines")}, "
                + $"{view.Steps.GoneWhole.Count} of its steps behind More {(view.Steps.Lister?.IsEffectivelyVisible == true ? "shown" : "hidden")}, its frames {frameList.Bounds.Height} high "
                + $"and its values {view.VariablesList.Bounds.Height} high, where the tools keep one line, Step Over shown and the rest behind More, and a frame and "
                + $"{DebugView.ValuesLeast} values stand in sight");
        }
        finally
        {
            window.ApplySettings(before);
            window.DockHost.Apply(own);
            (window.Width, window.Height) = size;
            Ui.Settle();
        }
        // The Evaluate field's words never end before a key: wide, all of them with no tip; narrowest, it names Enter alone, the watch's keys in its tip (#2954).
        TextBox evaluate = view.GetVisualDescendants().OfType<TextBox>().Single(b => ShownWords.Of(b, Avalonia.Automation.AutomationProperties.NameProperty) == ToolWindowWords.EvaluateField);
        Words enter = KeyWords.Of(Key.Enter);
        Words whole = ToolWindowWords.EvaluateOrWatch(enter, ActionTips.Keys(AppActions.AddToWatches)!);
        try
        {
            // As wide as a full HD screen, room for the keys written as words too (Ctrl+Shift+Enter), as Windows and Linux write them.
            window.Width = 1920;
            Ui.Settle();
            Assert.True(evaluate.PlaceholderText == whole.Shown && ToolTip.GetTip(evaluate) is null,
                $"At {window.Bounds.Width} wide the Evaluate field {evaluate.Bounds.Width:0} wide says \"{evaluate.PlaceholderText}\" with the tip \"{ToolTip.GetTip(evaluate)}\", where it says {whole.Shown} and has no tip");
            (window.Width, window.Height) = (MainWindow.SmallestWidth, 700);
            Ui.Settle();
            TextBlock said = evaluate.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "PART_Placeholder");
            Assert.True(!TrimmedTip.IsCutShort(said) && evaluate.PlaceholderText == ToolWindowWords.EvaluateWithKey(enter).Shown
                && ToolTip.GetTip(evaluate) as string == whole.Shown,
                $"At {window.Bounds.Width} by {window.Bounds.Height} the Evaluate field {evaluate.Bounds.Width:0} wide says \"{evaluate.PlaceholderText}\"{(TrimmedTip.IsCutShort(said) ? ", cut short," : string.Empty)} "
                + $"with the tip \"{ToolTip.GetTip(evaluate)}\", where it says {ToolWindowWords.EvaluateWithKey(enter).Shown} whole, the watch's keys in its tip");
        }
        finally
        {
            (window.Width, window.Height) = size;
            Ui.Settle();
        }
        // A getter the serializer read and a lambda LINQ ran stand where Main called the library, or say its line is unknown (#2683).
        bool framesRead = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
        foreach ((string returned, int line) in new[] { ("Days returned 2", 18), ("returned 4", 17) })
        {
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.Settle();
            DapStackFrame? stood = debug.SelectedFrame;
            Assert.True(window.Debugger.MomentShown?.Said.Format.Contains(returned, StringComparison.Ordinal) == true
                && (stood?.Line == line || !framesRead && stood is { Source: null } && stood.Name.EndsWith(DebuggerWords.FrameLineUnrecorded(string.Empty).English, StringComparison.Ordinal)),
                $"Step Back showed {window.Debugger.MomentShown?.Said.Format} in {stood?.Name} at line {stood?.Line}, where {returned} stands at line {line}, the line of the "
                + "program's own code that called the library");
        }
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>Stopped after a query whose two lambdas ran 15,000 times, three times the moments a recording keeps: Load's one
    /// call, made before it, is still within reach, This Method at Load listing it returned, as the recording shares its room
    /// among the methods it records; and the query's lambda keeps its newest calls, thousands of them.</summary>
    private void A_querys_lambdas_run_thousands_of_times_past_what_a_recording_keeps_leave_the_calls_made_before_them_within_reach()
    {
        Write("Program.cs", "List<int> orders = Load(3000);\nint total = 0;\nfor (int round = 0; round < 3; round++)\n{\n"
            + "    total += orders.Where(order => order % 3 != 0).Select(order => order * 2).Sum();\n}\nConsole.WriteLine(total);\n"
            + "List<int> Load(int count)\n{\n    List<int> loaded = [];\n    for (int i = 0; i < count; i++)\n    {\n        loaded.Add(i);\n    }\n    return loaded;\n}\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 6);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 7, "the stop after the query");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => debug.TimelineRead is { Dropped: > 0 },
            () => $"the Timeline to say moments were let go, where it read {debug.TimelineRead?.Dropped} let go of {debug.TimelineRead?.Recorded}: the query's 15,000 calls hold more than the 10,000 kept");
        // Those recorded in all count those let go and those kept, however a batch let them go.
        Assert.True(debug.TimelineRead!.Recorded >= debug.TimelineRead.Dropped + debug.TimelineRead.Total,
            $"The Timeline read {debug.TimelineRead.Recorded} recorded in all, {debug.TimelineRead.Dropped} let go and {debug.TimelineRead.Total} kept, where every moment let go or kept was recorded");
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(9, 8));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls() is [{ Ended: DapCallEnds.Returned }] && view.TimelineWords == "1 call of Load",
            () => $"This Method at Load to list its one call, returned, made before the query, where it lists "
                + $"{string.Join(", ", Calls().Select(c => $"{c.Moment.Said.Format} {c.Ended}"))} under {view.TimelineWords}: the query's calls crowded it out");
        code.GoTo(new TextPosition(4, 36));
        Ui.WaitFor(() => debug.CallsRead is { Total: > 1000 } && view.TimelineWords?.EndsWith(" calls of lambda in top-level statements", StringComparison.Ordinal) == true,
            () => $"This Method at the query's first lambda to list its newest thousands of calls, where it read {debug.CallsRead?.Total} under {view.TimelineWords}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>A minimal API over EF Core and SQLite asking itself 2,000 times, recorded: a customer's orders through a public
    /// async method awaiting a private one written as an expression, and every 50th a report grouping every paid order loaded
    /// with Include, collections moving its state machine during its run. Every request answers, and in a last asking both
    /// the program stops; This Method there lists the private method's calls, each returned to the public one's await, and the
    /// report's, each returned with its regions.</summary>
    private void An_ef_core_api_recorded_through_thousands_of_requests_answers_each_and_keeps_its_calls()
    {
        string folder = fixtures.EfShopFolder;
        string program = Path.Combine(folder, "Program.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(program);
        Ui.Settle();
        window.Debugger.Breakpoints.Toggle(program, 19);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 20 || window.Debugger.Session?.State == DebugState.Ended,
            "the stop in the request after the program's 2,000", TimeSpan.FromMinutes(4));
        Assert.True(window.Debugger.Session?.State == DebugState.Paused && debug.Console.Document.Snapshot.ToString().Contains("2000 of 2000 answered", StringComparison.Ordinal),
            $"The recorded API did not answer its 2,000 requests and stop in the one after them, so recording ended it or failed its requests. {Debugged(window)}");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(74, 40));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count > 0 && view.TimelineWords?.EndsWith(" of FindCustomerAsync", StringComparison.Ordinal) == true,
            () => $"This Method at FindCustomerAsync, awaited by ForCustomerAsync, to list its calls, where it lists {Calls().Count} under {view.TimelineWords}");
        Assert.True(Calls().All(c => c.Ended == DapCallEnds.Returned && c.Caller?.Name.Contains("ForCustomerAsync", StringComparison.Ordinal) == true && c.Caller.Line == 71),
            $"FindCustomerAsync's calls read {string.Join(", ", Calls().Take(5).Select(c => $"{c.Ended} from {c.Caller?.Name} at {c.Caller?.Line}"))}, where each returned, "
            + "made at ForCustomerAsync's await on line 71");
        code.GoTo(new TextPosition(78, 30));
        Ui.WaitFor(() => Calls().Count > 0 && view.TimelineWords?.EndsWith(" of RegionsAsync", StringComparison.Ordinal) == true,
            () => $"This Method at RegionsAsync to list its calls, where it lists {Calls().Count} under {view.TimelineWords}");
        Assert.True(Calls().All(c => c.Ended == DapCallEnds.Returned && !string.IsNullOrEmpty(c.Result)),
            $"RegionsAsync's calls read {string.Join(", ", Calls().Take(5).Select(c => $"{c.Ended} {c.Result}"))}, where each returned its regions, its state machine read "
            + "where the collections during its run moved it");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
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

    /// <summary>A program compiling more of its methods than a recording follows, as a solution of hundreds of thousands
    /// would (the test's hold has it follow two): the Timeline keeps the calls of those it follows and says how many methods'
    /// calls it left out, where it once left them out unsaid.</summary>
    private void A_program_compiling_more_methods_than_a_recording_follows_records_those_it_follows_and_says_how_many_it_left_out()
    {
        Write("Program.cs", "int total = First() + Second() + Third();\nConsole.WriteLine(total);\nint First() => 1;\nint Second() => 2;\nint Third() => 3;\n");
        string? was = Environment.GetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable);
        Environment.SetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable, "2");
        MainWindow window = Open();
        try
        {
            window.Debugger.Breakpoints.Toggle(Program, 1);
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 2, "the stop after the three calls");
            DebugView view = window.DebugWindow;
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => view.TimelineWords is { } said && System.Text.RegularExpressions.Regex.IsMatch(said, @" Calls of [1-9]\d* methods? weren't recorded: a recording follows at most 2 methods\.$")
                && debug.Moments.Any(m => m.Kind == DapMomentKinds.Call),
                () => $"the Timeline to say how many methods' calls went unrecorded past the two it follows, where it says {view.TimelineWords}");
            string[] calls = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call).Select(m => m.Said.Format)];
            Assert.True(calls.Length > 0 && !calls.Any(call => call.StartsWith("Third(", StringComparison.Ordinal)),
                $"The Timeline lists the calls {string.Join(", ", calls)}, where it keeps those of the methods compiled first and none of Third, compiled past the two it follows");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => !window.Debugger.IsDebugging, "the program to run to its end");
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable, was);
            window.Close();
        }
    }

    /// <summary>An exception breakpoint asked to stop where the user's code catches its type stops once at each it catches,
    /// where it was thrown, while the program's threads throw and catch beside it: one on a thread-pool thread, one past an
    /// await, not where the await throws it again. Debugged unrecorded, then recorded under the test's hold, which gives every
    /// catch as the runtime gives some under load (in no frame, the thread's exception held by no object), each stop still
    /// says where it is caught, and the exception and $exception give its type and say why they show no more.</summary>
    private void A_stop_asked_where_an_exception_is_caught_comes_at_its_catch_while_threads_throw_beside_it_recorded_and_not()
    {
        Write("Program.cs", "Task load = Task.Run(() => Parallel.For(0, 32, i =>\n{\n    for (int round = 0; round < 25; round++)\n    {\n"
            + "        try { Work.Busy(i + round); } catch (ArgumentException) { Interlocked.Increment(ref Work.Caught); }\n    }\n}));\n"
            + "Task asked = Task.Run(() => { try { Work.Asked(\"on a pool thread\"); } catch (InvalidOperationException) { Interlocked.Increment(ref Work.Caught); } });\n"
            + "await Task.WhenAll(load, asked);\ntry { await Later(); } catch (InvalidOperationException) { Work.Caught++; }\n"
            + "Console.WriteLine($\"caught {Work.Caught}\");\nasync Task Later() { await Task.Yield(); Work.Asked(\"past an await\"); }\n"
            + "static class Work\n{\n    public static int Caught;\n    public static void Busy(int i) { if (i % 2 == 0) throw new ArgumentException($\"busy {i}\"); }\n"
            + "    public static void Asked(string why) => throw new InvalidOperationException(why);\n}\n");
        string? was = Environment.GetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        ExceptionBreakpoint asked = window.Debugger.Breakpoints.AddException("System.InvalidOperationException");
        window.Debugger.Breakpoints.SetScenarios(asked, ExceptionScenarios.Thrown | ExceptionScenarios.HandledInUserCode);
        string unread = DebuggerWords.ExceptionUnreadable.English;
        try
        {
            foreach (bool recorded in (bool[])[false, true])
            {
                Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, recorded ? "1" : was);
                window.ApplySettings(window.Settings with { RecordCalls = recorded });
                string run = recorded ? "recorded, every catch given in no frame" : "unrecorded";
                StartDebugging(window);
                WaitDebugging(window, () => Thrown(editor) is not null || window.Debugger.Session?.State == DebugState.Ended, $"the stop where the pool thread catches, {run}");
                Assert.True(Thrown(editor) is (16, "InvalidOperationException (thrown, caught in lambda in top-level statements)")
                    && window.Debugger.Stop?.Exception == $"InvalidOperationException: {(recorded ? unread : "on a pool thread")}",
                    $"The first stop, {run}, was {Thrown(editor)?.ToString() ?? "none"} saying {window.Debugger.Stop?.Exception}, {Debugged(window)}, where the pool thread's catch takes what Asked threw at line 17");
                // Started with recording off in Settings, Step Back greys saying so (#2687).
                Assert.True(recorded || window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == Refusals.StartedUnrecorded.Shown,
                    $"Step Back, {run} with recording off in Settings, greys saying {window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"}, where it says Settings had recording off");
                if (recorded)
                {
                    Ui.WaitFor(() => Row(window, DapRows.Exception) is not null, "$exception's row at the stop");
                    Assert.True(Row(window, DapRows.Exception) is { Value: var said, Type: "System.InvalidOperationException" } && said == unread,
                        $"$exception showed {Row(window, DapRows.Exception)?.Value} of {Row(window, DapRows.Exception)?.Type}, where it gives the type its event read and says why it shows no value");
                }
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => Caught(window, recorded ? unread : "past an await") || window.Debugger.Session?.State == DebugState.Ended,
                    $"the stop where Asked threw what the program catches past Later's await, {run}");
                Assert.True(Thrown(editor) is (16, _) && Caught(window, recorded ? unread : "past an await"),
                    $"The second stop, {run}, was {Thrown(editor)?.ToString() ?? "none"} saying {window.Debugger.Stop?.Exception}, where Asked threw at line 17 what the program's catch "
                    + "takes past Later's await at line 10, not where the await throws it again");
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => !window.Debugger.IsDebugging, $"the program to run to its end, {run}");
                string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
                Assert.True(console.Contains("caught 402", StringComparison.Ordinal) && !console.Contains("could not handle", StringComparison.Ordinal),
                    $"The program, {run}, did not run to its end catching every exception, its console says:\n{console}");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, was);
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }
    }

    /// <summary>EdgeThread on .NET 10 makes the entry each thread starts through first in a fresh page of its precodes, the
    /// page before it uncommitted, then starts a thread, the bytes before whose entry .NET's trace of its start reads under a
    /// debugger. Run alone it says Passenger's startup hook made the entry before Main; debugged recording with Hot Reload off
    /// (the hook recording alone gives) and unrecorded with Hot Reload on (Hot Reload's own), it finds the entry made before,
    /// its thread runs and the program ends as it would run alone.</summary>
    private void A_thread_started_where_dotnets_trace_of_its_start_reads_before_its_entry_runs_recorded_and_unrecorded()
    {
        MainWindow window = Ui.OpenFolder(fixtures.EdgeThreadFolder, languageServer: false);
        try
        {
            Ui.Launched(window, window.Builds.RunAsync(hotReload: false), "the program's run, with no hook", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the program run alone to end");
            string alone = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(alone.Contains("entry 0x", StringComparison.Ordinal) && alone.Contains(", first in a fresh reservation", StringComparison.Ordinal)
                && System.Text.RegularExpressions.Regex.IsMatch(alone, @"the new thread ran\r?\ndone"),
                $"Run alone, the program did not make the entry each thread starts through first in a fresh reservation, so debugged without Passenger's hook it would not end at its thread's start and the runs below hold nothing; it says:\n{alone}");
            foreach ((bool recorded, bool hotReload) in new[] { (true, false), (false, true) })
            {
                window.ApplySettings(window.Settings with { RecordCalls = recorded, HotReloadWhileDebugging = hotReload });
                StartDebugging(window);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, $"the program debugged {(recorded ? "recording" : "unrecorded")} to end");
                string said = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
                string debugged = recorded ? "recording with Hot Reload off" : "unrecorded with Hot Reload on";
                Assert.True(System.Text.RegularExpressions.Regex.IsMatch(said, @"the new thread ran\r?\ndone"),
                    $"Debugged {debugged}, the program did not run its thread to its end, so .NET's trace of the thread's start ended it; its console says:\n{said}");
                Assert.True(said.Contains(", made before", StringComparison.Ordinal),
                    $"Debugged {debugged}, the program made the entry each thread starts through itself, so Passenger's hook did not make it before Main; its console says:\n{said}");
            }
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls, HotReloadWhileDebugging = new AppSettings().HotReloadWhileDebugging });
            window.Close();
        }
    }

    /// <summary>RecordedEdges catches what recursions throw, one deeper than a thread's calls are followed, gives a method a
    /// ref past a buffer's end, another a struct as an object, calls Go of two libraries in turn, each in a collectible load
    /// context unloaded before the next, given its argument as an object, then a method an object of a type unloaded after.
    /// Debugged recording it runs as it does alone: each catch and the calls after it stand inside the catcher, the deep
    /// calls none shown but counted, the ref unread, each Go's calls their own values, boxes and the object as given.</summary>
    private void A_ref_past_a_buffers_end_and_a_library_loaded_where_an_unloaded_one_lay_record_as_they_run_alone()
    {
        string folder = fixtures.RecordedEdgesFolder;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Launched(window, window.Builds.RunAsync(hotReload: false), "the program's run alone", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the program run alone to end");
            string alone = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(alone.Contains("round 3 unloaded", StringComparison.Ordinal) && alone.Contains("done", StringComparison.Ordinal)
                && (!OperatingSystem.IsMacOS() || alone.Contains("a library loaded where another lay", StringComparison.Ordinal)),
                $"Run alone, the program did not unload each library and end, or on macOS never loaded one where another lay, so the run below holds nothing; it says:\n{alone}");
            string program = Path.Combine(PathNames.Canonical(folder), "Program.cs");
            int last = Debugging.Helpers.Debuggees.Line("RecordedEdges", "Console.WriteLine(\"done\");");
            window.OpenFile(program);
            window.Debugger.Breakpoints.Toggle(program, last - 1);
            window.ApplySettings(window.Settings with { RecordCalls = true });
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebugView view = window.DebugWindow;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == last,
                "the stop at the program's last line, recording");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => debug.Moments.Count(m => m.Said.Format.Contains("Go(", StringComparison.Ordinal)) >= 4,
                () => $"the Timeline to list each library's calls of Go, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
            string[] gone = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.Contains("Go(", StringComparison.Ordinal)).Select(m => m.Said.Format)];
            Assert.True(gone is ["Go(\"text\")", "Go(123456789)", "Go(\"text\")", "Go(123456789)"],
                $"Each library's Go was recorded as {string.Join(", ", gone)}, where Words' took \"text\" and Numbers' 123456789 in turn: a library read by the plan of one unloaded where it lay");
            int peeked = debug.Moments.First(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Peek(", StringComparison.Ordinal)).Depth;
            int[] after = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("After(", StringComparison.Ordinal)).Select(m => m.Depth)];
            Assert.True(after.Length == 4 && after.All(depth => depth == peeked + 1),
                $"After's calls stand {string.Join(", ", after)} deep, where Thrown, called beside Peek, called them {peeked + 1} deep once it caught what a recursion "
                + "520 and then 3 calls deep threw: the catcher's call closed as if unwound, or a thread's depth left where an unwind past the calls it follows found it");
            int[] caught = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Caught).Select(m => m.Depth)];
            Assert.True(caught.Length == 2 && caught.All(depth => depth == peeked + 1),
                $"The catches stand {string.Join(", ", caught)} deep, where Thrown's catch took each, inside Thrown's call {peeked + 1} deep as After's calls are: "
                + "a catch kept under the calls its exception passed through, which the unwind had yet to close");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Peek(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Peek(", StringComparison.Ordinal) == true && Row(window, "at") is not null, "Peek's call shown as a past stop");
            Assert.True(Value(window, "at") == DebuggerWords.RecordedUnreadable.Shown,
                $"Peek's ref reads {Value(window, "at")}, where it referred to memory just past a buffer's end that could not be read");
            // A value given as an object reads as Variables reads it: a boxed long its number, a boxed struct its members.
            string[] loaded = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Loaded(", StringComparison.Ordinal)).Select(m => m.Said.Format)];
            Assert.True(loaded.Count(said => said.Contains(", 123456789, ", StringComparison.Ordinal)) == 2,
                $"Loaded's calls read {string.Join(" | ", loaded)}, where Numbers' two were given the long 123456789 boxed: a box's value read from its type's pointer");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.Contains(", 123456789, ", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Loaded(", StringComparison.Ordinal) == true && Row(window, "argument") is not null, "Loaded's call given a long shown as a past stop");
            Assert.True((Value(window, "argument"), Row(window, "argument")!.Type, Row(window, "argument")!.Reference) == ("123456789", "long", 0),
                $"Loaded's boxed argument reads {Value(window, "argument")} as {Row(window, "argument")!.Type}, where Variables reads a boxed long as its number, a long with no members");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Told(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Told(", StringComparison.Ordinal) == true && Row(window, "value") is not null, "Told's call shown as a past stop");
            VariableNode spot = Row(window, "value")!;
            Ui.Await(debug.Tree.Expand(spot), "the boxed struct's members to open");
            string members = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == spot).Select(r => $"{r.Name} = {r.Value}"));
            Assert.True((spot.Value, spot.Type, members) == ("{Spot}", "Spot", "X = 3, Y = -4"),
                $"Told's boxed struct reads {spot.Value} as {spot.Type} with {members}, where it was given a Spot of X 3 and Y -4");
            // An object of a type its collectible assembly took with it as it unloaded reads as it was given, read as it unloaded.
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Took(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Took(", StringComparison.Ordinal) == true && Row(window, "shape") is not null, "Took's call shown as a past stop");
            VariableNode shape = Row(window, "shape")!;
            Ui.Await(debug.Tree.Expand(shape), "the unloaded type's object's members to open");
            string sides = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == shape).Select(r => $"{r.Name} = {r.Value}"));
            Assert.True((shape.Value, shape.Type, sides) == ("{Shape}", "Shape", "Sides = 4"),
                $"Took's object, whose type unloaded with its assembly before the stop, reads {shape.Value} as {shape.Type} with {sides}, where it was given a Shape of 4 sides");
            // Of Down's 525 calls, those past how deep a thread's are followed are none listed, all counted: together, all 525.
            int down = Debugging.Helpers.Debuggees.Line("RecordedEdges", "static int Down(int n)");
            window.EditorArea.CodeEditor.GoTo(new TextPosition(down - 1, 14));
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            view.MomentsFilter = "Down";
            Ui.WaitFor(() => debug.CallsRead is { Method.Name: "Down", First: 0 } read && read.Calls.Count == read.Total && read.Total > 0,
                () => $"This Method at Down to read all its calls for the filter, where it read {debug.CallsRead?.Calls.Count} of {debug.CallsRead?.Total} of {debug.CallsRead?.Method?.Name}");
            DapCall[] downs = [.. debug.CallsRead!.Calls];
            TimelineResponse timeline = debug.TimelineRead!;
            bool nested = downs.Zip(downs.Skip(1)).All(pair => pair.Second.Moment.Depth == pair.First.Moment.Depth + 1 || pair.Second.Moment.Depth == downs[0].Moment.Depth);
            Assert.True(downs.Length + timeline.LeftOutDeep == 525 && timeline.LeftOutDeep > 0 && nested && downs.All(call => call.Ended == DapCallEnds.Threw),
                $"The Timeline lists {downs.Length} calls of Down, at depths {string.Join(" ", downs.Select(call => call.Moment.Depth))}, ended "
                + $"{string.Join(" ", downs.Select(call => call.Ended).Distinct())}, and says {timeline.LeftOutDeep} left out deeper than {timeline.DeepestFollowed}, where "
                + "the program made 525, each inside the one before in its recursion and thrown out of: a call past those a thread's are followed to shown at a depth it "
                + "never had, with no end, and counted as left out too");
            string leftOut = $" {timeline.LeftOutDeep} calls weren't recorded: a recording follows a thread's calls {timeline.DeepestFollowed} deep.";
            Assert.True(debug.TimelineSaid?.English.EndsWith(leftOut, StringComparison.Ordinal) == true,
                $"The Timeline says \"{debug.TimelineSaid?.English}\", where it ends saying how many calls weren't recorded and how deep a recording follows a thread's calls");
            view.MomentsFilter = string.Empty;
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program debugged recording to end");
            string said = debug.Console.Document.Snapshot.ToString();
            Assert.True(said.Contains("round 3 unloaded", StringComparison.Ordinal) && said.Contains("made True", StringComparison.Ordinal) && said.Contains("done", StringComparison.Ordinal),
                $"Debugged recording, the program did not run to its end as it does alone; its console says:\n{said}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }
    }

    /// <summary>Loops calling none of the program's own code: one reading lines typed into the Debug console, one sleeping, one
    /// at a game's pace (240 turns of 4 ms) beside one spinning, then one calling nothing for long, stopped in: a line over the
    /// values says where Step Back goes, which goes turn by turn through each sleep and line read, Step Into a turn going on to
    /// the next. In a method as long under way, nothing over the values while its start is in sight, a line once it is not;
    /// Step Back's tip says where it goes at each.</summary>
    private void Each_turn_of_loops_calling_none_of_the_programs_own_code_is_a_moment_and_a_stop_in_such_a_loop_says_where_step_back_goes()
    {
        Write("Program.cs", "SetUp();\nint total = 0;\nwhile (Console.ReadLine() is { } line && line != \"quit\")\n{\n    total += line.Length;\n}\n"
            + "for (int turn = 1; turn <= 3; turn++)\n{\n    Thread.Sleep(turn);\n}\nlong paced = Paced(true), spun = Paced(false);\n"
            + "for (long until = Environment.TickCount64 + 1500, spin = 0; spin < 3; )\n{\n    while (Environment.TickCount64 < until) { }\n    total += (int)spin++;\n}\n"
            + "Console.WriteLine($\"total {Waits(total)} {paced} {spun}\");\n"
            + "static void SetUp() => Console.WriteLine(\"set up\");\n"
            + "static long Paced(bool sleeps)\n{\n    long before = GC.GetAllocatedBytesForCurrentThread();\n    for (int frame = 0; frame < 240; frame++)\n    {\n"
            + "        if (sleeps) { Thread.Sleep(4); } else { Thread.SpinWait(400); }\n    }\n    return GC.GetAllocatedBytesForCurrentThread() - before;\n}\n"
            + "static int Waits(int held)\n{\n    long until = Environment.TickCount64 + 1500;\n    while (Environment.TickCount64 < until) { }\n    held++;\n"
            + string.Concat(Enumerable.Repeat("    // far below\n", 120)) + "    return held;\n}\n");
        int near = LineIn(Program, "    held++;"), far = LineIn(Program, "    return held;");
        MainWindow window = Open();
        try
        {
            window.Debugger.Breakpoints.Toggle(Program, 14);
            Assert.True(window.Settings.RecordCalls, "This window's settings record no calls, so the program debugged records nothing");
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            Passenger.App.ToolWindows.OutputView console = debug.Console;
            Ui.WaitFor(() => console.Document.Snapshot.ToString().Contains("set up", StringComparison.Ordinal), "the program to set up and wait for a line");
            foreach (string typed in new[] { "add 5", "sub 2", "quit" })
            {
                Ui.TypeToDebugged(window, typed);
            }
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 15, "the stop in the loop calling nothing",
                TimeSpan.FromMinutes(2));
            DebugView view = window.DebugWindow;
            DebugSession session = window.Debugger.Session!;
            // Over the values, before a step: nothing of the person's recorded in this loop since it began, and where Step Back goes.
            Ui.WaitFor(() => view.QuietWords is not null, () => $"the banner over the stop's values to say where Step Back goes, where it says nothing and the Timeline {view.TimelineWords}");
            TimelineResponse whole = Ui.Await(window.Debugger.TimelineAsync(session), "the stop's whole timeline");
            DapMoment spun = whole.Moments.Last(m => m.Kind == DapMomentKinds.Call && m.Said.Format == "Paced(false)");
            Words before = Durations.Words(whole.Moments.Last(m => m.Said.Format.StartsWith("Paced() returned", StringComparison.Ordinal)).Before(whole.Stopped!.Value));
            Assert.Equal(DebuggingWords.QuietLoop(action: ActionTitles.StepBack, before: before, moment: spun.Said.Said).Shown, view.QuietWords);
            OneLineWholeInItsTip();
            StepBackSays(DebuggingWords.StepBackToMoment(moment: spun.Said.Said, before: before));
            string[] said = [.. whole.Moments.Select(m => m.Said.Format)];
            Assert.True(said.Count(s => s == "Thread.Sleep(4)") == 240 && whole.Moments.Where(m => m.Said.Format == "Thread.Sleep(4)").All(m => m.Depth == 2)
                && !said.Any(s => s.Contains("TextReader.ReadLine", StringComparison.Ordinal) || s.StartsWith("Thread.Sleep(0", StringComparison.Ordinal)),
                $"The timeline holds {said.Count(s => s == "Thread.Sleep(4)")} of the paced loop's 240 sleeps among {string.Join(" | ", said.Distinct())}, where each is a "
                + "moment inside Paced's call and Console's own reading of the lines no moment of its own");
            Assert.True(Value(window, "paced") is { } paced && paced == Value(window, "spun"),
                $"The paced loop allocated {Value(window, "paced")} bytes on its thread and the spinning one {Value(window, "spun")}, where the recorder allocates nothing in a loop's turns");

            // Step Back goes turn by turn, each at the line calling it, a line read beside the call that returned it.
            Stepped("Paced() returned", 11, "the spinning loop's call, its line before this loop");
            Stepped("Paced() returned", 11, "the paced loop's call");
            Assert.Null(view.QuietWords);
            foreach (int turn in new[] { 3, 2, 1 })
            {
                Stepped($"Thread.Sleep({turn})", 9, $"the sleeping loop's turn {turn}");
            }
            foreach (string read in new[] { "quit", "sub 2", "add 5" })
            {
                Stepped($"Console.ReadLine() returned \"{read}\"", 3, $"the line \"{read}\" read");
            }
            Stepped("SetUp()", 1, "Main's line calling SetUp");
            // Into a turn goes on to the next turn at its line, never into the library's own code.
            Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.EndsWith("\"add 5\"", StringComparison.Ordinal) == true, "Step Forward back to the first line read");
            Stepped("Console.ReadLine() returned \"sub 2\"", 3, "the next line read, Step Into a turn going on", AppActions.StepInto);
            window.Debugger.Breakpoints.Toggle(Program, 14);

            // As long under way as the loop was, a method whose start stands above the stop says it in the tip alone.
            Words started = StoppedInWaits(near);
            StepBackSays(DebuggingWords.StepBackToStart(started));
            Assert.True(view.QuietWords is null, $"Stopped three lines under its method's start the banner over the values says {view.QuietWords}, where the start is in sight");
            started = StoppedInWaits(far);
            StepBackSays(DebuggingWords.StepBackToStart(started));
            Ui.WaitFor(() => view.QuietWords == DebuggingWords.QuietCall(action: ActionTitles.StepBack, before: started).Shown,
                () => $"the banner to say Step Back goes to the method's start, far above the stop and long before it, where it says {view.QuietWords ?? "nothing"}");
            OneLineWholeInItsTip();
            // The caller's frame chosen has a last step of its own; back at the stop's, its start, then the line that called it.
            Ui.Click(FrameOf(1));
            Ui.WaitFor(() => view.QuietWords is null && debug.SelectedFrame?.Id == debug.Frames[1].Id, "the caller's frame chosen, its values under no words of the stop's own");
            Assert.Contains(spun.Said.Said.Shown, Tip(), StringComparison.Ordinal);
            Ui.Click(FrameOf(0));
            Ui.WaitFor(() => view.QuietWords is not null, "the stop's own frame chosen again, the banner back over its values");
            Stepped("Waits(13)", LineIn(Program, "static int Waits(int held)") + 2, "the method's start");
            StepBackSays(DebuggingWords.StepBackToCaller);
            window.Debugger.Breakpoints.Toggle(Program, far);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end");
            Assert.Contains("total 14 ", console.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // Runs on to the line (from zero) of Waits, its breakpoint alone, and how long before that stop Waits began.
            Words StoppedInWaits(int line)
            {
                window.Debugger.Breakpoints.Toggle(Program, line);
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => session.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == line + 1 && debug.StepBackGoes is not null,
                    $"the stop at line {line + 1}", TimeSpan.FromMinutes(2));
                TimelineResponse read = Ui.Await(window.Debugger.TimelineAsync(session), "the stop's whole timeline");
                if (line == near)
                {
                    window.Debugger.Breakpoints.Toggle(Program, line);
                }
                return Durations.Words(read.Moments.Last(m => m.Said.Format == "Waits(13)").Before(read.Stopped!.Value));
            }

            Control FrameOf(int at) => view.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is FrameRow { Frame: { } of } && of.Id == debug.Frames[at].Id);

            string Tip() => ToolTip.GetTip(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepBack)) as string ?? string.Empty;

            void StepBackSays(Words goes) => Ui.WaitFor(() => Tip().Contains(goes.Shown, StringComparison.Ordinal), () => $"Step Back's tip to say \"{goes.Shown}\", where it says {Tip()}");

            void OneLineWholeInItsTip()
            {
                TextBlock words = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == view.QuietWords);
                Assert.True(words.TextLayout.TextLines.Count == 1 && Equals(ToolTip.GetTip(words), view.QuietWords),
                    $"The banner over the values takes {words.TextLayout.TextLines.Count} lines with the tip {ToolTip.GetTip(words)}, where it takes one, whole in its tip");
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            window.Close();
        }

        void Stepped(string said, int line, string what, string action = AppActions.StepBack)
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, window.BottomPanel.Debug.SelectedFrame?.Line);
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && (now.Index, window.BottomPanel.Debug.SelectedFrame?.Line) != before,
                () => $"{action} to show {what}, where it {Ui.Said(window)}");
            Assert.True(window.Debugger.MomentShown!.Said.Format.StartsWith(said, StringComparison.Ordinal) && window.BottomPanel.Debug.SelectedFrame?.Line == line,
                $"{action} showed {window.Debugger.MomentShown.Said.Format} at line {window.BottomPanel.Debug.SelectedFrame?.Line}, where it shows {what}, {said} at line {line}");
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

    /// <summary>On each .NET this machine builds for of 9, 10 and 11, whose method tables lie apart, a recorded program gives
    /// a type parameter a pointer to memory whose first word points at zeros, as a native pointer may, and a method an
    /// "object" whose type pointer names 24 bytes of no type, which the debugger once handed the runtime as tables and died
    /// there: the session goes on, the pointer read as its number, the object said not read; a struct of a generic instantiation
    /// given as an object, whose table names its canonical one, and a dictionary keyed by strings read by their members.</summary>
    private void Recorded_values_whose_type_pointers_are_no_type_of_the_runtimes_are_not_read_and_a_boxed_generic_struct_is_on_each_net()
    {
        string[] frameworks = [.. new[] { "net9.0", TestProjects.Framework, "net11.0" }.Where(Fixtures.IsFrameworkBuilt)];
        Assert.True(frameworks.Contains(TestProjects.Framework), $"This machine builds none of {TestProjects.Framework}'s programs, which every run has");
        foreach (string framework in frameworks)
        {
            string folder = fixtures.TablesFolders[framework];
            string program = Path.Combine(PathNames.Canonical(folder), "Program.cs");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.OpenFile(program);
                window.Debugger.Breakpoints.Toggle(program, 13);
                window.ApplySettings(window.Settings with { RecordCalls = true });
                StartDebugging(window);
                DebugModel debug = window.BottomPanel.Debug;
                DebugView view = window.DebugWindow;
                WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 14,
                    $"the stop before done on {framework}, recording");
                Ui.Click(view.TimelineViews[TimelineShows.Moments]);
                Ui.WaitFor(() => debug.Moments.Any(m => m.Said.Format.StartsWith("Told(", StringComparison.Ordinal)),
                    () => $"the Timeline on {framework} to list Told's call, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
                string[] echoed = [.. debug.Moments.Where(m => m.Said.Format.StartsWith("Echo", StringComparison.Ordinal)).Select(m => m.Said.Format)];
                Assert.True(echoed.Length == 2 && System.Text.RegularExpressions.Regex.IsMatch(echoed[0], @"^Echo\(\d+\)$") && echoed[1].StartsWith("Echo() returned ", StringComparison.Ordinal),
                    $"Echo's call and return on {framework} read {string.Join(" | ", echoed)}, where a pointer given as T reads as its number");
                ShownCall(window, view, "Held(", framework);
                Assert.True(Value(window, "value") == DebuggerWords.RecordedTypeUnknown.Shown,
                    $"Held's object on {framework} reads {Value(window, "value")}, where its type pointer names no type of the runtime's");
                ShownCall(window, view, "Told(", framework);
                VariableNode box = Row(window, "value")!;
                Ui.Await(debug.Tree.Expand(box), "the boxed generic struct's members to open");
                string members = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == box).Select(r => $"{r.Name} = {r.Value}"));
                Assert.True((box.Value, box.Type, members.EndsWith("Count = 2", StringComparison.Ordinal)) == ("{Box<string>}", "Box<string>", true),
                    $"Told's boxed Box<string> on {framework} reads {box.Value} as {box.Type} with {members}, where it was given Count 2");
                ShownCall(window, view, "Stocked(", framework);
                VariableNode stock = Row(window, "value")!;
                Ui.Await(debug.Tree.Expand(stock), "the recorded dictionary's members to open");
                Assert.True(stock.Value != DebuggerWords.RecordedTypeUnknown.Shown && debug.Tree.Rows.Any(r => r.Parent == stock),
                    $"Stocked's dictionary on {framework} reads {stock.Value} with no members, where a dictionary keyed by strings once ended the debugger on .NET 9");
                Ui.Run(window, AppActions.Resume);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, $"the program on {framework} to run to its end");
                Assert.Contains("done", debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
            }
            finally
            {
                window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
                window.Close();
            }
        }
    }

    /// <summary>Shows the recorded call whose words begin <paramref name="said"/> as a past stop, as the Timeline's row chosen does.</summary>
    private static void ShownCall(MainWindow window, DebugView view, string said, string framework)
    {
        Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith(said, StringComparison.Ordinal) == true)));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith(said, StringComparison.Ordinal) == true && Row(window, "value") is not null,
            $"{said}…)'s call on {framework} shown as a past stop");
    }

    /// <summary>A recorded program in a comma culture calls Show, Also and Wide with values of every kind (records, enums and
    /// their flags, structs, tuples, boxed values, arrays, an object with nothing else to show, twenty of them): stopped in
    /// each, each argument, its type, whether it opens, and its members or elements (an enum's opening to nothing) read in
    /// Variables as in the Timeline's call, Wide's last four said not kept, its words as Variables shows them; numbers in the
    /// program's culture, a tuple's type, {Catalog} (Shop.Catalog its tip) and a frame's parameters as C# writes them.</summary>
    private void A_value_reads_the_same_in_variables_and_the_timeline()
    {
        Write("Program.cs", "System.Globalization.CultureInfo.CurrentCulture = new(\"de-DE\");\n"
            + "Show(11, new Order(7, Hue.Red | Hue.Blue, 2.5m, 'A', null, true, 3, 0.25), true, 'A', Hue.Red | Hue.Blue, DayOfWeek.Friday, 1.50m, \"a\\tb\\\"c\");\n"
            + "Also(new Outer(new Inner(3, -4), 5), (Hue)9, null, new Point(1, 2), (2, \"x\"), new Box<int>(4), 1.5, Hue.Green, [Hue.Blue, (Hue)3], new[,] { { 1, 2 }, { 3, 4 } }, new Shop.Catalog());\n"
            + "Wide(1, \"two\", [new Point(3, -4), new Point(5, 6)], [new Inner(7, 8)], (9, \"ten\"), 11.5m, 12.25, Hue.Green, true, 'N', 15L, 16, 17, 18, 19, 20, 21, 22, 23, 24);\n"
            + "Console.WriteLine(\"done\");\n"
            + "static void Show(int? count, Order order, object flag, object letter, Hue hue, DayOfWeek day, decimal price, string text)\n{\n    Console.WriteLine(count);\n}\n"
            + "static void Also(Outer outer, Hue odd, int? none, Point point, (int, string) pair, Box<int> box, object half, object boxedHue, Hue[] hues, int[,] grid, Shop.Catalog catalog)\n{\n    Console.WriteLine(odd);\n}\n"
            + "static void Wide(int one, string two, Point[] points, Inner[] inners, (int, string) pair, decimal price, double weight, Hue hue, bool flag, char letter, long big, "
            + "int? maybe, int m13, int m14, int m15, int m16, int m17, int m18, int m19, int m20)\n{\n    Console.WriteLine(one);\n}\n"
            + "[Flags] enum Hue { Red = 1, Green = 2, Blue = 4 }\nrecord Order(int Id, Hue Hue, decimal Price, char Grade, int? Rank, bool Paid, object Tag, double Weight);\n"
            + "record struct Point(int X, int Y);\nstruct Inner(int x, int y) { public int X = x; public int Y = y; }\n"
            + "struct Outer(Inner inner, int z) { public Inner In = inner; public int Z = z; }\nstruct Box<T>(T item) { public T Item = item; }\n"
            + "namespace Shop { class Catalog { public int Count = 2; } }\n");
        // The most values a recorded call keeps, its first.
        const int Kept = 16;
        string[] wide = ["one", "two", "points", "inners", "pair", "price", "weight", "hue", "flag", "letter", "big", "maybe", "m13", "m14", "m15", "m16", "m17", "m18", "m19", "m20"];
        (string Method, int Line, string[] Names)[] calls =
        [
            ("Show", 8, ["count", "order", "flag", "letter", "hue", "day", "price", "text"]),
            ("Also", 12, ["outer", "odd", "none", "point", "pair", "box", "half", "boxedHue", "hues", "grid", "catalog"]),
            ("Wide", 16, wide),
        ];
        MainWindow window = Open();
        try
        {
            foreach ((string _, int line, string[] _) in calls)
            {
                window.Debugger.Breakpoints.Toggle(Program, line - 1);
            }
            window.ApplySettings(window.Settings with { RecordCalls = true });
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebugView view = window.DebugWindow;
            List<(List<string> Read, string Words)> live = [];
            foreach ((string method, int line, string[] names) in calls)
            {
                if (live.Count > 0)
                {
                    Ui.Run(window, AppActions.Resume);
                }
                WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == line && names.All(name => Row(window, name) is not null),
                    $"the stop in {method} with its arguments, recording");
                // A call past the values a recording keeps reads its first, then says it has more.
                string[] said = [.. names.Take(Kept).Select(name => TextCuts.To(Value(window, name)!, 40)), .. names.Length > Kept ? ["…"] : (string[])[]];
                live.Add((Read(names, "live"), $"{method}({string.Join(", ", said)})"));
            }
            Assert.True(debug.Frames[0].Name.EndsWith("!Wide(int one, string two, Point[] points, Inner[] inners, (int, string) pair, decimal price, double weight, Hue hue, bool flag, "
                + "char letter, long big, int? maybe, int m13, int m14, int m15, int m16, int m17, int m18, int m19, int m20) in top-level statements", StringComparison.Ordinal),
                $"Wide's frame reads {debug.Frames[0].Name}, where its parameters' types read as C# writes them");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            foreach (((string method, int _, string[] names), (List<string> shown, string words)) in calls.Zip(live))
            {
                Ui.WaitFor(() => debug.Moments.Any(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal)),
                    () => $"the Timeline to list {method}'s call, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
                Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal) == true)));
                Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal) == true && names.All(name => Row(window, name) is not null),
                    () => $"{method}'s call shown as a past stop with its arguments, where it shows {window.Debugger.MomentShown?.Said.Format ?? "no moment"} with "
                        + string.Join(", ", debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}")));
                List<string> recorded = Read(names, "recorded");
                // A value past those a call keeps is said not kept, as its parameter's type.
                List<string> expected = [.. shown.Select(line => wide[Kept..].FirstOrDefault(name => method == "Wide" && line.StartsWith($"{name} = ", StringComparison.Ordinal)) is { } left
                    ? $"{left} = {DebuggerWords.RecordedNotCopied.English} as int" : line)];
                string[] differing = [.. expected.Zip(recorded).Where(pair => pair.First != pair.Second).Select(pair => $"{pair.First}, where the Timeline reads {pair.Second}")];
                Assert.True(differing.Length == 0 && shown.Count == recorded.Count,
                    $"{method}'s arguments read otherwise in Variables and in the Timeline's call: {string.Join("; ", differing)}"
                    + (shown.Count == recorded.Count ? string.Empty : $"; Variables lists {string.Join(", ", shown)} where the Timeline lists {string.Join(", ", recorded)}"));
                string said = window.Debugger.MomentShown!.Said.Format;
                Assert.True(said == words, $"{method}'s call reads {said} in the Timeline, where its values read {words} in Variables");
            }
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program debugged recording to end");
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }

        // Each argument as its row reads, a struct's members below it, a struct among them opened too.
        List<string> Read(string[] names, string where)
        {
            List<string> read = [];
            foreach (string name in names)
            {
                VariableNode row = Row(window, name)!;
                read.Add($"{name} = {row.Value} as {row.Type}{Opens(row)}");
                if (name is "outer" or "point" or "box" or "hues" or "points" or "inners" or "grid")
                {
                    Opened(row, name, where, read);
                }
                // A tuple's type, a record's numbers in the program's culture, an object's type alone, as a person reads them.
                Assert.True(name != "pair" || row.TypeLabel == "{(int, string)} ", $"A tuple's type reads {row.TypeLabel} where it reads {where}, where C# writes (int, string)");
                Assert.True(name != "catalog" || (row.TypeLabel, row.Shown, row.Lines) == ("", "{Catalog}", "Shop.Catalog"),
                    $"An object with nothing else to show reads {row.TypeLabel}{row.Shown} (its tip {row.Lines}) where it reads {where}, where C# writes {{Catalog}}, its full name Shop.Catalog its tip's");
                Assert.True(name != "order" || row.Value.Contains("Price = 2,5, ", StringComparison.Ordinal) && row.Value.Contains("Weight = 0,25 }", StringComparison.Ordinal),
                    $"The record reads {row.Value} where it reads {where}, where the program writes its numbers in its comma culture, Price = 2,5 and Weight = 0,25");
            }
            return read;
        }

        void Opened(VariableNode row, string path, string where, List<string> read)
        {
            Ui.Await(window.BottomPanel.Debug.Tree.Expand(row), $"{path}'s members to open where it reads {where}");
            foreach (VariableNode member in window.BottomPanel.Debug.Tree.Rows.Where(r => r.Parent == row).ToList())
            {
                read.Add($"{path}.{member.Name} = {member.Value} as {member.Type}{Opens(member)}");
                // A struct held in a struct, a struct array's first element, and each row of a two-dimensional array.
                if (member.Reference != 0 && (member.Name == "In" || member.Name == "[0]" && path is "points" or "inners" || path == "grid"))
                {
                    Opened(member, $"{path}.{member.Name}", where, read);
                }
            }
        }

        // Whether a row opens, as a person sees by its chevron.
        static string Opens(VariableNode row) => row.Reference != 0 ? ", opening" : string.Empty;
    }

    /// <summary>A stop after thousands of recorded calls: its Timeline reads only its newest moments, an earlier row standing
    /// for the rest, which choosing reads and walks into, and says how many calls Tick left out past the 2,000 a second each
    /// method records, Tick's next call, two seconds on, recorded again; and a step back there allocates on the window's
    /// thread what one after three calls does, the rows kept and the choice moved, every moment listed or one method's calls
    /// with their overview and a column plotted.</summary>
    private void A_long_recordings_timeline_reads_what_it_shows_and_a_step_back_costs_what_a_short_ones_does(MainWindow window)
    {
        string file = SelectCase(window, "long-recording", "LongRecording.cs");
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
        Ui.Await(debug.Tree.Expand(seen), "seen's items to open");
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
            .Select(i => ((Panel)i.Content!).Children.OfType<TextBlock>().ElementAt(1).Text));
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
    /// method begins, with its arguments, never listing the call before's while a slow watch holds its own back; at a
    /// constructor's and at an overload's taking ref string?, it stops in that constructor and that overload alone, never the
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
                    Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
                    Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Value == "0"), "the slow watch read at the first call's stop");
                    editor.Focus();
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
            RemoveWatches(window, "Slowly.Value()");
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
            RemoveWatches(window, "Slowly.Value()");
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

    /// <summary>Step Over from a floated Debug window, dragging the execution arrow past a loop, Smart Step Into
    /// offering a line's calls (under its framework's symbols, and in a file nested past what the parser reads), a
    /// step over a call listing what it returned and an exception stop naming the exception at its line, and a step's
    /// stop leaving the view still while its line is in view.</summary>
    [AvaloniaFact]
    public async Task Stepping_goes_where_it_is_asked_over_a_call_into_the_call_chosen_and_past_a_loop()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("dragging the execution arrow past the loop goes on from there and skips it", () => Dragging_the_execution_arrow_past_the_loop_goes_on_from_there_and_skips_it(window));
            ResetWindow(window);
            Flow.Step("step Over pressed in the Debug window floated off steps the program and its evaluate box keeps its keys", () => Step_Over_pressed_in_the_Debug_window_floated_off_steps_the_program_and_its_evaluate_box_keeps_its_keys(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("smart step into offers the calls of a line under its framework's symbols", () => Smart_step_into_offers_the_calls_of_a_line_under_its_frameworks_symbols(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an exception card's message of hundreds of lines shows its first lines within the editor and the card goes with its tab and closes", () => An_exception_cards_message_of_hundreds_of_lines_shows_its_first_lines_within_the_editor_and_the_card_goes_with_its_tab_and_closes(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a step to a line in view leaves the view still and a step off it brings its line into view", () => A_step_to_a_line_in_view_leaves_the_view_still_and_a_step_off_it_brings_its_line_into_view(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerTests>("smart step into in a file nested past what the parser reads steps into the first call and a watch as deep is refused", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.Smart_step_into_in_a_file_nested_past_what_the_parser_reads_steps_into_the_first_call_and_a_watch_as_deep_is_refused();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerTests>("a step over a call lists what it returned smart step into steps into the call chosen and an exception stop names the exception at its line", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.A_step_over_a_call_lists_what_it_returned_smart_step_into_steps_into_the_call_chosen_and_an_exception_stop_names_the_exception_at_its_line();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    /// <summary>An expression evaluated at a stop runs once; a value set in Variables, under a range, on a hidden base
    /// field, a struct held through an interface, a nullable struct's member or what a pointer points at is the one the
    /// program goes on with; a hash set's element greyed; watches evaluate; a string of megabytes never holds the
    /// window; a value from the stop before a step opens to an error, never another value's members.</summary>
    [AvaloniaFact]
    public async Task A_value_set_or_evaluated_at_a_stop_is_the_one_the_program_goes_on_with()
    {
        await Flow.StepApartLivedAsync<DebuggerTests>("an expression evaluated at a stop runs once with the stop and a value set in variables is the one the program goes on with", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.An_expression_evaluated_at_a_stop_runs_once_with_the_stop_and_a_value_set_in_variables_is_the_one_the_program_goes_on_with();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("a value set on an element listed under a range is the one the program goes on with", () => A_value_set_on_an_element_listed_under_a_range_is_the_one_the_program_goes_on_with(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value set on a hidden base field changes that field and not the one hiding it", () => A_value_set_on_a_hidden_base_field_changes_that_field_and_not_the_one_hiding_it(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value set on an interface property of a struct held through the interface changes the held struct", () => A_value_set_on_an_interface_property_of_a_struct_held_through_the_interface_changes_the_held_struct(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a hashset element a dictionary entry's value and an explicit interface member added to watches evaluate", () => A_hashset_element_a_dictionary_entrys_value_and_an_explicit_interface_member_added_to_watches_evaluate(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a hashset element's set value is greyed saying why and a nullable struct's member is watched and set", () => A_hashset_elements_set_value_is_greyed_saying_why_and_a_nullable_structs_member_is_watched_and_set(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a pointer's memory is readable by pointer or address and a value set through it is the one the program goes on with", () => A_value_set_on_what_a_pointer_points_at_is_the_one_the_program_goes_on_with(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a string of megabytes shows its start in variables and a hover without holding the window", () => A_string_of_megabytes_shows_its_start_in_variables_and_a_hover_without_holding_the_window(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value from the stop before a step opens to an error never to another value's members", () => A_value_from_the_stop_before_a_step_opens_to_an_error_never_to_another_values_members(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an object marked at one stop is known by its label at the next and in any expression until unmarked", () => An_object_marked_at_one_stop_is_known_by_its_label_at_the_next_and_in_any_expression_until_unmarked(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerTests>("a value pinned to a line reads again at each stop goes with its line and the folder keeps it", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.A_value_pinned_to_a_line_reads_again_at_each_stop_goes_with_its_line_and_the_folder_keeps_it();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    /// <summary>Mark Object on a parameter's row marks the list it holds as $1, which Variables lists above the frame's values
    /// and the row shows beside its value; at the next stop, the parameter another list, its row shows no mark while $1 still
    /// reads the first list, and an expression of $1 reads it; Unmark Object, on Toggle Bookmark's keys there, takes it away.</summary>
    private void An_object_marked_at_one_stop_is_known_by_its_label_at_the_next_and_in_any_expression_until_unmarked(MainWindow window)
    {
        string file = SelectCase(window, "marked-object", "MarkedObject.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "return items.Count;"), 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "items") is not null, "the first call's stop");
        VariablesList variables = window.DebugWindow.VariablesList;
        variables.SelectedItem = Row(window, "items");
        Ui.ChooseFromMenu(variables, ActionTitles.MarkObject.English);
        Ui.WaitFor(() => Row(window, "$1") is { Value: "Count = 2" } && Row(window, "items")?.Mark == "$1",
            () => $"$1 listed with the first list and the parameter's row marked, not {string.Join(" | ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value} {r.Mark}"))} ({Ui.Said(window)})");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "items") == "Count = 1", "the second call's stop");
        Assert.True(Row(window, "items")?.Mark is null && Row(window, "$1") is { Value: "Count = 2", Mark: "$1" },
            $"At the second call the rows were {string.Join(" | ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value} {r.Mark}"))}, where items, the second list, is unmarked and $1 the first");
        DebugSession session = window.Debugger.Session!;
        EvaluateResponse counted = Ui.Await(session.EvaluateAsync("$1.Count + items.Count", (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), "$1 in an expression");
        Assert.Equal("3", counted.Result);

        // Toggle Bookmark's keys in Variables, as its menu's item shows them, unmark the row chosen.
        Ui.Click(Ui.Row(variables, Row(window, "$1")!));
        Assert.Equal(ActionTitles.UnmarkObject("$1").English, window.Actions[AppActions.MarkObject]!.TitleWhere(window.Actions.Context()).English);
        Ui.Press(window, AppActions.Keymap().ShortcutsFor(AppActions.KeysIn(AppActions.MarkObject)).First().Notation());
        Ui.WaitFor(() => Row(window, "$1") is null, "$1 gone once unmarked");
        Assert.Empty(session.Marks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Pin to Line keeps the expression at the caret after its line, alone while nothing is debugged; at each stop
    /// it is read again, its card saying it whole, and once the program has gone it shows the expression alone, never the
    /// value read before; Variables' row of it unpins and pins it again; it goes with its line as one is added above, the
    /// folder keeps it, and the action, then titled Unpin from Line, takes it away.</summary>
    private void A_value_pinned_to_a_line_reads_again_at_each_stop_goes_with_its_line_and_the_folder_keeps_it()
    {
        string settings = TestFolders.Create("settings-");
        try
        {
            MainWindow first = Keeping(settings);
            CodeEditor editor = first.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(3, 6));
            Assert.Equal(ActionTitles.PinToLine.English, first.Actions[AppActions.PinToLine]!.TitleWhere(first.Actions.Context()).English);
            Assert.True(first.Perform(AppActions.PinToLine), $"Pin to Line did not run: {Ui.Said(first)}");
            Assert.Equal([(3, "total")], Pinned(first));
            Ui.Run(first, AppActions.ToggleBreakpoint);

            StartDebugging(first);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the pin read at the first stop");
            // A read that fails says what went wrong where its value goes, as every value beside the code is said, its chip in the error colour.
            string program = first.EditorArea.Active!.Path;
            first.Debugger.Breakpoints.Pins.Pin(program, 2, "missing");
            WaitDebugging(first, () => first.EditorArea.Active!.PinnedValues.Any(p => p.Line == 2 && p.Text.English.StartsWith("missing: ", StringComparison.Ordinal)),
                "the pin of a name the stop has not to be read, and fail");
            LineAnnotation failed = first.EditorArea.Active!.PinnedValues.Single(p => p.Line == 2);
            Assert.True(failed.Look == LineAnnotationLook.ErrorChip && first.EditorArea.Active!.PinnedValues.Single(p => p.Line == 3).Look == LineAnnotationLook.Chip,
                $"The failed pin reads \"{failed.Text.English}\" on a {failed.Look}, where its chip is told apart from a value read by the error colour alone");
            first.Debugger.Breakpoints.Pins.Toggle(program, 2, "missing");
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the failed pin taken away");
            Rect chip = editor.AnnotationBox(3, "total: 0") ?? throw new Xunit.Sdk.XunitException("The pin's chip was not drawn after line 4");
            Ui.Hover(editor, chip.Center);
            Ui.WaitFor(() => first.Assist.HoverText?.Contains("Pinned to this line", StringComparison.Ordinal) == true, () => $"the pin's card, not \"{first.Assist.HoverText}\"");
            Assert.StartsWith("total: 0", first.Assist.HoverText, StringComparison.Ordinal);
            // Variables' row of the expression pinned to the stop's line unpins it, then pins it again.
            first.DebugWindow.VariablesList.SelectedItem = first.BottomPanel.Debug.Tree.Rows.First(r => r.Name == "total");
            Ui.ChooseFromMenu(first.DebugWindow.VariablesList, ActionTitles.UnpinFromLine.English);
            Assert.Empty(first.Debugger.Breakpoints.Pins.All);
            Ui.ChooseFromMenu(first.DebugWindow.VariablesList, ActionTitles.PinToLine.English);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the pin Variables put back");
            Ui.Run(first, AppActions.Resume);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 1")], "the pin read again at the second stop");
            Ui.Run(first, AppActions.Stop);
            Ui.WaitFor(() => !first.Debugger.IsDebugging, "the session to end");
            Ui.WaitFor(() => Pinned(first) is [(3, "total")], () => $"the pin without the value read before, not {string.Join(" | ", Pinned(first))}");

            editor.GoTo(new TextPosition(0, 0));
            editor.Focus();
            Ui.Press(first, "Enter");
            Assert.Equal([(4, "total")], Pinned(first));
            Assert.Equal(4, Assert.Single(first.Debugger.Breakpoints.Pins.All).Line);
            Ui.Run(first, EditorActions.Undo);
            Assert.Equal([(3, "total")], Pinned(first));
            first.Close();

            MainWindow second = Keeping(settings);
            Ui.WaitFor(() => Pinned(second) is [(3, "total")], () => $"the pin the folder kept, not {string.Join(" | ", Pinned(second))}");
            // A pin whose expression its line doesn't spell is listed, gone to and taken away by its line's menu.
            PinnedValues pins = second.Debugger.Breakpoints.Pins;
            pins.Pin(program, 3, "total + 1");
            Assert.True(second.Perform(AppActions.GoToPin), $"Go to Pinned Value did not run: {Ui.Said(second)}");
            Passenger.App.Vcs.ChoicePopup listed = Assert.IsType<Passenger.App.Vcs.ChoicePopup>(second.Popup);
            Assert.Equal(["total", "total + 1"], listed.Rows.Select(c => c.Label.English));
            Ui.Press(second, "DOWN");
            Ui.Press(second, "ENTER");
            Ui.WaitFor(() => second.EditorArea.CodeEditor.CaretPosition.Line == 3, () => $"the pin's line gone to, not {second.EditorArea.CodeEditor.CaretPosition}");
            Ui.ChooseFromEditorMenu(second, DebuggingWords.UnpinNamed("total + 1").English);
            Assert.Equal([(3, "total")], Pinned(second));
            pins.Pin(program, 0, "missing");
            Assert.True(second.Perform(AppActions.UnpinAll), $"Unpin All Values did not run: {Ui.Said(second)}");
            Assert.Empty(pins.All);
            Assert.Equal(nameof(Refusals.NothingPinned), second.Actions.WhyNot(AppActions.GoToPin, second.Actions.Context())?.Key);
            CommandHistory.Command unpinned = second.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException("Unpin All Values left Undo no command");
            foreach ((bool redo, int left) in ((bool, int)[])[(false, 2), (true, 0), (false, 2)])
            {
                Assert.Null(Ui.Await(second.EditorArea.Commands.PutAsync(unpinned, redo, put => put()), redo ? "Redo" : "Undo").Why?.English);
                Assert.Equal(left, pins.All.Count);
            }
            pins.Toggle(program, 0, "missing");
            second.EditorArea.CodeEditor.GoTo(new TextPosition(3, 6));
            Assert.Equal(ActionTitles.UnpinFromLine.English, second.Actions[AppActions.PinToLine]!.TitleWhere(second.Actions.Context()).English);
            Assert.True(second.Perform(AppActions.PinToLine), $"Unpin from Line did not run: {Ui.Said(second)}");
            Assert.Empty(second.Debugger.Breakpoints.Pins.All);
            Assert.Empty(Pinned(second));
            second.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }

        static List<(int Line, string Text)> Pinned(MainWindow window) => [.. window.EditorArea.Active!.PinnedValues.Select(p => (p.Line, p.Text.English))];
    }

    /// <summary>A watch waiting on a lock another thread holds runs again with every thread let go; an evaluation that
    /// could not be stopped leaves the program paused and a step goes on once it returns; Continue pressed while a
    /// stop's values are read shows the program running at once; a program stopped at once finds the hook's thread
    /// waiting in its read.</summary>
    [AvaloniaFact]
    public void An_evaluation_that_waits_or_cannot_be_stopped_never_holds_the_window_or_loses_the_program()
    {
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("a watch waiting on a lock another thread holds runs again with every thread let go from its link", () => A_watch_waiting_on_a_lock_another_thread_holds_runs_again_with_every_thread_let_go_from_its_link(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an evaluation that could not be stopped leaves the program paused and a step goes on once it returns", () => An_evaluation_that_could_not_be_stopped_leaves_the_program_paused_and_a_step_goes_on_once_it_returns(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("continue pressed while a stop's values are read shows the program running at once and sets it going", () => Continue_pressed_while_a_stops_values_are_read_shows_the_program_running_at_once_and_sets_it_going(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a program stopped at once finds the hook's thread waiting in its read with no thread of its beside it", () => A_program_stopped_at_once_finds_the_hooks_thread_waiting_in_its_read_with_no_thread_of_its_beside_it(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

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
        await Flow.StepApartLivedAsync<DebuggerTests>("debugged in the terminal a program stops on Main's first line reads what is typed there and stop ends it and what it started", () => new DebuggerTests(fixtures, folders), t =>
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
        await Flow.StepApartLivedAsync<DebuggerTests>("a debugger that dies with an exception leaves the window up with its words in the console and the log", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.A_debugger_that_dies_with_an_exception_leaves_the_window_up_with_its_words_in_the_console_and_the_log();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerTests>("a debugger killed while its program is paused takes the program with it", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.A_debugger_killed_while_its_program_is_paused_takes_the_program_with_it();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerTests>("closing the window while debugging leaves no program debugger or language server running", () => new DebuggerTests(fixtures, folders), t =>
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
        await Flow.StepApartLivedAsync<DebuggerTests>("attach to process lists dotnet programs alone", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.Attach_to_process_lists_dotnet_programs_alone();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerTests>("attach to process stops a program started outside passenger at a breakpoint it then reaches and detach leaves it running to its end", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.Attach_to_process_stops_a_program_started_outside_passenger_at_a_breakpoint_it_then_reaches_and_detach_leaves_it_running_to_its_end();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerTests>("closing the window while attached lets go of the program which runs on", () => new DebuggerTests(fixtures, folders), t =>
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
        await Flow.StepApartLivedAsync<DebuggerTests>("a configuration is run debugged and profiled with the same arguments variable and working folder and one loading a profiler of its own records nothing saying why", () => new DebuggerTests(fixtures, folders), t =>
        {
            t.A_configuration_is_run_debugged_and_profiled_with_the_same_arguments_variable_and_working_folder();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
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

    /// <summary>Holds the Debugger tab with nothing debugged to saying so once, across its panes, offering Debug: no second
    /// empty state, Timeline, thread drop-down or greyed Evaluate field round it.</summary>
    private static void SaysNothingDebuggedOnce(MainWindow window, string when)
    {
        Passenger.App.ToolWindows.DebugView view = window.DebugWindow;
        bool Shown(Control control) => control.GetSelfAndVisualAncestors().TakeWhile(a => a != view).All(a => a.IsVisible);
        EmptyState[] Said() => [.. view.GetVisualDescendants().OfType<EmptyState>().Where(Shown)];
        string[] Round() => [.. view.GetVisualDescendants().OfType<Control>().Where(c => c is ComboBox or TextBox && Shown(c)).Select(c => c.GetType().Name)];
        Ui.WaitFor(() => Said() is [{ } once] && once.Text == Refusals.NothingDebugged.Shown && once.Offered?.StartsWith("Debug", StringComparison.Ordinal) == true
            && Round().Length == 0 && !view.ShowsTimeline,
            () => $"the Debug window {when} to say once that nothing is debugged, offering Debug, where it says {string.Join(" and ", Said().Select(s => $"\"{s.Text}\" offering {s.Offered ?? "nothing"}"))}"
                + $" with {(Round() is { Length: > 0 } round ? string.Join(", ", round) : "nothing")} round it{(view.ShowsTimeline ? " and its Timeline beside" : "")}");
    }

    /// <summary>The Debug window floated off into a window of its own still answers the IDE's keys pressed there: Step
    /// Over with its Variables clicked steps the program, Find Action opens over it, its evaluate box keeps what is
    /// typed and deleted there, Enter evaluating it, and Stop ends the session.</summary>
    private static void Step_Over_pressed_in_the_Debug_window_floated_off_steps_the_program_and_its_evaluate_box_keeps_its_keys(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the program to stop at the breakpoint");
        Ui.WaitFor(() => Value(window, "i") == "1", "the locals at the first stop");

        Passenger.App.Docking.DockHost dock = window.DockHost;
        dock.SetMode(dock[ToolWindowIds.Debug], Passenger.App.Docking.ToolMode.Floating);
        Ui.Settle();
        Window floating = Assert.Single(window.OwnedWindows);
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.Contains(window.DebugWindow, floating.GetVisualDescendants());
        ListBox variables = window.DebugWindow.VariablesList;
        Point row = variables.TranslatePoint(new Point(variables.Bounds.Width / 2, 12), floating)!.Value;
        floating.MouseDown(row, MouseButton.Left);
        floating.MouseUp(row, MouseButton.Left);
        Ui.Settle();
        Assert.True(variables.IsKeyboardFocusWithin, "A click on the floating Debug window's Variables left the keys elsewhere");

        ActionContext stopped = window.Actions.Context();
        Ui.Run(floating, AppActions.FindAction);
        Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        Assert.True(floating.GetVisualDescendants().Contains(popup), "Find Action, pressed in the floating Debug window, opened over the main window");
        // Typed, what can run at the stop is listed before what is greyed.
        popup.Query = "step";
        Ui.Settle();
        bool[] runs = [.. popup.Rows.Select(action => action.CanRun(stopped))];
        Assert.True(runs.Contains(true) && runs.Contains(false) && runs.SkipWhile(can => can).All(can => !can),
            $"Find Action lists for \"step\" {string.Join(", ", popup.Rows.Select(a => $"{a.Title}{(a.CanRun(stopped) ? "" : " (greyed)")}"))}, where what can run comes before what is greyed");
        popup.Query = string.Empty;
        Ui.Settle();
        Ui.Press(floating, "ESCAPE");
        Assert.False(window.IsPopupOpen);
        Assert.True(variables.IsKeyboardFocusWithin, "Find Action, closed, left the floating Debug window's keys away from its Variables");

        Ui.Run(floating, AppActions.StepOver);
        WaitDebugging(window, () => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line != 3),
            "Step Over, pressed in the floating Debug window, to step the program");
        Ui.WaitFor(() => Value(window, "total") == "1", "the values after the step");

        Ui.Run(floating, AppActions.Evaluate);
        TextBox evaluate = window.DebugWindow.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsKeyboardFocusWithin);
        floating.KeyTextInput("total + 100");
        Ui.Press(floating, "BACK_SPACE");
        Assert.Equal("total + 10", evaluate.Text);
        Ui.Press(floating, "ENTER");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "total + 10" && r.Value == "11"), "the expression typed in the floating Debug window evaluated");

        Ui.Run(floating, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "Stop, pressed in the floating Debug window, to end the session");
    }

    /// <summary>A stop shows its line without moving the view while the line stands in it, clear of its edges; a stop
    /// on a line out of view scrolls it in.</summary>
    private void A_step_to_a_line_in_view_leaves_the_view_still_and_a_step_off_it_brings_its_line_into_view(MainWindow window)
    {
        const int First = 50;
        const int Far = 200;
        SelectCase(window, "scroll-view", "ScrollView.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(First, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        StoppedAt(First);

        // The stop's line put lower than a stop off screen puts it, in view.
        editor.ScrollTo(new Vector(0, (First - 3) * editor.LineHeight));
        Ui.Settle();
        Vector still = editor.ScrollOffset;
        foreach (int line in (int[])[First + 1, First + 2, First + 3])
        {
            Ui.Run(window, AppActions.StepOver);
            StoppedAt(line);
            Assert.True(editor.ScrollOffset == still, $"A step to line {line + 1}, in view, scrolled the view from {still} to {editor.ScrollOffset}");
        }
        Ui.Run(window, AppActions.StepOver);
        StoppedAt(Far);
        double at = editor.PointOf(editor.Document.Snapshot.GetLineStart(Far)).Y;
        Assert.True(at >= 0 && at + editor.LineHeight <= editor.Bounds.Height, $"A step to line {Far + 1}, out of view, left it at {at} in a view {editor.Bounds.Height} high");

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        void StoppedAt(int line)
        {
            WaitDebugging(window, () => editor.LineMarks.Contains(new LineMark(line, LineMarkKind.ExecutionPoint)) && editor.CaretPosition.Line == line, $"the stop at line {line + 1}");
            Ui.Settle();
        }
    }

    private static void Dragging_the_execution_arrow_past_the_loop_goes_on_from_there_and_skips_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop in the loop");

        // From the arrow beside line 4 to line 6, the Console.WriteLine after the loop.
        Point from = Arrow(window, editor, 3);
        Point to = Arrow(window, editor, 5);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(5, LineMarkKind.ExecutionPoint)), "the arrow to stand at the line after the loop");
        Assert.Contains(new LineMark(3, LineMarkKind.BreakpointBound), editor.LineMarks);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("total 0", StringComparison.Ordinal), "the loop skipped");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program's end");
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

    private void A_line_typed_above_a_bound_breakpoint_while_paused_leaves_it_stopping_at_its_statement()
    {
        MainWindow window = Open(hotReload: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the first stop");
        DebugModel debug = window.BottomPanel.Debug;
        DebugView view = window.DebugWindow;
        ListBox frames = view.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.Items.OfType<TimelineRow>().LastOrDefault() is { Place: TimelinePlace.Live } live && Drawn(view.MomentsList, live).Contains("Program.cs:4", StringComparison.Ordinal),
            "the Timeline's live stop at the breakpoint's line");

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineAnnotation(2, "i: 1", LineAnnotationLook.Muted), editor.LineAnnotations);
        // Every row naming the stop and the stack copied name the line its code is on now, a line below its build's.
        Ui.WaitFor(() => Drawn(frames, debug.FrameRows[0]).Contains("Program.cs:5", StringComparison.Ordinal)
            && Drawn(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().Last()).Contains("Program.cs:5", StringComparison.Ordinal),
            () => $"the stop's frame and the Timeline's live stop to name line 5, where they read {Drawn(frames, debug.FrameRows[0])} and {Drawn(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().Last())}");
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Split('\n')[0] is { } top && top.StartsWith($"{debug.Frames[0].Name} in ", StringComparison.Ordinal) && top.EndsWith("Program.cs:5", StringComparison.Ordinal),
            () => $"the stack copied to name the stop's frame in Program.cs at line 5, where it reads {Ui.Clipboard(window)}");

        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(0, LineMarkKind.BreakpointInvalid)), "the new line's breakpoint refused");
        Assert.Contains("written after the program being debugged was built", window.Debugger.Breakpoints.In(Program)[0].Message?.English, StringComparison.Ordinal);

        // Hot Reload applied the moved lines as it went on, so the debugger names the line as it now is.
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint), "the next stop");
        Ui.WaitFor(() => Value(window, "i") == "2", "the loop's next turn at the breakpoint's statement, not the line after it");
        Assert.Equal(5, window.BottomPanel.Debug.Frames[0].Line);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        // i changed since the stop before, so its value after its line is drawn as changed.
        Assert.Contains(new LineAnnotation(2, "i: 2", LineAnnotationLook.Changed), editor.LineAnnotations);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>A key in a file of the program being debugged carries the build's lines through it by what it changed:
    /// an Enter near the top of a file of 20,000 lines allocates on the UI thread about what one in a short file does,
    /// each with a breakpoint below; the breakpoint goes down with its code, and the program, let go, stops there,
    /// shown at its line now.</summary>
    private void A_key_near_the_top_of_a_long_debugged_file_costs_what_it_does_in_a_short_one_and_its_breakpoint_and_stop_go_with_their_code()
    {
        Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += i;\n}\nConsole.WriteLine($\"total {total} {Long.Last()} {Short.Last()}\");\n");
        Write("Long.cs", "static class Long\n{\n" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"    public const int Value{i} = {i};\n"))
            + "\n    public static int Last()\n    {\n        return Value0;\n    }\n}\n");
        Write("Short.cs", "static class Short\n{\n    public const int One = 1;\n\n    public static int Last()\n    {\n        return One;\n    }\n}\n");
        string longFile = Path.Combine(PathNames.Canonical(Folder), "Long.cs");
        string shortFile = Path.Combine(PathNames.Canonical(Folder), "Short.cs");
        MainWindow window = Open();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the stop in the loop");
        int longReturn = Breakpoint(longFile, "return Value0;");
        int shortReturn = Breakpoint(shortFile, "return One;");
        Ui.Settle();

        const int Keys = 5;
        long inShort = Enters(shortFile);
        long inLong = Enters(longFile);
        TestContext.Current.TestOutputHelper?.WriteLine($"An Enter in the short file allocated {inShort / 1024} KB on the UI thread, near the top of 20,000 lines {inLong / 1024} KB");
        Assert.True(inLong <= inShort + (32 * 1024),
            $"An Enter near the top of a debugged file of 20,000 lines allocated {inLong / 1024} KB on the UI thread, against {inShort / 1024} KB in a short one: the build's lines were carried through it one by one");
        Assert.Equal(longReturn + Keys, Assert.Single(window.Debugger.Breakpoints.In(longFile)).Line);
        Assert.Equal(shortReturn + Keys, Assert.Single(window.Debugger.Breakpoints.In(shortFile)).Line);

        window.OpenFile(Program);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.EditorArea.Active?.Path == longFile
            && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(longReturn + Keys, LineMarkKind.ExecutionPoint)), "the stop at Long's return, where its line is now");
        Assert.Contains(new LineMark(longReturn + Keys, LineMarkKind.BreakpointBound), window.EditorArea.CodeEditor.LineMarks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();

        // A breakpoint on a statement of a file, bound: its line.
        int Breakpoint(string file, string statement)
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            int line = editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf(statement, StringComparison.Ordinal));
            editor.GoTo(new TextPosition(line, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(line, LineMarkKind.BreakpointBound)), $"the breakpoint at {Path.GetFileName(file)}'s {statement} bound");
            return line;
        }

        // The least an Enter at the top of a file allocated on the UI thread, of a few.
        long Enters(string file)
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor shown = window.EditorArea.CodeEditor;
            shown.GoTo(new TextPosition(0, 0));
            shown.Focus();
            Ui.Settle();
            long least = long.MaxValue;
            for (int i = 0; i < Keys; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Ui.Settle();
            }
            return least;
        }
    }

    /// <summary>Roslyn's compiler ends a line at each break in the comment that the editor does not, so the PDB's lines run four
    /// ahead of the editor's below it: a breakpoint stops at its own line, the arrow, the frame's row and an agent's place say
    /// it, a line typed above while paused moves them with their code, and Run to Cursor and Set Next Statement go to the
    /// lines asked.</summary>
    private void Below_line_breaks_only_the_compiler_counts_a_breakpoint_its_stop_run_to_cursor_and_set_next_statement_keep_to_the_editors_lines()
    {
        Write("Program.cs", $"int total = 0;\n/* Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd */\nfor (int i = 1; i <= 3; i++)\n{{\n    total += i;\n}}\n"
            + "total *= 2;\nConsole.WriteLine($\"total {total}\");\n");
        MainWindow window = Open(hotReload: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(4, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop at the breakpoint on total += i");
        Assert.Equal("0", Value(window, "total"));
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.WaitFor(() => editor.LineAnnotations.Contains(new LineAnnotation(4, "total: 0 → 1", LineAnnotationLook.Muted)),
            () => $"total now and the value its line gives it after the stop's line, where it shows {string.Join(", ", editor.LineAnnotations.Where(a => a.Line == 4).Select(a => a.Text.English))}");
        // The debugger names the compiler's line 9; the frame's row, and the stack copied from it, the editor's 5.
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.Equal(9, view.Frames[0].Line);
        ListBox frames = window.DebugWindow.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, view.FrameRows));
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Contains("Program (top-level statements)", StringComparison.Ordinal) == true, "the stack on the clipboard");
        Assert.Contains("Program.cs:5", Ui.Clipboard(window), StringComparison.Ordinal);
        Passenger.App.Mcp.DebugSnapshot told = (Passenger.App.Mcp.DebugSnapshot)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "the stop as an agent is told it");
        Assert.StartsWith("Program.cs:5:", told.Location, StringComparison.Ordinal);
        Assert.EndsWith("at Program.cs:5", told.Frames[0], StringComparison.Ordinal);

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        Assert.Contains(new LineMark(5, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(5, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "i") == "2", "the loop's next turn at the breakpoint's statement");
        Assert.Equal(10, view.Frames[0].Line);
        Assert.Contains(new LineMark(5, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineMark(5, LineMarkKind.BreakpointBound), editor.LineMarks);

        editor.GoTo(new TextPosition(5, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(7, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => Value(window, "total") == "6" && editor.LineMarks.Contains(new LineMark(7, LineMarkKind.ExecutionPoint)), "Run to Cursor's stop at total *= 2");

        editor.GoTo(new TextPosition(8, 0));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(8, LineMarkKind.ExecutionPoint)), "the arrow at the WriteLine Set Next Statement chose");
        // The status bar says what moved the stop in the window's words, never the protocol's "goto".
        Ui.WaitFor(() => window.Status?.Contains($"paused ({DebuggingWords.StopReason(StopReasons.Goto).Shown})", StringComparison.Ordinal) == true,
            () => $"the status bar to say Set Next Statement moved the stop, where it says {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => view.Console.Document.Snapshot.ToString().Contains("total 6", StringComparison.Ordinal), "the program to print the total it had, not doubled");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program's end");
        window.Close();
    }

    /// <summary>A line holding a lambda after its statement begins is the statement's: a breakpoint on a query never read
    /// stops there, Run to Cursor onto a count with a lambda stops at the count rather than in the lambda, and Set Next
    /// Statement goes back to one, the program then counting again and stopping at the breakpoint again.</summary>
    private void A_breakpoint_run_to_cursor_and_set_next_statement_on_a_line_holding_a_lambda_act_on_its_statement()
    {
        Write("Program.cs", "int[] items = [1, 2, 3, 4, 5];\nint count = items.Count(i => i > 2);\nIEnumerable<int> big = items.Where(i => i > 3);\n"
            + "Console.WriteLine($\"count {count}\");\ncount = items.Count(i => i > 4);\nConsole.WriteLine($\"then {count}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "count") == "3", "the stop at the query never read");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);

        editor.GoTo(new TextPosition(4, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 }, "Run to Cursor's stop at the second count");
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Null(Value(window, "i"));
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);

        editor.GoTo(new TextPosition(1, 0));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(1, LineMarkKind.ExecutionPoint)), "the arrow at the first count, where Set Next Statement went back");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 4 }, "the breakpoint's stop at the query again");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end without stopping in a lambda");
        Assert.Contains("count 3\nthen 1\n", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>F9 with the caret in a lambda written on its statement's line sets the lambda's own breakpoint beside the
    /// gutter's for the line, the lambda tinted, both carried down by a line typed above and named in the Breakpoints window,
    /// the lambda's by its column; the gutter's menu offers the line and the lambda and takes either away or sets it again.
    /// The gutter's stops once at the statement, and the lambda's inside the lambda each time it runs; Toggle Snapshot Point
    /// there sets the lambda's own too, which captures each run.</summary>
    private void A_breakpoint_set_in_a_lambda_on_its_statements_line_stops_inside_it_and_the_gutters_on_that_line_at_the_statement()
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal);
        Write("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, 1);
        window.MouseDown(gutter, MouseButton.Left);
        window.MouseUp(gutter, MouseButton.Left);
        editor.GoTo(new TextPosition(1, body + 2));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("Console.WriteLine(\"counting\");");
        Ui.Press(window, "Enter");
        Ui.Settle();
        string[] listed = ["Program.cs:3", $"Program.cs:3:{body + 1}"];
        Assert.Equal(listed, window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Contains(new LineMark(2, LineMarkKind.Breakpoint), editor.LineMarks);
        Assert.Equal("i => i > 1", Tinted(editor, 2));

        RightClick(window, Gutter(window, editor, 2));
        ContextMenu menu = window.OpenContextMenu ?? throw new Xunit.Sdk.XunitException("A right-click on the gutter of a line holding a lambda opened no menu");
        Assert.Equal([("Line", true), ("i => i > 1", true)], menu.Items.OfType<MenuItem>().Take(2).Select(m => ((string?)m.Header, m.IsChecked)));
        Ui.Choose(menu, "i => i > 1");
        Assert.Equal(["Program.cs:3"], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Null(Tinted(editor, 2));
        RightClick(window, Gutter(window, editor, 2));
        Ui.Choose(window.OpenContextMenu, "i => i > 1");
        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal([.. listed, ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Ui.Press(window, "Escape");

        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 } && window.BottomPanel.Debug.Frames.Count > 0, "the gutter's stop at the count");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.Equal(1, window.BottomPanel.Debug.Frames[0].Column);
        foreach (string i in new[] { "1", "2", "3" })
        {
            int stops = session.Stops;
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => session.State == DebugState.Paused && session.Stops > stops && Value(window, "i") == i, $"the stop inside the lambda with i at {i}");
            DapStackFrame top = window.BottomPanel.Debug.Frames[0];
            Assert.True(top.Name.EndsWith("!lambda(int i) in top-level statements", StringComparison.Ordinal) && top.Column == body + 1,
                $"The lambda's breakpoint stopped in {top.Name} at column {top.Column}, not inside the lambda at column {body + 1}");
        }
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end, the lambda run three times");
        Assert.Contains("count 2", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // Toggle Snapshot Point in the lambda sets the lambda's own, as Toggle Breakpoint there does, the line's breakpoint kept.
        editor.GoTo(new TextPosition(2, body + 2));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.True(window.Perform(AppActions.ToggleSnapshotPoint), $"Toggle Snapshot Point did not run in the lambda: {Ui.Said(window)}");
        Ui.Settle();
        string[] set = [.. window.Debugger.Breakpoints.In(Program).Select(b => $"{b.Location}{(b.Snapshot is null ? string.Empty : " snapshot")}")];
        Assert.True(set.SequenceEqual(["Program.cs:3", $"Program.cs:3:{body + 1} snapshot"]),
            $"Toggle Snapshot Point in the lambda left [{string.Join(", ", set)}], where it sets the lambda's own snapshot point beside the line's breakpoint");
        StartDebugging(window);
        DebugSession captured = window.Debugger.Session!;
        WaitDebugging(window, () => captured is { State: DebugState.Paused, Stops: 1 }, "the line's stop at the count again");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => captured.State == DebugState.Ended, "the program to run to its end, the lambda's snapshot point capturing each run");
        Assert.True(window.BottomPanel.Debug.Snapshots.Count == 3,
            $"The lambda's snapshot point took {window.BottomPanel.Debug.Snapshots.Count} snapshots, where the lambda ran three times");
        window.Close();
    }

    /// <summary>Async lambdas written a line each in top-level statements, each taking an n of its own, and a query's where
    /// clauses on lines of their own, stopped in: the values are shown within the stopped lambda's or clause's own body alone,
    /// never after the other lambda's n, the query's from or the statements around them, Variables lists what a lambda
    /// captured, never the closure the compiler keeps it in as this, which one capturing nothing has none of, and a clause
    /// after a let and a second from lists its range variables by their names, never the object the compiler carries them in.</summary>
    private void A_stop_in_a_lambda_or_a_query_clause_shows_values_within_its_own_body_and_lists_what_it_captured_never_its_closure_as_this()
    {
        const string First = "Func<int, Task<int>> first = async (int n) => { await Task.Yield(); return n + 1; };";
        const string Second = "Func<int, Task<int>> second = async (int n) => n > limit ? await first(n) : n;";
        Write("Program.cs", $"int limit = 2;\n{First}\n{Second}\nint[] big = (from x in new[] {{ 3 }}\n    where x > limit\n    let y = x + limit\n"
            + "    from z in new[] { y }\n    where z > x\n    select x * 2).ToArray();\nConsole.WriteLine(await first(1));\nConsole.WriteLine(await second(5) + big[0]);\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(1, First.IndexOf("return", StringComparison.Ordinal)));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(2, Second.IndexOf("n > limit", StringComparison.Ordinal) + 1));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(4, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(7, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "x") == "3", "the stop in the query's where clause, a breakpoint on its line");
        Ui.WaitFor(() => editor.LineAnnotations.Any(a => a.Line == 4 && a.Text.English.Contains("x: 3", StringComparison.Ordinal)),
            () => $"x's value after the where clause's line, where it shows {Shown()}");
        Assert.True(editor.LineAnnotations.Where(a => a.Look != LineAnnotationLook.Chip).All(a => a.Line == 4),
            $"Stopped in the query's where clause, the lines show {Shown()}, where its values are shown on its own line alone, none after the query's from or the statements above it");
        int stops = session.Stops;
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && session.Stops > stops && window.BottomPanel.Debug.Frames.FirstOrDefault()?.Line == 8,
            "the stop in the query's second where clause, after its let and its second from");
        Ui.WaitFor(() => Value(window, "x") == "3" && Value(window, "y") == "5" && Value(window, "z") == "5",
            () => $"x, y and z listed in Variables at the second where clause, where it lists {Listed()}: a range variable after a let or a second from is shown by its name");
        Assert.True(!window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name.StartsWith('<')),
            $"Stopped after a let and a second from, Variables lists {Listed()}, where it lists the range variables by their names, none the compiler's");
        string clause = window.BottomPanel.Debug.Frames[0].Name;
        Assert.True(clause.EndsWith("!lambda(int x, int y, int z) in top-level statements", StringComparison.Ordinal),
            $"The second where clause's frame reads {clause}, where it names the range variables x, y and z its lambda takes, none the compiler's");
        EvaluateResponse sum = Ui.Await(session.EvaluateAsync("y + z", (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), "y + z in the second where clause");
        Assert.True(sum.Result == "10", $"y + z evaluated in the second where clause reads {sum.Result}, where y and z are 5");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "n") == "1", "the stop in the first lambda, which captures nothing");
        Assert.True(Row(window, "this") is null, $"Stopped in a lambda capturing nothing, Variables lists {Listed()}, where it lists no closure as this");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "n") == "5", "the stop in the second lambda, which captures limit and first");
        Ui.WaitFor(() => editor.LineAnnotations.Any(a => a.Line == 2 && a.Text.English == "n: 5"), () => $"n's value after the second lambda's line, where it shows {Shown()}");
        Assert.True(Value(window, "limit") == "2" && Row(window, "first") is not null && Row(window, "this") is null,
            $"Stopped in a lambda capturing limit and first, Variables lists {Listed()}, where it lists what it captured and no closure as this");
        Assert.True(editor.LineAnnotations.Where(a => a.Look != LineAnnotationLook.Chip).All(a => a.Line == 2),
            $"Stopped in the second lambda, the lines show {Shown()}, where its values are shown on its own line alone, none after the first lambda's n or the statements around them");
        Ui.Run(window, AppActions.Stop);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program's end");
        window.Close();

        string Listed() => string.Join(", ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}"));
        string Shown() => string.Join(", ", editor.LineAnnotations.Select(a => $"{a.Text.English} at line {a.Line + 1}"));
    }

    /// <summary>Edit Breakpoint with the caret in a lambda without a breakpoint of its own sets the lambda's to edit, beside
    /// the line's. A comment left open above as it is typed leaves it the lambda's, and the lambda edited away makes it the
    /// line's, listed by its line, which stops once at the statement.</summary>
    private void Edit_breakpoint_in_a_lambda_sets_its_own_and_the_lambda_edited_away_leaves_the_lines_which_stops_at_the_statement()
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal);
        string inside = $"Program.cs:2:{body + 1}";
        Write("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, 1);
        window.MouseDown(gutter, MouseButton.Left);
        window.MouseUp(gutter, MouseButton.Left);
        editor.GoTo(new TextPosition(1, body + 2));
        Ui.Run(window, AppActions.EditBreakpoint);
        BreakpointPopup popup = Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        Assert.Equal(inside, popup.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.PaneTitle)).Text);
        Ui.Press(window, "Enter");
        Assert.Equal(["Program.cs:2", inside], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        RightClick(window, gutter);
        Ui.Choose(window.OpenContextMenu, "Line");
        Assert.Equal([inside], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));

        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("/*");
        Ui.Settle();
        Assert.True(window.Debugger.Breakpoints.In(Program).Select(b => b.Location).SequenceEqual([inside]),
            $"A comment left open above the lambda made its breakpoint {string.Join(", ", window.Debugger.Breakpoints.In(Program).Select(b => b.Location))}");
        Ui.Press(window, "Back");
        Ui.Press(window, "Back");
        Ui.Settle();
        Assert.Equal("i => i > 1", Tinted(editor, 1));
        Typing.Replace(window, "Count(i => i > 1)", "Length");
        Assert.Equal(["Program.cs:2"], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Contains(new LineMark(1, LineMarkKind.Breakpoint), editor.LineMarks);
        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal(["Program.cs:2", ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Ui.Press(window, "Escape");

        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 } && window.BottomPanel.Debug.Frames.Count > 0, "the stop at the statement");
        Assert.Contains(new LineMark(1, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.Equal(1, window.BottomPanel.Debug.Frames[0].Column);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end, stopping nowhere else");
        Assert.Equal(1, session.Stops);
        Assert.Contains("count 3", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    private static void RightClick(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Ui.Settle();
    }

    /// <summary>What a line's breakpoint on part of it tints there, as the editor shows it; null where none does.</summary>
    private static string? Tinted(CodeEditor editor, int line) =>
        editor.LineMarks.FirstOrDefault(m => m.Line == line && m.Range is { Length: > 0 }) is { Range: { } range }
            ? editor.Document.Snapshot.GetText(range.Start, range.Length)
            : null;

    /// <summary>Force Step Over passes a call's breakpoint by, Force Run to Cursor runs past it to the caret's line, Force Step
    /// Into steps into what Just My Code passes by; Just My Code turned off as the program runs, Step Into a library's call
    /// stops in its decompiled code, read-only, the decompile said while it lasts, a breakpoint set there binds and stops the
    /// program, and Go to Declaration and Find Usages go on from there as from the program's own code; Remove All Breakpoints
    /// takes them all away; Exception Settings opens the exceptions' breakpoints.</summary>
    private void Forced_steps_and_run_to_cursor_pass_breakpoints_by_and_step_into_what_just_my_code_passes_and_just_my_code_off_steps_into_a_library_and_stops_at_a_breakpoint_set_there()
    {
        Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += Calc.Twice(i);\n}\ntotal = Calc.Hidden(total);\n"
            + "Console.Write(\"total \"); Console.WriteLine(total);\n\nstatic class Calc\n{\n    public static int Twice(int value)\n    {\n        return value * 2;\n    }\n\n"
            + "    [System.Diagnostics.DebuggerNonUserCode]\n    public static int Hidden(int value)\n    {\n        return value + 1;\n    }\n}\n");
        MainWindow window = Open(languageServer: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(12, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 }, "the stop at the first line");
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 }, "Run to Cursor's stop at the loop's call");

        Ui.Run(window, AppActions.ForceStepOver);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 3 }, "Force Step Over's stop");
        Assert.True(Shown(window) is not 12 && Value(window, "total") == "2",
            $"Force Step Over over Twice stopped at line {Shown(window) + 1} with total {Value(window, "total") ?? "not listed"}, where it passes Twice's breakpoint by");

        editor.GoTo(new TextPosition(5, 0));
        Ui.Run(window, AppActions.ForceRunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 4 }, "Force Run to Cursor's stop");
        Assert.True(Shown(window) == 5 && Value(window, "total") == "12",
            $"Force Run to Cursor stopped at line {Shown(window) + 1} with total {Value(window, "total") ?? "not listed"}, where it runs past Twice's breakpoint to line 6");

        Ui.Run(window, AppActions.ForceStepInto);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 5 }, "Force Step Into's stop");
        Assert.True(Shown(window) is >= 16 and <= 18, $"Force Step Into stopped at line {Shown(window) + 1}, where it steps into Hidden, which Just My Code passes by");

        editor.GoTo(new TextPosition(6, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 6 }, "Run to Cursor's stop at Console.Write");
        // Decompiled afresh, so the step waits for it, whatever an earlier run of the suite left.
        string decompiled = Path.Combine(DebugSession.SymbolCache, "System.Console");
        if (Directory.Exists(decompiled))
        {
            Directory.Delete(decompiled, recursive: true);
        }
        List<string> said = [];
        EventHandler<WorkChange> heard = (_, change) =>
        {
            if (!change.Ended)
            {
                said.Add(change.Work.Stage.English);
            }
        };
        window.Actions.Work.Changed += heard;
        try
        {
            Ui.Click(JustMyCodeToggle(window));
            Assert.False(window.Debugger.JustMyCode || JustMyCodeToggle(window).IsChecked == true, "Just My Code pressed in the Debug window left it on");
            Ui.Run(window, AppActions.StepInto);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 7 }, "Step Into's stop in Console.Write once System.Console is decompiled");
            Passenger.App.Workspace.OpenDocument? library = window.EditorArea.Active;
            Assert.True(library is { Name: "Console.cs", IsDecompiled: true, Text.IsReadOnly: true }
                && window.EditorArea.CodeEditor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint),
                $"Step Into Console.Write with Just My Code off showed {library?.Path ?? "no file"}{(library?.Text.IsReadOnly == true ? ", read-only" : "")}, "
                + "where it stops in System.Console's code, decompiled and read-only, at its execution point");
            Assert.True(said.Contains($"{DebuggerWords.Decompiling("System.Console").Shown}…"), $"The status bar said {string.Join(", ", said)} while the step waited for System.Console's decompile");

            // A breakpoint in the decompiled file binds where System.Console's code is, and the program stops at it.
            string[] lines = library!.Text.Snapshot.ToString().Split('\n');
            int signature = Array.FindIndex(lines, l => l.Contains("public static void WriteLine(int value)", StringComparison.Ordinal));
            int call = signature < 0 ? -1 : Array.FindIndex(lines, signature, l => l.Contains("WriteLine(value);", StringComparison.Ordinal));
            Assert.True(call > signature, $"The decompiled {library.Path} has no Console.WriteLine(int) to set a breakpoint in");
            window.Debugger.Breakpoints.Toggle(library.Path, call);
            LineBreakpoint inLibrary = Assert.Single(window.Debugger.Breakpoints.In(library.Path));
            Ui.WaitFor(() => inLibrary.Status == BreakpointStatus.Bound, () => $"the breakpoint in decompiled Console.WriteLine(int) to bind, not to say {inLibrary.Message?.English}");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 8 }, "the stop at the breakpoint in decompiled Console.WriteLine(int)");
            Assert.True(window.EditorArea.Active?.Path == library.Path && Shown(window) == call,
                $"The breakpoint in decompiled Console.WriteLine(int) at line {call + 1} stopped at line {Shown(window) + 1} of {window.EditorArea.Active?.Path ?? "no file"}");

            // On from the library's code as from the program's own: to Console.Out's declaration there, and WriteLine(int)'s use in the program.
            editor.GoTo(new TextPosition(call, lines[call].IndexOf("Out.", StringComparison.Ordinal) + 1));
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active?.Path == library.Path && editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("TextWriter Out", StringComparison.Ordinal),
                () => $"Go to Declaration on Console.Out in the decompiled {library.Name} to land on its declaration there, where the window shows "
                    + $"{window.EditorArea.Active?.Path}:{editor.CaretPosition.Line + 1}, saying {window.Status}");
            editor.GoTo(new TextPosition(signature, lines[signature].IndexOf("WriteLine", StringComparison.Ordinal) + 1));
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage?.Path == Program),
                () => $"Find Usages of Console.WriteLine(int) in the decompiled {library.Name} to list the program's call, where it lists "
                    + $"{string.Join(", ", window.Find.Rows.Select(r => r.Usage?.Path).OfType<string>().Distinct().Select(Path.GetFileName))}, saying {window.Status}");
            window.ShowToolWindow(ToolWindowIds.Debug);
        }
        finally
        {
            window.Actions.Work.Changed -= heard;
            if (!window.Debugger.JustMyCode)
            {
                Ui.Click(JustMyCodeToggle(window));
            }
        }
        Assert.True(window.Debugger.JustMyCode && JustMyCodeToggle(window).IsChecked == true, "Just My Code pressed again was left off");

        Ui.Run(window, AppActions.RemoveAllBreakpoints);
        Assert.DoesNotContain(editor.LineMarks, mark => mark.Kind == LineMarkKind.Breakpoint);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("total 13", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        Ui.Run(window, AppActions.ExceptionSettings);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.IsType<ExceptionBreakpoint>(breakpoints.Chosen);
        Ui.Press(window, "ESCAPE");
        window.Close();

        static int? Shown(MainWindow window) => window.EditorArea.CodeEditor.LineMarks.Where(m => m.Kind == LineMarkKind.ExecutionPoint).Select(m => (int?)m.Line).FirstOrDefault();

        static Avalonia.Controls.Primitives.ToggleButton JustMyCodeToggle(MainWindow window) => window.DebugWindow.GetVisualDescendants()
            .OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Just My Code");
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

    /// <summary>Smart Step Into reads the line it stopped at as the project compiles it: a line of calls under
    /// #if NET8_0_OR_GREATER offers its calls in the order they run, and Enter steps into the one chosen.</summary>
    private void Smart_step_into_offers_the_calls_of_a_line_under_its_frameworks_symbols(MainWindow window)
    {
        string file = SelectCase(window, "smart-if", "SmartIf.cs");
        int callLine = LineIn(file, "nested = Outer(Inner());");
        int outerOpen = LineIn(file, "static int Outer(int value)") + 1;
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(callLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(callLine, LineMarkKind.ExecutionPoint)),
            "the stop at the line of calls under #if NET8_0_OR_GREATER");

        editor.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, () => $"the calls of the line under #if NET8_0_OR_GREATER to be offered: {window.Status}");
        Assert.Equal(["Inner", "Outer"], editor.Choices.Select(r => editor.Document.Snapshot.GetText(r.Start, r.Length)));
        Ui.Press(window, "Right");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "value") == "20", "the stop in Outer, given what Inner returned");
        Assert.Contains(new LineMark(outerOpen, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Smart Step Into in a file whose text, written since its build, nests past what the parser reads (interpolations
    /// within interpolations, where reading it ended the adapter) has no calls placed to choose between, so it steps into the
    /// first, Inner, as Step Into does; a watch nested as deep is refused saying so, and the program stays paused.</summary>
    private void Smart_step_into_in_a_file_nested_past_what_the_parser_reads_steps_into_the_first_call_and_a_watch_as_deep_is_refused()
    {
        const string Calls = "int nested = Outer(Inner());\nConsole.WriteLine(nested);\n\nstatic int Inner() => 20;\nstatic int Outer(int value)\n{\n    return value + 1;\n}\n";
        string deep = string.Concat(Enumerable.Repeat("$\"{", 5_000)) + "0" + string.Concat(Enumerable.Repeat("}\"", 5_000));
        Write("Program.cs", Calls);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(0, LineMarkKind.ExecutionPoint)),
            "the stop at the line of calls");

        Write("Program.cs", Calls + $"\nstatic class Deep\n{{\n    public static string Text = {deep};\n}}\n");
        Ui.WaitFor(() => editor.Document.Snapshot.Length > Calls.Length, "the file's deep text in its editor");
        editor.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(3, LineMarkKind.ExecutionPoint)),
            "the step into Inner, the line's first call");
        Assert.False(editor.IsChoosing, "Smart Step Into offered calls placed in a file too deep to read");

        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput(deep);
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Value?.Contains("The expression nests deeper than the debugger reads", StringComparison.Ordinal) == true),
            () => $"the watch too deep to read refused saying so: {string.Join("; ", view.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Value))}");
        Assert.Equal(DebugState.Paused, window.Debugger.Session?.State);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>A step over a call lists what it returned atop Variables, which a watch names and the next step's calls replace;
    /// Smart Step Into marks the next line's calls in the order they run, and Enter steps into the one chosen. Resumed, the
    /// program stops on an exception the runtime throws, at its line, named there and in the status bar, as $exception in
    /// Variables, opening to its members, read by a watch; its card offers no step back to the throw the stop stands at.
    /// Stopped while a moment before the stop is shown, the moment goes with the session.</summary>
    private void A_step_over_a_call_lists_what_it_returned_smart_step_into_steps_into_the_call_chosen_and_an_exception_stop_names_the_exception_at_its_line()
    {
        Write("Program.cs", "int total = Add(2, 3);\nConsole.WriteLine(Describe(total));\nint nested = Outer(Inner());\nConsole.WriteLine(nested);\nConsole.WriteLine(\"done\");\n"
            + "int[] values = [1, 2];\nint index = 5;\nConsole.WriteLine(values[index]);\n\n"
            + "static int Add(int a, int b) => a + b;\nstatic string Describe(int value) => $\"total {value}\";\n"
            + "static int Inner() => 20;\nstatic int Outer(int value)\n{\n    return value + 1;\n}\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Row(window, "total") is not null, "the stop before the call");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.DoesNotContain(view.Tree.Rows, r => r.IsReturnValue);

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => Value(window, "Add() returned") == "5", "what the call returned, in Variables");
        VariableNode returned = view.Tree.Rows[0];
        Assert.Equal(("Add() returned", "int", "$ReturnValue"), (returned.Name, returned.Type, returned.Expression));
        Assert.True(returned.IsReturnValue, "The call's value was not shown as one");

        window.DebugWindow.VariablesList.SelectedItem = returned;
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == "$ReturnValue" && r.Value == "5"), "the watch of the value returned");
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("$returnvalue * 2");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Watched(view, "$returnvalue * 2", "10", "a watch computed from the value returned");

        Ui.Run(window, AppActions.StepOver);
        Shows(view, "Describe() returned", "\"total 5\"", "the next step's value");
        Assert.DoesNotContain(view.Tree.Rows, r => r.Name == "Add() returned");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(2, LineMarkKind.ExecutionPoint)), "the step to the line of calls");

        // The keys go to the editor, back from the evaluate box.
        editor.Focus();
        Ui.Settle();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, "the line's calls to be offered");
        Assert.Equal(["Inner", "Outer"], editor.Choices.Select(r => editor.Document.Snapshot.GetText(r.Start, r.Length)));
        Assert.Equal(0, editor.Chosen);
        Ui.Press(window, "Escape");
        Assert.False(editor.IsChoosing, "Escape did not leave Smart Step Into");
        Assert.Equal(DebugState.Paused, window.Debugger.Session?.State);
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);

        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, "the line's calls offered again");
        Ui.Press(window, "Right");
        Assert.Equal(1, editor.Chosen);
        Ui.Press(window, "Tab");
        Assert.Equal(0, editor.Chosen);
        Ui.Press(window, "shift Tab");
        Assert.Equal(1, editor.Chosen);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "value") == "20", "the stop in Outer, given what Inner returned");
        Assert.False(editor.IsChoosing);
        Assert.Contains(new LineMark(13, LineMarkKind.ExecutionPoint), editor.LineMarks);

        // The window at its lowest, the throwing line near the editor's foot, where the card fits under it only once it rises.
        double height = window.Height;
        window.Height = MainWindow.SmallestHeight;
        Ui.Settle();
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the exception at its line");
        LineAnnotation thrown = Assert.Single(editor.LineAnnotations, a => a.Look == LineAnnotationLook.ErrorOnGround);
        Assert.Equal(7, thrown.Line);
        // Nothing catches it, which the line says, and the status bar before its message.
        Assert.Equal("IndexOutOfRangeException (unhandled)", thrown.Text.English);
        Assert.Contains(new LineAnnotation(7, "index: 5", LineAnnotationLook.Muted), editor.LineAnnotations);
        Assert.Contains("paused on IndexOutOfRangeException (unhandled): Index was outside", window.Status, StringComparison.Ordinal);
        // Its message whole in a card under the line, the call that threw it first, never the throw the stop stands at, its stack linked.
        Ui.WaitFor(() => window.ExceptionCardLinks.Count > 0, () => $"the exception's card under its line, its frame a link: {window.ExceptionCardText ?? "no card"}");
        Border card = window.ExceptionCardShown!;
        Assert.StartsWith("Index was outside the bounds of the array.\nIndexOutOfRangeException (unhandled)\nStack trace\n   at Program.", window.ExceptionCardText, StringComparison.Ordinal);
        string?[] Offered() => [.. card.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible).Select(ActionButtons.GetAction).OfType<string>()];
        Ui.WaitFor(() => view.ThrowShown is { AtStop: true } && Offered() is [AppActions.StepBackToThrowingCall, ..] && !Offered().Contains(AppActions.StepBackToThrow),
            () => $"the card's first action to step back to the call that threw, recorded with nothing turned on, and none to the throw the stop stands at, where it offers {string.Join(", ", Offered())}");
        Assert.Equal(Refusals.ThrownAtStop.Shown, window.Actions.WhyNot(AppActions.StepBackToThrow, window.Actions.Context())?.Shown);
        Point placed = card.TranslatePoint(default, editor) ?? default;
        double lineTop = editor.PointOf(editor.Document.Snapshot.GetLineStart(7)).Y;
        Assert.True(placed.Y >= lineTop + editor.LineHeight && lineTop >= 0 && editor.ScrollOffset.Y > 0 && placed.X + card.Bounds.Width <= editor.Bounds.Width,
            $"The card stood at {placed}, {card.Bounds.Size}, line 8 at {lineTop} scrolled {editor.ScrollOffset.Y}, where line 8 rises into the editor's "
            + $"{editor.Bounds.Size} with the card under it, covering none of the code above it");
        Assert.EndsWith("Program.cs:line 8", ((TextBlock)Assert.Single(window.ExceptionCardLinks).Content!).Text, StringComparison.Ordinal);
        editor.Focus();
        Ui.Press(window, "Escape");
        Assert.True(window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(), "Escape left the card in the window");
        window.Height = height;
        Ui.Settle();

        WaitDebugging(window, () => Row(window, "$exception") is not null, "the exception in Variables");
        VariableNode exception = Row(window, "$exception")!;
        Assert.True(exception.IsException);
        Assert.Equal("System.IndexOutOfRangeException", exception.Type);
        // Its row begins with its type as C# writes it, its tip with .NET's own text of it.
        Assert.True(exception.Shown.StartsWith("IndexOutOfRangeException: Index was outside the bounds of the array.", StringComparison.Ordinal)
            && exception.Lines.StartsWith("System.IndexOutOfRangeException: ", StringComparison.Ordinal) && exception.TypeLabel.Length == 0,
            $"$exception's row reads {exception.TypeLabel}{exception.Shown}, its tip {exception.Lines}, where it begins IndexOutOfRangeException: and its tip as .NET writes it");
        Assert.True(exception.HasChildren, "The exception does not open to its members");
        // It opens to what it is read for, its fields under Raw View last.
        Task opened = view.Tree.Expand(exception);
        Ui.WaitFor(() => opened.IsCompleted, "the exception's rows");
        Assert.True(exception.Children?.Select(c => c.Name).SequenceEqual(["Message", "InnerException", "StackTrace", "Data", "HResult", "Raw View"]) == true,
            $"The exception opened to {string.Join(", ", (exception.Children ?? []).Select(c => c.Name))}, where its message, inner exception, stack trace, data and HResult come first and its fields under Raw View");
        Assert.Equal("\"Index was outside the bounds of the array.\"", exception.Children![0].Value);
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("$exception.Message");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Watched(view, "$exception.Message", "\"Index was outside the bounds of the array.\"", "the watch of the exception's message");
        // Stopped while a moment before the stop is shown, the moment goes with the session: its mark, frames and values.
        Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is not null && editor.LineMarks.Any(m => m.Kind == LineMarkKind.PastPoint), "a moment before the stop shown");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => window.Debugger.ShownPast is null && window.Debugger.MomentShown is null && view.Frames.Count == 0 && view.Tree.Rows.Count == 0
            && !editor.LineMarks.Any(m => m.Kind is LineMarkKind.PastPoint or LineMarkKind.ExecutionPoint) && editor.LineAnnotations.Count == 0,
            () => $"the moment shown to go with the session, where {window.Debugger.ShownPast?.Said.English ?? "no past stop"} is shown, its frames "
                + $"{string.Join(", ", view.Frames.Select(f => f.Name))}, values {string.Join(", ", view.Tree.Rows.Select(r => r.Name))}, marks "
                + $"{string.Join(", ", editor.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))} and line words {string.Join(", ", editor.LineAnnotations.Select(a => a.Text.English))}");
        window.Close();
    }

    /// <summary>An exception whose message runs to hundreds of lines (as dependency injection's validation says its errors)
    /// shows its message's first lines in its card, the rest a click away, the card within the editor whether its message is
    /// whole or not, its actions in sight, and as its stack trace's places land as links, the card growing as wide as the
    /// narrowest window's editor; another tab chosen, the card goes with its tab, and comes back with it as it was left; Close
    /// and Escape each take it from the window for good, a tab chosen and chosen again bringing back none.</summary>
    private void An_exception_cards_message_of_hundreds_of_lines_shows_its_first_lines_within_the_editor_and_the_card_goes_with_its_tab_and_closes(MainWindow window)
    {
        SelectCase(window, "long-ex-card", "LongExceptionCard.cs");
        string other = cases.FilePath("LongExceptionCardOther.cs");
        double width = window.Width;
        try
        {
            // The narrowest window, so the stack trace's lines, once their places are links, run wider than its editor.
            window.Width = MainWindow.SmallestWidth;
            CodeEditor editor = window.EditorArea.CodeEditor;
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            Border? card = null;
            void Within(string shown)
            {
                Ui.Settle();
                Point placed = card!.TranslatePoint(default, editor) ?? new Point(double.NaN, double.NaN);
                Point close = window.ExceptionCardClose?.TranslatePoint(default, editor) ?? new Point(double.NaN, double.NaN);
                Assert.True(placed.X >= 0 && placed.Y >= 0 && placed.Y + card.Bounds.Height <= editor.Bounds.Height && placed.X + card.Bounds.Width <= editor.Bounds.Width
                    && close.Y >= placed.Y && close.Y <= editor.Bounds.Height,
                    $"With {shown}, the card stood at {placed}, {card.Bounds.Size}, its Close at {close}, where it stands whole within the editor's {editor.Bounds.Size}, its Close in sight");
            }
            // The disk's answers held, the card shows its stack trace before its frames' places are links, then grows as they land.
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            window.BottomPanel.Debug.Console.Links.HoldAnswers(answered.Task);
            try
            {
                StartDebugging(window);
                WaitDebugging(window, () => window.ExceptionCardShown is not null, "the exception's card under its line");
                card = window.ExceptionCardShown!;
                Assert.True(window.ExceptionCardLinks.Count == 0, "The card's frames were links while the disk's answers were held");
                Within("its frames' places not yet known");
            }
            finally
            {
                answered.TrySetResult();
            }
            WaitDebugging(window, () => window.ExceptionCardLinks.Count > 0, "the card's frames to be links");
            Assert.True(window.ExceptionCardShown == card, "The card was made again as its frames became links");
            Within("its frames' places links, the card wider");
            Assert.True(window.ExceptionCardMessageLines is > 0 and < 10 && window.ExceptionCardWholeMessage is { IsEffectivelyVisible: true },
                $"The card showed {window.ExceptionCardMessageLines} lines of the message of 400, its link to the whole message {(window.ExceptionCardWholeMessage?.IsEffectivelyVisible == true ? "shown" : "not shown")}, "
                + "where it shows its first lines and the link to the rest");
            Within("the message's first lines");
            Ui.Click(window.ExceptionCardWholeMessage!);
            Ui.WaitFor(() => window.ExceptionCardMessageLines >= 400, () => $"the whole message, where the card shows {window.ExceptionCardMessageLines} of its 400 lines");
            Within("the whole message");

            // Another tab chosen, the card goes with its tab; that tab chosen again, it comes back as it was left.
            window.OpenFile(other);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument otherTab = window.EditorArea.Active!;
            Assert.True(otherTab != program && window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(),
                $"With {otherTab.Name} shown, the card {(card.IsAttachedToVisualTree() ? "still shows" : "is gone")}, where it goes with {program.Name}'s tab");
            window.EditorArea.Activate(program);
            Ui.WaitFor(() => window.ExceptionCardShown == card, "the card back with the throwing tab");
            Assert.True(window.ExceptionCardMessageLines >= 400, $"The card came back showing {window.ExceptionCardMessageLines} lines of the message, where it shows the whole as it was left");
            Within("the whole message, back with its tab");

            // Close takes it away for good: the tab chosen again brings back none.
            Ui.Click(window.ExceptionCardClose!);
            Assert.True(window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(), "Close left the card in the window");
            window.EditorArea.Activate(otherTab);
            window.EditorArea.Activate(program);
            Ui.Settle();
            Assert.Null(window.ExceptionCardShown);

            // Another frame and the throwing one chosen again show it anew, and Escape takes it away, wherever the keys are.
            window.ShowToolWindow(ToolWindowIds.Debug);
            DebugModel debug = window.BottomPanel.Debug;
            TreeList frames = window.DebugWindow.GetVisualDescendants().OfType<TreeList>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
            FrameRow[] own = [.. debug.FrameRows.Where(r => r.Frame?.Source is not null)];
            Ui.Click(frames.ContainerFromItem(own[1])!);
            Ui.WaitFor(() => debug.SelectedFrame?.Id == own[1].Frame!.Id && window.Debugger.ExceptionAt is null,
                () => $"caller's frame shown, the exception's line no longer, where {debug.SelectedFrame?.Name} of {string.Join(", ", own.Select(r => r.Frame!.Name))} is chosen");
            Ui.Click(frames.ContainerFromItem(own[0])!);
            Ui.WaitFor(() => window.ExceptionCardShown is not null, "the card again with the throwing frame chosen");
            Border again = window.ExceptionCardShown!;
            Ui.Press(window, "Escape");
            Assert.True(window.ExceptionCardShown is null && !again.IsAttachedToVisualTree(), "Escape left the card in the window");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Width = width;
            Ui.Settle();
        }
    }

    /// <summary>A watch of a property read under a lock another thread holds never ends while that thread is held, and says
    /// it probably needs another thread to run, as it does again when the values are shown again, nothing having run that
    /// thread; its link runs it again with every thread let go, giving its value, after which a watch on that thread works.</summary>
    private void A_watch_waiting_on_a_lock_another_thread_holds_runs_again_with_every_thread_let_go_from_its_link(MainWindow window)
    {
        string file = SelectCase(window, "locked-watch", "LockedWatch.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine(\"locked\");"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Row(window, "locked") is not null, "the stop while the other thread holds the lock");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        try
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("locked.Value");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Ui.WaitFor(() => Watch(view) is { NeedsThreads: true }, () => $"the watch to say it needs another thread to run: {Watch(view)?.Value}", TimeSpan.FromSeconds(30));
            Assert.Contains("needs another thread", Watch(view)!.Value, StringComparison.Ordinal);
            // Shown again, the watch is evaluated as before, with the other threads held: still waiting, nothing ran the holder.
            VariableNode first = Watch(view)!;
            Ui.Await(window.Debugger.RefreshAsync(), "the values shown again");
            Ui.WaitFor(() => Watch(view) is { } again && again != first, "the watch evaluated again");
            Assert.True(Watch(view) is { NeedsThreads: true }, $"Shown again, the watch read {Watch(view)?.Value}, where nothing was to let the thread holding the lock run");

            Control row = Ui.Row(window.DebugWindow.VariablesList, Watch(view)!);
            Button link = row.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, VariablesList.RunWithThreads.English));
            Ui.Click(link);
            Ui.WaitFor(() => Watch(view)?.Value == "\"read under the lock\"", () => $"the watch run with every thread let go to give its value: {Watch(view)?.Value}", TimeSpan.FromSeconds(30));
            Assert.False(Watch(view)!.NeedsThreads, "The value read with every thread let go still offered to run again");

            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("Locked.LetGo");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Watched(view, "Locked.LetGo", "true", "a later watch on the thread, once the other has let go of the lock");
            RemoveWatches(window, "locked.Value", "Locked.LetGo");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, "locked.Value", "Locked.LetGo");
        }

        static VariableNode? Watch(Passenger.App.ToolWindows.DebugModel view) => view.Tree.Rows.FirstOrDefault(r => r.Role == VariableRole.Watch && r.Name == "locked.Value");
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
        Ui.Press(window, "Escape");
        Assert.Null(window.Popup);
    }

    private void An_exception_breakpoint_added_by_its_type_stops_where_that_type_is_thrown_as_its_condition_allows_and_at_no_other_type()
    {
        Write("Program.cs", "for (int turn = 1; turn <= 3; turn++)\n{\n    try\n    {\n        throw new ArgumentException($\"argument {turn}\");\n    }\n"
            + "    catch (ArgumentException)\n    {\n    }\n    try\n    {\n        throw new InvalidOperationException($\"operation {turn}\", new FormatException(\"inner\"));\n    }\n"
            + "    catch (InvalidOperationException)\n    {\n    }\n}\nConsole.WriteLine(\"done\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        ExceptionBreakpoint operation = AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        // Its row names the type as C# writes it, its full name in its tip.
        TextBlock named = ((ShrinkingRow)Row(breakpoints, operation.Location).Content!).Children.OfType<TextBlock>().First();
        Assert.True(named.Text == "InvalidOperationException" && Equals(ToolTip.GetTip(named), "System.InvalidOperationException"),
            $"The exception breakpoint's row reads {named.Text} with the tip {ToolTip.GetTip(named) ?? "none"}, where it names InvalidOperationException, its full name in its tip");
        // A new breakpoint on a type stops wherever it is thrown, however it is handled.
        Assert.Equal(ExceptionScenarios.All, operation.Scenarios);
        Ui.Click(breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true));
        window.KeyTextInput("turn == 2");
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Null(window.Popup);
        Assert.Equal("turn == 2", operation.Condition);

        // The argument exceptions and the first turn's pass: the stop is the second turn's, at the line that threw it.
        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the stop at the exception breakpoint");
        LineAnnotation thrown = Assert.Single(editor.LineAnnotations, a => a.Look == LineAnnotationLook.ErrorOnGround);
        Assert.Equal(11, thrown.Line);
        Assert.True(Caught(window, "operation 2"), $"The line said {thrown.Text.English} of {window.Debugger.Stop?.Exception}, where the program's own catch takes the exception");
        Assert.Equal("2", Value(window, "turn"));
        // The card names the method whose catch takes it as a link, which goes to that catch.
        Ui.WaitFor(() => window.ExceptionCardCatchLink is not null, () => $"the card's link to the catch: {window.ExceptionCardText ?? "no card"}");
        Assert.Equal("Program (top-level statements)", ((TextBlock)window.ExceptionCardCatchLink!.Content!).Text);
        // Its type and its inner exception's as C# writes them, each full name in a tip.
        object?[] tips = [.. window.ExceptionCardShown!.GetVisualDescendants().OfType<Control>().Select(c => ToolTip.GetTip(c)).Where(tip => tip is not null)];
        Assert.True(window.ExceptionCardText!.Contains("\nInvalidOperationException (thrown, caught in ", StringComparison.Ordinal)
            && window.ExceptionCardText.Contains("\nInner exception\nFormatException: inner", StringComparison.Ordinal) && !window.ExceptionCardText.Contains("System.FormatException", StringComparison.Ordinal)
            && tips.Contains("System.InvalidOperationException") && tips.Contains("System.FormatException"),
            $"The card reads {window.ExceptionCardText} with the tips {string.Join(", ", tips)}, where it names the exception and its inner one as C# writes them, their full names in tips");
        Ui.Click(window.ExceptionCardCatchLink);
        Ui.WaitFor(() => editor.CaretPosition.Line is 13 or 14, () => $"the caret at the catch, line 14 or 15: it is on line {editor.CaretPosition.Line + 1}");

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("done", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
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

    private void An_exception_breakpoints_handler_options_stop_it_where_the_users_code_leaves_the_exception_or_where_it_handles_it()
    {
        // Handled where thrown; List.Sort's own, from the comparer's; then where awaited, thrown inside an await using.
        Write("Program.cs", "try\n{\n    throw new InvalidOperationException(\"caught by the program\");\n}\ncatch (InvalidOperationException)\n{\n}\n"
            + "List<int> numbers = [3, 1, 2];\ntry\n{\n    numbers.Sort((_, _) => throw new InvalidOperationException(\"left to List.Sort\"));\n}\n"
            + "catch (InvalidOperationException)\n{\n}\ntry\n{\n    await Use();\n}\ncatch (InvalidOperationException)\n{\n}\nConsole.WriteLine(\"done\");\n"
            + "async Task Use()\n{\n    await using (Res res = new())\n    {\n        throw new InvalidOperationException(\"through await using\");\n    }\n}\n"
            + "class Res : IAsyncDisposable\n{\n    public async ValueTask DisposeAsync() => await Task.Yield();\n}\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        // "Any exception" off, so only the breakpoint on the type stops the program.
        Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException).GetVisualDescendants().OfType<CheckBox>().First());
        Assert.False(window.Debugger.Breakpoints.Exceptions[0].Enabled);
        ExceptionBreakpoint operation = AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        // User-unhandled: handled outside the user's code, or not at all, which the note under the rows says with where it is thrown.
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible
            && t.Text == "Stops where an exception is thrown in any code and handled in external code or left unhandled: both must hold.");
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInExternalCode | ExceptionScenarios.Unhandled, operation.Scenarios);

        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround) || window.Debugger.Session?.State == DebugState.Ended,
            "the stop where List.Sort catches the comparer's exception");
        // Caught outside the program's code, in List.Sort's own, which the line names.
        Assert.True(Thrown(editor) is (10, string left) && left.StartsWith("InvalidOperationException (thrown, caught in ", StringComparison.Ordinal)
            && !left.StartsWith("InvalidOperationException (thrown, caught in Program", StringComparison.Ordinal) && window.Debugger.Stop?.Exception == "InvalidOperationException: left to List.Sort",
            $"The stop's line said {Thrown(editor)} of {window.Debugger.Stop?.Exception}, where List.Sort's own catch takes the comparer's exception at line 10");
        // The card's stack trace folds List.Sort's frames into one row as Frames does, a press opening it in place.
        Ui.WaitFor(() => window.ExceptionCardRuns.Count > 0, () => $"the card's stack trace to fold List.Sort's frames into one row: {window.ExceptionCardText ?? "no card"}");
        static string Trace(string card) => card[card.IndexOf("\nStack trace\n", StringComparison.Ordinal)..];
        string folded = Trace(window.ExceptionCardText!);
        Assert.True(System.Text.RegularExpressions.Regex.IsMatch(folded, @"\n\d+ frames of \.NET(\n|$)") && !folded.Contains("ArraySortHelper", StringComparison.Ordinal),
            $"The card's stack trace reads {folded}, where List.Sort's frames are one row saying how many frames of .NET it holds");
        string run = folded.Split('\n').First(l => l.EndsWith("frames of .NET", StringComparison.Ordinal));
        Ui.Click(window.ExceptionCardRuns[0]);
        Ui.WaitFor(() => Trace(window.ExceptionCardText!) is var open && open.Contains("ArraySortHelper", StringComparison.Ordinal) && open.Contains(run, StringComparison.Ordinal),
            () => $"the press to open List.Sort's frames under their row, where the card reads {window.ExceptionCardText}");
        FramesFolded(window);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end past the exceptions it handles");

        breakpoints = OpenBreakpoints(window);
        Ui.Click(Row(breakpoints, "System.InvalidOperationException"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "External code"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "Unhandled"));
        // With no handler box checked it never stops, said in the words an agent's answer takes too.
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        string inactive = ExceptionBreakpoint.InactiveIn(ExceptionScenarios.Thrown)!.Shown;
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == inactive && t.IsEffectivelyVisible);
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Assert.DoesNotContain(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == inactive && t.IsEffectivelyVisible);
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInUserCode, operation.Scenarios);
        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround) || window.Debugger.Session?.State == DebugState.Ended,
            "the stop at the exception the program catches");
        Assert.True(Thrown(editor) is (2, _) && Caught(window, "caught by the program"), $"The stop was {Thrown(editor)}, where the program's own catch takes it at line 2");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => Thrown(editor) is (10, _) && window.Debugger.Stop?.Exception?.Contains("Failed to compare", StringComparison.Ordinal) == true || window.Debugger.Session?.State == DebugState.Ended,
            "the stop at List.Sort's exception the program catches");
        Assert.True(Thrown(editor) is (10, _) && Caught(window, "Failed to compare two elements in the array."),
            $"The second stop was not at List.Sort's own exception but {Thrown(editor)}, the session {window.Debugger.Session?.State}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Thrown(editor) is (int line, _) && line != 10 || window.Debugger.Session?.State == DebugState.Ended, "the stop where Use threw what the program catches");
        Assert.True(Thrown(editor) is (27, _) && Caught(window, "through await using"),
            $"The third stop was at {Thrown(editor)?.ToString() ?? "none"}, the session {window.Debugger.Session?.State}, where it is once, where Use threw what the program's own "
            + "catch takes past its await, the catch the compiler wrote for Use's await using no handler of the program's");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>At a stop in a comparer List.Sort calls, under an async Main: the frames between the comparer and Main, and
    /// those below Main, each one muted row of .NET's, closed; a click opens a run in place, Show All Frames lists every
    /// frame a row, and Copy Stack copies every frame whatever is folded. An agent's answer at the stop folds them as the
    /// rows do, a run one line of its indexes and the row's words.</summary>
    private static void FramesFolded(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        DebugModel debug = window.BottomPanel.Debug;
        string Rows() => string.Join(" | ", debug.FrameRows.Select(r => r.Frame?.Name ?? $"[{r.Said(debug.Frames)}]"));
        Ui.WaitFor(() => debug.FrameRows.Count(r => r.Frame is null) == 2, () => $"the runs of .NET's frames folded, where the frames list shows {Rows()}");
        FrameRow sorting = debug.FrameRows[1];
        Assert.True(debug.FrameRows[0].Frame?.Name.Contains("lambda(", StringComparison.Ordinal) == true && sorting is { Frame: null, IsExpanded: false }
            && sorting.Folded.Count >= 2 && sorting.Said(debug.Frames).English == $"{sorting.Folded.Count} frames of .NET"
            && debug.FrameRows[2].Frame?.Source?.Name == "Program.cs" && debug.FrameRows[^1] is { Frame: null, IsExpanded: false },
            $"The frames list shows {Rows()}, where it shows the comparer, List.Sort's frames as one closed row of .NET's, Main, and the frames below Main as one");
        TreeList frames = window.DebugWindow.GetVisualDescendants().OfType<TreeList>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
        // Main's row begins with its type and name, its namespace, parameters and place in its tip; short of room its place goes, never its name.
        DapStackFrame main = debug.FrameRows[2].Frame!;
        string place = $"Program.cs:{main.Line}";
        frames.Width = Shown().Wants + 250;
        Ui.WaitFor(() => Shown().HasPlace, () => $"Main's row with room for its place to name it, where it reads {Shown()}");
        Assert.True(FrameRow.NameOf(main).English is "Program.Main" or "Program (top-level statements)" && Shown() is { Method: var named, HasPlace: true, Tip: var tip }
            && named == FrameRow.NameOf(main).Shown && tip == $"{FrameRow.WholeNameOf(main).Shown}\n{place}", $"Main's row reads {Shown()}, where the debugger names it {main.Name} at {place}");
        frames.Width = Shown().Wants + 60;
        Ui.WaitFor(() => !Shown().HasPlace, () => $"Main's row to give up its place in a list {frames.Bounds.Width} wide, where it reads {Shown()}");
        Assert.True(Shown().Whole && Shown().Tip?.EndsWith(place, StringComparison.Ordinal) == true, $"Short of room Main's row reads {Shown()}, where its name stands whole and its tip holds its place");
        frames.Width = double.NaN;
        Ui.Settle();

        (string? Method, bool Whole, double Wants, bool HasPlace, string? Tip) Shown()
        {
            ShrinkingRow row = Ui.Row(frames, debug.FrameRows[2]).GetVisualDescendants().OfType<ShrinkingRow>().First();
            TextBlock[] words = [.. row.Children.OfType<TextBlock>()];
            return (words[0].Text, !words[0].TextLayout.TextLines.Any(line => line.HasCollapsed), words[0].TextLayout.WidthIncludingTrailingWhitespace, !ShrinkingRow.HasGone(words[^1]),
                ToolTip.GetTip(row) as string);
        }
        Ui.Click(frames.ContainerFromItem(sorting)!);
        Ui.WaitFor(() => sorting.IsExpanded && debug.FrameRows.Count == 4 + sorting.Folded.Count, () => $"the click to open List.Sort's frames in place, where the list shows {Rows()}");
        Assert.True(debug.FrameRows.Skip(2).Take(sorting.Folded.Count).Select(r => r.Frame).SequenceEqual(sorting.Folded),
            $"Opened, the run shows {Rows()}, where its frames stand under it in the stack's order");
        Ui.ChooseFromMenu(frames, "Show All Frames");
        Ui.WaitFor(() => debug.ShowsAllFrames && debug.FrameRows.Select(r => r.Frame).SequenceEqual(debug.Frames), () => $"Show All Frames to list every frame, where it lists {Rows()}");
        Ui.ChooseFromMenu(frames, "Show All Frames");
        Ui.WaitFor(() => !debug.ShowsAllFrames && debug.FrameRows.Count(r => r.Frame is null) == 2, () => $"the runs folded again, where the list shows {Rows()}");
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Split('\n').Length == debug.Frames.Count, () => $"every frame on the clipboard, where it holds {Ui.Clipboard(window)}");
        List<string> rows = [];
        int at = 0;
        foreach (FrameRow row in FrameRow.Of(debug.Frames, null, all: false))
        {
            rows.Add(row.Frame is { } own ? $"{at}: {own.Name}" : $"{at}-{at + row.Folded.Count - 1}: {row.Said(debug.Frames).English}");
            at += row.Frame is null ? row.Folded.Count : 1;
        }
        Passenger.App.Mcp.DebugSnapshot answer = Assert.IsType<Passenger.App.Mcp.DebugSnapshot>(
            Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "an agent's answer at the stop", TimeSpan.FromMinutes(1)));
        Assert.True(answer.Frames.Count == rows.Count && answer.Frames.Zip(rows).All(pair => pair.First.StartsWith(pair.Second, StringComparison.Ordinal)),
            $"An agent's answer lists the frames as\n{string.Join('\n', answer.Frames)}\nwhere the Debug window folds them as\n{string.Join('\n', rows)}");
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

    private void The_breakpoints_window_adds_and_removes_exception_breakpoints_and_the_folder_keeps_them()
    {
        string settings = TestFolders.Create("settings-");
        try
        {
            MainWindow first = Keeping(settings);
            BreakpointsWindow breakpoints = OpenBreakpoints(first);
            AddException(first, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
            Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
            AddException(first, breakpoints, "ArgumentNull", "System.ArgumentNullException");
            Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException).GetVisualDescendants().OfType<CheckBox>().First());
            // A folder of no XAML or GDScript files lists neither's errors.
            Assert.Equal([ExceptionBreakpoint.AnyException, "System.InvalidOperationException", "System.ArgumentNullException"], breakpoints.Listed.Select(b => b.Location));
            Assert.DoesNotContain(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text is "XAML Binding Errors" or "GDScript Errors");
            // Each exception breakpoint's row says which exceptions it stops at, as its Suspend If does.
            foreach ((string type, string taken) in new[] { (ExceptionBreakpoint.AnyException, "thrown in any code and handled in external code or left unhandled"),
                ("System.InvalidOperationException", "thrown in any code and handled in external code or left unhandled"), ("System.ArgumentNullException", "thrown in any code and handled anywhere or left unhandled") })
            {
                Assert.True(Row(breakpoints, type).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == taken),
                    $"{type}'s row says {string.Join(" ", Row(breakpoints, type).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}, where it should say it stops at exceptions {taken}");
            }
            // In another language the folder's own exception breakpoint is named in it, in its row and over its properties.
            UiLanguage japanese = UiLanguage.Of("ja", LanguageSetting.Carried)!;
            UiLanguage.Put(japanese);
            try
            {
                Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException));
                string named = DebuggingWords.AnyExceptionName.In(japanese);
                string[] shown = [.. breakpoints.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text!)];
                Assert.True(shown.Count(t => t == named) == 2 && !shown.Contains(ExceptionBreakpoint.AnyException),
                    $"In Japanese the Breakpoints window read {string.Join(" | ", shown)}, where Any exception's row and the title over its properties say \"{named}\"");
            }
            finally
            {
                UiLanguage.Put(UiLanguage.English);
            }
            Assert.False(first.Debugger.Breakpoints.BindingErrors.Enabled, "XAML Binding Errors was on in a folder that never turned it on");
            BindingErrorBreakpoint turnedOn = first.Debugger.Breakpoints.BindingErrors;
            first.Debugger.Breakpoints.Update(turnedOn, enabled: true, turnedOn.Suspend, "$bindingError.Path == \"Name\"", turnedOn.HitCondition, turnedOn.LogMessage);
            Ui.Click(Button(breakpoints, "Done"));
            first.Close();

            MainWindow second = Keeping(settings);
            IReadOnlyList<ExceptionBreakpoint> kept = second.Debugger.Breakpoints.Exceptions;
            Assert.Equal([null, "System.InvalidOperationException", "System.ArgumentNullException"], kept.Select(e => e.Type));
            Assert.False(kept[0].Enabled);
            Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInExternalCode | ExceptionScenarios.Unhandled, kept[1].Scenarios);
            Assert.Equal(ExceptionScenarios.All, kept[2].Scenarios);
            BindingErrorBreakpoint bindings = second.Debugger.Breakpoints.BindingErrors;
            Assert.Equal((true, "$bindingError.Path == \"Name\""), (bindings.Enabled, bindings.Condition));

            breakpoints = OpenBreakpoints(second);
            Ui.Click(Row(breakpoints, "System.ArgumentNullException"));
            Ui.Press(second, "Delete");
            Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException));
            Ui.Press(second, "Delete");
            Assert.Equal([ExceptionBreakpoint.AnyException, "System.InvalidOperationException"], breakpoints.Listed.Select(b => b.Location));
            Ui.Press(second, "Escape");
            second.Close();

            MainWindow third = Keeping(settings);
            Assert.Equal([null, "System.InvalidOperationException"], third.Debugger.Breakpoints.Exceptions.Select(e => e.Type));
            Assert.True(third.Debugger.Breakpoints.BindingErrors.Enabled, "XAML Binding Errors was not kept on with the folder");
            third.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }
    }

    /// <summary>The window a person uses, keeping its folders' state in a store of its own, over Sum, on the server the last
    /// window on it left.</summary>
    private MainWindow Keeping(string settings)
    {
        sum.MarkUsed();
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(sum.Folder);
        Ui.Settle();
        window.OpenFile(Program);
        Ui.Settle();
        return window;
    }

    /// <summary>Run > Mute Breakpoints as the menu bar has it when it opens.</summary>
    private static NativeMenuItem MuteItem(MainWindow window) =>
        Ui.Submenu(window.MenuBar, "Run").Items.OfType<NativeMenuItem>().First(i => i.Header == "Mute Breakpoints");

    private static BreakpointsWindow OpenBreakpoints(MainWindow window)
    {
        Ui.Run(window, AppActions.ViewBreakpoints);
        return Assert.IsType<BreakpointsWindow>(window.Popup);
    }

    /// <summary>Adds an exception breakpoint as a person does: + in the Breakpoints window, part of the type's name typed, and
    /// Enter on the type it offers first, which is then the one chosen.</summary>
    private static ExceptionBreakpoint AddException(MainWindow window, BreakpointsWindow breakpoints, string typed, string type)
    {
        Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Add Breakpoint"));
        Ui.Choose(breakpoints.AddMenu, BreakpointsWindow.AddExceptions.English);
        window.KeyTextInput(typed);
        Ui.WaitFor(() => breakpoints.Offered.FirstOrDefault() == type, $"{type} offered first for \"{typed}\", not [{string.Join(", ", breakpoints.Offered.Take(5))}]");
        Ui.Press(window, "Enter");
        ExceptionBreakpoint added = Assert.IsType<ExceptionBreakpoint>(breakpoints.Chosen);
        Assert.Equal(type, added.Type);
        return added;
    }

    /// <summary>A breakpoint's row in the Breakpoints window, by how it is named there.</summary>
    private static ListBoxItem Row(BreakpointsWindow breakpoints, string location) =>
        breakpoints.GetVisualDescendants().OfType<ListBoxItem>().First(i => (i.Tag as Breakpoint)?.Location == location);

    /// <summary>One of the "Suspend If" boxes for the chosen exception breakpoint: its row's label and its
    /// own.</summary>
    private static CheckBox Scenario(BreakpointsWindow breakpoints, string row, string box)
    {
        TextBlock label = breakpoints.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == row && t.IsEffectivelyVisible);
        Grid grid = (Grid)label.Parent!;
        Panel boxes = grid.Children.OfType<Panel>().First(p => Grid.GetRow(p) == Grid.GetRow(label));
        return boxes.Children.OfType<CheckBox>().First(c => (string?)c.Content == box);
    }

    private static Button Button(Control within, string content) =>
        within.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == content && b.IsEffectivelyVisible);

    /// <summary>Waits for a top-level row of Variables to show a value; a failure says what the rows showed instead.</summary>
    private static void Shows(Passenger.App.ToolWindows.DebugModel view, string name, string value, string what)
    {
        try
        {
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Depth == 0 && r.Name == name && r.Value == value), what, TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            string shown = string.Join("; ", view.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}"));
            throw new TimeoutException($"{name} never showed {value}: the rows were {(shown.Length == 0 ? "none" : shown)}");
        }
    }

    /// <summary>Waits for a watch to show a value; a failure says what the watches showed instead.</summary>
    private static void Watched(Passenger.App.ToolWindows.DebugModel view, string expression, string value, string what)
    {
        try
        {
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression && r.Value == value), what, TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException)
        {
            string shown = string.Join("; ", view.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => $"{r.Name} = {r.Value}"));
            throw new TimeoutException($"{expression} never showed {value} as a watch: the watches were {(shown.Length == 0 ? "none" : shown)}");
        }
    }

    /// <summary>Whether the stop is at an InvalidOperationException of this message that the program's own top-level code
    /// catches, as its line says, naming them as top-level statements in the person's language too, never by the compiler's
    /// &lt;Main&gt;$.</summary>
    private static bool Caught(MainWindow window, string message) =>
        window.EditorArea.CodeEditor.LineAnnotations.FirstOrDefault(a => a.Look == LineAnnotationLook.ErrorOnGround) is { Text: { } said }
        && said.English == "InvalidOperationException (thrown, caught in Program (top-level statements))"
        && said.In(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!) is { } pseudo
        && pseudo.Contains("Program", StringComparison.Ordinal) && !pseudo.Contains("top-level statements", StringComparison.Ordinal)
        && window.Debugger.Stop?.Exception == $"InvalidOperationException: {message}";

    /// <summary>The exception the stop shown names, and the line it shows it at.</summary>
    private static (int Line, string Text)? Thrown(CodeEditor editor) =>
        editor.LineAnnotations.FirstOrDefault(a => a.Look == LineAnnotationLook.ErrorOnGround) is { Text: not null } thrown ? (thrown.Line, thrown.Text.English) : null;

    /// <summary>A stop where a local holds a string of megabytes shows the start of it in its row and in a hover, and
    /// Copy Value still has all of it.</summary>
    private void A_string_of_megabytes_shows_its_start_in_variables_and_a_hover_without_holding_the_window(MainWindow window)
    {
        string file = SelectCase(window, "big-string", "BigString.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine(n);"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the stop");
        long before = GC.GetAllocatedBytesForCurrentThread();
        WaitDebugging(window, () => Row(window, "big") is not null, "the string's row");
        Ui.Settle();
        long shown = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(shown < 16 << 20, $"Showing the stop's values allocated {shown >> 20} MB on the UI thread: the 8 MB string was laid out whole");
        Assert.Equal(4_000_002, Row(window, "big")!.Value.Length);

        // The rest begins the hover, whose card comes after its pause, counted from here.
        Ui.RestOn(editor, editor.Document.Snapshot.ToString().IndexOf("big.Length", StringComparison.Ordinal) + 1);
        before = GC.GetAllocatedBytesForCurrentThread();
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the hover card on big");
        Ui.Settle();
        long hovered = GC.GetAllocatedBytesForCurrentThread() - before;
        string card = window.Assist.HoverText!;
        Assert.True(card.StartsWith("big: {string} \"xxx", StringComparison.Ordinal) && card.Length < 2000,
            $"The hover card says {card.Length} characters, beginning \"{card[..Math.Min(40, card.Length)]}\"");
        Assert.True(hovered < 16 << 20, $"Showing the hover card allocated {hovered >> 20} MB on the UI thread: the string was laid out whole");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>An expression evaluated at a stop runs once, when it is asked: its result is that stop's, gone once the
    /// program goes on, never evaluated again at a later stop. At the next stop, a value set in Variables is the one
    /// the program goes on with.</summary>
    private void An_expression_evaluated_at_a_stop_runs_once_with_the_stop_and_a_value_set_in_variables_is_the_one_the_program_goes_on_with()
    {
        MainWindow window = Open();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "total") == "0", "the first stop");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("total += 100");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Result && r.Name == "total += 100" && r.Value == "100"), "the expression's result");
        Ui.WaitFor(() => Value(window, "total") == "100", "the value the expression set");

        // Two steps: the loop's own add once (101), and then nothing, the expression never run again.
        StepOver();
        Assert.True(Value(window, "total") == "101", $"After a step total was {Value(window, "total")}: the expression evaluated at the stop before ran again");
        Assert.DoesNotContain(view.Tree.Rows, r => r.Role == VariableRole.Result);
        // The value the step changed is marked so, in Variables and after its line; the one it left is not.
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.True(Row(window, "total") is { Changed: true } && Row(window, "i") is { Changed: false }
            && editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Changed && a.Text.English == "total: 101")
            && !editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Changed && a.Text.English.StartsWith("i: ", StringComparison.Ordinal)),
            $"After the step that added to total, the rows marked changed were [{string.Join(", ", view.Tree.Rows.Where(r => r.Changed).Select(r => r.Name))}] and the lines' "
            + $"[{string.Join(", ", editor.LineAnnotations.Where(a => a.Look == LineAnnotationLook.Changed).Select(a => a.Text.English))}], where total alone changed");
        // Its hover card's row shows it changed as Variables' row does; the keys back in the editor from the evaluate box.
        editor.Focus();
        Ui.Settle();
        VariablesList card = DebuggerHoverTests.Hover(window, "total += i");
        VariableNode hovered = Assert.Single(card.Tree.Rows);
        Ui.Settle();
        Assert.True(hovered is { Name: "total", Value: "101", Changed: true } && DrawnChanged(card, hovered, "101"),
            $"total's hover card showed {hovered.Name} = {hovered.Value}{(hovered.Changed ? ", marked changed but drawn otherwise, its reader's words " + ReadersWords(card, hovered) : ", unmarked")}, "
            + "where its row shows the step changed it as Variables' row does");
        StepOver();
        Assert.True(Value(window, "total") == "101", $"After a second step total was {Value(window, "total")}: the expression ran again");
        Assert.True(Row(window, "total") is { Changed: false }, "total was marked changed by a step that left it as it was");
        // Its row, drawn changed at the stop before, is drawn plain again, its container taken for the row anew.
        Ui.Settle();
        TextBlock keptValue = window.DebugWindow.VariablesList.ContainerFromItem(Row(window, "total")!)!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "101");
        Assert.True(window.DebugWindow.VariablesList.TryFindResource(TokenKeys.Debug_Changed, window.DebugWindow.VariablesList.ActualThemeVariant, out object? changedToken)
            && (keptValue.Foreground as Avalonia.Media.ISolidColorBrush)?.Color != ((Avalonia.Media.ISolidColorBrush)changedToken!).Color,
            "total's row kept the changed colour of the stop before, where the step left it as it was");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "i") == "2" && Value(window, "total") == "101", "the loop's next turn");
        ListBox list = window.DebugWindow.VariablesList;
        // The loop's count changed since the stop before, in the value's own colour and in what a reader hears of its row.
        VariableNode turn = view.Tree.Rows.First(r => r.Name == "i");
        Assert.True(turn.Changed && DrawnChanged(list, turn, "2"),
            $"The loop's count was not shown changed: {(turn.Changed ? "its row drew it otherwise, its reader's words " + ReadersWords(list, turn) : "not marked")}");
        VariableNode total = view.Tree.Rows.First(r => r.Name == "total");
        Control row = list.ContainerFromItem(total)!;
        Ui.Click(row, settle: false);
        Ui.Press(window, "F2");
        Assert.True(total.IsEditing);
        window.KeyTextInput("100");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "total") == "100", "the value set");
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => Value(window, "total") == "102", "the program to add to the value set, not the old one");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();

        void StepOver()
        {
            StopTimes? before = window.Debugger.LastStopTimes;
            Ui.Run(window, AppActions.StepOver);
            WaitDebugging(window, () => !ReferenceEquals(window.Debugger.LastStopTimes, before), "the step's stop and its locals");
        }

        // A row of values drawn changed: its value in the changed colour, and its reader's words saying so.
        static bool DrawnChanged(ListBox values, VariableNode row, string value) =>
            values.ContainerFromItem(row)?.GetVisualDescendants().OfType<ShrinkingRow>().FirstOrDefault() is { } drawn
            && values.TryFindResource(TokenKeys.Debug_Changed, values.ActualThemeVariant, out object? changed)
            && drawn.Children.OfType<TextBlock>().SingleOrDefault(t => t.Text == value)?.Foreground is Avalonia.Media.ISolidColorBrush shown
            && shown.Color == ((Avalonia.Media.ISolidColorBrush)changed!).Color
            && Avalonia.Automation.AutomationProperties.GetName(drawn) == $"{row.Name}, changed";

        static string? ReadersWords(ListBox values, VariableNode row) =>
            values.ContainerFromItem(row)?.GetVisualDescendants().OfType<ShrinkingRow>().FirstOrDefault() is { } drawn
                ? Avalonia.Automation.AutomationProperties.GetName(drawn) : "none, the row not drawn";
    }

    /// <summary>An element listed under a range (an array longer than a hundred, a row of a two-dimensional one) takes a
    /// value set in its row as any element does: the range's row is no step of the expression that reaches it. An array of
    /// ten million opens to ranges nested by powers of a hundred, no level over a hundred rows (#1431), and an element three
    /// ranges down takes a value set there too.</summary>
    private void A_value_set_on_an_element_listed_under_a_range_is_the_one_the_program_goes_on_with(MainWindow window)
    {
        string file = SelectCase(window, "range-set", "RangeSet.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "huge") is not null, "the stop before the line that writes them");

        TreeKeysCheck.Press(window, window.BottomPanel.Debug.Tree.Rows, Row(window, "numbers")!, "Variables");
        Assert.Equal(["[0..99]", "[100..199]", "[200..249]"], Opened(window, Row(window, "numbers")!).Select(r => r.Name));
        SetElement(window, "numbers", ["[100..199]"], "[150]", "7");
        SetElement(window, "grid", ["[1, ...]"], "[1, 0]", "5");

        VariableNode[] millions = Opened(window, Row(window, "huge")!);
        Assert.True(millions.Length == 10 && millions[0].Name == "[0..999999]" && millions[^1].Name == "[9000000..9999999]",
            $"huge opened to {millions.Length} rows, [{string.Join(", ", millions.Select(r => r.Name).Take(3))}, …], not ten ranges of a million");
        VariableNode[] tenThousands = Opened(window, millions[1]);
        Assert.True(tenThousands.Length == 100 && tenThousands[0].Name == "[1000000..1009999]" && tenThousands[^1].Name == "[1990000..1999999]",
            $"[1000000..1999999] opened to {tenThousands.Length} rows, from {tenThousands[0].Name} to {tenThousands[^1].Name}");
        VariableNode[] hundreds = Opened(window, tenThousands[23]);
        Assert.True(hundreds.Length == 100 && hundreds[45].Name == "[1234500..1234599]", $"[1230000..1239999] opened to {hundreds.Length} rows, its 46th {hundreds[45].Name}");
        SetElement(window, "huge", ["[1000000..1999999]", "[1230000..1239999]", "[1234500..1234599]"], "[1234567]", "9");

        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("set ", StringComparison.Ordinal),
            "the program to write the values");
        Assert.Contains("set 7 5 9", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        static VariableNode[] Opened(MainWindow window, VariableNode parent)
        {
            Task opened = window.BottomPanel.Debug.Tree.Expand(parent);
            Ui.WaitFor(() => opened.IsCompleted, $"{parent.Name}'s rows");
            return [.. parent.Children ?? []];
        }

        static void SetElement(MainWindow window, string local, string[] ranges, string element, string value)
        {
            VariableNode Child(VariableNode parent, string name) =>
                Opened(window, parent).FirstOrDefault(c => c.Name == name)
                    ?? throw new InvalidOperationException($"{parent.Name} has no row {name}: {string.Join(", ", (parent.Children ?? []).Select(c => c.Name))}");
            VariableNode top = Row(window, local)!;
            VariableNode row = Child(ranges.Aggregate(top, Child), element);
            ListBox list = window.DebugWindow.VariablesList;
            Ui.Click(Ui.Row(list, row), settle: false);
            Ui.Press(window, "F2");
            Assert.True(row.IsEditing, $"F2 on {local}'s {element} did not open its value for editing");
            window.KeyTextInput(value);
            Ui.Press(window, "Enter");
            Ui.WaitFor(() => Row(window, local) is { } again && again != top, "the variables shown again once the value was set");
        }
    }

    /// <summary>A base class's field that a derived class hides by its name takes a value set in its own row: the base's
    /// field changes, the derived one's stays as it was.</summary>
    private void A_value_set_on_a_hidden_base_field_changes_that_field_and_not_the_one_hiding_it(MainWindow window)
    {
        string file = SelectCase(window, "hidden-base", "HiddenBase.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "item") is not null, "the stop before the line that writes the counts");

        VariableNode item = Row(window, "item")!;
        // An object with nothing of its own to show names its type once.
        Assert.True((item.TypeLabel, item.Value) == ("", "{Derived}"), $"item shows as {item.TypeLabel}{item.Value}, where it names its type once");
        Task opened = window.BottomPanel.Debug.Tree.Expand(item);
        Ui.WaitFor(() => opened.IsCompleted, "item's rows");
        VariableNode[] counts = [.. (item.Children ?? []).Where(c => c.Name == "count")];
        Assert.True(counts.Select(c => c.Value).SequenceEqual(["2", "1"]), $"item lists its counts as {string.Join(", ", counts.Select(c => c.Value))}, not the derived 2 and the base's 1");
        // A field reads apart from the property beside it, by the badge a member's kind takes everywhere, and a private one stands back.
        VariableNode field = item.Children!.Single(c => c.Name == "total");
        VariableNode property = item.Children!.Single(c => c.Name == "Total");
        Assert.True((counts[0].MemberKind, counts[0].NotPublic, field.MemberKind, field.NotPublic, property.MemberKind, property.NotPublic)
            == (BadgeKind.Field, false, BadgeKind.Field, true, BadgeKind.Property, false),
            $"count read {counts[0].MemberKind} public {!counts[0].NotPublic}, total {field.MemberKind} public {!field.NotPublic}, Total {property.MemberKind} public {!property.NotPublic}");
        Ui.Settle();
        TextBlock[] fieldRow = [.. window.DebugWindow.VariablesList.ContainerFromItem(field)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
        TextBlock[] propertyRow = [.. window.DebugWindow.VariablesList.ContainerFromItem(property)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
        Assert.True(fieldRow[0].Text == "f" && fieldRow[1] is { Text: "total" } fieldName && fieldName.Classes.Contains(StyleClasses.Muted)
            && propertyRow[0].Text == "p" && propertyRow[1] is { Text: "Total" } propertyName && !propertyName.Classes.Contains(StyleClasses.Muted),
            $"The rows read [{string.Join(" ", fieldRow.Select(t => t.Text))}] and [{string.Join(" ", propertyRow.Select(t => t.Text))}], where the private field's badge is f "
            + "and its name muted and the property's badge is p");
        SetInRow(window, counts[1], "5");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("counts ", StringComparison.Ordinal),
            "the program to write the counts");
        Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("counts 5 2", StringComparison.Ordinal),
            $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where the base's count set to 5 leaves the derived one 2");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Under an interface local holding a struct, the property the interface declares takes a value set in its row,
    /// which reaches it through the interface, with no cast: the struct the local holds boxed is the one changed.</summary>
    private void A_value_set_on_an_interface_property_of_a_struct_held_through_the_interface_changes_the_held_struct(MainWindow window)
    {
        string file = SelectCase(window, "interface-struct", "InterfaceStruct.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "item") is not null, "the stop before the line that writes the side");

        VariableNode side = Member(window, "Side", 0);
        Assert.True(side.Expression == "item.Side", $"Side's row reaches it as {side.Expression}, where an IShape variable reaches it as item.Side");
        SetInRow(window, side, "7");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value on {side.Expression} was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("side ", StringComparison.Ordinal),
            "the program to write the side");
        Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("side 7", StringComparison.Ordinal),
            $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where Side set to 7 through the interface writes side 7");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>A HashSet's element, a dictionary entry's Value and a list's explicit interface implementation, each added to
    /// Watches from its row, evaluate there to the row's value; Raw View, a row the debugger adds and names in its own words,
    /// has Set Value, Add to Watches and Inspect greyed, each saying why.</summary>
    private void A_hashset_element_a_dictionary_entrys_value_and_an_explicit_interface_member_added_to_watches_evaluate(MainWindow window)
    {
        string file = SelectCase(window, "watch-members", "WatchMembers.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "names") is not null, "the stop before the line that writes the counts");
        List<string> added = [];
        try
        {
            string[][] paths = [["set", "[0]"], ["ages", "[\"Ada\"]", "Value"], ["names", "Raw View", "System.Collections.Generic.ICollection<T>.IsReadOnly"]];
            string[] values = ["7", "36", "false"];
            foreach ((string[] path, string value) in paths.Zip(values))
            {
                VariableNode row = Opened(window, path);
                Assert.True(row.Value == value, $"{string.Join(" > ", path)} reads {row.Value}, not {value}");
                string expression = row.Expression ?? throw new InvalidOperationException($"{string.Join(" > ", path)} has no expression: {row.NoExpression}");
                added.Add(expression);
                window.DebugWindow.VariablesList.SelectedItem = row;
                Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
                Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression), $"the watch of {expression}");
                VariableNode watch = window.BottomPanel.Debug.Tree.Rows.First(r => r.Role == VariableRole.Watch && r.Name == expression);
                Assert.True(watch.Value == value, $"{string.Join(" > ", path)} added to Watches as {expression}, which evaluates to {watch.Value}, not {value}");
            }

            VariableNode raw = Opened(window, "names", "Raw View");
            // The debugger's own row is named in its words, said in the person's language; Raw View is their English, an agent's.
            UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
            Assert.True(raw.NameWords?.In(pseudo) is { } pseudoName && pseudoName != raw.Name,
                $"Raw View's row reads {raw.NameWords?.In(pseudo) ?? "no words of the debugger's"} in the pseudo-locale, where the debugger's words name it there");
            window.DebugWindow.VariablesList.SelectedItem = raw;
            ContextMenu menu = window.DebugWindow.VariablesList.ContextMenu ?? throw new InvalidOperationException("Raw View's row has no menu");
            window.DebugWindow.VariablesList.RaiseEvent(new ContextRequestedEventArgs());
            Ui.Settle();
            MenuItem[] greyed = [.. menu.Items.OfType<MenuItem>().Where(item => item.Header is "Set Value…" or "Add to Watches" or "Inspect")];
            menu.Close();
            Ui.Settle();
            Assert.True(greyed.Length == 3 && greyed.All(item => !item.IsEnabled && ToolTip.GetTip(item) is string why && why == raw.NoExpression?.Shown && why.Length > 0),
                $"Raw View's Set Value, Add to Watches and Inspect are {string.Join(", ", greyed.Select(item => $"{item.Header} {(item.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(item) ?? "nothing"}"))}, where each is to be greyed saying why");
            RemoveWatches(window, [.. added]);
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, [.. added]);
        }
    }

    /// <summary>A HashSet's element, shown through the debugger's copy, has Set Value greyed saying why, F2 opening nothing,
    /// while Add to Watches and Inspect stay offered; a nullable struct's member under its Value, added to Watches from its
    /// row, evaluates there and takes a value set in its row, which the program goes on with.</summary>
    private void A_hashset_elements_set_value_is_greyed_saying_why_and_a_nullable_structs_member_is_watched_and_set(MainWindow window)
    {
        string file = SelectCase(window, "nullable-watch", "NullableWatch.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "place") is not null, "the stop before the line that writes the place");
        string? watched = null;
        try
        {
            VariableNode element = Opened(window, "set", "[0]");
            window.DebugWindow.VariablesList.SelectedItem = element;
            ContextMenu menu = window.DebugWindow.VariablesList.ContextMenu ?? throw new InvalidOperationException("The set's element has no menu");
            window.DebugWindow.VariablesList.RaiseEvent(new ContextRequestedEventArgs());
            Ui.Settle();
            MenuItem[] items = [.. menu.Items.OfType<MenuItem>().Where(item => item.Header is "Set Value…" or "Add to Watches" or "Inspect")];
            menu.Close();
            Ui.Settle();
            Assert.True(items is [{ IsEnabled: false } setValue, { IsEnabled: true }, { IsEnabled: true }] && ToolTip.GetTip(setValue) is string why && why == element.NoSetting && why.Length > 0,
                $"The set's element has {string.Join(", ", items.Select(item => $"{item.Header} {(item.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(item) ?? "nothing"}"))}, where Set Value is to be greyed saying why and the others offered");
            Ui.Click(Ui.Row(window.DebugWindow.VariablesList, element), settle: false);
            Ui.Press(window, "F2");
            Assert.False(element.IsEditing, "F2 on the set's element opened its value for editing, where a value set there changes only the debugger's copy");
            Assert.Equal(element.NoSetting, window.Status);

            VariableNode member = Opened(window, "place", "Value", "X");
            string expression = member.Expression ?? throw new InvalidOperationException($"place > Value > X has no expression: {member.NoExpression}");
            watched = expression;
            window.DebugWindow.VariablesList.SelectedItem = member;
            Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression), $"the watch of {expression}");
            VariableNode watch = window.BottomPanel.Debug.Tree.Rows.First(r => r.Role == VariableRole.Watch && r.Name == expression);
            Assert.True(watch.Value == "3", $"place > Value > X added to Watches as {expression}, which evaluates to {watch.Value}, not 3");
            SetInRow(window, Opened(window, "place", "Value", "X"), "10");
            Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value on {expression} was refused: {window.Status}");
            RemoveWatches(window, expression);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("place ", StringComparison.Ordinal), "the program to write the place");
            Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("place 2 10", StringComparison.Ordinal),
                $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where place's X set to 10 writes place 2 10");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            if (watched is not null)
            {
                RemoveWatches(window, watched);
            }
        }
    }

    /// <summary>The row reached by opening the frame's value named first, then each row named after it under the one before.</summary>
    private static VariableNode Opened(MainWindow window, params string[] path)
    {
        VariableNode row = Row(window, path[0]) ?? throw new InvalidOperationException($"The frame lists no {path[0]}");
        foreach (string name in path.Skip(1))
        {
            Task opened = window.BottomPanel.Debug.Tree.Expand(row);
            Ui.WaitFor(() => opened.IsCompleted, $"{row.Name}'s rows");
            row = row.Children?.FirstOrDefault(c => c.Name == name)
                ?? throw new InvalidOperationException($"{row.Name} lists {string.Join(", ", (row.Children ?? []).Select(c => c.Name))}, without {name}");
        }
        return row;
    }

    /// <summary>The <paramref name="index"/>th row named <paramref name="name"/> under item, its rows read afresh.</summary>
    private static VariableNode Member(MainWindow window, string name, int index)
    {
        VariableNode item = Row(window, "item")!;
        Task opened = window.BottomPanel.Debug.Tree.Expand(item);
        Ui.WaitFor(() => opened.IsCompleted, "item's rows");
        VariableNode[] named = [.. (item.Children ?? []).Where(c => c.Name == name)];
        Assert.True(named.Length > index, $"item lists {string.Join(", ", (item.Children ?? []).Select(c => c.Name))}, without a {name} at {index}");
        return named[index];
    }

    /// <summary>A pointer opens its memory as bytes, chosen by a click and by keys (paging past the page's edges, each choice
    /// heard, Copy taking it), and its target takes a value set in the expanded row; Memory says why it reads nothing in
    /// Refusals' words: an address unread or none, the program running, nothing debugged.</summary>
    private void A_value_set_on_what_a_pointer_points_at_is_the_one_the_program_goes_on_with(MainWindow window)
    {
        string file = SelectCase(window, "pointer-memory", "PointerMemory.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "*pointer = 17;"), 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "pointer") is not null, "the stop before changing the number");

        // From the value's card in the code first, then from its row in Variables.
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "*pointer = 17;"), window.EditorArea.CodeEditor.Document.Snapshot.GetLineText(LineIn(file, "*pointer = 17;")).IndexOf("pointer", StringComparison.Ordinal) + 1));
        Ui.Run(window, AppActions.QuickEvaluate);
        Ui.WaitFor(() => window.Assist.HoverValues?.Tree.Rows is [{ MemoryReference: not null }, ..], () => $"the pointer's card, not {DebuggerHoverTests.Shown(window.Assist.HoverValues)}");
        VariablesList card = window.Assist.HoverValues!;
        card.SelectedItem = card.Tree.Rows[0];
        Ui.ChooseFromMenu(card, VariablesList.ViewMemory.English);
        Ui.WaitFor(() => window.BottomPanel.Debug.IsMemoryShown, () => $"the memory of the card's value ({Ui.Said(window)})");
        Assert.Equal(card.Tree.Rows[0].Expression, window.DebugWindow.GetVisualDescendants().OfType<TextBox>().Single(text => text.Name == "memoryAddress").Text);
        window.BottomPanel.Debug.ShowTab(console: false);

        VariablesList variables = window.DebugWindow.VariablesList;
        VariableNode original = Row(window, "pointer")!;
        variables.SelectedItem = original;
        Ui.ChooseFromMenu(variables, VariablesList.ViewMemory.English);
        Assert.True(window.DockHost[ToolWindowIds.Debug].IsShown);
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        DebugMemoryView memory = window.DebugWindow.GetVisualDescendants().OfType<DebugMemoryView>().Single();
        TextBox address = memory.GetVisualDescendants().OfType<TextBox>().Single(text => text.Name == "memoryAddress");
        Button read = memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Go"));
        Assert.True(MemoryAddresses.TryParse(original.Value, out ulong pointerAddress), $"Invalid pointer address {original.Value}");
        string memoryAddress = MemoryAddresses.Show(pointerAddress);
        string beginning = $"{memoryAddress}  +00000";
        TextBlock? LineAt(string start) => memory.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.IsEffectivelyVisible
            && text.Inlines?.OfType<Avalonia.Controls.Documents.Run>().FirstOrDefault()?.Text?.StartsWith(start, StringComparison.Ordinal) == true);
        string TextAt(string start) => string.Concat(LineAt(start)?.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text) ?? []);
        bool Shows(string text) => memory.GetVisualDescendants().OfType<TextBlock>().Any(label => label.IsEffectivelyVisible && label.Text == text);
        EmptyState said = memory.GetVisualDescendants().OfType<EmptyState>().Single();
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the pointer's bytes at its address");
        Assert.Contains("*...ABCD", TextAt(beginning), StringComparison.Ordinal);
        TextBlock first = LineAt(beginning)!;
        // What the page shows is said over it, the bytes in the code class.
        TextBlock resolved = memory.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text?.StartsWith("Resolved ", StringComparison.Ordinal) == true);
        Assert.True(resolved.TranslatePoint(default, first)!.Value.Y < 0 && first.Classes.Contains(StyleClasses.Code),
            $"Memory says '{resolved.Text}' {(resolved.TranslatePoint(default, first)!.Value.Y < 0 ? "over" : "under")} its bytes, drawn {(first.Classes.Contains(StyleClasses.Code) ? "in" : "out of")} the code class, "
            + "where a page's summary stands over it and code takes the code class");
        Rect ascii = first.TextLayout.HitTestTextPosition(81);
        Rect nextAscii = first.TextLayout.HitTestTextPosition(82);
        Ui.Click(first, new Point((ascii.X + nextAscii.X) / 2, ascii.Center.Y));
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 4)), "the byte selected from the ASCII column");
        Ui.Press(window, "right");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 5)), "the next byte selected from the keyboard");
        Ui.Click(memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Next 256 bytes")));
        string following = MemoryAddresses.Show(pointerAddress + 256);
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal), "the next page of the buffer");
        Ui.Click(memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Previous 256 bytes")));
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the first page again");
        // Home, End, Copy and the pages by key, each choice heard; Left past the first byte reads the row before.
        List<(string Words, Avalonia.Automation.AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
        Rect firstByte = first.TextLayout.HitTestTextPosition(29);
        Ui.Click(first, firstByte.Center);
        Ui.WaitFor(() => Shows(memoryAddress), "the page's first byte clicked");
        Ui.Press(window, "end");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 15)), "the row's last byte chosen by End");
        Ui.Press(window, "home");
        Ui.WaitFor(() => Shows(memoryAddress) && heard.Any(h => h.Words == $"{memoryAddress}: 2A, *"),
            () => $"the row's first byte chosen by Home and heard, where a screen reader heard {AccessibilityTests.Said(heard)}");
        Ui.Press(window, Ui.Command("C"));
        Assert.Equal("2A", Ui.Clipboard(window));
        Ui.Press(window, "page_down");
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal) && Shows(following), "the next page by Page Down");
        Ui.Press(window, "page_up");
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal) && Shows(memoryAddress), "the first page by Page Up");
        Ui.Press(window, "left");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress - 1)), "the byte before the page's first by Left");

        address.Text = "0x0";
        Ui.Click(read);
        Ui.WaitFor(() => said.IsVisible && said.Text == Refusals.MemoryUnread(MemoryAddresses.Show(0)).Shown, () => $"an unreadable address to be reported, where Memory says {said.Text}");
        address.Text = "0xZZ";
        Ui.Click(read);
        Ui.WaitFor(() => said.IsVisible && said.Text == Refusals.NotAnAddress("0xZZ").Shown, () => $"what is no address to be refused, where Memory says {said.Text}");
        address.Text = "pointer + 1";
        Ui.Click(read);
        string offset = MemoryAddresses.Show(pointerAddress + 4);
        Ui.WaitFor(() => TextAt(offset).StartsWith($"{offset}  +00000  41 42 43 44", StringComparison.Ordinal), "the pointer expression's address");
        ListBox types = memory.GetVisualDescendants().OfType<ListBox>().Single();
        ToolDropDown endian = memory.GetVisualDescendants().OfType<ToolDropDown>().Single();
        CheckNumber("1145258561");
        endian.SelectedIndex = 1;
        CheckNumber("1094861636");
        endian.SelectedIndex = 0;

        void CheckNumber(string value)
        {
            types.ScrollIntoView(types.Items[4]!);
            Ui.WaitFor(() => Shows(value), () => $"Int32 to read {value}, with {string.Join(", ", types.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text))} shown",
                TimeSpan.FromSeconds(6));
        }
        address.Text = memoryAddress;
        Ui.Click(read);
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the same bytes by typed address");
        address.Text = "pointer";
        Ui.Click(read);
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the address followed by expression");

        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 2 }, "the next stop");
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  11 00 00 00", StringComparison.Ordinal), "the changed bytes after the stop");
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        Avalonia.Controls.Documents.Run changed = LineAt(beginning)!.Inlines!.OfType<Avalonia.Controls.Documents.Run>().First(run => run.Text == "11");
        Assert.True(memory.TryFindResource(TokenKeys.Debug_Changed, memory.ActualThemeVariant, out object? changeColour));
        Assert.Equal(Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(changeColour).Color,
            Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(changed.Foreground).Color);
        Assert.Contains(memory.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("1 changed since the previous stop", StringComparison.Ordinal) == true);

        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 3 }, "the pointer move");
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal), "the followed pointer to move to the new address");
        Assert.DoesNotContain(memory.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible
            && t.Text?.Contains("changed since the previous stop", StringComparison.Ordinal) == true);
        Control debuggerTab = window.DebugWindow.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(tab => Equals(tab.Content, "Debugger"));
        Ui.Click(debuggerTab);
        Assert.False(window.BottomPanel.Debug.IsMemoryShown);
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        Assert.StartsWith(following, TextAt(following), StringComparison.Ordinal);
        Ui.Click(debuggerTab);
        WaitDebugging(window, () => Row(window, "managed")?.MemoryReference is not null, "the managed array's address");
        VariableNode managed = Row(window, "managed")!;
        Assert.True(MemoryAddresses.TryParse(managed.MemoryReference, out ulong managedAddress));
        variables.SelectedItem = managed;
        Ui.ChooseFromMenu(variables, VariablesList.ViewMemory.English);
        Assert.Equal("managed", address.Text);
        Ui.WaitFor(() => TextAt(MemoryAddresses.Show(managedAddress)).Contains("D1 E2 F3 A4", StringComparison.Ordinal)
            || TextAt(MemoryAddresses.Show(managedAddress + 16)).Contains("D1 E2 F3 A4", StringComparison.Ordinal), "the managed array's bytes");
        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 4 }, "the array reference to become null");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text?.Contains("resolved to null", StringComparison.Ordinal) == true, "the previous array's bytes to give way to the null message");
        Assert.Null(LineAt(MemoryAddresses.Show(managedAddress)));
        Ui.Click(debuggerTab);
        WaitDebugging(window, () => Row(window, "pointer")?.MemoryReference?.Equals(following, StringComparison.OrdinalIgnoreCase) == true, "the pointer at the new stop");

        VariableNode pointer = Row(window, "pointer")!;
        Task opened = window.BottomPanel.Debug.Tree.Expand(pointer);
        Ui.WaitFor(() => opened.IsCompleted, "pointer's row");
        VariableNode pointedAt = Assert.Single(pointer.Children ?? []);
        Assert.Equal(("*pointer", "1432778632"), (pointedAt.Name, pointedAt.Value));
        SetInRow(window, pointedAt, "7");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("pointed ", StringComparison.Ordinal),
            "the program to write the number");
        Assert.Contains("pointed 7 7", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // Waiting for input, the program runs, and Memory says so as a step does; once it ends, that nothing is debugged.
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text == Refusals.NotPaused.Shown && said.Offered is null,
            () => $"Memory to say the running program is not paused, where it says {said.Text}, offering {said.Offered ?? "nothing"}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text == Refusals.NothingDebugged.Shown && said.Offered?.StartsWith("Debug", StringComparison.Ordinal) == true,
            () => $"Memory to say nothing is debugged and offer Debug, as the Debugger tab does, where it says {said.Text}, offering {said.Offered ?? "nothing"}");
    }

    /// <summary>Set Value as a person gives it: the row clicked, F2, the value typed and Enter, the variables shown again after.</summary>
    private static void SetInRow(MainWindow window, VariableNode row, string value)
    {
        VariableNode top = window.BottomPanel.Debug.Tree.Rows.First(r => r.Depth == 0);
        Ui.Click(Ui.Row(window.DebugWindow.VariablesList, row), settle: false);
        Ui.Press(window, "F2");
        Assert.True(row.IsEditing, $"F2 on {row.Name} did not open its value for editing");
        window.KeyTextInput(value);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0) is { } again && again != top, "the variables shown again once the value was set");
    }

    private void An_evaluation_that_could_not_be_stopped_leaves_the_program_paused_and_a_step_goes_on_once_it_returns(MainWindow window)
    {
        // A getter that reads input the program has not been given: an evaluation of it cannot be stopped, and runs on.
        string file = SelectCase(window, "unstoppable-eval", "UnstoppableEval.cs");
        int bodyLine = LineIn(file, "total += i;");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(bodyLine, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop in the loop");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;

        Evaluate(window, "Waits.Input");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "Waits.Input" && r.Value.Contains("could not be stopped", StringComparison.Ordinal)),
            "the debugger to give up on the evaluation");
        Assert.True(window.Debugger.Session?.State == DebugState.Paused, "The program was left running while the IDE showed it paused");
        Assert.Contains(new LineMark(bodyLine, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.NotEmpty(view.Frames);
        // The locals read after it are the stop's: the evaluation's frames, left on its thread above them, are not.
        Assert.True(Value(window, "i") == "1", $"After the evaluation Variables showed {string.Join(", ", view.Tree.Rows.Select(r => $"{r.Name} = {r.Value}"))}: the evaluation's frames were taken for the stop's");
        // No getter runs while it does, though what needs no code run in the program evaluates.
        Assert.True(Member(window, "counted", "Count").StartsWith("Implicit evaluation is disabled", StringComparison.Ordinal),
            "A getter ran while an evaluation that could not be stopped was held unfinished");
        Evaluate(window, "i + 1");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "i + 1"), "the sum evaluated");
        Assert.Equal("2", view.Tree.Rows.First(r => r.Name == "i + 1").Value);

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Running || window.Status?.StartsWith("Could not", StringComparison.Ordinal) == true,
            "the step to be taken");
        Assert.True(window.Debugger.Session?.State == DebugState.Running, $"The step was refused: {window.Status}");
        _ = window.Debugger.Session!.InputAsync("typed\n");
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(bodyLine + 1, LineMarkKind.ExecutionPoint)),
            "the step to end at the next line");
        Ui.WaitFor(() => Value(window, "total") == "1", "the stop's locals");
        // The program has gone on since, so getters run again.
        Assert.Equal("1", Member(window, "counted", "Count"));
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        static void Evaluate(MainWindow window, string expression)
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput(expression);
            Ui.Press(window, "Enter");
        }

        static string Member(MainWindow window, string local, string member)
        {
            VariableNode row = Row(window, local) ?? throw new InvalidOperationException($"Variables shows no {local}");
            Task opened = window.BottomPanel.Debug.Tree.Expand(row);
            Ui.WaitFor(() => opened.IsCompleted, $"{local}'s members");
            return row.Children?.FirstOrDefault(c => c.Name == member)?.Value
                ?? throw new InvalidOperationException($"{local} has no member {member}: {string.Join(", ", (row.Children ?? []).Select(c => c.Name))}");
        }
    }

    /// <summary>Continue pressed while a stop's values are still being read (a watch, a result and a ToString that each
    /// run 1.5 s in the program) shows the program running at once and sets it going before the evaluation under way
    /// ends: its other thread, which an evaluation at a stop holds, ticks while that evaluation still spins, and the
    /// evaluation ends in the program, which goes on from it to the next stop.</summary>
    private void Continue_pressed_while_a_stops_values_are_read_shows_the_program_running_at_once_and_sets_it_going(MainWindow window)
    {
        string temp = TestFolders.Create("continue-");
        string engineLog = Path.Combine(temp, "engine.log");
        string? kept = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable);
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, engineLog);
        // An evaluation here spins until the program is let go, however long the machine takes to press Continue.
        string? limit = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable);
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, "120000");
        bool held = false;
        try
        {
            ContinuePressedWhileValuesAreRead(window, temp);
            held = true;
        }
        catch (Exception stuck) when (stuck is TimeoutException or Xunit.Sdk.XunitException)
        {
            // Two counts of its other thread's, apart, say whether the program runs, is held or has ended.
            string ticks = Path.Combine(temp, "ticks.txt");
            string counted = Ui.Shared(ticks);
            Ui.Hold(TimeSpan.FromSeconds(1), "whether the program's other thread still counts");
            string log = Ui.Shared(engineLog);
            int from = Math.Max(log.IndexOf("is past its time", StringComparison.Ordinal), 0);
            throw new Xunit.Sdk.XunitException($"{stuck.Message}. {Debugged(window)}. The program counted {counted} ticks, {Ui.Shared(ticks)} a second on, and wrote the spins "
                + $"\"{Ui.Shared(Path.Combine(temp, "spins.txt")).ReplaceLineEndings("; ")}\". The engine's log{(from > 0 ? ", from an evaluation's first going past its time" : string.Empty)}:\n"
                + (from > 0 ? log[from..Math.Min(log.Length, from + 12_000)] : log[Math.Max(0, log.Length - 12_000)..]), stuck);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, kept);
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, limit);
            // A program still debugged holds the log on Windows: a delete refused there would stand in the failure's place.
            if (held)
            {
                TestFolders.Delete(temp);
            }
        }
    }

    private void ContinuePressedWhileValuesAreRead(MainWindow window, string temp)
    {
        string ticks = Path.Combine(temp, "ticks.txt");
        // Each spin's begin, and its end with the other thread's count of ticks as it began and as it ended.
        string spins = Path.Combine(temp, "spins.txt");
        string file = SelectCase(window, "continue-reading", "ContinueWhileReading.cs", $"\"{ticks}\" \"{spins}\"");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "total += i;"), 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the first stop's locals");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        try
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("slow.Getter");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Watched(view, "slow.Getter", "1500", "the slow watch");
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("slow.Getter + 1");
            Ui.Press(window, "Enter");
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Result && r.Value == "1501"), "the slow result");

            File.WriteAllText(spins + ".hold", string.Empty);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Stop is not null, "the second stop's frames");
            // Continue pressed while an evaluation spins, its thread alone running.
            WaitDebugging(window, () => Said("began") > Said("ended"), "an evaluation of the second stop's values under way");
            DebugSession session = window.Debugger.Session!;
            long before = Ticks();
            Assert.True(window.Perform(AppActions.Resume), $"Resume was refused at the stop: {window.Status}");
            Assert.True(session.State == DebugState.Running && !editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint)
                && window.Status?.Contains(": running", StringComparison.Ordinal) == true,
                $"Continue left the window showing the stop: the session was {session.State} and the status bar said \"{window.Status}\"");
            Ui.PumpUntil(() => Ticks() > before, "the program to run on", TimeSpan.FromSeconds(30));
            WaitDebugging(window, () => Value(window, "i") == "3", "the third stop's locals, once the evaluation left running had ended");
            Assert.Equal("3", Value(window, "total"));
            // The other thread ticks during a spin only once the program runs: at a stop the evaluation's thread runs alone.
            string[] ended = [.. Ui.Shared(spins).Split('\n').Where(l => l.StartsWith("ended ", StringComparison.Ordinal))];
            Assert.True(ended.Any(l => l.Split(' ') is [_, string from, string to] && long.Parse(to, System.Globalization.CultureInfo.InvariantCulture) > long.Parse(from, System.Globalization.CultureInfo.InvariantCulture)),
                $"No evaluation spun while the program ran on, each spin's ticks the same at its start and end: the debugger waited for the stop's evaluations before it let the program go ({string.Join("; ", ended)})");
            RemoveWatches(window, "slow.Getter");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, "slow.Getter");
        }

        long Ticks() => long.TryParse(Ui.Shared(ticks), out long n) ? n : 0;
        int Said(string word) => Ui.Shared(spins).Split('\n').Count(l => l.StartsWith(word, StringComparison.Ordinal));
    }

    /// <summary>A program debugged with Hot Reload and stopped at once finds the thread of Passenger's hook in it in its call
    /// of the system's receive, partway through nothing an evaluation there could need, and on macOS and Linux, where .NET's
    /// sockets have a thread of their own, no such thread in a program that made no socket.</summary>
    private void A_program_stopped_at_once_finds_the_hooks_thread_waiting_in_its_read_with_no_thread_of_its_beside_it(MainWindow window)
    {
        string hook = Passenger.UpdateHandlers.Wire.ThreadName;
        string file = SelectCase(window, "hook-thread", "HookThread.cs");
        int probeLine = LineIn(file, "Console.WriteLine(probe);");
        int sleptLine = LineIn(file, "Console.WriteLine(\"slept\");");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(probeLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(sleptLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        WaitDebugging(window, () => Value(window, "probe") == "probe 1", "the first stop's probe, its ToString evaluated there");
        DebugSession session = window.Debugger.Session!;
        IReadOnlyList<DapThread> all = Ui.Await(session.ThreadsAsync(), "the program's threads");
        DapThread hooked = all.FirstOrDefault(t => t.Name == hook)
            ?? throw new Xunit.Sdk.XunitException($"The hook's thread is not among the program's: {string.Join(", ", all.Select(t => t.Name))}");
        // The Debug window lists the program's threads but Passenger's own, the one stopped on marked and named alone, its id unsaid.
        ComboBox threads = window.DebugWindow.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, view.Threads));
        Ui.WaitFor(() => view.Threads.Count > 0 && view.StoppedThread == session.StoppedThread && threads.SelectedItem is DapThread, "the threads listed at the stop");
        string[] shown = [.. threads.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        Assert.True(view.Threads.All(t => t.Name != hook) && shown.Contains(ThreadWords.Main.Shown)
            && threads.GetVisualDescendants().OfType<RowIcon>().Any(i => i.DataKey == IconKeys.Pause && i.IsEffectivelyVisible),
            $"The threads list holds {string.Join(", ", view.Threads.Select(t => t.Name))} and shows [{string.Join(", ", shown)}] at the stop, where it leaves out {hook}, "
            + "names the main thread alone and marks it as the thread stopped on");
        IReadOnlyList<DapStackFrame> frames = Ui.Await(session.StackTraceAsync(hooked.Id), "the hook's thread's frames");
        // The topmost managed frame is the call into the system: what is above it, if shown, is the system's own.
        string called = frames.First(f => f.Name.Contains('!', StringComparison.Ordinal)).Name;
        string method = called[called.IndexOf('!', StringComparison.Ordinal)..];
        Assert.True(method.Contains("Receive", StringComparison.Ordinal) || method.Contains("recv", StringComparison.Ordinal),
            $"At a stop as Main began the hook's thread was not in its call of the system's receive, so a stop there catches it partway through what an evaluation may need: {Frames()}");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => editor.LineMarks.Contains(new LineMark(sleptLine, LineMarkKind.ExecutionPoint)), "the stop after the program slept");
        all = Ui.Await(session.ThreadsAsync(), "the threads at the second stop");
        Assert.False(!OperatingSystem.IsWindows() && all.Any(t => t.Name == ".NET Sockets"),
            $".NET's socket thread runs in a program that made no socket, started by the hook, where a stop can catch it starting: {string.Join(", ", all.Select(t => t.Name))}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        string Frames() => string.Join("; ", frames.Select(f => f.Name));
    }

    private void A_value_from_the_stop_before_a_step_opens_to_an_error_never_to_another_values_members(MainWindow window)
    {
        string file = SelectCase(window, "stale-value", "StaleValue.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Visit(visited);"), 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "inner") is not null, "the stop before the call");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        VariableNode stale = Row(window, "inner")!;
        Assert.True(stale.HasChildren);

        Ui.Run(window, AppActions.StepInto);
        Ui.WaitFor(() => Row(window, "inner") is null && Row(window, "visited") is not null, "the stop in the method called");
        // The row the last stop showed, opened as a click on it would: what it named is gone with that stop.
        Task opened = view.Tree.Expand(stale);
        Ui.WaitFor(() => opened.IsCompleted, "the row's members to be asked for");
        Assert.DoesNotContain(stale.Children ?? [], c => c.Name == "VisitedField");
        VariableNode refused = Assert.Single(stale.Children ?? []);
        Assert.Equal(VariableRole.Error, refused.Role);
        Assert.Contains("earlier stop", refused.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(view.Tree.Rows, r => r.Parent == stale);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Running && view.Tree.Rows.Count == 0 && view.Frames.Count == 0,
            "the last stop's frames and values to be cleared while the program runs");
        Assert.Null(view.SelectedFrame);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>The middle of a line's number in the gutter, in the window's coordinates.</summary>
    private static Point Gutter(MainWindow window, CodeEditor editor, int line)
    {
        Point bottom = editor.GutterPoint(line);
        return editor.TranslatePoint(new Point(bottom.X / 2, bottom.Y - 8), window)!.Value;
    }

    /// <summary>Where a line's execution arrow is drawn, right of its number, in the window's coordinates.</summary>
    private static Point Arrow(MainWindow window, CodeEditor editor, int line) =>
        editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Marks, line), window)!.Value;

    /// <summary>A top-level row of the Variables view, by name.</summary>
    internal static string? Value(MainWindow window, string name) => Row(window, name)?.Value;

    private static VariableNode? Row(MainWindow window, string name) =>
        window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == name);

    /// <summary>The words a list's row for an item draws, each of its texts in turn.</summary>
    private static string Drawn(ListBox list, object item) => string.Join(" ", Ui.Row(list, item).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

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

    /// <summary>A breakpoint set while the debugger still waits for the program's runtime (here held at its start, a
    /// diagnostic port of the test's own), the first in a file of its own, reaches the program once it runs and stops
    /// it.</summary>
    private void A_breakpoint_set_while_debugging_starts_reaches_the_program_and_stops_it(MainWindow window)
    {
        SelectCase(window, "held-start", "HeldStart.cs");
        string other = cases.FilePath("HeldStartOther.cs");
        int otherLine = LineIn(other, "Console.WriteLine");
        using Debugging.Helpers.StartHold hold = new();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum held",
            Project = cases.ProjectPath,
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

    /// <summary>A library built apart with its sources embedded in its PDB, on no disk, in a folder named as another project's
    /// assembly, which a third project references: Force Step Into its method from a program referencing it stops in its code
    /// as the debugger holds it, read-only, read for the program's project, never that third's, so Go to Declaration leads
    /// to what the library declares in another file and Find Usages lists the program's call.</summary>
    private void A_librarys_embedded_code_a_step_stops_in_is_read_for_the_project_referencing_its_assembly()
    {
        string folder = fixtures.EmbeddedFolder;
        string program = Path.Combine(folder, "Viewer", "Program.cs");
        string decoy = Path.Combine(folder, "Viewer", "Viewer", "Program.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            window.OpenFile(program);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(1, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            StartDebugging(window);
            DebugSession session = window.Debugger.Session!;
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 }, "the stop at the call of the library's method");
            Ui.Run(window, AppActions.ForceStepInto);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 } && window.EditorArea.Active?.Name == "Circle.cs", "Force Step Into's stop in the library's Area");
            Passenger.App.Workspace.OpenDocument embedded = window.EditorArea.Active!;
            Assert.True(embedded is { IsDecompiled: true, Text.IsReadOnly: true }, $"Force Step Into the library's Area showed {embedded.Path}, not its embedded code, read-only");

            // Read for the program's project, which references the library, never Helpers, which references an assembly named Tools.
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the solution");
            Ui.PlaceAfter(editor, "Units.Squ");
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "Units.cs" && editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("Squared", StringComparison.Ordinal),
                () => $"Go to Declaration on Units.Squared in the library's embedded {embedded.Name} to land on its declaration in Units.cs, where the window shows "
                    + $"{window.EditorArea.Active?.Path}:{editor.CaretPosition.Line + 1}, saying {window.Status}");
            window.EditorArea.Activate(embedded);
            Ui.PlaceAfter(editor, "public double Are");
            Ui.FindUsagesAtCaret(window);
            string called = PathNames.Canonical(program);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage?.Path == called),
                () => $"Find Usages of Area in the library's embedded {embedded.Name} to list the program's call, where it lists "
                    + $"{string.Join(", ", window.Find.Rows.Select(r => r.Usage?.Path).OfType<string>().Distinct().Select(Path.GetFileName))}, saying {window.Status}");
            // Its exception's card names the frame's file from the open folder, a link to the file the frame names.
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.ExceptionCardLinks.Count > 0, () => $"the exception's card, its frame a link: {window.ExceptionCardText ?? "no card"}");
            string place = $"{Path.Combine("Viewer", "Program.cs")}:line 4";
            Assert.Equal(place, ((TextBlock)Assert.Single(window.ExceptionCardLinks).Content!).Text);
            Ui.Click(window.ExceptionCardLinks[0]);
            Ui.Settle();
            // The window names a file by its canonical path, which the test's own, made through TMPDIR's /var on macOS, may not be.
            Assert.True(window.EditorArea.Active?.Path is { } opened && PathNames.Same(opened, PathNames.Canonical(program)) && editor.CaretPosition.Line == 3
                && !window.EditorArea.Documents.Any(d => d.Path is { } path && PathNames.Same(path, PathNames.Canonical(decoy))),
                $"The card's link to {place} opened {window.EditorArea.Active?.Path} at line {editor.CaretPosition.Line + 1}, where the frame names {program}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A breakpoint set where Go to Declaration opened a library's method, before the program was ever debugged, binds
    /// once the library loads and stops the program in that method: in a source the library's symbols carry, and in the language
    /// server's decompile of one without symbols, each time at the line asked for.</summary>
    private void A_breakpoint_set_in_a_librarys_file_Go_to_Declaration_opened_stops_the_program_there()
    {
        MainWindow window = Ui.OpenFolder(fixtures.EmbeddedFolder, languageServer: true);
        try
        {
            string program = PathNames.Canonical(Path.Combine(fixtures.EmbeddedFolder, "Viewer", "Program.cs"));
            window.OpenFile(program);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the solution");
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            (LineBreakpoint Set, string Code)[] set = [Declared("circle.Are", "return Units.Squared"), Declared("Console.WriteL", "Out.WriteLine(value);")];
            StartDebugging(window);
            DebugSession session = window.Debugger.Session!;
            for (int i = 0; i < set.Length; i++)
            {
                int stops = i + 1;
                WaitDebugging(window, () => session.State == DebugState.Ended || session is { State: DebugState.Paused } && session.Stops == stops, $"the stop at {set[i].Code}");
                Assert.True(session.State == DebugState.Paused && set[i].Set.Status == BreakpointStatus.Bound,
                    $"The breakpoint at {set[i].Code} of {set[i].Set.Path} is {set[i].Set.Status}, saying {set[i].Set.Message?.English ?? "nothing"}, the program {session.State}");
                Ui.WaitFor(() => window.EditorArea.Active is { } shown && window.EditorArea.CodeEditor.LineMarks.FirstOrDefault(m => m.Kind == LineMarkKind.ExecutionPoint) is { Line: var at }
                    && shown.Text.Snapshot.GetLineText(at).Contains(set[i].Code, StringComparison.Ordinal),
                    () => $"the stop shown at {set[i].Code}, not in {window.EditorArea.Active?.Path}");
                Ui.Run(window, AppActions.Resume);
            }
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

            (LineBreakpoint, string) Declared(string used, string code)
            {
                window.EditorArea.Activate(opened);
                CodeEditor editor = window.EditorArea.CodeEditor;
                Ui.PlaceAfter(editor, used);
                Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
                Ui.WaitFor(() => window.EditorArea.Active is { IsDecompiled: true }, () => $"{used}'s declaration, not {window.Status}");
                Passenger.App.Workspace.OpenDocument library = window.EditorArea.Active!;
                int line = Enumerable.Range(editor.CaretPosition.Line, library.Text.Snapshot.LineCount - editor.CaretPosition.Line)
                    .First(l => library.Text.Snapshot.GetLineText(l).Contains(code, StringComparison.Ordinal));
                window.Debugger.Breakpoints.Toggle(library.Path, line);
                return (Assert.Single(window.Debugger.Breakpoints.In(library.Path)), code);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A window on the folder with its Program.cs open: on Sum, the server the last window on it left, never saving
    /// what the test types, so the build stays the one the files were built into; on the test's own folder, with no C#
    /// language server unless the test applies its edits to the program (<paramref name="hotReload"/>), which the server
    /// works out, or goes on through code (<paramref name="languageServer"/>), since the debugger and the file's own parse
    /// answer the rest.</summary>
    private MainWindow Open(bool hotReload = false, bool languageServer = false)
    {
        if (fresh is null && scratchFolder is null)
        {
            sum.MarkUsed();
            return sum.Open(Program, languageServer: hotReload || languageServer);
        }
        MainWindow window = Ui.OpenFolder(Folder, languageServer: hotReload || languageServer);
        window.OpenFile(Program);
        Ui.Settle();
        return window;
    }

    /// <summary>A window on the shared multi-case project, never saving edits so UpToDate skips rebuilding across cases.</summary>
    private MainWindow OpenCases()
    {
        cases.MarkUsed();
        return Ui.OpenFolder(cases.Folder, languageServer: false, autosaves: false);
    }

    /// <summary>Selects a case of <see cref="Cases"/> as the window's "Sum" configuration and opens its source file.</summary>
    private string SelectCase(MainWindow window, string name, string fileName, string extraArgs = "") =>
        SelectCase(cases, window, name, fileName, extraArgs);

    /// <summary>Selects a case of <paramref name="project"/> as the window's "Sum" configuration and opens its source file.</summary>
    internal static string SelectCase(Cases project, MainWindow window, string name, string fileName, string extraArgs = "")
    {
        string file = project.FilePath(fileName);
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration
        {
            Name = "Sum",
            Project = project.ProjectPath,
            Arguments = extraArgs.Length == 0 ? name : $"{name} {extraArgs}",
        }], "Sum");
        window.OpenFile(file);
        Ui.Settle();
        return file;
    }

    /// <summary>Zero-based index of the first line in <paramref name="file"/> containing <paramref name="marker"/>.</summary>
    internal static int LineIn(string file, string marker)
    {
        int line = Array.FindIndex(File.ReadAllLines(file), text => text.Contains(marker, StringComparison.Ordinal));
        Assert.True(line >= 0, $"No line in {Path.GetFileName(file)} holds \"{marker}\"");
        return line;
    }

    /// <summary>Zero-based column of <paramref name="marker"/> on zero-based <paramref name="line"/> of <paramref name="file"/>.</summary>
    internal static int ColumnIn(string file, int line, string marker)
    {
        int column = File.ReadAllLines(file)[line].IndexOf(marker, StringComparison.Ordinal);
        Assert.True(column >= 0, $"Line {line + 1} of {Path.GetFileName(file)} does not hold \"{marker}\"");
        return column;
    }

    /// <summary>Removes each named watch row currently shown in the Debug window's variables list.</summary>
    private static void RemoveWatches(MainWindow window, params string[] names)
    {
        foreach (string name in names)
        {
            if (window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Role == VariableRole.Watch && r.Name == name) is { } row)
            {
                window.DebugWindow.VariablesList.SelectedItem = row;
                Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Remove Watch");
                Ui.WaitFor(() => !window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == name), $"the watch {name} removed");
            }
        }
    }

    /// <summary>Leaves a shared window with no session, popup, watch, breakpoint, snapshot, or unsaved edit.</summary>
    private static void ResetWindow(MainWindow window)
    {
        RemoveWatches(window, [.. window.BottomPanel.Debug.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Name).Distinct(StringComparer.Ordinal)]);
        if (window.Debugger.IsDebugging)
        {
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        if (window.IsPopupOpen || window.ExceptionCardShown is not null)
        {
            Ui.Press(window, "Escape");
        }
        window.Debugger.Breakpoints.Clear();
        window.BottomPanel.Debug.Snapshots.Clear();
        window.BottomPanel.Debug.ShowSnapshot(null);
        foreach (Passenger.App.Workspace.OpenDocument document in window.EditorArea.Documents.ToList())
        {
            if (document.IsModified)
            {
                document.Reload(overUnsaved: true);
            }
        }
        window.BottomPanel.Debug.ShowTab(console: false);
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    /// <summary>Debug, as Alt+F5 starts it, its build and the debugger's start landed: one that was refused fails here with
    /// the status bar's words, not in a wait for a program that never ran.</summary>
    internal static void StartDebugging(MainWindow window)
    {
        Ui.Run(window, AppActions.Debug);
        Assert.True(window.Debugger.Session is not null, $"Debug did not start the program: {Ui.Said(window)}");
    }

    /// <summary>Waits as <see cref="Ui.WaitFor"/> does for what a program being debugged does; one that never comes says
    /// how the debugging stood.</summary>
    internal static void WaitDebugging(MainWindow window, Func<bool> condition, string what, TimeSpan? limit = null)
    {
        try
        {
            Ui.WaitFor(condition, what, limit);
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}. {Debugged(window)}", waited);
        }
    }

    /// <summary>The id a program being debugged wrote to a file as it began, saying how the debugging stood when none came.</summary>
    private static int Running(MainWindow window, string file)
    {
        try
        {
            return Processes.WrittenId(file, "the program to run under the debugger");
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}. {Debugged(window)}", waited);
        }
    }

    /// <summary>The debugging as the window shows it: the session's state, the status bar and the end of the Debug console.</summary>
    private static string Debugged(MainWindow window)
    {
        string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        Passenger.App.ToolWindows.DebugModel debug = window.BottomPanel.Debug;
        return $"The session is {window.Debugger.Session?.State.ToString() ?? "not started"}, its debugger {(window.Debugger.Session is { } session && DotnetProcesses.Runs(session.AdapterProcessId) ? "running" : "gone")}, "
            + $"the Debug window {(window.DockHost.IsShown(ToolWindowIds.Debug) ? "shown" : "hidden")} on its {(debug.IsConsoleShown ? "Console" : debug.IsMemoryShown ? "Memory" : "Debugger")} page, "
            + $"its rows {string.Join(", ", debug.Tree.Rows.Take(12).Select(r => $"{r.Name} = {r.Value}"))}, the status bar says \"{window.Status}\" "
            + $"and the console ends \"{console[Math.Max(0, console.Length - 400)..]}\"";
    }

    /// <summary>A file written into the shared scratch folder, or a fresh folder when changing Sum.csproj.</summary>
    private string Write(string relative, string text)
    {
        if (fresh is null && relative.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            return TestFolders.Write(PathNames.Canonical(Fresh()), relative, text);
        }
        return TestFolders.Write(PathNames.Canonical(fresh ?? (scratchFolder ??= scratch.Take())), relative, text);
    }

    /// <summary>A window on <see cref="Sleeper"/> with its Program.cs open, which never saves what the test types, a
    /// configuration of its own (named apart from the project's generated one) giving the program the file to write its id
    /// to; with a C# language server of its own that ends with the window (<paramref name="languageServer"/>), or none.</summary>
    private MainWindow OpenSleeper(string started, bool languageServer)
    {
        sleeper.MarkUsed();
        string project = PathNames.Canonical(sleeper.Folder);
        MainWindow window = Ui.OpenFolder(sleeper.Folder, autosaves: false, languageServer: languageServer);
        window.OpenFile(Path.Combine(project, "Program.cs"));
        Ui.Settle();
        window.SetConfigurations([new Passenger.App.Run.RunConfiguration { Name = "Sleeper writing its id", Project = Path.Combine(project, "Sleeper.csproj"), Arguments = $"\"{started}\"" }], "Sleeper writing its id");
        return window;
    }

    /// <summary>A program that writes its id to the file its argument names, says so on its second line, where a breakpoint
    /// stops it, and sleeps for ever: the tests that end such a program share it, built once.</summary>
    public sealed class Sleeper : SharedProject
    {
        private bool used;

        public Sleeper()
            : base("debug-sleeper-")
        {
            File.WriteAllText(PathOf("Sleeper.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            File.WriteAllText(PathOf("Program.cs"), "File.WriteAllText(args[0], Environment.ProcessId.ToString());\nConsole.WriteLine(\"stopped here\");\nThread.Sleep(Timeout.Infinite);\n");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }
    }

    /// <summary>Sum as written, a loop adding one to three and the total printed, which the tests that leave it so share.</summary>
    public sealed class Sum : SharedProject
    {
        private bool used;

        public Sum()
            : base("debug-")
        {
            WriteTo(Folder);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }

        public static void WriteTo(string folder)
        {
            File.WriteAllText(Path.Combine(folder, "Sum.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            WriteProgramTo(folder);
        }

        public static void WriteProgramTo(string folder) =>
            File.WriteAllText(Path.Combine(folder, "Program.cs"),
                "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += i;\n}\nConsole.WriteLine($\"total {total}\");\n");
    }

    /// <summary>One restored Sum project whose build stays warm across tests that rewrite Program.cs or add source files
    /// without changing Sum.csproj.</summary>
    public sealed class Scratch : IAsyncLifetime
    {
        private string? folder;

        public string Folder => folder ?? throw new InvalidOperationException("The scratch Sum fixture was not initialized");

        public async ValueTask InitializeAsync()
        {
            string made = TestFolders.Unowned("debug-scratch-");
            await TestFolders.PrepareAsync(() =>
            {
                Sum.WriteTo(made);
                return Restore.RunAsync(made);
            }, made);
            folder = made;
        }

        public ValueTask DisposeAsync()
        {
            if (folder is not null)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        /// <summary>Resets the scratch folder back to Sum as written while keeping its restore and runtime outputs intact,
        /// clearing compiled outputs so MSBuild always recompiles the test's sources.</summary>
        public string Take()
        {
            string root = Folder;
            foreach (string file in Directory.EnumerateFiles(root))
            {
                if (!Path.GetFileName(file).Equals("Sum.csproj", StringComparison.Ordinal))
                {
                    DeleteFile(file);
                }
            }
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (!name.Equals("bin", StringComparison.Ordinal) && !name.Equals("obj", StringComparison.Ordinal))
                {
                    TestFolders.Delete(directory);
                }
            }
            string objTfm = Path.Combine(root, "obj", "Debug", TestProjects.Framework);
            string binTfm = Path.Combine(root, "bin", "Debug", TestProjects.Framework);
            foreach (string stale in (string[])[
                Path.Combine(objTfm, "Sum.dll"),
                Path.Combine(objTfm, "Sum.pdb"),
                Path.Combine(objTfm, "ref", "Sum.dll"),
                Path.Combine(objTfm, "refint", "Sum.dll"),
                Path.Combine(objTfm, "Sum.csproj.CoreCompileInputs.cache"),
                Path.Combine(objTfm, "Sum.csproj.FileListAbsolute.txt"),
                Path.Combine(binTfm, "Sum.dll"),
                Path.Combine(binTfm, "Sum.pdb"),
            ])
            {
                DeleteFile(stale);
            }
            Sum.WriteProgramTo(root);
            return root;
        }

        private static void DeleteFile(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }
            bool deleted = Waiting.Until(() =>
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }, TimeSpan.FromSeconds(5));
            if (!deleted && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>One restored console project holding all non-mutating debugger test cases, dispatched by args[0] so
    /// Passenger's UpToDate check skips rebuilding after the first build.</summary>
    public sealed class Cases : SharedProject
    {
        private bool used;

        public Cases()
            : base("debug-cases-")
        {
            File.WriteAllText(PathOf("Cases.csproj"),
                TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>"));
            File.WriteAllText(PathOf("Program.cs"), """
                switch (args[0])
                {
                    case "auditor": CaseAuditor.Runner.Run(); break;
                    case "silent": CaseSilent.Runner.Run(); break;
                    case "branches": CaseBranches.Runner.Run(); break;
                    case "hover": CaseHover.Runner.Run(); break;
                    case "held-start": CaseHeldStart.Runner.Run(); break;
                    case "bad-ex-cond":
                        for (int turn = 1; turn <= 2; turn++)
                        {
                            try
                            {
                                throw new InvalidOperationException($"operation {turn}");
                            }
                            catch (InvalidOperationException)
                            {
                            }
                        }
                        Console.WriteLine("done");
                        break;
                    case "mute":
                        for (int turn = 1; turn <= 2; turn++)
                        {
                            Console.WriteLine($"turn {turn}");
                            try
                            {
                                throw new InvalidOperationException($"turn {turn}");
                            }
                            catch (InvalidOperationException)
                            {
                            }
                            Console.WriteLine($"passed {turn}");
                            Console.ReadLine();
                        }
                        break;
                    case "temporary-bp": CaseTemporaryBp.Runner.Run(); break;
                    case "method-bp": CaseMethodBp.Run(); break;
                    case "snapshot-point": CaseSnapshotPoint.Runner.Run(); break;
                    case "unplaced-catch": CaseUnplacedCatch.Runner.RunAsync().GetAwaiter().GetResult(); break;
                    case "cond-recorded": CaseCondRecorded.Runner.Run(); break;
                    case "long-recording": CaseLongRecording.Runner.Run(); break;
                    case "no-recorder": CaseNoRecorder.Runner.Run(); break;
                    case "smart-if": CaseSmartIf.Runner.Run(); break;
                    case "long-ex-card": CaseLongExceptionCard.Runner.Run(); break;
                    case "scroll-view": CaseScrollView.Runner.Run(); break;
                    case "range-set": CaseRangeSet.Runner.Run(); break;
                    case "hidden-base": CaseHiddenBase.Runner.Run(); break;
                    case "interface-struct": CaseInterfaceStruct.Runner.Run(); break;
                    case "watch-members": CaseWatchMembers.Runner.Run(); break;
                    case "nullable-watch": CaseNullableWatch.Runner.Run(); break;
                    case "pointer-memory": CasePointerMemory.Pointing.Run(); break;
                    case "big-string": CaseBigString.Runner.Run(); break;
                    case "stale-value": CaseStaleValue.Runner.Run(); break;
                    case "marked-object": CaseMarkedObject.Runner.Run(); break;
                    case "locked-watch": CaseLockedWatch.Runner.Run(); break;
                    case "unstoppable-eval": CaseUnstoppableEval.Runner.Run(); break;
                    case "continue-reading": CaseContinueWhileReading.Runner.Run(args[1], args[2]); break;
                    case "hook-thread": CaseHookThread.Runner.Run(); break;
                    case "console-input-pause": CaseConsoleInputPause.Runner.Run(); break;
                    case "coloured-lines": CaseColouredLines.Runner.Run(); break;
                    case "debug-trace-burst": CaseDebugTraceBurst.Runner.Run(); break;
                    case "needs-terminal": CaseNeedsTerminal.Runner.Run(); break;
                    case "child-process": CaseChildProcess.Runner.Run(); break;
                }

                """);
            WriteCase("Silent.cs", """
                namespace CaseSilent;

                public static class Runner
                {
                    public static void Run()
                    {
                        long turns = 0;
                        while (true)
                        {
                            Thread.Sleep(10);
                            turns++;
                        }
                    }
                }

                """);
            WriteCase("Auditor.cs", """
                namespace CaseAuditor;

                public static class Runner
                {
                    public static void Run()
                    {
                        Thread auditor = new(Audit) { Name = "Auditor" };
                        auditor.Start();
                        auditor.Join();

                        static void Audit()
                        {
                            int audited = 1;
                            Console.WriteLine(audited);
                        }
                    }
                }

                """);
            WriteCase("Branches.cs", """
                namespace CaseBranches;

                public static class Runner
                {
                    public static void Run()
                    {
                        int mode = 2;
                        string name = "tea"; Base hidden = new Derived();
                        if (hidden.Status > 0)
                        {
                            name += " shown";
                        }
                        else
                        {
                            name += " hidden";
                        }
                        if (mode > 1)
                        {
                            name = "coffee";
                        }
                        else
                        {
                            name = "water";
                        }
                        switch (mode)
                        {
                            case 1:
                                name += " one";
                                break;
                            case 2:
                                name += " two";
                                break;
                            default:
                                name += " many";
                                break;
                        }
                        float x = 16777216f;
                        if (x + 1f == 16777216f)
                        {
                            name += " rounded";
                        }
                        else
                        {
                            name += " exact";
                        }
                        uint u = uint.MaxValue;
                        if ((double)u > 1e10)
                        {
                            name += " huge";
                        }
                        int doubled = mode * 2;
                        if (Count(mode) > 5)
                        {
                            name += " big";
                        }
                        else
                        {
                            name += " small";
                        }
                        if (Check(mode))
                        {
                            Console.WriteLine("checked");
                        }
                        else
                        {
                            Console.WriteLine("not");
                        }
                        Console.WriteLine($"{name} {doubled} {PricedAsync(mode + 1).GetAwaiter().GetResult()}");

                        static bool Check(int value) => value > 0;
                        static int Count(int value) => value * 3;
                        static async Task<decimal> PricedAsync(int count)
                        {
                            decimal unit = 2.50m;
                            decimal total = unit * count;
                            Level level = count > 2 ? Level.High : Level.Low;
                            int? spare = count;
                            await Task.Yield();
                            return total + spare.Value + (int)level;
                        }
                    }
                }

                class Base
                {
                    public int Status = 1;
                }

                class Derived : Base
                {
                    public new int Status = -1;
                }

                enum Level
                {
                    Low,
                    High,
                }

                """);
            WriteCase("Hover.cs", """
                namespace CaseHover;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }

                        Console.WriteLine($"total {total}");
                    }
                }

                static class Notes
                {
                    // Nothing runs here.
                }

                """);
            WriteCase("HeldStart.cs", """
                namespace CaseHeldStart;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.ReadLine();
                        Other.Run();
                    }
                }

                """);
            WriteCase("HeldStartOther.cs", """
                namespace CaseHeldStart;

                static class Other
                {
                    public static void Run()
                    {
                        Console.WriteLine("other ran");
                    }
                }

                """);
            WriteCase("TemporaryBp.cs", """
                namespace CaseTemporaryBp;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 1; i <= 4; i++)
                        {
                            total += i;
                            Console.WriteLine($"at {i}");
                            total -= 0;
                        }
                        Console.WriteLine($"total {total}");
                    }
                }

                """);
            WriteCase("MethodBp.cs", """
                static class CaseMethodBp
                {
                    public static void Run()
                    {
                        int total = Sum.Add(1, 2) + Sum.Add(3, 4);
                        Console.WriteLine($"total {total}");
                        Tally tally = new(total);
                        string? note = "kept";
                        tally.Note(note);
                        tally.Note(ref note);
                        Console.WriteLine($"{tally.Count} {note}");
                    }
                }

                static class Sum
                {
                    public static int Add(int a, int b)
                    {
                        return a + b;
                    }
                }

                sealed class Tally
                {
                    public Tally(int start)
                    {
                        Count = start;
                    }

                    public int Count { get; private set; }

                    public void Note(string text)
                    {
                        Count += text.Length;
                    }

                    public void Note(ref string? text)
                    {
                        text += "!";
                        Count++;
                    }
                }

                static class Slowly
                {
                    public static int Value()
                    {
                        Thread.Sleep(400);
                        return 0;
                    }
                }

                """);
            WriteCase("SnapshotPoint.cs", """
                namespace CaseSnapshotPoint
                {
                    public static class Runner
                    {
                        public static void Run()
                        {
                            int total = 0; List<int> seen = []; int[] big = new int[1_000_000];
                            for (int i = 1; i <= 3; i++)
                            {
                                total += i; seen.Add(i); Shop.Turn turn = new($"turn {i}", total);
                                Console.WriteLine($"at {i}");
                            }
                            Console.WriteLine($"total {total}");
                        }
                    }
                }

                namespace Shop
                {
                    record Turn(string Name, int Total);
                }

                """);
            WriteCase("UnplacedCatch.cs", """
                namespace CaseUnplacedCatch;

                public static class Runner
                {
                    public static async Task RunAsync()
                    {
                        int caught = 0;
                        for (int i = 0; i < 3; i++)
                        {
                            try { Fail(i); } catch (InvalidOperationException) { caught++; }
                        }
                        try { await FailLaterAsync(); } catch (InvalidOperationException) { caught++; }
                        Console.WriteLine($"caught {caught}");
                        void Fail(int i) => throw new InvalidOperationException($"no {i}");
                        async Task FailLaterAsync() { await Task.Yield(); Fail(9); }
                    }
                }

                """);
            WriteCase("CondRecorded.cs", """
                namespace CaseCondRecorded;

                public static class Runner
                {
                    public static void Run()
                    {
                        for (int i = 1; i <= 8; i++)
                        {
                            Order order = new(i, i * 2);
                            Cost(order);
                            Price(order);
                        }
                        decimal Price(Order order)
                        {
                            decimal price = order.Quantity * 1.5m;
                            if (order.Quantity > 30 || order.Is(0))
                            {
                                price *= 0.9m;
                            }
                            return price;
                        }
                        decimal Cost(Order order)
                        {
                            decimal price = order.Quantity * 1.5m;
                            if (order.Quantity > 30 || order.Is(0))
                            {
                                price *= 0.9m;
                            }
                            return price;
                        }
                    }
                }

                record Order(int Id, int Quantity)
                {
                    public bool Is(int id) => Id == id;
                    public bool After(int milliseconds) { Thread.Sleep(milliseconds); return true; }
                }

                """);
            WriteCase("LongRecording.cs", """
                namespace CaseLongRecording;

                public static class Runner
                {
                    public static void Run()
                    {
                        int total = 0;
                        for (int i = 0; i < 3; i++) { total += Tick(i); }
                        Console.WriteLine(total);
                        for (int i = 0; i < 6000; i++) { total += Tick(i); } Thread.Sleep(2200); total += Tick(-1);
                        Console.WriteLine(total);
                        int Tick(int i) => i % 7;
                    }
                }

                """);
            WriteCase("NoRecorder.cs", """
                namespace CaseNoRecorder;

                public static class Runner
                {
                    public static void Run()
                    {
                        int sum = Add(2, 3);
                        Console.WriteLine($"sum {sum}");
                        int Add(int a, int b) => a + b;
                    }
                }

                """);
            WriteCase("SmartIf.cs", """
                namespace CaseSmartIf;

                public static class Runner
                {
                    public static void Run()
                    {
                        int nested = 0;
                #if NET8_0_OR_GREATER
                        nested = Outer(Inner());
                #endif
                        Console.WriteLine(nested);

                        static int Inner() => 20;
                        static int Outer(int value)
                        {
                            return value + 1;
                        }
                    }
                }

                """);
            WriteCase("LongExceptionCard.cs", """
                namespace CaseLongExceptionCard;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.WriteLine("starting");
                        ValidateEveryServiceDescriptorTheContainerWasGivenBeforeItBuildsTheProvider();

                        static void ValidateEveryServiceDescriptorTheContainerWasGivenBeforeItBuildsTheProvider()
                        {
                            string message = string.Join('\n', Enumerable.Range(1, 400).Select(n => $"Error {n} while validating the service descriptor 'ServiceType: Service{n}'"));
                            throw new InvalidOperationException(message);
                        }
                    }
                }

                """);
            WriteCase("LongExceptionCardOther.cs", """
                namespace CaseLongExceptionCard;

                internal static class Other
                {
                }

                """);
            WriteCase("ScrollView.cs", "namespace CaseScrollView; public static class Runner { public static void Run() {"
                + new string('\n', 50) + "int total = 1;\ntotal += 2;\ntotal += 3;\nConsole.WriteLine($\"total {total}\");\n"
                + new string('\n', 200 - 50 - 4) + "Console.WriteLine($\"twice {total * 2}\");\n} }\n");
            WriteCase("RangeSet.cs", """
                namespace CaseRangeSet;

                public static class Runner
                {
                    public static void Run()
                    {
                        int[] numbers = new int[250];
                        int[,] grid = new int[2, 2];
                        int[] huge = new int[10_000_000];
                        Console.WriteLine($"set {numbers[150]} {grid[1, 0]} {huge[1_234_567]}");
                    }
                }

                """);
            WriteCase("HiddenBase.cs", """
                namespace CaseHiddenBase;

                public static class Runner
                {
                    public static void Run()
                    {
                        Derived item = new();
                        Console.WriteLine($"counts {((Base)item).count} {item.count}");
                    }
                }

                class Base
                {
                    public int count = 1;
                }

                class Derived : Base
                {
                    public new int count = 2;
                    private int total = 3;

                    public int Total => total;
                }

                """);
            WriteCase("InterfaceStruct.cs", """
                namespace CaseInterfaceStruct;

                public static class Runner
                {
                    public static void Run()
                    {
                        IShape item = new Square();
                        Console.WriteLine($"side {item.Side}");
                    }
                }

                interface IShape
                {
                    int Side { get; set; }
                }

                struct Square : IShape
                {
                    public int Side { get; set; }
                }

                """);
            WriteCase("WatchMembers.cs", """
                namespace CaseWatchMembers;

                public static class Runner
                {
                    public static void Run()
                    {
                        HashSet<int> set = [7, 9];
                        Dictionary<string, int> ages = new() { ["Ada"] = 36 };
                        List<string> names = ["Ada", "Grace"];
                        Console.WriteLine($"rows {set.Count} {ages.Count} {names.Count}");
                    }
                }

                """);
            WriteCase("NullableWatch.cs", """
                namespace CaseNullableWatch;

                public static class Runner
                {
                    public static void Run()
                    {
                        HashSet<int> set = [7, 9];
                        Spot? place = new Spot(3, 4);
                        Console.WriteLine($"place {set.Count} {place?.X}");
                    }
                }

                record struct Spot(int X, int Y);

                """);
            WriteCase("PointerMemory.cs", """
                namespace CasePointerMemory;

                static class Pointing
                {
                    public static unsafe void Run()
                    {
                        int* pointer = stackalloc int[128];
                        new Span<int>(pointer, 128).Clear();
                        pointer[0] = 42;
                        pointer[1] = 0x44434241;
                        pointer[64] = 0x55667788;
                        byte[]? managed = [0xd1, 0xe2, 0xf3, 0xa4];
                        *pointer = 17;
                        pointer += 64;
                        managed = null;
                        GC.KeepAlive(managed);
                        Console.WriteLine($"pointed {*pointer} {pointer[0]}");
                        Console.ReadLine();
                    }
                }

                """);
            WriteCase("BigString.cs", """
                namespace CaseBigString;

                public static class Runner
                {
                    public static void Run()
                    {
                        string big = new string('x', 4_000_000);
                        int n = big.Length;
                        Console.WriteLine(n);
                    }
                }

                """);
            WriteCase("StaleValue.cs", """
                namespace CaseStaleValue;

                public static class Runner
                {
                    public static void Run()
                    {
                        Inner inner = new();
                        Visited visited = new();
                        Visit(visited);
                        Console.WriteLine(Console.ReadLine());
                    }

                    static void Visit(Visited visited)
                    {
                        Console.WriteLine(visited.VisitedField);
                    }
                }

                sealed class Inner
                {
                    public int InnerField = 1;
                }

                sealed class Visited
                {
                    public string VisitedField = "v";
                }

                """);
            WriteCase("MarkedObject.cs", """
                namespace CaseMarkedObject;

                public static class Runner
                {
                    public static void Run()
                    {
                        List<int> first = [1, 2];
                        List<int> second = [3];
                        Count(first);
                        Count(second);
                        Console.WriteLine(first.Count);
                        static int Count(List<int> items)
                        {
                            return items.Count;
                        }
                    }
                }

                """);
            WriteCase("LockedWatch.cs", """
                namespace CaseLockedWatch;

                public static class Runner
                {
                    public static void Run()
                    {
                        Locked locked = new();
                        Locked.Hold();
                        Console.WriteLine("locked");
                        Console.WriteLine(locked.Value);
                    }
                }

                sealed class Locked
                {
                    private static readonly object Gate = new();
                    public static bool LetGo;

                    public string Value
                    {
                        get
                        {
                            lock (Gate)
                            {
                                return "read under the lock";
                            }
                        }
                    }

                    public static void Hold()
                    {
                        using ManualResetEventSlim held = new();
                        Thread holder = new(() =>
                        {
                            lock (Gate)
                            {
                                held.Set();
                                Thread.Sleep(1000);
                                LetGo = true;
                            }
                        }) { IsBackground = true };
                        holder.Start();
                        held.Wait();
                    }
                }

                """);
            WriteCase("UnstoppableEval.cs", """
                namespace CaseUnstoppableEval;

                public static class Runner
                {
                    public static void Run()
                    {
                        Counted counted = new();
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }
                        Console.WriteLine($"total {total} {counted.Count}");
                    }
                }

                static class Waits
                {
                    public static string Input => Console.ReadLine() ?? "none";
                }

                sealed class Counted
                {
                    public int Count => 1;
                }

                """);
            WriteCase("ContinueWhileReading.cs", """
                namespace CaseContinueWhileReading;

                public static class Runner
                {
                    public static void Run(string ticks, string spins)
                    {
                        Slow.SpinsPath = spins;
                        Slow slow = new();
                        new Thread(() =>
                        {
                            for (long n = 1; ; n++)
                            {
                                try
                                {
                                    File.WriteAllText(ticks, n.ToString());
                                }
                                catch (IOException)
                                {
                                }
                                Interlocked.Exchange(ref Slow.Ticks, n); Thread.Sleep(5);
                            }
                        }) { IsBackground = true }.Start();
                        while (Interlocked.Read(ref Slow.Ticks) < 2)
                        {
                            Thread.Sleep(1);
                        }
                        int total = 0;
                        for (int i = 1; i <= 3; i++)
                        {
                            total += i;
                        }
                        Console.WriteLine($"total {total}");
                    }
                }

                sealed class Slow
                {
                    public static string SpinsPath = "";
                    public static long Ticks;

                    public int Getter => Spin(1500);

                    public override string ToString() => $"slow {Spin(1500)}";

                    static int Spin(int ms)
                    {
                        long from = Interlocked.Read(ref Ticks);
                        // Asked to, one spin goes on until the other thread ticks, which it does only once the program runs.
                        bool held = File.Exists(SpinsPath + ".hold");
                        File.Delete(SpinsPath + ".hold");
                        File.AppendAllText(SpinsPath, "began\n");
                        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                        while (clock.ElapsedMilliseconds < ms || held && Interlocked.Read(ref Ticks) == from && clock.ElapsedMilliseconds < 60_000)
                        {
                        }
                        File.AppendAllText(SpinsPath, $"ended {from} {Interlocked.Read(ref Ticks)}\n");
                        return ms;
                    }
                }

                """);
            WriteCase("HookThread.cs", """
                namespace CaseHookThread;

                public static class Runner
                {
                    public static void Run()
                    {
                        Probe probe = new();
                        Console.WriteLine(probe);
                        Thread.Sleep(500);
                        Console.WriteLine("slept");
                    }
                }

                sealed class Probe
                {
                    public override string ToString() => $"probe {DateTime.MinValue.Year}";
                }

                """);
            WriteCase("ConsoleInputPause.cs", """
                namespace CaseConsoleInputPause;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.Write("Name? ");
                        string? name = Console.ReadLine();
                        Console.WriteLine($"read: {name}");
                        long turns = 0;
                        Turned turned = new();
                        new Thread(() => { while (!turned.Yes) { Thread.Sleep(1); } Console.WriteLine("looping"); }).Start();
                        while (true)
                        {
                            turns++;
                            turned.Yes = true;
                        }
                    }
                }

                class Turned
                {
                    public volatile bool Yes;
                }

                """);
            WriteCase("ColouredLines.cs", """
                namespace CaseColouredLines;

                public static class Runner
                {
                    public static void Run()
                    {
                        Environment.SetEnvironmentVariable("TERM", "xterm-256color");
                        for (int i = 0; i < 100_000; i++)
                        {
                            Console.WriteLine($"\u001b[3{i % 7 + 1}mline {i}\u001b[0m");
                        }
                        Console.ForegroundColor = ConsoleColor.DarkCyan;
                        Console.Write("printed");
                        Console.ResetColor();
                        Console.WriteLine();
                    }
                }

                """);
            WriteCase("DebugTraceBurst.cs", """
                using System.Diagnostics;

                namespace CaseDebugTraceBurst;

                public static class Runner
                {
                    public static void Run()
                    {
                        Debug.WriteLine("to its debugger", "Debug");
                        Trace.WriteLine("traced");
                        Debugger.Log(0, "Switch", "logged\r\nin two lines\r\n");
                        for (int i = 0; i < 10_000; i++)
                        {
                            Debug.WriteLine($"burst {i}");
                        }
                        Console.WriteLine("done");
                    }
                }

                """);
            WriteCase("NeedsTerminal.cs", """
                namespace CaseNeedsTerminal;

                public static class Runner
                {
                    public static void Run()
                    {
                        Console.WriteLine("key?");
                        ConsoleKeyInfo key = Console.ReadKey(intercept: true);
                        Console.WriteLine($"key {key.KeyChar}");
                    }
                }

                """);
            WriteCase("ChildProcess.cs", """
                namespace CaseChildProcess;

                public static class Runner
                {
                    public static void Run()
                    {
                        System.Diagnostics.Process child = System.Diagnostics.Process.Start(OperatingSystem.IsWindows()
                            ? new System.Diagnostics.ProcessStartInfo("ping", ["-n", "600", "127.0.0.1"]) { RedirectStandardOutput = true }
                            : new System.Diagnostics.ProcessStartInfo("/bin/sleep", ["600"]))!;
                        Console.WriteLine($"child {child.Id}");
                        Console.ReadLine();
                    }
                }

                """);
            // The first build makes bin, which a reset would take for a folder the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public string ProjectPath => Path.Combine(PathNames.Canonical(Folder), "Cases.csproj");

        public string FilePath(string name) => Path.Combine(PathNames.Canonical(Folder), name);

        public void MarkUsed() => used = true;

        public async Task ResetIfUsedAsync()
        {
            if (!used)
            {
                return;
            }
            used = false;
            await ResetAsync();
        }

        private void WriteCase(string fileName, string content) => File.WriteAllText(PathOf(fileName), content);
    }

    /// <summary>Restores the shared projects and the custom inline projects in parallel with bounded concurrency.</summary>
    public sealed class Fixtures : IAsyncLifetime
    {
        private readonly List<string> owned = [];
        private readonly Dictionary<string, string> tables = new(StringComparer.Ordinal);
        private string? efShop;
        private string? edgeThread;
        private string? recordedEdges;
        private string? embedded;

        public Sum Sum { get; } = new();

        public Sleeper Sleeper { get; } = new();

        public Scratch Scratch { get; } = new();

        public Cases Cases { get; } = new();

        public string EfShopFolder => efShop ?? throw new InvalidOperationException("The EFShop fixture was not initialized");

        public string EdgeThreadFolder => edgeThread ?? throw new InvalidOperationException("The EdgeThread fixture was not initialized");

        public string RecordedEdgesFolder => recordedEdges ?? throw new InvalidOperationException("The RecordedEdges fixture was not initialized");

        public IReadOnlyDictionary<string, string> TablesFolders => tables;

        public string EmbeddedFolder => embedded ?? throw new InvalidOperationException("The Embedded fixture was not initialized");

        public async ValueTask InitializeAsync()
        {
            ShopApp.Feed();
            using SemaphoreSlim gate = new(4, 4);
            async Task Run(Func<Task> work)
            {
                await gate.WaitAsync();
                try
                {
                    await work();
                }
                finally
                {
                    gate.Release();
                }
            }

            List<Task> tasks =
            [
                Run(() => Sum.InitializeAsync().AsTask()),
                Run(() => Sleeper.InitializeAsync().AsTask()),
                Run(() => Scratch.InitializeAsync().AsTask()),
                Run(() => Cases.InitializeAsync().AsTask()),
                Run(PrepareEfShopAsync),
                Run(PrepareEdgeThreadAsync),
                Run(PrepareRecordedEdgesAsync),
                Run(PrepareEmbeddedAsync),
            ];
            string[] frameworks = [.. new[] { "net9.0", TestProjects.Framework, "net11.0" }.Where(IsFrameworkBuilt)];
            foreach (string framework in frameworks)
            {
                string tfm = framework;
                tasks.Add(Run(() => PrepareTablesAsync(tfm)));
            }
            await Task.WhenAll(tasks);
        }

        public async ValueTask DisposeAsync()
        {
            await Task.WhenAll(
                Sum.DisposeAsync().AsTask(),
                Sleeper.DisposeAsync().AsTask(),
                Scratch.DisposeAsync().AsTask(),
                Cases.DisposeAsync().AsTask());
            foreach (string path in owned)
            {
                TestFolders.Delete(path);
            }
        }

        private string Track(string path)
        {
            lock (owned)
            {
                owned.Add(path);
            }
            return path;
        }

        private async Task PrepareEfShopAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("efshop-"));
            await TestFolders.PrepareAsync(() =>
            {
                AvaloniaApp.UseFeed(folder);
                TestFolders.Write(folder, "Shop.csproj", TestProjects.Web("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
                    .With($"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Version}\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "Program.cs", EfShopProgram);
                return Restore.RunAsync(Path.Combine(folder, "Shop.csproj"));
            }, folder);
            efShop = Track(folder);
        }

        private async Task PrepareEdgeThreadAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("edge-"));
            await TestFolders.PrepareAsync(() =>
            {
                Debugging.Helpers.Debuggees.CopyTo("EdgeThread", folder);
                return Restore.RunAsync(folder);
            }, folder);
            edgeThread = Track(folder);
        }

        private async Task PrepareRecordedEdgesAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("edges-"));
            await TestFolders.PrepareAsync(() =>
            {
                Debugging.Helpers.Debuggees.CopyTo("RecordedEdges", folder, "Words/RecordedWords.csproj", "Words/Words.cs", "Numbers/RecordedNumbers.csproj", "Numbers/Numbers.cs");
                return Restore.RunAsync(folder);
            }, folder);
            recordedEdges = Track(folder);
        }

        private async Task PrepareTablesAsync(string framework)
        {
            string folder = PathNames.Canonical(TestFolders.Unowned($"tables-{framework}-"));
            await TestFolders.PrepareAsync(() =>
            {
                TestFolders.Write(folder, "Tables.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>").Replace(TestProjects.Framework, framework, StringComparison.Ordinal));
                TestFolders.Write(folder, "Program.cs", TablesProgram);
                return Restore.RunAsync(folder);
            }, folder);
            Track(folder);
            lock (tables)
            {
                tables[framework] = folder;
            }
        }

        private async Task PrepareEmbeddedAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("debug-embedded-"));
            string library = PathNames.Canonical(TestFolders.Unowned("debug-shapes-"));
            await TestFolders.PrepareAsync(async () =>
            {
                try
                {
                    const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n";
                    TestFolders.Write(library, "Shapes.csproj", Project + "    <EmbedAllSources>true</EmbedAllSources>\n    <PathMap>$(MSBuildProjectDirectory)=/_</PathMap>\n  </PropertyGroup>\n</Project>\n");
                    TestFolders.Write(Path.Combine(library, "Tools"), "Circle.cs",
                        "namespace Shapes;\n\npublic sealed class Circle(double radius)\n{\n    public double Area()\n    {\n        return Units.Squared(radius) * 3;\n    }\n}\n");
                    TestFolders.Write(Path.Combine(library, "Tools"), "Units.cs", "namespace Shapes;\n\npublic static class Units\n{\n    public static double Squared(double value) => value * value;\n}\n");
                    Passenger.Core.ChildResult built = await Passenger.Core.ChildProcesses.RunAsync(Passenger.Core.ChildProcesses.DotnetCommand(
                        ["build", Path.Combine(library, "Shapes.csproj"), "--output", Path.Combine(folder, "lib"), "-nologo"], library), limit: Restore.Limit.Scaled());
                    Assert.True(built.Succeeded, $"The library did not build: {built.Output}{built.Error}");
                }
                finally
                {
                    TestFolders.Delete(library);
                }
                const string ProjectEnd = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n";
                TestFolders.Write(Path.Combine(folder, "Tools"), "Tools.csproj", ProjectEnd + "  </PropertyGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Tools"), "Text.cs", "namespace Tools;\n\npublic static class Text\n{\n    public static string Loud(string text) => text.ToUpperInvariant();\n}\n");
                TestFolders.Write(Path.Combine(folder, "Helpers"), "Helpers.csproj", ProjectEnd + "  </PropertyGroup>\n"
                    + "  <ItemGroup>\n    <ProjectReference Include=\"../Tools/Tools.csproj\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Viewer"), "Viewer.csproj", ProjectEnd + "    <OutputType>Exe</OutputType>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n"
                    + "  <ItemGroup>\n    <Reference Include=\"Shapes\" HintPath=\"../lib/Shapes.dll\" />\n    <Compile Remove=\"Viewer/**\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Viewer"), "Program.cs",
                    "Shapes.Circle circle = new(2);\ndouble area = circle.Area();\nConsole.WriteLine(area);\nthrow new InvalidOperationException($\"viewed {area}\");\n");
                TestFolders.Write(Path.Combine(folder, "Viewer", "Viewer"), "Program.cs", "Console.WriteLine(\"another program\");\n");
                TestFolders.Write(folder, "Embedded.slnx", "<Solution>\n  <Project Path=\"Tools/Tools.csproj\" />\n  <Project Path=\"Helpers/Helpers.csproj\" />\n  <Project Path=\"Viewer/Viewer.csproj\" />\n</Solution>\n");
                await Restore.RunAsync(Path.Combine(folder, "Embedded.slnx"));
            }, folder);
            embedded = Track(folder);
        }

        internal static bool IsFrameworkBuilt(string framework) => new[] { Path.Combine("shared", "Microsoft.NETCore.App"), Path.Combine("packs", "Microsoft.NETCore.App.Ref") }
            .All(folder => Directory.Exists(Path.Combine(Dotnet.Root(), folder))
                && Directory.EnumerateDirectories(Path.Combine(Dotnet.Root(), folder)).Any(version => Path.GetFileName(version).StartsWith(framework[3..^1], StringComparison.Ordinal)));

        private const string EfShopProgram = """
            using Microsoft.EntityFrameworkCore;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            string database = Path.Combine(AppContext.BaseDirectory, "shop.db");
            builder.Services.AddDbContext<ShopContext>(options => options.UseSqlite($"Data Source={database}"));
            builder.Services.AddScoped<OrderService>();
            WebApplication app = builder.Build();
            using (IServiceScope scope = app.Services.CreateScope())
            {
                Seed.Fill(scope.ServiceProvider.GetRequiredService<ShopContext>());
            }
            app.MapGet("/customers/{id:int}/orders", async (int id, OrderService orders) => await orders.ForCustomerAsync(id));
            app.MapGet("/reports/regions", async (OrderService orders) => await orders.RegionsAsync());
            app.MapGet("/last", async (OrderService orders) =>
            {
                List<OrderDto> found = await orders.ForCustomerAsync(7);
                List<RegionTotal> regions = await orders.RegionsAsync();
                return $"{found.Count} orders and {regions.Count} regions";
            });
            await app.StartAsync();
            using HttpClient client = new() { BaseAddress = new Uri(app.Urls.First()) };
            int answered = 0;
            for (int i = 0; i < 2000; i++)
            {
                using HttpResponseMessage response = await client.GetAsync(i % 50 == 49 ? "/reports/regions" : $"/customers/{i % 200 + 1}/orders");
                answered += response.IsSuccessStatusCode ? 1 : 0;
            }
            Console.WriteLine($"{answered} of 2000 answered");
            Console.WriteLine(await client.GetStringAsync("/last"));
            await app.StopAsync();

            sealed class Customer
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public string Region { get; set; } = "";
            }

            sealed class Order
            {
                public int Id { get; set; }
                public int CustomerId { get; set; }
                public Customer Customer { get; set; } = null!;
                public bool Paid { get; set; }
                public List<OrderLine> Lines { get; set; } = [];
            }

            sealed class OrderLine
            {
                public int Id { get; set; }
                public int Quantity { get; set; }
                public double Price { get; set; }
            }

            sealed record OrderDto(int Id, double Total);

            sealed record RegionTotal(string Region, double Total, int Orders);

            sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
            {
                public DbSet<Customer> Customers => Set<Customer>();
                public DbSet<Order> Orders => Set<Order>();
            }

            sealed class OrderService(ShopContext db)
            {
                public async Task<List<OrderDto>> ForCustomerAsync(int id)
                {
                    Customer customer = await FindCustomerAsync(id);
                    return await db.Orders.Where(order => order.CustomerId == customer.Id).Select(order => new OrderDto(order.Id, order.Lines.Sum(line => line.Quantity * line.Price))).ToListAsync();
                }

                private async Task<Customer> FindCustomerAsync(int id) => await db.Customers.SingleAsync(customer => customer.Id == id);

                public async Task<List<RegionTotal>> RegionsAsync()
                {
                    List<Order> paid = await db.Orders.AsNoTracking().Include(order => order.Customer).Include(order => order.Lines).Where(order => order.Paid).ToListAsync();
                    return [.. paid.GroupBy(order => order.Customer.Region).Select(region => new RegionTotal(region.Key, region.Sum(order => order.Lines.Sum(line => line.Quantity * line.Price)), region.Count()))];
                }
            }

            static class Seed
            {
                public static void Fill(ShopContext db)
                {
                    db.Database.EnsureDeleted();
                    db.Database.EnsureCreated();
                    string[] regions = ["North", "South", "East", "West", "Central"];
                    List<Customer> customers = [.. Enumerable.Range(1, 200).Select(i => new Customer { Name = $"Customer {i}", Region = regions[i % regions.Length] })];
                    db.Customers.AddRange(customers);
                    for (int i = 0; i < 3000; i++)
                    {
                        Order order = new() { Customer = customers[i * 37 % customers.Count], Paid = i % 2 == 0 };
                        for (int line = 0; line < 1 + i % 5; line++)
                        {
                            order.Lines.Add(new OrderLine { Quantity = 1 + (i + line) % 4, Price = 2.5 + (i * 7 + line) % 40 });
                        }
                        db.Orders.Add(order);
                    }
                    db.SaveChanges();
                }
            }

            """;

        private const string TablesProgram = "using System.Runtime.CompilerServices;\nusing System.Runtime.InteropServices;\n\nunsafe\n{\n"
            + "    nint* block = (nint*)NativeMemory.AllocZeroed(128);\n    block[0] = (nint)(block + 2);\n    block[8] = (nint)(block + 10);\n"
            + "    ((uint*)(block + 10))[1] = 24;\n    nint fake = (nint)(block + 8);\n"
            + "    Console.WriteLine($\"echoed {Echo((nint)block) == (nint)block} held {Held(Unsafe.As<nint, object>(ref fake))}\");\n}\n"
            + "Console.WriteLine($\"told {Told(new Box<string> { Item = \"x\", Count = 2 })} {Stocked(new Dictionary<string, int> { [\"tea\"] = 2 })}\");\nConsole.WriteLine(\"done\");\n\n"
            + "static T Echo<T>(T value) => value;\nstatic int Held(object value) => 1;\nstatic string Told(object value) => value.GetType().Name;\nstatic int Stocked(Dictionary<string, int> value) => value.Count;\n\n"
            + "struct Box<T>\n{\n    public T Item;\n    public int Count;\n}\n";
    }
}

/// <summary>The wall-clock timing checks of <see cref="DebuggerTests"/>, kept in <see cref="Alone"/> so parallel
/// test processes cannot stretch their latency or hold-duration assertions.</summary>
[Collection(Alone.Name)]
[AboutMacOS("exercises debugger step-over latency and conditional breakpoint recording bounds on macOS")]
public sealed class DebuggerStepTimingTests : IClassFixture<DebuggerTests.Sum>, IClassFixture<DebuggerTests.Cases>
{
    private readonly DebuggerTests.Sum sum;
    private readonly DebuggerTests.Cases cases;

    public DebuggerStepTimingTests(DebuggerTests.Sum sum, DebuggerTests.Cases cases)
    {
        this.sum = sum;
        this.cases = cases;
    }

    /// <summary>Stepping over a line on a quiet machine stops and lists locals within the scaled one-second bound.</summary>
    [AvaloniaFact]
    public void Step_over_stops_and_lists_locals_within_its_latency_bound()
    {
        sum.Reset();
        MainWindow window = sum.Open("Program.cs", languageServer: false);
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(4, 1));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.Debug);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, "the first stop", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "i" && r.Value == "1"), "locals at first stop");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "i" && r.Value == "2"), "the second stop");

            Ui.Run(window, AppActions.StepOver);
            Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line != 3), "the step");
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "total" && r.Value == "3"), "the values after the step");
            Assert.True(window.Debugger.LastStopTimes is { Asked: "step over", ToStop: { } stepped, Frames: var framed, Locals: var listed }
                && stepped + listed < TimeSpan.FromSeconds(1).Scaled() && framed <= listed,
                $"The step's stop took too long to show, or was not timed: {window.Debugger.LastStopTimes}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Price and Cost do the same eight times, each asking Is, Price held by its breakpoint's condition, which takes
    /// 50 ms and asks Is too, until the eighth stops: Price's calls took the program less than its holds, marked held, Cost's
    /// none; Is lists the program's own fifteen calls, none of the condition's; the moments before the stop were that long before
    /// it as the program ran, as the step back's banner says; and the stop's line says how long the program ran of its own, the
    /// holds left out.</summary>
    [AvaloniaFact]
    public void A_conditional_breakpoint_in_a_recorded_method_leaves_its_calls_times_and_how_long_before_the_stop_a_moment_was_the_programs_own()
    {
        MainWindow window = Ui.OpenFolder(cases.Folder, languageServer: false, autosaves: false);
        try
        {
            string file = DebuggerTests.SelectCase(cases, window, "cond-recorded", "CondRecorded.cs");
            int priceLine = DebuggerTests.LineIn(file, "decimal Price(Order order)");
            int costLine = DebuggerTests.LineIn(file, "decimal Cost(Order order)");
            int priceIf = DebuggerTests.LineIn(file, "if (order.Quantity > 30 || order.Is(0))");
            int isLine = DebuggerTests.LineIn(file, "public bool Is(int id)");
            // A condition that takes its time, held far longer than the breakpoint's trap and continue, which no hold times, take.
            window.Debugger.Breakpoints.SetCondition(window.Debugger.Breakpoints.Set(file, priceIf), "order.After(50) && order.Is(8)", null);
            DebuggerTests.StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebuggerTests.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == priceIf + 1
                && DebuggerTests.Value(window, "order")?.Contains("Id = 8", StringComparison.Ordinal) == true, "the stop in Price's eighth call");
            DebugView view = window.DebugWindow;
            CodeEditor code = window.EditorArea.CodeEditor;
            // The stop's line says how long the program ran of its own, the debugger's holds for the condition left out.
            Ui.WaitFor(() => code.LineAnnotations.Any(a => a.Line == priceIf && a.Look == LineAnnotationLook.Chip), "the stop's line to say how long the program ran");
            LineAnnotation chip = code.LineAnnotations.First(a => a.Line == priceIf && a.Look == LineAnnotationLook.Chip);
            Assert.True(window.Debugger.Session!.Ran is { Own: true, SinceStart: true, Held: { } condition } run && condition > TimeSpan.Zero
                && chip.Text.English == DebuggingWords.TimeToStop(Durations.Words(run.Time)).English,
                $"The stop's line says {chip.Text.English} of {window.Debugger.Session.Ran}, where it says how long the program ran of its own since debugging began, "
                + "the time the debugger held it for the condition left out");
            List<CallRow> Rows() => [.. view.CallsList.Items.OfType<CallRow>().Where(r => r.Call is not null)];
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            // Is lists the program's own calls, Cost's eight and Price's seven, none the condition made while the debugger held it.
            code.GoTo(new TextPosition(isLine, DebuggerTests.ColumnIn(file, isLine, "Is(")));
            Ui.WaitFor(() => Rows().Count > 0 && view.TimelineWords?.EndsWith("Is", StringComparison.Ordinal) == true,
                () => $"This Method at Is to list its calls, where it lists {Rows().Count} under {view.TimelineWords}");
            Assert.True(Rows().Count == 15 && Rows().All(r => r.Call!.Held == 0),
                $"Is lists {Rows().Count} calls held {string.Join(", ", Rows().Select(r => r.Call!.Held))} ms under {view.TimelineWords}, where the program called it 15 times "
                + "itself, never held, and the condition's calls while the debugger held the program are none of the program's");
            code.GoTo(new TextPosition(costLine + 2, 8));
            Ui.WaitFor(() => Rows().Count == 8 && view.TimelineWords == "8 calls of Cost", () => $"This Method at Cost to list its eight calls, where it lists {Rows().Count} under {view.TimelineWords}");
            List<DapCall> costs = [.. Rows().Select(r => r.Call!)];
            Assert.True(costs.All(c => c.Ended == DapCallEnds.Returned && c.Milliseconds is not null && c.Held == 0),
                $"Cost's calls ended {string.Join(", ", costs.Select(c => $"{c.Ended} in {c.Milliseconds} ms held {c.Held} ms"))}, where each returned, no breakpoint of its own holding it");
            double slowest = costs.Max(c => c.Milliseconds!.Value);
            code.GoTo(new TextPosition(priceLine + 2, 8));
            Ui.WaitFor(() => Rows().Count == 8 && view.TimelineWords == "8 calls of Price", () => $"This Method at Price to list its eight calls, where it lists {Rows().Count} under {view.TimelineWords}");
            List<CallRow> prices = Rows();
            foreach (CallRow row in prices.Take(7))
            {
                DapCall call = row.Call!;
                Assert.True(call.Ended == DapCallEnds.Returned && call.Held > 0 && call.Milliseconds < call.Held,
                    $"Price's call {call.Moment.Said.Format} {call.Ended}, taking {call.Milliseconds} ms of its own with {call.Held} ms held left out, where it took less than "
                    + $"its hold, Cost's slowest taking {slowest} ms: the time the debugger held the program for its condition counts as Price's");
                RowIcon? mark = Ui.Row(view.CallsList, row).GetVisualDescendants().OfType<RowIcon>().FirstOrDefault(icon => icon.DataKey == IconKeys.Pause);
                string tip = ToolWindowWords.CallHeldTip(Durations.Words(TimeSpan.FromMilliseconds(call.Milliseconds!.Value)), Durations.Words(TimeSpan.FromMilliseconds(call.Held))).Shown;
                Assert.True(mark is { IsVisible: true, Parent.Parent: Grid marked } && Equals(ToolTip.GetTip(marked), tip),
                    $"Price's call {call.Moment.Said.Format}, held {call.Held} ms, is {(mark?.IsVisible == true ? "marked" : "unmarked")} with the tip {(mark?.Parent?.Parent is Grid at ? ToolTip.GetTip(at) : null) ?? "none"}, "
                    + $"where it is marked held with the tip {tip}");
            }
            Assert.Equal(DapCallEnds.Running, prices[^1].Call!.Ended);
            TextBlock running = Ui.Row(view.CallsList, prices[^1]).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == ToolWindowWords.CallRunning.Shown);
            Assert.False(running.Classes.Contains(StyleClasses.Code), $"The call running at the stop says '{running.Text}' in the code's face, where words are the window's face and only values are code");
            // Before the stop: Price's eighth call a moment before, Cost's first by what the program ran since, every hold left out.
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => debug.TimelineRead is { Stopped: not null } && debug.Moments.Count > 0, "the stop's timeline read");
            double stopped = debug.TimelineRead!.Stopped!.Value;
            DapMoment newest = debug.Moments[^1];
            DapMoment first = debug.Moments.First(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Cost(", StringComparison.Ordinal));
            double held = prices.Take(7).Sum(r => r.Call!.Held);
            double ran = costs.Sum(c => c.Milliseconds!.Value) + prices.Take(7).Sum(r => r.Call!.Milliseconds!.Value);
            Assert.True(newest.Said.Format.StartsWith("Price(Order { Id = 8", StringComparison.Ordinal)
                && newest.Before(stopped).TotalMilliseconds <= slowest + prices[^2].Call!.Held / 2,
                $"The newest moment, {newest.Said.Format}, was {newest.Before(stopped).TotalMilliseconds} ms before the stop, where Price's eighth call was within half "
                + $"its seventh's hold, {prices[^2].Call!.Held} ms, of Cost's slowest call: the condition's hold of the stop counts as the program's");
            Assert.True(first.Before(stopped).TotalMilliseconds <= ran + held / 2,
                $"Cost's first call was {first.Before(stopped).TotalMilliseconds} ms before the stop, where the calls after it ran {ran} ms of the program's own and the debugger "
                + $"held it {held} ms more, left out");
            // The step back's banner says how long before the stop Price's start was, as the Timeline does, and that nothing came between.
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown?.Index == newest.Index, "Price's eighth call shown as a past stop");
            Banner past = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
            Assert.EndsWith($" · {Durations.Words(newest.Before(stopped)).Shown} before the stop · {DebuggingWords.NothingCalledBeforeStop($"CondRecorded.cs:{priceIf + 1}").Shown}", past.Said,
                StringComparison.Ordinal);
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }
}
