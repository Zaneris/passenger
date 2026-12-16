using System.Net;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>IBM Netezza turned off (NetezzaConnections.Off): every way to a connection is refused in the same
/// words with nothing dialed, its choice is greyed, and the connections there are stay. Skipped once it is on again.</summary>
public sealed class NetezzaOffTests
{
    [AvaloniaFact]
    public void A_netezza_connection_is_kept_and_never_opened()
    {
        Assert.SkipWhen(DatabaseKinds.WhyOff(DatabaseKind.Netezza) is null, "IBM Netezza is turned on");
        string off = Refusals.NetezzaOff.English;
        // Every connection is counted and closed at once, so one opened is told, never waited on.
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        int taken = 0;
        using CancellationTokenSource end = new();
        Task counting = Waiting.Apart(CountAsync);
        string folder = TestFolders.Create("netezza-off");
        string state = TestFolders.Create("netezza-off-state");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"JustyBase.NetezzaDriver\" Version=\"1.14.2\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "rows.csv", "ID\n1\n");
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Warehouse":"Host=127.0.0.1;Port={{{port}}};Database=SALES;User=standin;Password=made-up"}}""");
        MainWindow window = Open();
        try
        {
            DatabaseSource found = window.Database.Sources.Single(s => s.Name == "Warehouse");
            Assert.Equal(DatabaseKind.Netezza, found.Kind);
            Flow.Step("the person's Connect, a console's statement and plan, completion and an agent are each refused, and nothing hears a connection", () =>
            {
                Choose("Warehouse");
                Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Said.English.Contains(off, StringComparison.Ordinal), () => $"Connect to say why: {window.Database.Said.English}");
                SqlConsole console = DatabaseTests.ConsoleOn(window, "Warehouse");
                DatabaseTests.Run(window, "SELECT 1");
                Assert.Equal(off, console.Results is [{ Error: { } error }] ? error.English : console.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseExplain), $"Explain Plan did not run: {window.Status}");
                Ui.WaitFor(() => !console.Running, "the plan's answer");
                Assert.True(console.Plan is null && console.Said.English.Contains(off, StringComparison.Ordinal), $"A plan asked for says {console.Said.English}");
                Assert.Null(Ui.Await(window.Database.CatalogOf(found), "completion's catalog"));
                PassengerTools tools = new(window);
                foreach ((string asked, Task<object> answer) in (ReadOnlySpan<(string, Task<object>)>)[
                    ("a query", tools.Database(connection: "Warehouse", sql: "SELECT 1")), ("a table", tools.Database(connection: "Warehouse", table: "ORDERS")), ("the databases", tools.Database(connection: "Warehouse"))])
                {
                    Ui.WaitFor(() => answer.IsCompleted, $"an agent's asking for {asked}");
                    Assert.True(answer.Exception?.InnerException?.Message.Contains(off, StringComparison.Ordinal) == true, $"An agent asking for {asked} was told {answer.Exception?.InnerException?.Message}");
                }
                Assert.Equal(0, Volatile.Read(ref taken));
            });
            Flow.Step("a table's rows, an export, an import and a comparison are refused as they open, through a tunnel too, and nothing hears a connection", () =>
            {
                DatabaseTable table = new("ADMIN", "ORDERS");
                CancellationToken cancel = TestContext.Current.CancellationToken;
                // The tunnel's own port is the listener's, so a tunnel dialed would be heard.
                foreach (DatabaseSource source in (DatabaseSource[])[found, found with { Tunnel = new SshTunnel("127.0.0.1", port, "standin") }])
                {
                    string how = source.Tunnel is null ? "alone" : "through a tunnel";
                    DatabaseTableTab rows = new(window.Database, window.Actions.Work, source, "SALES", table, _ => { }, (_, _, _) => Task.FromResult(true), _ => { }, _ => { });
                    Ui.Await(rows.LoadAsync().ContinueWith(_ => true, TaskScheduler.Default), "the rows' answer");
                    Assert.True(rows.Rows is null && rows.Said.English.Contains(off, StringComparison.Ordinal), $"A table's rows asked for {how} say {rows.Said.English}");
                    Assert.Null(Ui.Await(window.Database.CompareAsync(source, "ADMIN", found, "ADMIN"), "the comparison"));
                    Assert.Contains(off, window.Database.Said.English, StringComparison.Ordinal);
                    foreach ((string way, Task<long> run) in (ReadOnlySpan<(string, Task<long>)>)[
                        ("An export", RowExport.RunAsync(new ExportSource(source, Words.Verbatim("ORDERS"), new InsertTarget(source.Kind, "ORDERS")) { Sql = "SELECT 1" },
                            new ExportChoice(ExportFormat.Csv, ',', true, "ORDERS", string.Empty), Stream.Null, _ => { }, cancel)),
                        ("An import", RowImport.RunAsync(source, new ImportChoice(ImportFile.Of(Path.Combine(folder, "rows.csv"), ','), table, true, [new ImportColumn("ID", "ID", "int")]), _ => { }, cancel)),
                    ])
                    {
                        Exception? refused = Ui.Await(run.ContinueWith(ended => ended.Exception?.InnerException, TaskScheduler.Default), way);
                        Assert.True(refused is RefusedException { Why.English: var why } && why == off, $"{way} {how} came to {refused?.ToString() ?? "no failure"}");
                    }
                }
                Assert.Equal(0, Volatile.Read(ref taken));
            });
            Flow.Step("New Database Connection greys IBM Netezza, saying why, and a connection kept from before is listed with all it had, its Connect saying why", () =>
            {
                DatabaseConnectionDialog made = Dialog(AppActions.DatabaseAdd);
                ComboBoxItem[] kinds = [.. Provider(made).Items.OfType<ComboBoxItem>()];
                Assert.Equal([DatabaseKind.Netezza], kinds.Index().Where(k => !k.Item.IsEnabled).Select(k => (DatabaseKind)k.Index));
                Assert.Equal((off, "IBM Netezza"), (ToolButtons.WhyGreyed(kinds[(int)DatabaseKind.Netezza])?.English, kinds[(int)DatabaseKind.Netezza].Content as string));
                Ui.ClickButton(made, "Cancel");
                Ui.WaitFor(() => !made.IsVisible, "the dialog closed");

                window.Database.Add(found with { Id = Guid.NewGuid(), Name = "Kept", Tunnel = new SshTunnel("127.0.0.1", port, "standin") });
                window.Close();
                window = Open();
                DatabaseSource kept = window.Database.Sources.Single(s => s.Name == "Kept");
                Assert.True(kept is { Kind: DatabaseKind.Netezza, Database: "SALES", SecretKept: true, Tunnel: { User: "standin" } }, $"The connection came back as {kept}");
                Choose("Kept");
                DatabaseConnectionDialog edited = Dialog(AppActions.DatabaseConnectionEdit);
                Assert.Equal((int)DatabaseKind.Netezza, Provider(edited).SelectedIndex);
                Ui.ClickButton(edited, "Save and Connect");
                Assert.True(edited.IsVisible, "The dialog closed over a connection that can't be opened");
                Assert.Equal(off, edited.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DatabaseConnectionError").Text);
                Ui.ClickButton(edited, "Cancel");
                Ui.WaitFor(() => !edited.IsVisible, "the dialog closed");
                Assert.Contains(window.Database.Sources, s => s.Id == kept.Id);
                Assert.Equal(0, Volatile.Read(ref taken));
            });
        }
        finally
        {
            window.Close();
            end.Cancel();
            Ui.Await(counting.ContinueWith(_ => true, TaskScheduler.Default), "the listener's end");
        }

        async Task CountAsync()
        {
            while (true)
            {
                (await listener.AcceptTcpClientAsync(end.Token)).Dispose();
                Interlocked.Increment(ref taken);
            }
        }

        MainWindow Open()
        {
            MainWindow opened = Ui.Keeping(folder, state);
            opened.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => opened.Database.Discovered && !opened.Database.Busy && opened.Database.Sources.Any(s => s.Name == "Warehouse"), () => opened.Database.Said.English);
            return opened;
        }

        void Choose(string connection) =>
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == connection));

        DatabaseConnectionDialog Dialog(string action)
        {
            Assert.True(window.Perform(action), $"{action} did not run: {window.Status}");
            Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
            Ui.Settle();
            return window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
        }

        static ComboBox Provider(DatabaseConnectionDialog dialog) => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "DatabaseProvider");
    }
}
