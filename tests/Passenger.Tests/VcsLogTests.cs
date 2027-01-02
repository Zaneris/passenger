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

/// <summary>The Git log and the remotes it tells of: its menus act on the commit or file chosen, annotations name each
/// line's commit, commits and switches made outside are followed, a reftable repository's too, and Update, Push and
/// Pull bring the upstream in as git is told.</summary>
[AboutMacOS("hears commits and switches made outside through macOS's own file watcher")]
public sealed class VcsLogTests : VcsRig
{
    /// <summary>The gate's log and annotations as one flow: a merge laid out in two lanes with what a commit did to a
    /// file, and each line's commit named in annotations, a typed line marked and a click choosing the commit, each
    /// step the gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_log_and_annotations_show_each_commit_and_what_it_did()
    {
        using SharedScope<VcsLogTests> scope = new();
        scope.Step("the log lays out a merge in two lanes and shows what a commit did to a file", t => t.The_log_lays_out_a_merge_in_two_lanes_and_shows_what_a_commit_did_to_a_file(scope));
        scope.Step("annotations name each lines commit mark a typed line and a click chooses the commit", t => t.Annotations_name_each_lines_commit_mark_a_typed_line_and_a_click_chooses_the_commit(scope));
    }

    /// <summary>The log and annotations as one flow, each step in an instance of its own: annotations in a SHA-256
    /// repository, the Commit and Log menus ignoring a file, cherry-picking only what the branch lacks, reverting a commit
    /// and branching from one, a commit's file jumping to its source, a commit made elsewhere reaching the log, and
    /// interactive rebases as previewed and through conflicts and edits.</summary>
    [AvaloniaFact]
    public void The_log_follows_commits_made_anywhere_and_its_menus_act_on_the_commit_or_file_chosen()
    {
        Flow.Step("annotations name each lines commit in a sha256 repository", Annotations_name_each_lines_commit_in_a_sha256_repository);
        using SharedScope<VcsLogTests> scope = new();
        scope.Step("the commit and log menus ignore a file cherry pick only what the branch lacks revert a commit and branch from one", t => t.The_commit_and_log_menus_ignore_a_file_cherry_pick_only_what_the_branch_lacks_revert_a_commit_and_branch_from_one(scope));
        scope.Step("a commits file in the log jumps to its source and copies its path from its menu", t => t.A_commits_file_in_the_log_jumps_to_its_source_and_copies_its_path_from_its_menu(scope));
        scope.Step("a commit made elsewhere reaches the log of the working trees top and of a folder in it", t => t.A_commit_made_elsewhere_reaches_the_log_of_the_working_trees_top_and_of_a_folder_in_it(scope));
        scope.Step("an interactive rebase from the log moves squashes rewords and drops commits making the history its preview showed", t => t.An_interactive_rebase_from_the_log_moves_squashes_rewords_and_drops_commits_making_the_history_its_preview_showed(scope));
        scope.Step("an interactive rebase stops for conflicts and at an edit and goes on by skip commit and continue rebase", t => t.An_interactive_rebase_stops_for_conflicts_and_at_an_edit_and_goes_on_by_skip_commit_and_continue_rebase(scope));
    }

    /// <summary>Update Project and Push as one flow, each step the check one test made in an instance of its own: Stop
    /// ending an update whose remote stalls with a commit running after it, a diverged branch merged where git is not
    /// told how and rebased where pull.rebase says, an uncommitted edit kept through both, a push asking the person for
    /// a login, a new branch pushed to the only remote or asking which of several, a rewritten branch force pushed under a
    /// lease, and a checkout refused as git busy while an update pulls.</summary>
    [AvaloniaFact]
    public void Update_push_and_pull_bring_the_upstream_in_as_git_is_told_ask_for_a_login_and_stop_when_asked()
    {
        using SharedScope<VcsLogTests> scope = new();
        Flow.Step("stop ends an update whose remote stalls and a commit runs after it", () => Stop_ends_an_update_whose_remote_stalls_and_a_commit_runs_after_it(scope));
        scope.Step("update project merges a diverged branch where git is not told how keeping an uncommitted edit", t => t.Update_project_merges_a_diverged_branch_where_git_is_not_told_how_keeping_an_uncommitted_edit(scope));
        scope.Step("update project with pull rebase rebases onto the upstream keeping an unrelated uncommitted edit", t => t.Update_project_with_pull_rebase_rebases_onto_the_upstream_keeping_an_unrelated_uncommitted_edit(scope));
        scope.Step("push to a remote that asks for a login asks the person and goes once they sign in", t => t.Push_to_a_remote_that_asks_for_a_login_asks_the_person_and_goes_once_they_sign_in(scope));
        scope.Step("push of a new branch goes to the only remote whatever its name and asks which of several", t => t.Push_of_a_new_branch_goes_to_the_only_remote_whatever_its_name_and_asks_which_of_several(scope));
        scope.Step("force push replaces a rewritten branch on the remote once agreed but never what someone pushed since", t => t.Force_push_replaces_a_rewritten_branch_on_the_remote_once_agreed_but_never_what_someone_pushed_since(scope));
        scope.Step("a checkout asked for while update project pulls is refused as git busy and the update lands", t => t.A_checkout_asked_for_while_update_project_pulls_is_refused_as_git_busy_and_the_update_lands(scope));
        scope.Step("remotes are added pushed to renamed repointed and removed as their dialogs said a token in a url masked", t => t.Remotes_are_added_pushed_to_renamed_repointed_and_removed_as_their_dialogs_said_a_token_in_a_url_masked(scope));
    }

    /// <summary>Changes made outside the IDE as one flow, each step the check one test made in an instance of its own:
    /// a commit and a branch switch from outside a linked worktree and a folder opened below the repository's top
    /// followed by the bars, colours, commit list and branch, a save leaving the Explorer's chosen rows, the log and Go
    /// to File as they were, coming back to the window reading no last commit's text again while HEAD moved elsewhere
    /// moves every file's bars in one read, and a program writing without pause having the status read now and then.</summary>
    [AvaloniaFact]
    public void Commits_and_branch_switches_made_outside_are_followed_by_the_bars_colours_log_and_branch()
    {
        Flow.Step("a commit and a branch switch from outside a linked worktree are followed by the bars colours commit list and branch", A_commit_and_a_branch_switch_from_outside_a_linked_worktree_are_followed_by_the_bars_colours_commit_list_and_branch);
        Flow.StepApart<VcsLogTests>("a commit and a branch switch from outside a folder opened below the repositorys top are followed by the bars colours commit list and branch", t => t.A_commit_and_a_branch_switch_from_outside_a_folder_opened_below_the_repositorys_top_are_followed_by_the_bars_colours_commit_list_and_branch());
        using (SharedScope<VcsLogTests> scope = new())
        {
            scope.Step("a save leaves the explorers chosen rows the git log and go to file as they were", t => t.A_save_leaves_the_explorers_chosen_rows_the_git_log_and_go_to_file_as_they_were(scope));
            scope.Step("coming back to the window reads no last commit text again and head moved elsewhere moves every files bars in one read", t => t.Coming_back_to_the_window_reads_no_last_commit_text_again_and_head_moved_elsewhere_moves_every_files_bars_in_one_read(scope));
            scope.Step("a program writing in the folder without pause has the status read a second apart and its writes git ignores none", t => t.A_program_writing_in_the_folder_without_pause_has_the_status_read_a_second_apart_and_its_writes_git_ignores_none(scope));
        }
        Flow.StepApart<VcsLogTests>("what the window did or read itself shows at once and costs nothing as the system tells of it late", t => t.What_the_window_did_or_read_itself_shows_at_once_and_costs_nothing_as_the_system_tells_of_it_late());
        Flow.StepApart<VcsLogTests>("a folder holding a second repository lists and commits each from the commit windows tab of it", t => t.A_folder_holding_a_second_repository_lists_and_commits_each_from_the_commit_windows_tab_of_it());
    }

    /// <summary>A reftable repository's changes from outside as one flow, every step needing a git that makes one (2.45
    /// and later): a commit and a branch switch followed by the bars, colours, commit list and branch, from the working
    /// tree's top and from a folder below it, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void Commits_and_branch_switches_made_outside_a_reftable_repository_are_followed()
    {
        Flow.Step("a commit and a branch switch from outside a reftable repository are followed by the bars colours commit list and branch (false)", () => A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(false));
        Flow.StepApart<VcsLogTests>("a commit and a branch switch from outside a reftable repository are followed by the bars colours commit list and branch (true)", t => t.A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(true));
    }

    /// <summary>In a linked worktree, whose Git folder is under the main one's, a commit and a branch switched from outside
    /// the window (a terminal, an agent) are followed: the change bar and the Explorer's colour go, the Commit window empties
    /// and the branch widget names the new branch.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_linked_worktree_are_followed_by_the_bars_colours_commit_list_and_branch()
    {
        string worktrees = TestFolders.Create("git-worktree-");
        try
        {
            string tree = Path.Combine(worktrees, "feature");
            Git("worktree", "add", "-q", "-b", "feature", tree);
            FollowsGitFromOutside(PathNames.Canonical(tree), "Shop.cs", "feature");
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>In a folder opened below the repository's top, whose Git folder is outside it, a commit and a branch switched
    /// from outside the window are followed as they are at the top.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_folder_opened_below_the_repositorys_top_are_followed_by_the_bars_colours_commit_list_and_branch()
    {
        TestFolders.Write(folder, "src/Shop.cs", Original);
        Git("add", "-A");
        Git("commit", "-q", "-m", "Shop in src");
        FollowsGitFromOutside(PathNames.Canonical(Path.Combine(folder, "src")), "Shop.cs", "main");
    }

    /// <summary>In a reftable repository (Git 2.45's, whose refs are kept in tables, never in HEAD or refs' files), a commit
    /// and a branch switched from outside the window are followed, at the repository's top as below it, where its Git folder
    /// is outside the folder opened.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(bool below)
    {
        string repository = TestFolders.Create("git-reftable-");
        try
        {
            TestFolders.Write(repository, below ? "src/Shop.cs" : "Shop.cs", Original);
            Passenger.Core.ChildResult made = Ui.AwaitPumped(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(
                Passenger.Core.ChildProcesses.Command("git", ["init", "-q", "-b", "main", "--ref-format=reftable"], repository), limit: TimeSpan.FromMinutes(1).Scaled())),
                "git to make a reftable repository", TimeSpan.FromMinutes(1).Scaled() + TestFolders.Spare);
            Assert.SkipUnless(made.Succeeded, $"The git here makes no reftable repository (Git 2.45 and later do): {made.Error}{made.Output}");
            TestGit.Author(repository);
            TestGit.Run(repository, "config", "core.autocrlf", "false");
            TestGit.Run(repository, "add", "-A");
            TestGit.Run(repository, "commit", "-q", "-m", "First");
            string top = PathNames.Canonical(repository);
            FollowsGitFromOutside(below ? Path.Combine(top, "src") : top, "Shop.cs", "main");
        }
        finally
        {
            TestFolders.Delete(repository);
        }
    }

    /// <summary>Opens a folder, changes a file there and saves it, then commits it and switches to a new branch with git run
    /// in the folder, as from a terminal, waiting for the window to follow each.</summary>
    private static void FollowsGitFromOutside(string opened, string name, string branch)
    {
        MainWindow window = Ui.OpenFolder(opened, languageServer: false);
        window.OpenFile(Path.Combine(opened, name));
        Ui.Settle();
        Ui.Landed(() => window.Vcs.Branch == branch, $"the branch {branch}");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        window.Perform(AppActions.Commit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => Marks(window).Count > 0 && commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == name), $"{name}'s change bar and its row in the Commit window");
        Passenger.App.Explorer.ExplorerNode row = window.ExplorerView.Tree.Rows.First(r => r.Name == name);
        Assert.Equal(ChangeKind.Modified, row.Change);
        TextBlock widget = window.FindControl<TextBlock>("BranchName")!;
        Assert.Equal(branch, widget.Text);

        TestGit.Run(opened, "commit", "-q", "-am", "Committed from outside");
        Ui.WaitFor(() => Marks(window).Count == 0 && !commit.Rows.OfType<CommitRow>().Any() && row.Change is null,
            () => $"After a commit from outside the window still shows {Marks(window).Count} change bars, the Commit window lists "
                + $"[{string.Join(", ", commit.Rows.OfType<CommitRow>().Select(r => r.Change.Name))}] and the Explorer colours {name} as {row.Change?.ToString() ?? "unchanged"}");
        TestGit.Run(opened, "switch", "-q", "-c", "switched");
        Ui.WaitFor(() => widget.Text == "switched", () => $"After a branch switched from outside the branch widget still says {widget.Text}");
        window.Close();
    }

