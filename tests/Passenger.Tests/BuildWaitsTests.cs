using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What a build waits for before it starts, or is refused over: a design-time build writing the same project's
/// files, and a file whose save is held or was refused; and the language server starting again beside it.</summary>
public sealed class BuildWaitsTests : BuildRunRig<BuildWaitsTests>
{
    public BuildWaitsTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private BuildWaitsTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override BuildWaitsTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    private static string WriteWpfOverlap(string app)
    {
        WpfApp.Create(app, "Overlap");
        File.WriteAllText(Path.Combine(app, "Directory.Build.targets"), """
            <Project>
              <Target Name="Hold" BeforeTargets="MarkupCompilePass1" Condition="'$(DesignTimeBuild)' == 'true' And !Exists('release')">
                <MakeDir Directories="$(IntermediateOutputPath)" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Timeout="120000" Command="powershell -NoProfile -Command &quot;$held = [IO.File]::Open('$(IntermediateOutputPath)App.g.cs', 'OpenOrCreate', 'Write', 'Read'); Set-Content -Path held -Value held; while (-not (Test-Path release)) { Start-Sleep -Milliseconds 100 }; $held.Dispose()&quot;" />
                <Exec Condition="'$(OS)' != 'Windows_NT'" Timeout="120000" Command="echo held &gt; held; while [ ! -f release ]; do sleep 0.1; done" />
              </Target>
              <Target Name="Overlap" BeforeTargets="MarkupCompilePass1" Condition="'$(DesignTimeBuild)' != 'true' And Exists('held') And !Exists('release')">
                <WriteLinesToFile File="overlapped" Lines="begun" />
              </Target>
            </Project>
            """);
        return Path.Combine(app, "Overlap.csproj");
    }

