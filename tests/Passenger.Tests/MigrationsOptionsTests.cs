using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>What dotnet ef is told in the Migrations window: EF Core 11's own options, each context's folder of
/// migrations, and the build of the configuration chosen.</summary>
public sealed class MigrationsOptionsTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>EF Core 11's dotnet-ef.json defaults, offline removal and per-context migration folders are followed by
    /// the Migrations window.</summary>
    [AvaloniaFact]
    public void Ef_core_11_options_and_per_context_migration_folders_are_followed()
    {
        fixture.PrepareEf11AndSets();
        Flow.Step(nameof(With_EF_Core_11_the_window_takes_what_dotnet_ef_json_names_and_removes_a_migration_offline),
            With_EF_Core_11_the_window_takes_what_dotnet_ef_json_names_and_removes_a_migration_offline);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Each_contexts_migrations_go_into_the_folder_given_are_listed_from_it_and_the_last_removed_from_there),
            Each_contexts_migrations_go_into_the_folder_given_are_listed_from_it_and_the_last_removed_from_there);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_migration_is_made_of_the_build_in_the_configuration_chosen_never_of_an_older_one_beside_it),
            A_migration_is_made_of_the_build_in_the_configuration_chosen_never_of_an_older_one_beside_it);
    }

    /// <summary>What is built is what the tools read: with Release chosen and a Debug build of the model as it was beside it, a
    /// migration holds what the model has since, by ef.dll alone (EF Core 10's) and by dotnet ef itself (11's, whose own
    /// defaults file names Debug), and what was listed of Debug's build is listed again (#3806).</summary>
    private void A_migration_is_made_of_the_build_in_the_configuration_chosen_never_of_an_older_one_beside_it()
    {
        foreach ((string folder, string model, string startup) in ((string, string, string)[])[(fixture.Configured, "Program.cs", "."), (fixture.Configured11, "Data/Contexts.cs", "Web")])
        {
            string code = Path.Combine(folder, model);
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.Confirm = (_, _, _) => Task.FromResult(true);
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed (status: {window.Status}; gaps: {Gaps(window)})", Slow);
            Add(window, "Initial");
            BuildConfigurationTests.Choose(window, "Release");
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed from Release's build ({window.Status}; {Gaps(window)})", Slow);
            File.WriteAllText(code, File.ReadAllText(code).Replace("    public string Name { get; set; } = \"\";\n", "    public string Name { get; set; } = \"\";\n    public int Price { get; set; }\n", StringComparison.Ordinal));
            Add(window, "AddPrice");
            string made = Assert.Single(Directory.EnumerateFiles(folder, "*_AddPrice.cs", SearchOption.AllDirectories));
            Assert.True(File.ReadAllText(made).Contains("\"Price\"", StringComparison.Ordinal), $"With Release chosen in {Path.GetFileName(folder)}, AddPrice was made of a build without the price:\n{File.ReadAllText(made)}");
            Assert.True(Directory.Exists(Path.Combine(folder, startup, "bin", "Release")), "Nothing was built in Release");
            window.Close();
        }
    }

    /// <summary>EF Core 11's dotnet ef takes its options' defaults from .config/dotnet-ef.json: of a library's two apps that
    /// can start its contexts, the window lists and adds migrations through the startup project the file names and the
    /// context it names, never the first app (which lacks the Design package dotnet ef needs) nor the first context; and
    /// with the database out of reach, Remove Last Migration removes the migration offline, never asking the database.</summary>
    private void With_EF_Core_11_the_window_takes_what_dotnet_ef_json_names_and_removes_a_migration_offline()
    {
        string folder = fixture.Ef11;
        string data = Path.Combine(folder, "Data");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        // Each dotnet ef command line the Build window shows, which the build before the next command clears.
        List<string> commands = [];
        window.BottomPanel.Build.Document.Changed += (_, _) => commands.AddRange(window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n')
            .Where(l => l.Contains("--startup-project", StringComparison.Ordinal) && !commands.Contains(l)));
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed, () => $"the migrations listed (status: {window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.Equal(("Data", "Web", "SalesContext"), (window.Migrations.Project?.Name, window.Migrations.Startup?.Name, window.Migrations.Context));

            Add(window, "Initial");
            Assert.True(File.Exists(Path.Combine(data, "Migrations", "SalesContextModelSnapshot.cs")),
                $"Add Migration made no snapshot of SalesContext: [{string.Join(", ", Directory.GetFiles(Path.Combine(data, "Migrations")).Select(Path.GetFileName))}]");
            Assert.Equal([("Initial", (bool?)null)], Rows(window));

            Tool(window, AppActions.RemoveLastMigration);
            ConfirmDialog remove = Asked<ConfirmDialog>(window, "Remove Last's question, its buttons in the order of every other question");
            Assert.Contains("could not be read", string.Join(' ', remove.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
            Ui.ClickButton(remove, "Remove");
            // Not settled: the build and model check after it are for Problems, which this does not read.
            Ui.PumpUntil(() => Rows(window).Count == 0, $"Initial removed with the database out of reach ({window.Status})", Slow);
            Assert.Empty(Directory.GetFiles(Path.Combine(data, "Migrations"), "*_Initial*.cs"));

            Assert.True(commands.Count > 0 && commands.All(c => c.Contains("Web.csproj", StringComparison.Ordinal) && !c.Contains("Api.csproj", StringComparison.Ordinal)),
                $"dotnet ef was not run through Web alone:\n{string.Join("\n", commands)}");
            Assert.Contains(commands, c => c.Contains("migrations remove", StringComparison.Ordinal) && c.Contains("--offline", StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A migration set per context, each in a folder of its own (#2047): Add Migration's output folder takes one typed
    /// and one picked inside the project, dotnet ef writing each context's migrations and snapshot there; each context's list
    /// is read from its own folder; the folder given is kept for the context and filled in again beside the folders holding
    /// its migrations, dotnet ef's own named where it is empty; and Remove Last Migration removes the last from its folder,
    /// the snapshot there kept. A folder picked outside the project is refused, saying why. The context chosen is kept with the folder.</summary>
    private void Each_contexts_migrations_go_into_the_folder_given_are_listed_from_it_and_the_last_removed_from_there()
    {
        string folder = fixture.Sets;
        string data = Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Data"));
        string settings = TestFolders.Create("migrations-sets-");
        MainWindow window = Keeping(settings, folder);
        List<string?> starts = [];
        string? picked = null;
        window.PickFolder = (_, start) =>
        {
            starts.Add(start);
            return Task.FromResult(picked);
        };
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed, () => $"the contexts listed (status: {window.Status}; gaps: {Gaps(window)})", Slow);
            MigrationsController migrations = window.Migrations;
            Assert.Equal(("Data", "Api"), (migrations.Project?.Name, migrations.Startup?.Name));
            Assert.Equal(["PostgresContext", "SqlServerContext"], migrations.Contexts.Select(c => c.Name).Order(StringComparer.Ordinal));
            migrations.ChooseContext("PostgresContext");

            AddMigrationDialog first = Open(window);
            Assert.True(first.FolderBox.Text is null or "" && first.Into == "Empty: dotnet ef's default, Data/Migrations",
                $"A context with no migrations opened Add Migration with its folder '{first.FolderBox.Text}' and the note '{first.Into}'");
            first.KeyTextInput("Initial");
            first.FolderBox.Focus();
            first.KeyTextInput("Migrations/Postgres");
            Assert.True(first.Into == "Into Data/Migrations/Postgres", $"The folder typed was taken as '{first.FolderBox.Text}', the note saying '{first.Into}'");
            Ui.ClickButton(first, "Add");
            Ui.WaitFor(() => migrations.Busy is null && Rows(window) is [("Initial", _)], () => $"PostgresContext's Initial added and listed ({window.Status})", Slow);
            Assert.True(Files(data, "Migrations/Postgres") is [.., "PostgresContextModelSnapshot.cs"] postgres && postgres.Any(f => f.EndsWith("_Initial.cs", StringComparison.Ordinal)),
                $"Data/Migrations/Postgres holds [{string.Join(", ", Files(data, "Migrations/Postgres"))}]: the migration went elsewhere");
            Assert.False(Directory.Exists(Path.Combine(data, "Migrations", "SqlServer")) || File.Exists(Path.Combine(data, "Migrations", "PostgresContextModelSnapshot.cs")),
                "PostgresContext's migration reached Migrations itself, which no output folder named");

            migrations.ChooseContext("SqlServerContext");
            AddMigrationDialog second = Open(window);
            second.KeyTextInput("Initial");
            picked = Path.Combine(folder, "Elsewhere");
            Ui.Click(second.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Browse…"));
            Assert.True(second.Problem.Contains("outside Data", StringComparison.Ordinal) && second.FolderBox.Text is null or "",
                $"A folder picked outside the project was taken as '{second.FolderBox.Text}', saying '{second.Problem}'");
            Directory.CreateDirectory(Path.Combine(data, "Migrations", "SqlServer"));
            picked = Path.Combine(data, "Migrations", "SqlServer");
            Ui.Click(second.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Browse…"));
            Assert.True(starts.All(s => s == data), $"The folder picker started in [{string.Join(", ", starts)}], not in Data's folder");
            Assert.Equal("Migrations/SqlServer", second.FolderBox.Text);
            Ui.ClickButton(second, "Add");
            Ui.WaitFor(() => migrations.Busy is null && migrations.Context == "SqlServerContext" && Rows(window) is [("Initial", _)],
                () => $"SqlServerContext's Initial added and listed ({window.Status})", Slow);
            Assert.Contains("SqlServerContextModelSnapshot.cs", Files(data, "Migrations/SqlServer"));

            // Each context's list is its own folder's.
            migrations.ChooseContext("PostgresContext");
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => migrations.Busy is null && migrations.Listed, () => $"PostgresContext listed again ({window.Status})", Slow);
            Assert.Equal([("Initial", (bool?)false)], Rows(window));

            AddMigrationDialog again = Open(window);
            Assert.True(again.FolderBox.Text == "Migrations/Postgres" && again.FolderBox.ItemsSource is IEnumerable<string> offered && offered.SequenceEqual(["Migrations/Postgres"]),
                $"Add Migration opened again with '{again.FolderBox.Text}' filled in, offering [{string.Join(", ", (again.FolderBox.ItemsSource as IEnumerable<string>) ?? [])}]: "
                + "the folder given last and the one holding the context's migrations were to be");
            again.FolderBox.Focus();
            Ui.Press(again, "meta A");
            Ui.Press(again, "BACK_SPACE");
            Assert.True(again.Into == "Empty: beside its last migration, in Data/Migrations/Postgres", $"The folder emptied left '{again.FolderBox.Text}', the note saying '{again.Into}'");
            again.NameBox.Focus();
            again.KeyTextInput("Second");
            Ui.ClickButton(again, "Add");
            Ui.WaitFor(() => migrations.Busy is null && Rows(window) is [("Initial", _), ("Second", _)], () => $"Second added and listed ({window.Status})", Slow);
            Assert.Contains(Files(data, "Migrations/Postgres"), f => f.EndsWith("_Second.cs", StringComparison.Ordinal));
            Assert.True(window.Session.MigrationFolders.Of(migrations.Project!, "PostgresContext") is null
                && window.Session.MigrationFolders.Of(migrations.Project!, "SqlServerContext") == "Migrations/SqlServer",
                "The folders kept were not the last each context was given: the next Add Migration would fill in another");

            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question"), "Remove");
            // Not settled: the build and model check after it are for Problems, which this does not read.
            Ui.PumpUntil(() => Rows(window) is [("Initial", false)], $"Second removed and the list read again ({window.Status})", Slow);
            string[] left = Files(data, "Migrations/Postgres");
            Assert.True(!left.Any(f => f.Contains("_Second", StringComparison.Ordinal)) && left.Contains("PostgresContextModelSnapshot.cs")
                && !File.ReadAllText(Path.Combine(data, "Migrations", "Postgres", "PostgresContextModelSnapshot.cs")).Contains("Second", StringComparison.Ordinal),
                $"After Remove Last Migration Data/Migrations/Postgres holds [{string.Join(", ", left)}]");

            // The context chosen is the one the folder opens on again, never the first by name: the next update changes its database (#3658).
            Ui.PumpUntil(() => migrations.Busy is null, $"the build after Remove Last Migration to end ({window.Status})", Slow);
            migrations.ChooseContext("SqlServerContext");
            window.Close();
            window = Keeping(settings, folder);
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed in the folder opened again ({window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.Equal(("SqlServerContext", "sqlserver.db"), (window.Migrations.Context, window.Migrations.Opened?.Database));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(settings);
        }
    }
}
