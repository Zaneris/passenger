using System.Text.Json;
using System.Xml.Linq;
using Passenger.Packages;

namespace Passenger.UnitTests.Packages;

/// <summary>A package version's license, project page, release notes and dependencies, as its nuspec or a feed's catalog
/// entry states them, and which of its dependency groups a solution's frameworks take.</summary>
public class PackageDetailsTests
{
    private static XElement Metadata(string inside) =>
        XElement.Parse($"""<metadata xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">{inside}</metadata>""");

    [Fact]
    public void A_versions_details_are_read_as_its_metadata_states_them_and_its_groups_as_a_solutions_frameworks_take_them() => Cases.All(
        ("a nuspec's license expression, project page, release notes and groups are read as written", () =>
        {
            PackageDetails read = PackageDetails.FromNuspec(Metadata("""
                <license type="expression">MIT OR Apache-2.0</license><licenseUrl>https://licenses.nuget.org/MIT</licenseUrl>
                <projectUrl> https://passenger.invalid/rich </projectUrl><releaseNotes>Faster reads.</releaseNotes>
                <dependencies><group targetFramework="net8.0"><dependency id="A" version="1.0.0" /></group><group targetFramework=".NETStandard2.0" /></dependencies>
                """));
            Assert.True(read.License is { Expression: "MIT OR Apache-2.0", File: null, Page: null } && read.ProjectPage?.AbsoluteUri == "https://passenger.invalid/rich"
                && read is { ReleaseNotes: "Faster reads.", ReleaseNotesPage: null, StatesNothing: false }, $"The nuspec reads as {read}");
            Assert.Equal(["net8.0", "netstandard2.0"], read.Dependencies.Groups.Select(DependencyGroups.ShortName));
        }),
        ("a license file is named, a license page kept only where nothing else is and only https, as every page", () =>
        {
            Assert.Equal(new PackageLicense(null, "LICENSE.txt", null), PackageDetails.FromNuspec(Metadata("""<license type="file">LICENSE.txt</license><licenseUrl>https://aka.ms/deprecateLicenseUrl</licenseUrl>""")).License);
            Assert.Equal("https://passenger.invalid/license", PackageDetails.FromNuspec(Metadata("<licenseUrl>https://passenger.invalid/license</licenseUrl>")).License?.Page?.AbsoluteUri);
            PackageDetails plain = PackageDetails.FromNuspec(Metadata("<licenseUrl>http://passenger.invalid/license</licenseUrl><projectUrl>ftp://passenger.invalid</projectUrl><releaseNotes>https://passenger.invalid/notes</releaseNotes>"));
            Assert.True(plain is { License: null, ProjectPage: null } && plain.ReleaseNotesPage?.AbsoluteUri == "https://passenger.invalid/notes", $"Insecure pages read as {plain}");
            Assert.True(PackageDetails.FromNuspec(Metadata("<id>Plain</id>")).StatesNothing, "A nuspec stating nothing states something");
        }),
        ("a catalog entry is read as a nuspec is", () =>
        {
            PackageDetails read = PackageDetails.FromCatalogEntry(JsonElement.Parse("""
                { "licenseExpression": "MIT", "licenseUrl": "https://licenses.nuget.org/MIT", "projectUrl": "https://passenger.invalid",
                  "dependencyGroups": [ { "targetFramework": "net8.0", "dependencies": [ { "id": "A", "range": "[1.0.0, )" } ] } ] }
                """));
            Assert.True(read.License?.Expression == "MIT" && read.License.Page is null && read.ProjectPage is not null && read.Dependencies.RangeOf("A") == "[1.0.0, )", $"The entry reads as {read}");
        }),
        ("the groups a solution's frameworks take are the nearest each can reference, a group of no framework for any", () =>
        {
            PackageDependencies groups = new([new("net8.0", []), new(".NETStandard2.0", []), new("net462", [])]);
            Assert.Equal(["net8.0"], DependencyGroups.UsedBy(groups, ["net10.0", "net9.0"]).Select(DependencyGroups.ShortName));
            Assert.Equal(["net8.0", "netstandard2.0", "net462"], DependencyGroups.UsedBy(groups, ["net8.0", "netstandard2.1", "net48"]).Select(DependencyGroups.ShortName));
            Assert.Empty(DependencyGroups.UsedBy(groups, ["netstandard1.6"]));
            Assert.Single(DependencyGroups.UsedBy(new PackageDependencies([new(null, [])]), ["net10.0"]));
        }),
        ("a dependency's range is said in words", () => Cases.Each(
        [("[1.0.0, )", "1.0.0 or later"), ("1.0.0", "1.0.0 or later"), ("[2.1.0]", "2.1.0"), ("[1.0.0, 2.0.0)", "[1.0.0, 2.0.0)"), ("", "any version"), ("[1.0", "[1.0")],
        row => Assert.Equal(row.Item2, VersionRange.Said(row.Item1).English))));
}
