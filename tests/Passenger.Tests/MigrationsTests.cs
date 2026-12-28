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
/// which the database has, Add, Update (to the latest and back to one), Script into a tab; and what keeps dotnet ef
/// from working (no tool, no Design package, a context it cannot make) found before the command, fixed in place, and
/// the command then made. EF Core and dotnet-ef come from the package cache through the run's local feed, never
/// nuget.org.</summary>
public sealed class MigrationsTests(MigrationsFixture fixture) : IClassFixture<MigrationsFixture>
{
    /// <summary>The longest a build and a dotnet ef command take together on a developer's machine, scaled by the run.</summary>
    private static readonly TimeSpan Slow = TimeSpan.FromMinutes(2);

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
    }

    /// <summary>A migration added or removed is one step of Undo, and where each provider's migrations are kept in a project
    /// of its own, the project shown is the one listed.</summary>
    [AvaloniaFact]
    public void A_migration_is_taken_back_whole_and_each_providers_set_is_listed_as_its_own()
    {
        fixture.PrepareUndoAndProviders();
        Flow.Step(nameof(Undo_takes_back_an_added_or_removed_migration_in_one_step_rolling_the_database_back_first),
            Undo_takes_back_an_added_or_removed_migration_in_one_step_rolling_the_database_back_first);
        OpenWindows.CloseAll();
        Flow.Step(nameof(With_a_project_per_provider_the_project_shown_is_the_one_whose_migrations_are_listed),
            With_a_project_per_provider_the_project_shown_is_the_one_whose_migrations_are_listed);
    }

    /// <summary>Two branches that each added a migration (#3662). Main merged into a branch with the snapshot in conflict: the
    /// window waits and builds nothing, and the bar over the snapshot takes main's and adds the branch's again on top, what
    /// was written by hand in it kept and the database that had it rolled back first; Undo puts the merge back as it was, the
    /// conflict too, and says what it leaves. A branch merged into main without a conflict: main's stays and the branch's is
    /// added again, but not once the merge is on a remote.</summary>
    [AvaloniaFact]
    public void Two_branches_migrations_are_put_right_in_one_step_which_undo_takes_back()
    {
        fixture.PrepareBranching();
        string folder = fixture.Branching;
        string program = Path.Combine(folder, "Program.cs");
        string snapshot = Path.Combine(folder, "Migrations", "ShopContextModelSnapshot.cs");
        string trash = TestFolders.Create("migrations-trash-");
        string remote = TestFolders.Create("migrations-remote-");
        Trash.Folder = trash;
        TestFolders.Write(folder, ".gitignore", "bin/\nobj/\n*.db*\n");
        TestGit.Init(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        void Listed(string what, params string[] names) => Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null && Rows(window).Select(r => r.Name).SequenceEqual(names),
            () => $"{what} ({window.Status}; {string.Join(", ", Rows(window))}; gaps: {Gaps(window)})", Slow);
        void Commit(string message)
        {
            TestGit.Run(folder, "add", "-A");
            TestGit.Run(folder, "commit", "-q", "-m", message);
        }
        void Refresh() => Ui.Await(window.Vcs.RefreshAsync(), "Git's state read again");
        void Switched(string what, string[] to, params string[] names)
        {
            TestGit.Run(folder, ["switch", "-q", .. to]);
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Listed(what, names);
        }
        void Property(string after, string name) =>
            Write(program, File.ReadAllText(program).Replace($"{after}\n", $"{after}\n    public int? {name} {{ get; set; }}\n", StringComparison.Ordinal));
        string Migration(string name) => Directory.GetFiles(Path.Combine(folder, "Migrations"), $"*_{name}.cs").Single();
        const string id = "    public int Id { get; set; }";
        const string named = "    public string Name { get; set; } = \"\";";
        const string byHand = "migrationBuilder.Sql(\"UPDATE Products SET Colour = 1\"); // Every one is green.";
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Listed("the shop's migrations listed");
            Add(window, "Initial");
            Commit("Initial");
            TestGit.Run(folder, "switch", "-q", "-c", "zone");
            Property(named, "Zone");
            Add(window, "AddZone");
            Commit("AddZone");
            Switched("main's migrations alone", ["main"], "Initial");
            Property(id, "Age");
            Add(window, "AddAge");
            Commit("AddAge");
            Switched("the first migration alone", ["-c", "colour", "HEAD~1"], "Initial");
            Property(named, "Colour");
            Add(window, "AddColour");
            string colour = File.ReadAllText(Migration("AddColour"));
            int down = colour.IndexOf("protected override void Down", StringComparison.Ordinal);
            int end = colour.LastIndexOf('}', down);
            Write(Migration("AddColour"), colour.Insert(end, $"    {byHand}\n        "));
            Ui.Settle();
            Tool(window, AppActions.UpdateDatabase);
            Ui.WaitFor(() => Rows(window) is [("Initial", true), ("AddColour", true)] && window.Migrations.Busy is null, () => $"both applied ({window.Status})", Slow);
            Assert.Null(window.Migrations.Branched);
            MigrationRow applied = window.Migrations.Migrations[^1];
            Assert.Equal(MigrationsWords.StandsThere("AddColour"), window.Migrations.WhyNotUpdateTo(applied));
            Assert.Null(window.Migrations.WhyNotUpdateTo(window.Migrations.Migrations[0]));
            Commit("AddColour");

            Assert.ThrowsAny<Exception>(() => TestGit.Run(folder, "merge", "-q", "main"));
            Refresh();
            Ui.WaitFor(() => window.Migrations.Branched is not null, () => $"the snapshot's conflict seen as two branches' migrations ({string.Join(", ", window.Vcs.Conflicts.Select(c => c.Name))})", Slow);
            EfBranched branched = window.Migrations.Branched!;
            Assert.Equal((true, "AddColour", false), (branched.InConflict, Assert.Single(branched.Names), branched.KeepsYours));
            string merged = File.ReadAllText(snapshot);
            string[] files = Files(folder, "Migrations");
            window.OpenFile(snapshot);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerLink == MigrationsWords.AddAgain("AddColour").Shown, () => $"the step offered over the snapshot, whose bar says {window.EditorArea.ActiveGroup.BannerText}");
            Assert.False(window.IsBuilding, "The window started a build over the conflict");

            Ui.Click(window.EditorArea.ActiveGroup.BannerLinkControl);
            ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before the database is rolled back", Slow);
            Assert.True(Words(asked).Contains(MigrationsWords.TakingApplied("AddColour").Shown, StringComparison.Ordinal), $"The step over an applied migration asks: {Words(asked)}");
            Ui.ClickButton(asked, MigrationsWords.RollBack.Shown);
            Listed("AddColour added again on top of AddAge", "Initial", "AddAge", "AddColour");
            Assert.Equal([true, false, false], Rows(window).Select(r => r.Applied == true));
            Assert.Empty(window.Vcs.Conflicts);
            Assert.Null(window.Migrations.Branched);
            // The merge's commit is to hold what the step made, not the migration it took away.
            Assert.Equal(string.Empty, TestGit.Run(folder, "status", "--porcelain").Split('\n').FirstOrDefault(l => l.Contains("Migrations/", StringComparison.Ordinal) && l[1] != ' ') ?? string.Empty);
            string again = File.ReadAllText(Migration("AddColour"));
            Assert.True(again.Contains(byHand, StringComparison.Ordinal), $"What was written by hand in the migration is lost as it is added again:\n{again}");
            Assert.False(again.Contains("\"Age\"", StringComparison.Ordinal), $"The migration added again holds more than its own change:\n{again}");
            string[] made = Files(folder, "Migrations");

            string question = string.Empty;
            window.Confirm = (_, text, _) =>
            {
                question = text;
                return Task.FromResult(true);
            };
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => Files(folder, "Migrations").SequenceEqual(files) && window.Vcs.Conflicts.Count == 1, () => $"Undo to put the merge back, where there is {string.Join(", ", Files(folder, "Migrations"))} ({window.Status})", Slow);
            Assert.Equal(merged, File.ReadAllText(snapshot));
            Assert.True(question.Contains(MigrationsWords.DatabaseStays("AddColour").Shown, StringComparison.Ordinal), $"Undo's question says nothing of the database it leaves without the migration: {question}");
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Ui.WaitFor(() => Files(folder, "Migrations").SequenceEqual(made) && window.Vcs.Conflicts.Count == 0, () => $"Redo to make the step again, where there is {string.Join(", ", Files(folder, "Migrations"))} ({window.Status})", Slow);
            Assert.Equal(again, File.ReadAllText(Migration("AddColour")));
            Ui.Settle();

            TestGit.Run(folder, "reset", "-q", "--hard");
            TestGit.Run(folder, "switch", "-q", "main");
            TestGit.Run(folder, "merge", "-q", "--no-edit", "zone");
            TestGit.Run(remote, "init", "-q", "--bare");
            TestGit.Run(folder, "remote", "add", "origin", remote);
            TestGit.Run(folder, "push", "-q", "origin", "main");
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Listed("both branches' migrations", "Initial", "AddZone", "AddAge");
            Ui.WaitFor(() => window.Migrations.Branched is { MergedOn: not null }, () => $"the merge seen as two branches' migrations, on the remote already (gaps: {Gaps(window)})", Slow);
            Assert.Equal(EfFixKind.AddMigration, Assert.Single(window.Migrations.BranchedGap!.Fixes).Kind);
            TestGit.Run(folder, "remote", "remove", "origin");
            Refresh();
            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => window.Migrations.Branched is { MergedOn: null } && window.Migrations.Busy is null, () => $"the merge as one no remote has (gaps: {Gaps(window)})", Slow);
            Assert.Equal((false, "AddZone", true), (window.Migrations.Branched!.InConflict, Assert.Single(window.Migrations.Branched.Names), window.Migrations.Branched.KeepsYours));
            Ui.ClickButton(window.MigrationsView, MigrationsWords.AddAgainOnYours("AddZone").Shown);
            Listed("AddZone added again on top of AddAge", "Initial", "AddAge", "AddZone");
            Assert.Null(window.Migrations.Branched);
        }
        finally
        {
            window.Close();
            Trash.Folder = null;
            TestFolders.Delete(trash);
            TestFolders.Delete(remote);
        }
    }

    /// <summary>A missing dotnet-ef tool, Design package or design-time factory is found before the command, fixed in
    /// place and taken back by Undo without disturbing typing in another file.</summary>
    [AvaloniaFact]
    public void Missing_migration_tools_packages_and_factories_are_fixed_in_place()
    {
        fixture.PrepareMissingFixes();
        Flow.Step(nameof(A_missing_tool_and_Design_package_are_found_before_the_command_fixed_in_place_and_the_command_made),
            A_missing_tool_and_Design_package_are_found_before_the_command_fixed_in_place_and_the_command_made);
        OpenWindows.CloseAll();
        Flow.Step(nameof(Typing_in_another_file_while_a_fix_adds_a_package_stays_that_files_own_undo),
            Typing_in_another_file_while_a_fix_adds_a_package_stays_that_files_own_undo);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_context_the_tools_cannot_make_is_said_with_why_and_a_design_time_factory_added_in_place_and_taken_back_by_undo),
            A_context_the_tools_cannot_make_is_said_with_why_and_a_design_time_factory_added_in_place_and_taken_back_by_undo);
    }

    /// <summary>EF Core's packages move as one set with their provider in both Migrations alignment fixes (respecting
    /// restore failure and feed publish age) and the NuGet window, including central package management.</summary>
    [AvaloniaFact]
    public void Ef_cores_provider_alignment_and_NuGet_set_updates_keep_packages_in_step()
    {
        fixture.PrepareProvidersAndNuGet();
        MainWindow providers = Ui.OpenFolder(fixture.ProviderBehind, languageServer: false);
        try
        {
            Flow.Step(nameof(A_provider_behind_EF_Core_is_said_with_both_versions_and_EF_Core_moved_to_what_it_supports_as_one_undo_step),
                () => A_provider_behind_EF_Core_is_said_with_both_versions_and_EF_Core_moved_to_what_it_supports_as_one_undo_step(providers, fixture.ProviderBehind));
            Ui.ResetPrompts(providers);
            SwitchFolder(providers, fixture.ProviderUnrestorable);
            Flow.Step(nameof(A_provider_alignment_whose_restore_fails_puts_the_project_back_as_it_was_and_says_so),
                () => A_provider_alignment_whose_restore_fails_puts_the_project_back_as_it_was_and_says_so(providers, fixture.ProviderUnrestorable));
        }
        finally
        {
            providers.Close();
            OpenWindows.CloseAll();
        }
        MainWindow youngWindow = Ui.OpenFolder(fixture.ProviderYoung, languageServer: false);
        try
        {
            Flow.Step(nameof(A_provider_version_within_its_feeds_minimum_publish_age_is_never_what_brings_it_into_step),
                () => A_provider_version_within_its_feeds_minimum_publish_age_is_never_what_brings_it_into_step(youngWindow, fixture.ProviderYoung));
        }
        finally
        {
            youngWindow.Close();
            OpenWindows.CloseAll();
        }
        MainWindow nuget = Ui.OpenFolder(fixture.NuGetWarnSet, languageServer: false);
        try
        {
            Flow.Step(nameof(The_NuGet_windows_update_of_EF_Core_past_its_provider_warns_and_updates_the_set_with_the_provider_together),
                () => The_NuGet_windows_update_of_EF_Core_past_its_provider_warns_and_updates_the_set_with_the_provider_together(nuget, fixture.NuGetWarnSet));
            SwitchFolder(nuget, fixture.NuGetCentral);
            Flow.Step(nameof(Under_central_package_management_updating_the_set_moves_the_set_other_projects_reference_too),
                () => Under_central_package_management_updating_the_set_moves_the_set_other_projects_reference_too(nuget, fixture.NuGetCentral));
            SwitchFolder(nuget, fixture.NuGetSetMove);
            Flow.Step(nameof(Updating_one_of_EF_Cores_packages_moves_the_projects_others_with_it_as_one_undo_step_and_an_install_adds_one_alone),
                () => Updating_one_of_EF_Cores_packages_moves_the_projects_others_with_it_as_one_undo_step_and_an_install_adds_one_alone(nuget, fixture.NuGetSetMove));
        }
        finally
        {
            nuget.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>The library declaring the context, its startup web app and the chosen or typed environment are those
    /// dotnet ef runs with and keeps with the folder.</summary>
    [AvaloniaFact]
    public void The_startup_project_and_environment_are_those_dotnet_ef_runs_with()
    {
        fixture.PrepareProjectsAndEnvironment();
        Flow.Step(nameof(The_library_declaring_the_context_is_the_project_and_the_web_app_running_it_the_first_startup),
            The_library_declaring_the_context_is_the_project_and_the_web_app_running_it_the_first_startup);
        OpenWindows.CloseAll();
        Flow.Step(nameof(The_environment_chosen_beside_the_startup_project_is_the_one_dotnet_ef_runs_in_kept_with_the_folder_and_a_typed_one_taken),
            The_environment_chosen_beside_the_startup_project_is_the_one_dotnet_ef_runs_in_kept_with_the_folder_and_a_typed_one_taken);
    }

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

    /// <summary>Opens <paramref name="folder"/> in an already-shown window and waits for its opening work to land.</summary>
    private static void SwitchFolder(MainWindow window, string folder) =>
        Ui.SwitchFolder(window, folder);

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
            ConfirmDialog stale = Asked<ConfirmDialog>(window, "Remove Last's question, its list then forgotten");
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
            ConfirmDialog remove = Asked<ConfirmDialog>(window, "Remove Last's question for an applied migration");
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
            Ui.ClickButton(Asked<ConfirmDialog>(window, "Remove Last's question for Initial"), MigrationsWords.RollBackAndRemove.Shown);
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

    /// <summary>What the Migrations window holds, for a wait's words: what it said, what it runs, its gaps, rows and choice, and
    /// what the project hosts were asked.</summary>
    private static string Held(MainWindow window) => $"status: {window.Status}; under way: {window.Migrations.Busy?.Shown}; gaps: {Gaps(window)}; "
        + $"rows: [{string.Join(", ", Rows(window))}], {window.MigrationsView.Chosen?.Name ?? "none"} chosen; hosts: {Passenger.Workspace.ProjectHosts.Unanswered()}";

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
            Ui.Settle();
            ExplorerNode[] files = [.. window.ExplorerView.Tree.Rows.Where(r => r.Path is { } path && Path.GetFileName(Path.GetDirectoryName(path)) == "Migrations")];
            Assert.Equal(["DropName", "Initial", "ShopContextModelSnapshot.cs"], files.Where(f => f.Depth == files[0].Depth).Select(f => f.Shown.English));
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

    /// <summary>The database the window shows beside the context.</summary>
    private static string? InSight(MainWindow window) =>
        window.MigrationsView.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "MigrationsDatabase" && t.IsEffectivelyVisible).Text;

    /// <summary>What a dialog says, without the places its long names may break at.</summary>
    private static string Words(Window dialog) =>
        string.Join(' ', dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)).Replace("\u200B", string.Empty, StringComparison.Ordinal);

    /// <summary>A statement run on a SQLite file, and what it answers first.</summary>
    private static object? Sql(string file, string statement)
    {
        using Microsoft.Data.Sqlite.SqliteConnection connection = new($"Data Source={file};Pooling=False");
        connection.Open();
        using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
        command.CommandText = statement;
        return command.ExecuteScalar();
    }

    private static void Write(string file, string text) => File.WriteAllText(file, text);

    /// <summary>The tool's manifest the fix makes is made as the folder's .editorconfig asks, CRLF and a UTF-8 BOM, which
    /// dotnet tool's own write of it keeps.</summary>
    private void A_missing_tool_and_Design_package_are_found_before_the_command_fixed_in_place_and_the_command_made()
    {
        string folder = fixture.MissingToolAndDesign;
        TestFolders.Write(folder, ".editorconfig", "root = true\n\n[dotnet-tools.json]\nend_of_line = crlf\ncharset = utf-8-bom\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        List<string> opened = [];
        window.EditorArea.Opened += (_, document) => opened.Add($"{Path.GetFileName(document.Path)}, opened from:\n"
            + string.Join("\n", new System.Diagnostics.StackTrace().ToString().Split('\n').Where(f => f.Contains(" Passenger.", StringComparison.Ordinal)).Take(12)));
        try
        {
            // Found as the projects are read, the window hidden.
            string found = string.Empty;
            Ui.WaitFor(() => (found = string.Join(" | ", window.Migrations.Gaps.Select(g => g.Said.English))).Contains("dotnet ef is not installed here", StringComparison.Ordinal)
                && found.Contains("lacks Microsoft.EntityFrameworkCore.Design", StringComparison.Ordinal), () => $"both gaps found with the window hidden ({found})");
            Assert.False(window.DockHost[ToolWindowIds.Migrations].IsBuilt, "Finding what dotnet ef lacks built the hidden Migrations window's view");
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => Gaps(window).Contains("dotnet ef is not installed here", StringComparison.Ordinal)
                && Gaps(window).Contains("lacks Microsoft.EntityFrameworkCore.Design", StringComparison.Ordinal), $"both gaps shown before any command ({Gaps(window)})");
            Assert.False(window.Migrations.Listed, "The window ran dotnet ef with the tool missing");

            // Nothing can be added yet: the button says what is missing, told once in the window (#3664).
            Button add = window.MigrationsView.Add;
            Assert.True(!add.IsEnabled && ToolButtons.WhyGreyed(add)?.English == window.Migrations.Gaps[0].Said.English, $"With dotnet ef missing, Add Migration is {(add.IsEnabled ? "there to press" : $"greyed for {ToolButtons.WhyGreyed(add)}")}");
            Assert.Equal(window.MigrationsView.GapsShown.Distinct(), window.MigrationsView.GapsShown);
            Tool(window, AppActions.UpdateDatabase);
            ChoiceDialog tool = Asked<ChoiceDialog>(window, "the missing tool's question");
            Ui.ClickButton(tool, $"Pin the Local dotnet-ef to {ShopApp.Version}");
            ChoiceDialog design = Asked<ChoiceDialog>(window, "the missing Design package's question", Slow);
            Ui.ClickButton(design, $"Add Microsoft.EntityFrameworkCore.Design {ShopApp.Version}");
            Ui.WaitFor(() => window.Migrations is { Busy: null, Failure: null } && Gaps(window).Length == 0, () => $"the database updated once both were fixed ({window.Status}; gaps: {Gaps(window)})", Slow);
            Add(window, "Initial");
            Ui.WaitFor(() => Directory.Exists(Path.Combine(folder, "Migrations")) && Directory.GetFiles(Path.Combine(folder, "Migrations"), "*_Initial.cs").Length == 1,
                $"the migration made once both were fixed ({window.Status}; gaps: {Gaps(window)})", Slow);

            JsonObject manifest = (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "dotnet-tools.json")))!;
            Assert.Equal(ShopApp.Version, manifest["tools"]!["dotnet-ef"]!["version"]!.GetValue<string>());
            InForm(Path.Combine(folder, "dotnet-tools.json"), "its .editorconfig asks for");
            string project = File.ReadAllText(Path.Combine(folder, "Shop.csproj"));
            Assert.Contains($"<PackageReference Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{ShopApp.Version}\"", project, StringComparison.Ordinal);
            Assert.Contains("<PrivateAssets>all</PrivateAssets>", project, StringComparison.Ordinal);
            Ui.WaitFor(() => Gaps(window).Length == 0, $"no gap left ({Gaps(window)})");

            // The migration the command made is the last step, then each fix before it.
            UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"), () => string.Join("\n", opened));
            Ui.WaitFor(() => Files(folder, "Migrations").Length == 0 && window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migration taken back and the list read again ({window.Status})", Slow);
            UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"), () => string.Join("\n", opened));
            Assert.DoesNotContain("Microsoft.EntityFrameworkCore.Design", File.ReadAllText(Path.Combine(folder, "Shop.csproj")), StringComparison.Ordinal);
            UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"), () => string.Join("\n", opened));
            Assert.False(File.Exists(Path.Combine(folder, "dotnet-tools.json")), "Undo left the tool manifest the fix made");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The missing Design package's fix from the window's button while the person types in Program.cs as its install
    /// runs (held): Undo there takes back the typing alone, asking nothing, the package staying, and the fix's own Undo in
    /// the Solution view takes the package out and leaves the typing, where the fix's command took the typing as its own.</summary>
    private void Typing_in_another_file_while_a_fix_adds_a_package_stays_that_files_own_undo()
    {
        string folder = fixture.MissingDesign;
        string program = Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Program.cs"));
        string project = Path.Combine(folder, "Shop.csproj");
        TaskCompletionSource installed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(program);
            window.ShowToolWindow(ToolWindowIds.Migrations);
            string fix = $"Add Microsoft.EntityFrameworkCore.Design {ShopApp.Version}";
            Ui.WaitFor(() => Gaps(window).Contains("lacks Microsoft.EntityFrameworkCore.Design", StringComparison.Ordinal) && window.Migrations.Busy is null,
                $"the missing Design package found ({Gaps(window)})", Slow);
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            string had = editor.Document.Snapshot.ToString();

            Task held = window.Session.Packages.HoldNextChange(installed.Task);
            Ui.ClickButton(window.MigrationsView, fix);
            ChoiceDialog asked = Asked<ChoiceDialog>(window, "the fix's question, before it reaches the feeds");
            Button add = asked.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == fix);
            // Pumped, not settled: the package change holds the window's background work while its install is held.
            Ui.Click(add, settle: false);
            Ui.PumpUntil(() => held.IsCompleted, $"the Design package's install to be held ({window.Status})", Slow);
            Assert.Equal(program, window.EditorArea.Active?.Path);
            Ui.PlaceAfter(editor, "Console.WriteLine(context.Products.Count());");
            editor.Focus();
            window.KeyTextInput(" // typed meanwhile");
            string typed = editor.Document.Snapshot.ToString();
            Assert.Contains("Count()); // typed meanwhile", typed, StringComparison.Ordinal);
            installed.SetResult();
            Ui.WaitFor(() => File.ReadAllText(project).Contains("Microsoft.EntityFrameworkCore.Design", StringComparison.Ordinal) && window.Migrations.Busy is null,
                $"the Design package added once its install went on ({window.Status}; gaps: {Gaps(window)})", Slow);

            List<string> questions = [];
            window.Confirm = (_, question, _) =>
            {
                questions.Add(question);
                return Task.FromResult(true);
            };
            window.OpenFile(program);
            Ui.Settle();
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Assert.True(questions.Count == 0, $"Undo in Program.cs asked {string.Join(" | ", questions)}, as though the typing were the package add's");
            Assert.Equal(had, editor.Document.Snapshot.ToString());
            Assert.Contains("Microsoft.EntityFrameworkCore.Design", File.ReadAllText(project), StringComparison.Ordinal);
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Assert.Equal(typed, editor.Document.Snapshot.ToString());

            UndoFromExplorer(window, project);
            Assert.DoesNotContain("Microsoft.EntityFrameworkCore.Design", File.ReadAllText(project), StringComparison.Ordinal);
            Assert.Equal(typed, window.EditorArea.Find(program)?.Text.Snapshot.ToString());
        }
        finally
        {
            installed.TrySetResult();
            window.Close();
        }
    }

    /// <summary>An API beside the library holding its context, as a solution is often laid out (#2011): Project offers the
    /// library alone, chosen, never the web app that has only the Design package; Startup offers the web app that runs it
    /// first, then the library itself and the services library referencing it, never the domain library it references.
    /// Every project's C# files are read only once the window is shown.</summary>
    private void The_library_declaring_the_context_is_the_project_and_the_web_app_running_it_the_first_startup()
    {
        string folder = fixture.Layered;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Session.Projects is { Count: 4 } all && all.All(p => p.IsEvaluated),
                () => $"the four projects evaluated ({string.Join(", ", window.Session.Projects.Select(p => $"{p.Name}: {(p.IsEvaluated ? "evaluated" : p.Problem ?? "not yet")}"))})");
            Ui.Settle();
            Assert.True(window.Session.EfProjects.Whole is null,
                "Every project's C# files were read with the Migrations window never shown: each folder EF Core reaches would pay for a window nobody opened");
            window.ShowToolWindow(ToolWindowIds.Migrations);
            Ui.WaitFor(() => window.Session.EfProjects.IsWholeOf(window.Session.Projects), () => "what every project declares read once the window was shown");
            Ui.Settle();
            MigrationsController migrations = window.Migrations;
            Assert.True(Names(migrations.Projects) == "MyApp.Data" && migrations.Project?.Name == "MyApp.Data",
                $"Project offered [{Names(migrations.Projects)}], {migrations.Project?.Name ?? "none"} chosen: the library holding the context would not be where migrations are made");
            Assert.True(Names(migrations.Startups) == "MyApp.Api, MyApp.Data, MyApp.Services" && migrations.Startup?.Name == "MyApp.Api",
                $"Startup offered [{Names(migrations.Startups)}], {migrations.Startup?.Name ?? "none"} chosen: dotnet ef would not start the web app that runs the context");
            // The one project to choose greys its chooser, which says why under the pointer; the startups' stays a choice.
            ComboBox Chooser(string name) => window.MigrationsView.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == name);
            (bool Enabled, string? Tip) Said(string name) => (Chooser(name).IsEnabled, ToolTip.GetTip(Chooser(name)) as string);
            Assert.True(Said("MigrationsProject") == (false, "No other project here uses EF Core")
                && Said("MigrationsStartup") == (true, "The project dotnet ef starts to make the context, as its run does"),
                $"The project chooser is {Said("MigrationsProject")} and the startup chooser {Said("MigrationsStartup")}: a chooser greyed for its one choice says nothing of why under the pointer");
            Assert.True(migrations.Declared is [{ Context: "AppDbContext" } declared] && Path.GetFileName(declared.File) == "AppDbContext.cs",
                $"The context was found declared as [{string.Join(", ", migrations.Declared)}]: Show Fixes and Refactorings there would offer none of the window's fixes");
        }
        finally
        {
            window.Close();
        }
    }

    private static string Names(IEnumerable<Passenger.Workspace.ProjectModel> projects) => string.Join(", ", projects.Select(p => p.Name));

    private static void A_provider_behind_EF_Core_is_said_with_both_versions_and_EF_Core_moved_to_what_it_supports_as_one_undo_step(MainWindow window, string folder)
    {
        window.ShowToolWindow(ToolWindowIds.Migrations);
        string said = $"{ShopApp.Provider} 1.0.0 supports EF Core {ShopApp.Older}; Shop has EF Core {ShopApp.Version}";
        Ui.WaitFor(() => Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null, $"the provider behind said with both versions ({Gaps(window)})", Slow);

        // No version of the provider supports EF Core's newest: EF Core's packages go to the newest it supports.
        string fix = $"Bring {ShopApp.Provider} and EF Core into Step";
        Ui.ClickButton(window.MigrationsView, fix);
        ChoiceDialog asked = Asked<ChoiceDialog>(window, "the fix's question, before it reads the feeds");
        Ui.ClickButton(asked, fix);
        string project = Path.Combine(folder, "Shop.csproj");
        Ui.WaitFor(() => File.ReadAllText(project).Contains($"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Older}\"", StringComparison.Ordinal)
            && File.ReadAllText(project).Contains($"Microsoft.EntityFrameworkCore.Design\" Version=\"{ShopApp.Older}\"", StringComparison.Ordinal)
            && !Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null,
            $"EF Core's packages moved to {ShopApp.Older} and the gap gone ({window.Status}; gaps: {Gaps(window)})", Slow);
        Assert.Contains($"{ShopApp.Provider}\" Version=\"1.0.0\"", File.ReadAllText(project), StringComparison.Ordinal);

        UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"));
        Assert.Contains($"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Version}\"", File.ReadAllText(project), StringComparison.Ordinal);
        Assert.Contains($"Microsoft.EntityFrameworkCore.Design\" Version=\"{ShopApp.Version}\"", File.ReadAllText(project), StringComparison.Ordinal);
    }

    /// <summary>The provider's 5.0.0 supports the project's EF Core, but its feed published it within the 72 hours its
    /// minPublishAgeHours asks (#2341): bringing the provider into step leaves it at 1.0.0 and moves EF Core to what that
    /// supports, as with no newer provider at all, where without the age it would have taken the provider to 5.0.0.</summary>
    private static void A_provider_version_within_its_feeds_minimum_publish_age_is_never_what_brings_it_into_step(MainWindow window, string folder)
    {
        string project = Path.Combine(folder, "Shop.csproj");
        window.ShowToolWindow(ToolWindowIds.Migrations);
        string said = $"{ShopApp.Provider} 1.0.0 supports EF Core {ShopApp.Older}";
        Ui.WaitFor(() => Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null, $"the provider behind ({Gaps(window)})", Slow);
        EfFix align = window.Migrations.Gaps.SelectMany(g => g.Fixes).First(f => f.Kind == EfFixKind.AlignProvider);
        Task<Passenger.Core.Words?> fixing = window.Migrations.FixAsync(align);
        Ui.ClickButton(Asked<ChoiceDialog>(window, "the fix's question"), align.Title.English);
        string? why = Ui.Await(fixing, "the alignment's end", Slow)?.English;
        string written = File.ReadAllText(project);
        Assert.True(why is null && written.Contains($"{ShopApp.Provider}\" Version=\"1.0.0\"", StringComparison.Ordinal)
            && written.Contains($"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Older}\"", StringComparison.Ordinal),
            $"Bringing the provider into step with 5.0.0 too new for its feed said \"{why}\" and left the project as:\n{written}");
    }

    /// <summary>The provider's version that supports the project's EF Core needs a package no feed holds, so the alignment's
    /// restore fails: the project is put back as it was and restored again, the fix saying it failed and that the project
    /// was put back, the provider still behind and nothing left for Undo.</summary>
    private static void A_provider_alignment_whose_restore_fails_puts_the_project_back_as_it_was_and_says_so(MainWindow window, string folder)
    {
        string project = Path.Combine(folder, "Shop.csproj");
        byte[] before = File.ReadAllBytes(project);
        window.ShowToolWindow(ToolWindowIds.Migrations);
        string said = $"{ShopApp.Provider} 1.0.0 supports EF Core {ShopApp.Older}";
        Ui.WaitFor(() => Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null, $"the provider behind ({Gaps(window)})", Slow);
        EfFix align = window.Migrations.Gaps.SelectMany(g => g.Fixes).First(f => f.Kind == EfFixKind.AlignProvider);
        Task<Passenger.Core.Words?> fixing = window.Migrations.FixAsync(align);
        Ui.ClickButton(Asked<ChoiceDialog>(window, "the fix's question"), align.Title.English);
        string? why = Ui.Await(fixing, "the alignment's end", Slow)?.English;

        Assert.True(File.ReadAllBytes(project).AsSpan().SequenceEqual(before), $"The alignment whose restore failed left the project as:\n{File.ReadAllText(project)}\n(it said: {why})");
        Assert.True(why is not null && why.EndsWith("; Shop.csproj put back as before", StringComparison.Ordinal),
            $"The alignment whose restore failed said \"{why}\", not that it failed and put the project back");
        Ui.WaitFor(() => Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null,
            $"the provider still behind once the project was restored again ({Gaps(window)})", Slow);
        Assert.True(window.EditorArea.Commands.ToUndo(null) is null, $"The failed alignment left {window.EditorArea.Commands.ToUndo(null)?.Name} for Undo");
    }

    /// <summary>A context dotnet ef cannot make is said with why, and the design-time factory added for it reads the
    /// context's own connection from the configuration by its name: with Reporting's string (a production password in it)
    /// configured before Shop's, ShopContextFactory reads Shop and holds no connection string, Reporting's or another, made
    /// with the CRLF and UTF-8 BOM its .editorconfig asks; dotnet ef then makes the context through it, and Undo takes the
    /// factory back.</summary>
    private void A_context_the_tools_cannot_make_is_said_with_why_and_a_design_time_factory_added_in_place_and_taken_back_by_undo()
    {
        string folder = fixture.UnregisteredFactory;
        TestFolders.Write(folder, ".editorconfig", "root = true\n\n[*Factory.cs]\nend_of_line = crlf\ncharset = utf-8-bom\n");
        const string Production = "Server=reporting.example;Database=reports;User Id=sa;Password=Pr0duction-Secret";
        TestFolders.Write(folder, "appsettings.json", $$"""
            {
              "ConnectionStrings": {
                "Reporting": "{{Production}}",
                "Shop": "Data Source=shop.db"
              }
            }

            """);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ShowToolWindow(ToolWindowIds.Migrations);
            string said = "dotnet ef cannot make ShopContext: no host in Shop registers it, and it has no parameterless constructor or design-time factory";
            Ui.WaitFor(() => Gaps(window).Contains(said, StringComparison.Ordinal) && window.Migrations.Busy is null, () => $"why the context cannot be made ({window.Status}; gaps: {Gaps(window)})", Slow);

            Ui.ClickButton(window.MigrationsView, "Add a Design-Time Factory for ShopContext");
            string factory = Path.Combine(folder, "ShopContextFactory.cs");
            Ui.WaitFor(() => File.Exists(factory), "the factory written");
            Assert.Contains("IDesignTimeDbContextFactory<ShopContext>", File.ReadAllText(factory), StringComparison.Ordinal);
            InForm(factory, "its .editorconfig asks for");
            string made = File.ReadAllText(factory);
            Assert.True(made.Contains("options.UseSqlite(connection)", StringComparison.Ordinal) && made.Contains("ConnectionString(\"Shop\")", StringComparison.Ordinal),
                $"The factory does not read ShopContext's own connection, Shop, from the configuration:\n{made}");
            Assert.True(!made.Contains("Reporting", StringComparison.Ordinal) && !made.Contains("Password", StringComparison.Ordinal) && !made.Contains("Data Source", StringComparison.Ordinal),
                $"The factory holds a connection string, Reporting's or another, where it should read Shop's from the configuration:\n{made}");
            Assert.True(window.Status?.Contains("reads the connection string Shop", StringComparison.Ordinal) == true, $"Adding the factory said \"{window.Status}\"");

            Tool(window, AppActions.MigrationsRefresh);
            Ui.WaitFor(() => window.Migrations.Listed && window.Migrations.Busy is null, () => $"the migrations listed through the factory ({window.Status}; gaps: {Gaps(window)})", Slow);
            Assert.DoesNotContain("cannot make", Gaps(window), StringComparison.Ordinal);

            UndoFromExplorer(window, Path.Combine(folder, "Shop.csproj"));
            Assert.False(File.Exists(factory), "Undo left the factory it added");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A shop whose ShopContext no host registers and which has no parameterless constructor, so dotnet ef cannot
    /// make it without a design-time factory.</summary>
    internal const string Unregistered = """
        using Microsoft.EntityFrameworkCore;

        using ShopContext context = new(new DbContextOptionsBuilder<ShopContext>().UseSqlite("Data Source=shop.db").Options);
        Console.WriteLine(context.Products.Count());

        public sealed class Product
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }

        public sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
        {
            public DbSet<Product> Products => Set<Product>();
        }

        """;

    /// <summary>The Environment chooser offers what the startup project's settings files and launch profiles name, the run
    /// configuration's first, said as such. Staging chosen is what every dotnet ef runs in, given in its environment alone:
    /// the factory added reads the connection appsettings.Staging.json alone names, and Add and Update make Staging's
    /// database through it. Kept with the folder, its migrations are listed from that database once opened again. A name
    /// typed is taken, one that names no environment put back.</summary>
    private void The_environment_chosen_beside_the_startup_project_is_the_one_dotnet_ef_runs_in_kept_with_the_folder_and_a_typed_one_taken()
    {
        string folder = fixture.UnregisteredEnv;
        TestFolders.Write(folder, "Properties/launchSettings.json", """
            {
              "profiles": {
                "Shop": {
                  "commandName": "Project",
                  "environmentVariables": {
                    "ASPNETCORE_ENVIRONMENT": "Development"
                  }
                }
              }
            }

            """);
        TestFolders.Write(folder, "appsettings.Development.json", "{\n  \"ConnectionStrings\": {\n    \"Audit\": \"Data Source=audit.db\"\n  }\n}\n");
        TestFolders.Write(folder, "appsettings.Staging.json", "{\n  \"ConnectionStrings\": {\n    \"ShopContext\": \"Data Source=staging.db\"\n  }\n}\n");
        string settings = TestFolders.Create("migrations-settings-");
        // The environment each dotnet ef command was given, and whether its command line named one.
        List<string> given = [];
        string under = Passenger.Core.PathNames.Canonical(folder);
        EventHandler<Passenger.Core.ChildStart> heard = (_, child) =>
        {
            if (child.Start is { } start && start.ArgumentList.Any(a => a.Contains(under, StringComparison.Ordinal))
                && start.ArgumentList.Any(a => a is "--startup-project" or "--startup-assembly"))
            {
                lock (given)
                {
                    string? Variable(string name) => start.Environment.TryGetValue(name, out string? value) ? value : null;
                    given.Add($"{Variable(Passenger.Core.AspNetCoreVariables.AspNetCoreEnvironment)}/{Variable(Passenger.Core.AspNetCoreVariables.DotnetEnvironment)}"
                        + (start.ArgumentList.Any(a => a is "--environment" or "-e") ? " on its command line" : string.Empty));
                }
            }
        };
        Passenger.Core.ChildProcesses.Started += heard;
        try
        {
            MainWindow window = Keeping(settings, folder);
            try
            {
                window.ShowToolWindow(ToolWindowIds.Migrations);
                Ui.WaitFor(() => Gaps(window).Contains("dotnet ef cannot make ShopContext", StringComparison.Ordinal) && window.Migrations.Busy is null,
                    () => $"why the context cannot be made ({window.Status}; gaps: {Gaps(window)})", Slow);
                ComboBox chooser = Environments(window);
                Ui.WaitFor(() => Offered(chooser) == "Development (the run configuration's), Staging", () => $"Development and Staging offered, where the chooser offers {Offered(chooser)}");
                Assert.Equal("Development", chooser.Text);
                Assert.True(Taken(given).All(g => g == "Development/Development"), $"Listing in the run configuration's environment gave dotnet ef {string.Join(", ", Taken(given))}");

                Open(chooser);
                ComboBoxItem first = Assert.IsType<ComboBoxItem>(chooser.ContainerFromIndex(0));
                string said = string.Join(" ", first.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                Assert.True(said == "Development the run configuration's", $"The default's row says \"{said}\", not that it is the run configuration's");
                Ui.Click(Assert.IsType<ComboBoxItem>(chooser.ContainerFromIndex(1)));
                Ui.WaitFor(() => window.Migrations.Environment?.Name == "Staging" && window.Migrations.Busy is null && Gaps(window).Contains("dotnet ef cannot make ShopContext", StringComparison.Ordinal),
                    () => $"Staging chosen and the context listed again in it ({window.Status}; gaps: {Gaps(window)})", Slow);
                Assert.Equal("Staging", chooser.Text);

                Ui.ClickButton(window.MigrationsView, "Add a Design-Time Factory for ShopContext");
                string factory = Path.Combine(folder, "ShopContextFactory.cs");
                Ui.WaitFor(() => File.Exists(factory), "the factory written");
                Assert.True(File.ReadAllText(factory).Contains("ConnectionString(\"ShopContext\")", StringComparison.Ordinal),
                    $"The factory does not read ShopContext, the connection appsettings.Staging.json alone names:\n{File.ReadAllText(factory)}");
                // Through the factory, which finds ShopContext's connection in Staging alone: in Development it throws.
                Add(window, "Initial");
                // Not Development: which database, and in which environment, is asked first.
                Tool(window, AppActions.UpdateDatabase);
                ConfirmDialog asked = Asked<ConfirmDialog>(window, "the question before Staging's database is changed", Slow);
                Assert.True(Words(asked).Contains(window.Migrations.Opened!.Named.Shown, StringComparison.Ordinal) && Words(asked).Contains("Staging", StringComparison.Ordinal)
                    && window.Migrations.Opened.Database == "staging.db", $"The question before Staging's database is changed says: {Words(asked)}");
                Ui.ClickButton(asked, ActionTitles.UpdateDatabase.Shown);
                Ui.WaitFor(() => Rows(window) is [("Initial", true)], () => $"Initial applied to Staging's database ({window.Status}; gaps: {Gaps(window)})", Slow);
                Assert.True(File.Exists(Path.Combine(folder, "staging.db")), "Update Database made no staging.db, the database appsettings.Staging.json names");
                Assert.True(Taken(given).All(g => g == "Staging/Staging"), $"dotnet ef was given {string.Join(", ", Taken(given))} with Staging chosen");
            }
            finally
            {
                window.Close();
            }

            MainWindow again = Keeping(settings, folder);
            try
            {
                Assert.Equal("Staging", again.Migrations.Environment?.Name);
                again.ShowToolWindow(ToolWindowIds.Migrations);
                Ui.WaitFor(() => again.Migrations.Listed && again.Migrations.Busy is null, () => $"the migrations listed in the folder opened again ({again.Status}; gaps: {Gaps(again)})", Slow);
                Assert.Equal([("Initial", (bool?)true)], Rows(again));
                ComboBox chooser = Environments(again);
                Assert.Equal("Staging", chooser.Text);
                Assert.True(Taken(given).All(g => g == "Staging/Staging"), $"dotnet ef was given {string.Join(", ", Taken(given))} in the folder opened again");

                Type(again, chooser, "Staging Two");
                Ui.WaitFor(() => again.Status?.Contains("\"Staging Two\" names no environment", StringComparison.Ordinal) == true, () => $"the name typed refused ({again.Status})");
                Assert.Equal(("Staging", "Staging"), (again.Migrations.Environment?.Name, chooser.Text));
                Type(again, chooser, "QA");
                Ui.WaitFor(() => again.Migrations.Environment?.Name == "QA" && again.Migrations.Busy is null, () => $"QA taken and listed in ({again.Status}; gaps: {Gaps(again)})", Slow);
                Assert.True(Taken(given) is { Count: > 0 } ran && ran.All(g => g == "QA/QA"), $"dotnet ef was given {string.Join(", ", Taken(given))} with QA typed");
                Assert.True(again.Migrations.EnvironmentUnknown && again.MigrationsView.GapsShown.Contains(MigrationsWords.EnvironmentUnknown(project: "Shop", environment: "QA").English),
                    $"An environment no settings file or launch profile names is not marked: {Gaps(again)}");
                Ui.Press(again, "TAB");
                Ui.WaitFor(() => Offered(chooser) == "Development (the run configuration's), Staging, QA", () => $"QA offered once typed, where the chooser offers {Offered(chooser)}");
                // The keys choose from the open list: Escape puts back what it held, Enter takes the choice.
                Open(chooser);
                Ui.Press(again, "UP");
                Assert.Equal("Staging", chooser.Text);
                Ui.Press(again, "ESCAPE");
                Assert.Equal((false, "QA", "QA"), (chooser.IsDropDownOpen, chooser.Text, again.Migrations.Environment?.Name));
                Open(chooser);
                Ui.Press(again, "UP");
                Ui.Press(again, "ENTER");
                Ui.WaitFor(() => !chooser.IsDropDownOpen && again.Migrations.Environment?.Name == "Staging", () => $"Staging chosen by the keys, where {again.Migrations.Environment?.Name} is");
                // A name typed with the list open is taken by Enter too.
                Open(chooser);
                chooser.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible).SelectAll();
                again.KeyTextInput("QA");
                Ui.Press(again, "ENTER");
                Ui.WaitFor(() => !chooser.IsDropDownOpen && again.Migrations.Environment?.Name == "QA", () => $"QA typed over the open list, where {again.Migrations.Environment?.Name} is");
            }
            finally
            {
                again.Close();
            }
        }
        finally
        {
            Passenger.Core.ChildProcesses.Started -= heard;
            TestFolders.Delete(settings);
        }
    }

    /// <summary>The environments a chooser offers, as its rows say them.</summary>
    private static string Offered(ComboBox chooser) =>
        string.Join(", ", chooser.Items.OfType<EfEnvironment>().Select(e => e.Note is { } note ? $"{e.Name} ({note})" : e.Name));

    private static ComboBox Environments(MainWindow window)
    {
        Ui.Settle();
        return window.MigrationsView.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "MigrationsEnvironment");
    }

    /// <summary>The environments dotnet ef was given since last asked, each as ASPNETCORE_ENVIRONMENT/DOTNET_ENVIRONMENT.</summary>
    private static List<string> Taken(List<string> given)
    {
        lock (given)
        {
            List<string> taken = [.. given];
            given.Clear();
            return taken;
        }
    }

    /// <summary>An editable drop-down's list opened by a click on its glyph, beside its field, as a person opens it.</summary>
    private static void Open(ComboBox chooser)
    {
        Ui.Click(chooser, new Avalonia.Point(chooser.Bounds.Width - 12, chooser.Bounds.Height / 2));
        Ui.WaitFor(() => chooser.IsDropDownOpen, "the environments' list to open");
    }

    /// <summary>A name typed into an editable drop-down's field, over what it held, and Enter.</summary>
    private static void Type(MainWindow window, ComboBox chooser, string name)
    {
        TextBox field = chooser.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        Ui.Click(field);
        field.SelectAll();
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
    }

    /// <summary>A window that keeps its state in a folder of its own, on the folder given.</summary>
    private static MainWindow Keeping(string settings, string folder)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private static void The_NuGet_windows_update_of_EF_Core_past_its_provider_warns_and_updates_the_set_with_the_provider_together(MainWindow window, string folder)
    {
        Ui.WaitFor(() => window.Projects is [{ IsEvaluated: true }], "the shop's project read");
        window.ShowToolWindow(ToolWindowIds.NuGet);
        Passenger.App.ToolWindows.NuGetView nuget = window.NuGet;
        nuget.Query = "Microsoft.EntityFrameworkCore.Sqlite";
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == "Microsoft.EntityFrameworkCore.Sqlite", "the SQLite provider found and chosen");
        nuget.ChosenVersion = ShopApp.Version;
        Task<bool> update = nuget.InstallAsync(window.Projects[0]);

        ChoiceDialog asked = Asked<ChoiceDialog>(window, "the update's warning");
        string words = string.Join(' ', asked.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains($"{ShopApp.Provider} 1.0.0 supports EF Core {ShopApp.Older}; Microsoft.EntityFrameworkCore.Sqlite {ShopApp.Version} leaves it behind", words, StringComparison.Ordinal);
        Ui.ClickButton(asked, $"Update the Set to {ShopApp.Version}");
        Ui.Landed(() => update.IsCompleted && !nuget.IsBusy, "the set's update");
        string project = File.ReadAllText(Path.Combine(folder, "Shop.csproj"));
        Assert.Contains($"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Version}\"", project, StringComparison.Ordinal);
        Assert.Contains($"Microsoft.EntityFrameworkCore.Design\" Version=\"{ShopApp.Version}\"", project, StringComparison.Ordinal);
        Assert.Contains($"{ShopApp.Provider}\" Version=\"2.0.0\"", project, StringComparison.Ordinal);
    }

    /// <summary>Under central package management, Update the Set moves the central versions of EF Core's packages another
    /// project references (Reports' relational package) with the shop's, never leaving the folder's set half at the new
    /// version.</summary>
    private static void Under_central_package_management_updating_the_set_moves_the_set_other_projects_reference_too(MainWindow window, string folder)
    {
        Ui.WaitFor(() => window.Projects is [{ IsEvaluated: true }, { IsEvaluated: true }], "the shop's and the reports' projects read");
        window.ShowToolWindow(ToolWindowIds.NuGet);
        Passenger.App.ToolWindows.NuGetView nuget = window.NuGet;
        nuget.Query = "Microsoft.EntityFrameworkCore.Sqlite";
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == "Microsoft.EntityFrameworkCore.Sqlite", "the SQLite provider found and chosen");
        nuget.ChosenVersion = ShopApp.Version;
        Task<bool> update = nuget.InstallAsync(window.Projects.Single(p => p.Name == "Shop"));
        Ui.ClickButton(Asked<ChoiceDialog>(window, "the update's warning"), $"Update the Set to {ShopApp.Version}");
        Ui.Landed(() => update.IsCompleted && !nuget.IsBusy, "the set's update");
        string[] versions = [.. System.Xml.Linq.XDocument.Load(Path.Combine(folder, "Directory.Packages.props")).Descendants("PackageVersion")
            .Select(v => $"{(string?)v.Attribute("Include")} {(string?)v.Attribute("Version")}")];
        string[] expected = [$"Microsoft.EntityFrameworkCore.Sqlite {ShopApp.Version}", $"Microsoft.EntityFrameworkCore.Design {ShopApp.Version}",
            $"Microsoft.EntityFrameworkCore.Relational {ShopApp.Version}", $"{ShopApp.Provider} 2.0.0"];
        Assert.True(versions.SequenceEqual(expected), $"Update the Set left the central versions [{string.Join(", ", versions)}]: {nuget.Log}");
    }

    /// <summary>The NuGet window's Update of one of EF Core's packages moves the project's others with it, the status naming
    /// them, and Undo takes them back together; an Install of one the project lacks adds that one alone.</summary>
    private static void Updating_one_of_EF_Cores_packages_moves_the_projects_others_with_it_as_one_undo_step_and_an_install_adds_one_alone(MainWindow window, string folder)
    {
        string project = Path.Combine(folder, "Shop.csproj");
        Ui.WaitFor(() => window.Projects is [{ IsEvaluated: true }], "the shop's project read");
        Passenger.App.ToolWindows.NuGetView nuget = Chosen(window, Sqlite, ShopApp.Version);
        Ui.Click(Offered(nuget, "Update"), settle: false);
        Ui.WaitFor(() => !nuget.IsBusy && Has(project, Sqlite, ShopApp.Version) && Has(project, Design, ShopApp.Version),
            () => $"the update of {Sqlite} to {ShopApp.Version} with {Design} ({window.Status}):\n{File.ReadAllText(project)}\n{nuget.Log}", Slow);
        string said = $"Update {Sqlite} to {ShopApp.Version} in Shop: {Design} {ShopApp.Version} moved with it";
        Assert.True(window.Status == said, $"The update moving the Design package with it said \"{window.Status}\", not \"{said}\"");

        UndoFromExplorer(window, project);
        Assert.True(Has(project, Sqlite, ShopApp.Older) && Has(project, Design, ShopApp.Older),
            $"One Undo left EF Core's set at two versions, which does not build together:\n{File.ReadAllText(project)}");

        nuget = Chosen(window, Relational, ShopApp.Version);
        Ui.Click(Offered(nuget, "Install"), settle: false);
        Ui.WaitFor(() => !nuget.IsBusy && Has(project, Relational, ShopApp.Version), () => $"{Relational} installed ({window.Status}):\n{File.ReadAllText(project)}\n{nuget.Log}", Slow);
        Assert.True(Has(project, Sqlite, ShopApp.Older) && Has(project, Design, ShopApp.Older),
            $"Installing {Relational}, which the project lacked, moved the project's other EF Core packages:\n{File.ReadAllText(project)}");
    }

    private const string Sqlite = "Microsoft.EntityFrameworkCore.Sqlite";

    private const string Design = "Microsoft.EntityFrameworkCore.Design";

    private const string Relational = "Microsoft.EntityFrameworkCore.Relational";

    /// <summary>The NuGet window shown, a package found and chosen, and a version picked in its picker as a person picks it.</summary>
    private static Passenger.App.ToolWindows.NuGetView Chosen(MainWindow window, string id, string version)
    {
        window.ShowToolWindow(ToolWindowIds.NuGet);
        Passenger.App.ToolWindows.NuGetView nuget = window.NuGet;
        nuget.Query = id;
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == id && nuget.Versions.Contains(version),
            $"{id} found and chosen, {version} among its versions [{string.Join(", ", nuget.Versions)}] ({nuget.Status})");
        NuGetTests.Choose(nuget, version);
        return nuget;
    }

    /// <summary>The button the NuGet window offers on the shop's line for the version chosen.</summary>
    private static Button Offered(Passenger.App.ToolWindows.NuGetView nuget, string label) => NuGetTests.Action(nuget, "Shop", label)
        ?? throw new Xunit.Sdk.XunitException($"The NuGet window offers no {label} on Shop's line for {nuget.ChosenVersion}");

    /// <summary>Whether the project file references a package at a version.</summary>
    private static bool Has(string project, string id, string version) =>
        File.ReadAllText(project).Contains($"Include=\"{id}\" Version=\"{version}\"", StringComparison.Ordinal);

    /// <summary>Undo from the Solution view, a row chosen there, its question answered yes: the last command taken back;
    /// <paramref name="opened"/> says where the files open in editors were opened from.</summary>
    internal static void UndoFromExplorer(MainWindow window, string path, Func<string>? opened = null)
    {
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith(Path.GetFileNameWithoutExtension(path), StringComparison.Ordinal)));
        string? next = window.EditorArea.Commands.ToUndo(null)?.Name.English;
        string open = string.Join(", ", window.EditorArea.Documents.Select(d => Path.GetFileName(d.Path)));
        string? active = window.EditorArea.Active?.Path is { } shown ? Path.GetFileName(shown) : null;
        string? focused = window.FocusManager?.GetFocusedElement()?.GetType().Name;
        Ui.Run(window, Passenger.Editor.EditorActions.Undo);
        Assert.True(asked.Count == 1, $"Undo asked {asked.Count} questions: {string.Join(" | ", asked)} (the command to undo was {next ?? "none"}; "
            + $"open: {open}; active: {active ?? "none"}; the keys with: {focused ?? "nothing"}; the status bar said {window.Status}){(opened is null ? "" : $"\n{opened()}")}");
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

    /// <summary>Add Migration… from the window's button, its question waited for.</summary>
    private static AddMigrationDialog Open(MainWindow window)
    {
        Tool(window, AppActions.AddMigration);
        return Asked<AddMigrationDialog>(window, "Add Migration's question");
    }

    /// <summary>The C# files in a folder under a project's, by name, in order.</summary>
    private static string[] Files(string project, string folder) =>
        Directory.Exists(Path.Combine(project, folder)) ? [.. Directory.GetFiles(Path.Combine(project, folder), "*.cs").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)] : [];

    private static string Gaps(MainWindow window) => string.Join(" | ", window.MigrationsView.GapsShown);

    /// <summary>Checks a file holds a UTF-8 BOM and only CRLF breaks, as <paramref name="why"/>.</summary>
    private static void InForm(string path, string why)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string text = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.True(bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]), $"{Path.GetFileName(path)} has no UTF-8 BOM, which {why}:\n{text}");
        Assert.True(text.Contains("\r\n", StringComparison.Ordinal) && text.Replace("\r\n", "", StringComparison.Ordinal).IndexOf('\n', StringComparison.Ordinal) < 0,
            $"{Path.GetFileName(path)} has '\\n' breaks where {why} CRLF:\n{text}");
    }

    private static IReadOnlyList<(string Name, bool? Applied)> Rows(MainWindow window) => [.. window.Migrations.Migrations.Select(m => (m.Name, m.Applied))];

    /// <summary>Add Migration… from the window's button, its name typed into its question, waited for until it is listed.</summary>
    private static void Add(MainWindow window, string name)
    {
        Tool(window, AppActions.AddMigration);
        Name(window, name);
        Ui.WaitFor(() => window.Migrations.Busy is null && window.Migrations.Migrations.Any(m => m.Name == name), () => $"{name} added and listed ({window.Status})", Slow);
    }

    private static void Name(MainWindow window, string name)
    {
        AddMigrationDialog dialog = Asked<AddMigrationDialog>(window, "Add Migration's question");
        dialog.KeyTextInput(name);
        Ui.ClickButton(dialog, "Add");
    }

    /// <summary>A click on one of the Migrations window's tool buttons, by the action it runs, the window shown first: never
    /// its empty state's link, named by the action it offers too.</summary>
    private static void Tool(MainWindow window, string action)
    {
        window.ShowToolWindow(ToolWindowIds.Migrations);
        Ui.Settle();
        Button button = window.MigrationsView.GetVisualDescendants().OfType<Button>().Single(b => b.Name == action && !b.Classes.Contains(StyleClasses.Link));
        Ui.Click(button, settle: false);
    }

    private static T Asked<T>(MainWindow window, string what, TimeSpan? limit = null)
        where T : Window
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<T>().Any(d => d.IsVisible), () => $"{what} ({Held(window)})", limit);
        return DialogButtonsTests.Check(window.OwnedWindows.OfType<T>().Single(d => d.IsVisible));
    }
}

