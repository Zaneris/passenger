using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A path that one of a workspace's own files names is asked of the disk where it is on this machine or on the computer
/// that file is on, and on any other computer only once the folder is trusted and it is looked for; until then it stands as
/// written, elsewhere and not missing. The computers are folders of a stand-in share, each file named there for the taking, so one
/// asked for too early is found.</summary>
[Collection(nameof(FoundPaths.StandInShare))]
public sealed class NamedPathsTests : IDisposable
{
    private const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\" />\n";

    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
    private readonly string shop;
    private readonly string share;
    private readonly IDisposable asked;

    public NamedPathsTests()
    {
        shop = Directory.CreateDirectory(Path.Combine(root, "shop")).FullName;
        share = Directory.CreateDirectory(Path.Combine(root, "share")).FullName;
        FoundPaths.StandInShare = share;
        asked = WorkspaceTrust.Ask(shop);
    }

    public void Dispose()
    {
        asked.Dispose();
        WorkspaceTrust.TakeBack(shop);
        FoundPaths.StandInShare = null;
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void A_path_a_workspaces_file_names_on_another_computer_is_asked_for_only_once_trusted() => Cases.AllApart<NamedPathsTests>(
        ("A solution's projects and items, in either of its formats", test => test.A_solutions_projects_and_items()),
        ("A solution's web site", test => test.A_solutions_web_site()),
        ("A solution filter's solution and projects", test => test.A_solution_filters_solution()),
        ("The projects of launch profiles beside a solution", test => test.Launch_profiles_projects()),
        ("A shared project's items file, and what one here names", test => test.A_shared_projects_files()),
        ("A program's referenced file", test => test.A_programs_references()),
        ("What is beside a solution on its own computer is asked for at once", test => test.What_is_on_the_solutions_own_computer()),
        ("The places a global.json names", test => test.A_global_jsons_places()),
        ("Two paths compared", test => test.Two_paths_compared()));

    private void A_solutions_projects_and_items()
    {
        string there = Write(share, "one/Far/Far.csproj", Project), notes = Write(share, "one/notes.md", "notes\n");
        Write(shop, "Near/Near.csproj", Project);
        foreach (string solution in (string[])[
            Write(shop, "App.slnx", $"<Solution><Project Path=\"Near/Near.csproj\" /><Project Path=\"Gone/Gone.csproj\" /><Project Path=\"{there}\" /><Folder Name=\"/i/\"><File Path=\"{notes}\" /></Folder></Solution>"),
            Write(shop, "App.sln", "Microsoft Visual Studio Solution File, Format Version 12.00\n" + Line("Near", "Near\\Near.csproj", 1) + Line("Gone", "Gone\\Gone.csproj", 2) + Line("Far", there, 3)
                + $"Project(\"{{2150E333-8FDC-42A3-9474-1A3956D46DE8}}\") = \"i\", \"i\", \"{Id(4)}\"\n\tProjectSection(SolutionItems) = preProject\n\t\t{notes} = {notes}\n\tEndProjectSection\nEndProject\nGlobal\nEndGlobal\n")])
        {
            SolutionModel read = SolutionModel.Load(solution)!;
            Assert.Equal([("Near", true, false), ("Gone", false, false), ("Far", false, true)], read.Projects.Select(p => (p.Name, p.Exists, p.IsElsewhere)));
            SolutionItem item = read.Entries.OfType<SolutionFolder>().Single().Children.OfType<SolutionItem>().Single();
            Assert.Equal((notes, false), (item.Path, item.IsThere));
            Assert.False(NamedPaths.Look(), "What a folder not trusted names is looked for");

            WorkspaceTrust.Trust([shop]);
            Assert.True(NamedPaths.Look(), "What was found says nothing of having moved, so nothing reads the folder again");
            Assert.False(NamedPaths.Look(), "A look that finds all as before says it moved, so the folder is read again for ever");
            read = SolutionModel.Load(solution)!;
            Assert.Equal([("Near", true, false), ("Gone", false, false), ("Far", true, false)], read.Projects.Select(p => (p.Name, p.Exists, p.IsElsewhere)));
            Assert.True(read.Entries.OfType<SolutionFolder>().Single().Children.OfType<SolutionItem>().Single().IsThere, "An item on another computer stays unknown once trusted");

            WorkspaceTrust.TakeBack(shop);
            Assert.Equal((false, true), SolutionModel.Load(solution)!.Projects.Where(p => p.Name == "Far").Select(p => (p.Exists, p.IsElsewhere)).Single());
            there = Write(share, "one/Further/Far.csproj", Project);
        }
    }

    private void A_solutions_web_site()
    {
        string there = Path.GetDirectoryName(Write(share, "one/Site/Web.config", "<configuration><system.web /></configuration>"))!;
        string solution = Write(shop, "App.sln", $"Microsoft Visual Studio Solution File, Format Version 12.00\nProject(\"{{E24C65DC-7377-472B-9ABA-BC803B73C61A}}\") = \"Site\", \"{there}\", \"{Id(1)}\"\nEndProject\nGlobal\nEndGlobal\n");
        Assert.Empty(SolutionModel.Load(solution)!.WebSites);
        Assert.Equal([("Site", false, true)], SolutionModel.Load(solution)!.Projects.Select(p => (p.Name, p.Exists, p.IsElsewhere)));
        WorkspaceTrust.Trust([shop]);
        Assert.True(NamedPaths.Look(), "The site is not looked for once its solution's folder is trusted");
        Assert.Equal([there], SolutionModel.Load(solution)!.WebSites.Select(site => site.Folder));
    }

    private void A_solution_filters_solution()
    {
        Write(share, "two/Far/Far.csproj", Project);
        string there = Write(share, "two/App.slnx", "<Solution><Project Path=\"Far/Far.csproj\" /></Solution>");
        string filter = Write(shop, "App.slnf", $"{{ \"solution\": {{ \"path\": \"{there.Replace("\\", "\\\\", StringComparison.Ordinal)}\", \"projects\": [\"Far\\\\Far.csproj\"] }} }}");

        Assert.Null(WorkspaceModel.ReadSolution(shop, filter));
        WorkspaceTrust.Trust([shop]);
        Assert.True(NamedPaths.Look(), "The filter's solution is not looked for once its folder is trusted");
        WorkspaceModel read = Assert.IsType<WorkspaceModel>(WorkspaceModel.ReadSolution(shop, filter));
        Assert.Equal([("Far", true)], read.Projects.Select(p => (p.Name, p.Exists)));
        Assert.False(read.Filter!.LeavesOut(read.Projects[0]), "The filter leaves out a project that it names");
    }

    private void Launch_profiles_projects()
    {
        string there = Write(share, "one/Far/Far.csproj", Project), solution = Write(shop, "App.sln", string.Empty);
        // Its own name in other letters: only a disk that is asked says how it is spelled.
        string named = Path.Combine(share, "one", "Far", "FAR.csproj");
        Write(shop, "App.slnLaunch", $"[{{ \"Name\": \"All\", \"Projects\": [{{ \"Path\": \"{named.Replace("\\", "\\\\", StringComparison.Ordinal)}\", \"Action\": \"Start\" }}] }}]");

        Assert.Equal(named, SolutionLaunch.Read(solution).Profiles.Single().Projects.Single().Project);
        Assert.False(there == named);
    }

    private void A_shared_projects_files()
    {
        string there = Write(share, "one/Shared/Shared.projitems", "<Project><ItemGroup><Compile Include=\"$(MSBuildThisFileDirectory)A.cs\" /></ItemGroup></Project>");
        string shared = Write(shop, "Shared/Shared.shproj", $"<Project><Import Project=\"{there}\" Label=\"Shared\" /></Project>");
        Write(share, "one/code/B.cs", "class B;\n");
        string here = Write(shop, "Here/Here.projitems", $"<Project><ItemGroup><Compile Include=\"{Path.Combine(share, "one", "code")}/**/*.cs\" /><Thing Include=\"{Path.Combine(share, "one", "code", "B.cs")}\" /></ItemGroup></Project>");

        Assert.Equal(there, SharedProjects.ItemsFileOf(shared));
        Assert.Empty(SharedProjects.ItemsOf(SharedProjects.ItemsFileOf(shared)));
        Assert.Empty(SharedProjects.ItemsOf(here));
        WorkspaceTrust.Trust([shop]);
        Assert.True(NamedPaths.Look(), "The items file is not looked for once its folder is trusted");
        Assert.Single(SharedProjects.ItemsOf(SharedProjects.ItemsFileOf(shared)));
    }

    private void A_programs_references()
    {
        string there = Write(share, "one/lib.cs", "class Lib;\n");
        Write(shop, "app.cs", $"#!/usr/bin/env dotnet\n#:ref {there}\nSystem.Console.WriteLine(1);\n");
        Assert.Equal(["app.cs"], WorkspaceModel.Read(shop).Projects.Select(p => Path.GetFileName(p.Path)));
        WorkspaceTrust.Trust([shop]);
        Assert.True(NamedPaths.Look(), "The file referenced is not looked for once its folder is trusted");
        Assert.Equal(["app.cs", "lib.cs"], WorkspaceModel.Read(shop).Projects.Select(p => Path.GetFileName(p.Path)).Order(StringComparer.Ordinal));
    }

    private void What_is_on_the_solutions_own_computer()
    {
        Write(share, "one/lib/Lib.csproj", Project);
        string far = Write(share, "two/Far.csproj", Project);
        string solution = Write(share, "one/src/App.slnx", $"<Solution><Project Path=\"../lib/Lib.csproj\" /><Project Path=\"{far}\" /></Solution>");
        using IDisposable untrusted = WorkspaceTrust.Ask(share);
        Assert.Equal([("Lib", true, false), ("Far", false, true)], SolutionModel.Load(solution)!.Projects.Select(p => (p.Name, p.Exists, p.IsElsewhere)));
    }

    private void A_global_jsons_places()
    {
        string file = Write(shop, "global.json", "{}");
        GlobalJsonSdk named = new(file, null, null, 0) { Paths = [Path.Combine(share, "one", "dotnet"), ".dotnet"] };
        Assert.Equal([false, true], named.Paths.Select(named.Asks));
        WorkspaceTrust.Trust([shop]);
        Assert.Equal([true, true], named.Paths.Select(named.Asks));
    }

    /// <summary>A folder there that tells letter case apart is taken for one that doesn't, as it is not asked.</summary>
    private void Two_paths_compared()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.True(PathNames.CaseIgnoredIn(Path.Combine(share, "nobody", "asked")));
            Assert.True(PathNames.Same(Path.Combine(share, "one", "A.cs"), Path.Combine(share, "one", "a.cs")));
        }
    }

    /// <summary>Whose computer a path is on, by its text, however it is written.</summary>
    [Fact]
    public void A_paths_computer_is_read_from_its_text()
    {
        Assert.Equal("one", FoundPaths.ComputerOf(Path.Combine(share, "one", "a", "b.cs")));
        Assert.Equal("two", FoundPaths.ComputerOf(Path.Combine(share, "one", "..", "two", "b.cs")));
        Assert.Null(FoundPaths.ComputerOf(Path.Combine(shop, "a.cs")));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(["host", "host"], ((string[])[@"\\host\share\a.cs", "//host/share/../a.cs"]).Select(FoundPaths.ComputerOf));
            Assert.Equal([null, null], ((string[])[@"\\?\C:\a.cs", @"C:\a.cs"]).Select(FoundPaths.ComputerOf));
        }
        else
        {
            Assert.Equal(["host", "other", null], ((string[])["/net/host/share/a.cs", "/net/host/../other/a.cs", "/net"]).Select(FoundPaths.ComputerOf));
        }
    }

    private static string Id(int id) => $"{{{id:D8}-1111-1111-1111-111111111111}}";

    private static string Line(string name, string path, int id) => $"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{name}\", \"{path}\", \"{Id(id)}\"\nEndProject\n";

    private static string Write(string folder, string name, string text)
    {
        string file = Path.Combine([folder, .. name.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }
}
