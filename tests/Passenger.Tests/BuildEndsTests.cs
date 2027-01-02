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
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A build or run that ends before it is through, whole and with nothing left waiting: stopped, unable to
/// start, or its window closed; and a web project's page opened once it listens, not before.</summary>
public sealed class BuildEndsTests : BuildRunRig<BuildEndsTests>
{
    public BuildEndsTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private BuildEndsTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override BuildEndsTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    /// <summary>The gate's checks of stopping builds and builds that cannot start, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_stopped_and_refused_builds_hold_as_one_flow()
    {
        folders.Expect(2);
        StepApart("a build under dotnet tests environment ends and stopping a build ends its steps wherever msbuild ran them and nothing more is written after", t => t.A_build_under_dotnet_tests_environment_ends_and_stopping_a_build_ends_its_steps_wherever_msbuild_ran_them_and_nothing_more_is_written_after());
        StepApart("a build that cannot start says why and leaves nothing waiting", t => t.A_build_that_cannot_start_says_why_and_leaves_nothing_waiting());
    }

    /// <summary>The gate's checks of a web project's browser launch and ending a build with the window, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_browser_launch_and_closing_build_hold_as_one_flow()
    {
        folders.Expect(1);
        string webBrowseFolder = TestFolders.Create("build-site-");
        try
        {
            RestoreParallel(WriteHelloAndSiteSolution(webBrowseFolder));

            StepApart("a web project whose profile launches the browser opens its launch url once it listens and not before", webBrowseFolder, t => t.A_web_project_whose_profile_launches_the_browser_opens_its_launch_url_once_it_listens_and_not_before(preRestored: true));
            StepApart("a build still running when the window closes ends with it", t => t.A_build_still_running_when_the_window_closes_ends_with_it());
        }
        finally
        {
            TestFolders.Delete(webBrowseFolder);
        }
    }

