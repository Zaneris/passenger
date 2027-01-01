using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Uncommitted changes an update set aside that conflict as they are put back are the person's own on every side that names them, and are said
/// to be kept in a stash (#4222), merged or rebased.</summary>
public sealed class PutBackConflictsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("put-back-"));
    private readonly string beside = PathNames.Canonical(TestFolders.Create("put-back-beside-"));

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(beside);
    }

    [AvaloniaFact]
    public void Changes_put_back_with_conflicts_are_named_as_the_persons_own_and_kept_by_Accept_Yours()
    {
        const string Mine = "class Order { } // mine\n", Theirs = "class Order { } // upstream\n";
        TestFolders.Write(folder, "Order.cs", "class Order;\n");
        TestFolders.Write(folder, "Notes.txt", "one\n");
        TestGit.Init(folder);
        string origin = Path.Combine(beside, "origin.git"), other = Path.Combine(beside, "other");
        TestGit.Run(folder, "clone", "-q", "--bare", folder, origin);
        TestGit.Run(folder, "remote", "add", "origin", origin);
        TestGit.Run(folder, "fetch", "-q");
        TestGit.Run(folder, "branch", "-q", "-u", "origin/main");
        TestGit.Run(folder, "clone", "-q", origin, other);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.WaitFor(() => window.Vcs.Branch == "main", "the repository read");
        foreach (bool rebases in (bool[])[false, true])
        {
            string upstream = Theirs + (rebases ? "// again\n" : string.Empty);
            TestFolders.Write(other, "Order.cs", upstream);
            TestGit.Run(other, "-c", "user.name=Other", "-c", "user.email=other@passenger.invalid", "commit", "-q", "-am", "Upstream");
            TestGit.Run(other, "push", "-q");
            if (rebases)
            {
                // A commit of one's own, for the rebase to put on top.
                TestFolders.Write(folder, "Notes.txt", "two\n");
                TestGit.Run(folder, "commit", "-q", "-am", "Notes");
                TestGit.Run(folder, "config", "pull.rebase", "true");
            }
            TestFolders.Write(folder, "Order.cs", Mine);
            Ui.WaitFor(() => window.Vcs.Changes.Any(c => c.Name == "Order.cs"), "the change listed");

            VcsOutcome updated = Ui.Await(window.Vcs.UpdateAsync(), "the update");
            Assert.True(!updated.Succeeded && window.Vcs.Merge.Operation is MergeOperation.None, $"The update finished, and is said to be under way: {updated.Said}");
            string stash = TestGit.Run(folder, "stash", "list").Split(':')[0];
            Assert.EndsWith(VcsWords.PutBackConflicts(done: Words.Verbatim("|"), files: Words.Verbatim("Order.cs"), stash: Words.Verbatim(stash)).English.Split('|')[1], updated.Said.English, StringComparison.Ordinal);
            ConflictSides sides = window.Vcs.Sides;
            Assert.Equal((GitWords.SideUncommitted, GitWords.SideBranchNow(Words.Verbatim("main"))), (sides.LeftTitle, sides.RightTitle));
            MergeTexts texts = Ui.Await(window.Vcs.MergeTextsAsync(Path.Combine(folder, "Order.cs")), "the merge window's texts")!;
            Assert.Equal((Mine, upstream), (texts.Left, texts.Right));

            window.ConflictsWindow?.Close();
            Ui.Settle();
            GitConflict[] conflicts = [.. window.Vcs.Conflicts];
            Assert.True(Ui.Await(window.Vcs.AcceptAsync(conflicts, yours: true), "Accept Yours").Succeeded, window.Status);
            Assert.Equal(Mine, File.ReadAllText(Path.Combine(folder, "Order.cs")));
            TestGit.Run(folder, "stash", "drop", "-q");
            TestGit.Run(folder, "reset", "-q", "--hard");
            Ui.WaitFor(() => window.Vcs.Changes.Count == 0, "the folder as its branch has it");
        }

        // Conflicts of a stash applied elsewhere are no one's own, though a stash git made so is kept still.
        TestFolders.Write(folder, "Order.cs", Mine);
        TestGit.Run(folder, "stash", "store", "-q", "-m", "autostash", TestGit.Run(folder, "stash", "create").Trim());
        TestFolders.Write(folder, "Order.cs", "class Order { } // another\n");
        TestGit.Run(folder, "stash", "push", "-q", "-m", "Another");
        TestFolders.Write(folder, "Order.cs", "class Order { } // committed\n");
        TestGit.Run(folder, "commit", "-q", "-am", "Committed");
        Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["stash", "apply"], folder), limit: TimeSpan.FromMinutes(1))), "the other stash applied");
        Ui.WaitFor(() => window.Vcs.Conflicts.Count == 1, "its conflict listed");
        Assert.Equal(GitWords.SideYourVersion, window.Vcs.Sides.LeftTitle);
        window.Close();
    }
}
