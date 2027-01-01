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

    private static void Abort(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.AbortRebase), window.Status);
        Ui.Settle();
    }
}
