using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Run configurations as Edit Configurations makes them: one added in the dialog runs with what was typed there
/// and is there when the folder opens again; a generated one is changed in place, its changes kept with the folder over
/// its launch profile or written to it, or copied to be the person's own; one of the person's own is saved as a launch
/// profile of its project; one removed is gone for good. The dialog opens from the Run menu's action and the toolbar's
/// chooser. A test that runs Hello takes a restored folder (<see cref="Restored"/>); the rest open one no restore reached,
/// as a fresh clone opens, since they build nothing.</summary>
public sealed class RunConfigurationsTests : IClassFixture<RestoredFolders>, IClassFixture<RunConfigurationsTests.BuiltHello>, IDisposable
{
    private readonly RestoredFolders folders;
    private readonly BuiltHello built;
    private readonly string settings = TestFolders.Create("settings-");
    private string folder = TestFolders.Create("configs-");
    private bool ownsFolder = true;
    private string project;

    public RunConfigurationsTests(RestoredFolders folders, BuiltHello built)
    {
        this.folders = folders;
        this.built = built;
        Hello(folder);
        project = PathNames.Canonical(Path.Combine(folder, "Hello"));
    }

    /// <summary>Hello's project and its program, which says its variable, arguments and folder; the folder to restore.</summary>
    private static string Hello(string root)
    {
        TestFolders.Write(root, "Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(root, "Hello/Program.cs", "Console.WriteLine($\"{Environment.GetEnvironmentVariable(\"GREETING\")} [{string.Join(\"|\", args)}] in {Environment.CurrentDirectory}\");\n");
        return Path.Combine(root, "Hello");
    }

    /// <summary>The test's folder made one of the class's restored ones, for a test that builds and runs Hello, before
    /// anything else of the test uses it.</summary>
    private void Restored()
    {
        if (ownsFolder)
        {
            TestFolders.Delete(folder);
        }
        folder = folders.Take("configs-", Hello);
        ownsFolder = true;
        project = PathNames.Canonical(Path.Combine(folder, "Hello"));
    }

    /// <summary>The test's folder pointed at the class's shared restored Hello project, keeping its build output warm for
    /// steps that run Hello unmodified.</summary>
    private void SharedHello()
    {
        if (ownsFolder)
        {
            TestFolders.Delete(folder);
            ownsFolder = false;
        }
        built.Reset();
        folder = built.Folder;
        project = PathNames.Canonical(Path.Combine(folder, "Hello"));
    }

    public void Dispose()
    {
        if (ownsFolder)
        {
            TestFolders.Delete(folder);
        }
        TestFolders.Delete(settings);
    }

    private void StepApart(string name, Action<RunConfigurationsTests> step) =>
        Flow.StepApart(name, () => new RunConfigurationsTests(folders, built), step);

    /// <summary>The gate's checks of run configuration dialog validation, removal, truncation, running state, adding,
    /// and copying, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_run_configurations_dialog_copies_and_running_state_hold_as_one_flow()
    {
        Flow.Step("a generated Aspire override keeps linked AppHost paths relative in storage", A_generated_Aspire_override_keeps_linked_AppHost_paths_relative_in_storage);
        MainWindow? window = Keeping();
        try
        {
            Flow.Step("a name taken or missing is refused with why and nothing changes", () => A_name_taken_or_missing_is_refused_with_why_and_nothing_changes(window));
            MainWindow opened = window;
            window = null;
            window = Flow.Step("a configuration removed in the dialog is gone from the toolbar and the folder", () => A_configuration_removed_in_the_dialog_is_gone_from_the_toolbar_and_the_folder(opened));
            Flow.Step("a configuration named longer than the list is wide ends in an ellipsis inside its row", () => A_configuration_named_longer_than_the_list_is_wide_ends_in_an_ellipsis_inside_its_row(window));
        }
        finally
        {
            window?.Close();
        }
        StepApart("a configuration says it is running in the toolbar its chooser and Edit Configurations while a run of it is up", t => t.A_configuration_says_it_is_running_in_the_toolbar_its_chooser_and_Edit_Configurations_while_a_run_of_it_is_up());
        StepApart("a configuration added in the dialog runs with what was typed and is there when the folder opens again", t => t.A_configuration_added_in_the_dialog_runs_with_what_was_typed_and_is_there_when_the_folder_opens_again());
        StepApart("a generated configuration copied is the persons own and the generated one stays as its launch profile makes it", t => t.A_generated_configuration_copied_is_the_persons_own_and_the_generated_one_stays_as_its_launch_profile_makes_it());
    }

    /// <summary>The gate's checks of changing generated configurations in place, writing to launch profiles, and saving
    /// new launch profiles with Undo, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_launch_profile_edits_and_saves_hold_as_one_flow()
    {
        StepApart("a generated configurations arguments changed in place are run kept with the folder and stay over its launch profile as it changes", t => t.A_generated_configurations_arguments_changed_in_place_are_run_kept_with_the_folder_and_stay_over_its_launch_profile_as_it_changes());
        StepApart("write to launch profile puts the changes into launchSettings json the rest as it was and Undo takes it back", t => t.Write_to_launch_profile_puts_the_changes_into_launchSettings_json_the_rest_as_it_was_and_Undo_takes_it_back());
        StepApart("save as launch profile adds a configuration made here to launchSettings json which dotnet run runs and Undo takes it back", t => t.Save_as_launch_profile_adds_a_configuration_made_here_to_launchSettings_json_which_dotnet_run_runs_and_Undo_takes_it_back());
        StepApart("a run of several parts of the persons own is listed once after another is saved as a launch profile", t => t.A_run_of_several_parts_is_listed_once_after_another_is_saved_as_a_launch_profile());
        StepApart("save as launch profile in a project with no launchSettings json makes it as dotnet new does and Undo takes it away", t => t.Save_as_launch_profile_in_a_project_with_no_launchSettings_json_makes_it_as_dotnet_new_does_and_Undo_takes_it_away());
    }

    /// <summary>The gate's checks of file-based program profiles, resetting profiles, older storage, external console,
    /// browser launch, and Docker Compose configurations, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_console_browser_compose_and_stored_configurations_hold_as_one_flow()
    {
        StepApart("a file based programs run json changed on disk reaches its run configuration, made again without a launch file read on the windows thread", t => t.A_file_based_programs_run_json_changed_on_disk_reaches_its_run_configuration());
        StepApart("reset to launch profile puts a changed configuration back as its profile makes it for good", t => t.Reset_to_launch_profile_puts_a_changed_configuration_back_as_its_profile_makes_it_for_good());
        StepApart("an older runConfigurations json opens as it was and keeps the persons copies as they stand", t => t.An_older_runConfigurations_json_opens_as_it_was_and_keeps_the_persons_copies_as_they_stand());
        StepApart("use external console chosen in the dialog runs the program in the terminal and is kept with the configuration", t => t.Use_external_console_chosen_in_the_dialog_runs_the_program_in_the_terminal_and_is_kept_with_the_configuration());
        StepApart("a launch profiles browser shows under open browser and a copy with it turned off opens none", t => t.A_launch_profiles_browser_shows_under_open_browser_and_a_copy_with_it_turned_off_opens_none());
        StepApart("a compose files read error is said of its own configuration alone", t => t.A_compose_files_read_error_is_said_of_its_own_configuration_alone());
        StepApart("a compose configuration added in the dialog shows its kinds page and is kept with its files and choices", t => t.A_compose_configuration_added_in_the_dialog_shows_its_kinds_page_and_is_kept_with_its_files_and_choices());
    }

    /// <summary>An AppHost's configuration first, a launch profile run in its working directory, an agent's logs kept,
    /// a launch profile made without the watcher, a terminal program generated to run there, a web page opened in the
    /// browser named, a plain project beside a Godot game, several projects' profile written as Visual Studio writes it,
    /// a library's profile starting a host, and a name cut short shown whole in a tip, as one flow, each step the check one
    /// test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Run_configurations_are_chosen_and_run_as_their_projects_and_launch_profiles_make_them()
    {
        Flow.Step("in a solution with an AppHost Runs first choice is the AppHosts configuration", In_a_solution_with_an_AppHost_Runs_first_choice_is_the_AppHosts_configuration);
        Flow.StepApart("the configurations are listed by their projects names each projects together in its own order and the first program the solution lists is chosen", () => new RunConfigurationsTests(folders, built), t => t.The_configurations_are_listed_by_their_projects_names_each_projects_together_in_its_own_order_and_the_first_program_the_solution_lists_is_chosen());
        Flow.StepApart("a launch profile runs in the projects RunWorkingDirectory else its output folder told its name and given RunArguments when it names none", () => new RunConfigurationsTests(folders, built), t => t.A_launch_profile_runs_in_the_projects_RunWorkingDirectory_else_its_output_folder_told_its_name_and_given_RunArguments_when_it_names_none());
        Flow.StepApart("a generated configurations logs and traces turned on for an agent are kept with the folder", () => new RunConfigurationsTests(folders, built), t => t.A_generated_configurations_logs_and_traces_turned_on_for_an_agent_are_kept_with_the_folder());
        Flow.StepApart("every list of configurations stands in one order and says of each what the others say", () => new RunConfigurationsTests(folders, built), t => t.Every_list_of_configurations_stands_in_one_order_and_says_of_each_what_the_others_say());
        Flow.StepApart("a copy of a profile that cannot run kept by an earlier Passenger still runs and says it runs without it", () => new RunConfigurationsTests(folders, built), t => t.A_copy_of_a_profile_that_cannot_run_kept_by_an_earlier_Passenger_still_runs_and_says_it_runs_without_it());
        Flow.StepApart("a debugged program and a script have what they name run before and after them a project among it", () => new RunConfigurationsTests(folders, built), t => t.A_debugged_program_and_a_script_have_what_they_name_run_before_and_after_them_a_project_among_it());
        Flow.StepApart("one started while another waits for what runs before it leaves each its steps after", () => new RunConfigurationsTests(folders, built), t => t.One_started_while_another_waits_for_what_runs_before_it_leaves_each_its_steps_after());
        Flow.StepApart("rerun and stop in a window act on the program it shows", () => new RunConfigurationsTests(folders, built), t => t.Rerun_and_Stop_in_a_window_act_on_the_program_it_shows());
        Flow.StepApart("a program starts while a shell command runs which goes on in its tab", () => new RunConfigurationsTests(folders, built), t => t.A_program_starts_while_a_shell_command_runs_which_goes_on_in_its_tab());
        Flow.StepApart("the persons own follow the files and folders moved and renamed and Undo takes them back", () => new RunConfigurationsTests(folders, built), t => t.The_persons_own_follow_the_files_and_folders_moved_and_renamed_and_Undo_takes_them_back());
        Flow.StepApart("save as launch profile making launchSettings json follows it without the folders watcher", () => new RunConfigurationsTests(folders, built), t => t.Save_as_launch_profile_making_launchSettings_json_follows_it_without_the_folders_watcher());
        Flow.StepApart("a compose file and a launch profile that come while the solutions projects stay as they were reach the configurations", () => new RunConfigurationsTests(folders, built), t => t.A_compose_file_and_a_launch_profile_that_come_while_the_solutions_projects_stay_as_they_were_reach_the_configurations());
        Flow.StepApart("a program drawing with a terminal package is generated running in the terminal and the person may turn it off", () => new RunConfigurationsTests(folders, built), t => t.A_program_drawing_with_a_terminal_package_is_generated_running_in_the_terminal_and_the_person_may_turn_it_off());
        Flow.StepApart("a web apps page opens in the browser Settings names with its arguments and in its run configurations own over it", () => new RunConfigurationsTests(folders, built), t => t.A_web_apps_page_opens_in_the_browser_Settings_names_with_its_arguments_and_in_its_run_configurations_own_over_it());
        Flow.StepApart("a plain dotnet project naming its godot games folder runs as itself and its configurations are dotnet ones", () => new RunConfigurationsTests(folders, built), t => t.A_plain_dotnet_project_naming_its_godot_games_folder_runs_as_itself_and_its_configurations_are_dotnet_ones());
        Flow.StepApart("a launch profile of several projects is changed made and removed in the dialog and written as Visual Studio writes it", () => new RunConfigurationsTests(folders, built), t => t.A_launch_profile_of_several_projects_is_changed_made_and_removed_in_the_dialog_and_written_as_Visual_Studio_writes_it());
        Flow.StepApart("a run given a command is kept whole in passenger runs json and goes back to slnLaunch once it holds projects alone", () => new RunConfigurationsTests(folders, built), t => t.A_run_given_a_command_is_kept_whole_in_passenger_runs_json_and_goes_back_to_slnLaunch_once_it_holds_projects_alone());
        Flow.StepApart("a librarys launch profile starting a host is a configuration that builds the library and runs the host", () => new RunConfigurationsTests(folders, built), t => t.A_librarys_launch_profile_starting_a_host_is_a_configuration_that_builds_the_library_and_runs_the_host());
        Flow.StepApart("a run configurations name cut short shows whole in a tip in the toolbar and its chooser and a short one keeps the toolbars words", () => new RunConfigurationsTests(folders, built), t => t.A_run_configurations_name_cut_short_shows_whole_in_a_tip_in_the_toolbar_and_its_chooser_and_a_short_one_keeps_the_toolbars_words());
    }

    /// <summary>Two run configurations named alike past the toolbar's width are told apart by a tip: hovering the toolbar's
    /// name, cut short, shows it whole above the toolbar's own words, and hovering either in the chooser shows it whole,
    /// each wrapping inside the tip; one short enough to show whole keeps the toolbar's words alone.</summary>
    private void A_run_configurations_name_cut_short_shows_whole_in_a_tip_in_the_toolbar_and_its_chooser_and_a_short_one_keeps_the_toolbars_words()
    {
        string prefix = new('W', 96);
        string first = $"Hello: {prefix}.First";
        string second = $"Hello: {prefix}.Second";
        const string Short = "Hello: Short";
        Write("Hello/Properties/launchSettings.json", $$"""
            { "profiles": {
                "{{prefix}}.First": { "commandName": "Project" },
                "{{prefix}}.Second": { "commandName": "Project" },
                "Short": { "commandName": "Project" }
            } }
            """);
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => Names(window).Contains(second), "the long launch profiles to become run configurations");
            Button button = window.FindControl<Button>("RunConfigButton")!;
            TextBlock label = window.FindControl<TextBlock>("RunConfigName")!;
            foreach (string name in (string[])[first, second])
            {
                MenuItem item = Choice(name);
                TextBlock row = item.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == name);
                Assert.True(TrimmedTip.IsCutShort(row), $"The chooser shows {name} whole, so nothing here is cut short");
                WholeIn(row, TrimmedTip.Parted(name));
                Ui.Click(item);
                Assert.True(TrimmedTip.IsCutShort(label), $"The toolbar shows {name} whole, so nothing here is cut short");
                WholeIn(button, $"{TrimmedTip.Parted(name)}\n\nRun configuration");
            }
            Ui.Click(Choice(Short));
            Assert.False(TrimmedTip.IsCutShort(label), "The toolbar cuts the short configuration's name short");
            Ui.Hover(button);
            Ui.WaitFor(() => ToolTip.GetIsOpen(button), "the short configuration's toolbar tip");
            Assert.Equal("Run configuration", Ui.TipWords(button).Text);

