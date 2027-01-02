using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Abort Rebase puts every tracked file back, so its question names each that holds a change of the person's (#4223), and none that only the
/// commit under way changed.</summary>
public sealed class RebaseAbortTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("rebase-abort-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Abort_Rebases_question_names_every_change_it_takes_away()
    {
        foreach ((string file, string text) in ((string, string)[])[("Order.cs", "class Order;\n"), ("Stock.cs", "class Stock;\n"), ("Prices.cs", "class Prices;\n"), ("Notes.txt", "one\n")])
        {
            TestFolders.Write(folder, file, text);
        }
        TestGit.Init(folder);
        TestGit.Run(folder, "switch", "-q", "-c", "feature");
        TestFolders.Write(folder, "Order.cs", "class Order { } // feature\n");
        TestFolders.Write(folder, "Stock.cs", "class Stock { }\n");
        TestGit.Run(folder, "commit", "-q", "-am", "Feature");
        TestGit.Run(folder, "switch", "-q", "main");
        TestFolders.Write(folder, "Order.cs", "class Order { } // main\n");
        TestGit.Run(folder, "commit", "-q", "-am", "Main");
        TestGit.Run(folder, "switch", "-q", "feature");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        string question = string.Empty;
        bool agrees = false;
        window.Confirm = (_, text, _) =>
        {
            question = text;
            return Task.FromResult(agrees);
        };
        Words aborts = VcsWords.AbortRebaseAsked(Path.GetFileName(folder));
        foreach ((string stop, string[] rebase, string[] staged, string[] named) in ((string, string[], string[], string[])[])
        [
            // Stock.cs is staged by the commit in conflict; Prices.cs is typed in an editor and not saved.
            ("a conflict", ["rebase", "main"], [], ["Notes.txt", "Prices.cs"]),
            ("an edit of the same commit", ["-c", "sequence.editor=sed -i.bak -e 's/^pick/edit/'", "rebase", "-i", "HEAD~1"], ["Stock.cs"], ["Notes.txt", "Prices.cs", "Stock.cs"]),
        ])
        {
            agrees = false;
            ChildResult stopped = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", rebase, folder), limit: TimeSpan.FromMinutes(1))), "the rebase to stop");
            Ui.WaitFor(() => window.Vcs.Merge.Operation is MergeOperation.Rebase, () => $"the rebase under way at {stop}: {stopped.Error}{stopped.Output}");
            Abort(window);
            Assert.True(question == aborts.Shown, $"At {stop}, with nothing changed beside it, the question says: {question}");

            TestFolders.Write(folder, "Notes.txt", "two\n");
            TestFolders.Write(folder, "New.txt", "kept\n");
            foreach (string file in staged)
            {
                TestFolders.Write(folder, file, "class Stock { int mine; }\n");
                TestGit.Run(folder, "add", file);
            }
            window.OpenFile(Path.Combine(folder, "Prices.cs"));
            Ui.Settle();
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("// mine ");
            Ui.WaitFor(() => window.Vcs.Changes.Any(c => c.Name == "Notes.txt") && staged.All(f => window.Vcs.Changes.Any(c => c.Name == f && c.Staged is StagedState.Whole)), "the changes listed");
            Abort(window);
            string expected = Clauses.Apart(VcsWords.AbortLosesEdits(aborts, FewNames.Of(named), nameof(MergeOperation.Rebase)), VcsWords.LocalHistoryKeeps).Shown;
            Assert.True(question == expected, $"At {stop} the question says:\n{question}\nwhere it takes:\n{expected}");

            agrees = true;
            Abort(window);
            Ui.WaitFor(() => window.Vcs.Merge.Operation is MergeOperation.None, () => $"the rebase aborted ({window.Status})");
            Assert.Equal(("one\n", "kept\n"), (File.ReadAllText(Path.Combine(folder, "Notes.txt")), File.ReadAllText(Path.Combine(folder, "New.txt"))));
            window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            Ui.Settle();
        }
        window.Close();
    }

    /// <summary>Skip Commit takes the same changes of the commit at hand, and asks as much (#4274); with none of the person's it goes on at once.</summary>
    [AvaloniaFact]
    public void Skip_Commit_asks_before_it_takes_solved_conflicts_and_edits_and_goes_on_at_once_with_none()
    {
        foreach ((string file, string text) in ((string, string)[])[("Order.cs", "class Order;\n"), ("Notes.txt", "one\n")])
        {
            TestFolders.Write(folder, file, text);
        }
        TestGit.Init(folder);
        TestGit.Run(folder, "switch", "-q", "-c", "feature");
        TestFolders.Write(folder, "Order.cs", "class Order { } // feature\n");
        TestGit.Run(folder, "commit", "-q", "-am", "Feature");
        string feature = TestGit.Run(folder, "rev-parse", "HEAD").Trim();
        TestGit.Run(folder, "switch", "-q", "main");
        const string Main = "class Order { } // main\n";
        TestFolders.Write(folder, "Order.cs", Main);
        TestGit.Run(folder, "commit", "-q", "-am", "Main");
        TestGit.Run(folder, "switch", "-q", "feature");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        List<string> asked = [];
        bool agrees = false;
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(agrees);
        };

        Stop();
        Skip();
        Ui.WaitFor(() => window.Vcs.Merge.Operation is MergeOperation.None, () => $"the commit skipped at once ({window.Status})");
        Assert.Empty(asked);
        TestGit.Run(folder, "reset", "-q", "--hard", feature);

        Stop();
        const string Solved = "class Order { } // both\n";
        TestFolders.Write(folder, "Order.cs", Solved);
        TestGit.Run(folder, "add", "Order.cs");
        TestFolders.Write(folder, "Notes.txt", "two\n");
        Ui.WaitFor(() => window.Vcs.SolvedConflicts.Count == 1 && window.Vcs.Changes.Any(c => c.Name == "Notes.txt"), "the solved conflict and the edit listed");
        Skip();
        Words commit = Words.Verbatim($"{window.Vcs.Merge.Commit} {window.Vcs.Merge.Subject}");
        Assert.Equal(Clauses.Apart(VcsWords.SkipLoses(named: "true", commit: commit, solved: 1, files: FewNames.Of(["Order.cs"]), edited: FewNames.Of(["Notes.txt"]), both: "true"),
            VcsWords.LocalHistoryKeeps).Shown, Assert.Single(asked));
        Assert.Equal((MergeOperation.Rebase, Solved, "two\n"), (window.Vcs.Merge.Operation, Read("Order.cs"), Read("Notes.txt")));

        agrees = true;
        Skip();
        Ui.WaitFor(() => window.Vcs.Merge.Operation is MergeOperation.None, () => $"the commit skipped once agreed to ({window.Status})");
        Assert.Equal((Main, "one\n"), (Read("Order.cs"), Read("Notes.txt")));
        window.Close();

        string Read(string file) => File.ReadAllText(Path.Combine(folder, file));

        void Skip()
        {
            Assert.True(window.Perform(AppActions.SkipRebase), window.Status);
            Ui.Settle();
        }

        void Stop()
        {
            Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["rebase", "main"], folder), limit: TimeSpan.FromMinutes(1))), "the rebase to stop");
            Ui.WaitFor(() => window.Vcs.Merge.Operation is MergeOperation.Rebase && window.Vcs.Conflicts.Count == 1, "the rebase's conflict listed");
        }
    }

    private static void Abort(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.AbortRebase), window.Status);
        Ui.Settle();
    }
}
