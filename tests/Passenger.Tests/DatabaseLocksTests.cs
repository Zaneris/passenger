using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

public sealed partial class DatabaseTests
{
    /// <summary>On macOS and Linux a lock is the process's, and dropped as it closes any handle on the file: no look the window takes at a folder's files, each in
    /// turn, may let another program write into the transaction a console has open.</summary>
    [AvaloniaTheory]
    [InlineData("discovery")]
    [InlineData("editor")]
    [InlineData("search")]
    [InlineData("copy")]
    [InlineData("attached")]
    public void A_consoles_open_transaction_is_kept_from_other_programs_whatever_reads_its_file(string look)
    {
        // A program of its own, as SQLite knows of another connection in this one.
        const string Writes = "import sqlite3, sys\ntry:\n    c = sqlite3.connect(sys.argv[1], timeout=0)\n    c.execute('INSERT INTO Goods VALUES (99)')\n    c.commit()\nexcept sqlite3.OperationalError:\n    sys.exit(3)";
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' locks belong to a handle");
        Assert.SkipWhen(Programs.OnPath("python3") is null, "No python3 on the PATH to write as another program");
        string folder = TestFolders.Create("database-locks"), file = Path.Combine(folder, "shop.db");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "Kept/readme.txt", "kept");
        Sql(folder, "CREATE TABLE Goods (Id INTEGER)");
        MainWindow window = Open(folder, TestFolders.Create("database-settings-"));
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
            SqlConsole sql = ConsoleOn(window, "shop.db");
            Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
            Run(window, "INSERT INTO Goods VALUES (1)");
            Assert.True(sql.InTransaction, sql.Said.English);
            Assert.Equal(3, Written());

            switch (look)
            {
                case "discovery":
                    using (SqliteConnection second = new($"Data Source={Path.Combine(folder, "second.db")};Pooling=False"))
                    {
                        second.Open();
                        using SqliteCommand makes = second.CreateCommand();
                        makes.CommandText = "CREATE TABLE T (Id INTEGER)";
                        makes.ExecuteNonQuery();
                    }
                    Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "second.db"), () => $"the folder looked at again: {string.Join(", ", window.Database.Sources.Select(s => s.Name))}");
                    break;
                case "attached":
                    file = Path.Combine(folder, "other.db");
                    using (SqliteConnection other = new($"Data Source={file};Pooling=False"))
                    {
                        other.Open();
                        using SqliteCommand makes = other.CreateCommand();
                        makes.CommandText = "CREATE TABLE Goods (Id INTEGER)";
                        makes.ExecuteNonQuery();
                    }
                    Run(window, $"ATTACH '{file}' AS other");
                    Run(window, "INSERT INTO other.Goods VALUES (1)");
                    Assert.True(sql.Results is [{ Error: null }], sql.Said.English);
                    Assert.Equal(3, Written());
                    _ = window.EditorArea.Open(file);
                    break;
                case "editor":
                    _ = window.EditorArea.Open(file);
                    break;
                case "search":
                    Ui.Search(window.ShowFindInFiles(replace: false)!, "Goods");
                    Ui.Press(window, "ESCAPE");
                    break;
                default:
                    window.ShowToolWindow(ToolWindowIds.Explorer);
                    Ui.Settle();
                    Ui.ClickRow(window, Row(file));
                    Ui.Run(window, EditorActions.Copy);
                    Ui.ClickRow(window, Row(Path.Combine(folder, "Kept")));
                    Ui.Run(window, EditorActions.Paste);
                    Ui.WaitFor(() => File.Exists(Path.Combine(folder, "Kept", "shop.db")), () => $"the copy: {window.Status}");
                    break;
            }
            Ui.Settle();
            Assert.True(Written() == 3, $"After the {look} another program wrote into the console's transaction");

            Assert.Null(window.EditorArea.Open(sql.Path));
            Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
            Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
            Assert.Equal(1, Count(folder, "Goods"));
            // And the file is anybody's again once the connection is closed.
            Assert.Null(window.EditorArea.Open(sql.Path));
            Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
            Ui.WaitFor(() => !HeldFiles.IsHeld(file), "the console's connection to be let go of");
            Assert.Equal(0, Written());
        }
        finally
        {
            window.Close();
        }

        int Written() => Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("python3", ["-I", "-c", Writes, file]))), "another program's write").ExitCode;

        ExplorerNode Row(string path) => window.ExplorerView.Tree.Rows.First(r => r.Path is { } at && PathNames.Same(at, path));
    }
}
