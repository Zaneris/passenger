using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>A Git working tree's changes as the window shows them: an edit grows a change bar, which a rename keeps and
/// a commit clears; a bar or a diff puts lines back; the Diff window takes the IDE's keys; and a large tree costs a
/// key, a tick or a save what a small one does.</summary>
[AboutMacOS]
public sealed class VcsTests : VcsRig
{
    /// <summary>The gate's change bars and commits as one flow: an edit's bar cleared by a commit from the Commit
    /// window, a renamed file's bars against where the last commit has it, a bar's click and the diff's arrow putting a
    /// change back, Commit and Stash one at a time, and a submodule offered only where its commit moved, each step the
    /// gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void Changes_show_as_bars_that_a_commit_clears_a_rename_keeps_and_a_bar_or_the_diff_puts_back()
    {
        using (SharedScope<VcsTests> scope = new(Open()))
        {
            Flow.Step("a click on a change bar shows what the lines were and rolls them back", () => A_click_on_a_change_bar_shows_what_the_lines_were_and_rolls_them_back(scope.Window!));
            scope.Window!.EditorArea.CodeEditor.Focus();
            Flow.Step("show diff puts the last commit beside the open file and its arrow puts a change back", () => Show_diff_puts_the_last_commit_beside_the_open_file_and_its_arrow_puts_a_change_back(scope.Window!));
            scope.Step("an edit shows a change bar and committing it from the commit window clears it", t => t.An_edit_shows_a_change_bar_and_committing_it_from_the_commit_window_clears_it(scope));
            scope.Step("a renamed file keeps its change bars against what the last commit has where it was", t => t.A_renamed_file_keeps_its_change_bars_against_what_the_last_commit_has_where_it_was(scope));
        }
        Flow.StepApart<VcsTests>("commit and stash are off while one runs so a second press makes no second", t => t.Commit_and_stash_are_off_while_one_runs_so_a_second_press_makes_no_second());
        Flow.StepApart<VcsTests>("a submodule whose own files alone changed is not offered for commit and one whose commit moved is", t => t.A_submodule_whose_own_files_alone_changed_is_not_offered_for_commit_and_one_whose_commit_moved_is());
    }

