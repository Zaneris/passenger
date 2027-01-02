using Passenger.Core;

namespace Passenger.UnitTests.Workspace;

/// <summary>A solution that lists a project whose file is gone is built and restored by a filter of the others, each named as the
/// solution names it, which is how MSBuild finds it there.</summary>
public class GoneProjectsTests
{
    private const string Kind = "{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}";

    private static string Listing(params string[] paths) => "\r\nMicrosoft Visual Studio Solution File, Format Version 12.00\r\nProject(\"{2150E333-8FDC-42A3-9474-1A3956D46DE8}\") = \"Libraries\", \"Libraries\", \"{1}\"\r\nEndProject\r\n"
        + string.Concat(paths.Select(p => $"Project(\"{Kind}\") = \"One\", \"{p}\", \"{{2}}\"\r\nEndProject\r\n")) + "Global\r\nEndGlobal\r\n";

    /// <summary>The projects the filter of a solution keeps, over a folder holding A, in a folder of its own, and B; null where it has none.</summary>
    private static IReadOnlyList<string>? Kept(string name, string text)
    {
        string folder = Directory.CreateTempSubdirectory("gone-").FullName;
        try
        {
            string solution = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.Combine(folder, "A"));
            foreach ((string file, string content) in ((string, string)[])[(solution, text), (Path.Combine(folder, "A", "A.csproj"), "<Project />"), (Path.Combine(folder, "B.vbproj"), "<Project />")])
            {
                File.WriteAllText(file, content);
            }
            int written = 0;
            (string Path, IReadOnlyList<string> Gone)? Filter() => GoneProjects.Filter(solution, Path.Combine(folder, "cache"), (file, filter) =>
            {
                written++;
                File.WriteAllText(file, filter);
            });
            if (Filter() is not var (path, gone))
            {
                return null;
            }
            Assert.True(GoneProjects.IsFilter(path) && !GoneProjects.IsFilter(solution), path);
            Assert.Equal(path, Filter()?.Path);
            Assert.Equal(["Old"], gone);
            Assert.Equal(1, written);
            using System.Text.Json.JsonDocument read = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            System.Text.Json.JsonElement of = read.RootElement.GetProperty("solution");
            Assert.Equal(solution, of.GetProperty("path").GetString());
            // Its file back, the solution is taken as it is, and nothing is left of the filter.
            Directory.CreateDirectory(Path.Combine(folder, "Old"));
            File.WriteAllText(Path.Combine(folder, "Old", "Old.csproj"), "<Project />");
            Assert.Null(Filter());
            Assert.False(File.Exists(path), path);
            return [.. of.GetProperty("projects").EnumerateArray().Select(p => p.GetString()!)];
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void The_projects_there_are_kept_as_the_solution_writes_them() => Cases.All(
        ("one gone among others", () => Assert.Equal(["A\\A.csproj", "B.vbproj"], Kept("Shop.sln", Listing("A\\A.csproj", "Old\\Old.csproj", "B.vbproj")))),
        ("in the newer format", () => Assert.Equal(["A/A.csproj"], Kept("Shop.slnx",
            "<Solution>\n  <Folder Name=\"/Old/\">\n    <Project Path=\"Old/Old.csproj\" />\n  </Folder>\n  <Project Path=\"A/A.csproj\" />\n</Solution>\n"))),
        ("a web site's address, a path on another computer and what is no MSBuild project are not looked for", () =>
        {
            string[] others = ["A\\A.csproj", "http://localhost/shop", "\\\\server\\share\\Far.csproj", "Setup\\Setup.zip"];
            Assert.Equal(others, Kept("Shop.sln", Listing([.. others, "Old\\Old.csproj"])));
        }));

    [Fact]
    public void A_solution_that_needs_none_has_none() => Cases.All(
        ("each project is there", () => Assert.Null(Kept("Shop.sln", Listing("A\\A.csproj", "B.vbproj")))),
        ("none is", () => Assert.Null(Kept("Shop.sln", Listing("Old\\Old.csproj")))),
        ("a name that isn't UTF-8", () => Assert.Null(Kept("Shop.sln", Listing("A\\A.csproj", "B\uFFFDcher\\B.csproj")))),
        ("one that doesn't read", () => Assert.Null(Kept("Shop.slnx", "<Solution>"))));
}
