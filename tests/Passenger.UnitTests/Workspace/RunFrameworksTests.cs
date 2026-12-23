using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Which of a project's target frameworks Passenger starts, debugs and previews, whichever its code is read in:
/// .NET's, the first of them where none is named, wherever .NET Framework's stands among them.</summary>
public sealed class RunFrameworksTests
{
    [Fact]
    public void Dotnets_first_framework_is_what_runs_whichever_the_code_is_read_in() => Cases.Each<(string[] Targets, string? Read, string? Runs)>(
    [
        (["net48", "net8.0", "net10.0"], null, "net8.0"),
        (["net48", "net8.0", "net10.0"], "net48", "net8.0"),
        (["net48", "net8.0", "net10.0"], "net10.0", "net10.0"),
        (["net10.0", "net48"], "NET48", "net10.0"),
        (["net472", "net48"], "net48", "net472"),
        (["net48"], null, "net48"),
        ([], null, null),
    ], row =>
    {
        ProjectModel project = Of(row.Targets);
        Assert.Equal(row.Runs, project.RunFor(row.Read) ?? project.RunFramework);
    });

    [Fact]
    public void A_net_framework_target_is_named_to_run_on_windows_alone_and_never_what_runs_unnamed_beside_dotnets()
    {
        ProjectModel project = Of("net48", "net8.0", "net10.0");
        string[] here = OperatingSystem.IsWindows() ? ["net48", "net8.0", "net10.0"] : ["net8.0", "net10.0"];
        Assert.Equal(here, project.RunFrameworks);
        Assert.Null(project.NetFrameworkOf());
        Assert.Null(project.RunsOnlyOnWindows());
        Assert.Equal("net48", project.NetFrameworkOf("net48"));
        Assert.Equal(OperatingSystem.IsWindows(), project.RunsOnlyOnWindows("net48") is null);
    }

    private static ProjectModel Of(params string[] frameworks) => new("/shop/Labels.csproj", "Labels", "Exe", frameworks, [], [], true);
}