/// <summary>The dotnet ef commands the IDE starts on a folder's projects, by their verbs ("migrations list"), and its
/// builds there, each a process a person waits on: what each step of a test ran held to what that step needs.</summary>
internal sealed class EfRuns : IDisposable
{
    private static readonly string[] Verbs = ["migrations", "dbcontext", "database"];
    private readonly List<string> started = [];
    private readonly EventHandler<Passenger.Core.ChildStart> heard;

    public EfRuns(string folder)
    {
        string under = Passenger.Core.PathNames.Canonical(folder);
        heard = (_, child) =>
        {
            if (child.Start is not { } start || !start.ArgumentList.Any(a => a.Contains(under, StringComparison.Ordinal)))
            {
                return;
            }
            List<string> words = [.. start.ArgumentList];
            int verb = words.FindIndex(w => Verbs.Contains(w));
            // The SQL beside the list, which nobody waits on: a command asked for meanwhile stops it.
            if (words.Contains(MigrationsController.ScriptVerb[^1]))
            {
                return;
            }
            string? ran = words is ["build", ..] ? "build"
                : verb >= 0 && verb + 1 < words.Count && words.Any(w => w is "--startup-project" or "--startup-assembly") ? $"{words[verb]} {words[verb + 1]}" : null;
            if (ran is not null)
            {
                lock (started)
                {
                    started.Add(ran);
                }
            }
        };
        Passenger.Core.ChildProcesses.Started += heard;
    }

