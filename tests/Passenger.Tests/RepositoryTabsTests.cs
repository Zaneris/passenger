using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What the Commit window is asked on a repository's tab is done in that repository, never in the folder's own (#4221): both are in a
/// conflicted merge, and hold changes alike, so a command that went to the wrong one shows in it.</summary>
public sealed class RepositoryTabsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("repository-tabs-"));

    private string Inner => Path.Combine(folder, "inner");

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void What_is_asked_on_a_repositorys_tab_is_done_in_that_repository()
    {
        foreach (string repository in (string[])[folder, Inner])
        {
            TestFolders.Write(repository, "Order.cs", "class Order;\n");
            TestFolders.Write(repository, "Notes.txt", "one\n");
            if (repository == folder)
            {
                TestFolders.Write(repository, ".gitignore", "inner/\n");
            }
            TestGit.Init(repository);
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        Ui.WaitFor(() => window.Session.Repositories.Count == 2, () => $"two repositories found, where {window.Session.Repositories.Count} are");
        VcsController inner = window.Session.VcsFor(Path.Combine(Inner, "Order.cs"));
        Assert.NotSame(window.Vcs, inner);
        window.Perform(AppActions.ShowCommit);
        CommitView view = window.CommitView;
        view.Bind(inner);
        Ui.Settle();

        Flow.Step("a file's signposts name its authors there, and a press says the commit, no log of the folder's own shown for it", () =>
        {
            window.OpenFile(Path.Combine(Inner, "Order.cs"));
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            int Authors() => editor.RowsAbove.Count == 0 ? -1 : editor.RowsAbove[0].Words.ToList().FindIndex(w => w.Text.Contains("Passenger Tests", StringComparison.Ordinal));
            Ui.WaitFor(() => Authors() >= 0, () => $"the authors above inner's Order, not [{string.Join(", ", editor.RowsAbove.SelectMany(r => r.Words).Select(w => w.Text))}]");
            Ui.Click(editor, editor.RowAbovePoint(0, 0, Authors()));
            string commit = inner.BlameOf(window.EditorArea.Active!)![0].Short;
            Ui.WaitFor(() => window.Status?.StartsWith(commit, StringComparison.Ordinal) == true, () => $"the commit {commit} said, where the status bar says {window.Status}");
            window.EditorArea.CloseAll();
            view.Bind(inner);
            Ui.Settle();
        });
        Flow.Step("a file is staged there, as one command of Undo", () =>
        {
            Change("Notes.txt", "two\n");
            Ui.WaitFor(() => inner.Changes.Count == 1, "inner's change listed");
            FileChange[] notes = [.. inner.Changes];
            Ui.Await(window.IndexChangedAsync(ActionTitles.Stage, [notes[0].Path], () => inner.StageAsync(notes, stage: true)), "the file staged");
            Assert.Equal(("M  Notes.txt", " M Notes.txt"), (Status(Inner), Status(folder)));
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Status(Inner) == " M Notes.txt", () => $"the staging taken back ({window.Status}): {Status(Inner)}");
        });
        Flow.Step("its changes are stashed, the stash's file shown, and the stash dropped and brought back", () =>
        {
            Ui.OpenTab(view.StashesTab);
            Click(view.Stashes, AppActions.Stash);
            Ui.WaitFor(() => window.Popup is NamePopup, "Stash Changes' name");
            NamePopup named = (NamePopup)window.Popup!;
            named.Text = "Two";
            Ui.Await(named.SubmitAsync(), "the changes stashed");
            Assert.Equal((string.Empty, " M Notes.txt"), (Status(Inner), Status(folder)));
            Assert.Equal((1, 0), (Stashes(Inner), Stashes(folder)));
            Ui.Landed(() => view.Stashes.Stashes.Count == 1, "the stash listed");
            Ui.Await(view.Stashes.ChooseAsync(0, "Notes.txt"), "the stash's file chosen");
            view.Stashes.FocusRows();
            Ui.Press(window, "ENTER");
            IDiffHost diff = OpenDiffs.Landed(window, "the stashed file's diff");
            Assert.Equal(("one\n", "two\n"), (OpenDiffs.ViewOf(diff).Left.Document.Snapshot.ToString(), OpenDiffs.ViewOf(diff).Right.Document.Snapshot.ToString()));
            diff.Close();
            Ui.Await(view.DropStash!(view.Stashes.Stashes[0]), "the stash dropped");
            Assert.Equal(0, Stashes(Inner));
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Stashes(Inner) == 1, () => $"the stash brought back ({window.Status})");
            view.ShowStashes(false);
            Ui.Settle();
        });
        Flow.Step("a merge's conflicts are listed there, its file's banner says it is in conflict, and its abort leaves the folder's own merge as it stood", () =>
        {
            foreach (string repository in (string[])[folder, Inner])
            {
                TestGit.Run(repository, "checkout", "-q", "--", ".");
                TestGit.Run(repository, "switch", "-q", "-c", "side");
                TestFolders.Write(repository, "Order.cs", "class Order { } // side\n");
                TestGit.Run(repository, "commit", "-q", "-am", "Side");
                TestGit.Run(repository, "switch", "-q", "main");
                TestFolders.Write(repository, "Order.cs", "class Order { } // main\n");
                TestGit.Run(repository, "commit", "-q", "-am", "Main");
                Conflicting(repository);
            }
            Ui.WaitFor(() => inner.Merge.Operation is MergeOperation.Merge && window.Vcs.Merge.Operation is MergeOperation.Merge, "both merges under way");
            // What was solved in the folder's own is what the wrong abort would lose.
            string solved = "class Order { } // both\n";
            TestFolders.Write(folder, "Order.cs", solved);
            TestGit.Run(folder, "add", "Order.cs");
            Ui.WaitFor(() => window.Vcs.Conflicts.Count == 0 && inner.Conflicts.Count == 1, "the folder's own conflict solved, inner's not");
            window.OpenFile(Path.Combine(Inner, "Order.cs"));
            Ui.Settle();
            Assert.True(window.EditorArea.Active!.InConflict, "A file in conflict in another repository says nothing of it");

            Ui.ClickButton(view, ToolWindowWords.Resolve.Shown);
            Ui.WaitFor(() => window.ConflictsWindow is { IsVisible: true }, () => $"the Conflicts dialog of inner's ({window.Status})");
            Assert.Equal(Path.Combine(Inner, "Order.cs"), Assert.Single(window.ConflictsWindow!.Rows).Conflict.Path);
            window.ConflictsWindow.Close();
            Ui.Settle();

            asked.Clear();
            Ui.ClickButton(view, ActionTitles.AbortMerge.Shown);
            Ui.WaitFor(() => inner.Merge.Operation is MergeOperation.None, () => $"inner's merge aborted ({window.Status})");
            Assert.Contains(VcsWords.AbortIsIn("inner").Shown, Assert.Single(asked), StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(folder, ".git", "MERGE_HEAD")) && File.ReadAllText(Path.Combine(folder, "Order.cs")) == solved,
                "Abort Merge on inner's tab threw away the folder's own merge, and what was solved in it");
        });
        window.Close();

        void Change(string file, string text)
        {
            TestFolders.Write(Inner, file, text);
            TestFolders.Write(folder, file, text);
        }
    }

    private static void Click(Avalonia.Visual within, string action) =>
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(within).OfType<Avalonia.Controls.Button>().First(b => b.Name == action && b.IsEffectivelyVisible));

    /// <summary>The branch side merged, which stops for its conflict.</summary>
    private static void Conflicting(string repository)
    {
        ChildResult result = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["merge", "side"], repository), limit: TimeSpan.FromMinutes(1))), "git merge side");
        Assert.True(!result.Succeeded && File.Exists(Path.Combine(repository, ".git", "MERGE_HEAD")), $"The merge was to stop for a conflict: {result.Error}{result.Output}");
    }

    private static string Status(string repository) => TestGit.Run(repository, "status", "--porcelain", "--untracked-files=no").TrimEnd('\n');

    private static int Stashes(string repository) => TestGit.Run(repository, "stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
}
