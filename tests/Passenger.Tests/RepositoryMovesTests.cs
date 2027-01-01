using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>A file moved in Passenger is moved in the index of the repository each side of the move lies in (#4084), where a folder holds
/// several: git's own status shows it, and the Commit window takes it as it opens.</summary>
public sealed class RepositoryMovesTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("repository-moves-"));

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void A_move_reaches_the_index_of_the_repository_each_side_lies_in()
    {
        Flow.StepApart<RepositoryMovesTests>("a file renamed in any repository of the folder is a rename there and is committed as one",
            t => t.A_file_renamed_in_any_repository_of_the_folder_is_a_rename_there_and_is_committed_as_one());
        Flow.StepApart<RepositoryMovesTests>("a file moved to another repository is gone in the first and new in the other and Undo leaves both as they were",
            t => t.A_file_moved_to_another_repository_is_gone_in_the_first_and_new_in_the_other_and_Undo_leaves_both_as_they_were());
        Flow.StepApart<RepositoryMovesTests>("a move in a submodule a worktree and a repository within the folders own is in their index",
            t => t.A_move_in_a_submodule_a_worktree_and_a_repository_within_the_folders_own_is_in_their_index());
    }

    private void A_file_renamed_in_any_repository_of_the_folder_is_a_rename_there_and_is_committed_as_one()
    {
        string one = Repository("one");
        string two = Repository("two");
        MainWindow window = Opened(2);
        window.Perform(AppActions.ShowCommit);
        foreach (string repository in new[] { one, two })
        {
            Assert.Null(Ui.Await(window.RenameAsync(Path.Combine(repository, "Order.cs"), "Purchase.cs"), "the rename"));
            Holds(window, repository, "R  Order.cs -> Purchase.cs");
        }

        VcsController git = window.Session.VcsFor(Path.Combine(two, "Purchase.cs"));
        window.CommitView.Bind(git);
        Ui.WaitFor(() => window.CommitView.Chosen.Any(c => c.Name == "Purchase.cs" && c.From is not null), () => $"the rename ticked, where [{Chosen(window)}] is");
        window.CommitView.Message = "Renamed";
        Assert.True(Ui.Await(window.CommitView.CommitAsync(push: false), "the commit"), $"The commit was refused: {window.Status}");
        Assert.Equal("Purchase.cs\n", TestGit.Run(two, "ls-tree", "-r", "--name-only", "HEAD"));
        window.Close();
    }

    private void A_file_moved_to_another_repository_is_gone_in_the_first_and_new_in_the_other_and_Undo_leaves_both_as_they_were()
    {
        string one = Repository("one");
        string two = Repository("two");
        File.WriteAllText(Path.Combine(one, "Draft.cs"), "class Draft\n{\n}\n");
        File.WriteAllText(Path.Combine(one, "Staged.cs"), "class Staged\n{\n}\n");
        TestGit.Run(one, "add", "Staged.cs");
        Directory.CreateDirectory(Path.Combine(two, "In"));
        MainWindow window = Opened(2);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.Perform(AppActions.ShowCommit);
        string order = Path.Combine(one, "Order.cs");
        window.OpenFile(order);
        Ui.Settle();

        string[] from = [order, Path.Combine(one, "Draft.cs"), Path.Combine(one, "Staged.cs")];
        IReadOnlyList<string> put = Ui.Await(window.PutAsync(from, Path.Combine(two, "In"), copy: false), "the files moved to the other repository");
        Assert.Equal(3, put.Count);
        Holds(window, one, " D Order.cs");
        // What the first never knew is as unknown to the second.
        Holds(window, two, "A  In/Order.cs", "A  In/Staged.cs", "?? In/Draft.cs");
        VcsController git = window.Session.VcsFor(Path.Combine(two, "In", "Order.cs"));
        window.CommitView.Bind(git);
        Ui.WaitFor(() => window.CommitView.Chosen.Count(c => c.Kind is ChangeKind.Added) == 2, () => $"the files that came ticked, where [{Chosen(window)}] is");
        // Edited since, a commit takes them as they are, nothing the person staged in them: no more than of a file renamed.
        File.AppendAllText(Path.Combine(two, "In", "Staged.cs"), "// more\n");
        Ui.WaitFor(() => git.Changes.Any(c => c is { Name: "Staged.cs", Staged: StagedState.Part }), "the edit in the status");
        Assert.DoesNotContain(git.Changes, c => git.GoesInAsStaged(c));
        File.WriteAllText(Path.Combine(two, "In", "Staged.cs"), "class Staged\n{\n}\n");

        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(order), () => $"Undo to bring the files back: {window.Status}");
        Holds(window, one, "A  Staged.cs", "?? Draft.cs");
        Holds(window, two);

        // An open file is the other repository's from then on: its blame is that one's.
        Ui.Await(window.PutAsync([order], Path.Combine(two, "In"), copy: false), "the file moved again");
        Ui.Await(window.Session.MovesIndexed, "the move in the indexes");
        TestGit.Run(two, "commit", "-q", "-a", "-m", "Came");
        window.OpenFile(Path.Combine(two, "In", "Order.cs"));
        window.EditorArea.CodeEditor.Focus();
        Ui.Await(window.ToggleAnnotationsAsync(window.EditorArea.Active!), "the annotations asked for");
        Ui.WaitFor(() => git.BlameOf(window.EditorArea.Active!) is { Count: > 0 }, () => $"the moved file blamed by the repository it is in now: {window.Status}");
        window.Close();
    }

    private void A_move_in_a_submodule_a_worktree_and_a_repository_within_the_folders_own_is_in_their_index()
    {
        string library = Repository("library", under: TestFolders.Create("moves-library-"));
        string[] there = ["Order.cs", "sub", "tree", "within"];
        File.WriteAllText(Path.Combine(folder, "Order.cs"), Text);
        File.WriteAllText(Path.Combine(folder, "Note.cs"), "class Note;\n");
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "tree/\nwithin/\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "-c", "protocol.file.allow=always", "submodule", "add", "-q", library.Replace('\\', '/'), there[1]);
        TestGit.Run(folder, "commit", "-q", "-m", "A submodule");
        TestGit.Run(folder, "worktree", "add", "-q", "-b", "other", Path.Combine(folder, there[2]));
        Repository(there[3]);
        MainWindow window = Opened(3);
        Ui.WaitFor(() => window.Session.Vcs.Submodules.Count == 1, "the submodule known");
        foreach (string place in there[1..])
        {
            string repository = Path.Combine(folder, place);
            Assert.Null(Ui.Await(window.RenameAsync(Path.Combine(repository, "Order.cs"), "Purchase.cs"), $"the rename in {place}"));
            Holds(window, repository, "R  Order.cs -> Purchase.cs");
        }

        // From the folder's own into its submodule, by the submodule's own index.
        IReadOnlyList<string> put = Ui.Await(window.PutAsync([Path.Combine(folder, "Note.cs")], Path.Combine(folder, there[1]), copy: false), "the file moved into the submodule");
        Assert.Single(put);
        Holds(window, Path.Combine(folder, there[1]), "R  Order.cs -> Purchase.cs", "A  Note.cs");
        window.Close();
        TestFolders.Delete(Path.GetDirectoryName(library)!);
    }

    private const string Text = "class Order\n{\n    int count;\n    int price;\n    int weight;\n}\n";

    private string Repository(string name, string? under = null)
    {
        string made = Path.Combine(under ?? folder, name);
        TestFolders.Write(made, "Order.cs", Text);
        TestGit.Init(made);
        return made;
    }

    private MainWindow Opened(int repositories)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.WaitFor(() => window.Session.Repositories.Count == repositories, () => $"{repositories} repositories found, where {window.Session.Repositories.Count} are");
        return window;
    }

    /// <summary>git's own status of a repository, once the moves made are in its index: these lines, in any order.</summary>
    private static void Holds(MainWindow window, string repository, params string[] lines)
    {
        Ui.Await(window.Session.MovesIndexed, "the moves in the indexes");
        string[] now = TestGit.Run(repository, "status", "--porcelain", "-uall").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(now.Order(StringComparer.Ordinal).SequenceEqual(lines.Order(StringComparer.Ordinal)),
            $"{Path.GetFileName(repository)}'s status is [{string.Join(" | ", now)}], not [{string.Join(" | ", lines)}] ({window.Status})");
    }

    private static string Chosen(MainWindow window) => string.Join(", ", window.CommitView.Chosen.Select(c => $"{c.Kind} {c.Name}"));
}