    private void The_log_lays_out_a_merge_in_two_lanes_and_shows_what_a_commit_did_to_a_file(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        Git("switch", "-q", "-c", "side");
        File.WriteAllText(Path.Combine(folder, "Side.cs"), "class Side { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Side");
        Git("switch", "-q", "main");
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        Git("merge", "-q", "--no-ff", "-m", "Merge side", "side");

        MainWindow window = OpenOrSwitch(scope);
        GitLogView log = window.GitLog;
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => log.Rows.Count == 4, "the four commits");
        Assert.Equal(Git("log", "--all", "--date-order", "--format=%H").Split('\n', StringSplitOptions.RemoveEmptyEntries), log.Rows.Select(r => r.Commit.Hash));
        GraphRow merge = log.Rows[0];
        Assert.Equal("Merge side", merge.Commit.Subject);
        Assert.Contains("main", merge.Commit.Refs);
        Assert.Equal(2, merge.Below.Count(l => l is not null));
        GraphRow first = log.Rows[^1];
        Assert.Equal(2, first.Above.Count(l => l?.Hash == first.Commit.Hash));
        Assert.Empty(first.Below);

        CommitInfo twice = log.Rows.Select(r => r.Commit).First(c => c.Subject == "Twice");
        log.Select(twice);
        Task reload = log.LoadAsync();
        Ui.Landed(() => reload.IsCompleted, "the log read again");
        Assert.Equal(twice.Hash, log.Selected?.Hash);
        Ui.Landed(() => log.Files.Count == 1, "the commit's file");
        FileChange changed = Assert.Single(log.Files);
        Assert.Equal((PathNames.Canonical(shop), ChangeKind.Modified), (changed.Path, changed.Kind));
        Assert.Contains("Twice", log.Details, StringComparison.Ordinal);
        Task<IDiffHost?> opening = window.ShowCommitDiffAsync(twice, changed);
        IDiffHost shown = Ui.Landed(opening, "the commit's diff")!;
        DiffView diff = OpenDiffs.ViewOf(shown);
        Assert.Equal(Original, diff.Left.Document.Snapshot.ToString());
        Assert.Contains("count += 2", diff.Right.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Single(diff.Hunks);
        Assert.False(diff.IsEditable);
        shown.Close();

        log.FilterText = twice.Hash[..7];
        Ui.Settle();
        Assert.Equal(twice.Hash, Assert.Single(log.Rows).Commit.Hash);
    }

