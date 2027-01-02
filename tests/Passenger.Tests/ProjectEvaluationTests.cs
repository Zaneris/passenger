using System.Text.Json;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The Solution view shows each project as MSBuild evaluates it, in the project host: its conditions, imports
/// (Directory.Build.props, central package management) and wildcards as a build sees them; a project file edited on disk
/// shows anew; and a folder opened again shows its projects from the cache of their last evaluation, evaluating none whose
/// inputs did not change.</summary>
public sealed class ProjectEvaluationTests : IDisposable
{
    /// <summary>A package referenced under a condition that is false, one under a condition the repository's props make true,
    /// one whose version is central; .cs files of a folder removed, and those of a folder outside the project taken in by a
    /// wildcard but one folder of them excluded, each at a link of the project's.</summary>
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Humanizer.Core" />
            <PackageReference Include="Newtonsoft.Json" Condition="'$(TargetFramework)' == 'net8.0'" />
            <PackageReference Include="Serilog" Condition="'$(ShopLogs)' == 'true'" />
            <Compile Remove="Legacy/**" />
            <Compile Include="../Shared/**/*.cs" Exclude="../Shared/Obsolete/**" Link="Shared/%(RecursiveDir)%(Filename)%(Extension)" />
          </ItemGroup>
        </Project>

        """;

    /// <summary>Serilog's version, whose package the solution's restore puts in the package cache for the restore the
    /// language server makes; Humanizer.Core's is one the solution's own projects take.</summary>
    private static readonly string Serilog = AvaloniaApp.Metadata("ProjectEvaluationSerilogVersion");

    private readonly string folder = PathNames.Canonical(TestFolders.Create("evaluation-"));

    public ProjectEvaluationTests()
    {
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        Write("Directory.Build.props", $"<Project>\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ShopLogs>true</ShopLogs>\n  </PropertyGroup>\n</Project>\n");
        Write("Directory.Packages.props", $"""
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Humanizer.Core" Version="2.14.1" />
                <PackageVersion Include="Newtonsoft.Json" Version="13.0.3" />
                <PackageVersion Include="Serilog" Version="{Serilog}" />
              </ItemGroup>
            </Project>

