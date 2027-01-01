using System.Text.Json.Nodes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>SQL written in DB Deck's consoles outlasts a cleaned repository (#4004): a console its .passenger lost comes back from the
/// copy in the person's state folder, on the connection and in the database it ran on, and one deleted in Passenger or taken
/// away by Git stays away.</summary>
public sealed class DatabaseConsoleCopiesTests : IDisposable
{
    private const string Written = "SELECT 42 AS Answer;\n";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("console-copies-"));
    private readonly string settings = TestFolders.Create("console-copies-state-");
    private readonly IDisposable persons;

    public DatabaseConsoleCopiesTests()
    {
        persons = StateStore.TakeAsPersons(settings);
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);\n");
        TestFolders.Write(folder, "appsettings.json", """{"ConnectionStrings":{"Shop":"Data Source=shop.db"}}""");
        using (SqliteConnection made = new($"Data Source={Path.Combine(folder, "shop.db")};Pooling=False"))
        {
            made.Open();
        }
        TestGit.Init(folder);
    }

    public void Dispose()
    {
        persons.Dispose();
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    [AvaloniaFact]
    public void A_console_a_cleaned_repository_lost_comes_back_and_one_taken_away_on_purpose_does_not()
    {
        Flow.StepApart<DatabaseConsoleCopiesTests>("a console is back with its text, connection and database as the folder opens after a clean",
            t => t.A_console_is_back_with_its_text_connection_and_database_as_the_folder_opens_after_a_clean());
        Flow.StepApart<DatabaseConsoleCopiesTests>("a console cleaned away under the open folder is put back and said",
            t => t.A_console_cleaned_away_under_the_open_folder_is_put_back_and_said());
        Flow.StepApart<DatabaseConsoleCopiesTests>("a console deleted in Passenger takes its copy along and Undo brings back both",
            t => t.A_console_deleted_in_Passenger_takes_its_copy_along_and_Undo_brings_back_both());
        Flow.StepApart<DatabaseConsoleCopiesTests>("a console Git took away stays away and a stash keeps its own",
            t => t.A_console_Git_took_away_stays_away_and_a_stash_keeps_its_own());
        Flow.StepApart<DatabaseConsoleCopiesTests>("a console changed elsewhere is never written over by its older copy and a worktree has its own",
            t => t.A_console_changed_elsewhere_is_never_written_over_by_its_older_copy_and_a_worktree_has_its_own());
        Flow.StepApart<DatabaseConsoleCopiesTests>("a folder not trusted has nothing put back and the copies of one long gone are let go of",
            t => t.A_folder_not_trusted_has_nothing_put_back_and_the_copies_of_one_long_gone_are_let_go_of());
    }

    private void A_console_is_back_with_its_text_connection_and_database_as_the_folder_opens_after_a_clean()
    {
        MainWindow window = Opened(folder);
        string console = Made(window, folder);
        // Kept as the folder closes too, though its connection is found only once it is open again (#4009).
        Assert.Null(window.Database.SetDatabase(window.Database.ConsoleOf(console)!, "other"));
        Ui.Settle();
        window.Close();
        window = Opened(folder);
        Ui.WaitFor(() => window.Database.ConsoleOf(console) is { Connection: not null, Database: "other" }, () => $"the console in the database it was left in, where it is in {window.Database.ConsoleOf(console)?.Database}");
        window.Close();

        Clean(folder);
        Assert.False(File.Exists(console), "git clean -xdf left the console, so this shows nothing");
        window = Opened(folder);
        Ui.WaitFor(() => File.Exists(console), "the console put back as the folder opened");
        Assert.Equal(Written, File.ReadAllText(console));
        Ui.WaitFor(() => window.Database.ConsoleOf(console) is { Connection: { } id, Database: "other" } && window.Database.Find(id)?.Name == "Shop", "the console on the connection and in the database it ran on");
        Assert.True(File.Exists(Path.Combine(folder, PassengerFolder.Name, ".gitignore")), "The console was put back where nothing keeps it out of Git");
        window.Close();
    }

    private void A_console_cleaned_away_under_the_open_folder_is_put_back_and_said()
    {
        MainWindow window = Opened(folder);
        string console = Made(window, folder);
        window.EditorArea.Close(window.EditorArea.ActiveFile!);
        Clean(folder);
        Ui.WaitFor(() => window.Status == DatabaseWords.ConsolesCameBack(1, Words.Verbatim(Path.GetFileName(console))).Shown, () => $"the console said to be back, the status bar saying \"{window.Status}\"");
        Assert.Equal(Written, File.ReadAllText(console));
        window.Close();
    }

    private void A_console_deleted_in_Passenger_takes_its_copy_along_and_Undo_brings_back_both()
    {
        string trash = TestFolders.Create("console-copies-trash-");
        Trash.Folder = trash;
        MainWindow window = Opened(folder);
        try
        {
            window.Confirm = (_, _, _) => Task.FromResult(true);
            string console = Made(window, folder);
            Assert.True(Ui.Await(window.DeleteAsync(console, asked: true), "the console deleted"), $"The console was not deleted: {window.Status}");
            Ui.WaitFor(() => !File.Exists(CopyOf(folder, console)), "the copy gone with the console deleted in Passenger");
            Ui.Settle();
            Assert.False(File.Exists(console), "A console deleted in Passenger came back");
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(console) && File.Exists(CopyOf(folder, console)), () => $"Undo to bring back the console and its copy ({window.Status})");
            Assert.Equal(Written, File.ReadAllText(CopyOf(folder, console)));
        }
        finally
        {
            window.Close();
            Trash.Folder = null;
            TestFolders.Delete(trash);
        }
    }

    private void A_console_Git_took_away_stays_away_and_a_stash_keeps_its_own()
    {
        MainWindow window = Opened(folder);
        string console = Made(window, folder);
        window.Close();
        TestGit.Run(folder, "add", "-f", console);
        TestGit.Run(folder, "commit", "-q", "-m", "A console shared");
        TestGit.Run(folder, "rm", "-q", console);
        TestGit.Run(folder, "commit", "-q", "-m", "The console taken out");
        window = Opened(folder);
        Ui.WaitFor(() => !File.Exists(CopyOf(folder, console)), "the copy of a console Git took away let go of");
        Ui.Settle();
        Assert.False(File.Exists(console), "A console Git took away came back");

        // Where Git refuses the repository nobody knows who took one away: it is neither put back nor let go of.
        string copies = TestFolders.Create("console-copies-refused-");
        ConsoleCopiesState known = new() { Copies = { ["Shop.sql"] = new ConsoleCopy(DateTimeOffset.UtcNow, Tracked: true) } };
        ConsoleCopies.Look look = Ui.Await(Waiting.Apart(() => ConsoleCopies.LookAsync(Path.Combine(copies, "none"), copies, known, null, refused: true)), "a look Git refuses");
        Assert.True(look is { Lost.Count: 0, Gits.Count: 0 }, "A console gone where Git could not be asked was taken for lost, or for Git's");
        TestFolders.Delete(copies);

        string another = Made(window, folder);
        window.Close();
        TestGit.Run(folder, "stash", "push", "-q", "--all");
        Assert.False(File.Exists(another), "The stash left the console, so this shows nothing");
        window = Opened(folder);
        Ui.WaitFor(() => !File.Exists(CopyOf(folder, another)), "the copy of a console a stash holds let go of");
        Ui.Settle();
        Assert.False(File.Exists(another), "A console a stash holds came back, in the stash's way as it is popped");
        window.Close();
    }

    private void A_console_changed_elsewhere_is_never_written_over_by_its_older_copy_and_a_worktree_has_its_own()
    {
        MainWindow window = Opened(folder);
        string console = Made(window, folder);
        window.Close();
        File.WriteAllText(console, "SELECT 'newer';\n");
        window = Opened(folder);
        Ui.WaitFor(() => File.ReadAllText(CopyOf(folder, console)) == "SELECT 'newer';\n", "the copy made anew from the console changed elsewhere");
        Assert.Equal("SELECT 'newer';\n", File.ReadAllText(console));
        window.Close();

        string tree = Path.Combine(PathNames.Canonical(TestFolders.Create("console-copies-tree-")), "shop");
        TestGit.Run(folder, "worktree", "add", "-q", "-b", "other", tree);
        window = Opened(tree);
        string there = Made(window, tree);
        window.Close();
        Clean(folder);
        Clean(tree);
        foreach ((string open, string file, string text) in new[] { (folder, console, "SELECT 'newer';\n"), (tree, there, Written) })
        {
            window = Opened(open);
            Ui.WaitFor(() => File.Exists(file), () => $"{file} put back");
            Assert.Equal(text, File.ReadAllText(file));
            window.Close();
        }
    }

    private void A_folder_not_trusted_has_nothing_put_back_and_the_copies_of_one_long_gone_are_let_go_of()
    {
        MainWindow window = Opened(folder);
        string console = Made(window, folder);
        window.Close();
        Clean(folder);
        using (WorkspaceTrust.Ask(folder))
        {
            window = Opened(folder, finds: false);
            window.Close();
            Assert.False(File.Exists(console), "A console was put back into a folder nobody trusts");
        }

        string gone = Path.Combine(settings, "workspaces", "gone-123");
        TestFolders.Write(gone, ProjectState.ConsoleCopiesFile, new JsonObject { ["version"] = 1, ["top"] = Path.Combine(folder, "never"), ["copies"] = new JsonObject() }.ToJsonString());
        TestFolders.Write(gone, $"{ConsoleCopies.Folder}/Shop.sql", Written);
        ConsoleCopies.SweepGone(settings, DateTime.UtcNow.AddDays(89));
        Assert.True(Directory.Exists(Path.Combine(gone, ConsoleCopies.Folder)), "The copies of a repository gone for less than 90 days were let go of");
        ConsoleCopies.SweepGone(settings, DateTime.UtcNow.AddDays(91));
        Assert.False(Directory.Exists(Path.Combine(gone, ConsoleCopies.Folder)) || File.Exists(Path.Combine(gone, ProjectState.ConsoleCopiesFile)), "The copies of a repository long gone stay");
        Assert.True(File.Exists(CopyOf(folder, console)), "The copies of a repository still there went with those of one long gone");
    }

    /// <summary>A window on a folder, seen, as a person's is, its connections found.</summary>
    private MainWindow Opened(string open, bool finds = true)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(open);
        Ui.Settle();
        window.ShowToolWindow(ToolWindowIds.Database);
        if (finds)
        {
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Count > 0, () => $"the folder's connection found ({window.Database.Said.English})");
        }
        return window;
    }

    /// <summary>Shop's console with a statement typed and saved, and its copy made.</summary>
    private string Made(MainWindow window, string open)
    {
        window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.First(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Name == "Shop"));
        Assert.True(window.Perform(AppActions.DatabaseConsole), $"Open Query Console did not run: {window.Status}");
        Ui.WaitFor(() => window.EditorArea.ActiveFile is { } shown && window.Database.IsOwnConsole(shown.Path), "the console open");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
        window.KeyTextInput("SELECT 42 AS Answer;");
        Ui.Press(window, "ENTER");
        window.Perform(AppActions.Save);
        string console = window.EditorArea.ActiveFile!.Path;
        Ui.WaitFor(() => File.Exists(CopyOf(open, console)) && File.ReadAllText(CopyOf(open, console)) == Written, () => $"the console's copy made, the console holding \"{File.ReadAllText(console)}\"");
        return console;
    }

    private string CopyOf(string open, string console) => Path.Combine(ProjectState.FolderOf(settings, open), ConsoleCopies.Folder, Path.GetFileName(console));

    /// <summary>A clean build's usual way: every file Git ignores or doesn't know deleted, the database aside, which no .passenger holds.</summary>
    private static void Clean(string repository) => TestGit.Run(repository, "clean", "-xdfq", "-e", "shop.db");
}
