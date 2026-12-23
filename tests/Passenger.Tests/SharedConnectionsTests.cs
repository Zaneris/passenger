using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>DB Deck's connections kept in a folder's .passenger as a teammate changes them there, Passenger open on the
/// folder or closed: the file written anew as a pull writes it, its databases SQLite files of the folder.</summary>
public sealed class SharedConnectionsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("shared-connections-"));
    private readonly string settings = TestFolders.Create("shared-connections-state-");
    private readonly IDisposable persons;

    public SharedConnectionsTests()
    {
        persons = StateStore.TakeAsPersons(settings);
        foreach (string name in new[] { "orders", "archive" })
        {
            using SqliteConnection made = new($"Data Source={DatabaseFile(name)};Pooling=False");
            made.Open();
            using SqliteCommand command = made.CreateCommand();
            command.CommandText = $"CREATE TABLE Items (Id INTEGER PRIMARY KEY, Name TEXT); INSERT INTO Items VALUES (1, '{name}')";
            command.ExecuteNonQuery();
        }
        Write([Connection(1, "Orders", "orders"), Connection(2, "Stock", "archive")]);
    }

    public void Dispose()
    {
        persons.Dispose();
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    private string Shared => Path.Combine(folder, PassengerFolder.Name, ProjectState.DatabaseFile);

    private string DatabaseFile(string name) => Path.Combine(folder, name + ".db");

    private static Guid IdOf(int number) => new($"6f1c2d3e-0000-4000-8000-{number:D12}");

    private JsonObject Connection(int number, string name, string database, DatabaseMark mark = DatabaseMark.None) => new()
    {
        ["id"] = IdOf(number).ToString(), ["name"] = name, ["kind"] = nameof(DatabaseKind.Sqlite), ["connectionString"] = $"Data Source={DatabaseFile(database)}", ["mark"] = mark.ToString(),
    };

    /// <summary>Writes the shared file as another program does: whole, in its place at once.</summary>
    private void Write(JsonObject[] connections)
    {
        string next = TestFolders.Write(folder, "next.json", new JsonObject { ["version"] = 1, ["connections"] = new JsonArray([.. connections]) }.ToJsonString());
        Directory.CreateDirectory(Path.GetDirectoryName(Shared)!);
        File.Move(next, Shared, overwrite: true);
    }

    [AvaloniaFact]
    public void What_a_teammate_changes_in_the_shared_connections_is_taken_in_while_the_folder_is_open()
    {
        MainWindow window = Keeping();
        try
        {
            Flow.Step("a connection renamed, one gone and one come are taken in as the file has them", () =>
            {
                Write([Connection(3, "New", "archive"), Connection(1, "Sales", "orders")]);
                Ui.WaitFor(() => Names(window) is ["New", "Sales"], () => $"the file's connections: {string.Join(", ", Names(window))}");
                Assert.Equal(IdOf(1), Source(window, 1).Id);
                Write([Connection(1, "Orders", "orders"), Connection(2, "Stock", "archive")]);
                Ui.WaitFor(() => Names(window) is ["Orders", "Stock"], () => $"the file's connections: {string.Join(", ", Names(window))}");
            });

            Flow.Step("a file half written leaves the connections as they are and is said once, and one whole again is taken in", () =>
            {
                string whole = File.ReadAllText(Shared);
                File.WriteAllText(Shared, whole[..(whole.Length / 2)]);
                Ui.WaitFor(() => window.Status?.Contains(ProjectState.DatabaseFile, StringComparison.Ordinal) == true, () => $"the status bar to name the file that did not read: {window.Status}");
                Assert.Equal(["Orders", "Stock"], Names(window));
                Write([Connection(1, "Orders", "orders"), Connection(2, "Warehouse", "archive")]);
                Ui.WaitFor(() => Names(window) is ["Orders", "Warehouse"], () => $"the file's connections: {string.Join(", ", Names(window))}");
            });

            Flow.Step("a connection whose transaction is open stays as it is until that ends, and what the person changes meanwhile leaves the file its change", () =>
            {
                Choose(window, "Orders");
                Assert.True(window.Perform(AppActions.DatabaseConsole), $"The console did not open: {window.Status}");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console of Orders");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ConsoleCommit").SelectedIndex = 1;
                DatabaseTests.Run(window, "SELECT Name FROM Items");
                Assert.True(console.InTransaction, console.Said.English);
                Write([Connection(1, "Orders", "archive"), Connection(2, "Stock", "archive")]);
                Ui.WaitFor(() => Names(window) is ["Orders", "Stock"], "the other connection's change");
                Assert.Equal("orders.db", Source(window, 1).Database);

                Choose(window, "Stock");
                Assert.True(window.Perform(AppActions.DatabaseProduction), $"Production did not run: {window.Status}");
                Ui.WaitFor(() => File.ReadAllText(Shared).Contains(nameof(DatabaseMark.Production), StringComparison.Ordinal), "the person's own mark in the file");
                Assert.DoesNotContain("orders.db", File.ReadAllText(Shared), StringComparison.Ordinal);

                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => Source(window, 1).Database == "archive.db", () => $"the change taken once the transaction ended: {console.Said.English}");
                DatabaseTests.Run(window, "SELECT Name FROM Items");
                Assert.Equal("archive", Assert.Single(console.Results).Sets[0].Cell(0, 0));
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
            });

            Flow.Step("a table with changes not written stays on its connection until they are reverted", () =>
            {
                DatabaseTests.Open(window, "Stock");
                DatabaseTests.Open(window, "Tables");
                Choose(window, "Items");
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Table did not run: {window.Status}");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable?.Rows is { RowCount: 1 }, "the table's rows");
                DatabaseTableTab table = window.EditorArea.Active!.DatabaseTable!;
                DatabaseTests.Write(window, window.GetVisualDescendants().OfType<App.Tables.CellGrid>().Single(g => g.Name == "DatabaseTabResults"), (0, 1), "written");
                Assert.True(table.HoldsConnection);
                Write([Connection(1, "Orders", "archive"), Connection(2, "Stock", "orders", DatabaseMark.Production)]);
                Ui.Settle();
                Ui.WaitFor(() => window.Session.State!.Database.Value.Connections.Any(c => c.Id == IdOf(2) && c.ConnectionString.Contains("orders.db", StringComparison.Ordinal)), "the file read again");
                Assert.Equal("archive.db", Source(window, 2).Database);
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Ui.WaitFor(() => Source(window, 2).Database == "orders.db", "the change taken once the table held none");
                Assert.Equal(DatabaseWords.ConnectionChanged.English, table.Said.English);
                Assert.NotNull(table.WhyNotAddRow);
            });
        }
        finally
        {
            window.Close();
        }
    }

    private MainWindow Keeping()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => !window.Database.Busy && window.Database.Discovered, () => window.Database.Said.English);
        return window;
    }

    private static string[] Names(MainWindow window) => [.. window.Database.Sources.Where(s => s.Found is null).Select(s => s.Name)];

    private static DatabaseSource Source(MainWindow window, int number) => window.Database.Sources.Single(s => s.Id == IdOf(number));

    private static void Choose(MainWindow window, string title) => window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.First(r => r.Title == title));
}
