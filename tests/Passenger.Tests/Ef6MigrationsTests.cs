using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Data.SqlClient;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Entity Framework 6's migrations in a .NET Framework project of the format from before the SDK, against a real SQL
/// Server on Windows: LocalDB where it is installed, as on CI's machines, or the server a variable names.</summary>
public sealed class Ef6MigrationsTests : MigrationsRig
{
    /// <summary>The variable that names a SQL Server for the test, as a connection string without a database.</summary>
    private const string ServerVariable = "PASSENGER_TEST_SQL_SERVER";

    private static readonly string Version = AvaloniaApp.Metadata("EntityFrameworkVersion");

    /// <summary>The first migration makes the context's configuration too, each file is the project's, the database takes them,
    /// goes back and is read, and the last one removed comes back with Undo; off Windows the window says what it needs.</summary>
    [AvaloniaFact]
    public void Entity_Framework_6_makes_applies_rolls_back_and_removes_an_older_projects_migrations()
    {
        using IDisposable hang = Limits.BeginHang();
        string database = "PassengerEf6" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture)[..12];
        string? server = Server();
        string folder = Shop($"{server ?? LocalDb}Initial Catalog={database}");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            if (!OperatingSystem.IsWindows())
            {
                Ui.WaitFor(() => window.MigrationsView.GapsShown.Contains(MigrationsWords.Ef6NeedsWindows.English), () => $"what it needs said ({Held(window)})", Slow);
                return;
            }
            Assert.SkipWhen(server is null, $"No SQL Server: LocalDB isn't installed and {ServerVariable} names none");
            Ui.WaitFor(() => window.Migrations.Listed, () => $"the shop's migrations listed ({Held(window)})", Slow);
            Assert.Empty(Rows(window));
            Flow.Step("the first migration is made with the context's configuration, each file one of the project's", () =>
            {
                Add(window, "Initial");
                Assert.Equal([("Initial", (bool?)false)], Rows(window));
                Assert.Contains("Configuration.cs", Files(folder, "Migrations"));
                Listed(folder);
            });
            Flow.Step("the database takes it", () =>
            {
                Update(window);
                Ui.WaitFor(() => Rows(window) is [("Initial", true)], () => $"Initial applied ({Held(window)})", Slow);
                Assert.Equal(["Id", "Name"], Columns(server!, database));
            });
            Flow.Step("a change of the model is a second one, whose SQL is shown once it is built", () =>
            {
                string model = Path.Combine(folder, "Shop.cs");
                File.WriteAllText(model, File.ReadAllText(model).Replace("public string Name", "public decimal Price { get; set; }\n        public string Name", StringComparison.Ordinal));
                Add(window, "AddPrice");
                Listed(folder);
                Update(window);
                Ui.WaitFor(() => Rows(window) is [(_, true), (_, true)], () => $"both applied ({Held(window)})", Slow);
                Assert.Equal(["Id", "Name", "Price"], Columns(server!, database));
                // Read from the build that the update made of it.
                window.MigrationsView.Choose("AddPrice");
                Ui.WaitFor(() => window.Migrations.SqlOf(window.Migrations.Migrations.Single(m => m.Name == "AddPrice")).Sql?.Contains("[Price]", StringComparison.Ordinal) == true,
                    () => $"AddPrice's SQL, where the window has {window.Migrations.SqlOf(window.Migrations.Migrations.Single(m => m.Name == "AddPrice"))} ({Held(window)})", Slow);
            });
            Flow.Step("the database goes back to the first", () =>
            {
                ListBox list = window.MigrationsView.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "MigrationsList");
                Ui.RightClick(Assert.IsType<ListBoxItem>(list.ContainerFromItem(window.Migrations.Migrations.Single(m => m.Name == "Initial"))));
                Ui.Choose(list.ContextMenu, ActionTitles.RollBackToNamed("Initial", 1).Shown);
                Ui.ClickButton(Asked<ConfirmDialog>(window, "the roll back's question"), MigrationsWords.RollBack.Shown);
                Ui.WaitFor(() => window.Migrations.Busy is null && Rows(window).Single(r => r.Name == "AddPrice").Applied == false, () => $"AddPrice rolled back ({Held(window)})", Slow);
                Assert.Equal(["Id", "Name"], Columns(server!, database));
            });
            Flow.Step("one of whose files is read-only stays whole, the file named", () =>
            {
                string[] made = Files(folder, "Migrations");
                string held = Path.Combine(folder, "Migrations", made.Single(f => f.EndsWith("_AddPrice.cs", StringComparison.Ordinal)));
                File.SetAttributes(held, FileAttributes.ReadOnly);
                Words kept = Refusals.ReadOnly(Path.GetFileName(held));
                Tool(window, AppActions.RemoveLastMigration);
                Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question of a read-only migration", Slow), MigrationsWords.Remove.Shown);
                Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Failure?.Said.English.Contains(kept.English, StringComparison.Ordinal) == true,
                    () => $"Remove Last to name the read-only file ({Held(window)})", Slow);
                Assert.Equal(made, Files(folder, "Migrations"));
                Listed(folder);
                File.SetAttributes(held, FileAttributes.Normal);
            });
            Flow.Step("the last is removed with its lines in the project, and Undo brings both back", () =>
            {
                string[] made = Files(folder, "Migrations");
                Tool(window, AppActions.RemoveLastMigration);
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || Rows(window).Count == 1, () => $"Remove Last asked or done ({Held(window)})", Slow);
                if (window.OwnedWindows.OfType<ConfirmDialog>().SingleOrDefault(d => d.IsVisible) is { } asked)
                {
                    Ui.ClickButton(asked, MigrationsWords.Remove.Shown);
                }
                Ui.WaitFor(() => window.Migrations.Busy is null && Rows(window) is [("Initial", true)], () => $"AddPrice removed ({Held(window)})", Slow);
                Assert.DoesNotContain(Files(folder, "Migrations"), f => f.Contains("AddPrice", StringComparison.Ordinal));
                Listed(folder);
                UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"));
                Ui.WaitFor(() => Files(folder, "Migrations").SequenceEqual(made), () => $"AddPrice's files back ({Held(window)})", Slow);
                Listed(folder);
            });
        }
        finally
        {
            window.Close();
            if (OperatingSystem.IsWindows() && server is not null)
            {
                Drop(server, database);
            }
        }
    }

    /// <summary>Update Database, agreed to where it is asked first, as it is of a database that isn't on this machine.</summary>
    private static void Update(MainWindow window)
    {
        Tool(window, AppActions.UpdateDatabase);
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible) || Rows(window).All(r => r.Applied == true), () => $"the update asked of or done ({Held(window)})", Slow);
        if (window.OwnedWindows.OfType<ConfirmDialog>().SingleOrDefault(d => d.IsVisible) is { } asked)
        {
            Ui.ClickButton(asked, ActionTitles.UpdateDatabase.Shown);
        }
    }

    private const string LocalDb = @"Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True;";

    private static string? Server()
    {
        if (Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } named)
        {
            return named.TrimEnd(';') + ";";
        }
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft SQL Server");
        return OperatingSystem.IsWindows() && Directory.Exists(installed) && Directory.EnumerateFiles(installed, "SqlLocalDB.exe", SearchOption.AllDirectories).Any() ? LocalDb : null;
    }

    /// <summary>Each file of the migrations' folder is an item of the project, and each item there a file.</summary>
    private static void Listed(string folder)
    {
        string project = File.ReadAllText(Path.Combine(folder, "Shop.csproj"));
        string[] named = [.. System.Text.RegularExpressions.Regex.Matches(project, @"Include=""Migrations\\([^""]+)""").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal)];
        string[] there = [.. Directory.EnumerateFiles(Path.Combine(folder, "Migrations")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];
        Assert.True(there.SequenceEqual(named), $"The project names [{string.Join(", ", named)}] of the migrations' files, which are [{string.Join(", ", there)}]");
    }

    private static string[] Columns(string server, string database)
    {
        using SqlConnection connection = new($"{server}Initial Catalog={database};Encrypt=False;Pooling=False");
        connection.Open();
        using SqlCommand command = new("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Products') ORDER BY name", connection);
        using SqlDataReader read = command.ExecuteReader();
        List<string> names = [];
        while (read.Read())
        {
            names.Add(read.GetString(0));
        }
        return [.. names];
    }

    private static void Drop(string server, string database)
    {
        using SqlConnection connection = new($"{server}Initial Catalog=master;Encrypt=False;Pooling=False");
        connection.Open();
        using SqlCommand command = new($"IF DB_ID('{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END", connection);
        command.ExecuteNonQuery();
    }

    private static string Shop(string connection)
    {
        string folder = PathNames.Canonical(TestFolders.Create("ef6-"));
        string Library(string name) => $"<Reference Include=\"{name}\"><HintPath>packages\\EntityFramework.{Version}\\lib\\net45\\{name}.dll</HintPath></Reference>";
        TestFolders.Write(folder, "Shop.csproj", OldFrameworkProjectsTests.Project("Shop", "Exe", ["System", "System.Core", "System.Data"], "<Compile Include=\"Shop.cs\" />",
            "<None Include=\"App.config\" />", "<None Include=\"packages.config\" />", Library("EntityFramework"), Library("EntityFramework.SqlServer")));
        TestFolders.Write(folder, "packages.config", $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"EntityFramework\" version=\"{Version}\" targetFramework=\"net48\" />\n</packages>\n");
        TestFolders.Write(folder, "App.config", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <configSections>
                <section name="entityFramework" type="System.Data.Entity.Internal.ConfigFile.EntityFrameworkSection, EntityFramework, Version=6.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089" requirePermission="false" />
              </configSections>
              <connectionStrings>
                <add name="Shop" connectionString="{connection}" providerName="System.Data.SqlClient" />
              </connectionStrings>
              <entityFramework>
                <providers>
                  <provider invariantName="System.Data.SqlClient" type="System.Data.Entity.SqlServer.SqlProviderServices, EntityFramework.SqlServer" />
                </providers>
              </entityFramework>
            </configuration>

            """);
        TestFolders.Write(folder, "Shop.cs", """
            using System.Data.Entity;

            namespace Shop
            {
                public class Product
                {
                    public int Id { get; set; }
                    public string Name { get; set; }
                }

                public class ShopContext : DbContext
                {
                    public ShopContext() : base("name=Shop")
                    {
                    }

                    public DbSet<Product> Products { get; set; }
                }

                internal static class Program
                {
                    private static void Main()
                    {
                    }
                }
            }

            """);
        return folder;
    }
}
