using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Navigation;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Find in Files: every text file of the folder but build output, an open file's unsaved text included,
/// narrowed by Match case, Words and Regex; choosing a match goes to it and selects it; Replace All changes an open
/// file as an edit that undoes, and writes a closed one.</summary>
public sealed class FindInFilesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("find-");

    public FindInFilesTests()
    {
        File.WriteAllText(Path.Combine(folder, "Alpha.cs"), "class Alpha\n{\n    int count;\n}\n");
        File.WriteAllText(Path.Combine(folder, "Beta.cs"), "// the count of things\nclass Beta\n{\n    void Count() { }\n}\n");
        Directory.CreateDirectory(Path.Combine(folder, "bin"));
        File.WriteAllText(Path.Combine(folder, "bin", "Built.cs"), "int count;\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Holds one window shared across compatible steps, closing it before deleting any step's folder.</summary>
    private sealed class SharedScope(double width = 1200, double height = 800) : IDisposable
    {
        private readonly List<FindInFilesTests> created = [];

        public double Width { get; } = width;

        public double Height { get; } = height;

        public MainWindow? Window { get; set; }

        public void Step(string name, Action<FindInFilesTests> run) =>
            Flow.Step(name, () =>
            {
                FindInFilesTests instance = new();
                created.Add(instance);
                run(instance);
            });

        public void Dispose()
        {
            Window?.Close();
            Window = null;
            foreach (FindInFilesTests instance in created)
            {
                instance.Dispose();
            }
        }
    }

    private MainWindow OpenOrSwitch(SharedScope scope)
    {
        if (scope.Window is null)
        {
            scope.Window = Ui.OpenFolder(folder, scope.Width, scope.Height, languageServer: false);
            return scope.Window;
        }
        MainWindow window = scope.Window;
        foreach (Window owned in window.OwnedWindows.ToList())
        {
            owned.Close();
        }
        if (window.IsPopupOpen)
        {
            if (window.Popup is FindInFilesPopup openPopup)
            {
                openPopup.FileMask = null;
                openPopup.Recursive = true;
            }
            Ui.Press(window, "ESCAPE");
        }
        Ui.ResetPrompts(window);
        window.DockHost.Hide(ToolWindowIds.Find);
        window.DockHost.Hide(ToolWindowIds.LocalHistory);
        window.DockHost.Hide(ToolWindowIds.Bookmarks);
        window.DockHost.Show(ToolWindowIds.Explorer);
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.SwitchFolder(window, folder, "the next Find in Files folder to open");
        return window;
    }

    /// <summary>Find in Files, the gate's checks as one flow: its options narrow the matches, an open file's unsaved
    /// text searched; a match chosen goes to it; Replace All changes open and closed files, leaving a read-only file, a
    /// regex that never ends and a text grown too long, saying why, and keeping an open file's caret, folds and
    /// breakpoints; a regex's groups and each line's start replaced as written; and the Explorer dims what the search
    /// passes over.</summary>
    [Gate]
    [AvaloniaFact]
    public void Find_in_files_finds_and_replaces_across_the_folder_as_asked()
    {
        using SharedScope scope = new();
        scope.Step("the options narrow the matches and an open file's unsaved text is searched", t => t.The_options_narrow_the_matches_and_an_open_files_unsaved_text_is_searched(scope));
        scope.Step("choosing a match goes to it and Replace All changes open and closed files", t => t.Choosing_a_match_goes_to_it_and_replace_all_changes_open_and_closed_files(scope));
        scope.Step("Replace All across a read only file replaces in the rest and says which file it left and why", t => t.Replace_all_across_a_read_only_file_replaces_in_the_rest_and_says_which_file_it_left_and_why(scope));
        scope.Step("a regex backtracking without end in a file is said to stop there to the popup and an agent and Replace All leaves that file", t => t.A_regex_backtracking_without_end_in_a_file_is_said_to_stop_there_to_the_popup_and_an_agent_and_replace_all_leaves_that_file(scope));
        scope.Step("Replace All that would make a file's text too long leaves it and says so", t => t.Replace_all_that_would_make_a_files_text_too_long_leaves_it_and_says_so(scope));
        scope.Step("Replace All over an open file keeps its caret folds and breakpoints", t => t.Replace_all_over_an_open_file_keeps_its_caret_folds_and_breakpoints(scope));
        scope.Step("Replace in Files fills a regex's groups from each match where it stands and words take an alternation whole", t => t.Replace_in_files_fills_a_regexs_groups_from_each_match_where_it_stands_and_words_take_an_alternation_whole(scope));
        scope.Step("replacing every line's start in files comments each line and leaves each file's end alone", t => t.Replacing_every_lines_start_in_files_comments_each_line_and_leaves_each_files_end_alone(scope));
        scope.Step("the explorer dims what Find in Files and Go to File pass over and a monorepo's packages of source are searched and shown as code", t => t.The_explorer_dims_what_find_in_files_and_go_to_file_pass_over_and_a_monorepos_packages_of_source_are_searched_and_shown_as_code(scope));
    }

    /// <summary>Recent Files, bookmarks and breakpoints, the gate's checks as one flow: Recent Files offers the files
    /// behind the one in front and opens one where it was left, bookmarks toggle, move with their lines and Next goes
    /// round the files, a file left open as a folder opens is carried by nothing of the session left, and keys typed
    /// above two thousand breakpoints carry them without costing each.</summary>
    [Gate]
    [AvaloniaFact]
    public void Recent_files_bookmarks_and_breakpoints_follow_the_files_and_hold_nothing_once_let_go()
    {
        using (SharedScope scope = new())
        {
            scope.Step("recent files offers the files behind the one in front and opens one where it was left", t => t.Recent_files_offers_the_files_behind_the_one_in_front_and_opens_one_where_it_was_left(scope));
            scope.Step("bookmarks toggle move with their lines and next goes round the files", t => t.Bookmarks_toggle_move_with_their_lines_and_next_goes_round_the_files(scope));
        }
        Flow.StepApart<FindInFilesTests>("a file left open as a folder opens is carried by nothing of the session left", t => t.A_file_left_open_as_a_folder_opens_is_carried_by_nothing_of_the_session_left());
        Flow.StepApart<FindInFilesTests>("keys typed above two thousand breakpoints carry them on the UI thread without costing each", t => t.Keys_typed_above_two_thousand_breakpoints_carry_them_on_the_UI_thread_without_costing_each());
    }

    /// <summary>Replace in Files writes each file as its bytes hold (8-bit, UTF-16, binary passed over) and replaces
    /// each match, past the list's thousand too or none once stopped, as one step of Undo and one change set, an
    /// agent's too, which Undo in an editor whose file it left reaches as well, declined there leaving that file its own;
    /// an Undo a closed file refused names it and leaves both files as the replace left them, a file a link leads outside
    /// the folder is left, and large closed files cost the window's thread what small ones do.</summary>
    [AvaloniaFact]
    public void Replace_in_files_writes_each_file_as_its_bytes_hold_and_is_one_undo_that_never_loses_a_change()
    {
        using SharedScope scope = new();
        scope.Step("a line with three matches is one row with each bold and Replace All still replaces each", t => t.A_line_with_three_matches_is_one_row_with_each_bold_and_replace_all_still_replaces_each(scope));
        scope.Step("Replace All with a character a closed 8 bit file cannot hold writes it as UTF-8 not a question mark", t => t.Replace_all_with_a_character_a_closed_8_bit_file_cannot_hold_writes_it_as_UTF_8_not_a_question_mark(scope));
        scope.Step("a UTF 16 file is found and replaced in as the editor reads it and a binary file is still passed over", t => t.A_UTF_16_file_is_found_and_replaced_in_as_the_editor_reads_it_and_a_binary_file_is_still_passed_over(scope));
        scope.Step("Replace All past the list's thousand matches replaces every match in the scope and says how many", t => t.Replace_all_past_the_lists_thousand_matches_replaces_every_match_in_the_scope_and_says_how_many(scope));
        scope.Step("Replace All past the list's thousand matches is stopped by Stop while it finds them replacing nothing", t => t.Replace_all_past_the_lists_thousand_matches_is_stopped_by_Stop_while_it_finds_them_replacing_nothing(scope));
        scope.Step("Replace All across open and closed files is one undo and one change set named for it", t => t.Replace_all_across_open_and_closed_files_is_one_undo_and_one_change_set_named_for_it(scope));
        scope.Step("Undo in an editor whose file had no match takes the replace back asked and one it cannot take back is said then passed over", t => t.Undo_in_an_editor_whose_file_had_no_match_takes_the_replace_back_asked_and_one_it_cannot_take_back_is_said_then_passed_over(scope));
        scope.Step("declining Undo's question in an editor whose file had no match takes its own typing back and asks no more there", t => t.Declining_undos_question_in_an_editor_whose_file_had_no_match_takes_its_own_typing_back_and_asks_no_more_there(scope));
        scope.Step("an agent's Replace in Files is one undo across the files it changed", t => t.An_agents_replace_in_files_is_one_undo_across_the_files_it_changed(scope));
        scope.Step("undo of a replace is refused naming a closed file changed while its question was open", t => t.Undo_of_a_replace_is_refused_naming_a_closed_file_changed_while_its_question_was_open(scope));
        scope.Step("undo of a replace refused by its closed file leaves both files as the replace left them with undo offered", t => t.Undo_of_a_replace_refused_by_its_closed_file_leaves_both_files_as_the_replace_left_them_with_undo_offered(scope));
        scope.Step("Replace All and Replace in Files leave a file outside the folder that a link in it leads to", t => t.Replace_all_and_replace_in_files_leave_a_file_outside_the_folder_that_a_link_in_it_leads_to(scope));
        scope.Step("by the keys Tab goes from the search to the replacement and on to Replace All and Enter in either replaces", t => t.By_the_keys_tab_goes_from_the_search_to_the_replacement_and_on_to_replace_all_and_enter_in_either_replaces(scope));
        scope.Step("a replace across large closed files costs the window thread what one across small ones does", t => t.A_replace_across_large_closed_files_costs_the_window_thread_what_one_across_small_ones_does(scope));
    }

    /// <summary>Find in Files searches and replaces only in the scope chosen: a directory scope inside node_modules or
    /// bin is searched though the folder's search passes over it, Find and Replace in Files turn the open popup to each
    /// other keeping what it was asked and found, it opens on what Find in the file starts from, else on the folder's last
    /// search, its preview shows nothing until a match is chosen, the popup closed is let go with its preview and the file it showed, a match far along a long line stands bold in sight in its rows and its
    /// preview, and the matches it keeps in the Find window end a name too long for its row in an ellipsis.</summary>
    [AvaloniaFact]
    public void Find_in_files_searches_and_replaces_only_in_the_scope_chosen_and_lets_go_once_closed()
    {
        using (SharedScope scope = new())
        {
            scope.Step("a directory scope inside node_modules or bin is searched and replaced in though the folder's search passes over it", t => t.A_directory_scope_inside_node_modules_or_bin_is_searched_and_replaced_in_though_the_folders_search_passes_over_it(scope));
            scope.Step("Find in Files lists a file's matches once the files before it are searched while it reads on", t => t.Find_in_files_lists_a_files_matches_once_the_files_before_it_are_searched_while_it_reads_on(scope));
            scope.Step("Find in Files' preview shows nothing until a match is chosen, and closed is let go with the file it showed", t => t.Find_in_files_preview_shows_nothing_until_a_match_is_chosen_and_closed_is_let_go_with_the_file_it_showed(scope));
            scope.Step("matches in files of one name are told apart by their folders as their tabs are", t => t.Matches_in_files_of_one_name_are_told_apart_by_their_folders_as_their_tabs_are(scope));
            scope.Step("where the Find window lists nothing Next and Previous Occurrence step through the problems Problems lists", t => t.Where_the_find_window_lists_nothing_next_and_previous_occurrence_step_through_the_problems_problems_lists(scope));
            scope.Step("Next and Previous Occurrence step through the Find window's matches from the editor wrapping and opening their groups", t => t.Next_and_previous_occurrence_step_through_the_find_windows_matches_from_the_editor_wrapping_and_opening_their_groups(scope));
            scope.Step("the Hierarchy window's places go with an edit above them and with their file renamed", t => t.The_hierarchy_windows_places_go_with_an_edit_above_them_and_with_their_file_renamed(scope));
            scope.Step("what was found in a folder goes from the window with it and a Replace All still asked about changes nothing there", t => t.What_was_found_in_a_folder_goes_from_the_window_with_it_and_a_replace_all_still_asked_about_changes_nothing_there(scope));
            scope.Step("Find in Files opens on what Find in the file would and with nothing to start from on the folder's last search", t => t.Find_in_files_opens_on_what_find_in_the_file_would_and_with_nothing_to_start_from_on_the_folders_last_search(scope));
            scope.Step("Find and Replace in Files turn the open popup to each other keeping what it was asked and found", t => t.Find_and_replace_in_files_turn_the_open_popup_to_each_other_keeping_what_it_was_asked_and_found(scope));
        }
        using (SharedScope narrow = new(MainWindow.SmallestWidth, 768))
        {
            narrow.Step("a deep directory is shown from the open folder with its own name in sight at the least width", t => t.A_deep_directory_is_shown_from_the_open_folder_with_its_own_name_in_sight_at_the_least_width(narrow));
            narrow.Step("a match far along a long line is shown bold among its neighbors in the popup its preview and the Find window", t => t.A_match_far_along_a_long_line_is_shown_bold_among_its_neighbors_in_the_popup_its_preview_and_the_find_window(narrow));
        }
        Flow.StepApart<FindInFilesTests>("a matched line fills its row at every width the Find window's divider gives it, cut at its start only where its match would stand out of sight",
            t => t.A_matched_line_fills_its_row_at_every_width_the_find_windows_divider_gives_it());
        Flow.StepApart<FindInFilesTests>("in the pseudo locale at the least width a file's name too long for its row in the Find window ends in an ellipsis with its whole words in its tip and its count whole", t => t.In_the_pseudo_locale_at_the_least_width_a_files_name_too_long_for_its_row_in_the_find_window_ends_in_an_ellipsis_with_its_whole_words_in_its_tip_and_its_count_whole());
    }

    /// <summary>In the pseudo-locale's longer words, with the window at its least width, the matches Find in Files keeps in
    /// the Find window cut no word and lay nothing over anything (LayoutFaults): a file's name too long for its row ends in
    /// an ellipsis, its whole words in its tip as the pointer rests on it, its count of matches whole after it, where the
    /// row ran on past the list's edge cut mid-letter (#2462).</summary>
    private void In_the_pseudo_locale_at_the_least_width_a_files_name_too_long_for_its_row_in_the_find_window_ends_in_an_ellipsis_with_its_whole_words_in_its_tip_and_its_count_whole()
    {
        const string Named = "Every_count_the_weather_station_keeps_for_each_of_its_sensors_through_the_night.cs";
        TestFolders.Write(folder, Named, "class Station\n{\n    int count;\n}\n");
        MainWindow window = Ui.OpenFolder(folder, MainWindow.SmallestWidth, 768, languageServer: false);
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
            FindInFilesPopup popup = Assert.IsType<FindInFilesPopup>(window.Popup);
            popup.Words = true;
            Ui.Search(popup, "count");
            Ui.Press(window, Ui.Command("ENTER"));
            Passenger.App.ToolWindows.FindView find = window.Find;
            Ui.Landed(() => find.Rows.Any(r => r.Label == Named), $"{Named}'s row in the Find window");
            Passenger.App.ToolWindows.FindRow file = find.Rows.Single(r => r.Label == Named);
            Control row = Ui.Row(find.GetVisualDescendants().OfType<TreeList>().Single(), file);
            List<string> found = LayoutFaults.Of(window, find, $"The Find window, in the pseudo-locale at {MainWindow.SmallestWidth} wide,");
            TextBlock name = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Named);
            TextBlock count = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == file.Detail);
            Assert.True(TrimmedTip.IsCutShort(name) && !TrimmedTip.IsCutShort(count),
                $"The Find window's row {(TrimmedTip.IsCutShort(name) ? "ends" : "does not end")} {Named} in an ellipsis and {(TrimmedTip.IsCutShort(count) ? "cuts" : "keeps")} its count "
                + $"'{count.Text}' {(TrimmedTip.IsCutShort(count) ? "short" : "whole")} in its {row.Bounds.Width:0} px, where a name too long for it ends in one and the count stays whole:\n{string.Join("\n", found)}");
            Ui.Hover(name);
            Ui.WaitFor(() => ToolTip.GetIsOpen(name), $"the tip of {Named}, cut short in the Find window");
            Assert.True(Ui.TipWords(name).Text == TrimmedTip.Parted(Named), $"The tip of {Named}, cut short in the Find window, says '{Ui.TipWords(name).Text}', not its whole name");
            Assert.True(found.Count == 0, string.Join("\n", found));
        }
        finally
        {
            window.Close();
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
        }
    }

    /// <summary>#1554: with no search in the Find window, Next and Previous Occurrence step through the problems Problems
    /// lists in the file shown, as Vim's :cdo goes through them: each gone to and chosen there, wrapping, the status bar
    /// saying which of how many it is.</summary>
    private void Where_the_find_window_lists_nothing_next_and_previous_occurrence_step_through_the_problems_problems_lists(SharedScope scope)
    {
        string config = TestFolders.Write(folder, "Styles/.editorconfig", "[*.cs]\nindent_style = sideways\nend_of_line = sideways\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(config);
        Passenger.App.ToolWindows.ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.FileProblems.Count == 2,
            () => $"Problems listing the two values the .editorconfig's keys do not take; it lists [{string.Join("; ", problems.FileProblems.Select(p => p.Message))}]");
        IReadOnlyList<Passenger.App.Run.Problem> listed = [.. problems.FileProblems];

        void Step(string action, int expected)
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(action));
            Passenger.App.Run.Problem place = listed[expected];
            Assert.True(problems.Selected == place && window.EditorArea.CodeEditor.CaretPosition == place.Position,
                $"{action} did not go to problem {expected + 1} ({place.Message} at {place.Position}): chosen {problems.Selected?.Message}, the caret at {window.EditorArea.CodeEditor.CaretPosition}");
            Assert.EndsWith($"({Numbers.Said(expected + 1)} of 2 occurrences)", window.Status, StringComparison.Ordinal);
        }
        Step(AppActions.NextOccurrence, 0);
        Step(AppActions.NextOccurrence, 1);
        Step(AppActions.NextOccurrence, 0);
        Step(AppActions.PreviousOccurrence, 1);
    }

    /// <summary>#1554: Next and Previous Occurrence, by their keys pressed in the editor, go to the Find window's match after
    /// (or before) the one chosen there, in its rows' order, choosing it there and saying which of how many it is; past the
    /// last they go round to the first, and back from the first to the last; a match under a closed group has its groups
    /// opened. With no search in the Find window they refuse, saying why.</summary>
    private void Next_and_previous_occurrence_step_through_the_find_windows_matches_from_the_editor_wrapping_and_opening_their_groups(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.True(window.Actions.WhyNot(AppActions.NextOccurrence, window.Actions.Context())?.Shown == Refusals.NoOccurrences.Shown,
            "Next Occurrence did not refuse with no search in the Find window and no problem in Problems");
        Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
        FindInFilesPopup popup = Assert.IsType<FindInFilesPopup>(window.Popup);
        popup.Words = true;
        Ui.Search(popup, "count");
        Ui.Press(window, Ui.Command("ENTER"));
        IReadOnlyList<Passenger.App.ToolWindows.Usage> places = window.Find.Places;
        Assert.True(places.Count == 3 && window.Find.Selected?.Usage == places[0], $"The search did not open in the Find window with its first of three matches chosen: {places.Count} matches");

        void Step(string action, int expected)
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(action));
            Passenger.App.ToolWindows.Usage place = places[expected];
            Assert.True(window.Find.Selected?.Usage == place && window.EditorArea.Active?.Path == place.Path
                && window.EditorArea.CodeEditor.CaretPosition == new TextPosition(place.Line, place.Column),
                $"{action} did not go to match {expected + 1} ({place.Path}:{place.Line + 1}:{place.Column + 1}): chosen {window.Find.Selected?.Label}, at {window.EditorArea.Active?.Path}:{window.EditorArea.CodeEditor.CaretPosition}");
            Assert.EndsWith($"({Numbers.Said(expected + 1)} of 3 occurrences)", window.Status, StringComparison.Ordinal);
        }
        Step(AppActions.NextOccurrence, 1);
        Step(AppActions.NextOccurrence, 2);
        Step(AppActions.NextOccurrence, 0);
        Step(AppActions.PreviousOccurrence, 2);
        Step(AppActions.PreviousOccurrence, 1);

        // Closed down to its top groups, the first chosen: the next match is the first, its groups opened again.
        window.Find.CollapseAll();
        Step(AppActions.NextOccurrence, 0);
    }

    /// <summary>#3802: a row of the Hierarchy window says where its place is now, as the Find window's do: an edit above
    /// it moves it, a closed row's under it too, and so does its file's rename. A key costs nothing for the rows of other
    /// files, however many a level holds.</summary>
    private void The_hierarchy_windows_places_go_with_an_edit_above_them_and_with_their_file_renamed(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string alpha = Path.Combine(window.Folder!, "Alpha.cs");
        Passenger.Lsp.HierarchyItem item = new() { Name = "count", Uri = Passenger.Lsp.DocumentUris.FromPath(alpha) };
        HierarchyNode top = new(item, alpha, new TextPosition(2, 8));
        HierarchyNode under = new(item, alpha, new TextPosition(3, 1));
        string beta = Path.Combine(window.Folder!, "Beta.cs");
        HierarchyNode[] elsewhere = [.. Enumerable.Range(0, 3000).Select(_ => new HierarchyNode(item, beta, new TextPosition(3, 9)))];
        HierarchyDirection way = new(ToolWindowWords.Callers, _ => Task.FromResult<IReadOnlyList<HierarchyNode>>([under, .. elsewhere]));
        Ui.Await(window.Hierarchy.ShowAsync(top.Name, top, way, way), "the hierarchy to show");
        window.Hierarchy.Collapse(window.Hierarchy.Rows[0]);
        window.OpenFile(alpha);
        Ui.Settle();
        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// above\n// too\n")]);
        Assert.Equal((new TextPosition(4, 8), new TextPosition(5, 1)), (top.Where, under.Where));
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal((new TextPosition(2, 8), new TextPosition(3, 1)), (top.Where, under.Where));
        window.Hierarchy.Follow(alpha);
        long before = GC.GetAllocatedBytesForCurrentThread();
        window.Hierarchy.Follow(alpha);
        long cost = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(cost < 8 * 1024, $"A key in Alpha.cs allocated {cost:N0} bytes over a hierarchy of {elsewhere.Length:N0} rows in Beta.cs: it asked them all");

        string renamed = Path.Combine(window.Folder!, "Renamed.cs");
        window.EditorArea.MoveFile(alpha, renamed);
        Assert.Equal((renamed, renamed), (top.Path, under.Path));
        window.EditorArea.MoveFile(renamed, alpha);
        Ui.Settle();
    }

    /// <summary>#3801: another folder opened in the window, nothing found in the last one is left to step to, replace in or run
    /// Vim's :cdo over: the Find window, the Hierarchy window, the Dependency Map and the Requests window empty, an open Replace
    /// in Files closes, and one whose question is answered only then writes nothing.</summary>
    private void What_was_found_in_a_folder_goes_from_the_window_with_it_and_a_replace_all_still_asked_about_changes_nothing_there(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string alpha = Path.Combine(window.Folder!, "Alpha.cs");
        string before = File.ReadAllText(alpha);
        Ui.Search(window.ShowFindInFiles(replace: false)!, "count");
        Ui.Press(window, Ui.Command("ENTER"));
        HierarchyNode node = new(new Passenger.Lsp.HierarchyItem { Name = "count", Uri = Passenger.Lsp.DocumentUris.FromPath(alpha) }, alpha, new TextPosition(2, 8));
        HierarchyDirection way = new(ToolWindowWords.Callers, _ => Task.FromResult<IReadOnlyList<HierarchyNode>>([node]));
        Ui.Await(window.Hierarchy.ShowAsync(node.Name, node, way, way), "the hierarchy to show");
        Ui.Await(window.DependencyMapWindow.ShowAsync(_ => Task.FromResult(new Passenger.Roslyn.Extension.DependenciesFound([new("alpha", "Alpha", "project", alpha, null, false)], []))), "the map to show");
        window.RequestLog.Hear(new Passenger.Profiler.RequestBegan("trace", DateTime.UnixEpoch, "request", "GET", "/", string.Empty), "Alpha", null);
        TaskCompletionSource<bool> answer = new();
        bool asked = false;
        window.Confirm = (_, _, _) =>
        {
            asked = true;
            return answer.Task;
        };
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        Ui.Search(popup, "count");
        popup.Replacement = "sum";
        popup.RequestReplace();
        Ui.WaitFor(() => asked, "Replace All to ask");
        Assert.Equal([], Left().Except(["the Find window", "the Hierarchy window", "the Dependency Map", "the Requests window", "Replace in Files"]));
        Assert.Equal(5, Left().Count);

        string other = TestFolders.Create("other-");
        try
        {
            File.WriteAllText(Path.Combine(other, "One.cs"), "class One { }\n");
            window.OpenFolder(other);
            Ui.WaitFor(() => window.Folder == PathNames.Canonical(other), "the other folder to open");
            Ui.Settle();
            answer.SetResult(true);
            Ui.Settle();
            Assert.True(Left().Count == 0, $"With another folder open, still showing the last one's: {string.Join(", ", Left())}");
            Assert.True(window.Actions.WhyNot(AppActions.NextOccurrence, window.Actions.Context())?.Shown == Refusals.NoOccurrences.Shown, "Next Occurrence still goes to the last folder's matches");
            Assert.True(File.ReadAllText(alpha) == before, "Replace All, answered once another folder was open, wrote the last folder's files");
        }
        finally
        {
            window.Confirm = (_, _, _) => Task.FromResult(false);
            Assert.Null(window.CloseSolution());
            TestFolders.Delete(other);
        }
        Assert.Equal(Passenger.App.Testing.TestingWords.OpenForTests.Shown, window.BottomPanel.TestTree.EmptyText.Shown);

        List<string> Left() =>
        [
            .. window.Find.Places.Count + window.Find.Searches.Count > 0 ? ["the Find window"] : Array.Empty<string>(),
            .. window.Hierarchy.Rows.Count > 0 ? ["the Hierarchy window"] : Array.Empty<string>(),
            .. window.DependencyMapWindow.HasRead || window.DependencyMapWindow.Rows.Count > 0 ? ["the Dependency Map"] : Array.Empty<string>(),
            .. window.RequestLog.Requests.Count > 0 ? ["the Requests window"] : Array.Empty<string>(),
            .. window.Popup is FindInFilesPopup ? ["Replace in Files"] : Array.Empty<string>(),
        ];
    }

    private void The_options_narrow_the_matches_and_an_open_files_unsaved_text_is_searched(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        // Unsaved: Beta.cs open with another count typed in.
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// one more count\n")]);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "count");
        Assert.Equal(4, popup.Matches.Count);
        Assert.DoesNotContain(popup.Matches, m => m.Path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        Assert.Contains(popup.Matches, m => m.LineText == "// one more count");
        Assert.Equal("4 matches in 2 files", popup.Status);

        popup.MatchCase = true;
        Ui.Search(popup, "Count");
        Assert.Equal(["    void Count() { }"], popup.Matches.Select(m => m.LineText));
        popup.MatchCase = false;
        popup.Regex = true;
        Ui.Search(popup, @"c\w+t\(");
        Assert.Single(popup.Matches);
        Ui.Search(popup, "count(");
        Assert.Empty(popup.Matches);
        string? why = FileSearch.Problem(popup.Query);
        Assert.True(why is { Length: > 0 }, "A regex that does not read is not said to be wrong");
        Assert.Equal(why, popup.Status);
    }

    private void Choosing_a_match_goes_to_it_and_replace_all_changes_open_and_closed_files(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        Assert.Equal(3, popup.Matches.Count);

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => File.ReadAllText(Path.Combine(folder, "Alpha.cs")).Contains("int total;", StringComparison.Ordinal), "Alpha.cs to be written");
        OpenDocument beta = window.EditorArea.Active!;
        Assert.Contains("void total()", beta.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("// the count of things", File.ReadAllText(Path.Combine(folder, "Beta.cs")), StringComparison.Ordinal);
        Assert.True(beta.IsModified);
        Ui.Press(window, "ESCAPE");
        window.EditorArea.CodeEditor.TryExecute(Passenger.Editor.EditorActions.Undo);
        Assert.Contains("// the count of things", beta.Text.Snapshot.ToString(), StringComparison.Ordinal);

        popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "int total");
        Assert.Single(popup.Matches);
        Ui.Press(window, "ENTER");
        Assert.Equal("Alpha.cs", window.EditorArea.Active?.Name);
        Selection chosen = window.EditorArea.CodeEditor.Selections.Primary;
        Assert.Equal("int total", window.EditorArea.CodeEditor.Document.Snapshot.GetText(chosen.Start, chosen.Length));
    }

    /// <summary>#3585: Tab takes the keys from the search to the replacement, so what is typed next is what replaces, and on to
    /// Replace All; Enter there and in the replacement asks and replaces, where it opened the first match; an empty
    /// replacement is asked about as the delete it is.</summary>
    private void By_the_keys_tab_goes_from_the_search_to_the_replacement_and_on_to_replace_all_and_enter_in_either_replaces(SharedScope scope)
    {
        string alpha = Path.Combine(folder, "Alpha.cs");
        MainWindow window = OpenOrSwitch(scope);
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        popup.MatchCase = true;
        Ui.Settle();
        Ui.Search(popup, "count");
        Words counted = FilesReplaced.Said(popup.Matches);
        Ui.Press(window, "TAB");
        window.KeyTextInput("total");
        Assert.True(popup.Text == "count" && popup.Replacement == "total", $"After Tab from the search, 'total' typed left '{popup.Text}' searched for and '{popup.Replacement}' to replace it with");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(alpha).Contains("int total;", StringComparison.Ordinal), "Alpha.cs to be written by Enter in the replacement");
        Assert.True(window.Popup == popup, "Enter in the replacement closed Replace in Files, as going to a match does");

        Ui.Search(popup, "total");
        Words totals = FilesReplaced.Said(popup.Matches);
        popup.Replacement = string.Empty;
        popup.TakeKeys();
        Ui.Press(window, "TAB");
        Ui.Press(window, "TAB");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(alpha).Contains("int ;", StringComparison.Ordinal), "Alpha.cs to be written by Enter on Replace All");
        Assert.True(asked.SequenceEqual([WindowWords.ReplaceAsked(counted, "total").Shown, WindowWords.DeleteMatchesAsked(totals).Shown]),
            $"The two replaces asked [{string.Join(" | ", asked)}], where one with nothing to put in is asked about as a delete");
    }

    /// <summary>Whether a preview of Gamma.cs draws the guide down its class's lines with Indentation guides by level in
    /// Settings, and with them off; left by level, as they are at first.</summary>
    private static (bool Levels, bool Off) GuidesFollowSettings(MainWindow window, CodeEditor preview)
    {
        window.ApplySettings(window.Settings with { IndentGuides = GuideStyle.Levels });
        Ui.Settle();
        bool levels = preview.GuideDepthAt(2, 0) is not null;
        window.ApplySettings(window.Settings with { IndentGuides = GuideStyle.Off });
        Ui.Settle();
        bool off = preview.GuideDepthAt(2, 0) is not null;
        window.ApplySettings(window.Settings with { IndentGuides = GuideStyle.Levels });
        Ui.Settle();
        return (levels, off);
    }

    /// <summary>A line with three matches is one row, each of them bold, the count still counting matches; the keys move
    /// row by row, the preview marking every match on the row's line, Enter going to its first; Replace All replaces each;
    /// and kept in the Find window, the line is one row there too, where it was a row for each match.</summary>
    private void A_line_with_three_matches_is_one_row_with_each_bold_and_replace_all_still_replaces_each(SharedScope scope)
    {
        string gamma = Path.Combine(folder, "Gamma.cs");
        File.WriteAllText(gamma, "class Gamma\n{\n    int tally = tally + tally;\n    int other = tally;\n}\n");
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        Ui.Search(popup, "tally");
        Ui.Settle();
        Assert.Equal("4 matches in 1 file", popup.Status);
        Assert.True(popup.Lines.Select(l => (l.Line, l.Matches.Count)).SequenceEqual([(2, 3), (3, 1)]),
            $"The two lines with matches were listed as [{string.Join(", ", popup.Lines.Select(l => $"line {l.Line + 1}: {l.Matches.Count}"))}], where a line is a row however many matches it holds");
        ListBox rows = popup.GetVisualDescendants().OfType<ListBox>().Single(l => l.ItemsSource is IEnumerable<SearchLine>);
        Assert.Equal(2, rows.ItemCount);
        TextBlock first = Ui.Row(rows, popup.Lines[0]).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is { Count: > 0 });
        string[] bold = [.. first.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Where(r => r.FontWeight == FontWeight.Bold).Select(r => r.Text ?? string.Empty)];
        Assert.True(first.Inlines!.Text == "int tally = tally + tally;" && bold.SequenceEqual(["tally", "tally", "tally"]),
            $"The row of three matches reads '{first.Inlines!.Text}' with [{string.Join(", ", bold)}] bold, where each match is");
        CodeEditor preview = popup.GetVisualDescendants().OfType<CodeEditor>().Single();
        Assert.True(Marked(preview).SequenceEqual([(2, 8), (2, 16), (2, 24)]), $"The preview marks [{string.Join(", ", Marked(preview))}] for the row of three matches");

        Ui.Press(window, "DOWN");
        Assert.True(rows.SelectedIndex == 1 && Marked(preview).SequenceEqual([(3, 16)]),
            $"Down left row {rows.SelectedIndex} chosen and the preview marking [{string.Join(", ", Marked(preview))}], where the next line's one match is");

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement");
        Assert.Equal("class Gamma\n{\n    int total = total + total;\n    int other = total;\n}\n", File.ReadAllText(gamma));
        Assert.Equal("Replaced 4 matches in 1 file", window.Status);
        Ui.Press(window, "ESCAPE");

        popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "total");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.Equal("Gamma.cs", window.EditorArea.Active?.Name);
        Selection chosen = window.EditorArea.CodeEditor.Selections.Primary;
        TextPosition start = window.EditorArea.CodeEditor.Document.Snapshot.GetPosition(chosen.Start);
        Assert.True(start == new TextPosition(2, 8) && chosen.Length == "total".Length,
            $"Enter on the row of three matches chose {chosen.Length} characters from {start}, where its first match is");

        // #2863: kept in the Find window, the line is one row there too, each match bold, its file counting the matches.
        popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "total");
        Ui.Settle();
        Ui.Press(window, Ui.Command("ENTER"));
        Passenger.App.ToolWindows.FindView find = window.Find;
        Ui.Landed(() => find.Rows.Any(r => r.Usage is not null), "the matches' rows in the Find window");
        Passenger.App.ToolWindows.FindRow[] kept = [.. find.Rows.Where(r => r.Usage is not null)];
        TextBlock code = Ui.Row(find.GetVisualDescendants().OfType<TreeList>().Single(), kept[0]).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is { Count: > 0 });
        string[] marked = [.. code.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Where(r => r.FontWeight == FontWeight.Bold).Select(r => r.Text ?? string.Empty)];
        Assert.True(kept.Length == 2 && code.Inlines!.Text == "int total = total + total;" && marked.SequenceEqual(["total", "total", "total"])
            && find.Rows.Any(r => r.Label == "Gamma.cs" && r.Detail == "4 matches") && find.Preview.Highlights.Count == 3,
            $"The Find window lists {kept.Length} rows for Gamma.cs's two lines, the first reading '{code.Inlines!.Text}' with [{string.Join(", ", marked)}] bold, its file counting "
            + $"'{find.Rows.FirstOrDefault(r => r.Label == "Gamma.cs")?.Detail}' and its preview marking {find.Preview.Highlights.Count}, where a line is a row with each of its matches bold as in the popup");
        // #3156: each preview draws the guides Settings asks for, none once it turns them off.
        Passenger.App.Settings.AppSettings defaults = window.Settings;
        try
        {
            (bool Levels, bool Off) guided = GuidesFollowSettings(window, find.Preview);
            Assert.True(guided is (true, false), $"With Indentation guides by level then off in Settings, the Find window's preview {GuidesDrawn(guided)}: a preview draws the guides Settings asks for");
            guided = (PopupGuided(GuideStyle.Levels), PopupGuided(GuideStyle.Off));
            Assert.True(guided is (true, false), $"Opened with Indentation guides by level then off in Settings, Find in Files' preview {GuidesDrawn(guided)}: a preview draws the guides Settings asks for");
        }
        finally
        {
            window.ApplySettings(defaults);
        }

        bool PopupGuided(GuideStyle style)
        {
            window.ApplySettings(window.Settings with { IndentGuides = style });
            FindInFilesPopup opened = window.ShowFindInFiles(replace: false)!;
            Ui.Search(opened, "total");
            Ui.Settle();
            bool drawn = opened.Preview.GuideDepthAt(2, 0) is not null;
            Ui.Press(window, "ESCAPE");
            return drawn;
        }

        static string GuidesDrawn((bool Levels, bool Off) guides) => $"{(guides.Levels ? "drew a" : "drew no")} guide down the class's lines by level and {(guides.Off ? "one" : "none")} off";

        static IEnumerable<(int Line, int Column)> Marked(CodeEditor preview) =>
            preview.Highlights.Select(h => preview.Document.Snapshot.GetPosition(h.Start)).Select(p => (p.Line, p.Column));
    }

    private void Replace_all_with_a_character_a_closed_8_bit_file_cannot_hold_writes_it_as_UTF_8_not_a_question_mark(SharedScope scope)
    {
        string path = Path.Combine(folder, "Gamma.cs");
        File.WriteAllBytes(path, System.Text.Encoding.Latin1.GetBytes("// Prix: 5 francs, déjà payés\nclass Gamma { }\n"));
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        Ui.Search(popup, "francs");
        Assert.Single(popup.Matches);

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "→";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement");
        byte[] saved = File.ReadAllBytes(path);
        Assert.False(Array.IndexOf(saved, (byte)'?') >= 0, "The → Windows-1252 cannot hold was written as a question mark");
        Assert.Equal("// Prix: 5 →, déjà payés\nclass Gamma { }\n", new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(saved));
        Assert.Equal("Replaced 1 match in 1 file; Gamma.cs was saved as UTF-8: windows-1252 cannot hold '→'", window.Status);
    }

    /// <summary>1,100 matches, ten to a file: the list stops at 1,000, which the Find window keeps saying with its "+", so ten
    /// files' matches are past it, for the popup's Replace All and an agent's code_edit alike.</summary>
    private void Replace_all_past_the_lists_thousand_matches_replaces_every_match_in_the_scope_and_says_how_many(SharedScope scope)
    {
        TestFolders.WriteAll(folder, Enumerable.Range(0, 110).Select(file =>
            ($"Tally{file:000}.txt", string.Concat(Enumerable.Range(0, 10).Select(i => $"tally {i} of {file}\n")))));
        MainWindow window = OpenOrSwitch(scope);
        Ui.WaitFor(() => window.FileIndex.Count >= 112 && !window.FileIndex.IsWalking, "the folder's files indexed");
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        Ui.Search(popup, "tally");
        Assert.Equal(FileSearch.MostMatches, popup.Matches.Count);

        // #2863: kept in the Find window, the search's count keeps the "+" of one that stopped at its most.
        string most = $"{Numbers.Said(FileSearch.MostMatches)}+ matches";
        Assert.Equal($"{most} in 100 files", popup.Status);
        Ui.Click(popup.FindWindow);
        Passenger.App.ToolWindows.FindView find = window.Find;
        Ui.Landed(() => find.Rows.Any(r => r.Usage is not null), "the matches' rows in the Find window");
        Assert.True(find.Without?.Shown == $"{most} in 100 files" && find.Rows.Any(r => r.Depth == 0 && r.Detail == most) && window.Status == $"Occurrences of 'tally' kept in the Find window: {most}",
            $"The Find window says '{find.Without?.Shown}' above its matches, its top group '{find.Rows.FirstOrDefault()?.Detail}', and the status bar '{window.Status}', where each keeps the popup's '{most}'");
        popup = window.ShowFindInFiles(replace: true)!;
        Ui.Search(popup, "tally");

        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        popup.Replacement = "sum";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
        string[] left = [.. Directory.GetFiles(folder, "Tally*.txt").Where(f => File.ReadAllText(f).Contains("tally", StringComparison.Ordinal)).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        Assert.True(left.Length == 0, $"Replace All left the matches past the list's 1,000 in {string.Join(", ", left)}");
        string every = $"{Numbers.Said(1100)} matches in 110 files";
        Assert.Equal($"Replaced {every}", window.Status);
        Assert.StartsWith($"Replace {every} with 'sum'?", Assert.Single(asked), StringComparison.Ordinal);

        Task<string> replacing = new Passenger.App.Mcp.PassengerTools(window).ReplaceInFiles("sum", "tally", mask: "*.txt");
        Assert.StartsWith($"Replaced {every}: ", Ui.Await(replacing, "code_edit' answer"), StringComparison.Ordinal);
        Assert.DoesNotContain(Directory.GetFiles(folder, "Tally*.txt"), f => File.ReadAllText(f).Contains("sum", StringComparison.Ordinal));
    }

    /// <summary>Replace All past the list's 1,000 matches finds every match as background work, which the status bar's Stop ends: held,
    /// the status says it is finding them and Stop is offered; stopped, nothing is asked or replaced and the window is
    /// free, a Replace All asked again replacing every match.</summary>
    private void Replace_all_past_the_lists_thousand_matches_is_stopped_by_Stop_while_it_finds_them_replacing_nothing(SharedScope scope)
    {
        TestFolders.WriteAll(folder, Enumerable.Range(0, 110).Select(file =>
            ($"Tally{file:000}.txt", string.Concat(Enumerable.Range(0, 10).Select(i => $"tally {i} of {file}\n")))));
        MainWindow window = OpenOrSwitch(scope);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Ui.WaitFor(() => window.FileIndex.Count >= 112 && !window.FileIndex.IsWalking, "the folder's files indexed");
            FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
            Ui.Search(popup, "tally");
            Assert.Equal(FileSearch.MostMatches, popup.Matches.Count);
            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };

            Task held = window.HoldNextFindEvery(release.Task);
            popup.Replacement = "sum";
            popup.RequestReplace();
            Ui.PumpUntil(() => held.IsCompleted, "Replace All's find of every match to be held");
            Assert.Equal("Finding every match to replace…", window.Status);
            Assert.True(window.Actions.WhyNot(AppActions.StopWork, window.Actions.Context())?.Shown is null, "Stop Background Work is not offered while Replace All finds every match");
            Assert.True(window.Perform(AppActions.StopWork), $"Stop Background Work did not run: {window.Status}");
            Ui.WaitFor(() => window.Status == "Stopped finding every match to replace: nothing was replaced",
                () => $"Replace All's find to end once stopped; the status says '{window.Status}'");
            Assert.True(asked.Count == 0, $"Replace All stopped while it found every match asked '{string.Join("; ", asked)}'");
            string[] changed = [.. Directory.GetFiles(folder, "Tally*.txt").Where(f => !File.ReadAllText(f).StartsWith("tally 0 of", StringComparison.Ordinal)).Select(Path.GetFileName)!];
            Assert.True(changed.Length == 0, $"Replace All stopped while it found every match replaced in {string.Join(", ", changed)}");
            Assert.True(window.Actions.WhyNot(AppActions.StopWork, window.Actions.Context())?.Shown is not null, "Replace All's find, stopped, left work under way to stop");

            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"Replace All asked again; the status says '{window.Status}'");
            Assert.Equal($"Replaced {Numbers.Said(1100)} matches in 110 files", window.Status);
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private void A_UTF_16_file_is_found_and_replaced_in_as_the_editor_reads_it_and_a_binary_file_is_still_passed_over(SharedScope scope)
    {
        string little = Path.Combine(folder, "Wide.cs");
        string big = Path.Combine(folder, "WideBig.cs");
        File.WriteAllText(little, "class Wide\n{\n    int count;\n}\n", System.Text.Encoding.Unicode);
        File.WriteAllText(big, "// a count kept big-endian\n", System.Text.Encoding.BigEndianUnicode);
        File.WriteAllBytes(Path.Combine(folder, "Blob.bin"), [.. System.Text.Encoding.ASCII.GetBytes("count"), 0, 1, 2]);
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        Assert.True(popup.Matches.Any(m => m.Name == "Wide.cs" && m.Line == 2 && m.Column == 8 && m.LineText == "    int count;"),
            $"Find in Files passed over a UTF-16 file the editor opens, or placed its match wrong: {string.Join("; ", popup.Matches.Select(m => $"{m.Name}:{m.Line + 1}:{m.Column + 1} {m.LineText}"))}");
        Assert.Contains(popup.Matches, m => m.Name == "WideBig.cs" && m.LineText == "// a count kept big-endian");
        Assert.DoesNotContain(popup.Matches, m => m.Name == "Blob.bin");

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement");
        Assert.Equal("Replaced 5 matches in 4 files", window.Status);
        byte[] saved = File.ReadAllBytes(little);
        Assert.True(saved.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]), "Replace in Files wrote a UTF-16 file without its byte-order mark");
        Assert.Equal("class Wide\n{\n    int total;\n}\n", System.Text.Encoding.Unicode.GetString(saved, 2, saved.Length - 2));
        Assert.Equal("// a total kept big-endian\n", File.ReadAllText(big, System.Text.Encoding.BigEndianUnicode));
    }

    private void Replace_all_across_a_read_only_file_replaces_in_the_rest_and_says_which_file_it_left_and_why(SharedScope scope)
    {
        // As Perforce or TFVC leave a file not checked out; first by name, so the files after it show the replace went on.
        string locked = Path.Combine(folder, "Aardvark.cs");
        File.WriteAllText(locked, "class Aardvark { int count; }\n");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        Assert.Equal(4, popup.Matches.Count);

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.Contains("Replaced", StringComparison.Ordinal) == true || window.Status?.StartsWith("Nothing", StringComparison.Ordinal) == true, "the replacement");
        Assert.Equal("Replaced 3 matches in 2 files; not replaced: Aardvark.cs (read-only)", window.Status);
        Assert.Equal("class Aardvark { int count; }\n", File.ReadAllText(locked));
        Assert.True(new FileInfo(locked).IsReadOnly, "Replace in Files made the read-only file writable");
        Assert.Equal("class Alpha\n{\n    int total;\n}\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
        Assert.Contains("void total()", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);

        Task<string> replacing = new Passenger.App.Mcp.PassengerTools(window).ReplaceInFiles("count|total", "sum", wholeWords: true, regex: true);
        Assert.Contains(Ui.Await(replacing, "code_edit' answer"), new[] { "Alpha.cs, Beta.cs", "Beta.cs, Alpha.cs" }.Select(files => $"Replaced 3 matches in 2 files: {files}; not replaced: Aardvark.cs (read-only)"));
        Assert.Equal("class Alpha\n{\n    int sum;\n}\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
        Assert.Contains("void sum()", File.ReadAllText(Path.Combine(folder, "Beta.cs")), StringComparison.Ordinal);
        Assert.Equal("class Aardvark { int count; }\n", File.ReadAllText(locked));
    }

    /// <summary>Replace All across an open file and closed ones is one command: one Undo, asked once, takes every file back,
    /// on disk and in the editor, and one Redo makes it again; Local History keeps what it wrote as one change set named
    /// for it, not a change of each file's own.</summary>
    private void Replace_all_across_open_and_closed_files_is_one_undo_and_one_change_set_named_for_it(SharedScope scope)
    {
        const string Named = "Replace 'count' with 'total'";
        string alpha = Path.Combine(folder, "Alpha.cs");
        string gamma = Path.Combine(folder, "Gamma.cs");
        File.WriteAllText(gamma, "class Gamma { int count; }\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        OpenDocument beta = window.EditorArea.Active!;
        string before = beta.Text.Snapshot.ToString();
        int asked = 0;
        window.Confirm = (_, _, _) =>
        {
            asked++;
            return Task.FromResult(true);
        };
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
        Assert.Equal("Replaced 4 matches in 3 files", window.Status);
        Assert.Equal("class Alpha\n{\n    int total;\n}\n", File.ReadAllText(alpha));
        Assert.Equal("class Gamma { int total; }\n", File.ReadAllText(gamma));
        Assert.Equal(before.Replace("count", "total", StringComparison.Ordinal).Replace("Count", "total", StringComparison.Ordinal), beta.Text.Snapshot.ToString());
        Ui.Press(window, "ESCAPE");

        Assert.True(window.Perform(AppActions.ShowProjectHistory), "Show Project History did not run");
        Passenger.App.History.HistoryTab history = window.LocalHistoryWindow.Shown!;
        Ui.Landed(() => history.Rows.Any(r => r.Title.English == Named), "the replace's change set in Local History");
        Assert.True(history.Rows.Count(r => r.Title.English == Named) == 1 && !history.Rows.Any(r => r.Title.English is "Modify Alpha.cs" or "Modify Gamma.cs"),
            $"Local History lists the replace's files as [{string.Join(", ", history.Rows.Select(r => r.Title))}], not one change set named for it");

        window.EditorArea.CodeEditor.Focus();
        asked = 0;
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(alpha).Contains("int count;", StringComparison.Ordinal) && beta.Text.Snapshot.ToString() == before,
            () => $"one Undo to take the replace back in Alpha.cs and Beta.cs; Beta.cs reads '{beta.Text.Snapshot}', and the status says '{window.Status}'");
        Assert.Equal(1, asked);
        Assert.Equal("class Alpha\n{\n    int count;\n}\n", File.ReadAllText(alpha));
        Assert.Equal("class Gamma { int count; }\n", File.ReadAllText(gamma));

        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => File.ReadAllText(alpha).Contains("int total;", StringComparison.Ordinal) && beta.Text.Snapshot.ToString() != before,
            () => $"one Redo to make the replace again in Alpha.cs and Beta.cs; the status says '{window.Status}'");
        Assert.Equal(2, asked);
        Assert.Equal("class Gamma { int total; }\n", File.ReadAllText(gamma));
        Assert.Contains("void total()", beta.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    /// <summary>#2864: after Replace in Files, Undo in an editor whose file had no match, its own typing older than the
    /// replace, asks once and takes every file back, its typing kept, and Redo there makes the replace again, where both did
    /// nothing and said nothing. Once a file of the replace changed on disk, Undo there says why it cannot take the replace
    /// back, and the next Undo there takes the file's own typing.</summary>
    private void Undo_in_an_editor_whose_file_had_no_match_takes_the_replace_back_asked_and_one_it_cannot_take_back_is_said_then_passed_over(SharedScope scope)
    {
        const string Named = "Replace 'count' with 'total'";
        string alpha = Path.Combine(folder, "Alpha.cs");
        string beta = Path.Combine(folder, "Beta.cs");
        string betaBefore = File.ReadAllText(beta);
        string notes = TestFolders.Write(folder, "Notes.txt", "nothing to find here\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(notes);
        Ui.Settle();
        OpenDocument open = window.EditorArea.Active!;
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("typed ");
        string typed = open.Text.Snapshot.ToString();
        int asked = 0;
        window.Confirm = (_, _, _) =>
        {
            asked++;
            return Task.FromResult(true);
        };
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
        Assert.Equal("Replaced 3 matches in 2 files", window.Status);
        Ui.Press(window, "ESCAPE");
        Assert.Equal(PathNames.Canonical(notes), window.EditorArea.Active?.Path);

        asked = 0;
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => window.Status == $"Undone: {Named}", () => $"Undo in Notes.txt to take the replace back; the status says '{window.Status}'");
        Assert.True(asked == 1 && File.ReadAllText(beta) == betaBefore && open.Text.Snapshot.ToString() == typed,
            $"Undo in Notes.txt asked {asked} times, left Beta.cs reading '{File.ReadAllText(beta)}' and Notes.txt '{open.Text.Snapshot}', where it asks once, puts the replace back and keeps the typing");
        Assert.Equal("class Alpha\n{\n    int count;\n}\n", File.ReadAllText(alpha));

        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => window.Status == $"Redone: {Named}", () => $"Redo in Notes.txt to make the replace again; the status says '{window.Status}'");
        Assert.True(asked == 2 && File.ReadAllText(alpha) == "class Alpha\n{\n    int total;\n}\n", $"Redo in Notes.txt asked {asked} times in all and left Alpha.cs reading '{File.ReadAllText(alpha)}'");

        File.AppendAllText(alpha, "// changed elsewhere\n");
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => window.Status?.StartsWith("Cannot undo", StringComparison.Ordinal) == true, () => $"Undo to be refused; the status says '{window.Status}'");
        Assert.Equal($"Cannot undo {Named}: Alpha.cs has been changed since", window.Status);
        Assert.Equal(typed, open.Text.Snapshot.ToString());
        Ui.Run(window, EditorActions.Undo);
        Assert.True(open.Text.Snapshot.ToString() == "nothing to find here\n" && asked == 2,
            $"Undo in Notes.txt once the replace was refused left it reading '{open.Text.Snapshot}' and asked {asked} times in all, where it takes the typing back unasked");
    }

    /// <summary>Declining the question Undo asks in an editor whose file Replace in Files left takes back that file's own
    /// typing, older than the replace, in the same press, the replace staying; the next Undo there asks nothing, and Redo
    /// makes the typing again unasked. Where declining left the question to come again, the typing was out of reach.</summary>
    private void Declining_undos_question_in_an_editor_whose_file_had_no_match_takes_its_own_typing_back_and_asks_no_more_there(SharedScope scope)
    {
        string alpha = Path.Combine(folder, "Alpha.cs");
        const string Had = "nothing to find here\n";
        string notes = TestFolders.Write(folder, "Notes.txt", Had);
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(notes);
        Ui.Settle();
        OpenDocument open = window.EditorArea.Active!;
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("typed ");
        string typed = open.Text.Snapshot.ToString();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Words = true;
        Ui.Search(popup, "count");
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
        Ui.Press(window, "ESCAPE");

        int asked = 0;
        window.Confirm = (_, _, _) =>
        {
            asked++;
            return Task.FromResult(false);
        };
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => open.Text.Snapshot.ToString() == Had, () => $"Undo, its question declined, to take Notes.txt's typing back; it reads '{open.Text.Snapshot}' after {asked} questions");
        Assert.True(asked == 1 && File.ReadAllText(alpha).Contains("int total;", StringComparison.Ordinal),
            $"Undo in Notes.txt asked {asked} times and left Alpha.cs reading '{File.ReadAllText(alpha)}', where it asks once and, declined, leaves the replace");

        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, EditorActions.Redo);
        Assert.True(asked == 1 && open.Text.Snapshot.ToString() == typed,
            $"Undo and Redo in Notes.txt once its question was declined asked {asked} times in all and left it reading '{open.Text.Snapshot}', where neither asks again and Redo makes the typing again");
    }

    /// <summary>An agent's code_edit is the same one command, its open file saved: one Undo in the window takes every
    /// file back.</summary>
    private void An_agents_replace_in_files_is_one_undo_across_the_files_it_changed(SharedScope scope)
    {
        string alpha = Path.Combine(folder, "Alpha.cs");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        OpenDocument beta = window.EditorArea.Active!;
        string before = beta.Text.Snapshot.ToString();
        window.Confirm = (_, _, _) => Task.FromResult(true);

        Task<string> replacing = new Passenger.App.Mcp.PassengerTools(window).ReplaceInFiles("count", "total", wholeWords: true);
        Assert.Contains(Ui.Await(replacing, "code_edit' answer"), new[] { "Alpha.cs, Beta.cs", "Beta.cs, Alpha.cs" }.Select(files => $"Replaced 3 matches in 2 files: {files}"));
        Assert.Contains("void total()", File.ReadAllText(Path.Combine(folder, "Beta.cs")), StringComparison.Ordinal);

        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(alpha).Contains("int count;", StringComparison.Ordinal) && beta.Text.Snapshot.ToString() == before,
            () => $"one Undo to take the agent's replace back in Alpha.cs and Beta.cs; Beta.cs reads '{beta.Text.Snapshot}', and the status says '{window.Status}'");
        Assert.Equal("class Alpha\n{\n    int count;\n}\n", File.ReadAllText(alpha));
    }

    /// <summary>Replace in Files reads no closed file on the window's thread, and makes its writes and the texts its Undo
    /// keeps off it: a replace across three closed files of 2 MB each costs that thread no more than one across three
    /// small ones, where a read of one of them there costs at least its bytes.</summary>
    private void A_replace_across_large_closed_files_costs_the_window_thread_what_one_across_small_ones_does(SharedScope scope)
    {
        const int Large = 2 * 1024 * 1024;
        string smalls = Path.Combine(folder, "small");
        string larges = Path.Combine(folder, "large");
        Directory.CreateDirectory(smalls);
        Directory.CreateDirectory(larges);
        const string Filler = "// a line of filler, with nothing in it to replace\n";
        string filler = string.Concat(Enumerable.Repeat(Filler, Large / Filler.Length + 1));
        for (int i = 0; i < 3; i++)
        {
            File.WriteAllText(Path.Combine(smalls, $"Small{i}.txt"), "int count;\n");
            File.WriteAllText(Path.Combine(larges, $"Large{i}.txt"), "int count;\n" + filler);
        }
        MainWindow window = OpenOrSwitch(scope);
        long few = Costs(smalls);
        long many = Costs(larges);
        Assert.True(many < few + Large,
            $"A replace across three closed files of 2 MB allocated {many / 1024} KB on the window's thread, across three small ones {few / 1024} KB: the files are read or their texts made there, stalling the window as the files grow");
        Assert.StartsWith("int count;\n", File.ReadAllText(Path.Combine(larges, "Large0.txt")), StringComparison.Ordinal);

        // The least a replace in the folder's files allocated on the window's thread, over rounds there and back.
        long Costs(string directory)
        {
            long least = long.MaxValue;
            for (int round = 0; round < 4; round++)
            {
                (string from, string to) = round % 2 == 0 ? ("count", "total") : ("total", "count");
                SearchQuery query = new(from, WholeWords: true);
                FilesFound found = Ui.Await(window.FindInFilesAsync(query, new SearchScope(SearchScopeKind.Directory, null, directory, true, null, null), CancellationToken.None),
                    $"the search for {from} in {Path.GetFileName(directory)}");
                Assert.Equal(3, found.Matches.Count);
                long before = GC.GetAllocatedBytesForCurrentThread();
                FilesReplaced done = Ui.Await(window.ReplaceInFilesAsync(query, to, found), $"the replace of {from} with {to} in {Path.GetFileName(directory)}");
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.Empty(done.Refused);
            }
            return least;
        }
    }

    /// <summary>Undo of a replace across closed files is refused, naming the file, when one changed while its question was
    /// open, every file left as it was; once that file is as the replace left it again, Undo takes the replace back.</summary>
    private void Undo_of_a_replace_is_refused_naming_a_closed_file_changed_while_its_question_was_open(SharedScope scope)
    {
        string alpha = Path.Combine(folder, "Alpha.cs");
        string beta = Path.Combine(folder, "Beta.cs");
        string alphaBefore = File.ReadAllText(alpha);
        string betaBefore = File.ReadAllText(beta);
        MainWindow window = OpenOrSwitch(scope);
        SearchQuery query = new("count", WholeWords: true);
        FilesFound found = Ui.Await(window.FindInFilesAsync(query, new SearchScope(SearchScopeKind.Directory, null, folder, true, null, null), CancellationToken.None), "the search");
        Assert.Empty(Ui.Await(window.ReplaceInFilesAsync(query, "total", found), "the replace").Refused);
        string name = FilesReplaced.Title(query, "total").English;
        string alphaReplaced = File.ReadAllText(alpha);
        string betaReplaced = File.ReadAllText(beta);
        Assert.NotEqual(betaBefore, betaReplaced);
        window.Confirm = (_, _, _) =>
        {
            File.AppendAllText(beta, "// written while Undo asked\n");
            return Task.FromResult(true);
        };
        string row = PathNames.Canonical(alpha);
        window.ExplorerView.Reveal(row);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == row));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => window.Status?.StartsWith("Cannot undo", StringComparison.Ordinal) == true, () => $"Undo to be refused; the status says '{window.Status}'");
        Assert.Equal($"Cannot undo {name}: Beta.cs has been changed since", window.Status);
        Assert.Equal(alphaReplaced, File.ReadAllText(alpha));
        Assert.Equal(betaReplaced + "// written while Undo asked\n", File.ReadAllText(beta));

        File.WriteAllText(beta, betaReplaced);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => window.Status == $"Undone: {name}", () => $"Undo once Beta.cs is as the replace left it; the status says '{window.Status}'");
        Assert.Equal(alphaBefore, File.ReadAllText(alpha));
        Assert.Equal(betaBefore, File.ReadAllText(beta));
    }

    /// <summary>Undo of a replace across an open file and a closed one the disk then refuses (made read-only) takes back what
    /// it had done before the refusal: both files are as the replace left them, Undo still offered for the open file; once
    /// the closed file is writable again, Undo takes the whole replace back.</summary>
    private void Undo_of_a_replace_refused_by_its_closed_file_leaves_both_files_as_the_replace_left_them_with_undo_offered(SharedScope scope)
    {
        string alpha = Path.Combine(folder, "Alpha.cs");
        string beta = Path.Combine(folder, "Beta.cs");
        string alphaBefore = File.ReadAllText(alpha);
        string betaBefore = File.ReadAllText(beta);
        MainWindow window = OpenOrSwitch(scope);
        try
        {
            window.OpenFile(alpha);
            Ui.Settle();
            OpenDocument open = window.EditorArea.Active!;
            SearchQuery query = new("count", WholeWords: true);
            FilesFound found = Ui.Await(window.FindInFilesAsync(query, new SearchScope(SearchScopeKind.Directory, null, folder, true, null, null), CancellationToken.None), "the search");
            Assert.Empty(Ui.Await(window.ReplaceInFilesAsync(query, "total", found), "the replace").Refused);
            string name = FilesReplaced.Title(query, "total").English;
            string alphaReplaced = open.Text.Snapshot.ToString();
            string betaReplaced = File.ReadAllText(beta);
            Assert.True(alphaReplaced != alphaBefore && betaReplaced != betaBefore, "The replace changed only one of Alpha.cs and Beta.cs");
            File.SetAttributes(beta, FileAttributes.ReadOnly);
            window.Confirm = (_, _, _) => Task.FromResult(true);

            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => window.Status?.StartsWith("Cannot undo", StringComparison.Ordinal) == true, () => $"Undo to be refused; the status says '{window.Status}'");
            Assert.Equal($"Cannot undo {name}: Beta.cs could not be written: Beta.cs is read-only", window.Status);
            Assert.True(open.Text.Snapshot.ToString() == alphaReplaced,
                $"The Undo Beta.cs refused left Alpha.cs's replace taken back, Alpha.cs reading:\n{open.Text.Snapshot}");
            Assert.Equal(betaReplaced, File.ReadAllText(beta));
            Assert.True(window.EditorArea.Commands.ToUndo(open)?.Name.English == name, "The Undo Beta.cs refused left the replace where Undo no longer offers it");

            File.SetAttributes(beta, FileAttributes.Normal);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => window.Status == $"Undone: {name}", () => $"Undo once Beta.cs is writable; the status says '{window.Status}'");
            Assert.Equal(alphaBefore, open.Text.Snapshot.ToString());
            Assert.Equal(betaBefore, File.ReadAllText(beta));
        }
        finally
        {
            File.SetAttributes(beta, FileAttributes.Normal);
        }
    }

    private void A_regex_backtracking_without_end_in_a_file_is_said_to_stop_there_to_the_popup_and_an_agent_and_replace_all_leaves_that_file(SharedScope scope)
    {
        string runs = Path.Combine(folder, "Runs.txt");
        string text = "ab\n" + new string('a', 3000) + "\n";
        File.WriteAllText(runs, text);
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Regex = true;
        Ui.Search(popup, "(a+)+b|count");
        Assert.True(popup.Status == $"4 matches in 3 files: {Refusals.RegexStoppedIn("Runs.txt").Shown}", $"The popup says '{popup.Status}' of a regex that never ends in Runs.txt");
        Assert.Contains(popup.Matches, m => m is { Name: "Runs.txt", Line: 0, Column: 0, Length: 2 });

        Task<Passenger.App.Mcp.FindInFilesResult> asking = new Passenger.App.Mcp.PassengerTools(window).FindInFiles("(a+)+b|count", regex: true);
        Passenger.App.Mcp.FindInFilesResult answer = Ui.Await(asking, "code_find_text' answer");
        Assert.True(answer is { Count: 4, Stopped: ["Runs.txt"] }, $"code_find_text told an agent of {answer.Count} matches, stopped in {string.Join(", ", answer.Stopped ?? [])}");

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "x";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
        Assert.Equal($"Replaced 3 matches in 2 files; not replaced: Runs.txt ({Refusals.RegexStopped.Shown})", window.Status);
        Assert.True(File.ReadAllText(runs) == text, "Replace All replaced the match found in Runs.txt before its search stopped");
        Assert.Equal("class Alpha\n{\n    int x;\n}\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
    }

    /// <summary>A link in the folder to a file outside it (a cloned repository may carry one): Find in Files lists its match,
    /// but Replace All and an agent's code_edit leave the file outside as it was, saying why, and replace the rest.</summary>
    private void Replace_all_and_replace_in_files_leave_a_file_outside_the_folder_that_a_link_in_it_leads_to(SharedScope scope)
    {
        string outside = TestFolders.Create("outside-");
        try
        {
            string target = Path.Combine(PathNames.Canonical(outside), "profile.txt");
            const string kept = "count on me\n";
            File.WriteAllText(target, kept);
            TestFolders.Link(Path.Combine(folder, "notes.txt"), target);
            MainWindow window = OpenOrSwitch(scope);
            FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
            popup.Words = true;
            Ui.Search(popup, "count");
            Assert.True(popup.Matches.Any(m => PathNames.Same(m.Path, target)), $"Find in Files did not list the match in profile.txt, through notes.txt: {string.Join(", ", popup.Matches.Select(m => m.Path))}");

            window.Confirm = (_, _, _) => Task.FromResult(true);
            popup.Replacement = "total";
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement; the status says '{window.Status}'");
            Assert.Equal("Replaced 3 matches in 2 files; not replaced: profile.txt (outside the folder, where a link in it leads)", window.Status);
            Assert.True(File.ReadAllText(target) == kept, $"Replace All wrote profile.txt, outside the folder, through the link notes.txt: {File.ReadAllText(target)}");
            Assert.Equal("class Alpha\n{\n    int total;\n}\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));

            Task<string> replacing = new Passenger.App.Mcp.PassengerTools(window).ReplaceInFiles("count", "sum", wholeWords: true);
            string answer = Ui.Await(replacing, "code_edit' answer");
            Assert.True(answer.Contains("not replaced: ", StringComparison.Ordinal) && answer.Contains("profile.txt", StringComparison.Ordinal),
                $"code_edit did not say it left profile.txt, outside the folder through the link notes.txt: {answer}");
            Assert.True(File.ReadAllText(target) == kept, $"code_edit wrote profile.txt, outside the folder, through the link notes.txt: {File.ReadAllText(target)}");
        }
        finally
        {
            TestFolders.Delete(outside);
        }
    }

    /// <summary>Replace in Files of every word's edge (\b) with the whole text ($_) in a file of 12,000 characters would
    /// make it 144 million long: the file is named as left as it was, with how long its text would be.</summary>
    private void Replace_all_that_would_make_a_files_text_too_long_leaves_it_and_says_so(SharedScope scope)
    {
        string words = Path.Combine(folder, "Words.txt");
        string text = string.Concat(Enumerable.Repeat("a a a a a a a a a a\n", 600));
        File.WriteAllText(words, text);
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        try
        {
            popup.Regex = true;
            popup.FileMask = "*.txt";
            Ui.Search(popup, @"\b");
            window.Confirm = (_, _, _) => Task.FromResult(true);
            popup.Replacement = "$_";
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Nothing replaced", StringComparison.Ordinal) == true || window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true,
                () => $"the replacement; the status says '{window.Status}'");
            Assert.Equal("Nothing replaced; not replaced: Words.txt (the text replaced would be 144,012,000 characters long, more than 100,000,000)", window.Status);
            Assert.True(File.ReadAllText(words) == text, "Replace in Files wrote a file whose replaced text it said was too long");
        }
        finally
        {
            popup.FileMask = null;
        }
    }

    private void Replace_all_over_an_open_file_keeps_its_caret_folds_and_breakpoints(SharedScope scope)
    {
        const string Source = "class Gamma\n{\n    int Count()\n    {\n        int count = 0;\n        return count;\n    }\n\n"
            + "    void Other()\n    {\n        Log(count);\n    }\n\n    void Last() { }\n}\n";
        string path = Path.Combine(folder, "Gamma.cs");
        File.WriteAllText(path, Source);
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(path);
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument gamma = window.EditorArea.Active!;
        Ui.WaitFor(() => editor.FoldRegions.Count == 3, "the file's regions");
        // Other folded (Ctrl+M, S in its body), breakpoints in it and on Last, the caret on Last.
        editor.GoTo(new TextPosition(10, 8));
        editor.Focus();
        Ui.Press(window, "control M , control S");
        window.Debugger.Breakpoints.Toggle(gamma.Path, 10);
        window.Debugger.Breakpoints.Toggle(gamma.Path, 13);
        editor.GoTo(new TextPosition(13, 9));

        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.MatchCase = true;
        popup.Words = true;
        Ui.Search(popup, "count");
        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup.Replacement = "amount";
        popup.RequestReplace();
        Ui.WaitFor(() => gamma.Text.Snapshot.ToString().Contains("Log(amount);", StringComparison.Ordinal), "the open file's matches replaced");
        Ui.Press(window, "ESCAPE");
        Ui.Settle();

        string text = gamma.Text.Snapshot.ToString();
        Assert.Equal(new TextPosition(13, 9), editor.CaretPosition);
        Assert.Equal([10, 13], window.Debugger.Breakpoints.In(gamma.Path).Select(b => b.Line));
        FoldRegion folded = Assert.Single(editor.FoldRegions, r => r.Folded);
        Assert.Equal(text.IndexOf("void Other()", StringComparison.Ordinal) + "void Other()".Length, folded.Start);

        editor.Focus();
        editor.TryExecute(Passenger.Editor.EditorActions.Undo);
        Assert.Equal(Source, gamma.Text.Snapshot.ToString());
        Assert.Equal(new TextPosition(13, 9), editor.CaretPosition);
    }

    private void Replace_in_files_fills_a_regexs_groups_from_each_match_where_it_stands_and_words_take_an_alternation_whole(SharedScope scope)
    {
        string calls = Path.Combine(folder, "Calls.cs");
        File.WriteAllText(calls, "// catalog cat hotdog dog\nfoo(1); bar (2);\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        OpenDocument beta = window.EditorArea.Active!;
        window.Confirm = (_, _, _) => Task.FromResult(true);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Regex = true;
        Ui.Search(popup, @"(\w+)(?=\()");
        Assert.Equal(2, popup.Matches.Count);

        popup.Replacement = "$1_";
        popup.RequestReplace();
        Ui.WaitFor(() => File.ReadAllText(calls) != "// catalog cat hotdog dog\nfoo(1); bar (2);\n", "Calls.cs to be written");
        Assert.Equal("// catalog cat hotdog dog\nfoo_(1); bar (2);\n", File.ReadAllText(calls));
        Assert.Contains("    void Count_() { }", beta.Text.Snapshot.ToString(), StringComparison.Ordinal);

        popup.Words = true;
        Ui.Search(popup, "cat|dog");
        Assert.True(popup.Matches.Count == 2, $"cat|dog with Words found {popup.Matches.Count}: a word's part (catalog, hotdog) was taken for a whole word");
        popup.Replacement = "pet";
        popup.RequestReplace();
        Ui.WaitFor(() => File.ReadAllText(calls).StartsWith("// catalog pet", StringComparison.Ordinal), "Calls.cs to be written again");
        Assert.Equal("// catalog pet hotdog pet\nfoo_(1); bar (2);\n", File.ReadAllText(calls));
    }

    private void Replacing_every_lines_start_in_files_comments_each_line_and_leaves_each_files_end_alone(SharedScope scope)
    {
        string gamma = Path.Combine(folder, "Gamma.cs");
        File.WriteAllText(gamma, "class Gamma\r\n{\r\n\r\n}\r\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        OpenDocument beta = window.EditorArea.Active!;
        window.Confirm = (_, _, _) => Task.FromResult(true);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Regex = true;
        Ui.Search(popup, "^");
        // Every line's start, an empty line's too, but not the end after a file's last break.
        Assert.Equal((4, 5, 4), (popup.Matches.Count(m => m.Name == "Alpha.cs"), popup.Matches.Count(m => m.Name == "Beta.cs"), popup.Matches.Count(m => m.Name == "Gamma.cs")));

        popup.Replacement = "// ";
        popup.RequestReplace();
        Ui.WaitFor(() => File.ReadAllText(gamma).StartsWith("// ", StringComparison.Ordinal), "Gamma.cs to be written");
        Assert.Equal("// class Alpha\n// {\n//     int count;\n// }\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
        Assert.Equal("// class Gamma\r\n// {\r\n// \r\n// }\r\n", File.ReadAllText(gamma));
        Assert.Equal("// // the count of things\n// class Beta\n// {\n//     void Count() { }\n// }\n", beta.Text.Snapshot.ToString());
    }

    private void Recent_files_offers_the_files_behind_the_one_in_front_and_opens_one_where_it_was_left(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Alpha.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        // With no file behind the one in front it says so, and Nothing matches only once a query finds nothing.
        Ui.Run(window, AppActions.RecentFiles);
        SymbolPopup alone = Assert.IsType<SymbolPopup>(window.Popup);
        Ui.WaitFor(() => alone.IsSettled, "the recent files of one file");
        Assert.True(alone.Said == WindowWords.NoRecentFile("shown").Shown, $"Recent Files with no other file says \"{alone.Said}\" before anything is typed");
        window.KeyTextInput("zzz");
        Ui.WaitFor(() => alone.IsSettled && alone.Said == SharedWords.NothingMatches.Shown, () => $"Nothing matches for a query finding nothing, where it says \"{alone.Said}\"");
        Ui.Press(window, "ESCAPE");
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        Ui.Run(window, AppActions.RecentFiles);
        SymbolPopup popup = Assert.IsType<SymbolPopup>(window.Popup);
        Ui.WaitFor(() => popup.IsSettled, "the recent files");
        Assert.Equal(["Alpha.cs"], popup.Rows.Select(r => r.Name));
        Ui.Press(window, "ENTER");
        Assert.Equal("Alpha.cs", window.EditorArea.Active?.Name);
        Assert.Equal(new TextPosition(2, 4), window.EditorArea.CodeEditor.CaretPosition);
    }

    private void Bookmarks_toggle_move_with_their_lines_and_next_goes_round_the_files(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Alpha.cs"));
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 0));
        Ui.Run(window, AppActions.ToggleBookmark);
        OpenDocument alpha = window.EditorArea.Active!;
        Assert.Equal([2], alpha.Bookmarks);
        Assert.Equal([2], editor.Bookmarks);

        editor.ApplyEdits([new TextEdit(0, 0, "// top\n")]);
        Assert.Equal([3], alpha.Bookmarks);

        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        editor.GoTo(new TextPosition(3, 0));
        Ui.Run(window, AppActions.ToggleBookmark);
        Ui.Run(window, AppActions.NextBookmark);
        Assert.Equal(("Alpha.cs", 3), (window.EditorArea.Active!.Name, editor.CaretPosition.Line));
        Ui.Run(window, AppActions.PreviousBookmark);
        Assert.Equal(("Beta.cs", 3), (window.EditorArea.Active!.Name, editor.CaretPosition.Line));

        // The files go round in the alphabet's order whatever their capitals, each reached both ways.
        string lower = Path.Combine(Path.GetDirectoryName(alpha.Path)!, "aardvark.cs");
        window.Bookmarks.Toggle(lower, 0);
        foreach (int step in (int[])[1, -1])
        {
            List<string> met = [];
            for (Passenger.App.Navigation.Bookmark? at = window.Bookmarks.Next(lower, 0, step); met.Count < 3 && at is not null; at = window.Bookmarks.Next(at.Path, at.Line, step))
            {
                met.Add(at.Name);
            }
            Assert.Equal(step > 0 ? ["Alpha.cs", "Beta.cs", "aardvark.cs"] : ["Beta.cs", "Alpha.cs", "aardvark.cs"], met);
        }
        window.Bookmarks.Toggle(lower, 0);

        Assert.Equal(2, window.Bookmarks.All.Count);
        Ui.Run(window, AppActions.ToggleBookmark);
        Assert.Equal(["Alpha.cs"], window.Bookmarks.All.Select(b => b.Name));
        Assert.Empty(window.EditorArea.Active!.Bookmarks);

        Ui.Run(window, AppActions.ShowBookmarks);
        Avalonia.Controls.ListBox listed = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.DockHost)
            .OfType<Avalonia.Controls.ListBox>().First(l => l.Items.OfType<Passenger.App.Navigation.Bookmark>().Any());
        listed.SelectedIndex = 0;
        Ui.ChooseFromMenu(listed, "Remove Bookmark");
        Assert.Empty(window.Bookmarks.All);
        A_lines_breakpoint_and_bookmark_stay_with_its_code_wherever_the_line_is_broken_moved_or_commented(window);
    }

    /// <summary>A line broken anywhere in front of its code takes its marks down with the code, and back as that is undone; one
    /// broken in its code, moved, duplicated or commented keeps them (#4356).</summary>
    private void A_lines_breakpoint_and_bookmark_stay_with_its_code_wherever_the_line_is_broken_moved_or_commented(MainWindow window)
    {
        string path = PathNames.Canonical(Path.Combine(folder, "Broken.cs"));
        File.WriteAllText(path, "class Broken\n{\n    int above;\n    int value;\n    int below;\n}\n");
        window.OpenFile(path);
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        window.Bookmarks.Toggle(path, 3);
        window.Debugger.Breakpoints.Toggle(path, 3);
        string was = editor.Document.Snapshot.ToString();
        void Marked(int line, string why) => Assert.True(window.Bookmarks.LinesIn(path) is [int kept] && kept == line && window.Debugger.Breakpoints.In(path) is [{ } stop] && stop.Line == line,
            $"{why}: the bookmark is at {string.Join(", ", window.Bookmarks.LinesIn(path))} and the breakpoint at {string.Join(", ", window.Debugger.Breakpoints.In(path).Select(b => b.Line))}, not at {line} of\n{editor.Document.Snapshot}");
        foreach ((int column, string keys, int line) in ((int, string, int)[])
            [(6, Ui.Shortcut(EditorActions.MoveLineUp), 2), (6, Ui.Shortcut(EditorActions.MoveLineDown), 4), (6, Ui.Shortcut(EditorActions.Duplicate), 3),
                (6, Ui.Shortcut(EditorActions.ToggleLineComment), 3), (8, "ENTER", 3), (0, "ENTER", 4), (2, "ENTER", 4), (4, "ENTER", 4)])
        {
            editor.GoTo(new TextPosition(3, column));
            editor.Focus();
            Ui.Press(window, keys);
            Marked(line, $"{keys} at column {column}");
            Ui.Press(window, Ui.Command("Z"));
            Assert.Equal(was, editor.Document.Snapshot.ToString());
            Marked(3, $"{keys} at column {column}, undone");
        }
    }

    /// <summary>A file open with no folder stays open as a folder opens, and the session left lets go of all it carried in
    /// the file's text (its bookmark, breakpoint and places), so the text carries no more than it did before them.</summary>
    private void A_file_left_open_as_a_folder_opens_is_carried_by_nothing_of_the_session_left()
    {
        string other = TestFolders.Create("other-");
        try
        {
            MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false };
            window.Show();
            window.OpenFile(Path.Combine(folder, "Alpha.cs"));
            Ui.Settle();
            OpenDocument alpha = window.EditorArea.Active!;
            int bare = alpha.Text.Anchors;
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(2, 4));
            Ui.Run(window, AppActions.ToggleBookmark);
            window.Debugger.Breakpoints.Toggle(alpha.Path, 2);
            editor.ApplyEdits([new TextEdit(0, 0, "// top\n")]);
            Ui.Settle();
            Assert.Equal([3], alpha.Bookmarks);
            int carried = alpha.Text.Anchors;
            Assert.True(carried >= bare + 3, $"The file's text carries {carried} anchors with a bookmark, a breakpoint and an edit's place, {bare} without");

            window.OpenFolder(other);
            Ui.Settle();
            Assert.Same(alpha, window.EditorArea.Active);
            Assert.True(alpha.Text.Anchors == bare,
                $"With a folder open, the file left open carries {alpha.Text.Anchors} anchors, {bare} before the session left set any: its bookmark, breakpoint or places are still carried");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(other);
        }
    }

    /// <summary>A breakpoint is an anchor its file's text carries, so a key moves those below it without touching each: the
    /// least of twenty keys typed above 2,000 breakpoints allocates on the UI thread under 2 bytes for each more than above
    /// none, and a line broken above them takes each one down with its line.</summary>
    private void Keys_typed_above_two_thousand_breakpoints_carry_them_on_the_UI_thread_without_costing_each()
    {
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700, languageServer: false);
        try
        {
            long none = UiBytesPerKey(window, 0);
            long many = UiBytesPerKey(window, 2000);
            long each = (many - none) / 2000;
            TestContext.Current.TestOutputHelper?.WriteLine($"A key allocated at least {many:N0} bytes on the UI thread above 2,000 breakpoints, {none:N0} above none: {each} bytes a breakpoint.");
            Assert.True(each < 2,
                $"A key allocated at least {many / 1024:N0} KB on the UI thread above 2,000 breakpoints, {none / 1024:N0} KB above none: {each} bytes for each breakpoint, which the key carried one by one");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The least of twenty keys typed at the top of a file of 4,000 lines allocates on the UI thread, with as many
    /// breakpoints below on every other line, which Enter above then takes down a line each.</summary>
    private long UiBytesPerKey(MainWindow window, int breakpoints)
    {
        System.Text.StringBuilder text = new("class Long\n{\n    int typed = 1;\n");
        for (int i = 0; i < 4000; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    int field{i};\n");
        }
        string source = text.Append("}\n").ToString();
        string path = Path.Combine(folder, $"Long{breakpoints}.cs");
        File.WriteAllText(path, source);
        window.OpenFile(path);
        Ui.Settle();
        OpenDocument document = window.EditorArea.Active!;
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        for (int i = 0; i < breakpoints; i++)
        {
            window.Debugger.Breakpoints.Toggle(document.Path, 3 + (2 * i));
        }
        editor.Selections = SelectionSet.Single(source.IndexOf("= 1;", StringComparison.Ordinal) + 2);
        editor.Focus();
        Ui.Settle();
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput("1");
            Ui.Settle();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Ui.Press(window, "ENTER");
        Ui.Settle();
        IReadOnlyList<int> lines = [.. window.Debugger.Breakpoints.In(document.Path).Select(b => b.Line)];
        Assert.True(lines.SequenceEqual(Enumerable.Range(0, breakpoints).Select(i => 4 + (2 * i))),
            $"After Enter above them, the breakpoints were on lines {string.Join(", ", lines.Take(5))}, not each a line down from where it was set");
        Assert.True(editor.LineMarks.Select(m => m.Line).SequenceEqual(lines), "The gutter's breakpoints were not on the lines the breakpoints were carried to");
        window.EditorArea.CloseDeleted(document);
        Ui.Settle();
        return least;
    }

    /// <summary>The Explorer dims what Find in Files, Go to File and the watcher pass over, by one list: each of its
    /// names, and a packages folder NuGet restored into, in packages.config's layout or the global folder's; Git's
    /// store is not listed at all. A JavaScript monorepo's packages of source are searched, offered and shown as
    /// code.</summary>
    private void The_explorer_dims_what_find_in_files_and_go_to_file_pass_over_and_a_monorepos_packages_of_source_are_searched_and_shown_as_code(SharedScope scope)
    {
        string root = PathNames.Canonical(folder);
        string[] passed = [.. IgnoredFolders.Names.Where(name => name != ".git").Append("packages")];
        foreach (string name in passed)
        {
            TestFolders.Write(folder, $"{name}/needle.ts", "// needle\n");
        }
        TestFolders.Write(folder, "packages/Newtonsoft.Json.13.0.1/Newtonsoft.Json.13.0.1.nupkg", "");
        TestFolders.Write(folder, "packages/Newtonsoft.Json.13.0.1/needle.ts", "// needle\n");
        TestFolders.Write(folder, "tools/packages/newtonsoft.json/13.0.1/.nupkg.metadata", "{ }\n");
        TestFolders.Write(folder, "tools/packages/newtonsoft.json/13.0.1/needle.ts", "// needle\n");
        TestFolders.Write(folder, "web/packages/ui/package.json", "{ \"name\": \"ui\" }\n");
        TestFolders.Write(folder, "web/packages/ui/src/needle.ts", "// needle\n");
        TestGit.Run(folder, "init", "-q", "-b", "main");
        string source = Path.Combine("web", "packages", "ui", "src", "needle.ts");
        MainWindow window = OpenOrSwitch(scope);
        ExplorerTree tree = window.ExplorerView.Tree;
        Assert.DoesNotContain(tree.Rows, row => row.Name == ".git");
        foreach (string name in passed)
        {
            ExplorerNode row = tree.Rows.Single(r => r.Path == Path.Combine(root, name));
            Assert.True(row.IsDimmed, $"The Explorer shows {name} as the person's code, though Find in Files and Go to File pass over it");
        }
        ExplorerNode restored = tree.Reveal(Path.Combine(root, "tools", "packages", "newtonsoft.json", "13.0.1", "needle.ts"))!;
        Ui.Settle();
        Assert.True(restored.IsDimmed && tree.Rows.Single(r => r.Path == Path.Combine(root, "tools", "packages")).IsDimmed,
            "The Explorer shows a packages folder of the global folder's layout as code, though the walks pass over it");
        ExplorerNode code = tree.Reveal(Path.Combine(root, source))!;
        Ui.Settle();
        string[] dimmed = [.. tree.Rows.Where(r => r.IsDimmed && r.Path is { } path && (PathNames.IsUnder(path, Path.Combine(root, "web")) || path == Path.Combine(root, "web"))).Select(r => r.Name)];
        Assert.True(!code.IsDimmed && dimmed.Length == 0, $"The Explorer dims [{string.Join(", ", dimmed)}] of a monorepo's packages, which are its source");

        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "needle");
        string[] found = [.. popup.Matches.Select(m => Path.GetRelativePath(root, m.Path)).Distinct()];
        Assert.True(found.SequenceEqual([source]), $"Find in Files found needle in [{string.Join(", ", found)}], where the monorepo's packages alone are the person's code");
        Ui.Press(window, "ESCAPE");

        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput("needle");
        Ui.Settle();
        string[] offered = [.. Assert.IsType<GoToFilePopup>(window.Popup).Rows.Select(hit => Path.Combine(hit.Folder, hit.Name))];
        Assert.True(offered.SequenceEqual([source]), $"Go to File offers [{string.Join(", ", offered)}] for needle, where the monorepo's packages alone are the person's code");
        Ui.Press(window, "ESCAPE");

        TestFolders.Write(folder, "web/packages/ui/src/later.ts", "// later\n");
        Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("web", "packages", "ui", "src", "later.ts")), "the file made in the monorepo's packages in Go to File");
    }

    /// <summary>A directory chosen inside a folder the folder's search passes over (node_modules, bin) is searched all the
    /// same, from the Explorer's menu on its dimmed row or named in the popup, a package's own node_modules within it too
    /// (#3244), and Replace in Files changes its files alone.</summary>
    private void A_directory_scope_inside_node_modules_or_bin_is_searched_and_replaced_in_though_the_folders_search_passes_over_it(SharedScope scope)
    {
        TestFolders.Write(folder, "node_modules/pkg/index.js", "// needle in package\n");
        TestFolders.Write(folder, "node_modules/pkg/node_modules/dep/lib.js", "// needle in a nested package\n");
        string[] packages = [Path.Combine("node_modules", "pkg", "index.js"), Path.Combine("node_modules", "pkg", "node_modules", "dep", "lib.js")];
        TestFolders.Write(folder, "bin/Debug/out.txt", "needle in bin\n");
        TestFolders.Write(folder, "src/a.js", "// needle in src\n");
        string root = PathNames.Canonical(folder);
        string package = Path.Combine(root, "node_modules", "pkg");
        string output = Path.Combine(root, "bin", "Debug");
        // Written long ago, as a summary is kept only of a file at rest.
        foreach (string rested in (string[])[Path.Combine(root, "src", "a.js"), Path.Combine(package, "index.js")])
        {
            File.SetLastWriteTimeUtc(rested, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "needle");
        Assert.Equal([Path.Combine("src", "a.js")], Found(popup, root));
        Ui.Press(window, "ESCAPE");

        window.ExplorerView.Reveal(package);
        Ui.Settle();
        ExplorerNode row = window.ExplorerView.Selected ?? throw new InvalidOperationException("The Explorer shows no node_modules/pkg");
        Assert.True(row.IsDimmed, "The Explorer shows node_modules/pkg as the person's code, though the folder's search passes over it");
        Ui.ChooseFromRowMenu(window, row, "Find", "Find in Files…");
        popup = Assert.IsType<FindInFilesPopup>(window.Popup);
        Assert.Equal((SearchScopeKind.Directory, package), (popup.ScopeKind, popup.Directory));
        Ui.Search(popup, "needle");
        string[] found = Found(popup, root);
        Assert.True(found.SequenceEqual(packages),
            $"Find in Files on node_modules/pkg found [{string.Join(", ", found)}], where its index.js and its own node_modules/dep/lib.js hold needle");
        popup.Directory = Path.Combine(root, "node_modules");
        Ui.Search(popup, "needle");
        found = Found(popup, root);
        Assert.True(found.SequenceEqual(packages),
            $"Find in Files on node_modules itself found [{string.Join(", ", found)}], where its package's index.js and the package's own nested dep hold needle");
        Assert.True(FileSummaries.Kept.Knows(Path.Combine(root, "src", "a.js")) && !FileSummaries.Kept.Knows(Path.Combine(package, "index.js")),
            "A summary is kept of a file in node_modules, where a package manager writes files at times of its own choosing, or none of src/a.js, searched before it");
        Ui.Press(window, "ESCAPE");

        window.Confirm = (_, _, _) => Task.FromResult(true);
        popup = window.ShowFindInFiles(replace: true)!;
        popup.ScopeKind = SearchScopeKind.Directory;
        popup.Directory = output;
        Ui.Search(popup, "needle");
        found = Found(popup, root);
        Assert.True(found.SequenceEqual([Path.Combine("bin", "Debug", "out.txt")]),
            $"Find in Files on bin/Debug found [{string.Join(", ", found)}], where its out.txt holds needle");
        popup.Replacement = "pin";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement in bin/Debug");
        Assert.Equal("Replaced 1 match in 1 file", window.Status);
        Assert.Equal("pin in bin\n", File.ReadAllText(Path.Combine(output, "out.txt")));
        Assert.Equal("// needle in package\n", File.ReadAllText(Path.Combine(package, "index.js")));
        Assert.Equal("// needle in src\n", File.ReadAllText(Path.Combine(root, "src", "a.js")));
    }

    /// <summary>#3172: Find in Files lists a file's matches as soon as every file before it is searched, while it still reads
    /// the files after it: held before Beta.cs, the popup lists Alpha.cs's line, chosen and previewed, and says it searches
    /// with the count of what it listed (#3244), Open in Find Window greyed saying so; let go, it lists Beta.cs's lines
    /// beneath, the row chosen kept, and says what it found.</summary>
    private void Find_in_files_lists_a_files_matches_once_the_files_before_it_are_searched_while_it_reads_on(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string beta = PathNames.Canonical(Path.Combine(folder, "Beta.cs"));
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Task searching;
        using (FileSearch.HoldBefore(beta))
        {
            popup.Text = "count";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            searching = popup.SearchAsync();
            Ui.PumpUntil(() => popup.Lines.Count > 0, "Alpha.cs's match listed while the search waits before Beta.cs");
            Assert.True(popup.Lines.Select(l => (l.Name, l.Line)).SequenceEqual([("Alpha.cs", 2)]) && !searching.IsCompleted && popup.Status == "Searching… 1 match in 1 file",
                $"Held before Beta.cs, the popup listed [{string.Join(", ", popup.Lines.Select(l => $"{l.Name}:{l.Line + 1}"))}] and said '{popup.Status}' with the search "
                + $"{(searching.IsCompleted ? "ended" : "going on")}, where it lists Alpha.cs's line at once and says it searches on, counting 1 match in 1 file");
            Assert.True(popup.Selected == popup.Lines[0] && !popup.FindWindow.IsEnabled,
                "Alpha.cs's line, listed while the search goes on, was not chosen, or Open in Find Window was offered before the search ended");
        }
        Ui.WaitFor(() => searching.IsCompleted && !popup.Status.StartsWith("Searching…", StringComparison.Ordinal), () => $"the search's end; the popup says '{popup.Status}'");
        Assert.True(popup.Lines.Select(l => (l.Name, l.Line)).SequenceEqual([("Alpha.cs", 2), ("Beta.cs", 0), ("Beta.cs", 3)]) && popup.Selected == popup.Lines[0]
            && popup.Status == "3 matches in 2 files" && popup.FindWindow.IsEnabled,
            $"Once let go, the popup listed [{string.Join(", ", popup.Lines.Select(l => $"{l.Name}:{l.Line + 1}"))}], chose {popup.Selected?.Name}:{popup.Selected?.Line + 1} "
            + $"and said '{popup.Status}', where it lists Beta.cs's two lines beneath Alpha.cs's, still chosen, and says 3 matches in 2 files");
    }

    /// <summary>The files a popup's matches are in, from the folder, each once, in order.</summary>
    private static string[] Found(FindInFilesPopup popup, string root) =>
        [.. popup.Matches.Select(m => Path.GetRelativePath(root, m.Path)).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>Find in Files and Replace in Files open on what Find in the file does: a selection on one line as it is,
    /// several words too, looked for with no choice on, else the word the caret is in. With neither (several lines chosen,
    /// the caret beside no word), as after the first match gone to is deleted, they open on the folder's last search with
    /// its choices, searched for and chosen whole, so that typing replaces it (#3474).</summary>
    private void Find_in_files_opens_on_what_find_in_the_file_would_and_with_nothing_to_start_from_on_the_folders_last_search(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string beta = editor.Document.Snapshot.ToString();
        int things = beta.IndexOf("things", StringComparison.Ordinal);
        (string Where, TextRange Chosen, string? Starts)[] starts =
        [
            ("several words of a line chosen", new TextRange(beta.IndexOf("count of", StringComparison.Ordinal), "count of things".Length), "count of things"),
            ("a part of a word chosen", new TextRange(things, 4), "thin"),
            ("the caret inside a word", new TextRange(things + 2, 0), "things"),
            ("two lines chosen", new TextRange(things, "things\nclass".Length), null),
        ];
        SearchQuery last = new(string.Empty);
        foreach ((string where, TextRange chosen, string? word) in starts)
        {
            foreach (string action in (string[])[AppActions.FindInFiles, AppActions.ReplaceInFiles])
            {
                editor.Select(chosen);
                SearchQuery expected = word is null ? last : new SearchQuery(word);
                FindInFilesPopup popup = Opened(action);
                Assert.True(popup.Query == expected && popup.Matches.Count > 0, $"With {where}, {action} opened on {popup.Query} with {popup.Matches.Count} matches, not on {expected} searched for");
                Ui.Press(window, "ESCAPE");
                last = expected;
            }
            if (word is not null)
            {
                editor.Select(chosen);
                Ui.Press(window, Ui.Shortcut(AppActions.Find));
                Assert.True(window.EditorArea.FindBar.CurrentQuery.Text == word, $"With {where}, Find in the file opened on '{window.EditorArea.FindBar.CurrentQuery.Text}', where Find in Files opened on '{word}'");
                Ui.Press(window, "ESCAPE");
            }
        }

        FindInFilesPopup searched = Opened(AppActions.FindInFiles);
        (searched.MatchCase, searched.Words) = (true, true);
        Ui.Search(searched, "count");
        SearchQuery asked = searched.Query;
        Ui.Press(window, "ENTER");
        editor = window.EditorArea.CodeEditor;
        Assert.True(window.EditorArea.Active?.Name == "Alpha.cs" && editor.Document.Snapshot.GetText(editor.Selections.Primary.Range) == "count", "The first match was not gone to and chosen");
        Ui.Press(window, "DELETE");
        FindInFilesPopup again = Opened(AppActions.FindInFiles);
        Assert.True(again.Query == asked && again.Matches.Count > 0, $"With the match gone to deleted, Find in Files opened on {again.Query} with {again.Matches.Count} matches, not on the last search, {asked}, again");
        window.KeyTextInput("class");
        Ui.Settle();
        SearchQuery typed = asked with { Text = "class" };
        Assert.True(again.Query == typed, $"Typing over the last search left {again.Query}, where it is chosen whole for the keys to replace");
        Ui.Press(window, "ESCAPE");

        // The editor behind a tab of no text keeps its file and its caret, which starts nothing there.
        window.OpenFile(Path.Combine(folder, "Beta.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.Select(new TextRange(things + 2, 0));
        string bytes = Path.Combine(folder, "bytes.bin");
        File.WriteAllBytes(bytes, [0, 1, 2, 0]);
        window.OpenFile(bytes);
        Ui.Settle();
        Assert.False(window.EditorArea.Active?.HoldsText ?? true, "The file of bytes opened as text");
        Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
        SearchQuery behind = Assert.IsType<FindInFilesPopup>(window.Popup).Query;
        Assert.True(behind == typed, $"With a tab of no text in front, Find in Files opened on {behind}, from the file behind it, not on the last search, {typed}");
        Ui.Press(window, "ESCAPE");

        FindInFilesPopup Opened(string action)
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(action));
            FindInFilesPopup opened = Assert.IsType<FindInFilesPopup>(window.Popup);
            Ui.WaitFor(() => opened.Searching.IsCompleted, $"the search {action} opened on");
            return opened;
        }
    }

    /// <summary>Replace in Files' keys with Find in Files open turn the popup open to it in place: the query, its options,
    /// the scope, the mask and the matches stay as they were, searched no more, the replacement row coming under the
    /// query, which keeps the keys; Find in Files' keys take the row away, and back again it holds the replacement typed,
    /// which Replace All puts in place of the matches kept (#2417).</summary>
    private void Find_and_replace_in_files_turn_the_open_popup_to_each_other_keeping_what_it_was_asked_and_found(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
        FindInFilesPopup popup = Assert.IsType<FindInFilesPopup>(window.Popup);
        try
        {
            popup.Words = true;
            popup.ScopeKind = SearchScopeKind.Directory;
            popup.Directory = PathNames.Canonical(folder);
            popup.Recursive = false;
            popup.FileMask = "*.cs";
            Ui.Search(popup, "count");
            FilesFound found = popup.Found;
            Assert.Equal("3 matches in 2 files", popup.Status);
            Assert.False(Shown(popup, "Replacement"), "Find in Files opened with a replacement row");

            Ui.Press(window, Ui.Shortcut(AppActions.ReplaceInFiles));
            Assert.Same(popup, window.Popup);
            Asked(popup, found, replacing: true);
            popup.Replacement = "total";

            Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
            Assert.Same(popup, window.Popup);
            Asked(popup, found, replacing: false);

            Ui.Press(window, Ui.Shortcut(AppActions.ReplaceInFiles));
            Asked(popup, found, replacing: true);
            Assert.Equal("total", popup.Replacement);
            window.Confirm = (_, _, _) => Task.FromResult(true);
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement of the matches kept");
            Assert.Equal("Replaced 3 matches in 2 files", window.Status);
            Assert.Equal("class Alpha\n{\n    int total;\n}\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
        }
        finally
        {
            popup.FileMask = null;
            popup.Recursive = true;
        }

        static void Asked(FindInFilesPopup popup, FilesFound found, bool replacing)
        {
            string mode = replacing ? "Replace in Files" : "Find in Files";
            Assert.True(popup.Replacing == replacing && Shown(popup, "Replacement") == replacing,
                $"{mode}'s keys left the open popup {(popup.Replacing ? "replacing" : "finding")}, its replacement row {(Shown(popup, "Replacement") ? "shown" : "hidden")}");
            Assert.Contains(mode, popup.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
            Assert.Equal(("count", true, SearchScopeKind.Directory, false, "*.cs"), (popup.Text, popup.Words, popup.ScopeKind, popup.Recursive, popup.FileMask));
            Assert.True(ReferenceEquals(found, popup.Found), $"{mode}'s keys searched again, or let go of the matches found: the popup says '{popup.Status}'");
            Assert.True(TopLevel.GetTopLevel(popup)?.FocusManager?.GetFocusedElement() is TextBox { Text: "count" } focused
                && Avalonia.Automation.AutomationProperties.GetName(focused) == mode, $"{mode}'s keys left the query without the keys");
        }
    }

    /// <summary>Whether the popup shows its box of this name.</summary>
    private static bool Shown(FindInFilesPopup popup, string box) =>
        popup.GetVisualDescendants().OfType<TextBox>().Any(b => Avalonia.Automation.AutomationProperties.GetName(b) == box && b.IsEffectivelyVisible);

    /// <summary>Find in Files' preview stands empty, no editor's line number or caret's line drawn, before a search and after
    /// one finding nothing, and shows the chosen match's file between (#2727); closed with a match in its preview, the popup,
    /// its preview editor and the file it showed go, so each search made leaves nothing behind for the window's life.</summary>
    private void Find_in_files_preview_shows_nothing_until_a_match_is_chosen_and_closed_is_let_go_with_the_file_it_showed(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        WeakReference<FindInFilesPopup> closed = SearchAndClose(window);
        Ui.Collected(closed, "the closed Find in Files popup to be let go: held from the dispatcher by its preview's timer, "
            + "each search would keep its popup, its matches and the file its preview showed, colours and all, for good");
    }

    /// <summary>Searches with a match shown in the preview, then closes the popup by Escape: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<FindInFilesPopup> SearchAndClose(MainWindow window)
    {
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Settle();
        CodeEditor preview = popup.GetVisualDescendants().OfType<CodeEditor>().Single();
        Assert.True(!preview.IsEffectivelyVisible, "Before any search Find in Files' preview draws an empty page, its line 1 and its caret's line, where nothing is chosen to show");
        Ui.Search(popup, "nowhere in these files");
        Ui.Settle();
        Assert.True(!preview.IsEffectivelyVisible, "After a search finding nothing Find in Files' preview draws an empty page, its line 1 and its caret's line, where nothing is chosen to show");
        Ui.Search(popup, "count");
        Ui.Settle();
        Assert.True(preview.IsEffectivelyVisible && preview.Document.Snapshot.ToString().Contains("count", StringComparison.Ordinal), "The preview shows no file with a match");
        Ui.Press(window, "ESCAPE");
        Assert.False(window.IsPopupOpen, "Escape left Find in Files open");
        return new WeakReference<FindInFilesPopup>(popup);
    }

    /// <summary>Find in Files' rows name a matched file told apart from another of its name among the matches by the end of
    /// its folder's path, as its tab and the window's title tell it apart; a file whose name none of the others shares is
    /// named alone (#2642).</summary>
    private void Matches_in_files_of_one_name_are_told_apart_by_their_folders_as_their_tabs_are(SharedScope scope)
    {
        foreach (string side in (string[])["Left", "Right"])
        {
            Directory.CreateDirectory(Path.Combine(folder, side));
            File.WriteAllText(Path.Combine(folder, side, "Twin.cs"), $"class {side}Twin\n{{\n    int paired;\n}}\n");
        }
        File.WriteAllText(Path.Combine(folder, "Single.cs"), "class Single\n{\n    int paired;\n}\n");
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "paired");
        Ui.Settle();
        ListBox rows = popup.GetVisualDescendants().OfType<ListBox>().Single(l => l.ItemsSource is IEnumerable<SearchLine>);
        string[] places = [.. popup.Lines.Select(line => Ui.Row(rows, line).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is not { Count: > 0 }).Text ?? string.Empty).Order(StringComparer.Ordinal)];
        Assert.True(places.SequenceEqual(["Single.cs:3", "Twin.cs:3 (Left)", "Twin.cs:3 (Right)"]),
            $"Find in Files named the matches' files [{string.Join(", ", places)}], where the two Twin.cs are told apart by their folders");
    }

    /// <summary>#2862: a match 5,000 characters along a minified line is shown in its row bold among what stands around it,
    /// the line cut before it with an "…", in sight in the popup's row and in the Find window's, where both showed the line's
    /// first characters to the row's end; the popup's preview scrolls across to it.</summary>
    private void A_match_far_along_a_long_line_is_shown_bold_among_its_neighbors_in_the_popup_its_preview_and_the_find_window(SharedScope scope)
    {
        string filler = string.Concat(Enumerable.Repeat("x=x+1;", 834));
        string line = $"{filler}needle(42);{filler}";
        File.WriteAllText(Path.Combine(folder, "bundle.js"), line + "\n");
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Search(popup, "needle");
        Ui.Settle();
        SearchLine found = Assert.Single(popup.Lines);
        ListBox rows = popup.GetVisualDescendants().OfType<ListBox>().Single(l => l.ItemsSource is IEnumerable<SearchLine>);
        Shows(Ui.Row(rows, found), "the popup's row");
        CodeEditor preview = popup.GetVisualDescendants().OfType<CodeEditor>().Single();
        int match = preview.Document.Snapshot.GetOffset(new TextPosition(0, found.First.Column));
        (double from, double to) = (preview.PointOf(match).X, preview.PointOf(match + "needle".Length).X);
        Assert.True(from >= 0 && to <= preview.Bounds.Width, $"The popup's preview shows the match from x {from:0} to {to:0} of its {preview.Bounds.Width:0} px, where it is whole in sight");

        Ui.Press(window, Ui.Command("ENTER"));
        Passenger.App.ToolWindows.FindView find = window.Find;
        Ui.Landed(() => find.Rows.Any(r => r.Usage is not null), "the match's row in the Find window");
        Shows(Ui.Row(find.GetVisualDescendants().OfType<TreeList>().Single(), find.Rows.First(r => r.Usage is not null)), "the Find window's row");

        static void Shows(Control row, string where)
        {
            TextBlock code = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is { Count: > 0 });
            string text = code.Inlines!.Text ?? string.Empty;
            string[] bold = [.. code.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Where(r => r.FontWeight == FontWeight.Bold).Select(r => r.Text ?? string.Empty)];
            int needle = text.IndexOf("needle", StringComparison.Ordinal);
            Assert.True(text.StartsWith('…') && bold.SequenceEqual(["needle"]) && text.Contains("x=x+1;needle(42);x=x+1;", StringComparison.Ordinal),
                $"{where} reads '{TextCuts.To(text, 120)}' with [{string.Join(", ", bold)}] bold, where the line is shown cut before the match, bold among its neighbors");
            double end = code.TextLayout.HitTestTextPosition(needle + "needle".Length).X;
            Assert.True(end <= code.Bounds.Width, $"{where} draws the match's end at x {end:0} of its {code.Bounds.Width:0} px, out of sight");
        }
    }

    /// <summary>A matched line in the Find window's row, as the divider narrows the row and widens it again: whole while it
    /// fits; from its start, its end cut, while its match stands in sight from there; else cut before the match, which stands
    /// in sight; its row filled each time to within a character, wide characters counted as drawn (#3077).</summary>
    private void A_matched_line_fills_its_row_at_every_width_the_find_windows_divider_gives_it()
    {
        const string plain = "public const string Note = \"the parcel holds a needle and thread and a thimble\";";
        const string wide = "// 注文の経路と関税の計算と手数料の支払いと needle と注文の経路と関税の計算と手数料の支払い";
        File.WriteAllText(Path.Combine(folder, "Plain.cs"), $"class Plain\n{{\n    {plain}\n}}\n");
        File.WriteAllText(Path.Combine(folder, "Wide.cs"), $"class Wide\n{{\n    {wide}\n}}\n");
        MainWindow window = Ui.OpenFolder(folder, 1600, 900, languageServer: false);
        try
        {
            FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
            Ui.Search(popup, "needle");
            Ui.Press(window, Ui.Command("ENTER"));
            FindView find = window.Find;
            Ui.Landed(() => find.Rows.Count(r => r.Usage is not null) == 2, "the matches' rows in the Find window");
            TreeList rows = find.GetVisualDescendants().OfType<TreeList>().Single();
            PaneSplit panes = find.GetVisualDescendants().OfType<PaneSplit>().Single();
            HashSet<string> ways = [];
            foreach (double width in (double[])[900, 560, 480, 300, 240, 420, 640, 900])
            {
                Point divider = Ui.Centre(panes.Divider.Splitter, window);
                Ui.Drag(window, divider, divider.WithX(panes.TranslatePoint(new Point(width, 0), window)!.Value.X));
                Ui.Settle();
                foreach ((string line, string file) in ((string, string)[])[(plain, "Plain.cs"), (wide, "Wide.cs")])
                {
                    TextBlock code = Ui.Row(rows, find.Rows.First(r => r.Usage is { } usage && usage.Path.EndsWith(file, StringComparison.Ordinal)))
                        .GetVisualDescendants().OfType<TextBlock>().Single(t => t.Inlines is { Count: > 0 });
                    string drawn = Ui.Drawn(code);
                    double room = code.Bounds.Width;
                    double taken = code.TextLayout.WidthIncludingTrailingWhitespace;
                    double cell = new TextLayout("0", new Typeface(code.FontFamily), code.FontSize, null).Width;
                    double start = new TextLayout(line[..(line.IndexOf("needle", StringComparison.Ordinal) + "needle".Length)], new Typeface(code.FontFamily), code.FontSize, null).Width;
                    string way = drawn == line ? "whole" : drawn.StartsWith(line[..3], StringComparison.Ordinal) ? "from its start" : "cut before its match";
                    ways.Add(way);
                    // The match with an ellipsis after it, but for the width where rounding decides.
                    bool reaches = start + cell <= room;
                    Assert.True(drawn.Contains("needle", StringComparison.Ordinal) && (way == "whole" || way == (reaches ? "from its start" : "cut before its match") || Math.Abs(start + cell - room) < 1),
                        $"{file}'s line in a row of {room:0} px reads '{drawn}', its match's end {start:0} px along the line: it is cut at its start only where the match would stand out of sight otherwise");
                    Assert.True(taken <= room + 0.5 && (way == "whole" || drawn.EndsWith(line[^2..], StringComparison.Ordinal) || taken > room - (cell * 3)),
                        $"{file}'s line in a row of {room:0} px reads '{drawn}', {taken:0} px wide: it fills its row however the row came to its width");
                }
            }
            Assert.True(ways.Count == 3, $"The widths showed the lines only {string.Join(" and ", ways)}, so not every way a row shows a line was looked at");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>#2863: a directory deep inside the open folder is shown in the Directory box from the open folder, its own name
    /// in sight at the window's least width, where its whole path showed from its start and the name was cut off; the
    /// directory it names is the one searched.</summary>
    private void A_deep_directory_is_shown_from_the_open_folder_with_its_own_name_in_sight_at_the_least_width(SharedScope scope)
    {
        string deep = Path.Combine(PathNames.Canonical(folder), "src", "Shop.Web", "Areas", "Admin", "Controllers", "Reports");
        TestFolders.Write(deep, "Ledger.cs", "class Ledger { int count; }\n");
        MainWindow window = OpenOrSwitch(scope);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        popup.ScopeKind = SearchScopeKind.Directory;
        popup.Directory = deep;
        Ui.Search(popup, "count");
        Ui.Settle();
        TextBox box = popup.GetVisualDescendants().OfType<ComboBox>().Where(c => c.IsEditable && c.IsEffectivelyVisible)
            .SelectMany(c => c.GetVisualDescendants().OfType<TextBox>()).Single(t => t.Text?.Contains("Reports", StringComparison.Ordinal) == true);
        ScrollViewer scroll = box.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(box.Text == Path.Combine("src", "Shop.Web", "Areas", "Admin", "Controllers", "Reports") && scroll.Extent.Width <= scroll.Viewport.Width + 0.5,
            $"The Directory box at {MainWindow.SmallestWidth} wide shows '{box.Text}', {scroll.Extent.Width:0} px of text in {scroll.Viewport.Width:0}, where it shows the directory from the open folder, its own name in sight");
        Assert.True(popup.Directory == deep && popup.Matches.Select(m => m.Name).SequenceEqual(["Ledger.cs"]),
            $"The Directory box named {popup.Directory} and found [{string.Join(", ", popup.Matches.Select(m => m.Name))}], where it searches {deep}");
    }
}

/// <summary>What Find in Files allocates over many files against few, counted on every thread: the class runs alone, as
/// whatever a class beside the window tests allocates meanwhile would count as the search's.</summary>
[Collection(ProcessAlone.Name)]
public sealed class FindInFilesBytesTests
{
    /// <summary>Find in Files reads as text only the files whose bytes may hold a match: over 2,000 files of 4 KB with a match
    /// in a few, a search allocates (every thread's, the least of three) under 4 KB a file more than over 20, under 1 MB more
    /// ignoring case than matching case beside a 2 MB file, reads each file once, as text no more than over 20, and the
    /// window's thread allocates under 32 KB more (#3172). It finds the same matches in UTF-8, with a BOM, UTF-16 and 8-bit,
    /// ignoring case as its regex does (a Kelvin sign is a k), matching case, by whole words and by regex.</summary>
    [AvaloniaFact]
    public void A_search_over_two_thousand_files_reads_as_text_only_those_whose_bytes_may_match()
    {
        (string Text, bool MatchCase, bool Words, bool Regex, string Found)[] queries =
        [
            ("needle", false, false, false, "Bom.cs:1:6, Found.cs:1:8, Latin.cs:1:13, Wide.cs:1:6"),
            ("kelvin", false, false, false, "Kelvin.cs:1:4"),
            ("Needle", true, false, false, "Found.cs:1:8"),
            ("needle", false, true, false, "Bom.cs:1:6, Found.cs:1:8, Latin.cs:1:13, Wide.cs:1:6"),
            (@"ne+dle\b", false, false, true, "Bom.cs:1:6, Found.cs:1:8, Latin.cs:1:13, Wide.cs:1:6"),
        ];
        string small = TestFolders.Create("find-few-");
        string large = TestFolders.Create("find-many-");
        try
        {
            FileSummaries.Kept.Clear();
            Files(small, 20);
            Files(large, 2000);
            Searched[] few = Searches(small, queries);
            Searched[] many = Searches(large, queries);
            int matchingCase = Array.FindIndex(queries, q => q.MatchCase);
            for (int i = 0; i < queries.Length; i++)
            {
                string asked = $"{queries[i].Text}{(queries[i].MatchCase ? " matching case" : string.Empty)}{(queries[i].Words ? " as a word" : string.Empty)}{(queries[i].Regex ? " as a regex" : string.Empty)}";
                long each = (many[i].Bytes - few[i].Bytes) / 1980;
                TestContext.Current.TestOutputHelper?.WriteLine($"{asked}: {few[i].Bytes / 1024:N0} KB over 20 files, {many[i].Bytes / 1024:N0} KB over 2,000, {each:N0} bytes a file more; "
                    + $"the window's thread {few[i].Window / 1024:N0} KB and {many[i].Window / 1024:N0} KB; read {few[i].Work.Read} and {many[i].Work.Read} files, {few[i].Work.Decoded} and {many[i].Work.Decoded} as text");
                Assert.True(few[i].Found == queries[i].Found && many[i].Found == queries[i].Found,
                    $"Find in Files for {asked} found [{few[i].Found}] over 20 files and [{many[i].Found}] over 2,000, not [{queries[i].Found}]");
                Assert.True(each < 4096,
                    $"Find in Files for {asked} allocated {many[i].Bytes / 1024:N0} KB over 2,000 files, {few[i].Bytes / 1024:N0} KB over 20: {each:N0} bytes for each file more, as if every file were read as text");
                Assert.True(many[i].Bytes - many[matchingCase].Bytes < 1024 * 1024,
                    $"Find in Files for {asked} allocated {many[i].Bytes / 1024:N0} KB against {many[matchingCase].Bytes / 1024:N0} KB matching case, as if the 2 MB file's bytes were decoded to be looked at");
                foreach ((string Folder, Searched Search) side in new[] { ("20", few[i]), ("2,000", many[i]) })
                {
                    Assert.True(side.Search.First.Read + side.Search.First.Passed == side.Search.Files && side.Search.First.Bytes <= side.Search.Size,
                        $"Find in Files for {asked} over {side.Folder} files read {side.Search.First.Read} files of {side.Search.First.Bytes:N0} bytes and passed over {side.Search.First.Passed}, where the folder holds {side.Search.Files} of {side.Search.Size:N0}: each is read once or passed over");
                    Assert.True(side.Search.Work.Read + side.Search.Work.Passed == side.Search.Files,
                        $"Find in Files for {asked} again over {side.Folder} files read {side.Search.Work.Read} and passed over {side.Search.Work.Passed} by their summaries, where the folder holds {side.Search.Files}: each is read or passed over once");
                }
                Assert.True(many[i].Work.Read < many[i].Files / 10,
                    $"Find in Files for {asked} again over 2,000 files read {many[i].Work.Read} of them, where their summaries pass over the filler, which holds no match (#3244)");
                Assert.True(many[i].Work.Decoded == few[i].Work.Decoded,
                    $"Find in Files for {asked} read {many[i].Work.Decoded} files as text over 2,000 files and {few[i].Work.Decoded} over 20, where the filler holds no match to read as text");
                Assert.True(many[i].Window - few[i].Window < 32 * 1024,
                    $"Find in Files for {asked} allocated {many[i].Window / 1024:N0} KB on the window's thread over 2,000 files and {few[i].Window / 1024:N0} KB over 20, as if the files were read or listed there");
            }
        }
        finally
        {
            TestFolders.Delete(small);
            TestFolders.Delete(large);
        }
    }

    /// <summary>#3244: a file written since its summary was made is read again: a filler that comes to hold needle is found
    /// by the next search, though the search before passed it over by its summary; and no summary is kept of a file written
    /// a moment ago, so one written again at the same length within the grain of its last-write time, its stamp as it
    /// was, is read and found too. A binary file's summary passes it over for every query, one shorter than three
    /// included (#3285).</summary>
    [AvaloniaFact]
    public void A_file_written_since_a_search_summed_it_up_is_read_again_and_found()
    {
        string root = TestFolders.Create("find-again-");
        try
        {
            FileSummaries.Kept.Clear();
            Files(root, 200);
            MainWindow window = Ui.OpenFolder(root, languageServer: false);
            Ui.WaitFor(() => window.FileIndex.Count > 0 && !window.FileIndex.IsWalking, "the folder's files indexed");
            FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
            string Search(string text = "needle")
            {
                popup.Text = string.Empty;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                popup.Text = text;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Task searching = popup.SearchAsync();
                Ui.WaitFor(() => searching.IsCompleted, $"the search for {text}");
                return string.Join(", ", popup.Matches.Select(m => $"{m.Name}:{m.Line + 1}").Order(StringComparer.Ordinal));
            }
            _ = Search();
            string before = Search();
            Assert.True(popup.Found.Work.Passed >= 190 && !before.Contains("Filler7.cs", StringComparison.Ordinal),
                $"Searched again, Find in Files passed over {popup.Found.Work.Passed} of 200 fillers by their summaries and found [{before}]");
            _ = Search("ne");
            string shortly = Search("ne");
            Assert.True(popup.Found.Work.Passed == 1 && !shortly.Contains("Blob.bin", StringComparison.Ordinal),
                $"Searched again for ne, shorter than any summary's bits answer, Find in Files passed over {popup.Found.Work.Passed} files and found [{shortly}], "
                + "where Blob.bin's summary says it is binary and passes it over unread for every query (#3285), and every other file is read");
            File.AppendAllText(Path.Combine(root, "src", "Area0", "Filler7.cs"), "// a needle written since\n");
            string after = Search();
            Assert.True(after.Contains("Filler7.cs:84", StringComparison.Ordinal),
                $"After Filler7.cs came to hold needle, Find in Files found [{after}], where its summary was made before the write and it is read again");

            string written = Path.Combine(root, "src", "Area0", "Filler7.cs");
            DateTime stamped = File.GetLastWriteTimeUtc(written);
            File.WriteAllText(written, File.ReadAllText(written).Replace("a needle written", "a noodle written", StringComparison.Ordinal));
            File.SetLastWriteTimeUtc(written, stamped);
            string again = Search("noodle");
            Assert.True(again == "Filler7.cs:84",
                $"Filler7.cs written again at the same length, its last-write time as it was, was searched for noodle and Find in Files found [{again}]: "
                + "a summary kept of a file written a moment ago outlasts a second write within the grain of its file system's times, and the search misses what the file holds");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    /// <summary>Files of code that hold no match, a hundred to a folder, and beside them a match in each encoding.</summary>
    private static void Files(string root, int count)
    {
        TestFolders.WriteAll(root, Enumerable.Range(0, count).Select(i => ($"src/Area{i / 100}/Filler{i}.cs",
            $"class Filler{i}\n{{\n" + string.Concat(Enumerable.Range(0, 80).Select(j => $"    int field{j} = {j} * {i}; // a sum of the parts\n")) + "}\n")));
        File.WriteAllText(Path.Combine(root, "Found.cs"), "// the Needle is here\nclass Found { }\n");
        File.WriteAllText(Path.Combine(root, "Bom.cs"), "// a needle after a BOM\n", new System.Text.UTF8Encoding(true));
        File.WriteAllText(Path.Combine(root, "Wide.cs"), "// a needle in UTF-16\n", System.Text.Encoding.Unicode);
        File.WriteAllBytes(Path.Combine(root, "Latin.cs"), System.Text.Encoding.Latin1.GetBytes("// déjà une needle\n"));
        File.WriteAllText(Path.Combine(root, "Kelvin.cs"), "// Kelvin's line\n");
        File.WriteAllBytes(Path.Combine(root, "Blob.bin"), [.. System.Text.Encoding.ASCII.GetBytes("needle kelvin"), 0, 1, 2]);
        File.WriteAllText(Path.Combine(root, "src/Large.cs"), string.Concat(Enumerable.Repeat("    int field = 2 * 3; // a sum of the parts\n", 2 * 1024 * 1024 / 46)));
        // Written long ago, as most of a folder's files were: a summary is kept only of a file at rest (FileSummaries.Rested).
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        }
    }

    /// <summary>A query's search over a folder: what it allocated on every thread and on the window's from its query to its
    /// matches shown, each the least of three, as a query's first search pays once for what the others reuse; the matches as
    /// file:line:column, in order; what it read; and the files the folder's index holds, with their bytes.</summary>
    private sealed record Searched(long Bytes, long Window, string Found, FileSearch.SearchWork First, FileSearch.SearchWork Work, int Files, long Size);

    private static Searched[] Searches(string root, (string Text, bool MatchCase, bool Words, bool Regex, string Found)[] queries)
    {
        MainWindow window = Ui.OpenFolder(root, languageServer: false);
        Ui.WaitFor(() => window.FileIndex.Count > 0 && !window.FileIndex.IsWalking, "the folder's files indexed");
        string top = window.FileIndex.Root!;
        long size = window.FileIndex.Files.Sum(file => new FileInfo(Path.Combine(top, file)).Length);
        FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        List<Searched> searches = [];
        foreach ((string text, bool matchCase, bool words, bool regex, _) in queries)
        {
            FileSearch.SearchWork? first = null;
            popup.MatchCase = matchCase;
            popup.Words = words;
            popup.Regex = regex;
            long least = long.MaxValue;
            long leastWindow = long.MaxValue;
            for (int time = 0; time < 3; time++)
            {
                // The box tells of a new text after the frame, which puts the search off until a pause: told before searching now.
                popup.Text = string.Empty;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                long before = GC.GetTotalAllocatedBytes(precise: true);
                long beforeWindow = GC.GetAllocatedBytesForCurrentThread();
                popup.Text = text;
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Task searching = popup.SearchAsync();
                Ui.WaitFor(() => searching.IsCompleted, $"the search for {text}");
                first ??= popup.Found.Work;
                leastWindow = Math.Min(leastWindow, GC.GetAllocatedBytesForCurrentThread() - beforeWindow);
                least = Math.Min(least, GC.GetTotalAllocatedBytes(precise: true) - before);
            }
            searches.Add(new Searched(least, leastWindow, string.Join(", ", popup.Matches.Select(m => $"{m.Name}:{m.Line + 1}:{m.Column + 1}").Order(StringComparer.Ordinal)),
                first!.Value, popup.Found.Work, window.FileIndex.Count, size));
        }
        window.Close();
        return [.. searches];
    }
}
