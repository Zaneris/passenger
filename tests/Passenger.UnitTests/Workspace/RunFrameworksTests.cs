using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Which of a project's target frameworks Passenger starts and debugs: the one chosen where this machine runs it, else
/// .NET's first, wherever .NET Framework's stands among them; and which its tools of .NET's alone take.</summary>
public sealed class RunFrameworksTests
{
    [Fact]
    public void The_framework_chosen_is_what_runs_where_this_machine_runs_it_and_dotnets_first_until_one_is() => Cases.Each<(string[] Targets, string? Chosen, string? OnWindows, string? Elsewhere, string? Dotnets)>(
    [
        (["net48", "net8.0", "net10.0"], null, "net8.0", "net8.0", "net8.0"),
        (["net48", "net8.0", "net10.0"], "net48", "net48", "net8.0", "net8.0"),
        (["net48", "net8.0", "net10.0"], "net10.0", "net10.0", "net10.0", "net10.0"),
        (["net10.0", "net48"], "NET48", "net48", "net10.0", "net10.0"),
        (["net8.0", "net10.0"], "net9.0", "net8.0", "net8.0", "net8.0"),
        (["net472", "net48"], "net48", "net48", "net472", "net472"),
        (["net48"], null, "net48", "net48", "net48"),
        ([], null, null, null, null),
    ], row =>
    {
        ProjectModel project = Of(row.Targets) with { ChosenFramework = row.Chosen };
        Assert.Equal(OperatingSystem.IsWindows() ? row.OnWindows : row.Elsewhere, project.RunFramework);
        Assert.Equal(row.Dotnets, project.DotnetFor(project.RunFramework));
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