            MenuItem Choice(string name)
            {
                Ui.Click(button);
                ContextMenu menu = Assert.IsType<ContextMenu>(window.OpenContextMenu);
                return menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, name));
            }
        }
        finally
        {
            window.Close();
        }

        static void WholeIn(Control target, string words)
        {
            Ui.Hover(target);
            Ui.WaitFor(() => ToolTip.GetIsOpen(target), () => $"the tip saying {words} whole ({Ui.TipsAround(target)})");
            TextBlock shown = Ui.TipWords(target);
            Assert.Equal(words, shown.Text);
            Assert.True(shown.TextLayout.TextLines.Count > 1 && !shown.TextLayout.TextLines.Any(line => line.HasCollapsed),
                "The tip cuts the whole name short or leaves it on one line wider than the tip");
        }
    }

    private void A_generated_Aspire_override_keeps_linked_AppHost_paths_relative_in_storage()
    {
        RunConfiguration source = new() { Name = "Aspire", Project = Path.Combine(folder, "Host", "Host.csproj"), Aspire = true };
        string linked = Path.Combine(folder, "Linked", "Linked.csproj");
        JsonObject edit = Assert.IsType<JsonObject>(ConfigurationEdit.Between(source, source with { LinkedAppHosts = [linked] }));
        JsonObject stored = ConfigurationEdit.Mapped(edit, path => Path.GetRelativePath(folder, path));
        Assert.Equal(Path.GetRelativePath(folder, linked), stored["linkedAppHosts"]![0]!.GetValue<string>());
        JsonObject loaded = ConfigurationEdit.Mapped(stored, path => Path.GetFullPath(path, folder));
        Assert.Equal(new[] { linked }, ConfigurationEdit.Over(source, loaded).LinkedAppHosts);
    }

    /// <summary>In a solution with an AppHost, Run's first choice, none picked yet, is the AppHost's configuration, though
    /// the solution lists one of its services first: Run brings the app up as the person means, never one service alone.</summary>
    private void In_a_solution_with_an_AppHost_Runs_first_choice_is_the_AppHosts_configuration()
    {
        Write("Host/Host.csproj", TestProjects.Console("<IsAspireHost>true</IsAspireHost>", $"<AspireHostingSDKVersion>{AspireApp.TemplatesVersion}</AspireHostingSDKVersion>"));
        Write("Host/Program.cs", "System.Console.WriteLine(\"host\");\n");
        Write("Host/Properties/launchSettings.json", "{ \"profiles\": { \"http\": { \"commandName\": \"Project\" } } }\n");
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"Hello/Hello.csproj\" />\n  <Project Path=\"Host/Host.csproj\" />\n</Solution>\n");
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Aspire) && window.Configurations.Any(c => !c.Aspire),
                () => $"the AppHost's and Hello's configurations: {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            RunConfiguration? chosen = window.Session.Configurations.Chosen;
            Assert.True(chosen is { Aspire: true },
                $"Run's first choice in a solution with an AppHost is {chosen?.Name}, so Run starts that alone, outside its AppHost");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The chooser lists the projects' configurations in the order their names read, whatever order the solution
    /// lists the projects in, each project's together in its own order: itself where no profile runs it, else its launch
    /// profiles as its launchSettings.json lists them (#3233); with none picked, the first program the solution lists is the
    /// one chosen, as Visual Studio starts it, not the first by name (#3413).</summary>
    private void The_configurations_are_listed_by_their_projects_names_each_projects_together_in_its_own_order_and_the_first_program_the_solution_lists_is_chosen()
    {
        foreach (string name in (string[])["Zeta", "Alpha"])
        {
            Write($"{name}/{name}.csproj", TestProjects.Console());
            Write($"{name}/Program.cs", $"System.Console.WriteLine(\"{name}\");\n");
        }
        Write("Alpha/Properties/launchSettings.json", "{ \"profiles\": { \"https\": { \"commandName\": \"Project\" }, \"http\": { \"commandName\": \"Project\" } } }\n");
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"Zeta/Zeta.csproj\" />\n  <Project Path=\"Hello/Hello.csproj\" />\n  <Project Path=\"Alpha/Alpha.csproj\" />\n</Solution>\n");
        MainWindow window = Keeping();
        try
        {
            string[] listed = ["Alpha: https", "Alpha: http", "Hello", "Zeta"];
            Ui.WaitFor(() => window.Configurations.Count == listed.Length, () => $"each project's configurations: {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Assert.True(window.Configuration?.Name == "Zeta", $"With none picked, {window.Configuration?.Name} is chosen, not Zeta, the first program the solution lists");
            Ui.Click(window.FindControl<Button>("RunConfigButton")!);
            ContextMenu chooser = Assert.IsType<ContextMenu>(window.OpenContextMenu);
            Assert.Equal([.. listed, "Edit Configurations…"], chooser.Items.OfType<MenuItem>().Select(i => i.Header as string));
            chooser.Close();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The toolbar's chooser, Choose and Run, Run Anything, Edit Configurations and an agent's list have the same
    /// configurations in the same order, a package's scripts last, each saying beside its name why it cannot run here;
    /// Choose and Run opens on the one chosen. A launch profile that cannot run is greyed with why in Edit Configurations'
    /// list of them; one of the person's own given it is never greyed, and says everywhere that it runs without it and why,
    /// as the folder opens again too, until it is given another (#3787).</summary>
    private void Every_list_of_configurations_stands_in_one_order_and_says_of_each_what_the_others_say()
    {
        Write("Hello/Properties/launchSettings.json", """
            { "profiles": {
                "Bare": { "commandName": "Project" },
                "Served": { "commandName": "IISExpress" }
            } }
            """);
        Write("package.json", """{ "name": "site", "scripts": { "dev": "node index.js" } }""");
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => Names(window).SequenceEqual(["Hello: Bare", "Hello: Served", "site: dev"]), () => $"the profiles and the script: {string.Join(", ", Names(window))}");
            Assert.True(window.Perform(AppActions.EditConfigurations));
            RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Add(dialog);
            Type(dialog.NameBox, "Mine");
            int served = dialog.ProfileBox.Items.IndexOf("Served");
            dialog.ProfileBox.IsDropDownOpen = true;
            Ui.Settle();
            ShrinkingRow profile = (dialog.ProfileBox.ContainerFromIndex(served) ?? throw new Xunit.Sdk.XunitException("Served is no row of the launch profiles"))
                .GetVisualDescendants().OfType<ShrinkingRow>().First();
            Assert.True(profile.Children.OfType<TextBlock>().Any(t => t.IsVisible && t.Text == LaunchWords.IisExpressProfile.Shown)
                && ToolTip.GetTip(profile) is string, "A launch profile that cannot run here is listed in Edit Configurations as if it could");
            dialog.ProfileBox.IsDropDownOpen = false;
            dialog.ProfileBox.SelectedIndex = served;
            Ui.Settle();
            Assert.Contains(LaunchWords.RunsWithoutProfileSentence(LaunchWords.IisExpressProfile).Shown, dialog.Note, StringComparison.Ordinal);
            string[] edited = [.. dialog.Rows.Select(r => r.Name)];
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Same(window, edited);
            window.Close();

            window = Keeping();
            Ui.WaitFor(() => Names(window).Length == edited.Length, () => $"the configurations again: {string.Join(", ", Names(window))}");
            Same(window, edited);
            Assert.True(window.Perform(AppActions.EditConfigurations));
            dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Assert.Equal("Mine", dialog.Chosen?.Name);
            dialog.ProfileBox.SelectedIndex = 0;
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Assert.True(window.Listed(window.Configuration!).Beside is null, "A configuration given no launch profile still says that it runs without the one before");
        }
        finally
        {
            window.Close();
        }

        static void Same(MainWindow window, string[] edited)
        {
            string[] names = ["Hello: Bare", "Hello: Served", "Mine", "site: dev"];
            string?[] beside = [null, LaunchWords.IisExpressProfile.Shown, LaunchWords.RunsWithoutProfile(LaunchWords.IisExpressProfile).Shown, null];
            Assert.Equal(names, edited);
            Assert.Equal(names, Names(window));
            Assert.Equal(beside, window.Configurations.Select(c => window.Listed(c).Beside?.Shown));
            Assert.True(window.Configuration?.Name == "Mine" && window.WhyNotHere(window.Configuration) is null, "One of the person's own given a launch profile that cannot run here is greyed, so it no longer runs as it did");
            Ui.Click(window.FindControl<Button>("RunConfigButton")!);
            ContextMenu chooser = Assert.IsType<ContextMenu>(window.OpenContextMenu);
            MenuItem[] items = [.. chooser.Items.OfType<MenuItem>().SkipLast(1)];
            TextBlock[][] shown = [.. items.Select(i => i.Header is ShrinkingRow row ? row.Children.OfType<TextBlock>().ToArray() : [])];
            Assert.Equal(names, items.Select((i, at) => i.Header as string ?? shown[at][0].Text));
            Assert.Equal(beside, shown.Select(row => row.Length > 1 ? row[1].Text : null));
            Assert.Equal([false, true, false, false], shown.Select(row => row.Length > 0 && row[0].Classes.Contains(StyleClasses.Muted)));
            Assert.Equal([false, false, true, false], items.Select(i => i.IsChecked));
            string?[] tips = [.. items.Select(i => ToolTip.GetTip(i) as string)];
            chooser.Close();
            foreach (string action in (string[])[AppActions.ChooseRunConfiguration, AppActions.RunAnything])
            {
                Ui.Run(window, action);
                RunOffersPopup popup = Assert.IsType<RunOffersPopup>(window.Popup);
                RunOffer[] offers = [.. popup.Rows.Where(r => r.Configuration is not null)];
                Assert.Equal(names, offers.Select(r => r.Label.English));
                Assert.Equal(tips, offers.Select(r => r.Tip?.Shown));
                Assert.True(offers.Zip(beside).All(o => o.Second is null || o.First.Detail.Shown.Contains(o.Second, StringComparison.Ordinal)), $"{action} says nothing beside a configuration of what the toolbar's list says there");
                Assert.Equal([false, true, false, false], offers.Select(r => r.IsRefused));
                Assert.True(popup.Selected?.Configuration?.Name == "Mine", $"{action} opened on {popup.Selected?.Label}, not the configuration chosen, so Enter runs another");
                if (action == AppActions.ChooseRunConfiguration)
                {
                    // Nothing is found to take, so the popup stays as it was and the next Enter is a plain one (#3953).
                    window.KeyTextInput("no such name");
                    Ui.WaitFor(() => popup.Rows.Count == 0, "nothing to be found by it");
                    Ui.Press(window, "shift ENTER");
                    Assert.Same(popup, window.Popup);
                    Assert.False(popup.Otherwise, "the next Enter debugs what it should run");
                }
                Ui.Press(window, "ESCAPE");
            }
        }
    }

    /// <summary>Debug runs what a program names before it starts and after its session has ended, in the Run window's tabs, a
    /// generated configuration's as any's, kept as its change; and a .NET project is itself run before another, built first,
    /// its output in its tab (#3776).</summary>
    private void A_debugged_program_and_a_script_have_what_they_name_run_before_and_after_them_a_project_among_it()
    {
        SharedHello();
        StepRecord record = new(Path.Combine(settings, "ran.txt"));
        RunConfiguration Marks(string name) => new() { Name = name, Kind = RunKind.Shell, TypedInPlace = true, Commands = record.Writes(name) };
        string[] Ran() => record.Lines();
        MainWindow window = Keeping();
        try
        {
            RunConfiguration hello = window.Configurations.Single(c => c.Name == "Hello");
            window.Session.Configurations.Set([Marks("Before"), Marks("After"), Marks("Report") with { Before = ["Hello"] }],
                [hello with { Before = ["Before"], After = ["After"], Source = hello }], "Hello", window.Session.Projects);
            Assert.True(Ui.Await(window.DebugAsync(), "Hello's session to open", TimeSpan.FromMinutes(2)) is null, $"Hello was not debugged: {window.Status}");
            Ui.WaitFor(() => Ran().Length == 2, () => $"what runs after Hello's session: {string.Join(", ", Ran())}", TimeSpan.FromMinutes(1));
            Assert.Equal(["Before", "After"], Ran());
            Ui.WaitFor(() => !window.IsRunning, "After to end");

            Assert.True(window.SelectConfiguration("Report"));
            Assert.True(Ui.Await(window.RunAsync(), "Report to start", TimeSpan.FromMinutes(2)) is null, $"Report did not start: {window.Status}");
            Ui.WaitFor(() => Ran() is [.., "Report"], "Report to run");
            // Hello as a step has its own run around it.
            Assert.Equal(["Before", "After", "Before", "After", "Report"], Ran());
            PartRun step = window.RunParts.Single(p => p.Name == "Hello");
            Assert.True(step.ExitCode == 0 && step.Console.Document.Snapshot.ToString().Contains("[] in ", StringComparison.Ordinal), $"Hello did not run before Report:\n{step.Console.Document.Snapshot}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>While Debug of one configuration waits for a step before it, Run starts another, with steps and then without:
    /// each comes to its own steps after (#3776).</summary>
    private void One_started_while_another_waits_for_what_runs_before_it_leaves_each_its_steps_after()
    {
        SharedHello();
        StepRecord record = new(Path.Combine(settings, "ran.txt"));
        string go = Path.Combine(settings, "go");
        RunConfiguration Marks(string name, string then = "") => new() { Name = name, Kind = RunKind.Shell, TypedInPlace = true, Commands = $"{record.Writes(name)}\n{then}" };
        MainWindow window = Keeping();
        try
        {
            RunConfiguration hello = window.Configurations.Single(c => c.Name == "Hello");
            window.Session.Configurations.Set(
                [
                    Marks("Waits", OperatingSystem.IsWindows() ? $"while (-not (Test-Path '{go}')) {{ Start-Sleep -Milliseconds 100 }}" : $"while [ ! -f '{go}' ]; do sleep 0.1; done"),
                    Marks("After Hello"), Marks("After Other"), Marks("Other") with { After = ["After Other"] }, Marks("Plain"),
                ],
                [hello with { Before = ["Waits"], After = ["After Hello"], Source = hello }], "Hello", window.Session.Projects);
            Task<Words?> debugging = window.DebugAsync();
            Ui.PumpUntil(() => record.Lines() is ["Waits"], "what runs before Hello to run");
            Assert.True(window.SelectConfiguration("Other"));
            Assert.True(Ui.Await(window.RunAsync(), "Other to start") is null, $"Other did not start: {window.Status}");
            Ui.PumpUntil(() => record.Lines().Length == 3 && window.RunParts.Single(p => p.Name == "After Other").State == PartState.Ended, "what runs after Other to run and end");
            Assert.Equal(["Waits", "Other", "After Other"], record.Lines());
            Assert.True(window.SelectConfiguration("Plain"));
            Assert.True(Ui.Await(window.RunAsync(), "Plain to start") is null, $"Plain did not start: {window.Status}");
            Ui.PumpUntil(() => record.Lines().Length == 4 && !window.Runner.IsRunning, "Plain to run");
            File.WriteAllText(go, string.Empty);
            Assert.True(Ui.Await(debugging, "Hello's session to open", TimeSpan.FromMinutes(2)) is null, $"Hello was not debugged: {window.Status}");
            Ui.WaitFor(() => record.Lines().Length == 5, () => $"what runs after Hello's session: {string.Join(", ", record.Lines())}", TimeSpan.FromMinutes(1));
            Assert.Equal("After Hello", record.Lines()[^1]);
            Ui.WaitFor(() => !window.IsRunning, "After Hello to end");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Rerun's and Stop's keys in the Run and the Debug window act on the program the window shows (#3809), whichever
    /// configuration is chosen since and whatever else runs, which goes on.</summary>
    private void Rerun_and_Stop_in_a_window_act_on_the_program_it_shows()
    {
        SharedHello();
        StepRecord record = new(Path.Combine(settings, "ran.txt"));
        MainWindow window = Keeping();
        try
        {
            window.Session.Configurations.Set(
                [
                    new() { Name = "Other", Kind = RunKind.Shell, TypedInPlace = true, Commands = record.Writes("Other") },
                    new() { Name = "Waits", Kind = RunKind.Shell, TypedInPlace = true, Commands = OperatingSystem.IsWindows() ? "Start-Sleep 600" : "sleep 600" },
                ], "Hello", window.Session.Projects);
            Assert.True(Ui.Await(window.RunAsync(), "Hello to start", TimeSpan.FromMinutes(2)) is null, $"Hello did not start: {window.Status}");
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "Hello to end");
            int? hello = window.Runner.ProcessId;
            Assert.True(window.SelectConfiguration("Other"));
            Keys(ToolWindowIds.Run, AppActions.Rerun);
            Ui.WaitFor(() => window.Runner.ProcessId != hello && window.Runner.Ended.IsCompleted, () => $"Rerun in the Run window to run Hello, which it shows, again: {window.Status}", TimeSpan.FromMinutes(1));
            Assert.Empty(record.Lines());

            Assert.True(window.SelectConfiguration("Waits"));
            Assert.True(Ui.Await(window.RunAsync(), "Waits to start") is null, $"Waits did not start: {window.Status}");
            PartRun waits = window.RunParts.Single(p => p.Name == "Waits");
            window.Debugger.Breakpoints.Toggle(PathNames.Canonical(Path.Combine(folder, "Hello/Program.cs")), 0);
            Assert.True(window.SelectConfiguration("Hello"));
            Assert.True(Ui.Await(window.DebugAsync(), "Hello's session to open", TimeSpan.FromMinutes(2)) is null, $"Hello was not debugged: {window.Status}");
            DebugSession session = Stopped(null);
            Assert.True(window.SelectConfiguration("Other"));
            Keys(ToolWindowIds.Debug, AppActions.Rerun);
            session = Stopped(session);
            Keys(ToolWindowIds.Debug, AppActions.Stop);
            Ui.WaitFor(() => session.State == DebugState.Ended && !window.Debugger.IsDebugging, "Stop in the Debug window to end Hello");
            Ui.Settle();
            Assert.True(waits.IsRunning, "Stop in the Debug window ended what the Run window shows too");
            Assert.Empty(record.Lines());
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the toolbar's Stop to end what runs");
        }
        finally
        {
            window.Close();
        }

        void Keys(string tool, string action)
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, tool == ToolWindowIds.Run ? AppActions.ShowRun : AppActions.ShowDebug);
            Assert.Equal(tool, window.Actions.Context().ToolWindow?.Id);
            Ui.Press(window, Ui.Shortcut(action), settle: false);
        }

        DebugSession Stopped(DebugSession? before)
        {
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } now && now != before, () => $"Hello to stop at its breakpoint{(before is null ? string.Empty : " again")}: {window.Status}", TimeSpan.FromMinutes(2));
            return window.Debugger.Session!;
        }
    }

    /// <summary>Run of a project while a shell command runs starts it in the Run window's console, the command going on in a tab
    /// beside it, its process the same, and Stop ends both (#3809).</summary>
    private void A_program_starts_while_a_shell_command_runs_which_goes_on_in_its_tab()
    {
        SharedHello();
        MainWindow window = Keeping();
        try
        {
            window.Session.Configurations.Set([new() { Name = "Waits", Kind = RunKind.Shell, TypedInPlace = true, Commands = OperatingSystem.IsWindows() ? "'waiting'; Start-Sleep 600" : "echo waiting; sleep 600" }],
                "Waits", window.Session.Projects);
            Assert.True(Ui.Await(window.RunAsync(), "Waits to start") is null, $"Waits did not start: {window.Status}");
            int? waits = window.RunParts.SingleOrDefault(p => p.Name == "Waits")?.ProcessId;
            Assert.True(window.SelectConfiguration("Hello"));
            Assert.True(Ui.Await(window.RunAsync(), "Hello to start", TimeSpan.FromMinutes(2)) is null, $"Hello did not start while a shell command ran: {window.Status}");
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted && window.BottomPanel.Run.Document.Snapshot.ToString().Contains("[] in ", StringComparison.Ordinal),
                () => $"Hello to run in the Run window's console: {window.BottomPanel.Run.Document.Snapshot}");
            Assert.Equal(["Hello", "Waits"], window.BottomPanel.RunWindow.Parts.Select(p => p.Name));
            Assert.True(window.BottomPanel.RunWindow.ShownPart?.Name == "Hello", "The Run window does not show what was just started");
            Assert.True(window.RunParts.Single(p => p.Name == "Waits") is { IsRunning: true } still && still.ProcessId == waits, "The shell command did not go on as the program started");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Stop to end the shell command too");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A script, a Compose file, an env file, a folder a program works in and a project moved or renamed in the
    /// Explorer are named where they are now by the person's own configurations and their changes to a generated one, which
    /// one Undo each takes back with the move, and what the folder keeps is as the window has it (#3776).</summary>
    private void The_persons_own_follow_the_files_and_folders_moved_and_renamed_and_Undo_takes_them_back()
    {
        Write("seed.sh", "echo seeded\n");
        Write("data/rows.csv", "1\n");
        Write("deploy/compose.yaml", "services: {}\n");
        Write("deploy/shop.env", "A=1\n");
        Write("kept/here.txt", "\n");
        string At(string path) => PathNames.Canonical(Path.Combine(folder, path));
        MainWindow window = Keeping();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            RunConfiguration hello = window.Configurations.Single(c => c.Name == "Hello");
            window.Session.Configurations.Set(
                [
                    new() { Name = "Seeds", Kind = RunKind.Shell, ScriptFile = At("seed.sh"), WorkingDirectory = "data" },
                    new() { Name = "Stack", Kind = RunKind.Compose, ComposeFiles = [At("deploy/compose.yaml")], EnvFiles = [At("deploy/shop.env")] },
                    new() { Name = "Mine", Project = At("Hello/Hello.csproj"), WorkingDirectory = "../data" },
                ],
                [hello with { WorkingDirectory = "../data", Source = hello }], "Mine", window.Session.Projects);

            Put("seed.sh");
            Assert.Equal((At("kept/seed.sh"), "data"), Script());
            Put("data");
            Assert.Equal((At("kept/seed.sh"), "kept/data"), Script());
            Assert.Equal(["../kept/data", "../kept/data"], [Named("Mine").WorkingDirectory, Named("Hello").WorkingDirectory]);
            Assert.True(Ui.Await(window.RenameAsync(At("deploy"), "stack"), "the folder's rename") is null, window.Status);
            Assert.Equal([At("stack/compose.yaml"), At("stack/shop.env")], [.. Named("Stack").ComposeFiles, .. Named("Stack").EnvFiles]);
            Assert.True(Ui.Await(window.RenameProjectAsync(At("Hello/Hello.csproj"), "World"), "the project's rename") is null, window.Status);
            Ui.WaitFor(() => window.Listed(Named("Mine")).WhyNot is null, () => $"Mine to run the project by its new name: {window.Listed(Named("Mine")).WhyNot}");
            Assert.Equal((At("Hello/World.csproj"), "../kept/data", "Mine"), (Named("Mine").Project, Named("Mine").WorkingDirectory, window.Configuration?.Name));

            Undone("Hello/Hello.csproj");
            Assert.Equal(At("Hello/Hello.csproj"), Named("Mine").Project);
            Undone("deploy/compose.yaml");
            Assert.Equal([At("deploy/compose.yaml"), At("deploy/shop.env")], [.. Named("Stack").ComposeFiles, .. Named("Stack").EnvFiles]);
            Undone("data/rows.csv");
            Assert.Equal((At("kept/seed.sh"), "data"), Script());
            Assert.Equal(["../data", "../data"], [Named("Mine").WorkingDirectory, Named("Hello").WorkingDirectory]);
            window.Close();

            window = Keeping();
            Assert.Equal((At("kept/seed.sh"), "data"), Script());
        }
        finally
        {
            window.Close();
        }

        RunConfiguration Named(string name) => window.Configurations.Single(c => c.Name == name);

        (string, string) Script() => (Named("Seeds").ScriptFile, Named("Seeds").WorkingDirectory);

        void Put(string path) => Assert.True(Ui.Await(window.PutAsync([At(path)], At("kept"), copy: false), $"{path}'s move").Count == 1, window.Status);

        void Undone(string back)
        {
            window.ExplorerView.Reveal(At("Hello/Program.cs"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == At("Hello/Program.cs")));
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(At(back)), () => $"Undo to put {back} back ({window.Status})");
            Ui.Settle();
        }
    }

    /// <summary>A person's copy of a launch profile that cannot run here, as Passenger 0.5.10 kept it, runs its project as it
    /// did there: it is chosen and not greyed, and its run says first, as its row and an agent's do, that it runs without
    /// the profile and why.</summary>
    private void A_copy_of_a_profile_that_cannot_run_kept_by_an_earlier_Passenger_still_runs_and_says_it_runs_without_it()
    {
        SharedHello();
        Write("Hello/Properties/launchSettings.json", """{ "profiles": { "IIS Express": { "commandName": "IISExpress", "environmentVariables": { "GREETING": "Hi" } } } }""");
        const string Name = "Hello: IIS Express (1)";
        TestFolders.Write(ProjectState.FolderOf(settings, PathNames.Canonical(folder)), ProjectState.RunConfigurationsFile, $$"""
            {
              "version": 3,
              "configurations": [
                {
                  "name": "{{Name}}", "kind": "Project", "project": "Hello/Hello.csproj", "script": "", "aspire": false, "linkedAppHosts": [], "packaged": false,
                  "framework": "", "launchProfile": "IIS Express", "program": "", "arguments": "again", "environment": { "GREETING": "Hi" }, "workingDirectory": "",
                  "buildBeforeLaunch": true, "buildConfiguration": "", "console": "Internal", "launchBrowser": false, "browserUrl": "", "browser": "",
                  "mode": "Fast", "telemetry": false, "starts": [], "shared": true
                }
              ],
              "edits": {},
              "selected": "{{Name}}",
              "recentCommands": []
            }
            """);
        MainWindow window = Keeping();
        try
        {
            Assert.Equal(Name, window.Configuration?.Name);
            ListedConfiguration listed = window.Listed(window.Configuration!);
            Assert.True(listed.WhyNot is null && listed.State == LaunchWords.RunsWithoutProfile(LaunchWords.IisExpressProfile).English, $"The copy reads '{listed.State}'");
            Ui.Launched(window, window.RunAsync(), "the copy to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the copy to end");
            string[] lines = [.. window.BottomPanel.Run.Document.Snapshot.ToString().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0)];
            Assert.Equal(LaunchWords.NamedRunsWithoutProfile(Passenger.Core.Words.Verbatim(Name), LaunchWords.IisExpressProfile).Shown, lines[0]);
            Assert.True(lines.Any(l => l.StartsWith("Hi [again] in ", StringComparison.Ordinal)), $"The copy did not run its project as it did:\n{string.Join('\n', lines)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>While a run of a configuration is up, the toolbar's tip, its chooser, Choose and Run and Edit Configurations' row
    /// say "(running)" after its name, as an agent is told it, and stop saying it once the run has ended; the toolbar keeps the name alone, and no button on it stands
    /// elsewhere than before the run, during it or after (#3632).</summary>
    private void A_configuration_says_it_is_running_in_the_toolbar_its_chooser_and_Edit_Configurations_while_a_run_of_it_is_up()
    {
        // Hello made a program that runs until stopped, which it never is otherwise.
        Restored();
        Write("Hello/Program.cs", "Console.WriteLine(\"waiting\");\nThread.Sleep(Timeout.Infinite);\n");
        MainWindow window = Keeping();
        TextBlock shown = window.FindControl<TextBlock>("RunConfigName")!;
        Ui.WaitFor(() => shown.Text == "Hello", $"the project's configuration to be chosen: {shown.Text}");
        Button chosen = window.FindControl<Button>("RunConfigButton")!;
        string running = LaunchWords.RunningRow(Passenger.Core.Words.Verbatim("Hello")).Shown;
        Ui.Settle();
        Dictionary<string, Rect> before = Stands();
        try
        {
            Ui.Launched(window, window.RunAsync(), "Hello to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Ui.WordsOf(chosen, ToolTip.TipProperty) == running, () => $"the toolbar's tip to say Hello runs: {Ui.WordsOf(chosen, ToolTip.TipProperty)}");
            Moved("as a program starts");
            Ui.Click(chosen);
            ContextMenu chooser = Assert.IsType<ContextMenu>(window.OpenContextMenu);
            Assert.Equal(["Hello (running)", "Edit Configurations…"], chooser.Items.OfType<MenuItem>().Select(i => i.Header as string));
            chooser.Close();
            Assert.Equal("running", window.Listed(window.Configuration!).State);
            Ui.Run(window, AppActions.ChooseRunConfiguration);
            Assert.Equal("Hello (running)", Assert.IsType<RunOffersPopup>(window.Popup).Selected?.Label.English);
            Ui.Press(window, "ESCAPE");
            Assert.True(window.Perform(AppActions.EditConfigurations));
            RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Ui.Settle();
            string[] texts = [.. dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];
            Assert.True(texts.Contains("Hello (running)"), $"Edit Configurations' row does not say Hello runs: {string.Join(" | ", texts.Take(8))}");
            // The configuration keeps its own name: the words are the row's alone.
            Assert.Equal("Hello", dialog.Chosen?.Name);
            dialog.Close();
            Ui.Settle();
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Hello to stop");
        }
        Ui.WaitFor(() => Ui.WordsOf(chosen, ToolTip.TipProperty) != running, "the toolbar's tip to stop saying Hello runs");
        Moved("as a program ends");
        window.Close();

        Dictionary<string, Rect> Stands() => window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Name is { Length: > 0 } && b.GetVisualAncestors().Any(a => a.Name is "ToolbarStart" or "ToolbarEnd"))
            .ToDictionary(b => b.Name!, b => new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size));

        void Moved(string when)
        {
            Ui.Settle();
            Dictionary<string, Rect> now = Stands();
            string[] moved = [.. before.Where(b => !now.TryGetValue(b.Key, out Rect at) || at != b.Value).Select(b => b.Key)];
            Assert.True(before.Count > 5 && moved.Length == 0, $"The toolbar's {string.Join(", ", moved)} stand elsewhere {when}, of {before.Count} buttons");
        }
    }

    private void A_configuration_added_in_the_dialog_runs_with_what_was_typed_and_is_there_when_the_folder_opens_again()
    {
        SharedHello();
        MainWindow window = Keeping();
        Assert.Equal(["Hello"], Names(window));

        Ui.Click(window.FindControl<Button>("RunConfigButton")!);
        ContextMenu chooser = Assert.IsType<ContextMenu>(window.OpenContextMenu);
        Assert.Equal(["Hello", "Edit Configurations…"], chooser.Items.OfType<MenuItem>().Select(i => (string?)i.Header));
        Ui.Click(chooser.Items.OfType<MenuItem>().Last());
        chooser.Close();
        RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
        Assert.Equal("Hello", dialog.Chosen?.Name);

        Add(dialog);
        Assert.Equal("Unnamed", dialog.Chosen?.Name);
        Assert.True(dialog.NameBox.IsEnabled, "A configuration just added cannot be named");
        Assert.True(dialog.NameBox.IsFocused, "A configuration just added does not have its name ready to type");
        dialog.NameBox.SelectAll();
        dialog.KeyTextInput("Greeting");
        Ui.Settle();
        Type(dialog.ArgumentsBox, "one \"two three\"");
        Type(dialog.WorkingDirectoryBox, "$(ProjectDir)");
        // The variables are a table edited in place: its titles over its rows, saying it has none in their place.
        VariablesEditor variables = dialog.GetVisualDescendants().OfType<VariablesEditor>().First(editor => editor.IsEffectivelyVisible);
        Assert.Single(variables.GetVisualDescendants().OfType<ColumnTitles>());
        Assert.Equal(LaunchWords.NoVariables.Shown, variables.Said);
        Ui.Click(dialog.AddVariableButton);
        (TextBox name, TextBox value) = Assert.Single(dialog.Variables);
        Assert.Empty(variables.Said);
        Type(name, "GREETING");
        Type(value, "Hi");
        Ui.Click(dialog.AddVariableButton);
        Assert.Equal(2, dialog.Variables.Count);
        Ui.Click(variables.GetVisualDescendants().OfType<Button>().Last(remove => Equals(ToolTip.GetTip(remove), LaunchWords.RemoveVariable.Shown)));
        Assert.Equal("GREETING", Assert.Single(dialog.Variables).Name.Text);
        Assert.Equal(["Hello", "Greeting"], dialog.Rows.Select(r => r.Name));
        Ui.Click(dialog.OkButton);
        Ui.Settle();
        Assert.Null(window.RunConfigurationsDialog);
        Assert.Equal(["Hello", "Greeting"], Names(window));
        Assert.Equal("Greeting", window.Configuration?.Name);

        Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the run to end");
        string ran = window.BottomPanel.Run.Document.Snapshot.ToString();
        Assert.True(ran.Contains($"Hi [one|two three] in {project}", StringComparison.Ordinal),
            $"The program did not get the arguments, variable and folder typed into the dialog:\n{ran}");
        window.Close();

        MainWindow again = Keeping();
        try
        {
            Assert.Equal(["Hello", "Greeting"], Names(again));
            Assert.Equal("Greeting", again.Configuration?.Name);
            RunConfiguration kept = again.Configurations[1];
            Assert.Equal(Path.Combine(project, "Hello.csproj"), kept.Project);
            Assert.Equal("one \"two three\"", kept.Arguments);
            Assert.Equal(new Dictionary<string, string> { ["GREETING"] = "Hi" }, kept.Environment);
            Assert.Equal("$(ProjectDir)", kept.WorkingDirectory);
            Assert.False(kept.Generated);
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>Each launch profile is a generated configuration: one with arguments and variables runs with them in the
    /// project's folder, arguments given for one run replacing the profile's; a Docker profile is a container configuration
    /// of its project; and a generated configuration copied is the person's own, the generated one staying as its profile
    /// makes it.</summary>
    private void A_generated_configuration_copied_is_the_persons_own_and_the_generated_one_stays_as_its_launch_profile_makes_it()
    {
        SharedHello();
        Write("Hello/Properties/launchSettings.json", """
            {
              // Comments and trailing commas, as Visual Studio writes them.
              "profiles": {
                "Greet": { "commandName": "Project", "commandLineArgs": "--name \"Ada Lovelace\"", "environmentVariables": { "GREETING": "Hi" }, },
                "Docker": { "commandName": "Docker" }
              }
            }
            """);
        MainWindow window = Keeping();
        try
        {
            Assert.Equal(["Hello: Greet", "Hello: Docker"], Names(window));
            RunConfiguration docker = window.Configurations.Single(c => c.Name == "Hello: Docker");
            Assert.Equal(RunKind.Dockerfile, docker.Kind);
            Assert.Null(window.WhyNotHere(docker));

            // A profile that names no working folder runs in the output folder, as the project sets no RunWorkingDirectory.
            Ui.Launched(window, window.RunAsync(), "the profile's run to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the profile's run to end");
            string profiled = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(profiled.Contains($"Hi [--name|Ada Lovelace] in {Path.Combine(project, "bin", "Debug", TestProjects.Framework)}", StringComparison.Ordinal),
                $"The program did not get its launch profile's arguments and variable in the project's output folder:\n{profiled}");
            Ui.Launched(window, window.RunAsync("one \"two three\""), "the run with arguments of its own to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the run with arguments of its own to end");
            string given = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(given.Contains("Hi [one|two three]", StringComparison.Ordinal), $"The arguments given for one run did not replace the profile's:\n{given}");
            // This project, with a Docker profile and no Dockerfile, cannot make a container, so Profile says so.
            Assert.True(window.SelectConfiguration("Hello: Docker"));
            Assert.Equal("Hello: Docker cannot run: Hello has no Dockerfile", Ui.Await(window.ProfileAsync(), "the profiler's refusal")?.English);
            Assert.True(window.SelectConfiguration("Hello: Greet"));

            Assert.True(window.Perform(AppActions.EditConfigurations));
            RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Assert.Equal("Hello: Greet", dialog.Chosen?.Name);
            Assert.True(dialog.Chosen!.Generated);
            Assert.False(dialog.NameBox.IsEnabled || dialog.ProfileBox.IsEnabled, "A generated configuration's name or launch profile, what links it to its source, can be changed in place");
            Assert.False(dialog.RemoveButton.IsEnabled, "A generated configuration can be removed, though its project makes it again");
            Assert.Equal("--name \"Ada Lovelace\"", dialog.ArgumentsBox.Text);
            Assert.Equal("Greet", dialog.ProfileBox.SelectedItem);

            Ui.Click(dialog.CopyButton);
            Assert.Equal("Hello: Greet (1)", dialog.Chosen?.Name);
            Assert.False(dialog.Chosen!.Generated);
            Assert.True(dialog.ArgumentsBox.IsEnabled, "The copy of a generated configuration cannot be changed");
            Assert.Equal("--name \"Ada Lovelace\"", dialog.ArgumentsBox.Text);
            Type(dialog.ArgumentsBox, "--name Grace");
            Ui.Click(dialog.OkButton);
            Ui.Settle();

            Assert.Equal(["Hello: Greet", "Hello: Docker", "Hello: Greet (1)"], Names(window));
            Assert.Equal("--name \"Ada Lovelace\"", window.Configurations[0].Arguments);
            Assert.Equal("Hello: Greet (1)", window.Configuration?.Name);
            Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the run to end");
            string ran = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(ran.Contains("Hi [--name|Grace] in ", StringComparison.Ordinal), $"The copy did not run with its own arguments and the profile's variable:\n{ran}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A launch profile that names no working folder runs in the project's RunWorkingDirectory, else its output
    /// folder, as every other configuration does, and its program is told the profile's name in DOTNET_LAUNCH_PROFILE; one
    /// that names no arguments gives the program the project's RunArguments, which dotnet watch gives it under Hot Reload,
    /// once. So a program that reads a file of its working folder finds it however it is run.</summary>
    private void A_launch_profile_runs_in_the_projects_RunWorkingDirectory_else_its_output_folder_told_its_name_and_given_RunArguments_when_it_names_none()
    {
        Restored();
        Write("Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>",
            "<RunWorkingDirectory>$(MSBuildProjectDirectory)/data</RunWorkingDirectory>", "<RunArguments>alpha \"beta gamma\"</RunArguments>"));
        Write("Hello/Program.cs", "Console.WriteLine($\"args={string.Join(\"|\", args)}\");\n"
            + "Console.WriteLine($\"cwd={Environment.CurrentDirectory}\");\n"
            + "Console.WriteLine($\"profile={Environment.GetEnvironmentVariable(\"DOTNET_LAUNCH_PROFILE\")}\");\n"
            + "Console.WriteLine($\"marker={File.Exists(\"marker.txt\")}\");\n");
        Write("Hello/data/marker.txt", "here\n");
        Write("Hello/Properties/launchSettings.json", """
            {
              "profiles": {
                "Sample": { "commandName": "Project", "commandLineArgs": "one \"two three\"" },
                "Bare": { "commandName": "Project" }
              }
            }
            """);
        string data = Path.Combine(project, "data");
        MainWindow window = Keeping();
        try
        {
            Assert.Equal(["Hello: Sample", "Hello: Bare"], Names(window));
            Assert.Equal(string.Empty, window.Configurations[0].WorkingDirectory);
            Assert.True(window.SelectConfiguration("Hello: Sample"));
            Said(window, "Hello: Sample", ["args=one|two three", $"cwd={data}", "profile=Sample", "marker=True"]);
            Assert.True(window.SelectConfiguration("Hello: Bare"));
            Said(window, "Hello: Bare", ["args=alpha|beta gamma", $"cwd={data}", "profile=Bare", "marker=True"]);

            window.ApplySettings(window.Settings with { HotReload = true });
            Ui.Launched(window, window.RunAsync(), "Hello: Bare under dotnet watch to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Lines(window).Contains("marker=True"), () => $"Hello: Bare to run under dotnet watch, the Run window saying:\n{Run(window)}", TimeSpan.FromMinutes(2));
            Assert.True(Told(window).SequenceEqual(["args=alpha|beta gamma", $"cwd={data}", "profile=Bare", "marker=True"]),
                $"Under dotnet watch the program was not given the project's RunArguments once, in its RunWorkingDirectory, told its profile:\n{Run(window)}");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "the run under dotnet watch to stop");
            window.ApplySettings(window.Settings with { HotReload = false });

            Write("Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<RunArguments>alpha \"beta gamma\"</RunArguments>"));
            Said(window, "Hello: Bare", ["args=alpha|beta gamma", $"cwd={Path.Combine(project, "bin", "Debug", TestProjects.Framework)}", "profile=Bare", "marker=False"]);
        }
        finally
        {
            if (window.IsRunning)
            {
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => !window.IsRunning, "the run under dotnet watch to stop");
            }
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.Close();
        }

        static void Said(MainWindow window, string name, string[] expected)
        {
            Ui.Launched(window, window.RunAsync(), $"{name} to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, $"{name} to end");
            Assert.True(Told(window).SequenceEqual(expected), $"{name} did not run with what dotnet run gives it, its Run window saying:\n{Run(window)}");
        }

        // The lines the program writes, among the run's own.
        static string[] Told(MainWindow window) =>
            [.. Lines(window).Where(line => ((string[])["args=", "cwd=", "profile=", "marker="]).Any(key => line.StartsWith(key, StringComparison.Ordinal)))];

        static string Run(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

        static string[] Lines(MainWindow window) => Run(window).Split('\n', StringSplitOptions.TrimEntries);
    }

    /// <summary>A library's launch profile that starts a program of its own (Executable) is a configuration of the library's,
    /// its Project profile none, as dotnet run runs no library: Run builds the library and starts the host the profile names
    /// (Hello, built first) with the library's path as $(TargetPath) expands it, in the folder its profile gives.</summary>
    private void A_librarys_launch_profile_starting_a_host_is_a_configuration_that_builds_the_library_and_runs_the_host()
    {
        Restored();
        Write("Plugin/Plugin.csproj", TestProjects.Library());
        Write("Plugin/Plugin.cs", "namespace Plugin;\n\npublic static class Entry\n{\n}\n");
        Write("Plugin/Properties/launchSettings.json", $$"""
            {
              "profiles": {
                "Host": {
                  "commandName": "Executable",
                  "executablePath": "dotnet",
                  "commandLineArgs": "../Hello/bin/Debug/{{TestProjects.Framework}}/Hello.dll $(TargetPath)",
                  "workingDirectory": "$(ProjectDir)"
                },
                "Itself": { "commandName": "Project" }
              }
            }
            """);
        string plugin = PathNames.Canonical(Path.Combine(folder, "Plugin"));
        MainWindow window = Keeping();
        try
        {
            Assert.Equal(["Hello", "Plugin: Host"], Names(window));
            Assert.True(window.SelectConfiguration("Hello"));
            Ui.Launched(window, window.RunAsync(), "Hello to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "Hello to end");
            Assert.True(window.SelectConfiguration("Plugin: Host"));
            Ui.Launched(window, window.RunAsync(), "Plugin: Host to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "Plugin: Host to end");
            string run = window.BottomPanel.Run.Document.Snapshot.ToString();
            string dll = Path.Combine(plugin, "bin", "Debug", TestProjects.Framework, "Plugin.dll");
            Assert.True(File.Exists(dll) && run.Contains($" [{dll}] in {plugin}", StringComparison.Ordinal),
                $"Plugin: Host did not build Plugin and run Hello given it in Plugin's folder ({(File.Exists(dll) ? "built" : "not built")}), its Run window saying:\n{run}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A generated configuration's arguments changed in place, with no copy, are what Run gives the program, and are
    /// there when the folder opens again; its launch profile's environment changed on disk then reaches it while the
    /// arguments stay the person's, the Explorer left as it was, and the dialog marks the arguments alone as changed.</summary>
    private void A_generated_configurations_arguments_changed_in_place_are_run_kept_with_the_folder_and_stay_over_its_launch_profile_as_it_changes()
    {
        SharedHello();
        Write("Hello/Properties/launchSettings.json", Greet("Hi"));
        MainWindow window = Keeping();
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Assert.Equal("Hello: Greet", dialog.Chosen?.Name);
        Assert.True(dialog.Note.EndsWith(". It follows its launch profile as that changes, but a field changed here keeps its own value, saved with this folder.", StringComparison.Ordinal),
            $"Edit Configurations says of a generated configuration \"{dialog.Note}\", not plainly that it follows its launch profile and keeps what is changed here");
        Assert.True(dialog.ArgumentsBox.IsEnabled, "A generated configuration's arguments cannot be changed in place");
        Assert.Empty(dialog.Marked);
        Type(dialog.ArgumentsBox, "--name Grace");
        Assert.Equal(["Program arguments"], dialog.Marked);
        Assert.Equal("Changed here from its launch profile: Program arguments.", dialog.Changes);
        Assert.True(dialog.WriteButton.IsEffectivelyVisible && dialog.ResetButton.IsEffectivelyVisible, "A changed generated configuration offers neither Write to Launch Profile nor Reset");
        Assert.Equal("Reset to Launch Profile", Ui.WordsOf(dialog.ResetButton));
        DialogButtonsTests.Check(dialog);
        Ui.Click(dialog.OkButton);
        Assert.Equal(["Hello: Greet"], Names(window));
        Assert.Equal("--name Grace", window.Configuration?.Arguments);

        Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the run to end");
        string ran = window.BottomPanel.Run.Document.Snapshot.ToString();
        Assert.True(ran.Contains("Hi [--name|Grace] in ", StringComparison.Ordinal), $"The program did not get the arguments changed in place:\n{ran}");
        window.Close();

        MainWindow again = Keeping();
        try
        {
            RunConfiguration kept = Assert.Single(again.Configurations);
            Assert.True(kept.Generated && kept.Arguments == "--name Grace", $"The change in place was not kept with the folder: {kept.Name} runs with {kept.Arguments}");

            again.ExplorerView.Reveal(Path.Combine(project, "Hello.csproj"));
            Ui.Settle();
            ExplorerNode hello = again.ExplorerView.Tree.Rows.First(r => r.Name == "Hello");
            Ui.ClickRow(again, hello);
            Write("Hello/Properties/launchSettings.json", Greet("Hello"));
            Ui.WaitFor(() => again.Configurations[0].Environment.GetValueOrDefault("GREETING") == "Hello", "the launch profile's new variable to reach the configuration");
            Assert.Equal("--name Grace", again.Configurations[0].Arguments);
            Assert.True(again.ExplorerView.Tree.Rows.Contains(hello) && again.ExplorerView.Rows().IsKeyboardFocusWithin && again.ExplorerView.SelectedNodes is [{ Name: "Hello" }],
                "launchSettings.json changed on disk had the Explorer's rows made again, as a project changed does, or took its keys or its choice");
            RunConfigurationsDialog reopened = again.ShowRunConfigurations();
            Assert.Equal(["Program arguments"], reopened.Marked);
            reopened.Close();
            Ui.Settle();

            Ui.Launched(again, again.RunAsync(), "the second run to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => again.Runner.Ended.IsCompleted, "the second run to end");
            string second = again.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(second.Contains("Hello [--name|Grace] in ", StringComparison.Ordinal), $"The program did not get the profile's new variable with the arguments kept:\n{second}");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>A generated configuration no one has changed, its logs and traces turned on as an agent's run turns them on
    /// (<see cref="RunConfigurations.Collect"/>), collects them from then on, kept with the folder over its launch profile.</summary>
    private void A_generated_configurations_logs_and_traces_turned_on_for_an_agent_are_kept_with_the_folder()
    {
        Write("Hello/Properties/launchSettings.json", Greet("Hi"));
        MainWindow window = Keeping();
        Assert.False(Assert.Single(window.Configurations).Telemetry, "A generated configuration collects logs and traces unasked");
        Assert.True(window.Session.Configurations.Collect("Hello: Greet", true));
        Assert.True(Assert.Single(window.Configurations).Telemetry, "Logs and traces turned on for an agent's run left its configuration collecting nothing");
        window.Close();

        MainWindow again = Keeping();
        try
        {
            RunConfiguration kept = Assert.Single(again.Configurations);
            Assert.True(kept.Generated && kept.Telemetry, $"Logs and traces turned on for {kept.Name} were not kept with the folder");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>On Windows Write to Launch Profile into a launchSettings.json another program holds waits for it: while it
    /// is held the status bar says it waits for that file and the dialog never says it was written, and once the program
    /// lets go the arguments are in the profile and the dialog says so.</summary>
    [AvaloniaFact]
    public void Write_to_launch_profile_into_a_file_another_program_holds_says_it_waits_and_written_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string settingsFile = Path.Combine(project, "Properties", "launchSettings.json");
        Write("Hello/Properties/launchSettings.json", Profiles);
        MainWindow window = Keeping();
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Hello: Greet"));
            Type(dialog.ArgumentsBox, "--name \"Grace Hopper\"");
            using (new FileStream(settingsFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Ui.Click(dialog.WriteButton, settle: false);
                Ui.PumpUntil(() => said.Any(s => s.StartsWith("Waiting", StringComparison.Ordinal)) || dialog.Changes.StartsWith("Written", StringComparison.Ordinal),
                    "Write to Launch Profile to say it waits for the held launchSettings.json");
                Assert.Equal(Profiles, File.ReadAllText(settingsFile));
                Assert.False(dialog.Changes.StartsWith("Written", StringComparison.Ordinal), $"The dialog said it wrote the profile while the file was held: {dialog.Changes}");
            }
            Ui.PumpUntil(() => dialog.Changes.StartsWith("Written", StringComparison.Ordinal), "the dialog to say it wrote the profile once launchSettings.json was let go");
            Assert.Equal(["Waiting for launchSettings.json to be saved…"], said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal)));
            Assert.Equal("Written to its launch profile in launchSettings.json: Program arguments.", dialog.Changes);
            Assert.Contains("\"commandLineArgs\": \"--name \\\"Grace Hopper\\\"\"", File.ReadAllText(settingsFile), StringComparison.Ordinal);
            Ui.Click(dialog.OkButton);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Write to Launch Profile puts the arguments and a variable changed in place into the profile, the rest of
    /// launchSettings.json (the other profile, a comment, the spacing) byte for byte, and keeps here what the file has no
    /// place for; Undo takes the write back whole: the file as it was, the changes kept with the folder as they were.</summary>
    private void Write_to_launch_profile_puts_the_changes_into_launchSettings_json_the_rest_as_it_was_and_Undo_takes_it_back()
    {
        string settingsFile = Path.Combine(project, "Properties", "launchSettings.json");
        Write("Hello/Properties/launchSettings.json", Profiles);
        MainWindow window = Keeping();
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Hello: Greet"));
            Type(dialog.ArgumentsBox, "--name \"Grace Hopper\"");
            Ui.Click(dialog.AddVariableButton);
            (TextBox name, TextBox value) = dialog.Variables[^1];
            Type(name, "NEW");
            Type(value, "1");
            dialog.ConsoleBox.IsChecked = true;
            Ui.Settle();
            Assert.Equal(["Program arguments", "Environment variables", "Use external console"], dialog.Marked);
            Assert.True(dialog.WriteButton.IsEffectivelyEnabled, "Write to Launch Profile cannot be used for arguments and a variable");
            Ui.Click(dialog.WriteButton);

            string written = Profiles
                .Replace("\"commandLineArgs\": \"--name Ada\"", "\"commandLineArgs\": \"--name \\\"Grace Hopper\\\"\"", StringComparison.Ordinal)
                .Replace("\"GREETING\": \"Hi\"\n", "\"GREETING\": \"Hi\",\n        \"NEW\": \"1\"\n", StringComparison.Ordinal);
            Assert.Equal(written, File.ReadAllText(settingsFile));
            Assert.Equal("Written to its launch profile in launchSettings.json: Program arguments, Environment variables. "
                + "Kept here, as launchSettings.json has no place for it: Use external console.", dialog.Changes);
            Assert.Equal(["Use external console"], dialog.Marked);
            Ui.Click(dialog.OkButton);
            RunConfiguration greet = window.Configurations.Single(c => c.Name == "Hello: Greet");
            Assert.Equal(("--name \"Grace Hopper\"", "1", ConsoleKind.Terminal), (greet.Arguments, greet.Environment.GetValueOrDefault("NEW"), greet.Console));
            Assert.Equal("--name \"Grace Hopper\"", greet.Source?.Arguments);

            List<string> asked = [];
            window.Confirm = (title, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            window.ExplorerView.Reveal(Path.Combine(project, "Hello.csproj"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Assert.Equal(["Undo Write Hello: Greet to Its Launch Profile? It changes launchSettings.json and the run configuration Hello: Greet."], asked);
            Assert.Equal(Profiles, File.ReadAllText(settingsFile));
            Ui.WaitFor(() => window.Configurations.Single(c => c.Name == "Hello: Greet").Source?.Arguments == "--name Ada", "the configuration to follow launchSettings.json taken back");
            greet = window.Configurations.Single(c => c.Name == "Hello: Greet");
            Assert.True((greet.Arguments, greet.Environment.GetValueOrDefault("NEW"), greet.Console) == ("--name \"Grace Hopper\"", "1", ConsoleKind.Terminal),
                $"Undo did not put the configuration's changes back over its launch profile: {greet.Arguments}, NEW={greet.Environment.GetValueOrDefault("NEW")}, {greet.Console}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A person's own run of several parts is among the solution's in the dialog, and stays there alone once another configuration was saved as a launch profile
    /// from it: the dialog closes, which refuses two of one name (#3952).</summary>
    private void A_run_of_several_parts_is_listed_once_after_another_is_saved_as_a_launch_profile()
    {
        SharedHello();
        Write("Hello/Properties/launchSettings.json", Profiles);
        MainWindow window = Keeping();
        try
        {
            // A command is what a solution's own file can't hold, so the run is kept with the person's.
            RunPart part = new(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Command, Command = "echo one", Name = "One" };
            window.Session.Configurations.SetOwnRuns([new RunConfiguration { Name = "Both", Kind = RunKind.Projects, Starts = [part] }]);
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            string[] listed = [.. dialog.Rows.Select(r => r.Name)];
            Assert.Single(listed, "Both");
            Add(dialog);
            Type(dialog.NameBox, "Hello: Staging");
            Ui.Click(dialog.SaveAsProfileButton);
            Assert.True(dialog.Problem.Length == 0, $"Save as Launch Profile was refused: {dialog.Problem}");
            Assert.Equal(listed.Append("Hello: Staging").Order(StringComparer.Ordinal), dialog.Rows.Select(r => r.Name).Order(StringComparer.Ordinal));
            Ui.Click(dialog.OkButton);
            Assert.True(window.RunConfigurationsDialog is null, $"OK left the dialog open: {dialog.Problem}");
            Assert.Single(Names(window), "Both");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Save as Launch Profile, greyed with why on a generated configuration and a name a profile has, adds one made
    /// in the dialog (its project's name taken off its own) after the profiles of a launchSettings.json, the rest byte for
    /// byte; dotnet run runs it by that name, listed as generated from it, the console and the folder dotnet run names kept
    /// here. Undo in the Explorer takes the profile out, the folder's own configuration back, the keys left there for Redo
    /// to save it again; the folder opened again lists it as generated, the console still kept here.</summary>
    private void Save_as_launch_profile_adds_a_configuration_made_here_to_launchSettings_json_which_dotnet_run_runs_and_Undo_takes_it_back()
    {
        SharedHello();
        string settingsFile = Path.Combine(project, "Properties", "launchSettings.json");
        Write("Hello/Properties/launchSettings.json", Profiles);
        MainWindow window = Keeping();
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Hello: Greet"));
            Ui.Settle();
            Assert.Equal("Save as Launch Profile", Ui.WordsOf(dialog.SaveAsProfileButton));
            Assert.False(dialog.SaveAsProfileButton.IsEnabled, "Save as Launch Profile can be used on a configuration generated from a launch profile");
            Assert.Equal("Hello: Greet is generated from its launch profile already: Write to Launch Profile writes its changes there", Ui.WordsOf(dialog.SaveAsProfileButton, ToolTip.TipProperty));
            Add(dialog);
            Type(dialog.NameBox, "Greet");
            Assert.False(dialog.SaveAsProfileButton.IsEnabled, "Save as Launch Profile can be used on a name a launch profile has already");
            Assert.Equal("Hello's launchSettings.json has a profile named Greet already", Ui.WordsOf(dialog.SaveAsProfileButton, ToolTip.TipProperty));
            Type(dialog.NameBox, "Hello: Staging");
            Type(dialog.ArgumentsBox, "one \"two three\"");
            Type(dialog.WorkingDirectoryBox, RunConfiguration.DotnetRunFolder);
            Ui.Click(dialog.AddVariableButton);
            (TextBox name, TextBox value) = Assert.Single(dialog.Variables);
            Type(name, "GREETING");
            Type(value, "Hi");
            dialog.ConsoleBox.IsChecked = true;
            Ui.Settle();
            Assert.True(dialog.SaveAsProfileButton.IsEffectivelyEnabled, $"Save as Launch Profile cannot be used on a configuration made here: {ToolTip.GetTip(dialog.SaveAsProfileButton)}");
            DialogButtonsTests.Check(dialog);
            Ui.Click(dialog.SaveAsProfileButton);
            Assert.True(dialog.Problem.Length == 0, $"Save as Launch Profile was refused: {dialog.Problem}");

            string written = Profiles.Replace("      \"commandLineArgs\": \"--other\"\n    }\n",
                "      \"commandLineArgs\": \"--other\"\n    },\n    \"Staging\": {\n      \"commandName\": \"Project\",\n      \"commandLineArgs\": \"one \\\"two three\\\"\",\n"
                + "      \"environmentVariables\": {\n        \"GREETING\": \"Hi\"\n      }\n    }\n", StringComparison.Ordinal);
            Assert.Equal(written, File.ReadAllText(settingsFile));
            Assert.Equal(["Hello: Greet", "Hello: Other", "Hello: Staging"], dialog.Rows.Select(r => r.Name));
            Assert.True(dialog.Chosen is { Generated: true, LaunchProfile: "Staging" }, $"The configuration saved is not chosen as generated from its new profile: {dialog.Chosen?.Name}");
            Assert.Equal("Saved as the launch profile Staging in Hello's Properties/launchSettings.json: it is now Hello: Staging, generated from that profile. "
                + "Kept here, as launchSettings.json has no place for it: Working directory, Use external console.", dialog.Changes);
            Assert.Equal(["Working directory", "Use external console"], dialog.Marked);
            Ui.Click(dialog.OkButton);
            Assert.Equal(["Hello: Greet", "Hello: Other", "Hello: Staging"], Names(window));
            Assert.True(window.Configuration is { Name: "Hello: Staging", Generated: true, Console: ConsoleKind.Terminal, Source.Console: ConsoleKind.Internal },
                $"The toolbar's configuration is not the one saved, generated with the console kept here: {window.Configuration?.Name}, {window.Configuration?.Console}");

            ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["run", "--launch-profile", "Staging"], project), limit: TimeSpan.FromMinutes(3).Scaled()),
                "dotnet run of the launch profile saved", TimeSpan.FromMinutes(3));
            Assert.True(ran.Succeeded && ran.Output.Contains($"Hi [one|two three] in {project}", StringComparison.Ordinal),
                $"dotnet run --launch-profile Staging did not run the program with the arguments and variable saved:\n{ran.Output}{ran.Error}");

            List<string> asked = [];
            window.Confirm = (title, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            window.ExplorerView.Reveal(Path.Combine(project, "Hello.csproj"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Heard(window, settingsFile, () => Ui.Run(window, Passenger.Editor.EditorActions.Undo));
            Assert.Equal(["Undo Save Hello: Staging as a Launch Profile? It changes launchSettings.json and the run configuration Hello: Staging."], asked);
            Assert.Equal(Profiles, File.ReadAllText(settingsFile));
            Assert.Equal(["Hello: Greet", "Hello: Other", "Hello: Staging"], Names(window));
            Assert.True(window.Configuration is { Name: "Hello: Staging", Generated: false, Arguments: "one \"two three\"", Console: ConsoleKind.Terminal },
                $"Undo did not bring the folder's own configuration back, chosen: {window.Configuration?.Name}, generated {window.Configuration?.Generated}");
            Assert.True(window.ExplorerView.Rows().IsKeyboardFocusWithin && window.ExplorerView.SelectedNodes is [{ Name: "Hello" }],
                $"Undo, the files read again and the folder watcher's word of launchSettings.json, left the Explorer's keys elsewhere, [{string.Join(", ", window.ExplorerView.SelectedNodes.Select(n => n.Name))}] chosen");

            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Assert.True(File.ReadAllText(settingsFile) == written, $"Redo did not add the profile again: {window.Status} ({string.Join(" | ", asked)})");
            Assert.True(window.Configuration is { Name: "Hello: Staging", Generated: true, Console: ConsoleKind.Terminal },
                $"Redo did not save the configuration as its launch profile again: {window.Configuration?.Name}, generated {window.Configuration?.Generated}");
        }
        finally
        {
            window.Close();
        }

        MainWindow again = Keeping();
        try
        {
            Assert.Equal(["Hello: Greet", "Hello: Other", "Hello: Staging"], Names(again));
            RunConfiguration kept = again.Configurations[^1];
            Assert.True(kept is { Generated: true, LaunchProfile: "Staging", Console: ConsoleKind.Terminal, Arguments: "one \"two three\"" },
                $"The folder opened again does not list the configuration as generated from its profile with the console kept here: {kept.Name}, {kept.Console}");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>Save as Launch Profile in a project with no launchSettings.json makes the file as dotnet new does, its schema
    /// then its profiles, which dotnet run runs by the profile's name; the project then runs only as that profile, its
    /// building first kept here. Undo takes the file and the folder made for it away, the folder's own configuration back;
    /// Redo makes them again, and the folder opened again lists it as generated, still not built first.</summary>
    private void Save_as_launch_profile_in_a_project_with_no_launchSettings_json_makes_it_as_dotnet_new_does_and_Undo_takes_it_away()
    {
        SharedHello();
        string properties = Path.Combine(project, "Properties");
        string settingsFile = Path.Combine(properties, "launchSettings.json");
        MainWindow window = Keeping();
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Add(dialog);
            Type(dialog.NameBox, "Greeting");
            Type(dialog.ArgumentsBox, "--name Grace");
            Type(dialog.WorkingDirectoryBox, RunConfiguration.DotnetRunFolder);
            Ui.Click(dialog.AddVariableButton);
            (TextBox name, TextBox value) = Assert.Single(dialog.Variables);
            Type(name, "GREETING");
            Type(value, "Hi");
            dialog.BuildBox.IsChecked = false;
            Ui.Settle();
            Ui.Click(dialog.SaveAsProfileButton);
            Assert.True(dialog.Problem.Length == 0, $"Save as Launch Profile was refused: {dialog.Problem}");

            Assert.Equal("{\n  \"$schema\": \"https://json.schemastore.org/launchsettings.json\",\n  \"profiles\": {\n    \"Greeting\": {\n      \"commandName\": \"Project\",\n"
                + "      \"commandLineArgs\": \"--name Grace\",\n      \"environmentVariables\": {\n        \"GREETING\": \"Hi\"\n      }\n    }\n  }\n}\n",
                File.Exists(settingsFile) ? File.ReadAllText(settingsFile) : "no file");
            Assert.Equal("Saved as the launch profile Greeting in Hello's Properties/launchSettings.json, made for it: it is now Hello: Greeting, generated from that profile. "
                + "Kept here, as launchSettings.json has no place for it: Working directory, Before launch.", dialog.Changes);
            // A project one of whose profiles runs it is listed by its profiles alone.
            Assert.Equal(["Hello: Greeting"], dialog.Rows.Select(r => r.Name));
            Ui.Click(dialog.OkButton);
            Assert.True(window.Configuration is { Name: "Hello: Greeting", Generated: true, BuildBeforeLaunch: false },
                $"The toolbar's configuration is not the one saved, generated, not built first: {window.Configuration?.Name}, {window.Configuration?.BuildBeforeLaunch}");

            ChildResult ran = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["run", "--launch-profile", "Greeting"], project), limit: TimeSpan.FromMinutes(3).Scaled()),
                "dotnet run of the launch profile saved", TimeSpan.FromMinutes(3));
            Assert.True(ran.Succeeded && ran.Output.Contains($"Hi [--name|Grace] in {project}", StringComparison.Ordinal),
                $"dotnet run --launch-profile Greeting did not run the program with the arguments and variable saved:\n{ran.Output}{ran.Error}");

            List<string> asked = [];
            window.Confirm = (title, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            window.ExplorerView.Reveal(Path.Combine(project, "Hello.csproj"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Assert.Equal(["Undo Save Greeting as a Launch Profile? It changes the Properties folder and the run configuration Greeting, and deletes launchSettings.json."], asked);
            Assert.False(File.Exists(settingsFile) || Directory.Exists(properties), "Undo left launchSettings.json or the Properties folder made for it");
            Assert.Equal(["Hello", "Greeting"], Names(window));
            Assert.True(window.Configuration is { Name: "Greeting", Generated: false, BuildBeforeLaunch: false },
                $"Undo did not bring the folder's own configuration back, chosen: {window.Configuration?.Name}");

            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Ui.Run(window, Passenger.Editor.EditorActions.Redo);
            Assert.True(File.Exists(settingsFile), $"Redo did not make launchSettings.json again: {window.Status} ({string.Join(" | ", asked)})");
            Assert.Equal(["Hello: Greeting"], Names(window));
        }
        finally
        {
            window.Close();
        }

        MainWindow again = Keeping();
        try
        {
            RunConfiguration kept = Assert.Single(again.Configurations);
            Assert.True(kept is { Name: "Hello: Greeting", Generated: true, BuildBeforeLaunch: false, Arguments: "--name Grace" },
                $"The folder opened again does not list the configuration as generated from its profile, not built first: {kept.Name}, {kept.BuildBeforeLaunch}");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>Save as Launch Profile in a project with no launchSettings.json follows the file and folder it makes as it
    /// makes them, not when the folder's watcher hears of them: with the watcher stopped, Go to File finds the file.</summary>
    private void Save_as_launch_profile_making_launchSettings_json_follows_it_without_the_folders_watcher()
    {
        string settingsFile = Path.Combine("Hello", "Properties", "launchSettings.json");
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("Hello", "Program.cs")), "Go to File's index of the folder");
            window.FolderWatcher!.Dispose();
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Add(dialog);
            Type(dialog.NameBox, "Greeting");
            Ui.Click(dialog.SaveAsProfileButton);
            Assert.True(dialog.Problem.Length == 0, $"Save as Launch Profile was refused: {dialog.Problem}");
            Assert.True(File.Exists(Path.Combine(folder, settingsFile)), "Save as Launch Profile made no launchSettings.json");
            Ui.Click(dialog.OkButton);
            Ui.WaitFor(() => window.FileIndex.Files.Contains(settingsFile),
                () => $"Go to File to find the launchSettings.json Save as Launch Profile made, which only the folder's watcher would otherwise tell it of; it has {string.Join(", ", window.FileIndex.Files)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What the configurations are read from reaches them where the solution's projects stay as they were, each model
    /// keeping what it made: a compose file Passenger adds to the solution, its watcher silent; a launch profile among
    /// changes the watcher lost; and one another program writes at once with the solution, or with an import no project
    /// reads, so none is evaluated again.</summary>
    private void A_compose_file_and_a_launch_profile_that_come_while_the_solutions_projects_stay_as_they_were_reach_the_configurations()
    {
        const string Project = "  <Project Path=\"Hello/Hello.csproj\" />\n";
        Write("Hello.slnx", $"<Solution>\n{Project}</Solution>\n");
        Write("Unread.props", "<Project>\n</Project>\n");
        Write("Hello/Properties/launchSettings.json", Greet("Hi"));
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => window.Session.Models.IsComplete && Greeted("Hi"), () => $"Hello evaluated with its launch profile's configuration: {Listed()}", TimeSpan.FromMinutes(1));
            Ui.Settle();
            using (window.FolderWatcher!.Deaf())
            {
                Write("compose.yaml", "services:\n  db:\n    image: postgres\n");
                Write("Hello.slnx", $"<Solution>\n  <Folder Name=\"/Solution Items/\">\n    <File Path=\"compose.yaml\" />\n  </Folder>\n{Project}</Solution>\n");
                window.ReloadSolution();
                Ui.WaitFor(() => Greeted("Hi") && window.Configurations.Any(c => c.Kind == RunKind.Compose), () => $"the compose file added to the solution to have a configuration: {Listed()}");

                Write("Hello/Properties/launchSettings.json", Greet("Lost"));
                window.FolderWatcher.Fail(PathNames.Canonical(folder), new InternalBufferOverflowException("Too many changes at once in the folder"));
                Ui.WaitFor(() => Greeted("Lost"), () => $"the launch profile written among the changes the watcher lost: {Listed()}");
            }
            Ui.Settle();
            Write("Hello/Properties/launchSettings.json", Greet("Hello"));
            Write("Hello.slnx", $"<Solution>\n{Project}</Solution>\n");
            Ui.WaitFor(() => Greeted("Hello"), () => $"the launch profile written with the solution to reach its configuration: {Listed()}");
            Ui.Settle();
            Write("Hello/Properties/launchSettings.json", Greet("Hey"));
            Write("Unread.props", "<Project>\n  <PropertyGroup>\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n</Project>\n");
            Ui.WaitFor(() => Greeted("Hey"), () => $"the launch profile written with an import no project reads to reach its configuration: {Listed()}");
        }
        finally
        {
            window.Close();
        }

        bool Greeted(string greeting) => window.Configurations.Any(c => c.Kind == RunKind.Project && c.Environment.GetValueOrDefault("GREETING") == greeting);

        string Listed() => string.Join(", ", window.Configurations.Select(c => $"{c.Name} [{c.Environment.GetValueOrDefault("GREETING")}]"));
    }

    /// <summary>A file-based program's launch profiles, in its app.run.json, changed on disk reach its run configuration as
    /// a launchSettings.json's do, the Explorer left as it was.</summary>
    private void A_file_based_programs_run_json_changed_on_disk_reaches_its_run_configuration()
    {
        TestFolders.Delete(folder);
        folder = TestFolders.Create("program-");
        Write("app.cs", "#!/usr/bin/env dotnet\n#:property PublishAot=false\nConsole.WriteLine(Environment.GetEnvironmentVariable(\"GREETING\"));\n");
        Write("app.run.json", Greet("Hi"));
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => window.Configurations is [{ Name: "app: Greet" } greet] && greet.Environment.GetValueOrDefault("GREETING") == "Hi",
                "app.cs to be a program with its app.run.json profile's configuration", TimeSpan.FromMinutes(1));
            // As a batch of evaluations makes the list again: from the launch files as kept, each looked at again apart.
            int asked = FileLook.AskedOnThisThread;
            window.Session.Configurations.ConfigureAsKept(window.Session.Projects);
            Assert.True(FileLook.AskedOnThisThread == asked, $"Making the run configurations again asked the disk of {FileLook.AskedOnThisThread - asked} launch "
                + "files on the window's thread: every batch of evaluations reads every project's launch settings there");
            Ui.Settle();
            Assert.True(window.Configurations is [{ Name: "app: Greet" }], $"The configurations made again from the launch files as kept are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            List<ExplorerNode> rows = [.. window.ExplorerView.Tree.Rows];
            Write("app.run.json", Greet("Hello"));
            Ui.WaitFor(() => window.Configurations is [{ Name: "app: Greet" } greet] && greet.Environment.GetValueOrDefault("GREETING") == "Hello",
                "the profile's new variable, written in app.run.json on disk, to reach the configuration");
            Assert.True(window.ExplorerView.Tree.Rows.SequenceEqual(rows, ReferenceEqualityComparer.Instance), "app.run.json changed on disk had the Explorer's rows made again");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Reset to Launch Profile puts a generated configuration changed in place back as its profile makes it, and
    /// the folder opened again has no change kept for it.</summary>
    private void Reset_to_launch_profile_puts_a_changed_configuration_back_as_its_profile_makes_it_for_good()
    {
        Write("Hello/Properties/launchSettings.json", Greet("Hi"));
        MainWindow window = Keeping();
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Type(dialog.ArgumentsBox, "--name Grace");
        dialog.BuildBox.IsChecked = false;
        Ui.Settle();
        Ui.Click(dialog.OkButton);
        Assert.Equal(("--name Grace", false), (window.Configuration?.Arguments, window.Configuration?.BuildBeforeLaunch));

        dialog = window.ShowRunConfigurations();
        Assert.Equal(["Program arguments", "Before launch"], dialog.Marked);
        Ui.Click(dialog.ResetButton);
        Assert.Empty(dialog.Marked);
        Assert.Equal(("--name Ada", true), (dialog.ArgumentsBox.Text, dialog.BuildBox.IsChecked == true));
        Assert.False(dialog.ResetButton.IsEffectivelyVisible, "Reset to Launch Profile is offered for a configuration as its profile makes it");
        Ui.Click(dialog.OkButton);
        Assert.Equal(("--name Ada", true), (window.Configuration?.Arguments, window.Configuration?.BuildBeforeLaunch));
        window.Close();

        MainWindow again = Keeping();
        try
        {
            RunConfiguration reset = Assert.Single(again.Configurations);
            Assert.True(reset.Source is null && reset.Arguments == "--name Ada", $"The configuration reset to its profile opened again with {reset.Arguments}");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>A runConfigurations.json an older Passenger wrote, with a copy the person made of a generated configuration,
    /// opens as it was; changing the generated one in place leaves the copy in the file as it stood.</summary>
    private void An_older_runConfigurations_json_opens_as_it_was_and_keeps_the_persons_copies_as_they_stand()
    {
        Write("Hello/Properties/launchSettings.json", Greet("Hi"));
        JsonArray copies = [new JsonObject
        {
            ["name"] = "Hello: Greet (1)", ["kind"] = "Project", ["project"] = "Hello/Hello.csproj", ["framework"] = "", ["launchProfile"] = "Greet", ["program"] = "",
            ["arguments"] = "--name Grace", ["environment"] = new JsonObject { ["GREETING"] = "Hey" }, ["workingDirectory"] = "$(ProjectDir)",
            ["buildBeforeLaunch"] = true, ["console"] = "Internal", ["launchBrowser"] = false, ["browserUrl"] = "",
        }];
        string file = Path.Combine(ProjectState.FolderOf(settings, PathNames.Canonical(folder)), "runConfigurations.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, new JsonObject { ["version"] = 2, ["configurations"] = copies.DeepClone(), ["selected"] = "Hello: Greet (1)" }.ToJsonString());

        MainWindow window = Keeping();
        try
        {
            Assert.Equal(["Hello: Greet", "Hello: Greet (1)"], Names(window));
            Assert.Equal("Hello: Greet (1)", window.Configuration?.Name);
            RunConfiguration copy = window.Configurations[1];
            Assert.Equal(("--name Grace", "Hey", false), (copy.Arguments, copy.Environment["GREETING"], copy.Generated));
            Assert.True(window.Configurations[0] is { Source: null, Arguments: "--name Ada" }, "The generated configuration of an older file opened changed");

            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Hello: Greet"));
            Type(dialog.ArgumentsBox, "--name Ada --loud");
            Ui.Click(dialog.OkButton);
        }
        finally
        {
            window.Close();
        }
        JsonObject kept = (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;
        Assert.Equal(3, (int)kept["version"]!);
        JsonObject keptCopy = kept["configurations"]!.AsArray().Single()!.AsObject();
        Assert.True(copies[0]!.AsObject().All(p => JsonNode.DeepEquals(p.Value, keptCopy[p.Key])),
            $"The person's copy changed as the generated configuration was changed in place:\n{keptCopy.ToJsonString()}");
        Assert.Equal("--name Ada --loud", (string?)kept["edits"]?["Hello: Greet"]?["arguments"]);
    }

    /// <summary>Hello's launchSettings.json with one profile, Greet, as dotnet new writes one: its arguments and GREETING.</summary>
    private static string Greet(string greeting) =>
        $"{{\n  \"profiles\": {{\n    \"Greet\": {{\n      \"commandName\": \"Project\",\n      \"commandLineArgs\": \"--name Ada\",\n"
        + $"      \"environmentVariables\": {{\n        \"GREETING\": \"{greeting}\"\n      }}\n    }}\n  }}\n}}\n";

    /// <summary>A launchSettings.json of two profiles with a comment and spacing of its own, which a write to one keeps.</summary>
    private const string Profiles = """
        {
          // Kept as written.
          "profiles": {
            "Greet": {
              "commandName": "Project",
              "commandLineArgs": "--name Ada",
              "environmentVariables": {
                "GREETING": "Hi"
              }
            },
            "Other": {
              "commandName":   "Project",
              "commandLineArgs": "--other"
            }
          }
        }

        """;

    /// <summary>Use external console, chosen in the dialog for a copy of the generated configuration (whose own stays the
    /// Run window's), runs the program in a tab of the Terminal window named for the configuration, and is still chosen when
    /// the folder opens again.</summary>
    private void Use_external_console_chosen_in_the_dialog_runs_the_program_in_the_terminal_and_is_kept_with_the_configuration()
    {
        SharedHello();
        MainWindow window = Keeping();
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Assert.Equal("Hello", dialog.Chosen?.Name);
        Assert.False(dialog.ConsoleBox.IsChecked == true, "A generated configuration runs in the terminal");
        Ui.Click(dialog.CopyButton);
        Assert.True(dialog.ConsoleBox.IsEnabled, "The copy of a generated configuration cannot choose its console");
        Type(dialog.NameBox, "Hello in the terminal");
        Type(dialog.ArgumentsBox, "one");
        dialog.ConsoleBox.IsChecked = true;
        Ui.Settle();
        Ui.Click(dialog.OkButton);
        Ui.Settle();
        Assert.Equal(ConsoleKind.Internal, window.Configurations[0].Console);
        Assert.Equal(ConsoleKind.Terminal, window.Configuration?.Console);

        Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(2));
        TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
        Assert.Equal("Hello in the terminal", window.TerminalPanel.ActiveTab?.Name);
        Ui.WaitFor(() => run.Ended.IsCompleted, "the run to end");
        // Rows the terminal wrapped joined again, as a copy of them reads.
        string shown = string.Concat(run.Session.Screen.Scrollback.Concat(run.Session.Screen.Lines).Select(l => l.Text() + (l.Wrapped ? string.Empty : "\n")));
        Assert.True(shown.Contains($" [one] in {project}", StringComparison.Ordinal) && shown.Contains("Process finished with exit code 0.", StringComparison.Ordinal),
            $"The program did not run in the terminal with the configuration's arguments and folder:\n{shown}");
        Assert.Equal("Hello in the terminal ended with exit code 0", window.Status);
        window.Close();

        MainWindow again = Keeping();
        try
        {
            Assert.Equal(ConsoleKind.Terminal, again.Configuration?.Console);
            RunConfigurationsDialog reopened = again.ShowRunConfigurations();
            Assert.Equal("Hello in the terminal", reopened.Chosen?.Name);
            Assert.True(reopened.ConsoleBox.IsChecked == true, "Use external console was not kept with the configuration");
            reopened.Close();
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>A program drawing with Spectre.Console, itself or through a library it references, is generated running in
    /// the terminal, Edit Configurations saying why, since through the Run window's pipe its colours, live output and
    /// prompts show as plain text or refuse; one of its launch profiles does too, Hello beside it keeps the Run window, and
    /// Use external console turned off is kept with the folder over the default.</summary>
    private void A_program_drawing_with_a_terminal_package_is_generated_running_in_the_terminal_and_the_person_may_turn_it_off()
    {
        Write("Shop/Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"Spectre.Console\" Version=\"0.57.2\" />\n  </ItemGroup>\n"));
        Write("Shop/Program.cs", "System.Console.WriteLine(\"shop\");\n");
        Write("Shop/Properties/launchSettings.json", "{ \"profiles\": { \"Shop\": { \"commandName\": \"Project\" } } }\n");
        Write("Lib/Lib.csproj", TestProjects.Library().With("  <ItemGroup>\n    <PackageReference Include=\"Spectre.Console.Cli\" Version=\"0.57.2\" />\n  </ItemGroup>\n"));
        Write("Tool/Tool.csproj", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        Write("Tool/Program.cs", "System.Console.WriteLine(\"tool\");\n");
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"Hello/Hello.csproj\" />\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"Tool/Tool.csproj\" />\n</Solution>\n");
        MainWindow window = Keeping();
        Ui.WaitFor(() => Names(window) is ["Hello", "Shop: Shop", "Tool"] && window.Configurations.Any(c => c.Console == ConsoleKind.Terminal),
            () => $"Hello's, Shop's profile's and Tool's configurations, a drawing one in the terminal: {string.Join(", ", window.Configurations.Select(c => $"{c.Name} ({c.Console})"))}");
        Assert.Equal([ConsoleKind.Internal, ConsoleKind.Terminal, ConsoleKind.Terminal], window.Configurations.Select(c => c.Console));
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Assert.True(dialog.Choose("Tool"));
        Ui.Settle();
        Assert.True(dialog.ConsoleBox.IsChecked == true, "A program drawing with Spectre.Console through its library is not run in the terminal, so its prompts refuse");
        Assert.Contains("It runs in the terminal: Tool draws with Spectre.Console.Cli", dialog.Note, StringComparison.Ordinal);
        Assert.True(dialog.Choose("Shop: Shop"));
        Ui.Settle();
        Assert.Contains("Shop draws with Spectre.Console,", dialog.Note, StringComparison.Ordinal);
        dialog.ConsoleBox.IsChecked = false;
        Ui.Settle();
        Assert.DoesNotContain("draws with", dialog.Note, StringComparison.Ordinal);
        Ui.Click(dialog.OkButton);
        Ui.Settle();
        Assert.Equal(ConsoleKind.Internal, window.Configurations.Single(c => c.Name == "Shop: Shop").Console);
        window.Close();

        MainWindow again = Keeping();
        try
        {
            Ui.WaitFor(() => Names(again) is ["Hello", "Shop: Shop", "Tool"] && again.Configurations[2].Console == ConsoleKind.Terminal,
                () => $"the configurations again: {string.Join(", ", again.Configurations.Select(c => $"{c.Name} ({c.Console})"))}");
            Assert.True(again.Configurations[1].Console == ConsoleKind.Internal, "Use external console turned off for a drawing program was not kept with the folder");
        }
        finally
        {
            again.Close();
        }
    }

    /// <summary>Open browser, After launch: a launch profile's launchBrowser shows ticked with the URL its launchUrl and
    /// applicationUrl make, and opens that URL once the program listens; turned off in a copy, the copy opens none.</summary>
    private void A_launch_profiles_browser_shows_under_open_browser_and_a_copy_with_it_turned_off_opens_none()
    {
        Restored();
        // The port held until each run's program, waiting at a gate, is let listen there; it listens until let go.
        using HeldPort held = new();
        int port = held.Port;
        string gates = TestFolders.Create("gates-");
        string listen = Path.Combine(gates, "listen");
        string done = Path.Combine(gates, "done");
        Write("Hello/Program.cs", "using System.Net;\nusing System.Net.Sockets;\n\n"
            + $"while (!File.Exists(@\"{listen}\"))\n{{\n    Thread.Sleep(20);\n}}\n"
            + "TcpListener listener = new(IPAddress.Loopback, int.Parse(Environment.GetEnvironmentVariable(\"PORT\")!));\n"
            + $"listener.Start();\nConsole.WriteLine(\"Listening\");\nwhile (!File.Exists(@\"{done}\"))\n{{\n    Thread.Sleep(20);\n}}\n");
        Write("Hello/Properties/launchSettings.json", "{ \"profiles\": { \"Serve\": { \"commandName\": \"Project\", \"launchBrowser\": true, \"launchUrl\": \"status\", "
            + $"\"applicationUrl\": \"http://127.0.0.1:{port}\", \"environmentVariables\": {{ \"PORT\": \"{port}\" }} }} }} }}");
        MainWindow window = Keeping();
        try
        {
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.Equal("Hello: Serve", dialog.Chosen?.Name);
            Assert.True(dialog.BrowserBox.IsChecked == true, "The launch profile's launchBrowser does not show as Open browser after launch");
            Assert.Equal($"http://127.0.0.1:{port}/status", dialog.BrowserUrlBox.Text);
            Ui.Click(dialog.CopyButton);
            Assert.True(dialog.BrowserBox.IsEnabled, "The copy of a generated configuration cannot turn its browser off");
            dialog.BrowserBox.IsChecked = false;
            Ui.Settle();
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Assert.Equal("Hello: Serve (1)", window.Configuration?.Name);
            Assert.False(window.Configuration!.LaunchBrowser);

            Ui.Launched(window, window.RunAsync(), "the copy's run to start", TimeSpan.FromMinutes(2));
            held.LetGo(listen);
            Ui.WaitFor(() => window.BottomPanel.Run.Document.Snapshot.ToString().Contains("Listening", StringComparison.Ordinal), "the copy's program to listen");
            Ui.Hold(TimeSpan.FromSeconds(1.5), "the copy's program listening: no browser is to open meanwhile");
            File.WriteAllText(done, string.Empty);
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the copy's run to end");
            Assert.Empty(window.Browsed);

            File.Delete(done);
            held.Hold(listen);
            Assert.True(window.SelectConfiguration("Hello: Serve"));
            Ui.Launched(window, window.RunAsync(), "the profile's run to start", TimeSpan.FromMinutes(2));
            held.LetGo(listen);
            Ui.WaitFor(() => window.Browsed.Count > 0, "the browser to open once the program listens", TimeSpan.FromSeconds(60));
            Assert.Equal([$"http://127.0.0.1:{port}/status"], window.Browsed.Select(u => u.AbsoluteUri));
            File.WriteAllText(done, string.Empty);
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the profile's run to end");
        }
        finally
        {
            // A program a failure left listening ends; one still waiting to listen ends with the window.
            File.WriteAllText(done, string.Empty);
            window.Close();
        }
    }

    /// <summary>Browser: a web app's page opens once its program listens in the system's default browser, starting no
    /// program; in the browser program Settings | Run | Browser names, with that line's arguments before the page's address;
    /// and in the one its run configuration names in Edit Configurations, over Settings'.</summary>
    private void A_web_apps_page_opens_in_the_browser_Settings_names_with_its_arguments_and_in_its_run_configurations_own_over_it()
    {
        Restored();
        using HeldPort held = new();
        int port = held.Port;
        string gates = TestFolders.Create("gates-");
        string listen = Path.Combine(gates, "listen");
        string done = Path.Combine(gates, "done");
        Write("Hello/Program.cs", "using System.Net;\nusing System.Net.Sockets;\n\n"
            + $"while (!File.Exists(@\"{listen}\"))\n{{\n    Thread.Sleep(20);\n}}\n"
            + "TcpListener listener = new(IPAddress.Loopback, int.Parse(Environment.GetEnvironmentVariable(\"PORT\")!));\n"
            + $"listener.Start();\nConsole.WriteLine(\"Listening\");\nwhile (!File.Exists(@\"{done}\"))\n{{\n    Thread.Sleep(20);\n}}\n");
        Write("Hello/Properties/launchSettings.json", "{ \"profiles\": { \"Serve\": { \"commandName\": \"Project\", \"launchBrowser\": true, \"launchUrl\": \"status\", "
            + $"\"applicationUrl\": \"http://127.0.0.1:{port}\", \"environmentVariables\": {{ \"PORT\": \"{port}\" }} }} }} }}");
        string page = $"http://127.0.0.1:{port}/status";
        string browsers = TestFolders.Create("browsers-");
        (string settingsBrowser, string settingsRecord) = Browser(browsers, "settings-browser");
        (string ownBrowser, string ownRecord) = Browser(browsers, "own-browser");
        // Seen, as a window nobody sees starts no browser program.
        MainWindow window = Keeping(unseen: false);
        try
        {
            Served();
            Assert.Equal([page], window.Browsed.Select(u => u.AbsoluteUri));
            Assert.True(window.BrowsersStarted.Count == 0, $"With no browser named, the page opened in a program: {string.Join(", ", window.BrowsersStarted)}");

            window.ApplySettings(window.Settings with { Browser = $"\"{settingsBrowser}\" --incognito --lang=fr" });
            Served();
            Assert.Equal(["--incognito", "--lang=fr", page], Said(settingsRecord, "the browser Settings names"));

            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.Equal("Hello: Serve", dialog.Chosen?.Name);
            Assert.True(dialog.BrowserLineBox.IsEffectivelyVisible, "Edit Configurations shows no Browser for a web app's configuration");
            Assert.Equal($"\"{settingsBrowser}\" --incognito --lang=fr, from {PageBrowsers.SettingPlace.English}", dialog.BrowserLineBox.PlaceholderText);
            Type(dialog.BrowserLineBox, $"\"{ownBrowser}\" --new-window");
            Assert.Contains("Browser", dialog.Marked);
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Assert.Equal($"\"{ownBrowser}\" --new-window", window.Configuration?.Browser);
            File.Delete(settingsRecord);
            Served();
            Assert.Equal(["--new-window", page], Said(ownRecord, "the browser the run configuration names"));
            Assert.False(File.Exists(settingsRecord), "The browser Settings names opened the page though the run configuration names its own");
            Assert.Equal([page, page, page], window.Browsed.Select(u => u.AbsoluteUri));
        }
        finally
        {
            // A program a failure left listening ends; one still waiting to listen ends with the window.
            File.WriteAllText(done, string.Empty);
            window.Close();
            TestFolders.Delete(browsers);
        }

        // A run of the chosen configuration that opens its page once it listens, then ends.
        void Served()
        {
            int before = window.Browsed.Count;
            File.Delete(done);
            held.Hold(listen);
            Ui.Launched(window, window.RunAsync(), "the site's run to start", TimeSpan.FromMinutes(2));
            held.LetGo(listen);
            Ui.WaitFor(() => window.Browsed.Count > before, "the page to open once the site listens", TimeSpan.FromSeconds(60));
            File.WriteAllText(done, string.Empty);
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the site's run to end");
        }

        // The words a stand-in browser was started with, once it has written them.
        static IReadOnlyList<string> Said(string record, string browser)
        {
            Ui.WaitFor(() => File.Exists(record), $"{browser} to start with the page", TimeSpan.FromSeconds(30));
            string[] lines = File.ReadAllLines(record);
            // A batch file's %* is the line cmd.exe was given, a word quoted where cmd needs it to be.
            return OperatingSystem.IsWindows() ? [.. CommandLine.Split(lines[0])] : lines;
        }
    }

    /// <summary>A stand-in browser that writes the words it was started with to its record, a line each (a line of them on
    /// Windows), and ends, as a browser already running hands its page over: its program and its record.</summary>
    private static (string Program, string Record) Browser(string folder, string name)
    {
        string record = Path.Combine(folder, $"{name}.txt");
        string program = TestFolders.StandIn(folder, name, $"echo %*> \"{record}.part\"\r\nmove /y \"{record}.part\" \"{record}\" > nul",
            $"for word in \"$@\"; do printf '%s\\n' \"$word\"; done > '{record}.part' && mv '{record}.part' '{record}'");
        return (program, record);
    }

    private MainWindow A_configuration_removed_in_the_dialog_is_gone_from_the_toolbar_and_the_folder(MainWindow window)
    {
        try
        {
            window.SetConfigurations(
            [
                new RunConfiguration { Name = "First", Project = Path.Combine(project, "Hello.csproj"), Arguments = "1" },
                new RunConfiguration { Name = "Second", Project = Path.Combine(project, "Hello.csproj"), Arguments = "2" },
            ], "Second");
            Assert.Equal(["Hello", "First", "Second"], Names(window));

            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.Equal("Second", dialog.Chosen?.Name);
            Assert.True(dialog.Choose("First"));
            Ui.Click(dialog.RemoveButton);
            Assert.Equal(["Hello", "Second"], dialog.Rows.Select(r => r.Name));
            Assert.Equal("Second", dialog.Chosen?.Name);
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Assert.Equal(["Hello", "Second"], Names(window));
        }
        finally
        {
            window.Close();
        }

        MainWindow again = Keeping();
        try
        {
            Assert.Equal(["Hello", "Second"], Names(again));
            return again;
        }
        catch
        {
            again.Close();
            throw;
        }
    }

    private void A_compose_files_read_error_is_said_of_its_own_configuration_alone()
    {
        Write("Hello/Hello.csproj", TestProjects.Library());
        MainWindow window = Keeping();
        window.SetConfigurations([.. ((string[])["Good", "Bad"]).Select(name => new RunConfiguration { Name = name, Kind = RunKind.Compose, ComposeFiles = [Path.Combine(folder, $"{name}.yaml")] })], "Good");
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously), asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Passenger.App.Containers.ComposeService service = new("api", null, null, null, new Dictionary<string, string>(), "api", [], new Dictionary<string, string>(), false, []);
        dialog.ReadServices = async (configuration, _) =>
        {
            if (configuration.Name == "Good")
            {
                return [(service, null, false)];
            }
            asked.SetResult();
            await answer.Task;
            throw new Passenger.App.Containers.ContainerCommandException(Words.Verbatim("no such file"));
        };
        // Chosen as the dialog opens, it is read with no row chosen anew.
        Assert.Equal("Good", dialog.Chosen?.Name);
        Ui.WaitFor(() => dialog.ServicesTable.Rows.Count == 1, () => $"Good's services read: {dialog.ServicesTable.Said}");
        Assert.True(dialog.Choose("Bad"));
        Ui.PumpUntil(() => asked.Task.IsCompleted, "Bad's services asked for");
        Assert.True(dialog.Choose("Good"));
        answer.SetResult();
        Ui.Settle();
        Assert.True(dialog.ServicesTable.Rows.Count == 1, $"Good's services gave way to what came of Bad's: {dialog.ServicesTable.Said}");
        dialog.Close();
        window.Close();
    }

    private void A_compose_configuration_added_in_the_dialog_shows_its_kinds_page_and_is_kept_with_its_files_and_choices()
    {
        Write("compose.yaml", $"services:\n  web:\n    image: {SupportedVersions.Images.Containers.Busybox}\n");
        Write("compose.override.yaml", "services:\n  web:\n    environment: { A: \"1\" }\n");
        MainWindow window = Keeping();
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Ui.Click(dialog.AddButton);
        Ui.Click(dialog.AddMenu!.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Docker Compose"));
        Assert.Equal("Docker Compose", dialog.KindText.Text);
        Assert.True(dialog.ComposeFilesBox.IsEffectivelyVisible && dialog.ModeBox.IsEffectivelyVisible && dialog.KeepBackingBox.IsEffectivelyVisible, "The Compose page is not shown");
        Assert.False(dialog.ProgramBox.IsEffectivelyVisible || dialog.WorkingDirectoryBox.IsEffectivelyVisible || dialog.ProjectBox.IsEffectivelyVisible,
            "A Compose configuration shows a project's fields");
        Assert.Equal("compose.yaml; compose.override.yaml", dialog.ComposeFilesBox.Text);
        Type(dialog.NameBox, "Everything");
        Type(dialog.ProfilesBox, "tools");
        dialog.ModeBox.SelectedIndex = 1;
        dialog.KeepBackingBox.IsChecked = true;
        Ui.Settle();
        Ui.Click(dialog.OkButton);
        Assert.Null(window.RunConfigurationsDialog);
        RunConfiguration made = window.Configurations.Single(c => c.Name == "Everything");
        Assert.Equal(RunKind.Compose, made.Kind);
        Assert.Equal([Path.Combine(PathNames.Canonical(folder), "compose.yaml"), Path.Combine(PathNames.Canonical(folder), "compose.override.yaml")], made.ComposeFiles);
        Assert.Equal(["tools"], made.Profiles);
        Assert.Equal(ContainerMode.Images, made.Mode);
        Assert.True(made.KeepBackingServices, "Keep backing services was not kept");
        window.Close();

        MainWindow again = Keeping();
        RunConfiguration kept = again.Configurations.Single(c => c.Name == "Everything");
        Assert.Equal(made.ComposeFiles, kept.ComposeFiles);
        Assert.Equal(ContainerMode.Images, kept.Mode);
        again.Close();
    }

    /// <summary>A plain .NET project in a Godot game's solution naming the game's folder, as a host running the game on Godot
    /// as a library of its own does (Microsoft.NET.Sdk, GodotProjectDir "..", a reference to the game's Godot.NET.Sdk project):
    /// its configuration, and one added in the dialog as a .NET Project, are .NET ones with no Godot Editor beside them, and
    /// Run runs the program it builds where Settings names a Godot that isn't there, the game's own staying Godot's.</summary>
    private void A_plain_dotnet_project_naming_its_godot_games_folder_runs_as_itself_and_its_configurations_are_dotnet_ones()
    {
        TestFolders.Delete(folder);
        folder = TestFolders.Create("godot-host-");
        string host = GodotHost(folder);
        Restore.Run(host);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.ApplySettings(window.Settings with { GodotExecutable = Path.Combine(folder, "no-godot", "Godot") });
        window.OpenFolder(folder);
        Ui.Settle();
        string Ran() => window.BottomPanel.Run.Document.Snapshot.ToString();
        try
        {
            Ui.WaitFor(() => Names(window).Contains("Game.2dog") && Names(window).Contains("Game: Godot Editor"),
                () => $"the host's configuration and the game's Godot ones: {string.Join(", ", Names(window))}");
            Assert.False(Names(window).Contains("Game.2dog: Godot Editor"),
                $"The host was given a Godot Editor configuration, as if Godot ran it: {string.Join(", ", Names(window))}");
            Assert.True(window.SelectConfiguration("Game.2dog"));
            Ui.Launched(window, window.RunAsync(), "the host's program to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted && Ran().Contains("Process finished", StringComparison.Ordinal), () => $"the host's program to end:\n{Ran()}");
            Assert.True(Ran().Contains("Game.2dog runs [] with the game's code", StringComparison.Ordinal),
                $"Run did not run the program the host builds, as dotnet run does:\n{Ran()}");

            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.Equal("Game.2dog", dialog.Chosen?.Name);
            Assert.True(dialog.KindText.Text == ".NET Project", $"The host's configuration shows as a {dialog.KindText.Text}, so its fields are Godot's");
            Add(dialog);
            dialog.ProjectBox.SelectedItem = dialog.ProjectBox.Items.OfType<ListedProject>().Single(p => p.Project.Name == "Game.2dog");
            Ui.Settle();
            Assert.True(dialog.KindText.Text == ".NET Project", $"A .NET Project added for the host shows as a {dialog.KindText.Text}, so it would run Godot");
            Type(dialog.NameBox, "Host");
            Type(dialog.ArgumentsBox, "again");
            Ui.Click(dialog.OkButton);
            Ui.Settle();
            Assert.Equal("Host", window.Configuration?.Name);
            Ui.Launched(window, window.RunAsync(), "the added configuration's program to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted && Ran().Contains("Game.2dog runs [again]", StringComparison.Ordinal),
                () => $"the .NET Project added for the host to run its program with the arguments typed:\n{Ran()}");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_name_taken_or_missing_is_refused_with_why_and_nothing_changes(MainWindow window)
    {
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Add(dialog);
        Type(dialog.NameBox, "Hello");
        Ui.Click(dialog.OkButton);
        Assert.Equal("Two configurations are named Hello", dialog.Problem);
        Assert.Same(dialog, window.RunConfigurationsDialog);
        Assert.Equal(["Hello"], Names(window));
        Type(dialog.NameBox, string.Empty);
        Ui.Click(dialog.OkButton);
        Assert.Equal(Refusals.ConfigurationUnnamed.Shown, dialog.Problem);
        dialog.Close();
        Ui.Settle();
        Assert.Equal(["Hello"], Names(window));
    }

    /// <summary>A name longer than the list is wide ends in an ellipsis inside its row.</summary>
    private void A_configuration_named_longer_than_the_list_is_wide_ends_in_an_ellipsis_inside_its_row(MainWindow window)
    {
        const string Long = "TopLevelStatementsConsoleApp project, named at more length than the list has room for";
        RunConfigurationsDialog dialog = window.ShowRunConfigurations();
        Add(dialog);
        Type(dialog.NameBox, Long);
        Ui.Click(dialog.OkButton);
        dialog = window.ShowRunConfigurations();
        Ui.Settle();
        ListBox list = dialog.GetVisualDescendants().OfType<ListBox>().First();
        TextBlock name = list.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Long && t.IsEffectivelyVisible);
        ListBoxItem row = name.FindAncestorOfType<ListBoxItem>()!;
        double right = Avalonia.VisualExtensions.TranslatePoint(name, new Avalonia.Point(name.Bounds.Width, 0), row)!.Value.X;
        Assert.True(right <= row.Bounds.Width + 0.5 && name.TextTrimming == Avalonia.Media.TextTrimming.CharacterEllipsis,
            $"'{Long}' runs {right:0.#} px into a row {row.Bounds.Width:0.#} px wide, cut at its edge rather than ending in an ellipsis");
        dialog.Close();
    }

    /// <summary>A solution's multi-project launch profile, as Visual Studio keeps it beside the solution, is listed and changed
    /// in Edit Configurations: its projects' actions and launch profiles in a table, renamed; one made there kept in the
    /// person's own file; one removed. OK writes them in Visual Studio's format, every character it did not change and a
    /// member Passenger does not model kept, and Undo takes the change back whole.</summary>
    private void A_launch_profile_of_several_projects_is_changed_made_and_removed_in_the_dialog_and_written_as_Visual_Studio_writes_it()
    {
        Write("Tool/Tool.csproj", TestProjects.Console());
        Write("Tool/Program.cs", "System.Console.WriteLine(\"tool\");\n");
        Write("Tool/Properties/launchSettings.json", "{ \"profiles\": { \"quiet\": { \"commandName\": \"Project\" } } }\n");
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"Hello/Hello.csproj\" />\n  <Project Path=\"Tool/Tool.csproj\" />\n</Solution>\n");
        const string Launch = "[\n  {\n    \"Name\": \"Both\",\n    \"Projects\": [\n      {\n        \"Path\": \"Hello\\\\Hello.csproj\",\n        \"Action\": \"Start\"\n      },\n"
            + "      {\n        \"Path\": \"Tool\\\\Tool.csproj\",\n        \"Action\": \"StartWithoutDebugging\",\n        \"Kept\": true\n      }\n    ]\n  },\n"
            + "  {\n    \"Name\": \"Old\",\n    \"Projects\": []\n  }\n]";
        Write("Shop.slnLaunch", Launch);
        string shared = Path.Combine(folder, "Shop.slnLaunch");
        string own = Path.Combine(folder, "Shop.slnLaunch.user");
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => Names(window).Contains("Both"), () => $"the solution's launch profiles to be listed ({string.Join(", ", Names(window))})");
            Assert.Equal(["Hello", "Tool: quiet", "Both", "Old"], Names(window));
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Both"));
            Assert.Equal(RunConfigurationsDialog.SeveralParts.English, dialog.KindText.Text);
            Assert.True(dialog.SharedBox.IsChecked == true && dialog.SharedBox.IsEffectivelyVisible, "A profile of the team's file is not shown as shared");
            Assert.Equal([("Hello", 0, 0), ("Tool", 1, 0)], dialog.StartsTable.Rows.Select(r => (Path.GetFileNameWithoutExtension(r.Project), r.Action.SelectedIndex, r.Profile.SelectedIndex)));

            dialog.StartsTable.Rows[0].Action.SelectedIndex = (int)Passenger.Workspace.ProjectLaunchAction.None;
            dialog.StartsTable.Rows[1].Profile.SelectedIndex = 1;
            Type(dialog.NameBox, "Tool alone");
            Ui.Click(dialog.AddButton);
            Ui.Click(Assert.IsType<ContextMenu>(dialog.AddMenu).Items.OfType<MenuItem>().Single(i => (string?)i.Header == RunConfigurationsDialog.SeveralParts.English));
            Type(dialog.NameBox, "Mine");
            Assert.Equal([0, 0], dialog.StartsTable.Rows.Select(r => r.Profile.SelectedIndex));
            Assert.True(dialog.StartsTable.Rows.All(r => r.Action.SelectedIndex == (int)Passenger.Workspace.ProjectLaunchAction.None), "A new profile starts a project nobody chose");
            dialog.StartsTable.Rows[0].Action.SelectedIndex = (int)Passenger.Workspace.ProjectLaunchAction.Start;
            dialog.SharedBox.IsChecked = false;
            Ui.Settle();
            Assert.True(dialog.Choose("Old"));
            Ui.Click(dialog.RemoveButton);
            Ui.Click(dialog.OkButton);
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close once the profiles are written ({dialog.Problem})");

            Assert.Equal("[\n  {\n    \"Name\": \"Tool alone\",\n    \"Projects\": [\n      {\n        \"Path\": \"Hello\\\\Hello.csproj\",\n        \"Action\": \"None\"\n      },\n"
                + "      {\n        \"Path\": \"Tool\\\\Tool.csproj\",\n        \"Action\": \"StartWithoutDebugging\",\n        \"Kept\": true,\n        \"DebugTarget\": \"quiet\"\n      }\n    ]\n  }\n]",
                File.ReadAllText(shared));
            Assert.Equal("[\n  {\n    \"Name\": \"Mine\",\n    \"Projects\": [\n      {\n        \"Path\": \"Hello\\\\Hello.csproj\",\n        \"Action\": \"Start\"\n      }\n    ]\n  }\n]",
                File.ReadAllText(own));
            Assert.Equal(["Hello", "Tool: quiet", "Tool alone", "Mine"], Names(window));
            Assert.Equal("Mine", window.Configuration?.Name);

            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            window.ExplorerView.Reveal(Path.Combine(project, "Hello.csproj"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Heard(window, shared, () => Ui.Run(window, Passenger.Editor.EditorActions.Undo));
            Assert.Equal(["Undo Change Runs of Several Parts? It changes Shop.slnLaunch, and deletes Shop.slnLaunch.user."], asked);
            Assert.True(File.ReadAllText(shared) == Launch && !File.Exists(own), "Undo did not put the launch profiles back as they were");
            Ui.WaitFor(() => Names(window).SequenceEqual(["Hello", "Tool: quiet", "Both", "Old"]), () => $"the configurations to follow the files taken back ({string.Join(", ", Names(window))})");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A solution's launch profile given a command in Edit Configurations, which Visual Studio's file cannot hold, is
    /// written whole to the folder's passenger-runs.json, its projects with it, and taken out of the .slnLaunch; its command
    /// taken out again, it goes back to the .slnLaunch as Visual Studio writes it, and the folder's file keeps none.</summary>
    private void A_run_given_a_command_is_kept_whole_in_passenger_runs_json_and_goes_back_to_slnLaunch_once_it_holds_projects_alone()
    {
        Write("Tool/Tool.csproj", TestProjects.Console());
        Write("Tool/Program.cs", "System.Console.WriteLine(\"tool\");\n");
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"Hello/Hello.csproj\" />\n  <Project Path=\"Tool/Tool.csproj\" />\n</Solution>\n");
        const string Launch = "[\n  {\n    \"Name\": \"Both\",\n    \"Projects\": [\n      {\n        \"Path\": \"Hello\\\\Hello.csproj\",\n        \"Action\": \"Start\"\n      },\n"
            + "      {\n        \"Path\": \"Tool\\\\Tool.csproj\",\n        \"Action\": \"StartWithoutDebugging\"\n      }\n    ]\n  }\n]";
        Write("Shop.slnLaunch", Launch);
        string launches = Path.Combine(folder, "Shop.slnLaunch");
        string runs = Path.Combine(folder, Passenger.Workspace.RunsFile.FileName);
        MainWindow window = Keeping();
        try
        {
            Ui.WaitFor(() => Names(window).Contains("Both"), () => $"the solution's launch profile to be listed ({string.Join(", ", Names(window))})");
            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Both"));
            Ui.Click(dialog.AddPartButton);
            MenuItem[] kinds = [.. Assert.IsType<ContextMenu>(dialog.PartMenu).Items.OfType<MenuItem>()];
            Assert.True(kinds.Select(i => (string?)i.Header).SequenceEqual(["package.json Script", "Install a Package's Dependencies", "Command", "Compose Services"])
                && kinds.Select(i => i.IsEnabled).SequenceEqual([false, false, true, false]),
                $"Add Part does not offer each kind of part, greying those the folder has nothing for: {string.Join(", ", kinds.Select(i => $"{i.Header} {i.IsEnabled}"))}");
            Ui.Click(kinds.Single(i => (string?)i.Header == "Command"));
            RunPartsTable.Row command = dialog.StartsTable.Rows[2];
            Assert.True(command.DetailsView?.IsEffectivelyVisible == true, "An added part's details are not shown, so its command has nowhere to be typed");
            Type(command.Fields["Command"], "dotnet --version");
            command.Ready.SelectedIndex = (int)Passenger.Workspace.ReadyWhen.Exited;
            Ui.Settle();
            Assert.True(dialog.Note.StartsWith($"Written to {Passenger.Workspace.RunsFile.FileName} at the folder's top once applied: Shop.slnLaunch holds .NET projects alone", StringComparison.Ordinal),
                $"Edit Configurations does not say the run moves to the folder's file and why: {dialog.Note}");
            Ui.Click(dialog.OkButton);
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close once the runs are written ({dialog.Problem})");
            Assert.Equal("{\n  \"passengerRuns\": 1,\n  \"runs\": [\n    {\n      \"name\": \"Both\",\n      \"parts\": [\n        {\n          \"project\": \"Hello/Hello.csproj\"\n        },\n"
                + "        {\n          \"project\": \"Tool/Tool.csproj\",\n          \"action\": \"startWithoutDebugging\"\n        },\n"
                + "        {\n          \"command\": \"dotnet --version\",\n          \"readyWhen\": \"exited\"\n        }\n      ]\n    }\n  ]\n}\n", File.ReadAllText(runs));
            Assert.False(File.ReadAllText(launches).Contains("Both", StringComparison.Ordinal), $"The run stayed in Shop.slnLaunch beside its whole in {Passenger.Workspace.RunsFile.FileName}");
            Assert.True(window.Configurations.Count(c => c.Name == "Both") == 1 && window.Configurations.Single(c => c.Name == "Both").Starts.Count == 3,
                $"The run is not listed once with its three parts: {string.Join(", ", Names(window))}");

            dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Both"));
            RunPartsTable.Row again = dialog.StartsTable.Rows.Single(r => r.Part.Kind == Passenger.Workspace.RunPartKind.Command);
            again.Details.IsChecked = true;
            Ui.Click(again.Remove!);
            Ui.Click(dialog.OkButton);
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close once the runs are written ({dialog.Problem})");
            Assert.Equal(Launch, File.ReadAllText(launches));
            Assert.Equal("{\n  \"passengerRuns\": 1,\n  \"runs\": []\n}\n", File.ReadAllText(runs));

            // Given a command again as the person's own, it leaves the .slnLaunch for their state; Undo puts it back there alone.
            dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose("Both"));
            Ui.Click(dialog.AddPartButton);
            Ui.Click(Assert.IsType<ContextMenu>(dialog.PartMenu).Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Command"));
            Type(dialog.StartsTable.Rows[2].Fields["Command"], "dotnet --version");
            dialog.SharedBox.IsChecked = false;
            Ui.Settle();
            Heard(window, launches, () => Ui.Click(dialog.OkButton));
            Ui.WaitFor(() => window.RunConfigurationsDialog is null, () => $"the dialog to close once the runs are written ({dialog.Problem})");
            Assert.True(window.Configurations.SingleOrDefault(c => c.Name == "Both") is { Shared: false, Starts.Count: 3 }, $"The run is not the person's own with its three parts: {string.Join(", ", Names(window))}");
            window.Confirm = (_, _, _) => Task.FromResult(true);
            window.ExplorerView.Reveal(Path.Combine(folder, "Hello", "Hello.csproj"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name.StartsWith("Hello", StringComparison.Ordinal)));
            Heard(window, launches, () => Ui.Run(window, Passenger.Editor.EditorActions.Undo));
            Assert.Equal(Launch, File.ReadAllText(launches));
            Ui.WaitFor(() => window.Configurations.Count(c => c.Name == "Both") == 1 && window.Configurations.Single(c => c.Name == "Both").Starts.Count == 2,
                () => $"Undo to leave the run in Shop.slnLaunch alone, not also as the person's own ({string.Join(", ", window.Configurations.Select(c => $"{c.Name} of {c.Starts.Count}"))})");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A window that keeps its state in the tests' own store, on the folder.</summary>
    private MainWindow Keeping(bool? unseen = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false, Unseen = unseen ?? PassengerApp.ShowsNoWindow };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private static string[] Names(MainWindow window) => [.. window.Configurations.Select(c => c.Name)];

    /// <summary>A field's text replaced, as typing over it does, and the dialog having heard it.</summary>
    private static void Type(TextBox box, string text)
    {
        box.Text = text;
        Ui.Settle();
    }

    /// <summary>Add New Configuration, its menu's .NET Project chosen, as a person adds one; the menu lists every kind.</summary>
    private static void Add(RunConfigurationsDialog dialog)
    {
        Ui.Click(dialog.AddButton);
        ContextMenu kinds = Assert.IsType<ContextMenu>(dialog.AddMenu);
        Assert.Equal([".NET Project", LaunchWords.ShellKind.English, RunConfigurationsDialog.SeveralParts.English, "Docker Compose", "Dockerfile", "SDK Container"], kinds.Items.OfType<MenuItem>().Select(i => (string?)i.Header));
        Ui.Click(kinds.Items.OfType<MenuItem>().First());
    }

    private void Write(string relative, string text) => TestFolders.Write(folder, relative, text);

    /// <summary>A Godot game's folder as a host beside its game has it: the game, Game, on Godot.NET.Sdk with its project.godot,
    /// and Game.2dog below it, a console app on Microsoft.NET.Sdk naming the game's folder its GodotProjectDir and
    /// referencing its project, which says its arguments and the game's words; the host's project, to restore. Godot.NET.Sdk
    /// is a stand-in setting what the real one's props do, served from a folder feed of the test's own and versioned by its
    /// text, so a changed stand-in never meets an older one in the package cache.</summary>
    private static string GodotHost(string root)
    {
        Dictionary<string, string> sdk = new()
        {
            ["Sdk/Sdk.props"] = """
                <Project>
                  <PropertyGroup>
                    <UsingGodotNETSdk>true</UsingGodotNETSdk>
                    <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
                    <GodotProjectDir Condition=" '$(GodotProjectDir)' == '' ">$(MSBuildProjectDirectory)</GodotProjectDir>
                    <GodotProjectDir>$([MSBuild]::EnsureTrailingSlash('$(GodotProjectDir)'))</GodotProjectDir>
                    <GodotProjectDirBase64>$([MSBuild]::ConvertToBase64('$(GodotProjectDir)'))</GodotProjectDirBase64>
                    <BaseOutputPath>$(GodotProjectDir).godot/mono/temp/bin/</BaseOutputPath>
                    <OutputPath>$(GodotProjectDir).godot/mono/temp/bin/$(Configuration)/</OutputPath>
                    <BaseIntermediateOutputPath>$(GodotProjectDir).godot/mono/temp/obj/</BaseIntermediateOutputPath>
                    <IntermediateOutputPath>$(GodotProjectDir).godot/mono/temp/obj/$(Configuration)/</IntermediateOutputPath>
                    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
                  </PropertyGroup>
                  <Import Sdk="Microsoft.NET.Sdk" Project="Sdk.props" />
                </Project>

                """,
            ["Sdk/Sdk.targets"] = "<Project>\n  <Import Sdk=\"Microsoft.NET.Sdk\" Project=\"Sdk.targets\" />\n</Project>\n",
        };
        string version = "0.0.0-standin-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(string.Concat(sdk.Values))))[..12];
        Directory.CreateDirectory(Path.Combine(root, "sdks"));
        File.WriteAllBytes(Path.Combine(root, "sdks", $"Godot.NET.Sdk.{version}.nupkg"), StandInFeed.Package("Godot.NET.Sdk", version, sdk));
        TestFolders.Write(root, "nuget.config", """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="sdks" value="sdks" />
              </packageSources>
            </configuration>
            """);
        TestFolders.Write(root, Passenger.Workspace.GodotProject.FileName, "config_version=5\n\n[application]\n\nconfig/name=\"Game\"\n\n[dotnet]\n\nproject/assembly_name=\"Game\"\n");
        TestFolders.Write(root, "Game.csproj", $"<Project Sdk=\"Godot.NET.Sdk/{version}\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + "    <DefaultItemExcludes>$(DefaultItemExcludes);Game.2dog/**</DefaultItemExcludes>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(root, "Greeting.cs", "namespace Game;\n\npublic static class Greeting\n{\n    public static string Words => \"the game's code\";\n}\n");
        TestFolders.Write(root, "Game.slnx", "<Solution>\n  <Project Path=\"Game.csproj\" />\n  <Project Path=\"Game.2dog/Game.2dog.csproj\" />\n</Solution>\n");
        TestFolders.Write(root, "Game.2dog/.gdignore", string.Empty);
        TestFolders.Write(root, "Game.2dog/Program.cs", "System.Console.WriteLine($\"Game.2dog runs [{string.Join(\"|\", args)}] with {Game.Greeting.Words}\");\n");
        return TestFolders.Write(root, "Game.2dog/Game.2dog.csproj", TestProjects.Console("<GodotProjectDir>..</GodotProjectDir>")
            .With("  <ItemGroup>\n    <ProjectReference Include=\"../Game.csproj\" />\n  </ItemGroup>\n"));
    }

    /// <summary>Does something that writes a file, and waits for the folder watcher to hear of it and for what it heard to
    /// land, which a settle alone does not wait for.</summary>
    private static void Heard(MainWindow window, string path, Action change)
    {
        bool heard = false;
        void Hear(object? sender, FolderChanges changes) => heard |= changes.Paths.Contains(PathNames.Canonical(path));
        window.FolderWatcher!.Changed += Hear;
        try
        {
            change();
            Ui.WaitFor(() => heard, $"the folder watcher to hear of {Path.GetFileName(path)} written");
            Ui.Settle();
        }
        finally
        {
            window.FolderWatcher!.Changed -= Hear;
        }
    }

    /// <summary>One restored Hello project kept built across steps that run Hello unmodified, each step wiping extra files
    /// while leaving bin and obj warm.</summary>
    public sealed class BuiltHello : IAsyncLifetime
    {
        private string? folder;

        public string Folder => folder ?? throw new InvalidOperationException("The built Hello fixture was not initialized");

        public async ValueTask InitializeAsync()
        {
            string root = TestFolders.Unowned("configs-built-");
            await TestFolders.PrepareAsync(() => Restore.RunAsync(Hello(root)), root);
            folder = root;
        }

        public ValueTask DisposeAsync()
        {
            if (folder is not null)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        public void Reset()
        {
            string root = Folder;
            foreach (string file in Directory.EnumerateFiles(root))
            {
                File.Delete(file);
            }
            foreach (string directory in Directory.EnumerateDirectories(root))
            {
                if (!Path.GetFileName(directory).Equals("Hello", StringComparison.Ordinal))
                {
                    TestFolders.Delete(directory);
                }
            }
            string hello = Path.Combine(root, "Hello");
            foreach (string file in Directory.EnumerateFiles(hello))
            {
                string name = Path.GetFileName(file);
                if (!name.Equals("Hello.csproj", StringComparison.Ordinal)
                    && !name.Equals("Program.cs", StringComparison.Ordinal))
                {
                    File.Delete(file);
                }
            }
            foreach (string directory in Directory.EnumerateDirectories(hello))
            {
                string name = Path.GetFileName(directory);
                if (!name.Equals("bin", StringComparison.Ordinal)
                    && !name.Equals("obj", StringComparison.Ordinal))
                {
                    TestFolders.Delete(directory);
                }
            }
        }
    }
}
