using System.Web;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Database;
using Passenger.Core;

namespace Passenger.Tests;

public sealed partial class DatabaseTests
{
    [AvaloniaFact]
    public void SQL_Entra_connections_authenticate_before_saving_and_test_without_saving()
    {
        using StandInEntra entra = new();
        using StandInSqlEntra sql = new(TestFolders.Create("database-sql-entra-server"));
        string? endpoint = Environment.GetEnvironmentVariable(AzureSignIn.EndpointVariable);
        Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, entra.Root);
        MainWindow window = Ui.Keeping(TestFolders.Create("database-sql-entra-ui"),
            PathNames.Canonical(TestFolders.Create("database-sql-entra-settings")));
        try
        {
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "all accounts signed out");
            DatabaseConnectionDialog dialog = Ask();
            Flow.Step("Test Connection waits for SQL's tenant and SQL scope, then stays open without saving", () =>
            {
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionTest"), settle: false);
                Uri page = Page(1);
                Assert.Contains(StandInSqlEntra.Tenant, page.AbsolutePath, StringComparison.Ordinal);
                string? scope = HttpUtility.ParseQueryString(page.Query)["scope"];
                Assert.Contains(AzureSignIn.AzureSql, scope, StringComparison.Ordinal);
                Assert.DoesNotContain(AzureSignIn.ResourceManager, scope, StringComparison.Ordinal);
                Assert.True(dialog.IsVisible);
                Assert.Empty(window.Database.Sources);
                Assert.Empty(sql.Tokens);
                Assert.False(Field<Button>(dialog, "DatabaseEntraSignIn").IsEnabled);
                Assert.Equal(DatabaseWords.SignInOnPage.English, Said(dialog, "DatabaseConnectionProgress"));
                // Nothing waits at the server while the person signs in, so no time limit of the connection's runs out on them.
                Ui.PumpUntil(() => sql.Open == 0, "the login that needed a sign-in closed while its page is open");
                Approve(page);
                Finished(dialog);
                Assert.Equal(DatabaseWords.ConnectedTo("Local SQL").English,
                    Ui.WordsOf(Field<TextBlock>(dialog, "DatabaseConnectionProgress")));
                Assert.Equal([StandInEntra.TokenOf("ann", "sql")], sql.Tokens);
                Assert.Contains((StandInEntra.AccountOf("ann"), StandInSqlEntra.Tenant, "sql"), entra.Issued);
                Assert.DoesNotContain(entra.Issued, issued => issued.Service == "arm");
                Assert.True(dialog.IsVisible);
                Assert.Empty(window.Database.Sources);
            });
            Flow.Step("a server naming another service is given Azure SQL's token alone, asked silently", () =>
            {
                sql.NamedResource = "https://management.azure.com/";
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionTest"));
                Finished(dialog);
                Assert.DoesNotContain(entra.Issued, issued => issued.Service == "arm");
                Assert.All(sql.Tokens, token => Assert.Equal(StandInEntra.TokenOf("ann", "sql"), token));
                Assert.Equal(2, sql.Tokens.Count);
                Assert.Single(window.Browsed);
                sql.NamedResource = StandInSqlEntra.AzureSql;
            });
            Flow.Step("a server rejecting the acquired token keeps Connect open and saves nothing", () =>
            {
                sql.RejectLogin = true;
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Finished(dialog);
                Assert.True(dialog.IsVisible);
                Assert.True(Field<TextBlock>(dialog, "DatabaseConnectionError").IsVisible);
                Assert.Contains("Login failed", Ui.WordsOf(Field<TextBlock>(dialog, "DatabaseConnectionError")), StringComparison.OrdinalIgnoreCase);
                Assert.Empty(window.Database.Sources);
                Assert.Equal(3, sql.Tokens.Count);
                Assert.Single(window.Browsed);
                sql.RejectLogin = false;
            });
            Flow.Step("Connect authenticates silently with the saved account before saving the connection", () =>
            {
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"));
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(source => source.Name == "Local SQL"),
                    () => window.Database.Said.English);
                Assert.False(dialog.IsVisible);
                Assert.True(sql.Tokens.Count >= 4);
                Assert.Single(window.Browsed);
                Assert.Single(window.Database.Sources);
            });
            Flow.Step("the saved connection's SQL console reconnects silently through the production database path", () =>
            {
                window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(row => row.Kind == DatabaseNodeKind.Connection && row.Source.Name == "Local SQL"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.Settle();
                Assert.True(window.EditorArea.ActiveGroup.Console?.Console is not null,
                    $"Local SQL's console did not open: active {window.EditorArea.Active?.Path}, language {window.EditorArea.Active?.Language}, "
                    + $"bound {window.Database.ConsoleOf(window.EditorArea.Active?.Path ?? string.Empty)?.Connection}, "
                    + $"popup {window.Popup}, dialogs {string.Join(", ", window.OwnedWindows.Where(owned => owned.IsVisible).Select(owned => owned.Title))}, "
                    + $"busy {window.Database.Busy}, status {window.Status}");
                int tokens = sql.Tokens.Count;
                Run(window, "SELECT 1");
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Assert.Single(console.Results);
                Assert.Null(console.Results[0].Error);
                Assert.True(sql.Tokens.Count > tokens, "The console did not authenticate a new SQL connection");
                Assert.Single(window.Browsed);
            });
            Flow.Step("a console's run whose account has to sign in again opens the page and goes on once the person has", () =>
            {
                const string Other = "02bb0000-0000-4000-8000-000000000002";
                int tokens = sql.Tokens.Count;
                entra.RequireInteraction = true;
                sql.NamedTenant = Other;
                Run(window, "SELECT 1", settle: false);
                Uri page = Page(2);
                Assert.Contains(Other, page.AbsolutePath, StringComparison.Ordinal);
                Approve(page);
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !console.Running && !window.Database.Busy, () => console.Said.English);
                Assert.Null(Assert.Single(console.Results).Error);
                Assert.True(sql.Tokens.Count > tokens, "The console's run did not go on with the token of the new sign-in");
                entra.RequireInteraction = false;
                sql.NamedTenant = StandInSqlEntra.Tenant;
            });
            Flow.Step("Cancel closes a dialog waiting for browser authentication without saving or sending a SQL token", () =>
            {
                Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "the saved account forgotten");
                int tokens = sql.Tokens.Count;
                dialog = Ask();
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionConnect"), settle: false);
                Page(3);
                // Its page closed unanswered, the sign-in is asked for again rather than the form given up.
                Ui.Click(Field<Button>(dialog, "DatabaseConnectionTest"), settle: false);
                Page(4);
                Ui.ClickButton(dialog, "Cancel");
                Ui.Settle();
                Assert.False(dialog.IsVisible);
                Assert.Equal(tokens, sql.Tokens.Count);
                Assert.Single(window.Database.Sources);
            });
            Flow.Step("an agent's input into the connection dialog, or its SQL console run, that needs a sign-in is refused without browsing", () =>
            {
                int tokens = sql.Tokens.Count;
                dialog = Ask();
                AgentAsks.Input(() => Ui.Click(Field<Button>(dialog, "DatabaseConnectionTest")));
                Finished(dialog);
                Assert.Equal(Refusals.AzureSignInNeeded(null).English, Said(dialog, "DatabaseConnectionError"));
                Ui.ClickButton(dialog, "Cancel");
                Replace(window, "SELECT 2");
                Assert.Null(AgentAsks.Input(() => Assert.True(window.Perform(AppActions.DatabaseRun), "The agent's Run Statement did not run")));
                SqlConsole console = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !console.Running && !window.Database.Busy, () => console.Said.English);
                Assert.Equal(Refusals.AzureSignInNeeded(null).English, console.Said.English);
                Assert.Equal(tokens, sql.Tokens.Count);
                Assert.Equal(4, window.Browsed.Count);
            });
            Flow.Step("signing in on the page as another account than the connection's is refused, that account not kept", () =>
            {
                AzureSignInNeededException refused = Assert.Throws<AzureSignInNeededException>(() => Ui.Await(Waiting.Apart(() => AzureSignIn.SignInAsync(
                    StandInEntra.AccountOf("ann"), null, AzureSignIn.AzureSql,
                    page => IdeErrors.Observe(Waiting.Apart(() => StandInEntra.ApproveAsync(page, "bob"))), _ => { }, TestContext.Current.CancellationToken)), "the sign-in as bob"));
                Assert.Equal(StandInEntra.AccountOf("ann"), refused.Account);
                Assert.Empty(Ui.Await(Waiting.Apart(AzureSignIn.AccountsAsync), "the accounts signed in"));
            });
            Flow.Step("a dialog with no browser keeps Sign In disabled after Test Connection refuses", () =>
            {
                DatabaseConnectionDialog disabled = new(window.Folder!);
                Task<DatabaseSource?> result = disabled.ShowDialog<DatabaseSource?>(window);
                try
                {
                    Field<ComboBox>(disabled, "DatabaseProvider").SelectedIndex = (int)DatabaseKind.SqlServer;
                    Field<TextBox>(disabled, "DatabaseConnectionString").Text = sql.ConnectionString;
                    Field<ComboBox>(disabled, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
                    Ui.Settle();
                    Assert.False(Field<Button>(disabled, "DatabaseEntraSignIn").IsEnabled);
                    Ui.Click(Field<Button>(disabled, "DatabaseConnectionTest"));
                    Finished(disabled);
                    Assert.True(disabled.IsVisible);
                    Assert.False(Field<Button>(disabled, "DatabaseEntraSignIn").IsEnabled);
                    Assert.True(Field<TextBlock>(disabled, "DatabaseConnectionError").IsVisible);
                    Assert.Equal(4, window.Browsed.Count);
                    Assert.Single(window.Database.Sources);
                    Ui.ClickButton(disabled, "Cancel");
                    Assert.Null(Ui.Await(result, "the dialog canceled"));
                }
                finally
                {
                    disabled.Close();
                }
            });
        }
        finally
        {
            window.Close();
            Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "the test's accounts forgotten");
            Environment.SetEnvironmentVariable(AzureSignIn.EndpointVariable, endpoint);
        }

        DatabaseConnectionDialog Ask()
        {
            Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
            Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(asked => asked.IsVisible), "the connection dialog");
            DatabaseConnectionDialog asked = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(asked => asked.IsVisible);
            Field<ComboBox>(asked, "DatabaseProvider").SelectedIndex = (int)DatabaseKind.SqlServer;
            Field<TextBox>(asked, "DatabaseConnectionName").Text = "Local SQL";
            Field<TextBox>(asked, "DatabaseName").Text = "shop";
            Field<TextBox>(asked, "DatabaseConnectionString").Text = sql.ConnectionString;
            Field<ComboBox>(asked, "DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
            // The server's tenant must override a different tenant entered in the form.
            Field<TextBox>(asked, "DatabaseEntraTenant").Text = StandInEntra.Tenant;
            Ui.Settle();
            return asked;
        }

        Uri Page(int count)
        {
            Ui.PumpUntil(() => window.Browsed.Count == count, "SQL's browser sign-in page");
            return window.Browsed[^1];
        }

        static void Approve(Uri page) => Ui.Await(Waiting.Apart(() => StandInEntra.ApproveAsync(page, "ann")), "SQL sign-in approved");
    }

    private static void Finished(DatabaseConnectionDialog dialog) =>
        Ui.WaitFor(() => Field<Button>(dialog, "DatabaseConnectionTest").IsEnabled && Said(dialog, "DatabaseConnectionProgress") != DatabaseWords.SignInOnPage.English,
            () => Said(dialog, "DatabaseConnectionProgress") + " " + Said(dialog, "DatabaseConnectionError"));

    private static string Said(DatabaseConnectionDialog dialog, string name)
    {
        TextBlock field = Field<TextBlock>(dialog, name);
        return field.Text is null ? string.Empty : Ui.WordsOf(field);
    }
}
