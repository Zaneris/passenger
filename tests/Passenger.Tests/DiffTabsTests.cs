using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Diffs as tabs of the editors, as Settings' Open diffs in chooses: Show Diff from the Commit window (Enter or a
/// double-click on a row) opens a tab titled as its window would be and no window, asked again it shows the same tab, and
/// the tab is no file's own; its file's side edits the file, which Save from the tab writes; it steps and puts changes
/// back; it goes with its file's tab; it splits and moves to a window of its own, and the folder opens again without it;
/// and a change of the setting moves the diffs open; the Commit window's tab follows the file chosen there until kept.</summary>
public sealed class DiffTabsTests : IClassFixture<DiffTabsTests.Template>, IDisposable
{
    private const string Original = "class Shop\n{\n    int count;\n\n    void Add() { count++; }\n}\n";

    private readonly Template template;
    private readonly string folder = TestFolders.Create("diff-tabs-");
    private readonly string state = TestFolders.Create("diff-tabs-state-");

    public DiffTabsTests(Template template)
    {
        this.template = template;
        TestFolders.Prepare(() => template.CopyTo(folder), folder);
    }

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(state);
    }

    /// <summary>Holds one window shared across compatible steps, closing it before deleting any step's folder.</summary>
    private sealed class SharedScope(Template template) : IDisposable
    {
        private readonly List<DiffTabsTests> created = [];
        private readonly List<string> extraFolders = [];

        public MainWindow? Window { get; set; }

        public AppSettings Defaults { get; set; } = new();

        public void Step(string name, Action<DiffTabsTests> run) =>
            Flow.Step(name, () =>
            {
                DiffTabsTests instance = new(template);
                created.Add(instance);
                run(instance);
            });

        public string Track(string path)
        {
            extraFolders.Add(path);
            return path;
        }

        public void Dispose()
        {
            if (Window is { } window)
            {
                window.ApplySettings(Defaults);
                window.Close();
                Window = null;
            }
            foreach (string extra in extraFolders)
            {
                TestFolders.Delete(extra);
            }
            foreach (DiffTabsTests instance in created)
            {
                instance.Dispose();
            }
        }
    }

    /// <summary>Diff tabs as one flow, each step on its own repository folder: a tab from the Commit window titled as
    /// its window, following the file chosen until kept, opening at its first change and keeping its place, its edits
    /// saved, Rollback Lines at its caret, its strip dragged and the merge's, split, moved to a window and left out of
    /// the kept tabs, moved by Settings' Open Diffs In, searched by Find, brought back by Back and Reopen, and let go
    /// once closed.</summary>
    [AvaloniaFact]
    public void A_diff_opens_in_a_tab_that_follows_the_Commit_window_saves_its_edits_and_lets_go_once_closed()
    {
        using (SharedScope scope = new(template))
        {
            scope.Step("show Diff from the Commit window opens a tab of the editors titled as its window and no window", t => t.Show_Diff_from_the_Commit_window_opens_a_tab_of_the_editors_titled_as_its_window_and_no_window(scope));
            scope.Step("the Commit windows diff tab follows the file chosen there until it is kept", t => t.The_Commit_windows_diff_tab_follows_the_file_chosen_there_until_it_is_kept(scope));
            scope.Step("a diff git is slow over answers in its place at once and what was asked last is what comes there", t => t.A_diff_git_is_slow_over_answers_in_its_place_at_once_and_what_was_asked_last_is_what_comes_there(scope));
            scope.Step("Problems lists the problems of a diffs file whether a tab shows the file or none does and follows the file the diffs tab takes", t => t.Problems_lists_the_problems_of_a_diffs_file_whether_a_tab_shows_the_file_or_none_does_and_follows_the_file_the_diffs_tab_takes(scope));
            scope.Step("a step past the Commit windows diffs last change goes on into the next changed file there", t => t.A_step_past_the_Commit_windows_diffs_last_change_goes_on_into_the_next_changed_file_there(scope));
            scope.Step("a diff opens at its first change far down keeps its place as its tab comes back and a step arrives at the other files change", t => t.A_diff_opens_at_its_first_change_far_down_keeps_its_place_as_its_tab_comes_back_and_a_step_arrives_at_the_other_files_change(scope));
            scope.Step("an edit in a diff tab is saved to the file from the tab and closing the files tab closes the diff", t => t.An_edit_in_a_diff_tab_is_saved_to_the_file_from_the_tab_and_closing_the_files_tab_closes_the_diff(scope));
            scope.Step("rollback lines in the commit windows diff puts back the change at the caret and the arrows tip names its keys", t => t.Rollback_lines_in_the_commit_windows_diff_puts_back_the_change_at_the_caret_and_the_arrows_tip_names_its_keys(scope));
            scope.Step("a drag on the strip between a diffs sides or a merges panes moves the two it divides and its arrows still take a press", t => t.A_drag_on_the_strip_between_a_diffs_sides_or_a_merges_panes_moves_the_two_it_divides_and_its_arrows_still_take_a_press(scope));
            scope.Step("open diffs in on Settings Version Control page moves the diffs open between a window and a tab", t => t.Open_diffs_in_on_Settings_Version_Control_page_moves_the_diffs_open_between_a_window_and_a_tab(scope));
            scope.Step("find in a diff tab searches the side with the caret marking the other and find next steps through it", t => t.Find_in_a_diff_tab_searches_the_side_with_the_caret_marking_the_other_and_find_next_steps_through_it(scope));
            scope.Step("back returns to the diff tab a file was opened from and reopen closed tab brings a closed diff tab back", t => t.Back_returns_to_the_diff_tab_a_file_was_opened_from_and_reopen_closed_tab_brings_a_closed_diff_tab_back(scope));
            scope.Step("a closed diff tab kept to open again holds none of its texts nor its closed file", t => t.A_closed_diff_tab_kept_to_open_again_holds_none_of_its_texts_nor_its_closed_file(scope));
        }
        Flow.StepApart("a diff tab splits moves to a window of its own jumps to its file and is left out of the folders kept tabs", () => new DiffTabsTests(template),
            t => t.A_diff_tab_splits_moves_to_a_window_of_its_own_jumps_to_its_file_and_is_left_out_of_the_folders_kept_tabs());
    }

    /// <summary>The Commit window's diff opens with its sides as wide as each other; a drag on the strip between them, where
    /// it has no button, moves where they divide, the strip as wide as it was, down to the least a side keeps; a band's arrow
    /// on the strip still takes a press. In the merge window a drag on either strip moves the two panes it divides alone
    /// (#2418).</summary>
    private void A_drag_on_the_strip_between_a_diffs_sides_or_a_merges_panes_moves_the_two_it_divides_and_its_arrows_still_take_a_press(SharedScope scope)
    {
        MainWindow window = Open(scope);
        DiffView view = Assert.IsType<DiffView>(DiffFromCommit(window, byEnter: true).View);
        Ui.Settle();
        DiffStrip strip = view.GetVisualDescendants().OfType<DiffStrip>().Single();
        (double left, double right, double across) = (view.Left.Bounds.Width, view.Right.Bounds.Width, strip.Bounds.Width);
        Assert.True(Math.Abs(left - right) < 1, $"The diff opened with its sides {left:N0} and {right:N0} wide");
        Ui.Drag(window, Below(strip, window), Below(strip, window) - new Vector(150, 0));
        Assert.True(Math.Abs(view.Left.Bounds.Width - (left - 150)) <= 1 && Math.Abs(view.Right.Bounds.Width - (right + 150)) <= 1,
            $"A drag of 150 on the strip left the sides {view.Left.Bounds.Width:N0} and {view.Right.Bounds.Width:N0} wide, from {left:N0} and {right:N0}");
        Assert.Equal(across, strip.Bounds.Width);
        Ui.Drag(window, Below(strip, window), Below(strip, window) - new Vector(5000, 0));
        Assert.Equal(DiffLines.LeastPane, view.Left.Bounds.Width, 1);

        Button arrow = strip.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == "Roll back change 2 to HEAD");
        Ui.Click(arrow);
        Ui.Landed(() => view.Hunks.Count == 1, "the second change rolled back by its arrow on the strip");
        window.EditorArea.SaveAll();

        // A conflict on the count's type: main made it long, feature short.
        string conflict = scope.Track(TestFolders.Create("diff-tabs-conflict-"));
        template.CopyTo(conflict);
        File.Copy(Path.Combine(folder, "Shop.cs"), Path.Combine(conflict, "Shop.cs"), overwrite: true);
        TestGit.Run(conflict, "commit", "-q", "-am", "Long");
        TestGit.Run(conflict, "switch", "-q", "-c", "feature", "HEAD~1");
        File.WriteAllText(Path.Combine(conflict, "Shop.cs"), Original.Replace("int count", "short count", StringComparison.Ordinal));
        TestGit.Run(conflict, "commit", "-q", "-am", "Short");
        TestGit.Run(conflict, "switch", "-q", "main");
        CancellationToken cancel = TestContext.Current.CancellationToken;
        ChildResult merged = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["merge", "feature"], conflict), limit: TimeSpan.FromMinutes(1), cancel: cancel), cancel),
            "git merge feature");
        Assert.False(merged.Succeeded, "The merge was to stop for its conflict");
        window = Open(scope, conflict);
        Task<bool> merging = window.MergeAsync(Path.Combine(window.Folder!, "Shop.cs"));
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        Ui.Settle();
        CodeEditor[] panes = [merge.View.Left, merge.View.Result, merge.View.Right];
        DiffStrip[] strips = [.. merge.View.GetVisualDescendants().OfType<DiffStrip>().OrderBy(s => s.TranslatePoint(default, merge.View)!.Value.X)];
        double[] widths = [.. panes.Select(p => p.Bounds.Width)];
        Ui.Drag(merge, Below(strips[0], merge), Below(strips[0], merge) - new Vector(60, 0));
        Assert.Equal([widths[0] - 60, widths[1] + 60, widths[2]], panes.Select(p => Math.Round(p.Bounds.Width, 1)), new WidthComparer());
        widths = [.. panes.Select(p => p.Bounds.Width)];
        Ui.Drag(merge, Below(strips[1], merge), Below(strips[1], merge) + new Vector(80, 0));
        Assert.Equal([widths[0], widths[1] + 80, widths[2] - 80], panes.Select(p => Math.Round(p.Bounds.Width, 1)), new WidthComparer());
        window.Confirm = (_, _, _) => Task.FromResult(true);
        merge.Close();
        Ui.Landed(() => merging.IsCompleted, "the merge window closed");

        // A point on the strip below its bands and buttons, the change at the file's end being a few lines from its top.
        static Point Below(DiffStrip strip, Visual within) =>
            strip.TranslatePoint(new Point(strip.Bounds.Width / 2, strip.Bounds.Height - 40), within)
                ?? throw new Xunit.Sdk.XunitException("The strip is not laid out");
    }

    /// <summary>Widths equal to within a pixel, as a layout rounds them.</summary>
    private sealed class WidthComparer : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= 1;

        public int GetHashCode(double obj) => 0;
    }

    private void Show_Diff_from_the_Commit_window_opens_a_tab_of_the_editors_titled_as_its_window_and_no_window(SharedScope scope)
    {
        MainWindow window = Open(scope);
        string shop = window.EditorArea.Active!.Path;
        OpenDocument file = window.EditorArea.Active!;
        int windows = window.OwnedWindows.Count;

        IDiffHost host = DiffFromCommit(window, byEnter: true);
        Assert.True(window.OwnedWindows.Count == windows, $"Show Diff opened a window ({string.Join(", ", window.OwnedWindows.Select(w => w.Title))}) with diffs set to open as tabs");
        DiffTab tab = Assert.IsType<DiffTab>(host);
        EditorGroup group = window.EditorArea.ActiveGroup;
        Assert.Same(tab.Document, group.Active);
        Assert.Equal("Shop.cs: HEAD and your version", tab.Document.Title);
        Assert.Contains(group.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains(StyleClasses.TabName) && t.Text == "Shop.cs: HEAD and your version");
        DiffView view = Assert.IsType<DiffView>(host.View);
        Assert.Same(view, group.Diff);
        Assert.Same(file.Text, view.Right.Document);
        Assert.Equal(Original, view.Left.Document.Snapshot.ToString());
        Assert.Equal([new DiffHunk(2, 1, 2, 1), new DiffHunk(4, 1, 4, 1)], view.Hunks);
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff tab's side of the file to have the keys");

        // The tab is no file's own: the file is found as itself, and the tab is listed among the diffs alone.
        Assert.Same(file, window.EditorArea.Find(shop));
        Assert.DoesNotContain(tab.Document, window.EditorArea.Documents);
        Assert.Equal([tab.Document], window.EditorArea.Diffs);
        Assert.False(tab.Document.HoldsText);

        // F7 goes to the next difference, Shift+F7 back; a band's arrow puts a change back in the file.
        view.Right.GoTo(new TextPosition(0, 0));
        Ui.Press(window, "F7");
        Assert.True(view.Right.CaretPosition.Line == 2, $"F7 in the diff tab left its caret on line {view.Right.CaretPosition.Line + 1}, not at the first difference");
        Ui.Press(window, "F7");
        Assert.True(view.Right.CaretPosition.Line == 4, $"F7 again left the caret on line {view.Right.CaretPosition.Line + 1}, not at the second difference");
        Ui.Press(window, "shift F7");
        Assert.True(view.Right.CaretPosition.Line == 2, $"Shift+F7 left the caret on line {view.Right.CaretPosition.Line + 1}, not back at the first difference");

        // An action as every other: Find Action has it, a person gives it other keys, and elsewhere it says why it can't run.
        Assert.Contains(window.Actions.All, a => a.Id == AppActions.NextDifference);
        Assert.Null(window.Actions.Run(AppActions.NextDifference));
        Assert.True(view.Right.CaretPosition.Line == 4, $"Next Difference, asked for by its name, left the caret on line {view.Right.CaretPosition.Line + 1}");
        window.ApplySettings(window.Settings with { Shortcuts = new Dictionary<string, string[]> { [AppActions.PreviousDifference] = ["alt shift F9"] } });
        Ui.Press(window, "shift F7");
        Assert.True(view.Right.CaretPosition.Line == 4, "Previous Difference still runs from Shift+F7 once given another key");
        Ui.Press(window, "alt shift F9");
        Assert.True(view.Right.CaretPosition.Line == 2, $"The key given to Previous Difference left the caret on line {view.Right.CaretPosition.Line + 1}");
        window.ApplySettings(window.Settings with { Shortcuts = new Dictionary<string, string[]>() });
        view.Revert(view.Hunks[1]);
        Ui.Settle();
        Assert.Contains("    void Add() { count++; }", file.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal([new DiffHunk(2, 1, 2, 1)], view.Hunks);

        // Asked again, from the editor's Show Diff on the file, it shows the tab open rather than a second.
        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        window.OpenFile(shop);
        Ui.Settle();
        Assert.True(window.Perform(AppActions.ShowDiff));
        Ui.Landed(() => group.Active == tab.Document, "the diff's tab shown again");
        Assert.Single(window.EditorArea.Diffs);
        Assert.Equal(1, group.Tabs.Count(t => t.Document.Diff is not null));
        Assert.True(window.OwnedWindows.Count == windows, "Show Diff from the editor opened a window with diffs set to open as tabs");
    }

    /// <summary>A double-click on a changed file while git is slow to answer: its tab opens at once with the keys, says it
    /// waits, and shows the diff there as git answers; the same file asked for again meanwhile is the one tab, answered
    /// once; another file's diff takes the tab at once saying so, and the first's answer, coming after it, shows nowhere; a
    /// tab closed while it waits stays closed. A version git can't read says why there, and is read anew when asked again.</summary>
    private void A_diff_git_is_slow_over_answers_in_its_place_at_once_and_what_was_asked_last_is_what_comes_there(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes, edited\n");
        MainWindow window = Open(scope);
        window.Perform(AppActions.CloseAllTabs);
        window.Perform(AppActions.ShowCommit);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count(r => r.Change.Name is "Shop.cs" or "Notes.txt") == 2, "Shop.cs and Notes.txt listed as changed");
        VcsController vcs = window.Vcs;

        // HEAD moved, so what the window read of the last commit is asked of git again.
        TestGit.Run(folder, "commit", "-q", "--allow-empty", "-m", "Moved");
        window.Perform(AppActions.CommitRefresh);
        Ui.Settle();
        TaskCompletionSource shop = new();
        vcs.HoldNextHead(shop.Task);
        Ui.DoubleClickUnsettled(CommitRowOf(window, "Shop.cs"));
        DiffTab tab = Assert.IsType<DiffTab>(OpenDiffs.Shown(window));
        Assert.True(tab is { View: null, Coming: not null } && tab.Shown.Path.EndsWith("Shop.cs", StringComparison.Ordinal), "A double-click opened no tab for the diff before git answered");
        Ui.PumpUntil(() => OpenDiffs.NoticeOf(window, tab) is { Says: true }, "the diff's place saying it waits for git");
        Assert.Equal(VcsWords.WaitingForGit.Shown, OpenDiffs.NoticeOf(window, tab)?.Said.Shown);
        Assert.True(OpenDiffs.NoticeOf(window, tab)!.IsKeyboardFocusWithin, "The keys are not in the diff's place while it waits");
        int reads = vcs.HeadReads;
        Task<IDiffHost?> again = window.ShowDiffAsync(tab.Shown.Path);
        Assert.True(OpenDiffs.In(window).Count == 1 && vcs.HeadReads == reads, "Asked for again while it waits, the diff was read or shown a second time");

        TaskCompletionSource notes = new();
        vcs.HoldNextHead(notes.Task);
        Ui.DoubleClickUnsettled(CommitRowOf(window, "Notes.txt"));
        Ui.PumpUntil(() => tab.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal), "the tab taking the file asked for last");
        shop.SetResult();
        Ui.PumpUntil(() => again.IsCompleted, "Shop.cs's answer from git");
        Assert.True(Ui.Await(again, "Shop.cs's answer") is null && tab is { View: null } && tab.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal), "The answer asked for first took the place of the file asked for last");
        notes.SetResult();
        Ui.Landed(() => tab.View is { Hunks.Count: 1 }, "Notes.txt's diff in the tab that waited for it");
        Assert.True(OpenDiffs.ViewOf(tab).Right.IsKeyboardFocusWithin, "The diff that came did not take the keys its place had");
        tab.Close();

        TaskCompletionSource closed = new();
        TestGit.Run(folder, "commit", "-q", "--allow-empty", "-m", "HEAD moved, so the file is read again");
        window.Perform(AppActions.CommitRefresh);
        Ui.Settle();
        vcs.HoldNextHead(closed.Task);
        Task<IDiffHost?> gone = window.ShowDiffAsync(PathNames.Canonical(Path.Combine(folder, "Shop.cs")));
        OpenDiffs.Shown(window)!.Close();
        closed.SetResult();
        Assert.Null(Ui.Landed(gone, "the diff whose tab closed"));
        OpenDiffs.None(window, "A diff whose tab was closed while it waited came back");

        // With no HEAD the folder is no repository to git, which then answers nothing of it.
        string head = Path.Combine(folder, ".git", "HEAD");
        string aside = Path.Combine(folder, ".git", "HEAD-aside");
        File.Move(head, aside);
        IDiffHost failed = Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(Path.Combine(folder, "Notes.txt"))), "the diff git could not be asked for")!;
        File.Move(aside, head);
        string unread = VcsWords.DiffNotRead(Words.Verbatim(string.Empty)).Shown;
        Assert.True(failed.View is null && OpenDiffs.NoticeOf(window, failed)?.Said.Shown.StartsWith(unread, StringComparison.Ordinal) == true,
            $"A version git could not read shows as {(failed.View is null ? OpenDiffs.NoticeOf(window, failed)?.Said.Shown : "a diff")}, not as why");
        failed.Close();
    }

    /// <summary>Next Difference past the last change of the Commit window's diff, or Previous Difference before its first,
    /// goes on into the changed file after or before it there: the tab takes that file's diff, its caret at the change the
    /// step comes to first.</summary>
    private void A_step_past_the_Commit_windows_diffs_last_change_goes_on_into_the_next_changed_file_there(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes, edited\n");
        MainWindow window = Open(scope);
        DiffTab tab = Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true));
        Ui.Landed(() => tab.View is { Hunks.Count: > 0 }, "Shop.cs's differences");
        List<object> rows = [.. window.CommitView.Rows];
        bool notesAfter = rows.IndexOf(rows.OfType<CommitRow>().First(r => r.Change.Name == "Notes.txt"))
            > rows.IndexOf(rows.OfType<CommitRow>().First(r => r.Change.Name == "Shop.cs"));
        DiffView view = tab.View!;
        view.Right.Focus();
        view.Right.GoTo(new TextPosition((notesAfter ? view.Hunks[^1] : view.Hunks[0]).NewStart, 0));
        Ui.Press(window, notesAfter ? "F7" : "shift F7");
        Ui.Landed(() => tab.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal), "Notes.txt's diff taken by the step past Shop.cs's last change");
        Ui.Landed(() => tab.View is { Hunks.Count: > 0 } now && now.Right.CaretPosition.Line == now.Hunks[0].NewStart, "the caret at Notes.txt's change");
    }

    /// <summary>A diff opens with the caret on its first change, line 121 of 200, in sight on both sides and the sides level,
    /// and Shop.cs's, whose first change stands in sight at its top, opens unscrolled; a diff's window opens as its tab does.
    /// The tab shown again after another stands where it was left, caret and scroll. Next Difference past its last change
    /// comes into the next changed file at that file's first change, line 90, Previous Difference back at this one's last.</summary>
    private void A_diff_opens_at_its_first_change_far_down_keeps_its_place_as_its_tab_comes_back_and_a_step_arrives_at_the_other_files_change(SharedScope scope)
    {
        static string Lines(params int[] changed) => string.Concat(Enumerable.Range(1, 200).Select(i => changed.Contains(i) ? $"line {i}, changed\n" : $"line {i}\n"));
        File.WriteAllText(Path.Combine(folder, "Long.txt"), Lines());
        File.WriteAllText(Path.Combine(folder, "Longer.txt"), Lines());
        TestGit.Run(folder, "add", "Long.txt", "Longer.txt");
        TestGit.Run(folder, "commit", "-q", "-m", "Long files", "--", "Long.txt", "Longer.txt");
        File.WriteAllText(Path.Combine(folder, "Long.txt"), Lines(121, 170));
        File.WriteAllText(Path.Combine(folder, "Longer.txt"), Lines(90, 150));
        MainWindow window = Open(scope);
        OpenDocument shop = window.EditorArea.Active!;
        window.Perform(AppActions.ShowCommit);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 3, "Long.txt, Longer.txt and Shop.cs listed as changed");
        Ui.Click(CommitRowOf(window, "Long.txt"));
        Ui.Press(window, "ENTER");
        DiffTab tab = Assert.IsType<DiffTab>(OpenDiffs.Landed(window, "Long.txt's diff"));
        DiffView view = OpenDiffs.ViewOf(tab);
        Ui.WaitFor(() => view.Right.CaretPosition.Line == 120 && InSight(view.Right, 120) && InSight(view.Left, 120),
            () => $"Long.txt's diff to open at its first change on line 121, in sight on both sides, where its caret is on line {view.Right.CaretPosition.Line + 1} and its sides' tops at lines {Top(view.Left)} and {Top(view.Right)}");
        Assert.True(Math.Abs(DiffLines.Top(view.Left) - DiffLines.Top(view.Right)) < 0.5, $"Long.txt's diff opened with its sides' tops at lines {Top(view.Left)} and {Top(view.Right)}, not level");

        // Moved to its last change, the tab shown again after Shop.cs's stands where it was left.
        view.Right.Focus();
        Ui.Press(window, "F7");
        Ui.Landed(() => view.Right.CaretPosition.Line == 169 && InSight(view.Right, 169), "F7 at Long.txt's second change, line 170");
        (int caret, Vector scroll) = (view.Right.Selections.Primary.Caret, view.Right.ScrollOffset);
        window.EditorArea.Activate(shop);
        Ui.Settle();
        window.EditorArea.Activate(tab.Document);
        Ui.Settle();
        DiffView again = OpenDiffs.ViewOf(tab);
        Assert.True(again.Right.Selections.Primary.Caret == caret && again.Right.ScrollOffset == scroll,
            $"Long.txt's diff tab shown again stands with its caret on line {again.Right.CaretPosition.Line + 1}, scrolled {again.Right.ScrollOffset.Y:0}, where it was left on line 170, scrolled {scroll.Y:0}");

        // Past its last change, the step comes into Longer.txt at its first, and back into Long.txt at its last.
        again.Right.Focus();
        Ui.Press(window, "F7");
        Ui.Landed(() => tab.Shown.Path.EndsWith("Longer.txt", StringComparison.Ordinal), "Longer.txt's diff taken by the step past Long.txt's last change");
        Ui.WaitFor(() => tab.View is { } next && next.Right.CaretPosition.Line == 89 && InSight(next.Right, 89),
            () => $"Longer.txt's diff to come in at its first change on line 90, where its caret is on line {tab.View?.Right.CaretPosition.Line + 1}");
        tab.View!.Right.Focus();
        Ui.Press(window, "shift F7");
        Ui.Landed(() => tab.Shown.Path.EndsWith("Long.txt", StringComparison.Ordinal), "Long.txt's diff taken again by the step before Longer.txt's first change");
        Ui.WaitFor(() => tab.View is { } back && back.Right.CaretPosition.Line == 169 && InSight(back.Right, 169),
            () => $"Long.txt's diff to come in at its last change on line 170, where its caret is on line {tab.View?.Right.CaretPosition.Line + 1}");

        // Shop.cs's first change stands in sight at its top: its diff opens unscrolled.
        Ui.Click(CommitRowOf(window, "Shop.cs"));
        Ui.Landed(() => tab.Shown.Path == shop.Path, "Shop.cs's diff taken as its row is chosen");
        Ui.WaitFor(() => tab.View is { } top && top.Right.CaretPosition.Line == 2 && top.Right.ScrollOffset.Y == 0 && top.Left.ScrollOffset.Y == 0,
            () => $"Shop.cs's diff to open at its first change on line 3 unscrolled, where its caret is on line {tab.View?.Right.CaretPosition.Line + 1}, scrolled {tab.View?.Right.ScrollOffset.Y:0}");

        // In a window of its own, a diff opens as its tab does.
        window.ApplySettings(window.Settings with { OpenDiffsIn = DiffPlace.Window });
        DiffWindow own = Assert.IsType<DiffWindow>(Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(Path.Combine(folder, "Longer.txt"))), "Longer.txt's diff in a window"));
        DiffView apart = OpenDiffs.ViewOf(own);
        Ui.WaitFor(() => apart.Right.CaretPosition.Line == 89 && InSight(apart.Right, 89) && InSight(apart.Left, 89),
            () => $"Longer.txt's diff window to open at its first change on line 90, where its caret is on line {apart.Right.CaretPosition.Line + 1}");
        own.Close();

        static bool InSight(CodeEditor side, int line) => side.HeightOf(line) - side.ScrollOffset.Y is double top && top >= 0 && top + side.LineHeight <= side.Bounds.Height;

        static string Top(CodeEditor side) => (DiffLines.Top(side) + 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>An .editorconfig with a section no file matches: Problems lists its warning with its tab in front, with its diff
    /// in front, and with its diff in front and no tab of its own, where the tab named the file and said it had no
    /// problems; and lists Shop.cs once the diff's tab takes that as the Commit window's choice moves.</summary>
    private void Problems_lists_the_problems_of_a_diffs_file_whether_a_tab_shows_the_file_or_none_does_and_follows_the_file_the_diffs_tab_takes(SharedScope scope)
    {
        string path = Path.Combine(folder, ".editorconfig");
        File.WriteAllText(path, "root = true\n\n[[z-a]*.txt]\nindent_size = 8\n");
        MainWindow window = Open(scope);
        ProblemsModel problems = window.BottomPanel.Problems;
        string shop = window.EditorArea.Active!.Path;
        window.OpenFile(path);
        Lists("its own tab in front");

        Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true, ".editorconfig"));
        Lists("its diff in front");
        window.EditorArea.Close(window.EditorArea.Find(path)!);
        Ui.Settle();
        DiffTab diff = Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true, ".editorconfig"));
        Assert.True(diff.Follows && !window.EditorArea.HasTab(diff.Shown.File!), "The diff's file still has a tab, so it shows nothing of a diff alone");
        Lists("its diff in front and no tab of its own");

        Ui.Click(CommitRowOf(window, "Shop.cs"));
        Ui.Landed(() => diff.Shown.Path == shop, "Shop.cs's diff taken as its row is chosen");
        Ui.Settle();
        Assert.True(problems.FileProblems.Count == 0 && Ui.ProblemsFileTab(window) == ToolWindowWords.FileTabOf("Shop.cs").Shown,
            $"With Shop.cs's diff taken in the tab, Problems' File tab is \"{Ui.ProblemsFileTab(window)}\"");

        void Lists(string shown) => Ui.WaitFor(() => window.EditorArea.Active?.Name == ".editorconfig" && problems.FileProblems is [{ Path: { } of }] && PathNames.Same(of, path),
            () => $"Problems to list .editorconfig's one problem with {shown}, not {problems.FileProblems.Count} under \"{Ui.ProblemsFileTab(window)}\"");
    }

    /// <summary>The diff tab the Commit window opens follows the file chosen there: Show Diff on another file's row shows
    /// that file's diff in the same tab, named for it and drawn aslant, and a row chosen by a click or the keys does too, the
    /// keys staying in the list. Pinned, or its file edited in it, the tab is kept, showing its own file, and the next file's
    /// diff the Commit window opens comes in a tab of its own (a new file's saying so), which follows from then on; one a kept
    /// tab shows brings it forward.</summary>
    private void The_Commit_windows_diff_tab_follows_the_file_chosen_there_until_it_is_kept(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes, edited\n");
        File.WriteAllText(Path.Combine(folder, "Draft.txt"), "draft\n");
        MainWindow window = Open(scope);
        string shop = window.EditorArea.Active!.Path;
        DiffTab first = Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true));
        Assert.True(first.Follows && Drawn(window, first).Classes.Contains(StyleClasses.Follows), "The Commit window's diff tab is not drawn as one that follows its choice");
        Assert.Contains("Follows the file chosen in the Commit window", Ui.WordsOf(Drawn(window, first), ToolTip.TipProperty), StringComparison.Ordinal);

        Ui.DoubleClick(CommitRowOf(window, "Notes.txt"));
        Ui.Landed(() => first.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal), "Notes.txt's diff taken by the tab that follows the Commit window");
        OpenDocument diff = Assert.Single(window.EditorArea.Diffs);
        Assert.Same(first.Document, diff);
        Assert.Equal(("Notes.txt: HEAD and your version", "Notes.txt"), (diff.Title, diff.Name));
        Assert.Equal("Notes.txt: HEAD and your version", Drawn(window, first).GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.TabName)).Text);
        Assert.Equal("notes, edited\n", Assert.IsType<DiffView>(window.EditorArea.ActiveGroup.Diff).Right.Document.Snapshot.ToString());

        // A row chosen by a click, then by the keys, is followed once the choice rests, the keys left in the list.
        ListBox changes = ChangesList(window);
        Ui.Click(CommitRowOf(window, "Shop.cs"));
        Ui.Landed(() => first.Shown.Path == shop, "Shop.cs's diff taken as its row is chosen");
        Assert.True(window.EditorArea.Diffs.Contains(first.Document), "The tab that follows closed as it let go of Notes.txt, which no other tab shows");
        Assert.True(changes.IsKeyboardFocusWithin, "Following the choice took the keys from the Commit window's list");
        bool notesBelow = window.CommitView.Rows.ToList().IndexOf(window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Notes.txt"))
            > window.CommitView.Rows.ToList().IndexOf(window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Shop.cs"));
        Ui.Press(window, notesBelow ? "DOWN" : "UP");
        Ui.Landed(() => first.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal), "Notes.txt's diff taken as the keys choose its row");
        Assert.True(changes.IsKeyboardFocusWithin && window.EditorArea.Diffs.Count == 1, "Following the keys' choice took the keys or opened another tab");

        // Pinned, it is kept: the next file's diff comes in a tab of its own, which follows.
        window.EditorArea.ActiveGroup.Pin(first.Document, true);
        Ui.Settle();
        Assert.False(first.Follows || Drawn(window, first).Classes.Contains(StyleClasses.Follows), "A pinned diff tab still follows the Commit window's choice");
        Ui.DoubleClick(CommitRowOf(window, "Shop.cs"));
        Ui.Landed(() => window.EditorArea.Diffs.Count == 2, "Shop.cs's diff in a tab of its own beside the kept one");
        DiffTab second = window.EditorArea.Diffs.Select(d => d.Diff!).Single(d => d != first);
        Assert.True(second.Follows && second.Shown.Path == shop && first.Shown.Path.EndsWith("Notes.txt", StringComparison.Ordinal),
            $"The kept tab shows {first.Shown.Path} and the new one {second.Shown.Path}, following: {second.Follows}");

        // Edited in, it is kept too.
        DiffView view = second.View!;
        view.Right.Focus();
        view.Right.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        Ui.Settle();
        Assert.False(second.Follows, "A diff tab whose file was edited in it still follows the Commit window's choice");
        Ui.DoubleClick(CommitRowOf(window, "Draft.txt"));
        Ui.Landed(() => window.EditorArea.Diffs.Count == 3, "Draft.txt's diff in a third tab once the second was edited in");
        Assert.Equal(shop, second.Shown.Path);
        // Draft.txt is new: its tab shows no line of the last commit's, saying so, and all of the file as added.
        OpenDiffs.ShowsNoFile(Assert.IsType<DiffView>(window.EditorArea.ActiveGroup.Diff), MergeSide.Left);

        // Show Diff on a file a kept tab shows brings that tab forward, opening none.
        DiffTab third = window.EditorArea.Diffs.Select(d => d.Diff!).Single(d => d != first && d != second);
        Ui.DoubleClick(CommitRowOf(window, "Notes.txt"));
        Ui.WaitFor(() => window.EditorArea.Active == first.Document, () => $"the kept tab of Notes.txt's diff brought forward, where {window.EditorArea.Active?.Title} is shown, "
            + $"the diff tabs being [{string.Join("; ", window.EditorArea.Diffs.Select(d => $"{d.Title}{(d.Follows ? ", following" : string.Empty)}"))}] "
            + $"and the Commit window's chosen rows [{string.Join(", ", ChangesList(window).SelectedItems?.OfType<CommitRow>().Select(r => r.Change.Name) ?? [])}]");
        Assert.True(window.EditorArea.Diffs.Count == 3 && third.Follows, $"Show Diff on a file a kept tab shows left {window.EditorArea.Diffs.Count} diff tabs");
    }

    private void An_edit_in_a_diff_tab_is_saved_to_the_file_from_the_tab_and_closing_the_files_tab_closes_the_diff(SharedScope scope)
    {
        MainWindow window = Open(scope);
        OpenDocument file = window.EditorArea.Active!;
        string shop = file.Path;
        DiffTab tab = (DiffTab)DiffFromCommit(window, byEnter: false);
        DiffView view = tab.View!;
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff tab's side of the file to have the keys");

        view.Right.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        Ui.Settle();
        Assert.StartsWith("sealed class Shop", file.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.True(file.IsModified, "Typed in the diff tab, the file shows no change");
        Assert.Null(window.Actions.WhyNot(AppActions.Save, window.Actions.Context())?.Shown);
        Ui.Run(window, AppActions.Save);
        Assert.StartsWith("sealed class Shop", File.ReadAllText(shop), StringComparison.Ordinal);
        Assert.False(file.IsModified, "Save in the diff tab left the file it edits unsaved");
        Assert.Same(tab.Document, window.EditorArea.Active);

        window.OpenFile(shop);
        Ui.Settle();
        Assert.Same(file, window.EditorArea.Active);
        Ui.Run(window, AppActions.CloseTab);
        Assert.Empty(window.EditorArea.Diffs);
        Assert.DoesNotContain(window.EditorArea.ActiveGroup.Tabs, t => t.Document.Diff is not null);
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path == shop);
    }

    /// <summary>Rollback Lines' keys in the Commit window's diff put back the change at the caret, as its band's arrow does,
    /// whose tip names those keys: from the file's side, then from the last commit's, each an edit of the file Undo takes
    /// back. Where the file is open in no tab, the diff's side is still the file's own text: the change put back is its
    /// edit, which Undo takes back and which reaches the disk as the diff closes.</summary>
    private void Rollback_lines_in_the_commit_windows_diff_puts_back_the_change_at_the_caret_and_the_arrows_tip_names_its_keys(SharedScope scope)
    {
        MainWindow window = Open(scope);
        OpenDocument file = window.EditorArea.Active!;
        DiffView view = Assert.IsType<DiffView>(DiffFromCommit(window, byEnter: true).View);
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff tab's side of the file to have the keys");
        string? keys = ActionTips.Keys(AppActions.RollbackLines)?.Shown;
        Assert.False(keys is null, "Rollback Lines has no keys in the keymap in force");
        Button arrow = view.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == "Roll back change 2 to HEAD");
        Assert.Equal($"Roll back change 2 to HEAD ({keys})", ToolTip.GetTip(arrow));

        // Copy Path with Line names the file's side by its path, the last commit's by git's name of its version (#3382).
        view.Right.GoTo(new TextPosition(4, 3));
        Assert.True(window.Perform(AppActions.CopyPathWithLine), "Copy Path with Line did not run on the diff's side of the file");
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "Shop.cs:5", () => $"Shop.cs:5 copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        view.Left.Focus();
        view.Left.Selections = SelectionSet.Single(new Selection(view.Left.Document.Snapshot.GetLineStart(2), view.Left.Document.Snapshot.GetLineStart(4)));
        Ui.Landed(() => view.Left.IsKeyboardFocusWithin, "the last commit's side to have the keys");
        Assert.True(window.Perform(AppActions.CopyPathWithLine), "Copy Path with Line did not run on the diff's side of the last commit");
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text == "HEAD:Shop.cs:3-4", () => $"HEAD:Shop.cs:3-4 copied, where the history starts [{window.Copied.FirstOrDefault().Text}] ({window.Status})");
        view.Right.Focus();
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff tab's side of the file to have the keys again");

        // The file's side: the caret on the second change, which only its own line holds.
        view.Right.GoTo(new TextPosition(4, 3));
        Ui.Press(window, Ui.Shortcut(AppActions.RollbackLines));
        Ui.Landed(() => file.Text.Snapshot.ToString().Contains("    void Add() { count++; }", StringComparison.Ordinal) && view.Hunks.Count == 1,
            "the second change put back by Rollback Lines' keys in the diff");
        Assert.Equal([new DiffHunk(2, 1, 2, 1)], view.Hunks);
        Assert.Contains("long count", file.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal("Rolled back change 2 to HEAD", window.Status);

        // The last commit's side: its caret on the first change's line puts that one back.
        view.Left.Focus();
        view.Left.GoTo(new TextPosition(2, 0));
        Ui.Landed(() => view.Left.IsKeyboardFocusWithin, "the last commit's side to have the keys");
        Ui.Press(window, Ui.Shortcut(AppActions.RollbackLines));
        Ui.Landed(() => file.Text.Snapshot.ToString() == Original && view.Hunks.Count == 0, "the first change put back from the last commit's side");

        // Where no change is, it says so and changes nothing; the file's Undo takes the last one back.
        Ui.Press(window, Ui.Shortcut(AppActions.RollbackLines));
        Assert.Equal(DiffView.NoChangeHere.English, window.Status);
        view.Right.Focus();
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.Landed(() => file.Text.Snapshot.ToString().Contains("long count", StringComparison.Ordinal) && view.Hunks.Count == 1, "Undo to bring the first change back");

        // Saved and closed, the diff's side of it is still the file's own text, whose rollback is its edit.
        Ui.Run(window, AppActions.Save);
        Assert.False(file.IsModified, "Save from the diff tab left Shop.cs unsaved");
        Ui.Run(window, AppActions.CloseTab);
        window.OpenFile(file.Path);
        Ui.Run(window, AppActions.CloseTab);
        Ui.Settle();
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path == file.Path);
        DiffView copy = Assert.IsType<DiffView>(DiffFromCommit(window, byEnter: true).View);
        Ui.Landed(() => copy.Right.IsKeyboardFocusWithin && copy.Hunks.Count == 1, "the diff of the closed Shop.cs, its one change left, to have the keys");
        Assert.Contains(copy.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b) == "Roll back change 1 to HEAD");
        string saved = File.ReadAllText(file.Path);
        Assert.True(copy.IsEditable, "The diff of Shop.cs, open in no tab, shows its side read-only");
        copy.Right.GoTo(new TextPosition(2, 2));
        Ui.Press(window, Ui.Shortcut(AppActions.RollbackLines));
        Ui.WaitFor(() => copy.Right.Document.Snapshot.ToString() == Original && copy.Hunks.Count == 0,
            () => $"the change put back in the diff's side of the closed Shop.cs, which reads\n{copy.Right.Document.Snapshot}");

        // Undo takes it back, as in the file's own editor; put back again, it reaches the disk as the diff closes.
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.WaitFor(() => copy.Right.Document.Snapshot.ToString() == saved && copy.Hunks.Count == 1,
            () => $"Undo in the diff to put Shop.cs back as saved, where its side reads\n{copy.Right.Document.Snapshot}");
        Ui.Press(window, Ui.Shortcut(AppActions.RollbackLines));
        Ui.WaitFor(() => copy.Hunks.Count == 0, () => "the change put back again");
        Ui.Run(window, AppActions.CloseTab);
        Ui.WaitFor(() => File.ReadAllText(file.Path) == Original, () => $"the change put back on disk once the diff closed, where the disk has\n{File.ReadAllText(file.Path)}");
    }

    private void A_diff_tab_splits_moves_to_a_window_of_its_own_jumps_to_its_file_and_is_left_out_of_the_folders_kept_tabs()
    {
        MainWindow first = Keeping();
        EditorArea area = first.EditorArea;
        string shop = area.Active!.Path;
        DiffTab tab = (DiffTab)Ui.Landed(first.ShowDiffAsync(shop), "the diff tab")!;
        EditorGroup left = area.ActiveGroup;

        Assert.True(first.Perform(AppActions.SplitRight));
        Ui.Settle();
        Assert.Equal(2, area.Groups.Count);
        EditorGroup right = area.ActiveGroup;
        Assert.NotSame(left, right);
        Assert.Same(tab.Document, right.Active);
        Assert.NotNull(left.Diff);
        Assert.NotNull(right.Diff);
        Assert.NotSame(left.Diff, right.Diff);
        Assert.Same(left.Diff!.Right.Document, right.Diff!.Right.Document);

        // F4 shows the file in the group the diff is in, the diff's tab staying beside it.
        right.Diff.Right.Focus();
        right.Diff.Right.GoTo(new TextPosition(4, 4));
        Ui.Press(first, "F4");
        Assert.True(area.Active?.Path == shop && area.CodeEditor.CaretPosition == new TextPosition(4, 4),
            $"Jump to Source from the diff tab showed {area.Active?.Title} at {area.CodeEditor.CaretPosition}, not Shop.cs at line 5");
        Assert.True(right.Has(tab.Document), "Jump to Source closed the diff's tab");

        area.OpenInNewWindow(right, tab.Document);
        Ui.Settle();
        EditorWindow editors = Assert.Single(area.Windows);
        Assert.Contains(editors.Groups, g => g.Active == tab.Document && g.Diff is not null);
        Assert.Same(tab.Document, editors.Groups.Single().Active);

        first.Close();
        Ui.Settle();
        MainWindow second = Keeping(open: false);
        Assert.Empty(second.EditorArea.Diffs);
        Assert.Empty(second.EditorArea.Windows);
        Assert.Contains(second.EditorArea.Documents, d => d.Path == shop);
        Assert.All(second.EditorArea.Groups, g => Assert.NotEmpty(g.Tabs));
        second.Close();
    }

    private void Open_diffs_in_on_Settings_Version_Control_page_moves_the_diffs_open_between_a_window_and_a_tab(SharedScope scope)
    {
        MainWindow window = Open(scope, openDiffsIn: DiffPlace.Window);
        string shop = window.EditorArea.Active!.Path;
        DiffWindow shown = Assert.IsType<DiffWindow>(Ui.Landed(window.ShowDiffAsync(shop), "the diff in its window"));
        Assert.Same(shown, window.Frontmost);
        Assert.Empty(window.EditorArea.Diffs);

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Page = SettingsDialog.VersionControlPage;
        string[] diffs = [Declared.OpenDiffsIn.Row!.Label.Shown, Declared.DiffHighlighting.Row!.Label.Shown, Declared.DiffSoftWrap.Row!.Label.Shown];
        Assert.Equal(diffs, dialog.Shown.Where(diffs.Contains));
        dialog.Change(s => s with { OpenDiffsIn = DiffPlace.Tab });
        dialog.Ok();
        Ui.Settle();
        Assert.False(shown.IsVisible, "The diff's window stayed open once diffs open as tabs");
        OpenDocument tab = Assert.Single(window.EditorArea.Diffs);
        Assert.Equal("Shop.cs: HEAD and your version", tab.Title);
        Assert.Same(tab, window.EditorArea.Active);

        window.ApplySettings(window.Settings with { OpenDiffsIn = DiffPlace.Window });
        Ui.Settle();
        Assert.Empty(window.EditorArea.Diffs);
        DiffWindow back = Assert.Single(window.OwnedWindows.OfType<DiffWindow>());
        Assert.Equal("Shop.cs: HEAD and your version", back.Title);
        Assert.Same(window.EditorArea.Active!.Text, OpenDiffs.ViewOf(back).Right.Document);
        back.Close();
    }

    /// <summary>Find in a diff's tab searches the side with the caret, its matches marked there and the other side's matches
    /// of the same words marked too, Find Next stepping through those of the side searched; with the last commit's side
    /// chosen, Find searches that side.</summary>
    private void Find_in_a_diff_tab_searches_the_side_with_the_caret_marking_the_other_and_find_next_steps_through_it(SharedScope scope)
    {
        MainWindow window = Open(scope);
        DiffView view = Assert.IsType<DiffView>(DiffFromCommit(window, byEnter: true).View);
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff tab's side of the file to have the keys");
        FindIn(window, view, view.Right, view.Left);
    }

    /// <summary>Back from a file goes to the diff's tab Jump to Source came from, at its caret, and Forward to the file again;
    /// a closed diff's tab opens again by Reopen Closed Tab, at the versions as they are now: the file's edit since in it.</summary>
    private void Back_returns_to_the_diff_tab_a_file_was_opened_from_and_reopen_closed_tab_brings_a_closed_diff_tab_back(SharedScope scope)
    {
        MainWindow window = Open(scope);
        DiffTab tab = Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true));
        DiffView view = Assert.IsType<DiffView>(tab.View);
        view.Right.GoTo(new TextPosition(4, 4));
        Ui.Press(window, "F4");
        Ui.Settle();
        Assert.True(window.EditorArea.Active is { Diff: null } file && file.Path.EndsWith("Shop.cs", StringComparison.Ordinal),
            $"Jump to Source from the diff's tab showed {window.EditorArea.Active?.Title}, not Shop.cs");
        Ui.Run(window, AppActions.Back);
        Assert.True(window.EditorArea.Active == tab.Document, $"Back from the file went to {window.EditorArea.Active?.Title}, not the diff's tab it came from");
        Assert.Equal(4, tab.View!.Right.CaretPosition.Line);
        Ui.Run(window, AppActions.Forward);
        Assert.True(window.EditorArea.Active is { Diff: null }, $"Forward from the diff's tab went to {window.EditorArea.Active?.Title}, not the file");

        window.EditorArea.Activate(tab.Document);
        Ui.Run(window, AppActions.CloseTab);
        Ui.Settle();
        Assert.Empty(window.EditorArea.Diffs);
        Assert.True(window.EditorArea.Active is { Diff: null }, $"Closing the diff's tab showed {window.EditorArea.Active?.Title}, not Shop.cs");
        // The file changed since the diff closed: the diff opened again shows it as it is now.
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "class Shop");
        window.KeyTextInput(" // edited");
        Assert.True(window.EditorArea.Active!.Text.Snapshot.ToString().Contains("class Shop // edited", StringComparison.Ordinal),
            "Typed once the diff's tab had closed, the words went nowhere: Shop.cs, shown in its place, never took the keys the diff's side had");
        Assert.True(window.Perform(AppActions.ReopenClosedTab), "Reopen Closed Tab could not run with a diff's tab closed");
        Ui.Landed(() => window.EditorArea.Diffs.Count == 1 && window.EditorArea.Active?.Diff is not null, "the closed diff's tab opened again by Reopen Closed Tab");
        Assert.Equal("Shop.cs: HEAD and your version", window.EditorArea.Active!.Title);
        DiffView again = Assert.IsType<DiffView>(window.EditorArea.ActiveGroup.Diff);
        Ui.WaitFor(() => again.Hunks.Count == 3, () => $"the reopened diff to have the file's new change as its first, where it has {string.Join(", ", again.Hunks)}");
        Assert.Equal([new DiffHunk(0, 1, 0, 1), new DiffHunk(2, 1, 2, 1), new DiffHunk(4, 1, 4, 1)], again.Hunks);
    }

    /// <summary>A diff's tab closed, then its file's: what Reopen Closed Tab and Back keep of the diff is how it is asked for
    /// afresh, so the closed file goes, its text and colours, the last commit's text and the differences with it, and the diff
    /// still opens again.</summary>
    private void A_closed_diff_tab_kept_to_open_again_holds_none_of_its_texts_nor_its_closed_file(SharedScope scope)
    {
        MainWindow window = Open(scope);
        WeakReference<OpenDocument> closed = DiffThenFileClosed(window);
        Ui.Collected(closed, "Shop.cs's document, closed after its diff's tab, to be let go: kept to open the diff again, each diff tab closed "
            + "would hold its file, the last commit's text and the differences, up to fifty of them");

        Assert.True(window.Perform(AppActions.ReopenClosedTab), "Reopen Closed Tab could not bring Shop.cs back");
        Ui.Settle();
        Assert.True(window.Perform(AppActions.ReopenClosedTab), "Reopen Closed Tab could not run with the diff's tab closed before Shop.cs's");
        Ui.Landed(() => window.EditorArea.Diffs.Count == 1 && window.EditorArea.Active?.Diff is not null, "the closed diff's tab opened again by Reopen Closed Tab");
        DiffView again = Assert.IsType<DiffView>(window.EditorArea.ActiveGroup.Diff);
        Ui.WaitFor(() => again.Hunks.Count == 2, () => $"the reopened diff to show Shop.cs's two changes, where it has {string.Join(", ", again.Hunks)}");
    }

    /// <summary>Shop.cs's diff shown from the Commit window as a tab, closed, then Shop.cs's own tab: the file held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<OpenDocument> DiffThenFileClosed(MainWindow window)
    {
        OpenDocument file = window.EditorArea.Active!;
        Assert.IsType<DiffTab>(DiffFromCommit(window, byEnter: true));
        Ui.Run(window, AppActions.CloseTab);
        Ui.Settle();
        Assert.True(window.EditorArea.Diffs.Count == 0 && window.EditorArea.Active == file, $"Closing the diff's tab showed {window.EditorArea.Active?.Title}, not Shop.cs");
        Ui.Run(window, AppActions.CloseTab);
        Ui.Settle();
        Assert.DoesNotContain(file, window.EditorArea.Documents);
        return new WeakReference<OpenDocument>(file);
    }

    /// <summary>Find over a diff's side with the keys, typed into where the keys are: "count" twice on each side.</summary>
    private static void FindIn(Avalonia.Controls.Window keys, DiffView view, CodeEditor searched, CodeEditor beside)
    {
        Ui.Press(keys, Ui.Shortcut(AppActions.Find));
        Assert.True(view.Find.IsVisible, "Find opened no find bar over the diff");
        keys.KeyTextInput("count");
        Ui.Settle();
        string text = searched.Document.Snapshot.ToString();
        int first = text.IndexOf("count", StringComparison.Ordinal);
        int second = text.IndexOf("count", first + 1, StringComparison.Ordinal);
        Assert.Equal(new Selection(first, first + 5), searched.Selections.Primary with { PreferredX = double.NaN });
        Assert.Equal("1/2", view.Find.CountText);
        Assert.True(beside.Highlights.Count == 2, $"The other side marked {beside.Highlights.Count} matches of \"count\", not its two");
        Ui.Press(keys, Ui.Shortcut(AppActions.FindNext));
        Assert.Equal(new Selection(second, second + 5), searched.Selections.Primary with { PreferredX = double.NaN });
        Assert.Equal("2/2", view.Find.CountText);
        Ui.Press(keys, "ESCAPE");
        Assert.False(view.Find.IsVisible, "Escape left Find open over the diff");
        Assert.True(searched.Highlights.Count == 0 && beside.Highlights.Count == 0, "Find closed left its matches marked");

        // The last commit's side chosen, Find searches it.
        beside.Focus();
        Ui.Press(keys, Ui.Shortcut(AppActions.Find));
        keys.KeyTextInput("int");
        Ui.Settle();
        int at = beside.Document.Snapshot.ToString().IndexOf("int", StringComparison.Ordinal);
        Assert.Equal(new Selection(at, at + 3), beside.Selections.Primary with { PreferredX = double.NaN });
        Assert.Equal("1/1", view.Find.CountText);
        Ui.Press(keys, "ESCAPE");
    }

    /// <summary>The folder open on Shop.cs in the shared window, diffs set to open in <paramref name="openDiffsIn"/>.</summary>
    private MainWindow Open(SharedScope scope, string? path = null, DiffPlace openDiffsIn = DiffPlace.Tab)
    {
        string target = path ?? folder;
        MainWindow? shared = scope.Window;
        if (shared is null)
        {
            shared = Ui.OpenFolder(target, languageServer: false);
            scope.Window = shared;
            scope.Defaults = shared.Settings;
            shared.ApplySettings(scope.Defaults with { OpenDiffsIn = openDiffsIn });
        }
        else
        {
            foreach (Window owned in shared.OwnedWindows.ToList())
            {
                owned.Close();
            }
            if (shared.IsPopupOpen)
            {
                Ui.Press(shared, "ESCAPE");
            }
            shared.OpenContextMenu?.Close();
            Ui.ResetPrompts(shared);
            shared.EditorArea.SaveAll();
            shared.EditorArea.CloseAll();
            shared.CommitView.Amend = false;
            shared.CommitView.Message = string.Empty;
            shared.DockHost.Hide(ToolWindowIds.Commit);
            shared.DockHost.Show(ToolWindowIds.Explorer);
            shared.ApplySettings(scope.Defaults with { OpenDiffsIn = openDiffsIn });
            Ui.SwitchFolder(shared, target, "the next diff-tabs folder to open");
        }
        shared.OpenFile(Path.Combine(target, "Shop.cs"));
        Ui.Settle();
        return shared;
    }

    /// <summary>The window a person uses, keeping its state in the test's own, on the folder (Shop.cs opened in it unless
    /// <paramref name="open"/> is false), diffs set to open as tabs.</summary>
    private MainWindow Keeping(bool open = true)
    {
        MainWindow window = new() { Width = 1400, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.ApplySettings(window.Settings with { OpenDiffsIn = DiffPlace.Tab });
        window.OpenFolder(folder);
        Ui.Settle();
        if (open)
        {
            window.OpenFile(Path.Combine(folder, "Shop.cs"));
            Ui.Settle();
        }
        return window;
    }

    /// <summary>The base Shop.cs repository made once per class and copied into each step's folder.</summary>
    public sealed class Template : IAsyncLifetime
    {
        private string? root;

        public async ValueTask InitializeAsync()
        {
            string work = TestFolders.Unowned("diff-tabs-template-");
            await TestFolders.PrepareAsync(async () =>
            {
                File.WriteAllText(Path.Combine(work, "Shop.cs"), Original);
                File.WriteAllText(Path.Combine(work, "Notes.txt"), "notes\n");
                await TestGit.InitAsync(work);
                File.WriteAllText(Path.Combine(work, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal).Replace("void Add", "public void Add", StringComparison.Ordinal));
            }, work);
            root = work;
        }

        public void CopyTo(string destination) => CopyTree(root ?? throw new InvalidOperationException("Template not initialized"), destination);

        public ValueTask DisposeAsync()
        {
            if (root is not null)
            {
                TestFolders.Delete(root);
            }
            return ValueTask.CompletedTask;
        }

        private static void CopyTree(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string entry in Directory.EnumerateFileSystemEntries(source))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }
                string destination = Path.Combine(target, Path.GetFileName(entry));
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    CopyTree(entry, destination);
                }
                else
                {
                    File.Copy(entry, destination, overwrite: true);
                    if (OperatingSystem.IsWindows() && (File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(destination, FileAttributes.Normal);
                    }
                }
            }
        }
    }

    /// <summary>The Commit window's list of changed files.</summary>
    private static ListBox ChangesList(MainWindow window) =>
        window.CommitView.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, window.CommitView.Rows));

    /// <summary>A changed file's row in the Commit window.</summary>
    private static Control CommitRowOf(MainWindow window, string name) =>
        Ui.Row(ChangesList(window), window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == name));

    /// <summary>The tab drawn for a diff on the active group's strip.</summary>
    private static Border Drawn(MainWindow window, DiffTab diff) => window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<Border>()
        .First(b => b.Classes.Contains(StyleClasses.Tab) && b.DataContext is EditorTab { } tab && tab.Document == diff.Document);

    /// <summary>Show Diff on Shop.cs's row of the Commit window, by Enter on it or a double-click.</summary>
    private static IDiffHost DiffFromCommit(MainWindow window, bool byEnter, string name = "Shop.cs")
    {
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == name), $"{name} listed as changed");
        ListBox changes = commit.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, commit.Rows));
        Control row = Ui.Row(changes, commit.Rows.OfType<CommitRow>().First(r => r.Change.Name == name));
        if (byEnter)
        {
            Ui.Click(row);
            Ui.Press(window, "ENTER");
        }
        else
        {
            Ui.DoubleClick(row);
        }
        return OpenDiffs.Landed(window, $"{name}'s diff, from {(byEnter ? "Enter on its row" : "a double-click on its row")} in the Commit window");
    }
}
