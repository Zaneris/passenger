using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A solution's own analyzer and generator project is stale where its build is older than what it compiles (its
/// C#, its project file, a project it references) or it has none, said with the projects loading it; one built since, and a
/// project referenced as an assembly alone, never is.</summary>
public sealed class AnalyzerBuildsTests
{
    /// <summary>A folder at the disk's top that is not there, which no link leads through, so its paths are canonical as written.</summary>
    private static readonly string Root = Path.GetFullPath("/analyzer-builds");

    private static readonly DateTime Built = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void An_analyzer_project_is_stale_only_where_its_build_is_older_than_what_it_compiles_or_missing() => Cases.Each(
    [
        ("built after every source", Built.AddMinutes(-5), Built, (DateTime?)Built, false, false),
        ("its own source changed since its build", Built.AddMinutes(5), Built.AddMinutes(-5), Built, true, false),
        ("a library it references changed since its build", Built.AddMinutes(-5), Built.AddMinutes(5), Built, true, false),
        ("never built", Built.AddMinutes(-5), Built.AddMinutes(-5), null, true, true),
    ], row =>
    {
        (_, DateTime source, DateTime library, DateTime? build, bool stale, bool unbuilt) = row;
        string gen = Path.Join(Root, "Gen", "Gen.csproj"), helper = Path.Join(Root, "Helper", "Helper.csproj"), app = Path.Join(Root, "App", "App.csproj");
        string output = Path.Join(Root, "Gen", "bin", "Gen.dll");
        Dictionary<string, DateTime?> written = new(StringComparer.Ordinal)
        {
            [gen] = Built.AddDays(-1), [Path.Join(Root, "Gen", "Made.cs")] = source, [helper] = Built.AddDays(-1),
            [Path.Join(Root, "Helper", "Help.cs")] = library, [output] = build,
        };
        ProjectModel[] projects =
        [
            Project(app, [], [gen], [gen], null),
            Project(gen, [Path.Join(Root, "Gen", "Made.cs")], [helper], [], output),
            Project(helper, [Path.Join(Root, "Helper", "Help.cs")], [], [], Path.Join(Root, "Helper", "bin", "Helper.dll")),
        ];
        IReadOnlyList<StaleAnalyzer> found = AnalyzerBuilds.Stale(projects, path => written.GetValueOrDefault(path));
        (string Project, bool Unbuilt, string User)[] expected = stale ? [(gen, unbuilt, app)] : [];
        Assert.Equal(expected, found.Select(s => (s.Project.Path, s.Unbuilt, Assert.Single(s.Users).Path)));
        // Referenced as an assembly alone, the library is never said to be stale, however old its build.
        Assert.DoesNotContain(found, s => s.Project.Path == helper);
    }, row => row.Item1);

    private static ProjectModel Project(string path, string[] compiled, string[] references, string[] analyzers, string? output) =>
        ProjectModel.From(path, new EvaluatedProject
        {
            Path = path, OutputType = "Library", TargetFrameworks = ["net11.0"],
            Items = [.. compiled.Select(file => new EvaluatedItem(MSBuildNames.Compile, file))],
            Dependencies = [new FrameworkDependencies("net11.0", [], references) { AnalyzerProjects = analyzers, TargetPath = output }],
        });
}