            """);
        Write("App/App.csproj", Project);
        Write("App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        Write("App/Legacy/Old.cs", "class Old\n{\n}\n");
        Write("Shared/Helper.cs", "class Helper\n{\n}\n");
        Write("Shared/Text/Words.cs", "class Words\n{\n}\n");
        Write("Shared/Obsolete/Gone.cs", "class Gone\n{\n}\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The gate's eight window checks of a project's evaluation, as one flow: its files and packages as
    /// MSBuild evaluates them, an edit on disk, a host that does not read ended and replaced, a folder opened again, a
    /// Directory.Build file come above, a first restore and folder links. A run whose window closed stays a test of its
    /// own, as it dispatches each window to the session's thread, which a flow's window test holds.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_project_evaluations_hold_as_one_flow()
    {
        Flow.StepApart<ProjectEvaluationTests>("a project shows its files and packages as MSBuild evaluates its conditions imports wildcards and central versions", t => t.A_project_shows_its_files_and_packages_as_MSBuild_evaluates_its_conditions_imports_wildcards_and_central_versions());
        Flow.StepApart<ProjectEvaluationTests>("an evaluation waiting to land gives way to input wherever its round ends", t => t.An_evaluation_waiting_to_land_gives_way_to_input_wherever_its_round_ends());
        Flow.StepApart<ProjectEvaluationTests>("a project file edited on disk shows what it says now", t => t.A_project_file_edited_on_disk_shows_what_it_says_now());
        Flow.StepApart<ProjectEvaluationTests>("a project host whose answer does not read is ended and the next change is evaluated by a new one", t => t.A_project_host_whose_answer_does_not_read_is_ended_and_the_next_change_is_evaluated_by_a_new_one());
        Flow.StepApart<ProjectEvaluationTests>("a folder opened again shows its projects from their last evaluation before any is evaluated again", t => t.A_folder_opened_again_shows_its_projects_from_their_last_evaluation_before_any_is_evaluated_again());
        Flow.StepApart<ProjectEvaluationTests>("a directory build file made above an open project shows what it adds", t => t.A_directory_build_file_made_above_an_open_project_shows_what_it_adds());
        Flow.StepApart<ProjectEvaluationTests>("a folder opened again evaluates a project whose directory build file came while it was closed", t => t.A_folder_opened_again_evaluates_a_project_whose_directory_build_file_came_while_it_was_closed());
        Flow.StepApart<ProjectEvaluationTests>("a project is evaluated again once its first restore writes what it imports and kept so", t => t.A_project_is_evaluated_again_once_its_first_restore_writes_what_it_imports_and_kept_so());
        Flow.StepApart<ProjectEvaluationTests>("a project holding folder links back up its own tree keeps its real folders alone as what its evaluation and build read", t => t.A_project_holding_folder_links_back_up_its_own_tree_keeps_its_real_folders_alone_as_what_its_evaluation_and_build_read());
    }

    /// <summary>A wait that gives up names what the project host has not answered, the project of the file shown and those
    /// it references load in the language server first, a design-time build that read a file since written again stands no
    /// more, and a batch of one evaluation lands at its project's cost, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_projects_evaluation_names_what_it_waits_for_and_loads_the_file_shown_first()
    {
        Flow.StepApart<ProjectEvaluationTests>("a wait that gives up names what the project host has not answered", t => t.A_wait_that_gives_up_names_what_the_project_host_has_not_answered());
        Flow.StepApart<ProjectEvaluationTests>("the project of the file shown and those it references load in the language server before the rest", t => t.The_project_of_the_file_shown_and_those_it_references_load_in_the_language_server_before_the_rest());
        Flow.StepApart<ProjectEvaluationTests>("a design-time build that read a file since written again stands no more", t => t.A_design_time_build_that_read_a_file_since_written_again_stands_no_more());
        Flow.StepApart<ProjectEvaluationTests>("a project of no SDK is its own framework alone whatever frameworks a Directory.Build.props above it names", t => t.A_project_of_no_SDK_is_its_own_framework_alone_whatever_frameworks_a_Directory_Build_props_above_it_names());
        Flow.StepApart<ProjectEvaluationTests>("a batch of one projects evaluation costs the window what it does in a solution of a few", t => t.A_batch_of_one_projects_evaluation_costs_the_window_what_it_does_in_a_solution_of_a_few());
    }

    private void A_project_shows_its_files_and_packages_as_MSBuild_evaluates_its_conditions_imports_wildcards_and_central_versions()
    {
        MainWindow window = Open();
        Assert.Equal(TestProjects.Framework, Row(window, NodeKind.Project, "App").Detail?.English);
        Assert.Equal(["Dependencies", "Shared", "Program.cs"], Children(window, "App"));
        Assert.Equal(["Text", "Helper.cs"], Children(window, "Shared"));
        Assert.Equal(["Words.cs"], Children(window, "Text"));
        Assert.Equal([(TestProjects.Framework, null), ("Humanizer.Core", "2.14.1"), ("Serilog", Serilog)],
            Children(window, "Dependencies").Select(name => (name, Row(window, null, name).Detail?.English)));
        Assert.Equal(PathNames.Canonical(Path.Combine(folder, "Shared", "Text", "Words.cs")), Row(window, NodeKind.File, "Words.cs").Path);
        window.Close();
    }

    /// <summary>An evaluation the host answered while the window's thread was busy waits there below input (#3392): work at
    /// input's priority, as a key or a click comes, runs before it, whether its round's end was queued before that work or
    /// after it (#3740). It lands once input has gone, and only then is the round over, its projects complete and kept for the
    /// folder's next opening; the folder let go before it lands, it is dropped and never kept.</summary>
    private void An_evaluation_waiting_to_land_gives_way_to_input_wherever_its_round_ends()
    {
        foreach ((bool endsFirst, bool letGo) in ((bool, bool)[])[(true, false), (false, false), (true, true)])
        {
            string settings = TestFolders.Create("settings-");
            string order = endsFirst ? "queued before the input" : "queued after the input";
            MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
            window.Show();
            window.KeepLayout();
            TaskCompletionSource asks = new();
            TaskCompletionSource ends = new();
            Task? reached = null;
            Task? answered = null;
            window.OpenFolder(Path.Combine(folder, "Shop.slnx"), opened: () =>
            {
                reached = window.Session.Models.HoldEvaluation(PathNames.Canonical(Path.Combine(folder, "App", "App.csproj")), asks.Task);
                answered = window.Session.Models.HoldRoundEnd(ends.Task);
            });
            Ui.PumpUntil(() => reached?.IsCompleted == true, "the first round held before it asks the host");
            Passenger.App.Workspace.ProjectModels models = window.Session.Models;
            int landed = 0;
            bool completeBefore = false;
            void Counted(object? sender, IReadOnlyCollection<string> changed)
            {
                landed += changed.Count;
                completeBefore |= models.IsComplete || models.Idle.IsCompleted;
            }
            models.Changed += Counted;
            try
            {
                bool? waits = null;
                (int Landed, bool Over)? ahead = null;
                asks.SetResult();
                // Queued behind the round's asking of the host, this holds the window's thread until the answer waits to land.
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    waits = Waiting.Until(() => answered!.IsCompleted && models.Landing, TimeSpan.FromSeconds(60));
                    if (endsFirst)
                    {
                        End();
                    }
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => ahead = (landed, models.IsComplete || models.Idle.IsCompleted), Avalonia.Threading.DispatcherPriority.Input);
                    if (!endsFirst)
                    {
                        End();
                    }
                    if (letGo)
                    {
                        window.Perform(AppActions.CloseSolution);
                    }
                }, Avalonia.Threading.DispatcherPriority.Background);
                Ui.PumpUntil(() => waits is not null, "the window's thread held until the host answered");
                Assert.True(waits, "App's evaluation never came back to land once the round was let go");
                if (letGo)
                {
                    Assert.True(window.Folder is null, $"The solution did not close: {window.Status}");
                    Ui.Settle();
                    Assert.True(landed == 0 && models.Evaluations == 0, $"The folder let go, {landed} of its evaluations still landed");
                }
                else
                {
                    Ui.PumpUntil(() => ahead is not null, "work at input's priority run");
                    Assert.True(ahead == (0, false), $"With the round's end {order}, work at input's priority waited behind {ahead!.Value.Landed} evaluation(s) queued before it, as a key or a click would, the round {(ahead.Value.Over ? "over" : "under way")}");
                    Ui.WaitFor(() => landed > 0 && models.Idle.IsCompleted, "App's evaluation landed and the round over once input had gone");
                    Assert.True(!completeBefore && models.IsComplete, $"With the round's end {order}, the round was said to be over {(completeBefore ? "before its evaluations landed" : "with its projects not complete")}");
                }
            }
            finally
            {
                models.Changed -= Counted;
                asks.TrySetResult();
                ends.TrySetResult();
            }
            window.Close();
            MainWindow again = Keeping(settings, languageServer: false);
            Assert.True(again.Session.Models.Evaluations == (letGo ? 1 : 0),
                $"With the round's end {order}{(letGo ? " and the folder let go before it" : "")}, the folder opened again had {again.Session.Models.Evaluations} project(s) evaluated, where what landed is kept and what was dropped is not");
            again.Close();

            // From a thread of its own, so that the round's end is queued on the window's thread as this returns.
            void End()
            {
                Task ended = Waiting.Apart(() => ends.SetResult());
                Assert.True(Waiting.Until(() => ended.IsCompleted, TimeSpan.FromSeconds(60)), "The round's end was never let go");
            }
        }
    }

    private void A_project_file_edited_on_disk_shows_what_it_says_now()
    {
        MainWindow window = Open();
        Assert.Contains("Serilog", Children(window, "Dependencies"));
        Write("App/App.csproj", Project.Replace("""<Compile Remove="Legacy/**" />""", """<Compile Remove="Program.cs" />""")
            .Replace("""'$(ShopLogs)' == 'true'""", """'$(ShopLogs)' == 'false'"""));
        Ui.WaitFor(() => !window.ExplorerView.Tree.Rows.Any(r => r.Name == "Serilog"), "the Dependencies to drop the package the project's condition now leaves out");
        Assert.Equal(["Dependencies", "Legacy", "Shared"], Children(window, "App"));
        Assert.Equal(["Old.cs"], Children(window, "Legacy"));
        window.Close();
    }

    /// <summary>A test's wait that gives up says what the project hosts were asked and have not answered, which no quiet
    /// wait waits for: a hold of the folder's host's design-time builds, unanswered until released, named with its host.</summary>
    private void A_wait_that_gives_up_names_what_the_project_host_has_not_answered()
    {
        MainWindow window = Open();
        ProjectHost host = Ui.Await(Waiting.Apart(() => ProjectHosts.ForAsync(folder)), "the folder's project host");
        using CancellationTokenSource release = new();
        Ui.Await(Waiting.Apart(() => host.HoldAsync(_ => { }, release.Token)), "the host's design-time builds held");
        TimeoutException gaveUp = Assert.Throws<TimeoutException>(() => Ui.WaitFor(() => false, "nothing that comes", TimeSpan.FromSeconds(1)));
        release.Cancel();
        Assert.Contains($"Project host (process {host.ProcessId}): {HostMethods.Hold}, request ", gaveUp.Message, StringComparison.Ordinal);
        Ui.WaitFor(() => !ProjectHosts.Unanswered().Contains($": {HostMethods.Hold}, ", StringComparison.Ordinal), "the hold, released, to be answered");
        window.Close();
    }

    /// <summary>A host whose answer does not read, as one of another build's could write, is ended and the evaluation asked
    /// of it fails; the next change is evaluated by a host started anew.</summary>
    private void A_project_host_whose_answer_does_not_read_is_ended_and_the_next_change_is_evaluated_by_a_new_one()
    {
        MainWindow window = Open();
        Assert.Contains("Serilog", Children(window, "Dependencies"));
        ProjectHost spoiled = Ui.Await(Waiting.Apart(() => ProjectHosts.ForAsync(folder)), "the folder's project host");
        spoiled.SpoilNext(HostMethods.Evaluate);
        Write("App/App.csproj", Project.Replace("""<Compile Remove="Legacy/**" />""", """<Compile Remove="Legacy/Old.cs" />"""));
        Ui.WaitFor(() => spoiled.HasExited, "the host whose answer did not read to be ended");
        Ui.Settle();
        Ui.WaitFor(() => Ui.IdeLog().Contains("could not evaluate the projects", StringComparison.Ordinal)
            && Ui.IdeLog().Contains("the project host's answer could not be read", StringComparison.Ordinal), "the evaluation asked of it to fail, saying why");

        Write("App/App.csproj", Project.Replace("""'$(ShopLogs)' == 'true'""", """'$(ShopLogs)' == 'false'"""));
        Ui.WaitFor(() => !window.ExplorerView.Tree.Rows.Any(r => r.Name == "Serilog"), "the next change's evaluation to drop the package its condition now leaves out");
        Assert.Null(window.Session.Models.Problem);
        int now = Ui.Await(Waiting.Apart(() => ProjectHosts.ForAsync(folder)), "the folder's project host now").ProcessId;
        Assert.True(now != spoiled.ProcessId, "The next evaluation was asked of the host whose answer did not read");
        window.Close();
    }

    private void A_folder_opened_again_shows_its_projects_from_their_last_evaluation_before_any_is_evaluated_again()
    {
        string settings = TestFolders.Create("settings-");
        MainWindow first = new() { Width = 1200, Height = 800, StateFolder = settings };
        first.Show();
        first.KeepLayout();
        first.OpenFolder(Path.Combine(folder, "Shop.slnx"));
        Ui.Settle();
        Assert.True(first.Session.Models.Evaluations > 0, "The folder's first opening evaluated nothing");
        WaitForRestore(first);
        first.Close();

        MainWindow second = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        second.Show();
        second.KeepLayout();
        second.OpenFolder(Path.Combine(folder, "Shop.slnx"));
        // The cache is read off the window's thread, its tree shown as it lands.
        Ui.Settle();
        Assert.True(second.Session.Models.Evaluations == 0,
            $"Opened again with nothing changed, the folder had {second.Session.Models.Evaluations} project(s) evaluated again rather than shown from the cache");
        Assert.Equal(["Dependencies", "Shared", "Program.cs"], Children(second, "App"));
        Assert.Contains("Serilog", Children(second, "Dependencies"));

        // A file a project's wildcard takes in, made while it was closed, has that project evaluated again as it opens.
        second.Close();
        Write("Shared/Text/Letters.cs", "class Letters\n{\n}\n");
        MainWindow third = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        third.Show();
        third.KeepLayout();
        third.OpenFolder(Path.Combine(folder, "Shop.slnx"));
        Ui.Settle();
        Assert.Equal(1, third.Session.Models.Evaluations);
        Assert.Equal(["Text", "Helper.cs"], Children(third, "Shared"));
        Assert.Equal(["Letters.cs", "Words.cs"], Children(third, "Text"));
        third.Close();
    }

    private void A_directory_build_file_made_above_an_open_project_shows_what_it_adds()
    {
        MainWindow window = Open();
        Assert.DoesNotContain("Newtonsoft.Json", Children(window, "Dependencies"));
        // Above the project's folder, where only MSBuild's look upward for the file reaches.
        Write("Directory.Build.targets", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"Newtonsoft.Json\" />\n  </ItemGroup>\n</Project>\n");
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Name == "Newtonsoft.Json"), "the Dependencies to show the package the new Directory.Build.targets adds");
        Assert.Equal("13.0.3", Row(window, null, "Newtonsoft.Json").Detail?.English);
        window.Close();
    }

    /// <summary>A classic .NET Framework project reads its TargetFrameworkVersion alone, so a Directory.Build.props above it
    /// naming TargetFrameworks for the SDK's projects beside it gives it none of them: it is net462 alone, and Target
    /// Framework offers no other (#3233).</summary>
    private void A_project_of_no_SDK_is_its_own_framework_alone_whatever_frameworks_a_Directory_Build_props_above_it_names()
    {
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Legacy/Legacy.csproj\" />\n</Solution>\n");
        Write("Legacy/Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <TargetFrameworks>net8.0;net9.0;net10.0</TargetFrameworks>\n  </PropertyGroup>\n</Project>\n");
        Write("Legacy/Legacy.csproj", """
            <?xml version="1.0" encoding="utf-8"?>
            <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
              <PropertyGroup>
                <OutputType>Library</OutputType>
                <TargetFrameworkVersion>v4.6.2</TargetFrameworkVersion>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Old.cs" />
              </ItemGroup>
              <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
            </Project>

