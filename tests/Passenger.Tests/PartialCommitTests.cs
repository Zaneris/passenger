using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

public sealed class PartialCommitTests : IDisposable
{
    private const string Before = "one\ntwo\nthree\nfour\nfive\n";
    private const string After = "ONE\ntwo\nthree\nfour\nFIVE\n";
    private readonly string folder = TestFolders.Create("partial-commit-");
    private string PathOf(string name) => Path.Combine(PathNames.Canonical(folder), name);

    public PartialCommitTests() => TestFolders.Prepare(() =>
    {
        File.WriteAllText(PathOf("Notes.txt"), Before);
        File.WriteAllText(PathOf("Other.txt"), "old\n");
        TestGit.Init(folder);
        File.WriteAllText(PathOf("Notes.txt"), After);
        File.WriteAllText(PathOf("Other.txt"), "new\n");
    }, folder);

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Partial commits as one flow, each step one test's check in an instance of its own: only the changes
    /// chosen committed, a change only staged kept staged, edits keeping the choice, a deleted file or an edit after
    /// the choice refused, a hook's rejection keeping the index and file, CRLF and encodings kept, Rollback and a merge
    /// offering no part, an unchanged file never read, and what is unticked held back through a restart, a put back, a
    /// stash and its pop, a move, an agent's commit and a merge's.</summary>
    [AvaloniaFact]
    public void A_partial_commit_takes_only_the_changes_chosen_keeping_what_the_index_and_the_file_hold_besides()
    {
        Flow.StepApart<PartialCommitTests>("a change block can be excluded and only the other is committed", t => t.A_change_block_can_be_excluded_and_only_the_other_is_committed());
        Flow.StepApart<PartialCommitTests>("a change only staged stays staged through a commit of another change of its file", t => t.A_change_only_staged_stays_staged_through_a_commit_of_another_change_of_its_file());
        Flow.StepApart<PartialCommitTests>("edits in the diff keep the changes chosen and leave a new change out", t => t.Edits_in_the_diff_keep_the_changes_chosen_and_leave_a_new_change_out());
        Flow.StepApart<PartialCommitTests>("a file deleted after partial selection is not automatically selected whole", t => t.A_file_deleted_after_partial_selection_is_not_automatically_selected_whole());
        Flow.StepApart<PartialCommitTests>("an edit after selecting changes is refused without changing the index", t => t.An_edit_after_selecting_changes_is_refused_without_changing_the_index());
        Flow.StepApart<PartialCommitTests>("a hook rejecting a partial commit keeps the index and working file", t => t.A_hook_rejecting_a_partial_commit_keeps_the_index_and_working_file());
        Flow.StepApart<PartialCommitTests>("a hook rejecting a commit of whole files keeps what the index staged of them", t => t.A_hook_rejecting_a_commit_of_whole_files_keeps_what_the_index_staged_of_them());
        Flow.StepApart<PartialCommitTests>("the index holds what a hook made of a commit", t => t.The_index_holds_what_a_hook_made_of_a_commit_and_keeps_what_was_staged_beside_it());
        Flow.StepApart<PartialCommitTests>("partial commits keep CRLF and the files encoding (false)", t => t.Partial_commits_keep_CRLF_and_the_files_encoding(false));
        Flow.StepApart<PartialCommitTests>("partial commits keep CRLF and the files encoding (true)", t => t.Partial_commits_keep_CRLF_and_the_files_encoding(true));
        Flow.StepApart<PartialCommitTests>("lines of a file read in a chosen encoding are staged unstaged and committed in it", t => t.Lines_of_a_file_read_in_a_chosen_encoding_are_staged_unstaged_and_committed_in_it());
        Flow.StepApart<PartialCommitTests>("rollback of the chosen files is refused while a file goes in only in part", t => t.Rollback_of_the_chosen_files_is_refused_while_a_file_goes_in_only_in_part());
        Flow.StepApart<PartialCommitTests>("a merge under way offers no boxes for changes", t => t.A_merge_under_way_offers_no_boxes_for_changes());
        Flow.StepApart<PartialCommitTests>("a partial commit reads no file unchanged since the last commit", t => t.A_partial_commit_reads_no_file_unchanged_since_the_last_commit());
        Flow.StepApart<PartialCommitTests>("a file and a change unticked stay held back once the folder opens again and its commits leave them out", t => t.A_file_and_a_change_unticked_stay_held_back_once_the_folder_opens_again_and_its_commits_leave_them_out());
        Flow.StepApart<PartialCommitTests>("a change held back stays that change alone as a commit moves the last one under its open diff", t => t.A_change_held_back_stays_that_change_alone_as_a_commit_moves_the_last_one_under_its_open_diff());
        Flow.StepApart<PartialCommitTests>("a file held back whose changes are put back is held back no more", t => t.A_file_held_back_whose_changes_are_put_back_is_held_back_no_more());
        Flow.StepApart<PartialCommitTests>("a file and a change held back stay held back through a stash and its pop", t => t.A_file_and_a_change_held_back_stay_held_back_through_a_stash_and_its_pop());
        Flow.StepApart<PartialCommitTests>("an agents commit that names no file leaves out a file held back and says so", t => t.An_agents_commit_that_names_no_file_leaves_out_a_file_held_back_and_says_so());
        Flow.StepApart<PartialCommitTests>("a file held back keeps its hold as it is moved", t => t.A_file_held_back_keeps_its_hold_as_it_is_moved());
        Flow.StepApart<PartialCommitTests>("a box set moves its file between changes and held back and a box showing part ticks whole", t => t.A_box_set_moves_its_file_between_Changes_and_Held_Back_and_a_box_showing_part_ticks_whole());
        Flow.StepApart<PartialCommitTests>("staging and unstaging a file leaves every other files box as it was", t => t.Staging_and_unstaging_a_file_leaves_every_other_files_box_as_it_was());
        Flow.StepApart<PartialCommitTests>("a file held back is left out of a merges commit", t => t.A_file_held_back_is_left_out_of_a_merges_commit());
    }

