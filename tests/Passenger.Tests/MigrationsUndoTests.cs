using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>A migration added or removed in the Migrations window is one step of Undo, the database rolled back first,
/// and with a project for each provider the one shown is the one listed.</summary>
public sealed class MigrationsUndoTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>A migration added or removed is one step of Undo, and where each provider's migrations are kept in a project
    /// of its own, the project shown is the one listed.</summary>
    [AvaloniaFact]
    public void A_migration_is_taken_back_whole_and_each_providers_set_is_listed_as_its_own()
    {
        fixture.PrepareUndoAndProviders();
        Flow.Step(nameof(Undo_takes_back_an_added_or_removed_migration_in_one_step_rolling_the_database_back_first),
            Undo_takes_back_an_added_or_removed_migration_in_one_step_rolling_the_database_back_first);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Remove_Last_in_a_window_that_has_listed_nothing_asks_and_is_undone_as_from_a_list),
            Remove_Last_in_a_window_that_has_listed_nothing_asks_and_is_undone_as_from_a_list);
        OpenWindows.CloseAll();
        Flow.Step(nameof(With_a_project_per_provider_the_project_shown_is_the_one_whose_migrations_are_listed),
            With_a_project_per_provider_the_project_shown_is_the_one_whose_migrations_are_listed);
    }

    /// <summary>Undo in the new migration's own editor takes back all dotnet ef wrote for it, and Redo brings it back
    /// (#3669). Once the database has it, Undo rolls it back there first, asked: Enter leaves the files and the database as
    /// they are. A migration removed comes back whole, its files as they were.</summary>
    private void Undo_takes_back_an_added_or_removed_migration_in_one_step_rolling_the_database_back_first()
    {
        string folder = fixture.Undoing;
        string database = Path.Combine(folder, "shop.db");
        string trash = TestFolders.Create("migrations-trash-");
        Trash.Folder = trash;
        // What a Passenger that ended mid-removal left aside, and what one still running has there.
        string aside = Passenger.App.State.StateStore.Cache("migrations", "removed");
        string left = Path.Combine(aside, $"{int.MaxValue}-left");
        string held = Path.Combine(aside, $"{Environment.ProcessId}-held");
        TestFolders.Write(left, "Old.cs", "class Old { }\n");
        TestFolders.Write(held, "Now.cs", "class Now { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        string[] Written() => Files(folder, "Migrations");
        void Listed(string what) => Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"{what} ({window.Status}; gaps: {Gaps(window)})", Slow);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Listed("the shop's migrations listed");
            Ui.WaitFor(() => !Directory.Exists(left), "the files a Passenger no longer running left aside let go of");
            Assert.True(File.Exists(Path.Combine(held, "Now.cs")), "The files a running Passenger has aside were let go of");
            Add(window, "Initial");
            string[] made = Written();
            Assert.Equal(3, made.Length);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Written().Length == 0, () => $"Undo in the migration's own editor to take back what was added, where {string.Join(", ", Written())} stay ({window.Status}; asked: {string.Join(" | ", asked)})", Slow);
            Assert.True(asked is [var question] && question.Contains(MigrationsWords.AddCommand("Initial").English, StringComparison.Ordinal), $"Undo asked {string.Join(" | ", asked)}");
            Listed("the migrations listed after Undo");
            Assert.Empty(Rows(window));
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => Written().SequenceEqual(made), () => $"Redo to bring the migration back, where there is {string.Join(", ", Written())} ({window.Status})", Slow);
            Listed("the migrations listed after Redo");
            Assert.Equal([("Initial", (bool?)false)], Rows(window));

            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [("Initial", true)] && window.Migrations.Busy is null, () => $"Initial applied ({window.Status})", Slow);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            ConfirmDialog applied = Asked<ConfirmDialog>(window, "the question before an applied migration's files go", Slow);
            Assert.True(Words(applied).Contains(MigrationsWords.TakingApplied("Initial").Shown, StringComparison.Ordinal), $"Undo of an applied migration asks: {Words(applied)}");
            Ui.Press(applied, "ENTER");
            Listed("the question answered by Enter");
            Assert.True(Written().SequenceEqual(made) && Sql(database, "SELECT COUNT(*) FROM __EFMigrationsHistory") is 1L, "Enter on the question took the migration's files or rolled the database back");
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "the question, asked again", Slow), MigrationsWords.RollBack.Shown);
            Ui.WaitFor(() => Written().Length == 0, () => $"the migration taken back once rolled back ({window.Status})", Slow);
            Assert.Equal(0L, Sql(database, "SELECT COUNT(*) FROM __EFMigrationsHistory"));
            Listed("the migrations listed after the roll back");

            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => Written().SequenceEqual(made), () => $"Redo to bring the migration back again ({window.Status})", Slow);
            Listed("the migrations listed to remove one");
            byte[][] bytes = [.. made.Select(f => File.ReadAllBytes(Path.Combine(folder, "Migrations", f)))];
            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question"), MigrationsWords.Remove.Shown);
            Ui.WaitFor(() => Written().Length == 0 && window.Migrations.Busy is null, () => $"Initial removed ({window.Status})", Slow);
            window.ShowToolWindow(ToolWindowIds.Explorer);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Written().SequenceEqual(made), () => $"Undo to bring back the migration removed, where there is {string.Join(", ", Written())} ({window.Status}; asked: {string.Join(" | ", asked)})", Slow);
            Assert.Equal(bytes, made.Select(f => File.ReadAllBytes(Path.Combine(folder, "Migrations", f))));

            // The app, built and run outside the window, which migrated as it started: the window has listed nothing since.
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Listed("the migrations listed to add another");
            Add(window, "Second");
            string[] both = Written();
            Passenger.Core.ChildResult built = Ui.Await(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(Passenger.Core.ChildProcesses.DotnetCommand(["build", "--no-restore"], folder), limit: Restore.Limit)),
                "the app built apart", Restore.Limit + TestFolders.Spare);
            Assert.True(built.Succeeded, $"The app does not build with the migration added:\n{built.Output}{built.Error}");
            Sql(database, $"INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) SELECT '{window.Migrations.Migrations[0].Id}', '{ShopApp.Version}' UNION SELECT '{window.Migrations.Migrations[1].Id}', '{ShopApp.Version}'");
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            ConfirmDialog migrated = Asked<ConfirmDialog>(window, "the question before the files of a migration the app applied go", Slow);
            Assert.True(Words(migrated).Contains(MigrationsWords.TakingApplied("Second").Shown, StringComparison.Ordinal), $"Undo of a migration the app applied asks: {Words(migrated)}");
            Ui.Press(migrated, "ENTER");
            Listed("the question answered by Enter again");
            Assert.Equal(both, Written());
        }
        finally
        {
            window.Close();
            Trash.Folder = null;
            TestFolders.Delete(trash);
            TestFolders.Delete(aside);
        }
    }

    /// <summary>Remove Last Migration run with the Migrations window never opened asks by the migration's name, as it does from
    /// the list (#3986): Cancel leaves its files, and agreed to, Undo brings them and the snapshot back as they were.</summary>
    private void Remove_Last_in_a_window_that_has_listed_nothing_asks_and_is_undone_as_from_a_list()
    {
        string folder = fixture.Undoing;
        // Its migrations are in no database now, so nothing is rolled back.
        File.Delete(Path.Combine(folder, "shop.db"));
        string trash = TestFolders.Create("migrations-trash-");
        Trash.Folder = trash;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string[] Written() => Files(folder, "Migrations");
        string Held(string file) => File.ReadAllText(Path.Combine(folder, "Migrations", file));
        try
        {
            string[] made = Written();
            string[] held = [.. made.Select(Held)];
            string last = made.Last(f => f.EndsWith("_Second.cs", StringComparison.Ordinal));
            Assert.False(window.Migrations.Listed, "The Migrations window listed though it was never opened");
            Tool(window, AppActions.RemoveLastMigration);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "Remove Last's question with nothing listed", Slow);
            Assert.True(Words(asked).Contains("Second", StringComparison.Ordinal), $"The question does not name the migration that goes: {Words(asked)}");
            asked.Close();
            Ui.WaitFor(() => window.Migrations.Busy is null, () => $"the question closed ({window.Status})", Slow);
            Assert.Equal(made, Written());

            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question, asked again", Slow), MigrationsWords.Remove.Shown);
            Ui.WaitFor(() => !Written().Contains(last) && window.Migrations.Busy is null, () => $"Second removed ({window.Status})", Slow);
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Written().SequenceEqual(made) && made.Select(Held).SequenceEqual(held),
                () => $"Undo to bring back the migration and the snapshot as they were, where there is {string.Join(", ", Written())} ({window.Status})", Slow);
        }
        finally
        {
            window.Close();
            Trash.Folder = null;
            TestFolders.Delete(trash);
        }
    }

    /// <summary>A context's migrations for SQLite in one project and for PostgreSQL in another, as EF Core's documentation
    /// has them (#3661): the window shows the project whose migrations the app uses, with what the other lacks in a line
    /// under the list, and Add Migration says which of them gets the new one. The other, chosen, lists its own from its
    /// files, and Update Database, which would change the app's SQLite file, does nothing.</summary>
    private void With_a_project_per_provider_the_project_shown_is_the_one_whose_migrations_are_listed()
    {
        string folder = fixture.Providers;
        string database = Path.Combine(folder, "Depot", "depot.db");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the depot's migrations listed ({window.Status}; gaps: {Gaps(window)})", Slow);
            MigrationsController migrations = window.Migrations;
            Assert.Equal("Depot.Sqlite", migrations.Project?.Name);
            Assert.Equal([("InitialCreate", (bool?)false), ("AddItemShelf", false)], Rows(window));
            Passenger.Core.Words lacks = Assert.Single(migrations.SetsApart);
            EfMigrationSet postgres = Assert.Single(migrations.OtherSets);
            Assert.Equal("Depot.PostgreSql", postgres.Project.Name);
            Assert.Equal(MigrationsWords.SetLacks(postgres.Named, Passenger.App.FewNames.Of(["AddItemShelf"])).English, lacks.English);
            StackPanel apart = window.MigrationsView.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "MigrationsApart");
            Assert.True(apart.IsEffectivelyVisible && apart.Children is [TextBlock { Text: { } said }] && said == lacks.Shown, "What PostgreSQL's migrations lack is not said under the list");

            AddMigrationDialog add = Open(window);
            Assert.True(Words(add).Contains(MigrationsWords.ContextOf("StockContext", migrations.Set!.Named).Shown, StringComparison.Ordinal) && Words(add).Contains(MigrationsWords.NotAddedTo(1, postgres.Named).Shown, StringComparison.Ordinal),
                $"Add Migration does not say which provider's migrations get the new one: {Words(add)}");
            Ui.Press(add, "ESCAPE");

            ComboBox projects = window.MigrationsView.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "MigrationsProject");
            projects.SelectedItem = projects.Items.OfType<ListedProject>().Single(p => p.Project.Name == "Depot.PostgreSql");
            Ui.WaitFor(() => migrations.Listed && migrations.Busy is null && migrations.Elsewhere is not null, () => $"PostgreSQL's migrations listed from their files ({window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.Equal([("InitialCreate", (bool?)null)], Rows(window));
            Assert.Equal([migrations.Elsewhere!.Said.English], window.MigrationsView.GapsShown);
            Assert.Equal(migrations.Elsewhere.Said.Shown, window.Status);
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => window.Status == migrations.Elsewhere?.Refused.Shown, () => $"Update Database refused on migrations the app doesn't use ({window.Status})", Slow);
            Assert.False(File.Exists(database), "Update Database changed the app's SQLite file while the window showed PostgreSQL's migrations");
            Ui.ClickButton(window.MigrationsView, MigrationsWords.ShowSet(migrations.Elsewhere!.Listed!.Named).Shown);
            Ui.WaitFor(() => migrations.Listed && migrations.Busy is null && migrations.Project?.Name == "Depot.Sqlite" && migrations.Elsewhere is null, () => $"the app's own migrations shown again ({window.Status})", Slow);
            Assert.Equal(2, Rows(window).Count);
        }
        finally
        {
            window.Close();
        }
    }
}
