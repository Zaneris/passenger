using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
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

    /// <summary>A package's folder holding its VSTest adapter for .NET Framework 4.8, laid out as each framework's own packages
    /// are: a folder a framework, one for none (MSTest 2's _common), or lib itself (NUnit 2's).</summary>
    [Fact]
    public void The_adapter_a_package_brings_is_found_for_the_framework_however_the_package_is_laid_out() => Cases.Each<(string Package, string[] Files, string? Found)>(
    [
        ("MSTest.TestAdapter 2", ["build/_common/Microsoft.VisualStudio.TestPlatform.MSTest.TestAdapter.dll", "build/net46/Microsoft.VisualStudio.TestPlatform.MSTestAdapter.PlatformServices.dll"], "build/_common"),
        ("MSTest.TestAdapter 3", ["buildTransitive/net462/Microsoft.VisualStudio.TestPlatform.MSTest.TestAdapter.dll", "buildTransitive/net8.0/Microsoft.VisualStudio.TestPlatform.MSTest.TestAdapter.dll"],
            "buildTransitive/net462"),
        ("NUnit3TestAdapter", ["build/net35/NUnit3.TestAdapter.dll", "build/netcoreapp3.1/NUnit3.TestAdapter.dll"], "build/net35"),
        ("NUnitTestAdapter", ["lib/NUnit.VisualStudio.TestAdapter.dll"], "lib"),
        ("xunit.runner.visualstudio", ["build/net8.0/xunit.runner.visualstudio.testadapter.dll", "build/net472/xunit.runner.visualstudio.testadapter.dll"], "build/net472"),
        ("one for .NET alone", ["build/net8.0/Some.TestAdapter.dll"], null),
        ("NUnit", ["lib/net462/nunit.framework.dll"], null),
    ], row =>
    {
        string package = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);
        try
        {
            foreach (string file in row.Files)
            {
                string at = Path.Combine(package, file);
                Directory.CreateDirectory(Path.GetDirectoryName(at)!);
                File.WriteAllText(at, string.Empty);
            }
            Assert.Equal(row.Found, PackagesFolders.AdapterIn(package, "net48") is { } found ? PathNames.Relative(found, package) : null);
        }
        finally
        {
            Directory.Delete(package, recursive: true);
        }
    });

    [Fact]
    public void A_list_names_its_framework_and_the_adapter_of_that_frameworks_version() => Cases.Each<(string Id, string Version, string? Framework, string? Adapter)>(
    [
        ("NUnit", "2.6.4", "NUnit", "NUnitTestAdapter"),
        ("NUnit", "3.14.0", "NUnit", "NUnit3TestAdapter"),
        ("NUnit", "4.6.1", "NUnit", "NUnit3TestAdapter"),
        ("xunit", "1.9.2", "xUnit v2", "xunit.runner.visualstudio"),
        ("xunit", "2.9.3", "xUnit v2", "xunit.runner.visualstudio"),
        ("MSTest.TestFramework", "1.4.0", "MSTest", "MSTest.TestAdapter"),
        ("Newtonsoft.Json", "13.0.4", null, null),
    ], row =>
    {
        (TestFramework Framework, ClassicPackage Package)? listed = TestFrameworks.Listed([new ClassicPackage("Moq", "4.2.0", false), new ClassicPackage(row.Id, row.Version, false)]);
        Assert.Equal((row.Framework, row.Adapter), (listed?.Framework.Name, listed?.Framework.AdapterOf(listed.Value.Package.Version)));
    });
}
