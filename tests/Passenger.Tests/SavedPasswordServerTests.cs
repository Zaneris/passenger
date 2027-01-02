using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Which server a connection's login belongs to where its folder shares its connections in .passenger: DB Deck
/// driven over that file written anew, its servers stand-ins on this machine that keep what they are given
/// (<see cref="StandInSignIn"/>).</summary>
public sealed class SavedPasswordServerTests : IDisposable
{
    private const string Password = "kept-for-the-first";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("saved-password-"));
    private readonly string settings = TestFolders.Create("saved-password-state-");
    private readonly IDisposable persons;

    public SavedPasswordServerTests() => persons = StateStore.TakeAsPersons(settings);

    public void Dispose()
    {
        persons.Dispose();
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    /// <summary>The connections as whoever shares the folder writes them.</summary>
    private string Shared => Path.Combine(folder, PassengerFolder.Name, ProjectState.DatabaseFile);

    /// <summary>The connections as an earlier Passenger kept them, for the person alone.</summary>
    private string Own => Path.Combine(ProjectState.FolderOf(settings, folder), ProjectState.DatabaseFile);

    private string Logins => Path.Combine(settings, "databaseLogins.json");

    [AvaloniaFact]
    public void A_saved_password_goes_to_the_server_it_was_saved_for_and_to_another_only_once_the_person_agrees()
    {
        using StandInSignIn first = new(DatabaseKind.Postgres);
        using StandInSignIn second = new(DatabaseKind.Postgres);
        using StandInSignIn third = new(DatabaseKind.Postgres);
        MainWindow window = Keeping();
        try
        {
            Flow.Step("the shared file naming another port sends the password nowhere until the person agrees, whatever the file says by then", () =>
            {
                DatabaseConnectionDialog dialog = Adding(window, "Shop", first.Port, Password);
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Answered(window);
                Assert.True(first.Given(Password), $"The server the person typed was not given the password: {window.Database.Said.English}");
                Reopen(ref window, connection => Moved(connection, first, second));
                Ui.WaitFor(() => Row(window, "Shop").Waits is not null, "the changed connection's row to say that it waits");
                Words refusal = Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), At(second), At(first));
                Assert.Equal(refusal.English, Row(window, "Shop").Waits?.English);
                Assert.Equal(refusal.English, Agents(window, "Shop"));

                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([DatabaseWords.SignInServerTitle.English, DatabaseWords.SignInServerAsked(Words.Verbatim("Shop")).English,
                    DatabaseWords.SignInServerNew.English, At(second).English, DatabaseWords.SignInServerChosen.English, At(first).English], Said(question));
                DialogButtonsTests.Check(question);
                Assert.Equal(Refusals.SignInServerByThePerson.English, AgentAsks.Input(() => Ui.ClickButton(question, DatabaseWords.SendSignIn.English)));
                Assert.True(question.IsVisible, "An agent's input answered where the person's password goes");
                Ui.ClickButton(question, "Cancel");
                Answered(window);
                Assert.Equal(refusal.English, window.Database.Said.English);
                Assert.False(second.Crossed("ann"), "A server the person agreed to nothing for was connected to");
                Assert.Contains(Password, SystemCredentials.Read(DatabaseController.CredentialService, Source(window, "Shop").Account), StringComparison.Ordinal);

                question = Question(window, "Shop");
                Change(connection => Moved(connection, second, third));
                Ui.ClickButton(question, DatabaseWords.SendSignIn.English);
                Answered(window);
                Assert.True(second.Given(Password), $"The server the person agreed to was not given the password: {window.Database.Said.English}");
                Assert.False(third.Crossed("ann"), "Agreeing to the server shown sent the password to the one the file named by then");
                Ui.WaitFor(() => Row(window, "Shop").Waits?.English == Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), At(third), At(second)).English, "the row to say that the server the file names by then waits");
                Change(connection => Moved(connection, third, second));
                Ui.WaitFor(() => Row(window, "Shop").Waits is null, "the server agreed to, named by the file again, to wait for nothing");
                Reopen(ref window, _ => { });
                Unasked(window, "Shop");
            });

            Flow.Step("a connect nobody pressed for puts no question up", () =>
            {
                Reopen(ref window, connection => Moved(connection, second, first));
                Assert.Null(Ui.Await(window.Database.CatalogOf(Source(window, "Shop")), "completion's look at a connection not opened"));
                Assert.True(window.Perform(AppActions.DatabaseRefresh), $"Refresh did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy && Row(window, "Shop").Waits is not null, "the connections found again");
                Assert.DoesNotContain(window.OwnedWindows, w => w.IsVisible);
                Reopen(ref window, connection => Moved(connection, first, second));
            });

            Flow.Step("another user, less encryption, a tunnel or a driver's option asks too, each said as it is and was", () =>
            {
                Change(connection => connection["connectionString"] += ";SSL Mode=Prefer");
                Reopen(ref window, _ => { });
                Unasked(window, "Shop");
                using StandInSignIn bastion = new(DatabaseKind.Postgres);
                int given = second.Times;
                Cases.Each(((string What, Action<JsonObject> Change, Words[] Said)[])
                [
                    ("the user", c => Written(c, "Username=ann", "Username=mallory"), [DatabaseWords.ServerLabel, At(second), DatabaseWords.UserLabel, Was("mallory", "ann")]),
                    ("an option", c => c["connectionString"] += ";Passfile=theirs", [DatabaseWords.ServerLabel, At(second), Words.Verbatim("passfile"), Was("theirs", DatabaseWords.NoneBefore)]),
                    ("the tunnel", c => c["tunnel"] = new JsonObject { ["host"] = "127.0.0.1", ["port"] = bastion.Port, ["user"] = "ann", ["hostKeys"] = new JsonArray(new JsonObject
                        {
                            ["host"] = "127.0.0.1", ["port"] = bastion.Port, ["fingerprint"] = "SHA256:theirs",
                        }) },
                        [DatabaseWords.SignInServerNew, DatabaseWords.ThroughTunnel(At(second), At(bastion)), DatabaseWords.SignInServerChosen, At(second), DatabaseWords.SshUserLabel, Was("ann", DatabaseWords.NoneBefore)]),
                    ("the server and the kind", c =>
                        {
                            Moved(c, second, third);
                            c["kind"] = nameof(DatabaseKind.Redshift);
                        },
                        [DatabaseWords.SignInServerNew, At(third), DatabaseWords.SignInServerChosen, At(second), DatabaseWords.ProviderLabel,
                            Was(DatabaseKind.Redshift.Engine.Title, DatabaseKind.Postgres.Engine.Title)]),
                ], row =>
                {
                    string before = File.ReadAllText(Shared);
                    Reopen(ref window, row.Change);
                    Assert.Empty(Source(window, "Shop").Tunnel?.HostKeys ?? []);
                    ConfirmDialog question = Question(window, "Shop");
                    Assert.Equal(row.Said.Select(w => w.English), Said(question).Skip(2));
                    Ui.ClickButton(question, "Cancel");
                    Answered(window);
                    window.Close();
                    File.WriteAllText(Shared, before);
                    window = Keeping();
                }, row => row.What);
                Assert.True(second.Times == given && !third.Crossed("mallory") && !bastion.Crossed("SSH-"), "A changed connection reached a server before the person agreed");
            });

            Flow.Step("the encryption the person chose turned off asks", () =>
            {
                DatabaseConnectionDialog dialog = Settings(window, "Shop");
                Field<ComboBox>(dialog, "DatabaseSsl").SelectedIndex = (int)SslChoice.Required;
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Answered(window);
                int given = second.Times;
                Reopen(ref window, c => Written(c, "SSL Mode=Require", "SSL Mode=Disable"));
                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([DatabaseWords.LoginChangedTitle.English, DatabaseWords.LoginChangedAsked(Words.Verbatim("Shop")).English, DatabaseWords.ServerLabel.English, At(second).English,
                    DatabaseWords.EncryptionLabel.English, Was(DatabaseWords.SslOff, DatabaseWords.SslRequired).English], Said(question));
                Ui.ClickButton(question, "Cancel");
                Answered(window);
                Assert.True(second.Times == given, "The password went to its server with its encryption turned off by the file");
            });

            Flow.Step("in the connection's settings the person's own change asks nothing, but one the file made before does, and an agent changes none", () =>
            {
                DatabaseConnectionDialog dialog = Settings(window, "Shop");
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                ConfirmDialog question = Asked(window, "Shop");
                Ui.ClickButton(question, "Cancel");
                Ui.Settle();
                Assert.True(dialog.IsVisible, "Saying no closed the connection's settings");
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Ui.ClickButton(Asked(window, "Shop"), DatabaseWords.SendSignIn.English);
                Answered(window);

                dialog = Settings(window, "Shop");
                Field<NumericUpDown>(dialog, "DatabasePort").Value = third.Port;
                Ui.Settle();
                Assert.Equal(Refusals.SignInServerByThePerson.English, AgentAsks.Input(() => Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"))));
                Assert.True(dialog.IsVisible && !third.Crossed("ann"), "An agent's input sent the person's password to a server it chose");
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Answered(window);
                Assert.True(third.Given(Password), $"The person's own change was not connected: {window.Database.Said.English}");
            });
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void What_an_earlier_Passenger_kept_says_where_a_login_belongs_and_a_connection_without_one_asks_only_as_it_changes()
    {
        using StandInSignIn first = new(DatabaseKind.Postgres);
        using StandInSignIn second = new(DatabaseKind.Postgres);
        MainWindow window = Keeping();
        try
        {
            Flow.Step("an earlier Passenger's own connections move in with nothing asked", () =>
            {
                DatabaseConnectionDialog dialog = Adding(window, "Shop", first.Port, Password);
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Answered(window);
                window.Close();
                // As 0.5.9 left it: the connections in the state folder alone, no word of where a login belongs.
                string kept = File.ReadAllText(Shared);
                Directory.Delete(Path.GetDirectoryName(Shared)!, recursive: true);
                Directory.Delete(Path.GetDirectoryName(Own)!, recursive: true);
                TestFolders.Write(Path.GetDirectoryName(Own)!, ProjectState.DatabaseFile, kept);
                File.Delete(Logins);
                window = Keeping();
                Assert.True(File.Exists(Shared), "The earlier Passenger's connections did not move into the folder's .passenger");
                Unasked(window, "Shop");
            });

            Flow.Step("one changed in the shared file before the first connect asks, naming the server the earlier Passenger kept", () =>
            {
                window.Close();
                File.Delete(Logins);
                Change(connection => Moved(connection, first, second));
                window = Keeping();
                Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), At(second), At(first)).English, Agents(window, "Shop"));
                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([At(second).English, At(first).English], Said(question).Where((_, at) => at is 3 or 5));
                Ui.ClickButton(question, "Cancel");
                Answered(window);
                Assert.False(second.Crossed("ann"), "The first start after an upgrade sent the password where the changed file says");
            });

            Flow.Step("a saved password nothing says the server of is asked about once", () =>
            {
                window.Close();
                File.Delete(Logins);
                File.Delete(Own);
                window = Keeping();
                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([DatabaseWords.SignInServerTitleFirst.English, DatabaseWords.SignInServerFirst(Words.Verbatim("Shop")).English, DatabaseWords.ServerLabel.English, At(second).English], Said(question));
                Ui.ClickButton(question, DatabaseWords.SendSignIn.English);
                Answered(window);
                Unasked(window, "Shop");
            });

            Flow.Step("a connection no password is kept for opens on this machine for an agent too, and elsewhere only once the person connected it", () =>
            {
                const string Elsewhere = "db.example.invalid";
                Reopen(ref window, connection => connection["id"] = "6f1c2d3e-0000-4000-8000-0000000000a1");
                int came = second.Times;
                string answered = Agents(window, "Shop");
                Assert.True(second.Times > came, $"An agent could not open a server of this machine with no password: {answered}");
                Reopen(ref window, connection => Written(connection, "Host=127.0.0.1", $"Host={Elsewhere}"));
                Words there = Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"{Elsewhere}:{second.Port}"));
                Assert.Equal(Refusals.SignInForNoServer(Words.Verbatim("Shop"), there).English, Agents(window, "Shop"));
                Reopen(ref window, connection => Written(connection, $"Host={Elsewhere}", "Host=127.0.0.1"));
                Unasked(window, "Shop");
                Answered(window);
                Reopen(ref window, connection => Written(connection, "Host=127.0.0.1", $"Host={Elsewhere}"));
                Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), there, At(second)).English, Agents(window, "Shop"));
                Ui.ClickButton(Question(window, "Shop"), "Cancel");
                Answered(window);
                Reopen(ref window, connection => Written(connection, $"Host={Elsewhere}", "Host=127.0.0.1"));
            });

            Flow.Step("a connection whose password the system's store gives no word of asks as one that has it, and an agent isn't let in", () =>
            {
                string? before = Environment.GetEnvironmentVariable(SystemCredentials.Variable);
                try
                {
                    Environment.SetEnvironmentVariable(SystemCredentials.Variable, "refuses");
                    Reopen(ref window, connection => connection["id"] = "6f1c2d3e-0000-4000-8000-0000000000a3");
                    int came = second.Times;
                    Assert.Equal(Refusals.SignInForNoServer(Words.Verbatim("Shop"), At(second)).English, Agents(window, "Shop"));
                    ConfirmDialog question = Question(window, "Shop");
                    Assert.Equal(DatabaseWords.SignInServerTitleFirst.English, Said(question)[0]);
                    Ui.ClickButton(question, "Cancel");
                    Answered(window);
                    Assert.True(second.Times == came, "A server nobody chose was connected to while the store was locked, and would be taken for the login's own once it opens");

                    const string Typed = "typed-while-locked";
                    Ui.ClickButton(Question(window, "Shop"), DatabaseWords.SendSignIn.English);
                    Answered(window);
                    Assert.True(second.Times > came, $"The server the person agreed to was not connected to while the store was locked: {window.Database.Said.English}");
                    Reopen(ref window, _ => { });
                    Unasked(window, "Shop");
                    Answered(window);
                    DatabaseConnectionDialog dialog = Settings(window, "Shop");
                    Field<TextBox>(dialog, "DatabasePassword").Text = Typed;
                    Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                    Answered(window);
                    Assert.True(second.Given(Typed), $"With the store locked, the password the person typed was not sent: {window.Database.Said.English}");
                }
                finally
                {
                    Environment.SetEnvironmentVariable(SystemCredentials.Variable, before);
                }
            });

            Flow.Step("a database file moved to another host's share asks before anything reaches the host", () =>
            {
                string local = Path.Combine(folder, "stock.db");
                Reopen(ref window, connection =>
                {
                    connection["id"] = "6f1c2d3e-0000-4000-8000-0000000000a2";
                    connection["kind"] = nameof(DatabaseKind.Sqlite);
                    connection["connectionString"] = $"Data Source={local}";
                });
                Unasked(window, "Shop");
                const string Share = """\\127.0.0.1\passenger-no-such-share\stock.db""";
                Reopen(ref window, connection => connection["connectionString"] = $"Data Source={Share}");
                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([Share, local], Said(question).Where((_, at) => at is 3 or 5));
                Ui.ClickButton(question, "Cancel");
                Answered(window);
            });

            Flow.Step("a tunnel's host, port or user that can be none is refused before ssh's configuration or a shell sees it", () =>
            {
                string made = Path.Combine(settings, "made");
                string config = TestFolders.Write(Path.Combine(SshFiles.Home, ".ssh"), "config", "Host *\n  ProxyCommand echo %h %p\n");
                string host = $"x;touch${{IFS}}{made};:";
                Cases.Each(((JsonObject Tunnel, Words Why)[])
                [
                    (new JsonObject { ["host"] = host, ["port"] = 22, ["user"] = "" }, Refusals.NotSshHost(host)),
                    (new JsonObject { ["host"] = "bastion", ["port"] = 99999, ["user"] = "" }, Refusals.NotSshPort("99999")),
                    (new JsonObject { ["host"] = "bastion", ["port"] = 22, ["user"] = "$(touch made)" }, Refusals.NotSshUser("$(touch made)")),
                ], row =>
                {
                    row.Tunnel["hostKeys"] = new JsonArray();
                    Reopen(ref window, connection =>
                    {
                        connection["id"] = Guid.NewGuid().ToString();
                        connection["kind"] = nameof(DatabaseKind.Postgres);
                        connection["connectionString"] = $"Host=127.0.0.1;Port={second.Port.ToString(CultureInfo.InvariantCulture)};Username=ann";
                        connection["tunnel"] = row.Tunnel;
                    });
                    int came = second.Times;
                    Unasked(window, "Shop");
                    Answered(window);
                    Assert.Equal(row.Why.English, window.Database.Said.English);
                    Assert.True(second.Times == came, "A connection whose tunnel was refused went without one");
                }, row => row.Why.English);
                Assert.False(File.Exists(made), "The tunnel's host ran a command of its own through ssh's configuration");
                File.Delete(config);
            });

            Flow.Step("a connection found in the folder's settings follows them unasked, and asks where the shared file sends its password another way", () =>
            {
                const string Its = "in-the-settings";
                window.Close();
                TestFolders.Write(folder, "Web.csproj", TestProjects.Console());
                void Settings(StandInSignIn server) => TestFolders.Write(folder, "appsettings.json",
                    $$"""{ "ConnectionStrings": { "Stock": "Host=127.0.0.1;Port={{server.Port.ToString(CultureInfo.InvariantCulture)}};Database=stock;Username=ann;Password={{Its}}" } }""");
                Settings(first);
                window = Keeping();
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Stock"), "the settings' connection");
                Unasked(window, "Stock");
                Answered(window);
                string key = Source(window, "Stock").FoundKey;
                window.Close();
                Settings(second);
                window = Keeping();
                Unasked(window, "Stock");
                Answered(window);
                Assert.True(first.Given(Its) && second.Given(Its), $"The settings' own servers were not both connected to: {window.Database.Said.English}");
                int given = first.Times;
                Cases.Each(((string What, JsonObject Laid, Words Now)[])
                [
                    ("another host", new JsonObject { ["over"] = $"Port={first.Port.ToString(CultureInfo.InvariantCulture)}" }, At(first)),
                    ("a tunnel", new JsonObject { ["over"] = "", ["tunnel"] = new JsonObject { ["host"] = "127.0.0.1", ["port"] = first.Port, ["user"] = "", ["hostKeys"] = new JsonArray() } },
                        DatabaseWords.ThroughTunnel(At(second), At(first))),
                ], row =>
                {
                    window.Close();
                    JsonObject written = JsonNode.Parse(File.ReadAllText(Shared))!.AsObject();
                    written["foundSettings"] = new JsonObject { [key] = row.Laid };
                    File.WriteAllText(Shared, written.ToJsonString());
                    window = Keeping();
                    Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Stock"), "the settings' connection");
                    ConfirmDialog question = Question(window, "Stock");
                    Assert.Equal([row.Now.English, At(second).English], Said(question).Where((_, at) => at is 3 or 5));
                    Ui.ClickButton(question, "Cancel");
                    Answered(window);
                }, row => row.What);
                Assert.True(first.Times == given, "The settings' password went where the shared file sends it");
            });
        }
        finally
        {
            window.Close();
        }
    }

    private static Words At(StandInSignIn server) => Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{server.Port}"));

    private static Words Was(Words now, Words was) => DatabaseWords.ChangedFrom(now: now, was: was);

    private static void Moved(JsonObject connection, StandInSignIn from, StandInSignIn to) =>
        Written(connection, from.Port.ToString(CultureInfo.InvariantCulture), to.Port.ToString(CultureInfo.InvariantCulture));

    private static void Written(JsonObject connection, string from, string to)
    {
        string before = connection["connectionString"]!.GetValue<string>();
        string after = before.Replace(from, to, StringComparison.Ordinal);
        Assert.True(before != after, $"The shared file holds no {from} to change: {before}");
        connection["connectionString"] = after;
    }

    /// <summary>Writes each shared connection anew.</summary>
    private void Change(Action<JsonObject> change)
    {
        JsonObject written = JsonNode.Parse(File.ReadAllText(Shared))!.AsObject();
        foreach (JsonNode? connection in written["connections"]!.AsArray())
        {
            change(connection!.AsObject());
        }
        File.WriteAllText(Shared, written.ToJsonString());
    }

    private void Reopen(ref MainWindow window, Action<JsonObject> change)
    {
        window.Close();
        Change(change);
        window = Keeping();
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

    private static DatabaseNode Row(MainWindow window, string name) => window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == name);

    private static DatabaseSource Source(MainWindow window, string name) => window.Database.Sources.Single(s => s.Name == name);

    private static void Connect(MainWindow window, string name)
    {
        window.DatabaseExplorer.Choose(Row(window, name));
        Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
    }

    private static void Answered(MainWindow window) =>
        Ui.WaitFor(() => !window.Database.Busy && !window.OwnedWindows.Any(w => w.IsVisible), () => window.Database.Said.English);

    /// <summary>The person's Connect of a connection, which puts no question up.</summary>
    private static void Unasked(MainWindow window, string name)
    {
        Connect(window, name);
        Ui.WaitFor(() => !window.Database.Busy || window.OwnedWindows.Any(w => w.IsVisible), () => window.Database.Said.English);
        Assert.DoesNotContain(window.OwnedWindows, w => w.IsVisible);
    }

    private static ConfirmDialog Question(MainWindow window, string name)
    {
        Connect(window, name);
        return Asked(window, name);
    }

    private static ConfirmDialog Asked(MainWindow window, string name)
    {
        IEnumerable<ConfirmDialog> Shown() => window.OwnedWindows.Concat(window.OwnedWindows.SelectMany(w => w.OwnedWindows)).OfType<ConfirmDialog>().Where(d => d.IsVisible);
        Ui.WaitFor(() => Shown().Any(), () => $"the question where {name}'s login goes: {window.Database.Said.English}");
        return Shown().Single();
    }

    /// <summary>What an agent asking what a connection holds was answered, as it hears it.</summary>
    private static string Agents(MainWindow window, string name)
    {
        Task<object> reading = new PassengerTools(window).Database(connection: name);
        Ui.WaitFor(() => reading.IsCompleted, $"the agent's look at {name}");
        Assert.DoesNotContain(window.OwnedWindows, w => w.IsVisible);
        return reading.Exception?.InnerException?.Message ?? "it answered";
    }

    /// <summary>A question's title, then its words over its answers, in the order they are read.</summary>
    private static string[] Said(ConfirmDialog question) =>
        [.. question.GetVisualDescendants().OfType<ScrollViewer>().First().GetVisualDescendants().OfType<TextBlock>().Select(t => Ui.WordsOf(t))];

    private static DatabaseConnectionDialog Adding(MainWindow window, string name, int port, string password)
    {
        Assert.True(window.Perform(AppActions.DatabaseAdd), $"Add Connection did not run: {window.Status}");
        DatabaseConnectionDialog dialog = Dialog(window);
        Field<TextBox>(dialog, "DatabaseConnectionName").Text = name;
        Field<TextBox>(dialog, "DatabaseHost").Text = "127.0.0.1";
        Field<NumericUpDown>(dialog, "DatabasePort").Value = port;
        Field<TextBox>(dialog, "DatabaseName").Text = "shop";
        Field<TextBox>(dialog, "DatabaseUser").Text = "ann";
        Field<TextBox>(dialog, "DatabasePassword").Text = password;
        Ui.Settle();
        return dialog;
    }

    private static DatabaseConnectionDialog Settings(MainWindow window, string name)
    {
        window.DatabaseExplorer.Choose(Row(window, name));
        Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), $"{name}'s settings did not open: {window.Status}");
        return Dialog(window);
    }

    private static DatabaseConnectionDialog Dialog(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
        return window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
    }

    private static T Field<T>(Window dialog, string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
}