            """);
        Write("Legacy/Old.cs", "class Old\n{\n}\n");
        MainWindow window = Open();
        Ui.WaitFor(() => window.Session.Projects.Any(p => p.Name == "Legacy" && p.TargetFrameworks.Count > 0), "the classic project's evaluation");
        ProjectModel legacy = window.Session.Projects.Single(p => p.Name == "Legacy");
        Assert.True(legacy.TargetFrameworks.SequenceEqual(["net462"]),
            $"A classic project builds for its TargetFrameworkVersion alone, but shows [{string.Join(", ", legacy.TargetFrameworks)}], the frameworks the Directory.Build.props above it names");
        Assert.Empty(Passenger.App.Workspace.TargetFrameworkChoices.Offered(legacy));
        window.Close();
    }

    private void A_folder_opened_again_evaluates_a_project_whose_directory_build_file_came_while_it_was_closed()
    {
        string settings = TestFolders.Create("settings-");
        MainWindow first = Keeping(settings, languageServer: false);
        Assert.DoesNotContain("Newtonsoft.Json", Children(first, "Dependencies"));
        first.Close();

        Write("Directory.Build.targets", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"Newtonsoft.Json\" />\n  </ItemGroup>\n</Project>\n");
        MainWindow second = Keeping(settings, languageServer: false);
        Assert.True(second.Session.Models.Evaluations > 0,
            "A Directory.Build.targets made above the project while the folder was closed had nothing evaluated as it opened again, the project shown from the cache as it was");
        Assert.Contains("Newtonsoft.Json", Children(second, "Dependencies"));
        second.Close();
    }

    private void A_project_is_evaluated_again_once_its_first_restore_writes_what_it_imports_and_kept_so()
    {
        // Never restored: the language server restores it as it loads it, after its first evaluation.
        string settings = TestFolders.Create("settings-");
        MainWindow first = Keeping(settings);
        WaitForRestore(first);
        first.Close();

        MainWindow second = Keeping(settings, languageServer: false);
        Assert.True(second.Session.Models.Evaluations == 0,
            $"Opened again with nothing changed since its restore, the folder had {second.Session.Models.Evaluations} project(s) evaluated again rather than shown from the cache");
        second.Close();
    }

    private void A_project_holding_folder_links_back_up_its_own_tree_keeps_its_real_folders_alone_as_what_its_evaluation_and_build_read()
    {
        // Links to the folder each is in and to those above it: a walk that followed them would go round the tree.
        string app = Path.Combine(folder, "App");
        Directory.CreateDirectory(Path.Combine(app, "Legacy", "Deep"));
        TestFolders.LinkFolder(Path.Combine(app, "self"), app);
        TestFolders.LinkFolder(Path.Combine(app, "up"), folder);
        TestFolders.LinkFolder(Path.Combine(app, "Legacy", "here"), Path.Combine(app, "Legacy"));
        TestFolders.LinkFolder(Path.Combine(app, "Legacy", "Deep", "up"), Path.Combine(app, "Legacy"));
        string[] real = [.. new[] { "App", "App/Legacy", "App/Legacy/Deep", "Shared", "Shared/Text" }
            .Select(f => Path.Combine(folder, f.Replace('/', Path.DirectorySeparatorChar))).Order(StringComparer.Ordinal)];

        string settings = TestFolders.Create("settings-");
        MainWindow window = Keeping(settings);
        window.OpenFile(Path.Combine(app, "Program.cs"));
        string project = Path.Combine(app, "App.csproj");
        Ui.WaitFor(() => window.Session.State?.ProjectModels.Value.Projects.ContainsKey(project) == true, "App's evaluation kept for the folder's next opening");
        // MSBuild's wildcards pass the links over too: the project holds what it held without them.
        Assert.Equal(["Dependencies", "Shared", "Program.cs"], Children(window, "App"));
        Ui.WaitFor(() => window.Session.State?.ProjectBuilds.Value.Projects.ContainsKey(project) == true, "App's design-time build kept for the folder's next opening", TimeSpan.FromMinutes(2));

        IReadOnlyList<Passenger.Host.Stamp> evaluated = window.Session.State!.ProjectModels.Value.Projects[project].Folders;
        IReadOnlyList<Passenger.Host.Stamp> built = [.. window.Session.State.ProjectBuilds.Value.Projects[project].Inputs.Where(s => s.Folder)];
        Assert.True(evaluated.Count == real.Length, $"App's evaluation kept {evaluated.Count} folders' stamps for the {real.Length} its tree has{Walk(evaluated)}");
        Assert.True(built.Count == real.Length, $"App's design-time build kept {built.Count} folders' stamps for the {real.Length} its tree has{Walk(built)}");
        Assert.Equal(real, evaluated.Select(s => PathNames.Canonical(s.Path)).Order(StringComparer.Ordinal));
        Assert.Equal(real, built.Select(s => PathNames.Canonical(s.Path)).Order(StringComparer.Ordinal));
        window.Close();

        static string Walk(IReadOnlyList<Passenger.Host.Stamp> stamps) => stamps.Count > 20
            ? ", its walk going round the links back up"
            : ": " + string.Join(", ", stamps.Select(s => s.Path));
    }

    private void The_project_of_the_file_shown_and_those_it_references_load_in_the_language_server_before_the_rest()
    {
        Write("Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Core/Core.csproj\" />\n  <Project Path=\"Reports/Reports.csproj\" />\n"
            + "  <Project Path=\"Admin/Admin.csproj\" />\n</Solution>\n");
        Write("App/App.csproj", Project.Replace("</ItemGroup>", "  <ProjectReference Include=\"../Core/Core.csproj\" />\n  </ItemGroup>"));
        foreach (string name in new[] { "Core", "Reports", "Admin" })
        {
            Write($"{name}/{name}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
            Write($"{name}/{name}Code.cs", $"class {name}Code\n{{\n}}\n");
        }
        // Never restored, the file opened in the folder's own turn; then restored, the file opened once the server has asked for the projects.
        Opened(Path.Combine("App", "Program.cs"), ["App", "Core"], ["Reports", "Admin"], null);
        TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Passenger.App.Workspace.ProjectBuilds.HoldStart(folder, asked.Task);
        Opened(Path.Combine("Reports", "ReportsCode.cs"), ["Reports"], ["App", "Core", "Admin"], asked);

        void Opened(string file, string[] first, string[] rest, TaskCompletionSource? held)
        {
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFolder(Path.Combine(folder, "Shop.slnx"));
            if (held is not null)
            {
                Ui.PumpUntil(() => window.CSharpService?.Session is not null || window.Session.Models.Idle.IsCompleted, "the projects to be evaluated");
            }
            window.OpenFile(Path.Combine(folder, file));
            held?.SetResult();
            // The order the server took them in, as its log says it finished (or failed) each.
            string log = string.Empty;
            Ui.PumpUntil(() => window.CSharpService?.Session is { } session && (log = Ui.Shared(session.Server.LogPath)) is var read
                && first.Concat(rest).All(p => read.Contains(Path.Combine(p, p + ".csproj"), StringComparison.Ordinal)), "the language server's log to tell of the solution's four projects");
            int At(string project) => log.IndexOf(Path.Combine(project, project + ".csproj"), StringComparison.Ordinal);
            Assert.True(first.Max(At) < rest.Min(At), $"The language server took up another project before that of {file}, and those it references:\n{log}");
            window.Close();
        }
    }

    /// <summary>A run whose window closed as it began working out what App runs, the SDK App's folder picks still being
    /// asked, leaves the project host to every window after it: one opened on App's folder shows App as MSBuild
    /// evaluates it. Each window's loop here never runs again once its window has gone, as a window test's does once it
    /// is over.</summary>
    [Gate]
    [Fact]
    public async Task A_run_whose_window_closed_as_it_began_leaves_the_project_host_to_the_windows_after_it()
    {
        await OpenWindows.InAppApartAsync(() =>
        {
            MainWindow window = Open();
            // Its plan asks the host for App's folder, whose SDK no window has asked for yet.
            Assert.True(window.Perform(AppActions.RunProgram), "Run did not start");
            // Gone at once, and its loop with it, before the SDK's answer can come.
            window.Close();
        });
        Write("App/App.slnx", "<Solution>\n  <Project Path=\"App.csproj\" />\n</Solution>\n");
        await OpenWindows.InAppApartAsync(() =>
        {
            MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
            window.Show();
            window.OpenFolder(Path.Combine(folder, "App", "App.slnx"));
            Ui.WaitFor(() => window.Session.Workspace?.Projects.FirstOrDefault(p => p.Name == "App")?.Evaluated is not null,
                "the window opened on App's folder after the run's window closed to show App as MSBuild evaluates it", TimeSpan.FromSeconds(30));
            Assert.Contains("Serilog", Children(window, "Dependencies"));
        }, waitForEnds: true);
    }

    /// <summary>A design-time build is stamped with what it read as it read it (#3184): Directory.Packages.props emptied as
    /// App's build has Lib read and written again before the build ends, as an update tool writes it, leaves the build's own
    /// stamp of it standing no more, so the language server, told so with the build, has App built again, which reads it whole;
    /// and a build that failed on a Directory.Build.props that does not read stands no more once that file is fixed.</summary>
    private void A_design_time_build_that_read_a_file_since_written_again_stands_no_more()
    {
        Write("Late/Directory.Packages.props", "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n</Project>\n");
        Write("Late/Directory.Build.props", $"<Project>\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        Write("Late/Directory.Build.targets", """
            <Project>
              <PropertyGroup>
                <Late>$(MSBuildThisFileDirectory)</Late>
              </PropertyGroup>
              <Target Name="EmptyThePackages" BeforeTargets="_GetProjectReferenceTargetFrameworkProperties" Condition="'$(MSBuildProjectName)' == 'App' and Exists('$(Late)armed')">
                <Copy SourceFiles="$(Late)Directory.Packages.props" DestinationFiles="$(Late)whole.props" />
                <Copy SourceFiles="$(Late)empty.txt" DestinationFiles="$(Late)Directory.Packages.props" />
              </Target>
              <Target Name="WriteThePackagesAgain" AfterTargets="_GetProjectReferenceTargetFrameworkProperties" Condition="'$(MSBuildProjectName)' == 'App' and Exists('$(Late)armed')">
                <Copy SourceFiles="$(Late)whole.props" DestinationFiles="$(Late)Directory.Packages.props" />
                <Touch Files="$(Late)Directory.Packages.props" />
                <Delete Files="$(Late)armed" />
              </Target>
            </Project>
            """);
        Write("Late/empty.txt", string.Empty);
        Write("Late/Lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        Write("Late/Lib/Lib.cs", "namespace Lib;\n\npublic static class Said\n{\n}\n");
        Write("Late/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n</Project>\n");
        Write("Late/App/App.cs", "namespace App;\n\npublic static class Says\n{\n}\n");
        string app = Path.Combine(folder, "Late", "App", "App.csproj");
        string packages = Path.Combine(folder, "Late", "Directory.Packages.props");
        string props = Path.Combine(folder, "Late", "Directory.Build.props");
        Restore.Run(app);
        ProjectHost host = Ui.Await(Waiting.Apart(() => ProjectHosts.ForAsync(folder)), "the folder's project host");

        Write("Late/armed", string.Empty);
        BuiltProject rewritten = Built("App's build as Directory.Packages.props is emptied and written again");
        Assert.False(File.Exists(Path.Combine(folder, "Late", "armed")), "App's design-time build never emptied Directory.Packages.props and wrote it again");
        Assert.True(Unstanding(rewritten).Any(s => PathNames.Same(s.Path, packages)),
            $"App's design-time build, Directory.Packages.props written again as it ran, still stands on it, so an error of its read of it emptied stays: it read [{Read(rewritten)}]");
        BuiltProject again = Built("App's build once Directory.Packages.props is whole");
        Assert.True(again.Problem is null && again.Diagnostics?.Any(d => d.Error) != true,
            $"App's design-time build after Directory.Packages.props was whole again says {again.Problem ?? string.Join("; ", (again.Diagnostics ?? []).Where(d => d.Error).Select(d => d.Message))}");
        Assert.Empty(Unstanding(again));

        string whole = File.ReadAllText(props);
        Write("Late/Directory.Build.props", whole.Replace("<PropertyGroup>", "<PropertyGroup Condition=\"'a' == 'b' and\">", StringComparison.Ordinal));
        BuiltProject broken = Built("App's build over a Directory.Build.props that does not read");
        Assert.NotNull(broken.Problem);
        Write("Late/Directory.Build.props", whole);
        Assert.True(Unstanding(broken).Any(s => PathNames.Same(s.Path, props)),
            $"App's design-time build that failed on Directory.Build.props still stands once it is fixed, so its failure stays: it read [{Read(broken)}]");

        BuiltProject Built(string what)
        {
            List<BuiltProject> replies = [];
            Ui.Await(Waiting.Apart(() => host.BuildAsync([app], new Dictionary<string, string>(), replies.Add)), what);
            return Assert.Single(replies);
        }

        // What the window tells the language server changed since the build read it, as its builds' answer goes.
        static IEnumerable<Stamp> Unstanding(BuiltProject built) => built.Inputs.Where(i => !i.Folder && !Stamps.Holds(i));

        static string Read(BuiltProject built) => string.Join(", ", built.Inputs.Where(i => !i.Folder).Select(i => $"{Path.GetFileName(i.Path)} {i.Ticks}/{i.Length}"));
    }

    /// <summary>A batch of one project's evaluation costs the window's thread its own project's work, whatever the solution
    /// holds (#3397): one project edited among many lands as among a few (more than the Explorer shows), but for the lists
    /// made again of the projects and run configurations, keeps its own evaluation and asks its own restore alone; an import
    /// written that no project reads costs a round's weighing, and changes the watcher lost the Explorer's tree shown again
    /// beside it, never the solution read and the run configurations made again.</summary>
    private void A_batch_of_one_projects_evaluation_costs_the_window_what_it_does_in_a_solution_of_a_few()
    {
        const int Few = 40;
        const int Many = 160;
        Costs few = CostsIn(Solution("few", Few), Few);
        Costs many = CostsIn(Solution("many", Many), Many);
        TestContext.Current.TestOutputHelper?.WriteLine($"In a solution of {Few} projects: {few}; of {Many}: {many}");
        long each = (many.Landing - few.Landing) / (Many - Few);
        Assert.True(each <= EachOtherProject,
            $"A batch of one project's evaluation landing allocated {many.Landing} bytes on the window's thread in a solution of {Many} projects and {few.Landing} in one of {Few}: "
            + $"{each} bytes for each other project, where at most {EachOtherProject} is the lists made again of them, so a large solution's load costs the square of its projects");
        Assert.True(many.Restores <= 2, $"A batch of one project's evaluation landing had Migrations ask {many.Restores} projects' restores in a solution of {Many}, where only the project evaluated could have changed");
        long again = (many.ReadAgain - few.ReadAgain) / (Many - Few);
        Assert.True(again <= EachOtherProjectReadAgain,
            $"An import written that no project reads cost the window's thread {many.ReadAgain} bytes in a solution of {Many} projects and {few.ReadAgain} in one of {Few}: "
            + $"{again} bytes for each other project, where at most {EachOtherProjectReadAgain} is a round's weighing of them, so a written import reads the whole solution again");
        long lost = (many.Lost - few.Lost) / (Many - Few);
        Assert.True(lost <= EachOtherProjectLost,
            $"Changes the folder's watcher lost cost the window's thread {many.Lost} bytes in a solution of {Many} projects and {few.Lost} in one of {Few}: "
            + $"{lost} bytes for each other project, where at most {EachOtherProjectLost} is the Explorer's tree shown again and a round's weighing, so lost changes make the run configurations or the solution anew");
    }

    /// <summary>What a landing may allocate for each project it leaves as it was: the workspace's, its solution's and the
    /// Solution view's lists made again of them, a reference each, and the run configurations' list, which grows with the
    /// programs among them (here every tenth).</summary>
    private const int EachOtherProject = 64;

    /// <summary>What a folder read again as heard may allocate for each project its written import left as it was: the round of
    /// evaluations it asks for listing them, what each is given and which stand (a few lists and tables of them).</summary>
    private const int EachOtherProjectReadAgain = 160;

    /// <summary>What changes the folder's watcher lost may allocate for each project they left as it was: the Explorer's tree
    /// shown again (a row and its node each) and a round's weighing of them, where the run configurations made anew cost
    /// some 4 KB a project.</summary>
    private const int EachOtherProjectLost = 2048;

    /// <summary>What a solution's window spent as one project's evaluation landed (the middle of nine rounds), the most restores
    /// Migrations asked of a round, and what an import written that no project reads cost (the least of three).</summary>
    private sealed record Costs(long Landing, int Restores, long ReadAgain, long Lost);

    /// <summary>A solution of <paramref name="count"/> projects in tens, each referencing the one before it in its ten, whose
    /// last is a program.</summary>
    private string Solution(string name, int count)
    {
        string at = Path.Combine(folder, name);
        TestFolders.Write(at, "Many.slnx", $"<Solution>\n{string.Concat(Enumerable.Range(0, count).Select(i => $"  <Project Path=\"P{i}/P{i}.csproj\" />\n"))}</Solution>\n");
        TestFolders.Write(at, "Directory.Build.props", $"<Project>\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        for (int i = 0; i < count; i++)
        {
            TestFolders.Write(at, $"P{i}/P{i}.csproj", ManyProject(i, round: 0));
            TestFolders.Write(at, $"P{i}/C{i}.cs", $"public class C{i}\n{{\n}}\n");
        }
        return at;
    }

    private static string ManyProject(int i, int round) => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>{(i % 10 == 9 ? "Exe" : "Library")}</OutputType>
            <Description>Round {round}</Description>
          </PropertyGroup>
          {(i % 10 == 0 ? "" : $"<ItemGroup><ProjectReference Include=\"../P{i - 1}/P{i - 1}.csproj\" /></ItemGroup>")}
        </Project>

        """;