    /// <summary>Holds what ran since the last step to the dotnet ef commands given, in any order; builds are told, not held.</summary>
    public void Ran(string step, params string[] needed)
    {
        string[] ran;
        lock (started)
        {
            ran = [.. started];
            started.Clear();
        }
        string[] ef = [.. ran.Where(r => r != "build").Order(StringComparer.Ordinal)];
        Assert.True(ef.SequenceEqual(needed.Order(StringComparer.Ordinal)),
            $"{step} ran dotnet ef {ef.Length} times ({string.Join(", ", ef)}) where it needs {string.Join(", ", needed)}: "
            + $"a person waits on each. Everything it started, in order: {string.Join(", ", ran)}");
    }

    /// <summary>Whether this dotnet ef command was started since the last step, which it then ends.</summary>
    public bool Took(string verb)
    {
        lock (started)
        {
            bool ran = started.Contains(verb);
            if (ran)
            {
                started.Clear();
            }
            return ran;
        }
    }

    public void Dispose() => Passenger.Core.ChildProcesses.Started -= heard;
}

/// <summary>A console app with a SQLite context, as a test of migrations writes it: EF Core's SQLite provider at the
/// version the tests pin, the Design package or not, the local tool at a version or none, restored from the run's local
/// feed, which holds the tool and the Design package copied from the package cache.</summary>
internal static class ShopApp
{
    public static string Version { get; } = AvaloniaApp.Metadata("EfCoreVersion");