    private static string WriteAvaloniaOverlap(string app)
    {
        File.WriteAllText(Path.Combine(app, "Overlap.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + $"  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Avalonia\" Version=\"{AvaloniaApp.Version}\" />\n"
            + "    <AvaloniaResource Include=\"Assets/**\" />\n  </ItemGroup>\n</Project>\n");
        Directory.CreateDirectory(Path.Combine(app, "Assets"));
        File.WriteAllText(Path.Combine(app, "Assets", "note.txt"), "a resource\n");
        File.WriteAllText(Path.Combine(app, "Shapes.cs"), "namespace Overlap;\n\npublic sealed class Circle\n{\n}\n");
        File.WriteAllText(Path.Combine(app, "Directory.Build.targets"), """
            <Project>
              <Target Name="Hold" BeforeTargets="GenerateAvaloniaResources" Condition="'$(DesignTimeBuild)' == 'true' And !Exists('release')">
                <MakeDir Directories="$(IntermediateOutputPath)Avalonia" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Timeout="120000" Command="powershell -NoProfile -Command &quot;$held = [IO.File]::Open('$(IntermediateOutputPath)Avalonia\resources', 'OpenOrCreate', 'Write', 'Read'); Set-Content -Path held -Value held; while (-not (Test-Path release)) { Start-Sleep -Milliseconds 100 }; $held.Dispose(); Remove-Item '$(IntermediateOutputPath)Avalonia\resources'&quot;" />
                <Exec Condition="'$(OS)' != 'Windows_NT'" Timeout="120000" Command="echo held &gt; held; while [ ! -f release ]; do sleep 0.1; done" />
              </Target>
              <Target Name="Overlap" BeforeTargets="GenerateAvaloniaResources" Condition="'$(DesignTimeBuild)' != 'true' And Exists('held') And !Exists('release')">
                <WriteLinesToFile File="overlapped" Lines="begun" />
              </Target>
            </Project>
            """);
        return Path.Combine(app, "Overlap.csproj");
    }

    /// <summary>The gate's checks of waiting for WPF and Avalonia design-time builds, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_design_time_build_overlaps_hold_as_one_flow()
    {
        string wpfApp = PathNames.Canonical(TestFolders.Create("wpf-build-"));
        string avaloniaApp = PathNames.Canonical(TestFolders.Create("avalonia-build-"));
        try
        {
            RestoreParallel(WriteWpfOverlap(wpfApp), WriteAvaloniaOverlap(avaloniaApp));

            StepApart("a build begun while a wpf apps design time build writes its generated code waits for it and succeeds", t => t.A_build_begun_while_a_wpf_apps_design_time_build_writes_its_generated_code_waits_for_it_and_succeeds(wpfApp));
            StepApart("a build begun while an avalonia apps design time build writes its resources waits for it and succeeds", t => t.A_build_begun_while_an_avalonia_apps_design_time_build_writes_its_resources_waits_for_it_and_succeeds(avaloniaApp));
        }
        finally
        {
            TestFolders.Delete(wpfApp);
            TestFolders.Delete(avaloniaApp);
        }
    }

    /// <summary>#3849: the language server restores a project never restored as it loads it, and a build started then restores it
    /// too: one waits for the other, whichever began, and both end. A restore says as it begins and ends, and the first is held
    /// open until the other waits for it.</summary>
    [AvaloniaFact]
    public void A_project_is_restored_by_one_at_a_time_whether_the_server_or_a_build_began()
    {
        Flow.Step("a build waits for the server's restore", () => OneRestoreAtATime(serverFirst: true));
        Flow.Step("the server's restore waits for a build's", () => OneRestoreAtATime(serverFirst: false));
        Flow.Step("dotnet watch begins once a project never restored is, and at once the next time", RestoredBeforeWatched);
    }

    private static void RestoredBeforeWatched()
    {
        string app = PathNames.Canonical(TestFolders.Create("restores-"));
        string said = Path.Combine(app, "restores.txt");
        WriteRestores(app);
        File.WriteAllText(Path.Combine(app, "release"), "go");
        MainWindow window = Ui.OpenFolder(app, languageServer: false);
        try
        {
            window.ApplySettings(window.Settings with { HotReload = true });
            RestoreTurns turns = window.Session.DesignTimeBuilds.Restores;
            using (Ui.Await(turns.TakeAsync(null, CancellationToken.None), "a turn of the test's own"))
            {
                window.Perform(AppActions.RunProgram);
                Ui.PumpUntil(() => turns.Waiting == 1, "the run to wait for its turn at restoring", TimeSpan.FromMinutes(2));
                Assert.False(File.Exists(said) || window.Runner.IsRunning, "The run restored, or dotnet watch began, while another had the turn");
            }
            Ui.PumpUntil(() => File.Exists(said) && window.Runner.IsRunning, "dotnet watch to begin", TimeSpan.FromMinutes(3));
            Assert.Equal(["begins", "ended"], Lines(said).Take(2));
            Ui.PumpUntil(() => Output(window).Contains("Hello", StringComparison.Ordinal), "the program to run", TimeSpan.FromMinutes(3));
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "dotnet watch to end", TimeSpan.FromMinutes(1));

            string built = window.BottomPanel.Build.Document.Snapshot.ToString();
            window.Perform(AppActions.RunProgram);
            Ui.PumpUntil(() => window.Runner.IsRunning, "dotnet watch to begin again", TimeSpan.FromMinutes(2));
            Assert.Equal(built, window.BottomPanel.Build.Document.Snapshot.ToString());
        }
        finally
        {
            window.Perform(AppActions.Stop);
            window.Close();
            TestFolders.Delete(app);
        }
    }

    private static string[] Lines(string path) => Ui.Shared(path).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>A program whose restore says in restores.txt as it begins and ends, and goes no further until there is a file named release.</summary>
    private static void WriteRestores(string app)
    {
        TestFolders.Write(app, "Overlap.csproj", TestProjects.Console());
        TestFolders.Write(app, "Program.cs", "System.Console.WriteLine(\"Hello\");\n");
        TestFolders.Write(app, "Directory.Build.targets", """
            <Project>
              <Target Name="Begins" BeforeTargets="Restore">
                <WriteLinesToFile File="$(MSBuildThisFileDirectory)restores.txt" Lines="begins" />
                <Exec Condition="'$(OS)' == 'Windows_NT' And !Exists('$(MSBuildThisFileDirectory)release')" Timeout="240000"
                      Command="powershell -NoProfile -Command &quot;while (-not (Test-Path '$(MSBuildThisFileDirectory)release')) { Start-Sleep -Milliseconds 100 }&quot;" />
                <Exec Condition="'$(OS)' != 'Windows_NT' And !Exists('$(MSBuildThisFileDirectory)release')" Timeout="240000" Command="while [ ! -f release ]; do sleep 0.1; done" WorkingDirectory="$(MSBuildThisFileDirectory)" />
              </Target>
              <Target Name="Ended" AfterTargets="Restore">
                <WriteLinesToFile File="$(MSBuildThisFileDirectory)restores.txt" Lines="ended" />
              </Target>
            </Project>
            """);
    }

