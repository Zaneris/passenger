using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Which server a cloud sign-in belongs to, for connections a folder's file names: DB Deck driven over
/// appsettings.json written anew, its servers stand-ins that keep what they are given (<see cref="StandInSignIn"/>),
/// Microsoft Entra ID and AWS stand-ins that count what they are asked.</summary>
public sealed class CloudSignInServerTests
{
    private const string Secret = "from-secrets-manager";
    private const string Temporary = "redshift-for-a-while";

    private readonly string folder = TestFolders.Create("sign-in-servers");
    private readonly string state = TestFolders.Create("sign-in-servers-state");
    private string sqlServer = string.Empty;

    [AvaloniaFact]
    public void A_cloud_sign_in_goes_to_the_server_it_was_chosen_for_and_to_another_only_once_the_person_agrees()
    {
        using StandInEntra entra = new();
        using StandInAws aws = new();
        aws.Secrets["shop"] = new JsonObject { ["username"] = "reader", ["password"] = Secret }.ToJsonString();
        aws.Clusters["analytics"] = ("IAM:ann", Temporary);
        string home = Path.Combine(AwsProfiles.Home, ".aws");
        Directory.CreateDirectory(home);
        TestFolders.Write(home, "config", "[profile keys]\nregion = us-east-1\naws_access_key_id = AKIDSTANDINKEYS\naws_secret_access_key = stand-in-keys-secret\n"
            + "[profile others]\nregion = us-east-1\naws_access_key_id = AKIDSTANDINOTHERS\naws_secret_access_key = stand-in-others-secret\n");
        (string? azureAsked, string? awsAsked) = (Environment.GetEnvironmentVariable(AzureSignIn.EndpointVariable), Environment.GetEnvironmentVariable(AwsProfiles.EndpointVariable));
        Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, entra.Root);
        Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, aws.Root);
        using X509Certificate2 authority = StandInSignIn.Certificate(StandInSignIn.Authority, null);
        using X509Certificate2 signed = StandInSignIn.Certificate("localhost", "localhost", authority);
        using StandInSignIn first = new(DatabaseKind.Postgres, signed);
        using StandInSignIn second = new(DatabaseKind.Postgres, signed);
        using StandInSignIn third = new(DatabaseKind.Postgres, signed);
        using StandInSignIn database = new(DatabaseKind.SqlServer);
        sqlServer = $"localhost,{database.Port.ToString(CultureInfo.InvariantCulture)}";
        string token = StandInEntra.TokenOf("ann", "ossrdbms");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        Names("127.0.0.1", first.Port);
        MainWindow window = Keeping();
        try
        {
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignInAsync(null, null, AzureSignIn.AzureSql, page => IdeErrors.Observe(Waiting.Apart(() => StandInEntra.ApproveAsync(page, "ann"))), _ => { },
                TestContext.Current.CancellationToken)), "ann signed in");

            Flow.Step("a sign-in given to a connection found in a file goes to a server that is not its cloud's own only once the person agrees, an agent's input giving none", () =>
            {
                DatabaseConnectionDialog dialog = Settings(window, "Shop");
                Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
                Ui.Settle();
                Assert.False(Field<ComboBox>(dialog, "DatabaseEntraServer").IsEffectivelyVisible, "A connection found in a file offers the host above, where it shows no host");
                string named = At("127.0.0.1", first.Port);
                Assert.Equal(DatabaseWords.SignInSentElsewhere(DatabaseWords.SignInSentEncrypted(Words.Verbatim(named)), "Azure").English, Ui.WordsOf(Field<TextBlock>(dialog, "DatabaseSignInSaid")));
                Assert.Equal(Refusals.SignInServerByThePerson.Shown, AgentAsks.Input(() => Ui.ClickButton(dialog, "Save and Connect")));
                Assert.True(dialog.IsVisible && !first.Given(token), "An agent's input chose the server the person's sign-in goes to");
                int issued = entra.Issued.Count;
                Ui.ClickButton(dialog, "Test Connection");
                Ui.WaitFor(() => Field<Button>(dialog, "DatabaseConnectionTest").IsEnabled && Field<TextBlock>(dialog, "DatabaseConnectionError").IsVisible, "Test Connection's answer");
                Assert.Equal(Refusals.SignInForNoServer(Words.Verbatim("Shop"), Words.Verbatim(named)).English, Ui.WordsOf(Field<TextBlock>(dialog, "DatabaseConnectionError")));
                Assert.True(!first.Given(token) && entra.Issued.Count == issued, "Test Connection gave the sign-in to a server the person did not agree to");
                Ui.ClickButton(dialog, "Save and Connect");
                Assert.Equal([DatabaseWords.SignInServerTitleFirst.English, DatabaseWords.SignInServerNotClouds(DatabaseWords.SignInServerFirst(Words.Verbatim("Shop")), "Azure").English,
                    DatabaseWords.ServerLabel.English, named], Said(Asked(window, "Shop")));
                Assert.True(SignsInAt(window, "Shop", named), $"The row doesn't say where the sign-in goes: {Row(window, "Shop").Detail.English}");
                // Narrowed, the row's server gives way in its middle, keeping the end that tells it from a look-alike.
                TextBlock detail = window.DatabaseExplorer.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Row(window, "Shop").Detail.Shown);
                detail.MaxWidth = detail.Bounds.Width / 2;
                Ui.Settle();
                string drawn = string.Concat(detail.TextLayout.TextLines.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()));
                detail.ClearValue(Layoutable.MaxWidthProperty);
                Assert.True(drawn.Split('…') is [{ Length: > 0 } start, { Length: > 0 } end] && Row(window, "Shop").Detail.Shown.StartsWith(start, StringComparison.Ordinal) && named.EndsWith(end, StringComparison.Ordinal),
                    $"The row's server, narrowed, reads '{drawn}', its end cut");
                Ui.ClickButton(Asked(window, "Shop"), "Cancel");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.Equal(Refusals.SignInForNoServer(Words.Verbatim("Shop"), Words.Verbatim(named)).English, window.Database.Said.English);
                Assert.True(!first.Given(token) && entra.Issued.Count == issued, "A server the person did not agree to was given the sign-in");
                Ui.ClickButton(Question(window, "Shop"), "Send Sign-In");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(first.Given(token), $"The server the person agreed to was not given the sign-in: {window.Database.Said.English}");
                window.DatabaseExplorer.Choose(Row(window, "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy || window.OwnedWindows.Any(w => w.IsVisible), () => window.Database.Said.English);
                Assert.DoesNotContain(window.OwnedWindows, w => w.IsVisible);
                Assert.DoesNotContain("sign-in", Agents(window, "Shop"), StringComparison.Ordinal);
            });

            Flow.Step("a server agreed to once stays so for the connection's other sign-ins of that cloud, and not for another cloud's", () =>
            {
                SignsIn(window, "Stock", CloudSignInKind.AwsIam, asks: true);
                SignsIn(window, "Vault", CloudSignInKind.AwsSecret, asks: true);
                SignsIn(window, "Vault", CloudSignInKind.AwsSecret, asks: false, profile: "others");
                Assert.Equal("AKIDSTANDINOTHERS", aws.Read.Last().AccessKey);
                DatabaseConnectionDialog dialog = Settings(window, "Vault");
                Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
                Ui.Settle();
                Ui.ClickButton(dialog, "Save and Connect");
                Ui.ClickButton(Asked(window, "Vault"), "Cancel");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                SignsIn(window, "Vault", CloudSignInKind.AwsSecret, asks: true);
            });

            Flow.Step("a connection whose file names another server sends its sign-in there only once the person agrees, never an agent", () =>
            {
                Names("127.0.0.1", second.Port);
                Follows(window, second.Port);
                int asked = entra.Issued.Count;
                (int secrets, int clusters) = (aws.Read.Count, aws.Asked.Count);
                (Words now, Words was) = (Words.Verbatim(At("127.0.0.1", second.Port)), Words.Verbatim(At("127.0.0.1", first.Port)));
                foreach (string each in new[] { "Shop", "Vault", "Stock" })
                {
                    Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim(each), now, was).English, Agents(window, each));
                }
                Assert.Equal((asked, secrets, clusters), (entra.Issued.Count, aws.Read.Count, aws.Asked.Count));

                ConfirmDialog question = Question(window, "Shop");
                string sentences = DatabaseWords.SignInServerNotClouds(DatabaseWords.SignInServerAsked(Words.Verbatim("Shop")), "Azure").English;
                Assert.Equal([DatabaseWords.SignInServerTitle.English, sentences, DatabaseWords.SignInServerNew.English, now.English, DatabaseWords.SignInServerChosen.English, was.English], Said(question));
                Assert.Equal($"{sentences} {DatabaseWords.SignInServerNew.English}: {now.English} {DatabaseWords.SignInServerChosen.English}: {was.English}", AutomationProperties.GetHelpText(question));
                // The server's words may wrap at its dots, and copy whole without the breaks.
                SelectableWords server = question.GetVisualDescendants().OfType<SelectableWords>().First();
                Assert.Equal(TrimmedTip.Parted(now.English), server.Text);
                server.SelectAll();
                server.Copy();
                Ui.Settle();
                Assert.Equal(now.English, Ui.Clipboard(question));
                DialogButtonsTests.Check(question);
                Assert.Equal(Refusals.SignInServerByThePerson.Shown, AgentAsks.Input(() => Ui.ClickButton(question, "Send Sign-In")));
                Assert.True(question.IsVisible, "An agent's input answered where the person's sign-in goes");
                Ui.ClickButton(question, "Cancel");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), now, was).English, window.Database.Said.English);
                Assert.False(second.Given(token) || second.Given(Secret) || second.Given(Temporary), "A server the person agreed to nothing for was given a sign-in");

                Ui.ClickButton(Question(window, "Shop"), "Send Sign-In");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(second.Given(token), $"The server the person agreed to was not given the sign-in: {window.Database.Said.English}");
                Assert.False(Agents(window, "Shop").Contains("sign-in", StringComparison.Ordinal), "The agent was refused a server the person agreed to");
                Assert.False(second.Given(Secret) || second.Given(Temporary), "Agreeing to one connection's server sent another's sign-in there");
            });

            Flow.Step("a server is another by its host, its port, a partner or a pipe, and not by its letters' case", () =>
            {
                SignsIn(window, "Sql", CloudSignInKind.AwsSecret, asks: true);
                string port = database.Port.ToString(CultureInfo.InvariantCulture);
                Words was = Words.Verbatim($"localhost:{port}");
                int secrets = aws.Read.Count;
                Cases.Each<(string Server, string Now)>([
                    ("localhost", "localhost:1433"), ($"localhost,{port};Failover Partner=other.example", $"localhost:{port}, other.example:1433"),
                    ("""np:\\\\other.example\\pipe\\localhost""", """np:\\other.example\pipe\localhost"""), ("""localhost\\dev""", """localhost\dev"""),
                ], row =>
                {
                    Names("127.0.0.1", second.Port, row.Server);
                    Ui.WaitFor(() => SignsInAt(window, "Sql", row.Now), () => $"the folder's connections followed to {row.Now}: {Row(window, "Sql").Detail.English}");
                    Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim("Sql"), Words.Verbatim(row.Now), was).English, Agents(window, "Sql"));
                });
                Assert.Equal(secrets, aws.Read.Count);
                Names("127.0.0.1", second.Port, $"tcp:LOCALHOST,{port}");
                Ui.WaitFor(() => SignsInAt(window, "Sql", $"localhost:{port}"), () => $"the folder's connections followed to the server chosen: {Row(window, "Sql").Detail.English}");
                Assert.DoesNotContain("sign-in", Agents(window, "Sql"), StringComparison.Ordinal);
                Assert.True(aws.Read.Count > secrets, "The server the sign-in was chosen for, written in other letters, was taken for another");
                // PostgreSQL's driver tries each host of a list, so a list is another server than the one among them.
                Names("127.0.0.1,other.example", second.Port);
                string each = $"{At("127.0.0.1", second.Port)}, {At("other.example", second.Port)}";
                Ui.WaitFor(() => SignsInAt(window, "Shop", each), () => $"the folder's connections followed to a list: {Row(window, "Shop").Detail.English}");
                Assert.Equal(Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), Words.Verbatim(each), Words.Verbatim(At("127.0.0.1", second.Port))).English, Agents(window, "Shop"));
            });

            Flow.Step("the server stays chosen as the folder is opened again, as an earlier Passenger kept it too, and one kept with none is its cloud's own or the person's to choose", () =>
            {
                window.Close();
                Names("127.0.0.1", third.Port);
                window = Keeping();
                string elsewhere = Refusals.SignInForAnotherServer(Words.Verbatim("Shop"), Words.Verbatim(At("127.0.0.1", third.Port)), Words.Verbatim(At("127.0.0.1", second.Port))).English;
                Assert.Equal(elsewhere, Agents(window, "Shop"));
                window.Close();

                string logins = Path.Combine(state, "databaseLogins.json");
                string kept = Assert.Single(Directory.GetFiles(Path.Combine(state, "workspaces"), "database.json", SearchOption.AllDirectories));
                JsonObject written = JsonNode.Parse(File.ReadAllText(kept))!.AsObject();
                JsonObject servers = JsonNode.Parse(File.ReadAllText(logins))!["servers"]!.AsObject();
                written["signInServers"] = new JsonObject(servers.Select(s => KeyValuePair.Create(s.Key, (JsonNode?)new JsonObject
                {
                    ["server"] = s.Value!["server"]!.GetValue<string>(), ["through"] = s.Value["through"]!.GetValue<string>(),
                })));
                File.WriteAllText(kept, written.ToJsonString());
                File.Delete(logins);
                window = Keeping();
                Assert.Equal(elsewhere, Agents(window, "Shop"));
                window.Close();

                Assert.True(written.Remove("signInServers"));
                File.WriteAllText(kept, written.ToJsonString());
                File.Delete(logins);
                Names("localhost", third.Port);
                Environment.SetEnvironmentVariable(CloudHosts.Variable, "rds");
                window = Keeping();
                Words now = Words.Verbatim(At("localhost", third.Port));
                Assert.Equal(Refusals.SignInForNoServer(Words.Verbatim("Shop"), now).English, Agents(window, "Shop"));
                Assert.DoesNotContain("sign-in", Agents(window, "Vault"), StringComparison.Ordinal);
                Assert.True(third.Given(Secret), "A sign-in kept with no server was not taken as its cloud's own host's");
                Assert.False(third.Given(token), "A sign-in kept with no server went to a host that is not its cloud's own");
                ConfirmDialog question = Question(window, "Shop");
                Assert.Equal([DatabaseWords.SignInServerTitleFirst.English, DatabaseWords.SignInServerNotClouds(DatabaseWords.SignInServerFirst(Words.Verbatim("Shop")), "Azure").English,
                    DatabaseWords.ServerLabel.English, now.English], Said(question));
                Ui.ClickButton(question, "Cancel");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);

                // Given anew on its cloud's own host, a sign-in asks nothing.
                DatabaseConnectionDialog dialog = Settings(window, "Vault");
                Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = 0;
                Ui.Settle();
                Ui.ClickButton(dialog, "Save and Connect");
                Ui.WaitFor(() => !dialog.IsVisible && !window.Database.Busy, () => window.Database.Said.English);
                int read = aws.Read.Count;
                SignsIn(window, "Vault", CloudSignInKind.AwsSecret, asks: false);
                Assert.True(aws.Read.Count > read, $"The cloud's own host was not signed in to: {window.Database.Said.English}");
            });
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(CloudHosts.Variable, null);
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "ann signed out");
            Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, azureAsked);
            Environment.SetEnvironmentVariable(AwsProfiles.EndpointVariable, awsAsked);
            File.Delete(Path.Combine(home, "config"));
        }
    }

    /// <summary>A window that keeps its state in the test's own, DB Deck showing the folder's connections.</summary>
    private MainWindow Keeping()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), () => window.Database.Said.English);
        return window;
    }

    /// <summary>The folder's settings, each PostgreSQL connection (Stock Redshift's) naming a host and port.</summary>
    private void Names(string host, int port, string? sql = null)
    {
        string server = $"Host={host};Port={port.ToString(CultureInfo.InvariantCulture)};Database=shop;Username=ann;Timeout=10";
        TestFolders.Write(folder, "appsettings.json", $$"""
            { "ConnectionStrings": { "Shop": "{{server}}", "Vault": "{{server}};Application Name=vault", "Stock": "{{server}};Server Compatibility Mode=Redshift", "Sql": "Server={{sql ?? sqlServer}};Initial Catalog=shop;Encrypt=False;Connect Timeout=10" } }
            """);
    }

    private static string At(string host, int port) => string.Create(CultureInfo.InvariantCulture, $"{host}:{port}");

    private static void Follows(MainWindow window, int port)
    {
        Ui.WaitFor(() => window.Database.Reaching(DatabaseKind.Postgres, $"tcp://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}", "shop", null) is not null, "the folder's connections followed to the server its file names");
        Ui.Settle();
    }

    private static DatabaseNode Row(MainWindow window, string name) => window.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == name);

    /// <summary>Whether a connection's row says its sign-in goes to <paramref name="server"/>, as the row words it.</summary>
    private static bool SignsInAt(MainWindow window, string name, string server) =>
        Row(window, name) is { Source: { FoundWhere: { } where } source } row
            && row.Detail.English == DatabaseWords.SignsInTo(where: DatabaseWords.Apart(where, source.Engine.Title), server: Words.Verbatim(server)).English;

    private static DatabaseConnectionDialog Settings(MainWindow window, string name)
    {
        window.DatabaseExplorer.Choose(Row(window, name));
        Assert.True(window.Perform(AppActions.DatabaseConnectionEdit), $"{name}'s settings did not open");
        Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), $"{name}'s settings");
        return window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
    }

    /// <summary>A connection given an AWS sign-in by the person, who agrees to its server where they are asked (<paramref name="asks"/>),
    /// whatever it then answers.</summary>
    private static void SignsIn(MainWindow window, string name, CloudSignInKind signIn, bool asks, string profile = "keys")
    {
        DatabaseConnectionDialog dialog = Settings(window, name);
        Field<ComboBox>(dialog, "DatabaseSignIn").SelectedIndex = (int)signIn + 1;
        ComboBox profiles = Field<ComboBox>(dialog, "DatabaseAwsProfile");
        Ui.WaitFor(() => profiles.Items.Contains(profile), "the AWS profiles listed");
        profiles.SelectedItem = profile;
        Field<TextBox>(dialog, "DatabaseAwsRegion").Text = "us-east-1";
        Field<TextBox>(dialog, "DatabaseAwsSecret").Text = "shop";
        Field<TextBox>(dialog, "DatabaseAwsCluster").Text = "analytics";
        Ui.Settle();
        Ui.ClickButton(dialog, "Save and Connect");
        Ui.WaitFor(() => !dialog.IsVisible && (!window.Database.Busy || window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible)), () => window.Database.Said.English);
        Assert.Equal(asks, window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible));
        if (asks)
        {
            Ui.ClickButton(Asked(window, name), "Send Sign-In");
            Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
        }
    }

    /// <summary>What an agent asking what a connection holds was answered, as it hears it.</summary>
    private static string Agents(MainWindow window, string name)
    {
        Task<object> reading = new PassengerTools(window).Database(connection: name);
        Ui.WaitFor(() => reading.IsCompleted, $"the agent's look at {name}");
        Assert.DoesNotContain(window.OwnedWindows, w => w.IsVisible);
        return reading.Exception?.InnerException?.Message ?? "it answered";
    }

    /// <summary>The question the person's Connect of a connection asks.</summary>
    private static ConfirmDialog Question(MainWindow window, string name)
    {
        window.DatabaseExplorer.Choose(Row(window, name));
        Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
        return Asked(window, name);
    }

    private static ConfirmDialog Asked(MainWindow window, string name)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), () => $"the question where {name}'s sign-in goes: {window.Database.Said.English}");
        return window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
    }

    /// <summary>A question's words over its answers, in the order they are read.</summary>
    private static string[] Said(ConfirmDialog question) =>
        [.. question.GetVisualDescendants().OfType<ScrollViewer>().First().GetVisualDescendants().OfType<TextBlock>().Select(t => Ui.WordsOf(t))];

    private static T Field<T>(Window dialog, string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
}
