using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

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

    /// <summary>What has to say that it is built elsewhere too: before .NET 5 no framework names Windows, and the desktop a project uses does.</summary>
    [Fact]
    public void A_project_is_for_windows_by_its_framework_or_before_dotnet_5_by_the_desktop_it_uses() => Cases.Each<(string Framework, bool Desktop, bool IsForWindows)>(
    [
        ("netcoreapp3.1", true, true), ("netcoreapp3.1", false, false), ("net8.0-windows", false, true), ("net10.0-windows10.0.19041.0", true, true), ("net8.0", false, false),
    ], row => Assert.Equal(row.IsForWindows, (Of(row.Framework) with
    {
        Evaluated = new EvaluatedProject
        {
            Path = "Weights.csproj", TargetFrameworks = [row.Framework], Properties = new Dictionary<string, EvaluatedProperty>(),
            Dependencies = [new FrameworkDependencies(null, [], []) { FrameworkReferences = row.Desktop ? [FrameworkNames.WindowsForms] : [] }],
        },
    }).IsForWindows));

    /// <summary>A Windows Forms app off Windows: one that has the package, or can be given it, is said to run there, and one that names a
    /// build for Windows of its own is built for this system by a run alone, its project's own build as it says.</summary>
    [Fact]
    public void A_windows_forms_app_runs_off_windows_with_its_package_whatever_windows_build_its_project_names() =>
        Cases.Each<(string Framework, bool Package, string? Runtime, string? Processor, bool Runs, bool Lacks, string[] Given)>(
    [
        ("net11.0-windows", true, null, "AnyCPU", true, false, []),
        ("net11.0-windows", true, "win-x64", "x64", true, false, ["-p:RuntimeIdentifier=", "-p:SelfContained=false", "-p:PlatformTarget=AnyCPU"]),
        ("net11.0-windows", true, null, "x86", true, false, ["-p:PlatformTarget=AnyCPU"]),
        ("net11.0-windows", true, "linux-x64", null, true, false, []),
        ("net11.0-windows", false, "win-x64", null, true, true, []),
        ("net8.0-windows", false, null, null, false, false, []),
    ], row =>
    {
        Dictionary<string, EvaluatedProperty> properties = [];
        foreach ((string name, string? value) in new[] { (MSBuildNames.RuntimeIdentifier, row.Runtime), (MSBuildNames.PlatformTarget, row.Processor) })
        {
            if (value is not null)
            {
                properties[name] = new EvaluatedProperty(value, true);
            }
        }
        PackageDependency[] packages = row.Package ? [new PackageDependency(FormsPackage.Id, FormsPackage.Version, false)] : [];
        const string App = "/shop/Labels.csproj";
        ProjectModel project = ProjectModel.From(App, new EvaluatedProject
        {
            Path = App, OutputType = "WinExe", TargetFrameworks = [row.Framework], Properties = properties,
            Dependencies = [new FrameworkDependencies(null, packages, []) { FrameworkReferences = [FrameworkNames.WindowsForms] }],
        });
        bool elsewhere = !OperatingSystem.IsWindows();
        Assert.Equal(row.Runs || !elsewhere, project.RunsOnlyOnWindows() is null);
        Assert.Equal(row.Lacks && elsewhere, project.LacksFormsPackage());
        WorkspaceModel read = new("/shop", null, [project]);
        Assert.Empty(read.BuildArgumentsFor(App));
        Assert.Equal(elsewhere ? row.Given : [], (read with { RunsHere = started => started == App }).BuildArgumentsFor(App));
        Assert.Empty((read with { RunsHere = _ => false }).BuildArgumentsFor(App));
    });

    private static ProjectModel Of(params string[] frameworks) => new("/shop/Labels.csproj", "Labels", "Exe", frameworks, [], [], true);
}
