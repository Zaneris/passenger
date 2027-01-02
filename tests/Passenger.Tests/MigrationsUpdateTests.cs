using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>What an update from the Migrations window would lose, asked about first; a failed one, which says why and
/// how far it came; and the database it changes, named where a factory has dotnet ef change another than the
/// app's.</summary>
public sealed class MigrationsUpdateTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>What an update would lose is asked about first, a failed one says why and how far it came, and where a
    /// factory has dotnet ef change another database than the app's, both are named.</summary>
    [AvaloniaFact]
    public void An_update_says_which_database_it_changes_what_it_loses_and_why_it_failed()
    {
        fixture.PrepareLosing();
        Flow.Step(nameof(A_migration_that_drops_data_is_marked_opened_and_asked_about_and_a_failed_one_says_why_and_how_far_it_came),
            A_migration_that_drops_data_is_marked_opened_and_asked_about_and_a_failed_one_says_why_and_how_far_it_came);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_factorys_database_is_named_beside_the_apps_own_which_is_updated_from_there),
            A_factorys_database_is_named_beside_the_apps_own_which_is_updated_from_there);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Remove_Lasts_roll_back_says_the_mark_what_is_lost_and_offers_the_copy_as_an_update_does),
            Remove_Lasts_roll_back_says_the_mark_what_is_lost_and_offers_the_copy_as_an_update_does);
    }

    /// <summary>A property taken out of the model makes a migration that is chosen in the list, marked with the column it
    /// drops and opened (#3657). Update Database then asks, naming the column and how many rows hold a value in it: Enter
    /// updates nothing, and agreed to, a copy of the file holds what the update drops. One whose index the rows don't allow
    /// says so in SQLite's words, marked in the list, with what went in before it (#3663).</summary>
    private void A_migration_that_drops_data_is_marked_opened_and_asked_about_and_a_failed_one_says_why_and_how_far_it_came()
    {
        string folder = fixture.Losing;
        string database = Path.Combine(folder, "shop.db");
        string program = Path.Combine(folder, "Program.cs");
        const string Name = "    public string Name { get; set; } = \"\";\n";
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the shop's migrations listed ({window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.Equal(Passenger.Core.PathNames.Canonical(database), window.Migrations.Opened?.File);
            Assert.True(InSight(window) == window.Migrations.Opened!.Named.Shown, $"The window shows \"{InSight(window)}\" as the database, where Update Database changes {window.Migrations.Opened.Named}");
            Add(window, "Initial");
            Tool(window, AppActions.UpdateDatabase);
            // The person's own file in Development, which nothing is lost of: no question.
            Ui.WaitFor(() => Rows(window) is [("Initial", true)], () => $"Initial applied ({window.Status})", Slow);
            Sql(database, "INSERT INTO Products (Name) VALUES ('Oak'), ('Elm')");

            Write(program, File.ReadAllText(program).Replace(Name, "    public int Code { get; set; }\n", StringComparison.Ordinal));
            Add(window, "DropName");
            MigrationRow dropping = window.Migrations.Migrations[^1];
            Assert.True(dropping.Loses?.Equals(MigrationsWords.Drops("Products.Name")) == true, $"The migration dropping Products.Name is marked \"{dropping.Loses}\"");
            Assert.Equal(dropping, window.MigrationsView.Chosen);
            Assert.True(window.EditorArea.ActiveFile?.Path.EndsWith("_DropName.cs", StringComparison.Ordinal) == true, $"Adding the migration left {window.EditorArea.ActiveFile?.Path} in front");

            // Its file goes by the migration's name in its tab and in the Explorer, the newest first, marked while it waits (#3660).
            Assert.Equal("DropName", window.EditorArea.ActiveFile!.Title);
            window.ExplorerView.Reveal(window.EditorArea.ActiveFile.Path);
            ExplorerNode[] files = [];
            string[] Named() => [.. files.Where(f => f.Depth == files[0].Depth).Select(f => f.Shown.English)];
            // The folder's listing takes the new file in once its watcher has told of it.
            Ui.WaitFor(() =>
            {
                files = [.. window.ExplorerView.Tree.Rows.Where(r => r.Path is { } path && Path.GetFileName(Path.GetDirectoryName(path)) == "Migrations")];
                return Named() is ["DropName", "Initial", "ShopContextModelSnapshot.cs"];
            }, () => $"the migrations in the Explorer, the newest first, where it lists [{string.Join(", ", Named())}]");
            Assert.Equal([true, false], files.Where(f => f.Migration is not null).Select(f => f.WaitsIn is not null));
            Assert.True(files.Single(f => f.Name.EndsWith("Snapshot.cs", StringComparison.Ordinal)).MadeBy is not null, "The snapshot stands in the Explorer as code to edit");
            window.ShowToolWindow(ToolWindowIds.Migrations);

            // Beside the list, its SQL waits for a build; Initial's is there, read with no database, and its row opens its file (#3659).
            ListBox list = window.MigrationsView.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "MigrationsList");
            MigrationSqlPane sql = window.MigrationsView.GetVisualDescendants().OfType<MigrationSqlPane>().Single();
            Assert.Null(sql.Sql);
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => sql.Sql?.Contains("DROP TABLE \"Products\"", StringComparison.Ordinal) == true, () => $"the SQL of DropName beside the list ({window.Status}; {sql.Sql})", Slow);
            Ui.Click(list.ContainerFromItem(window.Migrations.Migrations[0])!, settle: false);
            Ui.WaitFor(() => sql.Sql?.StartsWith("CREATE TABLE \"Products\"", StringComparison.Ordinal) == true, () => $"the SQL of Initial alone ({sql.Sql})", Slow);
            Assert.DoesNotContain("__EFMigrationsHistory", sql.Sql, StringComparison.Ordinal);
            Control initial = list.ContainerFromItem(window.MigrationsView.Chosen!)!;
            Assert.Equal(ListRow.Height, initial.Bounds.Height);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path.EndsWith("_Initial.cs", StringComparison.Ordinal) == true, "Initial's file opened by Enter on its row, once its SQL has come");
            Ui.DoubleClick(list.ContainerFromItem(window.Migrations.Migrations[1])!);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path.EndsWith("_DropName.cs", StringComparison.Ordinal) == true, "DropName's file opened by a double click on its row");

            Tool(window, AppActions.UpdateDatabase);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before data is dropped", Slow);
            string question = Words(asked);
            Assert.True(question.Contains(MigrationsWords.ColumnHolds("Products.Name", 2).Shown, StringComparison.Ordinal)
                && question.Contains(window.Migrations.Opened!.Named.Shown, StringComparison.Ordinal), $"The question names neither what goes nor from where: {question}");
            Ui.Press(asked, "ENTER");
            Ui.WaitFor(() => !asked.IsVisible && window.Migrations.Busy is null, () => $"the question answered by Enter ({window.Status})", Slow);
            Assert.Equal(2L, Sql(database, "SELECT COUNT(Name) FROM Products"));
            Tool(window, AppActions.UpdateDatabase);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "the question, asked again", Slow), ActionTitles.UpdateDatabase.Shown);
            Ui.WaitFor(() => Rows(window) is [_, ("DropName", true)] && window.Migrations.Busy is null, () => $"DropName applied ({window.Status})", Slow);
            string copy = Path.Combine(folder, "shop.before-DropName.db");
            Assert.True(File.Exists(copy) && Sql(copy, "SELECT COUNT(Name) FROM Products") is 2L, "No copy of the database holds the names the update dropped");

            // Two waiting: the first goes in, the second's unique index the rows don't allow.
            Write(program, File.ReadAllText(program).Replace("    public int Code { get; set; }\n", "    public int Code { get; set; }\n    public int? Age { get; set; }\n", StringComparison.Ordinal));
            Add(window, "AddAge");
            Write(program, File.ReadAllText(program).Replace("public sealed class Product\n", "[Index(nameof(Code), IsUnique = true)]\npublic sealed class Product\n", StringComparison.Ordinal));
            Add(window, "UniqueCode");
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Failure is not null, () => $"the update to fail ({window.Status})", Slow);
            Assert.True(Rows(window) is [_, _, ("AddAge", true), ("UniqueCode", false)], $"After an update that stopped at UniqueCode the list says [{string.Join(", ", Rows(window))}]");
            Assert.Equal([false, false, false, true], window.Migrations.Migrations.Select(m => m.Failed));
            EfGap failure = window.Migrations.Failure!;
            Assert.True(failure.Said.English.Contains("UNIQUE constraint failed: Products.Code", StringComparison.Ordinal)
                && failure.Said.English.Contains(MigrationsWords.AppliedBefore(1, Passenger.App.FewNames.Of(["AddAge"])).English, StringComparison.Ordinal),
                $"The failed update says neither SQLite's reason nor what went in before it: {failure.Said}");
            Assert.Contains(failure.Said.English, window.MigrationsView.GapsShown);
            window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            Ui.ClickButton(window.MigrationsView, MigrationsWords.OpenMigration("UniqueCode").Shown);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path.EndsWith("_UniqueCode.cs", StringComparison.Ordinal) == true, "the failed migration's file opened from beside its reason");
            Ui.ClickButton(window.MigrationsView, MigrationsWords.OpenTable("Products").Shown);
            Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable is { Table.Name: "Products" }, () => $"the table the failed migration stopped at opened in DB Deck ({window.Status}; {window.Database.Said})", Slow);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A factory that makes the context over a database of its own is what dotnet ef changes: that database is in
    /// sight with the factory, and the app's own beside it with what it lacks and a way to update it (#3668), which leaves
    /// the factory's as it was and, where it fails, says why by the app's own migrations. A database marked production is
    /// asked about, and one that cannot be read as one that may have every migration.</summary>
    private void A_factorys_database_is_named_beside_the_apps_own_which_is_updated_from_there()
    {
        string folder = fixture.Losing;
        TestFolders.Write(folder, "DesignFactory.cs", """
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Design;

            public sealed class DesignFactory : IDesignTimeDbContextFactory<ShopContext>
            {
                public ShopContext CreateDbContext(string[] args)
                {
                    ShopContext made = new();
                    made.Database.SetConnectionString("Data Source=design.db");
                    return made;
                }
            }

            """);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed through the factory ({window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.Equal(("design.db", "DesignFactory"), (window.Migrations.Opened?.Database, window.Migrations.Factory?.Name));
            Assert.Equal(("shop.db", (int?)1), (window.Migrations.Own?.Opened.Database, window.Migrations.Own?.Lacks));
            Assert.True(Rows(window).All(r => r.Applied == false), $"The factory's database, not made yet, is listed as having [{string.Join(", ", Rows(window))}]");
            Button maker = window.MigrationsView.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MigrationsFactory");
            Ui.Click(maker);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path.EndsWith("DesignFactory.cs", StringComparison.Ordinal) == true, "the factory opened from beside its database");

            // Its update that fails says why as any other's does, by its own migrations, not the factory's listed.
            Ui.ClickButton(window.MigrationsView, MigrationsWords.UpdateOwnFix(window.Migrations.Own!.Opened.Named).Shown);
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Failure is not null, () => $"the app's own update to fail ({window.Status})", Slow);
            Assert.True(window.Migrations.Failure is { Broke: { } broke } failure && broke.EndsWith("_UniqueCode", StringComparison.Ordinal)
                && failure.Said.English.Contains("UNIQUE constraint failed: Products.Code", StringComparison.Ordinal) && failure.Said.English.Contains(MigrationsWords.NothingBefore.English, StringComparison.Ordinal),
                $"The app's own update that failed says {window.Migrations.Failure?.Said}");
            Assert.Equal(1, window.Migrations.Own?.Lacks);
            Sql(Path.Combine(folder, "shop.db"), "UPDATE Products SET Code = Id");
            Ui.ClickButton(window.MigrationsView, MigrationsWords.UpdateOwnFix(window.Migrations.Own!.Opened.Named).Shown);
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Own?.Lacks == 0, () => $"the app's own database brought up to date ({window.Status})", Slow);
            Assert.False(File.Exists(Path.Combine(folder, "design.db")), "Updating the app's own database changed the factory's");
            Assert.Equal(4L, Sql(Path.Combine(folder, "shop.db"), "SELECT COUNT(*) FROM __EFMigrationsHistory"));

            // DB Deck lists the factory's by its file, apart from the app's Shop.
            Tool(window, AppActions.MigrationsDatabase);
            Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "design.db"), () => $"the factory's database among the connections: {string.Join(", ", window.Database.Sources.Select(s => s.Name))} ({window.Status})", Slow);

            // Marked production there, it is asked about in Development too (#3658); Enter leaves it as it is.
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Kind == Passenger.App.Database.DatabaseNodeKind.Connection && r.Source.Name == "design.db"));
            Assert.True(window.Perform(AppActions.DatabaseProduction), $"Production Connection did not run ({window.Status})");
            Tool(window, AppActions.UpdateDatabase);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before a database marked production is changed", Slow);
            Assert.True(Words(asked).Contains(MigrationsWords.MarkedProduction(window.Migrations.Opened!.Named).Shown, StringComparison.Ordinal), $"The question does not say the database is marked production: {Words(asked)}");
            Ui.Press(asked, "ENTER");
            Ui.WaitFor(() => window.Migrations.Busy is null, () => $"the question answered by Enter ({window.Status})", Slow);
            Assert.False(File.Exists(Path.Combine(folder, "design.db")), "Enter on the question changed the database marked production");

            // One that cannot be read may have any of them: an update to an earlier one asks, naming all after it.
            File.WriteAllText(Path.Combine(folder, "design.db"), new string('x', 4096));
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Listed && Rows(window).All(r => r.Applied is null), () => $"the migrations listed with none read ({window.Status}: {string.Join(", ", Rows(window))})", Slow);
            window.MigrationsView.Choose("Initial");
            Assert.True(window.Perform(AppActions.UpdateDatabaseTo), $"Update Database to Initial did not run ({window.Status})");
            ConfirmDialog unread = Asked<ConfirmDialog>(window, "the question before a database that was not read is rolled back", Slow);
            Assert.True(Words(unread).Contains(MigrationsWords.UpdateUnread.Shown, StringComparison.Ordinal)
                && new[] { "DropName", "AddAge", "UniqueCode" }.All(name => Words(unread).Contains(name, StringComparison.Ordinal)), $"The question about a database that was not read says: {Words(unread)}");
            Ui.Press(unread, "ENTER");
            Ui.WaitFor(() => window.Migrations.Busy is null, () => $"the question answered by Enter ({window.Status})", Slow);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Remove Last Migration on a migration the database has asks what Update Database to the one before asks
    /// (#3987): a database marked production by its mark, the rows that lose a value, and a copy of the file, which holds them
    /// once it is rolled back. Enter rolls nothing back.</summary>
    private void Remove_Lasts_roll_back_says_the_mark_what_is_lost_and_offers_the_copy_as_an_update_does()
    {
        string folder = fixture.Losing;
        string database = Path.Combine(folder, "shop.db");
        File.Delete(Path.Combine(folder, "DesignFactory.cs"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && Rows(window) is [_, _, _, ("UniqueCode", true)],
                () => $"the app's own migrations listed as applied ({Held(window)})", Slow);
            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "the question before UniqueCode is rolled back", Slow), MigrationsWords.RollBackAndRemove.Shown);
            Ui.WaitFor(() => Rows(window) is [_, _, ("AddAge", true)] && window.Migrations.Busy is null, () => $"UniqueCode rolled back and removed ({Held(window)})", Slow);

            // Undo brings back its files alone, and says so before and after; Redo takes them away again.
            string stays = MigrationsWords.DatabaseStays(Passenger.App.FewNames.Of(["UniqueCode"])).Shown.TrimEnd('.');
            string asking = string.Empty;
            window.Confirm = (_, text, _) =>
            {
                asking = text;
                return Task.FromResult(true);
            };
            Hearing undone = ActionWork.Hear();
            Ui.Run(window, Passenger.Editor.EditorActions.Undo, settle: false);
            Ui.PumpUntil(() => undone.Outcome?.Said.Shown.Contains(stays, StringComparison.Ordinal) == true, "Undo to say what the database stays without", Slow);
            Ui.WaitFor(() => Rows(window) is [_, _, _, ("UniqueCode", false)] && window.Migrations.Busy is null, () => $"Undo to bring UniqueCode's files back ({Held(window)}; {window.Status})", Slow);
            Assert.True(asking.Contains(stays, StringComparison.Ordinal), $"Undo did not ask with what the database stays without: {asking}");
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => Rows(window) is [_, _, ("AddAge", true)] && window.Migrations.Busy is null, () => $"Redo to remove UniqueCode again ({Held(window)}; {window.Status})", Slow);
            window.Confirm = null!;

            Sql(database, "UPDATE Products SET Age = 3");
            Tool(window, AppActions.MigrationsDatabase);
            Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "shop.db" || s.Name == "Shop"), () => $"the app's database among the connections ({window.Status})", Slow);
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.First(r => r.Kind == Passenger.App.Database.DatabaseNodeKind.Connection && r.Source.Name is "shop.db" or "Shop"));
            Assert.True(window.Perform(AppActions.DatabaseProduction), $"Production Connection did not run ({window.Status})");
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Tool(window, AppActions.RemoveLastMigration);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before AddAge is rolled back", Slow);
            string question = Words(asked);
            Assert.True(question.Contains(MigrationsWords.MarkedProduction(window.Migrations.Opened!.Named).Shown, StringComparison.Ordinal), $"The question does not say the database is marked production: {question}");
            Assert.True(question.Contains(MigrationsWords.ColumnHolds("Products.Age", 2).Shown, StringComparison.Ordinal), $"The question does not say what the roll back loses: {question}");
            Ui.Press(asked, "ENTER");
            Ui.WaitFor(() => !asked.IsVisible && window.Migrations.Busy is null, () => $"the question answered by Enter ({window.Status})", Slow);
            Assert.Equal(2L, Sql(database, "SELECT COUNT(Age) FROM Products"));
            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "the question, asked again", Slow), MigrationsWords.RollBackAndRemove.Shown);
            Ui.WaitFor(() => Rows(window) is [_, ("DropName", true)] && window.Migrations.Busy is null, () => $"AddAge rolled back and removed ({Held(window)})", Slow);
            string copy = Path.Combine(folder, "shop.before-AddAge.db");
            Assert.True(File.Exists(copy) && Sql(copy, "SELECT COUNT(Age) FROM Products") is 2L, "No copy of the database holds the ages the roll back dropped");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The database the window shows beside the context.</summary>
    private static string? InSight(MainWindow window) =>
        window.MigrationsView.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "MigrationsDatabase" && t.IsEffectivelyVisible).Text;
}