    public static string Older { get; } = AvaloniaApp.Metadata("EfCoreOlderVersion");

    /// <summary>The stand-in provider's id: a provider of EF Core of another maker, as the feed's metadata describes it.
    /// Named for the EF Core versions its ranges name, since the package cache keeps it by id and version: one made for
    /// the versions pinned before a move would be taken for it, its ranges naming those.</summary>
    public static string Provider { get; } = $"Passenger.EntityFrameworkCore.StandIn.Ef{Older.Replace('.', '_')}.Ef{Version.Replace('.', '_')}";

    /// <summary>The app in a folder of its own: the Design package and the relational one or not, the local tool at a version or
    /// none, the stand-in provider at a version (in a feed of the test's own, with the <paramref name="fed"/> packages of the cache,
    /// each version with the range of EF Core it supports, the <paramref name="unrestorable"/> one needing a package no feed holds,
    /// the feed asking 72 hours of age, <paramref name="young"/> alone younger), and the test's Program.cs; restored from the UI thread,
    /// its loop running. <paramref name="central"/> keeps the versions in a Directory.Packages.props, with a Reports library beside.</summary>
    public static string Make(bool design, string? tool, string? provider = null, IReadOnlyList<(string Version, string Range)>? providers = null, string? program = null,
        string? ef = null, string? unrestorable = null, bool central = false, bool relational = false, IReadOnlyList<(string Id, string Version)>? fed = null,
        string? young = null)
    {
        string folder = Write(design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);
        Restore.Run(Path.Combine(folder, "Shop.csproj"));
        return folder;
    }

