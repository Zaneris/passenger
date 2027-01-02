using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.App.Migrations;
using Passenger.App.State;
using Passenger.App;

namespace Passenger.Tests;

/// <summary>An agent's migrations, through the tools it has: the Migrations actions by ide_action with what they would ask the
/// person as input, answering the context's migrations; and what keeps dotnet ef from working refused with its fixes, which
/// code_fixes lists on the startup project's file and code_apply_fix makes.</summary>
[Collection(Beside.Name)]
public sealed class McpMigrationsTests : McpRig
{
    /// <summary>An agent's migrations as one flow, each step one test's check in an instance of its own: what dotnet ef
    /// lacks fixed through code actions, then a migration added and applied, Add Migration taking its output folder and
    /// keeping it for the context, the environment chosen by name and one naming none refused, an update of one EF Core
    /// package moving the set saying which provider it left, and a call given up stopping alone while the run goes
    /// on.</summary>
    [Fact]
    public async Task An_agents_migrations_run_dotnet_ef_as_the_window_does_fixing_what_it_lacks_and_stopping_one_call_alone()
    {
        ShopApp.EnsureFeeds();
        await Flow.ApartAllAsync(3, () => new McpMigrationsTests(),
            ("an agent fixes what dotnet ef lacks through code actions then adds and applies a migration", t => t.An_agent_fixes_what_dotnet_ef_lacks_through_code_actions_then_adds_and_applies_a_migration()),
            ("an agents Add Migration takes its output folder after its name and keeps it for the context", t => t.An_agents_Add_Migration_takes_its_output_folder_after_its_name_and_keeps_it_for_the_context()),
            ("an agents removal of a migration before any listing is taken back whole by Undo", t => t.An_agents_removal_of_a_migration_before_any_listing_is_taken_back_whole_by_Undo()),
            ("an agent chooses the environment dotnet ef runs in by name and one that names none is refused", t => t.An_agent_chooses_the_environment_dotnet_ef_runs_in_by_name_and_one_that_names_none_is_refused()),
            ("an agent giving up on a migrations call stops that call alone and the run under way goes on", t => t.An_agent_giving_up_on_a_migrations_call_stops_that_call_alone_and_the_run_under_way_goes_on()),
            ("an agents update of one of EF Cores packages moves the set and says which provider it left behind", t => t.An_agents_update_of_one_of_EF_Cores_packages_moves_the_set_and_says_which_provider_it_left_behind()));
    }