    /// <summary>A diff's window as one flow, each step the check one test made in an instance of its own: the IDE's keys
    /// on the side that has them, Escape closing it, F4 opening the file at the caret's line from either side, the next
    /// and previous difference by the keymap, a closed diff let go by the open file it showed, an edit after the file's tab
    /// closed saved, the sides at the editor's font size, spacing and wheel zoom, both wrapped by Soft-Wrap, the wheel stopped at the longer side's end, and a diff of
    /// a file no tab shows taking Go to Declaration and typing, saved as the file's own edit.</summary>
    [AvaloniaFact]
    public void A_diff_window_takes_the_IDEs_keys_opens_its_file_walks_its_changes_and_loses_no_edit()
    {
        using (SharedScope<VcsTests> scope = new(Open()))
        {
            Flow.Step("a closed diff is let go by the open file it showed", () => A_closed_diff_is_let_go_by_the_open_file_it_showed(scope.Window!));
            scope.Window!.EditorArea.CodeEditor.Focus();
            scope.Window!.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, scope.Window!.EditorArea.Active!.Text.Snapshot.Length, Original)]);
            Ui.Settle();
            Flow.Step("a diffs next and previous difference are F7 and F8 off the Mac and F7 alone on it", () => A_diffs_next_and_previous_difference_are_F7_and_F8_off_the_Mac_and_F7_alone_on_it(scope.Window!));
            scope.Step("the IDEs keys work in a diffs window on the side with them and Escape still closes it", t => t.The_IDEs_keys_work_in_a_diffs_window_on_the_side_with_them_and_Escape_still_closes_it(scope));
            scope.Step("f4 in a diff opens its file at the carets line from either side", t => t.F4_in_a_diff_opens_its_file_at_the_carets_line_from_either_side(scope));
            scope.Step("an edit in a diffs window after the files tab closed is saved with the others and as the window closes", t => t.An_edit_in_a_diffs_window_after_the_files_tab_closed_is_saved_with_the_others_and_as_the_window_closes(scope));
            scope.Step("a diffs sides take the editors font size and spacing follow a change and zoom with the wheel", t => t.A_diffs_sides_take_the_editors_font_size_and_spacing_follow_a_change_and_zoom_with_the_wheel(scope));
            scope.Step("a diffs side of a file no tab shows takes typing saved as the files own edit", t => t.A_diffs_side_of_a_file_no_tab_shows_takes_typing_saved_as_the_files_own_edit(scope));
            scope.Step("a diffs Soft Wrap wraps both sides with each change still facing itself by its menu and the keys and stays as the tab takes another file", t => t.A_diffs_Soft_Wrap_wraps_both_sides_with_each_change_still_facing_itself_by_its_menu_and_the_keys_and_stays_as_the_tab_takes_another_file(scope));
        }
        Flow.StepApart<VcsTests>("the wheel turned to the end over either side of a diff leaves neither past what both have shown", t => t.The_wheel_turned_to_the_end_over_either_side_of_a_diff_leaves_neither_past_what_both_have_shown());
        Flow.StepApart<VcsTests>("go to declaration on a diffs side of a file no tab shows goes to the declaration", t => t.Go_to_Declaration_on_a_diffs_side_of_a_file_no_tab_shows_goes_to_the_declaration());
    }

    /// <summary>Ticking a commit group of twenty thousand files counts its rows once and allocates in proportion to
    /// them.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_tick_what_a_small_one_does() =>
        Flow.Step("ticking a commit group of twenty thousand files counts its rows once and allocates in proportion to them", Ticking_a_commit_group_of_twenty_thousand_files_counts_its_rows_once_and_allocates_in_proportion_to_them);

    /// <summary>A save among five thousand tags allocates on the window's thread what one among five does and reads no
    /// ref.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_save_what_a_small_one_does() =>
        Flow.Step("a save among five thousand tags allocates on the ui thread what one among five does and reads no ref", A_save_among_five_thousand_tags_allocates_on_the_ui_thread_what_one_among_five_does_and_reads_no_ref);

    /// <summary>Typing in a 20,000-line file rewritten since the last commit moves its bars off the window's thread and a
    /// bar opens its change at once.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_key_what_a_small_one_does() =>
        Flow.Step("typing in a 20000 line file rewritten since the last commit moves its bars and a bar opens its change at once", Typing_in_a_20000_line_file_rewritten_since_the_last_commit_moves_its_bars_and_a_bar_opens_its_change_at_once);

    /// <summary>An edit's change bar, and a commit from the Commit window, made by the message's own key (Cmd+Enter, Ctrl+Enter
    /// elsewhere) rather than a new line in it, which clears the bar.</summary>
    private void An_edit_shows_a_change_bar_and_committing_it_from_the_commit_window_clears_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal("main", window.Vcs.Branch);

        // Line 3 changed, and a line added after the last.
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        Ui.Landed(() => Marks(window).Any(m => m.Kind == ChangeMarkKind.Modified && m.Line == 2), "a modified bar on line 3");

        CommitView commit = window.CommitView;
        window.Perform(AppActions.Commit);
        Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Shop.cs" && c.Kind == ChangeKind.Modified), "Shop.cs listed as modified");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Commit));
        Ui.Landed(() => window.FocusManager?.GetFocusedElement() is TextBox, "the commit message to have the keys");
        window.KeyTextInput("Count with a long");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta Enter" : "control Enter");
        Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "Count with a long",
            $"Committing from the message's own key: the log's last commit is '{Git("log", "-1", "--format=%s").Trim()}' and the message reads '{commit.Message}'");

        Assert.Contains("long int count;", File.ReadAllText(Path.Combine(folder, "Shop.cs")), StringComparison.Ordinal);
        Ui.Landed(() => Marks(window).Count == 0 && window.Vcs.Changes.Count == 0, "the bars and the changes cleared");
        Assert.Empty(commit.Rows);
        Assert.Empty(commit.Message);
    }

    private void A_renamed_file_keeps_its_change_bars_against_what_the_last_commit_has_where_it_was(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        Ui.Landed(() => Marks(window).Any(m => m.Kind == ChangeMarkKind.Modified && m.Line == 2), "a modified bar on line 3");

        Assert.Null(Ui.Await(window.RenameAsync(PathNames.Canonical(Path.Combine(folder, "Shop.cs")), "Store.cs"), "the rename"));
        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        Ui.Landed(() => Marks(window).Any(m => m.Line == 0), "a bar for the line typed after the rename, against the last commit's Shop.cs");
        Assert.Equal("Store.cs", window.EditorArea.Active?.Name);
        Assert.Contains(Marks(window), m => m.Kind == ChangeMarkKind.Modified && m.Line == 2);
    }

    /// <summary>Ticking the Commit window's Unversioned Files of 20,000 new files counts its rows once, as for 200, and the
    /// window's thread allocates in proportion to the rows, never once more for each row ticked.</summary>
    private void Ticking_a_commit_group_of_twenty_thousand_files_counts_its_rows_once_and_allocates_in_proportion_to_them()
    {
        (long fewCounted, long fewBytes) = Tick(200);
        (long manyCounted, long manyBytes) = Tick(20_000);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Ticking 200 rows counted {fewCounted} and allocated {fewBytes / 1024:N0} KB on the window's thread; 20,000 rows counted {manyCounted} and allocated {manyBytes / 1024:N0} KB");
        Assert.True(manyCounted <= 2 * 20_000,
            $"Ticking a group of 20,000 files had its groups count {manyCounted:N0} rows (200 files: {fewCounted:N0}): each row ticked counted every row again");
        long perRow = (manyBytes - fewBytes) / (20_000 - 200);
        Assert.True(perRow <= 1024, $"Ticking a group allocated {perRow:N0} bytes on the window's thread for each row more ({fewBytes / 1024:N0} KB for 200, {manyBytes / 1024:N0} KB for 20,000)");

        (long Counted, long Bytes) Tick(int files)
        {
            string tree = TestFolders.Create("git-many-");
            try
            {
                File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original);
                TestGit.Init(tree);
                for (int i = 0; i < files; i++)
                {
                    string under = Path.Combine(tree, "new", (i / 1000).ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(under);
                    File.WriteAllText(Path.Combine(under, $"File{i:D5}.txt"), "new\n");
                }
                MainWindow window = Ui.OpenFolder(tree, languageServer: false);
                window.Perform(AppActions.Commit);
                CommitView commit = window.CommitView;
                Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Unversioned Files" && g.Rows.Count == files), $"the {files} new files under Unversioned Files");
                CommitGroup group = commit.Rows.OfType<CommitGroup>().Single(g => g.Name == "Unversioned Files");
                Assert.False(group.IsChosen);
                CheckBox box = Ui.Row(Find(commit, commit.Rows), group).GetVisualDescendants().OfType<CheckBox>().First(b => b.IsVisible);
                long counted = commit.RowsCounted;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Ui.Click(box);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                counted = commit.RowsCounted - counted;
                Assert.True(group.IsChosen == true && commit.Chosen.Count == files, $"Ticking Unversioned Files chose {commit.Chosen.Count} of its {files} files");
                window.Close();
                return (counted, bytes);
            }
            finally
            {
                TestFolders.Delete(tree);
            }
        }
    }

    private void Show_diff_puts_the_last_commit_beside_the_open_file_and_its_arrow_puts_a_change_back(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.GetLineStart(4), 0, "    int total;\n")]);
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => window.Vcs.Changes.Count == 1, "Shop.cs listed as changed");
        Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;

        Task<IDiffHost?> opening = window.ShowDiffAsync(window.Vcs.Changes[0].Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        Assert.True(OpenDiffs.Shown(window) == diff, "Show Diff opened the diff behind what the person sees");
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Equal(Original, view.Left.Document.Snapshot.ToString());
        Assert.Same(file.Text, view.Right.Document);
        Assert.Equal([new DiffHunk(2, 1, 2, 1), new DiffHunk(4, 0, 4, 1)], view.Hunks);
        // Below the added line, the left side stands one line higher.
        Assert.Equal(5, view.MapLine(6, toLeft: true));

        view.Revert(view.Hunks[1]);
        Ui.Settle();
        Assert.DoesNotContain("int total;", file.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal([new DiffHunk(2, 1, 2, 1)], view.Hunks);
        Assert.True(file.IsModified, "A change put back from the diff left the file it edits unchanged");
        diff.Close();
    }

    /// <summary>A diff with a line wider than its sides: Soft-Wrap in its Settings menu wraps both sides, neither scrolling
    /// sideways, and scrolled from either side a change still faces itself; the Soft-Wrap action's keys turn it off again,
    /// Settings untouched. A new diff starts as Settings' Version Control page says, an open one staying as it is, and the
    /// Commit window's diff tab keeps its wrapping as it takes another file.</summary>
    private void A_diffs_Soft_Wrap_wraps_both_sides_with_each_change_still_facing_itself_by_its_menu_and_the_keys_and_stays_as_the_tab_takes_another_file(SharedScope scope)
    {
        string wide = "    // " + string.Join(' ', Enumerable.Repeat("wrapped", 150));
        string[] fields = [.. Enumerable.Range(0, 120).Select(i => $"    int f{i};")];
        fields[10] = wide;
        string shop = Path.Combine(folder, "Shop.cs");
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(shop, Shop());
        string note = "note " + string.Join(' ', Enumerable.Repeat("wrapped", 40)) + "\n";
        File.WriteAllText(notes, note + "kept\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Fields");
        fields[10] = wide + " and wider";
        fields[100] = "    long f100;";
        File.WriteAllText(shop, Shop());
        File.WriteAllText(notes, "added\n" + note + "edited\n");

        MainWindow window = OpenOrSwitch(scope);
        // A diff that fits its sides, its change a row apart on each by a line added above: the strip follows it as the wide line wraps.
        IDiffHost small = Ui.Landed(window.ShowDiffAsync(notes), "Notes.txt's diff open")!;
        DiffView few = OpenDiffs.ViewOf(small);
        Ui.Landed(() => few.Hunks.Count == 2, "Notes.txt's two changes");
        OpenDiffs.Banded(few, 2, "As a diff that fits its sides opened");
        Ui.ChooseFromMenu(few.SettingsButton, "Soft-Wrap");
        Wrapped(few, "Soft-Wrap chosen in a diff that fits its sides");
        OpenDiffs.Banded(few, 2, "Wrapped with nothing scrolled, in a diff that fits its sides");
        few.Right.Focus();
        Ui.Run(OpenDiffs.KeysOf(small), AppActions.SoftWrap);
        Ui.Settle();
        OpenDiffs.Banded(few, 2, "Unwrapped again with nothing scrolled, in a diff that fits its sides");
        small.Close();

        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Hunks.Count == 2, "Shop.cs's two changes");
        Assert.True(!view.SoftWrap && Unwrapped(view.Left) && Unwrapped(view.Right) && Sideways(view.Right), $"A diff opened with Soft-Wrap off in Settings is {Rows(view)}");

        // The Settings menu names Soft-Wrap's keys as the keymap gives them, a chord too.
        Shortcut wrapKeys = AppActions.Keymap().ShortcutsFor(AppActions.SoftWrap)[0];
        view.SettingsButton.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
        Ui.Settle();
        string? wrapShown = view.SettingsButton.ContextMenu!.Items.OfType<MenuItem>().First(i => i.Header as string == "Soft-Wrap")
            .GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText")?.Text;
        view.SettingsButton.ContextMenu.Close();
        Assert.True(wrapKeys.Second is not null && wrapShown == wrapKeys.Display().Shown,
            $"The diff's Settings menu shows '{wrapShown}' beside Soft-Wrap where the keymap gives it {wrapKeys.Display().Shown}, so a person reads no keys for it there");
        Ui.ChooseFromMenu(view.SettingsButton, "Soft-Wrap");
        Wrapped(view, "Soft-Wrap chosen in the diff's Settings menu");
        Faces(view, 0, "with nothing scrolled");
        OpenDiffs.Banded(view, 2, "Wrapped with nothing scrolled");
        view.Right.ScrollTo(new Vector(0, view.Right.HeightOf(view.Hunks[1].NewStart - 5)));
        Ui.Settle();
        Faces(view, 1, "with the right side scrolled to it");
        OpenDiffs.Banded(view, 2, "Wrapped, with the right side scrolled to its second change and its first out of sight", inSight: 1);
        view.Left.ScrollTo(new Vector(0, view.Left.HeightOf(view.Hunks[1].OldStart - 8)));
        Ui.Settle();
        Faces(view, 1, "with the left side scrolled to it");
        view.Right.ScrollTo(default);
        Ui.Settle();

        view.Right.Focus();
        Ui.Run(OpenDiffs.KeysOf(diff), AppActions.SoftWrap);
        Ui.Settle();
        OpenDiffs.Banded(view, 2, "Unwrapped by the Soft-Wrap action's keys with nothing scrolled");
        Assert.True(!view.SoftWrap && Unwrapped(view.Left) && Unwrapped(view.Right) && Sideways(view.Right), $"After the Soft-Wrap action's keys in a wrapped diff it is {Rows(view)}");
        Assert.False(window.Settings.DiffSoftWrap, "A diff's own Soft-Wrap changed Settings' choice for new diffs");
        diff.Close();

        // A new diff starts as Settings says; one already open stays as it is.
        window.ApplySettings(window.Settings with { DiffSoftWrap = true });
        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open again")!;
        view = OpenDiffs.ViewOf(diff);
        Wrapped(view, "Soft-wrap diffs and merges on in Settings as the diff opened");
        OpenDiffs.Banded(view, 2, "In a diff opened wrapped by Settings");
        window.ApplySettings(window.Settings with { DiffSoftWrap = false, OpenDiffsIn = Passenger.App.Settings.DiffPlace.Tab });
        Wrapped(view, "Settings' choice turned off while the diff was open");
        diff.Close();

        // The Commit window's tab, wrapped by its menu, stays wrapped as it takes the next file chosen there.
        window.Perform(AppActions.ShowCommit);
        ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "both files listed as changed");
        Ui.Click(Ui.Row(changes, window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Shop.cs")));
        Ui.Press(window, "ENTER");
        diff = OpenDiffs.Landed(window, "the Commit window's diff of Shop.cs");
        view = OpenDiffs.ViewOf(diff);
        Assert.False(view.SoftWrap, "The Commit window's diff opened wrapped with Soft-Wrap off in Settings");
        Ui.ChooseFromMenu(view.SettingsButton, "Soft-Wrap");
        Ui.DoubleClick(Ui.Row(changes, window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Notes.txt")));
        Ui.Settle();
        Assert.True(diff.Shown.Path == PathNames.Canonical(notes) && diff.View is { Hunks.Count: > 0 },
            $"The tab that follows the Commit window shows {diff.Shown.Path} ({(diff.View is { } taken ? $"{taken.Hunks.Count} changes" : "no view")}) after a double click on {notes}, "
            + $"{(changes.SelectedItem as CommitRow)?.Change.Name ?? "nothing"} chosen, the status bar saying '{window.Status}'");
        Wrapped(OpenDiffs.ViewOf(diff), "the wrapped tab taking Notes.txt");

        // Split, both groups' views of the tab wrap, and Soft-Wrap turned in one turns the other.
        Assert.True(window.Perform(AppActions.SplitRight), $"The diff's tab did not split: {window.Status}");
        Ui.Settle();
        DiffView[] both = [.. window.EditorArea.Groups.Select(g => g.Diff).OfType<DiffView>()];
        Assert.True(both.Length == 2 && both.All(v => v.SoftWrap && v.Left.SoftWrap && v.Right.SoftWrap),
            $"The wrapped diff tab split into {both.Length} views, wrapping: {string.Join(", ", both.Select(v => v.SoftWrap && v.Left.SoftWrap && v.Right.SoftWrap))}, where both groups wrap as the tab does");
        Ui.ChooseFromMenu(both[1].SettingsButton, "Soft-Wrap");
        Ui.Settle();
        Assert.True(both.All(v => !v.SoftWrap && !v.Left.SoftWrap && !v.Right.SoftWrap),
            $"Soft-Wrap turned off in one group of the split diff tab left the views wrapping: {string.Join(", ", both.Select(v => v.SoftWrap))}");
        diff.Close();

        string Shop() => "class Shop\n{\n" + string.Join('\n', fields) + "\n}\n";

        static bool Unwrapped(CodeEditor side) => !side.SoftWrap && side.RowsShown == side.Document.Snapshot.LineCount;

        static string Rows(DiffView view) => string.Join(", ", new[] { view.Left, view.Right }.Select(s =>
            $"{s.RowsShown} rows for {s.Document.Snapshot.LineCount} lines{(s.SoftWrap ? ", wrapping" : string.Empty)}{(Sideways(s) ? ", scrolling sideways" : string.Empty)}"));

        // Whether a side scrolls sideways, tried and put back.
        static bool Sideways(CodeEditor side)
        {
            Vector was = side.ScrollOffset;
            side.ScrollTo(new Vector(400, was.Y));
            bool moved = side.ScrollOffset.X > 0;
            side.ScrollTo(was);
            return moved;
        }

        static void Wrapped(DiffView view, string after)
        {
            Ui.Settle();
            Assert.True(view.SoftWrap && new[] { view.Left, view.Right }.All(s => s.SoftWrap && s.RowsShown > s.Document.Snapshot.LineCount && !Sideways(s)),
                $"After {after} the diff's sides are {Rows(view)}, where each wraps its wide line and none scrolls sideways");
        }

        // A change's first line stands at one height on both sides, in sight.
        static void Faces(DiffView view, int change, string when)
        {
            DiffHunk hunk = view.Hunks[change];
            double left = view.Left.HeightOf(hunk.OldStart) - view.Left.ScrollOffset.Y;
            double right = view.Right.HeightOf(hunk.NewStart) - view.Right.ScrollOffset.Y;
            Assert.True(Math.Abs(left - right) < 1 && left >= 0 && left < view.Left.Bounds.Height,
                $"Wrapped, {when}, change {change + 1} begins {left:0.#} down the left side and {right:0.#} down the right, of {view.Left.Bounds.Height:0.#}, so its lines no longer face each other");
        }
    }

    /// <summary>The wheel turned as far as it goes over either side of a diff stands the longer side's last line at its foot,
    /// never at the top of an empty pane, wherever the lines it alone has come in, and turned back leaves both at their
    /// tops.</summary>
    private void The_wheel_turned_to_the_end_over_either_side_of_a_diff_leaves_neither_past_what_both_have_shown()
    {
        (string Name, int Lines, int At, int Added)[] files = [("Within.txt", 8, 6, 200), ("Above.txt", 60, 0, 200), ("Below.txt", 8, 8, 200), ("Alike.txt", 200, 100, 1)];
        foreach ((string name, int lines, _, _) in files)
        {
            File.WriteAllLines(Path.Combine(folder, name), Kept(lines));
        }
        Git("add", "-A");
        Git("commit", "-q", "-m", "Lines");
        foreach ((string name, int lines, int at, int added) in files)
        {
            File.WriteAllLines(Path.Combine(folder, name), [.. Kept(lines)[..at], .. Enumerable.Range(1, added).Select(i => $"added {i}"), .. Kept(lines)[at..]]);
        }

        MainWindow window = Open();
        Ui.WaitFor(() => files.All(f => window.Vcs.Changes.Any(c => c.Name == f.Name)), "the changed files listed");
        foreach ((string name, _, _, _) in files)
        {
            IDiffHost diff = Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(Path.Combine(folder, name))), $"{name}'s diff open")!;
            Ui.WaitFor(() => diff.View?.Hunks.Count == 1, $"{name}'s one difference");
            DiffView view = OpenDiffs.ViewOf(diff);
            OpenDiffs.TurnedToTheEnds(name, [view.Left, view.Right], longest: view.Right);
            diff.Close();
        }

        static string[] Kept(int lines) => [.. Enumerable.Range(1, lines).Select(i => $"line {i}")];
    }

    /// <summary>A diff reads as the editor does: both sides open at the editor's font size and line spacing, follow a change
    /// to them while the diff is open, and with Settings' wheel zoom on, a turn of the wheel with the command key over a
    /// side makes the text bigger, in every editor, as over a file's tab.</summary>
    private void A_diffs_sides_take_the_editors_font_size_and_spacing_follow_a_change_and_zoom_with_the_wheel(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { EditorFontSize = 18, EditorLineSpacing = 1.5 });
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(window.EditorArea.Active!.Path), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Settle();
        string Sides() => $"left {view.Left.FontSize} pt × {view.Left.LineSpacing}, right {view.Right.FontSize} pt × {view.Right.LineSpacing}";
        Assert.True(view.Left.FontSize == 18 && view.Right.FontSize == 18 && view.Left.LineSpacing == 1.5 && view.Right.LineSpacing == 1.5,
            $"The diff opened at {Sides()} where the editor's text is 18 pt × 1.5");

        window.ApplySettings(window.Settings with { EditorFontSize = 20, EditorLineSpacing = 1.2 });
        Ui.Settle();
        Assert.True(view.Left.FontSize == 20 && view.Right.FontSize == 20 && view.Left.LineSpacing == 1.2 && view.Right.LineSpacing == 1.2,
            $"The open diff stayed at {Sides()} as the editor's text went to 20 pt × 1.2");

        window.ApplySettings(window.Settings with { WheelZoom = true });
        Ui.Settle();
        Window shown = (Window)TopLevel.GetTopLevel(view.Left)!;
        Point over = view.Left.TranslatePoint(new Point(view.Left.Bounds.Width / 2, view.Left.Bounds.Height / 2), shown)!.Value;
        shown.MouseWheel(over, new Vector(0, 1), OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control);
        Ui.Settle();
        Assert.True(view.Left.FontSize == 21 && view.Right.FontSize == 21 && editor.FontSize == 21,
            $"A zooming turn of the wheel over the diff left it at {Sides()} and the file's editor at {editor.FontSize} pt, where both go to 21 pt");
        diff.Close();
    }

    /// <summary>Go to Declaration on a diff's side of a file no tab shows goes where it goes from the file's own editor: the
    /// file is opened at the diff's caret and the caret goes on to the declaration of the name it was on.</summary>
    private void Go_to_Declaration_on_a_diffs_side_of_a_file_no_tab_shows_goes_to_the_declaration()
    {
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        // A project of its own, so the C# language server reads Shop.cs.
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Library());
        MainWindow window = Ui.OpenFolder(folder);
        Ui.Settle();
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs, which no tab shows")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        int use = view.Right.Document.Snapshot.ToString().IndexOf("count +=", StringComparison.Ordinal);
        view.Right.Focus();
        view.Right.GoTo(view.Right.Document.Snapshot.GetPosition(use + 2));
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff's side of the file to have the keys");
        Ui.Press(OpenDiffs.KeysOf(diff), Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active is { Diff: null } file && PathNames.Same(file.Path, shop) && window.EditorArea.CodeEditor.CaretPosition.Line == 2,
            () => $"Go to Declaration on count in the diff to land at its declaration on Shop.cs's line 3, where {window.EditorArea.Active?.Title} is shown, "
                + $"its caret on line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}, the status bar saying {window.Status}");
        window.Close();
    }

    /// <summary>A diff's side of a file no tab shows is the file's own text: what is typed there reaches the disk as the diff
    /// closes, as an edit in the file's own editor is saved; and a diff made before the file is opened shows the very text
    /// the file's tab then edits.</summary>
    private void A_diffs_side_of_a_file_no_tab_shows_takes_typing_saved_as_the_files_own_edit(SharedScope scope)
    {
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        string changed = Original.Replace("count++", "count += 2", StringComparison.Ordinal);
        File.WriteAllText(shop, changed);
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        Ui.Settle();
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs, which no tab shows")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.True(view.IsEditable && !view.Right.IsReadOnly, "The diff's side of Shop.cs, which no tab shows, is read-only");
        view.Right.Focus();
        view.Right.GoTo(new TextPosition(4, 4));
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff's side of the file to have the keys");
        OpenDiffs.KeysOf(diff).KeyTextInput("public ");
        Ui.Settle();
        string typed = changed.Replace("    void Add()", "    public void Add()", StringComparison.Ordinal);
        Assert.Equal(typed, view.Right.Document.Snapshot.ToString());
        diff.Close();
        Ui.WaitFor(() => File.ReadAllText(shop) == typed, () => $"what was typed in the diff on disk once it closed, where Shop.cs reads [{File.ReadAllText(shop)}]");

        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs again, which no tab shows")!;
        TextDocument side = OpenDiffs.ViewOf(diff).Right.Document;
        window.OpenFile(shop);
        Ui.Settle();
        Assert.True(ReferenceEquals(side, window.EditorArea.Active?.Text), "The diff made before Shop.cs was opened shows a text other than the one its tab edits");
        diff.Close();
    }

    /// <summary>The IDE's keys work in a diff's window as in the main one, the diff keeping its own: Find Action opens over
    /// it and Escape closes that first, the keys back on the file's side; F7 is still the diff's next difference; an
    /// editor's key goes to the side with the keys, not to the main window's editor; and Escape then closes the window.
    /// Diffs are set to open in a window of their own, the window being what this holds of.</summary>
    private void The_IDEs_keys_work_in_a_diffs_window_on_the_side_with_them_and_Escape_still_closes_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        editor.GoTo(new TextPosition(0, 0));
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        DiffWindow diff = Assert.IsType<DiffWindow>(Ui.Landed(opening, "the diff open"));
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");

        Ui.Run(diff, AppActions.FindAction);
        Control popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        Assert.True(diff.GetVisualDescendants().Contains(popup), "Find Action, pressed in the diff's window, opened over the main window");
        Ui.Press(diff, "ESCAPE");
        Assert.False(window.IsPopupOpen, "Escape left Find Action open over the diff");
        Assert.True(diff.IsVisible, "Escape closed the diff along with Find Action over it");
        Assert.True(view.Right.IsFocused, "Find Action, closed, left the diff's keys away from the file's side");

        Ui.Press(diff, "F7");
        Assert.Equal(2, view.Right.CaretPosition.Line);

        Ui.Run(diff, EditorActions.Duplicate);
        Assert.Equal("class Shop\n{\n    long int count;\n    long int count;\n\n    void Add() { count++; }\n}\n", Text(window));
        Assert.Equal(new TextPosition(0, 0), editor.CaretPosition);

        Ui.Press(diff, "ESCAPE");
        Assert.False(diff.IsVisible, "Escape, with nothing over the diff, left its window open");
    }

    /// <summary>Jump to Source goes from a diff to its file: F4 on the file's side opens it in the main window at the caret,
    /// the file shown in front of the diff; F4 on the last commit's side lands on the line that one stands at now, past
    /// the lines put in above it; and the diff's toolbar names it with its key.</summary>
    private void F4_in_a_diff_opens_its_file_at_the_carets_line_from_either_side(SharedScope scope)
    {
        TestFolders.Write(folder, "Notes.txt", "notes\n");
        TestFolders.Write(folder, "Shop.cs", "// One\n// Two\n" + Original);
        MainWindow window = OpenOrSwitch(scope);
        string shop = window.EditorArea.Active!.Path;
        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        Ui.Settle();

        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");
        Button jump = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DiffJumpToSource);
        Assert.Equal("Jump to Source (F4)", Ui.WordsOf(jump, ToolTip.TipProperty));
        view.Right.GoTo(new TextPosition(4, 4));
        Ui.Press(OpenDiffs.KeysOf(diff), "F4");
        Assert.True(OpenDiffs.Shown(window) is null && window.Frontmost == window, "Jump to Source left the diff in front of the file it opened");
        Assert.True(window.EditorArea.Active?.Path == shop, $"Jump to Source opened {window.EditorArea.Active?.Path}, not the diff's file");
        Assert.Equal(new TextPosition(4, 4), window.EditorArea.CodeEditor.CaretPosition);

        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        Ui.Settle();
        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open again")!;
        view = OpenDiffs.ViewOf(diff);
        view.Left.Focus();
        view.Left.GoTo(new TextPosition(2, 4));
        Ui.Press(OpenDiffs.KeysOf(diff), "F4");
        Assert.True(OpenDiffs.Shown(window) is null && window.Frontmost == window, "Jump to Source from the last commit's side left the diff in front of the file it opened");
        Assert.True(window.EditorArea.Active?.Path == shop && window.EditorArea.CodeEditor.CaretPosition.Line == 4,
            $"F4 on the last commit's line 3 went to line {window.EditorArea.CodeEditor.CaretPosition.Line + 1} of {window.EditorArea.Active?.Path}, not to line 5 of Shop.cs, where it stands now");
    }

    /// <summary>A diff's Next Difference is F7 everywhere and F8 too off the Mac, as Rider's Visual Studio keymap binds them
    /// there, Shift with either going back; the Mac's keymap leaves F8 to the IDE.</summary>
    private void A_diffs_next_and_previous_difference_are_F7_and_F8_off_the_Mac_and_F7_alone_on_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        editor.GoTo(new TextPosition(4, 4));
        window.KeyTextInput("public ");
        window.Perform(AppActions.Save);
        editor.GoTo(new TextPosition(0, 0));
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        TopLevel keys = OpenDiffs.KeysOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");
        Assert.Equal([2, 4], view.Hunks.Select(h => h.NewStart));
        Assert.Equal(2, view.Right.CaretPosition.Line);

        view.Right.GoTo(new TextPosition(0, 0));
        Ui.Press(keys, "F7");
        Assert.Equal(2, view.Right.CaretPosition.Line);
        Ui.Press(keys, "F8");
        if (OperatingSystem.IsMacOS())
        {
            Assert.True(view.Right.CaretPosition.Line == 2, "F8 stepped in a diff on the Mac, whose keymap leaves it to the IDE");
        }
        else
        {
            Assert.True(view.Right.CaretPosition.Line == 4, $"F8 left a diff's caret on line {view.Right.CaretPosition.Line + 1}, not at the next difference");
            Ui.Press(keys, "shift F8");
            Assert.True(view.Right.CaretPosition.Line == 2, $"Shift+F8 left a diff's caret on line {view.Right.CaretPosition.Line + 1}, not at the previous difference");
        }
        diff.Close();
    }

    private void A_closed_diff_is_let_go_by_the_open_file_it_showed(MainWindow window)
    {
        WeakReference<DiffView> closed = DiffAndClose(window);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(closed.TryGetTarget(out _), "The closed diff (its editors and the last commit's text) is still alive, held by the open file it showed");
    }

    /// <summary>A diff's window outlives its file's tab, holding the file open while it edits it: diffs are set to open in
    /// a window of their own, as a tab closes with its file's last tab.</summary>
    private void An_edit_in_a_diffs_window_after_the_files_tab_closed_is_saved_with_the_others_and_as_the_window_closes(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        string shop = window.EditorArea.Active!.Path;
        Task<IDiffHost?> opening = window.ShowDiffAsync(shop);
        DiffWindow diff = Assert.IsType<DiffWindow>(Ui.Landed(opening, "the diff open"));

        window.Perform(AppActions.CloseTab);
        Ui.Settle();
        Assert.Null(window.EditorArea.Active);
        CodeEditor right = OpenDiffs.ViewOf(diff).Right;
        right.Focus();
        right.GoTo(new TextPosition(4, 4));
        diff.KeyTextInput("public ");
        Ui.Settle();
        Assert.Contains("    public void Add()", right.Document.Snapshot.ToString(), StringComparison.Ordinal);

        window.Perform(AppActions.SaveAll);
        Assert.Contains("    public void Add()", File.ReadAllText(shop), StringComparison.Ordinal);
        right.GoTo(new TextPosition(2, 4));
        diff.KeyTextInput("long ");
        diff.Close();
        Ui.Settle();
        Assert.Contains("    long int count;", File.ReadAllText(shop), StringComparison.Ordinal);
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path == shop);
    }

    private void A_click_on_a_change_bar_shows_what_the_lines_were_and_rolls_them_back(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(4, 4));
        window.KeyTextInput("public ");
        Ui.Landed(() => Marks(window).Count == 1, "a change bar on line 5");

        Ui.Click(editor, editor.GutterColumnPoint(editor.Gutter!.Changes, 4), settle: false);
        Ui.Landed(() => window.Popup is ChangePopup, "the change's popup");
        ChangePopup popup = (ChangePopup)window.Popup!;
        Assert.Equal("    void Add() { count++; }", popup.Before);
        // The bar's click is the change's, not a breakpoint's.
        Assert.Empty(window.Debugger.Breakpoints.In(window.EditorArea.Active!.Path));

        Avalonia.Controls.Button rollback = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup)
            .OfType<Avalonia.Controls.Button>()
            .First(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Rollback");
        Ui.Click(rollback, settle: false);
        Ui.Landed(() => Text(window) == Original, "the line as committed");
        Assert.False(window.IsPopupOpen);
    }

    private void Typing_in_a_20000_line_file_rewritten_since_the_last_commit_moves_its_bars_and_a_bar_opens_its_change_at_once()
    {
        // A generated file of 20,000 lines, every twelfth line of it generated anew since the last commit: 1,667 changes.
        string generated = Path.Combine(folder, "Generated.txt");
        string[] lines = [.. Enumerable.Range(0, 20000).Select(i => $"    int value{i} = {i};")];
        File.WriteAllText(generated, string.Join("\n", lines) + "\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Generated");
        File.WriteAllText(generated, string.Join("\n", lines.Select((l, i) => i % 12 == 5 ? l.Replace(";", " + 1;", StringComparison.Ordinal) : l)) + "\n");
        MainWindow window = Open();
        window.OpenFile(generated);
        CodeEditor editor = window.EditorArea.CodeEditor;
        VcsController vcs = window.Vcs;
        Ui.Landed(() => Marks(window).Count == 1667, "a bar for each line generated anew");

        // Typed in, the file is compared again with the last commit off the window's thread, in a few copies' memory.
        editor.GoTo(new TextPosition(0, 4));
        window.KeyTextInput("const ");
        Ui.Landed(() => Marks(window).Count == 1668, "a bar for the first line typed in");
        editor.GoTo(new TextPosition(8, 4));
        window.KeyTextInput("const ");
        Ui.Landed(() => Marks(window).Count == 1669, "a bar for the second line typed in");
        Assert.Equal([new ChangeMark(0, 1, ChangeMarkKind.Modified), new ChangeMark(5, 1, ChangeMarkKind.Modified), new ChangeMark(8, 1, ChangeMarkKind.Modified)], Marks(window).Take(3));
        Assert.True(vcs.LargestComparison < 16_000_000, $"Comparing the file with the last commit took {vcs.LargestComparison / 1e6:F0} MB");
        // A key's comparison takes the earlier one's lines: a reference a line, its search's room and 1,669 bars, never the text copied and split.
        Assert.True(vcs.LastComparison < 64 * lines.Length,
            $"Comparing the file with the last commit after a key took {vcs.LastComparison / 1024} KB, {vcs.LastComparison / lines.Length} bytes a line: each key copied the file and split it again");
        TestContext.Current.TestOutputHelper?.WriteLine($"The comparison after a key took {vcs.LastComparison / 1024} KB, {vcs.LastComparison / lines.Length} bytes a line; the largest {vcs.LargestComparison / 1024} KB");

        // A click on a bar opens what the lines were from the comparison its bars came from: nothing is compared again.
        int comparisons = vcs.Comparisons;
        Ui.Settle();
        Avalonia.Point at = editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Changes, 8), window)!.Value;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        // Pressed raw: Ui.Click's look at the frame before it would count among what the click allocated.
        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        long clicked = GC.GetAllocatedBytesForCurrentThread() - allocated;
        ChangePopup popup = Assert.IsType<ChangePopup>(window.Popup);
        Assert.Equal("    int value8 = 8;", popup.Before);
        Assert.True(clicked < 4_000_000, $"Opening the bar's popup took {clicked / 1e6:F0} MB on the window's thread");
        Assert.True(vcs.Comparisons == comparisons, $"Opening the bar's popup compared the file {vcs.Comparisons - comparisons} times again");

        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<Avalonia.Controls.Button>()
            .First(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Show Diff"), settle: false);
        IDiffHost diff = OpenDiffs.Landed(window, "the diff from the change bar's popup");
        Assert.Equal(1669, OpenDiffs.ViewOf(diff).Hunks.Count);
        Assert.True(vcs.Comparisons == comparisons, $"Show Diff compared the file {vcs.Comparisons - comparisons} times again");
        diff.Close();

        editor.GoTo(new TextPosition(0, 0));
        window.Perform(AppActions.RollbackLines);
        Assert.StartsWith("    int value0 = 0;\n    int value1 = 1;\n", Text(window), StringComparison.Ordinal);
        Assert.True(vcs.Comparisons == comparisons, $"Rollback Lines compared the file {vcs.Comparisons - comparisons} times again");
        Ui.Landed(() => Marks(window).Count == 1668, "the rolled back line's bar gone");
        window.Close();
    }

    /// <summary>A submodule whose own files alone changed (a file it does not track put in it) has nothing to commit here:
    /// the Commit window lists it with no box, saying why, and leaves it out; a commit of it is refused, and Rollback leaves
    /// it as it is, each saying why. Once its commit moves it is offered and committed, and its commit moved again is rolled
    /// back by checking the recorded one out in it, the file it does not track kept.</summary>
    private void A_submodule_whose_own_files_alone_changed_is_not_offered_for_commit_and_one_whose_commit_moved_is()
    {
        string library = TestFolders.Create("git-library-");
        File.WriteAllText(Path.Combine(library, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(library);
        Git("-c", "protocol.file.allow=always", "submodule", "add", "-q", library, "lib");
        Git("commit", "-q", "-m", "Lib");
        string lib = Path.Combine(folder, "lib");
        File.WriteAllText(Path.Combine(lib, "Notes.txt"), "notes\n");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        const string Why = "lib is a submodule: its own untracked files are committed in it, not here";

        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib"), "lib listed as changed");
        CommitRow content = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib");
        Assert.False(content.CanChoose, "lib, with only a file it does not track, is offered for commit");
        Assert.Equal(Why, content.Change.Uncommittable?.English);
        Assert.Equal(["Shop.cs"], commit.Chosen.Select(c => c.Name));
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Why && t.IsEffectivelyVisible);

        CommitResult refused = Ui.Landed(window.Vcs.CommitAsync([content.Change], "Lib's notes", amend: false, push: false), "the commit's answer");
        Assert.Equal(Why, refused.Commit.Message);
        VcsOutcome left = Ui.Landed(window.Vcs.RollbackAsync([content.Change]), "the rollback's answer");
        Assert.Equal("lib was left as it is: a submodule's own changes are rolled back in it", left.Message);
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Rollback deleted the submodule's own file");

        Library("Lib's own");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose && r.IsChosen), "lib offered and chosen once its commit moved");
        commit.Message = "Lib moved";
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit"), window.Status);
        string moved = TestGit.Run(lib, "rev-parse", "HEAD").Trim();
        Assert.Equal(moved, Git("rev-parse", "HEAD:lib").Trim());
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().SingleOrDefault() is { CanChoose: false, Change.Name: "lib" }, "lib alone listed again, its untracked file left");

        Library("Again");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose), "lib offered once its commit moved again");
        VcsOutcome back = Ui.Landed(window.Vcs.RollbackAsync([commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib").Change]), "the rollback's answer");
        Assert.True(back.Succeeded, back.Message);
        Assert.Equal(moved, TestGit.Run(lib, "rev-parse", "HEAD").Trim());
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Rollback deleted the submodule's own file");
        window.Close();

        // A commit in the submodule, whose clone has no author of its own, then the window told of it.
        void Library(string message)
        {
            TestGit.Run(lib, "-c", "user.name=Passenger Tests", "-c", "user.email=tests@passenger.invalid", "commit", "-q", "--allow-empty", "-m", message);
            Task reading = window.Vcs.RefreshAsync();
            Ui.Landed(() => reading.IsCompleted, "Git read again");
        }
    }

    /// <summary>A save among 5,000 tags costs the UI thread what one among 5 does, the least of three saves each: Git's
    /// refs are not read for a save, which leaves the history where it was.</summary>
    private void A_save_among_five_thousand_tags_allocates_on_the_ui_thread_what_one_among_five_does_and_reads_no_ref()
    {
        string many = PathNames.Canonical(TestFolders.Create("git-tags-"));
        try
        {
            TestFolders.Prepare(() =>
            {
                File.WriteAllText(Path.Combine(many, "Shop.cs"), Original);
                TestGit.Init(many);
            }, many);
            (long few, int fewReads) = Saves(PathNames.Canonical(folder), 5);
            (long lots, int lotsReads) = Saves(many, 5000);
            TestContext.Current.TestOutputHelper?.WriteLine($"A save allocated {few / 1024:N0} KB on the UI thread among 5 tags, {lots / 1024:N0} KB among 5,000");
            Assert.True(fewReads == 0 && lotsReads == 0, $"Three saves read Git's refs {fewReads} times among 5 tags and {lotsReads} among 5,000, where a save leaves the history as it was");
            Assert.True(lots - few < 32 * 1024,
                $"A save among 5,000 tags allocated {lots / 1024:N0} KB on the UI thread against {few / 1024:N0} KB among 5: a save costs the window the repository's refs");
        }
        finally
        {
            TestFolders.Delete(many);
        }

        // The least a save of Shop.cs allocates on the UI thread from the key to its last read landed, and how often Git's
        // refs were read meanwhile.
        static (long Least, int Reads) Saves(string root, int tags)
        {
            string head = TestGit.Run(root, "rev-parse", "HEAD").Trim();
            string stream = string.Concat(Enumerable.Range(0, tags).Select(i => $"reset refs/tags/tag{i:0000}\nfrom {head}\n\n"));
            ChildResult made = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["fast-import", "--quiet"], root), stream,
                TimeSpan.FromMinutes(1).Scaled())), "git fast-import", TimeSpan.FromMinutes(1) + TestFolders.Spare);
            Assert.True(made.Succeeded, $"git fast-import made no {tags} tags: {made.Error}");
            MainWindow window = Ui.OpenFolder(root, languageServer: false);
            window.OpenFile(Path.Combine(root, "Shop.cs"));
            window.Perform(AppActions.ShowGit);
            window.Perform(AppActions.FocusEditor);
            Ui.Settle();
            bool heard = false;
            window.FolderWatcher!.Changed += (_, changes) => heard |= changes.Paths.Any(p => Path.GetFileName(p) == "Shop.cs");
            int reads = 0;
            void Started(object? sender, ChildStart start)
            {
                if (start.Command.Contains("for-each-ref", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref reads);
                }
            }
            long least = long.MaxValue;
            ChildProcesses.Started += Started;
            try
            {
                for (int save = 0; save < 3; save++)
                {
                    Ui.Settle();
                    heard = false;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
                    window.KeyTextInput("// ");
                    window.Perform(AppActions.Save);
                    Ui.WaitFor(() => heard, "the folder watcher to hear of the save");
                    Ui.Settle();
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                }
            }
            finally
            {
                ChildProcesses.Started -= Started;
            }
            Assert.Equal(tags, TestGit.Run(root, "tag", "--list").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
            window.Close();
            return (least, reads);
        }
    }

    private void Commit_and_stash_are_off_while_one_runs_so_a_second_press_makes_no_second()
    {
        MainWindow window = Open();
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// more\n");
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Shop.cs"), "Shop.cs listed");
        commit.Message = "More";
        Ui.Settle();
        Avalonia.Controls.Button[] buttons = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(commit).OfType<Avalonia.Controls.Button>()
            .Where(b => b.Content is "Commit" or "Commit and Push…")];
        Assert.Equal(2, buttons.Length);
        Assert.All(buttons, b => Assert.True(b.IsEnabled));

        // Pressed twice, as a double-click does; the pre-commit hook holds the commit until the second press is made.
        string go = Path.Combine(folder, ".git", "go");
        HoldCommits(go);
        Avalonia.Controls.Button press = buttons.First(b => b.Content is "Commit");
        try
        {
            Ui.Click(press, settle: false);
            Assert.All(buttons, b => Assert.False(b.IsEnabled, "A commit can be pressed again while one runs"));
            // Raised, not clicked: a pointer never reaches a button that is off, and this checks its handler refuses too.
#pragma warning disable RS0030
            press.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
#pragma warning restore RS0030
            Assert.True(window.Status?.StartsWith("Already under way: Committing 1 file", StringComparison.Ordinal) == true,
                $"A second press while the commit runs should be told it is under way, but the status bar says: {window.Status}");
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
        Ui.Landed(() => window.Vcs.Changes.Count == 0 && window.Status?.StartsWith("1 file committed", StringComparison.Ordinal) == true, $"the commit ({window.Status})");
        Assert.Equal("2", Git("rev-list", "--count", "HEAD").Trim());
        // Git reads what the commit did (slower on Windows) before it takes another change; one asked for meanwhile is refused.
        Ui.Landed(() => !window.Vcs.IsBusy, "the commit's end");

        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// stashed\n");
        commit.Message = "Not now";
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Later";
        Task first = stash.SubmitAsync();
        Task second = stash.SubmitAsync();
        Assert.All(buttons, b => Assert.False(b.IsEnabled, "A commit can be pressed while a stash runs"));
        Ui.Landed(() => first.IsCompleted && second.IsCompleted, "the stash made");
        Assert.Null(stash.Problem);
        Assert.Single(Git("stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        window.Close();
    }

    /// <summary>Gives the repository a pre-commit hook that holds each commit until <paramref name="go"/> is there, a minute
    /// at most, so a commit is surely under way while a test acts.</summary>
    private void HoldCommits(string go)
    {
        string hook = Path.Combine(folder, ".git", "hooks", "pre-commit");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        // Git runs a hook in the working tree's top folder, so the path from there is the hook's on every system.
        string wait = Path.GetRelativePath(folder, go).Replace('\\', '/');
        File.WriteAllText(hook, $"#!/bin/sh\ni=0\nwhile [ ! -f '{wait}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Shows the open file's diff, typed in on its right side, and closes it: the diff gone, held by nothing here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<DiffView> DiffAndClose(MainWindow window)
    {
        Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;
        Task<IDiffHost?> opening = window.ShowDiffAsync(file.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Same(file.Text, view.Right.Document);
        view.Right.Focus();
        OpenDiffs.KeysOf(diff).KeyTextInput("// ");
        Ui.Landed(() => view.Hunks.Count == 1, "the difference typed");
        diff.Close();
        Ui.Settle();
        OpenDiffs.None(window, "Closed, the diff stayed");
        return new WeakReference<DiffView>(view);
    }
}
