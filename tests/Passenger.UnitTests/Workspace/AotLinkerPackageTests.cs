using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>Which apps the package that links native AOT on Windows is offered to.</summary>
public sealed class AotLinkerPackageTests
{
    [Fact]
    public void It_links_apps_of_dotnet_10_and_newer_for_the_processors_it_has_a_linker_for() => Cases.Each<(string Framework, string Runtime, bool Links)>(
    [
        ("net10.0", "win-x64", true),
        ("net11.0", "win-arm64", true),
        ("net11.0-windows10.0.19041.0", "win-x64", true),
        ("net9.0", "win-x64", false),
        ("net11.0", "win-x86", false),
        ("net11.0", "linux-x64", false),
        ("net9.0", "win-arm64", false),
        ("net48", "win-x64", false),
        (string.Empty, "win-x64", false),
    ], row => Assert.Equal(row.Links, AotLinkerPackage.Links(row.Framework, row.Runtime)));

    [Fact]
    public void A_project_has_it_once_it_names_it_however_the_name_is_cased()
    {
        Assert.False(AotLinkerPackage.IsIn(Naming("Avalonia")));
        Assert.True(AotLinkerPackage.IsIn(Naming("Avalonia", "passenger.aotlinker")));
        Assert.Matches(@"^\d+\.\d+\.\d+", AotLinkerPackage.Version);
    }

    private static ProjectModel Naming(params string[] packages) => ProjectModel.From("/shop/Labels.csproj", new EvaluatedProject
    {
        Path = "/shop/Labels.csproj",
        TargetFrameworks = ["net11.0"],
        Dependencies = [new FrameworkDependencies(null, [.. packages.Select(p => new PackageDependency(p, "1.0.0", false))], [])],
    });
}