    /// <inheritdoc cref="Make"/>
    public static async Task<string> MakeAsync(bool design, string? tool, string? provider = null, IReadOnlyList<(string Version, string Range)>? providers = null,
        string? ef = null, bool relational = false)
    {
        string folder = Write(design, tool, provider, providers, null, ef, null, false, relational, null);
        await Restore.RunAsync(Path.Combine(folder, "Shop.csproj"));
        return folder;
    }

    private static string Write(bool design, string? tool, string? provider, IReadOnlyList<(string Version, string Range)>? providers, string? program, string? ef,
        string? unrestorable, bool central, bool relational, IReadOnlyList<(string Id, string Version)>? fed, string? young = null) =>
        WriteInto(TestFolders.Create("shop"), TestFolders.Create("standins"), design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);

    internal static (string Folder, string Target, string StandIns) WriteUnowned(bool design, string? tool, string? provider = null,
        IReadOnlyList<(string Version, string Range)>? providers = null, string? program = null, string? ef = null, string? unrestorable = null, bool central = false,
        bool relational = false, IReadOnlyList<(string Id, string Version)>? fed = null, string? young = null)
    {
        string folder = TestFolders.Unowned("shop");
        string standIns = TestFolders.Unowned("standins");
        WriteInto(folder, standIns, design, tool, provider, providers, program, ef, unrestorable, central, relational, fed, young);
        return (folder, Path.Combine(folder, "Shop.csproj"), standIns);
    }

