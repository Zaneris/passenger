using Passenger.App.Run;
using Passenger.Text;

namespace Passenger.UnitTests.Run;

/// <summary>Where a build's line puts its problem: a file only where its origin is one (a place, a folder or an extension),
/// a tool's origin ("CSC", "EXEC", "MSBUILD") naming no file but the project the line ends with, and a multi-targeted
/// project's inner build's framework where the line names one.</summary>
public class BuildOutputTests
{
    [Fact]
    public void A_builds_problem_is_its_file_and_place_else_its_projects() => Cases.All(
        ("a tools problem names no file and is the projects", () => Cases.Each<(string, string)>(
        [
            ("CSC : error CS5001: Program does not contain a static 'Main' method suitable for an entry point [/src/App/App.csproj]", "CS5001"),
            ("MSBUILD : error MSB1009: Project file does not exist. [/src/App/App.csproj]", "MSB1009"),
        ], row => A_tools_problem_names_no_file_and_is_the_projects(row.Item1, row.Item2))),
        ("a files problem keeps its file and place", () => Cases.Each<(string, string, int, int)>(
        [
            ("/src/App/Program.cs(3,9): error CS1002: ; expected [/src/App/App.csproj]", "/src/App/Program.cs", 2, 8),
            ("/src/Shop/Stored Procedures/GetOrder.sql(3,22): Build warning SQL71502: Procedure: [dbo].[GetOrder] has an unresolved reference to object [dbo].[NoTable]. [/src/Shop/Shop.sqlproj]", "/src/Shop/Stored Procedures/GetOrder.sql", 2, 21),
            ("Dockerfile(4): warning DL3008: Pin versions [/src/App/App.csproj]", "Dockerfile", 3, 0),
            ("App.csproj : warning NU1603: App depends on Lib (>= 1.0.0) [/src/App/App.csproj]", "App.csproj", 0, 0),
        ], row => A_files_problem_keeps_its_file_and_place(row.Item1, row.Item2, row.Item3, row.Item4))),
        ("a message of many lines is one problem from its first words and two problems of one code are two", A_message_of_many_lines_is_one_problem_from_its_first_words_and_two_problems_of_one_code_are_two),
        ("an error without a code is a problem where a project follows it", An_error_without_a_code_is_a_problem_where_a_project_follows_it),
        ("a problem of a multi targeted projects inner build is its projects and names that framework", A_problem_of_a_multi_targeted_projects_inner_build_is_its_projects_and_names_that_framework));

    /// <summary>#3655: Aspire's ASPIRE009 begins with empty lines, and its text is indented no further than any problem's; NuGet
    /// says one code of two packages at one project, one right after the other.</summary>
    private void A_message_of_many_lines_is_one_problem_from_its_first_words_and_two_problems_of_one_code_are_two()
    {
        const string at = "/src/Host/Host.csproj : error";
        const string of = " [/src/Host/Host.csproj]";
        string[] lines = [$"{at} ASPIRE009: {of}", $"{at} ASPIRE009:{of}", $"{at} ASPIRE009: The workload is gone.{of}", $"{at} ASPIRE009: Use the SDK.{of}", $"{at} ASPIRE009: {of}", $"{at} ASPIRE009: Or remove it.{of}",
            $"{at} NU1101: Unable to find package A.{of}", $"{at} NU1101: Unable to find package B.{of}", "Build FAILED."];
        Assert.Equal([("ASPIRE009", "The workload is gone.\nUse the SDK.\n\nOr remove it."), ("NU1101", "Unable to find package A."), ("NU1101", "Unable to find package B.")],
            ProblemReader.All(lines).Select(p => (p.Code, p.Message)));
        Assert.Equal([false, false, true, true, false, true], lines.Take(6).Select(l => BuildOutput.SaysError(l)));
        Assert.All(lines.Take(6), l => Assert.Equal(("Host", ProblemSeverity.Error), (BuildOutput.Parse(l)?.Project, BuildOutput.SeverityOf(l).GetValueOrDefault())));
    }

    /// <summary>#3849: a task's own failure (NuGet's restore) has no code, and a failed build was said to have no errors. What a program prints of
    /// an error of its own is none of the build's.</summary>
    private void An_error_without_a_code_is_a_problem_where_a_project_follows_it()
    {
        Problem? problem = BuildOutput.Parse(@"/sdk/NuGet.targets(200,5): error : Cannot create a file when that file already exists. [/src/App/App.csproj]");
        Assert.NotNull(problem);
        Assert.Equal((ProblemSeverity.Error, "Cannot create a file when that file already exists.", "App", new TextPosition(199, 4)), (problem.Severity, problem.Message, problem.Project, problem.Position));
        Assert.EndsWith("NuGet.targets", problem.Path, StringComparison.Ordinal);
        Assert.True(string.IsNullOrEmpty(problem.Code), $"The error was given the code {problem.Code}, which its line has not");
        Assert.All(["request 12: error : no such order", "error: no such order [12]", "Shop: warning: low stock", "12:03 error : none [again]"], line => Assert.Null(BuildOutput.Parse(line)));
    }

    private void A_tools_problem_names_no_file_and_is_the_projects(string line, string code)
    {
        Problem? problem = BuildOutput.Parse(line);
        Assert.NotNull(problem);
        Assert.True(problem.Path is null, $"The tool's name was taken as the file {problem.Path}, which Go to would open and an agent would be sent to.");
        Assert.Equal(code, problem.Code);
        Assert.Equal("App", problem.Project);
        Assert.Equal("App", problem.Where);
    }

    private void A_files_problem_keeps_its_file_and_place(string line, string path, int lineNumber, int column)
    {
        Problem? problem = BuildOutput.Parse(line);
        Assert.NotNull(problem);
        Assert.EndsWith(path, problem.Path);
        Assert.Equal(new TextPosition(lineNumber, column), problem.Position);
    }

    private void A_problem_of_a_multi_targeted_projects_inner_build_is_its_projects_and_names_that_framework()
    {
        Problem? problem = BuildOutput.Parse("/src/App/MainWindow.axaml(9,5): error AVLN2000: Unable to resolve property Note [/src/App/App.csproj::TargetFramework=net10.0]");
        Assert.NotNull(problem);
        Assert.Equal(("App", "net10.0"), (problem.Project, problem.Framework));
        Assert.Equal("Unable to resolve property Note", problem.Message);
        Assert.True(BuildOutput.Parse("/src/App/Program.cs(3,9): error CS1002: ; expected [/src/App/App.csproj]") is { Framework: null },
            "A build of one framework's problem was said to be of an inner build's framework");
    }
}
