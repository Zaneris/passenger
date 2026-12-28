using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Which connection of DB Deck is meant where several have one name: two projects of one name, each naming a
/// connection of one name to a file of one name, told apart wherever one is named, and each console, mark, setting and
/// agent's question its own through a refresh and a restart, so nothing runs on another database than the one named.</summary>
public sealed class DatabaseConnectionsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("connections-"));
    private readonly string settings = TestFolders.Create("connections-state-");
    private readonly IDisposable persons;

    public DatabaseConnectionsTests()
    {
        persons = StateStore.TakeAsPersons(settings);
        foreach (string side in Sides)
        {
            TestFolders.Write(folder, $"{side}/Data/Data.csproj", TestProjects.Library());
            TestFolders.Write(folder, $"{side}/Data/One.cs", "class One;\n");
            WriteSettings(side, "stock.db");
            foreach (string file in new[] { "stock", "later", "anew" })
            {
                Execute(FileOf(side, file), $"CREATE TABLE Items (Name TEXT); INSERT INTO Items VALUES ('{side} {file}')");
            }
        }
        // Made by hand: two of one name in other letters, one its tunnel leads elsewhere, two instances of one server, and one SQL doesn't run on.
        JsonObject live = Made("Live", DatabaseKind.Postgres, "Host=localhost;Database=orders;Username=app");
        live["tunnel"] = new JsonObject { ["host"] = "live.example.com", ["port"] = 22, ["user"] = "app" };
        TestFolders.Write(folder, $"{PassengerFolder.Name}/{ProjectState.DatabaseFile}", new JsonObject
        {
            ["version"] = 1,
            ["connections"] = new JsonArray(Made("Ledger", DatabaseKind.Sqlite, $"Data Source={FileOf(North, "later")}"), Made("LEDGER", DatabaseKind.Sqlite, $"Data Source={FileOf(South, "later")}"), live,
                Made("OLD", DatabaseKind.SqlServer, @"Data Source=localhost\OLD;Initial Catalog=shop"), Made("NEW", DatabaseKind.SqlServer, @"Data Source=localhost\NEW;Initial Catalog=shop"),
                Made("Cache", DatabaseKind.Redis, "Configuration=127.0.0.1:9")),
        }.ToJsonString());
    }

    private static JsonObject Made(string name, DatabaseKind kind, string connection) =>
        new() { ["id"] = Guid.NewGuid().ToString(), ["name"] = name, ["kind"] = kind.ToString(), ["connectionString"] = connection };

    public void Dispose()
    {
        persons.Dispose();
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    private const string North = "north";
    private const string South = "south";
    private static readonly string[] Sides = [North, South];

    [AvaloniaFact]
    public void A_connection_is_the_one_named_wherever_several_have_its_name()
    {
        MainWindow window = Opened();
        try
        {
            Flow.Step("two connections of one name found in projects of one name read apart, with their engine, in the console's list and closed box, its tab, "
                + "the question of a run and Compare Schemas, each telling its project's folder", () =>
            {
                Assert.All(Sides, side => Assert.Contains(side, Of(window, side).Named.Shown, StringComparison.Ordinal));
                Assert.Equal(window.Database.Sources.Count, window.Database.Sources.Select(s => s.Named.Shown).Distinct().Count());
                foreach (string side in Sides)
                {
                    SqlConsole console = ConsoleOf(window, side);
                    ComboBox chosen = Tab<ComboBox>(window, "ConsoleConnection");
                    Assert.Equal(Of(window, side).Choice.Shown, Assert.Single(Texts(chosen)));
                    Assert.True(ToolTip.GetTip(chosen) is string tip && tip.StartsWith(Of(window, side).Choice.Shown, StringComparison.Ordinal), $"The closed box's tip doesn't begin with its whole choice: {ToolTip.GetTip(chosen)}");
                    Assert.Contains(side, window.EditorArea.ListedTitle(window.EditorArea.Active!), StringComparison.Ordinal);
                    Assert.Equal(console.Path, window.EditorArea.Active!.Path);
                }
                Tab<TextBox>(window, "DatabaseSearch").Text = $"stock {South}";
                Ui.Settle();
                Assert.Equal([Of(window, South).Id], window.DatabaseExplorer.Rows.Select(r => r.Source.Id).Distinct());
                Tab<TextBox>(window, "DatabaseSearch").Text = string.Empty;
                Ui.Settle();
                TestFolders.Write(folder, "pick.sql", "SELECT Name FROM Items;\n");
                Assert.Null(window.EditorArea.Open(Path.Combine(folder, "pick.sql")));
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                ChoiceDialog which = Shown<ChoiceDialog>(window);
                Assert.Equal(window.Database.Sources.Where(s => s.Kind != DatabaseKind.Redis).Select(s => s.Choice.Shown), which.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).SkipLast(1));
                Ui.ClickButton(which, Of(window, South).Choice.Shown);
                SqlConsole picked = window.Database.ConsoleOf(Path.Combine(folder, "pick.sql"))!;
                Ui.WaitFor(() => !picked.Running && picked.Results.Count == 1, () => picked.Said.English);
                Assert.Equal("south stock", picked.Results[0].Sets[0].Cell(0, 0));
                window.EditorArea.Close(window.EditorArea.Active!);
                window.DatabaseExplorer.Choose(Row(window, North));
                Assert.True(window.Perform(AppActions.DatabaseCompare), $"Compare Schemas did not run: {window.Status}");
                SchemaCompareDialog compare = Shown<SchemaCompareDialog>(window);
                Assert.Equal(window.Database.Sources.Where(s => s.Kind == DatabaseKind.Sqlite).Select(s => s.Choice.Shown),
                    compare.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "CompareTarget").Items.Select(i => (i as ComboBoxItem)?.Content as string));
                compare.Close();
            });

            Flow.Step("a connection's menu connects and refreshes, and a console's list holds those its language runs on alone, the folder's own files by the name the tree has", () =>
            {
                window.DatabaseExplorer.Choose(Row(window, North));
                Assert.True(DatabaseTests.RowMenuItem(window, ActionTitles.DatabaseConnect.Shown).Enabled);
                Assert.True(DatabaseTests.RowMenuItem(window, ActionTitles.DatabaseRefresh.Shown).Enabled);
                TestFolders.Write(folder, "sold.csv", "item,sold\nnut,3\n");
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.IsFolderFiles), "the folder's own files among the connections");
                ConsoleOf(window, North);
                DatabaseSource[] offered = [.. Tab<ComboBox>(window, "ConsoleConnection").Items.OfType<DatabaseSource>()];
                Assert.DoesNotContain(offered, s => s.Kind == DatabaseKind.Redis);
                Assert.StartsWith(DatabaseWords.FolderFiles.Shown, offered.Single(s => s.IsFolderFiles).Choice.Shown, StringComparison.Ordinal);
                File.Delete(Path.Combine(folder, "sold.csv"));
            });

            Flow.Step("a mark and a tunnel given one connection stay its own through a refresh, both marked too", () =>
            {
                window.Database.SetMark(Of(window, South), DatabaseMark.Production);
                Refresh(window);
                Assert.Equal((DatabaseMark.None, DatabaseMark.Production), (Of(window, North).Mark, Of(window, South).Mark));
                window.Database.SetMark(Of(window, North), DatabaseMark.ReadOnly);
                Refresh(window);
                Assert.Equal((DatabaseMark.ReadOnly, DatabaseMark.Production), (Of(window, North).Mark, Of(window, South).Mark));
                window.Database.SetMark(Of(window, North), DatabaseMark.None);
                window.Database.SetMark(Of(window, South), DatabaseMark.None);
                Refresh(window);
                Assert.All(Sides, side => Assert.Equal(DatabaseMark.None, Of(window, side).Mark));
                window.Database.Replace(Of(window, South), Of(window, South) with { Name = "Southern" });
                Refresh(window);
                Assert.Equal(("Stock", "Southern"), (Of(window, North).Name, Of(window, South).Name));
                window.Database.Replace(Of(window, South), Of(window, South) with { Name = "Stock" });
            });

            Flow.Step("an agent naming a connection several have is refused with each of them told apart, one named so reads its own, and a name in other letters is no guess", () =>
            {
                string refused = Asked(window, "Stock");
                Assert.All(Sides, side => Assert.Contains(Of(window, side).Named.English, refused, StringComparison.Ordinal));
                Assert.All(Sides, side => Assert.Contains($"{side} stock", Asked(window, Of(window, side).Named.English), StringComparison.Ordinal));
                Assert.DoesNotContain(" later", Asked(window, "ledger"), StringComparison.Ordinal);
                Assert.Contains("north later", Asked(window, "Ledger"), StringComparison.Ordinal);
                Assert.Contains("south later", Asked(window, "LEDGER"), StringComparison.Ordinal);
            });

            Flow.Step("one asked for by where it goes is never one a tunnel takes elsewhere, nor another instance of its server", () =>
            {
                DatabaseSource live = window.Database.Sources.Single(s => s.Name == "Live");
                Assert.Null(window.Database.Reaching(DatabaseKind.Postgres, "tcp://localhost:5432", "orders", null));
                DatabaseSource used = window.Database.Use(live with { Id = Guid.NewGuid(), Name = "Orders", Tunnel = null, FoundWhere = DatabaseWords.FoundIn("Shop") }, lasting: true);
                Assert.True(used.Id != live.Id && used.Tunnel is null, $"The database at this machine was taken for the one a tunnel leads to: {used.Named.English}");
                Refresh(window);
                Assert.Contains(window.Database.Sources, s => s.Id == used.Id);
                Assert.Equal("NEW", window.Database.Reaching(DatabaseKind.SqlServer, @"localhost\NEW", "shop", null)?.Name);
            });

            Flow.Step("a file changed as a run's question stands leaves nothing run on either database, and an open transaction's connection stays until it ends", () =>
            {
                SqlConsole console = ConsoleOf(window, South);
                window.Database.SetMark(Of(window, South), DatabaseMark.Production);
                DatabaseTests.Replace(window, "UPDATE Items SET Name = 'written'");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                ConfirmDialog question = Shown<ConfirmDialog>(window);
                WriteSettings(South, "anew.db");
                Ui.WaitFor(() => Of(window, South).Database == "anew.db", "the connection written anew");
                Ui.ClickButton(question, DatabaseWords.Run.Shown);
                Ui.Settle();
                Assert.Equal(("south stock", "south anew"), (Name(South, "stock"), Name(South, "anew")));
                Assert.Equal(Refusals.ConnectionMoved(Of(window, South).Named).English, console.Said.English);
                window.Database.SetMark(Of(window, South), DatabaseMark.None);

                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                DatabaseTests.Run(window, "SELECT Name FROM Items");
                Assert.True(console.InTransaction, console.Said.English);
                Assert.Equal("south anew", console.Results[0].Sets[0].Cell(0, 0));
                WriteSettings(South, "stock.db");
                Refresh(window);
                Assert.Equal("anew.db", Of(window, South).Database);
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => Of(window, South).Database == "stock.db", "the change taken once the transaction ended");
                DatabaseTests.Run(window, "SELECT Name FROM Items");
                Assert.Equal("south stock", console.Results[0].Sets[0].Cell(0, 0));
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !console.InTransaction && !console.Running, () => console.Said.English);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
            });

            Flow.Step("a result cut short is exported from the connection it was read on, though its console was given another since", () =>
            {
                SqlConsole console = ConsoleOf(window, South);
                DatabaseTests.Run(window, "WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM n WHERE x<600) SELECT (SELECT Name FROM Items) AS Name FROM n");
                Assert.True(console.Results is [{ Sets: [{ More: true }] }], console.Said.English);
                Tab<ComboBox>(window, "ConsoleConnection").SelectedItem = Of(window, North);
                Ui.Settle();
                Assert.Equal(Of(window, North).Id, console.Connection);
                Assert.True(window.Perform(AppActions.DatabaseExport), $"Export Data did not run: {window.Status}");
                DatabaseExportDialog export = Shown<DatabaseExportDialog>(window);
                string file = Path.Combine(settings, "result.json");
                export.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ExportFormat").SelectedIndex = (int)ExportFormat.Json;
                export.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ExportFile").Text = file;
                Ui.ClickButton(export, DatabaseWords.ExportButton.Shown);
                Ui.WaitFor(() => File.Exists(file), () => $"the result exported: {window.Status}");
                using (JsonDocument written = JsonDocument.Parse(File.ReadAllText(file)))
                {
                    Assert.Equal(["south stock"], written.RootElement.EnumerateArray().Select(row => row.GetProperty("Name").GetString()).Distinct());
                    Assert.Equal(600, written.RootElement.GetArrayLength());
                }
                Tab<ComboBox>(window, "ConsoleConnection").SelectedItem = Of(window, South);
                Ui.Settle();
            });

            Flow.Step("after a restart each console is its own connection's, and one of that name made by hand takes neither's file", () =>
            {
                Dictionary<string, string> paths = Sides.ToDictionary(side => side, side => ConsoleOf(window, side).Path);
                Guid byHand = Guid.NewGuid();
                window.Database.Add(window.Database.Sources.Single(s => s.Name == "Ledger") with { Id = byHand, Name = "Stock" });
                window.Close();
                window = Opened(found: false);
                DatabaseSource made = window.Database.Find(byHand)!;
                SqlConsole own = Ui.Await(window.Database.OpenConsoleAsync(made, fresh: false), "the console of the one made by hand")!;
                Assert.DoesNotContain(own.Path, paths.Values);
                Find(window);
                Assert.All(Sides, side => Assert.Equal(Of(window, side).Id, window.Database.ConsoleOf(paths[side])?.Connection));
                foreach (string side in Sides)
                {
                    Assert.Equal(paths[side], ConsoleOf(window, side).Path);
                    DatabaseTests.Run(window, "SELECT Name FROM Items");
                    Assert.Equal($"{side} stock", window.EditorArea.ActiveGroup.Console!.Console!.Results[0].Sets[0].Cell(0, 0));
                }
            });
        }
        finally
        {
            window.Close();
        }
    }

    private MainWindow Opened(bool found = true)
    {
        MainWindow window = new() { Width = 1400, Height = 800, StateFolder = settings, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        if (found)
        {
            Find(window);
        }
        else
        {
            Ui.WaitFor(() => window.Database.KeepsState && window.Database.Sources.Count > 0, "the connections kept");
        }
        return window;
    }

    private static void Find(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && Sides.All(side => window.Database.Sources.Any(s => In(s, side))), () => window.Database.Said.English);
    }

    private static void Refresh(MainWindow window)
    {
        Ui.Settle();
        Assert.True(window.Perform(AppActions.DatabaseRefresh), $"Refresh did not run: {window.Status}");
        Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
    }

    private static bool In(DatabaseSource source, string side) => source.Found is not null && Path.GetFileName(Path.GetDirectoryName(source.Folder)) == side;

    private static DatabaseSource Of(MainWindow window, string side) => window.Database.Sources.Single(s => In(s, side));

    private static DatabaseNode Row(MainWindow window, string side)
    {
        Guid id = Of(window, side).Id;
        return window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == id);
    }

    private static SqlConsole ConsoleOf(MainWindow window, string side)
    {
        window.DatabaseExplorer.Choose(Row(window, side));
        Assert.True(window.Perform(AppActions.DatabaseConsole), $"The console did not open: {window.Status}");
        Guid id = Of(window, side).Id;
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console?.Connection == id, () => $"the console of {side} ({window.Status}; {window.Database.Said.English}; shown: {window.EditorArea.Active?.Path})");
        return window.EditorArea.ActiveGroup.Console!.Console!;
    }

    /// <summary>What an agent asking a connection's items by its name is answered, or why it was refused.</summary>
    private static string Asked(MainWindow window, string connection)
    {
        Task<object> reading = new PassengerTools(window).Database(connection: connection, sql: "SELECT Name FROM Items");
        Ui.WaitFor(() => reading.IsCompleted, $"the agent's read of {connection}");
        return reading.Exception?.InnerException?.Message ?? JsonSerializer.Serialize(Ui.Await(reading, $"the agent's read of {connection}"));
    }

    private void WriteSettings(string side, string file) => TestFolders.Write(folder, $"{side}/Data/appsettings.json", $$$"""{"ConnectionStrings":{"Stock":"Data Source={{{file}}}"}}""");

    private string FileOf(string side, string file) => Path.Combine(folder, side, "Data", $"{file}.db");

    private string? Name(string side, string file) => Execute(FileOf(side, file), "SELECT Name FROM Items") as string;

    private static object? Execute(string file, string sql)
    {
        using SqliteConnection connection = new($"Data Source={file};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static T Tab<T>(MainWindow window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static string[] Texts(Control box) => [.. box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text!)];

    private static T Shown<T>(MainWindow window) where T : Window
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<T>().Any(d => d.IsVisible), () => window.Status ?? string.Empty);
        Ui.Settle();
        return window.OwnedWindows.OfType<T>().Single(d => d.IsVisible);
    }
}