    private static string WriteInto(string folder, string standIns, bool design, string? tool, string? provider, IReadOnlyList<(string Version, string Range)>? providers,
        string? program, string? ef, string? unrestorable, bool central, bool relational, IReadOnlyList<(string Id, string Version)>? fed, string? young = null)
    {
        ef ??= Version;
        string feed = ShopFeed();
        foreach ((string version, string range) in providers ?? [])
        {
            StandIn(standIns, version, range, version == unrestorable);
            if (young is not null && version != young)
            {
                File.SetLastWriteTimeUtc(Path.Combine(standIns, $"{Provider}.{version}.nupkg"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            }
        }
        CopyInto(standIns, [.. fed ?? []]);
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="feed" value="{System.Security.SecurityElement.Escape(feed)}" />
                <add key="standins" value="{System.Security.SecurityElement.Escape(standIns)}"{(young is null ? string.Empty : " minPublishAgeHours=\"72\"")} />
              </packageSources>
            </configuration>
            """);
        string Versioned(string version) => central ? string.Empty : $" Version=\"{version}\"";
        string packages = $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\"{Versioned(ef)} />\n"
            + (design ? $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Design\"{Versioned(ef)} PrivateAssets=\"all\" />\n" : string.Empty)
            + (relational ? $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\"{Versioned(ef)} />\n" : string.Empty)
            + (provider is null ? string.Empty : $"    <PackageReference Include=\"{Provider}\"{Versioned(provider)} />\n");
        if (central)
        {
            TestFolders.Write(folder, "Directory.Packages.props", "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n"
                + $"  <ItemGroup>\n    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ef}\" />\n"
                + $"    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{ef}\" />\n"
                + $"    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Relational\" Version=\"{ef}\" />\n"
                + (provider is null ? string.Empty : $"    <PackageVersion Include=\"{Provider}\" Version=\"{provider}\" />\n") + "  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, "Reports/Reports.csproj", TestProjects.Library().With("  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\" />\n  </ItemGroup>\n"));
        }
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
            .With($"  <ItemGroup>\n{packages}  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", program ?? """
            using Microsoft.EntityFrameworkCore;

            using ShopContext context = new();
            Console.WriteLine(context.Products.Count());

            public sealed class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }

            public sealed class ShopContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite("Data Source=shop.db");
            }

            """);
        if (tool is not null)
        {
            TestFolders.Write(folder, "dotnet-tools.json", $$"""
                {
                  "version": 1,
                  "isRoot": true,
                  "tools": {
                    "dotnet-ef": {
                      "version": "{{tool}}",
                      "commands": [ "dotnet-ef" ],
                      "rollForward": false
                    }
                  }
                }

                """);
        }
        return folder;
    }

    public static string Ef11 { get; } = AvaloniaApp.Metadata("EfCore11Version");

    internal static (string Folder, string Target) WriteEf11Unowned() => WriteEf11Into(TestFolders.Unowned("shop11"));

    private static (string Folder, string Target) WriteEf11Into(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Ef11}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        string App(string packages) =>
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <ProjectReference Include=\"../Data/Data.csproj\" />\n{packages}  </ItemGroup>\n</Project>\n";
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Data/Data.csproj\" />\n  <Project Path=\"Web/Web.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Data/Data.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n    <Nullable>enable</Nullable>\n"
            + $"  </PropertyGroup>\n  <ItemGroup>\n{Ef("Sqlite")}  </ItemGroup>\n</Project>\n");
        // A file of the database's name that is no database: the tool finds it there and cannot read it.
        string database = Path.Combine(folder, "sales.db");
        TestFolders.Write(folder, "sales.db", "not a database\n");
        TestFolders.Write(folder, "Data/Contexts.cs", $$"""
            using Microsoft.EntityFrameworkCore;

            namespace Data;

            public sealed class Product
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
            }

