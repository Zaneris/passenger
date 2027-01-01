using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.Core;
using Passenger.Editor;
using Passenger.TestTables;

namespace Passenger.Tests;

public sealed partial class DatabaseTests
{
    /// <summary>A console is its file's wherever that goes (#4285): one that lost its manual commit as it was renamed would commit at once what the person means to
    /// roll back, and its open transaction would have no tab to end it.</summary>
    [AvaloniaFact]
    public void A_console_keeps_its_connection_manual_commit_and_open_transaction_as_its_file_moves()
    {
        string folder = PathNames.Canonical(TestFolders.Create("database-moves-")), settings = TestFolders.Create("database-moves-settings-");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", """{"ConnectionStrings":{"Shop":"Data Source=shop.db"}}""");
        TestFolders.Write(folder, "queries/tidy.sql", string.Empty);
        string tidy = At("queries/tidy.sql"), swept = At("queries/swept.sql");
        Sql(folder, "CREATE TABLE Goods (Id INTEGER); INSERT INTO Goods VALUES (1), (2)");
        MainWindow window = Open(folder, settings);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
            Guid shop = window.Database.Sources.Single(s => s.Name == "Shop").Id;
            SqlConsole sql = window.Database.Bind(tidy, window.Database.Find(shop)!)!;
            Assert.Null(window.Database.SetDatabase(sql, "other"));
            window.Database.KeepParameters(sql, new Dictionary<string, string> { ["@id"] = "2" });
            window.OpenFile(tidy);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == sql, "the file's console under it");
            Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
            Run(window, "DELETE FROM Goods");
            Assert.True(sql.InTransaction, sql.Said.English);

            Flow.Step("a file renamed takes its console along, its transaction open", () =>
            {
                Assert.Null(Ui.Await(window.RenameAsync(tidy, "swept.sql"), "the file's rename"));
                Is(swept, tidy);
            });
            Flow.Step("Undo of the rename does too", () =>
            {
                window.ExplorerView.Reveal(swept);
                Ui.Settle();
                Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path is { } at && PathNames.Same(at, swept)));
                window.Confirm = (_, _, _) => Task.FromResult(true);
                Ui.Run(window, EditorActions.Undo);
                Ui.WaitFor(() => File.Exists(tidy), () => $"the rename undone ({window.Status})");
                window.Confirm = null!;
                Is(tidy, swept);
            });
            Flow.Step("its folder renamed does too, and the next statement joins the transaction, which its tab rolls back", () =>
            {
                Assert.Null(Ui.Await(window.RenameAsync(At("queries"), "sweeps"), "the folder's rename"));
                tidy = At("sweeps/tidy.sql");
                swept = At("sweeps/swept.sql");
                Is(tidy, At("queries/tidy.sql"));
                window.EditorArea.CodeEditor.Focus();
                Run(window, "DELETE FROM Goods WHERE Id = 2");
                Assert.True(sql.InTransaction, sql.Said.English);
                Assert.Equal(2, Count(folder, "Goods"));
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Assert.Equal(2, Count(folder, "Goods"));
            });
            Flow.Step("one renamed to a file that is no console's is asked of its transaction as its tab closes", () =>
            {
                Run(window, "DELETE FROM Goods");
                Assert.Null(Ui.Await(window.RenameAsync(tidy, "tidy.txt"), "the rename to a text"));
                Ui.Settle();
                Assert.True(sql.InTransaction, sql.Said.English);
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(At("sweeps/tidy.txt"))!), "The file closed with its transaction open");
                Ui.ClickButton(Question(window), ActionTitles.DatabaseRollback.Shown);
                Ui.WaitFor(() => window.EditorArea.Find(At("sweeps/tidy.txt")) is null, "the file closed once rolled back");
                Assert.False(sql.InTransaction);
                Assert.Equal(2, Count(folder, "Goods"));
            });
            Flow.Step("one whose file is closed keeps its manual commit as it is renamed, for the folder's next opening too", () =>
            {
                Assert.Null(Ui.Await(window.RenameAsync(At("sweeps/tidy.txt"), "swept.sql"), "the closed file's rename"));
                Ui.Settle();
                Assert.Same(sql, window.Database.ConsoleOf(swept));
                window.Close();
                window = Open(folder, settings);
                Ui.WaitFor(() => window.Database.ConsoleOf(swept) is { Manual: true }, "the renamed console in manual commit as the folder opens again");
                Assert.Null(window.Database.ConsoleOf(tidy));
                Assert.Equal("2", window.Database.ParametersOf(window.Database.ConsoleOf(swept)!)["@id"]);
            });

            void Is(string path, string was)
            {
                Ui.Settle();
                Assert.Same(sql, window.Database.ConsoleOf(path));
                Assert.Null(window.Database.ConsoleOf(was));
                Assert.Same(sql, window.EditorArea.ActiveGroup.Console?.Console);
                Assert.Equal((path, shop, "other", true, true), (sql.Path, sql.Connection, sql.Database, sql.Manual, sql.InTransaction));
                Assert.Equal("2", window.Database.ParametersOf(sql)["@id"]);
            }
        }
        finally
        {
            window.Close();
        }

        string At(string file) => Path.Combine(folder, file.Replace('/', Path.DirectorySeparatorChar));
    }
}
