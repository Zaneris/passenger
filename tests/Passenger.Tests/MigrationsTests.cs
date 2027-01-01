using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>The Migrations window over a SQLite project's context, as a person uses it: its migrations listed with
/// which the database has, Add, Update (to the latest and back to one) and Script into a tab. EF Core and dotnet-ef
/// come from the package cache through the run's local feed, never nuget.org.</summary>
public sealed class MigrationsTests(MigrationsFixture fixture) : MigrationsRig
{
    /// <summary>The Migrations window adds, applies, rolls back, removes and scripts migrations against the run's
    /// database.</summary>
    [AvaloniaFact]
    public void Migrations_run_against_the_database_and_script_or_roll_back_in_place()
    {
        fixture.PrepareFull();
        Flow.Step(nameof(Migrations_are_added_applied_rolled_back_and_scripted_against_the_runs_database),
            Migrations_are_added_applied_rolled_back_and_scripted_against_the_runs_database);
        OpenWindows.CloseAll();
        Flow.Step(nameof(What_is_asked_as_the_window_reads_the_SQL_by_itself_runs), What_is_asked_as_the_window_reads_the_SQL_by_itself_runs);
        OpenWindows.CloseAll();
        Flow.Step(nameof(The_model_is_checked_after_a_build_that_ends_as_the_window_reads_the_SQL_by_itself), The_model_is_checked_after_a_build_that_ends_as_the_window_reads_the_SQL_by_itself);
    }

