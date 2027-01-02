using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Projects, solution folders and listed files moved from one solution folder to another (<see cref="SolutionEdits.MoveInto"/>),
/// in a .sln and a .slnx: read again, each stands where it went with all the solution says of it, and every line not about it is as it was.</summary>
public sealed class SolutionMovesTests : IDisposable
{
    private const string Slnx = "<Solution>\n  <Folder Name=\"/docs/\">\n    <File Path=\"notes.txt\" />\n  </Folder>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/App/App.csproj\">\n"
        + "      <Platform Solution=\"*|x64\" Project=\"x64\" />\n    </Project>\n    <Project Path=\"src/Lib/Lib.csproj\" />\n  </Folder>\n  <Folder Name=\"/src/tools/\">\n    <Project Path=\"src/Tool/Tool.csproj\" />\n  </Folder>\n</Solution>\n";

    private const string Sln = "Microsoft Visual Studio Solution File, Format Version 12.00\r\n"
        + "Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"docs\", \"docs\", \"{00000000-0000-0000-0000-000000000001}\"\r\n\tProjectSection(SolutionItems) = preProject\r\n\t\tnotes.txt = notes.txt\r\n\tEndProjectSection\r\nEndProject\r\n"
        + "Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"src\", \"src\", \"{00000000-0000-0000-0000-000000000002}\"\r\nEndProject\r\n"
        + "Project(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"tools\", \"tools\", \"{00000000-0000-0000-0000-000000000003}\"\r\nEndProject\r\n"
        + "Project(\"{9A19103F-16F7-4668-BE54-9A1E7A4F7556}\") = \"App\", \"src\\App\\App.csproj\", \"{00000000-0000-0000-0000-000000000004}\"\r\nEndProject\r\n"
        + "Global\r\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\r\n\t\tDebug|x64 = Debug|x64\r\n\tEndGlobalSection\r\n"
        + "\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\r\n\t\t{00000000-0000-0000-0000-000000000004}.Debug|x64.ActiveCfg = Debug|x64\r\n\tEndGlobalSection\r\n"
        + "\tGlobalSection(NestedProjects) = preSolution\r\n\t\t{00000000-0000-0000-0000-000000000003} = {00000000-0000-0000-0000-000000000002}\r\n\t\t{00000000-0000-0000-0000-000000000004} = {00000000-0000-0000-0000-000000000002}\r\n\tEndGlobalSection\r\nEndGlobal\r\n";

    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void What_a_solution_folder_holds_moves_to_another_with_all_the_solution_says_of_it() => Cases.AllApart<SolutionMovesTests>(
        ("in a slnx", test => test.Moves("Shop.slnx", Slnx)),
        ("in a sln", test => test.Moves("Shop.sln", Sln)),
        ("a project keeps what a slnx writes in it, set in as its new place is", test => test.A_project_keeps_what_a_slnx_writes_in_it()),
        ("what cannot go is refused and nothing is written", test => test.What_cannot_go_is_refused_and_nothing_is_written()));

    private void Moves(string name, string text)
    {
        string solution = Write(name, text);
        SolutionPlace app = new(SolutionPlaceKind.Project, At("src", "App", "App.csproj"));
        Assert.Null(SolutionEdits.MoveInto(solution, "/docs/", [app, new(SolutionPlaceKind.Folder, "/src/tools/")]));
        Assert.Equal(["/docs/", "/docs/tools/", "/src/"], Folders(solution));
        Assert.Contains("App", Named(solution, "/docs/"));
        Assert.Null(SolutionEdits.MoveInto(solution, "/src/", [new(SolutionPlaceKind.File, At("notes.txt"), "/docs/")]));
        Assert.True(Named(solution, "/src/").Contains("notes.txt") && !Named(solution, "/docs/").Contains("notes.txt"), $"notes.txt did not go from docs to src: {File.ReadAllText(solution)}");
        Assert.Null(SolutionEdits.MoveInto(solution, null, [app, new(SolutionPlaceKind.Folder, "/docs/tools/")]));
        Assert.Equal(["/docs/", "/src/", "/tools/"], Folders(solution));
        Assert.DoesNotContain("App", Named(solution, "/docs/"));
        Assert.Contains("x64", File.ReadAllText(solution), StringComparison.Ordinal);
        // Back where they were, the solution reads as it did.
        Assert.Null(SolutionEdits.MoveInto(solution, "/src/", [new(SolutionPlaceKind.Folder, "/tools/"), app]));
        Assert.Null(SolutionEdits.MoveInto(solution, "/docs/", [new(SolutionPlaceKind.File, At("notes.txt"), "/src/")]));
        Assert.Equal(Lines(text), Lines(File.ReadAllText(solution)));

        static string[] Lines(string all) => [.. all.Split('\n').Order(StringComparer.Ordinal)];
    }

    private void A_project_keeps_what_a_slnx_writes_in_it()
    {
        string solution = Write("Shop.slnx", Slnx);
        Assert.Null(SolutionEdits.MoveInto(solution, null, [new(SolutionPlaceKind.Project, At("src", "App", "App.csproj"))]));
        Assert.EndsWith("  <Project Path=\"src/App/App.csproj\">\n    <Platform Solution=\"*|x64\" Project=\"x64\" />\n  </Project>\n</Solution>\n", File.ReadAllText(solution), StringComparison.Ordinal);
    }

    private void What_cannot_go_is_refused_and_nothing_is_written()
    {
        foreach ((string name, string text) in (ReadOnlySpan<(string, string)>)[("Shop.slnx", Slnx), ("Shop.sln", Sln)])
        {
            string solution = Write(name, text);
            SolutionPlace app = new(SolutionPlaceKind.Project, At("src", "App", "App.csproj"));
            Assert.Equal(ProjectWords.FolderIntoItself("src"), SolutionEdits.MoveInto(solution, "/src/tools/", [app, new(SolutionPlaceKind.Folder, "/src/")]));
            Assert.Equal(ProjectWords.FileNeedsFolder("notes.txt"), SolutionEdits.MoveInto(solution, null, [app, new(SolutionPlaceKind.File, At("notes.txt"), "/docs/")]));
            Assert.NotNull(SolutionEdits.MoveInto(solution, "/none/", [app]));
            Assert.Equal(text, File.ReadAllText(solution));
        }
    }

    private string At(params string[] below) => Path.Combine([root, .. below]);

    private string Write(string name, string text)
    {
        File.WriteAllText(At(name), text);
        return At(name);
    }

    private static string[] Folders(string solution) => [.. All(SolutionModel.Load(solution)!.Entries).Select(f => f.Path).Order(StringComparer.Ordinal)];

    private static string[] Named(string solution, string folder) => [.. All(SolutionModel.Load(solution)!.Entries).Single(f => f.Path == folder).Children.Select(c => c.Name)];

    private static IEnumerable<SolutionFolder> All(IEnumerable<SolutionEntry> entries) => entries.OfType<SolutionFolder>().SelectMany(f => All(f.Children).Prepend(f));
}
