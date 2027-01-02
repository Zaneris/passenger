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

/// <summary>The trees beside the one shown: branches checked out with the open files saved first, stashes kept, chosen
/// and taken, tags, submodules, and worktrees opened from a branch or Open Worktree and removed once asked.</summary>
[AboutMacOS]
public sealed class VcsBranchTests : VcsRig
{
    /// <summary>The gate's branch, update and stash as one flow: a branch made from the toolbar checked out and going
    /// back reloading the open file, Update Project bringing the upstream's commit into the open file, stashing every
    /// change and new file and unstashing them back, and open files saved before a checkout or rollback and taking what
    /// git puts there, each step the gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void Branches_updates_and_stashes_bring_their_files_in_with_the_open_files_saved_first_and_reloaded()
    {
        using (SharedScope<VcsBranchTests> scope = new())
        {
            scope.Step("a new branch from the toolbar is checked out and going back reloads the open file", t => t.A_new_branch_from_the_toolbar_is_checked_out_and_going_back_reloads_the_open_file(scope));
            scope.Step("stashing puts every change away unsaved and new files too and unstashing brings them back", t => t.Stashing_puts_every_change_away_unsaved_and_new_files_too_and_unstashing_brings_them_back(scope));
            scope.Step("open files are saved before a checkout or a rollback and take what git puts there with no question", t => t.Open_files_are_saved_before_a_checkout_or_a_rollback_and_take_what_git_puts_there_with_no_question(scope));
        }
        Flow.StepApart<VcsBranchTests>("update project brings in the upstreams commit and the open file shows it", t => t.Update_project_brings_in_the_upstreams_commit_and_the_open_file_shows_it());
        Flow.StepApart<VcsBranchTests>("with a tag named as the branch Update Project and Push reach the branch", t => t.With_a_tag_named_as_the_branch_Update_Project_and_Push_reach_the_branch());
    }

    /// <summary>Tags, submodules and worktrees opened from a branch or folder: a tag made, signed, pushed, moved and
    /// deleted, a submodule's move and update, a worktree's life from a branch's menu, and one opened from Open Worktree
    /// or the branches panel as a folder.</summary>
    [AvaloniaFact]
    public void Tags_submodules_and_worktrees_opened_from_a_branch_act_on_the_tree_chosen()
    {
        Flow.Step("a tag made from the log annotated and signed is pushed moved and deleted here and on the remote as its preview said", A_tag_made_from_the_log_annotated_and_signed_is_pushed_moved_and_deleted_here_and_on_the_remote_as_its_preview_said);
        Flow.StepApart<VcsBranchTests>("a submodules move is told in the commit window and the log its folder marked and update submodules checks out the recorded commit", t => t.A_submodules_move_is_told_in_the_commit_window_and_the_log_its_folder_marked_and_Update_Submodules_checks_out_the_recorded_commit());
        Flow.StepApart<VcsBranchTests>("a worktree made from a branchs menu opens in its own window is committed from and removed once asked", t => t.A_worktree_made_from_a_branchs_menu_opens_in_its_own_window_is_committed_from_and_removed_once_asked());
        Flow.StepApart<VcsBranchTests>("a worktree chosen in Open Worktree or the branches panel opens showing what this window shows of the repository (false)", t => t.A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(false));
    }

    /// <summary>Open Worktree on solutions and across windows: opening a worktree with the window's solution, removing a
    /// chosen worktree once asked, and listing worktrees last used first while marking and leaving one another window has
    /// open.</summary>
    [AvaloniaFact]
    public void Open_Worktree_opens_solutions_lists_last_used_first_and_deletes_only_closed_worktrees()
    {
        Flow.Step("a worktree chosen in Open Worktree or the branches panel opens showing what this window shows of the repository (true)", () => A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(true));
        Flow.StepApart<VcsBranchTests>("delete in Open Worktree removes the worktree chosen once asked and keeps the rest listed", t => t.Delete_in_Open_Worktree_removes_the_worktree_chosen_once_asked_and_keeps_the_rest_listed());
        Flow.StepApart<VcsBranchTests>("a worktree being removed says so on its rows until it has gone or why it stayed while the others open", t => t.A_worktree_being_removed_says_so_on_its_rows_until_it_has_gone_or_why_it_stayed_while_the_others_open());
        Flow.StepApart<VcsBranchTests>("Open Worktree lists the worktrees last used first and marks one another window has open which Delete leaves", t => t.Open_Worktree_lists_the_worktrees_last_used_first_and_marks_one_another_window_has_open_which_Delete_leaves());
    }

    /// <summary>Stash and Unstash as one flow, each step the check one test made in an instance of its own: nothing to
    /// stash refused saying so, Backspace in Unstash keeping every stash and Delete asking before dropping the one
    /// chosen, Enter and a double click showing a stash's files beside the working tree's and popping nothing, Unstash
    /// taking the stash chosen though another program stashed or dropped since, and a stash leaving the log as it
    /// was.</summary>
    [AvaloniaFact]
    public void Stash_and_Unstash_keep_every_stash_take_the_one_chosen_and_leave_the_log_as_it_was()
    {
        using SharedScope<VcsBranchTests> scope = new();
        scope.Step("stash changes with nothing to stash is refused saying so", t => t.Stash_changes_with_nothing_to_stash_is_refused_saying_so(scope));
        scope.Step("backspace in unstash changes keeps every stash and delete asks before dropping the chosen one once", t => t.Backspace_in_unstash_changes_keeps_every_stash_and_delete_asks_before_dropping_the_chosen_one_once(scope));
        scope.Step("enter or a double click on a stash shows its files beside the working tree and pops nothing", t => t.Enter_or_a_double_click_on_a_stash_shows_its_files_beside_the_working_tree_and_pops_nothing(scope));
        scope.Step("unstash changes takes the stash chosen though another program stashed or dropped since the list was read", t => t.Unstash_changes_takes_the_stash_chosen_though_another_program_stashed_or_dropped_since_the_list_was_read(scope));
        scope.Step("stashing a change and a new file leaves the git log as it was", t => t.Stashing_a_change_and_a_new_file_leaves_the_git_log_as_it_was(scope));
        scope.Step("the commit windows stashes list each stashs files and diffs then apply pop and drop it as said and undo brings a dropped one back", t => t.The_commit_windows_stashes_list_each_stashs_files_and_diffs_then_apply_pop_and_drop_it_as_said_and_undo_brings_a_dropped_one_back(scope));
    }

    private void A_new_branch_from_the_toolbar_is_checked_out_and_going_back_reloads_the_open_file(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        window.ShowNewBranch();
        Ui.Settle();
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = "feature/sale";
        Task submitted = popup.SubmitAsync();
        Ui.Landed(() => submitted.IsCompleted && window.Vcs.Branch == "feature/sale", "the new branch checked out");
        Assert.False(window.IsPopupOpen);

        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        window.Vcs.ReloadOpenFiles();
        Ui.Landed(() => Text(window).Contains("count += 2", StringComparison.Ordinal), "the branch's text");
        Task<VcsOutcome> checkout = window.Vcs.CheckoutAsync("main");
        VcsOutcome checkedOut = Ui.Landed(checkout, "the checkout done");
        Assert.True(checkedOut.Succeeded, checkedOut.Message);
        Assert.Equal("main", window.Vcs.Branch);
        Assert.Equal(Original, Text(window));
        Assert.False(window.EditorArea.Active!.IsModified);
    }

    private void Update_project_brings_in_the_upstreams_commit_and_the_open_file_shows_it()
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");