    /// <summary>What the window's thread allocates as one project's evaluation lands, once the solution's are all in, in a window
    /// keeping its state: the middle of nine rounds, each the project's file written again and its round held until the window
    /// has run all else; then as an import no project reads is written, and as the watcher loses changes, the least of three
    /// each, each until the window is quiet. Each measure begins collected, so no collection's end counts in it.</summary>
    private Costs CostsIn(string at, int count)
    {
        MainWindow window = Ui.Keeping(Path.Combine(at, "Many.slnx"), PathNames.Canonical(TestFolders.Create("evaluation-state-")));
        Passenger.App.Workspace.ProjectModels models = window.Session.Models;
        Ui.WaitFor(() => models is { IsComplete: true } && models.Evaluations >= count, $"the {count} projects evaluated", TimeSpan.FromMinutes(3));
        string edited = PathNames.Canonical(Path.Combine(at, "P1", "P1.csproj"));
        List<long> landings = [];
        int restores = 0;
        for (int round = 1; round <= 9; round++)
        {
            Ui.Settle();
            int asked = window.Session.EfProjects.RestoresAsked;
            TaskCompletionSource release = new();
            Task reached = models.HoldEvaluation(edited, release.Task);
            // Unheard by the folder's watcher through the round, whose batch and the round it asks would be no part of the landing.
            using IDisposable deaf = window.FolderWatcher!.Deaf();
            TestFolders.Write(at, "P1/P1.csproj", ManyProject(1, round));
            // Asked here, the round goes on at once on this thread as it is let go, never behind the landing it waits for.
            window.Session.Evaluate();
            Ui.PumpUntil(() => reached.IsCompleted, "P1 evaluated again as its file was written");
            bool drained = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => drained = true, Avalonia.Threading.DispatcherPriority.Background);
            Ui.PumpUntil(() => drained, "the window's work before P1's evaluation run");
            release.SetResult();
            Assert.True(Waiting.Until(() => models.Landing, TimeSpan.FromSeconds(60)), "P1's evaluation never came back to land once let go");
            long after = 0;
            Avalonia.Threading.DispatcherFrame landed = new();
            // Runs once the landing and what it posted have, ending the one frame they ran in: a waiting loop's turns, more on a slow machine, would count.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                after = GC.GetAllocatedBytesForCurrentThread();
                landed.Continue = false;
            }, Avalonia.Threading.DispatcherPriority.Background);
            Collected();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Avalonia.Threading.Dispatcher.UIThread.PushFrame(landed);
            landings.Add(after - before);
            Ui.Settle();
            restores = Math.Max(restores, window.Session.EfProjects.RestoresAsked - asked);
        }
        long readAgain = long.MaxValue;
        for (int round = 1; round <= 3; round++)
        {
            Ui.Settle();
            int rounds = models.Rounds;
            Collected();
            long before = GC.GetAllocatedBytesForCurrentThread();
            TestFolders.Write(at, "Unread.props", $"<Project>\n  <PropertyGroup>\n    <Unread>{round}</Unread>\n  </PropertyGroup>\n</Project>\n");
            Ui.WaitFor(() => models.Rounds > rounds, "the folder read again as its watcher heard an import written");
            Ui.Settle();
            readAgain = Math.Min(readAgain, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        long lost = long.MaxValue;
        for (int round = 1; round <= 3; round++)
        {
            Ui.Settle();
            int rounds = models.Rounds;
            Collected();
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.FolderWatcher!.Fail(PathNames.Canonical(at), new IOException("The watch of the folder failed"));
            Ui.WaitFor(() => models.Rounds > rounds, "the folder read again as its watcher lost its changes");
            Ui.Settle();
            lost = Math.Min(lost, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        window.Close();
        return new Costs(landings.Order().ElementAt(landings.Count / 2), restores, readAgain, lost);
    }

    /// <summary>Everything let go collected, so no collection under way ends inside a measure and counts its unused room.</summary>
    private static void Collected()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    /// <summary>A window on the solution with no C# language server: the Solution view's projects are the project host's
    /// evaluation, and the server would restore the solution's packages, from nuget.org where the package cache lacks them.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Shop.slnx"), languageServer: false);
        return window;
    }

    /// <summary>Waits for the restore the language server makes of App as it loads it, never restored, to reach App's
    /// evaluation: what the restore writes for the project to import is among what the evaluation read.</summary>
    private void WaitForRestore(MainWindow window)
    {
        string props = Path.Combine(folder, "App", "obj", "App.csproj.nuget.g.props");
        Ui.WaitFor(() => window.Session.Workspace?.Projects.FirstOrDefault(p => p.Name == "App")?.Evaluated?.Inputs.Any(i => PathNames.Same(i.Path, props) && i.Length >= 0) == true,
            "App evaluated again with the props its restore wrote for it to import", TimeSpan.FromMinutes(2));
    }

    /// <summary>A window keeping the folder's state in <paramref name="settings"/>, its evaluations' cache among it; with no C#
    /// language server, and none of its restore, for a test that reads only the evaluations (<paramref name="languageServer"/>).</summary>
    private MainWindow Keeping(string settings, bool languageServer = true)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = languageServer };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(Path.Combine(folder, "Shop.slnx"));
        Ui.Settle();
        return window;
    }

    /// <summary>A row of the Explorer, opened, and the names of the rows under it.</summary>
    private static List<string> Children(MainWindow window, string name)
    {
        ExplorerTree tree = window.ExplorerView.Tree;
        ExplorerNode row = Row(window, null, name);
        tree.Expand(row);
        return [.. (row.Children ?? []).Select(c => c.Name)];
    }

    /// <summary>A row by its kind and name, the solution's top opened down to the project's first.</summary>
    private static ExplorerNode Row(MainWindow window, NodeKind? kind, string name)
    {
        ExplorerTree tree = window.ExplorerView.Tree;
        if (tree.Rows.FirstOrDefault(r => r.Kind == NodeKind.Project) is { IsExpanded: false } project)
        {
            tree.Expand(project);
        }
        return tree.Rows.FirstOrDefault(r => (kind is null || r.Kind == kind) && r.Name == name)
            ?? throw new InvalidOperationException($"The Explorer shows no {kind} {name}: [{string.Join(", ", tree.Rows.Select(r => r.Name))}]");
    }

    private void Write(string relative, string text) => TestFolders.Write(folder, relative, text);
}