    /// <summary>Other.txt unticked whole, under Held Back at the foot, and Notes.txt's second change unticked in its diff are held
    /// back: the folder opened again (the window's state kept) lists them so, Notes.txt in part under Changes, and a commit
    /// from the window takes Notes.txt's first change alone, its change held back staying so.</summary>
    private void A_file_and_a_change_unticked_stay_held_back_once_the_folder_opens_again_and_its_commits_leave_them_out()
    {
        string state = TestFolders.Create("held-back-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            string root = window.Vcs.Repository!.Root;
            Assert.Null(window.Session.HeldBack.Of(root, "Other.txt")?.Changes);
            Assert.NotNull(window.Session.HeldBack.Of(root, "Other.txt"));
            Assert.Single(window.Session.HeldBack.Of(root, "Notes.txt")?.Changes ?? []);
            Ui.Landed(() => HeldNames(commit) == "Other.txt", "Other.txt alone moved under Held Back as the boxes were set");
            host.Close();
            window.Close();

            MainWindow again = OpenWithState(state);
            CommitView kept = again.CommitView;
            Ui.Landed(() => HeldNames(kept) == "Other.txt" && kept.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt").CheckState is null,
                "Notes.txt in part and Other.txt held back once the folder opened again");
            Assert.False(kept.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").CheckState);
            Assert.Equal(["Changes", CommitView.HeldBackGroup], kept.Rows.OfType<CommitGroup>().Select(g => g.Name));
            kept.Message = "The first change alone";
            Assert.True(Ui.Landed(kept.CommitAsync(false), "the commit"), again.Status);
            Assert.Equal("ONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.Equal("old\n", TestGit.Run(folder, "show", "HEAD:Other.txt"));
            Ui.Landed(() => HeldNames(kept) == "Notes.txt Other.txt" && kept.Rows.OfType<CommitRow>().All(r => r.CheckState == false),
                "Notes.txt's change left out and Other.txt still held back after the commit");
            again.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>The last commit moving under an open diff while a change of its file is held back, as a commit does whose push
    /// still runs, leaves that change held and not the file: another change made since goes into the next commit (#4218).</summary>
    private void A_change_held_back_stays_that_change_alone_as_a_commit_moves_the_last_one_under_its_open_diff()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            DiffView view = OpenDiffs.ViewOf(host);
            Ui.Click(Boxes(view)[1]);
            string root = window.Vcs.Repository!.Root;
            string held = Assert.Single(window.Session.HeldBack.Of(root, "Notes.txt")?.Changes ?? []);
            PartialCommit part = Row().Partial!;
            Assert.True(Ui.Landed(window.Vcs.CommitAsync([Row().Change], "The first change", false, false, partial: new Dictionary<string, PartialCommit> { [PathOf("Notes.txt")] = part }),
                "the commit").Succeeded, window.Status);
            Ui.Landed(() => view.Left.Document.Snapshot.ToString() == "ONE\ntwo\nthree\nfour\nfive\n" && view.Hunks.Count == 1, "the open diff against the commit just made");
            Assert.Equal([held], window.Session.HeldBack.Of(root, "Notes.txt")?.Changes);
            Ui.Landed(() => HeldNames(commit) == "Notes.txt", "Notes.txt, whose one change left is held, under Held Back");
            host.Close();

            File.WriteAllText(PathOf("Notes.txt"), After.Replace("three", "THREE"));
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Settle();
            IDiffHost again = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff again")!;
            Ui.Landed(() => Boxes(OpenDiffs.ViewOf(again)).Select(b => b.IsChecked).SequenceEqual([true, false]), "the change made since in, the one held out");
            again.Close();

            CommitRow Row() => commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Other.txt held back and put back as the last commit has it by another program is held back no more: changed
    /// again otherwise, it is listed under Changes, ticked, as any change is.</summary>
    private void A_file_held_back_whose_changes_are_put_back_is_held_back_no_more()
    {
        string state = TestFolders.Create("held-back-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            Assert.NotNull(window.Session.HeldBack.Of(window.Vcs.Repository!.Root, "Other.txt"));
            // The change held is read before another program puts it back, as a person's next act comes once the window settled.
            Ui.Settle();
            TestGit.Run(folder, "checkout", "--", "Other.txt");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().All(r => r.Change.Name != "Other.txt"), "Other.txt put back");
            Assert.Null(window.Session.HeldBack.Of(window.Vcs.Repository!.Root, "Other.txt"));
            File.WriteAllText(PathOf("Other.txt"), "newer\n");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => commit.Rows.OfType<CommitGroup>().SingleOrDefault(g => g.Name == "Changes")?.Rows.Any(r => r.Change.Name == "Other.txt" && r.IsChosen) == true,
                "Other.txt changed again under Changes, ticked");
            Assert.Equal(string.Empty, HeldNames(commit));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>Other.txt held back whole and Notes.txt's second change held back stay so as git stashes both and pops them,
    /// the files leaving the list and coming back, and again through the window's own stash and its pop with Other.txt
    /// written just before: Other.txt under Held Back unticked, Notes.txt in part.</summary>
    private void A_file_and_a_change_held_back_stay_held_back_through_a_stash_and_its_pop()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            host.Close();
            Ui.Landed(() => HeldNames(commit) == "Other.txt", "Notes.txt in part under Changes and Other.txt under Held Back");
            string root = window.Vcs.Repository!.Root;

            TestGit.Run(folder, "stash");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => !commit.Rows.OfType<CommitRow>().Any(), "both files stashed");
            Assert.True(window.Session.HeldBack.Of(root, "Other.txt") is null && window.Session.HeldBack.Of(root, "Notes.txt") is null,
                "A hold of a file no longer changed is said to hold a change");
            TestGit.Run(folder, "stash", "pop");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            StillHeld("after git's stash and its pop");

            File.WriteAllText(PathOf("Other.txt"), "newest\n");
            VcsOutcome stashed = Ui.Landed(window.Vcs.StashAsync("Held"), "the window's stash");
            Assert.True(stashed.Succeeded, stashed.Message);
            Ui.Landed(() => !commit.Rows.OfType<CommitRow>().Any(), "both files stashed by the window");
            StashInfo stash = Ui.Landed(window.Vcs.StashesAsync(), "the stashes")[0];
            VcsOutcome popped = Ui.Landed(window.Vcs.UnstashAsync(stash, pop: true), "the window's pop");
            Assert.True(popped.Succeeded, popped.Message);
            StillHeld("after the window's stash and its pop, Other.txt written just before");
        }
        finally
        {
            window.Close();
        }

        void StillHeld(string when)
        {
            Ui.Landed(() => HeldNames(window.CommitView) == "Other.txt", $"Other.txt back under Held Back {when}");
            Ui.Settle();
            CommitRow[] rows = [.. window.CommitView.Rows.OfType<CommitRow>()];
            string root = window.Vcs.Repository!.Root;
            Assert.True(HeldNames(window.CommitView) == "Other.txt" && rows.Single(r => r.Change.Name == "Other.txt").CheckState == false
                && rows.Single(r => r.Change.Name == "Notes.txt").CheckState is null && window.Session.HeldBack.Of(root, "Other.txt") is { Changes: null }
                && window.Session.HeldBack.Of(root, "Notes.txt") is { Changes.Count: 1 }, $"A hold was lost {when}");
        }
    }

    /// <summary>An agent's vcs_commit naming no file commits every change but Other.txt, held back in the Commit window, and
    /// its answer says it left Other.txt out.</summary>
    private void An_agents_commit_that_names_no_file_leaves_out_a_file_held_back_and_says_so()
    {
        string state = TestFolders.Create("held-back-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            string told = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).VcsCommit(message: "The agent's commit"), "the agent's commit");
            Assert.Contains("Other.txt", told, StringComparison.Ordinal);
            Assert.Equal(After, TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.Equal("old\n", TestGit.Run(folder, "show", "HEAD:Other.txt"));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>Other.txt held back and moved by git mv is held back as Moved.txt: the Commit window lists it under Held
    /// Back, unticked, and an agent's commit that names no file leaves it out, naming it.</summary>
    private void A_file_held_back_keeps_its_hold_as_it_is_moved()
    {
        string state = TestFolders.Create("held-back-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            TestGit.Run(folder, "mv", "Other.txt", "Moved.txt");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => HeldNames(commit) == "Moved.txt" && commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Moved.txt").CheckState == false,
                "Moved.txt held back as Other.txt was");
            Assert.Null(window.Session.HeldBack.Of(window.Vcs.Repository!.Root, "Other.txt"));
            string told = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).VcsCommit(message: "Notes alone"), "the agent's commit");
            Assert.Contains("Moved.txt", told, StringComparison.Ordinal);
            Assert.Equal(After, TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.Equal("old\n", TestGit.Run(folder, "show", "HEAD:Other.txt"));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>Other.txt held back while a merge stops before its commit stays unticked in the Commit window, and an agent's
    /// commit that names no file makes the merge's commit without it, naming it, as a merge's commit leaves a file out whole.</summary>
    private void A_file_held_back_is_left_out_of_a_merges_commit()
    {
        string state = TestFolders.Create("held-back-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            TestGit.Run(folder, "switch", "-q", "-c", "feature");
            File.WriteAllText(PathOf("Third.txt"), "third\n");
            TestGit.Run(folder, "add", "Third.txt");
            TestGit.Run(folder, "commit", "-q", "-m", "Third");
            TestGit.Run(folder, "switch", "-q", "main");
            TestGit.Run(folder, "merge", "-q", "--no-commit", "--no-ff", "feature");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => window.Vcs.Merge.CommitsWhole && commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Third.txt"), "the merge and its changes");
            Assert.False(commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").CheckState);
            string told = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).VcsCommit(message: "Merge feature"), "the agent's merge commit");
            Assert.Contains("Other.txt", told, StringComparison.Ordinal);
            Assert.Equal("third\n", TestGit.Run(folder, "show", "HEAD^2:Third.txt"));
            Assert.Equal(After, TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.Equal("old\n", TestGit.Run(folder, "show", "HEAD:Other.txt"));
            Assert.Equal("new\n", File.ReadAllText(PathOf("Other.txt")));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>Each box the person sets moves its file at once, the group's heading agreeing with its boxes: Other.txt
    /// unticked goes under Held Back and ticked again back under Changes; Notes.txt with a change unticked in its diff stays
    /// under Changes in part, saying how many go in (#3615), and a click on its box, showing part, ticks it whole, holding nothing back, where it held the
    /// whole file back; and a click on a group's box ticks every file under it whole.</summary>
    private void A_box_set_moves_its_file_between_Changes_and_Held_Back_and_a_box_showing_part_ticks_whole()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            ListBox list = commit.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, commit.Rows));
            string root = window.Vcs.Repository!.Root;
            CommitRow notes = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
            CommitRow other = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt");

            Ui.Click(BoxOf(list, other));
            Ui.Landed(() => HeldNames(commit) == "Other.txt" && other.CheckState == false, "Other.txt unticked, under Held Back");
            Ui.Click(BoxOf(list, other));
            Ui.Landed(() => HeldNames(commit) == string.Empty && other.CheckState == true, "Other.txt ticked again, back under Changes");
            Assert.Null(window.Session.HeldBack.Of(root, "Other.txt"));

            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            Ui.Landed(() => HeldNames(commit) == string.Empty && notes.CheckState is null, "Notes.txt in part, still under Changes");
            string part = VcsWords.ChangesGoingIn(taken: 1, all: 2).Shown;
            TextBlock? beside = Ui.Row(list, notes).GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text == part);
            Assert.True(beside is not null && beside.Bounds.Width + 0.5 >= beside.TextLayout.WidthIncludingTrailingWhitespace && !beside.TextLayout.TextLines[0].HasCollapsed, $"Notes.txt's row does not say {part} whole beside its name");
            string whole = VcsWords.ChangesGoingInTip(taken: 1, all: 2).Shown;
            Assert.True(Ui.WordsOf(beside, ToolTip.TipProperty) == whole && ReusedRows.TipsShown(Ui.Row(list, notes))?.Contains(whole, StringComparison.Ordinal) == true, "What goes in of Notes.txt is said in whole words by no tip, or not to a screen reader");
            Ui.Click(BoxOf(list, notes));
            Ui.Landed(() => HeldNames(commit) == string.Empty && notes.CheckState == true, "Notes.txt's box, showing part, ticked whole");
            Assert.False(Ui.Row(list, notes).GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == part), $"Notes.txt goes in whole and its row still says {part}");
            Assert.Null(window.Session.HeldBack.Of(root, "Notes.txt"));

            Ui.Click(BoxOf(list, other));
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            Ui.Landed(() => HeldNames(commit) == "Other.txt" && notes.CheckState is null, "Notes.txt in part under Changes and Other.txt under Held Back");
            Ui.Click(BoxOf(list, commit.Rows.OfType<CommitGroup>().Single(g => g.Name == CommitView.HeldBackGroup)));
            Ui.Landed(() => HeldNames(commit) == string.Empty && other.CheckState == true, "Held Back's box ticked every file under it");
            CommitGroup changes = commit.Rows.OfType<CommitGroup>().Single();
            Assert.Null(changes.IsChosen);
            Ui.Click(BoxOf(list, changes));
            Ui.Landed(() => notes.CheckState == true && other.CheckState == true, "Changes' box, showing part, ticked every file under it whole");
            Assert.True(window.Session.HeldBack.Of(root, "Notes.txt") is null && window.Session.HeldBack.Of(root, "Other.txt") is null, "Files ticked whole by their groups' boxes are still held back");
            host.Close();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Notes.txt staged and unstaged again by another program leaves every box as it was, ticked.</summary>
    private void Staging_and_unstaging_a_file_leaves_every_other_files_box_as_it_was()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            TestGit.Run(folder, "add", "Notes.txt");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change is { Name: "Notes.txt", HoldsStaged: true }), "Notes.txt staged");
            TestGit.Run(folder, "reset", "-q", "Notes.txt");
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().All(r => !r.Change.HoldsStaged) && commit.Rows.OfType<CommitRow>().Count() == 2, "Notes.txt unstaged");
            Assert.All(commit.Rows.OfType<CommitRow>(), r => Assert.True(r.CheckState == true, $"{r.Change.Name} came back unticked from a round of staging"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A row's box in the Commit window, a file's, folder's or group's.</summary>
    private static CheckBox BoxOf(ListBox list, object row) => Ui.Row(list, row).GetVisualDescendants().OfType<CheckBox>().First(b => b.IsVisible);

    /// <summary>The names of the files under Held Back, by name.</summary>
    private static string HeldNames(CommitView commit) =>
        string.Join(' ', (commit.Rows.OfType<CommitGroup>().SingleOrDefault(g => g.Name == CommitView.HeldBackGroup)?.Rows ?? []).Select(r => r.Change.Name).Order(StringComparer.Ordinal));

    private MainWindow OpenWithState(string state)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.Perform(AppActions.ShowCommit);
        return window;
    }

    private void A_change_block_can_be_excluded_and_only_the_other_is_committed()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            CommitRow row = window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
            window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            DiffView view = OpenDiffs.ViewOf(host);
            CheckBox[] boxes = Boxes(view);
            Assert.Equal(2, boxes.Length);
            Ui.Click(boxes[1]);
            Assert.Null(row.CheckState);
            Assert.Contains(window.CommitView.GetVisualDescendants().OfType<CheckBox>(), b => ReferenceEquals(b.DataContext, row) && b.IsChecked is null);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitGroup>().SingleOrDefault(g => g.Name == CommitView.HeldBackGroup) is { IsChosen: false } && window.CommitView.Rows.OfType<CommitGroup>().Single(g => g.Name == "Changes").IsChosen is null,
                "Other.txt unticked under Held Back, and Notes.txt in part under Changes, its box showing part");
            window.CommitView.Message = "Only the first change";
            Assert.True(Ui.Landed(window.CommitView.CommitAsync(false), "the partial commit"), window.Status);
            Assert.Equal("ONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            // The diff left open is against the commit just made: the change left out alone differs.
            Ui.Landed(() => view.Left.Document.Snapshot.ToString() == "ONE\ntwo\nthree\nfour\nfive\n" && view.Hunks.Count == 1,
                "the open diff against the commit just made, with the change left out its one difference");
            host.Close();
            Assert.Equal(After, File.ReadAllText(PathOf("Notes.txt")));
            Assert.Contains("Other.txt", TestGit.Run(folder, "diff", "--name-only"), StringComparison.Ordinal);
            Assert.Contains("Notes.txt", TestGit.Run(folder, "diff", "--name-only"), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A change staged and then taken back out of the working tree, beside the line a partial commit of chosen
    /// changes takes (an agent's vcs_commit's lines), stays staged once the commit is made, with the change committed taken
    /// in, as another staged file does; the change left out stays in the working tree alone.</summary>
    private void A_change_only_staged_stays_staged_through_a_commit_of_another_change_of_its_file()
    {
        const string Staged = "one\nTWO\nthree\nfour\nfive\n";
        File.WriteAllText(PathOf("Notes.txt"), Staged);
        TestGit.Run(folder, "add", "Notes.txt", "Other.txt");
        File.WriteAllText(PathOf("Notes.txt"), After);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.Landed(() => window.Vcs.Changes.Count == 2, "the changes");
            FileDiff diff = FileDiff.Compare(Before, TextSnapshot.From(After));
            CommitResult made = Ui.Landed(window.Vcs.CommitAsync([window.Vcs.Changes.Single(c => c.Name == "Notes.txt")], "The first change", false, false,
                partial: new Dictionary<string, PartialCommit> { [PathOf("Notes.txt")] = new(diff, [diff.Hunks[0]]) }), "the partial commit");
            Assert.True(made.Succeeded, made.Commit.Message);
            Assert.Equal("ONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.True(TestGit.Run(folder, "show", ":Notes.txt") == "ONE\nTWO\nthree\nfour\nfive\n",
                $"The change only staged did not stay staged beside the one committed: the index holds\n{TestGit.Run(folder, "show", ":Notes.txt")}");
            Assert.Equal(After, File.ReadAllText(PathOf("Notes.txt")));
            Assert.Equal("Other.txt\n", TestGit.Run(folder, "diff", "--cached", "--name-only", "HEAD", "--", "Other.txt"));
        }
        finally
        {
            window.Close();
        }
    }

    private static CheckBox[] Boxes(DiffView view) =>
        [.. view.GetVisualDescendants().OfType<CheckBox>().Where(b => b.IsVisible && ToolTip.GetTip(b) is string tip && tip.StartsWith("Include change ", StringComparison.Ordinal))];

    /// <summary>A clean filter (Git LFS's, say) runs as git reads a file of the working tree again: a partial commit reads
    /// no file that is as the last commit has it, however many the tree holds.</summary>
    private void A_partial_commit_reads_no_file_unchanged_since_the_last_commit()
    {
        string cleaned = Path.Combine(TestFolders.Create("cleaned-"), "cleaned.txt");
        File.WriteAllText(PathOf("Same.txt"), "same\n");
        TestGit.Run(folder, "add", "Same.txt");
        TestGit.Run(folder, "commit", "-q", "-m", "Same", "--", "Same.txt");
        // Written before the index is, git trusts what it read of the file.
        File.SetLastWriteTimeUtc(PathOf("Same.txt"), DateTime.UtcNow.AddHours(-1));
        TestGit.Run(folder, "status", "--porcelain");
        File.WriteAllText(PathOf(".git/info/attributes"), "*.txt filter=counted\n");
        TestGit.Run(folder, "config", "filter.counted.clean", $"echo %f >>'{cleaned.Replace('\\', '/')}'; cat");
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            host.Close();
            window.CommitView.Message = "The first change";
            Assert.True(Ui.Landed(window.CommitView.CommitAsync(false), "the partial commit"), window.Status);
            Assert.Equal("ONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            string read = File.ReadAllText(cleaned);
            Assert.Contains("Notes.txt", read, StringComparison.Ordinal);
            Assert.False(read.Contains("Same.txt", StringComparison.Ordinal), $"The partial commit read Same.txt again, as every file of the tree:\n{read}");
        }
        finally
        {
            window.Close();
        }
    }

    private void Edits_in_the_diff_keep_the_changes_chosen_and_leave_a_new_change_out()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            CommitRow row = window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
            window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Other.txt").IsChosen = false;
            window.OpenFile(PathOf("Notes.txt"));
            Ui.Settle();
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            DiffView view = OpenDiffs.ViewOf(host);
            Assert.True(view.IsEditable, "The diff of the open file is read-only");
            Ui.Click(Boxes(view)[1]);
            Assert.Null(row.CheckState);

            foreach ((int line, string typed) in (ReadOnlySpan<(int, string)>)[(4, "X"), (0, "Y"), (2, "Z")])
            {
                Ui.Click(view.Right);
                view.Right.GoTo(new TextPosition(line, 0));
                OpenDiffs.KeysOf(host).KeyTextInput(typed);
                Ui.Settle();
            }
            Assert.Equal("YONE\ntwo\nZthree\nfour\nXFIVE\n", view.Right.Document.Snapshot.ToString());
            Assert.Equal([true, false, false], Boxes(view).Select(b => b.IsChecked == true));
            Assert.Null(row.CheckState);

            Ui.Run(window, AppActions.Save);
            host.Close();
            window.CommitView.Message = "The first change, edited";
            Assert.True(Ui.Landed(window.CommitView.CommitAsync(false), "the partial commit"), window.Status);
            Assert.Equal("YONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
            Assert.Equal("YONE\ntwo\nZthree\nfour\nXFIVE\n", File.ReadAllText(PathOf("Notes.txt")));
        }
        finally
        {
            window.Close();
        }
    }

    private void Rollback_of_the_chosen_files_is_refused_while_a_file_goes_in_only_in_part()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changed files");
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            host.Close();
            window.Perform(AppActions.ShowCommit);
            Ui.Settle();
            Button rollback = window.CommitView.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Rollback");
            Ui.Click(rollback);
            Assert.StartsWith("Rollback puts back whole files", window.Status, StringComparison.Ordinal);
            Assert.Equal(After, File.ReadAllText(PathOf("Notes.txt")));
            Assert.Equal("new\n", File.ReadAllText(PathOf("Other.txt")));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_merge_under_way_offers_no_boxes_for_changes()
    {
        TestGit.Run(folder, "reset", "-q", "Other.txt");
        TestGit.Run(folder, "switch", "-q", "-c", "feature");
        File.WriteAllText(PathOf("Third.txt"), "third\n");
        TestGit.Run(folder, "add", "Third.txt");
        TestGit.Run(folder, "commit", "-q", "-m", "Third");
        TestGit.Run(folder, "switch", "-q", "main");
        TestGit.Run(folder, "merge", "-q", "--no-commit", "--no-ff", "feature");
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.Vcs.Merge.CommitsWhole && window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Notes.txt"), "the merge and its changes");
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Assert.Empty(Boxes(OpenDiffs.ViewOf(host)));
            host.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private void A_file_deleted_after_partial_selection_is_not_automatically_selected_whole()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "the changes");
            IDiffHost host = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the diff")!;
            Ui.Click(Boxes(OpenDiffs.ViewOf(host))[1]);
            host.Close();
            File.Delete(PathOf("Notes.txt"));
            Ui.AwaitPumped(window.Vcs.RefreshAsync(), "the deletion read");
            CommitRow row = window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
            Assert.Equal(ChangeKind.Deleted, row.Change.Kind);
            Assert.False(row.IsChosen);

            // Its diff shows no line where the file was, saying it was deleted, every line of the last commit's taken, which has the keys.
            IDiffHost deleted = Ui.Landed(window.ShowDiffAsync(PathOf("Notes.txt")), "the deleted file's diff")!;
            OpenDiffs.ShowsNoFile(OpenDiffs.ViewOf(deleted), MergeSide.Right);
            Ui.Landed(() => OpenDiffs.ViewOf(deleted).Left.IsKeyboardFocusWithin, "the deleted file's diff to give the last commit's side the keys");
            deleted.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private void An_edit_after_selecting_changes_is_refused_without_changing_the_index()
    {
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.Landed(() => window.Vcs.Changes.Count == 2, "the changes");
            window.OpenFile(PathOf("Notes.txt"));
            Ui.Settle();
            FileDiff diff = FileDiff.Compare(Before, window.EditorArea.CodeEditor.Document.Snapshot);
            File.WriteAllText(PathOf("Notes.txt"), After + "later\n");
            string index = TestGit.Run(folder, "write-tree");
            CommitResult result = Ui.Landed(window.Vcs.CommitAsync([window.Vcs.Changes.Single(c => c.Name == "Notes.txt")], "Stale", false, false,
                partial: new Dictionary<string, PartialCommit> { [PathOf("Notes.txt")] = new(diff, [diff.Hunks[0]]) }), "the refused commit");
            Assert.False(result.Succeeded);
            Assert.Contains("review its diff again", result.Commit.Message, StringComparison.Ordinal);
            Assert.Equal(index, TestGit.Run(folder, "write-tree"));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_hook_rejecting_a_partial_commit_keeps_the_index_and_working_file()
    {
        TestGit.Run(folder, "add", "Notes.txt");
        string hook = PathOf(".git/hooks/pre-commit");
        File.WriteAllText(hook, "#!/bin/sh\nexit 1\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(PathOf("Notes.txt"));
            Ui.Settle();
            Ui.Landed(() => window.Vcs.Changes.Count == 2, "the changes");
            FileDiff diff = FileDiff.Compare(Before, window.EditorArea.CodeEditor.Document.Snapshot);
            string index = TestGit.Run(folder, "write-tree");
            string head = TestGit.Run(folder, "rev-parse", "HEAD");
            CommitResult result = Ui.Landed(window.Vcs.CommitAsync([window.Vcs.Changes.Single(c => c.Name == "Notes.txt")], "Rejected", false, false,
                partial: new Dictionary<string, PartialCommit> { [PathOf("Notes.txt")] = new(diff, [diff.Hunks[0]]) }), "the rejected commit");
            Assert.False(result.Succeeded);
            Assert.Equal(index, TestGit.Run(folder, "write-tree"));
            Assert.Equal(head, TestGit.Run(folder, "rev-parse", "HEAD"));
            Assert.Equal(After, File.ReadAllText(PathOf("Notes.txt")));
            Assert.Empty(Directory.GetFiles(PathOf(".git"), "passenger-commit-*"));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A commit of whole files that a hook refuses leaves the index as it was: a change of a chosen file only
    /// staged, taken back out of the working tree since, is still staged, and the file's other changes are not.</summary>
    private void A_hook_rejecting_a_commit_of_whole_files_keeps_what_the_index_staged_of_them()
    {
        const string Staged = "one\nTWO\nthree\nfour\nfive\n";
        File.WriteAllText(PathOf("Notes.txt"), Staged);
        TestGit.Run(folder, "add", "Notes.txt");
        File.WriteAllText(PathOf("Notes.txt"), After);
        File.WriteAllText(PathOf("New.txt"), "new\n");
        string hook = PathOf(".git/hooks/pre-commit");
        File.WriteAllText(hook, "#!/bin/sh\nexit 1\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.Landed(() => window.Vcs.Changes.Count == 3, "the changes");
            string head = TestGit.Run(folder, "rev-parse", "HEAD");
            CommitResult result = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => c.Name is "Notes.txt" or "New.txt")], "Rejected", false, false),
                "the rejected commit");
            Assert.False(result.Succeeded);
            Assert.Equal(head, TestGit.Run(folder, "rev-parse", "HEAD"));
            Assert.True(TestGit.Run(folder, "show", ":Notes.txt") == Staged,
                $"The refused commit did not leave the index as it was: it holds\n{TestGit.Run(folder, "show", ":Notes.txt")}");
            Assert.Equal("New.txt\n", TestGit.Run(folder, "ls-files", "--others", "--exclude-standard"));
            Assert.Equal(After, File.ReadAllText(PathOf("Notes.txt")));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A pre-commit hook that rewrites what is committed and adds a file of its own, both staged, leaves git's index
    /// holding what was committed, for a file committed whole, as staged and in part; what was staged beside the part, and
    /// of a file left out, stays staged (#4219).</summary>
    private void The_index_holds_what_a_hook_made_of_a_commit_and_keeps_what_was_staged_beside_it()
    {
        const string Lines = "one\ntwo\nthree\nfour\nfive\nsix\nseven\n";
        string[] names = ["Whole.txt", "Staged.txt", "Part.txt", "Left.txt"];
        foreach (string name in names)
        {
            File.WriteAllText(PathOf(name), Lines);
        }
        TestGit.Run(folder, "add", "-A");
        TestGit.Run(folder, "commit", "-q", "-m", "Before the hook");
        string hook = PathOf(".git/hooks/pre-commit");
        // As a formatter: "messy" written "neat" in each file the commit changes, in its index and on disk, and a count kept.
        File.WriteAllText(hook, """
            #!/bin/sh
            for file in $(git diff --cached --name-only --diff-filter=M)
            do
                made=$(git show ":$file" | sed 's/messy/neat/' | git hash-object -w --stdin)
                git update-index --cacheinfo "100644,$made,$file"
                sed 's/messy/neat/' "$file" > formatted.tmp && mv formatted.tmp "$file"
            done
            echo commit >> Count.log
            git add Count.log

            """.ReplaceLineEndings("\n"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        File.WriteAllText(PathOf("Whole.txt"), Lines.Replace("one", "messy one"));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Commit("Whole from the disk", null, "Whole.txt");
            Assert.Equal(string.Empty, TestGit.Run(folder, "status", "--porcelain"));

            File.WriteAllText(PathOf("Whole.txt"), Lines.Replace("two", "messy two"));
            File.WriteAllText(PathOf("Staged.txt"), Lines.Replace("one", "messy one"));
            File.WriteAllText(PathOf("Left.txt"), Lines.Replace("one", "messy one"));
            File.WriteAllText(PathOf("Part.txt"), Lines.Replace("seven", "SEVEN"));
            TestGit.Run(folder, "add", "Staged.txt", "Left.txt", "Part.txt");
            string changed = Lines.Replace("one", "messy one").Replace("seven", "SEVEN");
            File.WriteAllText(PathOf("Part.txt"), changed);
            FileDiff diff = FileDiff.Compare(Lines, TextSnapshot.From(changed));
            Commit("One of each", new PartialCommit(diff, [diff.Hunks[0]]), "Whole.txt", "Staged.txt", "Part.txt");
            Assert.Equal(Lines.Replace("one", "neat one"), TestGit.Run(folder, "show", "HEAD:Part.txt"));
            Assert.Equal("Left.txt\nPart.txt\n", TestGit.Run(folder, "diff", "--cached", "--name-only"));
            Assert.Equal(Lines.Replace("one", "neat one").Replace("seven", "SEVEN"), TestGit.Run(folder, "show", ":Part.txt"));
            Assert.Equal(Lines.Replace("one", "messy one"), TestGit.Run(folder, "show", ":Left.txt"));
            Assert.Equal(string.Empty, TestGit.Run(folder, "diff", "--name-only"));

            void Commit(string message, PartialCommit? part, params string[] files)
            {
                Task read = window.Vcs.RefreshAsync();
                Ui.Landed(() => read.IsCompleted && files.All(name => window.Vcs.Changes.Any(c => c.Name == name)), "the changes");
                CommitResult result = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => files.Contains(c.Name))], message, false, false,
                    partial: part is null ? null : new Dictionary<string, PartialCommit> { [PathOf("Part.txt")] = part }), "the commit");
                Assert.True(result.Succeeded, result.Commit.Message);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A Windows-1251 file that nothing names so, reloaded as such: one of its two changes is staged, unstaged and
    /// committed alone, its bytes as the file has them (#4245).</summary>
    private void Lines_of_a_file_read_in_a_chosen_encoding_are_staged_unstaged_and_committed_in_it()
    {
        FileEncoding cyrillic = new("windows-1251", 1251);
        string path = PathOf("Order.txt");
        string before = "один\nдва\nтри\nчетыре\n", after = "ОДИН\nдва\nтри\nЧЕТЫРЕ\n", first = "ОДИН\nдва\nтри\nчетыре\n";
        File.WriteAllBytes(path, cyrillic.Encoding.GetBytes(before));
        TestGit.Run(folder, "add", "--", "Order.txt");
        TestGit.Run(folder, "commit", "-q", "-m", "An order");
        File.WriteAllBytes(path, cyrillic.Encoding.GetBytes(after));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(path);
            Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Order.txt"), "the changed file");
            window.EditorArea.Active!.ReloadIn(cyrillic);
            Assert.Equal(after, window.EditorArea.CodeEditor.Document.Snapshot.ToString());
            FileChange change = window.Vcs.Changes.Single(c => c.Name == "Order.txt");
            FileDiff diff = FileDiff.Compare(before, window.EditorArea.CodeEditor.Document.Snapshot);
            PartialCommit chosen = new(diff, [diff.Hunks[0]]);
            VcsOutcome staged = Ui.Landed(window.Vcs.StageChangesAsync(path, chosen), "the first change staged");
            Assert.True(staged.Succeeded, staged.Message);
            Holds(first, "");
            VcsOutcome unstaged = Ui.Landed(window.Vcs.UnstageChangesAsync(change, diff, chosen.Hunks), "the first change unstaged");
            Assert.True(unstaged.Succeeded, unstaged.Message);
            Holds(before, "");
            CommitResult made = Ui.Landed(window.Vcs.CommitAsync([window.Vcs.Changes.Single(c => c.Name == "Order.txt")], "The first change", false, false,
                partial: new Dictionary<string, PartialCommit> { [path] = chosen }), "the first change committed");
            Assert.True(made.Succeeded, made.Commit.Message);
            Holds(first, "HEAD");
            Assert.Equal(cyrillic.Encoding.GetBytes(after), File.ReadAllBytes(path));

            // What git holds at a revision, its index for none, as the very bytes of a text in the file's encoding.
            void Holds(string text, string revision)
            {
                string same = Path.Combine(folder, ".git", "same.txt");
                File.WriteAllBytes(same, cyrillic.Encoding.GetBytes(text));
                Assert.Equal(TestGit.Run(folder, "hash-object", "--no-filters", same), TestGit.Run(folder, "rev-parse", $"{revision}:Order.txt"));
            }
        }
        finally
        {
            window.Close();
        }
    }

    private void Partial_commits_keep_CRLF_and_the_files_encoding(bool unicode)
    {
        System.Text.Encoding encoding = unicode ? System.Text.Encoding.Unicode : new System.Text.UTF8Encoding(false);
        const string Name = "[notes] caf\u00e9 \u5496\u5561.txt";
        string path = PathOf(Name);
        string before = Before.Replace("\n", "\r\n", StringComparison.Ordinal);
        string after = After.Replace("\n", "\r\n", StringComparison.Ordinal);
        File.WriteAllText(path, before, encoding);
        TestGit.Run(folder, "add", "--", Name);
        TestGit.Run(folder, "commit", "-q", "-m", "Encoded notes");
        File.WriteAllText(path, after, encoding);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(path);
            Ui.Settle();
            Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == Name), "the encoded file");
            FileDiff diff = FileDiff.Compare(before, window.EditorArea.CodeEditor.Document.Snapshot);
            CommitResult result = Ui.Landed(window.Vcs.CommitAsync([window.Vcs.Changes.Single(c => c.Name == Name)], "One encoded change", false, false,
                partial: new Dictionary<string, PartialCommit> { [path] = new(diff, [diff.Hunks[0]]) }), "the encoded partial commit");
            Assert.True(result.Succeeded, result.Commit.Message);
            byte[] bytes = Ui.Landed(window.Vcs.Repository!.BytesAtAsync("HEAD", path), "the committed bytes")!;
            FileText text = FileText.FromBytes(bytes)!;
            Assert.Equal("ONE\r\ntwo\r\nthree\r\nfour\r\nfive\r\n", text.Text);
            Assert.Equal(encoding.CodePage, text.Encoding.CodePage);
            Assert.Equal(after, File.ReadAllText(path, encoding));
        }
        finally
        {
            window.Close();
        }
    }
}