    /// <summary>A build under dotnet test's environment, which sets MSBUILDENSURESTDOUTFORTASKPROCESSES, ends though a node
    /// MSBuild started waits on to be reused (the test's own MSBuild, <see cref="OwnMSBuild"/>, has none idle). Then, in a
    /// person's IDE's environment, after a build that left its nodes for the next, Stop pressed while each project's build
    /// runs a step writing to its output folder until ended (as a code generator, a bundler or tests in the build would)
    /// ends every step, and nothing more is written; each line names its step's shell, for a failure to say who wrote.</summary>
    private void A_build_under_dotnet_tests_environment_ends_and_stopping_a_build_ends_its_steps_wherever_msbuild_ran_them_and_nothing_more_is_written_after()
    {
        WriteTwoProjects();
        using OwnMSBuild tested = new(("MSBUILDENSURESTDOUTFORTASKPROCESSES", "1"));
        // Settling waits for Roslyn to say the projects loaded, which it says once its restore's output has ended.
        MainWindow window = Open(languageServer: true);
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        List<OwnProcess> steps = [];
        try
        {
            window.Perform(AppActions.Build);
            int command = BuildCommand(window, null);
            Assert.True(Processes.Gone(command, TimeSpan.FromMinutes(2)), "The build's dotnet command never ended");
            Ui.PumpUntil(() => !window.IsBuilding,
                "the Build window to stop saying it is building once the build's dotnet command ended (a node MSBuild started holding its output open keeps it building)",
                TimeSpan.FromSeconds(10));
            Assert.True(window.Status == "Build succeeded", $"The build did not succeed: {Ui.Said(window)}");
            Assert.EndsWith("Process finished with exit code 0.\n", window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);

            using OwnMSBuild person = new(("MSBUILDENSURESTDOUTFORTASKPROCESSES", null));
            window.Perform(AppActions.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the first build in a person's environment", TimeSpan.FromMinutes(2));
            Assert.True(window.Status == "Build succeeded", $"The build did not succeed: {Ui.Said(window)}");

            Write("Directory.Build.targets", """
                <Project>
                  <Target Name="Write" BeforeTargets="Build" Condition="'$(DesignTimeBuild)' != 'true'">
                    <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo $$ &gt; step.pid; while true; do date +&quot;$$ %T&quot; &gt;&gt; '$(OutDir)written.txt'; sleep 0.2; done" />
                    <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path step.pid -Value $PID; while ($true) { Add-Content -Path '$(OutDir)written.txt' -Value ([string]$PID + ' ' + (Get-Date -Format o)); Start-Sleep -Milliseconds 200 }&quot;" />
                  </Target>
                </Project>
                """);
            string[] projects = ["Hello", "Tools"];
            int? first = window.Builder.ProcessId;
            window.Perform(AppActions.Build);
            command = BuildCommand(window, first);
            // Both projects build at once; one that waits for the other would never start, its step never ending.
            _ = Processes.WrittenId([.. projects.Select(p => Path.Combine(Folder, "src", p, "step.pid"))], "a project's step to start");
            // Pumped, not settled: the build holds background work until it ends.
            Ui.PumpUntil(() => projects.Any(p => File.Exists(Path.Combine(Folder, "src", p, "bin", "Debug", TestProjects.Framework, "written.txt"))),
                "a project's step to write into its output folder", TimeSpan.FromSeconds(60));
            steps.AddRange(projects.Select(p => Processes.ReadId(Path.Combine(Folder, "src", p, "step.pid"))).Where(id => id > 0).Select(OwnProcess.Of));
            HashSet<int> groups = [];
            string before = StepTree(command, groups);
            DateTime stopped = DateTime.Now;
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsBuilding, "the build to stop");
            DateTime ended = DateTime.Now;
            Assert.Equal("Build stopped", window.Status);

            foreach (OwnProcess step in steps)
            {
                Assert.True(Processes.Gone(step.Id), $"After Stop, the build's step {Processes.Describe(step.Id)} went on running: MSBuild ran it in a process that Stop did not end");
            }
            Assert.True(Processes.Gone(command), "After Stop, the build's dotnet command went on running");
            string[] written = [.. projects.Select(p => Path.Combine(Folder, "src", p, "bin", "Debug", TestProjects.Framework, "written.txt")).Where(File.Exists)];
            Assert.NotEmpty(written);
            long[] lengths = [.. written.Select(f => new FileInfo(f).Length)];
            DateTime looked = DateTime.Now;
            Ui.Hold(TimeSpan.FromSeconds(2), "long enough for a build still running to write to its output folder again");
            if (!lengths.SequenceEqual(written.Select(f => new FileInfo(f).Length)))
            {
                string after = StepTree(command, groups);
                List<string> said = [];
                foreach ((string file, long length) in written.Zip(lengths))
                {
                    string[] lines = File.ReadAllText(file)[(int)length..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length == 0)
                    {
                        continue;
                    }
                    foreach (int writer in lines.Select(l => int.TryParse(l.Split(' ')[0], out int id) ? id : 0).Where(id => id > 0).Distinct())
                    {
                        string known = steps.Any(s => s.Id == writer) ? "a step the test knew" : "a step the test never knew";
                        said.Add($"{Path.GetRelativePath(Folder, file)}: {lines.Count(l => l.StartsWith($"{writer} ", StringComparison.Ordinal))} lines from the shell of "
                            + $"{known}, {Processes.Describe(writer)} (a shell gone, what it had forked)");
                        if (!steps.Any(s => s.Id == writer))
                        {
                            steps.Add(OwnProcess.Of(writer));
                        }
                    }
                    said.Add($"  its lines after the look: {string.Join(" | ", lines)}");
                }
                Assert.Fail($"After Stop, the build went on writing to its output folder:\n{string.Join('\n', said)}\n"
                    + $"Stop pressed at {stopped:HH:mm:ss.fff}, the build stopped at {ended:HH:mm:ss.fff}, its output looked at {looked:HH:mm:ss.fff}, now {DateTime.Now:HH:mm:ss.fff}; "
                    + $"the steps the test knew: {string.Join(", ", steps.Select(s => s.Id))}; the build's command {command}.\nBefore Stop:\n{before}\nNow:\n{after}");
            }
        }
        finally
        {
            steps.ForEach(step => step.Kill());
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsBuilding, "the build to stop");
            window.Close();
        }
    }

    /// <summary>A build's processes as ps lists them (id, parent, group, start and command line): its command's group, the
    /// groups of the IDE's MSBuild worker nodes and those named before, and everything those started; none on Windows.</summary>
    private static string StepTree(int command, HashSet<int> groups)
    {
        if (OperatingSystem.IsWindows())
        {
            return "";
        }
        List<(int Pid, int Parent, int Group, string Line)> all = [];
        foreach (string line in Processes.Ps("-A", "-o", "pid=,ppid=,pgid=,lstart=,command="))
        {
            string[] words = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 4 && int.TryParse(words[0], out int pid) && int.TryParse(words[1], out int parent) && int.TryParse(words[2], out int group))
            {
                all.Add((pid, parent, group, line));
            }
        }
        string salt = $"passenger-{Environment.ProcessId}";
        HashSet<int> nodes = [.. Processes.MSBuildNodes().Where(n => n.Value.Contains(salt, StringComparison.Ordinal)).Select(n => n.Key)];
        groups.Add(command);
        groups.UnionWith(all.Where(p => nodes.Contains(p.Pid)).Select(p => p.Group));
        HashSet<int> shown = [.. all.Where(p => groups.Contains(p.Group) || nodes.Contains(p.Pid)).Select(p => p.Pid)];
        for (int added = 1; added > 0;)
        {
            int[] more = [.. all.Where(p => !shown.Contains(p.Pid) && shown.Contains(p.Parent)).Select(p => p.Pid)];
            shown.UnionWith(more);
            added = more.Length;
        }
        return string.Join('\n', all.Where(p => shown.Contains(p.Pid)).Select(p => $"  {p.Line}"));
    }

    /// <summary>The dotnet command of the build just begun, once it has started: a build starts it once the project host
    /// has held its design-time builds off. Pumped, not settled, as the build holds background work until it ends.</summary>
    private static int BuildCommand(MainWindow window, int? before)
    {
        Ui.PumpUntil(() => window.Builder.ProcessId is { } started && started != before, "the build's dotnet command to start");
        return window.Builder.ProcessId!.Value;
    }

    private void A_web_project_whose_profile_launches_the_browser_opens_its_launch_url_once_it_listens_and_not_before(bool preRestored = false)
    {
        // Each profile's port held from now until its site is about to listen there.
        using HeldPort browse = new();
        using HeldPort quiet = new();
        if (!preRestored)
        {
            Write("Sample.slnx", "<Solution>\n  <Project Path=\"src/Hello/Hello.csproj\" />\n  <Project Path=\"src/Site/Site.csproj\" />\n</Solution>\n");
            Write("src/Site/Site.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            Restore.Run(Path.Combine(Folder, "src", "Site"));
        }
        // Started, it listens only once the test lets it, to tell opening once it listens from opening once it started.
        string listen = Path.Combine(Folder, "listen");
        Write("src/Site/Program.cs", $"Console.WriteLine(\"Warming up\");\nwhile (!File.Exists(@\"{listen}\"))\n{{\n    Thread.Sleep(20);\n}}\n"
            + "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/orders\", () => \"Orders\");\napp.Run();\n");
        Write("src/Site/Properties/launchSettings.json", "{\n  \"profiles\": {\n"
            + $"    \"Browse\": {{ \"commandName\": \"Project\", \"launchBrowser\": true, \"launchUrl\": \"orders\", \"applicationUrl\": \"http://127.0.0.1:{browse.Port}\" }},\n"
            + $"    \"Quiet\": {{ \"commandName\": \"Project\", \"applicationUrl\": \"http://127.0.0.1:{quiet.Port}\" }}\n  }}\n}}\n");
        MainWindow window = Open();
        try
        {
            // As dotnet new web writes it, the project file names no output type: the Web SDK makes it an executable.
            Assert.Equal(["Hello", "Site: Browse", "Site: Quiet"], window.Configurations.Select(c => c.Name));
            Assert.True(window.SelectConfiguration("Site: Browse"));
            Ui.Launched(window, window.RunAsync(), "the site to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Output(window).Contains("Warming up", StringComparison.Ordinal), "the site to start", TimeSpan.FromMinutes(2));
            Ui.Hold(TimeSpan.FromSeconds(2), "the site warming up, its port refusing every connection: no browser is to open meanwhile");
            Assert.True(window.Browsed.Count == 0, $"The browser opened {window.Browsed.FirstOrDefault()} before the site listened");

            browse.LetGo(listen);
            Ui.WaitFor(() => window.Browsed.Count > 0, "the browser to open once the site listens", TimeSpan.FromSeconds(60));
            Uri opened = Assert.Single(window.Browsed);
            Assert.Equal($"http://127.0.0.1:{browse.Port}/orders", opened.AbsoluteUri);
            using (System.Net.Http.HttpClient client = new())
            {
                Assert.Equal("Orders", Ui.Await(Waiting.Apart(() => client.GetStringAsync(opened)), "the site's answer at its launch URL"));
            }
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the site to stop");

            File.Delete(listen);
            Assert.True(window.SelectConfiguration("Site: Quiet"));
            Ui.Launched(window, window.RunAsync(), "the quiet site to start", TimeSpan.FromMinutes(2));
            quiet.LetGo(listen);
            Ui.WaitFor(() => Output(window).Contains("Now listening on:", StringComparison.Ordinal), "the quiet site to listen", TimeSpan.FromMinutes(2));
            Ui.Hold(TimeSpan.FromSeconds(1.5), "the quiet site running a while, listening: no browser is to open meanwhile");
            Assert.Single(window.Browsed);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the site to stop");
            window.Close();
        }
    }

    private void A_build_that_cannot_start_says_why_and_leaves_nothing_waiting()
    {
        MainWindow window = Open();
        // Named as given or as the disk names it, which on a Mac is another path: its temporary folder lies through a link.
        string[] spelled = [Folder, PathNames.Canonical(Folder)];
        TestFolders.Delete(Folder);
        try
        {
            window.ReloadSolution();
            Assert.Empty(window.Configurations);
            Task<BuildOutcome> built = window.BuildAsync();
            // Read as the build ends, by when a window on a slow machine may have left the folder, saying so in the build's place.
            Ui.PumpUntil(() => built.IsCompleted, "the build to end");
            (string said, string told) = (window.Status ?? string.Empty, window.BottomPanel.Build.Document.Snapshot.ToString());
            Assert.False(window.IsBuilding);
            // As the program's name is followed, whatever file dotnet is started by.
            bool Tells(string words) => spelled.Any(at => words.Contains(LaunchWords.ProgramFolderGone("dotnet", at).English.Split("dotnet", 2)[1], StringComparison.Ordinal));
            Assert.True(Tells(said) ? Tells(told) : spelled.Any(at => said == WindowWords.RecentGone(RecentRow.Home(at)).English),
                $"Neither the build nor the window said that the folder is gone: the status bar says \"{said}\", the Build window \"{told}\"");
            // Landing fails if the build left background work held.
            Assert.Equal(BuildStatus.NotStarted, Ui.Landed(built, "the build's outcome, told to its caller").Status);
        }
        finally
        {
            Directory.CreateDirectory(Folder);
            window.Close();
        }
    }

    private void A_build_still_running_when_the_window_closes_ends_with_it()
    {
        // A step of the build that would run for ten minutes, as a slow tool or a hung test would: its process names itself.
        Write("src/Hello/Hello.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <Target Name="Linger" BeforeTargets="Build" Condition="'$(DesignTimeBuild)' != 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo $$ &gt; build.pid; exec sleep 600" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path build.pid -Value $PID; Start-Sleep -Seconds 600&quot;" />
              </Target>
            </Project>
            """);
        MainWindow window = Open();
        window.Perform(AppActions.Build);
        AssertEndsWithTheWindow(window, Path.Combine(Folder, "src", "Hello", "build.pid"), "the build's step");
    }
}