    private static void OneRestoreAtATime(bool serverFirst)
    {
        string app = PathNames.Canonical(TestFolders.Create("restores-"));
        string release = Path.Combine(app, "release"), said = Path.Combine(app, "restores.txt");
        WriteRestores(app);
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        try
        {
            window.OpenFolder(app);
            // Pumped, not settled: what the window waits for is held.
            Ui.PumpUntil(() => window.Projects.Count == 1, "the project to be read", TimeSpan.FromMinutes(2));
            RestoreTurns turns = window.Session.DesignTimeBuilds.Restores;
            Task<BuildOutcome> building;
            using (Ui.Await(turns.TakeAsync(null, CancellationToken.None), "a turn of the test's own, which both queue behind"))
            {
                Ui.PumpUntil(() => !serverFirst || turns.Waiting == 1, "the server to ask for its restore", TimeSpan.FromMinutes(3));
                building = window.Builds.BuildAsync(CancellationToken.None);
                Ui.PumpUntil(() => turns.Waiting == 2, "the server and the build to wait for their turns", TimeSpan.FromMinutes(3));
                Assert.False(File.Exists(said), "A restore began while another had the turn");
            }
            Ui.PumpUntil(() => File.Exists(said), "the first of the two to begin its restore", TimeSpan.FromMinutes(3));
            Assert.Equal(1, turns.Waiting);
            File.WriteAllText(release, "go");
            Ui.PumpUntil(() => building.IsCompleted, "the build", TimeSpan.FromMinutes(3));
            BuildOutcome built = Ui.Await(building, "the build");
            Assert.True(built.Succeeded, $"The project did not build beside the server's restore: {string.Join('\n', built.Output)}");
            Ui.PumpUntil(() => window.CSharpService?.Session is { IsLoaded: true } && !turns.IsTaken, "the server to have the project, and nobody to restore any more", TimeSpan.FromMinutes(3));
            string[] lines = Lines(said);
            Assert.True(lines.Length >= 4 && lines.Chunk(2).All(two => two is ["begins", "ended"]), $"Two restores of the project ran at once: {string.Join(' ', lines)}");
        }
        finally
        {
            File.WriteAllText(release, "go");
            window.Close();
            TestFolders.Delete(app);
        }
    }

    /// <summary>A build waits for a held file's save to land, goes on through the language server starting again and
    /// ends its nodes with it, each on the systems it holds on, as one step whose rows pass over the others, each in an
    /// instance of its own.</summary>
    [AvaloniaFact]
    public void A_build_waits_for_a_held_save_and_outlasts_the_language_server_starting_again()
    {
        folders.Expect(OperatingSystem.IsWindows() ? 2 : 1);
        Flow.Step("a build waits for a held save and outlasts the language server's start and its nodes", () => Cases.All(
            ("a build pressed while a held files save lands waits for it and compiles the saved text", () => Flow.StepApart("a build pressed while a held files save lands waits for it and compiles the saved text", () => new BuildWaitsTests(folders), t => t.A_build_pressed_while_a_held_files_save_lands_waits_for_it_and_compiles_the_saved_text())),
            ("a build goes on through the language server starting again while it runs", () => Flow.StepApart("a build goes on through the language server starting again while it runs", () => new BuildWaitsTests(folders), t => t.A_build_goes_on_through_the_language_server_starting_again_while_it_runs())),
            ("the language servers msbuild nodes end with it on windows too", () => Flow.StepApart("the language servers msbuild nodes end with it on windows too", () => new BuildWaitsTests(folders), t => t.The_language_servers_msbuild_nodes_end_with_it_on_windows_too()))));
    }