        MainWindow window = Ui.OpenFolder(clone, languageServer: false);
        window.OpenFile(Path.Combine(clone, "Shop.cs"));
        Ui.Settle();
        Assert.Equal("main", window.Vcs.Branch);
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => Text(window).Contains("long count", StringComparison.Ordinal), "the upstream's change in the open file");
        Ui.Landed(() => window.Status?.StartsWith("Updated", StringComparison.Ordinal) == true, "the update's end in the status bar");
        Assert.False(window.EditorArea.Active!.IsModified);
        window.Close();
    }

    /// <summary>A branch 1.0 beside a tag 1.0, whose short name git writes heads/1.0 (#3984): Update Project brings in its upstream's
    /// commit, Push sends its own, and one that tracks nothing yet goes to the remote under its own name.</summary>
    private void With_a_tag_named_as_the_branch_Update_Project_and_Push_reach_the_branch()
    {
        string served = TestFolders.Create("git-served-");
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "--bare", folder, served);
        TestGit.Run(served, "branch", "1.0", "main");
        Git("clone", "-q", "-c", "core.autocrlf=false", "-b", "1.0", served, clone);
        TestGit.Author(clone);
        TestGit.Run(clone, "tag", "1.0");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        Git("push", "-q", served, "HEAD:refs/heads/1.0");

        MainWindow window = Ui.OpenFolder(clone, languageServer: false);
        window.OpenFile(Path.Combine(clone, "Shop.cs"));
        Ui.Settle();
        Assert.Equal("1.0", window.Vcs.Branch);
        VcsOutcome updated = Ui.Landed(window.Vcs.UpdateAsync(), "the update's end");
        Assert.True(updated.Succeeded, $"Update Project on a branch named like a tag: {updated.Message}");
        Ui.Landed(() => Text(window).Contains("long count", StringComparison.Ordinal), "the upstream's change in the open file");

        Commit("Two");
        VcsOutcome pushed = Ui.Landed(window.Vcs.PushAsync(ask: false), "the push's end");
        Assert.True(pushed.Succeeded, $"Push on a branch named like a tag: {pushed.Message}");
        Assert.Equal(At(clone, "refs/heads/1.0"), At(served, "refs/heads/1.0"));

        TestGit.Run(clone, "switch", "-q", "-c", "2.0");
        TestGit.Run(clone, "tag", "2.0");
        Commit("Three");
        VcsOutcome first = Ui.Landed(window.Vcs.PushAsync(ask: false), "the first push's end");
        Assert.True(first.Succeeded, $"The first push of a branch named like a tag: {first.Message}");
        Assert.Equal(At(clone, "refs/heads/2.0"), At(served, "refs/heads/2.0"));

        // Another branch is rebased onto it, not onto the tag, which stands a commit behind (#4132).
        TestGit.Run(clone, "switch", "-q", "-c", "topic", "refs/heads/1.0");
        Commit("Four");
        TestGit.Run(clone, "switch", "-q", "2.0");
        Ui.WaitFor(() => window.Vcs.Branch == "2.0" && !window.Vcs.IsBusy, "the branch checked out in the window");
        BranchInfo topic = Ui.Await(window.Vcs.LocalBranchesAsync(), "the branches").Single(branch => branch.Name == "topic");
        VcsOutcome rebased = Ui.Landed(window.Vcs.CheckoutAndRebaseAsync(topic), "the rebase's end");
        Assert.True(rebased.Succeeded, $"Checkout and Rebase onto a branch named like a tag: {rebased.Message}");
        Assert.Equal(("topic", At(clone, "refs/heads/2.0")), (TestGit.Run(clone, "branch", "--show-current").Trim(), At(clone, "topic~1")));
        window.Close();

        void Commit(string subject) => TestGit.Run(clone, "commit", "-q", "--allow-empty", "-m", subject);

        static string At(string repository, string branch) => TestGit.Run(repository, "rev-parse", branch).Trim();
    }

    private void Stashing_puts_every_change_away_unsaved_and_new_files_too_and_unstashing_brings_them_back(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, "a new file\n");

        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Half-done count";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash made");
        Ui.Landed(() => Text(window) == Original, $"the file back as the commit has it ({window.Status})");
        Assert.False(File.Exists(notes));
        Assert.False(window.EditorArea.Active!.IsModified);
        Assert.Contains("Half-done count", Git("stash", "list"), StringComparison.Ordinal);

        Task<UnstashPopup?> showing = window.ShowUnstashAsync();
        UnstashPopup unstash = Ui.Landed(showing, "the stashes")!;
        Assert.Contains("Half-done count", Assert.Single(unstash.Stashes).Message, StringComparison.Ordinal);
        Task popping = unstash.PopAsync();
        Ui.Landed(() => popping.IsCompleted && Text(window).Contains("long int count", StringComparison.Ordinal), "the change back in the open file");
        Assert.True(File.Exists(notes));
        Assert.Empty(Git("stash", "list"));
        Assert.False(window.IsPopupOpen);
    }

    /// <summary>Stash Changes with nothing changed makes no stash and says so, in its popup and the status bar, where git
    /// says nothing failed.</summary>
    private void Stash_changes_with_nothing_to_stash_is_refused_saying_so(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Nothing at all";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash's answer");
        Assert.Equal("No local changes to save", stash.Problem);
        Assert.Equal("No local changes to save", window.Status);
        Assert.Empty(Stashes());
    }

    private void Backspace_in_unstash_changes_keeps_every_stash_and_delete_asks_before_dropping_the_chosen_one_once(SharedScope scope)
    {
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// older\n");
        Git("stash", "push", "-m", "Older");
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// newer\n");
        Git("stash", "push", "-m", "Newer");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        List<string> asked = [];
        bool agree = false;
        window.Confirm = (title, text, yes) =>
        {
            asked.Add($"{title} {text}");
            return Task.FromResult(agree);
        };
        Task<UnstashPopup?> showing = window.ShowUnstashAsync();
        UnstashPopup unstash = Ui.Landed(showing, "the stashes")!;
        Assert.Equal(2, unstash.Stashes.Count);
        Ui.Settle();
        Assert.True(window.FocusManager?.GetFocusedElement() is Avalonia.Controls.ListBoxItem { DataContext: StashInfo { Index: 0 } },
            $"Unstash Changes opened with {window.FocusManager?.GetFocusedElement()?.GetType().Name} taking the keys, not the newest stash's row");

        // Backspace, the key a Mac labels delete, does nothing at all.
        Ui.Press(window, "BACK_SPACE");
        Ui.Landed(() => !window.Vcs.IsBusy, "the end of whatever Backspace began");
        Assert.True(Stashes().Length == 2, $"Backspace in Unstash Changes dropped a stash, leaving [{string.Join(", ", Stashes())}]");
        Assert.Empty(asked);
        Assert.True(window.IsPopupOpen, "Backspace closed Unstash Changes");

        // The keymap's Delete, its last key (⌘⌫ on a Mac), asks to drop the stash chosen, as Drop's tip names it.
        IReadOnlyList<Shortcut> deletes = AppActions.Keymap().ShortcutsFor(EditorActions.Delete);
        Ui.Press(window, deletes[^1].First.Notation());
        Ui.Landed(() => !window.Vcs.IsBusy, "the end of whatever Delete began");
        Assert.Equal(2, Stashes().Length);
        string question = Assert.Single(asked);
        StashInfo newest = unstash.Stashes[0];
        Assert.Equal($"{VcsWords.DropStashTitle.Shown} {VcsWords.DropStashAsked("Newer", GitHashes.Short(newest.Commit)).Shown}", question);
        Assert.True(window.IsPopupOpen, "Answering no to the drop closed Unstash Changes");

        agree = true;
        Avalonia.Controls.Button[] buttons = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(unstash).OfType<Avalonia.Controls.Button>()];
        Assert.Equal("Drop Apply Pop", string.Join(' ', buttons.Select(b => Ui.WordsOf(b))));
        Assert.Equal($"Drop ({KeyWords.Of(deletes[0]).Shown})", ActionTips.Of(buttons[0]));
        window.KeyPress(Avalonia.Input.Key.Delete, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        Assert.All(buttons, b => Assert.False(b.IsEnabled, $"{b.Content} could be pressed while a drop ran"));
        window.KeyPress(Avalonia.Input.Key.Delete, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        // Raised, not clicked: a pointer never reaches a button that is off, and this checks its handler refuses too.
#pragma warning disable RS0030
        buttons[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
#pragma warning restore RS0030
        Assert.True(window.IsPopupOpen, "A second drop pressed while the first ran closed Unstash Changes before it ended");
        Ui.Landed(() => !window.IsPopupOpen, "the drop's end");
        Assert.Equal(2, asked.Count);
        Assert.Equal("On main: Older", Assert.Single(Stashes()));
        Assert.StartsWith("Dropped", window.Status, StringComparison.Ordinal);

        // Undo brings it back at once, as the question said, the keys left where the popup leaves them: with a file open, and with none (#3610).
        Undone("with a file open");
        Assert.True(window.EditorArea.CloseAll(), "The open files did not close");
        UnstashPopup more = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Ui.Settle();
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(more).OfType<Avalonia.Controls.Button>().First());
        Ui.Landed(() => !window.IsPopupOpen && Stashes().Length == 1, "the newer stash dropped again");
        Undone("with none");

        void Undone(string where)
        {
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.Landed(() => Stashes().Length == 2, $"the dropped stash brought back by Undo pressed at once {where}, the keys on {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        }
    }

    /// <summary>Enter on a stash in Unstash Changes, and a double click, apply and drop nothing: the popup closes for a tab
    /// of the Git window listing the files the stash holds, a change and a file git did not track, each opening as the stash
    /// has it beside the working tree's, a second stash's in a tab of its own; Pop alone puts a stash back.</summary>
    private void Enter_or_a_double_click_on_a_stash_shows_its_files_beside_the_working_tree_and_pops_nothing(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        string longer = Original.Replace("int count", "long count", StringComparison.Ordinal);
        File.WriteAllText(shop, Original + "// older\n");
        Git("stash", "push", "-m", "Older");
        File.WriteAllText(shop, longer);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "a new file\n");
        Git("stash", "push", "--include-untracked", "-m", "Half-done count");
        MainWindow window = OpenOrSwitch(scope);

        UnstashPopup unstash = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.False(window.IsPopupOpen, "Enter on a stash left Unstash Changes open");
        WorkingTreeDiffView files = Assert.IsType<WorkingTreeDiffView>(window.GitWindow.Shown);
        Ui.Landed(() => files.Files.Count == 2, $"the stash's files, where the tab lists [{string.Join(", ", files.Files.Select(f => f.Name))}]");
        Assert.Equal(["Log", "Compare stash@{0} and Working Tree"], window.GitWindow.Titles);
        Assert.Equal(["Notes.txt Unversioned", "Shop.cs Modified"], files.Files.Select(f => $"{f.Name} {f.Kind}"));
        Assert.True(Stashes() is ["On main: Half-done count", "On main: Older"] && File.ReadAllText(shop) == Original && !File.Exists(Path.Combine(folder, "Notes.txt")),
            $"Enter on a stash applied or dropped one, leaving [{string.Join(", ", Stashes())}] and Shop.cs as [{File.ReadAllText(shop)}]");

        foreach ((string name, string stashed, string now) in (ReadOnlySpan<(string, string, string)>)[("Shop.cs", longer, Original), ("Notes.txt", "a new file\n", "")])
        {
            Ui.Click(Ui.Row(files.List, files.RowOf(files.Files.Single(f => f.Name == name))));
            Ui.Press(window, "ENTER");
            IDiffHost diff = OpenDiffs.Landed(window, $"{name} as the stash has it beside the working tree's");
            DiffView view = OpenDiffs.ViewOf(diff);
            Assert.True(view.Left.Document.Snapshot.ToString() == stashed && view.Right.Document.Snapshot.ToString() == now,
                $"{name}'s diff with the stash showed [{view.Left.Document.Snapshot}] beside [{view.Right.Document.Snapshot}]; the status bar says \"{window.Status}\"");
            Assert.Equal($"{name}: stash@{{0}} and your version", OpenDiffs.TitleOf(diff));
            diff.Close();
            Ui.Settle();
        }

        // A double click on the older stash: its own tab, and still nothing applied or dropped.
        UnstashPopup again = Ui.Landed(window.ShowUnstashAsync(), "the stashes again")!;
        Ui.Settle();
        Ui.DoubleClick(Ui.Row(Find(again, again.Stashes), again.Stashes[1]));
        Assert.False(window.IsPopupOpen, "A double click on a stash left Unstash Changes open");
        WorkingTreeDiffView older = Assert.IsType<WorkingTreeDiffView>(window.GitWindow.Shown);
        Ui.Landed(() => older.Files.Count == 1, $"the older stash's files, where its tab lists [{string.Join(", ", older.Files.Select(f => f.Name))}]");
        Assert.Equal(["Log", "Compare stash@{0} and Working Tree", "Compare stash@{1} and Working Tree"], window.GitWindow.Titles);
        Assert.Equal(2, Stashes().Length);
        Assert.Equal(Original, File.ReadAllText(shop));
    }

    /// <summary>Unstash Changes acts on the stash chosen, by its commit: another program stashing while the list is open
    /// moves it down the list, and Drop and Pop still take that one, never the newer stash in its old place; one another
    /// program dropped meanwhile is refused, saying so.</summary>
    private void Unstash_changes_takes_the_stash_chosen_though_another_program_stashed_or_dropped_since_the_list_was_read(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        File.AppendAllText(shop, "// older\n");
        Git("stash", "push", "-m", "Older");
        MainWindow window = OpenOrSwitch(scope);
        window.Confirm = (_, _, _) => Task.FromResult(true);

        UnstashPopup dropping = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Assert.Equal("On main: Older", Assert.Single(dropping.Stashes).Message);
        File.AppendAllText(shop, "// newer\n");
        Git("stash", "push", "-m", "Newer");
        Task dropped = dropping.DropAsync();
        Ui.Landed(() => dropped.IsCompleted, "the drop");
        Assert.True(Stashes() is ["On main: Newer"], $"Drop of Older, after another program stashed Newer, left [{string.Join(", ", Stashes())}]");
        Assert.Equal(VcsWords.DroppedStash("Older").Shown, window.Status);

        UnstashPopup popping = Ui.Landed(window.ShowUnstashAsync(), "the stashes again")!;
        Assert.Equal("On main: Newer", Assert.Single(popping.Stashes).Message);
        File.AppendAllText(shop, "// newest\n");
        Git("stash", "push", "-m", "Newest");
        Task popped = popping.PopAsync();
        Ui.Landed(() => popped.IsCompleted, "the pop");
        Assert.True(Stashes() is ["On main: Newest"], $"Pop of Newer, after another program stashed Newest, left [{string.Join(", ", Stashes())}]");
        Assert.Equal(Original + "// newer\n", File.ReadAllText(shop));

        UnstashPopup gone = Ui.Landed(window.ShowUnstashAsync(), "the stashes once more")!;
        Git("stash", "drop");
        Task refused = gone.DropAsync();
        Ui.Landed(() => refused.IsCompleted, "the drop's refusal");
        Assert.Empty(Stashes());
        Assert.Equal(GitWords.StashGone("Newest").Shown, window.Status);
    }

    /// <summary>Stash Changes leaves new files in place once its box for them is unticked and puts them away with it ticked;
    /// the Commit window's Stashes tab lists both, newest first, by message, branch and age, opens one to its files (its new
    /// file among them) and a file's diff beside what it was, says what Pop, Apply and Drop do with it in words and git's,
    /// applies one keeping it, pops the other dropping it, and drops the last once asked, whose Undo puts it back.</summary>
    private void The_commit_windows_stashes_list_each_stashs_files_and_diffs_then_apply_pop_and_drop_it_as_said_and_undo_brings_a_dropped_one_back(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        string notes = Path.Combine(folder, "Notes.txt");
        MainWindow window = OpenOrSwitch(scope);
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        File.WriteAllText(notes, "a new file\n");
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        Assert.Equal(MainWindow.IncludeNewFiles.English, stash.Option!.Content);
        Assert.True(stash.Option.IsChecked, "Stash Changes offered to leave new files out to begin with");
        Ui.Click(stash.Option);
        stash.Text = "Count only";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted && Text(window) == Original, $"the change stashed and the file as the commit has it ({window.Status})");
        Assert.True(File.Exists(notes), "Stash Changes with its new files' box unticked put Notes.txt away");
        stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Notes too";
        stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted && !File.Exists(notes), "the new file stashed");
        Assert.Equal(["On main: Notes too", "On main: Count only"], Stashes());

        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.Perform(AppActions.ShowCommit);
        CommitView view = window.CommitView;
        Ui.OpenTab(view.StashesTab);
        Assert.True(view.ShowsStashes, "The Stashes tab's click left the changes shown");
        StashesView stashes = view.Stashes;
        Ui.Landed(() => stashes.Stashes.Count == 2, "the stashes listed");
        Assert.Equal(["Notes too", "Count only"], stashes.Rows.OfType<StashNode>().Select(r => r.Said.Message));
        Assert.Equal("main", stashes.Rows.OfType<StashNode>().First().Said.Branch);
        Ui.Await(stashes.ChooseAsync(1, "Shop.cs"), "Count only's files");
        Assert.Equal(
            [
                "Pop puts the changes to Shop.cs back into your files and drops the stash; Apply puts them back and keeps it.",
                "Where your files changed the same lines since, git stops for the conflicts and the stash stays.",
                "Drop deletes it without putting anything back; Undo brings it back while git keeps its commit.",
            ], stashes.WhatItDoes);
        Assert.Equal("git stash pop stash@{1}\ngit stash apply stash@{1}\ngit stash drop stash@{1}", stashes.GitWords);
        // A stash's file has what every changed file has, and stands under its folder where the changes are grouped so.
        stashes.FocusRows();
        Ui.Press(window, Ui.Shortcut(AppActions.CopyPath));
        Ui.WaitFor(() => Ui.Clipboard(window) == Path.Combine(PathNames.Canonical(folder), "Shop.cs"), () => $"the stashed file's path on the clipboard, which holds {Ui.Clipboard(window)}");
        window.Vcs.GroupsByDirectory = true;
        Ui.Settle();
        Assert.True(stashes.Chosen is { } still && still.Said.Message == "Count only" && stashes.Rows.OfType<ChangedFile>().Single().Change.Name == "Shop.cs", "Group by Directory let go of the stash's file chosen");
        window.Vcs.GroupsByDirectory = false;
        Ui.Settle();
        stashes.FocusRows();
        Ui.Press(window, "ENTER");
        IDiffHost diff = OpenDiffs.Landed(window, "the stashed file's diff");
        Assert.Equal(Original, OpenDiffs.ViewOf(diff).Left.Document.Snapshot.ToString());
        Assert.Equal(Original.Replace("int count", "long int count", StringComparison.Ordinal), OpenDiffs.ViewOf(diff).Right.Document.Snapshot.ToString());
        diff.Close();
        Ui.Await(stashes.ChooseAsync(0, "Notes.txt"), "Notes too's files");
        Assert.StartsWith("Pop puts the new file Notes.txt back", stashes.WhatItDoes[0], StringComparison.Ordinal);

        Ui.Await(stashes.ChooseAsync(1), "Count only chosen");
        Ui.Click(stashes.ApplyButton);
        Ui.Landed(() => !window.Vcs.IsBusy && Text(window).Contains("long int count", StringComparison.Ordinal), "the stash applied to the open file");
        Assert.Equal(["On main: Notes too", "On main: Count only"], Stashes());
        Ui.Await(stashes.ChooseAsync(0), "Notes too chosen");
        Ui.Click(stashes.PopButton);
        Ui.Landed(() => !window.Vcs.IsBusy && File.Exists(notes) && stashes.Stashes.Count == 1, "the stash popped and dropped");
        Assert.Equal(["On main: Count only"], Stashes());

        List<string> asked = [];
        window.Confirm = (title, text, _) =>
        {
            asked.Add($"{title}: {text}");
            return Task.FromResult(true);
        };
        string kept = Git("rev-parse", "stash@{0}").Trim();
        Ui.Await(stashes.ChooseAsync(0), "Count only chosen again");
        Ui.Click(stashes.DropButton);
        Ui.Landed(() => !window.Vcs.IsBusy && stashes.Stashes.Count == 0, "the stash dropped");
        Assert.Equal([$"Drop Stash: Drop the stash \"Count only\" without putting its changes back? Undo brings it back while git keeps its commit, {GitHashes.Short(kept)}."], asked);
        Assert.Empty(Stashes());
        Assert.NotNull(stashes.Placeholder);
        Assert.True(stashes.IsKeyboardFocusWithin, "Once its last stash was dropped the Stashes tab let go of the keys, so Undo would take the open file's own step");
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Stashes() is ["On main: Count only"] && stashes.Stashes.Count == 1, () => $"Undo to put the dropped stash back ({window.Status})");
        Assert.Equal(kept, Git("rev-parse", "stash@{0}").Trim());

        // One an agent drops comes back the same way.
        Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GitAct("drop"), "an agent's drop of the stash");
        Ui.Landed(() => !window.Vcs.IsBusy && Stashes().Length == 0 && stashes.Stashes.Count == 0, "the stash the agent dropped gone");
        stashes.FocusRows();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Stashes() is ["On main: Count only"], () => $"Undo to put back the stash an agent dropped ({window.Status})");
    }

    private void Stashing_a_change_and_a_new_file_leaves_the_git_log_as_it_was(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 1, "the log");
        string before = Listed(log);
        window.Perform(AppActions.FocusEditor);

        // A stash with a new file in it is three commits of git's own under refs/stash.
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "a new file\n");
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Half-done count";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash made");
        Assert.Single(Stashes());

        Task reading = log.LoadAsync();
        Ui.Landed(() => reading.IsCompleted, "the log read again");
        Assert.True(Listed(log) == before, $"After one stash the log lists\n{Listed(log)}\nwhere it listed\n{before}");

        static string Listed(GitLogView log) => string.Join('\n', log.Rows.Select(r => $"{r.Commit.Subject} ({string.Join(", ", r.Commit.Refs)})"));
    }

    /// <summary>New Tag… from a commit of the log makes an annotated tag signed with the repository's SSH key and pushes it,
    /// the dialog saying so in words and in git's before anything runs; Move Tag… from the tag's menu moves it to HEAD and
    /// pushes it in place of the remote's; a tag whose remote has its own of the name asks before replacing it; and Delete
    /// on Remote… then Delete take it off the remote and out of the repository, each saying what it means for others.</summary>
    private void A_tag_made_from_the_log_annotated_and_signed_is_pushed_moved_and_deleted_here_and_on_the_remote_as_its_preview_said()
    {
        Assert.SkipWhen(TestSshKeys.WhyNot is not null, TestSshKeys.WhyNot ?? string.Empty);
        string origin = TestFolders.Create("tag-origin-");
        string keys = TestFolders.Create("tag-keys-");
        try
        {
            string key = Ui.AwaitPumped(Waiting.Apart(() => TestSshKeys.MakeAsync(keys, "tagger")), "the key tags are signed with", TimeSpan.FromMinutes(1));
            File.WriteAllText(Path.Combine(keys, "allowed_signers"), $"tests@passenger.invalid {TestSshKeys.Public(key)}\n");
            Git("config", GitConfigKeys.GpgFormat, "ssh");
            Git("config", GitConfigKeys.UserSigningKey, key + ".pub");
            Git("config", GitConfigKeys.GpgSshAllowedSignersFile, Path.Combine(keys, "allowed_signers"));
            TestGit.Run(origin, "init", "-q", "--bare", "-b", "main");
            Git("remote", "add", "origin", origin);
            File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
            Git("commit", "-q", "-am", "Twice");
            string first = Git("rev-parse", "HEAD~1").Trim();
            string twice = Git("rev-parse", "HEAD").Trim();
            MainWindow window = Open();
            window.Perform(AppActions.ShowGit);
            GitLogView log = window.GitLog;
            Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "First"), "the log");
            log.Select(log.Rows.First(r => r.Commit.Subject == "First").Commit);
            Ui.ChooseFromMenu(Find(log, log.Rows), "New Tag…");
            Ui.WaitFor(() => window.TagWindow is { IsVisible: true }, "the New Tag dialog");
            TagDialog dialog = DialogButtonsTests.Check(window.TagWindow!);
            Assert.Equal(first, dialog.AtBox.Text);
            Ui.Settle();
            Assert.True(dialog.Problem.Length == 0, $"New Tag said why it will not make the tag before anything was typed: {dialog.Problem}");
            dialog.KeyTextInput("v1.0");
            Ui.Click(dialog.KindBox[true]);
            Ui.Click(dialog.MessageBox);
            dialog.KeyTextInput("Release one");
            Ui.Click(dialog.SignBox);
            dialog.PushBox.SelectedIndex = 1;
            Ui.Settle();
            string at = $"{GitHashes.Short(first)} (First)";
            Assert.Equal(
                [
                    $"Makes an annotated tag v1.0 at {at}.",
                    "Keeps the message, you as its tagger and the time with it; signs it with SSH key tagger.pub, so whoever fetches it can check it is yours.",
                    "Pushes it to origin, where whoever fetches from origin gets it.",
                ], dialog.WhatItDoes);
            Assert.Equal($"git tag -a -s -m \"…\" v1.0 {GitHashes.Short(first)}\ngit push origin v1.0", dialog.GitWords);
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.TagWindow is null && !window.Vcs.IsBusy, "the tag made and pushed");
            Assert.Equal($"Tagged {GitHashes.Short(first)} as v1.0, annotated and signed and pushed it to origin, where whoever fetches gets it", window.Status);
            Assert.Equal(first, TestGit.Run(origin, "rev-parse", "v1.0^{commit}").Trim());
            Assert.Equal("Release one", Git("tag", "-l", "--format=%(contents:subject)", "v1.0").Trim());
            Git("tag", "-v", "v1.0");

            BranchesPanel panel = window.GitBranches;
            ListBox branches = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Select("v1.0"), "the tag in the branches panel");
            Ui.ChooseFromMenu(branches, "Move Tag…");
            Ui.WaitFor(() => window.TagWindow is { IsVisible: true }, "the Move Tag dialog");
            dialog = DialogButtonsTests.Check(window.TagWindow!);
            Ui.Landed(() => dialog.MessageBox.Text == "Release one", "the tag's own message to keep");
            Assert.True(dialog.KindBox.Choice, "Move Tag… of an annotated tag offered to make it lightweight");
            dialog.PushBox.SelectedIndex = 1;
            Ui.Settle();
            Assert.Equal(
                [
                    $"Moves v1.0 from {at} to {GitHashes.Short(twice)} (Twice).",
                    "Keeps the message, you as its tagger and the time with it.",
                    "Pushes it to origin in place of the v1.0 there, if it has one: whoever fetched that one keeps it until they fetch tags again with --force.",
                ], dialog.WhatItDoes);
            Assert.Equal("Move Tag", Ui.WordsOf(dialog.CreateButton));
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.TagWindow is null && !window.Vcs.IsBusy, "the tag moved and pushed");
            Assert.Equal($"Moved v1.0 from {GitHashes.Short(first)} to {GitHashes.Short(twice)} here and on origin: whoever fetched it before keeps it where it was", window.Status);
            Assert.Equal(twice, TestGit.Run(origin, "rev-parse", "v1.0^{commit}").Trim());

            Git("tag", "v2", first);
            Git("push", "-q", "origin", "v2");
            Git("tag", "-f", "v2", twice);
            List<string> asked = [];
            window.Confirm = (title, _, _) =>
            {
                asked.Add(title);
                return Task.FromResult(true);
            };
            window.Perform(AppActions.GitLogRefresh);
            Ui.Landed(() => panel.Select("v2"), "the second tag in the branches panel");
            Ui.ChooseFromMenu(branches, "Push…");
            Ui.Landed(() => asked.Count == 1 && !window.Vcs.IsBusy, "the question whether to replace origin's own v2");
            Assert.Equal("Replace origin's Tag v2", asked[0]);
            Assert.Equal(twice, TestGit.Run(origin, "rev-parse", "v2^{commit}").Trim());

            Assert.True(panel.Select("v1.0"));
            Ui.ChooseFromMenu(branches, "Delete on Remote…");
            Ui.Landed(() => asked.Count == 2 && !window.Vcs.IsBusy, "the tag deleted on origin");
            Assert.Equal("Delete Tag on Remote", asked[1]);
            Assert.DoesNotContain("v1.0", TestGit.Run(origin, "tag").Split('\n'));
            Assert.Contains("v1.0", Git("tag").Split('\n'));
            bool agrees = false;
            window.Confirm = (title, _, _) =>
            {
                asked.Add(title);
                return Task.FromResult(agrees);
            };
            Ui.Click(Ui.Row(branches, panel.Selected!));
            Ui.Press(window, "DELETE");
            Ui.Landed(() => asked.Count == 3 && !window.Vcs.IsBusy, "the question before the tag is deleted here");
            Assert.Equal(Passenger.App.Vcs.VcsWords.DeleteTagTitle.Shown, asked[2]);
            Assert.True(Git("tag").Split('\n').Contains("v1.0"), "Delete took the tag though the person said no");
            agrees = true;
            Ui.ChooseFromMenu(branches, "Delete");
            Ui.Landed(() => !Git("tag").Split('\n').Contains("v1.0") && !window.Vcs.IsBusy, "the tag deleted here");
            Assert.StartsWith("Deleted tag v1.0 here: a remote that has it keeps it", window.Status, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(origin);
            TestFolders.Delete(keys);
        }
    }

    /// <summary>New Worktree from a branch's menu checks it out beside the repository, saying so first, in a window of its own
    /// whose commit this window's log shows and its branches say is checked out there, Checkout greyed; Remove Worktree…,
    /// refused while a window shows it, asks once it is closed, its folder going to the Trash off the window's thread, its
    /// stage said and keys answered meanwhile, git forgetting it, the branch kept; one git makes and removes outside
    /// Passenger, moving no ref, the branches panel lists and drops.</summary>
    private void A_worktree_made_from_a_branchs_menu_opens_in_its_own_window_is_committed_from_and_removed_once_asked()
    {
        Git("branch", "feature");
        string beside = Worktrees.Beside(PathNames.Canonical(folder), "feature");
        string elsewhere = TestFolders.Create("git-worktree-");
        try
        {
            MainWindow window = Open();
            window.Perform(AppActions.ShowGit);
            BranchesPanel panel = window.GitBranches;
            ListBox rows = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Select("feature"), "feature in the branches panel");
            Ui.ChooseFromMenu(rows, "New Worktree from 'feature'…");
            Ui.WaitFor(() => window.WorktreeWindow is { IsVisible: true }, "the New Worktree dialog");
            WorktreeDialog dialog = DialogButtonsTests.Check(window.WorktreeWindow!);
            Ui.Settle();
            Assert.False(dialog.KindBox.Choice, "feature, checked out nowhere, was not offered as the branch to check out");
            Assert.Equal(beside, dialog.FolderBox.Text);
            Assert.Equal(
                [
                    $"Checks feature out in {Path.GetFileName(beside)}, a folder beside this repository's: a second working tree of this repository, with files and staged changes of its own, sharing every commit, branch, tag and stash with this one.",
                    "While feature is checked out there, no other worktree can check it out: git keeps a branch in one worktree at a time.",
                    "Opens it in a new window, trusted as this repository is.",
                ], dialog.WhatItDoes);
            Assert.Equal($"git worktree add ../{Path.GetFileName(beside)} feature", dialog.GitWords);
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.WorktreeWindow is null && PassengerApp.Windows.Any(w => w.Folder is { } shown && PathNames.Same(shown, beside)), "the worktree's own window");
            MainWindow other = PassengerApp.Windows.Single(w => w.Folder is { } shown && PathNames.Same(shown, beside));
            Ui.Landed(() => other.Vcs.Branch == "feature", "the worktree's window on feature");
            Ui.Landed(() => panel.Worktrees.Any(w => PathNames.Same(PathNames.Canonical(w.Folder), beside)), "the worktree just made listed in the branches panel, before any commit moves a branch");

            File.WriteAllText(Path.Combine(beside, "Shop.cs"), Original.Replace("count++", "count += 3", StringComparison.Ordinal));
            other.Perform(AppActions.Commit);
            Ui.Landed(() => other.CommitView.Chosen.Any(c => c.Name == "Shop.cs"), "the worktree's change offered to commit");
            Ui.Landed(() => other.FocusManager?.GetFocusedElement() is TextBox, "the commit message to have the keys");
            other.KeyTextInput("Feature");
            Ui.Press(other, OperatingSystem.IsMacOS() ? "meta Enter" : "control Enter");
            Ui.Landed(() => Git("log", "-1", "--format=%s", "feature").Trim() == "Feature", "the commit on feature, made from the worktree's window");
            Assert.Equal("main", window.Vcs.Branch);
            Ui.Landed(() => window.GitLog.Rows.Any(r => r.Commit.Subject == "Feature"), "the worktree's commit in this window's log");

            Ui.Landed(() => panel.Branches.Any(b => b.Name == "feature" && b.Worktree is not null), "feature read as checked out in the worktree");
            MenuItem checkout = panel.Menu(panel.Branches.Single(b => b.Name == "feature")).OfType<MenuItem>().Single(i => i.Header as string == "Checkout");
            Ui.Landed(() => !checkout.IsEnabled, "Checkout of feature greyed");
            Assert.Contains("is checked out in the worktree", Ui.WordsOf(checkout, ToolTip.TipProperty), StringComparison.Ordinal);
            WorktreeInfo made = panel.Worktrees.Single(w => PathNames.Same(PathNames.Canonical(w.Folder), beside));
            MenuItem refused = panel.WorktreeMenu(made).OfType<MenuItem>().Single(i => i.Header as string == "Remove Worktree…");
            Assert.False(refused.IsEnabled, "Remove Worktree… was offered while a window showed the worktree");

            File.WriteAllText(Path.Combine(beside, "Notes.txt"), "notes\n");
            other.Close();
            Ui.Settle();
            List<string> asked = [];
            window.Confirm = (_, text, _) =>
            {
                asked.Add(text);
                return Task.FromResult(true);
            };
            Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), beside))));
            // The folder's move to the Trash held: the window says the removal's stage and answers a key meanwhile.
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task trashing = window.Vcs.HoldNextTrash(release.Task);
            BranchNode? chosen = panel.Selected;
            Ui.Press(window, "DELETE", settle: false);
            Ui.PumpUntil(() => trashing.IsCompleted, "the worktree's move to the Trash, held");
            Assert.Equal($"Removing the worktree {Path.GetFileName(beside)}…", window.Status);
            window.KeyPress(Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
            Ui.PumpUntil(() => panel.Selected != chosen, "Up in the branches panel while the worktree's folder went to the Trash");
            Assert.True(Directory.Exists(beside), "The worktree's folder went to the Trash while its move was held");
            release.SetResult();
            Ui.Landed(() => !Directory.Exists(beside) && !window.Vcs.IsBusy, "the worktree's folder moved to the Trash");
            Assert.Contains("1 file changed there that no commit holds goes to the Trash with it", Assert.Single(asked), StringComparison.Ordinal);
            string trashed = Path.Combine(trash, Path.GetFileName(beside));
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(trashed, "Notes.txt")));
            Assert.StartsWith($"Moved to the Trash, as {PathNames.Shown(trashed, null)}, the folder of the worktree {Path.GetFileName(beside)}; feature and its commits stay",
                window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain(Path.GetFileName(beside), Git("worktree", "list"), StringComparison.Ordinal);
            Assert.Contains("feature", Git("branch", "--list", "feature"), StringComparison.Ordinal);
            Ui.Landed(() => panel.Worktrees.All(w => w.IsMain) && panel.Branches.Single(b => b.Name == "feature").Worktree is null,
                "the removed worktree gone from the branches panel, and feature read as checked out nowhere");

            // A worktree git makes and removes outside Passenger moves no ref: the panel follows it all the same.
            string outside = PathNames.Canonical(Path.Combine(elsewhere, "outside"));
            string refs = Git("for-each-ref", "--format=%(refname) %(objectname)") + Git("rev-parse", "HEAD");
            Git("worktree", "add", "-q", outside, "feature");
            Ui.WaitFor(() => panel.Worktrees.Any(w => PathNames.Same(PathNames.Canonical(w.Folder), outside)) && panel.Branches.Single(b => b.Name == "feature").Worktree is not null,
                () => $"the worktree git made outside Passenger in the branches panel, which lists [{string.Join(", ", panel.Worktrees.Select(w => w.Name))}]");
            Git("worktree", "remove", outside);
            Ui.WaitFor(() => panel.Worktrees.All(w => w.IsMain) && panel.Branches.Single(b => b.Name == "feature").Worktree is null,
                () => $"the worktree git removed outside Passenger gone from the branches panel, which lists [{string.Join(", ", panel.Worktrees.Select(w => w.Name))}]");
            Assert.Equal(refs, Git("for-each-ref", "--format=%(refname) %(objectname)") + Git("rev-parse", "HEAD"));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(beside);
            TestFolders.Delete(elsewhere);
        }
    }

    /// <summary>Open Worktree…, greyed with no other worktree, lists them by what each has checked out, this window's first,
    /// the next chosen; Enter on this window's only closes it, the command key's opens another in a window of its own, and
    /// Enter where Open project in says, a window that has it brought forward: its folder for a window on the repository's,
    /// with <paramref name="solution"/> the solution at this window's path below its top; the branches panel's Open and Open
    /// in New Window open the same, as Enter and the command key's Enter do.</summary>
    private void A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(bool solution)
    {
        const string Below = "src/backend/App.slnx";
        TestFolders.Write(folder, Below, "<Solution />\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Solution");
        string worktrees = TestFolders.Create("git-worktree-");
        string twins = TestFolders.Create("git-twin-");
        try
        {
            string tree = PathNames.Canonical(Path.Combine(worktrees, "feature"));
            string expected = solution ? PathNames.Canonical(Path.Combine(tree, Below)) : tree;
            MainWindow window = Ui.OpenFolder(solution ? Path.Combine(folder, Below) : folder, languageServer: false);
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            Assert.Equal(Refusals.NoOtherWorktree.Shown, window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
            Git("worktree", "add", "-q", "-b", "feature", tree);
            Assert.Null(window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
            string? shown = window.Folder;
            WorktreesPopup Listed(bool elsewhere = false)
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                WorktreesPopup listed = (WorktreesPopup)window.Popup!;
                Assert.Equal([$"main {Path.GetFileName(PathNames.Canonical(folder))} here", "feature feature"], listed.Rows.Select(r => $"{r.Label} {r.Detail}{(r.Here ? " here" : "")}"));
                Assert.Equal(elsewhere ? ["main, this window", "feature, open in another window"] : ["main, this window"], Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(listed).OfType<ShrinkingRow>()
                    .Select(Avalonia.Automation.AutomationProperties.GetName).Where(name => name is not null));
                Assert.Equal([IconKeys.Check, elsewhere ? IconKeys.OtherWindow : null], Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(listed).OfType<ShrinkingRow>()
                    .Where(row => row.Children is [RowIcon, RowIcon, ..]).Select(row => ((RowIcon)row.Children[0]).DataKey));
                Assert.True(listed.Selected is { Here: false, Label.Shown: "feature" }, $"The list opens with {listed.Selected?.Label.Shown} chosen, so Enter would not open the next worktree");
                return listed;
            }
            void OpensApart(Action? chosenAgain = null)
            {
                Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, expected)),
                    () => $"a window of its own on {expected}: the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");
                Assert.Null(window.Popup);
                Assert.Equal(shown, window.Folder);
                MainWindow other = PassengerApp.Windows.Single(w => w != window);
                Assert.Equal(solution ? PathNames.Canonical(Path.Combine(tree, "src", "backend")) : tree, other.Folder);
                if (chosenAgain is not null)
                {
                    PassengerApp.BringForward(window);
                    chosenAgain();
                    Ui.WaitFor(() => PassengerApp.Front == other, () => $"the worktree's own window brought forward: {PassengerApp.Front?.Folder ?? "none"} is in front");
                    Assert.Equal(2, PassengerApp.Windows.Count);
                    Assert.Equal(shown, window.Folder);
                }
                other.Close();
                Ui.Settle();
            }

            foreach (string enter in (string[])["ENTER", Ui.Command("ENTER")])
            {
                Listed();
                Ui.Press(window, "UP");
                Ui.Press(window, enter);
                Assert.Null(window.Popup);
                Assert.Equal(shown, window.Folder);
                Assert.Same(window, Assert.Single(PassengerApp.Windows));
            }

            Listed();
            Ui.Press(window, Ui.Command("ENTER"));
            OpensApart(() =>
            {
                Listed(elsewhere: true);
                Ui.Press(window, "ENTER");
            });

            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.NewWindow });
            WorktreesPopup popup = Listed();
            window.KeyTextInput("feat");
            Ui.Settle();
            Assert.Equal(["feature"], popup.Rows.Select(r => r.Label.Shown));
            Ui.Press(window, "ENTER");
            OpensApart();

            window.Perform(AppActions.ShowGit);
            BranchesPanel panel = window.GitBranches;
            ListBox rows = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Rows.Any(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), tree)), "the worktree in the branches panel");
            void ChooseInPanel(string item)
            {
                Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), tree))));
                Ui.ChooseFromMenu(rows, item);
            }
            ChooseInPanel("Open");
            OpensApart();
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            ChooseInPanel("Open in New Window");
            OpensApart(() => ChooseInPanel("Open"));

            // One that shows something else of the worktree than this window does shows it all the same.
            MainWindow showing = PassengerApp.OpenProject(solution ? tree : Path.Combine(tree, Below), OpenTarget.NewWindow, window);
            Ui.Landed(() => showing.Vcs.Branch == "feature", "the repository of the window on something else of the worktree read");
            PassengerApp.BringForward(window);
            ChooseInPanel("Open");
            Ui.WaitFor(() => PassengerApp.Front == showing, () => $"the window on the worktree brought forward: {PassengerApp.Front?.Folder ?? "none"} is in front");
            Assert.Equal(2, PassengerApp.Windows.Count);
            Assert.Equal(shown, window.Folder);
            showing.Close();
            Ui.Settle();

            ChooseInPanel("Open");
            Ui.WaitFor(() => window.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, expected),
                () => $"this window on {expected}, as Open project in says: it has {window.WorkspaceModel?.OpenedAs ?? window.Folder ?? "nothing"} open");
            Assert.Same(window, Assert.Single(PassengerApp.Windows));

            // Another worktree whose folder has this one's name is told apart by its folder's path, in the list and the panel.
            Git("worktree", "add", "-q", "-b", "twin", Path.Combine(twins, "feature"));
            string[] apart = [.. ((string[])[$"feature ({Path.GetFileName(worktrees)})", $"feature ({Path.GetFileName(twins)})"]).Order(StringComparer.Ordinal)];
            Assert.True(window.Perform(AppActions.Worktrees), window.Status);
            Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
            Assert.Equal(apart, ((WorktreesPopup)window.Popup!).Rows.Where(r => r.Label.Shown is "feature" or "twin").Select(r => r.Detail.Shown).Order(StringComparer.Ordinal));
            Ui.Press(window, "ESCAPE");
            window.Perform(AppActions.ShowGit);
            BranchesPanel twinned = window.GitBranches;
            Ui.Landed(() => twinned.Rows.Count(r => r.Worktree is { IsMain: false }) == 2, "the second worktree named feature in the branches panel");
            Assert.Equal(apart, twinned.Rows.Where(r => r.Worktree is { IsMain: false }).Select(r => r.Said.Shown).Order(StringComparer.Ordinal));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
            TestFolders.Delete(twins);
        }
    }

    /// <summary>#3489: agreed to, a worktree's removal is said on its row in Open Worktree… and the branches panel for as long
    /// as its folder takes, the popup the person's meanwhile: that row opens nothing, asked for again the list opens with it
    /// marked, and another worktree opens. Gone, the row leaves; one that stays says why in the popup.</summary>
    private void A_worktree_being_removed_says_so_on_its_rows_until_it_has_gone_or_why_it_stayed_while_the_others_open()
    {
        string worktrees = PathNames.Canonical(TestFolders.Create("git-worktree-"));
        foreach (string name in (string[])["one", "two", "three"])
        {
            Git("worktree", "add", "-q", "-b", name, Path.Combine(worktrees, name));
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => window.GitBranches.Worktrees.Count == 4, "the worktrees in the branches panel");
        // In sight, so what its row draws is what the person sees.
        Ui.Row((ListBox)Find(window.GitBranches, window.GitBranches.Rows), window.GitBranches.Rows.Single(r => r.Worktree is { Name: "one" }));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string delete = AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[0].First.Notation();

        WorktreesPopup popup = Listed();
        TaskCompletionSource trashed = Remove(popup, "one");
        Assert.True(Row(popup, "one") is { Going: true }, "The row of the worktree being removed does not say so");
        Assert.Equal(VcsWords.BeingRemoved, WorktreesPopup.Removing(window.Vcs.RemovalOf(window.GitBranches.Worktrees.Single(w => w.Name == "one"))));
        Ui.PumpUntil(() => Drawn(window.GitBranches).Any(words => words.Contains(VcsWords.BeingRemoved.Shown, StringComparison.Ordinal)), "the branches panel's row to say it is being removed");
        Ui.Press(window, "ENTER", settle: false);
        Assert.True(window.Popup == popup && PassengerApp.Windows.Count == 1, "Enter took the worktree being removed");

        // Asked for again, it opens with the row marked and another chosen, which opens.
        Ui.Press(window, "ESCAPE", settle: false);
        popup = Listed();
        Assert.True(Row(popup, "one") is { Going: true } && popup.Selected is { Going: false, Here: false }, $"Open Worktree… opened on {popup.Selected?.Label.Shown}, its row for one going {Row(popup, "one")?.Going}");
        Choose(popup, "two");
        Ui.Press(window, Ui.Command("ENTER"), settle: false);
        Ui.PumpUntil(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, Path.Combine(worktrees, "two"))), "the worktree two in a window of its own while one is going");
        PassengerApp.Windows.Single(w => w != window).Close();
        PassengerApp.BringForward(window);
        popup = Listed();
        trashed.SetResult();
        Ui.WaitFor(() => Row(popup, "one") is null && window.GitBranches.Worktrees.All(w => w.Name != "one"), "the worktree gone from both lists");
        Assert.Null(popup.SaidUnder);

        // The Trash refuses the next, with no popup open: why it stayed is said as one opens, until that one closes.
        trashed = Remove(popup, "three");
        Ui.Press(window, "ESCAPE", settle: false);
        Trash.Folder = Path.Combine(folder, "Shop.cs");
        trashed.SetResult();
        WorktreeInfo three = window.GitBranches.Worktrees.Single(w => w.Name == "three");
        Ui.WaitFor(() => window.Vcs.RemovalOf(three)?.Stayed is not null, "the removal that failed known");
        popup = Listed();
        Assert.True(Row(popup, "three")?.Removal?.Stayed is { } why && popup.SaidUnder == why.Shown, $"The popup says {popup.SaidUnder ?? "nothing"} of the worktree that stayed");
        Assert.True(window.GitBranches.Rows.Single(r => r.Worktree?.Name == "three").Removal is { Stayed: not null }, "The branches panel does not say that it stayed");
        Ui.Press(window, "ESCAPE");
        Assert.Null(window.GitBranches.Rows.Single(r => r.Worktree?.Name == "three").Removal);
        popup = Listed();
        Assert.True(Row(popup, "three") is { Removal: null } && popup.SaidUnder is null, "Seen once, why the worktree stayed is said again");
        window.Close();

        WorktreesPopup Listed()
        {
            Assert.True(window.Perform(AppActions.Worktrees), window.Status);
            Ui.PumpUntil(() => window.Popup is WorktreesPopup, "Open Worktree's list");
            return (WorktreesPopup)window.Popup!;
        }

        static WorktreeRow? Row(WorktreesPopup listed, string name) => listed.Rows.FirstOrDefault(r => r.Label.Shown == name);

        void Choose(WorktreesPopup listed, string name)
        {
            for (int moved = 0; moved < listed.Rows.Count && listed.Selected?.Label.Shown != name; moved++)
            {
                Ui.Press(window, listed.Rows.ToList().FindIndex(r => r.Label.Shown == name) < listed.Rows.ToList().IndexOf(listed.Selected!) ? "UP" : "DOWN", settle: false);
            }
            Assert.Equal(name, listed.Selected?.Label.Shown);
        }

        // Delete on a row, its folder's move to the Trash held until what is given back is set.
        TaskCompletionSource Remove(WorktreesPopup listed, string name)
        {
            Choose(listed, name);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task trashing = window.Vcs.HoldNextTrash(release.Task);
            Ui.Press(window, delete, settle: false);
            Ui.PumpUntil(() => trashing.IsCompleted, $"the move of {name} to the Trash, held");
            return release;
        }

        static IEnumerable<string> Drawn(Avalonia.Controls.Control view) => view.GetVisualDescendants().OfType<TextBlock>().Select(words => words.Text ?? string.Empty);
    }

    /// <summary>Delete in Open Worktree… (the keymap's Delete, ⌘⌫ too on a Mac, as its hint names it) removes the worktree
    /// chosen as Remove Worktree… asks, its row gone, the rest listed and the search keeping the keys; the main worktree, a
    /// locked one, one another window shows or opens meanwhile, and a window's own are refused saying why, Cancel keeps it,
    /// Delete with text in the search edits it, Backspace removes nothing, and nothing is taken while a removal waits.</summary>
    private void Delete_in_Open_Worktree_removes_the_worktree_chosen_once_asked_and_keeps_the_rest_listed()
    {
        string worktrees = TestFolders.Create("git-worktree-");
        try
        {
            string here = Path.GetFileName(PathNames.Canonical(folder));
            string one = PathNames.Canonical(Path.Combine(worktrees, "one"));
            // Each made an hour before the one listed above it, so the list's order is one, three, two whatever the clock's grain.
            foreach ((string name, int hours) in ((string, int)[])[("one", 0), ("two", 2), ("three", 1)])
            {
                Git("worktree", "add", "-q", "-b", name, Path.Combine(worktrees, name));
                string made = Path.Combine(folder, ".git", "worktrees", name, "gitdir");
                File.SetLastWriteTimeUtc(made, File.GetLastWriteTimeUtc(made).AddHours(-hours));
            }
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            IReadOnlyList<Shortcut> deletes = AppActions.Keymap().ShortcutsFor(EditorActions.Delete);
            string delete = deletes[0].First.Notation();
            string lastDelete = deletes[^1].First.Notation();
            ConfirmDialog? Asking() => window.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible);
            WorktreesPopup Listed()
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                return (WorktreesPopup)window.Popup!;
            }
            string Rows(WorktreesPopup listed) => string.Join(", ", listed.Rows.Select(r => r.Label.Shown));
            string Keys() => $"{window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"} has the keys";
            ConfirmDialog Asked()
            {
                Ui.WaitFor(() => Asking() is not null, () => $"Delete's question for the worktree one: the status bar says \"{window.Status}\" and {Keys()}");
                ConfirmDialog question = DialogButtonsTests.Check(Asking()!);
                string said = question.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)
                    .FirstOrDefault(t => t.StartsWith("Move the folder of the worktree one, ", StringComparison.Ordinal)) ?? string.Empty;
                Assert.True(question.Title == "Remove Worktree" && said.EndsWith(", to the Trash and have git forget the worktree? 1 file changed there that no "
                    + "commit holds goes to the Trash with it, to be found there. The branch one and its commits stay.", StringComparison.Ordinal),
                    $"Delete asked \"{question.Title}: {said}\", not as Remove Worktree… asks");
                return question;
            }

            string? elsewhere = Ui.Await(window.Vcs.LocalBranchesAsync(), "the branches").Single(b => b.Name == "one").CheckedOutElsewhere;
            Assert.True(elsewhere == one, $"The branch one is said to be checked out in {elsewhere}, not as the system writes {one}");

            WorktreesPopup popup = Listed();
            Assert.Equal($"Open a worktree; {KeyWords.Of(WorktreesPopup.ApartKey).Shown} for a new window, {KeyWords.Of(deletes[0]).Shown} to remove it",
                popup.GetVisualDescendants().OfType<TextBox>().Single().PlaceholderText);
            Assert.Equal("main, one, three, two", Rows(popup));
            Ui.Press(window, "UP");
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal($"{here} is the repository's main worktree, which holds the repository itself", window.Status);
            Assert.Equal("main, one, three, two", Rows(popup));

            // With text in the search the key is the text's own; the search emptied, it is the list's again.
            window.KeyTextInput("tw");
            Ui.Press(window, "LEFT");
            Ui.Press(window, "LEFT");
            Ui.Press(window, "DELETE");
            Ui.Settle();
            Assert.Equal("w", popup.Query);
            Assert.Equal("two", Rows(popup));
            Ui.Press(window, "DELETE");
            Ui.Settle();
            Assert.Equal(string.Empty, popup.Query);
            Assert.True(Asking() is null && Directory.Exists(Path.Combine(worktrees, "two")), "Delete in the search's text asked to remove a worktree");
            Assert.True(popup.Selected is { Label.Shown: "one" }, $"The search emptied, {popup.Selected?.Label.Shown} is chosen");

            Ui.Press(window, Ui.Command("ENTER"));
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, one)), "the worktree one in a window of its own");
            MainWindow other = PassengerApp.Windows.Single(w => w != window);
            PassengerApp.BringForward(window);
            popup = Listed();
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal("A window shows one: close it there first", window.Status);
            Assert.True(Asking() is null && Directory.Exists(one), "Delete asked to remove a worktree another window shows");
            Assert.Same(popup, window.Popup);
            Ui.Press(window, "ESCAPE");
            other.Close();
            Ui.Settle();
            popup = Listed();

            // With git unable to read the worktree, the question says so, never that everything there is committed (#4100).
            string index = Path.Combine(folder, ".git", "worktrees", "one", "index");
            byte[] whole = File.ReadAllBytes(index);
            File.WriteAllBytes(index, "no index"u8.ToArray());
            Ui.Press(window, lastDelete);
            Ui.WaitFor(() => Asking() is not null, () => $"Delete's question for a worktree git can't read: the status bar says \"{window.Status}\" and {Keys()}");
            string[] unread = VcsWords.TrashUnreadWorktreeBranchStays(name: "one", folder: PathNames.Shown(one, null), why: Passenger.Core.Words.Verbatim("|"), branch: "one").Shown.Split('|');
            Assert.Contains(DialogButtonsTests.Check(Asking()!).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty),
                t => t.StartsWith(unread[0], StringComparison.Ordinal) && t.EndsWith(unread[1], StringComparison.Ordinal) && t.Length > unread[0].Length + unread[1].Length);
            Ui.ClickButton(Asking()!, "Cancel");
            Ui.WaitFor(() => Asking() is null, "the question of a worktree git can't read answered");
            File.WriteAllBytes(index, whole);

            File.WriteAllText(Path.Combine(one, "Notes.txt"), "notes\n");
            Ui.Press(window, lastDelete);
            Ui.ClickButton(Asked(), "Cancel");
            Ui.WaitFor(() => Asking() is null, "Delete's question answered");
            Assert.True(Directory.Exists(one), "Cancel to Delete's question removed the worktree");
            Assert.Equal("main, one, three, two", Rows(popup));

            Ui.Press(window, lastDelete);
            Ui.ClickButton(Asked(), "Remove");
            Ui.WaitFor(() => popup.Rows.Count == 3 && !window.Vcs.IsBusy, () => $"the worktree one gone from the list, which has {Rows(popup)}: the status bar says \"{window.Status}\"");
            Assert.Same(popup, window.Popup);
            Assert.Equal("main, three, two", Rows(popup));
            Assert.True(popup.Selected is { Label.Shown: "three" }, $"The row gone, {popup.Selected?.Label.Shown} is chosen, not the row that came into its place");
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(trash, "one", "Notes.txt")));
            Assert.StartsWith("Moved to the Trash", window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain("/one", Git("worktree", "list").Replace('\\', '/'), StringComparison.Ordinal);
            Assert.Contains("one", Git("branch", "--list", "one"), StringComparison.Ordinal);

            // The search has the keys back from the question: what is typed narrows the list left.
            window.KeyTextInput("tw");
            Ui.Settle();
            Assert.True(Rows(popup) == "two", $"Typed after the question, the list shows {Rows(popup)} and {Keys()}");

            // Backspace only ever edits the search: with nothing left to take, it removes nothing.
            Ui.Press(window, "BACK_SPACE");
            Ui.Press(window, "BACK_SPACE");
            Ui.Press(window, "BACK_SPACE");
            Ui.Settle();
            Assert.Equal(string.Empty, popup.Query);
            Assert.True(Asking() is null && popup.Selected is { Label.Shown: "three" }, "Backspace in an empty search asked to remove a worktree");

            // From here the question is held unanswered, as git reading a large worktree's changes holds it, the list keeping the keys.
            List<string> asked = [];
            TaskCompletionSource<bool> held = new();
            window.Confirm = (title, text, yes) =>
            {
                asked.Add($"{title}: {text} [{yes}]");
                return held.Task;
            };

            // While a removal waits for its answer, a second Delete asks nothing and neither Enter takes the worktree going.
            string three = PathNames.Canonical(Path.Combine(worktrees, "three"));
            Ui.Press(window, delete);
            Ui.WaitFor(() => asked.Count == 1, () => $"Delete's question for the worktree three: the status bar says \"{window.Status}\"");
            Ui.Press(window, delete);
            Ui.Press(window, "ENTER");
            Ui.Press(window, Ui.Command("ENTER"));
            Ui.Settle();
            Assert.Single(asked);
            Assert.True(window.Popup == popup && !popup.InNewWindow && PassengerApp.Windows.Count == 1 && PathNames.Same(window.Folder!, PathNames.Canonical(folder)),
                $"Enter while the worktree three was being removed opened it: {PassengerApp.Windows.Count} windows, this one on {window.Folder}");
            held.SetResult(false);
            Ui.Settle();

            // A window that opens the worktree while the question stands keeps it, whatever the answer.
            held = new TaskCompletionSource<bool>();
            Ui.Press(window, delete);
            Ui.WaitFor(() => asked.Count == 2, () => $"Delete's question for the worktree three again: the status bar says \"{window.Status}\"");
            window.OpenWorktree(three, newWindow: true);
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, three)), "the worktree three in a window of its own");
            other = PassengerApp.Windows.Single(w => w != window);
            held.SetResult(true);
            Ui.WaitFor(() => window.Status == "A window shows three: close it there first", () => $"the removal refused once a window showed three: the status bar says \"{window.Status}\"");
            Assert.True(Directory.Exists(three), "A yes to Delete's question threw away a worktree a window had opened meanwhile");

            // A linked worktree's own window refuses it too, as the main worktree's does.
            Ui.Landed(() => other.Vcs.Branch == "three", "the other window's repository read");
            Assert.True(other.Perform(AppActions.Worktrees), other.Status);
            Ui.WaitFor(() => other.Popup is WorktreesPopup, () => $"the other window's list: its status bar says \"{other.Status}\"");
            Ui.Press(other, "UP");
            Ui.Press(other, delete);
            Ui.Settle();
            Assert.Equal("This window shows three: open another to remove it", other.Status);
            Assert.True(asked.Count == 2 && Directory.Exists(three), $"Delete asked to remove the worktree its own window shows: {string.Join("; ", asked.Skip(2))}");
            other.Close();
            Ui.Settle();
            PassengerApp.BringForward(window);
            if (window.Popup is not null)
            {
                Ui.Press(window, "ESCAPE");
            }

            Git("worktree", "lock", Path.Combine(worktrees, "two"));
            popup = Listed();
            Ui.Press(window, "DOWN");
            Assert.True(popup.Selected is { Label.Shown: "two" }, $"{popup.Selected?.Label.Shown} is chosen, not two");
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal("two is locked", window.Status);
            Assert.True(asked.Count == 2 && Directory.Exists(Path.Combine(worktrees, "two")), $"Delete asked to remove a locked worktree: {string.Join("; ", asked.Skip(2))}");
            Git("worktree", "unlock", Path.Combine(worktrees, "two"));
            Ui.Press(window, "ESCAPE");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>Open Worktree… lists, after this window's, the worktrees last used first: one never opened by when git made
    /// it, which a status, a commit and a checkout there leave alone on every system, and one opened by when it last was;
    /// a worktree another window has open is marked down the left edge, said in its row's name and tip, chosen brings that
    /// window forward and is never removed, whatever each window shows of its worktree: a solution below its top, or its top.</summary>
    private void Open_Worktree_lists_the_worktrees_last_used_first_and_marks_one_another_window_has_open_which_Delete_leaves()
    {
        const string Below = "src/backend/App.slnx";
        TestFolders.Write(folder, Below, "<Solution />\n");
        Git("add", "-A");
        Git("commit", "-q", "--allow-empty", "-m", "Solution");
        string worktrees = TestFolders.Create("git-worktree-");
        string settings = TestFolders.Create("git-worktree-state-");
        try
        {
            string main = PathNames.Canonical(folder);
            string Tree(string name) => PathNames.Canonical(Path.Combine(worktrees, name));
            string MadeFile(string name) => Path.Combine(folder, ".git", "worktrees", name, "gitdir");
            // Two made long ago, the one git lists first the later, so they are listed as git lists them too.
            Git("worktree", "add", "-q", "-b", "one", Path.Combine(worktrees, "one"));
            Git("worktree", "add", "-q", "-b", "two", Path.Combine(worktrees, "two"));
            File.SetLastWriteTimeUtc(MadeFile("one"), File.GetLastWriteTimeUtc(MadeFile("one")).AddHours(-1));
            File.SetLastWriteTimeUtc(MadeFile("two"), File.GetLastWriteTimeUtc(MadeFile("two")).AddHours(-2));
            MainWindow window = Ui.Keeping(folder, settings);
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            WorktreesPopup Listed()
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                return (WorktreesPopup)window.Popup!;
            }
            string Rows(WorktreesPopup listed) => string.Join(", ", listed.Rows.Select(r => r.Label.Shown));
            void Opens(string tree)
            {
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.Folder is { } shown && PathNames.Same(shown, tree) && window.Vcs.Repository is { } read && PathNames.Same(read.Root, tree),
                    () => $"this window on {tree}: it shows {window.Folder ?? "nothing"}");
                Ui.Settle();
            }

            WorktreesPopup popup = Listed();
            Assert.Equal("main, one, two", Rows(popup));

            // One opened in a window of its own, then one made a moment ago and never opened: the new one is second.
            Ui.Press(window, Ui.Command("ENTER"));
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, Tree("one"))), "the worktree one in a window of its own");
            MainWindow other = PassengerApp.Windows.Single(w => w != window);
            Git("worktree", "add", "-q", "-b", "three", Path.Combine(worktrees, "three"));
            DateTime made = File.GetLastWriteTimeUtc(MadeFile("three"));
            TestGit.Run(Tree("three"), "status");
            File.WriteAllText(Path.Combine(Tree("three"), "Notes.txt"), "notes\n");
            TestGit.Run(Tree("three"), "add", "-A");
            TestGit.Run(Tree("three"), "commit", "-q", "-m", "Notes");
            TestGit.Run(Tree("three"), "checkout", "-q", "-b", "four");
            TestGit.Run(Tree("three"), "checkout", "-q", "three");
            Assert.True(made == File.GetLastWriteTimeUtc(MadeFile("three")),
                $"A status, a commit and a checkout in a worktree moved its gitdir file's time from {made:O} to {File.GetLastWriteTimeUtc(MadeFile("three")):O}, so worktrees worked in would be listed as just made");
            PassengerApp.BringForward(window);
            popup = Listed();
            Assert.Equal("main, three, one, two", Rows(popup));
            Assert.Equal(["one"], popup.Rows.Where(r => r.Elsewhere).Select(r => r.Label.Shown));
            // Read down the left edge: this window's tick, then a window's mark on the one open elsewhere, said in its name and tip.
            ShrinkingRow[] marked = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<ShrinkingRow>().Where(row => row.Children is [RowIcon, RowIcon, ..])];
            Assert.Equal([IconKeys.Check, null, IconKeys.OtherWindow, null], marked.Select(row => ((RowIcon)row.Children[0]).DataKey));
            Assert.Equal(["main, this window", "one, open in another window"], marked.Select(Avalonia.Automation.AutomationProperties.GetName).Where(name => name is not null));
            Assert.Equal(["main, this window", "one, open in another window"], marked.Select(ToolTip.GetTip).OfType<string>());
            Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<TextBlock>(), text => text.Text?.Contains("another window", StringComparison.Ordinal) == true);
            Ui.Press(window, "ESCAPE");
            other.Close();
            Ui.Settle();

            // The oldest opened in this window comes after it by when each was opened or made; left again, it is second.
            popup = Listed();
            window.KeyTextInput("two");
            Ui.Settle();
            Assert.Equal("two", Rows(popup));
            Opens(Tree("two"));
            popup = Listed();
            Assert.Equal("two, three, one, main", Rows(popup));
            window.KeyTextInput("main");
            Ui.Settle();
            Assert.Equal("main", Rows(popup));
            Opens(main);
            popup = Listed();
            Assert.Equal("main, two, three, one", Rows(popup));
            Assert.DoesNotContain(popup.Rows, r => r.Elsewhere);
            Ui.Press(window, "ESCAPE");

            // This window on the solution below the top, another on a worktree's top: the row marked leads to that window.
            other = PassengerApp.OpenProject(Tree("one"), OpenTarget.NewWindow, window);
            Ui.WaitFor(() => other != window && other.Vcs.Repository is { } read && PathNames.Same(read.Root, Tree("one")), () => $"a window of its own on {Tree("one")}: it shows {other.Folder ?? "nothing"}");
            string solution = PathNames.Canonical(Path.Combine(folder, Below));
            PassengerApp.OpenProject(solution, OpenTarget.ThisWindow, window);
            Ui.WaitFor(() => window.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, solution) && window.Vcs.Repository is { } read && PathNames.Same(read.Root, main),
                () => $"this window on {solution}: it has {window.WorkspaceModel?.OpenedAs ?? window.Folder ?? "nothing"} open");
            Ui.Settle();
            PassengerApp.BringForward(window);
            popup = Listed();
            window.KeyTextInput("one");
            Ui.Settle();
            Assert.Equal(["one"], popup.Rows.Where(r => r.Elsewhere).Select(r => r.Label.Shown));
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => PassengerApp.Front == other, () => $"the window on the worktree brought forward: {PassengerApp.Front?.WorkspaceModel?.OpenedAs ?? PassengerApp.Front?.Folder ?? "none"} is in front");
            Ui.Settle();
            Assert.True(PassengerApp.Windows.Count == 2 && PathNames.Same(window.WorkspaceModel!.OpenedAs, solution) && PathNames.Same(other.Folder!, Tree("one")),
                $"Enter on the row marked open in another window opened the worktree again: the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");

            // That window on the worktree's solution below its top: still marked, and Delete on its row refused, as at its top.
            string itsSolution = PathNames.Canonical(Path.Combine(Tree("one"), Below));
            PassengerApp.OpenProject(itsSolution, OpenTarget.ThisWindow, other);
            Ui.WaitFor(() => other.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, itsSolution) && other.Vcs.Repository is { } read && PathNames.Same(read.Root, Tree("one")),
                () => $"the other window on {itsSolution}: it has {other.WorkspaceModel?.OpenedAs ?? other.Folder ?? "nothing"} open");
            Ui.Settle();
            PassengerApp.BringForward(window);
            popup = Listed();
            Assert.True(popup.Selected is { Label.Shown: "one", Elsewhere: true }, $"Open Worktree chose {popup.Selected?.Label.Shown} (elsewhere: {popup.Selected?.Elsewhere}), not one, marked as the other window's");
            Ui.Press(window, AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[0].First.Notation());
            Ui.Settle();
            Assert.True(window.Status == "A window shows one: close it there first" && Directory.Exists(Tree("one")) && !window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible),
                $"Delete on the row of a worktree another window has a solution of open was to be refused as at its top; the status bar says \"{window.Status}\" and its folder {(Directory.Exists(Tree("one")) ? "stands" : "is gone")}");
            Ui.Press(window, "ESCAPE");
            other.Close();
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
            TestFolders.Delete(settings);
        }
    }

    private void Open_files_are_saved_before_a_checkout_or_a_rollback_and_take_what_git_puts_there_with_no_question(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Notes.cs"), "class Notes { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Notes");
        Git("switch", "-q", "-c", "other");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 5", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Fives");
        Git("switch", "-q", "main");
        MainWindow window = OpenOrSwitch(scope);
        int asked = 0;
        window.AskConflict = _ => Task.FromResult<bool?>(asked++ < 0);
        window.OpenFile(Path.Combine(folder, "Notes.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("sealed ");
        Assert.Equal("main", window.Vcs.Branch);

        Task<VcsOutcome> checkout = window.Vcs.CheckoutAsync("other");
        VcsOutcome checkedOut = Ui.Landed(checkout, "the checkout done");
        Assert.True(checkedOut.Succeeded, checkedOut.Message);
        Assert.Equal("sealed class Notes { }\n", File.ReadAllText(Path.Combine(folder, "Notes.cs")));
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Landed(() => Text(window).Contains("count += 5", StringComparison.Ordinal), "the other branch's text");
        Assert.False(window.EditorArea.Active!.IsModified);

        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("// saved\n");
        window.Perform(AppActions.Save);
        window.KeyTextInput("// unsaved\n");
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Shop.cs"), "Shop.cs listed as changed");
        Task<VcsOutcome> rollback = window.Vcs.RollbackAsync([.. window.Vcs.Changes.Where(c => c.Name == "Shop.cs")]);
        Ui.Landed(() => rollback.IsCompleted, "the rollback done");
        string head = Git("show", "HEAD:Shop.cs");
        Assert.Equal(head, File.ReadAllText(Path.Combine(folder, "Shop.cs")));
        Ui.Landed(() => Text(window) == head, "the editor at HEAD");
        Assert.Equal(0, asked);
    }

    /// <summary>A submodule, its folder marked in the Explorer: its commit moved, the Commit window tags it and tells it moved
    /// from the commit recorded to its own past its new commit, which its diff lists; committed, the log's commit tells the
    /// same move; moved once more, Update Submodules checks the recorded commit out in it, keeping a file it does not track.</summary>
    private void A_submodules_move_is_told_in_the_commit_window_and_the_log_its_folder_marked_and_Update_Submodules_checks_out_the_recorded_commit()
    {
        string library = TestFolders.Create("git-library-");
        File.WriteAllText(Path.Combine(library, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(library);
        Git("-c", "protocol.file.allow=always", "submodule", "add", "-q", library, "lib");
        Git("commit", "-q", "-m", "Lib");
        string lib = Path.Combine(folder, "lib");
        File.WriteAllText(Path.Combine(lib, "Notes.txt"), "notes\n");
        string recorded = Git("rev-parse", "HEAD:lib").Trim();

        MainWindow window = Open();
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Kind == Passenger.App.Explorer.NodeKind.Folder && r.Name == "lib" && r.Detail?.English == "submodule"),
            () => $"lib's folder marked a submodule in the Explorer, where it says {window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Name == "lib")?.Detail?.English ?? "nothing"}");
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Library("Lib's own");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose && r.IsChosen), "lib offered and chosen once its commit moved");
        string ahead = TestGit.Run(lib, "rev-parse", "HEAD").Trim();
        Assert.True(commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib").Change.Moved is { From: { } from, To: { } to, Commits: [{ Subject: "Lib's own", Back: false }] }
            && from == recorded && to == ahead, "lib's change was not told as its commit moved from the one recorded to its own past Lib's own");
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == $"{GitHashes.Short(recorded)} → {GitHashes.Short(ahead)}" && t.IsEffectivelyVisible);
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "submodule" && t.IsEffectivelyVisible);
        IDiffHost moving = Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(lib)), "lib's diff")!;
        string listed = OpenDiffs.ViewOf(moving).Right.Document.Snapshot.ToString();
        Assert.True(listed == $"Subproject commit {ahead}\n  > Lib's own\n", $"lib's diff showed '{listed}', where it shows the commit it moved to and the commit it moved past");
        moving.Close();

        commit.Message = "Lib moved";
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit"), window.Status);
        CommitInfo made = Ui.Landed(window.Vcs.Repository!.HeadAsync(), "the commit made")!;
        FileChange logged = Assert.Single(Ui.Landed(window.Vcs.Repository!.CommitFilesAsync(made), "the commit's files"));
        Assert.True(logged is { Name: "lib", Moved: { Commits: [{ Subject: "Lib's own" }] } } && logged.Moved.From == recorded && logged.Moved.To == ahead,
            $"The log's commit tells lib's change as {logged.Moved?.From ?? "none"} to {logged.Moved?.To ?? "none"}, not its move from the commit recorded to the one committed past Lib's own");

        Library("Once more");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose), "lib offered once its commit moved once more");
        Assert.True(window.Perform(AppActions.UpdateSubmodules), $"Update Submodules did not run: {window.Status}");
        Ui.WaitFor(() => commit.Rows.OfType<CommitRow>().SingleOrDefault() is { CanChoose: false }, () => $"Update Submodules to check the recorded commit out in lib; {window.Status}");
        Assert.Equal(ahead, TestGit.Run(lib, "rev-parse", "HEAD").Trim());
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Update Submodules deleted the submodule's own file");
        window.Close();

        // A commit in the submodule, whose clone has no author of its own, then the window told of it.
        void Library(string message)
        {
            TestGit.Run(lib, "-c", "user.name=Passenger Tests", "-c", "user.email=tests@passenger.invalid", "commit", "-q", "--allow-empty", "-m", message);
            Task reading = window.Vcs.RefreshAsync();
            Ui.Landed(() => reading.IsCompleted, "Git read again");
        }
    }

    /// <summary>What each stash says, the newest first.</summary>
    private string[] Stashes() => Git("stash", "list", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
