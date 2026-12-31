using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Settings;
using Passenger.App.Templates;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>New Solution and Add, New Project, from the templates dotnet new has installed, through the window: the
/// Welcome screen's New Solution makes a console app with an option changed, opens it, builds it and runs it, and from a
/// window with a solution open the new one is built in the window it opens in, wherever that is; a solution folder's Add,
/// New Project puts a class library in it, the solution file gaining only its lines; a name taken or a folder not empty
/// is refused with why first; the templates listed are dotnet new list's; and Avalonia's, not installed, install from the
/// run's own feed and make an Avalonia app, free of Accelerate's tools, that builds and runs.</summary>
public sealed class NewSolutionTests : IDisposable
{
    private static readonly string Library = TestProjects.Library();

    private static readonly string Executable = TestProjects.Console();

    /// <summary>As Visual Studio writes a .sln: a byte order mark, CRLF, a solution folder src holding Shop.Core.</summary>
    private const string Sln = "﻿\r\nMicrosoft Visual Studio Solution File, Format Version 12.00\r\n# Visual Studio Version 17\r\nVisualStudioVersion = 17.10.35013.160\r\nMinimumVisualStudioVersion = 10.0.40219.1\r\n"
        + "Project(\"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}\") = \"Shop.Web\", \"Shop.Web\\Shop.Web.csproj\", \"{A1000000-0000-0000-0000-000000000001}\"\r\nEndProject\r\n"
        + "Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"src\", \"src\", \"{B1000000-0000-0000-0000-000000000002}\"\r\nEndProject\r\n"
        + "Project(\"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}\") = \"Shop.Core\", \"src\\Shop.Core\\Shop.Core.csproj\", \"{A1000000-0000-0000-0000-000000000002}\"\r\nEndProject\r\n"
        + "Global\r\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\r\n\t\tDebug|Any CPU = Debug|Any CPU\r\n\t\tRelease|Any CPU = Release|Any CPU\r\n\tEndGlobalSection\r\n"
        + "\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\r\n"
        + "\t\t{A1000000-0000-0000-0000-000000000001}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n\t\t{A1000000-0000-0000-0000-000000000001}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n"
        + "\t\t{A1000000-0000-0000-0000-000000000001}.Release|Any CPU.ActiveCfg = Release|Any CPU\r\n\t\t{A1000000-0000-0000-0000-000000000001}.Release|Any CPU.Build.0 = Release|Any CPU\r\n"
        + "\t\t{A1000000-0000-0000-0000-000000000002}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n\t\t{A1000000-0000-0000-0000-000000000002}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n"
        + "\t\t{A1000000-0000-0000-0000-000000000002}.Release|Any CPU.ActiveCfg = Release|Any CPU\r\n\t\t{A1000000-0000-0000-0000-000000000002}.Release|Any CPU.Build.0 = Release|Any CPU\r\n"
        + "\tEndGlobalSection\r\n\tGlobalSection(SolutionProperties) = preSolution\r\n\t\tHideSolutionNode = FALSE\r\n\tEndGlobalSection\r\n"
        + "\tGlobalSection(NestedProjects) = preSolution\r\n\t\t{A1000000-0000-0000-0000-000000000002} = {B1000000-0000-0000-0000-000000000002}\r\n\tEndGlobalSection\r\n"
        + "EndGlobal\r\n";

    private const string Slnx = "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Shop.Core/Shop.Core.csproj\" />\n  </Folder>\n"
        + "  <Project Path=\"Shop.Web/Shop.Web.csproj\" />\n</Solution>\n";

    private readonly string settings = TestFolders.Create("settings-");
    private readonly string place = TestFolders.Create("new-");

    public void Dispose()
    {
        TestFolders.Delete(settings);
        TestFolders.Delete(place);
    }

    /// <summary>The gate's New Solution from the Welcome screen and from a window asking where to open; Avalonia's
    /// templates installed stay a test of their own, as the install is the run's.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_new_solutions_from_welcome_and_ask_hold_as_one_flow()
    {
        Flow.StepApart<NewSolutionTests>("New Solution from the Welcome screen makes a console app with the option chosen opens it built and runs it", t => t.New_Solution_from_the_Welcome_screen_makes_a_console_app_with_the_option_chosen_opens_it_built_and_runs_it());
        Flow.StepApart<NewSolutionTests>("New Solution from a window with a solution open builds the new one in the window it opens in (OpenProjectIn.Ask)", t => t.New_Solution_from_a_window_with_a_solution_open_builds_the_new_one_in_the_window_it_opens_in(OpenProjectIn.Ask));
    }

    /// <summary>The gate's New Solution from a window with a solution open, opening in the current or a new window.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_new_solutions_in_current_and_new_window_hold_as_one_flow()
    {
        Flow.StepApart<NewSolutionTests>("New Solution from a window with a solution open builds the new one in the window it opens in (OpenProjectIn.CurrentWindow)", t => t.New_Solution_from_a_window_with_a_solution_open_builds_the_new_one_in_the_window_it_opens_in(OpenProjectIn.CurrentWindow));
        Flow.StepApart<NewSolutionTests>("New Solution from a window with a solution open builds the new one in the window it opens in (OpenProjectIn.NewWindow)", t => t.New_Solution_from_a_window_with_a_solution_open_builds_the_new_one_in_the_window_it_opens_in(OpenProjectIn.NewWindow));
    }