    private async Task An_agent_fixes_what_dotnet_ef_lacks_through_code_actions_then_adds_and_applies_a_migration()
    {
        string folder = await ShopApp.MakeAsync(design: false, tool: null);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        CallToolResult refused = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Initial" });
        string said = Text(refused);
        Assert.True(refused.IsError == true && said.Contains("dotnet ef is not installed here", StringComparison.Ordinal)
            && said.Contains("code_fixes on Shop.csproj:1:1", StringComparison.Ordinal), $"Add Migration with no tool answered: {said}");

        string pin = $"Pin the Local dotnet-ef to {ShopApp.Version}";
        string design = $"Add Microsoft.EntityFrameworkCore.Design {ShopApp.Version}";
        string[] offered = [.. (await Call(client, McpTools.CodeFixes, new() { ["path"] = "Shop.csproj", ["line"] = 1, ["column"] = 1 })).EnumerateArray().Select(a => a.GetString()!)];
        Assert.Contains($"{pin} [quickfix]", offered);
        Assert.Contains($"{design} [quickfix]", offered);
        Assert.Contains("dotnet-tools.json", Text(await Call(client, McpTools.CodeApplyFix, new() { ["path"] = "Shop.csproj", ["line"] = 1, ["column"] = 1, ["title"] = pin })),
            StringComparison.Ordinal);
        Assert.Contains("Shop.csproj", Text(await Call(client, McpTools.CodeApplyFix, new() { ["path"] = "Shop.csproj", ["line"] = 1, ["column"] = 1, ["title"] = design })),
            StringComparison.Ordinal);

        string added = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Initial" }));
        Assert.True(added.Contains("Added migration Initial", StringComparison.Ordinal) && added.Contains("_Initial: pending", StringComparison.Ordinal),
            $"Add Migration answered: {added}");
        string updated = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.UpdateDatabase }));
        Assert.Contains("_Initial: applied", updated, StringComparison.Ordinal);

        // The context's database, read alone: what it holds, a table, a query's rows; a statement changing anything refused.
        string opened = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsDatabase }));
        Assert.True(opened.Contains("ShopContext's migrations use Shop", StringComparison.Ordinal), $"Open ShopContext's Database answered: {opened}");
        JsonElement shop = Assert.Single((await Call(client, McpTools.DatabaseRead)).GetProperty("connections").EnumerateArray(), c => c.GetProperty("name").GetString() == "Shop");
        Assert.Equal(("SQLite", "shop.db"), (shop.GetProperty("kind").GetString(), shop.GetProperty("database").GetString()));
        Assert.Contains("Products", (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop" })).GetProperty("schemas")[0].GetProperty("tables").EnumerateArray()
            .Select(t => t.GetString()));
        JsonElement products = await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop", ["table"] = "Products" });
        Assert.Equal(["Id", "Name"], products.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()));
        JsonElement counted = (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop", ["sql"] = "SELECT count(*) AS n FROM \"Products\"" }))[0];
        Assert.Equal("0", counted.GetProperty("sets")[0].GetProperty("rows")[0][0].GetString());
        foreach ((string statement, string why) in new[] { ("DELETE FROM \"Products\"", "changes data"), ("DROP TABLE \"Products\"", "changes the schema"), ("BEGIN", "begins or ends a transaction") })
        {
            CallToolResult refusedWrite = await Result(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop", ["sql"] = $"SELECT 1; {statement}" });
            Assert.True(refusedWrite.IsError == true && Text(refusedWrite).Contains($"{statement}\" {why}: an agent's database queries only read", StringComparison.Ordinal),
                $"{statement} answered: {Text(refusedWrite)}");
        }
        Assert.Contains("Products", (await Call(client, McpTools.DatabaseRead, new() { ["connection"] = "Shop" })).GetProperty("schemas")[0].GetProperty("tables").EnumerateArray()
            .Select(t => t.GetString()));
        CallToolResult nameless = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration });
        Assert.True(nameless.IsError == true && Text(nameless).Contains("takes the migration's name as input", StringComparison.Ordinal),
            $"Add Migration with no name answered: {Text(nameless)}");
        string script = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.ScriptMigrations, ["input"] = "..Initial" }));
        string file = script.Split(" into ", 2)[1].Split('\n')[0];
        Assert.Contains("CREATE TABLE \"Products\"", File.ReadAllText(file), StringComparison.Ordinal);
    }

    /// <summary>An agent's Add Migration takes the folder its files go in after the migration's name, as the window's question
    /// does, from the project's: kept for the context, so one given no folder goes there too, the answer naming where each
    /// went and the folders holding the context's migrations; a folder outside the project refused, saying why.</summary>
    private async Task An_agents_Add_Migration_takes_its_output_folder_after_its_name_and_keeps_it_for_the_context()
    {
        string folder = await ShopApp.MakeAsync(design: true, tool: ShopApp.Version);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        string added = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Initial Data/Migrations" }));
        // Asked before any listing, it lists the context first, so its answer names it.
        Assert.True(added.StartsWith("Added migration Initial to ShopContext, in Shop/Data/Migrations\nShopContext of Shop", StringComparison.Ordinal)
            && added.Contains("1 migration in Data/Migrations; Add Migration's output folder Data/Migrations", StringComparison.Ordinal), $"Add Migration into Data/Migrations answered: {added}");
        Assert.Single(Directory.GetFiles(Path.Combine(folder, "Data", "Migrations"), "*_Initial.cs"));
        string again = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Second" }));
        Assert.True(again.Contains("Added migration Second to ShopContext, in Shop/Data/Migrations\n", StringComparison.Ordinal),
            $"Add Migration given no folder after one given Data/Migrations answered: {again}");
        Assert.False(Directory.Exists(Path.Combine(folder, "Migrations")), "A migration given no folder went to dotnet ef's default, not the folder kept for its context");
        // Built, so an app run since may have migrated: Undo with the database unread says so to the agent, whom nothing is asked of (#3669).
        Assert.Contains("_Second: pending", Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsRefresh })), StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(folder, "shop.db"), new string('x', 4096));
        string undone = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = Passenger.Editor.EditorActions.Undo }));
        Assert.True(undone.Contains(Passenger.App.Editors.EditorWords.Undone(MigrationsWords.AddCommand("Second")).English, StringComparison.Ordinal)
            && undone.Contains(MigrationsController.UnreadTold("Second"), StringComparison.Ordinal), $"Undo of a migration with the database unread answered: {undone}");
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, "Data", "Migrations"), "*_Second*.cs"));
        CallToolResult outside = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Third ../Elsewhere" });
        Assert.True(outside.IsError == true && Text(outside).Contains("../Elsewhere is outside Shop", StringComparison.Ordinal), $"Add Migration into ../Elsewhere answered: {Text(outside)}");
    }

    /// <summary>An agent's Remove Last Migration as the first thing asked of a Passenger deletes the migration's files, and Undo
    /// brings them and the snapshot back (#3986).</summary>
    private async Task An_agents_removal_of_a_migration_before_any_listing_is_taken_back_whole_by_Undo()
    {
        string folder = await ShopApp.MakeAsync(design: true, tool: ShopApp.Version);
        await using (McpClient first = await Start(["--mcp", folder], languageServer: false))
        {
            await Call(first, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Initial" });
        }
        Dictionary<string, string> Written() => Directory.GetFiles(Path.Combine(folder, "Migrations")).ToDictionary(f => Path.GetFileName(f), File.ReadAllText, StringComparer.Ordinal);
        Dictionary<string, string> made = Written();
        Assert.Equal(3, made.Count);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.RemoveLastMigration });
        Assert.True(!Directory.Exists(Path.Combine(folder, "Migrations")) || Written().Count == 0, "Remove Last Migration left the migration's files");
        string undone = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = Passenger.Editor.EditorActions.Undo }));
        Assert.True(Directory.Exists(Path.Combine(folder, "Migrations")) && Written().OrderBy(f => f.Key, StringComparer.Ordinal).SequenceEqual(made.OrderBy(f => f.Key, StringComparer.Ordinal)),
            $"Undo of the removal did not bring the migration back as it was: {undone}");
    }

    /// <summary>An agent's choice of the environment dotnet ef runs in, by ide_action with its name as input: none answers
    /// the one in force and those offered, a name chooses it for every command after, and one that names no environment is
    /// refused saying why. Outside Development it updates a database by naming it, and never one the person marked.</summary>
    private async Task An_agent_chooses_the_environment_dotnet_ef_runs_in_by_name_and_one_that_names_none_is_refused()
    {
        string folder = await ShopApp.MakeAsync(design: true, tool: ShopApp.Version);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);

        // Open Context's Database asked before any listing lists the contexts first, so it knows the one it opens.
        string opened = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsDatabase }));
        Assert.True(opened.Contains("ShopContext's migrations use Shop", StringComparison.Ordinal), $"Open Context's Database before any listing answered: {opened}");
        string environments = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsEnvironment }));
        Assert.True(environments.Contains("Offered: Development;", StringComparison.Ordinal) && environments.Contains("started from Shop in Development (the default)", StringComparison.Ordinal),
            $"The environment action with no input answered: {environments}");
        string staging = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsEnvironment, ["input"] = "Staging" }));
        Assert.True(staging.StartsWith("dotnet ef runs Shop in Staging\n", StringComparison.Ordinal) && staging.Contains("started from Shop in Staging:", StringComparison.Ordinal),
            $"Choosing Staging answered: {staging}");
        Assert.Contains("started from Shop in Staging:", Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsRefresh })), StringComparison.Ordinal);
        // What a person is asked before Staging's database is changed, an agent answers by naming the database.
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Initial" });
        CallToolResult unasked = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.UpdateDatabase });
        Assert.True(unasked.IsError == true && Text(unasked).Contains(MigrationsWords.AgentNames(Passenger.Core.Words.Code(MigrationsController.Latest), "shop.db").English, StringComparison.Ordinal)
            && Text(unasked).Contains("_Initial: pending", StringComparison.Ordinal), $"Update Database in Staging answered: {Text(unasked)}");
        Assert.Contains("_Initial: applied", Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.UpdateDatabase, ["input"] = "latest shop.db" })), StringComparison.Ordinal);
        // One the person marked is theirs to update, whatever the agent names; the SQL for it is still made.
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.AddMigration, ["input"] = "Second" });
        TestFolders.Write(ProjectState.FolderOf(OwnState, Passenger.Core.PathNames.Canonical(folder)), ProjectState.DatabaseFile, new System.Text.Json.Nodes.JsonObject
        {
            ["version"] = 1,
            ["connections"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(), ["name"] = "Live", ["kind"] = nameof(Passenger.App.Database.DatabaseKind.Sqlite),
                ["connectionString"] = $"Data Source={Path.Combine(folder, "shop.db")}", ["mark"] = nameof(Passenger.App.Database.DatabaseMark.Production),
            }),
        }.ToJsonString());
        foreach (string input in (string[])["latest shop.db", "0 shop.db"])
        {
            CallToolResult marked = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.UpdateDatabase, ["input"] = input });
            Assert.True(marked.IsError == true && Text(marked).Contains(AppActions.ScriptMigrations, StringComparison.Ordinal) && Text(marked).Contains("_Initial: applied", StringComparison.Ordinal)
                && Text(marked).Contains("_Second: pending", StringComparison.Ordinal), $"Update Database with \"{input}\" on a database marked production answered: {Text(marked)}");
        }
        Assert.Contains(".sql", Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.ScriptMigrations })), StringComparison.Ordinal);
        CallToolResult unnamed = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsEnvironment, ["input"] = "Staging Two" });
        Assert.True(unnamed.IsError == true && Text(unnamed).Contains("\"Staging Two\" names no environment", StringComparison.Ordinal), $"A name with a space answered: {Text(unnamed)}");
    }

    /// <summary>An agent's nuget_install of one of EF Core's packages is never asked about: it moves the project's others with
    /// it, as the window's update does, and leaves the provider it leaves behind as it was, its answer naming what moved and
    /// the provider's version that supports the EF Core asked.</summary>
    private async Task An_agents_update_of_one_of_EF_Cores_packages_moves_the_set_and_says_which_provider_it_left_behind()
    {
        string folder = await ShopApp.MakeAsync(design: true, tool: null, provider: "1.0.0",
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("2.0.0", $"[{ShopApp.Version}]")], ef: ShopApp.Older, relational: true);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        const string Sqlite = "Microsoft.EntityFrameworkCore.Sqlite";
        JsonElement installed = await Call(client, McpTools.NugetInstall, new() { ["project"] = "Shop", ["id"] = Sqlite, ["version"] = ShopApp.Version });
        string[] with = installed.TryGetProperty("with", out JsonElement moved) && moved.ValueKind == JsonValueKind.Array ? [.. moved.EnumerateArray().Select(m => m.GetString()!)] : [];
        Assert.True(with.Order(StringComparer.Ordinal).SequenceEqual([$"Microsoft.EntityFrameworkCore.Design {ShopApp.Version}", $"Microsoft.EntityFrameworkCore.Relational {ShopApp.Version}"]),
            $"nuget_install of {Sqlite} answered that [{string.Join(", ", with)}] moved with it, not the rest of EF Core's set: {installed}");
        string said = installed.TryGetProperty("said", out JsonElement words) ? words.GetString() ?? string.Empty : string.Empty;
        Assert.True(said.Contains($"{ShopApp.Provider} 1.0.0 left behind, supporting EF Core {ShopApp.Older}: {ShopApp.Provider} 2.0.0 supports EF Core {ShopApp.Version}", StringComparison.Ordinal),
            $"nuget_install's answer does not tell the agent the provider it left behind and the version of it that fits: {installed}");
        string project = File.ReadAllText(Path.Combine(folder, "Shop.csproj"));
        Assert.True(project.Contains($"Include=\"{Sqlite}\" Version=\"{ShopApp.Version}\"", StringComparison.Ordinal)
            && project.Contains($"Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{ShopApp.Version}\"", StringComparison.Ordinal)
            && project.Contains($"Include=\"{ShopApp.Provider}\" Version=\"1.0.0\"", StringComparison.Ordinal),
            $"nuget_install left the project's EF Core set at two versions, or moved the provider no one asked to move:\n{project}");
    }

    /// <summary>An agent giving up on a Migrations call held behind a run's build stops that call alone: the run whose
    /// build it waits behind goes on, built and run once its hold is let go.</summary>
    private async Task An_agent_giving_up_on_a_migrations_call_stops_that_call_alone_and_the_run_under_way_goes_on()
    {
        string folder = await ShopApp.MakeAsync(design: true, tool: ShopApp.Version);
        string held = Path.Combine(folder, "held");
        string released = Path.Combine(folder, "released");
        File.WriteAllText(Path.Combine(folder, "Program.cs"), """
            using Microsoft.EntityFrameworkCore;

            Console.WriteLine("the shop ran");

            public sealed class Product
            {
                public int Id { get; set; }
            }

            public sealed class ShopContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite("Data Source=shop.db");
            }

            """);
        // Every real build waits at its compile, saying so, until the test lets it go.
        File.WriteAllText(Path.Combine(folder, "Directory.Build.targets"), """
            <Project>
              <Target Name="Hold" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' != 'true' and !Exists('$(MSBuildThisFileDirectory)released')">
                <Exec Condition="'$(OS)' != 'Windows_NT'" WorkingDirectory="$(MSBuildThisFileDirectory)" Command="echo held &gt; held; while [ ! -f released ]; do sleep 0.1; done" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" WorkingDirectory="$(MSBuildThisFileDirectory)"
                      Command="powershell -NoProfile -Command &quot;Set-Content held held; while (-not (Test-Path released)) { Start-Sleep -Milliseconds 100 }&quot;" />
              </Target>
            </Project>
            """);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        Task<CallToolResult> running = Result(client, McpTools.RunStart, new() { ["hotReload"] = false, ["waitSeconds"] = 60 });
        try
        {
            Assert.True(await Waiting.UntilAsync(() => File.Exists(held) || running.IsCompleted, TimeSpan.FromMinutes(2), TestContext.Current.CancellationToken) && !running.IsCompleted,
                $"The agent's run never reached its build's hold: {(running.IsCompleted ? Text(await running) : "it is still under way")}{Said()}");

            using CancellationTokenSource giveUp = new();
            Heard heard = new();
            await using IAsyncDisposable hearing = Heard.All(client, heard);
            Task<CallToolResult> listing = CallGivingUp(client, McpTools.IdeAction, new() { ["action"] = AppActions.MigrationsRefresh }, giveUp.Token, progress: true);
            Assert.True(await Waiting.UntilAsync(() => heard.Told.Any(t => t.Message?.Contains("Waiting for the build under way to end", StringComparison.Ordinal) == true)
                || listing.IsCompleted, TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken) && !listing.IsCompleted,
                $"The Migrations call never said it waits behind the run's build: it was told {heard}{(listing.IsCompleted ? $", and answered {Text(await listing)}" : string.Empty)}{Said()}");
            await giveUp.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listing);

            Assert.False(await Waiting.UntilAsync(() => running.IsCompleted, TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken),
                $"Giving up on the Migrations call ended the run whose build it waited behind: {(running.IsCompleted ? Text(await running) : string.Empty)}{Said()}");
        }
        finally
        {
            File.WriteAllText(released, "released\n");
        }
        CallToolResult ran = await running;
        Assert.True(ran.IsError != true && Text(ran).Contains("the shop ran", StringComparison.Ordinal),
            $"The run the given-up Migrations call waited behind answered, once let go: {Text(ran)}{Said()}");
    }
}