    /// <summary>Update Project whose remote stops answering is ended by Stop, git and all it started with it, and a commit
    /// asked for then runs: the remote holds no change to the tree for good.</summary>
    private void Stop_ends_an_update_whose_remote_stalls_and_a_commit_runs_after_it(SharedScope scope)
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Author(clone);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        // The remote's side of the fetch says it is there, then stalls until go, a minute at most.
        string fetching = Path.Combine(clone, ".git", "fetching");
        string go = Path.Combine(clone, ".git", "go");
        TestGit.Run(clone, "config", "remote.origin.uploadpack",
            $"touch '{Unix(fetching)}'; i=0; while [ ! -f '{Unix(go)}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done; git-upload-pack");
        string before = TestGit.Run(clone, "rev-parse", "origin/main").Trim();

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        try
        {
            Assert.True(window.Perform(AppActions.UpdateProject), window.Status);
            Ui.PumpUntil(() => File.Exists(fetching), "the update's fetch to reach the remote");
            Assert.True(window.Actions.Work.Of(AppActions.UpdateProject)?.Stoppable == true, "Update Project's work can't be stopped");
            Assert.False(window.Perform(AppActions.Stop), "Stop, which ends programs and builds, was offered for Update Project");
            Assert.True(window.Perform(AppActions.StopWork), "Stop Background Work was not offered while Update Project waited on the remote");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.UpdateProject) is null && !window.Vcs.IsBusy, "the update to end once stopped");
            Assert.Equal("Update stopped", window.Status);
            Assert.Equal(before, TestGit.Run(clone, "rev-parse", "origin/main").Trim());

            File.WriteAllText(Path.Combine(clone, "Shop.cs"), Original.Replace("count++", "count += 1", StringComparison.Ordinal));
            Task read = window.Vcs.RefreshAsync();
            Ui.Landed(() => read.IsCompleted && window.Vcs.Changes.Count == 1, "Shop.cs listed as changed");
            CommitResult made = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes], "After the stop", amend: false, push: false), "the commit after the stop");
            Assert.True(made.Commit.Succeeded, made.Commit.Message);
            Assert.Equal("After the stop", TestGit.Run(clone, "log", "-1", "--format=%s").Trim());
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
    }

    /// <summary>Update Project of a branch with commits of its own and the upstream's, where git's config says neither merge
    /// nor rebase, merges them, saying so, and an uncommitted edit to a file the upstream changed is set aside and put back.</summary>
    private void Update_project_merges_a_diverged_branch_where_git_is_not_told_how_keeping_an_uncommitted_edit(SharedScope scope)
    {
        string clone = Diverged();
        File.WriteAllText(Path.Combine(clone, "Notes.txt"), Notes.Replace("ten", "ten, edited here", StringComparison.Ordinal));

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => window.Status?.StartsWith("Update", StringComparison.Ordinal) == true && window.Actions.Work.Of(AppActions.UpdateProject) is null, "the update's end in the status bar");
        Assert.Equal("Updated main: merged 1 commit from origin/main, as pull.rebase is not set; local changes set aside and put back", window.Status);
        Assert.Equal("0", TestGit.Run(clone, "rev-list", "--count", "HEAD..origin/main").Trim());
        Assert.Equal(3, TestGit.Run(clone, "rev-list", "--parents", "-1", "HEAD").Trim().Split(' ').Length);
        Assert.Equal(Notes.Replace("one", "one, upstream", StringComparison.Ordinal).Replace("ten", "ten, edited here", StringComparison.Ordinal),
            File.ReadAllText(Path.Combine(clone, "Notes.txt")));
        Assert.Equal(" M Notes.txt", TestGit.Run(clone, "status", "--porcelain").TrimEnd());
        Assert.True(File.Exists(Path.Combine(clone, "Local.cs")), "The branch's own commit was lost");
        Assert.Empty(TestGit.Run(clone, "stash", "list").Trim());
    }

    /// <summary>Update Project where pull.rebase is true rebases the branch's own commit onto the upstream's with an
    /// uncommitted edit to a file the upstream did not change, which it sets aside and puts back.</summary>
    private void Update_project_with_pull_rebase_rebases_onto_the_upstream_keeping_an_unrelated_uncommitted_edit(SharedScope scope)
    {
        string clone = Diverged();
        TestGit.Run(clone, "config", "pull.rebase", "true");
        File.WriteAllText(Path.Combine(clone, "Shop.cs"), Original.Replace("count++", "count += 1", StringComparison.Ordinal));

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => window.Status?.StartsWith("Update", StringComparison.Ordinal) == true && window.Actions.Work.Of(AppActions.UpdateProject) is null, "the update's end in the status bar");
        Assert.Equal("Updated main: rebased onto 1 commit from origin/main; local changes set aside and put back", window.Status);
        Assert.Equal(TestGit.Run(clone, "rev-parse", "origin/main").Trim(), TestGit.Run(clone, "rev-parse", "HEAD~1").Trim());
        Assert.Equal("Local", TestGit.Run(clone, "log", "-1", "--format=%s").Trim());
        Assert.Equal(Original.Replace("count++", "count += 1", StringComparison.Ordinal), File.ReadAllText(Path.Combine(clone, "Shop.cs")));
        Assert.Equal(Notes.Replace("one", "one, upstream", StringComparison.Ordinal), File.ReadAllText(Path.Combine(clone, "Notes.txt")));
        Assert.Equal(" M Shop.cs", TestGit.Run(clone, "status", "--porcelain").TrimEnd());
    }

    /// <summary>A clone of the repository with Notes.txt, an author of its own and a commit of its own (Local.cs), and a
    /// commit to Notes.txt's first line in the repository it cloned that it has not fetched.</summary>
    private string Diverged()
    {
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), Notes);
        Git("add", "Notes.txt");
        Git("commit", "-q", "-m", "Notes");
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Author(clone);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), Notes.Replace("one", "one, upstream", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Upstream");
        File.WriteAllText(Path.Combine(clone, "Local.cs"), "class Local { }\n");
        TestGit.Run(clone, "add", "Local.cs");
        TestGit.Run(clone, "commit", "-q", "-m", "Local");
        return clone;
    }

    /// <summary>Push to a remote that asks for a login asks the person in the window (git's askpass helper answering over
    /// the window's own socket): cancelled, the push fails saying so and the remote takes nothing; signed in, the push goes,
    /// and the password is in no log.</summary>
    private void Push_to_a_remote_that_asks_for_a_login_asks_the_person_and_goes_once_they_sign_in(SharedScope scope)
    {
        string served = TestFolders.Create("git-served-");
        using StandInGitRemote remote = new(served);
        TestGit.Run(served, "init", "-q", "--bare", "repo.git");
        Git("remote", "add", "origin", remote.Url);
        MainWindow window = OpenOrSwitchFolder(scope, folder, openShop: false);
        Ui.Settle();

        Ui.Press(PushAsked(window), "ENTER");
        Ui.ClickButton(LoginAsked(window, remote), "Cancel");
        Ui.Landed(() => window.Actions.Work.Of(AppActions.Push) is null, "the push's end once its login was cancelled");
        Assert.Equal($"main was not pushed to origin/main: the login to {remote.Place} was canceled", window.Status);
        Assert.Equal(0, remote.SignedIn);

        Ui.ClickButton(PushAsked(window), "Push");
        GitQuestionDialog asked = LoginAsked(window, remote);
        asked.KeyTextInput(StandInGitRemote.User);
        Ui.Press(asked, "TAB");
        asked.KeyTextInput(StandInGitRemote.Password);
        Ui.Press(asked, "ENTER");
        Ui.Landed(() => window.Status == "Pushed main to origin/main, which it tracks from now on", "the push once signed in");
        Assert.Equal(Git("rev-parse", "HEAD").Trim(), TestGit.Run(remote.Repository, "rev-parse", "main").Trim());
        Assert.True(remote.SignedIn > 0, "The remote heard no request with the login typed");
        Assert.False(Ui.IdeLog().Contains(StandInGitRemote.Password, StringComparison.Ordinal), "The password typed for git is in the IDE's log");
    }

    /// <summary>The window's question for the login a remote asks for, once it shows, held to the dialogs' rule.</summary>
    private static GitQuestionDialog LoginAsked(MainWindow window, StandInGitRemote remote)
    {
        Ui.PumpUntil(() => window.GitQuestion is { IsVisible: true }, $"the window to ask for the login {remote.Url} asks for");
        GitQuestionDialog asked = DialogButtonsTests.Check(window.GitQuestion!);
        Assert.Equal($"Sign in to {remote.Place}", asked.Title);
        return asked;
    }

    /// <summary>A branch rewritten since it was pushed (amended, as a rebase rewrites it) is refused a plain Push, the Push
    /// dialog listing what it sends and saying so; Force Push asks first, leaving the remote as it was when declined, and
    /// replaces the remote's branch once agreed, with a lease: a commit someone else pushed there since it was last fetched
    /// is never replaced. Where the remote's branch has nothing the branch lacks, Force Push is greyed saying so.</summary>
    private void Force_push_replaces_a_rewritten_branch_on_the_remote_once_agreed_but_never_what_someone_pushed_since(SharedScope scope)
    {
        string served = TestFolders.Create("git-served-");
        TestGit.Run(served, "init", "-q", "--bare");
        Git("remote", "add", "origin", served);
        Git("push", "-q", "-u", "origin", "main");
        string pushed = Git("rev-parse", "HEAD").Trim();
        Git("commit", "-q", "--amend", "-m", "Rewritten");
        MainWindow window = OpenOrSwitch(scope);
        List<string> asked = [];
        bool agree = false;
        window.Confirm = (title, _, yes) =>
        {
            asked.Add($"{title}: {yes}");
            return Task.FromResult(agree);
        };

        PushDialog refused = PushAsked(window);
        Assert.Equal(["Rewritten"], refused.Sends.Select(c => c.Subject));
        Assert.Equal(
            [
                "Sends 1 commit to origin/main, as last fetched.",
                VcsWords.RemoteAhead(Passenger.Core.Words.Verbatim("origin/main"), 1, Passenger.Core.Words.Verbatim("main"), others: 0).Shown,
                "main keeps tracking origin/main.",
            ], refused.WhatItDoes);
        Assert.True(refused.ForceButton.IsEnabled, "Force Push is greyed where origin/main has a commit main lacks");
        // The person's own commit, amended: it can be brought back in, but that is no default (#3602).
        Assert.True(Ui.WordsOf(refused.PushButton) == VcsWords.UpdateAndPushButton.Shown && !refused.PushButton.IsDefault && refused.Replaces.Count == 1,
            $"Over one's own amended commit the dialog offers {Ui.WordsOf(refused.PushButton)}, {(refused.PushButton.IsDefault ? "the default" : "no default")}, listing {refused.Replaces.Count} to replace");
        Ui.ClickButton(refused, "Cancel");

        Ui.ClickButton(PushAsked(window), "Force Push");
        Ui.Settle();
        Assert.Equal(["Force Push: Force Push"], asked);
        Assert.Equal(pushed, TestGit.Run(served, "rev-parse", "main").Trim());

        agree = true;
        Ui.ClickButton(PushAsked(window), "Force Push");
        Ui.Landed(() => window.Status == "Force pushed main to origin/main", "the force push once agreed");
        Assert.Equal(Git("rev-parse", "HEAD").Trim(), TestGit.Run(served, "rev-parse", "main").Trim());
        PushDialog even = PushAsked(window);
        Assert.False(even.ForceButton.IsEnabled, "Force Push is offered where origin/main has nothing main lacks");
        Assert.Equal("origin/main has no commit main lacks, as last fetched: Push sends it", Ui.WordsOf(even.ForceButton, ToolTip.TipProperty));
        Ui.ClickButton(even, "Cancel");

        string elsewhere = TestFolders.Create("git-elsewhere-");
        TestGit.Run(elsewhere, "clone", "-q", "-b", "main", served, ".");
        TestGit.Author(elsewhere);
        TestGit.Run(elsewhere, "commit", "-q", "--allow-empty", "--author", "Bo <bo@example.com>", "-m", "Theirs");
        TestGit.Run(elsewhere, "push", "-q", "origin", "main");
        string theirs = TestGit.Run(elsewhere, "rev-parse", "HEAD").Trim();
        Git("commit", "-q", "--amend", "-m", "Rewritten again");
        Ui.ClickButton(PushAsked(window), "Force Push");
        string newer = VcsWords.RemoteHasNewer(Passenger.Core.Words.Verbatim("origin/main"), 2).Shown;
        Ui.Landed(() => window.Status == newer, "the force push refused by its lease, saying what the remote has");
        Assert.Equal(theirs, TestGit.Run(served, "rev-parse", "main").Trim());
        Assert.True(window.StatusPlace is not null, "A push refused for commits on the remote leads nowhere, where Update brings them in");

        // Fetched as it was refused, somebody else's commit is listed with who made it, and bringing it in is the default.
        Git("reset", "-q", "--hard", "origin/main~1");
        Git("commit", "-q", "--allow-empty", "-m", "Mine");
        PushDialog behind = PushAsked(window);
        Assert.True(behind.Replaces is [{ Subject: "Theirs", Author: "Bo" }] && Ui.WordsOf(behind.PushButton) == VcsWords.UpdateAndPushButton.Shown && behind.PushButton.IsDefault,
            $"With somebody else's commit there the dialog lists [{string.Join(", ", behind.Replaces.Select(c => $"{c.Subject} by {c.Author}"))}] and offers {Ui.WordsOf(behind.PushButton)}");
        Git("config", "pull.rebase", "false");
        Ui.Press(behind, "ENTER");
        Ui.Landed(() => TestGit.Run(served, "rev-parse", "main").Trim() == Git("rev-parse", "HEAD").Trim(), "the branch updated, then pushed");
        Assert.Contains("Theirs", Git("log", "--format=%s"), StringComparison.Ordinal);

        // Amend of a commit pushed already warns of the force push it means, and no longer once the last commit is another (#3600).
        window.Perform(AppActions.Commit);
        Ui.Settle();
        CommitView commit = window.CommitView;
        Assert.Null(commit.AmendsPushed);
        commit.Amend = true;
        Ui.WaitFor(() => commit.AmendsPushed is not null, "the warning that the commit Amend changes is pushed");
        Assert.Equal(ToolWindowWords.AmendsPushed(Passenger.Core.Words.Verbatim("origin/main")).Shown, commit.AmendsPushed);
        Assert.True(commit.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains(StyleClasses.Primary) && b.IsEffectivelyVisible && b.Content as string == ToolWindowWords.Amend.Shown),
            "With Amend ticked the button that changes the last commit still says Commit");
        Git("commit", "-q", "--allow-empty", "-m", "Not pushed");
        Task read = window.Vcs.RefreshAsync();
        Ui.WaitFor(() => read.IsCompleted && commit.AmendsPushed is null, "the warning gone once the last commit is one no remote has");
        commit.Amend = false;
    }

    /// <summary>The Push dialog Push… opened, once it shows, held to the dialogs' rule.</summary>
    private static PushDialog PushAsked(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.Push), window.Status);
        Ui.PumpUntil(() => window.PushWindow is { IsVisible: true }, "the Push dialog to show");
        PushDialog asked = DialogButtonsTests.Check(DialogButtonsTests.Keyed(window.PushWindow!));
        Assert.Equal($"Push {window.Vcs.Branch}", asked.Title);
        return asked;
    }

    /// <summary>Push of a branch that tracks none goes to the repository's only remote whatever its name, the branch tracking
    /// it there from then on; with several remotes the Push dialog asks which, and pushes to the one chosen.</summary>
    private void Push_of_a_new_branch_goes_to_the_only_remote_whatever_its_name_and_asks_which_of_several(SharedScope scope)
    {
        string upstream = TestFolders.Create("git-upstream-");
        string other = TestFolders.Create("git-other-");
        TestGit.Run(upstream, "init", "-q", "--bare");
        TestGit.Run(other, "init", "-q", "--bare");
        Git("switch", "-q", "-c", "feature");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("feature", window.Vcs.Branch);

        // With no remote yet nothing in the dialog clears the way, so it says why from the first.
        PushDialog none = PushAsked(window);
        Assert.Equal("The repository has no remote: Manage Remotes…, in the Git menu, adds one", none.Problem);
        Assert.False(none.PushButton.IsEnabled || none.TrackBox.IsEnabled, "Push or its track box was offered with no remote to push to");
        none.Close();
        Ui.PumpUntil(() => window.PushWindow is null, "the Push dialog to close");
        // Nor does Commit and Push commit with nowhere to push: the two go together or not at all.
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Ui.WaitFor(() => window.Vcs.Changes.Count == 1, "Shop.cs changed");
        string head = Git("rev-parse", "HEAD");
        CommitResult nowhere = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes], "Pushed nowhere", amend: false, push: true), "Commit and Push with no remote");
        Assert.Equal((false, "No remote to push feature to: the repository has none"), (nowhere.Commit.Succeeded, nowhere.Commit.Said.English));
        Assert.True(Git("rev-parse", "HEAD") == head, "Commit and Push committed with no remote to push to");
        Git("checkout", "--", "Shop.cs");
        Git("remote", "add", "upstream", upstream);

        PushDialog first = PushAsked(window);
        Assert.Equal("upstream", first.RemoteBox.SelectedItem);
        Assert.Equal(Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries), first.Sends.Select(c => c.Subject));
        Assert.True(first.GetVisualDescendants().OfType<TextBlock>().Single(words => words.Text == first.Sends[0].Short).Classes.Contains(StyleClasses.Code),
            "A commit a push sends shows its hash otherwise than every list of commits, in the code's font");
        Assert.False(first.ForceButton.IsEnabled, "Force Push is offered where upstream has no branch feature to replace");
        // A commit it sends is reached by the keys, and Enter lists its files, the keys going on to them; Enter there shows a file's diff.
        ListBox sent = first.GetVisualDescendants().OfType<ListBox>().First(l => l.IsEffectivelyVisible);
        Ui.Click(Ui.Row(sent, first.Sends[^1]));
        Ui.Press(first, "ENTER");
        Ui.Landed(() => first.Files.Files.Count > 0 && first.Files.List.IsKeyboardFocusWithin, "the files of the commit opened, with the keys");
        Assert.True(first.IsVisible, "Enter on a commit pushed in place of opening it");
        Ui.Press(first, "ENTER");
        Ui.Landed(() => first.OwnedWindows.OfType<DiffWindow>().Any(d => d.View is not null), "the file's diff in a window over the dialog");
        first.OwnedWindows.OfType<DiffWindow>().Single().Close();
        Ui.ClickButton(first, "Push");
        Ui.Landed(() => window.Status == "Pushed feature to upstream/feature, which it tracks from now on", "the push to the only remote, upstream");
        Assert.Equal(Git("rev-parse", "feature").Trim(), TestGit.Run(upstream, "rev-parse", "feature").Trim());
        Assert.Equal("upstream/feature", Git("rev-parse", "--abbrev-ref", "feature@{upstream}").Trim());

        Git("remote", "add", "other", other);
        Git("switch", "-q", "-c", "second");
        Ui.WaitFor(() => window.Vcs.Branch == "second", "the window to follow the checkout of second");
        PushDialog choosing = PushAsked(window);
        Assert.Equal(["other", "upstream"], choosing.RemoteBox.Items);
        Assert.Equal("other", choosing.RemoteBox.SelectedItem);
        choosing.RemoteBox.SelectedItem = "upstream";
        Ui.Landed(() => choosing.WhatItDoes[0] == "Makes the branch second on upstream at second's commit, which upstream has already.", "what a push to upstream does");
        choosing.RemoteBox.SelectedItem = "other";
        Ui.Landed(() => choosing.Sends.Count > 0, "what a push to other sends");
        Ui.ClickButton(choosing, "Push");
        Ui.Landed(() => window.Status == "Pushed second to other/second, which it tracks from now on", "the push to the remote chosen, other");
        Assert.Equal(Git("rev-parse", "second").Trim(), TestGit.Run(other, "rev-parse", "second").Trim());
        Assert.Equal("other/second", Git("rev-parse", "--abbrev-ref", "second@{upstream}").Trim());
    }

    /// <summary>Manage Remotes… adds a remote and fetches it, Push to… sends a branch that tracks origin to it, saying first
    /// which commits it sends and that the branch keeps tracking origin, Edit Remote… renames it and gives it another URL,
    /// and Remove Remote… asks first, naming the branch that goes: each as its dialog's preview said, in its words and git's.
    /// A URL holding a token shows masked in the list, the preview, git's words and the status bar, and an edit leaving its
    /// masked box alone keeps the URL whole; a remote never fetched is listed in the branches panel with its menu.</summary>
    private void Remotes_are_added_pushed_to_renamed_repointed_and_removed_as_their_dialogs_said_a_token_in_a_url_masked(SharedScope scope)
    {
        string origin = TestFolders.Create("git-origin-");
        string backup = TestFolders.Create("git-backup-");
        string moved = TestFolders.Create("git-moved-");
        foreach (string bare in (string[])[origin, backup, moved])
        {
            TestGit.Run(bare, "init", "-q", "--bare", "-b", "main");
        }
        Git("remote", "add", "origin", origin);
        Git("push", "-q", "-u", "origin", "main");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        string first = GitHashes.Short(Git("rev-parse", "HEAD~1").Trim());
        string twice = GitHashes.Short(Git("rev-parse", "HEAD").Trim());
        MainWindow window = OpenOrSwitch(scope);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);

        Assert.True(window.Perform(AppActions.ManageRemotes), window.Status);
        Ui.WaitFor(() => window.RemotesWindow is { IsVisible: true }, "the Remotes dialog");
        RemotesDialog remotes = DialogButtonsTests.Check(window.RemotesWindow!);
        Ui.Landed(() => remotes.Rows.Count == 1, "the remotes listed");
        Assert.Equal((string[])["origin"], remotes.Rows.Select(r => r.Name));
        Ui.Click(remotes.AddButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Add Remote dialog");
        RemoteDialog adding = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal(string.Empty, adding.NameBox.Text);
        Ui.Settle();
        Assert.True(adding.Problem.Length == 0, $"Add Remote said why it will not save before anything was typed: {adding.Problem}");
        adding.KeyTextInput("backup");
        Ui.Click(adding.UrlBox);
        adding.KeyTextInput(backup);
        Ui.Settle();
        Assert.Equal(
            [
                $"Adds the remote backup, which this repository fetches from and pushes to at {backup}.",
                $"Fetches its branches now: they come under {PlacePath.Of("Remote", "backup").English} in the Git log's branches, and nothing of yours changes.",
            ], adding.WhatItDoes);
        Assert.Equal($"git remote add backup {backup}\ngit fetch backup", adding.GitWords);
        Ui.Click(adding.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy && remotes.Rows.Count == 2, "the remote added, fetched and listed");
        Assert.Contains($"Added the remote backup, at {backup} and fetched its branches", said);
        Assert.Equal(backup, Git("remote", "get-url", "backup").Trim());

        Assert.True(window.Perform(AppActions.PushTo), window.Status);
        Ui.WaitFor(() => window.PushWindow is { IsVisible: true }, "the Push dialog");
        PushDialog pushing = DialogButtonsTests.Check(window.PushWindow!);
        Assert.Equal("backup", pushing.RemoteBox.SelectedItem);
        Ui.Landed(() => pushing.GitWords.Length > 0, "what a push to backup sends");
        Assert.Equal(
            [
                "Makes the branch main on backup, sending 2 commits it lacks, as last fetched.",
                "main keeps tracking origin/main.",
            ], pushing.WhatItDoes);
        Assert.Equal([$"{twice} Twice", $"{first} First"], pushing.Sends.Select(c => $"{c.Short} {c.Subject}"));
        Assert.False(pushing.ForceButton.IsEnabled, "Force Push is offered where backup has no branch main to replace");
        Assert.Equal("git push backup main", pushing.GitWords);
        Ui.Click(pushing.PushButton);
        Ui.Landed(() => window.PushWindow is null && !window.Vcs.IsBusy, "the push to backup");
        Assert.Contains("Pushed main to backup/main", said);
        Assert.Equal(Git("rev-parse", "main").Trim(), TestGit.Run(backup, "rev-parse", "main").Trim());
        Assert.Equal("origin/main", Git("rev-parse", "--abbrev-ref", "main@{upstream}").Trim());

        Ui.Landed(() => remotes.Rows.Count == 2, "the remotes read again");
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "backup");
        Ui.Click(remotes.EditButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Edit Remote dialog");
        RemoteDialog editing = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal("backup", editing.NameBox.Text);
        editing.NameBox.SelectAll();
        editing.KeyTextInput("mirror");
        Ui.Click(editing.UrlBox);
        editing.UrlBox.SelectAll();
        editing.KeyTextInput(moved);
        Ui.Settle();
        Assert.Equal(
            [
                "Renames backup to mirror: its 1 branch here becomes mirror/….",
                $"Fetches from and pushes to {moved} from now on, in place of {backup}; its branches here stay as last fetched until it is fetched again.",
                "The repository it names is not changed.",
            ], editing.WhatItDoes);
        Assert.Equal($"git remote rename backup mirror\ngit remote set-url mirror {moved}", editing.GitWords);
        Ui.Click(editing.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy, "the remote renamed and given its new URL");
        Assert.Contains($"Renamed the remote backup to mirror, its branches here and those tracking them following; it fetches from and pushes to {moved} now", said);
        Assert.Equal(moved, Git("remote", "get-url", "mirror").Trim());
        Git("rev-parse", "--verify", "-q", "refs/remotes/mirror/main");

        const string Token = "s3cret-token";
        string url = $"https://alice:{Token}@example.invalid/shop.git";
        Ui.Click(remotes.AddButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Add Remote dialog again");
        RemoteDialog secret = DialogButtonsTests.Check(window.RemoteWindow!);
        secret.KeyTextInput("hosted");
        Ui.Click(secret.UrlBox);
        secret.KeyTextInput(url);
        secret.ThenBox.SelectedIndex = 1;
        Ui.Settle();
        Assert.DoesNotContain(Token, string.Join('\n', [.. secret.WhatItDoes, secret.GitWords]));
        Assert.Equal("git remote add hosted https://alice:••••••@example.invalid/shop.git", secret.GitWords);
        Ui.Click(secret.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy && remotes.Rows.Count == 3, "the remote with a token added and listed");
        Assert.Equal(url, Git("remote", "get-url", "hosted").Trim());
        Assert.DoesNotContain(said, s => s.Contains(Token, StringComparison.Ordinal));
        Assert.Equal("https://alice:••••••@example.invalid/shop.git", RemotesDialog.Said(remotes.Rows.Single(r => r.Name == "hosted")));
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "hosted");
        Ui.Click(remotes.EditButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Edit Remote dialog of the URL with a token");
        RemoteDialog masked = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal("https://alice:••••••@example.invalid/shop.git", masked.UrlBox.Text);
        masked.KeyTextInput("server");
        Ui.Settle();
        Assert.Equal("git remote rename hosted server", masked.GitWords);
        Ui.Click(masked.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy, "the remote with a token renamed");
        Assert.Equal(url, Git("remote", "get-url", "server").Trim());

        window.Perform(AppActions.ShowGit);
        BranchesPanel panel = window.GitBranches;
        Ui.Landed(() => panel.Rows.Any(r => r.Title == "server"), "the remote never fetched in the branches panel");
        Assert.Equal(["Fetch", "Edit Remote…", "Remove Remote…"], panel.RemoteMenu("server").OfType<MenuItem>().Select(i => i.Header as string));

        List<string> asked = [];
        window.Confirm = (title, text, _) =>
        {
            asked.Add($"{title}: {text}");
            return Task.FromResult(true);
        };
        Ui.Landed(() => remotes.Rows.Any(r => r.Name == "mirror"), "the remotes read again after the rename");
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "mirror");
        // Delete on its row, as Remove Remote… does.
        ListKeys.Hold(remotes.GetVisualDescendants().OfType<ListBox>().Single());
        Ui.Press(remotes, "DELETE");
        Ui.Landed(() => !window.Vcs.IsBusy && remotes.Rows.All(r => r.Name != "mirror"), "the remote removed and the list read again");
        Assert.Equal([$"Remove Remote: Remove the remote mirror? Its 1 branch here goes with it. The repository at {moved} keeps everything: "
            + "adding the remote again and fetching brings its branches back."], asked);
        Assert.Contains("Removed the remote mirror and its branches here: the repository it named keeps everything", said);
        Assert.Equal(["origin", "server"], Git("remote").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        remotes.Close();
        Ui.Settle();
        ListBox rows = panel.GetVisualDescendants().OfType<ListBox>().Single();
        Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Title == "server")));
        Ui.Press(window, "DELETE");
        Ui.Landed(() => !window.Vcs.IsBusy && panel.Rows.All(r => r.Title != "server"), "the remote removed by Delete on its row in the branches panel");
        Assert.True(asked.Count == 2, $"Delete on a remote in the branches panel removed it asking [{string.Join("; ", asked.Skip(1))}]");
    }

    /// <summary>Update Project is one of Git's changes to the tree: a checkout asked for while its pull waits on the remote
    /// (as the branches' Checkout asks) is refused as Git still busy, leaving the branch where it was, and the update lands.</summary>
    private void A_checkout_asked_for_while_update_project_pulls_is_refused_as_git_busy_and_the_update_lands(SharedScope scope)
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Run(clone, "branch", "feature");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        // The remote's side of the pull waits for go, a minute at most, so the update is surely under way while the test acts.
        string pulling = Path.Combine(clone, ".git", "pulling");
        string go = Path.Combine(clone, ".git", "go");
        TestGit.Run(clone, "config", "remote.origin.uploadpack",
            $"touch '{Unix(pulling)}'; i=0; while [ ! -f '{Unix(go)}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done; git-upload-pack");

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: true);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        window.Perform(AppActions.UpdateProject);
        VcsOutcome checkout;
        try
        {
            Ui.PumpUntil(() => File.Exists(pulling), "the update's pull to reach the remote");
            checkout = Ui.AwaitPumped(window.Vcs.CheckoutAsync("feature"), "the checkout asked for during the update");
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
        Assert.True(checkout is { Succeeded: false, Message: "Git is still busy with the last change" },
            $"A checkout asked for while Update Project pulled was answered: {checkout.Message}");
        Assert.Contains("Git is still busy with the last change", said);
        Ui.Landed(() => Text(window).Contains("long count", StringComparison.Ordinal), "the upstream's change in the open file");
        Ui.Landed(() => window.Status?.StartsWith("Updated", StringComparison.Ordinal) == true, "the update's end in the status bar");
        Assert.Equal("main", TestGit.Run(clone, "branch", "--show-current").Trim());
    }

    private void Annotations_name_each_lines_commit_mark_a_typed_line_and_a_click_chooses_the_commit(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        string twice = Git("rev-parse", "HEAD").Trim();
        string first = Git("rev-parse", "HEAD~1").Trim();
        MainWindow window = OpenOrSwitch(scope);
        Passenger.App.Workspace.OpenDocument shop = window.EditorArea.Active!;
        Task annotating = window.ToggleAnnotationsAsync(shop);
        Ui.Landed(() => annotating.IsCompleted, "the blame");
        IReadOnlyList<BlameLine> blame = window.Vcs.BlameOf(shop)!;
        Assert.Equal(first, blame[0].Hash);
        Assert.Equal(twice, blame[4].Hash);
        Assert.Equal("Twice", blame[4].Summary);
        // A block is named at its first line only, by the day its commit was made where the person is.
        Assert.StartsWith(Git("log", "-1", "--format=%ad", "--date=format-local:%Y-%m-%d", first).Trim(), shop.GutterAnnotations[0], StringComparison.Ordinal);
        Assert.Null(shop.GutterAnnotations[1]);
        Assert.NotNull(shop.GutterAnnotations[4]);
        Assert.True(window.EditorArea.CodeEditor.IsOnGutterColumn(window.EditorArea.CodeEditor.Gutter!.Blame, new Point(4, 4)));

        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// new\n")]);
        Ui.Landed(() => window.Vcs.BlameOf(shop) is { Count: > 0 } now && !now[0].IsCommitted, "the typed line blamed");
        Assert.Equal("Not committed yet", shop.GutterAnnotations[0]);

        CodeEditor editor = window.EditorArea.CodeEditor;
        // The signposts' authors read the blame Annotate shows: the field's newest commit, the first, chosen by a press on it.
        Ui.WaitFor(() => editor.RowsAbove.Count == 3 && editor.RowsAbove[1].Words[^1].Text == "Passenger Tests",
            () => $"the field's signpost naming its author: {string.Join(", ", editor.RowsAbove.SelectMany(r => r.Words).Select(w => w.Text))}");
        Ui.Click(editor, editor.RowAbovePoint(3, 0, editor.RowsAbove[1].Words.Count - 1)!.Value, settle: false);
        Ui.Landed(() => window.GitLog.Selected?.Hash == first, "the field's newest commit chosen in the log from its signpost");
        Ui.Click(editor, new Point(10, editor.PointOf(editor.Document.Snapshot.GetLineStart(5)).Y + (editor.LineHeight / 2)), settle: false);
        Ui.Landed(() => window.GitLog.Selected?.Hash == twice, "the commit chosen in the log");
        Ui.RightClick(editor, editor.RowAbovePoint(3, 0, editor.RowsAbove[1].Words.Count - 1));
        Ui.Choose(window.OpenContextMenu, Passenger.App.CSharp.AssistWords.SignpostShowCommit.Shown);
        Ui.Landed(() => window.GitLog.Selected?.Hash == first, "the field's newest commit chosen in the log from its signpost's menu");

        Func<ActionContext, bool> annotated = window.Actions[AppActions.Annotate]!.IsChecked!;
        Assert.True(annotated(window.Actions.Context()), "Annotate stands unchecked in the menus with its annotations on");
        Task closing = window.ToggleAnnotationsAsync(shop);
        Ui.Landed(() => closing.IsCompleted, "the annotations closed");
        Assert.Empty(shop.GutterAnnotations);
        Assert.False(annotated(window.Actions.Context()), "Annotate stands checked with its annotations closed");
        Assert.False(editor.IsOnGutterColumn(editor.Gutter!.Blame, new Point(4, 4)));

        // Names drawn wider than the code's cells or cut at a whole character, inside the ground at two sizes, measured once each.
        (string Author, string Shown)[] authors =
        [
            ("张三李四", "张三李四"),
            ("赵钱孙李周吴郑王冯陈褚卫蒋沈", "赵钱孙李周吴郑王冯陈褚卫蒋沈"),
            ("Anna 🦊🦊🦊🦊🦊", "Anna 🦊🦊🦊🦊…"),
            ("Bartholomew-Christopher Featherstonehaugh", "Bartholomew-C…"),
        ];
        string named = Path.Combine(folder, "Named.cs");
        for (int i = 0; i < authors.Length; i++)
        {
            File.AppendAllText(named, $"// by {i}\n");
            Git("add", "Named.cs");
            Git("-c", $"user.name={authors[i].Author}", "commit", "-q", "-m", $"By {i}");
        }
        window.OpenFile(named);
        Passenger.App.Workspace.OpenDocument byNames = window.EditorArea.Active!;
        Task naming = window.ToggleAnnotationsAsync(byNames);
        Ui.Landed(() => naming.IsCompleted && byNames.GutterAnnotations.Count == authors.Length, "the names' blame");
        string[] said = [.. byNames.GutterAnnotations.Select(l => l ?? string.Empty)];
        Assert.True(said.Select((label, i) => label.EndsWith($" {authors[i].Shown}", StringComparison.Ordinal)).All(ends => ends),
            $"The names' annotations read {string.Join(" | ", said)}, where they end {string.Join(" | ", authors.Select(a => a.Shown))}");
        editor = window.EditorArea.CodeEditor;
        InsideTheGround("At the code size");
        long measured = editor.GutterLabelsMeasured;
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 21 });
            Ui.Settle();
            InsideTheGround("At 21");
            Assert.True(editor.GutterLabelsMeasured - measured == authors.Length,
                $"At 21 the annotations' column laid out {editor.GutterLabelsMeasured - measured} labels to measure them, where it shows {authors.Length}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { EditorFontSize = null });
        }

        void InsideTheGround(string size)
        {
            Ui.Settle();
            (double _, double width) = editor.StripOf(editor.Gutter!.Blame);
            foreach (string label in said)
            {
                double drawn = editor.GutterLabel(label, TokenKeys.Editor_LineNumber, 1, false).WidthIncludingTrailingWhitespace;
                Assert.True(Gaps.Normal + drawn <= width - Gaps.Small,
                    $"{size} '{label}' draws {drawn:F1} wide from {Gaps.Normal} into its column's ground of {width - Gaps.Small:F1}: it runs over the line numbers");
            }
        }
    }

    /// <summary>Annotate in a repository whose hashes are SHA-256's 64 hex digits names each line by its commit, as in one
    /// of SHA-1's 40.</summary>
    private void Annotations_name_each_lines_commit_in_a_sha256_repository()
    {
        string tree = TestFolders.Create("git-sha256-");
        try
        {
            File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original);
            TestGit.Run(tree, "init", "-q", "-b", "main", "--object-format=sha256");
            TestGit.Author(tree);
            TestGit.Run(tree, "config", "core.autocrlf", "false");
            TestGit.Run(tree, "add", "-A");
            TestGit.Run(tree, "commit", "-q", "-m", "First");
            File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
            TestGit.Run(tree, "commit", "-q", "-am", "Twice");
            string twice = TestGit.Run(tree, "rev-parse", "HEAD").Trim();
            string first = TestGit.Run(tree, "rev-parse", "HEAD~1").Trim();
            Assert.Equal(64, twice.Length);

            MainWindow window = Ui.OpenFolder(tree, languageServer: false);
            window.OpenFile(Path.Combine(tree, "Shop.cs"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument shop = window.EditorArea.Active!;
            Task annotating = window.ToggleAnnotationsAsync(shop);
            Ui.Landed(() => annotating.IsCompleted, "the blame");
            IReadOnlyList<BlameLine> blame = window.Vcs.BlameOf(shop) ?? [];
            Assert.True(blame.Count == 6, $"Annotate blamed {blame.Count} lines of the SHA-256 repository's 6: {window.Status}");
            Assert.Equal(first, blame[0].Hash);
            Assert.Equal(twice, blame[4].Hash);
            Assert.Equal("Twice", blame[4].Summary);
            Assert.NotNull(shop.GutterAnnotations[0]);
            Assert.NotNull(shop.GutterAnnotations[4]);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(tree);
        }
    }

    /// <summary>A folder holding another repository below its own: the Commit window has a tab of each, by its name, branch
    /// and how many files changed, its own listing its file alone (the other's top left to it), the status bar's branch
    /// names the folder's repository, a commit from each tab goes to that repository, its files and branch as they were
    /// in the other, and a tab's Push… pushes its repository while another is chosen.</summary>
    private void A_folder_holding_a_second_repository_lists_and_commits_each_from_the_commit_windows_tab_of_it()
    {
        string lib = Path.Combine(folder, "lib");
        Directory.CreateDirectory(lib);
        File.WriteAllText(Path.Combine(lib, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(lib);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(lib, "Lib.cs"), "class Lib { int size; }\n");
        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        CommitView view = window.CommitView;
        string top = VcsController.NameOf(window.Vcs.Repository!);
        Ui.WaitFor(() => view.RepositoryTabs.Count == 2, "the Commit window's tab of each repository");
        Ui.Landed(() => view.RepositoryTabs.Select(t => t.Content as string).SequenceEqual([$"{top} · main (1)", "lib · main (1)"]),
            $"the tabs of {top} and lib with their branches and changes, where they say [{string.Join(", ", view.RepositoryTabs.Select(t => t.Content))}]");
        Assert.Equal([PathNames.Canonical(Path.Combine(folder, "Shop.cs"))], view.Chosen.Select(c => c.Path));
        Assert.Equal($"{top}: main", window.FindControl<TextBlock>("GitBranchText")?.Text);

        view.Message = "Twice";
        Assert.True(Ui.Await(view.CommitAsync(push: false), "the commit in the folder's repository"), window.Status);
        Assert.Equal("Twice", Git("log", "-1", "--format=%s").Trim());
        Ui.Click(view.RepositoryTabs[1]);
        Ui.Landed(() => view.Vcs.Repository is { } tree && PathNames.Same(tree.Root, PathNames.Canonical(lib)) && view.Chosen.Count == 1, "lib's changed file listed");
        Assert.Equal(PathNames.Canonical(Path.Combine(lib, "Lib.cs")), view.Chosen[0].Path);
        view.Message = "Size";
        Assert.True(Ui.Await(view.CommitAsync(push: false), "the commit in lib"), window.Status);
        Assert.Equal("Size", TestGit.Run(lib, "log", "-1", "--format=%s").Trim());
        Assert.Equal(string.Empty, TestGit.Run(lib, "status", "--porcelain").Trim());
        Assert.Equal("Twice", Git("log", "-1", "--format=%s").Trim());

        // Each repository's tab pushes that repository, whichever is chosen.
        string libOrigin = TestFolders.Create("git-lib-origin-");
        TestGit.Run(libOrigin, "init", "-q", "--bare", "-b", "main");
        TestGit.Run(lib, "remote", "add", "origin", libOrigin);
        Ui.Click(view.RepositoryTabs[0]);
        Ui.ChooseFromMenu(view.RepositoryTabs[1], "Push…");
        Ui.PumpUntil(() => window.PushWindow is { IsVisible: true }, "the Push dialog of lib");
        PushDialog pushing = DialogButtonsTests.Check(window.PushWindow!);
        Assert.Equal(["Size"], pushing.Sends.Take(1).Select(c => c.Subject));
        Ui.ClickButton(pushing, "Push");
        Ui.Landed(() => window.Status == "Pushed main to origin/main, which it tracks from now on", $"lib pushed from its tab's menu, where the status bar says \"{window.Status}\"");
        Assert.Equal(TestGit.Run(lib, "rev-parse", "main").Trim(), TestGit.Run(libOrigin, "rev-parse", "main").Trim());

        // A file of lib is blamed by lib, and its history, which the folder's repository has none of, is not shown empty.
        string libFile = PathNames.Canonical(Path.Combine(lib, "Lib.cs"));
        window.OpenFile(libFile);
        Ui.Settle();
        Ui.AwaitPumped(window.ToggleAnnotationsAsync(window.EditorArea.Active!), "the annotations of lib's file");
        Assert.True(window.Session.VcsFor(libFile).IsAnnotated(window.EditorArea.Active!), $"lib's file shows no annotations: {window.Status}");
        Assert.Null(Ui.Await(window.ShowHistoryAsync(libFile), "the history of lib's file"));
        Assert.Equal(VcsWords.NotInRepository("Lib.cs").Shown, window.Status);

        // One of a repository the folder does not hold is never compared with the folder's, as a file wholly new.
        string beside = TestFolders.Create("git-beside-");
        string besideFile = PathNames.Canonical(TestFolders.Write(beside, "Beside.cs", "class Beside { }\n"));
        TestGit.Init(beside);
        window.OpenFile(besideFile);
        Ui.Settle();
        Ui.Await(window.ShowDiffAsync(besideFile), "the diff of a file beside the folder");
        OpenDiffs.Saying(window, VcsWords.NotInRepository("Beside.cs"), "The diff of a file of a repository beside the folder");
        window.Close();
        TestFolders.Delete(beside);
    }

    /// <summary>Add to .gitignore from the Commit window; the log's Cherry-Pick greyed on a commit main has already, saying
    /// so, and offered on one only another branch has; Revert Commit, Copy Revision Number and New Branch… from the log.</summary>
    private void The_commit_and_log_menus_ignore_a_file_cherry_pick_only_what_the_branch_lacks_revert_a_commit_and_branch_from_one(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        Git("switch", "-q", "-c", "side");
        File.WriteAllText(Path.Combine(folder, "Side.txt"), "side\n");
        Git("add", "Side.txt");
        Git("commit", "-q", "-m", "Side");
        Git("switch", "-q", "main");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "scratch\n");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);

        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "notes.txt"), "the unversioned file listed");
        changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "notes.txt");
        Ui.ChooseFromMenu(changes, "Add to .gitignore");
        Assert.Equal("/notes.txt\n", File.ReadAllText(Path.Combine(folder, ".gitignore")));
        Ui.Landed(() => window.Vcs.Changes.All(c => c.Name != "notes.txt"), "the ignored file gone from the changes");

        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Twice"), "the log");
        Avalonia.Controls.ListBox commits = Find(log, log.Rows);
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Side"), "side's commit in the log");
        CommitInfo had = log.Rows.First(r => r.Commit.Subject == "First").Commit;
        Assert.Equal($"main has {had.Short} already", CherryPickWhyNot(had));
        Assert.Null(CherryPickWhyNot(log.Rows.First(r => r.Commit.Subject == "Side").Commit));
        log.Select(log.Rows.First(r => r.Commit.Subject == "Twice").Commit);
        Ui.ChooseFromMenu(commits, "Revert Commit");
        Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "Revert \"Twice\"", "the revert's commit");
        Ui.Landed(() => Text(window).Contains("count++", StringComparison.Ordinal), "the revert in the open file");
        // Git reads what the revert did (slower on Windows) before it takes another change; one asked for meanwhile is refused.
        Ui.Landed(() => !window.Vcs.IsBusy, "the revert's end");

        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "First"), "the first commit in the log");
        CommitInfo first = log.Rows.First(r => r.Commit.Subject == "First").Commit;
        log.Select(first);
        Ui.ChooseFromMenu(commits, "Copy Revision Number");
        Ui.WaitFor(() => Ui.Clipboard(window) == first.Hash, "the hash on the clipboard");
        Ui.ChooseFromMenu(commits, "New Branch…");
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = "from-first";
        Task named = popup.SubmitAsync();
        Ui.Landed(() => named.IsCompleted, "the new branch");
        Assert.True(popup.Problem is null, $"The new branch was refused: {popup.Problem}");
        Assert.Equal("from-first", window.Vcs.Branch);
        Assert.Equal(first.Hash, Git("rev-parse", "HEAD").Trim());

        // Why the log's Cherry-Pick is greyed on a commit, as its tip says; null where it is offered.
        string? CherryPickWhyNot(CommitInfo commit)
        {
            log.Select(commit);
            commits.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
            Ui.Settle();
            ContextMenu menu = commits.ContextMenu!;
            MenuItem pick = menu.Items.OfType<MenuItem>().Single(i => MenuChoice.NameOf(i) == "Cherry-Pick");
            string? why = pick.IsEnabled ? null : Ui.WordsOf(pick, ToolTip.TipProperty);
            menu.Close();
            Ui.Settle();
            return why;
        }
    }

    /// <summary>Interactively Rebase from Here plans the commits from the one chosen in the log: one dragged to the bottom,
    /// one squashed by its key, one reworded by typing its message and one dropped from its menu, the preview showing the
    /// history it makes before anything runs; Start Rebasing makes that history, the commits' messages and files as
    /// planned, the dropped commit's file gone under one change of Local History named for the rebase.</summary>
    private void An_interactive_rebase_from_the_log_moves_squashes_rewords_and_drops_commits_making_the_history_its_preview_showed(SharedScope scope)
    {
        foreach (string name in (string[])["One", "Two", "Three", "Four", "Five"])
        {
            File.WriteAllText(Path.Combine(folder, $"{name}.txt"), $"{name}\n");
            Git("add", $"{name}.txt");
            Git("commit", "-q", "-m", name);
        }
        MainWindow window = OpenOrSwitch(scope);
        InteractiveRebaseDialog dialog = PlanRebase(window, "One");
        Assert.Equal(["Five", "Four", "Three", "Two", "One"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Assert.False(dialog.StartButton.IsEnabled, "Start Rebasing was offered for a plan that changes nothing");
        ListBox commits = Find(dialog, dialog.Rows);

        Ui.Drag(dialog, RowPoint(dialog, commits, 1, 0.5), RowPoint(dialog, commits, 4, 0.8));
        Assert.Equal(["Five", "Three", "Two", "One", "Four"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Ui.Click(RowView(commits, 1), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "S");
        dialog.Chosen = dialog.RowOf("Five");
        Ui.ChooseFromMenu(commits, "Drop");
        dialog.Chosen = dialog.RowOf("One");
        Ui.Click(dialog.MessageBox);
        dialog.MessageBox.SelectAll();
        dialog.KeyTextInput("One, reworded");
        Ui.Settle();
        Assert.Equal([RebaseCommand.Drop, RebaseCommand.Squash, RebaseCommand.Pick, RebaseCommand.Reword, RebaseCommand.Pick], dialog.Rows.Select(r => r.Step.Command));
        Assert.Equal(dialog.RowOf("Two").Step.Commit.Short, dialog.RowOf("Three").Into);

        string[] shown = [.. dialog.History.Where(r => r.Made is not null).Select(r => r.Subject)];
        Assert.Equal(["Two", "One, reworded", "Four"], shown);
        Assert.Equal(["new message, 1 folded in", "new message", "moved"], dialog.History.Where(r => r.Made is not null).Select(r => string.Join(", ", r.Tags)));
        Assert.EndsWith(" First", dialog.History[^1].Subject);
        Assert.Contains("Five", dialog.LeftOut, StringComparison.Ordinal);
        Assert.True(dialog.StartButton.IsEnabled, dialog.Problem);

        Ui.Click(dialog.StartButton);
        Ui.Landed(() => window.InteractiveRebaseWindow is null && !window.Vcs.IsBusy, "the rebase's end");
        Assert.Equal(MergeOperation.None, window.Vcs.Merge.Operation);
        Assert.Equal([.. shown, "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("Two\n\nThree", Git("log", "-1", "--format=%B").Trim());
        Assert.False(File.Exists(Path.Combine(folder, "Five.txt")), "The dropped commit's file was still there after the rebase");
        Assert.True(File.Exists(Path.Combine(folder, "Four.txt")), "The moved commit's file was gone after the rebase");
        LocalHistory history = window.LocalHistory!;
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Name == "Git rebase" && e.Path?.EndsWith("Five.txt", StringComparison.Ordinal) == true),
            "the dropped commit's file kept in Local History under the rebase");
        Assert.Single(history.Snapshot().Events.Where(e => e.Name == "Git rebase").Select(e => e.Set).Distinct());

        // A commit made on the branch while the next plan is open: the plan does not run, and the commit stays.
        dialog = PlanRebase(window, "Four");
        dialog.Chosen = dialog.RowOf("Two");
        Ui.ChooseFromMenu(Find(dialog, dialog.Rows), "Drop");
        File.WriteAllText(Path.Combine(folder, "Six.txt"), "Six\n");
        Git("add", "Six.txt");
        Git("commit", "-q", "-m", "Six");
        Ui.Click(dialog.StartButton);
        Ui.Landed(() => window.InteractiveRebaseWindow is null && !window.Vcs.IsBusy, "the refused rebase's end");
        Assert.Equal(RebaseTodo.MovedSince.English, window.Status);
        Assert.Equal(["Six", .. shown, "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>An interactive rebase follows git through its stops as a rebase does: a commit moved under the one it builds
    /// on and reworded, its preview foreseeing it stops for conflicts and the one it built on may, stops it for conflicts,
    /// the Conflicts dialog naming the person's commit, never the twin made for its new message; Skip Commit leaves that
    /// commit out and goes on to the edit planned after it, where it stops saying so with Skip Commit refused, and
    /// Continue Rebase finishes it.</summary>
    private void An_interactive_rebase_stops_for_conflicts_and_at_an_edit_and_goes_on_by_skip_commit_and_continue_rebase(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 3", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Thrice");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        Git("add", "Notes.txt");
        Git("commit", "-q", "-m", "Notes");
        MainWindow window = OpenOrSwitch(scope);
        InteractiveRebaseDialog dialog = PlanRebase(window, "Twice");
        ListBox commits = Find(dialog, dialog.Rows);
        Ui.Click(RowView(commits, 1), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "alt DOWN");
        Ui.Click(RowView(commits, 0), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "E");
        dialog.Chosen = dialog.RowOf("Thrice");
        Ui.Click(dialog.MessageBox);
        dialog.MessageBox.SelectAll();
        dialog.KeyTextInput("Thrice, reworded");
        Assert.Equal(["Notes", "Twice", "Thrice"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Assert.Equal([true, false, false], dialog.History.Where(r => r.Made is not null).Select(r => r.Made!.Stops));
        string thrice = dialog.RowOf("Thrice").Step.Commit.Short;
        Ui.WaitFor(() => dialog.History.Any(r => r.Stops is not null),
            () => $"the preview's stops for conflicts, where its rows say {string.Join(" | ", dialog.History.Select(r => $"{r.Subject}: {r.Stops ?? "no stop"}"))}");
        Assert.Equal([null, "may stop for conflicts", "stops for conflicts"], dialog.History.Where(r => r.Made is not null).Select(r => r.Stops));
        Assert.Equal($"Stops at {thrice} Thrice for conflicts in Shop.cs", dialog.History[2].StopsWhy);

        Ui.Click(dialog.StartButton);
        Ui.WaitFor(() => window.ConflictsWindow is not null, "the Conflicts dialog for the moved commit");
        Assert.EndsWith($", stopped at {thrice} Thrice", window.ConflictsWindow!.Description, StringComparison.Ordinal);
        window.ConflictsWindow!.Close();
        Ui.Settle();
        Assert.Equal((MergeOperation.Rebase, (RebaseStop?)null), (window.Vcs.Merge.Operation, window.Vcs.Merge.Stop));
        Assert.True(window.Perform(AppActions.SkipRebase), window.Status);
        Ui.Landed(() => !window.Vcs.IsBusy && window.Vcs.Merge.Stop is { Step: RebaseStep.Edit }, "the rebase stopped at the planned edit");
        Assert.Contains("stopped to edit", window.Status, StringComparison.Ordinal);
        Assert.Contains("Continue Rebase goes on", window.Actions.WhyNot(AppActions.SkipRebase, window.Actions.Context())?.Shown, StringComparison.Ordinal);
        Assert.True(window.Perform(AppActions.ContinueRebase), window.Status);
        Ui.Landed(() => !window.Vcs.IsBusy && window.Vcs.Merge.Operation is MergeOperation.None, "the rebase's end");
        Assert.Equal(["Notes", "Twice", "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("count += 2", File.ReadAllText(Path.Combine(folder, "Shop.cs")), StringComparison.Ordinal);
    }

    /// <summary>The Git log open, the commit with <paramref name="subject"/> chosen and Interactively Rebase from Here taken
    /// from its menu: the dialog it opens.</summary>
    private static InteractiveRebaseDialog PlanRebase(MainWindow window, string subject)
    {
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == subject), "the log");
        log.Select(log.Rows.First(r => r.Commit.Subject == subject).Commit);
        Ui.ChooseFromMenu(Find(log, log.Rows), "Interactively Rebase from Here…");
        Ui.WaitFor(() => window.InteractiveRebaseWindow is { IsVisible: true }, "the Interactive Rebase dialog");
        return DialogButtonsTests.Check(window.InteractiveRebaseWindow!);
    }

    private static Control RowView(ListBox list, int index) => list.ContainerFromIndex(index) ?? throw new InvalidOperationException($"No row {index} is drawn");

    /// <summary>A point of a row, past its box, in the dialog's units: <paramref name="down"/> of the way down it.</summary>
    private static Point RowPoint(Window dialog, ListBox list, int index, double down)
    {
        Control row = RowView(list, index);
        return row.TranslatePoint(new Point(300, row.Bounds.Height * down), dialog) ?? throw new InvalidOperationException($"Row {index} is not in the dialog");
    }

    /// <summary>A commit's file in the Git log offers what a changed file in the Commit window does: its diff, its file
    /// now, its path.</summary>
    private void A_commits_file_in_the_log_jumps_to_its_source_and_copies_its_path_from_its_menu(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        File.WriteAllText(Path.Combine(folder, "notes.md"), "notes\nmore notes\n");
        Git("add", "notes.md");
        Git("commit", "-q", "-m", "Notes");
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Twice") && log.Rows.Any(r => r.Commit.Subject == "Notes"), "the log");
        log.Select(log.Rows.First(r => r.Commit.Subject == "Twice").Commit);
        Ui.Landed(() => log.Files.Count == 1, "the commit's file");
        Avalonia.Controls.ListBox files = log.FileList.List;
        files.SelectedItem = log.FileList.RowOf(log.Files[0]);
        window.OpenFile(Path.Combine(folder, "notes.md"));
        Ui.Settle();
        Ui.ChooseFromMenu(files, "Copy Path");
        Ui.WaitFor(() => Ui.Clipboard(window) == PathNames.Canonical(shop), "the file's path on the clipboard");
        Ui.ChooseFromMenu(files, "Go to Source");
        Assert.Equal(PathNames.Canonical(shop), window.EditorArea.Active?.Path);

        // The file a commit added, in a diff's window: no line of the parent's, saying so, and every line of it added.
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        CommitInfo notes = log.Rows.First(r => r.Commit.Subject == "Notes").Commit;
        log.Select(notes);
        Ui.Landed(() => log.Files is [{ Kind: ChangeKind.Added }], "the file the Notes commit added");
        DiffWindow added = Assert.IsType<DiffWindow>(Ui.Landed(window.ShowCommitDiffAsync(notes, log.Files[0]), "the added file's diff"));
        OpenDiffs.ShowsNoFile(OpenDiffs.ViewOf(added), MergeSide.Left);
        added.Close();
    }

    private void A_save_leaves_the_explorers_chosen_rows_the_git_log_and_go_to_file_as_they_were(SharedScope scope)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Models"));
        File.WriteAllText(Path.Combine(folder, "Models", "Order.cs"), "class Order { }\n");
        File.WriteAllText(Path.Combine(folder, "Models", "Line.cs"), "class Line { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Models");
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => window.GitLog.Rows.Count == 2, "the log");
        Ui.Landed(() => window.FileIndex.Files.Count == 3, "the files for Go to File");
        // The log may be read once before the window's first look at the repository knows its history, and once after.
        Task known = window.Vcs.RefreshAsync();
        Ui.Landed(() => known.IsCompleted, "the repository's history");
        Passenger.App.Explorer.ExplorerTree tree = window.ExplorerView.Tree;
        tree.Expand(tree.Rows.First(r => r.Name == "Models"));
        Passenger.App.Explorer.ExplorerNode[] chosen = [.. tree.Rows.Where(r => r.Name is "Order.cs" or "Line.cs")];
        window.ExplorerView.Choose(chosen);
        int loads = window.GitLog.Loads;

        window.Perform(AppActions.FocusEditor);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("sealed ");
        window.Perform(AppActions.Save);
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Shop.cs"), "the save seen");
        Ui.Hold(TimeSpan.FromMilliseconds(400), "long enough for a refresh the save might set off to have run");
        Ui.Settle();

        Assert.Equal(chosen, window.ExplorerView.SelectedNodes);
        Assert.Equal(loads, window.GitLog.Loads);
        Assert.Equal(3, window.FileIndex.Files.Count);
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix, SearchOption.AllDirectories));
    }

    /// <summary>A commit another program makes reaches the log with the window left as it is: the working tree's top open,
    /// as Git's own folder is heard changing; a folder in it open, whose watcher hears nothing of Git's folder, as the
    /// next file is changed there.</summary>
    private void A_commit_made_elsewhere_reaches_the_log_of_the_working_trees_top_and_of_a_folder_in_it(SharedScope scope)
    {
        Directory.CreateDirectory(Path.Combine(folder, "App"));
        File.WriteAllText(Path.Combine(folder, "App", "App.cs"), "class App { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "App");
        foreach ((string open, string what) in new[] { (folder, "the working tree's top"), (Path.Combine(folder, "App"), "a folder in it") })
        {
            MainWindow window = OpenOrSwitchFolder(scope, open, openShop: false);
            window.Perform(AppActions.ShowGit);
            int listed = int.Parse(Git("rev-list", "--count", "HEAD").Trim(), System.Globalization.CultureInfo.InvariantCulture);
            Ui.Landed(() => window.GitLog.Rows.Count == listed, $"the log of {what}");
            string subject = $"Made elsewhere with {what} open";
            Git("commit", "-q", "--allow-empty", "-m", subject);
            File.WriteAllText(Path.Combine(open, "Notes.txt"), $"{subject}\n");
            Ui.WaitFor(() => window.GitLog.Rows.Any(r => r.Commit.Subject == subject),
                () => $"the commit made elsewhere in the log of {what}, which lists {string.Join(", ", window.GitLog.Rows.Select(r => r.Commit.Subject))}");
        }
    }

    private void Coming_back_to_the_window_reads_no_last_commit_text_again_and_head_moved_elsewhere_moves_every_files_bars_in_one_read(SharedScope scope)
    {
        // Prices.cs has characters of more than a byte before its change, and New.cs, open between the others, no commit.
        const string Prices = "// Prix en €, café crème 😀\nclass Prices\n{\n    decimal euro = 1m;\n}\n";
        File.WriteAllText(Path.Combine(folder, "Prices.cs"), Prices);
        File.WriteAllText(Path.Combine(folder, "A.cs"), "class A { }\n");
        File.WriteAllText(Path.Combine(folder, "B.cs"), "class B { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "More");
        File.WriteAllText(Path.Combine(folder, "Prices.cs"), Prices.Replace("1m", "2m", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Dearer");
        File.WriteAllText(Path.Combine(folder, "New.cs"), "class New { }\n");
        MainWindow window = OpenOrSwitch(scope);
        foreach (string name in new[] { "Prices.cs", "A.cs", "New.cs", "B.cs" })
        {
            window.OpenFile(Path.Combine(folder, name));
        }
        Ui.Settle();
        Task opened = window.Vcs.RefreshAsync();
        Ui.Landed(() => opened.IsCompleted && window.Vcs.Branch == "main", "the working tree read");

        int reads = window.Vcs.HeadReads;
        Task back = window.Vcs.RefreshAsync();
        Ui.Landed(() => back.IsCompleted, "the status read again");
        Assert.True(window.Vcs.HeadReads == reads, $"Coming back to the window read last-commit texts {window.Vcs.HeadReads - reads} times though HEAD had not moved");

        // HEAD moved back a commit, as in a terminal.
        Git("reset", "-q", "--soft", "HEAD~1");
        Ui.WaitFor(() => Bars(window, "Shop.cs").Count > 0 && Bars(window, "Prices.cs").Count > 0, "the bars against the commit HEAD moved to");
        Assert.Equal([new ChangeMark(2, 1, ChangeMarkKind.Modified)], Bars(window, "Shop.cs"));
        Assert.Equal([new ChangeMark(3, 1, ChangeMarkKind.Modified)], Bars(window, "Prices.cs"));
        Assert.All(new[] { "A.cs", "B.cs", "New.cs" }, name => Assert.Empty(Bars(window, name)));
        Assert.True(window.Vcs.HeadReads == reads + 1, $"HEAD moving read the five open files' texts in {window.Vcs.HeadReads - reads} reads, not one");
    }

    /// <summary>A program writing a log git ignores, sixty times 50 ms apart, has the status read for none of it; writing a
    /// file git lists as often has it read no more than once a second, where a read followed the last at once and so ran
    /// for every few writes, the file listed once the writes stop; and the first change after a quiet spell is read at
    /// once, waiting for no pause. Each count begins once the window heard of all that changed before it, which a busy Mac
    /// tells of seconds late.</summary>
    private void A_program_writing_in_the_folder_without_pause_has_the_status_read_a_second_apart_and_its_writes_git_ignores_none(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "logs/\n");
        Git("add", ".gitignore");
        Git("commit", "-q", "-m", "Logs ignored");
        string log = Path.Combine(folder, "logs", "app.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, "started\n");
        MainWindow window = OpenOrSwitch(scope);
        Task opened = window.Vcs.RefreshAsync();
        Ui.Landed(() => opened.IsCompleted && window.Vcs.Branch == "main", "the working tree read");

        HearAll(window, "opened");
        long reads = window.Vcs.StatusReads;
        Write(log, 60);
        Assert.True(window.Vcs.StatusReads == reads, $"Sixty writes of a log git ignores had the status read {window.Vcs.StatusReads - reads} times");

        string notes = Path.Combine(folder, "notes.txt");
        reads = window.Vcs.StatusReads;
        long began = Stopwatch.GetTimestamp();
        Write(notes, 60);
        double seconds = Stopwatch.GetElapsedTime(began).TotalSeconds;
        long made = window.Vcs.StatusReads - reads;
        TestContext.Current.TestOutputHelper?.WriteLine($"Sixty writes of a file git lists, over {seconds:F1} s: {made} status reads, {window.Vcs.PausedReads} paused");
        Assert.True(made <= seconds + 2, $"Sixty writes of a file git lists, over {seconds:F1} s, had the status read {made} times, not a second apart");
        Assert.Contains(window.Vcs.Changes, c => c.Name == "notes.txt");

        string late = Path.Combine(folder, "logs", "late.txt");
        File.WriteAllText(late, "late\n");
        HearAll(window, "written");
        Ui.Hold(TimeSpan.FromSeconds(2), "a quiet spell past the pause between reads");
        (reads, long paused) = (window.Vcs.StatusReads, window.Vcs.PausedReads);
        // Moved in as it is, so it comes as one change, where one made and then written may come as two.
        File.Move(late, Path.Combine(folder, "late.txt"));
        Ui.WaitFor(() => window.Vcs.Changes.Any(c => c.Name == "late.txt"), "the file written after a quiet spell listed");
        Assert.True(window.Vcs.StatusReads > reads && window.Vcs.PausedReads == paused, "The first change after a quiet spell waited for the pause between reads");

        // A program's writes, 50 ms apart, then the window's work landed.
        static void Write(string path, int times)
        {
            for (int write = 0; write < times; write++)
            {
                File.AppendAllText(path, $"line {write}\n");
                Ui.Hold(TimeSpan.FromMilliseconds(50), "a program's next write");
            }
            Ui.Settle();
        }
    }

    /// <summary>With the system's word of changes held back, as a busy machine's comes seconds late, the branches panel has at
    /// once a branch the window made and a worktree another program added, which Open Worktree… just read; the word of both,
    /// once it comes, has nothing read again; and what another program does after it is read, a merge of no file's too, its end
    /// where that alone is written, and its start and end where the window read between them before the system told of either.</summary>
    private void What_the_window_did_or_read_itself_shows_at_once_and_costs_nothing_as_the_system_tells_of_it_late()
    {
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "logs/\n");
        Git("add", ".gitignore");
        Git("commit", "-q", "-m", "Logs ignored");
        string added = Path.Combine(TestFolders.Create("git-late-"), "w");
        MainWindow window = Open();
        try
        {
            window.Perform(AppActions.ShowGit);
            HearAll(window, "opened");
            long reads;
            using (window.FolderWatcher!.HoldBack())
            {
                Assert.True(Ui.Await(window.Vcs.NewBranchAtAsync("late", "HEAD"), "the branch made").Succeeded, window.Status);
                Ui.Landed(() => window.GitBranches.Branches.Any(b => b.Name == "late"), "the branch it made in the branches panel, the system's word of it held back");
                Git("worktree", "add", "-q", "-b", "w", added);
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                Ui.Press(window, "ESCAPE");
                Ui.Landed(() => window.GitBranches.Worktrees.Any(w => !w.IsMain), "the worktree its list just read in the branches panel, the system's word of it held back");
                Ui.WaitFor(() => window.FolderWatcher.HeldBack > 0, "the system to tell of the changes held back");
                reads = window.Vcs.StatusReads;
            }
            IReadOnlyList<FolderChanges> heard = HearAll(window, "late");
            // Changes the system dropped, as a Mac far behind does, may have been anything's: they are read again, rightly.
            Assert.True(window.Vcs.StatusReads == reads || heard.Any(changes => changes.Lost || changes.Overflowed),
                $"The system's late word of what the window had read already had the status read {window.Vcs.StatusReads - reads} times more, told of {string.Join("; ", heard.SelectMany(changes => changes.Paths))}");

            // Another program's change is read, a merge that changes no file and its end too, which leave the index as it was.
            TestGit.Run(added, "commit", "-q", "--allow-empty", "-m", "Made in the worktree");
            Merge();
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.Merge, "another program's merge, which changes no file, to be shown under way");
            Git("merge", "--abort");
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "its end to be shown");
            Merge();
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.Merge, "a second merge to be shown under way");
            Git("merge", "--quit");
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "the end of a merge let go of, which writes neither the index nor a ref, to be shown");
            using (window.FolderWatcher.HoldBack())
            {
                TaskCompletionSource asks = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task begun = window.Vcs.HoldNextRead(asks.Task);
                Task between = window.Vcs.RefreshAsync();
                Ui.PumpUntil(() => begun.IsCompleted, "the read to begin");
                Merge();
                asks.SetResult();
                Ui.Await(between, "the read of the merge begun under it");
                Assert.True(window.Vcs.Merge.Operation == MergeOperation.Merge, "The read passed over the merge begun before it asked git, so what was to be checked was not");
                Git("merge", "--abort");
                Ui.WaitFor(() => window.FolderWatcher.HeldBack > 0, "the system to tell of the merge and its end, held back");
            }
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "the end of a merge read half way, told of late with its start, to be shown");
            reads = window.Vcs.StatusReads;
            Git("commit", "-q", "--allow-empty", "-m", "Made outside");
            Ui.WaitFor(() => window.Vcs.StatusReads > reads, "another program's commit read as the system tells of it");
        }
        finally
        {
            window.Close();
        }

        // The worktree's branch merged by another program, no file changed, and left uncommitted.
        void Merge() => Git("merge", "-q", "-s", "ours", "--no-commit", "w");
    }

    /// <summary>What changed until now heard of by the window, as the system tells of changes in their order: a file made last
    /// in logs, which git is to ignore. What it heard.</summary>
    private IReadOnlyList<FolderChanges> HearAll(MainWindow window, string last)
    {
        List<FolderChanges> all = [];
        EventHandler<FolderChanges> hears = (_, changes) => all.Add(changes);
        window.FolderWatcher!.Changed += hears;
        Directory.CreateDirectory(Path.Combine(folder, "logs"));
        File.WriteAllText(Path.Combine(folder, "logs", last), "\n");
        Ui.WaitFor(() => all.Any(changes => changes.Lost || changes.Paths.Any(path => Path.GetFileName(path) == last)), $"the window to hear of {last}, and so of all that changed before it");
        Ui.Settle();
        window.FolderWatcher.Changed -= hears;
        return all;
    }

    private static IReadOnlyList<ChangeMark> Bars(MainWindow window, string name) =>
        window.EditorArea.Documents.First(d => d.Name == name).ChangeMarks;
}