    /// <summary>New Solution reads the templates of the SDK the folder builds with, marks a WPF app where it cannot
    /// run, and stopped takes back what it made keeping another program's file, and New Project adds only its lines to
    /// a solution and its versions to central package management, as one flow.</summary>
    [AvaloniaFact]
    public void New_Solution_and_New_Project_make_what_was_chosen_or_take_it_back_whole()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        NewSolutionTests slnStep = new();
        NewSolutionTests slnxStep = new();
        string slnSolution = slnStep.WriteShopFiles("sln");
        string slnxSolution = slnxStep.WriteShopFiles("slnx");
        Task shopRestores = Waiting.Apart(() => Task.WhenAll(Restore.RunAsync(slnSolution), Restore.RunAsync(slnxSolution)), cancel);
        try
        {
            using (IDisposable theme = TestsTheme())
            {
                NewSolutionTests readStep = new();
                NewSolutionTests stoppedStep = new();
                NewSolutionTests wpfStep = new();
                MainWindow welcomeWindow = wpfStep.Started();
                try
                {
                    Flow.Step("New Solution reads the templates of the SDK the directory chosen builds with",
                        () => readStep.New_Solution_reads_the_templates_of_the_SDK_the_directory_chosen_builds_with(welcomeWindow));
                    Flow.Step("New Solution asks the Type first and Git last and says what its files are one way",
                        () => New_Solution_asks_the_type_first_and_git_last_and_says_what_its_files_are_one_way(welcomeWindow));
                    Flow.Step("New Solution stopped takes away what it made and leaves a file another program wrote into its folder meanwhile",
                        () => stoppedStep.New_Solution_stopped_takes_away_what_it_made_and_leaves_a_file_another_program_wrote_into_its_folder_meanwhile(welcomeWindow));
                    Flow.Step("a WPF app from New Solution is marked where it cannot run and opens built",
                        () => wpfStep.A_WPF_app_from_New_Solution_is_marked_where_it_cannot_run_and_opens_built(welcomeWindow));
                }
                finally
                {
                    welcomeWindow.Close();
                    readStep.Dispose();
                    stoppedStep.Dispose();
                    wpfStep.Dispose();
                }
            }

            Ui.AwaitPumped(shopRestores, "restoring the Shop solutions for New Project", Restore.Limit + TestFolders.Spare);
            slnStep.Write("Docs/readme.md", "# Docs\n");
            slnxStep.Write("Docs/readme.md", "# Docs\n");
            MainWindow shopWindow = slnStep.Open();
            try
            {
                Flow.Step("Add New Project puts a class library in the solution folder and the solution file gains only its lines (\"sln\")",
                    () => slnStep.Add_New_Project_puts_a_class_library_in_the_solution_folder_and_the_solution_file_gains_only_its_lines("sln", slnSolution, shopWindow));
                Ui.SwitchFolder(shopWindow, slnxStep.place, "the slnx Shop solution to open");
                Flow.Step("Add New Project puts a class library in the solution folder and the solution file gains only its lines (\"slnx\")",
                    () => slnxStep.Add_New_Project_puts_a_class_library_in_the_solution_folder_and_the_solution_file_gains_only_its_lines("slnx", slnxSolution, shopWindow));
            }
            finally
            {
                shopWindow.Close();
            }

            Flow.StepApart<NewSolutionTests>("New Project where packages are managed centrally puts its versions in Directory Packages props so it restores and builds",
                t => t.New_Project_where_packages_are_managed_centrally_puts_its_versions_in_Directory_Packages_props_so_it_restores_and_builds());
            Flow.StepApart<NewSolutionTests>("a Blazor Web App of two projects comes in one solution, a solution file of somebody else's beside it kept",
                t => t.A_Blazor_Web_App_of_two_projects_comes_in_one_solution_and_a_solution_file_of_somebody_elses_is_kept());
            Flow.StepApart<NewSolutionTests>("a Blazor Web App of two projects goes in a sln in its own folder, the very file its template writes",
                t => t.A_Blazor_Web_App_of_two_projects_goes_in_a_sln_in_its_own_folder());
            Flow.StepApart<NewSolutionTests>("a Unity project with no Unity editor says the version it needs and makes nothing", t => t.A_Unity_project_with_no_Unity_editor_says_the_version_it_needs_and_makes_nothing());
            Flow.StepApart<NewSolutionTests>("New Solution lists a template dotnet new refuses here greyed saying why offers one lacking its workload as before and lists none made only on another system",
                t => t.New_Solution_lists_a_template_dotnet_new_refuses_here_greyed_saying_why_offers_one_lacking_its_workload_as_before_and_lists_none_made_only_on_another_system());
        }
        finally
        {
            if (!shopRestores.IsCompleted)
            {
                Ui.AwaitPumped(ObserveAsync(shopRestores), "pending Shop restores to finish", Restore.Limit + TestFolders.Spare);
            }
            slnStep.Dispose();
            slnxStep.Dispose();
        }
    }

    /// <summary>Templates of the test's own, read with none of the SDK's: one asking for a .NET SDK nobody has is listed
    /// greyed, its row's tip and Create's saying why, the footer too; one asking for a workload not installed is offered
    /// as before, Create and all, its workload New Project's to offer or dotnet new's to name; one made only on another
    /// system is not listed, as before.</summary>
    private void New_Solution_lists_a_template_dotnet_new_refuses_here_greyed_saying_why_offers_one_lacking_its_workload_as_before_and_lists_none_made_only_on_another_system()
    {
        string templates = PathNames.Canonical(TestFolders.Create("constrained-templates-"));
        string elsewhere = OperatingSystem.IsWindows() ? "Linux" : "Windows";
        string[] made = [Constrained(templates, "Pinned", "sdk-version", "[1.0.100]"), Constrained(templates, "Unworked", "workload", "passenger-probe-missing"),
            Constrained(templates, "Elsewhere", "os", elsewhere)];
        string? hive = ProjectTemplates.Hive;
        ProjectTemplates.Hive = Directory.CreateDirectory(Path.Combine(templates, "hive")).FullName;
        ProjectTemplates.SdkTemplates = false;
        ProjectTemplates.Forget();
        try
        {
            ChildResult installed = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ProjectTemplates.NewCommand(["install", .. made], templates),
                limit: TimeSpan.FromMinutes(2))), "dotnet new install of the test's templates", TimeSpan.FromMinutes(3));
            Assert.True(installed.Succeeded, $"dotnet new install of the test's templates failed:\n{installed.Output}{installed.Error}");
            string sdk = Ui.AwaitPumped(Waiting.Apart(() => Dotnet.SdkAsync(place)), "the .NET SDK the dialog reads with");
            MainWindow window = Started();
            Ui.Click(window.Welcome.NewSolutionButton);
            NewProjectDialog dialog = Templates(window);
            Assert.DoesNotContain(dialog.Templates, t => t.ShortName == "elsewhereprobe");

            Words refusal = TemplateWords.MadeWithSdks(Plural.Either(Words.Names(["[1.0.100]"])), sdk);
            (bool greyed, string tip) = Chosen(dialog, "pinnedprobe");
            Assert.True(greyed && tip == refusal.Shown, $"New Solution lists the template asking for SDK 1.0.100 {(greyed ? "greyed" : "offered")}, its tip '{tip}', not greyed saying '{refusal.Shown}'");
            Assert.True(!dialog.CreateButton.IsEnabled && ToolButtons.WhyGreyed(dialog.CreateButton)?.Shown == refusal.Shown && dialog.Problem == refusal.Shown,
                $"The template asking for SDK 1.0.100 chosen leaves Create {(dialog.CreateButton.IsEnabled ? "offered" : "greyed")}, saying '{dialog.Problem}', not greyed saying '{refusal.Shown}'");

            (greyed, _) = Chosen(dialog, "unworkedprobe");
            Assert.True(!greyed && dialog.CreateButton.IsEnabled && dialog.Problem is null,
                $"New Solution lists the template asking for a workload not installed {(greyed ? "greyed" : "offered")}, Create {(dialog.CreateButton.IsEnabled ? "offered" : "greyed")} saying '{dialog.Problem}', where it offered it as before");
            dialog.Cancel();
            window.Close();
        }
        finally
        {
            ProjectTemplates.Hive = hive;
            ProjectTemplates.SdkTemplates = true;
            ProjectTemplates.Forget();
            TestFolders.Delete(templates);
        }
    }

    /// <summary>A project template of the test's own in <paramref name="under"/>, a family of its own, its short name its
    /// name in lower case and probe, with one constraint of a type and its arguments; its folder.</summary>
    private static string Constrained(string under, string name, string type, string args)
    {
        string template = Directory.CreateDirectory(Path.Combine(under, name, ".template.config")).Parent!.FullName;
        File.WriteAllText(Path.Combine(template, ".template.config", "template.json"), $$"""
            {
              "$schema": "http://json.schemastore.org/template",
              "author": "Passenger's tests",
              "classifications": [ "Probe" ],
              "identity": "Passenger.Tests.{{name}}.CSharp",
              "name": "{{name}} Probe",
              "shortName": "{{name.ToLowerInvariant()}}probe",
              "sourceName": "{{name}}",
              "tags": { "language": "C#", "type": "project" },
              "constraints": { "here": { "type": "{{type}}", "args": "{{args}}" } }
            }
            """);
        File.WriteAllText(Path.Combine(template, $"{name}.csproj"), TestProjects.Library());
        return template;
    }

    /// <summary>The field a form's label names.</summary>
    private static Control Labelled(NewProjectDialog dialog, Words label) => dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == label.Shown);

    /// <summary>The rows of the files New Solution gives a repository.</summary>
    private static ToolFlow[] FileRows(NewProjectDialog dialog) => [.. dialog.GetVisualDescendants().OfType<ToolFlow>().Where(f => f.DataContext is ICheckChoice)];

    /// <summary>Whether a row's second part stands under its first.</summary>
    private static bool Under(ToolFlow row) => row.Children[1].Bounds.Y >= row.Children[0].Bounds.Bottom - 0.5;

    /// <summary>A template chosen by its family's row, then the Type chooser where the family holds others; whether its row
    /// is greyed, and its tip.</summary>
    private static (bool Greyed, string Tip) Chosen(NewProjectDialog dialog, string shortName)
    {
        ProjectTemplate chosen = dialog.Templates.FirstOrDefault(t => t.ShortName == shortName)
            ?? throw new Xunit.Sdk.XunitException($"New Solution lists no {shortName}: [{string.Join(", ", dialog.Templates.Select(t => t.ShortName))}]");
        Control row = dialog.FamilyRow(chosen.Family) ?? throw new Xunit.Sdk.XunitException($"New Solution shows no row of {chosen.Family}");
        Ui.Click(row);
        if (dialog.Chosen != chosen)
        {
            dialog.TypeChooser.SelectedItem = chosen;
            Ui.Settle();
        }
        Assert.Equal(chosen.Name, dialog.Chosen?.Name);
        Border item = row.GetVisualDescendants().OfType<Border>().First(b => ToolTip.GetTip(b) is not null);
        TextBlock name = item.GetVisualDescendants().OfType<TextBlock>().First();
        return (name.Classes.Contains(StyleClasses.Muted), Ui.WordsOf(item, ToolTip.TipProperty));
    }

    /// <summary>A Unity project from New Solution where no Unity editor makes one (Settings names an editor that is not there)
    /// says before Create the Unity version it needs and where an editor is named, links nowhere, and makes nothing; with an
    /// editor that carries no template, whose project is empty, it says before Create that such a project draws nothing.</summary>
    private void A_Unity_project_with_no_Unity_editor_says_the_version_it_needs_and_makes_nothing()
    {
        MainWindow window = Started();
        window.ApplySettings(window.Settings with { UnityEditor = Path.Combine(place, "Nowhere", "Unity") });
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        dialog.Folder = place;
        dialog.SolutionName = "Orbit";
        Ui.Click(dialog.FamilyRow("Unity 7 Project") ?? throw new InvalidOperationException($"New Solution lists no Unity 7 Project: [{string.Join(", ", dialog.Families.Select(f => f.Name))}]"));
        string needed = Refusals.NoUnityEditorMakes(SupportedVersions.Unity.Least, SettingsDialog.PlaceOf(SettingsDialog.UnityPage)).Shown;
        Ui.WaitFor(() => dialog.WindowsNote == needed, () => $"the dialog to say the Unity version a project needs: {dialog.WindowsNote}");
        Assert.DoesNotContain("http", needed, StringComparison.OrdinalIgnoreCase);
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => dialog.Problem is not null, "Create to refuse a Unity project with no Unity editor");
        Assert.Equal(needed, dialog.Problem);
        Assert.False(Directory.Exists(Path.Combine(place, "Orbit")), "Create made the Unity project's folder with no Unity editor to make it");
        dialog.Close();

        string editor = TestFolders.StandIn(Path.GetDirectoryName(UnityEditors.ExecutableIn(Path.Combine(place, "Hub", SupportedVersions.Unity.Least)))!, UnityPrograms.EditorExecutable, "exit /b 0", "exit 0");
        window.ApplySettings(window.Settings with { UnityEditor = editor });
        Ui.Click(window.Welcome.NewSolutionButton);
        dialog = Templates(window);
        Ui.Click(dialog.FamilyRow("Unity 7 Project") ?? throw new InvalidOperationException($"New Solution lists no Unity 7 Project: [{string.Join(", ", dialog.Families.Select(f => f.Name))}]"));
        Ui.WaitFor(() => dialog.WindowsNote == TemplateWords.UnityDrawsNothing.Shown, () => $"the dialog to say an empty project draws nothing: {dialog.WindowsNote}");
        dialog.Close();
        window.Close();
    }

    /// <summary>New Solution reads the templates of the SDK the directory chosen builds with, as dotnet new runs there: a
    /// directory, not made yet, under a global.json naming an SDK no one installed says the templates could not be read,
    /// and the directory chosen back where the SDK is found takes that back, its templates listed again.</summary>
    private void New_Solution_reads_the_templates_of_the_SDK_the_directory_chosen_builds_with(MainWindow window)
    {
        Write("Pinned/global.json", "{ \"sdk\": { \"version\": \"1.0.100\", \"rollForward\": \"disable\" } }\n");
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        try
        {
            int listed = dialog.Templates.Count;

            dialog.Folder = Path.Combine(place, "Pinned", "Apps");
            Ui.WaitFor(() => dialog.Problem is not null, "the templates read for the directory whose global.json pins SDK 1.0.100", TimeSpan.FromMinutes(1));
            Assert.StartsWith("The templates could not be read: ", dialog.Problem, StringComparison.Ordinal);

            dialog.Folder = place;
            Ui.WaitFor(() => dialog.Problem is null, () => $"the templates read again for {place}, where the dialog still says: {dialog.Problem}", TimeSpan.FromMinutes(1));
            Assert.Equal(listed, dialog.Templates.Count);
        }
        finally
        {
            dialog.Close();
            Ui.Settle();
        }
    }

    /// <summary>New Solution asks a family's Type first, then the names, then the template's own options, and last the
    /// solution's format and its Git repository; and says what each file given the repository is one way for all of them,
    /// beside their names or under, in every language.</summary>
    private static void New_Solution_asks_the_type_first_and_git_last_and_says_what_its_files_are_one_way(MainWindow window)
    {
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        try
        {
            ProjectTemplate api = dialog.Templates.First(t => t.ShortName == "webapi");
            Ui.Click(dialog.FamilyRow(api.Family)!);
            dialog.TypeChooser.SelectedItem = api;
            Ui.Settle();
            double[] down = [.. ((Control[])[dialog.TypeChooser, Labelled(dialog, TemplateWords.SolutionName), Labelled(dialog, TemplateWords.TargetFramework), Labelled(dialog, TemplateWords.SolutionFormat), FileRows(dialog)[0]])
                .Select(c => c.TranslatePoint(default, dialog)!.Value.Y)];
            Assert.True(down.SequenceEqual(down.Order()), $"New Solution asks the Type, the name, the framework, the solution's format and Git's files at {string.Join(", ", down)} down the form, not in that order");
            dialog.Width = dialog.MinWidth;
            foreach (string tag in (string[])["en", "de", "ru", "ja"])
            {
                UiLanguage.Put(LanguageSetting.InForce(tag));
                Ui.Settle();
                bool[] under = [.. FileRows(dialog).Select(Under)];
                Assert.True(under.Distinct().Count() == 1, $"In {tag} what each of a repository's files is stands under its name for some and beside it for others: {string.Join(", ", under)}");
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            dialog.Close();
            Ui.Settle();
        }
    }

    /// <summary>New Solution from the Welcome screen lists what dotnet new list reports, refuses a name already taken or a
    /// directory not empty with why before anything is made, and makes a console app with the option chosen in a Git
    /// repository of its own, opens it built and runs it.</summary>
    private void New_Solution_from_the_Welcome_screen_makes_a_console_app_with_the_option_chosen_opens_it_built_and_runs_it()
    {
        using IDisposable theme = TestsTheme();
        Write("Taken/notes.txt", "kept\n");
        MainWindow window = Started();
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        TemplatesListedAsDotnetNewLists(dialog);

        dialog.Folder = place;
        Type(dialog, "Taken");
        Ui.Click(dialog.CreateButton);
        string taken = Path.Combine(place, "Taken");
        Assert.Equal($"Solution Taken already exists in this location: {taken} is not empty", dialog.Problem);
        Assert.True(dialog.IsVisible, "The dialog closed on a solution it refused, taking the name to correct with it");
        Assert.Equal(["Taken"], Directory.EnumerateFileSystemEntries(place).Select(Path.GetFileName));
        Assert.Equal(["notes.txt"], Directory.EnumerateFileSystemEntries(taken).Select(Path.GetFileName));
        dialog.SolutionName = string.Empty;
        Ui.Click(dialog.CreateButton);
        Assert.Equal("Solution name cannot be empty", dialog.Problem);
        dialog.SolutionName = "Bad:Name";
        Ui.Click(dialog.CreateButton);
        Assert.Equal("Solution name contains invalid characters", dialog.Problem);
        // The dialog Escape closes takes no key's release.
        dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        Ui.Settle();
        Assert.False(dialog.IsVisible, "Escape left the dialog open");
        Assert.Null(window.Folder);
        Assert.Equal(["Taken"], Directory.EnumerateFileSystemEntries(place).Select(Path.GetFileName));

        Ui.Click(window.Welcome.NewSolutionButton);
        dialog = Templates(window);
        Assert.Equal("Console App", dialog.Chosen?.Name);
        dialog.Folder = place;
        Type(dialog, "Greeter");
        Assert.Equal("Greeter", dialog.SolutionName);
        Assert.Equal("Greeter", dialog.ProjectName);
        Ui.Click(dialog.OptionEditor("Do not use top-level statements")
            ?? throw new InvalidOperationException($"The console template shows no top-level statements option: [{string.Join(", ", dialog.OptionLabels)}]"));
        Assert.Contains("--use-program-main true", dialog.Command, StringComparison.Ordinal);
        string framework = dialog.Framework ?? throw new InvalidOperationException("The console template offers no target framework");
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "dotnet new to make the solution", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"The solution was not made: {dialog.Problem}");

        string folder = PathNames.Canonical(Path.Combine(place, "Greeter"));
        string solution = Path.Combine(folder, $"Greeter.{dialog.SolutionFormat}");
        Assert.True(window.WorkspaceModel?.OpenedAs == solution, $"The new solution {solution} was made, but the window opened {window.WorkspaceModel?.OpenedAs ?? "nothing"}");
        Assert.Contains("static void Main", File.ReadAllText(Path.Combine(folder, "Greeter", "Program.cs")), StringComparison.Ordinal);
        Assert.Equal(["Greeter"], window.WorkspaceModel!.Projects.Select(p => p.Name));
        Assert.True(window.EditorArea.Active?.Path == Path.Combine(folder, "Greeter", "Program.cs") && window.EditorArea.CodeEditor.IsKeyboardFocusWithin,
            $"The new solution opened on {window.EditorArea.Active?.Path ?? "an empty editor"}, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, where its Program.cs takes them");
        Assert.Equal(solution, window.RecentSolutions[0].Path);
        Assert.Equal("Greeter", window.RecentSolutions[0].Title.Shown);

        Ui.WaitFor(() => !window.IsBuilding, "the new solution's build", TimeSpan.FromMinutes(3));
        Assert.True(File.Exists(Path.Combine(folder, "Greeter", "bin", "Debug", framework, "Greeter.dll")), $"The new solution was not built: {Ui.Said(window)}");
        Assert.False(window.DockHost.IsShown(ToolWindowIds.Build), "The new solution's first build, which nobody asked for and which went well, opened the Build window");
        Assert.Equal(["Greeter"], window.Configurations.Select(c => c.Name));
        NewRepositoryHoldsItsFiles(window, folder, [$"Greeter.{dialog.SolutionFormat}", "Greeter/Greeter.csproj", "Greeter/Program.cs"]);
        Ui.Press(window, Ui.Shortcut(AppActions.RunProgram));
        Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the new console app to run to its end", TimeSpan.FromMinutes(2));
        Assert.Contains("Hello, World!", Output(window), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A new solution's folder made a Git repository, as New Solution offers by default, given .gitignore (dotnet new's
    /// with Passenger's own section after it), Passenger's .gitattributes and dotnet new's .editorconfig, every file of it
    /// taking LF line breaks, a final one and UTF-8, each written with LF: the Commit window lists them as new beside the
    /// solution's files, nothing of the build's output, as git does.</summary>
    private static void NewRepositoryHoldsItsFiles(MainWindow window, string folder, IReadOnlyList<string> code)
    {
        Assert.True(Directory.Exists(Path.Combine(folder, ".git")), $"New Solution made no Git repository in {folder}");
        string ignore = File.ReadAllText(Path.Combine(folder, ".gitignore"));
        Assert.True(ignore.Contains("[Bb]in/", StringComparison.Ordinal) && ignore.EndsWith($"\n\n{RepositoryFiles.PassengerIgnores}", StringComparison.Ordinal),
            $"The new repository's .gitignore is not dotnet new's with Passenger's section after it:\n{ignore}");
        Assert.Equal(RepositoryFiles.GitAttributes, File.ReadAllText(Path.Combine(folder, ".gitattributes")));
        string editorConfig = File.ReadAllText(Path.Combine(folder, ".editorconfig"));
        string[] all = [.. editorConfig.Split('\n').SkipWhile(l => l != "[*]").Skip(1).TakeWhile(l => !l.StartsWith('['))];
        Assert.True(editorConfig.StartsWith("root = true", StringComparison.Ordinal) && !editorConfig.Contains("insert_final_newline = false", StringComparison.Ordinal)
            && ((string[])["end_of_line = lf", "insert_final_newline = true", "charset = utf-8"]).All(all.Contains),
            $"The new repository's .editorconfig does not give every file LF line breaks, a final one and UTF-8:\n{editorConfig}");
        Assert.DoesNotContain('\r', ignore + File.ReadAllText(Path.Combine(folder, ".gitattributes")) + editorConfig);

        window.Perform(AppActions.ShowCommit);
        string[] Listed() => [.. window.CommitView.Rows.OfType<CommitRow>().Where(r => r.Change.Kind == ChangeKind.Unversioned)
            .Select(r => Path.GetRelativePath(folder, r.Change.Path).Replace('\\', '/')).Order(StringComparer.Ordinal)];
        string[] made = [.. ((string[])[".editorconfig", ".gitattributes", ".gitignore", .. code]).Order(StringComparer.Ordinal)];
        Ui.WaitFor(() => Listed().SequenceEqual(made), () => $"the Commit window to list [{string.Join(", ", made)}] as new, where it lists [{string.Join(", ", Listed())}]");
    }

    /// <summary>New Solution's WPF Application, listed everywhere: off Windows it is marked Windows only and says before
    /// Create that it builds here but runs only on Windows; made, restored and built here (with EnableWindowsTargeting off
    /// Windows, written into none of its files), its solution opens with the app built. Passenger's own WinUI App, made on
    /// Windows alone, is listed there alone.</summary>
    private void A_WPF_app_from_New_Solution_is_marked_where_it_cannot_run_and_opens_built(MainWindow window)
    {
        WpfApp.UseFeed(place);
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        Assert.True(dialog.Templates.Any(t => t.OwnProject && t.ShortNames.Contains("winui")) == OperatingSystem.IsWindows(),
            $"Passenger's own WinUI App is {(OperatingSystem.IsWindows() ? "not " : string.Empty)}listed here: [{string.Join(", ", dialog.Families.Select(f => f.Name))}]");
        dialog.Folder = place;
        NewServiceSetupTests.Choose(dialog, "wpf");
        Assert.True((dialog.WindowsNote is { } note && note.StartsWith("WPF runs only on Windows: Passenger builds the project here", StringComparison.Ordinal)) != OperatingSystem.IsWindows(),
            $"WPF Application says \"{dialog.WindowsNote}\" before Create here");
        dialog.SolutionName = "Gallery";
        dialog.Framework = WpfApp.Framework;
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "dotnet new to make the WPF app", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"The WPF app was not made: {dialog.Problem}");

        string folder = PathNames.Canonical(Path.Combine(place, "Gallery"));
        Ui.WaitFor(() => window.WorkspaceModel?.OpenedAs?.StartsWith(Path.Combine(folder, "Gallery."), StringComparison.Ordinal) == true,
            $"the new solution to open: {window.Status}", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => !window.IsBuilding && File.Exists(Path.Combine(folder, "Gallery", "bin", "Debug", $"{WpfApp.Framework}-windows", "Gallery.dll")),
            $"the new WPF app to be built: {Ui.Said(window)}", TimeSpan.FromMinutes(4));
        string project = File.ReadAllText(Path.Combine(folder, "Gallery", "Gallery.csproj"));
        Assert.DoesNotContain("EnableWindowsTargeting", project, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(folder, "Directory.Build.*", SearchOption.AllDirectories));
    }

    /// <summary>New Solution stopped after dotnet new made its project takes away what Create wrote, the solution file and
    /// the project, and leaves a file another program wrote into its folder meanwhile, with the folder.</summary>
    private void New_Solution_stopped_takes_away_what_it_made_and_leaves_a_file_another_program_wrote_into_its_folder_meanwhile(MainWindow window)
    {
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        dialog.Folder = place;
        Type(dialog, "Shop");
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = dialog.HoldNextMade(release.Task);
        Ui.Click(dialog.CreateButton, settle: false);
        Ui.PumpUntil(() => held.IsCompleted || dialog.Problem is not null, "dotnet new to make Shop", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"Shop was not made: {dialog.Problem}");
        string shop = Path.Combine(place, "Shop");
        string[] made = [.. Directory.EnumerateFileSystemEntries(shop).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        Assert.True(made.Contains("Shop") && made.Any(m => m!.StartsWith("Shop.sln", StringComparison.Ordinal)), $"Create made no project and solution in Shop: {string.Join(", ", made)}");
        Write("Shop/notes.txt", "another program's\n");

        dialog.Cancel();
        Ui.Settle();
        Assert.False(dialog.IsVisible, "Cancel left the dialog open");
        Assert.Equal(["notes.txt"], Directory.EnumerateFileSystemEntries(shop).Select(Path.GetFileName));
        Assert.Equal("another program's\n", File.ReadAllText(Path.Combine(shop, "notes.txt")));
    }

    /// <summary>New Solution of a Blazor Web App on Auto, which dotnet new gives a solution of its own beside its two projects: that
    /// one goes, both projects are in the one New Solution made, and a solution file another program put in the folder
    /// meanwhile, where Create takes none that holds anything, stays to the byte.</summary>
    private void A_Blazor_Web_App_of_two_projects_comes_in_one_solution_and_a_solution_file_of_somebody_elses_is_kept()
    {
        using IDisposable theme = TestsTheme();
        MainWindow window = Started();
        try
        {
            NewProjectDialog dialog = OrchardOnAuto(window);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task held = dialog.HoldNextMade(release.Task);
            Ui.Click(dialog.CreateButton, settle: false);
            Ui.PumpUntil(() => held.IsCompleted || dialog.Problem is not null, "dotnet new to make Orchard", TimeSpan.FromMinutes(5));
            Assert.True(dialog.Problem is null, $"Orchard was not made: {dialog.Problem}");
            string projects = Path.Combine(PathNames.Canonical(place), "Orchard", "Orchard");
            Assert.True(File.Exists(Path.Combine(projects, "Orchard.sln")), "dotnet new brings no solution of its own any more, so nothing is left for New Solution to take away");
            byte[] theirs = Encoding.UTF8.GetBytes("<Solution>\r\n  <!-- somebody's -->\r\n</Solution>");
            File.WriteAllBytes(Path.Combine(projects, "Theirs.slnx"), theirs);

            release.SetResult();
            Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "the solution to be made", TimeSpan.FromMinutes(5));
            Assert.True(dialog.Problem is null, $"The solution was not made: {dialog.Problem}");
            Assert.Equal(["Theirs.slnx"], Directory.EnumerateFiles(projects).Select(Path.GetFileName));
            Assert.Equal(theirs, File.ReadAllBytes(Path.Combine(projects, "Theirs.slnx")));
            Assert.Equal(["Orchard", "Orchard.Client"], window.WorkspaceModel!.Projects.Select(p => p.Name).Order(StringComparer.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>In a .sln beside the code, by the project's name: the file the template writes too, and will not write over.</summary>
    private void A_Blazor_Web_App_of_two_projects_goes_in_a_sln_in_its_own_folder()
    {
        using IDisposable theme = TestsTheme();
        MainWindow window = Started();
        try
        {
            NewProjectDialog dialog = OrchardOnAuto(window);
            dialog.SameDirectory = true;
            dialog.SolutionFormat = "sln";
            Ui.Settle();
            Assert.Equal("sln", dialog.SolutionFormat);
            Ui.Click(dialog.CreateButton, settle: false);
            Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "the solution to be made", TimeSpan.FromMinutes(5));
            Assert.True(dialog.Problem is null, $"The solution was not made: {dialog.Problem}");
            string folder = Path.Combine(PathNames.Canonical(place), "Orchard");
            Assert.Equal(["Orchard.sln"], Directory.EnumerateFiles(folder, "*.sln*").Select(Path.GetFileName));
            Assert.Equal(["Orchard", "Orchard.Client"], window.WorkspaceModel!.Projects.Select(p => p.Name).Order(StringComparer.Ordinal));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>New Solution open on a Blazor Web App on Auto called Orchard, of two projects.</summary>
    private NewProjectDialog OrchardOnAuto(MainWindow window)
    {
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);
        dialog.Folder = place;
        Type(dialog, "Orchard");
        dialog.Query = "blazor";
        Ui.Settle();
        TemplateOption mode = dialog.Chosen!.Variant("C#", null).Options.Single(o => o.Name == "InteractivityPlatform");
        ((ComboBox)dialog.Options.Editor(mode.Label)!).SelectedIndex = mode.Choices.ToList().FindIndex(c => c.Value == "Auto");
        Ui.Settle();
        return dialog;
    }

    /// <summary>New Solution from a window with a solution open builds the new solution in the window it opens in, once its
    /// session there has begun, whatever Settings' Open project in says: asked, nothing builds while the question waits, and
    /// This Window builds it there once the old solution is left; Current Window builds it there too; New Window builds it in
    /// a window of its own. The solution that was open is never built.</summary>
    private void New_Solution_from_a_window_with_a_solution_open_builds_the_new_one_in_the_window_it_opens_in(OpenProjectIn openIn)
    {
        using IDisposable theme = TestsTheme();
        Write("Old/Old.csproj", Executable);
        Write("Old/Program.cs", "System.Console.WriteLine(\"Old\");\n");
        string old = PathNames.Canonical(Path.Combine(place, "Old"));
        MainWindow window = Started(old);
        Assert.Equal(old, window.Folder);
        window.ApplySettings(window.Settings with { OpenProjectIn = openIn });
        Assert.True(window.Perform(AppActions.NewSolution), $"New Solution did not open: {Ui.Said(window)}");
        NewProjectDialog dialog = Templates(window);
        Assert.Equal("Console App", dialog.Chosen?.Name);
        dialog.Folder = place;
        Type(dialog, "Fresh");
        string framework = dialog.Framework ?? throw new InvalidOperationException("The console template offers no target framework");
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "dotnet new to make the solution", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"The solution was not made: {dialog.Problem}");
        string folder = PathNames.Canonical(Path.Combine(place, "Fresh"));
        string solution = Path.Combine(folder, $"Fresh.{dialog.SolutionFormat}");
        string oldBuilt = Path.Combine(old, "bin", "Debug", TestProjects.Framework, "Old.dll");

        MainWindow opened = window;
        if (openIn == OpenProjectIn.Ask)
        {
            OpenProjectDialog asked = window.Asking ?? throw new InvalidOperationException($"New Solution over {old} did not ask where to open it");
            Assert.False(window.IsBuilding || File.Exists(oldBuilt), "The solution open built while Open Solution asked where the new one goes");
            Ui.Click(asked.GetVisualDescendants().OfType<Button>().Single(b => (string?)b.Content == WindowWords.ThisWindow.English));
        }
        else if (openIn == OpenProjectIn.NewWindow)
        {
            opened = Assert.Single(PassengerApp.Windows, w => w != window);
            Assert.Equal(old, window.Folder);
        }
        Assert.False(File.Exists(oldBuilt), "New Solution built the solution that was open before it");
        Ui.WaitFor(() => opened.WorkspaceModel?.OpenedAs == solution, "the new solution to open", TimeSpan.FromMinutes(1));
        string built = Path.Combine(folder, "Fresh", "bin", "Debug", framework, "Fresh.dll");
        Assert.True(opened.IsBuilding || File.Exists(built), $"The new solution opened and no build of it began: {Ui.Said(opened)}");
        Ui.WaitFor(() => !opened.IsBuilding, "the new solution's build in the window it opened in", TimeSpan.FromMinutes(3));
        Assert.True(File.Exists(built), $"The new solution was not built: {Ui.Said(opened)}");
        Assert.False(window != opened && window.IsBuilding, "The window New Solution was chosen in built as the new solution opened in another");
        Assert.False(File.Exists(oldBuilt), "New Solution built the solution that was open before it");
        foreach (MainWindow each in PassengerApp.Windows.ToList())
        {
            each.Close();
        }
    }

    [Gate]
    [AvaloniaFact]
    public void New_Solution_offers_Avalonias_templates_not_installed_installs_them_and_makes_an_Avalonia_app_that_builds_and_runs()
    {
        using IDisposable theme = TestsTheme();
        // Avalonia.Templates from the run's own feed alone, and the app run headless.
        AvaloniaApp.UseFeed(place);
        RunsHeadless("Gallery");
        MainWindow window = Started();
        Ui.Click(window.Welcome.NewSolutionButton);
        NewProjectDialog dialog = Templates(window);

        TemplateFamily avalonia = dialog.Families.Single(f => f.Name == "Avalonia");
        Assert.True(avalonia.NotInstalled, "Avalonia's family is not marked not installed though dotnet new has none of it");
        Assert.Equal(["App (avalonia.app; C#,F#)", "MVVM App (avalonia.mvvm; C#,F#)", "Cross Platform Application (avalonia.xplat; C#,F#), a solution"],
            avalonia.Types.Select(t => $"{t.TypeName} ({t.ShortName}; {string.Join(',', t.Languages)}){(t.IsSolution ? ", a solution" : string.Empty)}"));
        foreach (string riders in (string[])["aspire-starter", "func", "aichatweb"])
        {
            Assert.True(dialog.Templates.Any(t => t.ShortNames.Contains(riders)), $"New Solution lists nothing that makes {riders}, which Rider offers to install");
        }
        Control row = dialog.FamilyRow("Avalonia")!;
        Assert.Contains("Not installed", row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

        dialog.Folder = place;
        Ui.Click(row);
        Assert.Equal("Avalonia .NET App", dialog.Chosen?.Name);
        Assert.Equal(["App", "MVVM App", "Cross Platform Application"], dialog.TypeNames);
        Assert.Contains("dotnet new install Avalonia.Templates", dialog.Offer, StringComparison.Ordinal);
        Assert.False(dialog.CreateButton.IsEnabled, "Create was offered for a template not installed");

        Ui.Click(dialog.InstallButton);
        Ui.WaitFor(() => !dialog.IsInstalling, "dotnet new install Avalonia.Templates", TimeSpan.FromMinutes(3));
        Assert.True(dialog.Problem is null, $"Avalonia's templates did not install: {dialog.Problem}\n{dialog.InstallOutput}");
        Assert.Contains($"Success: Avalonia.Templates@{AvaloniaApp.TemplatesVersion} installed", dialog.InstallOutput, StringComparison.Ordinal);
        Assert.True(dialog.Chosen is { Pack: null, ShortName: "avalonia.app" }, $"Once installed, the dialog went on to {dialog.Chosen?.Name} ({dialog.Chosen?.Pack?.Id ?? "installed"})");
        Assert.True(dialog.Family is { Name: "Avalonia", NotInstalled: false }, $"Once installed, the dialog's family is {dialog.Family?.Name}, not installed: {dialog.Family?.NotInstalled}");
        Assert.Null(dialog.Offer);
        Assert.True(dialog.CreateButton.IsEnabled, "Create stayed off once the template was installed");
        Assert.Contains(TestProjects.Framework, dialog.Chosen!.Frameworks("C#"));
        Assert.DoesNotContain(dialog.Templates, t => t.Pack?.Id == "Avalonia.Templates");

        ProjectTemplate crossPlatform = dialog.Family!.Types.Single(t => t.ShortName == "avalonia.xplat");
        Assert.True(crossPlatform.IsSolution, "Avalonia's cross-platform template is not taken for the solution it makes");
        dialog.TypeChooser.SelectedItem = crossPlatform;
        Ui.Settle();
        Assert.False(dialog.AsksProjectName, "A solution template asked for a project name");
        Assert.StartsWith($"dotnet new avalonia.xplat --name {dialog.SolutionName} ", dialog.Command, StringComparison.Ordinal);
        dialog.TypeChooser.SelectedItem = dialog.Family.Types.Single(t => t.ShortName == "avalonia.app");
        Ui.Settle();
        Assert.True(dialog.AsksProjectName, "A project template asked for no project name");

        dialog.SolutionName = "Gallery";
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "dotnet new to make the Avalonia app", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"The Avalonia app was not made: {dialog.Problem}");

        string folder = PathNames.Canonical(Path.Combine(place, "Gallery"));
        string project = Path.Combine(folder, "Gallery", "Gallery.csproj");
        Assert.True(window.WorkspaceModel?.OpenedAs == Path.Combine(folder, $"Gallery.{dialog.SolutionFormat}"), $"The window opened {window.WorkspaceModel?.OpenedAs ?? "nothing"}");
        Assert.DoesNotContain("AvaloniaUI.DiagnosticsSupport", File.ReadAllText(project), StringComparison.Ordinal);
        Assert.DoesNotContain("DeveloperTools", File.ReadAllText(Path.Combine(folder, "Gallery", "Program.cs")), StringComparison.Ordinal);
        Assert.Contains("<PackageReference Include=\"Avalonia.Desktop\"", File.ReadAllText(project), StringComparison.Ordinal);

        Ui.WaitFor(() => !window.IsBuilding, "the Avalonia app's build", TimeSpan.FromMinutes(4));
        // The target the template gives, which New Solution leaves as it is.
        string framework = XDocument.Load(project).Descendants("TargetFramework").Single().Value;
        Assert.True(File.Exists(Path.Combine(folder, "Gallery", "bin", "Debug", framework, "Gallery.dll")),
            $"The Avalonia app was not built: {Ui.Said(window)}\n{window.BottomPanel.Build.Document.Snapshot}");
        Ui.Press(window, Ui.Shortcut(AppActions.RunProgram));
        Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the Avalonia app to run", TimeSpan.FromMinutes(3));
        Assert.Contains("Gallery is up, showing Welcome to Avalonia!", Output(window), StringComparison.Ordinal);
        Assert.Contains("Process finished with exit code 0.", Output(window), StringComparison.Ordinal);
        window.Close();
    }

    private void Add_New_Project_puts_a_class_library_in_the_solution_folder_and_the_solution_file_gains_only_its_lines(string format, string solution, MainWindow window)
    {
        byte[] before = File.ReadAllBytes(solution);
        string[] folders = [.. Directory.EnumerateFileSystemEntries(place).Order(StringComparer.Ordinal)];
        object? server = window.CSharpService;

        Ui.Run(window, AppActions.NewProject);
        NewProjectDialog adding = Templates(window);
        Assert.Equal(PathNames.Canonical(place), adding.Folder);
        Type(adding, "Shop.Core");
        Ui.Click(adding.CreateButton);
        Assert.Equal("Project Shop.Core already exists in the solution", adding.Problem);
        adding.ProjectName = "Docs";
        Ui.Click(adding.CreateButton);
        Assert.Equal($"Project Docs already exists in this location: {Path.Combine(PathNames.Canonical(place), "Docs")} is not empty", adding.Problem);
        adding.Cancel();
        Ui.Settle();
        Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(solution)), "A project refused changed the solution file");
        Assert.Equal(folders, Directory.EnumerateFileSystemEntries(place).Order(StringComparer.Ordinal));
        Assert.Equal(["readme.md"], Directory.EnumerateFileSystemEntries(Path.Combine(place, "Docs")).Select(Path.GetFileName));
        Assert.Equal(["Shop.Core"], Directory.EnumerateFileSystemEntries(Path.Combine(place, "src")).Select(Path.GetFileName));

        Ui.ChooseFromRowMenu(window, Row(window, NodeKind.SolutionFolder, "src"), "Add", "New Project…");
        NewProjectDialog dialog = Templates(window);
        Assert.Equal(PathNames.Canonical(Path.Combine(place, "src")), dialog.Folder);
        Type(dialog, "Shop.Data");
        Assert.DoesNotContain(dialog.Templates, t => t.IsSolution);
        Ui.Click(dialog.FamilyRow("Class Library")
            ?? throw new InvalidOperationException($"New Project lists no Class Library: [{string.Join(", ", dialog.Families.Select(f => f.Name))}]"));
        Assert.Equal("Class Library", dialog.Chosen?.Name);
        Assert.Equal("Shop.Data", dialog.ProjectName);
        Ui.Click(dialog.CreateButton);
        Ui.WaitFor(() => !dialog.IsVisible || dialog.Problem is not null, "dotnet new to make the class library", TimeSpan.FromMinutes(5));
        Assert.True(dialog.Problem is null, $"The class library was not made: {dialog.Problem}");
        Assert.True(File.Exists(Path.Combine(place, "src", "Shop.Data", "Shop.Data.csproj")), "The class library was not made in the solution folder's folder on disk");

        string[] added = Added(before, File.ReadAllBytes(solution), format);
        if (format == "slnx")
        {
            Assert.Equal(["    <Project Path=\"src/Shop.Data/Shop.Data.csproj\" />\n"], added);
        }
        else
        {
            string id = Regex.Match(added[0], "^Project\\(\"\\{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC\\}\"\\) = \"Shop.Data\", \"src\\\\Shop.Data\\\\Shop.Data.csproj\", \"(\\{[0-9A-F-]{36}\\})\"\r\n$").Groups[1].Value;
            Assert.True(id.Length > 0, $"The project's line is not as Visual Studio writes it: {added[0]}");
            Assert.Equal(
            [
                added[0], "EndProject\r\n",
                $"\t\t{id}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n", $"\t\t{id}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n",
                $"\t\t{id}.Release|Any CPU.ActiveCfg = Release|Any CPU\r\n", $"\t\t{id}.Release|Any CPU.Build.0 = Release|Any CPU\r\n",
                $"\t\t{id} = {{B1000000-0000-0000-0000-000000000002}}\r\n",
            ], added);
        }

        // A first look at a solution this small opens each project: the one just made stands open as its sibling does.
        ExplorerNode[] src = [.. window.ExplorerView.Tree.Rows.SkipWhile(r => r.Name != "src").TakeWhile((r, i) => i == 0 || r.Depth > 1)];
        string shown = string.Join(" | ", src.Select(r => r.Name + (r.IsExpanded ? "+" : "")));
        Assert.True(src.Where(r => r.Depth <= 2).Select(r => r.Name).SequenceEqual(["src", "Shop.Core", "Shop.Data"])
            && src.Where(r => r.Kind == NodeKind.Project).All(r => r.IsExpanded) && window.ExplorerView.Selected is { Kind: NodeKind.Project, Name: "Shop.Data" },
            $"The solution folder src shows {shown}, {window.ExplorerView.Selected?.Name ?? "nothing"} chosen, where New Project's Shop.Data stands open and chosen beside Shop.Core, open as a solution this small opens each project");
        string made = PathNames.Canonical(Path.Combine(place, "src", "Shop.Data", "Shop.Data.csproj"));
        Assert.True(window.ExplorerView.OpenRows().GetValueOrDefault(solution)?.Contains(made) == true,
            $"The rows the window keeps open under the solution leave out Shop.Data, so the folder opened again shows it closed: [{string.Join(", ", window.ExplorerView.OpenRows().GetValueOrDefault(solution) ?? [])}]");
        Assert.Contains("Shop.Data", window.WorkspaceModel!.Projects.Select(p => p.Name));
        Assert.False(ReferenceEquals(server, window.CSharpService), "The language server was not started again with the new project");
        Assert.Equal(solution, window.CSharpService?.Session?.Solution);
    }

    /// <summary>New Project of an xUnit project in a solution whose packages are managed centrally: its references name no
    /// version, Directory.Packages.props gains those it lacked beside those it has (one it pins at another version kept as
    /// the reference's VersionOverride), and the project restores, from the stand-in feed alone, and builds; one Undo takes
    /// the project and the versions back.</summary>
    private void New_Project_where_packages_are_managed_centrally_puts_its_versions_in_Directory_Packages_props_so_it_restores_and_builds()
    {
        TestProjects.NeedsOwnFeedPacks();
        // The versions xUnit's template writes, each a stand-in on the feed; xunit's carries the Fact its test compiles with.
        string probe = Path.Combine(TestFolders.Create("xunit-probe-"), "Probe");
        ChildResult probed = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ProjectTemplates.NewCommand(
            ["xunit", "--name", "Probe", "--output", probe, "--framework", TestProjects.Framework, "--no-restore", "--no-update-check"], place), limit: TimeSpan.FromMinutes(3))),
            "dotnet new xunit to read the versions it writes", TimeSpan.FromMinutes(3) + TestFolders.Spare);
        Assert.True(probed.Succeeded, $"dotnet new xunit made nothing to read its versions from:\n{probed.Output}{probed.Error}");
        Dictionary<string, string> written = ProjectEdits.VersionedPackages(File.ReadAllText(Path.Combine(probe, "Probe.csproj")))
            .ToDictionary(p => p.Id, p => p.Version, StringComparer.OrdinalIgnoreCase);
        TestFolders.Delete(Path.GetDirectoryName(probe)!);
        Assert.True(written.ContainsKey("xunit") && written.ContainsKey("coverlet.collector") && written.Count > 2,
            $"xUnit's template no longer writes the packages this test pins: [{string.Join(", ", written)}]");
        using StandInFeed feed = new();
        foreach ((string id, string version) in written)
        {
            feed.Add(id, version, id != "xunit" ? null : new Dictionary<string, string>
            {
                ["build/xunit.targets"] = "<Project>\n  <ItemGroup>\n    <Compile Include=\"$(MSBuildThisFileDirectory)Fact.cs\" Visible=\"false\" />\n  </ItemGroup>\n</Project>\n",
                ["build/Fact.cs"] = "namespace Xunit;\n\npublic sealed class FactAttribute : System.Attribute\n{\n}\n",
            });
        }
        Write("nuget.config", $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="stand-in" value="{feed.Index}" protocolVersion="3" allowInsecureConnections="true" />
              </packageSources>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        string Pinned(string id, string version) => $"    <PackageVersion Include=\"{id}\" Version=\"{version}\" />\n";
        string Props(IEnumerable<(string Id, string Version)> pins) =>
            "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n  <ItemGroup>\n"
            + string.Concat(pins.OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).Select(p => Pinned(p.Id, p.Version))) + "  </ItemGroup>\n</Project>\n";
        Write("Directory.Packages.props", Props([("coverlet.collector", "0.9.0"), ("xunit", written["xunit"])]));
        string props = PathNames.Canonical(Path.Combine(place, "Directory.Packages.props"));
        byte[] before = File.ReadAllBytes(props);
        WriteShop("slnx");
        MainWindow window = Ui.OpenFolder(place, languageServer: false);
        try
        {
            Ui.Run(window, AppActions.NewProject);
            NewProjectDialog dialog = NewServiceSetupTests.Opened(window);
            NewServiceSetupTests.Choose(dialog, "xunit");
            dialog.ProjectName = "Shop.Tests";
            dialog.Framework = TestProjects.Framework;
            NewServiceSetupTests.Created(dialog, "the xUnit project");
            Assert.Null(NewServiceSetupTests.SetUp(window));

            string folder = Path.Combine(PathNames.Canonical(place), "Shop.Tests");
            string project = File.ReadAllText(Path.Combine(folder, "Shop.Tests.csproj"));
            Assert.True(!Regex.IsMatch(project, "\\sVersion=") && project.Contains($"<PackageReference Include=\"coverlet.collector\" VersionOverride=\"{written["coverlet.collector"]}\" />", StringComparison.Ordinal),
                $"The new project's references are not in central package management's form, coverlet.collector's version its override:\n{project}");
            Assert.Equal(Props(written.Select(w => (w.Key, w.Key == "coverlet.collector" ? "0.9.0" : w.Value))), File.ReadAllText(props));
            Assert.True(File.Exists(Path.Combine(folder, "obj", "project.assets.json")), $"The new project was not restored: {window.Status}");
            LaunchUpToDateTests.Built(window, AppActions.Build, succeeds: true, "Build Solution with the new project");

            window.Confirm = (_, _, _) => Task.FromResult(true);
            Ui.ClickRow(window, Row(window, NodeKind.Solution, "Shop"));
            Ui.Run(window, EditorActions.Undo);
            Assert.False(Directory.Exists(folder), $"Undo left the new project's folder: {window.Status}");
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(props)), $"Undo left Directory.Packages.props as\n{File.ReadAllText(props)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>That the templates the dialog lists are those dotnet new list reports, Console App first.</summary>
    private static void TemplatesListedAsDotnetNewLists(NewProjectDialog dialog)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string[] types = ["project", "solution"];
        ChildResult[] results = Ui.Await(Waiting.Apart(() => Task.WhenAll(types.Select(type =>
            ChildProcesses.RunAsync(ProjectTemplates.NewCommand(["list", "--type", type, "--columns-all"], home), limit: TimeSpan.FromMinutes(3), cancel: cancel))), cancel),
            "dotnet new list --type project and solution", TimeSpan.FromMinutes(3) + TestFolders.Spare);
        List<Listed> expected = [];
        string said = string.Empty;
        for (int i = 0; i < types.Length; i++)
        {
            string type = types[i];
            ChildResult listed = results[i];
            // 103: none of the type is installed.
            Assert.True(listed.Succeeded || (type == "solution" && listed.ExitCode == 103), $"dotnet new list failed:\n{listed.Output}{listed.Error}");
            expected.AddRange(listed.Succeeded ? Table(listed.Output) : []);
            said += listed.Output;
        }
        Assert.True(expected.Count > 0, $"dotnet new list listed no project templates:\n{said}");
        List<string> missing = [];
        // Those not installed, the known packages' kinds dotnet new has not got, are no row of its list, nor Passenger's own.
        List<ProjectTemplate> unmatched = [.. dialog.Templates.Where(t => t.Pack is null && !t.PassengersOwn)];
        foreach (Listed row in expected)
        {
            ProjectTemplate? match = unmatched.FirstOrDefault(t => t.ShortNames.SequenceEqual(row.ShortNames) && t.Languages.SequenceEqual(row.Languages)
                && (row.Name.EndsWith("...", StringComparison.Ordinal) ? t.Name.StartsWith(row.Name[..^3], StringComparison.Ordinal) : t.Name == row.Name));
            if (match is null)
            {
                missing.Add($"{row.Name} ({string.Join(',', row.ShortNames)}; {string.Join(',', row.Languages)})");
            }
            else
            {
                unmatched.Remove(match);
            }
        }
        Assert.True(missing.Count == 0 && unmatched.Count == 0,
            $"The dialog does not list what dotnet new list reports. Not listed: [{string.Join("; ", missing)}]. Listed but not reported: "
            + $"[{string.Join("; ", unmatched.Select(t => $"{t.Name} ({string.Join(',', t.ShortNames)}; {string.Join(',', t.Languages)})"))}]\n{said}");
        Assert.Equal("Console App", dialog.Templates[0].Name);
        // WPF and Windows Forms are listed everywhere, WPF marked off Windows, where its apps build but do not run.
        Assert.All(dialog.Templates.Where(t => t.Classifications.Any(c => c is "WPF" or "WinForms")),
            t => Assert.True((t.WindowsOnly is not null) == (!OperatingSystem.IsWindows() && !t.IsForms), $"{t.Name} is {(t.WindowsOnly is null ? "not " : string.Empty)}marked Windows only here"));
    }

    /// <summary>One row of dotnet new list's table: its name (cut short with "..." when long), short names, languages
    /// (the default's brackets taken off) and tags.</summary>
    private sealed record Listed(string Name, string[] ShortNames, string[] Languages, string[] Tags);

    /// <summary>dotnet new list's table, read by the columns its rule of dashes marks.</summary>
    private static IEnumerable<Listed> Table(string output)
    {
        string[] lines = output.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        int rule = Array.FindIndex(lines, l => l.StartsWith("---", StringComparison.Ordinal));
        Assert.True(rule > 0, $"dotnet new list wrote no table:\n{output}");
        List<int> starts = [.. Regex.Matches(lines[rule], "-+").Select(m => m.Index)];
        string[] headers = [.. starts.Select((start, i) => Cell(lines[rule - 1], start, i + 1 < starts.Count ? starts[i + 1] : null))];
        int Column(string name) => Array.IndexOf(headers, name) is var at and >= 0 ? at : throw new InvalidOperationException($"dotnet new list has no {name} column: [{string.Join(", ", headers)}]");
        int name = Column("Template Name");
        int shortName = Column("Short Name");
        int language = Column("Language");
        int tags = Column("Tags");
        foreach (string line in lines.Skip(rule + 1).Where(l => l.Trim().Length > 0))
        {
            string[] cells = [.. starts.Select((start, i) => Cell(line, start, i + 1 < starts.Count ? starts[i + 1] : null))];
            yield return new Listed(cells[name], cells[shortName].Split(','), [.. cells[language].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim('[', ']'))],
                cells[tags].Split('/'));
        }

        static string Cell(string line, int start, int? end) =>
            start >= line.Length ? string.Empty : line[start..Math.Min(line.Length, end ?? line.Length)].Trim();
    }

    /// <summary>The dialog the action opened, once dotnet new's templates are listed in it.</summary>
    private static NewProjectDialog Templates(MainWindow window)
    {
        Ui.Settle();
        NewProjectDialog dialog = Assert.Single(window.OwnedWindows.OfType<NewProjectDialog>());
        Ui.WaitFor(() => dialog.TemplatesRead.IsCompleted, "dotnet new's templates to be read", TimeSpan.FromMinutes(3));
        Assert.True(dialog.Templates.Count > 0, $"The dialog lists no templates: {dialog.Problem}");
        Assert.True(dialog.FocusManager?.GetFocusedElement() is TextBox { IsFocused: true } name && TopLevel.GetTopLevel(name) == dialog,
            $"The dialog opened without the name box having the keys: {dialog.FocusManager?.GetFocusedElement()} has them");
        return dialog;
    }

    /// <summary>Makes the Avalonia app of a name that goes in the test's folder run headless, through its BuildAvaloniaApp:
    /// the folder's Directory.Build.targets gives it Avalonia's headless platform and a Main of its own that says when the
    /// app's window is up and ends it. So the app opens no window on the screen, and runs where there is none.</summary>
    private void RunsHeadless(string name)
    {
        Write("Directory.Build.targets", $"""
            <Project>
              <PropertyGroup Condition="'$(MSBuildProjectName)' == '{name}'">
                <StartupObject>Headless</StartupObject>
              </PropertyGroup>
              <ItemGroup Condition="'$(MSBuildProjectName)' == '{name}'">
                <PackageReference Include="Avalonia.Headless" Version="{AvaloniaApp.Version}" />
                <Compile Include="$(MSBuildThisFileDirectory)Headless.cs" />
              </ItemGroup>
            </Project>
            """);
        Write("Headless.cs", $$"""
            using Avalonia;
            using Avalonia.Controls.ApplicationLifetimes;
            using Avalonia.Headless;
            using Avalonia.Threading;

            internal static class Headless
            {
                [System.STAThread]
                public static int Main(string[] args) => {{name}}.Program.BuildAvaloniaApp()
                    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                    .AfterSetup(_ => Dispatcher.UIThread.Post(() =>
                    {
                        if (Application.Current!.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                        {
                            System.Console.WriteLine($"{desktop.MainWindow?.Title} is up, showing {desktop.MainWindow?.Content}");
                            desktop.Shutdown();
                        }
                    }))
                    .StartWithClassicDesktopLifetime(args);
            }
            """);
    }

    /// <summary>The window a person starts, its state in the test's folder, on the Welcome screen or the folder given;
    /// without the C# language server, which nothing its tests check asks of (the builds and runs are dotnet's), as are the
    /// windows a new solution opens in.</summary>
    private MainWindow Started(string? folder = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        window.Start(folder is null ? LaunchOptions.Empty : LaunchOptions.Empty with { Folder = folder });
        Ui.Settle();
        return window;
    }

    private MainWindow Open() => Ui.OpenFolder(place);

    /// <summary>Shop: Shop.Web at the solution's top, and Shop.Core in the solution folder src, each in its folder on disk,
    /// restored.</summary>
    private string WriteShop(string format)
    {
        string solution = WriteShopFiles(format);
        Restore.Run(solution);
        return solution;
    }

    /// <summary>Writes Shop.Web, src/Shop.Core and the Shop solution file without restoring.</summary>
    private string WriteShopFiles(string format)
    {
        Write("Shop.Web/Shop.Web.csproj", Executable);
        Write("Shop.Web/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        Write("src/Shop.Core/Shop.Core.csproj", Library);
        Write("src/Shop.Core/Order.cs", "namespace Shop.Core;\n\npublic class Order\n{\n}\n");
        string solution = Path.Combine(place, $"Shop.{format}");
        File.WriteAllBytes(solution, new UTF8Encoding(false).GetBytes(format == "slnx" ? Slnx : Sln));
        return PathNames.Canonical(solution);
    }

    /// <summary>Awaits <paramref name="task"/> suppressing its exception so cleanup waits for background restores.</summary>
    private static async Task ObserveAsync(Task task) => await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>The lines a solution file gained, each with its line ending: what is left once they are taken out must be the
    /// file as it was, byte for byte, its byte order mark and line endings included.</summary>
    private static string[] Added(byte[] before, byte[] after, string format)
    {
        Assert.True(after.AsSpan().StartsWith(Encoding.UTF8.Preamble) == before.AsSpan().StartsWith(Encoding.UTF8.Preamble), $"The .{format}'s byte order mark changed");
        List<string> was = Lines(Encoding.UTF8.GetString(before));
        List<string> now = Lines(Encoding.UTF8.GetString(after));
        List<string> added = [];
        int at = 0;
        foreach (string line in now)
        {
            if (at < was.Count && was[at] == line)
            {
                at++;
            }
            else
            {
                added.Add(line);
            }
        }
        Assert.True(at == was.Count, $"The .{format} lost or changed lines it had, where only the new project's were to be added:\n{Encoding.UTF8.GetString(after)}");
        return [.. added];

        static List<string> Lines(string text) => [.. Regex.Matches(text, "[^\n]*\n|[^\n]+$").Select(m => m.Value)];
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    private static ExplorerNode Row(MainWindow window, NodeKind kind, string name) =>
        window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Kind == kind && r.Name == name)
        ?? throw new InvalidOperationException($"The Explorer shows no {kind} {name}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");

    /// <summary>Text typed where the keys are.</summary>
    private static void Type(TopLevel window, string text)
    {
        window.KeyTextInput(text);
        Ui.Settle();
    }

    private void Write(string relative, string text) => TestFolders.Write(place, relative, text);

    /// <summary>Puts the tests' theme back once a window that keeps its settings has put the person's in force.</summary>
    private static IDisposable TestsTheme() => new ThemeBack(Avalonia.Application.Current!.RequestedThemeVariant);

    private sealed class ThemeBack(Avalonia.Styling.ThemeVariant? theme) : IDisposable
    {
        public void Dispose() => Avalonia.Application.Current!.RequestedThemeVariant = theme;
    }
}
