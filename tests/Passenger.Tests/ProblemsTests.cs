using System.Collections.Specialized;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.DependencyMap;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Problems without a build: the current file's as they are typed, and with solution-wide analysis on, every
/// file's, a file nobody has open included, grouped by project and file. The class's windows share one project, restored
/// once (<see cref="SharedProject"/>); a test's own files are written to it for its window and gone before the next.</summary>
public sealed class ProblemsTests : IClassFixture<ProblemsTests.Project>
{
    private readonly Project project;

    public ProblemsTests(Project project)
    {
        this.project = project;
        project.ResetIfReady();
    }

    /// <summary>Solution-wide analysis lists every file's errors, follows edits and behind-tab refreshes, and handles
    /// a kept server reloading its project between windows.</summary>
    [AvaloniaFact]
    public void Solution_wide_analysis_lists_every_files_errors_and_follows_edits_and_a_kept_server()
    {
        MainWindow window = project.Open("Helper.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("solution-wide analysis lists every file's errors and follows an edit that breaks a file nobody has open", () =>
            {
                Solution_wide_analysis_lists_every_files_errors_and_follows_an_edit_that_breaks_a_file_nobody_has_open(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a file held open with no tab, as an agent's calls hold one, keeps its problems listed and follows an edit that breaks it", () =>
            {
                A_file_held_open_with_no_tab_keeps_its_problems_listed_and_follows_an_edit_that_breaks_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("files in tabs behind the one shown are pulled again one after another, each listing the error an edit made in it", () =>
            {
                Files_in_tabs_behind_the_one_shown_are_pulled_again_one_after_another_each_listing_the_error_an_edit_made_in_it(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("files in tabs behind the one shown ask for their colours again only once shown, not at the server's word that colours moved", () =>
            {
                Files_in_tabs_behind_the_one_shown_ask_for_their_colours_again_only_once_shown_not_at_the_servers_word_that_colours_moved(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("two files of one project asked for their diagnostics together take turns at its whole analysis", () =>
            {
                Two_files_of_one_project_asked_for_their_diagnostics_together_take_turns_at_its_whole_analysis(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("turned off, it narrows the running server's scope to its own", () =>
            {
                Solution_wide_analysis_turned_off_narrows_the_running_servers_scope_to_its_own(window);
                ResetWindow(window, defaults);
            });
        }
        finally
        {
            if (window.Settings != defaults)
            {
                window.ApplySettings(defaults);
            }
            window.Close();
        }
        Flow.Step("a kept server loading its project again between windows has its builds from the next window, which lists a new file's error", A_kept_server_loading_its_project_again_between_windows_has_its_builds_from_the_next_window_which_lists_a_new_files_error);
    }

    /// <summary>Solution-wide analysis finishes its first round, recovers from refused pulls and typing bursts, lists
    /// loose-file problems, refreshes on demand, and starts cleanly while the server starts.</summary>
    [AvaloniaFact]
    public void Solution_wide_analysis_recovers_from_refusals_bursts_refresh_and_startup_toggles()
    {
        MainWindow window = project.Open("Helper.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("its first round ends once the server has analysed every source, though its answer waits", () =>
            {
                The_first_round_ends_once_the_server_has_analysed_every_source_though_its_answer_waits(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("it goes on following edits after the server refuses a pull", () =>
            {
                Solution_wide_analysis_goes_on_following_edits_after_the_server_refuses_a_pull(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("keys typed in a burst have it ask the server again once typing pauses", () =>
            {
                Keys_typed_in_a_burst_have_solution_wide_analysis_ask_the_server_again_once_typing_pauses(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a loose file's problems are listed alike in the File and Solution tabs, those on code the compiler calls unnecessary among them", () =>
                A_loose_files_problems_are_listed_alike_in_the_file_and_solution_tabs_those_on_unnecessary_code_among_them(window, defaults));
            Flow.Step("Refresh in Problems analyses the solution anew, its ring turning, and tells the errors it lists once done", () =>
            {
                Refresh_in_problems_analyses_the_solution_anew_its_ring_turning_and_tells_the_errors_it_lists_once_done(window);
                ResetWindow(window, defaults);
            });
        }
        finally
        {
            if (window.Settings != defaults)
            {
                window.ApplySettings(defaults);
            }
            window.Close();
        }
        Flow.StepApart("turned on while the server starts, it lists the error of a file nobody opened", () => new ProblemsTests(project), t => t.Solution_wide_analysis_turned_on_while_the_server_starts_lists_the_error_of_a_file_nobody_opened());
    }

    /// <summary>Standalone project diagnostics: closed-file build severities, analyzers reporting elsewhere, and C# 15
    /// collection expression arguments.</summary>
    [AvaloniaFact]
    public void Closed_files_elsewhere_analyzers_and_csharp15_report_diagnostics_as_built()
    {
        project.Ensure(Project.AsBuiltKind, Project.ElsewhereKind, Project.CSharp15Kind, Project.KeptKind);
        MainWindow standalone = Ui.OpenFolder(project.AsBuilt);
        AppSettings standaloneDefaults = standalone.Settings;
        try
        {
            Flow.Step("closed files are analysed as a build analyses them: a suggestion left out, listed where .editorconfig raises it to a warning",
                () => Closed_files_are_analysed_as_a_build_leaving_out_a_suggestion_and_listing_it_where_editorconfig_raises_it_to_a_warning(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.Elsewhere);
            Flow.Step("an open file's project-wide diagnostics come from the analyzers that report elsewhere alone, its suggestions and fading kept",
                () => An_open_files_project_wide_diagnostics_come_from_the_analyzers_that_report_elsewhere_alone_its_suggestions_and_fading_kept(standalone));
            Flow.Step("a rule whose analyzer throws is said to have failed, with its project and why, never to have found nothing",
                () => A_rule_whose_analyzer_throws_is_said_to_have_failed(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.CSharp15);
            Flow.Step("a net11 project's collection expression arguments at LangVersion latest list no error",
                () => A_net11_projects_collection_expression_arguments_at_lang_version_latest_list_no_error(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.Kept);
            Flow.Step("a project made of what it was is not analysed again as the server loads it again, and an error written outside goes once a terminal's build follows its fix",
                () => A_project_made_of_what_it_was_is_not_analysed_again_and_an_error_written_outside_goes_once_a_terminals_build_follows_its_fix(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.Kept);
            Flow.Step("a project's analysis under way is taken by the next ask of it as it stands where the ask that began it was let go",
                () => An_analysis_whose_ask_was_let_go_is_taken_by_the_next(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.Kept);
            Flow.Step("an agent that asks for one file's problems after another has the project analysed once for them all, and again only for what it can see changed",
                () => One_files_problems_after_anothers_cost_the_project_one_analysis(standalone));
        }
        finally
        {
            if (standalone.Settings != standaloneDefaults)
            {
                standalone.ApplySettings(standaloneDefaults);
            }
            standalone.Close();
        }
    }

    /// <summary>A file's project-wide pull the server holds past its patience: said in the log alone, and told the
    /// person once the server leaves its check unanswered.</summary>
    [AvaloniaFact]
    public void A_pull_the_server_holds_past_its_patience_is_said_in_the_log_and_noticed_once_its_check_goes_unanswered()
    {
        MainWindow window = project.Open("Helper.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a pull held past the server's patience is said in the log alone, where a hover is noticed", () =>
            {
                A_files_project_wide_pull_held_past_the_servers_patience_is_said_in_the_log_alone_where_a_hover_is_noticed(window);
                Ui.Settle();
                ResetWindow(window, defaults);
            });
            Flow.Step("a pull held past the server's patience is noticed once the server leaves its check unanswered", () =>
                A_files_project_wide_pull_held_past_the_servers_patience_is_noticed_once_the_server_leaves_its_check_unanswered(window));
        }
        finally
        {
            if (window.Settings != defaults)
            {
                window.ApplySettings(defaults);
            }
            window.Close();
        }
    }

    /// <summary>The Problems window's list as a person reads it, with filtering, inspection by name, navigation,
    /// layer rules and Roslyn line breaks.</summary>
    [AvaloniaFact]
    public void The_Problems_list_filters_counts_and_goes_to_each_problem_and_layer_rules()
    {
        MainWindow window = project.Open("Mixed.cs");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("warnings turned off and a filter's text leave only the matching errors, and the counts follow", () =>
            {
                Warnings_turned_off_and_a_filters_text_leave_only_the_matching_errors_and_the_counts_follow(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("a local and a local function never used are faded beside their warnings' waves and listed as warnings", () =>
            {
                A_local_and_a_local_function_never_used_are_faded_beside_their_warnings_waves_and_listed_as_warnings(window);
                ResetWindow(window, defaults);
            });
            Flow.Step("Run Inspection by Name runs the rule chosen over the solution whatever its severity and lists its places in the Inspection tab", () =>
            {
                Run_inspection_by_name_runs_the_rule_chosen_over_the_solution_whatever_its_severity_and_lists_its_places_in_the_inspection_tab(window);
                ResetWindow(window, defaults);
            });
            const string BrokenCaller = "static class Caller\n{\n    public static int Four() => Helper.Thrice(2);\n}\n";
            string callerPath = project.PathOf("Caller.cs");
            string originalCaller = File.ReadAllText(callerPath);
            try
            {
                File.WriteAllText(callerPath, BrokenCaller);
                WaitHeld(window, callerPath, BrokenCaller);
                Flow.Step("Next and Previous Error in Solution step through the Solution tab's errors from the caret, wrapping, and say why with the analysis off", () =>
                {
                    Next_and_previous_error_in_solution_step_through_the_solution_tabs_errors_from_the_caret_wrapping_and_say_why_with_the_analysis_off(window);
                    ResetWindow(window, defaults);
                });
                Flow.Step("a group opens and closes as every tree's row does, closed saying its count, and stays as left as the list refreshes", () =>
                {
                    A_group_opens_and_closes_as_every_trees_row_does_closed_saying_its_count_and_stays_as_left_as_the_list_refreshes(window);
                    ResetWindow(window, defaults);
                });
                File.WriteAllText(callerPath, originalCaller);
                WaitHeld(window, callerPath, originalCaller);
            }
            finally
            {
                if (File.ReadAllText(callerPath) != originalCaller)
                {
                    File.WriteAllText(callerPath, originalCaller);
                }
            }
            Flow.Step("a use breaking the folder's layer rules is marked in the editor, Problems and the map, and its fix lets the layer use the other",
                () => A_use_breaking_the_folders_layer_rules_is_marked_in_the_editor_Problems_and_the_map_and_its_fix_lets_the_layer_use_the_other(window, defaults));
            Flow.Step("a problem below line breaks only Roslyn counts is listed and gone to at its own line",
                () => A_problem_below_line_breaks_only_roslyn_counts_is_listed_and_gone_to_at_its_own_line(window, defaults));
        }
        finally
        {
            if (window.Settings != defaults)
            {
                window.ApplySettings(defaults);
            }
            window.Close();
        }
    }

    /// <summary>What a key costs the Problems window in a large solution with thousands of warnings.</summary>
    [AvaloniaFact]
    public void A_key_lists_only_the_open_files_problems_however_many_the_solution_has()
    {
        (MainWindow warnedWindow, string typedPath, int listed) = Warned(warnings: 200);
        AppSettings warnedDefaults = warnedWindow.Settings with { SolutionWideAnalysis = false };
        try
        {
            Flow.Step("a typing pause lists again only the open file's problems, however many the solution has", () =>
            {
                A_typing_pause_lists_again_only_the_open_files_problems_however_many_the_solution_has(warnedWindow, typedPath, listed);
                ResetTyped(warnedWindow, typedPath, listed);
            });
            Flow.Step("a key in a large solution lists the open file's problems without waiting for the whole project's analysis", () =>
                A_key_in_a_large_solution_lists_the_open_files_problems_without_waiting_for_the_whole_projects_analysis(warnedWindow, typedPath));
        }
        finally
        {
            warnedWindow.ApplySettings(warnedDefaults);
            warnedWindow.Close();
        }
    }

    /// <summary>Unloaded projects and MSBuild or NuGet toolset failures reported in the Problems window.</summary>
    [AvaloniaFact]
    public void An_unloaded_project_and_toolset_errors_are_listed_in_the_Problems_window()
    {
        project.Ensure(Project.UnloadedKind, Project.ToolsetKind);
        MainWindow standalone = Ui.OpenFolder(project.Unloaded);
        AppSettings standaloneDefaults = standalone.Settings;
        try
        {
            Flow.Step("the File tab says nothing checked a file of a project that failed to load, and lists it once the project loads",
                () => The_file_tab_says_nothing_checked_a_file_of_a_project_that_failed_to_load_and_lists_it_once_the_project_loads(standalone));
            SwitchStandalone(standalone, standaloneDefaults, project.Toolset);
            Flow.Step("a toolset row goes where msbuild placed it and shows its code, and a failed restore is listed once under its project",
                () => A_toolset_row_goes_where_msbuild_placed_it_and_shows_its_code_and_a_failed_restore_is_listed_once_under_its_project(standalone));
        }
        finally
        {
            if (standalone.Settings != standaloneDefaults)
            {
                standalone.ApplySettings(standaloneDefaults);
            }
            standalone.Close();
        }
    }

    /// <summary>A thousand files rewritten on disk at once reach the server from the folder's watcher.</summary>
    [AvaloniaFact]
    public void A_thousand_files_rewritten_on_disk_reach_the_server_and_list_their_new_problems() =>
        Flow.StepApart("a thousand files rewritten on disk reach the server from the folder's watcher and their new problems are listed",
            () => new ProblemsTests(project),
            t => t.A_thousand_files_rewritten_on_disk_reach_the_server_from_the_folders_watcher_and_their_new_problems_are_listed());

    /// <summary>A thousand files deleted side by side each leave Go to File and reach the server as gone.</summary>
    [AvaloniaFact]
    public void A_thousand_files_deleted_side_by_side_leave_go_to_file_and_reach_the_server() =>
        Flow.StepApart("a thousand files deleted side by side each leave Go to File and reach the server as gone",
            () => new ProblemsTests(project),
            t => t.A_thousand_files_deleted_side_by_side_each_leave_go_to_file_and_reach_the_server_as_gone());

    /// <summary>A thousand warned files deleted at once leave the open file's answers unstalled.</summary>
    [AvaloniaFact]
    public void A_thousand_warned_files_deleted_at_once_leave_open_file_answers_unstalled() =>
        Flow.StepApart("a thousand warned files deleted at once leave the open file's answers unstalled",
            () => new ProblemsTests(project),
            t => t.A_thousand_warned_files_deleted_at_once_leave_the_open_files_answers_unstalled());

    private void Solution_wide_analysis_lists_every_files_errors_and_follows_an_edit_that_breaks_a_file_nobody_has_open(MainWindow window)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        Assert.Null(problems.SolutionProblems);

        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");
        Problem bad = problems.SolutionProblems!.First(p => p.Code == "CS0029");
        Assert.EndsWith("Bad.cs", bad.Path, StringComparison.Ordinal);
        Assert.Equal(new TextPosition(2, 23), bad.Position);
        problems.Shown = ProblemsTab.Solution;
        Assert.Equal(["Sample", "Bad.cs"], problems.Rows.Where(r => r.Problem is null).Select(r => r.Label).Take(2));

        string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        int at = text.IndexOf("Twice", StringComparison.Ordinal);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(at, at + "Twice".Length));
        window.KeyTextInput("Thrice");
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Path?.EndsWith("Caller.cs", StringComparison.Ordinal) == true) == true,
            "the broken caller's error", TimeSpan.FromMinutes(1));
        Assert.Empty(problems.FileProblems);
        Assert.Equal(["Sample", "Bad.cs", "Caller.cs"], problems.Rows.Where(r => r.Problem is null).Select(r => r.Label));
        ListedAsAfresh(problems, "once the caller broke");

        window.KeyTextInput(" x");
        Ui.WaitFor(() => problems.FileProblems.Any(p => p.Severity == ProblemSeverity.Error), "the open file's error");
        Assert.Empty(problems.Problems);
        string helper = window.EditorArea.Active!.Path;
        Ui.WaitFor(() => problems.Rows.Any(r => r.Problem?.Path == helper), "the open file's error in the Solution tab");
        ListedAsAfresh(problems, "once the open file had an error");

        // The File tab lays its row out as the Solution tab does: the words alone, then the place, then the code.
        problems.Shown = ProblemsTab.File;
        ProblemRow inFile = problems.Rows.First(r => r.Problem is { Severity: ProblemSeverity.Error });
        problems.Shown = ProblemsTab.Solution;
        ProblemRow? inSolution = problems.Rows.FirstOrDefault(r => r.Problem is { } p && p.Path == helper && p.Position == inFile.Problem!.Position && p.Code == inFile.Problem.Code);
        Assert.True(inSolution is not null && inFile.Problem!.Code is { Length: > 0 } code && !inFile.Label.Contains(code, StringComparison.Ordinal)
            && (inFile.Label, inFile.Detail) == (inSolution.Label, inSolution.Detail),
            $"The File tab lists the open file's error as \"{inFile.Label}\" at \"{inFile.Detail}\" coded {inFile.Problem?.Code}, the Solution tab as \"{inSolution?.Label}\" at \"{inSolution?.Detail}\" coded {inSolution?.Problem?.Code}");

        window.ShowToolWindow(ToolWindowIds.Problems);
        problems.Shown = ProblemsTab.File;
        Avalonia.Controls.ListBox rows = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow).OfType<Avalonia.Controls.ListBox>().First();
        ProblemRow chosen = problems.Rows.First(r => r.Problem is { Severity: ProblemSeverity.Error });
        Ui.RightClick(Ui.Row(rows, chosen));
        Ui.Choose(rows.ContextMenu, "Copy Message");
        Ui.WaitFor(() => Ui.Clipboard(window) == chosen.Problem!.Message, "the message on the clipboard");

        // Next Tab and Previous Tab with the window's keys step its tabs, the editor's tabs left as they are.
        Ui.Click(Ui.Row(rows, chosen));
        Passenger.App.Workspace.OpenDocument shownFile = window.EditorArea.Active!;
        foreach ((string action, ProblemsTab expected) in new[] { (AppActions.NextTab, ProblemsTab.Solution), (AppActions.PreviousTab, ProblemsTab.File) })
        {
            Passenger.Editor.Keystroke keys = window.Actions.Keymap.ShortcutsFor(action).First(s => s.Second is null).First;
            Ui.Press(window, keys.Notation());
            Assert.True(problems.Shown == expected && window.EditorArea.Active == shownFile && window.ProblemsWindow.IsKeyboardFocusWithin,
                $"{keys.Display().Shown} in the Problems window shows its {problems.Shown} tab, not {expected}, the editors showing {window.EditorArea.Active?.Name}, the keys {(window.ProblemsWindow.IsKeyboardFocusWithin ? "kept" : "gone")}");
        }

        problems.Shown = ProblemsTab.Solution;
        int typed = window.EditorArea.CodeEditor.Document.Snapshot.ToString().IndexOf(" x", StringComparison.Ordinal);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(typed, typed + " x".Length));
        window.EditorArea.CodeEditor.Focus();
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => !problems.Rows.Any(r => r.Problem?.Path == helper), "the open file's rows to leave the Solution tab");
        Assert.Equal(["Sample", "Bad.cs", "Caller.cs"], problems.Rows.Where(r => r.Problem is null).Select(r => r.Label));
        ListedAsAfresh(problems, "once the open file was mended");

        // The status bar's solution error count shows the errors it counts; its menu turns the analysis off.
        problems.Shown = ProblemsTab.File;
        window.DockHost.Hide(ToolWindowIds.Problems);
        Avalonia.Controls.Button count = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(window, "AnalysisButton")!;
        Ui.Click(count);
        Assert.True(problems.Shown == ProblemsTab.Solution && window.DockHost.IsShown(ToolWindowIds.Problems) && window.Settings.SolutionWideAnalysis,
            $"A click on the status bar's solution error count left Problems {(window.DockHost.IsShown(ToolWindowIds.Problems) ? "shown" : "hidden")} on its {problems.Shown} tab, "
            + $"the analysis {(window.Settings.SolutionWideAnalysis ? "on" : "turned off")}, where a person looks for the errors it counts");
        Ui.RightClick(count);
        Assert.True(window.OpenContextMenu?.Items.OfType<Avalonia.Controls.MenuItem>().SingleOrDefault() is { IsChecked: true },
            "The solution error count's menu does not offer the analysis ticked as on");
        Ui.Choose(window.OpenContextMenu, "Toggle Solution-Wide Analysis");
        Assert.Null(problems.SolutionProblems);
        Assert.Equal(ProblemsTab.File, problems.Shown);
    }

    /// <summary>A file held open with no tab, as an agent's calls hold the files they read: the server's workspace pull leaves
    /// an open file out, so solution-wide analysis lists its problems from its own pull, made as it opens and as the code
    /// it uses changes, where they went missing for as long as the agent's calls held it.</summary>
    private void A_file_held_open_with_no_tab_keeps_its_problems_listed_and_follows_an_edit_that_breaks_it(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");
        (_, IDisposable badHeld) = window.EditorArea.Lend(project.PathOf("Bad.cs"));
        (_, IDisposable callerHeld) = window.EditorArea.Lend(project.PathOf("Caller.cs"));
        using (badHeld)
        using (callerHeld)
        {
            Ui.Settle();
            Assert.True(problems.SolutionProblems?.Any(p => p.Code == "CS0029" && p.Path?.EndsWith("Bad.cs", StringComparison.Ordinal) == true) == true,
                "Bad.cs's error left the Solution tab once Bad.cs was held open with no tab, as an agent's call holds the files it reads");
            string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
            int at = text.IndexOf("Twice", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(at, at + "Twice".Length));
            window.KeyTextInput("Thrice");
            Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Path?.EndsWith("Caller.cs", StringComparison.Ordinal) == true) == true,
                "the error of the caller held open with no tab", TimeSpan.FromMinutes(1));
        }
    }

    /// <summary>Files in tabs behind the one shown, as an attached agent's edits leave each file they change: an edit that
    /// breaks them has them pulled again one after another, never all at once, which with many tabs ran the server so far
    /// behind that it held every pull's solution (#2975); each lists its own error.</summary>
    private void Files_in_tabs_behind_the_one_shown_are_pulled_again_one_after_another_each_listing_the_error_an_edit_made_in_it(MainWindow window)
    {
        const int Behind = 6;
        Open(window, "BehindHelper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        for (int i = 0; i < Behind; i++)
        {
            Assert.Null(window.OpenFile(project.PathOf($"Behind{i}.cs")));
        }
        Assert.Null(window.OpenFile(project.PathOf("BehindHelper.cs")));
        Ui.Settle();
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        long since = System.Diagnostics.Stopwatch.GetTimestamp();
        Rename(window, "Twice", "Thrice");
        bool Listed(int i) => problems.SolutionProblems?.Any(p => p.Path?.EndsWith($"Behind{i}.cs", StringComparison.Ordinal) == true) == true;
        Ui.WaitFor(() => Enumerable.Range(0, Behind).All(Listed), () => $"the errors of the {Behind} files in tabs behind, {Enumerable.Range(0, Behind).Count(Listed)} listed",
            TimeSpan.FromMinutes(1));
        // The files behind alone, whatever the one shown pulls as the server's word comes; one is counted ended a moment after the next has begun.
        int under = 0, most = 0;
        foreach (Passenger.App.CSharp.AnalysisStep step in service.AnalysisSteps().Where(s => s.At >= since && Path.GetFileName(s.Source) is { } file && file.StartsWith("Behind", StringComparison.Ordinal) && file != "BehindHelper.cs"))
        {
            under += step.Kind switch { Passenger.App.CSharp.AnalysisStepKind.FilePullBegun => 1, Passenger.App.CSharp.AnalysisStepKind.FilePullEnded => -1, _ => 0 };
            most = Math.Max(most, under);
        }
        Assert.True(most is 1 or 2, $"{most} pulls of files behind were under way at once after an edit with {Behind} files in tabs behind the one shown, "
            + $"which are pulled one after another:\n{StepsSince(service, since, [])}");
    }

    /// <summary>Files in tabs behind the one shown, as an attached agent's edits leave each file they change: the server's word
    /// that colours moved, which it says about every second edit, has only the file on screen ask for its colours again and
    /// each file behind once shown, where every tab asked for its whole file's colours at once at each word (#2975).</summary>
    private void Files_in_tabs_behind_the_one_shown_ask_for_their_colours_again_only_once_shown_not_at_the_servers_word_that_colours_moved(MainWindow window)
    {
        const int Behind = 6;
        Open(window, "BehindHelper.cs");
        for (int i = 0; i < Behind; i++)
        {
            Assert.Null(window.OpenFile(project.PathOf($"Tinted{i}.cs")));
        }
        Assert.Null(window.OpenFile(project.PathOf("BehindHelper.cs")));
        bool Coloured(int i) => window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, project.PathOf($"Tinted{i}.cs"))).Highlighter
            is Passenger.Languages.CSharp.SemanticHighlighter { Asking: false };
        Ui.WaitFor(() => Enumerable.Range(0, Behind).All(Coloured), "the colours the files behind asked for as they opened");
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        Passenger.Lsp.LanguageServer server = service.Session!.Server;
        int asked = 0;
        bool shown = false;
        // Every ask of a file behind for its whole file's colours counted; held, and so done, once the one shown asks.
        Task shownAsked = server.HoldNext(service.For(window.EditorArea.Active!)!.Lsp!.ColoursMethod, parameters =>
        {
            if (parameters is not Passenger.Lsp.SemanticTokensParams { TextDocument.Uri: string uri } || !uri.Contains("/Tinted", StringComparison.Ordinal))
            {
                return false;
            }
            Interlocked.Increment(ref asked);
            return Volatile.Read(ref shown) && uri.EndsWith("/Tinted0.cs", StringComparison.Ordinal);
        }, Task.CompletedTask);
        int words = 0;
        EventHandler heard = (_, _) => Interlocked.Increment(ref words);
        server.ColoursRefreshRequested += heard;
        try
        {
            Rename(window, "Twice", "Thrice");
            Ui.WaitFor(() => Volatile.Read(ref words) > 0, "the server's word that colours moved after an edit", TimeSpan.FromMinutes(1));
            Ui.Settle();
            Assert.True(Volatile.Read(ref asked) == 0, $"The server's word that colours moved had the {Behind} files in tabs behind the one shown ask for "
                + $"their whole files' colours {asked} times, where none is drawn until shown: with an attached agent's tabs the server took every tab's at once");
            Volatile.Write(ref shown, true);
            Assert.Null(window.OpenFile(project.PathOf("Tinted0.cs")));
            Ui.WaitFor(() => shownAsked.IsCompleted, "Tinted0.cs, shown, asking for the colours the server's word passed over");
        }
        finally
        {
            server.ColoursRefreshRequested -= heard;
        }
    }

    /// <summary>Two open files of one project asked for their diagnostics together, as an agent's diagnostics of each asks:
    /// their project-wide parts, each Roslyn's whole analysis of the project, are never under way at once. The second is
    /// asked once the first has answered, so the server answers it from the first's analysis, where it made the whole
    /// analysis again for each, on a copy of the compilation each (#2975).</summary>
    private void Two_files_of_one_project_asked_for_their_diagnostics_together_take_turns_at_its_whole_analysis(MainWindow window)
    {
        Open(window, "Turn0.cs");
        AnalyseSolution(window);
        Assert.Null(window.OpenFile(project.PathOf("Turn1.cs")));
        Ui.Settle();
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        Passenger.Lsp.RoslynSession session = service.Session!;
        Passenger.Lsp.LspDocument Opened(string name) => service.For(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, project.PathOf(name))))!.Lsp!;
        static bool ProjectWide(object asked) => asked is Passenger.Lsp.DocumentDiagnosticParams
        {
            Identifier: Passenger.Lsp.LspDocument.ProjectWideSource, TextDocument.Uri: string uri,
        } && uri.Contains("/Turn", StringComparison.Ordinal);
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool other = false;
        bool otherWhileHeld = false;
        // The first file's project-wide pull held unsent until let go; the other's seen as it is asked.
        Task held = session.Server.HoldNext(Passenger.Lsp.LspMethods.DocumentDiagnostic, ProjectWide, released.Task);
        Task asked = session.Server.HoldNext(Passenger.Lsp.LspMethods.DocumentDiagnostic, parameters =>
        {
            if (!ProjectWide(parameters))
            {
                return false;
            }
            Volatile.Write(ref otherWhileHeld, !released.Task.IsCompleted);
            Volatile.Write(ref other, true);
            return true;
        }, Task.CompletedTask);
        Task<(IReadOnlyList<Passenger.Lsp.Diagnostic>, int)>[] pulls = [Opened("Turn0.cs").LastDiagnosticsAsync(wholeSolution: true),
            Opened("Turn1.cs").LastDiagnosticsAsync(wholeSolution: true)];
        // Pumped, not settled: the held pull stands for the server's work in flight until it is let go.
        Ui.PumpUntil(() => held.IsCompleted, "one file's project-wide pull, held");
        Ui.PumpUntil(() => session.ProjectWideWaiting > 0 || Volatile.Read(ref other), "the other file's project-wide pull, waiting its turn or asked");
        Assert.False(Volatile.Read(ref otherWhileHeld), "The other file's project-wide pull was asked while the first's was under way: the server "
            + "made the project's whole analysis for each at once, on a copy of the compilation each, as it did for every tab an attached agent left open");
        released.SetResult();
        Ui.PumpUntil(() => pulls.All(p => p.IsCompleted), "both files' diagnostics");
        Assert.True(pulls.All(p => p.IsCompletedSuccessfully) && asked.IsCompleted,
            $"Both files' diagnostics were to be answered once the first's turn ended, the other's project-wide part asked then: {string.Join(", ", pulls.Select(p => p.Status))}, the other asked: {asked.IsCompleted}");
    }

    /// <summary>Files no tab holds are analysed as a build analyses them: a code-style rule left at a suggestion is not run
    /// over them, where checking each local function of a large top-level program held a core for minutes (#3005), and is
    /// listed as a warning where the folder's .editorconfig raises it, by the rule's own severity or by its option's.</summary>
    private static void Closed_files_are_analysed_as_a_build_leaving_out_a_suggestion_and_listing_it_where_editorconfig_raises_it_to_a_warning(MainWindow window)
    {
        window.OpenFile("Program.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        Ui.WaitFor(() => !service.IsAnalysing && problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the first round of solution-wide analysis",
            TimeSpan.FromMinutes(2));
        string[] listed = [.. problems.SolutionProblems!.Where(p => p.Code == "IDE0062").Select(p => $"{Path.GetFileName(Path.GetDirectoryName(p.Path))} {p.Severity}").Order(StringComparer.Ordinal)];
        Assert.True(listed.SequenceEqual(["ByOption Warning", "ByRule Warning"], StringComparer.Ordinal),
            $"Solution-wide analysis listed IDE0062 (make local function static) as [{string.Join(", ", listed)}], where a build leaves the plain suggestion out "
            + "and warns where the folder's .editorconfig raises it, by the rule's severity and by its option's");
    }

    /// <summary>Run Inspection by Name, and an agent, asking for a rule whose analyzer throws on one of the project's files are told
    /// that it failed, in which project and what it threw: "no place" would read as clean code (#4284).</summary>
    private static void A_rule_whose_analyzer_throws_is_said_to_have_failed(MainWindow window)
    {
        Passenger.Roslyn.Extension.EditorConfigDiagnostic rule = new("PSGE4", "Throws", "Test", "warning", false, "Elsewhere", null);
        Hearing told = ActionWork.Hear();
        Ui.Await(window.RunInspectionAsync(rule), "the run of a rule whose analyzer throws", TimeSpan.FromMinutes(2));
        string expected = WindowWords.InspectionThrew(WindowWords.InspectionFoundNone(rule.Id, rule.Title, 1), Words.Verbatim("Sample"), Words.Verbatim("InvalidOperationException: on One.cs")).Shown;
        Assert.Equal(expected, window.BottomPanel.Problems.InspectionSaid);
        Assert.True(told.Outcome is { Failed: true } outcome && outcome.Said.Shown == expected, $"The run is told of as {told.Outcome}");
        string answer = System.Text.Json.JsonSerializer.Serialize(Ui.Await(new PassengerTools(window).Diagnostics(rule: rule.Id, severity: "error"), "an agent's run of it", TimeSpan.FromMinutes(2)));
        Assert.True(answer.Contains("Sample", StringComparison.Ordinal) && answer.Contains("InvalidOperationException: on One.cs", StringComparison.Ordinal), $"An agent's run of a rule whose analyzer throws is answered: {answer}");
    }

    /// <summary>An open file's diagnostics from analysing its whole project run only the analyzers that can report outside
    /// the file they analyse, those with a compilation-end or symbol-start action, never every analyzer over every other file,
    /// which on a project with one huge method took minutes after each pause (#3011): reports into the open file from a
    /// compilation's end and from a partial type's end in other files show at their own severity, a suggestion, where an
    /// analyzer of another file's tree is not run for it; and the open file's unused private field still fades.</summary>
    private static void An_open_files_project_wide_diagnostics_come_from_the_analyzers_that_report_elsewhere_alone_its_suggestions_and_fading_kept(MainWindow window)
    {
        AnalyseSolution(window);
        window.OpenFile("Open.cs");
        string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        IReadOnlyList<Marker> Markers() => window.EditorArea.Active!.Markers;
        string Marked() => string.Join("; ", Markers().Select(m => $"{m.Code} {m.Kind}{(m.Faded ? " faded" : "")} {text[m.Range.Start..m.Range.End]}"));
        Ui.WaitFor(() => Markers().Any(m => m.Code == "PSGE1") && Markers().Any(m => m.Code == "PSGE3") && Markers().Any(m => m.Code == "IDE0051"),
            () => $"the reports from the compilation's end and from Halves' end, and the unused field's fading, in Open.cs; it is marked [{Marked()}]",
            TimeSpan.FromMinutes(2));
        Marker unused = Markers().First(m => m.Code == "IDE0051");
        Assert.True(Markers().Where(m => m.Code is "PSGE1" or "PSGE3").All(m => m.Kind == MarkerKind.Info)
            && unused is { Kind: MarkerKind.Unnecessary } or { Faded: true } && text[unused.Range.Start..unused.Range.End] == "never" && Markers().All(m => m.Code != "PSGE2"),
            $"Open.cs is marked [{Marked()}], where an analyzer's reports from the compilation's end and from a partial type's end in other files are "
            + "suggestions, the unused field fades, and an analyzer of another file's tree is not run for the open file's project-wide diagnostics");
    }

    /// <summary>The server's word that its solution moved lets go of every ask of its analysis, asked again at once: a project let go of
    /// partway and still made of what it was is not analysed from its start again, which cost a person a second analysis of it
    /// each time a load's word came then. An analyzer holds the analysis at its end while its ask is let go and another comes.</summary>
    private static void An_analysis_whose_ask_was_let_go_is_taken_by_the_next(MainWindow window)
    {
        AnalyseSolution(window);
        PassengerTools agent = new(window);
        string second = Path.Combine(window.Folder!, "Lib", "Second.cs"), was = File.ReadAllText(second);
        string held = TestFolders.Create("analysis-held-");
        string[] Runs() => [.. Directory.GetFiles(held, "run-*").Select(f => Path.GetFileName(f).Split('-')[1])];
        try
        {
            Ui.Await(agent.Diagnostics("Lib/Second.cs"), "the file's problems before", TimeSpan.FromMinutes(2));
            File.WriteAllText(second, $"{was}// Held by {held}\n");
            using CancellationTokenSource letGo = new();
            // Of the file changed, which an agent's look waits for; the next of another, as the solution's moves make the project a new one.
            Task asked = agent.Diagnostics("Lib/Second.cs", cancel: letGo.Token);
            Ui.WaitFor(() => Runs().Length > 0, () => $"the project's analysis to come to its end, held there; its ask is {asked.Status}", TimeSpan.FromMinutes(2));
            letGo.Cancel();
            Ui.Await(asked.Ended(), "the ask let go");
            Task<object> next = agent.Diagnostics("Lib/Counted.cs");
            Ui.Hold(TimeSpan.FromMilliseconds(500), "a moment for the next ask to reach the server, which the analysis held hears");
            File.WriteAllText(Path.Combine(held, "go"), string.Empty);
            Ui.Await(next, "the next ask's answer", TimeSpan.FromMinutes(2));
            // Solution-wide analysis runs an instance of its own beside the one that answers for a file: each once.
            string[] runs = Runs();
            Assert.True(runs.Length == runs.Distinct().Count(), $"A project whose analysis was let go of partway was analysed again as it stood: the analyzers that ran, by instance: {string.Join(", ", runs)}");
        }
        finally
        {
            File.WriteAllText(Path.Combine(held, "go"), string.Empty);
            File.WriteAllText(second, was);
            Ui.Settle();
        }
    }

    /// <summary>An agent asks for one file's problems after another: opening each makes the server's project a new one made of what
    /// it was, whose analysis by what reports into a file from elsewhere is taken as done (an analyzer counts them). A change in
    /// the app leaves the library's as it was, and one inside a method of the library the app's, which sees only what the library
    /// declares; once that is otherwise, the app's is made again (#4333).</summary>
    private static void One_files_problems_after_anothers_cost_the_project_one_analysis(MainWindow window)
    {
        AnalyseSolution(window);
        PassengerTools agent = new(window);
        string folder = window.Folder!, second = Path.Combine(folder, "Lib", "Second.cs"), app = Path.Combine(folder, "App", "Counted.cs");
        string was = File.ReadAllText(second), appWas = File.ReadAllText(app);
        string rules = Path.Combine(folder, "Lib", ".editorconfig"), names = Path.Combine(folder, "Lib", "Names.txt"), counted = Path.Combine(folder, "Lib", "Counted.cs");
        string namesWere = File.ReadAllText(names), countedWas = File.ReadAllText(counted);
        int Counted(string after, string project = "Lib")
        {
            string told = System.Text.Json.JsonSerializer.Serialize(Ui.Await(agent.Diagnostics($"{project}/Counted.cs"), $"an agent's look at a file's problems {after}", TimeSpan.FromMinutes(2)));
            System.Text.RegularExpressions.MatchCollection counted = System.Text.RegularExpressions.Regex.Matches(told, $@"{project} analysed (\d+) times");
            Assert.True(counted.Count > 0, $"{project}'s file, asked about {after}, has no word from the analyzer that counts its project's analyses: {told}");
            return counted.Max(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        }
        void Asked(string path) => Ui.Await(agent.Diagnostics(path), $"an agent's look at {path}'s problems", TimeSpan.FromMinutes(2));
        try
        {
            int first = Counted("first");
            Asked("Lib/Second.cs");
            Asked("Lib/Third.cs");
            Assert.Equal(first, Counted("after two others of its project"));
            File.WriteAllText(app, appWas + "// Changed.\n");
            int above = Counted("changed", "App");
            Assert.Equal(first, Counted("after a change in a project it doesn't use"));
            File.WriteAllText(second, was.Replace("=> 2", "=> 22", StringComparison.Ordinal));
            Asked("Lib/Second.cs");
            Assert.Equal(above, Counted("after a change inside a method of the library it uses", "App"));
            File.WriteAllText(second, was.Replace("int Two()", "int Two(int more = 0)", StringComparison.Ordinal));
            Asked("Lib/Second.cs");
            int declared = Counted("after a method of the library takes more", "App");
            Assert.True(declared > above, "A project was not analysed again once what it uses of another is declared otherwise");

            // What is kept never answers for code that is no longer so: what a generator of the library declares for the app to use, ...
            File.WriteAllText(names, namesWere + "More\n");
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(async () => await CountedNowAsync("App") > declared, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)), "the app's problems once the library's generator declares more"),
                "The app was not analysed again once a generator of the library it uses declared more");
            // ... a severity another program wrote, ...
            File.WriteAllText(rules, "[*.cs]\ndotnet_diagnostic.PSGR1.severity = error\n");
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(async () => (await SaidAsync("Lib")).Contains("\"error\"", StringComparison.Ordinal), TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)), "the library's problems once its .editorconfig was written"),
                "A file is answered for by the severity its .editorconfig gave before");
            // ... and a file deleted and made again as it was, which the server knows by another id.
            File.Delete(counted);
            Asked("Lib/Third.cs");
            File.WriteAllText(counted, countedWas);
            Assert.True(Ui.Await(Waiting.Apart(() => Waiting.UntilAsync(async () => await CountedNowAsync("Lib") > 0, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken)), "the problems of a file made again"),
                "A file deleted and made again as it was is answered for as having no problem");
        }
        finally
        {
            File.WriteAllText(second, was);
            File.WriteAllText(app, appWas);
            File.WriteAllText(names, namesWere);
            File.WriteAllText(counted, countedWas);
            File.Delete(rules);
            Ui.Settle();
        }

        async Task<string> SaidAsync(string project) => System.Text.Json.JsonSerializer.Serialize(await agent.Diagnostics($"{project}/Counted.cs"));

        async Task<int> CountedNowAsync(string project) => System.Text.RegularExpressions.Regex.Matches(await SaidAsync(project), $@"{project} analysed (\d+) times")
            .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
    }

    /// <summary>Solution-wide analysis analyses each project once for what it is made of (an analyzer counts each project's
    /// analyses as it stands), where the server's refresh after each load had every project analysed again, one at a time,
    /// keeping a terminal build's old errors listed for minutes on a large solution (#3173): through the app's project file
    /// changed outside, then an error written into it outside, listed, and gone with nothing asked once its fix is written
    /// and a terminal's build follows.</summary>
    private static void A_project_made_of_what_it_was_is_not_analysed_again_and_an_error_written_outside_goes_once_a_terminals_build_follows_its_fix(MainWindow window)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        string? Counted(string project) => problems.SolutionProblems?.FirstOrDefault(p => p.Code == "PSGR1" && p.Message.StartsWith(project + " ", StringComparison.Ordinal))?.Message;
        string Listed() => string.Join("; ", problems.SolutionProblems?.Select(p => $"{p.Code} {p.Message}") ?? []);
        void Settled(string after) => Ui.WaitFor(() => !service.IsAnalysing && !service.IsChecking && Counted("Lib") is not null && Counted("App") is not null
            && problems.SolutionProblems!.All(p => p.Severity != ProblemSeverity.Error),
            () => $"both projects' analyses counted {after}, with no error; the list holds [{Listed()}]", TimeSpan.FromMinutes(2));
        void AnalysedOnce(string after) => Assert.True(Counted("Lib") is { } lib && lib.EndsWith(" 1 times as it stands", StringComparison.Ordinal)
            && Counted("App") is { } app && app.EndsWith(" 1 times as it stands", StringComparison.Ordinal),
            $"{after}, a project was analysed again made of what it was: the analyzer counting each project's analyses says [{Counted("Lib")}; {Counted("App")}]; its steps: {string.Join("; ", service.AnalysisSteps())}");
        Settled("as the folder opened");
        AnalysedOnce("As the folder opened");

        string project = Path.Combine(window.Folder!, "App", "App.csproj");
        long written = System.Diagnostics.Stopwatch.GetTimestamp();
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "  <Description>Changed outside</Description>\n  </PropertyGroup>", StringComparison.Ordinal));
        bool RoundAfterRefresh()
        {
            IReadOnlyList<Passenger.App.CSharp.AnalysisStep> steps = service.AnalysisSteps();
            return steps.FirstOrDefault(s => s.At > written && s.Kind == Passenger.App.CSharp.AnalysisStepKind.Refreshed) is { At: > 0 } refreshed
                && steps.Any(s => s.At > refreshed.At && s.Kind == Passenger.App.CSharp.AnalysisStepKind.Analysed) && !service.IsChecking;
        }
        Ui.WaitFor(RoundAfterRefresh, () => $"the server's refresh as it loads the app again, and a round after it; the analysis's steps: {string.Join("; ", service.AnalysisSteps())}",
            TimeSpan.FromMinutes(2));
        Settled("once the app's project file changed outside");
        AnalysedOnce("Once the app's project file changed outside");

        string app = Path.Combine(window.Folder!, "App", "Counted.cs");
        string mended = File.ReadAllText(app);
        File.WriteAllText(app, mended.Replace("Shared.Two()", "Shared.Three()", StringComparison.Ordinal));
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0117" && p.Path is { } path && PathNames.Same(path, app)) == true,
            () => $"the error written into the app outside Passenger, the list holding [{Listed()}]", TimeSpan.FromMinutes(2));
        File.WriteAllText(app, mended);
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Path.Combine(window.Folder!, "Kept.slnx")]), limit: Restore.Limit)),
            "the terminal's dotnet build", Restore.Limit + TestFolders.Spare);
        Assert.True(built.Succeeded, $"The terminal's dotnet build of the solution failed:\n{built.Output}{built.Error}");
        Settled("once the app's fix was written and a terminal's build followed, with nothing asked");
        AnalysedOnce("Made again of what it was by its fix and a terminal's build");
    }

    /// <summary>An analyzer saying at each compilation's end how many times that project has been analysed in this process as
    /// it stands (its files, references and build options), counted where every load context of it sees the one count.</summary>
    private const string CountingAnalyzer = """
        using System;
        using System.Collections.Immutable;
        using System.Linq;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.Diagnostics;
        using Microsoft.CodeAnalysis.Text;

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class Counted : DiagnosticAnalyzer
        {
            private static readonly DiagnosticDescriptor Rule = new("PSGR1", "Counted", "{0} analysed {1} times as it stands", "Test", DiagnosticSeverity.Warning, true);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.EnableConcurrentExecution();
                context.RegisterCompilationStartAction(start => start.RegisterCompilationEndAction(end =>
                {
                    string name = end.Compilation.AssemblyName ?? "";
                    AnalyzerConfigOptions options = end.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
                    string stands = name
                        + "\n" + string.Join("\n", end.Compilation.References.Select(r => r.Display).OrderBy(d => d, StringComparer.Ordinal))
                        + "\n" + string.Join("\n", end.Compilation.SyntaxTrees.Select(t => t.FilePath + "\n" + t.GetText().ToString()).OrderBy(t => t, StringComparer.Ordinal))
                        + "\n" + string.Join("\n", options.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => options.TryGetValue(k, out string? value) ? k + "=" + value : k));
                    int runs;
                    lock (AppDomain.CurrentDomain)
                    {
                        runs = (AppDomain.CurrentDomain.GetData("PSGR1 " + stands) as int? ?? 0) + 1;
                        AppDomain.CurrentDomain.SetData("PSGR1 " + stands, runs);
                    }
                    // Held where a file says so, until the test lets it go on, half a minute at most.
                    string? held = end.Compilation.SyntaxTrees.Select(t => t.GetText().ToString().Split(new[] { "// Held by " }, StringSplitOptions.None))
                        .FirstOrDefault(t => t.Length > 1)?[1].Trim();
                    if (held != null)
                    {
                        System.IO.File.WriteAllText(System.IO.Path.Combine(held, "run-" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this) + "-" + Guid.NewGuid().ToString("N")), "");
                        for (int i = 0; i < 600 && !System.IO.File.Exists(System.IO.Path.Combine(held, "go")); i++)
                        {
                            System.Threading.Thread.Sleep(50);
                        }
                    }
                    SyntaxTree? counted = end.Compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath.EndsWith("Counted.cs", StringComparison.Ordinal));
                    if (counted != null)
                    {
                        end.ReportDiagnostic(Diagnostic.Create(Rule, Location.Create(counted, new TextSpan(0, 5)), name, runs));
                    }
                }));
            }
        }

        [Generator(LanguageNames.CSharp)]
        public sealed class Named : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context) => context.RegisterSourceOutput(
                context.AdditionalTextsProvider.Where(t => t.Path.EndsWith("Names.txt", StringComparison.Ordinal)).Select((t, cancel) => t.GetText(cancel)?.ToString() ?? ""),
                (made, names) => made.AddSource("Names.g.cs", "public static class Names { " + string.Concat(names.Split('\n').Where(n => n.Trim().Length > 0)
                    .Select(n => "public static int " + n.Trim() + "() => 1; ")) + "}"));
        }
        """;

    /// <summary>A project's analyzers reporting into Open.cs: PSGE1 at its compilation's end, PSGE2 from its analysis of
    /// Other.cs's tree, PSGE3 at the end of Halves, a partial type of two other files; all three suggestions.</summary>
    private const string ElsewhereAnalyzers = """
        using System.Collections.Immutable;
        using System.Linq;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.Diagnostics;
        using Microsoft.CodeAnalysis.Text;

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class AtTheEnd : DiagnosticAnalyzer
        {
            private static readonly DiagnosticDescriptor Rule = new("PSGE1", "At the end", "Said at the compilation's end", "Test", DiagnosticSeverity.Info, true,
                customTags: WellKnownDiagnosticTags.CompilationEnd);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.EnableConcurrentExecution();
                context.RegisterCompilationStartAction(start => start.RegisterCompilationEndAction(end =>
                {
                    SyntaxTree open = end.Compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath.EndsWith("Open.cs"));
                    if (open != null)
                    {
                        end.ReportDiagnostic(Diagnostic.Create(Rule, Location.Create(open, new TextSpan(0, 5))));
                    }
                }));
            }
        }

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class FromAnother : DiagnosticAnalyzer
        {
            private static readonly DiagnosticDescriptor Rule = new("PSGE2", "From another file", "Said from Other.cs's tree", "Test", DiagnosticSeverity.Info, true);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.EnableConcurrentExecution();
                context.RegisterCompilationStartAction(start =>
                {
                    SyntaxTree open = start.Compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath.EndsWith("Open.cs"));
                    start.RegisterSyntaxTreeAction(tree =>
                    {
                        if (open != null && tree.Tree.FilePath.EndsWith("Other.cs"))
                        {
                            tree.ReportDiagnostic(Diagnostic.Create(Rule, Location.Create(open, new TextSpan(0, 5))));
                        }
                    });
                });
            }
        }

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class AtHalvesEnd : DiagnosticAnalyzer
        {
            private static readonly DiagnosticDescriptor Rule = new("PSGE3", "At the type's end", "Said at Halves' end", "Test", DiagnosticSeverity.Info, true);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.EnableConcurrentExecution();
                context.RegisterSymbolStartAction(start =>
                {
                    if (start.Symbol.Name == "Halves")
                    {
                        start.RegisterSymbolEndAction(end =>
                        {
                            SyntaxTree open = end.Compilation.SyntaxTrees.FirstOrDefault(t => t.FilePath.EndsWith("Open.cs"));
                            if (open != null)
                            {
                                end.ReportDiagnostic(Diagnostic.Create(Rule, Location.Create(open, new TextSpan(0, 5))));
                            }
                        });
                    }
                }, SymbolKind.NamedType);
            }
        }

        [DiagnosticAnalyzer(LanguageNames.CSharp)]
        public sealed class Throwing : DiagnosticAnalyzer
        {
            // Off unless it is asked for, so it throws in no run but Run Inspection's.
            private static readonly DiagnosticDescriptor Rule = new("PSGE4", "Throws", "Never said", "Test", DiagnosticSeverity.Warning, false);

            public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

            public override void Initialize(AnalysisContext context)
            {
                context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
                context.EnableConcurrentExecution();
                context.RegisterSyntaxTreeAction(tree =>
                {
                    if (tree.Tree.FilePath.EndsWith("One.cs"))
                    {
                        throw new System.InvalidOperationException("on One.cs");
                    }
                });
            }
        }
        """;

    /// <summary>Problems' Refresh, a button of the window's action: it looks at the disk again, has the solution analysed
    /// anew, its pulls asked again from nothing kept, its ring turning until that round has listed what it found, and tells
    /// the solution's errors once done, where Problems had no way to have the solution checked again (#3173).</summary>
    private void Refresh_in_problems_analyses_the_solution_anew_its_ring_turning_and_tells_the_errors_it_lists_once_done(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");
        window.ShowToolWindow(ToolWindowIds.Problems);
        Avalonia.Controls.Button refresh = window.ProblemsWindow.Refresh;
        Ui.WaitFor(() => Avalonia.Controls.TopLevel.GetTopLevel(refresh) is not null,
            () => $"Refresh in the Problems window, {(window.DockHost.IsShown(ToolWindowIds.Problems) ? "shown" : "hidden")}, its bar {(refresh.Parent is null ? "missing it" : "holding it")}");
        List<string> stages = [];
        bool ringed = false;
        string? told = null;
        EventHandler<WorkChange> onChanged = (_, change) =>
        {
            if (change.Work.Id == AppActions.RefreshProblems && !change.Ended)
            {
                stages.Add(change.Work.Stage.English);
                ringed |= refresh.Content is Avalonia.Controls.Panel { Children: [_, WorkingRing] };
            }
        };
        EventHandler<(bool Succeeded, Words Said)> onTold = (_, said) => told ??= said.Said.English;
        window.Actions.Work.Changed += onChanged;
        window.Actions.Work.Told += onTold;
        try
        {
            int Asked() => window.CSharpService!.Session!.Server.WorkspaceDiagnosticSources.Sum(window.CSharpService.PullsAsked);
            int asked = Asked();
            Ui.Click(refresh);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.RefreshProblems) is null, () => $"Refresh to end, at {string.Join(" > ", stages)}", TimeSpan.FromMinutes(1));
            int askedSince = Asked() - asked;
            Assert.True(stages.SequenceEqual(["Looking at the files on disk again", "Analyzing the solution anew"]) && ringed && askedSince > 0
                && told == "Problems refreshed: 1 error in the solution" && problems.SolutionProblems?.Count(p => p.Code == "CS0029") == 1,
                $"Refresh went through [{string.Join(" > ", stages)}], its ring {(ringed ? "turning" : "never shown")}, {askedSince} pulls asked anew, and told \"{told}\", "
                + $"the Solution tab listing {problems.SolutionProblems?.Count(p => p.Code == "CS0029")} of Bad.cs's error: a person can't tell the solution was checked again");
            Assert.False(ActionButtons.IsWorking(refresh) || refresh.Content is Avalonia.Controls.Panel { Children: [_, WorkingRing] }, "Refresh's ring went on turning once it was done");
            Assert.True(refresh.IsEnabled, $"Refresh stayed greyed once it was done, saying \"{ToolButtons.WhyGreyed(refresh)?.English}\", so it can't be asked again");
        }
        finally
        {
            window.Actions.Work.Changed -= onChanged;
            window.Actions.Work.Told -= onTold;
        }
    }

    /// <summary>Solution-wide analysis turned on by the status bar's action, from off whatever the settings opened on.</summary>
    internal static void AnalyseSolution(MainWindow window)
    {
        window.ApplySettings(window.Settings with { SolutionWideAnalysis = false });
        window.Perform(AppActions.ToggleSolutionAnalysis);
        Assert.True(window.Settings.SolutionWideAnalysis, "The status bar's action left solution-wide analysis off");
    }

    /// <summary>A loose C# file outside every project, open with solution-wide analysis on, is listed alike in the File and
    /// Solution tabs: its suggestions on code the compiler calls unnecessary (a value assigned and never read) among them,
    /// each faded under its wave, where the File tab once left them out (#3084).</summary>
    private void A_loose_files_problems_are_listed_alike_in_the_file_and_solution_tabs_those_on_unnecessary_code_among_them(MainWindow window, AppSettings defaults)
    {
        string folder = TestFolders.Create("loose-");
        string loose = Path.Combine(folder, "Loose.cs");
        File.WriteAllText(loose, "class Loose\n{\n    void Make()\n    {\n        int unused = 0;\n        var list = new System.Collections.Generic.List<int>();\n    }\n}\n");
        try
        {
            Open(window, "Helper.cs");
            ProblemsModel problems = window.BottomPanel.Problems;
            AnalyseSolution(window);
            Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "Bad.cs's error");
            window.OpenFile(loose);
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.For(opened)?.Lsp is not null, () => $"the language server to hold {opened.Name}");
            Ui.Await(window.CSharpService!.For(opened)!.RefreshDiagnosticsAsync(), $"{opened.Name}'s diagnostics");
            string[] InFile() => [.. problems.FileProblems.Select(p => $"{p.Severity} {p.Code} {p.Position}").Order(StringComparer.Ordinal)];
            string[] InSolution() => [.. (problems.SolutionProblems ?? []).Where(p => p.Path is { } at && PathNames.Same(at, opened.Path))
                .Select(p => $"{p.Severity} {p.Code} {p.Position}").Order(StringComparer.Ordinal)];
            Ui.WaitFor(() => InFile().Any(p => p.Contains("IDE0059", StringComparison.Ordinal)) && InFile().SequenceEqual(InSolution()),
                () => $"{opened.Name}'s problems listed alike, its unread value's among them: the File tab lists [{string.Join("; ", InFile())}], the Solution tab [{string.Join("; ", InSolution())}]");
            Marker unread = opened.Markers.First(m => m.Code == "IDE0059");
            Assert.True(unread is { Kind: MarkerKind.Info, Faded: true }, $"{opened.Name}'s unread value is marked {unread.Kind}{(unread.Faded ? ", faded" : string.Empty)}, not faded under its wave");
        }
        finally
        {
            ResetWindow(window, defaults);
            TestFolders.Delete(folder);
        }
    }

    /// <summary>The Solution tab's rows, as the pulls since it was shown left them, are those it lists afresh.</summary>
    private static void ListedAsAfresh(ProblemsModel problems, string when)
    {
        string[] Listed() => [.. problems.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{r.Label}  {r.Detail}")];
        string[] kept = Listed();
        problems.Shown = ProblemsTab.File;
        problems.Shown = ProblemsTab.Solution;
        string[] afresh = Listed();
        Assert.True(kept.SequenceEqual(afresh),
            $"The Solution tab's rows {when} are not those it lists afresh:\n{string.Join('\n', kept)}\n\nAfresh:\n{string.Join('\n', afresh)}");
    }

    /// <summary>Solution-wide analysis's first round is over once the server has analysed every source, not once it answers,
    /// which it may leave until the next change: a round's pull asked again as the solution moved, after the pull before it
    /// had taken that change, is held open with nothing coming to end it. With the first pull's answer held, the round ends
    /// and the Solution tab lists the closed file's error.</summary>
    private void The_first_round_ends_once_the_server_has_analysed_every_source_though_its_answer_waits(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        Passenger.Lsp.LanguageServer server = service.Session!.Server;
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Task holding = server.HoldNextAnswer(Passenger.Roslyn.Extension.ExtensionMethods.WorkspaceDiagnostic,
                p => p is Passenger.Lsp.WorkspaceDiagnosticParams { Identifier: "WorkspaceDocumentsAndProject" }, answered.Task);
            AnalyseSolution(window);
            // Pumped, not settled: a held answer is work in flight.
            bool Ended() => !service.IsAnalysing && problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true;
            Assert.True(Ui.Pumped(Ended, TimeSpan.FromSeconds(90)),
                $"Solution-wide analysis's first round {(service.IsAnalysing ? "was still under way" : "ended")} with its first pull "
                + $"{(holding.IsCompleted ? "answered and its answer held" : "let go or unanswered")}, the closed file's error "
                + $"{(problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true ? "listed" : "not listed")}{Ui.ServerLogTail()}");
        }
        finally
        {
            answered.TrySetResult();
        }
    }

    /// <summary>A file's project-wide pull, which the window makes of its own accord and nobody waits on, held by the server
    /// past its patience while it answers Passenger's checks, is said in the log alone, never as the notice that the server
    /// is slow to answer; a hover held as long, which someone waits on, is noticed.</summary>
    private void A_files_project_wide_pull_held_past_the_servers_patience_is_said_in_the_log_alone_where_a_hover_is_noticed(MainWindow window)
    {
        SlowAnswers slow = new(window, checkLimit: null);
        try
        {
            Task pulled = slow.HoldProjectWidePull();
            window.KeyTextInput(" ");
            Ui.PumpUntil(() => pulled.IsCompleted, "the file's project-wide pull to be answered, and its answer held");
            Passenger.Lsp.LongWait pull = slow.SaidOf(SlowAnswers.ProjectWidePull);
            Assert.True(pull.Conversation.Contains("it answered Passenger's check", StringComparison.Ordinal),
                $"The server was to answer Passenger's checks while the pull waited: {pull.Conversation}");
            Assert.False(pull.Told, $"A pull nobody waits on, past the server's patience while it answers its checks, was to be the log's alone: {pull.Asked}: {pull.Conversation}");
            slow.HeardByTheWindow();
            Assert.True(slow.Noticed.Count == 0,
                $"The window said the server was slow to answer a pull nobody waits on, while it answered its checks: {string.Join(" | ", slow.Noticed)}");
            Assert.EndsWith(", nobody waiting on it", pull.Asked, StringComparison.Ordinal);
            Assert.Contains($"(process {slow.Server.ProcessId}): {pull.Asked}: ", Ui.IdeLog(), StringComparison.Ordinal);

            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Twi");
            string hovering = window.CSharpService!.For(window.EditorArea.Active!)!.Lsp!.HoverMethod;
            Task hovered = slow.Server.HoldNextAnswer(hovering, _ => true, slow.Released);
            // Pumped, not settled: the held pull stands for the server's work in flight until it is let go.
            Ui.Run(window, AppActions.QuickDocumentation, settle: false);
            Ui.PumpUntil(() => hovered.IsCompleted, "the hover's answer to be held");
            Passenger.Lsp.LongWait hover = slow.SaidOf(hovering);
            Assert.True(hover.Told, $"A hover past the server's patience, which someone waits on, was to be told: {hover.Asked}: {hover.Conversation}");
            slow.HeardByTheWindow();
            Assert.True(slow.Noticed.Any(n => n.Contains($"{hovering} has waited ", StringComparison.Ordinal)),
                $"The window did not say the server was slow to answer the hover it held; it said: {string.Join(" | ", slow.Noticed)}");
        }
        finally
        {
            slow.Dispose();
        }
    }

    /// <summary>A file's project-wide pull, which nobody waits on, held by the server past its patience once Passenger's
    /// check of it has gone unanswered as long as a request waits before the server is checked, is noticed as the server
    /// slow to answer: it has stopped answering at all.</summary>
    private void A_files_project_wide_pull_held_past_the_servers_patience_is_noticed_once_the_server_leaves_its_check_unanswered(MainWindow window)
    {
        Open(window, "Helper.cs");
        // Never called not responding, which would end the server the class shares.
        SlowAnswers slow = new(window, checkLimit: TimeSpan.FromMinutes(10));
        try
        {
            Task checking = slow.Server.HoldNext(Passenger.Lsp.LspMethods.FoldingRange, Passenger.Lsp.LanguageServer.IsCheck, slow.Released);
            Task pulled = slow.HoldProjectWidePull();
            window.KeyTextInput(" ");
            Ui.PumpUntil(() => pulled.IsCompleted && checking.IsCompleted,
                "the file's project-wide pull to be answered and Passenger's check of the server to be asked, both held");
            Passenger.Lsp.LongWait pull = slow.SaidOf(SlowAnswers.ProjectWidePull);
            Assert.True(pull.Told, $"A pull past the server's patience, its check unanswered, was to be told: {pull.Asked}: {pull.Conversation}");
            slow.HeardByTheWindow();
            Assert.True(slow.Noticed.Any(n => n.Contains($"{SlowAnswers.ProjectWidePull} has waited ", StringComparison.Ordinal)),
                $"The window did not say the server was slow to answer while its check went unanswered; it said: {string.Join(" | ", slow.Noticed)}");
        }
        finally
        {
            slow.Dispose();
        }
    }

    /// <summary>A window's server held to short limits with solution-wide analysis on, until let go: checked once a request
    /// has waited two seconds, patient for six (both as much longer as the run is slower), what it says of each request
    /// past that and what the window notices of them kept, and its word that diagnostics moved held, so no pull asked again
    /// lets a held one go. Its limits are put back as it is let go, the server being the class's.</summary>
    private sealed class SlowAnswers : IDisposable
    {
        public static readonly string ProjectWidePull = $"{Passenger.Lsp.LspMethods.DocumentDiagnostic} ({Passenger.Lsp.LspDocument.ProjectWideSource})";

        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Passenger.App.CSharp.CSharpService csharp;
        private readonly (TimeSpan Slow, TimeSpan Limit, TimeSpan Patience) kept;
        private readonly Lock reading = new();
        private readonly List<Passenger.Lsp.LongWait> said = [];
        private readonly List<string> noticed = [];

        public SlowAnswers(MainWindow window, TimeSpan? checkLimit)
        {
            csharp = window.CSharpService!;
            Server = csharp.Session!.Server;
            AnalyseSolution(window);
            Ui.WaitFor(() => Server.DiagnosticSources.Contains(Passenger.Lsp.LspDocument.ProjectWideSource),
                "the server to give files a project-wide source of diagnostics, as it does analysing the whole solution");
            kept = (Server.SlowRequest, Server.ResponseLimit, Server.Patience);
            Server.Waited += OnWaited;
            csharp.WaitedLong += OnNoticed;
            (Server.SlowRequest, Server.Patience) = (TimeSpan.FromSeconds(2).Scaled(), TimeSpan.FromSeconds(6).Scaled());
            Server.ResponseLimit = checkLimit ?? Server.ResponseLimit;
            csharp.HoldRefreshes(released.Task);
        }

        public Passenger.Lsp.LanguageServer Server { get; }

        /// <summary>Done once the test lets go of what it holds.</summary>
        public Task Released => released.Task;

        /// <summary>What the window said the server was slow to answer.</summary>
        public IReadOnlyList<string> Noticed
        {
            get
            {
                lock (reading)
                {
                    return [.. noticed];
                }
            }
        }

        /// <summary>Holds the answer to the next pull of the open file's project-wide source; done once it is held.</summary>
        public Task HoldProjectWidePull() => Server.HoldNextAnswer(Passenger.Lsp.LspMethods.DocumentDiagnostic,
            p => p is Passenger.Lsp.DocumentDiagnosticParams { Identifier: Passenger.Lsp.LspDocument.ProjectWideSource }, Released);

        /// <summary>What the server said once the request <paramref name="named"/> waited past its patience.</summary>
        public Passenger.Lsp.LongWait SaidOf(string named)
        {
            Passenger.Lsp.LongWait? found = null;
            bool Said()
            {
                lock (reading)
                {
                    int at = said.FindIndex(w => w.Asked.StartsWith($"{named} has waited ", StringComparison.Ordinal));
                    found = at < 0 ? null : said[at];
                }
                return found is not null;
            }
            Assert.True(Ui.Pumped(Said, Server.Patience + TimeSpan.FromSeconds(30).Scaled(), scaled: false),
                $"The server did not say {named} waited past its patience: {Server.Conversation()}");
            return found!.Value;
        }

        /// <summary>Done once the window has taken in what the server said so far, which it hears on its own thread.</summary>
        public void HeardByTheWindow()
        {
            bool heard = false;
            UiThread.Post(() => heard = true);
            Ui.PumpUntil(() => heard, "the window to take in what the server said");
        }

        public void Dispose()
        {
            released.TrySetResult();
            Server.Waited -= OnWaited;
            csharp.WaitedLong -= OnNoticed;
            (Server.SlowRequest, Server.ResponseLimit, Server.Patience) = kept;
        }

        private void OnWaited(object? sender, Passenger.Lsp.LongWait wait)
        {
            lock (reading)
            {
                said.Add(wait);
            }
        }

        private void OnNoticed(object? sender, Passenger.App.CSharp.ServerSaid notice)
        {
            lock (reading)
            {
                noticed.Add(notice.Text.English);
            }
        }
    }

    /// <summary>Solution-wide analysis turned on as the folder opens, while its language server starts and before the
    /// window has a session of it, reaches the server once it has: the Solution tab lists the error of a file nobody
    /// opened, which a server left analysing the open files alone never reports.</summary>
    private void Solution_wide_analysis_turned_on_while_the_server_starts_lists_the_error_of_a_file_nobody_opened()
    {
        // A server of the window's own, started as the folder opens: one taken up warm is the window's at once.
        project.Drop();
        AppSettings? defaults = null;
        MainWindow window = project.Open(null, w =>
        {
            defaults = w.Settings;
            Ui.PumpUntil(() => w.CSharpService?.State.English == "Starting C#…", "the language server to start");
            AnalyseSolution(w);
        });
        try
        {
            Assert.True(window.Settings.SolutionWideAnalysis);
            ProblemsModel problems = window.BottomPanel.Problems;
            Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true,
                $"the error of Bad.cs, a file nobody opened, listed by solution-wide analysis turned on as the server started (listed: {string.Join("; ", problems.SolutionProblems?.Select(p => p.Code) ?? [])})");
            problems.Shown = ProblemsTab.Solution;
            Assert.Contains("Bad.cs", problems.Rows.Where(r => r.Problem is null).Select(r => r.Label));
        }
        finally
        {
            if (defaults is not null)
            {
                window.ApplySettings(defaults);
            }
            window.Close();
        }
    }

    /// <summary>Solution-wide analysis turned off narrows the running server's scope back to its own, so it stops analysing
    /// files nobody opened: asked again of Bad.cs, a file nobody opened, with the result it gave while the analysis was on,
    /// the server says that file's problems are gone, where one left analysing the whole solution has nothing new to say.</summary>
    private void Solution_wide_analysis_turned_off_narrows_the_running_servers_scope_to_its_own(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        (string? source, Passenger.Lsp.WorkspaceDocumentDiagnosticReport analysed) = Reported(server, server.WorkspaceDiagnosticSources, [],
            r => r.Uri.EndsWith("/Bad.cs", StringComparison.Ordinal) && r.Items?.Any(d => d.Code == "CS0029") == true,
            () => "Bad.cs's error in a pull of the whole solution's problems");
        Assert.NotNull(analysed.ResultId);

        window.Perform(AppActions.ToggleSolutionAnalysis);
        Assert.False(window.Settings.SolutionWideAnalysis);
        (_, Passenger.Lsp.WorkspaceDocumentDiagnosticReport narrowed) = Reported(server, [source], [new Passenger.Lsp.PreviousResultId(analysed.Uri, analysed.ResultId, analysed.ProjectContext)],
            r => r.Uri == analysed.Uri,
            () => $"the server to say Bad.cs's problems are gone once solution-wide analysis was turned off: it says nothing new of a file it goes on analysing{Ui.ServerLogTail()}");
        Assert.True(narrowed is { Kind: "full", ResultId: null, Items: null or [] },
            $"Once solution-wide analysis was turned off the server reported Bad.cs as {narrowed.Kind} with {narrowed.Items?.Count ?? 0} problems and result {narrowed.ResultId ?? "none"}, where a server analysing the open files alone says its problems are gone");
        Assert.Equal(server, window.CSharpService.Session?.Server);
    }

    /// <summary>The first report a pull of each source streams that <paramref name="wanted"/> takes, with its source, the
    /// pulls let go once it has come, since Roslyn holds a workspace pull open until the next change. Asked as solution-wide
    /// analysis asks, of Passenger's extension.</summary>
    private static (string? Source, Passenger.Lsp.WorkspaceDocumentDiagnosticReport Report) Reported(Passenger.Lsp.LanguageServer server,
        IEnumerable<string?> sources, IReadOnlyList<Passenger.Lsp.PreviousResultId> previous, Func<Passenger.Lsp.WorkspaceDocumentDiagnosticReport, bool> wanted,
        Func<string> what)
    {
        System.Collections.Concurrent.ConcurrentQueue<(string?, Passenger.Lsp.WorkspaceDocumentDiagnosticReport)> came = new();
        using CancellationTokenSource letGo = new();
        Task[] pulls = [.. sources.Select(source => server.WorkspaceDiagnosticsAsync(source, previous, reports =>
        {
            foreach (Passenger.Lsp.WorkspaceDocumentDiagnosticReport report in reports.Where(wanted))
            {
                came.Enqueue((source, report));
            }
        }, letGo.Token, new Dictionary<string, string>()))];
        try
        {
            Ui.WaitFor(() => !came.IsEmpty, what, TimeSpan.FromSeconds(30));
            return came.TryPeek(out (string?, Passenger.Lsp.WorkspaceDocumentDiagnosticReport) first) ? first : throw new InvalidOperationException("No report came");
        }
        finally
        {
            letGo.Cancel();
            Ui.WaitFor(() => pulls.All(p => p.IsCompleted), "the pulls let go to end");
            if (pulls.FirstOrDefault(p => p.IsFaulted) is { Exception: { } failed })
            {
                throw failed;
            }
        }
    }

    /// <summary>A pull the server refuses or cuts short (Roslyn cancels one a change made stale) is asked again, so the
    /// solution's problems go on following edits.</summary>
    private void Solution_wide_analysis_goes_on_following_edits_after_the_server_refuses_a_pull(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");

        // The pulls held open answer the edit, and the next pull of every source is refused.
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        Task refused = server.RefuseNext(Passenger.Roslyn.Extension.ExtensionMethods.WorkspaceDiagnostic, server.WorkspaceDiagnosticSources.Count);
        Rename(window, "Twice", "Thrice");
        bool CallerBroken() => problems.SolutionProblems?.Any(p => p.Path?.EndsWith("Caller.cs", StringComparison.Ordinal) == true) == true;
        Ui.WaitFor(CallerBroken, "the broken caller's error", TimeSpan.FromMinutes(1));
        Ui.WaitFor(() => refused.IsCompleted, "the server to refuse the next pull of every source", TimeSpan.FromMinutes(1));

        Rename(window, "Thrice", "Twice");
        Ui.WaitFor(() => problems.SolutionProblems is { } listed && !CallerBroken(), "the mended caller's error to go, after the server refused a pull",
            TimeSpan.FromMinutes(1));
        Assert.Equal(server, window.CSharpService.Session?.Server);
    }

    /// <summary>Keys typed in a burst have solution-wide analysis ask the server again once typing pauses, not for every key:
    /// its pulls held open for a change are let go as the first key comes and asked again once the open file's own pull has
    /// answered, and the Solution tab then lists what the keys broke in a file nobody has open. The keys come one straight
    /// after another, each with the work it posted run, so no pause comes between them however slow the machine; what is
    /// asked counts from the first key's change, as the work come due before it runs as the key is sent.</summary>
    private void Keys_typed_in_a_burst_have_solution_wide_analysis_ask_the_server_again_once_typing_pauses(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Code == "CS0029") == true, "the closed file's error");
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.ToString().IndexOf("Twice", StringComparison.Ordinal) + "Twice".Length);
        editor.Focus();
        bool CallerBroken() => problems.SolutionProblems?.Any(p => p.Path?.EndsWith("Caller.cs", StringComparison.Ordinal) == true) == true;
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        List<(long At, string What)> marks = [];
        long since = Mark(marks, "the warm-up's space typed");
        // A key and its undoing first, which the server answers as it does a session's first change.
        string written = editor.Document.Snapshot.ToString();
        Ui.Type(window, "SPACE", " ");
        Ui.Press(window, "BACK_SPACE");
        Mark(marks, "the warm-up's space taken back");
        Assert.True(editor.Document.Snapshot.ToString() == written, "A space typed after Twice and taken back left the file changed");
        IReadOnlyList<string?> sources = service.Session!.Server.WorkspaceDiagnosticSources;
        int[] Asked() => [.. sources.Select(service.PullsAsked)];
        int[] before = Asked();

        const int Keys = 10;
        int[]? atFirstKey = null;
        void FirstKey(object? sender, DocumentChangedEventArgs e)
        {
            if (atFirstKey is null)
            {
                atFirstKey = Asked();
                Mark(marks, "key 1's change");
            }
        }
        editor.Document.Changed += FirstKey;
        for (int typed = 0; typed < Keys; typed++)
        {
            Mark(marks, $"key {typed + 1} sent");
            window.KeyTextInput("x");
            Mark(marks, $"key {typed + 1}'s work run");
        }
        editor.Document.Changed -= FirstKey;
        int[] typing = Asked();
        int[] first = atFirstKey ?? before;
        int[] during = [.. typing.Select((now, i) => now - first[i])];
        Ui.WaitFor(CallerBroken, "the error the keys made in the caller nobody has open", TimeSpan.FromMinutes(1));
        Ui.Settle();
        int[] after = Asked();
        string Said() => string.Join(", ", sources.Select((source, i) => $"{source ?? "every source"} {first[i] - before[i]}, {during[i]} then {after[i] - typing[i]}"));
        Assert.True(during.All(n => n == 0),
            $"Solution-wide analysis asked the server again while {Keys} keys were typed in a burst, where it asks only once typing pauses (before the first key's change, during the keys, then after: {Said()}):\n{StepsSince(service, since, marks)}");
    }

    /// <summary>A step of the test's own, at the time it is marked, said among the analysis's (<see cref="StepsSince"/>).</summary>
    private static long Mark(List<(long At, string What)> marks, string what)
    {
        long at = System.Diagnostics.Stopwatch.GetTimestamp();
        lock (marks)
        {
            marks.Add((at, what));
        }
        return at;
    }

    /// <summary>Solution-wide analysis's steps since <paramref name="since"/> with the test's own marks among them, each at its
    /// time from then: which pull went when against the keys, the open file's pulls and the server's refreshes.</summary>
    private static string StepsSince(Passenger.App.CSharp.CSharpService service, long since, List<(long At, string What)> marks)
    {
        List<(long At, string What)> all = [.. service.AnalysisSteps().Where(s => s.At >= since).Select(s => (s.At, s.ToString()))];
        lock (marks)
        {
            all.AddRange(marks);
        }
        return string.Join('\n', all.OrderBy(s => s.At).Select(s =>
            $"{System.Diagnostics.Stopwatch.GetElapsedTime(since, s.At).TotalMilliseconds,9:0.0} ms  {s.What}"));
    }

    /// <summary>The open file's word typed over, as a person selecting it and typing does.</summary>
    private static void Rename(MainWindow window, string from, string to)
    {
        string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        int at = text.IndexOf(from, StringComparison.Ordinal);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(at, at + from.Length));
        window.KeyTextInput(to);
    }

    /// <summary>Next and Previous Error in Solution, from their keys, go to the solution's errors in the Solution tab's order from
    /// the caret, from a file with none the first, each chosen in the tab and said with which of how many it is, wrapping at
    /// either end; with solution-wide analysis off, or its first round still under way with no error found, they say why.</summary>
    private void Next_and_previous_error_in_solution_step_through_the_solution_tabs_errors_from_the_caret_wrapping_and_say_why_with_the_analysis_off(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        window.ApplySettings(window.Settings with { SolutionWideAnalysis = false });
        Assert.Equal(Refusals.SolutionAnalysisOff.Shown, window.Actions.WhyNot(AppActions.NextErrorInSolution, window.Actions.Context())?.Shown);

        // The first round's pull of the documents held unsent, the round is under way with nothing found.
        Passenger.App.CSharp.CSharpService service = window.CSharpService!;
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Task held = service.Session!.Server.HoldNext(Passenger.Roslyn.Extension.ExtensionMethods.WorkspaceDiagnostic,
                p => p is Passenger.Lsp.WorkspaceDiagnosticParams { Identifier: "WorkspaceDocumentsAndProject" }, released.Task);
            AnalyseSolution(window);
            // Pumped, not settled: a held pull is work in flight.
            Assert.True(Ui.Pumped(() => held.IsCompleted && service.IsAnalysing, TimeSpan.FromSeconds(90)),
                $"Solution-wide analysis's first pull of the documents was {(held.IsCompleted ? "held" : "never asked")}, its first round {(service.IsAnalysing ? "under way" : "not")}");
            Assert.True(window.Actions.WhyNot(AppActions.NextErrorInSolution, window.Actions.Context())?.Shown == Refusals.SolutionStillAnalysing.Shown,
                $"Next Error in Solution, while the first round had found nothing, said \"{window.Actions.WhyNot(AppActions.NextErrorInSolution, window.Actions.Context())?.Shown}\", "
                + "where the analysis is still looking through the solution");
        }
        finally
        {
            released.TrySetResult();
        }
        Ui.WaitFor(() => problems.SolutionErrorsListed.Count == 2,
            () => $"the errors of Bad.cs and Caller.cs; Problems lists [{string.Join("; ", problems.SolutionErrorsListed.Select(p => $"{p.Where} {p.Message}"))}]");
        problems.Shown = ProblemsTab.Solution;
        Problem bad = problems.SolutionErrorsListed[0];
        Problem caller = problems.SolutionErrorsListed[1];
        Assert.True(bad.Path!.EndsWith("Bad.cs", StringComparison.Ordinal) && caller.Path!.EndsWith("Caller.cs", StringComparison.Ordinal),
            $"The Solution tab's errors are in {bad.Where} and {caller.Where}, not Bad.cs's then Caller.cs's");
        window.EditorArea.CodeEditor.Focus();
        foreach ((string action, Problem expected, int which) in new[]
        {
            (AppActions.NextErrorInSolution, bad, 1), (AppActions.NextErrorInSolution, caller, 2), (AppActions.NextErrorInSolution, bad, 1), (AppActions.PreviousErrorInSolution, caller, 2),
        })
        {
            Ui.Press(window, Ui.Shortcut(action));
            Ui.Settle();
            Assert.True(window.EditorArea.Active?.Path == expected.Path && window.EditorArea.CodeEditor.CaretPosition == expected.Position && problems.Selected == expected
                && window.Status == $"{expected.Message} ({which} of 2 errors in the solution)",
                $"{Ui.Shortcut(action)} went to {window.EditorArea.Active?.Name} at {window.EditorArea.CodeEditor.CaretPosition}, the Solution tab choosing "
                + $"{problems.Selected?.Where ?? "nothing"} and the status bar saying \"{window.Status}\", not {expected.Where}, the error {which} of 2");
        }
    }

    /// <summary>The Solution tab's groups open and close as every tree's rows do: a click on a file's chevron, Right, Left on
    /// its project, and the header's Collapse All and Expand All, a closed group still counting its problems; each stays as
    /// it was left through another tab and an edit's pull a closed project's count follows, a filter opening one holding a
    /// match until cleared; and Next Error in Solution opens the groups of the error it goes to (#3050).</summary>
    private void A_group_opens_and_closes_as_every_trees_row_does_closed_saying_its_count_and_stays_as_left_as_the_list_refreshes(MainWindow window)
    {
        Open(window, "Helper.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        Ui.WaitFor(() => problems.SolutionErrorsListed.Count == 2, () => $"the errors of Bad.cs and Caller.cs; Problems lists [{string.Join("; ", problems.SolutionErrorsListed.Select(p => p.Where))}]");
        window.ShowToolWindow(ToolWindowIds.Problems);
        problems.Shown = ProblemsTab.Solution;
        Ui.Settle();
        Avalonia.Controls.ListBox list = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow).OfType<Avalonia.Controls.ListBox>().First();
        ProblemRow Group(string name) => problems.Rows.First(r => r.Expands && r.Label == name);
        bool Lists(string file) => problems.Rows.Any(r => r.Problem?.Path?.EndsWith(file, StringComparison.Ordinal) == true);
        string Listed() => string.Join("; ", problems.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{(r.Expands ? r.IsExpanded ? "v " : "> " : string.Empty)}{r.Label} {r.Detail}"));

        string badCount = Group("Bad.cs").Detail!;
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Ui.Row(list, Group("Bad.cs"))).OfType<RowExpander>().Single());
        Assert.True(!Group("Bad.cs").IsExpanded && !Lists("Bad.cs") && Lists("Caller.cs") && Group("Bad.cs").Detail == badCount,
            $"A click on Bad.cs's chevron left the Solution tab listing: {Listed()}");
        problems.Filter = problems.Filter with { Text = "Thrice" };
        problems.Filter = problems.Filter with { Text = string.Empty };
        // A filter opens the closed group holding its match, as the Explorer's does, and closes it again once cleared.
        problems.Filter = problems.Filter with { Text = "implicitly convert" };
        Assert.True(Group("Bad.cs").IsExpanded && Lists("Bad.cs"), $"A filter matching Bad.cs's error left its closed group listing: {Listed()}");
        problems.Filter = problems.Filter with { Text = string.Empty };
        problems.Shown = ProblemsTab.File;
        problems.Shown = ProblemsTab.Solution;
        Assert.True(!Group("Bad.cs").IsExpanded && !Lists("Bad.cs") && Group("Bad.cs").Detail == badCount,
            $"Bad.cs's group closed did not stay so through the filter, the File tab and the Solution tab again: {Listed()}");

        Ui.Click(Ui.Row(list, Group("Bad.cs")));
        Ui.Press(window, "Right");
        Assert.True(Group("Bad.cs").IsExpanded && Lists("Bad.cs"), $"Right on Bad.cs's closed group left the Solution tab listing: {Listed()}");
        Ui.Click(Ui.Row(list, Group("Sample")));
        Ui.Press(window, "Left");
        string sampleCount = Group("Sample").Detail!;
        Assert.True(!Group("Sample").IsExpanded && problems.Rows.Count == 1, $"Left on the project's group left the Solution tab listing: {Listed()}");

        // An error typed in the open file while its project is closed: the count follows, the group stays closed.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "value * 2");
        window.KeyTextInput(" +");
        Ui.WaitFor(() => Group("Sample").Detail != sampleCount, () => $"the project's count to follow Helper.cs's new error: {Listed()}");
        Assert.True(!Group("Sample").IsExpanded && problems.Rows.Count == 1, $"The project's group closed did not stay so as Helper.cs's error came: {Listed()}");

        Ui.Press(window, Ui.Shortcut(AppActions.NextErrorInSolution));
        Ui.Settle();
        Assert.True(problems.Selected is { Severity: ProblemSeverity.Error } chosen && Group("Sample").IsExpanded && problems.Rows.Any(r => r.Problem == chosen),
            $"Next Error in Solution chose {problems.Selected?.Where ?? "nothing"}, the Solution tab listing: {Listed()}");

        // The header's Collapse All and Expand All, as every tree window's.
        Avalonia.Controls.Button HeaderButton(string action) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(
            Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(window.ProblemsWindow).OfType<Avalonia.Controls.DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane)))
            .OfType<Avalonia.Controls.Button>().First(b => b.Name == action);
        Ui.Click(HeaderButton(AppActions.CollapseAll));
        Assert.True(problems.Rows is [{ Label: "Sample", IsExpanded: false } sample] && list.SelectedItem == sample,
            $"Collapse All left the Solution tab listing: {Listed()}, the row chosen there {(list.SelectedItem as ProblemRow)?.Label ?? "none"}");
        Ui.Click(HeaderButton(AppActions.ExpandAll));
        Assert.True(problems.Rows.Where(r => r.Expands).All(r => r.IsExpanded) && Lists("Bad.cs") && Lists("Caller.cs") && Lists("Helper.cs"),
            $"Expand All left the Solution tab listing: {Listed()}");
        Ui.Run(window, EditorActions.Undo);

        // Another file of a listed one's name: each is told apart on screen, the row that stood there before too.
        string beside = project.PathOf(Path.Combine("More", "Bad.cs"));
        Directory.CreateDirectory(Path.GetDirectoryName(beside)!);
        try
        {
            File.WriteAllText(beside, "class Beside\n{\n    int one = \"one\";\n}\n");
            ProblemRow[] Alike() => [.. problems.Rows.Where(r => r.Group is { File: true } group && Path.GetFileName(group.Key) == "Bad.cs")];
            Ui.WaitFor(() => Alike().Length == 2, () => $"the second Bad.cs's error listed beside the first's: {Listed()}", TimeSpan.FromMinutes(1));
            Ui.Settle();
            foreach (ProblemRow row in Alike())
            {
                string[] shown = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Ui.Row(list, row)).OfType<Avalonia.Controls.TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
                Assert.True(row.Label != "Bad.cs" && shown.Contains(row.Label), $"The row of {row.Group!.Key}, named '{row.Label}', shows [{string.Join(", ", shown)}]");
            }
        }
        finally
        {
            File.Delete(beside);
        }
        Ui.WaitFor(() => !problems.Rows.Any(r => r.Group?.Key == beside), () => $"the second Bad.cs to leave the list: {Listed()}", TimeSpan.FromMinutes(1));
    }

    /// <summary>Run Inspection by Name, from its keys, lists the analyzers' rules to find one by its id, runs it over the solution
    /// whatever its severity (an unnecessary assignment, a suggestion the Solution tab would leave to the editor) and lists
    /// where it reports in the Inspection tab, shown, under what it ran, the filter letting its severity through.</summary>
    private void Run_inspection_by_name_runs_the_rule_chosen_over_the_solution_whatever_its_severity_and_lists_its_places_in_the_inspection_tab(MainWindow window)
    {
        Open(window, "Unread.cs");
        ProblemsModel problems = window.BottomPanel.Problems;
        window.EditorArea.CodeEditor.Focus();
        Ui.Press(window, Ui.Shortcut(AppActions.RunInspectionByName));
        Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.ChoicePopup, () => $"the rules to choose from; the window says {window.Status}");
        Passenger.App.Vcs.ChoicePopup rules = (Passenger.App.Vcs.ChoicePopup)window.Popup!;
        rules.Query = "IDE0059";
        Ui.Settle();
        Assert.True(rules.Rows.FirstOrDefault()?.Detail.English.StartsWith("IDE0059 ", StringComparison.Ordinal) == true,
            $"Searching the rules for IDE0059 found [{string.Join("; ", rules.Rows.Take(5).Select(r => $"{r.Label} {r.Detail}"))}]");
        string title = rules.Rows[0].Label.English;
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => problems.InspectionProblems is not null, () => $"IDE0059's run over the solution; the window says {window.Status}", TimeSpan.FromMinutes(1));
        Problem found = Assert.Single(problems.InspectionProblems!);
        Assert.True(found.Code == "IDE0059" && found.Path!.EndsWith("Unread.cs", StringComparison.Ordinal) && found.Position == new TextPosition(4, 12),
            $"IDE0059 was reported {found.Code} at {found.Where}, not at the value assigned to value first");
        Assert.True(problems.Shown == ProblemsTab.Inspection && problems.Rows.Any(r => r.Problem == found) && window.DockHost.IsShown(ToolWindowIds.Problems),
            $"The Inspection tab {(problems.Shown == ProblemsTab.Inspection ? "shows" : $"is not shown, {problems.Shown} is")}, its rows [{string.Join("; ", problems.Rows.Select(r => r.Label))}]");
        Assert.True(problems.InspectionSaid == $"IDE0059 {title}: 1 place in 1 file" && window.Status == problems.InspectionSaid,
            $"The Inspection tab says \"{problems.InspectionSaid}\" and the status bar \"{window.Status}\", not what IDE0059's run came to");
    }

    /// <summary>Problems filtered as a person does it: Warnings turned off leaves the file's errors, the counts on its tab and
    /// toggles following; Find's keys give the filter the keys and its text leaves the error that holds it, the warning that
    /// holds it too staying hidden; Escape empties it and Warnings turned on lists all four again.</summary>
    private void Warnings_turned_off_and_a_filters_text_leave_only_the_matching_errors_and_the_counts_follow(MainWindow window)
    {
        window.Perform(AppActions.ShowProblems);
        ReplaceText(window, "public class Mixed\n{\n    public int First = \"one\";\n    public int Second = missing;\n    public void A() { int unused; }\n    public void B() { int missingToo; }\n}\n");
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.FileProblems.Count(p => p.Severity == ProblemSeverity.Error) == 2 && problems.FileProblems.Count(p => p.Severity == ProblemSeverity.Warning) == 2,
            "the file's two errors and two warnings");
        Avalonia.Controls.Control view = window.ProblemsWindow;
        Avalonia.Controls.Primitives.ToggleButton Toggle(string name) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view)
            .OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(b => Avalonia.Controls.ToolTip.GetTip(b) as string == $"Show {name}");
        string Count(string name) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Toggle(name)).OfType<Avalonia.Controls.TextBlock>().Single().Text ?? string.Empty;
        string FileTab() => (string)Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow.Tabs).OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .First(b => b.Content is string title && title.StartsWith("File", StringComparison.Ordinal)).Content!;
        string[] Listed() => [.. problems.Rows.Where(r => r.Problem is not null).Select(r => r.Problem!.Code ?? r.Problem!.Message)];
        // A message the server adds (a suggestion) is counted on its toggle, which a window starts with off.
        int messages = problems.FileProblems.Count(p => p.Severity == ProblemSeverity.Message);
        Assert.Equal(["2", "2", $"{messages}"], [Count("Errors"), Count("Warnings"), Count("Messages")]);
        Assert.True(Toggle("Messages").IsChecked == false && FileTab() == "File: Mixed.cs  4" && problems.Rows.All(r => r.Problem?.Severity != ProblemSeverity.Message),
            $"A window starts listing [{string.Join("; ", problems.Rows.Select(r => r.Label))}] under \"{FileTab()}\", where it lists the errors and warnings alone");

        Ui.Click(Toggle("Warnings"));
        Assert.True(problems.Rows.All(r => r.Problem?.Severity == ProblemSeverity.Error) && problems.Rows.Count == 2,
            $"Warnings turned off left [{string.Join("; ", problems.Rows.Select(r => r.Label))}] listed, where only the two errors are");
        Assert.True(Toggle("Warnings").IsChecked == false && FileTab() == "File: Mixed.cs  2", $"With Warnings off the File tab says \"{FileTab()}\", where it counts the two errors it lists");

        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.ListBoxItem>().First());
        Ui.Run(window, AppActions.Find);
        Avalonia.Controls.TextBox filter = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.TextBox>()
            .Single(t => t.PlaceholderText?.EndsWith("to filter", StringComparison.Ordinal) == true);
        Assert.True(filter.IsKeyboardFocusWithin, $"Find in Problems gave the keys to {window.FocusManager?.GetFocusedElement()?.GetType().Name}, not its filter");
        window.KeyTextInput("missing");
        Ui.Settle();
        Assert.True(problems.Rows.Count == 1 && problems.Rows[0].Problem is { Severity: ProblemSeverity.Error } named && named.Message.Contains("'missing'", StringComparison.Ordinal),
            $"Warnings off and the text \"missing\" left [{string.Join("; ", problems.Rows.Select(r => r.Label))}] listed, where only the error naming missing is");
        Assert.Equal(["1", "1"], [Count("Errors"), Count("Warnings")]);
        Assert.Equal("File: Mixed.cs  1", FileTab());

        Ui.Press(window, "ESCAPE");
        Ui.Click(Toggle("Warnings"));
        Assert.True(Listed().Length == 4 && FileTab() == "File: Mixed.cs  4",
            $"The filter emptied and Warnings back on list {Listed().Length} problems and the tab says \"{FileTab()}\"");
        if (messages > 0)
        {
            Ui.Click(Toggle("Messages"));
            Assert.True(Listed().Length == 4 + messages && FileTab() == $"File: Mixed.cs  {4 + messages}",
                $"Messages turned on list {Listed().Length} problems and the tab says \"{FileTab()}\", where the file has {4 + messages}");
        }

        // A link to a warning (the status bar's) takes away the filter hiding it.
        Ui.Click(Toggle("Warnings"));
        problems.Reveal(ProblemsTab.File, p => p.Message.Contains("'unused'", StringComparison.Ordinal));
        Ui.Settle();
        Assert.True(Toggle("Warnings").IsChecked == true && problems.Selected?.Message.Contains("'unused'", StringComparison.Ordinal) == true,
            $"A link to a warning Warnings hid chose {problems.Selected?.Message ?? "nothing"} with Warnings {(Toggle("Warnings").IsChecked == true ? "on" : "off")}");
    }

    private static T Named<T>(MainWindow window, string name)
        where T : Avalonia.Controls.Control =>
        Avalonia.Controls.ControlExtensions.FindControl<T>(window, name) ?? throw new InvalidOperationException($"The window has no {name}");

    /// <summary>A typing pause lists again only the open file's problems, however many the solution has: with 4,000 warnings
    /// in twenty files nobody has open and the Solution tab shown, keys that move the open file's warning move its row where
    /// it is, and one that gives the file an error takes out and puts in that file's rows alone, with its project's count.
    /// What the tab's list is told counts, not what the pause costs: the tab is never listed whole again, nor another file's
    /// rows.</summary>
    private void A_typing_pause_lists_again_only_the_open_files_problems_however_many_the_solution_has(MainWindow window, string typed, int listed)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        List<string> others = [];
        int typedRows = 0;
        void Heard(object? sender, NotifyCollectionChangedEventArgs change)
        {
            if (change.Action == NotifyCollectionChangedAction.Reset)
            {
                others.Add($"every row of the tab ({problems.Rows.Count})");
                return;
            }
            foreach (ProblemRow row in (change.NewItems ?? Array.Empty<ProblemRow>()).OfType<ProblemRow>().Concat((change.OldItems ?? Array.Empty<ProblemRow>()).OfType<ProblemRow>()))
            {
                if (row.Problem?.Path == typed || row is { Depth: 1, Label: "Typed.cs" })
                {
                    typedRows++;
                }
                else if (row.Depth > 0)
                {
                    others.Add($"{row.Label} {row.Detail}");
                }
            }
        }
        INotifyCollectionChanged told = (INotifyCollectionChanged)problems.Rows;
        told.CollectionChanged += Heard;
        try
        {
            const int Keys = 5;
            for (int i = 1; i <= Keys; i++)
            {
                window.KeyTextInput("1");
                Ui.Settle();
                Problem moved = Assert.Single(problems.SolutionProblems!, p => p.Path == typed);
                Assert.True(moved.Position == new TextPosition(4, 27 + i), $"After {i} keys the open file's warning is listed at {moved.Where}, not Typed.cs:5:{28 + i}");
                Assert.Equal($"Typed.cs:5:{28 + i}", Assert.Single(problems.Rows, r => r.Problem?.Path == typed).Detail);
            }
            Assert.True(typedRows == 0 && others.Count == 0, $"Keys that only moved the open file's warning listed rows again: {typedRows} of Typed.cs, and {string.Join(", ", others.Take(5))}");

            window.KeyTextInput(" + missing");
            Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Path == typed && p.Severity == ProblemSeverity.Error) == true, "the error the key made, in the solution's problems");
            Assert.Contains(problems.Rows, r => r.Problem is { Severity: ProblemSeverity.Error } error && error.Path == typed);
        }
        finally
        {
            told.CollectionChanged -= Heard;
        }
        TestContext.Current.TestOutputHelper?.WriteLine($"With {listed + 1} problems in the solution, the typing pauses listed again {typedRows} rows of Typed.cs and {others.Count} others");
        Assert.True(others.Count == 0,
            $"A typing pause in Typed.cs listed again {others.Count} rows the keys never changed, of {listed + 1} problems in the solution: {string.Join(", ", others.Take(10))}");
        Assert.True(typedRows > 0, "The error the key made in Typed.cs was listed in the Solution tab with no row of Typed.cs put in");
        Assert.Equal(listed + 1, problems.SolutionProblems!.Count);
    }

    /// <summary>The file open in a typing pause's tests.</summary>
    private const string Typed = "static class Typed\n{\n    static int Count()\n    {\n        int value = 1; int unused;\n        return value;\n    }\n}\n";

    /// <summary>A window on twenty files nobody has open, each with <paramref name="warnings"/> warnings, and Typed.cs open with
    /// the caret after its 1, solution-wide analysis on and the Solution tab shown once it lists them all; the open file's
    /// path and how many problems the solution has.</summary>
    private (MainWindow Window, string Typed, int Listed) Warned(int warnings)
    {
        const int Files = 20;
        List<(string, string)> files = [("Typed.cs", Typed)];
        for (int i = 0; i < Files; i++)
        {
            System.Text.StringBuilder warned = new($"static class Warned{i}\n{{\n    static void All()\n    {{\n");
            for (int j = 0; j < warnings; j++)
            {
                warned.Append(System.Globalization.CultureInfo.InvariantCulture, $"        int unused{j};\n");
            }
            files.Add(($"Warned{i}.cs", warned.Append("    }\n}\n").ToString()));
        }
        project.Write(files);
        string typed = Passenger.Core.PathNames.Canonical(Path.Combine(project.Folder, "Typed.cs"));
        MainWindow window = project.Open("Typed.cs", w => w.Perform(AppActions.ShowProblems));
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        // Each file's warnings, Bad.cs's error and the open file's warning.
        int listed = (Files * warnings) + 2;
        Ui.WaitFor(() => problems.SolutionProblems?.Count == listed && problems.SolutionProblems.Any(p => p.Path == typed),
            $"the solution's {listed} problems", TimeSpan.FromMinutes(2));
        problems.Shown = ProblemsTab.Solution;
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(Typed.IndexOf("= 1", StringComparison.Ordinal) + 3);
        editor.Focus();
        return (window, typed, listed);
    }

    /// <summary>A key's problems never wait for what the whole project's analysis reports in the open file, which with
    /// solution-wide analysis on and 4,000 warnings in files nobody has open answers a change seconds after the file's own:
    /// with that held unanswered, the error a key makes is listed in the File and Solution tabs and marked in the editor.</summary>
    private void A_key_in_a_large_solution_lists_the_open_files_problems_without_waiting_for_the_whole_projects_analysis(MainWindow window, string typed)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.Settle();
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        server.HoldNext(Passenger.Lsp.LspMethods.DocumentDiagnostic,
            p => p is Passenger.Lsp.DocumentDiagnosticParams { Identifier: Passenger.Lsp.LspDocument.ProjectWideSource }, answered.Task);
        try
        {
            window.KeyTextInput(" + missing");
            Ui.PumpUntil(() => problems.FileProblems.Any(p => p.Severity == ProblemSeverity.Error)
                && problems.SolutionProblems?.Any(p => p.Path == typed && p.Severity == ProblemSeverity.Error) == true
                && window.EditorArea.Active!.Markers.Any(m => m.Kind == Passenger.Editor.MarkerKind.Error),
                "the error the key made listed and marked, with the whole project's analysis of the open file held unanswered", TimeSpan.FromMinutes(1));
        }
        finally
        {
            answered.SetResult();
        }
        Ui.Settle();
        Problem error = Assert.Single(problems.FileProblems, p => p.Severity == ProblemSeverity.Error);
        Assert.Equal(new TextPosition(4, 24), error.Position);
    }

    /// <summary>Roslyn's compiler ends a line at each break in Separated.cs's comment, as its language server does, where the
    /// editor's lines end only at '\n': the problem below them is listed and gone to at the editor's line 4, not the
    /// compiler's 8, from Problems' Build and Solution tabs, the Build window's link to the message, and an agent's look.</summary>
    private void A_problem_below_line_breaks_only_roslyn_counts_is_listed_and_gone_to_at_its_own_line(MainWindow window, AppSettings defaults)
    {
        string separated = Passenger.Core.PathNames.Canonical(Path.Combine(project.Folder, "Separated.cs"));
        string broken = $"class Separated\n{{\n    /* Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd */\n    public int Below = \"none\";\n}}\n";
        File.WriteAllText(separated, broken);
        try
        {
            WaitHeld(window, separated, broken);
            Open(window, "Program.cs");
            ProblemsModel problems = window.BottomPanel.Problems;
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;

            Ui.Run(window, AppActions.Build);
            Ui.Settle();
            Problem built = Assert.Single(problems.Problems, p => p.Path == separated);
            Assert.True(built.Position == new TextPosition(3, 23), $"The build's problem is listed at {built.Where}, not Separated.cs:4:24");

            // The compiler's message in the Build window names its line 8; its link goes to the editor's line 4.
            OutputView console = window.BottomPanel.Build;
            console.Flush();
            string message = console.Document.Snapshot.ToString().Split('\n').First(l => l.Contains("Separated.cs(8,24): error CS0029", StringComparison.Ordinal));
            Ui.ClickLink(console, message);
            Assert.Equal(separated, window.EditorArea.Active?.Path);
            Assert.True(editor.CaretPosition == new TextPosition(3, 23), $"The Build window's link went to {editor.CaretPosition.Line + 1}:{editor.CaretPosition.Column + 1}, not 4:24");

            window.OpenFile("Program.cs");
            window.Perform(AppActions.ShowProblems);
            problems.Shown = ProblemsTab.Build;
            Ui.Settle();
            Choose(window, problems, separated);
            Assert.Equal(separated, window.EditorArea.Active?.Path);
            Assert.Equal(new TextPosition(3, 23), editor.CaretPosition);

            window.OpenFile("Program.cs");
            AnalyseSolution(window);
            Ui.WaitFor(() => problems.SolutionProblems?.Any(p => p.Path == separated) == true, "Separated.cs's error in the solution's problems");
            Assert.Equal(new TextPosition(3, 23), problems.SolutionProblems!.First(p => p.Path == separated).Position);
            problems.Shown = ProblemsTab.Solution;
            Ui.Settle();
            Choose(window, problems, separated);
            Assert.Equal(new TextPosition(3, 23), editor.CaretPosition);
            Passenger.App.Mcp.ProblemsInfo told = (Passenger.App.Mcp.ProblemsInfo)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Diagnostics(), "the problems an agent asks for");
            Assert.Equal((4, 24), told.Build.Where(f => f.Path == "Separated.cs").Select(f => (f.Line, f.Column)).Single());
            Assert.Equal((4, 24), told.Solution!.Where(f => f.Path == "Separated.cs").Select(f => (f.Line, f.Column)).Single());
        }
        finally
        {
            foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
            {
                window.EditorArea.CloseDeleted(open);
            }
            File.WriteAllText(separated, Project.SeparatedClean);
            WaitHeld(window, separated, Project.SeparatedClean);
            window.BottomPanel.Problems.ForgetBuild();
            window.DockHost.Hide(ToolWindowIds.Build);
            ResetWindow(window, defaults);
        }
    }

    /// <summary>A thousand files rewritten on disk as a checkout writes them, one of them open with an edit: the language
    /// server, which registered its files for the IDE to watch and so watches none itself, hears of them from the folder's
    /// watcher, in batches rather than file by file, and solution-wide analysis lists the problems of the closed files'
    /// new text and the open file's edit, until the open file takes the disk's text.</summary>
    private void A_thousand_files_rewritten_on_disk_reach_the_server_from_the_folders_watcher_and_their_new_problems_are_listed()
    {
        const int Files = 1000;
        static string Checked(int i, string variable) => $"static class Checked{i}\n{{\n    static void All()\n    {{\n        int {variable};\n    }}\n}}\n";
        project.Write([.. Enumerable.Range(0, Files).Select(i => ($"Checked{i}.cs", Checked(i, "before")))]);
        MainWindow window = project.Open("Checked0.cs", w => w.Perform(AppActions.ShowProblems));
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        string open = window.EditorArea.Active!.Path;
        int Saying(string variable, bool closed = true) => problems.SolutionProblems?.Count(p => p.Path!.Contains("Checked", StringComparison.Ordinal)
            && (p.Path == open) != closed && p.Message.Contains($"'{variable}'", StringComparison.Ordinal)) ?? 0;
        Ui.WaitFor(() => Saying("before") == Files - 1 && Saying("before", closed: false) == 1, $"the {Files} files' warnings", TimeSpan.FromMinutes(3));
        Passenger.Lsp.WatchedFiles watched = window.CSharpService!.Session!.Server.WatchedFiles;
        Assert.True(watched.Watches.Count > 0, "The language server registered no file for the IDE to watch, so it watches the folder itself");

        string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        int at = text.IndexOf("before", StringComparison.Ordinal);
        window.Perform(AppActions.FocusEditor);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(new Selection(at, at + "before".Length));
        window.KeyTextInput("typed");
        Ui.WaitFor(() => Saying("typed", closed: false) == 1, "the open file's edit's warning");
        TaskCompletionSource<bool?> fromDisk = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.AskConflict = _ => fromDisk.Task;

        Passenger.Lsp.LanguageServer server = window.CSharpService.Session.Server;
        bool Replaced() => window.CSharpService.Session?.Server != server;
        int batches = 0;
        int named = 0;
        int lost = 0;
        window.FolderWatcher!.Changed += (_, changes) =>
        {
            batches++;
            lost += changes.Lost ? 1 : 0;
            named += changes.Paths.Count(p => Path.GetFileName(p).StartsWith("Checked", StringComparison.Ordinal));
        };
        HashSet<string> told = new(StringComparer.Ordinal);
        int notifications = 0;
        EventHandler<IReadOnlyList<Passenger.Lsp.FileEvent>> sent = (_, changes) =>
        {
            lock (told)
            {
                notifications++;
                told.UnionWith(changes.Select(c => Path.GetFileName(c.Path)).Where(name => name.StartsWith("Checked", StringComparison.Ordinal)));
            }
        };
        int Told()
        {
            lock (told)
            {
                return told.Count;
            }
        }
        watched.Sent += sent;
        long rewritten = System.Diagnostics.Stopwatch.GetTimestamp();
        ApartScheduler.ForEach("test writer", [.. Enumerable.Range(0, Files)], 0, TestContext.Current.CancellationToken, i => File.WriteAllText(project.PathOf($"Checked{i}.cs"), Checked(i, "after")));
        // Pumped, not settled, so each time is when it happened, not when the work after it ended.
        bool heard = Ui.Pumped(() => Told() == Files || Replaced(), TimeSpan.FromSeconds(90));
        double toldAfter = System.Diagnostics.Stopwatch.GetElapsedTime(rewritten).TotalSeconds;
        Assert.False(Replaced(), $"The language server was replaced as the files changed on disk (it ended or stopped answering), so it never heard of them: {WatchLog(server)}");
        Assert.True(heard, $"The language server was told of {Told()} of the {Files} files rewritten on disk, the folder's watcher handing over {batches} batches naming {named} of them: {WatchLog(server)}");
        Assert.True(Ui.Pumped(() => Saying("after") == Files - 1 && Saying("before") == 0, TimeSpan.FromMinutes(2)),
            $"The closed files' warnings were not those of their new text after 2 minutes ({Saying("after")} of the new, {Saying("before")} of the old)");
        double listedAfter = System.Diagnostics.Stopwatch.GetElapsedTime(rewritten).TotalSeconds;
        watched.Sent -= sent;
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{Files} files rewritten on disk: the language server was told of them {toldAfter:0.00} s after, in {notifications} notifications (the folder's watcher handed over {batches} batches), "
            + $"and solution-wide analysis listed the closed files' new problems {listedAfter:0.00} s after; it registered {watched.Watches.Count} watchers, {window.CSharpService.Watching?.Watching.Count} folders watched beside the folder's watcher; {Recovered()}");
        Assert.True(notifications < Files / 10, $"The language server was told of the {Files} files changed on disk in {notifications} notifications, as if file by file");
        Assert.True(lost == 0, $"The folder's watcher read the whole folder again for {Passenger.Core.Plural.Of(lost, "batch", "batches")} of the {batches} rather than the folders the files changed in");
        Assert.Equal(Files, window.FileIndex.Files.Count(f => f.StartsWith("Checked", StringComparison.Ordinal)));
        Assert.True(Saying("typed", closed: false) == 1 && Saying("after", closed: false) == 0,
            "The open file's problems were those of its text on disk once the server heard it changed there, not those of its edit");

        fromDisk.SetResult(true);
        Ui.WaitFor(() => Saying("after", closed: false) == 1, "the open file's warning of the disk's text once it took it");
        window.Close();
    }

    /// <summary>A thousand files deleted side by side, as a script or a clean deletes them, more at once than macOS's watcher
    /// names (it says it dropped them): the folder's watcher, its record older than such a drop reaches back, lists again
    /// the folder they went from, rather than the whole folder, and every one leaves Go to File and is told the language
    /// server as gone.</summary>
    private void A_thousand_files_deleted_side_by_side_each_leave_go_to_file_and_reach_the_server_as_gone()
    {
        const int Files = 1000;
        project.Write([.. Enumerable.Range(0, Files).Select(i => ($"Side{i}.cs", $"static class Side{i}\n{{\n}}\n"))]);
        MainWindow window = project.Open("Program.cs");
        int Listed() => window.FileIndex.Files.Count(f => f.StartsWith("Side", StringComparison.Ordinal));
        Ui.WaitFor(() => Listed() == Files, $"the {Files} files in Go to File");
        Ui.WaitFor(() => window.FolderWatcher!.RecordAge is not null, "the folder's watcher to have made its record of the folder");
        if (Passenger.App.Workspace.WatchedTree.DropReach - window.FolderWatcher!.RecordAge is { } left && left > TimeSpan.Zero)
        {
            Ui.Hold(left, "the folder watcher's record to be older than the system's word that it dropped the burst may reach back to");
        }
        Passenger.Lsp.WatchedFiles watched = window.CSharpService!.Session!.Server.WatchedFiles;
        Assert.True(watched.Watches.Count > 0, "The language server registered no file for the IDE to watch, so it watches the folder itself");
        Passenger.Lsp.LanguageServer server = window.CSharpService.Session.Server;
        HashSet<string> told = new(StringComparer.Ordinal);
        EventHandler<IReadOnlyList<Passenger.Lsp.FileEvent>> sent = (_, changes) =>
        {
            lock (told)
            {
                told.UnionWith(changes.Where(c => c.Change == Passenger.Lsp.FileChangeType.Deleted).Select(c => Path.GetFileName(c.Path)).Where(name => name.StartsWith("Side", StringComparison.Ordinal)));
            }
        };
        int Told()
        {
            lock (told)
            {
                return told.Count;
            }
        }
        int batches = 0;
        int named = 0;
        int lost = 0;
        window.FolderWatcher!.Changed += (_, changes) =>
        {
            batches++;
            lost += changes.Lost ? 1 : 0;
            named += changes.Paths.Count(p => Path.GetFileName(p).StartsWith("Side", StringComparison.Ordinal));
        };
        watched.Sent += sent;
        long deleted = System.Diagnostics.Stopwatch.GetTimestamp();
        ApartScheduler.ForEach("test writer", [.. Enumerable.Range(0, Files)], 0, TestContext.Current.CancellationToken, i => File.Delete(project.PathOf($"Side{i}.cs")));
        // Pumped, not settled, so each time is when it happened, not when the work after it ended.
        bool heard = Ui.Pumped(() => Told() == Files && Listed() == 0, TimeSpan.FromSeconds(90));
        double after = System.Diagnostics.Stopwatch.GetElapsedTime(deleted).TotalSeconds;
        watched.Sent -= sent;
        Assert.True(heard, $"Of the {Files} files deleted side by side, the language server was told {Told()} went and Go to File still lists {Listed()}, "
            + $"the folder's watcher handing over {batches} batches naming {named} of them: {WatchLog(server)}");
        Assert.True(lost == 0, $"The folder's watcher read the whole folder again for {Passenger.Core.Plural.Of(lost, "batch", "batches")} of the {batches} rather than the folder the files went from");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{Files} files deleted side by side: Go to File let go of them and the language server was told of them {after:0.00} s after, the folder's watcher handing over {batches} batches naming {named} of them; {Recovered()}");
        window.Close();
    }

    /// <summary>A thousand warned files nobody has open deleted at once, as a checkout deletes them, with solution-wide
    /// analysis on and the project's design-time build held, as a large project's takes a while: the open file's completion
    /// and the error a key makes there are answered while the removal is under way, and once the build lands the Solution
    /// tab lists none of their warnings.</summary>
    private void A_thousand_warned_files_deleted_at_once_leave_the_open_files_answers_unstalled()
    {
        const int Files = 1000;
        static string Gone(int i) => $"static class Gone{i}\n{{\n    static void All()\n    {{\n        int unused;\n    }}\n}}\n";
        project.Write([("Typed.cs", Typed), .. Enumerable.Range(0, Files).Select(i => ($"Gone{i}.cs", Gone(i)))]);
        MainWindow window = project.Open("Typed.cs", w => w.Perform(AppActions.ShowProblems));
        ProblemsModel problems = window.BottomPanel.Problems;
        AnalyseSolution(window);
        int Warned() => problems.SolutionProblems?.Count(p => Path.GetFileName(p.Path)!.StartsWith("Gone", StringComparison.Ordinal)) ?? 0;
        Ui.WaitFor(() => Warned() == Files, $"the {Files} files' warnings", TimeSpan.FromMinutes(3));
        Passenger.Lsp.WatchedFiles watched = window.CSharpService!.Session!.Server.WatchedFiles;
        int told = 0;
        EventHandler<IReadOnlyList<Passenger.Lsp.FileEvent>> sent = (_, changes) => Interlocked.Add(ref told, changes.Count(c => c.Change == Passenger.Lsp.FileChangeType.Deleted));
        watched.Sent += sent;
        bool heard = false;
        window.FolderWatcher!.Changed += (_, changes) => heard |= changes.Lost || changes.Paths.Any(p => Path.GetFileName(p).StartsWith("Gone", StringComparison.Ordinal));
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        long deleted = System.Diagnostics.Stopwatch.GetTimestamp();
        double completed;
        double erred;
        (IDisposable held, _) = window.Session.DesignTimeBuilds.HoldOff([project.Folder]);
        try
        {
            for (int i = 0; i < Files; i++)
            {
                File.Delete(project.PathOf($"Gone{i}.cs"));
            }
            // Pumped, not settled: the removal waits on the design-time build held.
            Ui.PumpUntil(() => heard, "the folder's watcher to hear of the files deleted");
            Ui.PlaceAfter(editor, "return value");
            editor.Focus();
            window.KeyTextInput(".");
            Ui.PumpUntil(() => window.Assist.IsCompletionOpen && window.Assist.CompletionLabels.Contains("CompareTo"),
                "int's members offered in the open file as the deleted files go", TimeSpan.FromSeconds(30));
            completed = System.Diagnostics.Stopwatch.GetElapsedTime(deleted).TotalSeconds;
            Ui.Press(window, "ESCAPE", settle: false);
            Ui.Press(window, "BACK_SPACE", settle: false);
            Ui.PlaceAfter(editor, "int value = 1");
            window.KeyTextInput(" + missing");
            Ui.PumpUntil(() => problems.FileProblems.Any(p => p.Severity == ProblemSeverity.Error),
                "the error the key made listed in the open file as the deleted files go", TimeSpan.FromSeconds(30));
            erred = System.Diagnostics.Stopwatch.GetElapsedTime(deleted).TotalSeconds;
        }
        finally
        {
            held.Dispose();
        }
        Ui.WaitFor(() => Warned() == 0, "the deleted files' warnings gone from the Solution tab", TimeSpan.FromMinutes(1));
        double listed = System.Diagnostics.Stopwatch.GetElapsedTime(deleted).TotalSeconds;
        watched.Sent -= sent;
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{Files} warned files deleted: the open file's completion opened {completed:0.00} s after, the error a key made was listed {erred:0.00} s after, "
            + $"and the Solution tab listed none of their warnings {listed:0.00} s after, the design-time build held until then; the language server was told of {told} files gone");
        window.Close();
    }

    /// <summary>What the IDE's log says the folder's watcher found by listing folders again after a burst of changes.</summary>
    private static string Recovered() => string.Join(" | ", Ui.IdeLog().Split('\n').Where(l => l.Contains("The folder's watcher listed", StringComparison.Ordinal)).TakeLast(4));

    /// <summary>What the server's log says of its files watched and told, and the IDE's of the folders watched for it, last.</summary>
    private static string WatchLog(Passenger.Lsp.LanguageServer server)
    {
        IEnumerable<string> lines = Ui.Shared(server.LogPath).Split('\n').Where(l => l.Contains("watched for the server", StringComparison.Ordinal) || l.Contains("Told the server", StringComparison.Ordinal))
            .Concat(Ui.Shared(Passenger.App.IdeLog.PathOf(Passenger.App.IdeLog.Ide)).Split('\n').Where(l => l.Contains($"(process {server.ProcessId})", StringComparison.Ordinal) && l.Contains("watch", StringComparison.Ordinal)));
        return string.Join(" | ", lines.TakeLast(12));
    }

    /// <summary>A problem's row chosen in the tab shown and gone to from its menu, as a person goes to it.</summary>
    private static void Choose(MainWindow window, ProblemsModel problems, string path)
    {
        Avalonia.Controls.ListBox rows = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow).OfType<Avalonia.Controls.ListBox>().First();
        rows.SelectedItem = problems.Rows.First(r => r.Problem?.Path == path);
        Ui.ChooseFromMenu(rows, "Go to Source");
    }

    /// <summary>The class's server, kept with no window, hears its project file change (its time alone, as a checkout
    /// leaves it) and loads the project again, asking for builds no window is there to give: the next window that takes
    /// it up gives them, and is ready with a file written meanwhile loaded and its error listed, rather than starting for
    /// ever behind that question.</summary>
    private void A_kept_server_loading_its_project_again_between_windows_has_its_builds_from_the_next_window_which_lists_a_new_files_error()
    {
        File.SetLastWriteTimeUtc(project.PathOf("Sample.csproj"), DateTime.UtcNow);
        Ui.WaitFor(() => project.Server.Unanswered > 0, "the kept server to ask for the builds of the project whose file it heard change");

        Write("Several.cs", "class Several\n{\n    int First = \"one\";\n}\n");
        MainWindow window = project.Open("Several.cs", w => w.Perform(AppActions.ShowProblems));
        try
        {
            Ui.WaitFor(() => window.BottomPanel.Problems.FileProblems.Count(p => p.Severity == ProblemSeverity.Error) == 1,
                "the error of the file written while the server loaded its project again with no window");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>C# 15's collection expression arguments (<c>[with(…)]</c>) in a net11.0 project at LangVersion latest are
    /// no preview feature to the language server, as the .NET 11 SDK's compiler builds them: the file lists its one warning
    /// and no error (#1352).</summary>
    private static void A_net11_projects_collection_expression_arguments_at_lang_version_latest_list_no_error(MainWindow window)
    {
        window.OpenFile("Class1.cs");
        window.Perform(AppActions.ShowProblems);
        ProblemsModel problems = window.BottomPanel.Problems;
        // The unused local's warning says the server has answered for the file.
        Ui.WaitFor(() => problems.FileProblems.Any(p => p.Code == "CS0168"),
            () => $"the unused local's warning from the language server (Problems lists [{string.Join("; ", problems.FileProblems.Select(p => p.Message))}], C# {window.CSharpService?.State})");
        Problem[] errors = [.. problems.FileProblems.Where(p => p.Severity == ProblemSeverity.Error || p.Code == "CS8652")];
        Assert.True(errors.Length == 0,
            $"Problems lists C# 15 that the .NET 11 SDK builds as an error: {string.Join("; ", errors.Select(p => p.Message))}");
    }

    /// <summary>A local never used (CS0168) and a local function never called (CS8321), which the compiler warns of with no
    /// unnecessary tag, have their names faded under their warnings' waves, as code the server calls unnecessary is: a
    /// name drawn at half its ink beside a local used, and Problems still lists both as warnings (#2398).</summary>
    private void A_local_and_a_local_function_never_used_are_faded_beside_their_warnings_waves_and_listed_as_warnings(MainWindow window)
    {
        Open(window, "Unused.cs");
        window.Perform(AppActions.ShowProblems);
        ReplaceText(window, "static class Unused\n{\n    static int Count()\n    {\n        int declared;\n        int counted = 1;\n"
            + "        int Local() => 1;\n        return counted;\n    }\n}\n");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();
        Marker? Of(string code) => window.EditorArea.Active!.Markers.FirstOrDefault(m => m.Code == code);
        string Marked() => string.Join("; ", window.EditorArea.Active!.Markers.Select(m => $"{m.Kind}{(m.Faded ? " faded" : "")} {text[m.Range.Start..m.Range.End]}: {m.Message}"));
        Ui.WaitFor(() => Of("CS0168") is not null && Of("CS8321") is not null, () => $"the warnings of the local and the local function never used; the file is marked [{Marked()}]");
        foreach ((string code, string name) in (ReadOnlySpan<(string, string)>)[("CS0168", "declared"), ("CS8321", "Local")])
        {
            Marker marker = Of(code)!.Value;
            Assert.True(marker is { Kind: MarkerKind.Warning, Faded: true } && text[marker.Range.Start..marker.Range.End] == name,
                $"{code} marks \"{text[marker.Range.Start..marker.Range.End]}\" as {marker.Kind}{(marker.Faded ? ", faded" : ", unfaded")}, where {name} is faded under a warning's wave: [{Marked()}]");
        }
        Assert.DoesNotContain(window.EditorArea.Active!.Markers, m => m.Faded && text[m.Range.Start..m.Range.End] == "counted");
        Ui.Settle();
        double declared = Ink(text.IndexOf("declared", StringComparison.Ordinal), "declared".Length);
        double counted = Ink(text.IndexOf("counted", StringComparison.Ordinal), "counted".Length);
        Assert.True(declared < counted * 0.75,
            $"The local never used is drawn at {declared:0} of ink against its ground, the local used at {counted:0}: its name is not faded as the window draws it");
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.FileProblems.Count(p => p.Severity == ProblemSeverity.Warning && p.Code is "CS0168" or "CS8321") == 2,
            () => $"Problems listing both as warnings: [{string.Join("; ", problems.FileProblems.Select(p => $"{p.Severity} {p.Message}"))}]");

        // How far the name's pixels stray from its line's ground at most, above the wave its warning draws under it.
        double Ink(int offset, int length)
        {
            Point from = editor.TranslatePoint(editor.PointOf(offset), window)!.Value;
            Point to = editor.TranslatePoint(editor.PointOf(offset + length), window)!.Value;
            List<Point> points = [new Point(from.X + 0.5, from.Y + 0.5)];
            for (double y = from.Y + 1; y < from.Y + (editor.LineHeight * 0.75); y += 0.5)
            {
                for (double x = from.X; x < to.X; x += 0.5)
                {
                    points.Add(new Point(x, y));
                }
            }
            Avalonia.Media.Color[] seen = Ui.Pixels(window, points);
            Avalonia.Media.Color ground = seen[0];
            return seen.Skip(1).Max(c => Math.Abs(c.R - ground.R) + Math.Abs(c.G - ground.G) + Math.Abs(c.B - ground.B));
        }
    }

    /// <summary>A folder's passenger-layers.json puts the Shop.Domain namespaces in one layer and Shop.Screens' in another
    /// that may use it: a Domain type's call of a Screens type is a warning where the call names it, in the editor and in
    /// Problems, saying which layers it breaks, and the map's edge between them is drawn as broken; its fix lets Domain use
    /// Screens in the file, where its layer is written and its comment kept, after which the warning and the broken edge go.</summary>
    private void A_use_breaking_the_folders_layer_rules_is_marked_in_the_editor_Problems_and_the_map_and_its_fix_lets_the_layer_use_the_other(MainWindow window, AppSettings defaults)
    {
        const string Layers = "{\n  // The screens show the domain's orders.\n  \"passengerLayers\": 1,\n  \"layers\": [\n    { \"name\": \"Domain\", \"namespaces\": [\"Shop.Domain.*\"] },\n"
            + "    { \"name\": \"Screens\", \"namespaces\": [\"Shop.Screens.*\"], \"mayUse\": [\"Domain\"] }\n  ]\n}\n";
        string layersPath = project.PathOf("passenger-layers.json");
        File.WriteAllText(layersPath, Layers);
        try
        {
            Ui.WaitFor(() => window.Session.Layers is not null, "the folder's layer rules to load");
            Open(window, "Order.cs");
            window.Perform(AppActions.ShowProblems);
            ProblemsModel problems = window.BottomPanel.Problems;
            const string Broken = "The Domain layer may not use the Screens layer, which Screen.Title() is in: passenger-layers.json lets it use no other layer";
            Ui.WaitFor(() => problems.FileProblems.Any(p => p.Message == Broken),
                () => $"the broken layer rule in Problems, which lists [{string.Join("; ", problems.FileProblems.Select(p => p.Message))}]");
            int title = window.EditorArea.Active!.Text.Snapshot.ToString().IndexOf("Title()", StringComparison.Ordinal);
            Assert.Contains(window.EditorArea.Active!.Markers, m => m.Message == Broken && m.Range.Start == title && m.Range.End == title + "Title".Length);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "string Sho");
            Assert.Null(window.Actions.Run(AppActions.ShowDependencyMap)?.Shown);
            DependencyMapView map = window.DependencyMapWindow;
            Ui.WaitFor(() => map.Chosen?.Name == "Shown()" && !map.IsReading, () => $"the map chosen at Order.Shown, not {map.Chosen?.Name ?? "nothing"} ({map.Said})");
            Assert.Equal(["Uses Shop.Screens, breaking the layer rules: calls 1"], map.EdgeRows.Select(e => e.Words.English));
            Assert.Single(map.Picture.Broken);
            window.OpenFile(project.PathOf("Order.cs"));
            Ui.Settle();

            // #3803: Show Fixes' keys on the problem's row are its menu's Show Fixes, on that problem, not on what the caret stands on.
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
            window.Perform(AppActions.ShowProblems);
            Ui.Settle();
            Avalonia.Controls.ListBox listed = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow).OfType<Avalonia.Controls.ListBox>().First();
            Ui.Click(Ui.Row(listed, problems.Rows.First(r => r.Problem?.Message == Broken)));
            Ui.Press(window, Ui.Shortcut(AppActions.QuickFix));
            const string Fix = "Let Domain Use Screens in passenger-layers.json";
            Ui.WaitFor(() => window.Assist.Offered.Contains(Fix), () => $"the layer rule's fix among [{string.Join(", ", window.Assist.Offered)}]");
            for (int i = 0; i < window.Assist.Offered.ToList().IndexOf(Fix); i++)
            {
                Ui.Press(window, "DOWN");
            }
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => problems.FileProblems.All(p => p.Message != Broken) && window.EditorArea.Active!.Markers.All(m => m.Message != Broken) && map.Picture.Broken.Count == 0,
                () => $"the warning gone once Domain may use Screens, the file reading {File.ReadAllText(layersPath)}");
            Assert.Equal(Layers.Replace("[\"Shop.Domain.*\"] }", "[\"Shop.Domain.*\"], \"mayUse\": [\"Screens\"] }", StringComparison.Ordinal),
                File.ReadAllText(layersPath).ReplaceLineEndings("\n"));
        }
        finally
        {
            if (File.Exists(layersPath))
            {
                File.Delete(layersPath);
            }
            Ui.WaitFor(() => window.Session.Layers is null, "the deleted layer rules to clear");
            ResetWindow(window, defaults);
        }
    }

    /// <summary>A C# file of a project whose load failed, of which the language server took in nothing, has the File tab
    /// and the status bar say that nothing checked it, naming the project and the tab listing its load's problem, where
    /// they would say the file has none, that problem going to the file of the project's own it names; once the project is
    /// put right and loads, the file's problems are listed and counted as they are found (#2776, #2789).</summary>
    private void The_file_tab_says_nothing_checked_a_file_of_a_project_that_failed_to_load_and_lists_it_once_the_project_loads(MainWindow window)
    {
        string plan = project.UnloadedPlan;
        string demo = project.UnloadedProject;
        window.OpenFile("Program.cs");
        window.Perform(AppActions.ShowProblems);
        ProblemsModel problems = window.BottomPanel.Problems;
        problems.Shown = ProblemsTab.File;
        string notChecked = ToolWindowWords.FileProjectNotLoaded("Demo", ProblemsModel.TitleOf(ProblemsTab.Toolset)).Shown;
        // Said over the filter hiding the message the server's syntax alone finds, as of a file in no project.
        Ui.WaitFor(() => EmptySaid(window) == notChecked && problems.FileProblems.Any(p => p.Code == "CA1822")
            && problems.ToolsetProblems.Any(p => p.Project == "Demo" && p.Message.Contains("Demo refuses to compile", StringComparison.Ordinal)),
            () => $"the File tab to say nothing checked Program.cs, whose project failed to load, where it says \"{EmptySaid(window)}\" of [{string.Join(" | ", problems.FileProblems.Select(p => p.Code))}] (Toolset lists [{string.Join(" | ", problems.ToolsetProblems.Select(p => p.Message))}])");
        // The status bar says it too, in its tick's place, and Toolset's row goes to the file its error names (#2789).
        Assert.True(window.FileUncheckedShown == notChecked, $"The status bar's mark of Program.cs says \"{window.FileUncheckedShown}\" with {window.FileProblemsShown}, not that nothing checked it");
        problems.Shown = ProblemsTab.Toolset;
        Problem refused = problems.ToolsetProblems.First(p => p.Project == "Demo");
        Assert.True(refused.Path == plan && refused.Position == new TextPosition(1, 4) && problems.Rows.First(r => r.Problem == refused).Detail == "Plan.txt:2:5",
            $"Demo's Toolset row goes to {refused.Where}, not Notes/Plan.txt at 2:5, where its error is");
        Choose(window, problems, plan);
        Ui.WaitFor(() => window.EditorArea.Active?.Path == plan && window.EditorArea.CodeEditor.CaretPosition == new TextPosition(1, 4),
            () => $"Go to Source on Demo's Toolset row to open Notes/Plan.txt at 2:5, not {window.EditorArea.Active?.Name} at {window.EditorArea.CodeEditor.CaretPosition}");
        window.OpenFile("Program.cs");
        problems.Shown = ProblemsTab.File;

        File.WriteAllText(demo, TestProjects.Console());
        Ui.WaitFor(() => problems.FileProblems.Any(p => p.Code == "CS0168") && EmptySaid(window) is null,
            () => $"Program.cs's unused local listed once Demo loads, where the File tab says \"{EmptySaid(window)}\" and lists [{string.Join(" | ", problems.FileProblems.Select(p => p.Message))}]", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => window.FileUncheckedShown is null && window.FileProblemsShown is (0, > 0),
            () => $"the status bar to count Program.cs's warnings once Demo loads, where it says \"{window.FileUncheckedShown}\" with {window.FileProblemsShown}");
    }

    /// <summary>Problems' Toolset tab lays a row out as every tab does, its place and code beside its words: a project file
    /// that does not read goes to the line MSBuild names with MSBuild's code, and a solution's project whose restore failed
    /// for a package no source has is listed once, under that project with NuGet's code, never again under the solution,
    /// whether its last restore's error or the language server's own restore's is listed (#2777).</summary>
    private void A_toolset_row_goes_where_msbuild_placed_it_and_shows_its_code_and_a_failed_restore_is_listed_once_under_its_project(MainWindow window)
    {
        string brokenPath = project.ToolsetBrokenProject;
        ChildResult restored = project.ToolsetRestore!;
        Assert.False(restored.Succeeded, $"Web's restore of a package no source has succeeded: {restored.Output}");
        window.Perform(AppActions.ShowProblems);
        ProblemsModel problems = window.BottomPanel.Problems;
        problems.Shown = ProblemsTab.Toolset;
        string Listed() => string.Join(" | ", problems.Rows.Select(r => r.Problem is { } p ? $"  {p.Severity} {p.Code} {r.Detail}: {r.Label}" : $"{r.Label} ({r.Detail})"));
        Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p.Project == "Broken") && problems.ToolsetProblems.Any(p => p.Project == "Web" && p.Message.Contains("Passenger.Nowhere", StringComparison.Ordinal)),
            () => $"Toolset to list Broken's project file and Web's restore (it lists [{Listed()}])", TimeSpan.FromMinutes(2));
        Problem malformed = problems.ToolsetProblems.First(p => p.Project == "Broken");
        Assert.True(malformed is { Code: "MSB4025", Position.Line: 3 } && PathNames.Same(malformed.Path!, PathNames.Canonical(brokenPath)) && !malformed.Message.Contains(brokenPath, StringComparison.Ordinal),
            $"Broken's row is {malformed.Code} at {malformed.Where} saying \"{malformed.Message}\", not MSB4025 at the Project's end tag on line 4 (Toolset lists [{Listed()}])");
        ProblemRow malformedRow = problems.Rows.First(r => r.Problem == malformed);
        Assert.Equal($"Broken.csproj:4:{malformed.Position.Column + 1}", malformedRow.Detail);
        // The language server's restore of the solution fails at Broken's file too, said under Broken, the project it names.
        string broken = Path.Combine("Broken", "Broken.csproj");
        Ui.WaitFor(() => window.Status?.StartsWith($"Error while loading {broken}: Restore failed: ", StringComparison.Ordinal) == true,
            () => $"the status bar to say the solution's restore failed at {broken} (it says \"{window.Status}\", Toolset lists [{Listed()}])", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Problem[] web = [.. problems.ToolsetProblems.Where(p => p.Message.Contains("Passenger.Nowhere", StringComparison.Ordinal))];
        // NuGet's NU1101, or NU1100 where the system's .NET has no packs folder for a source.
        Assert.True(web is [{ Project: "Web", Code: "NU1101" or "NU1100" }] && problems.ToolsetProblems.Count(p => p.Project == "Broken") == 1 && problems.ToolsetProblems.All(p => p.Project != "Shop"),
            $"A failed restore is listed other than once under the project it names, with NuGet's or MSBuild's code (Toolset lists [{Listed()}])");
    }

    /// <summary>What Problems says in place of rows, as a person reads it; null while it lists rows.</summary>
    private static string? EmptySaid(MainWindow window) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.ProblemsWindow).OfType<Avalonia.Controls.TextBlock>()
        .SingleOrDefault(t => t.Classes.Contains(StyleClasses.EmptyText) && t.IsEffectivelyVisible)?.Text;

    private void Write(string name, string text) => project.Write(name, text);

    private void Open(MainWindow window, string file)
    {
        Assert.Null(window.OpenFile(project.PathOf(file)));
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    private static void ReplaceText(MainWindow window, string text)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(0, editor.Document.Snapshot.Length, text)]);
        Ui.Settle();
    }

    /// <summary>Stops solution-wide analysis, resets Problems' filter and tabs, and discards unsaved editor tabs.</summary>
    private void ResetWindow(MainWindow window, AppSettings defaults)
    {
        window.ApplySettings(defaults with { SolutionWideAnalysis = false });
        ProblemsModel problems = window.BottomPanel.Problems;
        Passenger.App.CSharp.CSharpService? service = window.CSharpService;
        Ui.WaitFor(() => (service is null || !service.IsAnalysing) && problems.SolutionProblems is null, "solution-wide analysis to stop");
        problems.Filter = ProblemFilter.Default;
        problems.Shown = ProblemsTab.File;
        window.DockHost.Hide(ToolWindowIds.Problems);
        window.DockHost.Hide(ToolWindowIds.CodeQuality);
        window.Assist.Dismiss(window);
        for (int i = 0; i < 4 && (window.IsPopupOpen || window.Assist.IsCompletionOpen || window.Assist.HoverCard is not null || window.Assist.SignatureCard is not null || window.Assist.Offered.Count > 0); i++)
        {
            Ui.Press(window, "ESCAPE");
        }
        List<(string Path, string Text)> dirty = [];
        foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && PathNames.IsUnder(open.Path, project.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            WaitHeld(window, dirty);
        }
    }

    private static void SwitchStandalone(MainWindow window, AppSettings defaults, string folder)
    {
        if (window.Settings != defaults)
        {
            window.ApplySettings(defaults);
        }
        ProblemsModel problems = window.BottomPanel.Problems;
        Passenger.App.CSharp.CSharpService? service = window.CSharpService;
        if (!defaults.SolutionWideAnalysis)
        {
            Ui.WaitFor(() => (service is null || !service.IsAnalysing) && problems.SolutionProblems is null, "solution-wide analysis to stop");
        }
        problems.Filter = ProblemFilter.Default;
        problems.Shown = ProblemsTab.File;
        window.DockHost.Hide(ToolWindowIds.Problems);
        foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        Ui.ResetPrompts(window);
        Ui.SwitchFolder(window, folder, "the next problems folder to open");
    }

    /// <summary>Discards edits in Typed.cs, reopens it on the warmed 4,000-warning window and places the caret after "= 1".</summary>
    private static void ResetTyped(MainWindow window, string typed, int listed)
    {
        window.EditorArea.CloseDeleted(window.EditorArea.Active!);
        window.OpenFile(typed);
        Ui.Settle();
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.SolutionProblems?.Count == listed && problems.SolutionProblems.Any(p => p.Path == typed) && problems.FileProblems.All(p => p.Severity != ProblemSeverity.Error),
            $"Typed.cs restored with the solution's {listed} problems");
        problems.Shown = ProblemsTab.Solution;
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(Typed.IndexOf("= 1", StringComparison.Ordinal) + 3);
        editor.Focus();
    }

    private static void WaitHeld(MainWindow window, string path, string text) => WaitHeld(window, [(path, text)]);

    internal static void WaitHeld(MainWindow window, IReadOnlyList<(string Path, string Text)> files)
    {
        Dictionary<string, string> hashes = files.ToDictionary(
            f => PathNames.Canonical(f.Path),
            f => Passenger.Roslyn.Extension.TextHash.Of(f.Text),
            PathNames.Comparer);
        string[] served = [.. hashes.Keys];
        Task<IReadOnlyList<Passenger.Roslyn.Extension.TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done
                && hashes.All(want => done.Result.FirstOrDefault(h => PathNames.SameFile(h.Path, want.Key))?.Hash == want.Value))
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync(served);
            }
            return false;
        }, $"the language server to hold {string.Join(", ", files.Select(f => Path.GetFileName(f.Path)))} as written");
    }

    /// <summary>A console project and five auxiliary folders created and restored lazily on demand, so tests that
    /// touch only the main project or a standalone subset never pay to build or restore unused folders.</summary>
    public sealed class Project : SharedProject
    {
        public const string SeparatedClean = "class Separated\n{\n}\n";

        public const string MainKind = "main";
        public const string AsBuiltKind = "as-built";
        public const string ElsewhereKind = "elsewhere";
        public const string CSharp15Kind = "csharp15";
        public const string UnloadedKind = "unloaded";
        public const string ToolsetKind = "toolset";
        public const string KeptKind = "kept";

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Task>> prepared = new(StringComparer.Ordinal);
        private readonly List<string> auxiliary = [];
        private bool mainReady;
        private string? asBuilt;
        private string? elsewhere;
        private string? cSharp15;
        private string? unloaded;
        private string? unloadedPlan;
        private string? unloadedProject;
        private string? toolset;
        private string? kept;
        private string? toolsetBrokenProject;
        private ChildResult? toolsetRestore;

        public string AsBuilt => Ready(AsBuiltKind, () => asBuilt!);

        public string Elsewhere => Ready(ElsewhereKind, () => elsewhere!);

        public string CSharp15 => Ready(CSharp15Kind, () => cSharp15!);

        public string Unloaded => Ready(UnloadedKind, () => unloaded!);

        public string UnloadedPlan => Ready(UnloadedKind, () => unloadedPlan!);

        public string UnloadedProject => Ready(UnloadedKind, () => unloadedProject!);

        public string Toolset => Ready(ToolsetKind, () => toolset!);

        public string Kept => Ready(KeptKind, () => kept!);

        public string ToolsetBrokenProject => Ready(ToolsetKind, () => toolsetBrokenProject!);

        public ChildResult? ToolsetRestore => Ready(ToolsetKind, () => toolsetRestore);

        public Project()
            : base("problems-", loadsAgain: true)
        {
            TestFolders.Write(Folder, "Sample.csproj", TestProjects.Console());
            TestFolders.Write(Folder, "Program.cs", "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
            TestFolders.Write(Folder, "Helper.cs", "static class Helper\n{\n    public static int Twice(int value) => value * 2;\n}\n");
            TestFolders.Write(Folder, "BehindHelper.cs", "static class BehindHelper\n{\n    public static int Twice(int value) => value * 2;\n}\n");
            TestFolders.Write(Folder, "Caller.cs", "static class Caller\n{\n    public static int Four() => Helper.Twice(2);\n}\n");
            TestFolders.Write(Folder, "Bad.cs", "class Bad\n{\n    public int Count = \"none\";\n}\n");
            for (int i = 0; i < 6; i++)
            {
                TestFolders.Write(Folder, $"Behind{i}.cs", $"static class Behind{i}\n{{\n    public static int Six() => BehindHelper.Twice(3) + {i};\n}}\n");
                TestFolders.Write(Folder, $"Tinted{i}.cs", $"static class Tinted{i}\n{{\n    public static int Six() => BehindHelper.Twice(3) + {i};\n}}\n");
            }
            TestFolders.Write(Folder, "Turn0.cs", "static class Turn0\n{\n    public static int Six() => 6;\n}\n");
            TestFolders.Write(Folder, "Turn1.cs", "static class Turn1\n{\n    public static int Seven() => 7;\n}\n");
            TestFolders.Write(Folder, "Unread.cs", "static class Unread\n{\n    public static int Count()\n    {\n        int value = 1;\n        value = 2;\n        return value;\n    }\n}\n");
            TestFolders.Write(Folder, "Mixed.cs", "public class Mixed\n{\n}\n");
            TestFolders.Write(Folder, "Unused.cs", "static class Unused\n{\n}\n");
            TestFolders.Write(Folder, "Screen.cs", "namespace Shop.Screens;\n\nstatic class Screen\n{\n    public static string Title() => \"Orders\";\n}\n");
            TestFolders.Write(Folder, "Order.cs", "using Shop.Screens;\n\nnamespace Shop.Domain;\n\nstatic class Order\n{\n    public static string Shown() => Screen.Title();\n}\n");
            TestFolders.Write(Folder, "Separated.cs", SeparatedClean);
            // The server's first load makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public override ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public void ResetIfReady()
        {
            if (mainReady)
            {
                Reset();
            }
        }

        public new MainWindow Open(string? file, Action<MainWindow>? before = null, string? state = null, bool languageServer = true, bool keepsLayout = false,
            IReadOnlyDictionary<string, string>? godot = null, double width = 1200, double height = 800, bool seen = false)
        {
            Ensure(MainKind);
            return base.Open(file, before, state, languageServer, keepsLayout, godot, width, height, seen);
        }

        public new string Write(string name, string text)
        {
            Ensure(MainKind);
            return base.Write(name, text);
        }

        public new void Write(IEnumerable<(string Name, string Text)> files)
        {
            Ensure(MainKind);
            base.Write(files);
        }

        /// <summary>Ensures the requested project folders are created and restored in parallel on demand.</summary>
        public async Task EnsureAsync(params string[] kinds)
        {
            using SemaphoreSlim slots = new(4, 4);
            await Task.WhenAll(kinds.Distinct(StringComparer.Ordinal).Select(async kind =>
            {
                await slots.WaitAsync();
                try
                {
                    await prepared.GetOrAdd(kind, name => new Lazy<Task>(() => PrepareKindAsync(name), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
                }
                finally
                {
                    slots.Release();
                }
            }));
        }

        /// <summary>Runs <see cref="EnsureAsync"/> from the UI thread while pumping the headless dispatcher.</summary>
        public void Ensure(params string[] kinds) =>
            Ui.AwaitPumped(Waiting.Apart(() => EnsureAsync(kinds)), $"the problems folders prepared ({string.Join(", ", kinds)})", (Restore.Limit * 2) + TestFolders.Spare);

        private T Ready<T>(string kind, Func<T> read)
        {
            Ensure(kind);
            return read();
        }

        private void Track(string folder)
        {
            lock (auxiliary)
            {
                auxiliary.Add(folder);
            }
        }

        private Task PrepareKindAsync(string kind) => kind switch
        {
            MainKind => PrepareMainAsync(),
            AsBuiltKind => PrepareAsBuiltAsync(),
            ElsewhereKind => PrepareElsewhereAsync(),
            CSharp15Kind => PrepareCSharp15Async(),
            UnloadedKind => PrepareUnloadedAsync(),
            ToolsetKind => PrepareToolsetAsync(),
            KeptKind => PrepareKeptAsync(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown problems fixture folder"),
        };

        private async Task PrepareMainAsync()
        {
            await PrepareAsync();
            mainReady = true;
        }

        private Task PrepareAsBuiltAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("as-built-"));
            return TestFolders.PrepareAsync(async () =>
            {
                TestFolders.Write(folder, "Sample.csproj", TestProjects.Console());
                TestFolders.Write(folder, "Program.cs", "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
                TestFolders.Write(folder, "Bad.cs", "class Bad\n{\n    public int Count = \"none\";\n}\n");
                foreach (string place in new[] { "Plain", "ByRule", "ByOption" })
                {
                    TestFolders.Write(folder, $"{place}/Statics.cs", $"static class {place}\n{{\n    public static int Six()\n    {{\n        return Twice(3);\n\n        int Twice(int value) => value * 2;\n    }}\n}}\n");
                }
                TestFolders.Write(folder, "ByRule/.editorconfig", "[*.cs]\ndotnet_diagnostic.IDE0062.severity = warning\n");
                TestFolders.Write(folder, "ByOption/.editorconfig", "[*.cs]\ncsharp_prefer_static_local_function = true:warning\n");
                await Restore.RunAsync(folder);
                asBuilt = folder;
                Track(folder);
            }, folder);
        }

        private Task PrepareElsewhereAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("elsewhere-"));
            return TestFolders.PrepareAsync(async () =>
            {
                TestProjects.CompileLibrary(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Analyzers")).FullName, "Elsewhere.dll"), ElsewhereAnalyzers, "the project's analyzers reporting into Open.cs",
                    TestProjects.AnalyzersCompiler);
                TestFolders.Write(folder, "Sample.csproj", TestProjects.Console().With("  <ItemGroup>\n    <Analyzer Include=\"Analyzers/Elsewhere.dll\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "Program.cs", "class Program\n{\n    static void Main()\n    {\n        new Open().Set();\n    }\n}\n");
                TestFolders.Write(folder, "Open.cs", "class Open\n{\n    private int never;\n\n    public void Set()\n    {\n    }\n}\n");
                TestFolders.Write(folder, "Other.cs", "static class Other\n{\n    public static int Two() => 2;\n}\n");
                TestFolders.Write(folder, "Halves/One.cs", "partial class Halves\n{\n    public int One() => 1;\n}\n");
                TestFolders.Write(folder, "Halves/Two.cs", "partial class Halves\n{\n    public int Two() => 2;\n}\n");
                await Restore.RunAsync(folder);
                elsewhere = folder;
                Track(folder);
            }, folder);
        }

        /// <summary>A library and an app over it, each given the analyzer counting its analyses through Directory.Build.props,
        /// restored and built.</summary>
        private Task PrepareKeptAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("kept-"));
            return TestFolders.PrepareAsync(async () =>
            {
                TestProjects.CompileLibrary(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Analyzers")).FullName, "Counted.dll"), CountingAnalyzer,
                    "the analyzer counting each project's analyses", TestProjects.AnalyzersCompiler);
                TestFolders.Write(folder, "Directory.Build.props",
                    "<Project>\n  <ItemGroup>\n    <Analyzer Include=\"$(MSBuildThisFileDirectory)Analyzers/Counted.dll\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library().With("  <ItemGroup>\n    <AdditionalFiles Include=\"Names.txt\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "Lib/Names.txt", "First\n");
                TestFolders.Write(folder, "Lib/Counted.cs", "public static class Shared\n{\n    public static int Two() => 2;\n}\n");
                TestFolders.Write(folder, "Lib/Second.cs", "public static class Second\n{\n    public static int Two() => 2;\n}\n");
                TestFolders.Write(folder, "Lib/Third.cs", "public static class Third\n{\n    public static int Three() => 3;\n}\n");
                TestFolders.Write(folder, "App/App.csproj", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "App/Counted.cs", "class Program\n{\n    static void Main() => System.Console.WriteLine(Shared.Two());\n}\n");
                TestFolders.Write(folder, "Kept.slnx", "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
                await Restore.RunAsync(folder);
                kept = folder;
                Track(folder);
            }, folder);
        }

        private Task PrepareCSharp15Async()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("csharp15-"));
            return TestFolders.PrepareAsync(async () =>
            {
                TestFolders.Write(folder, "Demo.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n"
                    + "    <LangVersion>latest</LangVersion>\n    <ImplicitUsings>enable</ImplicitUsings>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");
                TestFolders.Write(folder, "Class1.cs", "namespace Demo;\n\npublic class Class1\n{\n"
                    + "    private readonly Dictionary<string, string> _dict = [with(StringComparer.OrdinalIgnoreCase)];\n\n"
                    + "    public int Count => _dict.Count;\n\n    public void Unused()\n    {\n        int unused;\n    }\n}\n");
                await Restore.RunAsync(folder);
                cSharp15 = folder;
                Track(folder);
            }, folder);
        }

        private Task PrepareUnloadedAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("unloaded-"));
            return TestFolders.PrepareAsync(async () =>
            {
                // Refused at a file of its own other than its project file, as a generator reading a .feature refuses one.
                string refuses = TestProjects.Console().With("  <UsingTask TaskName=\"Refuse\" TaskFactory=\"RoslynCodeTaskFactory\" AssemblyFile=\"$(MSBuildToolsPath)/Microsoft.Build.Tasks.Core.dll\">\n"
                    + "    <Task>\n      <Code Type=\"Fragment\" Language=\"cs\">Log.LogError(null, \"PLN1\", null, \"Notes/Plan.txt\", 2, 5, 0, 0, \"Demo refuses to compile\");</Code>\n    </Task>\n  </UsingTask>\n"
                    + "  <Target Name=\"Refusing\" BeforeTargets=\"CoreCompile\">\n    <Refuse />\n  </Target>\n");
                string plan = PathNames.Canonical(TestFolders.Write(folder, "Notes/Plan.txt", "Plan\nthe second step\n"));
                string demo = TestFolders.Write(folder, "Demo.csproj", refuses);
                TestFolders.Write(folder, "Program.cs", "class Program\n{\n    static void Main()\n    {\n        int unused;\n    }\n\n    int Twice(int value) => value * 2;\n}\n");
                await Restore.RunAsync(folder);
                unloadedPlan = plan;
                unloadedProject = demo;
                unloaded = folder;
                Track(folder);
            }, folder);
        }

        private Task PrepareToolsetAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("toolset-"));
            return TestFolders.PrepareAsync(async () =>
            {
                TestFolders.Write(folder, "Shop.slnx", "<Solution><Project Path=\"Web/Web.csproj\" /><Project Path=\"Broken/Broken.csproj\" /></Solution>");
                TestFolders.Write(folder, "Web/Web.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"Passenger.Nowhere\" Version=\"1.0.0\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "Web/Program.cs", "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
                // Its PropertyGroup never ends, which MSBuild finds at the Project's end tag.
                string broken = TestFolders.Write(folder, "Broken/Broken.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n</Project>\n");
                toolsetRestore = await ChildProcesses.RunAsync(
                    ChildProcesses.DotnetCommand(["restore", Path.Combine(folder, "Web", "Web.csproj")]),
                    limit: Restore.Limit.Scaled());
                toolsetBrokenProject = broken;
                toolset = folder;
                Track(folder);
            }, folder);
        }

        public override async ValueTask DisposeAsync()
        {
            foreach (Lazy<Task> entry in prepared.Values)
            {
                if (entry.IsValueCreated)
                {
                    await Task.WhenAny(entry.Value);
                }
            }
            await base.DisposeAsync();
            foreach (string folder in auxiliary)
            {
                TestFolders.Delete(folder);
            }
        }
    }
}
