using System.Xml.Linq;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.UnitTests.Packages;

/// <summary>packages.config's packages: the project their restore is made by, the names NuGet's cache keeps them under, the
/// folder a project's own references lead to, and what is read out of a restore that failed.</summary>
public class PackagesFoldersTests
{
    [Fact]
    public void A_version_is_the_one_nugets_cache_names_its_folder_by() => Cases.Each<(string Written, string Normal)>(
    [
        ("1.0", "1.0.0"),
        ("5", "5.0.0"),
        ("1.2.3", "1.2.3"),
        ("1.2.3.0", "1.2.3"),
        ("1.2.3.4", "1.2.3.4"),
        ("4.08.0010", "4.8.10"),
        ("3.0.0-beta1", "3.0.0-beta1"),
        ("2.0-rc.1+build.5", "2.0.0-rc.1"),
    ], row => Assert.Equal(row.Normal, PackagesFolders.Normal(row.Written)), row => row.Written);

    /// <summary>Each package is downloaded at its one version, two versions of one named together as NuGet asks, and none is
    /// referenced, so nothing of theirs is resolved or run.</summary>
    [Fact]
    public void The_project_restored_downloads_each_package_at_its_version_and_references_none()
    {
        XElement project = XElement.Parse(PackagesFolders.ProjectFor([new("One", "1.0", false), new("Two", "2.0.0", true), new("one", "1.1", false)], "/work/a;b"));
        Assert.Equal([("One", "[1.0];[1.1]"), ("Two", "[2.0.0]")], project.Descendants("PackageDownload").Select(d => ((string)d.Attribute("Include")!, (string)d.Attribute("Version")!)));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Equal(PropertySwitch.Escaped("/work/a;b"), project.Descendants("RestoreRootConfigDirectory").Single().Value);
    }

    [Fact]
    public void The_packages_folder_is_the_one_the_projects_own_references_lead_to()
    {
        string folder = Path.Combine(Path.GetTempPath(), "sln", "src", "App");
        ClassicPackage[] listed = [new("Some.Lib", "1.2.3", false)];
        Assert.Equal(PathNames.Canonical(Path.Combine(Path.GetTempPath(), "sln", "lib")),
            PackagesFolders.LedTo(folder, "<HintPath>..\\..\\packages\\Other.1.0.0\\lib\\net45\\Other.dll</HintPath><HintPath>..\\..\\lib\\some.lib.1.2.3\\lib\\net45\\Some.Lib.dll</HintPath>", listed));
        Assert.Null(PackagesFolders.LedTo(folder, "<HintPath>..\\..\\lib\\Some.Lib.1.2.4\\lib\\Some.Lib.dll</HintPath>", listed));
    }

    [Fact]
    public void Each_project_is_told_nugets_error_of_a_package_of_its_own()
    {
        const string output = """
              Determining projects to restore...
            /state/cache/packages.csproj : error NU1101: Unable to find package Gone. No packages exist with this id in source(s): here [/state/cache/packages.csproj]
            /state/cache/packages.csproj : error NU1102: Unable to find package Old with version (= 1.0.0) [/state/cache/packages.csproj]
            /state/cache/packages.csproj : error NU1101: Unable to find package Gone. No packages exist with this id in source(s): here [/state/cache/packages.csproj]
              Failed to restore.
            """;
        IReadOnlyList<string> errors = PackagesFolders.ErrorsOf(output);
        Assert.Equal(["Unable to find package Gone. No packages exist with this id in source(s): here", "Unable to find package Old with version (= 1.0.0)"], errors);
        PackagesRestored came = new([.. errors.Select(Words.Verbatim)], []);
        Assert.Equal(NuGetWords.PackagesUnrestored("packages", Words.Verbatim(errors[1])).English, came.WhyFor(new UnrestoredPackages("/a/A.csproj", "/packages", [new("Old", "1.0.0", false)])).English);
        Assert.Equal(NuGetWords.PackagesUnrestored("packages", Words.Verbatim(errors[0])).English, came.WhyFor(new UnrestoredPackages("/b/B.csproj", "/packages", [new("Other", "1.0.0", false)])).English);
    }
}