    /// <summary>The Migrations window's commands as a person makes them, dotnet ef's lines in the Build window as a program's
    /// output (what it answers, its <c>data:</c> lines, left out of it).</summary>
    private void Migrations_are_added_applied_rolled_back_and_scripted_against_the_runs_database()
    {
        string folder = fixture.Full;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        System.Text.StringBuilder programs = new();
        window.BottomPanel.Build.Written += (_, written) => programs.Append(written.Text);
        using EfRuns runs = new(folder);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed, () => $"the shop's migrations listed (status: {window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.True(window.Migrations.Migrations.Count == 0, $"A context with no migration listed {window.Migrations.Migrations.Count}");
            Assert.Equal("ShopContext", window.Migrations.Context);

            runs.Ran("Listing the migrations as the window is first shown", "dbcontext list", "dbcontext info", "migrations list");
            Add(window, "Initial");
            Assert.Equal([("Initial", (bool?)false)], Rows(window));
            window.BottomPanel.Build.Flush();
            Assert.DoesNotContain(window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n'), line => EfRun.Split(line).Kind == "data");
            runs.Ran("Adding the first migration", "migrations add");

            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [(_, true)], () => $"Initial applied to the database ({window.Status})", Slow);
            window.BottomPanel.Build.Flush();
            string console = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.True(programs.ToString().Split('\n').Any(line => EfRun.Split(line).Kind is "info" or "warn"),
                $"dotnet ef's lines did not reach the Build window as a program's output, which was:\n{programs}\nThe window's:\n{console}");
            runs.Ran("Updating the database after Add Migration", "database update");

            // The context's database, written in its code, opens in DB Deck down to the migrated table.
            Tool(window, AppActions.MigrationsDatabase);
            Ui.WaitFor(() => window.Database.Sources.Any(s => s.Found == "used by ShopContext's migrations") && !window.Database.Busy
                && window.DatabaseExplorer.Rows.Any(r => r.Title == "Tables"), () => $"the context's database opened ({window.Status}; {window.Database.Said}; databases: {string.Join(", ", Directory.GetFiles(folder, "*.db", SearchOption.AllDirectories))}; "
                + $"opened: {string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} {s.Found} {s.Folder}"))})", Slow);
            Passenger.App.Database.DatabaseSource used = window.Database.Sources.Single(s => s.Found == "used by ShopContext's migrations");
            Assert.Equal(("Shop", Passenger.App.Database.DatabaseKind.Sqlite, "shop.db"), (used.Name, used.Kind, used.Database));
            DatabaseTests.Open(window, "Tables");
            Assert.Contains(window.DatabaseExplorer.Rows, r => r.Title == "Products");
            Assert.True(window.Perform(AppActions.DatabaseRefresh), $"Refresh Database Connections did not run: {window.Status}");
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
            Assert.Contains(window.Database.Sources, s => s.Id == used.Id);

            // A model change no migration covers, which the build after it says in Problems at the context.
            ShopApp.AddPrice(folder);
            Ui.Run(window, AppActions.Build);
            string said = "ShopContext's model has changes no migration covers: Add Migration… makes one";
            Passenger.App.ToolWindows.ProblemsModel problems = window.BottomPanel.Problems;
            Ui.WaitFor(() => problems.Problems.Any(p => p.Message == said) && window.Migrations.Busy is null, () => $"the pending model changes in Problems after the build ({Held(window)}; the Build window: {BuildSaid(window)})", Slow);
            runs.Ran("Reading the migrations again after a build that changed the model", "dbcontext list", "dbcontext info", "migrations list", "migrations has-pending-model-changes");
            Passenger.App.Run.Problem pending = problems.Problems.Single(p => p.Message == said);
            Assert.Equal(Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Program.cs")), pending.Path);
            window.ShowToolWindow(ToolWindowIds.Problems);
            Ui.Settle();
            ListBox found = window.ProblemsWindow.GetVisualDescendants().OfType<ListBox>().First();
            found.SelectedItem = problems.Rows.Single(r => r.Problem == pending);
            Ui.ChooseFromMenu(found, "Show Fixes and Refactorings");
            Ui.WaitFor(() => window.Assist.Offered.Contains("Add Migration…"), "Add Migration… offered at the context");
            Assert.Equal("Add Migration…", window.Assist.Offered[0]);
            Ui.Press(window, "ENTER");
            Name(window, "AddPrice");
            Ui.WaitFor(() => window.Migrations.Busy is null && Rows(window) is [(_, true), ("AddPrice", false)], () => $"AddPrice added and listed ({window.Status})", Slow);
            runs.Ran("Adding a migration from Problems", "migrations add");
            Assert.DoesNotContain(problems.Problems, p => p.Message == said);
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [(_, true), (_, true)], () => $"both applied ({window.Status})", Slow);
            runs.Ran("Updating the database after Add Migration", "database update");

            ListBox list = window.MigrationsView.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "MigrationsList");
            Ui.RightClick(Assert.IsType<ListBoxItem>(list.ContainerFromItem(window.Migrations.Migrations.Single(m => m.Name == "Initial"))));
            Ui.Choose(list.ContextMenu, ActionTitles.RollBackToNamed("Initial", 1).Shown);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the roll back's question");
            Assert.Contains("AddPrice", string.Join(' ', asked.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)), StringComparison.Ordinal);
            // A roll back lasts past Undo, so Enter on its question rolls nothing back (#3262).
            Ui.Press(asked, "ENTER");
            Ui.WaitFor(() => !asked.IsVisible && window.Migrations.Busy is null, () => $"the roll back's question answered by Enter ({window.Status})");
            Assert.True(Rows(window) is [(_, true), (_, true)], $"Enter on the roll back's question left [{string.Join(", ", Rows(window))}], where it rolls nothing back");
            runs.Ran("Answering the roll back's question with Enter");
            Ui.RightClick(Assert.IsType<ListBoxItem>(list.ContainerFromItem(window.Migrations.Migrations.Single(m => m.Name == "Initial"))));
            Ui.Choose(list.ContextMenu, ActionTitles.RollBackToNamed("Initial", 1).Shown);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "the roll back's question, asked again"), "Roll Back");
            Ui.WaitFor(() => Rows(window) is [(_, true), (_, false)], () => $"AddPrice rolled back ({window.Status})", Slow);
            runs.Ran("Rolling the database back to a listed migration", "database update");

            Tool(window, AppActions.ScriptMigrations);
            MigrationScriptDialog script = Asked<MigrationScriptDialog>(window, "Script Migrations' question");
            Ui.ClickButton(script, "Script");
            Ui.WaitFor(() => window.EditorArea.Active?.Path.EndsWith(".sql", StringComparison.Ordinal) == true, () => $"the script open in a tab ({window.Status})", Slow);
            runs.Ran("Scripting the migrations", "migrations script");
            string sql = window.EditorArea.Active!.Text.Snapshot.ToString();
            Assert.Contains("CREATE TABLE \"Products\"", sql, StringComparison.Ordinal);
            Assert.Contains("\"Price\"", sql, StringComparison.Ordinal);

            // An applied migration is rolled back and removed in one step, once the person agrees to what rolling back costs (#3186).
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [(_, true), (_, true)], () => $"AddPrice applied again ({window.Status})", Slow);
            runs.Ran("Updating the database to AddPrice again", "database update");

            // Only what the question was about is rolled back: its list forgotten while it stood (the context chosen again), nothing is.
            Tool(window, AppActions.RemoveLastMigration);
            ConfirmDialog stale = Asked<ConfirmDialog>(window, "Remove Last's question, its list then forgotten", Slow);
            window.Migrations.ChooseContext("AnotherContext");
            window.Migrations.ChooseContext("ShopContext");
            string? saidBefore = window.Status;
            Ui.ClickButton(stale, MigrationsWords.RollBackAndRemove.Shown);
            Ui.PumpUntil(() => window.Migrations.Busy is null && window.Status != saidBefore, "Remove Last's answer once agreed to, its list forgotten since the question", Slow);
            Assert.True(window.Status == MigrationsWords.ChangedSinceAsked.Shown, $"Agreed to with its list forgotten since the question, Remove Last said \"{window.Status}\", "
                + "where it does nothing: the database is updated to the migration a list read since gives, to before its first with none listed");
            runs.Ran("Agreeing to roll back a list forgotten since the question");
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => window.Migrations.Busy is null && Rows(window) is [("Initial", true), ("AddPrice", true)],
                $"both migrations still applied, listed again ({window.Status}: {string.Join(", ", Rows(window))})", Slow);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(folder, "Migrations"), "*_AddPrice*.cs"));

            Tool(window, AppActions.RemoveLastMigration);
            ConfirmDialog remove = Asked<ConfirmDialog>(window, "Remove Last's question for an applied migration", Slow);
            string question = string.Join(' ', remove.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.True(question.Contains(MigrationsWords.RemoveAppliedQuestion.Shown, StringComparison.Ordinal) && question.Contains("AddPrice", StringComparison.Ordinal),
                $"Remove Last's question for an applied migration does not say it is applied and which: {question}");
            Ui.ClickButton(remove, MigrationsWords.RollBackAndRemove.Shown);
            // Not settled: the build and model check after it are for Problems, which this does not read.
            Ui.PumpUntil(() => Rows(window) is [("Initial", true)] && window.Migrations.Busy is null, $"AddPrice rolled back, removed and the list read again ({window.Status})", Slow);
            Assert.Empty(Directory.GetFiles(Path.Combine(folder, "Migrations"), "*_AddPrice*.cs"));

            // A roll back that fails removes nothing: Initial's Down made to fail, its files and the list stay as they were.
            string initial = Directory.GetFiles(Path.Combine(folder, "Migrations"), "*_Initial.cs").Single();
            string down = File.ReadAllText(initial);
            string failing = System.Text.RegularExpressions.Regex.Replace(down, @"(void Down\(MigrationBuilder migrationBuilder\)\s*\{)", "$1 migrationBuilder.Sql(\"THIS IS NOT SQL\");");
            Assert.NotEqual(down, failing);
            File.WriteAllText(initial, failing);
            Tool(window, AppActions.RemoveLastMigration);
            Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question for Initial", Slow), MigrationsWords.RollBackAndRemove.Shown);
            Ui.PumpUntil(() => window.Migrations.Busy is null && window.Migrations.Failure is not null, $"the roll back of Initial to fail ({window.Status})", Slow);
            Assert.True(Rows(window) is [("Initial", true)] && Directory.GetFiles(Path.Combine(folder, "Migrations"), "*_Initial.cs").Length == 1,
                $"A roll back that failed left [{string.Join(", ", Rows(window))}] and Initial's files {(File.Exists(initial) ? "there" : "gone")}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The SQL a chosen migration runs is read by itself and gives way to what the person asks. Asked while that reading
    /// asked MSBuild where the build is, an update or a roll back ended with it, without a question or a word.</summary>
    private void What_is_asked_as_the_window_reads_the_SQL_by_itself_runs()
    {
        MainWindow window = Ui.OpenFolder(fixture.Full, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && Rows(window) is [("Initial", true)] && PropertiesAsked().Length == 0, () => $"Initial listed as applied ({Held(window)})", Slow);
            using EfRuns runs = new(fixture.Full);
            // Asked at each of the reading's questions to MSBuild in turn, until one goes on past them all.
            MigrationRow initial = window.Migrations.Migrations.Single();
            for (int nth = 1; ; nth++)
            {
                HashSet<string> asked = [];
                window.MigrationsView.Choose("Initial");
                Ui.PumpUntil(() =>
                {
                    asked.UnionWith(PropertiesAsked());
                    return asked.Count >= nth || window.Migrations.SqlOf(initial).Sql is not null;
                }, $"question {nth} of the reading of Initial's SQL to MSBuild, or the SQL", Slow);
                if (asked.Count < nth)
                {
                    Assert.True(nth > 2, $"The reading of Initial's SQL was seen to ask MSBuild {asked.Count} questions, so an update was asked at {nth - 1} moments of it ({Held(window)})");
                    break;
                }
                Assert.True(window.Perform(AppActions.UpdateDatabase), $"Update Database did not run ({Held(window)})");
                // With none chosen, no reading begins as the update ends.
                window.MigrationsView.Choose(string.Empty);
                Ui.WaitFor(() => window.Migrations.Busy is null && runs.Took("database update"), () => $"dotnet ef to update the database, asked at question {nth} of the reading ({Held(window)})", Slow);
            }
        }
        finally
        {
            window.Close();
        }

        static string[] PropertiesAsked() =>
            [.. Passenger.Workspace.ProjectHosts.Unanswered().Split('\n').Where(l => l.Contains($": {Passenger.Host.HostMethods.Properties}, ", StringComparison.Ordinal)).Select(l => l[..l.IndexOf(", request ", StringComparison.Ordinal)] + RequestOf(l))];

        // A request by its number, without how long it has waited.
        static string RequestOf(string line) => new([.. line[(line.IndexOf(", request ", StringComparison.Ordinal) + 10)..].TakeWhile(char.IsAsciiDigit)]);
    }

    /// <summary>A migration chosen while a build runs has its SQL read as the build ends, by the window itself. That reading held
    /// off the look at the build, so Problems never said the model changes it left without a migration.</summary>
    private void The_model_is_checked_after_a_build_that_ends_as_the_window_reads_the_SQL_by_itself()
    {
        MainWindow window = Ui.OpenFolder(fixture.Full, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && Rows(window) is [("Initial", true)], () => $"Initial listed as applied ({Held(window)})", Slow);
            using EfRuns runs = new(fixture.Full);
            File.AppendAllText(Path.Combine(fixture.Full, "Program.cs"), "\npublic class BuiltSince { }\n");
            Assert.True(window.Perform(AppActions.Build), $"Build did not run ({Held(window)})");
            Ui.PumpUntil(() => window.IsBuilding, "the build to begin", Slow);
            window.MigrationsView.Choose("Initial");
            Assert.True(window.IsBuilding && window.Migrations.Busy is null, $"Initial was not chosen while the build ran alone ({Held(window)})");
            Ui.WaitFor(() => window.Migrations.Busy is null && runs.Took("migrations has-pending-model-changes"), () => $"the model checked after the build ({Held(window)})", Slow);
            Ui.WaitFor(() => window.Migrations.SqlOf(window.Migrations.Migrations.Single()).Sql is not null, () => $"Initial's SQL read of the build since ({Held(window)})", Slow);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The end of the Build window, where each dotnet ef run says what it met.</summary>
    private static string BuildSaid(MainWindow window)
    {
        window.BottomPanel.Build.Flush();
        return string.Join('\n', window.BottomPanel.Build.Document.Snapshot.ToString().Split('\n').TakeLast(30));
    }
}
