using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A file of code several projects of a step compile, each with fixes of its own.</summary>
public sealed class PlannedWriteTests
{
    private const string Code = "Start(a);Start(b);";

    [Fact]
    public void A_file_several_projects_fix_has_what_each_fixes_once()
    {
        CodeFix first = new("start", 5, 3, "(x)"), second = new("start", 14, 3, "(y)"), mark = new("mark", 0, 0, "[M]"), whole = new("mark", 0, 0, "[System.M]"), across = new("other", 4, 3, "!");
        SolutionPlan plan = new(
        [
            Project("/one/One.csproj", first, mark),
            // The mark named in full, as its usings don't bring it, and a change across one made already, which can't be made too.
            Project("/two/Two.csproj", first, second, whole, across),
            Project("/three/Three.csproj"),
        ]);
        IEnumerable<string?> written = plan.Projects.SelectMany(p => p.Writes).Select(w => w.After);
        Assert.Equal(["[System.M]Start(x);Start(y);", "[System.M]Start(x);Start(y);", "alone"], written);
    }

    private static ProjectPlan Project(string path, params CodeFix[] fixes) => new(path)
    {
        Writes = [fixes.Length == 0 ? new PlannedWrite("/three/Three.csproj", "was", "alone") : PlannedWrite.Fixed("/common/Pages.cs", Code, fixes)],
    };
}
