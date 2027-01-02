using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;
using AssistWords = Passenger.App.CSharp.AssistWords;

namespace Passenger.Tests;

/// <summary>What a project loads with. A package with a known vulnerability (from a stand-in feed whose VulnerabilityInfo
/// restore's audit reads, so nothing reaches nuget.org) is a warning naming the package and its severity in the status
/// bar, under the project with its advisory's link in Problems' Toolset, Environment, and marked in the NuGet window,
/// which offers the version that fixes it; updating to it takes the warning away. A project whose SDK cannot be found is
/// an error naming why, in the status bar and under the project in Problems, as is a restore that fails before it writes
/// the project's assets. A solution that does not read is an error in the status bar, the projects under its folder open
/// in its place, and marked where it stops in its open file.</summary>
public sealed class ProjectLoadTests : IDisposable
{
    private const string Advisory = "https://github.com/advisories/GHSA-pass-load-test";

    private const string Warned = "Package 'Passenger.Vulnerable' 1.0.0 has a known moderate severity vulnerability, " + Advisory;

    private readonly string folder = TestFolders.Create("load-");
    private readonly StandInFeed feed = new();
    private readonly string project;

    public ProjectLoadTests()
    {
        feed.Add("Passenger.Vulnerable", "1.0.0");
        feed.Add("Passenger.Vulnerable", "1.0.1");
        feed.Add("Passenger.Vulnerable", "1.1.0");
        feed.Advise("Passenger.Vulnerable", 1, Advisory, "[1.0.0, 1.0.1)");
        // Only the stand-in, for packages and for the audit, and restores kept out of the person's package cache.
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="stand-in" value="{feed.Index}" protocolVersion="3" allowInsecureConnections="true" />
              </packageSources>
              <auditSources>
                <clear />
                <add key="stand-in" value="{feed.Index}" allowInsecureConnections="true" />
              </auditSources>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        Directory.CreateDirectory(Path.Combine(folder, "Web"));
        project = Path.Combine(folder, "Web", "Web.csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Passenger.Vulnerable\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
        File.WriteAllText(Path.Combine(folder, "Web", "Page.cs"), "namespace Web;\n\npublic static class Page\n{\n    public static string Title => \"Villagely\";\n}\n");
    }

    public void Dispose()
    {
        feed.Dispose();
        TestFolders.Delete(folder);
    }

    /// <summary>The gate's four checks of what a project's load says, as one flow: a vulnerable package warned of with
    /// its advisory and fixed, and a missing SDK named.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_project_loads_hold_as_one_flow()
    {
        Flow.StepApart<ProjectLoadTests>("an advisory whose address is no web page is shown in the nuget window as words not a link", t => t.An_advisory_whose_address_is_no_web_page_is_shown_in_the_nuget_window_as_words_not_a_link());
        using ProjectLoadTests vuln = new();
        using ProjectLoadTests bad = new();
        Restore.Run(vuln.project);
        MainWindow window = vuln.Open();
        try
        {
            Flow.Step("a package with a known vulnerability is a warning in the status bar and problems with its advisory and nuget offers its fix",
                () => vuln.A_package_with_a_known_vulnerability_is_a_warning_in_the_status_bar_and_problems_with_its_advisory_and_nuget_offers_its_fix(window));
            Flow.Step("updating a vulnerable package to the version that fixes it takes its warning away",
                () => vuln.Updating_a_vulnerable_package_to_the_version_that_fixes_it_takes_its_warning_away(window));
            Flow.Step("a project whose sdk cannot be found is an error naming why in the status bar and under it in problems",
                () => bad.A_project_whose_sdk_cannot_be_found_is_an_error_naming_why_in_the_status_bar_and_under_it_in_problems(window));
        }
        finally
        {
            window.Close();
        }
    }

    private static void PrepareParallel(IReadOnlyList<Func<Task>> prep)
    {
        if (prep.Count == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim slots = new(4, 4);
            await Task.WhenAll(prep.Select(async work =>
            {
                await slots.WaitAsync(cancel);
                try
                {
                    await work();
                }
                finally
                {
                    slots.Release();
                }
            }));
        }, cancel), "preparing project load test folders", (Restore.Limit * 2) + TestFolders.Spare);
    }

    /// <summary>Malformed solutions, broken nuget.config files, failed restores and build-time load failures report why
    /// while leaving the folder open.</summary>
    [AvaloniaFact]
    public void A_load_that_fails_says_why_and_leaves_the_folder_open()
    {
        List<ProjectLoadTests> owned = [];
        ProjectLoadTests Make()
        {
            ProjectLoadTests instance = new();
            owned.Add(instance);
            return instance;
        }
        MainWindow? plainWindow = null;
        MainWindow? roslynWindow = null;
        try
        {
            ProjectLoadTests restoreFailed = Make();
            string restoreFailedAssets = restoreFailed.WriteRestoreFailedProject();
            ChildResult? restoreFailedResult = null;
            CancellationToken cancel = TestContext.Current.CancellationToken;
            PrepareParallel([async () => restoreFailedResult = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", restoreFailed.project]), limit: Restore.Limit.Scaled(), cancel: cancel)]);

            Flow.Step("a solution that does not read is an error in the status bar its folders projects open and its file marked until it reads",
                () => Make().A_solution_that_does_not_read_is_an_error_in_the_status_bar_its_folders_projects_open_and_its_file_marked_until_it_reads(ref plainWindow));
            Flow.Step("a link in problems pressed as the load is reported again opens its advisory once let go",
                () => Make().A_link_in_problems_pressed_as_the_load_is_reported_again_opens_its_advisory_once_let_go(ref plainWindow));
            plainWindow?.Close();
            plainWindow = null;

            Flow.Step("a project under a nuget config that does not read says its restores error until a restore succeeds",
                () => Make().A_project_under_a_nuget_config_that_does_not_read_says_its_restores_error_until_a_restore_succeeds(ref roslynWindow));
            Flow.Step("a project whose restore failed loads and restores once its version is put right on disk or in the editor",
                () => restoreFailed.A_project_whose_restore_failed_loads_and_restores_once_its_version_is_put_right_on_disk_or_in_the_editor(ref roslynWindow, restoreFailedAssets, restoreFailedResult!));
            Flow.Step("a project whose load fails as it builds or in a build it runs says why under it and no question of its code waits for its restore",
                () => Make().A_project_whose_load_fails_as_it_builds_or_in_a_build_it_runs_says_why_under_it_and_no_question_of_its_code_waits_for_its_restore(ref roslynWindow));
        }
        finally
        {
            plainWindow?.Close();
            roslynWindow?.Close();
            foreach (ProjectLoadTests instance in owned)
            {
                instance.Dispose();
            }
        }
    }

    /// <summary>Self-contained projects, loud design-time builds and stale generator builds load and report cleanly.</summary>
    [AvaloniaFact]
    public void Self_contained_loud_and_stale_generator_projects_load_and_report_cleanly()
    {
        List<ProjectLoadTests> owned = [];
        ProjectLoadTests Make()
        {
            ProjectLoadTests instance = new();
            owned.Add(instance);
            return instance;
        }
        MainWindow? roslynWindow = null;
        try
        {
            ProjectLoadTests selfContained = Make();
            (string selfHost, string selfLauncher, string selfHelper) = selfContained.WriteSelfContainedProjects();
            ProjectLoadTests loud = Make();
            (string loudProj, string loudSaid) = loud.WriteLoudProject();

            CancellationToken cancel = TestContext.Current.CancellationToken;
            ProjectLoadTests? staleGen = null;
            string staleGenProgram = string.Empty;
            ChildResult? staleGenBuilt = null;
            List<Func<Task>> prep =
            [
                async () =>
                {
                    await Restore.RunAsync(selfContained.project);
                    await Restore.RunAsync(selfHost);
                    await Restore.RunAsync(selfHelper);
                },
                () => Restore.RunAsync(loudProj),
            ];
            if (TestProjects.OwnFeedWhyNot is null)
            {
                staleGen = Make();
                (string staleGenFile, staleGenProgram) = staleGen.WriteGeneratorSolution("One", "Two");
                string staleSolution = Path.Combine(staleGen.folder, "Generated.slnx");
                ProjectLoadTests genRun = staleGen;
                prep.Add(async () =>
                {
                    await Restore.RunAsync(staleSolution);
                    staleGenBuilt = await genRun.BuildGeneratorAsync(noRestore: true, cancel: cancel);
                    if (staleGenBuilt.Succeeded)
                    {
                        // Its source changed since: it now makes Two, which its build has not made.
                        File.WriteAllText(staleGenFile, Generator("Two"));
                    }
                });
            }
            PrepareParallel(prep);

            Flow.Step("a self contained program and one its design time build builds self contained load with their code",
                () => selfContained.A_self_contained_program_and_one_its_design_time_build_builds_self_contained_load_with_their_code(ref roslynWindow, selfHost, selfLauncher, selfHelper));
            Flow.Step("a project whose design time build writes to the console loads with its code and the log keeps each line as its builds output",
                () => loud.A_project_whose_design_time_build_writes_to_the_console_loads_with_its_code_and_the_log_keeps_each_line_as_its_builds_output(ref roslynWindow, loudProj, loudSaid));
            Flow.Step("a generator project of the solution built older than its source is said over the files using it and in problems until its build brings its names",
                () => (staleGen ?? Make()).A_generator_project_of_the_solution_built_older_than_its_source_is_said_over_the_files_using_it_and_in_problems_until_its_build_brings_its_names(ref roslynWindow, staleGenProgram, staleGenBuilt));
        }
        finally
        {
            roslynWindow?.Close();
            foreach (ProjectLoadTests instance in owned)
            {
                instance.Dispose();
            }
        }
    }

    /// <summary>A solution that lists a project whose file is gone, which NuGet and MSBuild refuse whole, has its other projects restored and
    /// built, and Problems says what is passed over.</summary>
    [AvaloniaFact]
    public void A_solution_with_a_project_whose_file_is_gone_is_restored_and_built_without_it_which_problems_says_once()
    {
        using IDisposable leftToServer = Passenger.App.Workspace.FirstRestore.LeftToServer();
        string folder = PathNames.Canonical(TestFolders.Create("load-gone-"));
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Lib/Said.cs", "namespace Lib;\n\npublic static class Said\n{\n    public const string Words = \"said\";\n}\n");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "App/Program.cs", "System.Console.Write(Lib.Said.Words);\n");
        string solution = TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n  <Project Path=\"Old/Old.csproj\" />\n</Solution>\n");
        (MainWindow window, List<Words> worked) = Working(folder);
        try
        {
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.RestoreAwaited() is null && csharp.ReloadingWhat(null) is null, () => $"the solution to be restored: {Ui.Said(window)}", TimeSpan.FromMinutes(3));
            Assert.All((string[])["App", "Lib"], p => Assert.True(File.Exists(Path.Combine(folder, p, "obj", "project.assets.json")), $"{p} was not restored, as a project beside it is gone"));
            NamesTheSolution(worked, "Shop.slnx");
            CountsUp(worked, 2);
            Problem said = Assert.Single(window.BottomPanel.Problems.ToolsetProblems);
            Assert.Equal((ProblemSeverity.Warning, solution), (said.Severity, said.Path));
            Assert.Equal(ProjectWords.FileGone(project: "Old", file: PathNames.Shown(Path.Combine(folder, "Old", "Old.csproj"), folder)), said.Worded);
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded && built.Problems.Count == 0, $"{built.Message.English}\n{string.Join('\n', built.Output)}");
            Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(folder, "App", "bin"), "App.dll", SearchOption.AllDirectories));
            Assert.False(Directory.EnumerateFiles(folder, "*.slnf", SearchOption.AllDirectories).Any(), "The filter that stands for the solution was written among the person's files");
            Assert.Equal(BuildWords.Without(BuildWords.Succeeded("build"), FewNames.Of(["Old"]), 1), built.Message);

            // Its file back, the solution is whole again, its project restored, built and answered for with nothing started again.
            TestFolders.Write(folder, "Old/Code.cs", "namespace Old;\n\npublic static class Code\n{\n    public static string Said => Lib.Said.Words;\n}\n");
            TestFolders.Write(folder, "Old/Old.csproj", TestProjects.Library().With("  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n"));
            Ui.WaitFor(() => window.Session.Projects.Single(p => p.Name == "Old") is { IsEvaluated: true, Exists: true } && window.BottomPanel.Problems.ToolsetProblems.Count == 0,
                () => $"the project to be taken in once its file is back: {string.Join("; ", window.BottomPanel.Problems.ToolsetProblems.Select(p => p.Message))}", TimeSpan.FromMinutes(2));
            BuildOutcome whole = Ui.Await(window.BuildAsync(), "the whole solution's build", TimeSpan.FromMinutes(4));
            Assert.Equal(BuildWords.Succeeded("build"), whole.Message);
            Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(folder, "Old", "bin"), "Old.dll", SearchOption.AllDirectories));
            string told = System.Text.Json.JsonSerializer.Serialize(Ui.Await(new Passenger.App.Mcp.PassengerTools(window).CodeUsages(symbol: "Lib.Said.Words"), "the uses of the library's word", TimeSpan.FromMinutes(2)));
            Assert.Contains("Code.cs", told, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Projects a solution's configuration doesn't build, which its restore passes over, are restored all the same, so nothing of
    /// their code is wrong for want of it; one that can't be is said at that project, and no question waits for it.</summary>
    [AvaloniaFact]
    public void Projects_a_solution_does_not_build_are_restored_and_answered_for_and_still_not_built() => Cases.All(
        ("a .sln", () => LeftOutOf("Shop.sln")), ("a .slnx", () => LeftOutOf("Shop.slnx")));

    /// <summary>A window on a folder, and what its status bar says of the language server's work from the server's start on.</summary>
    private static (MainWindow Window, List<Words> Worked) Working(string folder)
    {
        MainWindow window = new() { Width = 1200, Height = 800 };
        List<Words> worked = [];
        window.Show();
        window.OpenFolder(folder);
        Ui.PumpUntil(() => window.CSharpService is not null, "the C# language server to be asked for", TimeSpan.FromMinutes(1));
        window.CSharpService!.StateChanged += (_, _) =>
        {
            if (window.CSharpService?.Progress is { } working)
            {
                worked.Add(working);
            }
        };
        return (window, worked);
    }

    /// <summary>A restore by a file of Passenger's own is said to be the solution's, whose name is all that the person knows of it.</summary>
    private static void NamesTheSolution(List<Words> said, string solution)
    {
        string[] worked = [.. said.Select(w => w.English)];
        Assert.True(worked.Any(w => w.Contains(solution, StringComparison.Ordinal)), $"The restore never named {solution}: {string.Join("; ", worked.Distinct())}");
        Assert.DoesNotContain(worked, w => w.Contains(".proj", StringComparison.Ordinal) && !w.Contains(".csproj", StringComparison.Ordinal) || w.Contains(".slnf", StringComparison.Ordinal));
    }

    /// <summary>A solution's opening counts its projects once, whichever rounds the server loads them in: the number only goes up, and no
    /// round's own count or percentage is said beside it.</summary>
    private static void CountsUp(List<Words> said, int count)
    {
        int[] loaded = [.. said.Where(w => w.Key == nameof(AssistWords.LoadingOf)).Select(w => Enumerable.Range(0, count + 1).First(n => AssistWords.LoadingOf(loaded: n, count: count).Equals(w)))];
        string each = string.Join("; ", said.Select(w => w.English).Distinct());
        Assert.True(loaded.Length > 0 && loaded.Order().SequenceEqual(loaded), $"The count of projects loaded goes back and forth, or isn't of the solution's {count}: {each}");
        Assert.True(said.All(w => w.Key != nameof(AssistWords.ServerWorkDone)), $"A round of loading is counted for itself: {each}");
    }

    private static void LeftOutOf(string name)
    {
        using IDisposable leftToServer = Passenger.App.Workspace.FirstRestore.LeftToServer();
        string folder = PathNames.Canonical(TestFolders.Create("load-left-"));
        string Using(string package, string version) => TestProjects.Library().With($"  <ItemGroup>\n    <PackageReference Include=\"{package}\" Version=\"{version}\" />\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n");
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Lib/Said.cs", "namespace Lib;\n\npublic static class Said\n{\n    public const string Words = \"said\";\n}\n");
        // Its version is in a file of the solution's folder, named as the projects of a solution name one.
        TestFolders.Write(folder, "Versions.props", $"<Project>\n  <PropertyGroup>\n    <ChecksWith>{TestPackages.NUnit}</ChecksWith>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Checks/Checks.csproj", Using("NUnit", "$(ChecksWith)").Replace("<PropertyGroup>", "<Import Project=\"$(SolutionDir)Versions.props\" Condition=\"Exists('$(SolutionDir)Versions.props')\" />\n  <PropertyGroup>", StringComparison.Ordinal));
        string check = TestFolders.Write(folder, "Checks/Check.cs", "namespace Checks;\n\n[NUnit.Framework.TestFixture]\npublic class Check\n{\n    public string Words => Lib.Said.Words;\n}\n");
        string broken = TestFolders.Write(folder, "Broken/Broken.csproj", Using("Passenger.NoSuchPackage", "1.0.0"));
        string held = TestFolders.Write(folder, "Broken/Held.cs", "namespace Broken;\n\npublic class Held\n{\n    public string Words => Lib.Said.Words;\n}\n");
        string[] projects = ["Lib", "Checks", "Broken"];
        const string Kind = "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";
        string Id(string project) => $"{{{Array.IndexOf(projects, project) + 1}0000000-0000-0000-0000-000000000000}}";
        TestFolders.Write(folder, name, name.EndsWith('x')
            ? "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n" + string.Concat(projects.Skip(1).Select(p => $"  <Project Path=\"{p}/{p}.csproj\">\n    <Build Project=\"false\" />\n  </Project>\n")) + "</Solution>\n"
            : "\r\nMicrosoft Visual Studio Solution File, Format Version 12.00\r\n" + string.Concat(projects.Select(p => $"Project(\"{Kind}\") = \"{p}\", \"{p}\\{p}.csproj\", \"{Id(p)}\"\r\nEndProject\r\n"))
                + "Global\r\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\r\n\t\tDebug|Any CPU = Debug|Any CPU\r\n\tEndGlobalSection\r\n\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\r\n"
                + string.Concat(projects.Select(p => $"\t\t{Id(p)}.Debug|Any CPU.ActiveCfg = Debug|Any CPU\r\n")) + $"\t\t{Id("Lib")}.Debug|Any CPU.Build.0 = Debug|Any CPU\r\n\tEndGlobalSection\r\nEndGlobal\r\n");
        (MainWindow window, List<Words> worked) = Working(folder);
        try
        {
            Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.RestoreAwaited() is null && csharp.ReloadingWhat(null) is null
                && window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Path == broken), () => $"the projects left out to be restored: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Problem said = Assert.Single(window.BottomPanel.Problems.ToolsetProblems);
            // NU1101 where a source was asked for it, NU1100 where the machine has none.
            Assert.True(said is { Severity: ProblemSeverity.Error, Code: "NU1100" or "NU1101" } && said.Path == broken, $"What can't be restored is not said at its project: {said}");
            Assert.False(said.Shown.Contains(".proj", StringComparison.Ordinal), $"The row names a file of Passenger's own: {said.Shown}");
            Assert.True(File.Exists(Path.Combine(folder, "Checks", "obj", "project.assets.json")), "A project the solution doesn't build was not restored");
            NamesTheSolution(worked, name);
            CountsUp(worked, projects.Length);
            Assert.True(Directory.Exists(Passenger.App.State.StateStore.CacheIn(window.StateFolder, "restored-together")), "What restores the projects left out is not in the state's cache, where it goes with the state");
            Passenger.App.Mcp.PassengerTools agent = new(window);
            foreach (string file in (string[])[check, held])
            {
                string told = System.Text.Json.JsonSerializer.Serialize(Ui.Await(agent.Diagnostics(file), $"what is wrong with {Path.GetFileName(file)}", TimeSpan.FromMinutes(1)));
                Assert.False(told.Contains("CS0", StringComparison.Ordinal), $"Names are not found in a project the solution doesn't build: {told}");
            }
            string whole = System.Text.Json.JsonSerializer.Serialize(Ui.Await(agent.Diagnostics(), "what is wrong with the solution", TimeSpan.FromMinutes(1)));
            Assert.Contains(said.Code!, whole, StringComparison.Ordinal);
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4));
            Assert.True(built.Succeeded, $"{built.Message.English}\n{string.Join('\n', built.Output)}");
            string[] made = [.. Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Where(f => f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).Select(Path.GetFileName).OfType<string>()];
            Assert.Equal(["Lib.dll"], made);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Read-only folders, missing local NuGet sources and packages deleted since restore are reported or restored.</summary>
    [AvaloniaFact]
    public void Read_only_folders_missing_sources_and_gone_packages_are_reported_or_restored()
    {
        List<ProjectLoadTests> owned = [];
        ProjectLoadTests Make()
        {
            ProjectLoadTests instance = new();
            owned.Add(instance);
            return instance;
        }
        MainWindow? roslynWindow = null;
        try
        {
            ProjectLoadTests gonePackages = Make();
            (string goneSolution, string gonePackagesDir, string goneAssets, string[] gonePages) = gonePackages.PrepareGonePackages();
            ChildResult? goneRestored = null;
            CancellationToken cancel = TestContext.Current.CancellationToken;
            PrepareParallel([async () => goneRestored = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", goneSolution, "--no-http-cache"]), limit: Restore.Limit.Scaled(), cancel: cancel)]);

            Flow.Step("a read-only folder and a missing local source are each said as they are", () => Cases.All(
                ("a project in a read only folder is said to be read only where msbuild cannot write", () => Flow.Step("a project in a read only folder is said to be read only where msbuild cannot write", () => Make().A_project_in_a_read_only_folder_is_said_to_be_read_only_where_msbuild_cannot_write(ref roslynWindow))),
                ("a local source not there under a system folder is said in nugets words not as that folder being read only", () => Flow.Step("a local source not there under a system folder is said in nugets words not as that folder being read only", () => Make().A_local_source_not_there_under_a_system_folder_is_said_in_nugets_words_not_as_that_folder_being_read_only(ref roslynWindow)))));
            roslynWindow?.Close();
            roslynWindow = null;

            Flow.Step("packages gone since the last restore are restored as the folder opens and are an error only where that restore failed",
                () => gonePackages.Packages_gone_since_the_last_restore_are_restored_as_the_folder_opens_and_are_an_error_only_where_that_restore_failed(gonePackagesDir, goneAssets, gonePages, goneRestored!));
        }
        finally
        {
            roslynWindow?.Close();
            foreach (ProjectLoadTests instance in owned)
            {
                instance.Dispose();
            }
        }
    }

    private void A_package_with_a_known_vulnerability_is_a_warning_in_the_status_bar_and_problems_with_its_advisory_and_nuget_offers_its_fix(MainWindow window)
    {
        Ui.WaitFor(() => window.Status?.Contains(Warned, StringComparison.Ordinal) == true,
            $"the status bar to name the vulnerable package and its severity (it says \"{window.Status}\")");
        Assert.Equal($"Warning while loading {Path.Combine("Web", "Web.csproj")}: {Warned}", window.Status);
        Assert.True(window.StatusSeverity == ProblemSeverity.Warning, $"The status bar's load warning is marked as {window.StatusSeverity?.ToString() ?? "nothing"}, not a warning");
        string? tip = ToolTip.GetTip(StatusMessage(window)) as string;
        Assert.True(tip?.StartsWith(window.Status!, StringComparison.Ordinal) == true && tip.EndsWith("Click to see it in Problems, Toolset, Environment", StringComparison.Ordinal),
            $"Hovering the status bar's load warning, which the bar cuts, shows \"{tip}\", not its whole text and where a click on it goes");

        ProblemsModel problems = window.BottomPanel.Problems;
        window.DockHost.Hide(ToolWindowIds.Problems);
        problems.Shown = ProblemsTab.File;
        ClickStatus(window);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems) && problems.Shown == ProblemsTab.Toolset,
            $"A click on the status bar's load warning showed {(window.DockHost.IsShown(ToolWindowIds.Problems) ? $"Problems' {problems.Shown} tab" : "nothing")}, not Problems' Toolset, Environment");
        Problem warning = Assert.Single(problems.ToolsetProblems);
        Assert.True(problems.Selected == warning, $"A click on the status bar's load warning chose {problems.Selected?.Message ?? "nothing"} in Problems, not the warning");
        Assert.True(warning is { Severity: ProblemSeverity.Warning, Project: "Web", Message: Warned } && warning.Link == new Uri(Advisory),
            $"Problems lists the load's warning as {warning.Severity} \"{warning.Message}\" under {warning.Project}, its link {warning.Link}");
        Assert.Equal(["Web", Warned], problems.Rows.Select(r => r.Label));
        Button link = Links(window.ProblemsWindow).SingleOrDefault(b => (string?)b.Content == Advisory)
            ?? throw new Xunit.Sdk.XunitException("The warning's row in Problems shows no link to the advisory");
        Ui.Click(link, settle: false);
        Assert.True(window.Browsed.Contains(new Uri(Advisory)), $"Clicking the advisory's link opened [{string.Join(", ", window.Browsed)}]");

        NuGetView nuget = window.NuGet;
        window.Perform(AppActions.ShowNuGet);
        Ui.Landed(() => nuget.Selected is { Id: "Passenger.Vulnerable", IsVulnerable: true } && nuget.Versions.Count == 3, "the vulnerable package marked and its versions");
        Advisory advisory = Assert.Single(nuget.Selected!.Advisories);
        Assert.True(advisory.Severity == AdvisorySeverity.Moderate && advisory.Link == new Uri(Advisory), $"The NuGet window has the package's advisory as {advisory}");
        Assert.True(nuget.Status == "1 package installed, 1 vulnerable", $"The NuGet window's status says \"{nuget.Status}\"");
        Assert.True(nuget.ChosenVersion == "1.0.1", $"The NuGet window offers {nuget.ChosenVersion}, not 1.0.1, the version that fixes the vulnerability");
        Assert.True(Labels(nuget).Contains("Update"), $"Web's line offers [{string.Join(", ", Labels(nuget))}], not Update");
        List<string> said = Texts(nuget);
        Assert.True(said.Contains("Known security vulnerability in 1.0.0. It could be exploited in certain scenarios. See the advisories below for details.")
            && said.Contains("(Severity: Moderate)") && said.Contains("Fixed in 1.0.1"),
            $"The package's details do not say Rider's words on its vulnerability, its severity and its fix: [{string.Join(" | ", said)}]");
        Ui.Click(Links(nuget).Single(b => (string?)b.Content == Advisory), settle: false);
        Assert.True(window.Browsed.Count(u => u == new Uri(Advisory)) == 2, "The NuGet window's advisory link did not open the advisory");
    }

    /// <summary>#2813: a solution's own source generator, built before its source last changed, generates its old names, so
    /// a file using a new one shows the compiler's error; the banner over that file and Problems' Toolset say the generator
    /// project is built older than its source, the banner offering its build, which Passenger never runs by itself; that
    /// build takes the words away and the new name resolves.</summary>
    private void A_generator_project_of_the_solution_built_older_than_its_source_is_said_over_the_files_using_it_and_in_problems_until_its_build_brings_its_names(
        ref MainWindow? shared, string program, ChildResult? built)
    {
        TestProjects.NeedsOwnFeedPacks();
        Assert.True(built is { Succeeded: true }, $"The generator did not build: {built?.Output}{built?.Error}");

        MainWindow window = OpenOrSwitch(ref shared);
        window.OpenFile(program);
        OpenDocument opened = window.EditorArea.Active!;
        Words said = Passenger.App.Workspace.WorkspaceWords.AnalyzerBuiltOlder(Words.Verbatim("Gen"));
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerText == said.Shown && opened.Markers.Any(m => m.Kind == MarkerKind.Error),
            () => $"the banner over Program.cs to say Gen is built older than its source and Two marked missing: it says \"{window.EditorArea.ActiveGroup.BannerText}\", "
                + $"marks [{string.Join("; ", opened.Markers.Select(m => m.Message))}]");
        Assert.Equal(Passenger.App.Workspace.WorkspaceWords.BuildAnalyzer(Words.Verbatim("Gen")).Shown, window.EditorArea.ActiveGroup.BannerLink);
        Problem row = Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Gen");
        Assert.True(row is { Severity: ProblemSeverity.Warning, Unplaced: true } && row.Message == said.English && row.Path is { } at && PathNames.Same(at, PathNames.Canonical(Path.Combine(folder, "Gen", "Gen.csproj"))),
            $"Problems' Toolset lists the stale generator as {row.Severity} \"{row.Message}\" at {row.Path}, not a warning at Gen.csproj saying it is built older than its source");
        Assert.False(window.IsBuilding, "Passenger built the stale generator by itself, where only the person's choice builds it");

        Ui.Click(window.EditorArea.ActiveGroup.BannerLinkControl);
        Ui.WaitFor(() => !window.IsBuilding && window.EditorArea.ActiveGroup.BannerText is null && !window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Project == "Gen"),
            () => $"Gen's build to take the banner and Problems' row away: the banner says \"{window.EditorArea.ActiveGroup.BannerText}\", Toolset lists [{string.Join("; ", window.BottomPanel.Problems.ToolsetProblems.Select(p => p.Message))}]",
            TimeSpan.FromMinutes(3).Scaled());
        Ui.WaitFor(() => !opened.Markers.Any(m => m.Kind == MarkerKind.Error), () => $"Two to resolve once Gen is built, the file marked [{string.Join("; ", opened.Markers.Select(m => m.Message))}]",
            TimeSpan.FromMinutes(2).Scaled());
    }

    /// <summary>#2820: a solution's own source generator changed and built again and again, as an outside agent builds it,
    /// reaches the code each time (the name it makes now resolves in the open file), and the language server, analysing the
    /// whole solution, holds no more memory after the last of fifteen builds than after the third: each build is a copy the
    /// server adds beside the analyzers it has loaded, never a new load of every analyzer of the solution, and its analysis
    /// lets go of what no project uses any more.</summary>
    [AvaloniaFact]
    public void A_generator_project_built_again_and_again_reaches_the_code_and_leaves_the_language_servers_memory_where_it_was()
    {
        TestProjects.NeedsOwnFeedPacks();
        (string generator, string program) = WriteGeneratorSolution("Round0", "Round0");
        Restore.Run(Path.Combine(folder, "Generated.slnx"));
        BuildGenerator("the generator's first build", noRestore: true);
        MainWindow window = Open();
        AppSettings defaults = window.Settings;
        try
        {
            window.ApplySettings(window.Settings with { SolutionWideAnalysis = true });
            window.OpenFile(program);
            OpenDocument opened = window.EditorArea.Active!;
            int server = window.CSharpService!.Session!.Server.ProcessId;
            long third = 0;
            for (int round = 0; round <= Rebuilds; round++)
            {
                string name = $"Round{round}";
                if (round > 0)
                {
                    File.WriteAllText(generator, Generator(name));
                    BuildGenerator($"the generator's build {round}", noRestore: true);
                    File.WriteAllText(program, $"System.Console.WriteLine(App.Made.{name});\n");
                }
                Ui.WaitFor(() => opened.Text.Snapshot.ToString().Contains(name, StringComparison.Ordinal) && !opened.Markers.Any(m => m.Kind == MarkerKind.Error),
                    () => $"{name}, which the generator's build {round} makes, to resolve in Program.cs: it reads \"{opened.Text.Snapshot}\", marked [{string.Join("; ", opened.Markers.Select(m => m.Message))}]",
                    TimeSpan.FromMinutes(2).Scaled());
                Ui.WaitFor(() => window.CSharpService.IsAnalysing is false, "the solution's analysis of the generator's build to end");
                if (round == 3)
                {
                    third = HelperMemory.Of(server) ?? 0;
                }
            }
            Assert.Equal(server, window.CSharpService.Session!.Server.ProcessId);
            long last = HelperMemory.Of(server) ?? 0;
            Assert.True(third > 0 && last - third < Grown,
                $"The language server held {Sizes.Said(third)} after the generator's third build and {Sizes.Said(last)} after its {Rebuilds}th: a server loading every analyzer again at each build grows without end");
        }
        finally
        {
            window.ApplySettings(defaults);
            window.Close();
        }
    }

    /// <summary>#3356, #4351: an agent's long session of edits, each analysed across the solution, its file looked at in a tab and its
    /// usages asked, leaves the language server near its footprint after the first once its work stops, and holding no compilation
    /// of a solution since gone. Its classes derive from a library's class, implement the project's own interface, and count an
    /// array of their own through a collection's, by which a library's symbols keep each analysis's copy of the compilation.</summary>
    [AvaloniaFact]
    public void A_long_session_of_edits_analysed_again_leaves_the_language_server_near_its_first_footprint_once_it_falls_quiet()
    {
        using IDisposable hang = Limits.BeginHang();
        File.Delete(project);
        for (int file = 0; file < SessionFiles; file++)
        {
            TestFolders.Write(folder, $"Shown/Item{file}.cs", ShownItem(file, 0));
        }
        TestFolders.Write(folder, "Shown/IShown.cs", "namespace Shown;\n\npublic interface IShown\n{\n    string Shown { get; }\n\n    int Count(int times);\n}\n");
        TestFolders.Write(folder, "Shown/Shown.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shown.slnx", "<Solution>\n  <Project Path=\"Shown/Shown.csproj\" />\n</Solution>\n");
        MainWindow window = Open();
        int checkedRounds = 0;
        window.CSharpService!.CheckingChanged += (_, _) => checkedRounds += window.CSharpService.IsChecking ? 0 : 1;
        window.ApplySettings(window.Settings with { SolutionWideAnalysis = true });
        window.OpenFile(Path.Combine(folder, "Shown", "Item0.cs"));
        Passenger.Lsp.LanguageServer server = window.CSharpService.Session!.Server;
        long most = 0;
        // What the server holds, looked at as each wait looks again: the most it held while it worked.
        bool Held(bool done)
        {
            most = Math.Max(most, HelperMemory.Of(server.ProcessId) ?? 0);
            return done;
        }
        Ui.WaitFor(() => Held(window.CSharpService.IsAnalysing is false), "the solution's first analysis to end", TimeSpan.FromMinutes(3).Scaled());
        long first = 0;
        int collected = 0;
        for (int round = 1; round <= SessionRounds; round++)
        {
            collected = Collections(server);
            int checkedBefore = checkedRounds;
            string edited = Path.Combine(folder, "Shown", $"Item{round % SessionFiles}.cs");
            File.WriteAllText(edited, ShownItem(round % SessionFiles, round));
            Ui.WaitFor(() => Held(checkedRounds > checkedBefore), () => $"the solution's analysis of round {round}'s edit to end ({window.CSharpService.State})",
                TimeSpan.FromMinutes(2).Scaled());
            // The edited file looked at as an agent looks: in a tab of its own, its property's usages asked.
            window.OpenFile(edited);
            OpenDocument opened = window.EditorArea.Active!;
            Passenger.Lsp.LspDocument lsp = window.CSharpService.For(opened)!.Lsp!;
            int shown = opened.Text.Snapshot.ToString().IndexOf("string Shown", StringComparison.Ordinal) + "string ".Length;
            Assert.NotEmpty(Ui.Await(lsp.ReferencesAsync(shown), $"the usages of round {round}'s Shown"));
            Held(true);
            if (round == 1)
            {
                first = CollectedFootprint(window, server, collected, round);
            }
        }
        long last = CollectedFootprint(window, server, collected, SessionRounds);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"The language server held {Sizes.Said(first)} after round 1, at most {Sizes.Said(most)} while it worked, and {Sizes.Said(last)} after round {SessionRounds}");
        Assert.Equal(server, window.CSharpService.Session!.Server);
        Assert.True(first > 0 && last - first < SessionGrown,
            $"The language server held {Sizes.Said(first)} once its first round of analysis ended and {Sizes.Said(last)} after its {SessionRounds}th: "
            + "each edit's analysis keeps what it bound");
        Assert.True(most - last > (most - first) / 2,
            $"The language server held {Sizes.Said(last)} once quiet after its last round, near the {Sizes.Said(most)} it held while it worked: "
            + "it keeps what its work committed for as long as it then sits idle");
        // Only now, as reading a heap adds to the server's footprint.
        int? left = Compilations(server);
        TestContext.Current.TestOutputHelper?.WriteLine($"Compilations in the language server's heap: {left?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not read"}");
        Assert.True(left is null || left < SessionRounds,
            $"The language server holds {left} compilations once quiet after {SessionRounds} rounds of edits, one or more of each: it keeps those of solutions since gone");
        window.Close();
    }

    /// <summary>The server's footprint once its log says it collected its heap after the work of a round, which the log had
    /// said <paramref name="collected"/> times before.</summary>
    private static long CollectedFootprint(MainWindow window, Passenger.Lsp.LanguageServer server, int collected, int round)
    {
        Ui.WaitFor(() => Collections(server) > collected, () => $"the language server to collect its heap once it fell quiet after round {round} ({window.CSharpService?.State})",
            TimeSpan.FromMinutes(2).Scaled());
        return HelperMemory.Of(server.ProcessId) ?? 0;
    }

    /// <summary>How many compilations the server's heap keeps alive; null where only the server itself could write its heap down, into
    /// the output it speaks over (Linux's ptrace kept to a program's ancestors).</summary>
    private static int? Compilations(Passenger.Lsp.LanguageServer server) => Ui.Await(Waiting.Apart(async () =>
    {
        await using Passenger.Profiler.ProfilingSession session = await Passenger.Profiler.ProfilingSession.AttachAsync(server.ProcessId, "server", TestFolders.Create("server-heap-"));
        try
        {
            return (int?)(await session.TakeMemorySnapshotAsync()).Types.Where(t => t.Name == "Microsoft.CodeAnalysis.CSharp.CSharpCompilation").Sum(t => t.Count);
        }
        catch (Passenger.Profiler.DumpIntoOutputException)
        {
            return null;
        }
    }), "the language server's heap read", TimeSpan.FromMinutes(5));

    /// <summary>How many times the server's log says it collected its heap once its work stopped.</summary>
    private static int Collections(Passenger.Lsp.LanguageServer server) =>
        Ui.Shared(server.LogPath).Split('\n').Count(line => line.Contains(Passenger.Roslyn.Extension.ServerNotes.Collected, StringComparison.Ordinal));

    /// <summary>A class of the session's project, its members written anew in each round that edits it.</summary>
    private static string ShownItem(int file, int round) => $$"""
        namespace Shown;

        public sealed class Item{{file}} : System.EventArgs, IShown
        {
            public string Shown => "Item{{file}} of round {{round}}";

            public int Count(int times)
            {
                System.Collections.Generic.List<int> made = [];
                for (int at = 0; at < times; at++)
                {
                    made.Add(at * {{file + round}});
                }
                return System.Linq.Enumerable.Sum(made);
            }

            public override string ToString() => string.Join(", ", Shown, Count({{round}}), Kept([this]));

            private static int Kept(Item{{file}}[] all)
            {
                System.Collections.Generic.IReadOnlyList<Item{{file}}> kept = all;
                return kept.Count;
            }
        }

        """;

    /// <summary>The files of the session's project.</summary>
    private const int SessionFiles = 300;

    /// <summary>How many rounds of an edit and its analysis the session has after its first.</summary>
    private const int SessionRounds = 12;

    /// <summary>The most the language server may grow from its first round's end to its last.</summary>
    private const long SessionGrown = 100L * 1024 * 1024;

    /// <summary>How often <see cref="A_generator_project_built_again_and_again_reaches_the_code_and_leaves_the_language_servers_memory_where_it_was"/>
    /// builds the generator again.</summary>
    private const int Rebuilds = 15;

    /// <summary>The most the language server may grow from the generator's third build to its last.</summary>
    private const long Grown = 120L * 1024 * 1024;

    /// <summary>A solution of a console app and the source generator its compiler loads (Gen, a project of the solution),
    /// making <paramref name="made"/>, the app's Program.cs using <paramref name="used"/>: the generator's file and Program.cs.</summary>
    private (string Generator, string Program) WriteGeneratorSolution(string made, string used)
    {
        File.Delete(project);
        string roslyn = TestProjects.AnalyzersCompiler;
        TestFolders.Write(folder, "Gen/Gen.csproj", TestProjects.Library().With(
            $"  <ItemGroup>\n    <Reference Include=\"Microsoft.CodeAnalysis\" HintPath=\"{roslyn}\" Private=\"false\" />\n  </ItemGroup>\n"));
        string generator = TestFolders.Write(folder, "Gen/Made.cs", Generator(made));
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console().With(
            "  <ItemGroup>\n    <ProjectReference Include=\"../Gen/Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />\n  </ItemGroup>\n"));
        string program = TestFolders.Write(folder, "App/Program.cs", $"System.Console.WriteLine(App.Made.{used});\n");
        TestFolders.Write(folder, "Generated.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Gen/Gen.csproj\" />\n</Solution>\n");
        return (generator, program);
    }

    /// <summary>The generator built from outside, as a person's terminal or an agent builds it.</summary>
    private void BuildGenerator(string what, bool noRestore = false)
    {
        ChildResult built = Ui.Await(BuildGeneratorAsync(noRestore), what);
        Assert.True(built.Succeeded, $"The generator did not build: {built.Output}{built.Error}");
    }

    private Task<ChildResult> BuildGeneratorAsync(bool noRestore = false, CancellationToken cancel = default)
    {
        string[] arguments = noRestore
            ? ["build", PathNames.Canonical(Path.Combine(folder, "Gen", "Gen.csproj")), "--no-restore", "-nologo", "-v:q"]
            : ["build", PathNames.Canonical(Path.Combine(folder, "Gen", "Gen.csproj")), "-nologo", "-v:q"];
        return ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(arguments), limit: TimeSpan.FromMinutes(3).Scaled(), cancel: cancel);
    }

    /// <summary>A generator making App.Made with the one name given, as its build makes it.</summary>
    private static string Generator(string name) => "using Microsoft.CodeAnalysis;\n\n[Generator]\npublic sealed class Made : IIncrementalGenerator\n{\n"
        + "    public void Initialize(IncrementalGeneratorInitializationContext context) =>\n"
        + $"        context.RegisterPostInitializationOutput(output => output.AddSource(\"Made.g.cs\", \"namespace App;\\n\\npublic static class Made\\n{{\\n    public const int {name} = 1;\\n}}\\n\"));\n}}\n";

    /// <summary>A link in Problems pressed as the projects' load is reported again opens once let go, whether the report
    /// says the same, adds another project's warning below or another of the project's own: the rows the report makes
    /// alike stay the rows the list shows, so the pressed link's row is still the row under the pointer.</summary>
    private void A_link_in_problems_pressed_as_the_load_is_reported_again_opens_its_advisory_once_let_go(ref MainWindow? shared)
    {
        MainWindow window = OpenOrSwitch(ref shared, languageServer: false);
        ProblemsModel problems = window.BottomPanel.Problems;
        Problem warning = new(ProblemSeverity.Warning, Warned, null, project, new TextPosition(0, 0), "Web") { Link = new Uri(Advisory) };
        Problem zeta = new(ProblemSeverity.Warning, "Zeta's restore was slow", null, Path.Combine(folder, "Zeta", "Zeta.csproj"), new TextPosition(0, 0), "Zeta");
        Problem second = warning with { Message = "Web's restore was slow", Link = null };
        problems.ShowToolset([warning]);
        problems.Reveal(ProblemsTab.Toolset, p => p == warning);
        window.Perform(AppActions.ShowProblems);
        Ui.Settle();
        (string Said, Problem[] Again)[] reports = [("the same warning", [warning]), ("another project's warning too", [warning, zeta]), ("another of the project's own too", [warning, zeta, second])];
        for (int i = 0; i < reports.Length; i++)
        {
            Button link = Links(window.ProblemsWindow).Single(b => b.IsEffectivelyVisible && (string?)b.Content == Advisory);
            // Each press at its own place along the link, so none is the second of a double click.
            Point at = link.TranslatePoint(new Point(link.Bounds.Width * (i + 1) / (reports.Length + 1), link.Bounds.Height / 2), window)!.Value;
            int opened = window.Browsed.Count;
            window.MouseDown(at, MouseButton.Left);
            problems.ShowToolset(reports[i].Again);
            window.MouseUp(at, MouseButton.Left);
            Ui.Settle();
            Assert.True(window.Browsed.Count == opened + 1 && window.Browsed[^1] == new Uri(Advisory),
                $"The advisory's link, pressed as the load was reported again with {reports[i].Said}, opened [{string.Join(", ", window.Browsed.Skip(opened))}] once let go");
        }
        Assert.True(problems.Selected == warning, $"Problems' choice of the warning became {problems.Selected?.Message ?? "nothing"} as the load was reported again");
    }

    /// <summary>An advisory's address is the feed's to name, in any scheme: only an http or https one is a link, and one that
    /// would launch a program (a file: address) is words that open nothing.</summary>
    private void An_advisory_whose_address_is_no_web_page_is_shown_in_the_nuget_window_as_words_not_a_link()
    {
        const string Local = "file:///System/Applications/Calculator.app";
        feed.Advise("Passenger.Vulnerable", 2, Local, "[1.0.0, 1.0.1)");
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        NuGetView nuget = window.NuGet;
        window.Perform(AppActions.ShowNuGet);
        Ui.Landed(() => nuget.Selected is { Id: "Passenger.Vulnerable", IsVulnerable: true, Advisories.Count: 2 }, "the vulnerable package marked with both advisories");
        Advisory local = nuget.Selected!.Advisories.Single(a => a.Address == Local);
        Assert.True(local is { Severity: AdvisorySeverity.High, Link: null }, $"The NuGet window has the file: advisory as {local}");

        List<string> said = Texts(nuget);
        Assert.True(said.Contains(Local) && !Labels(nuget).Contains(Local), $"The file: advisory is not shown as words beside the web one's link: [{string.Join(" | ", said)}]");
        Ui.Click(Links(nuget).Single(b => (string?)b.Content == Advisory), settle: false);
        Assert.True(window.Browsed.SequenceEqual([new Uri(Advisory)]), $"The NuGet window's advisories opened [{string.Join(", ", window.Browsed)}]");
        window.Close();
    }

    private void Updating_a_vulnerable_package_to_the_version_that_fixes_it_takes_its_warning_away(MainWindow window)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.ToolsetProblems.Count == 1, "the vulnerable package's warning in Problems");
        NuGetView nuget = window.NuGet;
        window.Perform(AppActions.ShowNuGet);
        Ui.Landed(() => nuget.Selected is { IsVulnerable: true } && nuget.ChosenVersion == "1.0.1", "the vulnerable package and its fix offered");

        Button update = NuGetTests.Action(nuget, "Web", "Update") ?? throw new Xunit.Sdk.XunitException("The NuGet window offers no Update on Web's line");
        Ui.Click(update, settle: false);
        Ui.WaitFor(() => !nuget.IsBusy && Version(window) == "1.0.1", $"Web updated to 1.0.1:\n{nuget.Log}", TimeSpan.FromMinutes(3));

        Ui.WaitFor(() => problems.ToolsetProblems.Count == 0, $"the warning gone from Problems once the project loaded again ({problems.ToolsetProblems.FirstOrDefault()?.Message})",
            TimeSpan.FromMinutes(2));
        Assert.True(window.Status == $"{Path.Combine("Web", "Web.csproj")} loaded without problems" && window.StatusSeverity is null,
            $"Once the project loaded without its warning the status bar says \"{window.Status}\" ({window.StatusSeverity})");
        Ui.Landed(() => nuget.Selected is { Id: "Passenger.Vulnerable", IsVulnerable: false }, "the updated package no longer marked vulnerable");
        Assert.True(nuget.Status == "Done", $"The NuGet window's status says \"{nuget.Status}\" after the update, not that it was done");
        Assert.DoesNotContain(Descendants<Border>(nuget), b => b.Name == "Vulnerability");
    }

    private void A_project_whose_sdk_cannot_be_found_is_an_error_naming_why_in_the_status_bar_and_under_it_in_problems(MainWindow window)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Bad"));
        string bad = Path.Combine(folder, "Bad", "Bad.csproj");
        File.WriteAllText(bad, "<Project Sdk=\"Missing.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        File.Delete(project);
        SwitchTo(window, folder, languageServer: true);
        const string Reason = "The SDK 'Missing.Sdk' specified could not be found.";
        Assert.True(window.Status == $"Error while loading {Path.Combine("Bad", "Bad.csproj")}: {Reason}",
            $"The status bar says \"{window.Status}\" once the projects loaded, not that Bad.csproj did not load and why");
        Assert.True(window.StatusSeverity == ProblemSeverity.Error, $"The status bar's load error is marked as {window.StatusSeverity?.ToString() ?? "nothing"}, not an error");

        ProblemsModel problems = window.BottomPanel.Problems;
        window.DockHost.Hide(ToolWindowIds.Problems);
        problems.Shown = ProblemsTab.File;
        ClickStatus(window);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems) && problems.Shown == ProblemsTab.Toolset,
            $"A click on the status bar's load error showed {(window.DockHost.IsShown(ToolWindowIds.Problems) ? $"Problems' {problems.Shown} tab" : "nothing")}, not Problems' Toolset, Environment");
        Problem error = Assert.Single(problems.ToolsetProblems);
        Assert.True(error is { Severity: ProblemSeverity.Error, Project: "Bad", Message: Reason, Link: null },
            $"Problems lists the load's error as {error.Severity} \"{error.Message}\" under {error.Project}");
        Assert.Equal(["Bad", Reason], problems.Rows.Select(r => r.Label));
        Assert.True(problems.Selected == error, $"A click on the status bar's load error chose {problems.Selected?.Message ?? "nothing"} in Problems, not the error");

        window.DockHost.Hide(ToolWindowIds.Problems);
        problems.Shown = ProblemsTab.File;
        Ui.Press(window, Ui.Shortcut(AppActions.ApplyHotReloadChanges));
        Assert.StartsWith("Nothing runs", window.Status, StringComparison.Ordinal);
        Button said = StatusMessage(window);
        Assert.True(window.StatusPlace is null && !said.Focusable && said.Cursor is null && ToolTip.GetTip(said) as string == window.Status,
            $"The status bar's next words, which go nowhere, still look like a link (place '{window.StatusPlace?.Name.English}', cursor {said.Cursor}, tooltip \"{ToolTip.GetTip(said)}\")");
        ClickStatus(window);
        Assert.True(!window.DockHost.IsShown(ToolWindowIds.Problems) && problems.Shown == ProblemsTab.File,
            "A click on status bar words that go nowhere showed Problems, as the load error said before them did");

        window.Perform(AppActions.ShowProblems);
        problems.Shown = ProblemsTab.Toolset;
        Ui.Settle();
        ListBox list = Descendants<ListBox>(window.ProblemsWindow).First();
        list.SelectedItem = problems.Rows.Single(r => r.Problem is not null);
        Ui.ChooseFromMenu(list, "Go to Source");
        Ui.Settle();
        Assert.True(window.EditorArea.Active?.Path is { } opened && PathNames.Same(opened, PathNames.Canonical(bad)),
            $"Going to the load error opened {window.EditorArea.Active?.Path}, not Bad.csproj");
    }

    private void A_solution_that_does_not_read_is_an_error_in_the_status_bar_its_folders_projects_open_and_its_file_marked_until_it_reads(ref MainWindow? shared)
    {
        string solution = Path.Combine(folder, "Shop.slnx");
        // A merge left half done: its conflict's markers stand among the solution's projects.
        const string Conflict = "<<<<<<< HEAD\n  <Project Path=\"Web/Web.csproj\" />\n=======\n  <Project Path=\"Web/Web.csproj\" Id=\"1\" />\n>>>>>>> theirs\n";
        File.WriteAllText(solution, $"<Solution>\n{Conflict}</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared, languageServer: false);
        const string Why = "Name cannot begin with the '<' character, hexadecimal value 0x3C";
        string said = $"Shop.slnx does not read, so the projects under its folder are open in its place: {Why} (line 2, column 2)";
        Assert.True(window.Status == said, $"The status bar says \"{window.Status}\" as the folder opens, not that its solution does not read and why");
        Assert.True(window.StatusSeverity == ProblemSeverity.Error, $"The status bar's word on the solution is marked as {window.StatusSeverity?.ToString() ?? "nothing"}, not an error");
        Assert.True(window.WorkspaceModel is { Solution: null, Unread: not null } read && read.Projects.Select(p => p.Path).SequenceEqual([PathNames.Canonical(project)]),
            $"The folder whose solution does not read has {string.Join(", ", window.WorkspaceModel?.Projects.Select(p => p.Name) ?? [])} open, not the project under it");

        Assert.Equal("open Shop.slnx where it stops reading", window.StatusPlace?.Name.English);
        ClickStatus(window);
        OpenDocument shown = window.EditorArea.Active!;
        Assert.True(PathNames.Same(shown.Path, PathNames.Canonical(solution)), $"A click on the status bar's words opened {shown.Path}, not Shop.slnx");
        Assert.True(window.EditorArea.CodeEditor.CaretPosition == new TextPosition(1, 1),
            $"Shop.slnx opened at {window.EditorArea.CodeEditor.CaretPosition}, not where its reader stopped (line 2, column 2)");
        Marker marked = Assert.Single(shown.Markers);
        Assert.True(marked is { Kind: MarkerKind.Error, Message: $"The solution does not read: {Why}", Range: { Start: 12, Length: 1 } },
            $"The open solution is marked {marked.Kind} \"{marked.Message}\" at {marked.Range}, not as an error on the conflict's second '<'");

        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();
        editor.Select(new TextRange(text.IndexOf("=======", StringComparison.Ordinal), text.IndexOf("</Solution>", StringComparison.Ordinal) - text.IndexOf("=======", StringComparison.Ordinal)));
        Ui.Press(window, "BACK_SPACE");
        editor.Select(new TextRange(text.IndexOf("<<<<<<<", StringComparison.Ordinal), "<<<<<<< HEAD\n".Length));
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => shown.Markers.Count == 0, () => $"the mark to go once the solution reads: {editor.Document.Snapshot}");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => window.WorkspaceModel is { Solution: not null, Unread: null }, "the folder to open by Shop.slnx once it reads");
        Assert.True(window.WorkspaceModel!.Solution!.Projects.Select(p => p.Path).SequenceEqual([PathNames.Canonical(project)]),
            "Shop.slnx read again does not hold its project");
        Assert.True(window.ExplorerView.ViewShown == Passenger.App.Explorer.ExplorerViewKind.Solution,
            "Once Shop.slnx reads, the Explorer still shows the folder's files it showed in the solution's place, not the Solution view the folder opened in");
        Assert.True(window.Status?.Contains("does not read", StringComparison.Ordinal) != true, $"The status bar still says \"{window.Status}\" once Shop.slnx reads");
    }

    private void A_project_under_a_nuget_config_that_does_not_read_says_its_restores_error_until_a_restore_succeeds(ref MainWindow? shared)
    {
        string config = Path.Combine(folder, "nuget.config");
        string reads = File.ReadAllText(config);
        // An element left without its end: dotnet restore stops before it writes the project's assets.
        File.WriteAllText(config, $"<?xml version=\"1.0\"?>\n<configuration>\n  <packageSources>\n    <add key=\"stand-in\" value=\"{feed.Index}\"\n  </packageSources>\n</configuration>\n");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        Ui.WaitFor(() => window.Status?.Contains("Restore failed", StringComparison.Ordinal) == true,
            () => $"the status bar to say Web's restore failed (it says \"{window.Status}\")");
        string said = window.Status!;
        string loading = $"Error while loading {Path.Combine("Web", "Web.csproj")}: Restore failed: ";
        Assert.True(said.StartsWith(loading, StringComparison.Ordinal)
            && said[loading.Length..].StartsWith("NuGet.Config is not valid XML. Path: '", StringComparison.OrdinalIgnoreCase)
            && said.EndsWith("Name cannot begin with the '<' character, hexadecimal value 0x3C. Line 5, position 3.", StringComparison.Ordinal),
            $"The status bar says \"{said}\", not that Web's restore failed for the nuget.config that does not read and where");
        Assert.True(window.StatusSeverity == ProblemSeverity.Error, $"The status bar's restore failure is marked as {window.StatusSeverity?.ToString() ?? "nothing"}, not an error");
        ProblemsModel problems = window.BottomPanel.Problems;
        Problem failed = Assert.Single(problems.ToolsetProblems);
        Assert.True(failed is { Severity: ProblemSeverity.Error, Project: "Web" } && said.EndsWith(failed.Message, StringComparison.Ordinal),
            $"Problems lists the restore's failure as {failed.Severity} \"{failed.Message}\" under {failed.Project}");

        File.WriteAllText(config, reads);
        // The build's own outcome: the language server's load after the restore may take the status bar first.
        BuildOutcome built = Ui.Await(window.BuildAsync(), "Web's build with its nuget.config reading", TimeSpan.FromMinutes(2));
        Assert.True(built.Succeeded, $"Web's build with its nuget.config reading did not succeed: {built.Message}");
        Ui.WaitFor(() => problems.ToolsetProblems.Count == 0, () => $"the restore's failure gone from Problems once a restore succeeded ({problems.ToolsetProblems.FirstOrDefault()?.Message})",
            TimeSpan.FromMinutes(2));
    }

    private string WriteRestoreFailedProject()
    {
        File.WriteAllText(project, Referencing("9.9.9"));
        return Path.Combine(folder, "Web", "obj", "project.assets.json");
    }

    private static string Referencing(string version) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Passenger.Vulnerable\" Version=\"{version}\" />\n  </ItemGroup>\n</Project>\n";

    /// <summary>A project whose restore failed for a version no source has (NU1102, which its design-time build replays from
    /// the restore's assets) loads all the same, listed under it in Problems with that error as its restore's, and once its
    /// version is put right, on disk and then in the editor, the language server restores it and it loads with its error
    /// gone, with no build and no reopening.</summary>
    private void A_project_whose_restore_failed_loads_and_restores_once_its_version_is_put_right_on_disk_or_in_the_editor(ref MainWindow? shared, string assets, ChildResult failed)
    {
        const string Missing = "Unable to find package Passenger.Vulnerable with version (>= 9.9.9)";
        Assert.True(!failed.Succeeded && File.Exists(assets), $"Web's restore of a version no source has did not fail leaving its assets: {failed.Output}{failed.Error}");
        MainWindow window = OpenOrSwitch(ref shared);
        ProblemsModel problems = window.BottomPanel.Problems;
        string Listed() => string.Join(" | ", problems.ToolsetProblems.Select(p => $"{p.Severity} {p.Project}: {p.Message}"));
        Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p is { Severity: ProblemSeverity.Error, Project: "Web" } && p.Message.Contains(Missing, StringComparison.Ordinal)),
            () => $"Problems to list Web's restore failing for the version no source has (it lists [{Listed()}])", TimeSpan.FromMinutes(2));
        Assert.True(window.CSharpService!.FailedLoadOf(PathNames.Canonical(project)) is null,
            $"Web, whose only error is its restore's, did not load, so nothing would restore it once its version is put right (Problems lists [{Listed()}])");
        // Its last restore's, as its load read it, or the language server's own restore's once that failed too.
        Assert.True(problems.ToolsetProblems.Where(p => p.Project == "Web").All(p => p.Message.StartsWith("Last restore failed: ", StringComparison.Ordinal) || p.Message.StartsWith("Restore failed: ", StringComparison.Ordinal)),
            $"Problems lists Web's error as other than its restore's (it lists [{Listed()}])");

        // Put right on disk, then put wrong and right again in the editor, as a person does.
        foreach (bool inEditor in (bool[])[false, true])
        {
            if (inEditor)
            {
                File.WriteAllText(project, Referencing("9.9.9"));
                Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p is { Severity: ProblemSeverity.Error, Project: "Web" } && p.Message.Contains(Missing, StringComparison.Ordinal)),
                    () => $"Problems to list Web's restore failing again once its version was put wrong on disk (it lists [{Listed()}])", TimeSpan.FromMinutes(2));
                window.OpenFile(project);
                Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path is { } open && PathNames.Same(open, PathNames.Canonical(project)), "Web.csproj open in the editor");
                Typing.Replace(window, "Version=\"9.9.9\"", "Version=\"1.0.1\"");
                Ui.Press(window, Ui.Shortcut(AppActions.Save));
            }
            else
            {
                File.WriteAllText(project, Referencing("1.0.1"));
            }
            string how = inEditor ? "in the editor" : "on disk";
            Ui.WaitFor(() => problems.ToolsetProblems.Count == 0 && File.ReadAllText(assets).Contains("Passenger.Vulnerable/1.0.1", StringComparison.Ordinal),
                () => $"Web to restore and load with its error gone once its version was put right {how}, with no build (Problems lists [{Listed()}])", TimeSpan.FromMinutes(2));
            Assert.True(window.CSharpService.FailedLoadOf(PathNames.Canonical(project)) is null, $"Web did not load once its version was put right {how}");
        }
    }

    private (string Solution, string Packages, string Assets, string[] Pages) PrepareGonePackages()
    {
        string library = Path.Combine(TestFolders.Create("load-library-"), "Passenger.Shapes.dll");
        TestProjects.CompileLibrary(library, "namespace Shapes;\n\npublic class Shape\n{\n}\n", "the package's library");
        feed.Add("Passenger.Shapes", "1.0.0", library);
        feed.Add("Passenger.Rules", "1.0.0", new Dictionary<string, string>
        {
            ["build/Passenger.Rules.targets"] = "<Project>\n  <ItemGroup>\n    <Compile Include=\"$(MSBuildThisFileDirectory)../code/Rule.cs\" />\n  </ItemGroup>\n</Project>\n",
            ["code/Rule.cs"] = "namespace Rules;\n\npublic class Rule\n{\n}\n",
        });
        foreach ((string name, string package, string type) in (ReadOnlySpan<(string, string, string)>)[("Web", "Passenger.Shapes", "Shapes.Shape"), ("Api", "Passenger.Rules", "Rules.Rule")])
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
                + $"  <ItemGroup>\n    <PackageReference Include=\"{package}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(folder, $"{name}/Page.cs", $"namespace {name};\n\npublic static class Page\n{{\n    public static {type} Made {{ get; }} = new();\n}}\n");
        }
        TestFolders.Write(folder, "Core/Core.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        string solution = TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Core/Core.csproj\" />\n  <Project Path=\"Web/Web.csproj\" />\n</Solution>\n");
        string packages = Path.Combine(folder, "packages");
        string assets = Path.Combine(folder, "Web", "obj", "project.assets.json");
        string[] pages = [.. ((string[])["Api", "Web"]).Select(name => PathNames.Canonical(Path.Combine(folder, name, "Page.cs")))];
        return (solution, packages, assets, pages);
    }

    /// <summary>Packages gone from the package folder since two projects' last restore (a cache cleaned), their assets still
    /// naming them, one a library, which the SDK says is missing, and one of build files alone, which it passes over: as the
    /// folder opens the language server restores them, and meanwhile the status bar says so, no error of theirs is listed
    /// and a question of their code waits; both then load with their packages, though the restore left the assets as they
    /// were. Where it fails, each lists its package gone beside why, until a build brings it.</summary>
    private void Packages_gone_since_the_last_restore_are_restored_as_the_folder_opens_and_are_an_error_only_where_that_restore_failed(
        string packages, string assets, string[] pages, ChildResult restored)
    {
        Assert.True(restored.Succeeded, $"The solution did not restore: {restored.Output}{restored.Error}");
        string before = File.ReadAllText(assets);
        TestFolders.Delete(packages);

        TaskCompletionSource served = new(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Hold("Passenger.Shapes", served.Task);
        // The window is not quiet until its projects have loaded, the restore among it.
        MainWindow window = new() { Width = 1400, Height = 900 };
        window.Show();
        window.OpenFolder(folder);
        ProblemsModel problems = window.BottomPanel.Problems;
        string Listed() => string.Join(" | ", problems.ToolsetProblems.Select(p => $"{p.Severity} {p.Project}: {p.Message}"));
        bool restoring = Ui.Pumped(() => window.CSharpService is { } csharp && (csharp.RestoreUnderWay() is not null || csharp.IsReady || problems.ToolsetProblems.Count > 0), TimeSpan.FromMinutes(2));
        Assert.True(restoring && window.CSharpService!.RestoreUnderWay() is not null && problems.ToolsetProblems.Count == 0,
            $"Packages gone since the last restore are not restored as the folder opens, or are said to be an error first: C# is \"{window.CSharpService?.State}\", Problems lists [{Listed()}], the status bar says \"{window.Status}\"");
        Assert.True(window.Status is { } said && window.StatusSeverity is null && ((string[])["Api", "Web"]).Any(p => said == $"Restoring the missing packages of {Path.Combine(p, $"{p}.csproj")} and 1 more project"),
            $"While the packages gone are restored the status bar says \"{window.Status}\" ({window.StatusSeverity?.ToString() ?? "no problem"})");
        Assert.True(pages.All(window.CSharpService!.AwaitsRestore), "A question of a project's code is answered while its packages are restored, as if it had none");
        window.OpenFile(pages[1]);
        Assert.True(Ui.Pumped(() => window.EditorArea.ActiveFile?.Path == pages[1], TimeSpan.FromSeconds(30)), "Web's page did not open while its packages are restored");
        Assert.True(window.CSharpService.For(window.EditorArea.ActiveFile!)?.Lsp is null && problems.FileProblems.Count == 0,
            $"Web's page is checked without the packages being restored, as if its code were wrong: [{string.Join(" | ", problems.FileProblems.Select(p => p.Message))}]");
        served.SetResult();
        Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && pages.All(page => !csharp.AwaitsRestore(page) && !csharp.ReloadingRestored(page)),
            () => $"the projects to load again with their packages ({window.CSharpService?.State}; Problems lists [{Listed()}])", TimeSpan.FromMinutes(2));
        Assert.True(problems.ToolsetProblems.Count == 0, $"With their packages restored the projects still list [{Listed()}]");
        foreach (string page in pages)
        {
            string told = System.Text.Json.JsonSerializer.Serialize(Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Diagnostics(page), "what is wrong with the page", TimeSpan.FromMinutes(1)));
            Assert.False(told.Contains("CS0", StringComparison.Ordinal), $"{page}, which uses the package's code, does not compile once the package is back: {told}");
        }
        Assert.True(window.CSharpService.For(window.EditorArea.ActiveFile!)?.Lsp is not null && problems.FileProblems.Count == 0,
            $"Web's page, opened before its packages were back, is not checked once they are, or lists [{string.Join(" | ", problems.FileProblems.Select(p => p.Message))}]");
        Ui.WaitFor(() => window.Session.Projects.Single(p => p.Name == "Api").Evaluated?.Items.Any(i => Path.GetFileName(i.Path) == "Rule.cs") == true,
            "Api evaluated again with the package's build file, which it was read without");
        Assert.True(File.ReadAllText(assets) == before, "The restore wrote Web's assets otherwise, so this no longer holds a restore nothing is heard of");
        window.Close();

        string config = Path.Combine(folder, "nuget.config");
        string reads = File.ReadAllText(config);
        File.WriteAllText(config, reads.Replace("</packageSources>", "</packageSource>", StringComparison.Ordinal));
        TestFolders.Delete(packages);
        window = Open();
        problems = window.BottomPanel.Problems;
        bool Lists(string project, string words) => problems.ToolsetProblems.Any(l => l.Severity == ProblemSeverity.Error && l.Project == project && l.Message.StartsWith(words, StringComparison.Ordinal));
        bool Failed(string project, string package) => Lists(project, "Restore failed: ") && Lists(project, $"Last restore failed: Package {package}, version 1.0.0 is not in the package folder any more");
        Ui.WaitFor(() => Failed("Web", "passenger.shapes") && Failed("Api", "passenger.rules"),
            () => $"Problems to list the packages still gone once their restore failed, and why it did (it lists [{Listed()}])", TimeSpan.FromMinutes(2));
        Assert.True(window.StatusSeverity == ProblemSeverity.Error && window.Status?.Contains(": Restore failed: ", StringComparison.Ordinal) == true,
            $"The status bar says \"{window.Status}\", not that the restore of the packages gone failed and why");
        Assert.False(pages.Any(window.CSharpService!.AwaitsRestore), "A question of a project's code waits for a restore that failed, which does not come again");

        File.WriteAllText(config, reads);
        BuildOutcome built = Ui.Await(window.BuildAsync(), "the solution's build with its nuget.config reading", TimeSpan.FromMinutes(2));
        Assert.True(built.Succeeded, $"The solution's build with its nuget.config reading did not succeed: {built.Message}");
        Ui.WaitFor(() => problems.ToolsetProblems.Count == 0, () => $"the packages gone and the failed restore to leave Problems once a build restored them (it lists [{Listed()}])", TimeSpan.FromMinutes(2));
        window.Close();
    }

    /// <summary>A project whose load fails as it is built at design time is listed under it in Problems with its build's
    /// error, and no question of its code waits for a restore of it. One failing in a build of another project it runs is
    /// listed under it too, from the other project's file: two that run it, the second's build taken from the session's
    /// failed results, are each. One whose build ends at a task failing without logging an error is listed with that task,
    /// its target and its place.</summary>
    private void A_project_whose_load_fails_as_it_builds_or_in_a_build_it_runs_says_why_under_it_and_no_question_of_its_code_waits_for_its_restore(ref MainWindow? shared)
    {
        TestFolders.Write(folder, "Bad/Bad.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
            + "  <Target Name=\"Refuse\" BeforeTargets=\"CoreCompile\">\n    <Error Text=\"Bad refuses to compile\" />\n  </Target>\n</Project>\n");
        string greeter = PathNames.Canonical(TestFolders.Write(folder, "Bad/Greeter.cs", "namespace Bad;\n\npublic class Greeter\n{\n}\n"));
        foreach (string caller in (string[])["Caller", "Asker"])
        {
            TestFolders.Write(folder, $"{caller}/{caller}.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
                + "  <Target Name=\"AskBad\" BeforeTargets=\"CoreCompile\">\n    <MSBuild Projects=\"../Bad/Bad.csproj\" Targets=\"Refuse\" />\n  </Target>\n</Project>\n");
            TestFolders.Write(folder, $"{caller}/Calling.cs", $"namespace {caller};\n\npublic class Calling\n{{\n}}\n");
        }
        // A task that fails and says nothing, as one allowed to fail without an error does.
        string quiet = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n"
            + "  <UsingTask TaskName=\"FailQuietly\" TaskFactory=\"RoslynCodeTaskFactory\" AssemblyFile=\"$(MSBuildToolsPath)/Microsoft.Build.Tasks.Core.dll\">\n"
            + "    <Task>\n      <Code Type=\"Class\" Language=\"cs\"><![CDATA[\npublic class FailQuietly : Microsoft.Build.Utilities.Task\n{\n"
            + "    public override bool Execute()\n    {\n        ((Microsoft.Build.Framework.IBuildEngine7)BuildEngine).AllowFailureWithoutError = true;\n        return false;\n    }\n}\n]]></Code>\n    </Task>\n  </UsingTask>\n"
            + "  <Target Name=\"Prepare\" BeforeTargets=\"CoreCompile\">\n    <FailQuietly />\n  </Target>\n</Project>\n";
        TestFolders.Write(folder, "Quiet/Quiet.csproj", quiet);
        TestFolders.Write(folder, "Quiet/Quietly.cs", "namespace Quiet;\n\npublic class Quietly\n{\n}\n");
        int taskLine = quiet.Split('\n').ToList().FindIndex(l => l.Contains("<FailQuietly />", StringComparison.Ordinal)) + 1;
        MainWindow window = OpenOrSwitch(ref shared);
        ProblemsModel problems = window.BottomPanel.Problems;
        string Listed() => string.Join(" | ", problems.ToolsetProblems.Select(p => $"{p.Project}: {p.Message}"));
        Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p is { Severity: ProblemSeverity.Error, Project: "Quiet" }
            && p.Message.Contains($"Quiet.csproj (net11.0): the task FailQuietly of the target Prepare failed at Quiet.csproj({taskLine},5) without logging an error, so its design-time build gave no compiler command line", StringComparison.Ordinal)),
            () => $"Problems to list Quiet's load ending at the task that failed saying nothing, named with its target and place, where a person had only a missing command line (Problems lists [{Listed()}])");
        Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p is { Severity: ProblemSeverity.Error, Project: "Bad" } && p.Message.Contains("Bad refuses to compile", StringComparison.Ordinal))
            && window.Session.Projects.Any(p => p.Name == "Bad" && p.Evaluated is not null),
            () => $"Problems to list Bad's load failing as it builds, and Bad evaluated (Problems lists [{Listed()}])");
        Assert.False(window.CSharpService!.AwaitsRestore(greeter), "A question of the code of Bad, which did not load, waits for its restore, which never comes");
        Ui.WaitFor(() => ((string[])["Caller", "Asker"]).All(caller => problems.ToolsetProblems.Any(p => p.Severity == ProblemSeverity.Error && p.Project == caller && p.Message == "../Bad/Bad.csproj: Bad refuses to compile")),
            () => $"Problems to list the load of Caller and of Asker failing in the build of Bad each runs, under each and from Bad's file, as each is what did not load, "
            + $"where one built beside the other takes the build it ran (Problems lists [{Listed()}])");
    }

    private (string Host, string Launcher, string Helper) WriteSelfContainedProjects()
    {
        string host = PathNames.Canonical(TestFolders.Write(folder, "Host/Host.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <RuntimeIdentifier>$(NETCoreSdkRuntimeIdentifier)</RuntimeIdentifier>
                <SelfContained>true</SelfContained>
                <EnableRuntimePackDownload>false</EnableRuntimePackDownload>
              </PropertyGroup>
              <Target Name="IncludeHelper" BeforeTargets="CoreCompile">
                <MSBuild Projects="../Helper/Helper.csproj" Targets="BeforeBuild" Properties="RuntimeIdentifier=$(NETCoreSdkRuntimeIdentifier)" />
              </Target>
            </Project>

            """));
        string launcher = PathNames.Canonical(TestFolders.Write(folder, "Host/Program.cs", "System.Console.WriteLine(Launcher.Name);\n\npublic static class Launcher\n{\n    public const string Name = \"host\";\n}\n"));
        string helper = PathNames.Canonical(TestFolders.Write(folder, "Helper/Helper.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <SelfContained Condition="'$(RuntimeIdentifier)' != ''">true</SelfContained>
                <RuntimeIdentifiers>$(NETCoreSdkRuntimeIdentifier)</RuntimeIdentifiers>
                <EnableRuntimePackDownload>false</EnableRuntimePackDownload>
              </PropertyGroup>
            </Project>

            """));
        TestFolders.Write(folder, "Helper/Program.cs", "System.Console.WriteLine(\"helper\");\n");
        return (host, launcher, helper);
    }

    /// <summary>A program built self-contained for this system, whose design-time build begins a build of another program
    /// self-contained for it (an MSBuild task giving it the runtime identifier, as Passenger's own app builds its helper
    /// host; BeforeBuild, the build's first step, where the SDK checks the program, as nothing here was compiled), loads with
    /// its code and so does the other: no property a design-time build is given makes a build it runs one the SDK refuses
    /// (NETSDK1067, a self-contained program with no apphost). Neither downloads a runtime pack.</summary>
    private void A_self_contained_program_and_one_its_design_time_build_builds_self_contained_load_with_their_code(
        ref MainWindow? shared, string host, string launcher, string helper)
    {
        MainWindow window = OpenOrSwitch(ref shared);
        ProblemsModel problems = window.BottomPanel.Problems;
        IReadOnlyList<Passenger.Lsp.SymbolInformation> found = Ui.Await(window.CSharpService!.Session!.SymbolsAsync("Launcher"), "the language server's symbols named Launcher");
        Assert.True(window.CSharpService.FailedLoadOf(host) is null && window.CSharpService.FailedLoadOf(helper) is null
            && !problems.ToolsetProblems.Any(p => p.Severity == ProblemSeverity.Error && p.Project is "Host" or "Helper"),
            $"A self-contained program, or the one its design-time build builds self-contained, failed to load: Problems lists [{string.Join(" | ", problems.ToolsetProblems.Select(p => $"{p.Project}: {p.Message}"))}]");
        Assert.True(found.Any(s => PathNames.Same(Passenger.Lsp.DocumentUris.ToPath(s.Location.Uri), launcher)),
            $"The language server holds no Launcher in the self-contained program's code, found [{string.Join(", ", found.Select(s => $"{s.Name} in {s.Location.Uri}"))}]");
    }

    private (string Project, string Said) WriteLoudProject()
    {
        // Built alone, so in the project host's own process, where what it writes is heard: MSBuild's other nodes write nowhere.
        Directory.Delete(Path.GetDirectoryName(project)!, recursive: true);
        string loud = PathNames.Canonical(TestFolders.Write(folder, "Loud/Loud.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
              </PropertyGroup>
              <UsingTask TaskName="SayAloud" TaskFactory="RoslynCodeTaskFactory" AssemblyFile="$(MSBuildToolsPath)/Microsoft.Build.Tasks.Core.dll">
                <Task>
                  <Code Type="Class" Language="cs"><![CDATA[
            using System;
            using System.Diagnostics;
            using System.IO;
            using System.Runtime.InteropServices;

            public class SayAloud : Microsoft.Build.Utilities.Task
            {
                [DllImport("ucrtbase.dll", EntryPoint = "puts")]
                private static extern int PutOnWindows(string line);

                [DllImport("ucrtbase.dll", EntryPoint = "fflush")]
                private static extern int FlushOnWindows(IntPtr stream);

                [DllImport("libc", EntryPoint = "puts")]
                private static extern int Put(string line);

                [DllImport("libc", EntryPoint = "fflush")]
                private static extern int Flush(IntPtr stream);

                public override bool Execute()
                {
                    bool windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
                    Console.WriteLine("Loud wrote through the console");
                    Console.Out.Flush();
                    using (StreamWriter output = new StreamWriter(Console.OpenStandardOutput()))
                    {
                        output.WriteLine("Loud wrote to the standard output");
                    }
                    ProcessStartInfo start = windows ? new ProcessStartInfo("cmd.exe", "/d /c echo Loud wrote through a program it started")
                        : new ProcessStartInfo("/bin/sh", "-c \"echo Loud wrote through a program it started\"");
                    start.UseShellExecute = false;
                    start.CreateNoWindow = true;
                    using (Process started = Process.Start(start))
                    {
                        started.WaitForExit();
                    }
                    if (windows)
                    {
                        PutOnWindows("Loud wrote through the C library");
                        FlushOnWindows(IntPtr.Zero);
                    }
                    else
                    {
                        Put("Loud wrote through the C library");
                        Flush(IntPtr.Zero);
                    }
                    Console.Error.WriteLine("Loud wrote to the console's error");
                    for (int line = 0; line < 4000; line++)
                    {
                        Console.WriteLine("Line " + line + " of the many this task writes, far more than a pipe holds");
                    }
                    return true;
                }
            }
            ]]></Code>
                </Task>
              </UsingTask>
              <Target Name="SayWhatItDid" BeforeTargets="CoreCompile">
                <SayAloud />
              </Target>
            </Project>

            """));
        string said = PathNames.Canonical(TestFolders.Write(folder, "Loud/Said.cs", "namespace Loud;\n\npublic static class Said\n{\n}\n"));
        return (loud, said);
    }

    /// <summary>A project whose design-time build writes to the console, as a task does that says what it did or starts a
    /// program that does (WebCompiler's), by each way there is: the console's writers, the standard output itself, a program
    /// started that inherits it, the C library's standard output and the console's error, then far more than a pipe holds. It
    /// loads with its code, the project host's answers untouched, and Passenger's log keeps each line as its build's output.</summary>
    private void A_project_whose_design_time_build_writes_to_the_console_loads_with_its_code_and_the_log_keeps_each_line_as_its_builds_output(
        ref MainWindow? shared, string loud, string said)
    {
        MainWindow window = OpenOrSwitch(ref shared);
        ProblemsModel problems = window.BottomPanel.Problems;
        IReadOnlyList<Passenger.Lsp.SymbolInformation> found = Ui.Await(window.CSharpService!.Session!.SymbolsAsync("Said"), "the language server's symbols named Said");
        Assert.True(window.CSharpService.FailedLoadOf(loud) is null && !problems.ToolsetProblems.Any(p => p.Severity == ProblemSeverity.Error && p.Project == "Loud"),
            $"A project whose design-time build writes to the console failed to load: Problems lists [{string.Join(" | ", problems.ToolsetProblems.Select(p => $"{p.Project}: {p.Message}"))}]");
        Assert.True(found.Any(s => PathNames.Same(Passenger.Lsp.DocumentUris.ToPath(s.Location.Uri), said)),
            $"The language server holds no Said in the code of the project whose build writes to the console, found [{string.Join(", ", found.Select(s => $"{s.Name} in {s.Location.Uri}"))}]");
        string[] wrote = ["through the console", "to the standard output", "through a program it started", "through the C library", "to the console's error"];
        string[] Unsaid() => [.. wrote.Where(way => !Ui.Shared(IdeErrors.LogPath).Contains($"the design-time build of {loud} wrote: Loud wrote {way}", StringComparison.Ordinal))];
        Ui.WaitFor(() => Unsaid().Length == 0, () => $"Passenger's log to keep what Loud's design-time build wrote {string.Join(", ", Unsaid())} as its build's output, where a person could not tell "
            + $"what wrote it (the log's lines naming Loud: [{string.Join(" | ", Ui.Shared(IdeErrors.LogPath).Split('\n').Where(l => l.Contains("Loud wrote", StringComparison.Ordinal)))}])");
    }

    /// <summary>A project in a folder its user cannot write loads with an error saying the folder is read-only, so MSBuild
    /// cannot write what the project loads with, and the way on, in the status bar and under the project in Problems.</summary>
    private void A_project_in_a_read_only_folder_is_said_to_be_read_only_where_msbuild_cannot_write(ref MainWindow? shared)
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("A folder's read-only mode keeps no one from writing in it on Windows");
            return;
        }
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        string web = Path.GetDirectoryName(project)!;
        UnixFileMode was = File.GetUnixFileMode(web);
        File.SetUnixFileMode(web, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        try
        {
            Assert.SkipWhen(Writable(web), "This user (root) writes in a folder whatever its mode");
            MainWindow window = OpenOrSwitch(ref shared);
            Ui.WaitFor(() => window.Status?.Contains("is read-only", StringComparison.Ordinal) == true,
                () => $"the status bar to say Web cannot be written (it says \"{window.Status}\")");
            string said = window.Status!;
            Assert.True(said.StartsWith($"Error while loading {Path.Combine("Web", "Web.csproj")}: Web is read-only, so MSBuild cannot write the files the project loads with: "
                + "make it writable, or open a copy of it elsewhere (", StringComparison.Ordinal),
                $"The status bar over a project whose folder cannot be written says \"{said}\", not that Web is read-only and the way on");
            Assert.True(window.StatusSeverity == ProblemSeverity.Error, $"The status bar's word that Web is read-only is marked as {window.StatusSeverity?.ToString() ?? "nothing"}, not an error");
            Problem readOnly = window.BottomPanel.Problems.ToolsetProblems.FirstOrDefault(p => p.Severity == ProblemSeverity.Error)
                ?? throw new Xunit.Sdk.XunitException("Problems lists no error for the project whose folder cannot be written");
            Assert.True(readOnly.Project == "Web" && said.Contains(readOnly.Message, StringComparison.Ordinal),
                $"Problems lists the read-only folder's error as \"{readOnly.Message}\" under {readOnly.Project}");
        }
        finally
        {
            File.SetUnixFileMode(web, was);
        }

        static bool Writable(string folder)
        {
            try
            {
                File.WriteAllText(Path.Combine(folder, "probe"), string.Empty);
                File.Delete(Path.Combine(folder, "probe"));
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    /// <summary>A nuget.config naming a local source only a teammate has, under a folder the system owns: the restore's
    /// failure is said in NuGet's words alone, in the status bar and under the project in Problems, never as that folder
    /// being read-only.</summary>
    private void A_local_source_not_there_under_a_system_folder_is_said_in_nugets_words_not_as_that_folder_being_read_only(ref MainWindow? shared)
    {
        string missing = Path.Combine(Path.GetPathRoot(folder)!, "Users", "passenger-teammate", "feeds");
        Assert.SkipWhen(Directory.Exists(missing), $"{missing}, the teammate's source this test names, is here");
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="teammate" value="{missing}" />
              </packageSources>
              <auditSources>
                <clear />
              </auditSources>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        MainWindow window = OpenOrSwitch(ref shared);
        string words = $"The local source '{missing}' doesn't exist.";
        ProblemsModel problems = window.BottomPanel.Problems;
        Ui.WaitFor(() => problems.ToolsetProblems.Any(p => p.Message.Contains(words, StringComparison.Ordinal)),
            () => $"Problems to list Web's restore failing for the teammate's source (it lists [{string.Join(" | ", problems.ToolsetProblems.Select(p => p.Message))}], the status bar says \"{window.Status}\")");
        Problem failed = problems.ToolsetProblems.First(p => p.Message.Contains(words, StringComparison.Ordinal));
        Assert.True(failed is { Severity: ProblemSeverity.Error, Project: "Web" } && !failed.Message.Contains("read-only", StringComparison.Ordinal),
            $"Problems lists the restore's failure as {failed.Severity} \"{failed.Message}\" under {failed.Project}, not NuGet's words alone");
        Assert.True(window.Status?.Contains(words, StringComparison.Ordinal) == true && !window.Status.Contains("read-only", StringComparison.Ordinal),
            $"The status bar says \"{window.Status}\", not NuGet's words alone on the teammate's source");
    }

    /// <summary>A window on the folder, its projects loaded by the language server.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the projects ({window.CSharpService?.State})");
        Ui.Settle();
        return window;
    }

    private MainWindow OpenOrSwitch(ref MainWindow? shared, bool languageServer = true)
    {
        if (shared is null)
        {
            shared = languageServer ? Open() : Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
            return shared;
        }
        SwitchTo(shared, folder, languageServer);
        return shared;
    }

    private static void SwitchTo(MainWindow window, string target, bool languageServer)
    {
        window.DockHost.Hide(ToolWindowIds.Problems);
        window.DockHost.Hide(ToolWindowIds.NuGet);
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        Ui.ResetPrompts(window);
        Ui.SwitchFolder(window, target, "the next project load folder to open");
        if (languageServer)
        {
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the projects ({window.CSharpService?.State})");
            Ui.Settle();
        }
    }

    private static IEnumerable<T> Descendants<T>(Control parent) => parent.GetVisualDescendants().OfType<T>();

    /// <summary>The status bar's words, a link while they have a place to go.</summary>
    private static Button StatusMessage(MainWindow window) => Descendants<Button>(window).Single(b => b.Name == "StatusMessage");

    /// <summary>A click on the status bar's words, as the pointer makes one.</summary>
    private static void ClickStatus(MainWindow window)
    {
        Button said = StatusMessage(window);
        Ui.Click(said);
    }

    private static IEnumerable<Button> Links(Control parent) => Descendants<Button>(parent).Where(b => b.Classes.Contains(StyleClasses.Link));

    /// <summary>The words on the window's buttons, the projects' Install, Update, Downgrade and Remove among them.</summary>
    private static List<string> Labels(NuGetView nuget) => [.. Descendants<Button>(nuget).Select(b => b.Content).OfType<string>()];

    private static List<string> Texts(NuGetView nuget) => [.. nuget.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>()];

    private static string? Version(MainWindow window) =>
        window.Projects.SelectMany(p => p.Packages).Where(p => p.Name == "Passenger.Vulnerable").Select(p => p.Version).FirstOrDefault();
}
