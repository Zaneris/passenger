using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>A command of the Migrations window runs on what was chosen as it was asked for, or stops and says that it changed (#4181, #4182).</summary>
public sealed class MigrationsChoicesTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>A project of two contexts, each with a SQLite file of its own.</summary>
    internal const string TwoContexts = """
        using Microsoft.EntityFrameworkCore;

        Console.WriteLine("the shop");

        public sealed class Product
        {
            public int Id { get; set; }
        }

        public sealed class Invoice
        {
            public int Id { get; set; }
        }

        public sealed class ShopContext : DbContext
        {
            public DbSet<Product> Products => Set<Product>();

            protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite("Data Source=shop.db");
        }

        public sealed class BooksContext : DbContext
        {
            public DbSet<Invoice> Invoices => Set<Invoice>();

            protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite("Data Source=books.db");
        }

        """;

    /// <summary>Another context chosen while a command builds, or another environment while it reads, and nothing is added, removed, updated or
    /// rolled back; each is looked at whatever the one before it did, so all that went wrong is told at once.</summary>
    [AvaloniaFact]
    public void A_command_never_runs_on_a_choice_made_since_it_was_asked_for()
    {
        fixture.PrepareTwoContexts();
        string folder = fixture.TwoContexts, program = Path.Combine(folder, "Program.cs"), shop = Path.Combine(folder, "shop.db");
        List<string> wrong = [], asked = [];
        using EfRuns runs = new(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed ({Held(window)})", Slow);
            MigrationsController migrations = window.Migrations;
            foreach ((string context, string name) in ((string, string)[])[("BooksContext", "FirstBooks"), ("ShopContext", "FirstShop")])
            {
                Listed(context);
                Done(migrations.AddAsync(AppActions.AddMigration, name), $"{name} added");
            }
            string[] before = Made();
            Assert.Equal(2, before.Length);

            void Books() => migrations.ChooseContext("BooksContext");
            Switched("Add Migration", "build", Books, () => migrations.AddAsync(AppActions.AddMigration, "Second"), () => !Made().SequenceEqual(before));
            Switched("Remove Last Migration", "build", Books, () =>
            {
                Task<EfDone> removing = migrations.RemoveLastAsync(AppActions.RemoveLastMigration);
                Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last Migration's question"), MigrationsWords.Remove.Shown);
                return removing;
            }, () => !before.All(Made().Contains));
            Switched("Update Database", "build", Books, () => migrations.UpdateAsync(AppActions.UpdateDatabase, null), () => runs.Took("database update"));

            Listed("ShopContext");
            Done(migrations.UpdateAsync(AppActions.UpdateDatabase, null), "the shop's database made");
            _ = runs.Took("database update");
            // Pressed with nothing listed, the command lists first, and checks the model once the list has landed.
            Switched("Roll back", "migrations has-pending-model-changes", () => migrations.ChooseEnvironment("Staging"), () =>
            {
                Books();
                migrations.ChooseContext("ShopContext");
                return migrations.UpdateAsync(AppActions.UpdateDatabaseTo, MigrationRange.BeforeFirst);
            }, () => runs.Took("database update") || Sql(shop, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Products'") is not 1L);
            Assert.True(wrong.Count == 0 && asked.Count == 0, $"{string.Join("\n", wrong)}\nasked: [{string.Join(" | ", asked)}]");

            Assert.Equal(("ShopContext", "Staging"), (migrations.Context, migrations.Environment?.Name));
            Assert.Equal([("FirstShop", (bool?)true)], Rows(window));

            // A command asked for, a choice made as it starts, and what it must not have done.
            void Switched(string command, string verb, Action chosen, Func<Task<EfDone>> ask, Func<bool> ran)
            {
                Listed("ShopContext");
                // Something to build, so a build is under way.
                File.AppendAllText(program, $"// {command}\n");
                bool switched = false;
                runs.AsNext(verb, () =>
                {
                    switched = true;
                    chosen();
                });
                Task<EfDone> under = ask();
                Ui.PumpUntil(() =>
                {
                    // Asked of what was chosen since, which is no more right than run unasked: told, and answered no.
                    if (window.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible) is { } question)
                    {
                        asked.Add($"{command}: {Words(question)}");
                        question.Close();
                    }
                    return under.IsCompleted;
                }, $"{command} to end", Slow);
                EfDone done = Ui.Await(under, $"what {command} came to");
                if (!switched)
                {
                    wrong.Add($"{command} started no {verb}, so nothing was chosen meanwhile: {done.Said}");
                }
                if (ran() || done.Done || done.Said != MigrationsWords.ChosenSince)
                {
                    wrong.Add($"{command} ran on a choice made since, and said: {done.Said}");
                }
                // What is chosen by then is listed by the window itself, which ends with why the command did nothing.
                Ui.WaitFor(() => migrations is { Listed: true, Busy: null }, () => $"what was chosen since listed after {command} ({Held(window)})", Slow);
                if (window.Status != MigrationsWords.ChosenSince.Shown)
                {
                    wrong.Add($"After {command} the person reads: {window.Status}");
                }
            }
        }
        finally
        {
            window.Close();
        }

        string[] Made() => [.. Directory.EnumerateFiles(folder, "*_*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.EndsWith(".Designer.cs", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        void Listed(string context)
        {
            EfDone done;
            int tries = 0;
            do
            {
                // The window may begin to list by itself just then, and is waited for.
                Ui.WaitFor(() => window.Migrations.Busy is null, () => $"the window quiet ({Held(window)})", Slow);
                window.Migrations.ChooseContext(context);
                done = Ui.Await(window.Migrations.ListAsync(AppActions.MigrationsRefresh), $"{context} listed", Slow);
            }
            while (!done.Done && ++tries < 5);
            Assert.True(done.Done, $"{context} listed: {done.Said}");
            Ui.Settle();
        }

        void Done(Task<EfDone> command, string what)
        {
            EfDone done = Ui.Await(command, what, Slow);
            Assert.True(done.Done, $"{what}: {done.Said}");
            Ui.Settle();
        }
    }
}