    /// <summary>Windows refuses a save while another program holds the file sharing neither writes nor its deletion, and
    /// Build is pressed at once: the build waits for the save to land, saying so, and compiles the saved text (an error
    /// typed into it), never the file as it was.</summary>
    private void A_build_pressed_while_a_held_files_save_lands_waits_for_it_and_compiles_the_saved_text()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string shop = TestFolders.Create("build-held-");
        TestFolders.Write(shop, "Shop.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        string program = TestFolders.Write(shop, "Program.cs", "Console.WriteLine(\"Hello\");\n");
        MainWindow window = Ui.OpenFolder(shop, languageServer: false);
        window.OpenFile(program);
        Ui.Settle();
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(window.EditorArea.Active!.Text.Snapshot.Length);
        window.KeyTextInput("int count = true;");
        Ui.Settle();
        using (new FileStream(program, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Press(window, Ui.Shortcut(AppActions.Save), settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "the window to take the held file's save", TimeSpan.FromSeconds(10));
            Ui.Press(window, Ui.Shortcut(AppActions.Build), settle: false);
            Ui.PumpUntil(() => window.Actions.Work.Of(AppActions.Build)?.Stage.Shown == "Waiting for Program.cs to be saved…",
                "the build to wait for Program.cs's save", TimeSpan.FromSeconds(10));
        }
        Ui.WaitFor(() => !window.IsBuilding, () => $"the build to end once Program.cs was saved: {window.Status}", TimeSpan.FromMinutes(2));
        Assert.True(window.BottomPanel.Problems.Problems.Any(p => p.Code == "CS0029"),
            $"The build compiled Program.cs as it was before the save, not the error saved into it: {window.Status}");
        Assert.StartsWith("Build failed: 1 error", window.Status, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Roslyn restores a project never restored itself, and its restore leaves an MSBuild node waiting to be reused,
    /// in the language server's process group, which ends when the server is started again (after it crashed or hung). A
    /// build the IDE starts never takes that node up, so the server started again while the build runs ends nothing of
    /// the build's. On Windows the restore's node is no part of the server's tree once the restore has gone. Where MSBuild
    /// keeps no node of the restore (other builds' nodes filling its count), there is none to see, and the test skips.</summary>
    private void A_build_goes_on_through_the_language_server_starting_again_while_it_runs()
    {
        Nice.SkipUnlessMSBuildKeepsNodes();
        WriteTwoProjects();
        Write("Directory.Build.targets", """
            <Project>
              <Target Name="Wait" BeforeTargets="Build" Condition="'$(DesignTimeBuild)' != 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo $$ &gt; step.pid; sleep 4" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path step.pid -Value $PID; Start-Sleep -Seconds 4&quot;" />
              </Target>
            </Project>
            """);
        using OwnMSBuild msbuild = new(("MSBUILDENSURESTDOUTFORTASKPROCESSES", null));
        Ui.Await(Waiting.Apart(Processes.UntilMSBuildKeepsNodesAsync), "MSBuild to count no more nodes than it keeps, for the restore to keep its own",
            TimeSpan.FromMinutes(3));
        // Settling waits for the projects to load, which Roslyn says once its restore of Tools has ended.
        MainWindow window = Open(languageServer: true);
        int server = window.CSharpService!.Session!.Server.ProcessId;
        if (!OperatingSystem.IsWindows() && ServerNodes(server).Length == 0)
        {
            (int counted, int most) = Processes.MSBuildNodesCounted();
            string nodes = string.Join('\n', Processes.MSBuildNodes().Select(n => $"{Processes.Describe(n.Key)} {n.Value}"));
            window.Close();
            Assert.Skip($"The language server's restore left no MSBuild node in its process group, so there is none for a build to take up: MSBuild keeps none of a build's nodes while it counts more than {most} as the build ends, other builds' among them ({counted} now). MSBuild nodes now:\n{nodes}");
        }
        try
        {
            window.Perform(AppActions.Build);
            string[] projects = ["Hello", "Tools"];
            foreach (string project in projects)
            {
                Processes.WrittenId(Path.Combine(Folder, "src", project, "step.pid"), $"{project}'s step to start");
            }
            OwnProcess.Of(server).Kill(alone: true);
            Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(2));
            Assert.True(window.Status == "Build succeeded",
                $"The build failed once the language server was started again under it ({window.Status}):\n{window.BottomPanel.Build.Document.Snapshot}");
            Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true } session && session.Server.ProcessId != server, "the language server to be started again");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsBuilding, "the build to stop");
            window.Close();
        }
    }

    /// <summary>On Windows the MSBuild nodes the language server's restore leaves to be reused are no part of the server's
    /// tree once the restore has gone, and one no build ever took up keeps the folder it was started in, the solution's,
    /// which Windows then lets nobody delete. They end with the server, as its process group ends them elsewhere: none is
    /// left once the window closes.</summary>
    private void The_language_servers_msbuild_nodes_end_with_it_on_windows_too()
    {
        using IDisposable leftToServer = Passenger.App.Workspace.FirstRestore.LeftToServer();
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere the server's process group holds its nodes, which A_build_goes_on_through_the_language_server_starting_again_while_it_runs checks");
        WriteTwoProjects();
        using OwnMSBuild msbuild = new();
        // Settling waits for the projects to load, which Roslyn says once its restore of Tools has ended.
        MainWindow window = Open(languageServer: true);
        string server = $"passenger-{Environment.ProcessId}-server-";
        int[] restored = [.. Processes.WindowsMSBuildNodes().Where(node => node.Value.Contains(server, StringComparison.Ordinal)).Select(node => node.Key)];
        window.Close();
        Assert.True(restored.Length > 0, "The language server's restore left no MSBuild node, so none could outlive it");
        Ui.WaitFor(() => !restored.Any(Processes.IsRunning),
            () => $"the language server's MSBuild nodes to end with it as its window closed; still running: {string.Join(", ", restored.Where(Processes.IsRunning).Select(Processes.Describe))}",
            TimeSpan.FromSeconds(30));
    }

    /// <summary>A WPF app built the moment it opens, while the project host's design-time build of it (the language
    /// server's) is writing its generated code: both write obj/…/App.g.cs, which Windows lets one writer have. The
    /// build waits for the design-time build, the Build window saying so, and runs alone. Here the design-time build
    /// holds App.g.cs as MarkupCompile does while it writes it, until the test lets it go; a build's MarkupCompile
    /// begun meanwhile says so. A design-time build after the build finds its output up to date and deletes none of it.</summary>
    private void A_build_begun_while_a_wpf_apps_design_time_build_writes_its_generated_code_waits_for_it_and_succeeds(string? preRestored = null)
    {
        string app = preRestored ?? PathNames.Canonical(TestFolders.Create("wpf-build-"));
        string release = Path.Combine(app, "release");
        try
        {
            if (preRestored is null)
            {
                TestFolders.Prepare(() => Restore.Run(WriteWpfOverlap(app)), app);
            }
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFolder(app);
            try
            {
                // Pumped, not settled: the language server's load waits for the design-time build.
                Ui.PumpUntil(() => File.Exists(Path.Combine(app, "held")), "the design-time build to hold App.g.cs", TimeSpan.FromMinutes(2));
                Assert.True(window.Perform(AppActions.Build));
                const string waiting = "Waiting for the design-time build of Overlap to end";
                Ui.PumpUntil(() => !window.IsBuilding || window.BottomPanel.Build.Document.Snapshot.ToString().Contains(waiting, StringComparison.Ordinal),
                    "the build to wait for the design-time build or end", TimeSpan.FromMinutes(2));
                File.WriteAllText(release, "go");
                Ui.PumpUntil(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(3));
                string built = window.BottomPanel.Build.Document.Snapshot.ToString();
                Assert.False(File.Exists(Path.Combine(app, "overlapped")), $"The build's MarkupCompile ran while the design-time build had App.g.cs open ({window.Status}):\n{built}");
                Assert.True(window.Status == "Build succeeded", $"The WPF app did not build once its design-time build had ended ({window.Status}):\n{built}");
                Assert.Contains(waiting, built, StringComparison.Ordinal);
                string baml = Path.Combine(app, "obj", "Debug", $"{WpfApp.Framework}-windows", "MainWindow.baml");
                Assert.True(File.Exists(baml), $"The build compiled no {baml}:\n{built}");
                int designed = window.Session.DesignTimeBuilds.Builds;
                File.AppendAllText(Path.Combine(app, "Overlap.csproj"), Environment.NewLine);
                Ui.PumpUntil(() => window.Session.DesignTimeBuilds.Builds > designed, "a design-time build of Overlap once its project file was written", TimeSpan.FromMinutes(2));
                Assert.True(File.Exists(baml), "A design-time build after the build deleted the MainWindow.baml the build compiled, which a build of the app beside it then finds missing (BG1002)");
            }
            finally
            {
                File.WriteAllText(release, "go");
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(app);
        }
    }

    /// <summary>An Avalonia app built as it opens, while the host's design-time build of it writes its resources
    /// (GenerateAvaloniaResources runs before CoreCompile, so in a design-time build too), which Windows lets one
    /// writer have: the build waits. Here the design-time build holds the resources open until the test lets it go,
    /// then deletes the empty file it held (taken as up to date, it would be embedded: AVLN9999) for the task to write;
    /// a build begun meanwhile says so.</summary>
    private void A_build_begun_while_an_avalonia_apps_design_time_build_writes_its_resources_waits_for_it_and_succeeds(string? preRestored = null)
    {
        string app = preRestored ?? PathNames.Canonical(TestFolders.Create("avalonia-build-"));
        string release = Path.Combine(app, "release");
        try
        {
            if (preRestored is null)
            {
                TestFolders.Prepare(() => Restore.Run(WriteAvaloniaOverlap(app)), app);
            }
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFolder(app);
            try
            {
                // Pumped, not settled: the language server's load waits for the design-time build.
                Ui.PumpUntil(() => File.Exists(Path.Combine(app, "held")), "the design-time build to hold the Avalonia resources", TimeSpan.FromMinutes(2));
                Assert.True(window.Perform(AppActions.Build));
                const string waiting = "Waiting for the design-time build of Overlap to end";
                Ui.PumpUntil(() => !window.IsBuilding || window.BottomPanel.Build.Document.Snapshot.ToString().Contains(waiting, StringComparison.Ordinal),
                    "the build to wait for the design-time build or end", TimeSpan.FromMinutes(2));
                File.WriteAllText(release, "go");
                Ui.PumpUntil(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(3));
                string built = window.BottomPanel.Build.Document.Snapshot.ToString();
                Assert.False(File.Exists(Path.Combine(app, "overlapped")), $"The build wrote the Avalonia resources while the design-time build had them open ({window.Status}):\n{built}");
                Assert.True(window.Status == "Build succeeded", $"The Avalonia app did not build once its design-time build had ended ({Ui.Said(window)}):\n{built}");
                Assert.Contains(waiting, built, StringComparison.Ordinal);
            }
            finally
            {
                File.WriteAllText(release, "go");
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(app);
        }
    }

    /// <summary>The MSBuild worker nodes in a process group (the language server's), by the group ps lists for each process;
    /// none on Windows, which has no ps.</summary>
    private static int[] ServerNodes(int group)
    {
        if (OperatingSystem.IsWindows())
        {
            return [];
        }
        return [.. Processes.Ps("-A", "-o", "pid=,pgid=,command=")
            .Select(line => line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries))
            .Where(words => words.Length == 3 && words[2].Contains("/nodemode:1", StringComparison.Ordinal)
                && int.TryParse(words[1], System.Globalization.CultureInfo.InvariantCulture, out int pgid) && pgid == group)
            .Select(words => int.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>An edit whose save is refused (its file read-only, as one not checked out is) stays unsaved in the editor, and
    /// Build and Commit, which would take the disk's older text, are refused naming the file, nothing built or committed.</summary>
    [AvaloniaFact]
    public void Build_and_commit_are_refused_naming_a_file_whose_save_was_refused()
    {
        folders.Expect(1);
        const string Refused = "Program.cs could not be saved: Program.cs is read-only";
        string program = Path.Combine(Folder, "src", "Hello", "Program.cs");
        TestGit.Init(Folder);
        File.WriteAllText(program, "Console.WriteLine(\"Changed on disk\");\n");
        File.SetAttributes(program, FileAttributes.ReadOnly);
        MainWindow window = Open();
        try
        {
            window.Confirm = (_, _, _) => Task.FromResult(false);
            window.OpenFile(program);
            Ui.Settle();
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
            window.KeyTextInput("// Unsaved ");
            Ui.Settle();
            Assert.True(window.EditorArea.Active is { Name: "Program.cs", IsModified: true }, "The edit of the read-only Program.cs was not kept unsaved");

            BuildOutcome built = Ui.Landed(window.BuildAsync(), "the build's outcome");
            Assert.True(built.Status == BuildStatus.NotStarted && built.Message.English == Refused,
                $"A build with Program.cs's edit unsaved ended {built.Status}, saying \"{built.Message}\": it built the disk's older text");
            Assert.Equal(Refused, window.Status);

            window.Perform(AppActions.Commit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Program.cs"), "Program.cs listed as modified");
            commit.Message = "The disk's text";
            Assert.False(Ui.Landed(commit.CommitAsync(push: false), "the commit's answer"), "The commit was made of Program.cs's older text on disk");
            Assert.Equal(Refused, window.Status);
            Assert.Equal("First", TestGit.Run(Folder, "log", "-1", "--format=%s").Trim());
            Assert.True(window.EditorArea.Active!.IsModified, "Program.cs's edit was taken for saved");
        }
        finally
        {
            File.SetAttributes(program, FileAttributes.Normal);
            Ui.Press(window, Ui.Shortcut(AppActions.Save));
            window.Close();
        }
    }
}
