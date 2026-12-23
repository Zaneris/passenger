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

        File.Move(stored + "-aside", stored);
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