/// <summary>What a design-time build's reply costs the IDE to read, counted across the process, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class ProjectHostBytesTests(ITestOutputHelper testOutput) : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("host-bytes-"));

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>A project's design-time build comes back as one line whose compiler command line, every framework reference's
    /// path among it, is carried as the JSON it is: read in place from the bytes the line came in, it costs the IDE at most
    /// twice the line's JSON, and the language server is given the same command line; least of five.</summary>
    [Fact]
    public async Task A_design_time_builds_reply_costs_at_most_twice_its_JSON_to_read()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string project = Path.Combine(folder, "App", "App.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(project)!);
        File.WriteAllText(project, TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "App", "Program.cs"), "System.Console.WriteLine(\"Shop\");\n");
        await Restore.RunAsync(project);
        ProjectHost host = await ProjectHosts.ForAsync(folder, cancel);
        long least = long.MaxValue;
        BuiltProject? built = null;
        for (int time = 0; time < 5; time++)
        {
            List<BuiltProject> replies = [];
            long before = GC.GetTotalAllocatedBytes(precise: true);
            await host.BuildAsync([project], new Dictionary<string, string>(), replies.Add, cancel).WaitAsync(TimeSpan.FromMinutes(2).Scaled(), cancel);
            least = Math.Min(least, GC.GetTotalAllocatedBytes(precise: true) - before);
            built = Assert.Single(replies);
        }
        Assert.Null(built!.Problem);
        using JsonDocument infos = JsonDocument.Parse(built.Infos.ToString());
        string arguments = string.Join('\n', infos.RootElement[0].GetProperty("commandLineArgs").EnumerateArray().Select(a => a.GetString()));
        Assert.Contains("System.Runtime.dll", arguments, StringComparison.Ordinal);
        long json = JsonSerializer.SerializeToUtf8Bytes(built, PeerJson.Options).Length;
        testOutput.WriteLine($"{json:N0} bytes of JSON, {least:N0} allocated ({(double)least / json:0.00}×)");
        Assert.True(least <= json * 2,
            $"Reading a design-time build's reply of {json:N0} bytes of JSON allocated {least:N0} bytes ({(double)least / json:0.0}× its JSON): every project's build costs the IDE that much more memory as a solution loads");
    }
}