            public sealed class ShopContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{database}}");
            }

            public sealed class SalesContext : DbContext
            {
                public DbSet<Product> Sold => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{database}}");
            }

            """);
        TestFolders.Write(folder, "Api/Api.csproj", App(string.Empty));
        TestFolders.Write(folder, "Api/Program.cs", "System.Console.WriteLine(\"Api\");\n");
        TestFolders.Write(folder, "Web/Web.csproj", App(Ef("Design", design: true)));
        TestFolders.Write(folder, "Web/Program.cs", "System.Console.WriteLine(\"Web\");\n");
        TestFolders.Write(folder, ".config/dotnet-ef.json", "{\n  \"project\": \"Data\",\n  \"startupProject\": \"Web/Web.csproj\",\n  \"context\": \"SalesContext\"\n}\n");
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Ef11}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches Data by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Shop.slnx")));
    }

    internal static (string Folder, string Target) WriteLayeredUnowned() => WriteLayeredInto(TestFolders.Unowned("layered"));

    private static (string Folder, string Target) WriteLayeredInto(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Version}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        string Referencing(params string[] projects) => string.Concat(projects.Select(p => $"    <ProjectReference Include=\"../{p}/{p}.csproj\" />\n"));
        string[] names = ["MyApp.Api", "MyApp.Data", "MyApp.Domain", "MyApp.Services"];
        TestFolders.Write(folder, "MyApp.slnx", $"<Solution>\n{string.Concat(names.Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
        TestFolders.Write(folder, "MyApp.Api/MyApp.Api.csproj", TestProjects.Web().With($"  <ItemGroup>\n{Referencing("MyApp.Data", "MyApp.Services")}{Ef("Design", design: true)}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Api/Program.cs", "Microsoft.AspNetCore.Builder.WebApplication.Create(args).Run();\n");
        TestFolders.Write(folder, "MyApp.Data/MyApp.Data.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Referencing("MyApp.Domain")}{Ef("Sqlite")}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Data/AppDbContext.cs", """
            using Microsoft.EntityFrameworkCore;
            using MyApp.Domain;

            namespace MyApp.Data;

            public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
            {
                public DbSet<Product> Products => Set<Product>();
            }

            """);
        TestFolders.Write(folder, "MyApp.Domain/MyApp.Domain.csproj", TestProjects.Library());
        TestFolders.Write(folder, "MyApp.Domain/Product.cs", "namespace MyApp.Domain;\n\npublic sealed class Product\n{\n    public int Id { get; set; }\n}\n");
        TestFolders.Write(folder, "MyApp.Services/MyApp.Services.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Referencing("MyApp.Data")}  </ItemGroup>\n"));
        TestFolders.Write(folder, "MyApp.Services/Catalog.cs", "namespace MyApp.Services;\n\npublic sealed class Catalog(MyApp.Data.AppDbContext context)\n{\n}\n");
        // By its real path: NuGet reaches the libraries by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "MyApp.slnx")));
    }

    internal static (string Folder, string Target) WriteSetsUnowned() => WriteSetsInto(TestFolders.Unowned("sets"));

    /// <summary>A context whose migrations for SQLite and for PostgreSQL are in a project each, the app choosing SQLite, which
    /// has one migration more; PostgreSQL's project first in the solution.</summary>
    internal static (string Folder, string Target) WriteProvidersUnowned()
    {
        string folder = TestFolders.Unowned("depot");
        UseShopFeed(folder);
        string npgsql = AvaloniaApp.Metadata("NpgsqlEfVersion");
        string sqlite = $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{Version}\" />\n";
        string postgres = $"    <PackageReference Include=\"Npgsql.EntityFrameworkCore.PostgreSQL\" Version=\"{npgsql}\" />\n";
        string[] names = ["Depot.Data", "Depot.PostgreSql", "Depot.Sqlite", "Depot"];
        TestFolders.Write(folder, "Depot.slnx", $"<Solution>\n{string.Concat(names.Select(n => $"  <Project Path=\"{n}/{n}.csproj\" />\n"))}</Solution>\n");
        TestFolders.Write(folder, "Depot.Data/Depot.Data.csproj",
            TestProjects.Library().With($"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Relational\" Version=\"{Version}\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Depot.Data/StockContext.cs", """
            using Microsoft.EntityFrameworkCore;

            namespace Depot.Data;

            public sealed class Item
            {
                public int Id { get; set; }
            }

            public sealed class StockContext(DbContextOptions<StockContext> options) : DbContext(options)
            {
                public DbSet<Item> Items => Set<Item>();
            }

            """);
        foreach ((string set, string package) in new[] { ("PostgreSql", postgres), ("Sqlite", sqlite) })
        {
            TestFolders.Write(folder, $"Depot.{set}/Depot.{set}.csproj",
                TestProjects.Library().With($"  <ItemGroup>\n    <ProjectReference Include=\"../Depot.Data/Depot.Data.csproj\" />\n{package}  </ItemGroup>\n"));
            TestFolders.Write(folder, $"Depot.{set}/Migrations.cs", Migrated(set, set == "Sqlite" ? ["20260102000000_InitialCreate", "20260103000000_AddItemShelf"] : ["20260101000000_InitialCreate"]));
        }
        TestFolders.Write(folder, "Depot/Depot.csproj", TestProjects.Web().With("  <ItemGroup>\n" + string.Concat(names.SkipLast(1).Select(n => $"    <ProjectReference Include=\"../{n}/{n}.csproj\" />\n"))
            + $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Design\" Version=\"{Version}\" PrivateAssets=\"all\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Depot/Program.cs", """
            using Depot.Data;
            using Microsoft.AspNetCore.Builder;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddDbContext<StockContext>(options =>
            {
                if (builder.Configuration["Provider"] == "PostgreSql")
                {
                    options.UseNpgsql("Host=127.0.0.1;Port=1;Database=depot", o => o.MigrationsAssembly("Depot.PostgreSql"));
                }
                else
                {
                    options.UseSqlite("Data Source=depot.db", o => o.MigrationsAssembly("Depot.Sqlite"));
                }
            });
            builder.Build().Run();

            """);
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Version}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches the libraries by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Depot.slnx")));
    }

    /// <summary>Migrations of StockContext by their ids, which change nothing, and its snapshot.</summary>
    private static string Migrated(string set, string[] ids) => $$"""
        using Depot.Data;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Infrastructure;
        using Microsoft.EntityFrameworkCore.Migrations;

        namespace Depot.{{set}};

        {{string.Join("\n\n", ids.Select(id => $"[DbContext(typeof(StockContext))]\n[Migration(\"{id}\")]\npublic sealed class {EfMigrationSet.NameOf(id)} : Migration\n{{\n    protected override void Up(MigrationBuilder migrationBuilder)\n    {{\n    }}\n}}"))}}

        [DbContext(typeof(StockContext))]
        public sealed class StockContextModelSnapshot : ModelSnapshot
        {
            protected override void BuildModel(ModelBuilder modelBuilder)
            {
            }
        }

        """;

    private static (string Folder, string Target) WriteSetsInto(string folder)
    {
        UseShopFeed(folder);
        string Ef(string package, bool design = false) =>
            $"    <PackageReference Include=\"Microsoft.EntityFrameworkCore.{package}\" Version=\"{Version}\"{(design ? " PrivateAssets=\"all\"" : string.Empty)} />\n";
        TestFolders.Write(folder, "Sets.slnx", "<Solution>\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Data/Data.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Data/Data.csproj", TestProjects.Library().With($"  <ItemGroup>\n{Ef("Sqlite")}  </ItemGroup>\n"));
        string Database(string name) => Path.Combine(Passenger.Core.PathNames.Canonical(folder), name);
        TestFolders.Write(folder, "Data/Contexts.cs", $$"""
            using Microsoft.EntityFrameworkCore;

            namespace Data;

            public sealed class Product
            {
                public int Id { get; set; }
            }

            public sealed class PostgresContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{Database("postgres.db")}}");
            }

            public sealed class SqlServerContext : DbContext
            {
                public DbSet<Product> Products => Set<Product>();

                protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseSqlite(@"Data Source={{Database("sqlserver.db")}}");
            }

            """);
        TestFolders.Write(folder, "Api/Api.csproj", TestProjects.Console().With($"  <ItemGroup>\n    <ProjectReference Include=\"../Data/Data.csproj\" />\n{Ef("Design", design: true)}  </ItemGroup>\n"));
        TestFolders.Write(folder, "Api/Program.cs", "System.Console.WriteLine(\"Api\");\n");
        TestFolders.Write(folder, "dotnet-tools.json", $$"""
            {
              "version": 1,
              "isRoot": true,
              "tools": {
                "dotnet-ef": {
                  "version": "{{Version}}",
                  "commands": [ "dotnet-ef" ],
                  "rollForward": false
                }
              }
            }

            """);
        // By its real path: NuGet reaches Data by that too, and two spellings of one project restored at once collide.
        return (folder, Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Sets.slnx")));
    }

    /// <summary>The model changed: a product has a price, which no migration covers yet.</summary>
    public static void AddPrice(string folder)
    {
        string program = Path.Combine(folder, "Program.cs");
        File.WriteAllText(program, File.ReadAllText(program).Replace("    public string Name { get; set; } = \"\";\n", "    public string Name { get; set; } = \"\";\n    public decimal Price { get; set; }\n", StringComparison.Ordinal));
    }

    /// <summary>A stand-in provider's package in a feed: a nuspec alone, depending on EF Core's relational layer within the
    /// range given, as a provider that trails EF Core's releases does; <paramref name="unrestorable"/>, on a package no
    /// feed holds too, so no restore takes it.</summary>
    private static void StandIn(string feed, string version, string range, bool unrestorable)
    {
        string missing = unrestorable ? "\n                    <dependency id=\"Passenger.Missing\" version=\"1.0.0\" />" : string.Empty;
        using System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.Open(Path.Combine(feed, $"{Provider}.{version}.nupkg"), System.IO.Compression.ZipArchiveMode.Create);
        using StreamWriter nuspec = new(package.CreateEntry($"{Provider}.nuspec").Open());
        nuspec.Write($"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
              <metadata>
                <id>{Provider}</id>
                <version>{version}</version>
                <authors>Passenger's tests</authors>
                <description>A stand-in provider of EF Core that supports {range}</description>
                <dependencies>
                  <group targetFramework="{TestProjects.Framework}">
                    <dependency id="Microsoft.EntityFrameworkCore.Relational" version="{range}" />{missing}
                  </group>
                </dependencies>
              </metadata>
            </package>
            """);
    }

    private static readonly (string Id, string Version)[] FeedPackages =
    [
        ("dotnet-ef", Version), ("dotnet-ef", Older), ("microsoft.entityframeworkcore.design", Version), ("microsoft.entityframeworkcore.design", Older),
        ("microsoft.entityframeworkcore", Version), ("microsoft.entityframeworkcore", Older),
        ("microsoft.entityframeworkcore.relational", Version), ("microsoft.entityframeworkcore.relational", Older),
        ("microsoft.entityframeworkcore.sqlite", Version), ("microsoft.entityframeworkcore.sqlite", Older),
    ];

    private static readonly (string Id, string Version)[] AllFeedPackages = [.. FeedPackages, ("dotnet-ef", Ef11)];

    private static readonly Lazy<string> SharedFeedFolder = new(PrepareShopFeed, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The tool, the Design package, EF Core, its relational layer and SQLite's provider at both versions, copied from
    /// the package cache into the run's local feed, whose metadata the window reads for the versions that fit, and whose
    /// versions say which of EF Core's packages move with another.</summary>
    internal static void Feed() => CopyInto(AvaloniaApp.Feed, FeedPackages);

    /// <summary>Ensures every EF Core package and dotnet-ef tool (including EF 11) is in the shared shop feed before
    /// parallel restores begin.</summary>
    internal static void EnsureFeeds() => _ = ShopFeed();

    private static string ShopFeed() => SharedFeedFolder.Value;

    private static void UseShopFeed(string folder) => File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="feed" value="{System.Security.SecurityElement.Escape(ShopFeed())}" />
          </packageSources>
        </configuration>
        """);

    private static string PrepareShopFeed()
    {
        if (TestRun.SharedCache is { } shared)
        {
            return AvaloniaApp.EnsureSharedDirectory(shared, Path.Combine(shared, "shop-feed"), ".shop-feed.lock",
                $"{Version}|{Older}|{Ef11}", staging => CopyInto(staging, AllFeedPackages));
        }
        CopyInto(AvaloniaApp.Feed, AllFeedPackages);
        return AvaloniaApp.Feed;
    }

    /// <summary>Packages copied from the package cache into a feed's folder.</summary>
    private static void CopyInto(string feed, IReadOnlyList<(string Id, string Version)> packages)
    {
        string cache = AvaloniaApp.Metadata("NuGetPackageRoot");
        foreach ((string id, string version) in packages)
        {
            string package = Path.Combine(cache, id, version, $"{id}.{version}.nupkg");
            Assert.True(File.Exists(package), $"{id} {version} is not in the package cache at {package}: restore the tests first");
            string fed = Path.Combine(feed, Path.GetFileName(package));
            if (!File.Exists(fed))
            {
                File.Copy(package, fed, overwrite: true);
            }
        }
    }
}

/// <summary>Writes and restores each <see cref="MigrationsTests"/> method's EF Core project folders on demand in
/// parallel batches of up to four, cleaning up every created folder when the class finishes.</summary>
public sealed class MigrationsFixture : IDisposable
{
    private readonly List<string> owned = [];
    private string? full;
    private string? losing;
    private string? undoing;
    private string? branching;
    private string? providers;
    private string? missingToolAndDesign;
    private string? missingDesign;
    private string? unregisteredFactory;
    private string? layered;
    private string? providerBehind;
    private string? providerUnrestorable;
    private string? providerYoung;
    private string? unregisteredEnv;
    private string? nuGetWarnSet;
    private string? nuGetCentral;
    private string? nuGetSetMove;
    private string? ef11;
    private string? sets;

    public string Full => full ?? throw new InvalidOperationException("Full was not prepared");

    public string MissingToolAndDesign => missingToolAndDesign ?? throw new InvalidOperationException("MissingToolAndDesign was not prepared");

    public string MissingDesign => missingDesign ?? throw new InvalidOperationException("MissingDesign was not prepared");

    public string UnregisteredFactory => unregisteredFactory ?? throw new InvalidOperationException("UnregisteredFactory was not prepared");

    public string Layered => layered ?? throw new InvalidOperationException("Layered was not prepared");

    public string ProviderBehind => providerBehind ?? throw new InvalidOperationException("ProviderBehind was not prepared");

    public string ProviderUnrestorable => providerUnrestorable ?? throw new InvalidOperationException("ProviderUnrestorable was not prepared");

    public string ProviderYoung => providerYoung ?? throw new InvalidOperationException("ProviderYoung was not prepared");

    public string UnregisteredEnv => unregisteredEnv ?? throw new InvalidOperationException("UnregisteredEnv was not prepared");

    public string NuGetWarnSet => nuGetWarnSet ?? throw new InvalidOperationException("NuGetWarnSet was not prepared");

    public string NuGetCentral => nuGetCentral ?? throw new InvalidOperationException("NuGetCentral was not prepared");

    public string NuGetSetMove => nuGetSetMove ?? throw new InvalidOperationException("NuGetSetMove was not prepared");

    private string? configured;
    private string? configured11;

    public string Configured => configured ?? throw new InvalidOperationException("Configured was not prepared");

    public string Configured11 => configured11 ?? throw new InvalidOperationException("Configured11 was not prepared");

    public string Ef11 => ef11 ?? throw new InvalidOperationException("Ef11 was not prepared");

    public string Sets => sets ?? throw new InvalidOperationException("Sets was not prepared");

    public MigrationsFixture() => ShopApp.EnsureFeeds();

    public void PrepareFull()
    {
        List<string> targets = [];
        full = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public string Losing => losing ?? throw new InvalidOperationException("Losing was not prepared");

    public string Branching => branching ?? throw new InvalidOperationException("Branching was not prepared");

    public string Undoing => undoing ?? throw new InvalidOperationException("Undoing was not prepared");

    public string Providers => providers ?? throw new InvalidOperationException("Providers was not prepared");

    public void PrepareBranching()
    {
        List<string> targets = [];
        branching = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareUndoAndProviders()
    {
        List<string> targets = [];
        undoing = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        providers = Track(ShopApp.WriteProvidersUnowned(), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareLosing()
    {
        List<string> targets = [];
        losing = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareMissingFixes()
    {
        List<string> targets = [];
        missingToolAndDesign = Track(ShopApp.WriteUnowned(design: false, tool: null), targets);
        missingDesign = Track(ShopApp.WriteUnowned(design: false, tool: ShopApp.Version), targets);
        unregisteredFactory = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, program: MigrationsTests.Unregistered), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareProvidersAndNuGet()
    {
        List<string> first = [];
        List<string> later = [];
        // Put one provider-1.0.0 project in the first wave so its stand-in package extracts to the cache once before the others.
        providerBehind = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0", providers: [("1.0.0", $"[{ShopApp.Older}]")]), first);
        providerUnrestorable = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0",
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("3.0.0", $"[{ShopApp.Version}]")], unrestorable: "3.0.0"), later);
        providerYoung = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, provider: "1.0.0",
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("5.0.0", $"[{ShopApp.Version}]")], young: "5.0.0"), later);
        nuGetWarnSet = Track(ShopApp.WriteUnowned(design: true, tool: null, provider: "1.0.0", ef: ShopApp.Older,
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("2.0.0", $"[{ShopApp.Version}]")]), later);
        nuGetCentral = Track(ShopApp.WriteUnowned(design: true, tool: null, provider: "1.0.0", ef: ShopApp.Older,
            providers: [("1.0.0", $"[{ShopApp.Older}]"), ("2.0.0", $"[{ShopApp.Version}]")], central: true), later);
        nuGetSetMove = Track(ShopApp.WriteUnowned(design: true, tool: null, ef: ShopApp.Older), later);
        RestoreBatch(first, later);
    }

    public void PrepareProjectsAndEnvironment()
    {
        List<string> targets = [];
        layered = Track(ShopApp.WriteLayeredUnowned(), targets);
        unregisteredEnv = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version, program: MigrationsTests.Unregistered), targets);
        RestoreBatch(targets, []);
    }

    public void PrepareEf11AndSets()
    {
        List<string> targets = [];
        ef11 = Track(ShopApp.WriteEf11Unowned(), targets);
        sets = Track(ShopApp.WriteSetsUnowned(), targets);
        configured = Track(ShopApp.WriteUnowned(design: true, tool: ShopApp.Version), targets);
        configured11 = Track(ShopApp.WriteEf11Unowned(), targets);
        string defaults = Path.Combine(configured11, ".config", "dotnet-ef.json");
        File.WriteAllText(defaults, File.ReadAllText(defaults).Replace("\"project\"", "\"configuration\": \"Debug\",\n  \"project\"", StringComparison.Ordinal));
        RestoreBatch(targets, []);
    }

    public void Dispose()
    {
        foreach (string path in owned)
        {
            TestFolders.Delete(path);
        }
    }

    private string Track((string Folder, string Target, string StandIns) made, List<string> targets)
    {
        owned.Add(made.Folder);
        owned.Add(made.StandIns);
        targets.Add(made.Target);
        return made.Folder;
    }

    private string Track((string Folder, string Target) made, List<string> targets)
    {
        owned.Add(made.Folder);
        targets.Add(made.Target);
        return made.Folder;
    }

    private static void RestoreBatch(IReadOnlyList<string> firstWave, IReadOnlyList<string> laterWaves)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            if (firstWave.Count > 0)
            {
                await Task.WhenAll(firstWave.Select(Restore.RunAsync));
            }
            if (laterWaves.Count > 0)
            {
                using SemaphoreSlim slots = new(4, 4);
                await Task.WhenAll(laterWaves.Select(async target =>
                {
                    await slots.WaitAsync(cancel);
                    try
                    {
                        await Restore.RunAsync(target);
                    }
                    finally
                    {
                        slots.Release();
                    }
                }));
            }
        }, cancel), "the EF Core projects restored", Restore.Limit + TestFolders.Spare);
    }
}
