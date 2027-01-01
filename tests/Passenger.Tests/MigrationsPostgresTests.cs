using System.Globalization;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;

namespace Passenger.Tests;

/// <summary>The Migrations window against the database a compose run uses: a web app's Postgres, which the app reaches by
/// its service's name inside the run, updated by dotnet ef at the port Compose published it on, as this machine reaches it,
/// its password in none of the command lines Passenger ran nor in the IDE's log; and the run's Redis, its password holding a
/// comma, opened in DB Deck. Skipped, saying why, without a Linux engine or the Postgres or Redis image, which it
/// never pulls.</summary>
public sealed class MigrationsPostgresTests
{
    private const string Postgres = "postgres:17-alpine";

    /// <summary>The run's cache, signed in to by a password a Redis configuration string cannot carry, its comma ending a value.</summary>
    private const string Redis = "redis:8.2.11-alpine";

    private const string CachePassword = "pa,ss;w=rd";

    /// <summary>The database's password, in the connection string the run gives web.</summary>
    private const string Password = "sesame-4c1d";

    [AvaloniaFact]
    public void A_compose_runs_Postgres_is_updated_at_the_port_Compose_published_it_on()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(Docker.Said("image", "inspect", Postgres) is null, $"The engine lacks {Postgres}, which this test never pulls: pull it to run the test");
        Assert.SkipWhen(Docker.Said("image", "inspect", Redis) is null, $"The engine lacks {Redis}, which this test never pulls: pull it to run the test");
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}efpg";
        string folder = Make(project);
        List<string> ran = [];
        EventHandler<Passenger.Core.ChildStart> heard = (_, child) =>
        {
            lock (ran)
            {
                ran.Add(child.Command);
            }
        };
        Passenger.Core.ChildProcesses.Started += heard;
        MainWindow window = ContainerRunsTests.Open(folder);
        window.ApplySettings(window.Settings with { LogEveryProgram = true });
        try
        {
            // DB Deck, shown before the run, finds the run's database as it comes up, with no Refresh.
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
            Assert.DoesNotContain(window.Database.Sources, s => s.Found?.Contains("running service", StringComparison.Ordinal) == true);
            RunConfiguration compose = window.Configurations.First(c => c.Kind == RunKind.Compose);
            Assert.True(window.SelectConfiguration(compose.Name));
            string? refused = Ui.Await(window.RunAsync(), "the compose run to come up", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");

            // A new database, whose history table EF does not find, has no migration applied.
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Perform(AppActions.MigrationsRefresh), "Refresh Migrations to run");
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && window.Migrations.Database is not null,
                () => $"the migrations listed against the run's Postgres ({Said(window)})", TimeSpan.FromMinutes(2));
            Assert.Equal("db at localhost:" + Published(project), window.Migrations.Database!.English.Split(',')[0]);
            // What Update Database changes is named by the server's own port, never by the service only the containers reach.
            Assert.True(window.Migrations.Opened is { Database: "shop", Here: true } opened && opened.At == "localhost:" + Published(project),
                $"The database the migrations go to is said to be {window.Migrations.Opened}");

            window.Migrations.ChooseContext("ShopContext");
            Ui.Click(window.MigrationsView.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == AppActions.AddMigration && !b.Classes.Contains(StyleClasses.Link)), settle: false);
            Ui.WaitFor(() => window.OwnedWindows.OfType<Passenger.App.Migrations.AddMigrationDialog>().Any(d => d.IsVisible), "Add Migration's question");
            Passenger.App.Migrations.AddMigrationDialog named = window.OwnedWindows.OfType<Passenger.App.Migrations.AddMigrationDialog>().Single(d => d.IsVisible);
            named.KeyTextInput("Initial");
            Ui.ClickButton(named, "Add");
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Migrations.Any(m => m.Name == "Initial"), () => $"Initial added ({Said(window)})",
                TimeSpan.FromMinutes(2));

            Assert.True(window.Perform(AppActions.UpdateDatabase), "Update Database did not run");
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Migrations is [{ Applied: true }], () => $"Initial applied to the run's Postgres ({Said(window)})",
                TimeSpan.FromMinutes(2));
            string applied = Docker.Run("compose", "-p", project, "exec", "-T", "db", "psql", "-U", "postgres", "-d", "shop", "-tAc", "select \"MigrationId\" from \"__EFMigrationsHistory\"");
            Assert.EndsWith("_Initial", applied.Trim(), StringComparison.Ordinal);

            // DB Deck finds the running service's database, opening it only as asked, down to the migrated table.
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Found?.Contains("running service", StringComparison.Ordinal) == true),
                () => $"the run's database among the connections: {string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} {s.Found}"))} ({window.Database.Said})");
            Passenger.App.Database.DatabaseSource found = Assert.Single(window.Database.Sources, s => s.Found?.Contains("running service", StringComparison.Ordinal) == true
                && s.Database == "shop");
            Assert.False(window.Database.IsConnected(found));
            foreach (string row in (string[])[found.Name, "shop", "public", "Tables", "Products", "Columns"])
            {
                DatabaseTests.Open(window, row);
            }
            Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == Passenger.App.Database.DatabaseNodeKind.Column && r.Title == "Id"
                && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
            // The run's other database, which no project uses, is listed too, by its service and as its image's variables make it.
            Passenger.App.Database.DatabaseSource reports = Assert.Single(window.Database.Sources, s => s.Found?.EndsWith("running service reports", StringComparison.Ordinal) == true);
            Assert.Equal(("reports", Passenger.App.Database.DatabaseKind.Postgres, "reports"), (reports.Name, reports.Kind, reports.Database));
            DatabaseTests.Open(window, reports.Name);
            Assert.Contains(window.DatabaseExplorer.Rows, r => r.Kind == Passenger.App.Database.DatabaseNodeKind.Database && r.Title == "reports");
            // Its Redis, whose password holds a comma, opens signed in by the password whole.
            Passenger.App.Database.DatabaseSource cache = Assert.Single(window.Database.Sources, s => s.Found?.EndsWith("running service cache", StringComparison.Ordinal) == true);
            Assert.Equal(Passenger.App.Database.DatabaseKind.Redis, cache.Kind);
            DatabaseTests.Open(window, cache.Name);
            Assert.True(window.DatabaseExplorer.Rows.Any(r => r.Kind == Passenger.App.Database.DatabaseNodeKind.Database && r.Title == "db0"),
                $"The run's Redis did not open: {window.Database.Said}");
            Assert.DoesNotContain(CachePassword, window.Database.Said.English, StringComparison.Ordinal);
            Assert.DoesNotContain(Password, window.Database.Said.English, StringComparison.Ordinal);

            // The connection string goes to dotnet ef through the environment, never a command line any process can read.
            string[] commands;
            lock (ran)
            {
                commands = [.. ran];
            }
            Assert.Contains(commands, c => c.Contains("ef.dll database update", StringComparison.Ordinal));
            Assert.True(!commands.Any(c => c.Contains(Password, StringComparison.Ordinal)),
                $"A command line Passenger ran has the database's password:\n{string.Join('\n', commands.Where(c => c.Contains(Password, StringComparison.Ordinal)))}");
            string log = LogsTests.WholeIdeLog();
            Assert.Contains("ef.dll database update", log, StringComparison.Ordinal);
            Assert.True(!log.Contains(Password, StringComparison.Ordinal),
                $"The IDE's log has the database's password:\n{string.Join('\n', log.Split('\n').Where(l => l.Contains(Password, StringComparison.Ordinal)))}");
            Assert.DoesNotContain(Password, window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // In another environment dotnet ef leaves the run's database out, so the window names it no more.
            Assert.NotNull(window.Migrations.Database);
            Assert.Null(window.Migrations.ChooseEnvironment("Staging"));
            Assert.Null(window.Migrations.Database);
            Ui.WaitFor(() => window.Migrations.Busy is null, () => $"the window quiet in Staging ({Said(window)})", TimeSpan.FromMinutes(2));

            // Stopped, the run's database is no connection any more, with no Refresh.
            Docker.Stopped(window, project, "Stop to take the shop down", "com.docker.compose.service=web");
            Ui.WaitFor(() => !window.Database.Busy && !window.Database.Sources.Any(s => s.Id == found.Id || s.Id == reports.Id), () => $"the run's databases gone from the connections ({window.Database.Said})");
        }
        finally
        {
            Passenger.Core.ChildProcesses.Started -= heard;
            window.ApplySettings(window.Settings with { LogEveryProgram = false });
            Docker.Stopped(window, project, "Stop to take the shop down", "com.docker.compose.service=web");
            window.Close();
        }
        Docker.TakenDown(project, "the folder's end to take Postgres down");
    }

    /// <summary>What the window says as a wait gives up: the status bar, what the Migrations window is doing and shows
    /// missing, and the Build window's last lines, where dotnet ef's own words are.</summary>
    private static string Said(MainWindow window) =>
        $"{window.Status}; under way: {window.Migrations.Busy ?? "nothing"}; building: {window.Builds.IsBuilding}; gaps: {string.Join(" | ", window.MigrationsView.GapsShown)}"
        + $"\nthe Build window ends:\n{string.Join('\n', window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n').TakeLast(15))}";

    /// <summary>The port Compose published Postgres on, on this machine.</summary>
    private static string Published(string project) => Docker.Run("compose", "-p", project, "port", "db", "5432").Trim().Split(':')[^1];

    /// <summary>A solution of one web app on Npgsql's provider, its context registered with the connection string Shop, and a
    /// compose.yaml running it beside Postgres, which it reaches as db; the local tool and the packages from the run's feed.</summary>
    private static string Make(string project)
    {
        string folder = TestFolders.Create("efpg");
        ShopApp.Feed();
        AvaloniaApp.UseFeed(folder);
        string npgsql = AvaloniaApp.Metadata("NpgsqlEfVersion");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Web/Web.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>", "<Nullable>enable</Nullable>").With($"""
              <ItemGroup>
                <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="{npgsql}" />
                <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="{ShopApp.Version}" PrivateAssets="all" />
              </ItemGroup>

            """));
        TestFolders.Write(folder, "Web/Program.cs", """
            using Microsoft.EntityFrameworkCore;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddDbContext<ShopContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Shop")));
            WebApplication app = builder.Build();
            app.MapGet("/", () => "shop");
            app.Run();

            public sealed class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }

            public sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
            {
                public DbSet<Product> Products => Set<Product>();
            }

            """);
        TestFolders.Write(folder, "Web/Dockerfile", $"""
            FROM {SupportedVersions.Images.Containers.DotnetAspnet} AS base
            USER $APP_UID
            WORKDIR /app
            EXPOSE 8080

            FROM {SupportedVersions.Images.Containers.DotnetSdk} AS build
            WORKDIR /src
            COPY . .
            RUN dotnet publish "Web/Web.csproj" -c Release -o /app/publish

            FROM base AS final
            WORKDIR /app
            COPY --from=build /app/publish .
            ENTRYPOINT ["dotnet", "Web.dll"]

            """);
        TestFolders.Write(folder, "compose.yaml", $$"""
            name: {{project}}
            services:
              web:
                build: { context: ., dockerfile: Web/Dockerfile }
                ports: ["8080"]
                environment:
                  ConnectionStrings__Shop: "Host=db;Port=5432;Database=shop;Username=postgres;Password={{Password}}"
                depends_on: { db: { condition: service_healthy } }
              db:
                image: {{Postgres}}
                environment: { POSTGRES_PASSWORD: {{Password}}, POSTGRES_DB: shop }
                ports: ["5432"]
                healthcheck: { test: ["CMD-SHELL", "pg_isready -U postgres"], interval: 1s, retries: 60 }
              reports:
                image: {{Postgres}}
                environment: { POSTGRES_PASSWORD: {{Password}}, POSTGRES_DB: reports }
                ports: ["5432"]
              cache:
                image: {{Redis}}
                command: ["redis-server", "--requirepass", "{{CachePassword}}"]
                environment: { REDIS_PASSWORD: "{{CachePassword}}" }
                ports: ["6379"]

            """);
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": { "version": "{{ShopApp.Version}}", "commands": [ "dotnet-ef" ], "rollForward": false }
              }
            }

            """);
        Restore.Run(Path.Combine(folder, "Web", "Web.csproj"));
        return Passenger.Core.PathNames.Canonical(folder);
    }
}
