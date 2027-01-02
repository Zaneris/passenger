using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Migrations;

namespace Passenger.Tests;

/// <summary>What dotnet ef needs, looked at before the Migrations window runs it: its tool, the Design package, a
/// provider in step with EF Core, a context it can make, each fixed in place; and the startup project and environment
/// it runs with.</summary>
public sealed class MigrationsSetupTests(MigrationsFixture fixture) : MigrationsRig
{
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

    /// <summary>Opens <paramref name="folder"/> in an already-shown window and waits for its opening work to land.</summary>
    private static void SwitchFolder(MainWindow window, string folder) =>
        Ui.SwitchFolder(window, folder);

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

    /// <summary>A name typed into an editable drop-down's field, over what it held, and Enter.</summary>
    private static void Type(MainWindow window, ComboBox chooser, string name)
    {
        TextBox field = chooser.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        Ui.Click(field);
        field.SelectAll();
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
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

    private const string Relational = "Microsoft.EntityFrameworkCore.Relational";

    /// <summary>Whether the project file references a package at a version.</summary>
    private static bool Has(string project, string id, string version) =>
        File.ReadAllText(project).Contains($"Include=\"{id}\" Version=\"{version}\"", StringComparison.Ordinal);

    /// <summary>Checks a file holds a UTF-8 BOM and only CRLF breaks, as <paramref name="why"/>.</summary>
    private static void InForm(string path, string why)
    {
        byte[] bytes = File.ReadAllBytes(path);
        string text = System.Text.Encoding.UTF8.GetString(bytes);
        Assert.True(bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]), $"{Path.GetFileName(path)} has no UTF-8 BOM, which {why}:\n{text}");
        Assert.True(text.Contains("\r\n", StringComparison.Ordinal) && text.Replace("\r\n", "", StringComparison.Ordinal).IndexOf('\n', StringComparison.Ordinal) < 0,
            $"{Path.GetFileName(path)} has '\\n' breaks where {why} CRLF:\n{text}");
    }
}
