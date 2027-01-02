using System.IO.Compression;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Navigation;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The language server's projects. It loads them from what Passenger's project host built of them at design
/// time, as its own build host would have built them, so it answers across a project reference; a folder opened again
/// has them loaded from those builds as kept, none built again while nothing they read changed. A file of a
/// multi-targeted project is answered for in the target framework chosen in the status bar's context widget.</summary>
public sealed partial class LanguageServerProjectsTests : IClassFixture<RestoredFolders>, IDisposable
{
    private readonly RestoredFolders folders;

    private string? created;
    private readonly string settings = TestFolders.Create("settings-");

    public LanguageServerProjectsTests(RestoredFolders folders) => this.folders = folders;

    private LanguageServerProjectsTests(RestoredFolders folders, string? preRestored)
    {
        this.folders = folders;
        created = preRestored;
    }

    private string Folder => created ??= MakeFolder();

    private string MakeFolder()
    {
        string made = string.Empty;
        TestFolders.Prepare(() => made = folders.Take("builds-", WriteShapes), settings);
        return PathNames.Canonical(made);
    }

    private static string WriteShapes(string root)
    {
        Write(root, "Shapes.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        const string LinkedSource = "    <Compile Include=\"../Linked.cs\" Link=\"Linked.cs\" />\n";
        Write(root, "Lib/Lib.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFrameworks>{TestProjects.Framework};net11.0</TargetFrameworks>\n  </PropertyGroup>\n  <ItemGroup>\n{LinkedSource}  </ItemGroup>\n</Project>\n");
        Write(root, "Lib/Greeter.cs", """
            namespace Lib;

            public static class Greeter
            {
                public static string Hello() => "Hello";
            #if NET11_0_OR_GREATER
                public static int Newer() => Missing;
            #endif
            }

            """);
        Write(root, "App/App.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n{LinkedSource}    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n</Project>\n");
        Write(root, "App/Program.cs", "System.Console.WriteLine(Lib.Greeter.Hello() + Lib.Greeter.Absent());\n");
        Write(root, "Lib/CatalogBase.cs", "namespace Lib; public class CatalogBase { }\n");
        Write(root, "App/Reporter.cs", "namespace App;\n\ninternal sealed class Reporter : Lib.CatalogBase\n{\n"
            + "    internal System.Uri Format(bool full) => full ? new(\"https://example.test/full\") : new(\"https://example.test/short\");\n}\n");
        Write(root, "Linked.cs", "\n/* Shared source\n   included in both compilations. */\n/// <summary>Linked into both projects.</summary>\n"
            + "internal static class Linked\n{\n    internal static readonly System.Uri Marker = new(\"https://example.test/shared\");\n}\n"
            + "#if NEVER\n// Inactive comments still count.\n/* Inactive block\n   comment. */\n"
            + "string text = @\"literal\n// part of the string\";\n#endif\n");
        // Restored at its real path: MSBuild resolves a reference from there, which would restore Lib twice at once.
        return PathNames.Canonical(Path.Combine(root, "Shapes.slnx"));
    }

    /// <summary>Restores the given project or solution paths in parallel, four at a time.</summary>
    private static void RestoreParallel(params string[] targets)
    {
        if (targets.Length == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim limit = new(4, 4);
            await Task.WhenAll(targets.Select(async target =>
            {
                await limit.WaitAsync(cancel);
                try
                {
                    await Restore.RunAsync(target);
                }
                finally
                {
                    limit.Release();
                }
            }));
        }, cancel), "restoring the language server test projects", Restore.Limit * Math.Max(1, (targets.Length + 3) / 4) + TestFolders.Spare);
    }

    public void Dispose()
    {
        if (created is not null)
        {
            TestFolders.Delete(created);
        }
        TestFolders.Delete(settings);
    }

    private void StepApart(string name, Action<LanguageServerProjectsTests> step) =>
        Flow.StepApart(name, () => new LanguageServerProjectsTests(folders), step);

    /// <summary>Projects reach the language server as what they read arrives: another window building behind the shown
    /// file's project, packages landing during a first build, and an .editorconfig made or deleted above them.</summary>
    [AvaloniaFact]
    public void Projects_reach_the_server_as_their_packages_and_editorconfigs_arrive()
    {
        folders.Expect(2);
        string anotherFolder = PathNames.Canonical(folders.Take("builds-", WriteShapes));
        string lateRoot = PathNames.Canonical(TestFolders.Create("late-assets-"));
        try
        {
            string otherProject = Write(anotherFolder, "Other/Other.csproj", TestProjects.Library());
            string lateProject = WriteLateAssets(lateRoot);
            RestoreParallel(otherProject, lateProject);

            Flow.StepApart(
                "another window builds after the project of the file shown and before the rest",
                () => new LanguageServerProjectsTests(folders, anotherFolder),
                t => t.Another_window_builds_after_the_project_of_the_file_shown_and_before_the_rest(otherProject));
            StepApart("a project whose packages arrive during its first build is built again as the server hears of them",
                t => t.A_project_whose_packages_arrive_during_its_first_build_is_built_again_as_the_server_hears_of_them(lateRoot));
            StepApart("an .editorconfig made or deleted above the projects reaches the language server's formatting, with the folder closed or open",
                t => t.An_editorconfig_made_or_deleted_above_the_projects_reaches_the_language_servers_formatting_with_the_folder_closed_or_open());
        }
        finally
        {
            TestFolders.Delete(anotherFolder);
            TestFolders.Delete(lateRoot);
        }
    }

    /// <summary>Find Usages and rename across projects yet to load, builds carried across folders with matching Razor
    /// targets, and links under obj rooted on no drive.</summary>
    [AvaloniaFact]
    public void Projects_load_across_references_carried_razor_targets_and_unrooted_links()
    {
        folders.Expect(2);
        string carriedRoot = PathNames.Canonical(TestFolders.Create("carried-"));
        try
        {
            RestoreParallel(WriteCarriedSite(carriedRoot));

            StepApart("Find Usages answers at once without a file another project has yet to load, and a rename waits for it",
                t => t.Find_usages_answers_at_once_without_a_file_another_project_has_yet_to_load_and_a_rename_waits_for_it());
            StepApart("a build kept by a Passenger in one folder stands for one in another carrying the same Razor targets, and not once they differ",
                t => t.A_build_kept_by_a_passenger_in_one_folder_stands_for_one_in_another_carrying_the_same_razor_targets_and_not_once_they_differ(carriedRoot));
            StepApart("a link under a project's obj to a target rooted on no drive holds no load, built afresh or from the builds kept",
                t => t.A_link_under_a_projects_obj_to_a_target_rooted_on_no_drive_holds_no_load_built_afresh_or_from_the_builds_kept());
        }
        finally
        {
            TestFolders.Delete(carriedRoot);
        }
    }

    /// <summary>A folder deleted under its design-time build leaves another window's project built and loaded, whether
    /// its window closes or stays open; skipped on Windows where open folders cannot be deleted.</summary>
    [AvaloniaFact]
    public void A_folder_deleted_under_its_design_time_build_holds_no_other_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows will not delete a folder a process works in");
        (string Gone, string Kept) heldFirst = (PathNames.Canonical(TestFolders.Create("gone-")), PathNames.Canonical(TestFolders.Create("kept-")));
        (string Gone, string Kept) heldSecond = (PathNames.Canonical(TestFolders.Create("gone-")), PathNames.Canonical(TestFolders.Create("kept-")));
        try
        {
            (string gone1, string kept1) = WriteHeldPair(heldFirst.Gone, heldFirst.Kept);
            (string gone2, string kept2) = WriteHeldPair(heldSecond.Gone, heldSecond.Kept);
            RestoreParallel(gone1, kept1, gone2, kept2);

            StepApart("a folder deleted under its design-time build leaves another window's project to be built and loaded",
                t => t.A_folder_deleted_under_its_design_time_build_leaves_another_windows_project_to_be_built_and_loaded(heldFirst));
            StepApart("a folder deleted under its design-time build never holds another window's project while its window stays open",
                t => t.A_folder_deleted_under_its_design_time_build_never_holds_another_windows_project_while_its_window_stays_open(heldSecond));
        }
        finally
        {
            TestFolders.Delete(heldFirst.Gone);
            TestFolders.Delete(heldFirst.Kept);
            TestFolders.Delete(heldSecond.Gone);
            TestFolders.Delete(heldSecond.Kept);
        }
    }

    /// <summary>A multi-targeted project's files parsed with the symbols of the framework chosen for them, solution-
    /// wide analysis listing its closed files in that framework and following a new choice, and letting go of a
    /// framework's problems once the project no longer targets it.</summary>
    [AvaloniaFact]
    public void A_multi_targeted_projects_files_are_parsed_and_analysed_in_the_framework_chosen_letting_go_of_one_no_longer_targeted()
    {
        folders.Expect(1);
        MainWindow window = Keeping();
        try
        {
            Flow.Step("a multi-targeted file's own parse takes the symbols of the target framework chosen for it", () => A_multi_targeted_files_own_parse_takes_the_symbols_of_the_target_framework_chosen_for_it(window));
            // Code Metrics unloaded Lib and switched it to net11.0; reload Lib and restore the initial framework before signposts.
            window.SetUnloaded(Path.Combine(Folder, "Lib", "Lib.csproj"), false);
            string greeterPath = Path.Combine(Folder, "Lib", "Greeter.cs");
            window.OpenFile(greeterPath);
            OpenDocument greeter = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.IsReady == true && greeter.ProjectContexts.Count == 2,
                "Lib reloaded in both target frameworks after Code Metrics", TimeSpan.FromMinutes(2));
            Choose(window, $"Lib ({TestProjects.Framework})");
            Ui.WaitFor(() => window.TargetFrameworkShown == TestProjects.Framework && greeter.ProjectContext == $"Lib ({TestProjects.Framework})",
                $"Lib back in {TestProjects.Framework} before signposts");

            Flow.Step("a multi-targeted file's signposts count what a project referencing its other framework does: a type's use, an interface's implementation and a call through it", () => A_multi_targeted_files_signposts_count_what_a_project_referencing_its_other_framework_does(window));
            Flow.Step("solution-wide analysis lists a multi-targeted project's closed files in the framework chosen and follows a new choice", () => Solution_wide_analysis_lists_a_multi_targeted_projects_closed_files_in_the_framework_chosen_and_follows_a_new_choice(window));
            window.EditorArea.CloseAll();
            Ui.Settle();
            Flow.Step("solution-wide analysis lets go of a framework's problems once its project no longer targets it", () => Solution_wide_analysis_lets_go_of_a_frameworks_problems_once_its_project_no_longer_targets_it(window));
        }
        finally
        {
            window.Close();
        }
    }

    private static string WriteLateAssets(string root)
    {
        string feed = Directory.CreateDirectory(Path.Combine(root, "feed")).FullName;
        string package = Path.Combine(feed, "Passenger.RestoreTest.1.0.0.nupkg");
        File.WriteAllBytes(package, StandInFeed.Package("Passenger.RestoreTest", "1.0.0"));
        using (ZipArchive zip = ZipFile.Open(package, ZipArchiveMode.Update))
        {
            zip.CreateEntryFromFile(typeof(PathNames).Assembly.Location, "lib/net11.0/Passenger.Core.dll");
        }
        Write(root, "nuget.config", """
            <configuration>
              <packageSources><clear /><add key="local" value="feed" /></packageSources>
              <config><add key="globalPackagesFolder" value="packages" /></config>
            </configuration>
            """);
        Write(root, "App.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <RestorePackagesPath>$(MSBuildProjectDirectory)/packages</RestorePackagesPath>
              </PropertyGroup>
              <ItemGroup><PackageReference Include="Passenger.RestoreTest" Version="1.0.0" /></ItemGroup>
            </Project>
            """);
        Write(root, "Page.cs", "using Passenger.Core;\nclass Page { string Path() => PathNames.Canonical(Missing); }\n");
        return Path.Combine(root, "App.csproj");
    }

    private static string WriteCarriedSite(string root)
    {
        Write(root, "Site/Site.csproj", TestProjects.Web());
        Write(root, "Site/Page.cs", "class Page\n{\n    int Count() => Missing;\n}\n");
        return Path.Combine(root, "Site", "Site.csproj");
    }

    private static (string SlowProject, string QuickProject) WriteSlowAndQuick(string slow, string quick)
    {
        Write(slow, "Slow/Slow.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        Write(slow, "Slow/Slow.cs", "class Slow\n{\n}\n");
        Write(slow, "Directory.Build.targets", """
            <Project>
              <Target Name="Wait" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo begun &gt; built.started; sleep 180" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path built.started -Value begun; Start-Sleep -Seconds 180&quot;" />
              </Target>
            </Project>
            """);
        Write(quick, "Quick/Quick.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        Write(quick, "Quick/Quick.cs", "class Quick\n{\n}\n");
        return (Path.Combine(slow, "Slow", "Slow.csproj"), Path.Combine(quick, "Quick", "Quick.csproj"));
    }

    private static (string GoneProject, string KeptProject) WriteHeldPair(string gone, string kept)
    {
        const string project = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";
        Write(gone, "Gone/Gone.csproj", project);
        Write(gone, "Gone/Gone.cs", "class Gone\n{\n}\n");
        Write(gone, "Directory.Build.targets", """
            <Project>
              <Target Name="Hold" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true'">
                <Exec Command="echo held &gt; held; while [ -f held ]; do sleep 0.1; done" />
              </Target>
            </Project>
            """);
        Write(kept, "Kept/Kept.csproj", project);
        Write(kept, "Kept/Kept.cs", "class Kept\n{\n}\n");
        return (Path.Combine(gone, "Gone", "Gone.csproj"), Path.Combine(kept, "Kept", "Kept.csproj"));
    }

    /// <summary>A restore landing during a project's first design-time build, its assets dated before the build began (copied
    /// in with their times kept): the language server, given that build, hears of them and is given one made after them,
    /// which the folder opened again loads as kept.</summary>
    private void A_project_whose_packages_arrive_during_its_first_build_is_built_again_as_the_server_hears_of_them(string? preRestored = null)
    {
        using IDisposable leftToServer = Passenger.App.Workspace.FirstRestore.LeftToServer();
        string root = preRestored ?? PathNames.Canonical(TestFolders.Create("late-assets-"));
        try
        {
            if (preRestored is null)
            {
                Restore.Run(WriteLateAssets(root));
            }
            string assets = Path.Combine(root, "obj", "project.assets.json");
            string prebuilt = Path.Combine(root, "assets.prebuilt.json");
            File.Move(assets, prebuilt);
            // The build's Copy keeps this time, so no file's time can say the assets came after the build read the project.
            File.SetLastWriteTimeUtc(prebuilt, DateTime.UtcNow - TimeSpan.FromMinutes(1));
            // The build goes on a while after its assets arrive, so the language server asks for it while it runs and is given it.
            int held = (int)Math.Ceiling(TimeSpan.FromSeconds(3).Scaled().TotalSeconds);
            Write(root, "Directory.Build.targets", $"""
                <Project>
                  <Target Name="AssetsArriveLate" BeforeTargets="CoreCompile"
                          Condition="'$(DesignTimeBuild)' == 'true' and !Exists('$(ProjectAssetsFile)')">
                    <Copy SourceFiles="$(MSBuildProjectDirectory)/assets.prebuilt.json" DestinationFiles="$(ProjectAssetsFile)" />
                    <Exec Condition="'$(OS)' != 'Windows_NT'" Command="sleep {held}" />
                    <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command Start-Sleep -Seconds {held}" />
                  </Target>
                </Project>
                """);

            string page = Path.Combine(root, "Page.cs");
            MainWindow first = Keeping(root);
            first.OpenFile(page);
            Ui.WaitFor(() => Resolved(first, page),
                () => $"the first window's language server to resolve the package whose assets arrived during its design-time build, told of them and given a build made after them, which the one made without them must not stand for: Page.cs has {string.Join(", ", Codes(first, page))}, after {first.Session.DesignTimeBuilds.Builds} design-time build(s)",
                TimeSpan.FromMinutes(2));
            Assert.True(File.Exists(assets), "The assets file did not arrive during the first design-time build");
            Assert.True(first.Session.DesignTimeBuilds.Builds == 2,
                $"The first window built the project {first.Session.DesignTimeBuilds.Builds} time(s) at design time, not once as its package's assets arrived and once more after them");
            first.Close();

            MainWindow second = Keeping(root);
            second.OpenFile(page);
            WaitForCode(second, page, "CS0103", "the error on Missing as the folder opened again loads the project");
            Assert.True(second.Session.DesignTimeBuilds.Builds == 0,
                $"Opened again with nothing changed, the project was built {second.Session.DesignTimeBuilds.Builds} time(s) rather than loaded from the build made after its assets arrived");
            Assert.True(Resolved(second, page), $"Opened again, the project was loaded from a build without its package: Page.cs has {string.Join(", ", Codes(second, page))}");
            second.Close();
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    /// <summary>A Web project, whose builds read the Razor design-time targets Passenger carries: its builds kept by a
    /// Passenger carrying them in one folder stand for one carrying the same file in another, the first gone, and are
    /// built again once the file differs.</summary>
    private void A_build_kept_by_a_passenger_in_one_folder_stands_for_one_in_another_carrying_the_same_razor_targets_and_not_once_they_differ(string? preRestored = null)
    {
        string root = preRestored ?? PathNames.Canonical(TestFolders.Create("carried-"));
        string copies = PathNames.Canonical(TestFolders.Create("passengers-"));
        try
        {
            if (preRestored is null)
            {
                Restore.Run(WriteCarriedSite(root));
            }
            string page = Path.Combine(root, "Site", "Page.cs");

            string installed = Carrying(Path.Combine(copies, "installed"));
            int first = Opened("first");
            Assert.True(first == 1, $"Opened first, the Web project was built {first} time(s) at design time, not once");
            Directory.Delete(installed, recursive: true);

            string source = Carrying(Path.Combine(copies, "source"));
            int same = Opened("by a Passenger in another Folder, carrying the same targets");
            Assert.True(same == 0,
                $"Opened by a Passenger in another folder carrying the same Razor design-time targets, the Web project was built {same} time(s) rather than loaded from the builds kept by the first");
            File.AppendAllText(Path.Combine(source, "Targets", "Microsoft.NET.Sdk.Razor.DesignTime.targets"), "<!-- Another version's. -->\n");
            int other = Opened("by a Passenger carrying other targets");
            Assert.True(other == 1,
                $"Opened by a Passenger whose Razor design-time targets differ from those the kept builds read, the Web project was built {other} time(s), not once again");

            int Opened(string how)
            {
                MainWindow window = Keeping(root);
                window.OpenFile(page);
                WaitForCode(window, page, "CS0103", $"the error on Missing as the folder opened {how} loads the Web project");
                int builds = window.Session.DesignTimeBuilds.Builds;
                window.Close();
                return builds;
            }
        }
        finally
        {
            ProjectBuilds.CarriedStandIn = null;
            TestFolders.Delete(copies);
            TestFolders.Delete(root);
        }
    }

    /// <summary>A copy of the Razor design-time targets this Passenger carries, each file written now, so no time it keeps
    /// says it is the same: the folder of another copy of Passenger's, which the builds take from now on.</summary>
    private static string Carrying(string folder)
    {
        string targets = Path.Combine(Passenger.Lsp.RoslynServerFolder.Carried, "Targets");
        foreach (string file in Directory.EnumerateFiles(targets, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(folder, "Targets", Path.GetRelativePath(targets, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.WriteAllBytes(copy, File.ReadAllBytes(file));
        }
        ProjectBuilds.CarriedStandIn = folder;
        return folder;
    }

    [Gate]
    [AvaloniaFact]
    public void A_folder_opened_with_builds_kept_before_restore_inputs_were_stamped_is_built_again_once()
    {
        string program = Path.Combine(Folder, "App", "Program.cs");
        MainWindow first = Keeping();
        first.OpenFile(program);
        WaitForAbsent(first, program);
        first.Close();

        string cache = Assert.Single(Directory.GetFiles(settings, "projectBuilds.json", SearchOption.AllDirectories));
        JsonObject document = JsonNode.Parse(File.ReadAllText(cache))!.AsObject();
        document["version"] = 3;
        File.WriteAllText(cache, document.ToJsonString());

        MainWindow second = Keeping();
        second.OpenFile(program);
        WaitForAbsent(second, program);
        Assert.Equal(2, second.Session.DesignTimeBuilds.Builds);
        second.Close();

        MainWindow third = Keeping();
        third.OpenFile(program);
        WaitForAbsent(third, program);
        Assert.Equal(0, third.Session.DesignTimeBuilds.Builds);
        third.Close();
    }

    [Gate]
    [AvaloniaFact]
    public void A_folder_opened_again_has_the_language_server_load_its_projects_from_the_design_time_builds_kept()
    {
        string program = Path.Combine(Folder, "App", "Program.cs");
        MainWindow first = Keeping();
        first.OpenFile(program);
        // Greeter is Lib's: the server took App's reference to it from the host's build.
        WaitForAbsent(first, program);
        Assert.True(first.CSharpService!.Session!.Fed, "The language server built the projects itself rather than load the project host's builds");
        Assert.Equal(2, first.Session.DesignTimeBuilds.Builds);
        first.Close();

        (ProjectModelCache? evaluated, ProjectBuildCache? built) = ProjectState.CachesOf(settings, Folder);
        Assert.Equal(2, evaluated?.Projects.Count);
        Assert.Equal(2, built?.Projects.Count);

        MainWindow second = Keeping();
        second.OpenFile(program);
        WaitForAbsent(second, program);
        Assert.True(second.CSharpService!.Session!.Fed, "Opened again, the language server built the projects itself rather than load the builds kept");
        Assert.True(second.Session.DesignTimeBuilds.Builds == 0,
            $"Opened again with nothing changed, the folder had {second.Session.DesignTimeBuilds.Builds} project(s) built again rather than loaded from the builds kept");
        second.Close();
    }

    /// <summary>A link under Lib's obj whose target is rooted on no drive, as an extracted Linux root holds var/run to /run
    /// (on Windows, \run): every project loads with it there, the folder opened with no builds kept and opened again from
    /// those kept.</summary>
    private void A_link_under_a_projects_obj_to_a_target_rooted_on_no_drive_holds_no_load_built_afresh_or_from_the_builds_kept()
    {
        string run = Path.Combine(Folder, "Lib", "obj", "rootfs", "var", "run");
        Directory.CreateDirectory(Path.GetDirectoryName(run)!);
        try
        {
            File.CreateSymbolicLink(run, Path.DirectorySeparatorChar + "run");
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
        string program = Path.Combine(Folder, "App", "Program.cs");
        MainWindow first = Keeping();
        first.OpenFile(program);
        WaitForLoaded(first, program, "built afresh");
        Assert.True(first.Session.DesignTimeBuilds.Builds == 2, $"Opened with no builds kept, the folder had {first.Session.DesignTimeBuilds.Builds} project(s) built, not both");
        first.Close();

        MainWindow second = Keeping();
        second.OpenFile(program);
        WaitForLoaded(second, program, "from the builds kept");
        Assert.True(second.Session.DesignTimeBuilds.Builds == 0 && second.CSharpService!.Session!.Fed,
            $"Opened again, the folder had {second.Session.DesignTimeBuilds.Builds} project(s) built again, where the language server was to load both from the builds kept");
        second.Close();

        static void WaitForLoaded(MainWindow window, string program, string how)
        {
            WaitForAbsent(window, program);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true,
                () => $"the language server to have loaded every project {how}, Lib's obj holding a link to {Path.DirectorySeparatorChar}run: {window.CSharpService?.State}", TimeSpan.FromMinutes(2));
        }
    }

    [Gate]
    [AvaloniaFact]
    public void A_directory_build_file_made_above_the_projects_reaches_the_language_server_made_while_the_folder_was_closed_or_open()
    {
        // Each error but the first compiled only under a constant a Directory.Build file above the projects defines.
        string counts = Path.Combine(Folder, "App", "Counts.cs");
        File.WriteAllText(counts, "static class Counts\n{\n    static int None() => Lacking;\n#if SHAPES\n    static int Many() => \"many\";\n#endif\n#if MORE\n    static int More() => 1.5;\n#endif\n}\n");
        MainWindow first = Keeping();
        first.OpenFile(counts);
        WaitForCode(first, counts, "CS0103", "the server's error on Lacking, which it gives with nothing defined");
        Assert.DoesNotContain("CS0029", Codes(first, counts));
        first.Close();

        Write(Folder, "Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <DefineConstants>$(DefineConstants);SHAPES</DefineConstants>\n  </PropertyGroup>\n</Project>\n");
        MainWindow second = Keeping();
        second.OpenFile(counts);
        WaitForCode(second, counts, "CS0029", "the error only SHAPES compiles, the Directory.Build.props made while the folder was closed reaching the server's builds rather than the builds kept");

        Write(Folder, "Directory.Build.targets", "<Project>\n  <PropertyGroup>\n    <DefineConstants>$(DefineConstants);MORE</DefineConstants>\n  </PropertyGroup>\n</Project>\n");
        WaitForCode(second, counts, "CS0266", "the error only MORE compiles, the Directory.Build.targets made while the folder is open reaching the server");
        second.Close();
    }

    /// <summary>An .editorconfig beside the solution, above its projects' folders, reaches the language server made while
    /// the folder was closed or while it is open, and its going too: Reformat Code lays braces out as the one there says
    /// (#1459), and the unused local is the error it makes it.</summary>
    private void An_editorconfig_made_or_deleted_above_the_projects_reaches_the_language_servers_formatting_with_the_folder_closed_or_open()
    {
        const string sameLine = "static class Braces {\n    static int Count(int x) {\n        int unused = 1;\n        if (x > 0) {\n            return x;\n        }\n        return 0;\n    }\n}\n";
        const string ownLine = "static class Braces\n{\n    static int Count(int x)\n    {\n        int unused = 1;\n        if (x > 0)\n        {\n            return x;\n        }\n        return 0;\n    }\n}\n";
        const string config = "root = true\n\n[*.cs]\nindent_style = space\nindent_size = 4\ncsharp_new_line_before_open_brace = none\ndotnet_diagnostic.CS0219.severity = error\n";
        string braces = Write(Folder, "App/Braces.cs", sameLine);
        MainWindow first = Keeping();
        first.OpenFile(braces);
        WaitForUnused(first, braces, Passenger.Lsp.DiagnosticSeverity.Warning, "the server's warning on the unused local, which no .editorconfig makes an error yet");
        first.Close();

        string made = Write(Folder, ".editorconfig", config);
        MainWindow second = Keeping();
        second.OpenFile(braces);
        WaitForUnused(second, braces, Passenger.Lsp.DiagnosticSeverity.Error,
            "the error the .editorconfig made beside the solution while the folder was closed makes of the unused local, reaching the server's builds rather than the builds kept");
        Reformat(second, sameLine, "Already formatted", "with the .editorconfig made while the folder was closed");

        File.Delete(made);
        WaitForUnused(second, braces, Passenger.Lsp.DiagnosticSeverity.Warning, "the unused local a warning again, the .editorconfig deleted while the folder is open");
        Reformat(second, ownLine, "Reformatted", "with the .editorconfig deleted while the folder is open");

        Write(Folder, ".editorconfig", config);
        WaitForUnused(second, braces, Passenger.Lsp.DiagnosticSeverity.Error, "the unused local an error again, the .editorconfig made while the folder is open reaching the server");
        Reformat(second, sameLine, "Reformatted", "with the .editorconfig made while the folder is open");
        second.Close();

        static void WaitForUnused(MainWindow window, string path, Passenger.Lsp.DiagnosticSeverity severity, string what) =>
            Ui.WaitFor(() => window.EditorArea.Documents.FirstOrDefault(d => d.Path == path) is { } open
                && window.CSharpService?.For(open)?.Diagnostics.FirstOrDefault(d => d.Code?.ToString() == "CS0219") is { } unused && unused.Severity == severity,
                what, TimeSpan.FromMinutes(2));

        static void Reformat(MainWindow window, string expected, string status, string what)
        {
            Ui.Run(window, AppActions.Reformat);
            string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
            Assert.True(window.Status == status && text == expected, $"Reformat Code {what} ({window.Status}) laid the braces out otherwise:\n{text}");
        }
    }

    /// <summary>A caller of Lib's method comes into App, which references Lib, while App's design-time build is held, so the
    /// language server cannot take it in: Find Usages on the method answers at once, the Find window and the status bar
    /// saying it went without the caller, where it waited for App and refused; a rename of the method waits for App, which
    /// loads once its build is let go, and renames the caller there too.</summary>
    private void Find_usages_answers_at_once_without_a_file_another_project_has_yet_to_load_and_a_rename_waits_for_it()
    {
        // App's design-time builds, which the language server loads it from, held while App/hold is there until App/released is.
        Write(Folder, "App/Directory.Build.targets", """
            <Project>
              <Target Name="HeldLoad" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT' and Exists('$(MSBuildProjectDirectory)/hold')" Command="for i in `seq 3000`; do test -f released &amp;&amp; break; sleep 0.1; done" />
                <Exec Condition="'$(OS)' == 'Windows_NT' and Exists('$(MSBuildProjectDirectory)/hold')" Command="powershell -NoProfile -Command &quot;for (%24i = 0; %24i -lt 3000 -and -not (Test-Path released); %24i++) { Start-Sleep -Milliseconds 100 }&quot;" />
              </Target>
            </Project>
            """);
        MainWindow window = Keeping();
        window.OpenFile(Path.Combine(Folder, "Lib", "Greeter.cs"));
        OpenDocument greeter = window.EditorArea.Active!;
        Ui.WaitFor(() => window.CSharpService?.IsReady == true && window.CSharpService.For(greeter)?.Lsp is not null, "the language server to load the projects", TimeSpan.FromMinutes(2));
        HashSet<string> heard = new(StringComparer.Ordinal);
        EventHandler<FolderChanges> hear = (_, changes) => heard.UnionWith(changes.Paths.Select(Path.GetFileName).OfType<string>());
        window.FolderWatcher!.Changed += hear;
        Write(Folder, "App/hold", string.Empty);
        string caller = Write(Folder, "App/Caller.cs", "static class Caller\n{\n    static string Call() => Lib.Greeter.Hello();\n}\n");
        Ui.PumpUntil(() => heard.Contains("Caller.cs"), "the folder's watcher to hear of App's new caller");
        window.FolderWatcher.Changed -= hear;

        // Pumped, not settled from here until App's build is let go: what the server is asked of App waits for it.
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "string Hel");
        Ui.Run(window, AppActions.FindUsages, settle: false);
        Ui.PumpUntil(() => window.Find.Rows.Any(r => r.Usage is not null) || window.Status?.StartsWith("Find Usages:", StringComparison.Ordinal) == true,
            "Find Usages to answer", TimeSpan.FromSeconds(30));
        string[] usages = [.. window.Find.Rows.Where(r => r.Usage is not null).Select(r => $"{Path.GetFileName(r.Usage!.Path)}: {r.Label}")];
        Assert.True(usages.Length > 0, $"Find Usages on Lib's method, while App's build was held with a new file in it, did not answer: {window.Status}");
        Assert.DoesNotContain(usages, u => u.StartsWith("Caller.cs", StringComparison.Ordinal));
        Assert.True(window.Find.Without?.Shown.Contains("Caller.cs", StringComparison.Ordinal) == true,
            $"The Find window did not say its usages went without App's new caller, so the method reads as used less than it is: {window.Find.Without} [{string.Join("; ", usages)}]");
        Assert.Contains("without Caller.cs", window.Status, StringComparison.Ordinal);

        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename, settle: false);
        Ui.PumpUntil(() => window.FocusManager?.GetFocusedElement() is TextBox, "the rename box to take the keys");
        window.KeyTextInput("Greet");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        Ui.PumpUntil(() => window.Status?.Contains("to load Caller.cs into its project", StringComparison.Ordinal) == true,
            "the rename to say it waits for App to load its new caller", TimeSpan.FromSeconds(30));
        Assert.Contains("Greeter.Hello()", File.ReadAllText(caller), StringComparison.Ordinal);
        Write(Folder, "App/released", string.Empty);
        Ui.WaitFor(() => File.ReadAllText(caller).Contains("Greeter.Greet()", StringComparison.Ordinal), () => $"the rename, once App's build was let go, to reach App's new caller ({window.Status})",
            TimeSpan.FromMinutes(1));
        Assert.Contains("public static string Greet()", greeter.Text.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A file open as the language server starts again, or as the solution gains a project, reaches the new server
    /// only once it has said that file's project loaded, never one of its Miscellaneous Files meanwhile, though a program
    /// found beside the solution as it started is loaded beside the projects shown first; a file no project of the folder
    /// holds reaches it at once.</summary>
    [Gate]
    [AvaloniaFact]
    public void Files_open_as_the_server_starts_again_or_the_solution_gains_a_project_reach_it_once_their_projects_have_loaded()
    {
        string program = Path.Combine(Folder, "App", "Program.cs");
        string greeter = Path.Combine(Folder, "Lib", "Greeter.cs");
        string extra = Path.Combine(Folder, "Extra", "Extra.cs");
        Write(Folder, "Extra/Extra.cs", "namespace Extra;\n\npublic static class Sum\n{\n}\n");
        Write(Folder, "Extra/Extra.csproj", TestProjects.Library());
        Restore.Run(Path.Combine(Folder, "Extra", "Extra.csproj"));
        MainWindow window = Keeping();
        window.ApplySettings(window.Settings with { TraceProtocols = true });
        try
        {
            window.OpenFile(program);
            window.OpenFile(extra);
            // Shown, Lib's file has Lib loaded first, App after it.
            window.OpenFile(greeter);
            int first = AllServed(window, 0, program, extra, greeter);

            // Ended: the server started again finds a program written beside the solution as it starts.
            Passenger.App.CSharp.CSharpService csharp = window.CSharpService!;
            HeldFeed held = new(csharp.Feed!);
            csharp.Feed = held;
            OwnProcess.Of(first).Kill(alone: true);
            ProgramFoundAsItStarts(window, held, "tool.cs");
            int again = AllServed(window, first, program, extra, greeter);
            string[] trace = Trace(again);
            List<string> early = Early(trace, (program, "App.csproj"), (greeter, "Lib.csproj"));
            Assert.True(early.Count == 0,
                $"The language server started again was given files before it loaded their projects, which it made Miscellaneous Files meanwhile: {string.Join("; ", early)}\n{Shown(trace)}");
            int extraOpened = Array.FindIndex(trace, line => Opens(line, extra));
            int firstLoad = Array.FindIndex(trace, line => Reports(line, ".csproj"));
            Assert.True(extraOpened >= 0 && extraOpened < firstLoad,
                $"Extra.cs, which no project of the solution held, was not given the server started again at once, before it loaded a project: {Shown(trace)}");

            // The solution gains Extra, and the server started for it finds another program written as it starts.
            HeldFeed? next = null;
            EventHandler hold = (_, _) =>
            {
                if (next is null && window.Session.CSharp is { Feed: { } feed } made)
                {
                    made.Feed = next = new HeldFeed(feed);
                }
            };
            window.Session.CSharpChanged += hold;
            try
            {
                // Replaced whole, so no read finds it half written.
                string written = Write(Folder, "Shapes.slnx.new", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Extra/Extra.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
                File.Move(written, Path.Combine(Folder, "Shapes.slnx"), overwrite: true);
                Ui.PumpUntil(() => next is { Asked: true }, "a language server started for the solution with Extra to ask for its projects", TimeSpan.FromMinutes(1));
                ProgramFoundAsItStarts(window, next!, "more.cs");
            }
            finally
            {
                window.Session.CSharpChanged -= hold;
                next?.Release();
            }
            int gained = AllServed(window, again, program, extra, greeter);
            string[] grown = Trace(gained);
            early = Early(grown, (program, "App.csproj"), (extra, "Extra.csproj"), (greeter, "Lib.csproj"));
            Assert.True(early.Count == 0,
                $"The language server started for the solution with Extra was given files before it loaded their projects, which it made Miscellaneous Files meanwhile: {string.Join("; ", early)}\n{Shown(grown)}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { TraceProtocols = false });
            window.Close();
        }
    }

    /// <summary>Writes a program beside the solution while a starting server's projects are held from it, and lets them go
    /// once the folder has found the program.</summary>
    private void ProgramFoundAsItStarts(MainWindow window, HeldFeed held, string name)
    {
        Ui.PumpUntil(() => held.Asked, "the language server starting to ask for the projects to load", TimeSpan.FromMinutes(1));
        // Not published ahead of time, so its restore wants no runtime or compiler pack the package cache lacks.
        string written = Write(Folder, name, "#!/usr/bin/env dotnet\n#:property PublishAot=false\nSystem.Console.WriteLine(\"tool\");\n");
        Ui.PumpUntil(() => window.Session.Workspace?.Programs.Any(p => PathNames.Same(p.Path, written)) == true,
            $"{name}, written beside the solution, to be found as the language server starts", TimeSpan.FromMinutes(1));
        held.Release();
    }

    /// <summary>Waits for a language server other than <paramref name="before"/> to have loaded every project and been given
    /// each file; its process.</summary>
    private static int AllServed(MainWindow window, int before, params string[] files)
    {
        Ui.WaitFor(() => window.CSharpService is { Session: { IsLoaded: true } session } csharp && session.Server.ProcessId != before
            && files.All(f => window.EditorArea.Documents.FirstOrDefault(d => PathNames.Same(d.Path, f)) is { } open && csharp.For(open)?.Lsp is not null),
            $"a language server to load the projects and be given the open files ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
        return window.CSharpService!.Session!.Server.ProcessId;
    }

    /// <summary>What lsp.log holds of one server's messages, a line each.</summary>
    private static string[] Trace(int server)
    {
        Passenger.App.IdeErrors.Flush();
        return [.. Ui.Shared(Path.Combine(Passenger.App.IdeErrors.LogFolder, "lsp.log")).Split('\n').Where(line => line.Contains($"[server {server}] ", StringComparison.Ordinal))];
    }

    /// <summary>The files a server was told open before it said their projects loaded, each with its project's name.</summary>
    private static List<string> Early(string[] trace, params (string File, string Project)[] files)
    {
        List<string> early = [];
        foreach ((string file, string project) in files)
        {
            int opened = Array.FindIndex(trace, line => Opens(line, file));
            int loaded = Array.FindIndex(trace, line => Reports(line, project));
            if (opened < 0 || loaded < 0 || opened < loaded)
            {
                early.Add($"{Path.GetFileName(file)} told open at message {opened}, {project} said loaded at {loaded}");
            }
        }
        return early;
    }

    /// <summary>Whether a traced line tells the server a file is open.</summary>
    private static bool Opens(string line, string file) =>
        line.Contains("] --> ", StringComparison.Ordinal) && line.Contains($"\"method\":\"{Passenger.Lsp.LspMethods.DidOpen}\"", StringComparison.Ordinal)
        && System.Text.RegularExpressions.Regex.Match(line, "\"uri\":\"([^\"]+)\"") is { Success: true } uri && PathNames.Same(new Uri(uri.Groups[1].Value).LocalPath, file);

    /// <summary>Whether a traced line is the server's word that a project's load ended, with problems or none.</summary>
    private static bool Reports(string line, string project) =>
        line.Contains("] <-- ", StringComparison.Ordinal) && line.Contains($"\"method\":\"{Passenger.Lsp.LspMethods.LogMessage}\"", StringComparison.Ordinal)
        && (line.Contains("Successfully completed load of", StringComparison.Ordinal) || line.Contains(" while loading ", StringComparison.Ordinal))
        && line.Contains(project, StringComparison.Ordinal);

    /// <summary>The didOpen and load lines of a trace, for a failure's message.</summary>
    private static string Shown(string[] trace) =>
        string.Join('\n', trace.Where(line => line.Contains(Passenger.Lsp.LspMethods.DidOpen, StringComparison.Ordinal) || Reports(line, ".csproj")).Select(line => line.Length > 300 ? line[..300] : line));

    /// <summary>The window's project feed with its first list of the projects to load held until the test lets it go, as a
    /// start whose design-time builds come slowly.</summary>
    private sealed class HeldFeed(Passenger.Lsp.IProjectFeed feed) : Passenger.Lsp.IProjectFeed
    {
        private readonly TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Asked => asked.Task.IsCompleted;

        public void Release() => released.TrySetResult();

        public async Task<Passenger.Lsp.FedProjects?> ProjectsAsync(CancellationToken cancel)
        {
            asked.TrySetResult();
            await released.Task.WaitAsync(cancel);
            return await feed.ProjectsAsync(cancel);
        }

        public Task<Passenger.Lsp.FedProject> InfoAsync(string path, CancellationToken cancel) => feed.InfoAsync(path, cancel);
    }

    private static IEnumerable<string?> Codes(MainWindow window, string path) =>
        window.EditorArea.Documents.FirstOrDefault(d => d.Path == path) is { } open && window.CSharpService?.For(open) is { } served
            ? served.Diagnostics.Select(d => d.Code?.ToString())
            : [];

    /// <summary>Whether Page.cs has the server's error on Missing and none from the package's PathNames, which resolved.</summary>
    private static bool Resolved(MainWindow window, string page)
    {
        List<string?> codes = [.. Codes(window, page)];
        return codes.Contains("CS0103") && !codes.Contains("CS0246") && !codes.Contains("CS0234");
    }

    private static void WaitForCode(MainWindow window, string path, string code, string what) =>
        Ui.WaitFor(() => Codes(window, path).Contains(code), what, TimeSpan.FromMinutes(2));

    [Gate]
    [AvaloniaFact]
    public void A_file_of_a_multi_targeted_project_is_answered_for_in_the_target_framework_chosen_for_it()
    {
        string greeter = Path.Combine(Folder, "Lib", "Greeter.cs");
        MainWindow window = Keeping();
        window.OpenFile(greeter);
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => window.CSharpService?.IsReady == true && document.ProjectContexts.Count == 2,
            "the server to say Greeter.cs is compiled for both of Lib's target frameworks", TimeSpan.FromMinutes(2));
        // In the order the project lists them, as the Explorer does, whatever order the server gives them in.
        Assert.Equal([$"Lib ({TestProjects.Framework})", "Lib (net11.0)"], document.ProjectContexts);
        Assert.Equal(document.ProjectContext![5..^1], window.TargetFrameworkShown);

        // Only net11.0 compiles the member that names what does not exist.
        Choose(window, "Lib (net11.0)");
        Assert.Equal("net11.0", window.TargetFrameworkShown);
        Ui.WaitFor(() => Missing(window, document), "the error on Missing, which only net11.0 compiles");
        Choose(window, $"Lib ({TestProjects.Framework})");
        Assert.Equal(TestProjects.Framework, window.TargetFrameworkShown);
        Ui.WaitFor(() => !Missing(window, document) && window.CSharpService!.For(document)!.Diagnostics.Count == 0,
            $"the error on Missing to go, {TestProjects.Framework} compiling none of it");
        window.Close();
    }

    /// <summary>A project's row in the Explorer's Solution view, shown, by the project's name (its folder's and file's).</summary>
    private Passenger.App.Explorer.ExplorerNode ProjectRow(MainWindow window, string name)
    {
        string project = PathNames.Canonical(Path.Combine(Folder, name, name + ".csproj"));
        bool Is(Passenger.App.Explorer.ExplorerNode r) => r.Kind == Passenger.App.Explorer.NodeKind.Project && r.Path == project;
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(Is), () => $"the Solution view to show the project {name}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => $"{r.Kind} {r.Name}"))}]");
        return window.ExplorerView.Tree.Rows.First(Is);
    }

    /// <summary>Target Framework in the menu a right-click on a project's row in the Solution view opens, which it leaves open.</summary>
    private MenuItem RowsTargetFramework(MainWindow window, string project)
    {
        Ui.RightClick(Ui.Row(window.ExplorerView, ProjectRow(window, project)));
        return window.ExplorerView.OpenMenu!.Items.OfType<MenuItem>().Single(m => m.Header as string == ActionTitles.TargetFramework.Shown);
    }

    /// <summary>A multi-targeted file's signposts, shown in the framework chosen first, count what App does with Lib's other
    /// framework, which App references: CatalogBase's use in Reporter.cs, IService's implementation in App, and the call
    /// through IService that App's implementation of Run takes (#3048). A place in the code counts once however many of the
    /// frameworks compile it, one alone too, or projects its file is in, as the list the count opens has it (#3551).</summary>
    private void A_multi_targeted_files_signposts_count_what_a_project_referencing_its_other_framework_does(MainWindow window)
    {
        HashSet<string> heard = new(StringComparer.Ordinal);
        EventHandler<FolderChanges> hear = (_, changes) => heard.UnionWith(changes.Paths.Select(Path.GetFileName).OfType<string>());
        window.FolderWatcher!.Changed += hear;
        try
        {
            Write(Folder, "Lib/IService.cs", "namespace Lib;\n\npublic interface IService\n{\n    void Run();\n}\n");
            Write(Folder, "App/Service.cs", "namespace App;\n\ninternal sealed class Service : Lib.IService\n{\n    public void Run()\n    {\n    }\n}\n");
            Write(Folder, "App/Caller.cs", "namespace App;\n\ninternal static class Caller\n{\n    internal static void Call(Lib.IService service) => service.Run();\n}\n");
            Write(Folder, "Lib/Counted.cs", "namespace Lib;\n\npublic static class Counted\n{\n    public static int Once() => 1;\n    public static int Lately() => 2;\n    public static int Calls() => Once();\n"
                + "#if NET11_0_OR_GREATER\n    public static int CallsLately() => Lately();\n#endif\n}\n");
            Write(Folder, "Linked.cs", File.ReadAllText(Path.Combine(Folder, "Linked.cs")).Replace("shared\");\n}", "shared\");\n    internal static System.Uri Again => Marker;\n}", StringComparison.Ordinal));
            Ui.PumpUntil(() => heard.IsSupersetOf(["IService.cs", "Service.cs", "Caller.cs", "Counted.cs", "Linked.cs"]),
                "the folder's watcher to hear of the new signpost files");
        }
        finally
        {
            window.FolderWatcher.Changed -= hear;
        }
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
        foreach ((string file, int line, string said) in new[]
        {
            ("Lib/CatalogBase.cs", 0, "1 usage"),
            ("Lib/IService.cs", 2, "2 usages / 1 implementation"),
            ("Lib/IService.cs", 4, "1 usage / 1 implementation"),
            ("App/Service.cs", 4, "1 usage"),
            ("Linked.cs", 6, "1 usage"),
            ("Lib/Counted.cs", 5, "1 usage"),
            ("Lib/Counted.cs", 4, "1 usage"),
        })
        {
            window.OpenFile(Path.Combine(Folder, file));
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.IsReady == true && window.CSharpService.For(document)?.Lsp is not null, "the language server to load the projects", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Said(line) == said, () => $"{file}'s signpost on line {line + 1} saying '{said}' in {document.ProjectContext}, where it says '{Said(line)}'", TimeSpan.FromMinutes(2));
        }
        Ui.Click(editor, editor.RowAbovePoint(4, 0, 0) ?? throw new InvalidOperationException("Once's signpost is not drawn"));
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"Show Usages' popup from Once's signpost ({window.Status})");
        IReadOnlyList<Usage> listed = ((UsagesPopup)window.Assist.AtLine!).Rows;
        Assert.True(listed.Sum(u => u.Uses) == 1, $"Once's signpost counts 1 use, and the list it opens {string.Join("; ", listed.Select(u => $"line {u.Line + 1}: {u.LineText.Trim()} ({u.Uses})"))}");
        Ui.Press(window, "ESCAPE");
    }

    /// <summary>The file's own parse (its brackets' pairs, its folds, what Safe Delete reads) takes the symbols of the
    /// framework chosen for it: the member only net11.0 compiles is disabled text to it in the other framework and
    /// code in net11.0.</summary>
    private void A_multi_targeted_files_own_parse_takes_the_symbols_of_the_target_framework_chosen_for_it(MainWindow window)
    {
        string greeter = Path.Combine(Folder, "Lib", "Greeter.cs");
        Flow.Step("the file uses the symbols of the selected framework", () =>
        {
            window.OpenFile(greeter);
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.IsReady == true && document.ProjectContexts.Count == 2,
                "the server to say Greeter.cs is compiled for both of Lib's target frameworks", TimeSpan.FromMinutes(2));

            Choose(window, "Lib (net11.0)");
            Ui.WaitFor(() => !ParsedDisabled(document, "Missing;"), "Newer, which only net11.0 compiles, parsed as code with net11.0 chosen");
            Choose(window, $"Lib ({TestProjects.Framework})");
            Ui.WaitFor(() => ParsedDisabled(document, "Missing;"), $"Newer, which {TestProjects.Framework} never compiles, parsed as disabled text with {TestProjects.Framework} chosen");
        });
        Flow.Step("the status bar's widget reads as a choice: a chevron after its words, and a tip naming Target Framework", () =>
        {
            Button widget = Avalonia.Controls.ControlExtensions.FindControl<Button>(window, "TargetFrameworkButton")!;
            Assert.Contains(widget.GetVisualDescendants().OfType<Avalonia.Controls.PathIcon>(), i => i.Classes.Contains(StyleClasses.Chevron) && i.IsEffectivelyVisible);
            string tip = ToolTip.GetTip(widget) as string ?? string.Empty;
            Assert.True(tip.StartsWith(ActionTitles.TargetFramework.Shown, StringComparison.Ordinal) && tip.Contains($"Lib ({TestProjects.Framework})", StringComparison.Ordinal),
                $"The widget's tip names neither Target Framework nor the framework the file is analysed as: {tip}");
        });
        Flow.Step("the Solution view's menu on a multi-targeted project chooses its framework, the one chosen checked, and greys it on a project of one", () =>
        {
            OpenDocument document = window.EditorArea.Active!;
            Ui.ChooseFromRowMenu(window, ProjectRow(window, "Lib"), ActionTitles.TargetFramework.Shown, "net11.0");
            Ui.WaitFor(() => window.TargetFrameworkShown == "net11.0" && document.ProjectContext == "Lib (net11.0)",
                () => $"the file shown answered for in net11.0, chosen in Lib's menu (the status bar shows {window.TargetFrameworkShown ?? "nothing"})");
            Ui.WaitFor(() => Missing(window, document), "the error on Missing, which only net11.0 compiles, after net11.0 was chosen in Lib's menu");

            MenuItem frameworks = RowsTargetFramework(window, "Lib");
            Assert.Equal(["net11.0"], frameworks.Items.OfType<MenuItem>().Where(i => i.IsChecked).Select(i => i.Header as string));
            Ui.Choose(window.ExplorerView.OpenMenu, ActionTitles.TargetFramework.Shown, TestProjects.Framework);
            Ui.WaitFor(() => window.TargetFrameworkShown == TestProjects.Framework && !Missing(window, document),
                () => $"the file shown answered for in {TestProjects.Framework} again, chosen in Lib's menu (the status bar shows {window.TargetFrameworkShown ?? "nothing"})");

            MenuItem greyed = RowsTargetFramework(window, "App");
            Assert.False(greyed.IsEffectivelyEnabled, "Target Framework is not greyed on App, a project of one framework");
            Assert.Equal(WindowWords.OneTargetFramework("App.csproj").Shown, ToolTip.GetTip(greyed) as string);
            window.ExplorerView.OpenMenu!.Close();
        });
        Flow.Step("Code Metrics can stop, counts linked source once, and opens a member from the sorted report",
            () => Code_metrics_count_linked_source_and_open_a_member_from_the_sorted_report(window));
        Flow.Step("Code Metrics' table is every table's: tips over its titles, sorting or not, Expand and Collapse All, and a row's menu",
            () => Code_metrics_table_takes_every_tables_tips_menus_and_tree_actions(window));
    }

    /// <summary>Solution-wide analysis lists a multi-targeted project's files nobody has open in the framework chosen for
    /// it, as the editor answers for its open ones: Sides.cs's error of the framework not chosen is never listed, and
    /// once the switcher of another of its files chooses the other framework, that framework's error is listed in its
    /// place (#1475).</summary>
    private void Solution_wide_analysis_lists_a_multi_targeted_projects_closed_files_in_the_framework_chosen_and_follows_a_new_choice(MainWindow window)
    {
        string sides = WriteSides();
        ProblemsTests.AnalyseSolution(window);
        window.OpenFile(Path.Combine(Folder, "Lib", "Greeter.cs"));
        OpenDocument greeter = window.EditorArea.Active!;
        Ui.WaitFor(() => window.CSharpService?.IsReady == true && greeter.ProjectContexts.Count == 2,
            "the server to say Greeter.cs is compiled for both of Lib's target frameworks", TimeSpan.FromMinutes(2));

        ListsOnly(window, sides, "NotInTen", "NotInEleven", $"{TestProjects.Framework}, chosen first");
        Choose(window, "Lib (net11.0)");
        ListsOnly(window, sides, "NotInEleven", "NotInTen", "net11.0, chosen in Greeter.cs's switcher");
        Choose(window, $"Lib ({TestProjects.Framework})");
        ListsOnly(window, sides, "NotInTen", "NotInEleven", $"{TestProjects.Framework}, chosen again");
    }

    /// <summary>A multi-targeted project made to target one framework, the one not chosen, has solution-wide analysis let go
    /// of what it found in the framework it no longer targets: Sides.cs's error of that framework goes, and the one of the
    /// framework left is listed (#1475).</summary>
    private void Solution_wide_analysis_lets_go_of_a_frameworks_problems_once_its_project_no_longer_targets_it(MainWindow window)
    {
        string sides = Path.Combine(Folder, "Lib", "Sides.cs");
        if (!File.Exists(sides))
        {
            sides = WriteSides();
        }
        ProblemsTests.AnalyseSolution(window);
        Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the projects", TimeSpan.FromMinutes(2));
        ListsOnly(window, sides, "NotInTen", "NotInEleven", $"{TestProjects.Framework}, chosen first");

        Write(Folder, "Lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        ListsOnly(window, sides, "NotInEleven", "NotInTen", "net11.0, the one framework Lib.csproj targets now");
    }

    /// <summary>Lib's Sides.cs, with an error each framework alone compiles: NotInTen's in net10.0, NotInEleven's in net11.0.</summary>
    private string WriteSides() => Write(Folder, "Lib/Sides.cs", """
        namespace Lib;

        static class Sides
        {
        #if NET11_0_OR_GREATER
            static int Eleven() => NotInEleven;
        #else
            static int Ten() => NotInTen;
        #endif
        }

        """);

    /// <summary>Waits for solution-wide analysis to list a closed file's error on <paramref name="listed"/> and none on
    /// <paramref name="left"/>, which Lib does not compile in the framework it is analysed in.</summary>
    private static void ListsOnly(MainWindow window, string path, string listed, string left, string chosen)
    {
        ProblemsModel problems = window.BottomPanel.Problems;
        string[] Named(string name) => [.. Listed().Where(m => m.Contains(name, StringComparison.Ordinal))];
        IEnumerable<string> Listed() => (problems.SolutionProblems ?? []).Where(p => p.Path is { } at && PathNames.Same(at, path)).Select(p => p.Message);
        Ui.WaitFor(() => window.CSharpService is { IsAnalysing: false } && Named(listed).Length > 0 && Named(left).Length == 0,
            () => $"Problems to list Sides.cs as Lib compiles it in {chosen}: the error on {listed}, and none on {left}, which Lib does not compile there, "
                + $"or the list says what the editor never shows. It lists [{string.Join("; ", Listed())}]",
            TimeSpan.FromMinutes(2));
    }

    /// <summary>Whether the file's own parse colours the code at <paramref name="code"/> as disabled, whatever the server's colours.</summary>
    private static bool ParsedDisabled(OpenDocument document, string code)
    {
        Passenger.Text.TextSnapshot text = document.Text.Snapshot;
        int at = text.ToString().IndexOf(code, StringComparison.Ordinal);
        Passenger.Text.LineSpan line = text.GetLine(text.GetLineFromOffset(at));
        return document.Syntax!.GetSpans(text, line.Start, line.EndIncludingBreak - line.Start).Any(s => s.Kind == TokenKind.Excluded && s.Start <= at && s.End > at);
    }

    /// <summary>Clicks the status bar's context widget and the framework in the menu it opens.</summary>
    private static void Choose(MainWindow window, string context)
    {
        Button widget = Avalonia.Controls.ControlExtensions.FindControl<Button>(window, "TargetFrameworkButton")!;
        Assert.True(widget.IsEffectivelyVisible, "The status bar shows no target framework for a file compiled for two");
        Ui.Click(widget);
        Ui.Choose(Assert.IsType<ContextMenu>(window.OpenContextMenu), context);
    }

    /// <summary>Lib holds the shared host while another window asks for Other. App must wait for both, even when
    /// MSBuild has enough nodes to build Lib and App together.</summary>
    private void Another_window_builds_after_the_project_of_the_file_shown_and_before_the_rest(string? preRestoredOther = null)
    {
        string other = preRestoredOther ?? Write(Folder, "Other/Other.csproj", TestProjects.Library());
        if (preRestoredOther is null)
        {
            Restore.Run(other);
        }
        Write(Folder, "Directory.Build.targets", """
            <Project>
              <Target Name="RecordOrder" BeforeTargets="CoreCompile" Condition="'$(DesignTimeBuild)' == 'true'">
                <PropertyGroup>
                  <Marks>$(MSBuildThisFileDirectory)Lib/obj/</Marks>
                </PropertyGroup>
                <Touch Files="$(Marks)early" AlwaysCreate="true" Condition="'$(MSBuildProjectName)' == 'App' and !Exists('$(Marks)Other')" />
                <Touch Files="$(Marks)$(MSBuildProjectName)" AlwaysCreate="true" />
                <Exec Condition="'$(MSBuildProjectName)' == 'Lib' and '$(OS)' != 'Windows_NT'" Timeout="120000"
                      Command="while [ ! -f obj/allow-build ]; do sleep 0.1; done" />
                <Exec Condition="'$(MSBuildProjectName)' == 'Lib' and '$(OS)' == 'Windows_NT'" Timeout="120000"
                      Command="powershell -NoProfile -Command &quot;while (-not (Test-Path obj/allow-build)) { Start-Sleep -Milliseconds 100 }&quot;" />
              </Target>
            </Project>
            """);

        MainWindow first = new() { Width = 1200, Height = 800 };
        MainWindow second = new() { Width = 1200, Height = 800 };
        try
        {
            first.Show();
            first.OpenFolder(Path.Combine(Folder, "Shapes.slnx"));
            first.OpenFile(Path.Combine(Folder, "Lib", "Greeter.cs"));
            Ui.PumpUntil(() => Marked("Lib"), "the project of Greeter.cs to hold the host", TimeSpan.FromMinutes(2));

            ProjectHost host = Ui.AwaitPumped(Waiting.Apart(() => ProjectHosts.ForAsync(Folder)), "the shared project host");
            second.Show();
            second.OpenFolder(other);
            Ui.PumpUntil(
                () => host.Building == 2 && second.Session.DesignTimeBuilds.Awaited == 1,
                "Other to wait for the host while Lib builds",
                TimeSpan.FromMinutes(2));

            Write(Folder, "Lib/obj/allow-build", "");
            Ui.PumpUntil(
                () => Marked("Other") && Marked("App"),
                "both windows to receive their remaining builds",
                TimeSpan.FromMinutes(2));
            Assert.False(Marked("early"), $"App started before the other window's project:\n{HostLines()}");

            // Even when the host yielded to Other, the first window should have sent one request.
            string completed = $" projects of {Folder} at design time in ";
            Ui.PumpUntil(
                () => Ui.IdeLog().Contains(completed, StringComparison.Ordinal),
                "the first window's design-time build to finish",
                TimeSpan.FromMinutes(2));
            Assert.Contains($"built 2{completed}", Ui.IdeLog(), StringComparison.Ordinal);
        }
        finally
        {
            Write(Folder, "Lib/obj/allow-build", "");
            second.Close();
            first.Close();
        }

        bool Marked(string name) => File.Exists(Path.Combine(Folder, "Lib", "obj", name));
    }

    [Gate]
    [AvaloniaFact]
    public void Leaving_a_folder_whose_projects_are_still_being_built_lets_the_next_folders_builds_start_at_once()
    {
        // A project whose design-time build waits three minutes, as a large solution's round goes on for minutes.
        string slow = PathNames.Canonical(TestFolders.Create("slow-"));
        string quick = PathNames.Canonical(TestFolders.Create("quick-"));
        try
        {
            (string slowProject, string quickProject) = WriteSlowAndQuick(slow, quick);
            RestoreParallel(slowProject, quickProject);

            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFolder(slow);
            // Pumped, not settled: the language server's requests about the open file wait for its load, as long as the build.
            Ui.PumpUntil(() => File.Exists(Path.Combine(slow, "Slow", "built.started")), "the slow project's design-time build to begin", TimeSpan.FromMinutes(2));

            // The host builds one round at a time: the slow folder's must end as it is left, or the next waits minutes.
            window.OpenFolder(quick);
            Ui.PumpUntil(() => window.Session.DesignTimeBuilds.Builds == 1,
                "the next folder's project built at design time, which waits behind the round of the folder left unless that round ended",
                TimeSpan.FromSeconds(60));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(slow);
            TestFolders.Delete(quick);
        }
    }

    /// <summary>A folder deleted while the project host builds its project at design time ends the host, which every
    /// window shares, as its window closes; another window's round, waiting in that host behind the first, is built by a
    /// host started anew and its project loads. Windows will not delete a folder a process works in.</summary>
    private void A_folder_deleted_under_its_design_time_build_leaves_another_windows_project_to_be_built_and_loaded((string Gone, string Kept)? preRestored = null)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows will not delete a folder a process works in");
        BehindAHeldBuild((gone, first, other) =>
        {
            TestFolders.Delete(gone);
            first.Close();
            Assert.True(Ui.Pumped(() => other.Session.DesignTimeBuilds.Builds == 1, TimeSpan.FromMinutes(1)),
                $"The other window's project was not built at design time once the host its round waited in had ended:\n{HostLines()}");
            Ui.WaitFor(() => other.CSharpService?.Session is { IsLoaded: true }, "the other window's language server to load its project");
            Assert.DoesNotContain("problems loading", Ui.ServerLogTail(), StringComparison.Ordinal);
        }, preRestored);
    }

    /// <summary>A folder deleted while the project host builds its project at design time, its window left open: the
    /// window leaves the folder as it sees it go and ends the host, which every window shares, so another window's round, waiting in that
    /// host behind the first, is built by a host started anew and its project loads. Windows will not delete a folder a
    /// process works in.</summary>
    private void A_folder_deleted_under_its_design_time_build_never_holds_another_windows_project_while_its_window_stays_open((string Gone, string Kept)? preRestored = null)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows will not delete a folder a process works in");
        BehindAHeldBuild((gone, first, other) =>
        {
            TestFolders.Delete(gone);
            Assert.True(Ui.Pumped(() => other.Session.DesignTimeBuilds.Builds == 1, TimeSpan.FromMinutes(1)),
                $"The other window's project was not built at design time while the window whose folder was deleted under its build stayed open:\n{HostLines()}");
            Ui.WaitFor(() => other.CSharpService?.Session is { IsLoaded: true }, "the other window's language server to load its project");
            Ui.WaitFor(() => first.IsVisible && first.Session.Folder is null, "the window whose folder was deleted to stay open, on no folder");
            Assert.DoesNotContain("problems loading", Ui.ServerLogTail(), StringComparison.Ordinal);
        }, preRestored);
    }

    /// <summary>Two windows on folders of one project each, sharing a project host: the first's project held in its
    /// design-time build until a file the build wrote in its folder goes, the second's round waiting in the host behind
    /// it; then what <paramref name="then"/> does (given the first's folder), both windows closed and the folders deleted
    /// after.</summary>
    private static void BehindAHeldBuild(Action<string, MainWindow, MainWindow> then, (string Gone, string Kept)? preRestored = null)
    {
        string gone = preRestored?.Gone ?? PathNames.Canonical(TestFolders.Create("gone-"));
        string kept = preRestored?.Kept ?? PathNames.Canonical(TestFolders.Create("kept-"));
        MainWindow? first = null;
        MainWindow? second = null;
        try
        {
            if (preRestored is null)
            {
                (string goneProject, string keptProject) = WriteHeldPair(gone, kept);
                Ui.Await(Task.WhenAll(Restore.RunAsync(goneProject), Restore.RunAsync(keptProject)), "restoring both projects");
            }

            first = new() { Width = 1200, Height = 800 };
            first.Show();
            first.OpenFolder(gone);
            // Pumped, not settled: the language server's load waits for the design-time build.
            Ui.PumpUntil(() => File.Exists(Path.Combine(gone, "Gone", "held")), "the design-time build of the folder to be deleted to begin", TimeSpan.FromMinutes(2));
            ProjectHost host = Ui.AwaitPumped(Waiting.Apart(() => ProjectHosts.ForAsync(gone)), "the folder's project host");
            second = new() { Width = 1200, Height = 800 };
            second.Show();
            second.OpenFolder(kept);
            MainWindow other = second;
            Ui.PumpUntil(() => host.Building == 2 && other.Session.DesignTimeBuilds.Awaited == 1,
                "the other window's language server to wait for its project's builds, their round waiting in the host behind the first", TimeSpan.FromMinutes(2));
            then(gone, first, second);
        }
        finally
        {
            second?.Close();
            first?.Close();
            TestFolders.Delete(gone);
            TestFolders.Delete(kept);
        }
    }

    /// <summary>The IDE's last words on the project hosts, but for what a host wrote itself.</summary>
    private static string HostLines() =>
        string.Join('\n', Ui.IdeLog().Split('\n').Where(l => l.Contains("project host", StringComparison.OrdinalIgnoreCase) && !HostSaid().IsMatch(l)).TakeLast(6));

    /// <summary>A line the project host wrote to its error stream, as the IDE's log copies it.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"Project host \(process \d+\): ")]
    private static partial System.Text.RegularExpressions.Regex HostSaid();

    private static bool Missing(MainWindow window, OpenDocument document) =>
        window.CSharpService?.For(document)?.Diagnostics.Any(d => d.Code?.ToString() == "CS0103" && d.Message.Contains("Missing", StringComparison.Ordinal)) == true;

    private MainWindow Keeping(string? root = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(root ?? Path.Combine(Folder, "Shapes.slnx"));
        Ui.Settle();
        return window;
    }

    /// <summary>Waits for the server's error on the member Greeter lacks, which it can give only knowing Lib's Greeter.</summary>
    private static void WaitForAbsent(MainWindow window, string program) =>
        Ui.WaitFor(() => window.EditorArea.Documents.FirstOrDefault(d => d.Path == program) is { } open && window.CSharpService?.For(open)?.Diagnostics.Any(d => d.Code?.ToString() == "CS0117" && d.Message.Contains("Absent", StringComparison.Ordinal)) == true,
            "the server's error on Greeter.Absent, which it gives only knowing Lib's Greeter", TimeSpan.FromMinutes(2));

    private static string Write(string root, string relative, string text) => TestFolders.Write(root, relative, text);
}
