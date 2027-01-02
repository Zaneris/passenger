using System.Net;
using System.Net.Sockets;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Packages;

namespace Passenger.Tests;

/// <summary>A solution never restored on this machine is restored before its projects are first built at design time (#4330), so each is
/// built and loaded once; and whatever keeps the restore from its end keeps no project from opening.</summary>
public sealed class FirstRestoreTests
{
    /// <summary>A library, and an app and its checks that use a package, whose version <paramref name="package"/> names; listed in Shop.slnx.</summary>
    private static (string Folder, string Check) Written(string package, string? config = null)
    {
        string folder = PathNames.Canonical(TestFolders.Create("first-restore-"));
        string uses = "  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n";
        TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Lib/Said.cs", "namespace Lib;\n\npublic static class Said\n{\n    public const string Words = \"said\";\n}\n");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console().With(uses));
        TestFolders.Write(folder, "App/Program.cs", "System.Console.Write(Lib.Said.Words);\n");
        TestFolders.Write(folder, "Checks/Checks.csproj", TestProjects.Library().With(uses + $"  <ItemGroup>\n    {package}\n  </ItemGroup>\n"));
        string check = TestFolders.Write(folder, "Checks/Check.cs", "namespace Checks;\n\n[NUnit.Framework.TestFixture]\npublic class Check\n{\n    public string Words => Lib.Said.Words;\n}\n");
        if (config is not null)
        {
            TestFolders.Write(folder, "nuget.config", config);
        }
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Checks/Checks.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        return (folder, check);
    }

    private static string NUnit => $"<PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />";

    private static void Ready(MainWindow window) => Ui.WaitFor(() => window.CSharpService is { IsReady: true } csharp && csharp.RestoreAwaited() is null && csharp.ReloadingWhat(null) is null,
        () => $"the solution to be loaded: {Ui.Said(window)}", TimeSpan.FromMinutes(1));

    /// <summary>Holds each project to one design-time build, saying the log's order of things where one had more.</summary>
    private static void Once(MainWindow window, int projects) => Assert.True(window.Session.DesignTimeBuilds.Builds == projects, $"{window.Session.DesignTimeBuilds.Builds} design-time builds of {projects} projects:\n"
        + string.Join('\n', Ui.IdeLog().Split('\n').Where(l => l.Contains(window.Folder!, StringComparison.Ordinal) && !l.Contains("watche", StringComparison.Ordinal)).TakeLast(30)));

    /// <summary>A window on a folder whose feed never answers, where nothing is waited to be quiet: the server waits for its turn at
    /// restoring as long as the restore before it goes on.</summary>
    private static MainWindow Unquiet(string folder)
    {
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        return window;
    }

    private static string Wrong(MainWindow window, string file) =>
        System.Text.Json.JsonSerializer.Serialize(Ui.Await(new PassengerTools(window).Diagnostics(file), "what is wrong with the file", TimeSpan.FromMinutes(1)));

    [AvaloniaFact]
    public void Each_project_of_a_solution_never_restored_is_built_at_design_time_once_as_it_opens()
    {
        (string folder, string check) = Written(NUnit);
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ready(window);
            Assert.DoesNotContain("CS0", Wrong(window, check), StringComparison.Ordinal);
            Once(window, 3);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_project_that_cannot_be_restored_says_why_and_the_others_have_their_packages()
    {
        (string folder, string check) = Written(NUnit);
        string broken = TestFolders.Write(folder, "App/App.csproj", TestProjects.Console().With(
            "  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n    <PackageReference Include=\"Passenger.NoSuchPackage\" Version=\"1.0.0\" />\n  </ItemGroup>\n"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Path == broken), () => $"why it can't be restored to be said: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ready(window);
            Assert.True(Assert.Single(window.BottomPanel.Problems.ToolsetProblems) is { Severity: ProblemSeverity.Error, Code: "NU1100" or "NU1101" });
            Assert.DoesNotContain("CS0", Wrong(window, check), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Projects_open_while_a_feed_does_not_answer()
    {
        // It takes each connection, and says nothing.
        using TcpListener silent = new(IPAddress.Loopback, 0);
        silent.Start();
        string feed = $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/v3/index.json";
        (string folder, string check) = Written("<PackageReference Include=\"Passenger.Unanswered\" Version=\"1.0.0\" />",
            $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"silent\" value=\"{feed}\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        MainWindow window = Unquiet(folder);
        try
        {
            // Never quiet: the server waits for its turn at restoring behind the restore that waits for the feed.
            Ui.PumpUntil(() => window.CSharpService?.State == Passenger.App.CSharp.AssistWords.RestoringFirst, "the status bar to say that packages are restored", TimeSpan.FromMinutes(1));
            // The file shown has its colours and its structure by its own parse, whatever the restore comes to.
            window.OpenFile(check);
            window.Perform(AppActions.ShowStructure);
            Ui.PumpUntil(() => ((string[])["Check", "Words"]).All(name => window.StructureView.Rows.Any(r => r.Name == name)), "the file's structure while the restore goes on", TimeSpan.FromSeconds(30));
            OpenDocument shown = window.EditorArea.Active!;
            int type = shown.Text.Snapshot.ToString().IndexOf("class Check", StringComparison.Ordinal) + "class ".Length;
            Ui.PumpUntil(() => shown.Highlighter!.GetSpans(shown.Text.Snapshot, type, 1).Any(s => s.Start == type && s.Kind == TokenKind.Class), "the file's colours while the restore goes on", TimeSpan.FromSeconds(30));
            Assert.True(window.Session.DesignTimeBuilds.Restores.IsTaken, "The restore had ended before the file was looked at");
            Ui.PumpUntil(() => window.Session.DesignTimeBuilds.Builds >= 3, "the projects to be built all the same", TimeSpan.FromMinutes(1));
            Assert.True(window.Session.DesignTimeBuilds.Restores.IsTaken, "The projects waited for a restore whose feed never answers");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_feed_that_wants_a_sign_in_keeps_no_other_project_from_its_packages()
    {
        using StandInFeed own = new("person", "secret");
        own.Add("Passenger.Private", "1.0.0");
        (string folder, _) = Written("<PackageReference Include=\"Passenger.Private\" Version=\"1.0.0\" />",
            $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"own\" value=\"{own.Index}\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Severity == ProblemSeverity.Error), () => $"the refusal to be said: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Ready(window);
            Assert.DoesNotContain("CS0", Wrong(window, Path.Combine(folder, "App", "Program.cs")), StringComparison.Ordinal);
            // Said once, though the restore before the load was refused too, and nothing asks for a password as a folder opens.
            Problem refused = Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Severity == ProblemSeverity.Error);
            Assert.True(refused.Path == Path.Combine(folder, "Checks", "Checks.csproj") && refused.Code == "NU1301", $"The refusal is said of {refused.Path}: {refused.Code} {refused.Message}");
            Assert.Empty(window.OwnedWindows);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_lock_file_the_projects_no_longer_fit_is_left_as_it_is_and_said()
    {
        (string folder, _) = Written(NUnit);
        string project = Path.Combine(folder, "Checks", "Checks.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("<PropertyGroup>", "<PropertyGroup>\n    <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>\n    <RestoreLockedMode>true</RestoreLockedMode>", StringComparison.Ordinal));
        const string Locked = "{\n  \"version\": 1,\n  \"dependencies\": {\n    \"net11.0\": {\n      \"NUnit\": {\n        \"type\": \"Direct\",\n        \"requested\": \"[1.0.0, )\",\n        \"resolved\": \"1.0.0\",\n        \"contentHash\": \"AAAA\"\n      }\n    }\n  }\n}\n";
        string lockFile = TestFolders.Write(folder, "Checks/packages.lock.json", Locked);
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Code == "NU1004"), () => $"what the lock file refuses to be said: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Assert.Equal(Locked, File.ReadAllText(lockFile));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Packages_of_both_kinds_are_there_before_the_projects_are_first_built()
    {
        (string folder, string feed) = PackagesConfigTests.Fed("first-both-");
        // What an SDK's project for .NET Framework gets its assemblies by.
        string assemblies = Assert.Single(Directory.EnumerateFiles(Path.Combine(TestRun.Packages, "microsoft.netframework.referenceassemblies"), "*.nupkg", SearchOption.AllDirectories));
        File.Copy(assemblies, Path.Combine(feed, Path.GetFileName(assemblies)));
        PackagesConfigTests.Pack(feed, "Some", "1.0.0", PackagesConfigTests.Library("Some", "1.0.0.0", "public class Thing { public int One => 1; }"));
        TestFolders.Write(folder, "Old/Old.csproj", OldFrameworkProjectsTests.Project("Old", "Library", ["System"], "<Compile Include=\"Uses.cs\" />", "<None Include=\"packages.config\" />",
            "<Reference Include=\"Some\"><HintPath>..\\packages\\Some.1.0.0\\lib\\net48\\Some.dll</HintPath></Reference>"));
        TestFolders.Write(folder, "Old/packages.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"Some\" version=\"1.0.0\" targetFramework=\"net48\" />\n</packages>\n");
        string old = TestFolders.Write(folder, "Old/Uses.cs", "namespace Old\n{\n    public class Uses\n    {\n        public int One => new Thing().One;\n    }\n}\n");
        TestFolders.Write(folder, "New/New.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net48</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"Some\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
        string used = TestFolders.Write(folder, "New/Uses.cs", "namespace New\n{\n    public class Uses\n    {\n        public int One => new Thing().One;\n    }\n}\n");
        TestFolders.Write(folder, "Both.slnx", "<Solution>\n  <Project Path=\"New/New.csproj\" />\n  <Project Path=\"Old/Old.csproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ready(window);
            Assert.All((string[])[old, used], file => Assert.DoesNotContain("CS0", Wrong(window, file), StringComparison.Ordinal));
            Once(window, 2);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_opening_begun_before_its_window_restores_first_too_and_one_restored_already_restores_nothing()
    {
        (string folder, string check) = Written(NUnit);
        LaunchOptions launch = LaunchOptions.Parse([folder]);
        string assets = Path.Combine(folder, "Checks", "obj", "project.assets.json");
        foreach (string when in (string[])["never restored", "restored already"])
        {
            DateTime? before = File.Exists(assets) ? File.GetLastWriteTimeUtc(assets) : null;
            MainWindow window = new() { Width = 1200, Height = 800, HeadStart = HeadStart.Begin(launch, languageServer: true) };
            window.Show();
            window.Start(launch);
            try
            {
                Ready(window);
                Assert.DoesNotContain("CS0", Wrong(window, check), StringComparison.Ordinal);
                Assert.True(window.Session.DesignTimeBuilds.Builds == 0, $"Opened {when}, projects built ahead were built again");
                Assert.True(before is null || before == File.GetLastWriteTimeUtc(assets), "A solution restored already was restored as it opened");
            }
            finally
            {
                window.Close();
            }
        }
    }

    [AvaloniaFact]
    public void Projects_restored_already_are_built_while_another_is_restored_and_each_once()
    {
        foreach (bool ahead in (bool[])[false, true])
        {
            (string folder, string check) = Written(NUnit);
            ChildResult restored = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", Path.Combine("App", "App.csproj")], folder))), "App and Lib to be restored", TimeSpan.FromMinutes(2));
            Assert.True(restored.Succeeded, restored.Output + restored.Error);
            LaunchOptions launch = LaunchOptions.Parse([folder]);
            MainWindow window = new() { Width = 1200, Height = 800, HeadStart = ahead ? HeadStart.Begin(launch, languageServer: true) : null };
            window.Show();
            if (ahead)
            {
                window.Start(launch);
            }
            else
            {
                window.OpenFolder(folder);
            }
            try
            {
                Ready(window);
                Assert.DoesNotContain("CS0", Wrong(window, check), StringComparison.Ordinal);
                Assert.DoesNotContain("CS0", Wrong(window, Path.Combine(folder, "App", "Program.cs")), StringComparison.Ordinal);
                if (!ahead)
                {
                    Once(window, 3);
                }
                // Where it all came in one load, the two that lacked nothing had waited for the third's restore.
                string log = Ui.Shared(window.CSharpService!.Session!.Server.LogPath);
                int At(string project) => log.IndexOf(Path.Combine(folder, project, project + ".csproj"), StringComparison.Ordinal) is >= 0 and var at ? at : int.MaxValue;
                Assert.True(Math.Max(At("App"), At("Lib")) < At("Checks"), $"Begun ahead: {ahead}. What was restored already waited for another project's restore:\n{log}");
            }
            finally
            {
                window.Close();
            }
        }
    }

    [Fact]
    public async Task Vulnerable_packages_are_looked_for_while_any_feed_that_may_know_them_takes_a_connection()
    {
        using TcpListener there = new(IPAddress.Loopback, 0);
        there.Start();
        using TcpListener gone = new(IPAddress.Loopback, 0);
        gone.Start();
        int silent = ((IPEndPoint)there.LocalEndpoint).Port, refusing = ((IPEndPoint)gone.LocalEndpoint).Port;
        gone.Stop();
        Assert.Equal(new FeedsReached(Away: false, Unchecked: null), await ReachedAsync(silent));
        Assert.Equal(new FeedsReached(Away: true, Unchecked: $"at{refusing}"), await ReachedAsync(refusing));
        // One of two away, as a private feed is with its VPN off: the other still tells of vulnerable packages.
        Assert.Equal(new FeedsReached(Away: true, Unchecked: null), await ReachedAsync(silent, refusing));

        async Task<FeedsReached> ReachedAsync(params int[] ports)
        {
            string root = PathNames.Canonical(TestFolders.Create("feed-reach-"));
            File.WriteAllText(Path.Combine(root, "nuget.config"), "<configuration>\n  <packageSources>\n    <clear />\n"
                + string.Concat(ports.Select(port => $"    <add key=\"at{port}\" value=\"http://127.0.0.1:{port}/v3/index.json\" allowInsecureConnections=\"true\" />\n")) + "  </packageSources>\n</configuration>\n");
            return await FeedReach.OfAsync(root, TestContext.Current.CancellationToken);
        }
    }

    [AvaloniaFact]
    public void With_no_network_the_projects_open_without_waiting_for_what_cannot_come()
    {
        // A port nobody listens at refuses at once, as every feed does with no network.
        using TcpListener taken = new(IPAddress.Loopback, 0);
        taken.Start();
        int port = ((IPEndPoint)taken.LocalEndpoint).Port;
        taken.Stop();
        (string folder, _) = Written("<PackageReference Include=\"Passenger.Unreached\" Version=\"1.0.0\" />",
            $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"away\" value=\"http://127.0.0.1:{port}/v3/index.json\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        MainWindow window = Unquiet(folder);
        try
        {
            Ui.PumpUntil(() => window.Session.DesignTimeBuilds.Builds > 0, "the first projects to be built", TimeSpan.FromMinutes(1));
            Assert.False(window.Session.DesignTimeBuilds.Restores.IsTaken, "NuGet goes on trying a feed that can't be reached, and the language server's restore waits for it only to try all over again");
            Ui.WaitFor(() => window.BottomPanel.Problems.ToolsetProblems.Any(p => p.Code == "NU1301"), () => $"the feed that can't be reached to be said: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Ready(window);
            Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Severity == ProblemSeverity.Error);
            // What NuGet was told is beside the project: with the vulnerabilities to look for too, it asks the feed six times over though every package is there.
            Assert.Equal("false", Audit(folder));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_look_for_vulnerable_packages_left_out_while_its_feed_is_away_is_said_and_made_up_for_once_it_answers()
    {
        using TcpListener taken = new(IPAddress.Loopback, 0);
        taken.Start();
        int port = ((IPEndPoint)taken.LocalEndpoint).Port;
        taken.Stop();
        (string folder, _) = Written(string.Empty,
            $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"away\" value=\"http://127.0.0.1:{port}/v3/index.json\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        string state = TestFolders.Create("first-restore-state-");
        MainWindow window = Kept();
        try
        {
            Ready(window);
            Ui.WaitFor(() => Unchecked(window) == 1, () => $"the look left out to be said: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            Assert.Equal("false", Audit(folder));
        }
        finally
        {
            window.Close();
        }
        // Opened again, nothing of it is to be restored, and the feed still away: said all the same.
        window = Kept();
        try
        {
            Ready(window);
            Ui.WaitFor(() => Unchecked(window) == 1, () => $"the look still left out to be said as the folder opens again: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
            using HttpListener answering = new();
            answering.Prefixes.Add($"http://127.0.0.1:{port}/");
            answering.Start();
            Task answers = Waiting.Apart(() => AnswerAsync(answering));
            window.Session.UncheckedPackages.LookAgain();
            Ui.WaitFor(() => Unchecked(window) == 0, () => $"the look to be made up for: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Assert.Equal("true", Audit(folder));
            answering.Stop();
            Ui.Await(answers, "the feed to end");
        }
        finally
        {
            window.Close();
        }

        MainWindow Kept()
        {
            MainWindow opened = new() { Width = 1200, Height = 800, StateFolder = state };
            opened.KeepState();
            opened.Show();
            opened.OpenFolder(folder);
            return opened;
        }

        static int Unchecked(MainWindow window) => window.BottomPanel.Problems.ToolsetProblems.Count(p => p.Code == "NU1900");
        static async Task AnswerAsync(HttpListener feed)
        {
            while (true)
            {
                HttpListenerContext asked;
                try
                {
                    asked = await feed.GetContextAsync();
                }
                catch (Exception ended) when (ended is HttpListenerException or ObjectDisposedException)
                {
                    return;
                }
                await asked.Response.OutputStream.WriteAsync(System.Text.Encoding.UTF8.GetBytes("{\"version\":\"3.0.0\",\"resources\":[]}"));
                asked.Response.Close();
            }
        }
    }

    /// <summary>Whether the last restore of Lib looked for vulnerable packages, as NuGet keeps what it was told beside the project.</summary>
    private static string? Audit(string folder) => System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "Lib", "obj", "Lib.csproj.nuget.dgspec.json")))!["projects"]!
        .AsObject().Single().Value!["restore"]!["restoreAuditProperties"]?["enableAudit"]?.GetValue<string>();

    [AvaloniaFact]
    public void A_folder_closed_while_it_restores_ends_the_restore()
    {
        using TcpListener silent = new(IPAddress.Loopback, 0);
        silent.Start();
        (string folder, _) = Written("<PackageReference Include=\"Passenger.Unanswered\" Version=\"1.0.0\" />",
            $"<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"silent\" value=\"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/v3/index.json\" allowInsecureConnections=\"true\" />\n  </packageSources>\n</configuration>\n");
        MainWindow window = Unquiet(folder);
        RestoreTurns turns = window.Session.DesignTimeBuilds.Restores;
        Ui.PumpUntil(() => turns.IsTaken, "the restore to begin", TimeSpan.FromMinutes(1));
        window.Close();
        Ui.PumpUntil(() => !turns.IsTaken, "the restore to end with its folder", TimeSpan.FromSeconds(30));
    }
}
