using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What a .slnx has to say for MSBuild to build a project with it, as its own reader of the format takes each.</summary>
public sealed class SlnxBuildsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(Directory.CreateTempSubdirectory("slnx-builds").FullName);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void The_projects_a_solutions_build_leaves_out_unsaid_are_told_apart() => Cases.All(
        ("a database project", () => Over(1, "  <Project Path=\"Data/Data.sqlproj\" />")),
        ("one by the type it has anyway", () => Over(1, "  <Project Path=\"Data/Data.sqlproj\" Type=\"00D1A9C2-B5F0-4AF3-8072-F6C62B433612\" />")),
        ("one taken for another type", () => Over(0, "  <Project Path=\"Data/Data.sqlproj\" Type=\"C#\" />")),
        ("a JavaScript project", () => Over(1, "  <Project Path=\"Web/Web.esproj\" />")),
        ("one said to be built", () => Over(0, "  <Project Path=\"Data/Data.sqlproj\">\n    <Build />\n  </Project>")),
        ("one said to be left out", () => Over(0, "  <Project Path=\"Data/Data.sqlproj\">\n    <Build Project=\"false\" />\n  </Project>")),
        ("a rule for its kind", () => Over(0, "  <Configurations>\n    <ProjectType Extension=\".sqlproj\">\n      <Build />\n    </ProjectType>\n  </Configurations>\n  <Project Path=\"Data/Data.sqlproj\" />")),
        ("one of .NET's languages", () => Over(0, "  <Project Path=\"Data/Data.vbproj\" />")),
        ("a shared project, which has nothing to build", () => Over(0, "  <Project Path=\"Data/Data.shproj\" />")));

    private void Over(int expected, string entry)
    {
        string solution = Path.Combine(folder, "Shop.slnx");
        File.WriteAllText(solution, $"<Solution>\n{entry}\n</Solution>\n");
        IReadOnlyList<PassedOver> over = SolutionModel.Load(solution)!.PassedOver;
        Assert.Equal(expected, over.Count);
        Assert.All(over, p => Assert.Equal((1, 2), (p.At.Line, p.At.Column)));
    }

    [Theory]
    [InlineData("Data/Data.sqlproj", "  <Project Path=\"Data/Data.sqlproj\">\n    <Build />\n  </Project>\n")]
    [InlineData("Data/Data.csproj", "  <Project Path=\"Data/Data.csproj\" />\n")]
    [InlineData("Data/Data.shproj", "  <Project Path=\"Data/Data.shproj\" />\n")]
    public void A_project_added_says_that_it_is_built_where_it_has_to(string project, string written)
    {
        string solution = Path.Combine(folder, "Shop.slnx");
        File.WriteAllText(solution, "<Solution>\n</Solution>\n");
        Assert.Null(SolutionEdits.AddProject(solution, null, Path.Combine([folder, .. project.Split('/')])));
        Assert.Equal($"<Solution>\n{written}</Solution>\n", File.ReadAllText(solution));
        Assert.Empty(SolutionModel.Load(solution)!.PassedOver);
    }

    [Fact]
    public void A_project_there_is_said_to_be_built_with_the_rest_of_its_entry_as_it_was()
    {
        string solution = Path.Combine(folder, "Shop.slnx");
        File.WriteAllText(solution, "<Solution>\n  <Project Path=\"Data/Data.sqlproj\" />\n  <Project Path=\"More/More.sqlproj\">\n    <BuildDependency Project=\"Data/Data.sqlproj\" />\n  </Project>\n</Solution>\n");
        foreach (string project in (string[])["Data/Data.sqlproj", "More/More.sqlproj", "More/More.sqlproj"])
        {
            Assert.Null(SolutionEdits.BuildProject(solution, Path.Combine([folder, .. project.Split('/')])));
        }
        Assert.Equal("<Solution>\n  <Project Path=\"Data/Data.sqlproj\">\n    <Build />\n  </Project>\n  <Project Path=\"More/More.sqlproj\">\n    <BuildDependency Project=\"Data/Data.sqlproj\" />\n    <Build />\n  </Project>\n</Solution>\n",
            File.ReadAllText(solution));
        Assert.Empty(SolutionModel.Load(solution)!.PassedOver);
    }
}
