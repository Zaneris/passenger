using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What git could not say is never taken for "not there" (#3508): with a repository as people have them (a clone
/// that fetches files as they are asked for, with its remote out of reach; a branch or an object that does not read; an
/// index another program is writing as a commit runs), what would act on the answer refuses and changes nothing.</summary>
public sealed class GitUnreadTests : IDisposable
{
    private const string First = "one\ntwo\nthree\nfour\nfive\n";
    private const string Both = "ONE\ntwo\nthree\nfour\nFIVE\n";

    private readonly string root = PathNames.Canonical(TestFolders.Create("git-unread-"));

    public void Dispose() => TestFolders.Delete(root);

    [AvaloniaFact]
    public void What_git_could_not_say_changes_nothing() => Cases.Each<(string Name, Action<GitUnreadTests> Check)>(
        [
            ("get from branch leaves the file where the clone cannot fetch the branchs", t => t.Get_from_branch_leaves_the_file_where_the_clone_cannot_fetch_the_branchs()),
            ("get from branch leaves the file where the branch cannot be read", t => t.Get_from_branch_leaves_the_file_where_the_branch_cannot_be_read()),
            ("a commit keeps a staged file where the index cannot be read as it runs", t => t.A_commit_keeps_a_staged_file_where_the_index_cannot_be_read_as_it_runs()),
            ("staging is refused where its undo would not know what the index held", t => t.Staging_is_refused_where_its_undo_would_not_know_what_the_index_held()),
            ("a conflict with a side that cannot be read opens no merge with it empty", t => t.A_conflict_with_a_side_that_cannot_be_read_opens_no_merge_with_it_empty()),
            ("a change held back stays held back where the last commits file cannot be read", t => t.A_change_held_back_stays_held_back_where_the_last_commits_file_cannot_be_read()),
        ],
        row =>
        {
            using GitUnreadTests own = new();
            row.Check(own);
        }, row => row.Name);

    /// <summary>What acts on git's answer about a branch, a stash or its settings refuses where git gave none, and what only
    /// shows it says so, never that there is nothing.</summary>
    [AvaloniaFact]
    public void What_git_could_not_say_is_refused_or_said_never_taken_for_nothing() => Cases.Each<(string Name, Action<GitUnreadTests> Check)>(
        [
            ("unstaging where the branch cannot be read leaves the index", t => t.Unstaging_where_the_branch_cannot_be_read_leaves_the_index()),
            ("a push whose upstream cannot be read pushes nowhere", t => t.A_push_whose_upstream_cannot_be_read_pushes_nowhere()),
            ("a checkout whose stash cannot be found again stops saying where the changes are", t => t.A_checkout_whose_stash_cannot_be_found_again_stops_saying_where_the_changes_are()),
            ("a clone of an empty repository takes the first commits as an update", t => t.A_clone_of_an_empty_repository_takes_the_first_commits_as_an_update()),
            ("a commit and push that cannot list the remotes commits nothing and keeps what was written", t => t.A_commit_and_push_that_cannot_list_the_remotes_commits_nothing_and_keeps_what_was_written()),
            ("the keys to sign with are found where the upstream cannot be read", t => t.The_keys_to_sign_with_are_found_where_the_upstream_cannot_be_read()),
            ("the stashes and annotations say they could not be read", t => t.The_stashes_and_annotations_say_they_could_not_be_read()),
            ("the log says it could not be read not that there are no commits", t => t.The_log_says_it_could_not_be_read_not_that_there_are_no_commits()),
        ],
        row =>
        {
            using GitUnreadTests own = new();
            row.Check(own);
        }, row => row.Name);

    /// <summary>A clone made with --filter=blob:none has another branch's files only once it fetches them, which it cannot
    /// with its remote out of reach: git exits 128.</summary>
    private void Get_from_branch_leaves_the_file_where_the_clone_cannot_fetch_the_branchs()
    {
        string source = Path.Combine(root, "source");
        string clone = Path.Combine(root, "clone");
        Branched(source);
        TestGit.Run(source, "config", "uploadpack.allowFilter", "true");
        TestGit.Run(root, "clone", "-q", "--filter=blob:none", new Uri(source).AbsoluteUri, clone);
        Directory.Move(source, source + "-gone");
        KeptWhereItIs(clone, "origin/feature");
    }

    /// <summary>A branch whose file does not read (a disk that filled as it was written): git's batch says its files are
    /// missing and exits 0, saying nothing else.</summary>
    private void Get_from_branch_leaves_the_file_where_the_branch_cannot_be_read()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        File.WriteAllText(Path.Combine(folder, ".git", "refs", "heads", "feature"), "junk\n");
        KeptWhereItIs(folder, "feature");
    }

    /// <summary>The index does not read while a commit of a file staged and one ticked runs, git's own reads before it done:
    /// a clean filter, which git runs as it adds the ticked one, leaves the index half written.</summary>
    private void A_commit_keeps_a_staged_file_where_the_index_cannot_be_read_as_it_runs()
    {
        string folder = Path.Combine(root, "repository");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Shop.txt"), First);
        File.WriteAllText(Path.Combine(folder, "Other.kept"), "old\n");
        File.WriteAllText(Path.Combine(folder, ".gitattributes"), "*.kept filter=kept\n");
        TestGit.Init(folder);
        string git = Path.Combine(folder, ".git");
        File.WriteAllText(Path.Combine(git, "filter.sh"),
            "if [ -n \"$GIT_INDEX_FILE\" ] && [ ! -f .git/index-whole ]; then cp .git/index .git/index-whole; printf junk > .git/index; fi\ncat\n");
        TestGit.Run(folder, "config", "filter.kept.clean", "sh .git/filter.sh");
        File.WriteAllText(Path.Combine(folder, "Shop.txt"), Both);
        TestGit.Run(folder, "add", "Shop.txt");
        File.WriteAllText(Path.Combine(folder, "Other.kept"), "new\n");
        string head = TestGit.Run(folder, "rev-parse", "HEAD");

        MainWindow window = Open(folder);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Chosen.Count == 2, "both files ticked");
        commit.Message = "Both";
        bool made = Ui.Landed(commit.CommitAsync(push: false), "the commit");
        string? said = window.Status;
        Assert.True(File.Exists(Path.Combine(git, "index-whole")), $"The index was read whole throughout, so nothing was tried: {said}");
        File.Copy(Path.Combine(git, "index-whole"), Path.Combine(git, "index"), overwrite: true);
        Assert.True(TestGit.Run(folder, "ls-tree", "--name-only", "HEAD").Contains("Shop.txt", StringComparison.Ordinal),
            $"The commit deleted Shop.txt from the repository, as the index could not be read: \"{said}\"");
        Assert.True(!made && TestGit.Run(folder, "rev-parse", "HEAD") == head, $"A commit was made though what is staged could not be read: \"{said}\"");
        Assert.Equal(Both, TestGit.Run(folder, "show", ":Shop.txt"));
        window.Close();
    }

    /// <summary>The index does not read as a file is to be staged, and does again a moment later: what an Undo is to put back
    /// is not known, so nothing is staged.</summary>
    private void Staging_is_refused_where_its_undo_would_not_know_what_the_index_held()
    {
        string folder = Path.Combine(root, "repository");
        Directory.CreateDirectory(folder);
        string shop = Path.Combine(folder, "Shop.txt");
        File.WriteAllText(shop, First);
        TestGit.Init(folder);
        // Longer, as git takes a file of the size and second its index names for the one it holds.
        File.WriteAllText(shop, Both + "six\n");
        MainWindow window = Open(folder);
        // Undo of a stage asks first.
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.Landed(() => window.Vcs.Changes.Count == 1, "Shop.txt listed as changed");

        string index = Path.Combine(folder, ".git", "index");
        byte[] whole = File.ReadAllBytes(index);
        File.WriteAllText(index, "junk");
        VcsOutcome staged = Ui.Landed(window.IndexChangedAsync(Words.Verbatim("Stage Shop.txt"), [shop], () =>
        {
            File.WriteAllBytes(index, whole);
            return window.Vcs.StageAsync(window.Vcs.Changes, stage: true);
        }), "the staging");
        if (staged.Succeeded)
        {
            Ui.WaitFor(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.HoldsStaged),
                () => $"Shop.txt listed as staged, where the window lists [{string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} {c.Staged}"))}] and says \"{window.Status}\"");
            Ui.Click(Ui.Row(window.CommitView.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, window.CommitView.Rows)),
                window.CommitView.Rows.OfType<CommitRow>().Single()));
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.Settle();
        }
        else
        {
            File.WriteAllBytes(index, whole);
        }
        Assert.True(TestGit.Run(folder, "ls-files").Contains("Shop.txt", StringComparison.Ordinal),
            $"Undo of the staging took Shop.txt out of the index, which held it before: \"{window.Status}\"");
        Assert.True(!staged.Succeeded && TestGit.Run(folder, "show", ":Shop.txt") == First, $"Shop.txt was staged with no Undo that puts back what the index held: \"{staged.Message}\"");
        window.Close();
    }

    /// <summary>A file in conflict, its version on the branch merged gone from the repository: the merge window, where an empty
    /// side could be accepted and written, does not open, and once the file reads again it does, with that side.</summary>
    private void A_conflict_with_a_side_that_cannot_be_read_opens_no_merge_with_it_empty()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        string shop = Path.Combine(folder, "Shop.txt");
        File.WriteAllText(shop, First.Replace("one", "1", StringComparison.Ordinal));
        TestGit.Run(folder, "commit", "-q", "-a", "-m", "Mine");
        string theirs = TestGit.Run(folder, "rev-parse", "feature:Shop.txt").Trim();
        // As git merge leaves it, whose exit code says the conflict: each version at its stage, the markers in the file.
        TestGit.Feed(folder, $"0 {new string('0', 40)}\tShop.txt\n100644 {TestGit.Run(folder, "rev-parse", "HEAD~1:Shop.txt").Trim()} 1\tShop.txt\n"
            + $"100644 {TestGit.Run(folder, "rev-parse", "HEAD:Shop.txt").Trim()} 2\tShop.txt\n100644 {theirs} 3\tShop.txt\n", "update-index", "--index-info");
        File.WriteAllText(Path.Combine(folder, ".git", "MERGE_HEAD"), TestGit.Run(folder, "rev-parse", "feature"));
        File.WriteAllText(shop, "<<<<<<< HEAD\n1\n=======\nONE\n>>>>>>> feature\ntwo\nthree\nfour\nfive\n");
        string stored = Path.Combine(folder, ".git", "objects", theirs[..2], theirs[2..]);
        File.SetAttributes(stored, FileAttributes.Normal);
        File.Move(stored, stored + "-aside");
        MainWindow window = Open(folder);
        window.OwnedWindows.OfType<ConflictsDialog>().FirstOrDefault()?.Close();
        Ui.Landed(() => window.Vcs.Conflicts.Count == 1, "Shop.txt in conflict");

        Task<bool> merging = window.MergeAsync(window.Vcs.Conflicts[0].Path);
        Ui.Settle();
        MergeWindow? opened = window.OwnedWindows.OfType<MergeWindow>().FirstOrDefault();
        string? right = opened?.View.Right.Document.Snapshot.ToString();
        opened?.Close();
        Assert.True(opened is null, $"The merge opened with the side git could not read holding \"{right}\", which Accept would write");
        Assert.False(Ui.Await(merging, "the merge not opened"));

        // Pressed in the Conflicts dialog, which stands over the status bar, it is refused there.
        ConflictsDialog dialog = window.ShowConflicts()!;
        Ui.Settle();
        Ui.Await(dialog.MergeAsync(), "Merge… in the dialog");
        Assert.True(dialog.Problem.Length > 0 && dialog.Problem == window.Status, $"Merge… of a side git could not read did nothing the Conflicts dialog told: \"{dialog.Problem}\", the status bar \"{window.Status}\"");

        File.Move(stored + "-aside", stored);
        merging = window.MergeAsync(window.Vcs.Conflicts[0].Path, dialog);
        Ui.Landed(() => dialog.OwnedWindows.OfType<MergeWindow>().Any(), "the merge over the dialog once the side reads again");
        dialog.OwnedWindows.OfType<MergeWindow>().Single().Close();
        Assert.False(Ui.Await(merging, "the merge over the dialog closed"));
        dialog.Close();
        merging = window.MergeAsync(window.Vcs.Conflicts[0].Path);
        Ui.Landed(() => window.OwnedWindows.OfType<MergeWindow>().Any(), "the merge once the side reads again");
        MergeWindow whole = window.OwnedWindows.OfType<MergeWindow>().Single();
        Assert.Equal(Both, whole.View.Right.Document.Snapshot.ToString());
        whole.Close();
        Assert.False(Ui.Await(merging, "the merge closed"));
        window.Close();
    }

    /// <summary>A file's change held back, the folder opened again with the last commit's file gone from the repository (as a
    /// clone that fetches as it is asked has it, or a damaged one): the change stays held back and out, a commit is refused,
    /// and once the file reads again it takes what is not held back alone.</summary>
    private void A_change_held_back_stays_held_back_where_the_last_commits_file_cannot_be_read()
    {
        string folder = Path.Combine(root, "repository");
        Directory.CreateDirectory(folder);
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, First);
        TestGit.Init(folder);
        File.WriteAllText(notes, Both);
        string state = Path.Combine(root, "state");
        MainWindow window = Open(folder, state);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(), "Notes.txt listed as changed");
        FileDiff diff = Ui.Landed(window.Vcs.WorkingDiffAsync(notes), "Notes.txt's changes");
        window.CommitView.Rows.OfType<CommitRow>().Single().ChooseHunk(diff, 1, false);
        Ui.Landed(() => window.Session.HeldBack.Of(folder, "Notes.txt") is { Changes.Count: 1 }, "Notes.txt's second change held back");
        window.Close();

        string blob = TestGit.Run(folder, "rev-parse", "HEAD:Notes.txt").Trim();
        string stored = Path.Combine(folder, ".git", "objects", blob[..2], blob[2..]);
        File.SetAttributes(stored, FileAttributes.Normal);
        File.Move(stored, stored + "-aside");
        MainWindow again = Open(folder, state);
        CommitView commit = again.CommitView;
        Assert.True(File.ReadAllText(Passenger.App.State.ProjectState.CommitOf(state, folder).File).Contains("Notes.txt", StringComparison.Ordinal), "The hold was not kept as the first window closed, so nothing was tried");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(), "Notes.txt listed as changed again");
        Assert.True(again.Session.HeldBack.Of(folder, "Notes.txt") is { Changes.Count: 1 }, "Notes.txt's change held back was let go, as the last commit's Notes.txt could not be read");
        commit.Message = "The first change alone";
        Assert.False(Ui.Landed(commit.CommitAsync(push: false), "the commit"), "A commit was made though which changes are held back could not be read");
        Assert.Equal("First", TestGit.Run(folder, "log", "-1", "--format=%s").Trim());

        File.Move(stored + "-aside", stored);
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit once the file reads again"), again.Status);
        Assert.Equal("ONE\ntwo\nthree\nfour\nfive\n", TestGit.Run(folder, "show", "HEAD:Notes.txt"));
        again.Close();
    }

    /// <summary>A file staged, then the branch's file damaged: unstaging it as if there were no commit yet would take it out of
    /// the index.</summary>
    private void Unstaging_where_the_branch_cannot_be_read_leaves_the_index()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        File.WriteAllText(Path.Combine(folder, "Shop.txt"), Both + "six\n");
        TestGit.Run(folder, "add", "Shop.txt");
        MainWindow window = Open(folder);
        Ui.Landed(() => window.Vcs.Changes.Count == 1, "Shop.txt listed as staged");
        FileChange[] staged = [.. window.Vcs.Changes];
        string index = TestGit.Run(folder, "ls-files", "--stage");
        Damage(folder, "refs/heads/main");
        VcsOutcome unstaged = Ui.Landed(window.Vcs.StageAsync(staged, stage: false), "the unstaging");
        Assert.True(TestGit.Run(folder, "ls-files", "--stage") == index, $"Unstaging Shop.txt left the index holding [{TestGit.Run(folder, "ls-files", "--stage")}]: \"{unstaged.Message}\"");
        Assert.False(unstaged.Succeeded, "Unstaging was said to be done though the last commit could not be read");
        window.Close();
    }

    /// <summary>main tracks origin's trunk, whose file here is damaged: a push as if it tracked nothing would make a main there
    /// and track that.</summary>
    private void A_push_whose_upstream_cannot_be_read_pushes_nowhere()
    {
        string folder = Path.Combine(root, "repository");
        string origin = Path.Combine(root, "origin.git");
        Branched(folder);
        TestGit.Run(root, "init", "-q", "--bare", origin);
        TestGit.Run(folder, "remote", "add", "origin", origin);
        TestGit.Run(folder, "push", "-q", "-u", "origin", "main:trunk");
        MainWindow window = Open(folder);
        Ui.Landed(() => window.Vcs.Repository is not null, "the repository found");
        Damage(folder, "refs/remotes/origin/trunk");
        VcsOutcome pushed = Ui.Landed(window.Vcs.PushAsync(), "the push");
        Assert.Equal("refs/heads/trunk", TestGit.Run(origin, "for-each-ref", "--format=%(refname)").Trim());
        Assert.False(pushed.Succeeded, $"A push whose upstream could not be read came to \"{pushed.Message}\"");
        Assert.Equal("refs/heads/trunk", TestGit.Run(folder, "config", "branch.main.merge").Trim());
        window.Close();
    }

    /// <summary>The stash's own file damaged just after git wrote it, by the hook git tells of it: a checkout going on would
    /// leave the changes in a stash nobody named.</summary>
    private void A_checkout_whose_stash_cannot_be_found_again_stops_saying_where_the_changes_are()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        File.WriteAllText(Path.Combine(folder, "Shop.txt"), First + "mine\n");
        MainWindow window = Open(folder);
        Ui.Landed(() => window.Vcs.Changes.Count == 1, "Shop.txt listed as changed");
        string hook = Path.Combine(folder, ".git", "hooks", "reference-transaction");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, "#!/bin/sh\nif [ \"$1\" = committed ] && grep -q refs/stash; then cp .git/refs/stash .git/stash-whole; echo junk > .git/refs/stash; fi\nexit 0\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        (VcsOutcome gone, StashInfo? stash) = Ui.Landed(window.Vcs.StashedCheckoutAsync("feature", () => window.Vcs.CheckoutAsync("feature")), "the checkout");
        Assert.True(File.Exists(Path.Combine(folder, ".git", "stash-whole")), $"The stash was read whole throughout, so nothing was tried: \"{gone.Message}\"");
        Assert.True(TestGit.Run(folder, "branch", "--show-current").Trim() == "main" && !gone.Succeeded && stash is null,
            $"The checkout went on with the changes in a stash it could not find: \"{gone.Message}\"");
        string left = VcsWords.LeftStashed(Words.Verbatim(string.Empty)).English;
        Assert.True(gone.Message.Contains(left, StringComparison.Ordinal), $"The checkout stopped, its changes stashed, without saying where they are: \"{gone.Message}\"");
        File.Delete(hook);
        File.Copy(Path.Combine(folder, ".git", "stash-whole"), Path.Combine(folder, ".git", "refs", "stash"), overwrite: true);
        TestGit.Run(folder, "stash", "pop", "-q");
        Assert.Equal(First + "mine\n", File.ReadAllText(Path.Combine(folder, "Shop.txt")));
        window.Close();
    }

    /// <summary>Before its first commit a branch lacks what others pushed, which is known: nothing there is a read that failed.</summary>
    private void A_clone_of_an_empty_repository_takes_the_first_commits_as_an_update()
    {
        string source = Path.Combine(root, "source");
        string origin = Path.Combine(root, "origin.git");
        string clone = Path.Combine(root, "clone");
        TestGit.Run(root, "init", "-q", "--bare", "-b", "main", origin);
        TestGit.Run(root, "clone", "-q", origin, clone);
        TestGit.Author(clone);
        Branched(source);
        TestGit.Run(source, "push", "-q", new Uri(origin).AbsoluteUri, "main");
        TestGit.Run(clone, "fetch", "-q");
        MainWindow window = Open(clone);
        Ui.Landed(() => window.Vcs.Repository is not null, "the repository found");
        VcsOutcome updated = Ui.Landed(window.Vcs.UpdateAsync(), "the update");
        Assert.True(updated.Succeeded && File.Exists(Path.Combine(clone, "Shop.txt")), $"An update of a branch with no commit yet came to \"{updated.Message}\"");
        Assert.Equal(First, File.ReadAllText(Path.Combine(clone, "Shop.txt")));
        window.Close();
    }

    /// <summary>The repository's config half written (an editor's save of it cut short) as Commit and Push is pressed.</summary>
    private void A_commit_and_push_that_cannot_list_the_remotes_commits_nothing_and_keeps_what_was_written()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        TestGit.Run(folder, "remote", "add", "origin", Path.Combine(root, "origin.git"));
        File.WriteAllText(Path.Combine(folder, "Shop.txt"), Both);
        MainWindow window = Open(folder);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Chosen.Count == 1, "Shop.txt ticked");
        commit.Message = "Both";
        string head = TestGit.Run(folder, "rev-parse", "HEAD");
        string config = Path.Combine(folder, ".git", "config");
        string whole = File.ReadAllText(config);
        File.WriteAllText(config, whole + "[remote\n");
        bool made = Ui.Landed(commit.CommitAsync(push: true), "Commit and Push");
        string? said = window.Status;
        File.WriteAllText(config, whole);
        Assert.True(!made && TestGit.Run(folder, "rev-parse", "HEAD") == head, $"Commit and Push committed though its remotes could not be read: \"{said}\"");
        Assert.True(said is { Length: > 0 } && said != VcsWords.NoRemoteToPush(Words.Verbatim("main")).Shown, $"Commit and Push whose remotes could not be read says \"{said}\"");
        Assert.Equal(("Both", 1), (commit.Message, commit.Chosen.Count));
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit once the config reads again"), $"The commit then failed: \"{window.Status}\"");
        window.Close();
    }

    /// <summary>The upstream names the host whose key leads the list: where it can't be read, the others are found all the same.</summary>
    private void The_keys_to_sign_with_are_found_where_the_upstream_cannot_be_read()
    {
        string folder = Path.Combine(root, "repository");
        string origin = Path.Combine(root, "origin.git");
        Branched(folder);
        TestGit.Run(root, "init", "-q", "--bare", origin);
        TestGit.Run(folder, "remote", "add", "origin", origin);
        TestGit.Run(folder, "push", "-q", "-u", "origin", "main");
        string home = Path.Combine(root, "home");
        Directory.CreateDirectory(Path.Combine(home, ".ssh"));
        File.WriteAllText(Path.Combine(home, ".ssh", "mine"), "a key\n");
        File.WriteAllText(Path.Combine(home, ".ssh", "mine.pub"), "ssh-ed25519 AAAA mine\n");
        string? before = Environment.GetEnvironmentVariable("HOME");
        OwnEnvironment.Set("HOME", home);
        try
        {
            Git repository = Ui.Await(Git.OpenAsync(folder), "the repository").Tree!;
            string[] whole = [.. Ui.Await(SigningKeys.FindAsync(SigningFormat.Ssh, repository), "the keys").Select(k => k.Value)];
            Damage(folder, "refs/remotes/origin/main");
            CommitSigningDialog dialog = new(SigningSetup.None, repository, Path.Combine(root, "allowed_signers"));
            dialog.Show();
            Ui.Settle();
            Assert.Equal(whole, dialog.Found.Select(k => k.Value));
            // Windows takes the home folder from the account, never the variable.
            Assert.True(OperatingSystem.IsWindows() || dialog.Found.Count > 0, "The key in the home folder was not found");
            dialog.Close();
        }
        finally
        {
            OwnEnvironment.Set("HOME", before);
        }
    }

    /// <summary>The Stashes tab and an agent's list of them with the stash's file damaged, a file's annotations in a clone that
    /// cannot fetch its older versions: each says so.</summary>
    private void The_stashes_and_annotations_say_they_could_not_be_read()
    {
        string source = Path.Combine(root, "source");
        string clone = Path.Combine(root, "clone");
        Branched(source);
        File.WriteAllText(Path.Combine(source, "Shop.txt"), Both);
        TestGit.Run(source, "commit", "-q", "-a", "-m", "Later");
        TestGit.Run(source, "config", "uploadpack.allowFilter", "true");
        TestGit.Run(root, "clone", "-q", "--filter=blob:none", new Uri(source).AbsoluteUri, clone);
        TestGit.Author(clone);
        Directory.Move(source, source + "-gone");
        string shop = Path.Combine(clone, "Shop.txt");
        File.WriteAllText(shop, Both + "six\n");
        TestGit.Run(clone, "stash", "-q");
        MainWindow window = Open(clone);

        window.OpenFile(shop);
        Ui.Settle();
        Ui.Await(window.ToggleAnnotationsAsync(window.EditorArea.Active!), "Annotate");
        Assert.True(window.Status == GitWords.NotFetched.Shown && !window.Vcs.IsAnnotated(window.EditorArea.Active!), $"Annotate of a file whose older versions could not be fetched says \"{window.Status}\"");

        Damage(clone, "refs/stash");
        StashesView stashes = window.CommitView.Stashes;
        Ui.Await(stashes.LoadAsync(), "the stashes read again");
        Assert.True(stashes.Placeholder is { } said && said.StartsWith(CouldNotRead, StringComparison.Ordinal),
            $"The Stashes tab says \"{stashes.Placeholder}\" of stashes git could not read");
        Passenger.App.Mcp.PassengerTools agent = new(window);
        Assert.ThrowsAny<Exception>(() => Ui.Await(agent.GitStatus("stashes"), "an agent's list of the stashes"));
        window.Close();
    }

    /// <summary>The log of a repository with a branch's last commit gone, which git exits 128 for, says so in place of saying
    /// there are no commits yet.</summary>
    private void The_log_says_it_could_not_be_read_not_that_there_are_no_commits()
    {
        string folder = Path.Combine(root, "repository");
        Branched(folder);
        string commit = TestGit.Run(folder, "rev-parse", "feature").Trim();
        string stored = Path.Combine(folder, ".git", "objects", commit[..2], commit[2..]);
        File.SetAttributes(stored, FileAttributes.Normal);
        byte[] whole = File.ReadAllBytes(stored);
        File.Delete(stored);
        MainWindow window = Open(folder);
        window.ShowToolWindow(ToolWindowIds.Git);
        Ui.Settle();
        string? said = window.GitLog.GetVisualDescendants().OfType<EmptyState>().FirstOrDefault(e => e.IsEffectivelyVisible)?.Text;
        Assert.True(said is not null && window.GitLog.Rows.Count == 0 && said.StartsWith(CouldNotRead, StringComparison.Ordinal), $"The log of a repository git could not read says \"{said}\"");
        BranchesPanel branches = window.GitLog.Branches!;
        Assert.True(branches.Unread is { } why && why.StartsWith(CouldNotRead, StringComparison.Ordinal), $"The branches beside the log, which git could not read either, say \"{branches.Unread}\"");

        // Read whole once, they stay as they were read when git can't read them again.
        File.WriteAllBytes(stored, whole);
        Ui.Await(branches.LoadAsync(), "the branches once the commit is back");
        Assert.True(branches.Unread is null && branches.Branches.Count == 2, $"Once git could read them, the panel has {branches.Branches.Count} branches and says \"{branches.Unread}\"");
        File.Delete(stored);
        Ui.Await(branches.LoadAsync(), "the branches with the commit gone again");
        Assert.True(branches.Unread is null && branches.Branches.Count == 2, $"The branches read before went as git could not read them again: {branches.Branches.Count} left, saying \"{branches.Unread}\"");
        window.Close();
    }

    /// <summary>What a list git could not read says before git's words.</summary>
    private static string CouldNotRead => ToolWindowWords.GitCouldNotRead(Words.Verbatim(string.Empty)).Shown.TrimEnd();

    /// <summary>A file of git's own overwritten with what is no ref.</summary>
    private static void Damage(string folder, string file) => File.WriteAllText(Path.Combine([folder, ".git", .. file.Split('/')]), "junk\n");

    /// <summary>A repository whose feature branch has Shop.txt otherwise than main, which is checked out.</summary>
    private static void Branched(string folder)
    {
        Directory.CreateDirectory(folder);
        string shop = Path.Combine(folder, "Shop.txt");
        File.WriteAllText(shop, First);
        TestGit.Init(folder);
        TestGit.Run(folder, "switch", "-q", "-c", "feature");
        File.WriteAllText(shop, Both);
        TestGit.Run(folder, "commit", "-q", "-a", "-m", "Both");
        TestGit.Run(folder, "switch", "-q", "main");
    }

    /// <summary>Get from Branch of Shop.txt refuses, the file as it was, neither changed nor in the Trash.</summary>
    private void KeptWhereItIs(string folder, string revision)
    {
        string trash = Path.Combine(root, "trash");
        Directory.CreateDirectory(trash);
        string shop = Path.Combine(folder, "Shop.txt");
        Trash.Folder = trash;
        try
        {
            MainWindow window = Open(folder);
            VcsOutcome taken = Ui.Landed(window.GetFromAsync(revision, revision, [(shop, shop, null)]), $"Get from {revision}");
            Assert.True(File.Exists(shop), $"The file went to the Trash, as git could not say what {revision} has of it: \"{taken.Message}\"");
            Assert.True(!taken.Succeeded && File.ReadAllText(shop) == First, $"Get from {revision}, which git could not read, came to \"{taken.Message}\"");
            window.Close();
        }
        finally
        {
            Trash.Folder = null;
        }
    }

    private static MainWindow Open(string folder, string? state = null)
    {
        MainWindow window = state is null ? new() { Width = 1200, Height = 800, StartsLanguageServer = false }
            : new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        if (state is not null)
        {
            window.KeepLayout();
        }
        window.OpenFolder(folder);
        window.Perform(AppActions.ShowCommit);
        Ui.Settle();
        return window;
    }
}
