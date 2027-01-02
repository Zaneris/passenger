using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Why a project that could move to modern .NET stays: each is told of the project that keeps it by what that is to it, never by
/// a relation the two don't have.</summary>
public class StayingProjectTests
{
    private static string At(string name) => Path.Combine(Path.GetTempPath(), name, name + ".csproj");

    /// <summary>Who uses whom: Web, which stays, uses Data, as Report does; a window uses Stock and its controls, and Report uses Stock.</summary>
    private static IEnumerable<string> Uses(string project) => (Path.GetFileNameWithoutExtension(project) switch
    {
        "Report" => (string[])["Data", "Stock"],
        "Window" => ["Stock", "Controls"],
        "Data" => ["Common"],
        _ => [],
    }).Select(At);

    private static Words Why(string project, bool uses = true) => StayingProject.Why(At(project), [new StayingProject("Web", At("Data"), uses)], Uses);

    [Fact]
    public void Each_project_is_told_what_the_one_that_stays_is_to_it() => Cases.All(
        ("the one it uses", () => Assert.Equal(ConversionWords.ModernUsedBy("Web"), Why("Data"))),
        ("one that uses it", () => Assert.Equal(ConversionWords.ModernUses("Web"), Why("Data", uses: false))),
        ("one that uses a library it uses", () => Assert.Equal(ConversionWords.ModernShares(project: "Web", library: "Data"), Why("Report"))),
        ("one joined to that library through others alone", () => Assert.Equal(ConversionWords.ModernJoined(library: "Data", project: "Web"), Why("Controls"))),
        ("a library of that library's", () => Assert.Equal(ConversionWords.ModernJoined(library: "Data", project: "Web"), Why("Common"))),
        ("one joined to a project that uses it", () => Assert.Equal(ConversionWords.ModernJoinedUser(library: "Data", project: "Web"), Why("Report", uses: false))));

    [Fact]
    public void Projects_that_use_each_other_end_the_look() =>
        Assert.Equal(ConversionWords.ModernJoined(library: "Data", project: "Web"), StayingProject.Why(At("A"), [new StayingProject("Web", At("Data"), true)], p => [At(p == At("A") ? "B" : "A")]));
}
