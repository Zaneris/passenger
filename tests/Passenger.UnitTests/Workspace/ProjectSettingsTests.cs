using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What a project's Properties writes: every setting its own line and nothing else of the file, taken out again to the
/// file as it was; a line under a condition never written over, nor put out of force; and the frameworks it offers.</summary>
public sealed class ProjectSettingsTests
{
    private const string Plain = "<Project Sdk=\"Microsoft.NET.Sdk\">\n\n  <!-- What it builds for. -->\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework> <!-- kept -->\n  </PropertyGroup>\n\n"
        + "  <ItemGroup>\n    <PackageReference Include=\"A\" Version=\"1.0.0\" />\n  </ItemGroup>\n\n</Project>\n";

    /// <summary>A project file of each shape people write.</summary>
    private static readonly (string Shape, string Text)[] Files =
    [
        ("two spaces and line feeds", Plain),
        ("Windows' line ends", Plain.Replace("\n", "\r\n", StringComparison.Ordinal)),
        ("tabs", Plain.Replace("  ", "\t", StringComparison.Ordinal)),
        ("four spaces and no line end after it", Plain.Replace("  ", "    ", StringComparison.Ordinal).TrimEnd()),
        ("no property group", "<Project Sdk=\"Microsoft.NET.Sdk\">\n\n  <ItemGroup>\n    <Compile Remove=\"Old/**\" />\n  </ItemGroup>\n\n</Project>\n"),
        ("nothing in it", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n"),
        ("an empty group before one under a condition", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup />\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Optimize>true</Optimize>\n  </PropertyGroup>\n</Project>\n"),
        ("its groups on one line", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><OutDir>out</OutDir></PropertyGroup></Project>"),
    ];

    private static IEnumerable<ProjectSetting> Every => ((string[])["A.csproj", "A.vbproj", "A.fsproj"]).SelectMany(p => ProjectSettings.Of(p, multiTargeted: false).Concat(ProjectSettings.Of(p, multiTargeted: true))).DistinctBy(s => s.Name);

    [Fact]
    public void Every_setting_writes_only_its_own_line_and_default_takes_it_out_to_the_file_as_it_was() =>
        Cases.Each(from file in Files from setting in Every select (file.Shape, file.Text, setting.Name), row =>
        {
            const string First = "a & b";
            string start = Written(row.Text, new PropertyChange(row.Name, null));
            string set = Written(start, new PropertyChange(row.Name, First));
            string line = $"<{row.Name}>a &amp; b</{row.Name}>";
            Assert.Equal(1, set.Split(line).Length - 1);
            Assert.True(OnlyAdded(start, set), $"More than its own line changed:\n{set}");
            Assert.True(!row.Text.Contains("\r\n", StringComparison.Ordinal) || !set.Replace("\r\n", string.Empty, StringComparison.Ordinal).Contains('\n'), "A line ends otherwise than the file's others");

            string changed = Written(set, new PropertyChange(row.Name, "c"));
            Assert.Equal(set.Replace(line, $"<{row.Name}>c</{row.Name}>", StringComparison.Ordinal), changed);
            Assert.Equal(start, Written(changed, new PropertyChange(row.Name, null)));
        }, row => $"{row.Name} in {row.Shape}");

    [Fact]
    public void A_line_under_a_condition_stays_as_it_is_and_in_force() =>
        Cases.Each<(string Case, string Before, string After)>(
        [
            ("after it in the same group",
                "  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable Condition=\"'$(Configuration)' == 'Release'\">enable</Nullable>\n  </PropertyGroup>\n",
                "  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>disable</Nullable>\n    <Nullable Condition=\"'$(Configuration)' == 'Release'\">enable</Nullable>\n  </PropertyGroup>\n"),
            ("in a group of its condition after a plain one",
                "  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n",
                "  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>disable</Nullable>\n  </PropertyGroup>\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n"),
            ("in a group of its condition before any plain one",
                "  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n",
                "  <PropertyGroup>\n    <Nullable>disable</Nullable>\n  </PropertyGroup>\n\n  <PropertyGroup Condition=\"'$(Configuration)' == 'Release'\">\n    <Nullable>enable</Nullable>\n  </PropertyGroup>\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n"),
            ("beside a plain line, which alone changes, the spaces in it kept",
                "  <PropertyGroup>\n    <Nullable> enable </Nullable>\n    <Nullable Condition=\"'$(X)' == 'y'\">warnings</Nullable>\n  </PropertyGroup>\n",
                "  <PropertyGroup>\n    <Nullable> disable </Nullable>\n    <Nullable Condition=\"'$(X)' == 'y'\">warnings</Nullable>\n  </PropertyGroup>\n"),
            ("two plain lines, of which the last is in force",
                "  <PropertyGroup>\n    <nullable>enable</nullable>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Nullable>warnings</Nullable>\n  </PropertyGroup>\n",
                "  <PropertyGroup>\n    <nullable>enable</nullable>\n  </PropertyGroup>\n  <PropertyGroup>\n    <Nullable>disable</Nullable>\n  </PropertyGroup>\n"),
        ], row => Assert.Equal(Project(row.After), Written(Project(row.Before), new PropertyChange(MSBuildNames.Nullable, "disable"))), row => row.Case);

    [Fact]
    public void A_projects_lines_are_told_with_their_conditions_and_whether_each_is_a_plain_value()
    {
        string text = Project("  <PropertyGroup Condition=\"'$(A)' == 'a'\">\n    <Version Condition=\"'$(B)' == 'b'\">1.0</Version>\n  </PropertyGroup>\n  <PropertyGroup>\n    <version>$(Prefix)-beta</version>\n"
            + "    <Version>1<!-- why -->.2</Version>\n    <Version>2.0</Version>\n    <!-- <Version>9</Version> -->\n  </PropertyGroup>\n  <Target Name=\"T\">\n    <PropertyGroup>\n      <Version>3.0</Version>\n    </PropertyGroup>\n  </Target>\n");
        Assert.Equal(
        [
            new PropertyLine(MSBuildNames.Version, 3, "1.0", "'$(A)' == 'a' And '$(B)' == 'b'", true),
            new PropertyLine(MSBuildNames.Version, 6, "$(Prefix)-beta", null, false),
            new PropertyLine(MSBuildNames.Version, 7, "1.2", null, false),
            new PropertyLine(MSBuildNames.Version, 8, "2.0", null, true),
        ], ProjectEdits.PropertyLines(text, [MSBuildNames.Version]));
    }

    [Fact]
    public void The_frameworks_offered_are_the_projects_own_and_the_installed_ones_its_sdk_builds_on_its_platforms() =>
        Cases.Each<(string Case, string[] Own, string[] Runtimes, string[] Offered)>(
        [
            ("its own though its runtime is gone", ["net8.0"], ["11.0.1", "10.0.16", "10.0.2"], ["net8.0", "net11.0", "net10.0"]),
            ("a runtime the SDK doesn't build for left out", ["net10.0"], ["12.0.0-preview.1.2", "10.0.16"], ["net10.0"]),
            ("a preview of one it does", ["net10.0"], ["11.0.0-rc.1.2", "10.0.16"], ["net10.0", "net11.0"]),
            ("its platform kept", ["net10.0-windows10.0.19041.0"], ["11.0.1", "10.0.16"], ["net10.0-windows10.0.19041.0", "net11.0-windows10.0.19041.0", "net10.0-windows10.0.19041.0"]),
            ("each of several platforms", ["net10.0", "net10.0-android"], ["11.0.1"], ["net10.0", "net10.0-android", "net11.0", "net11.0-android"]),
        ], row => Assert.Equal(row.Offered.Distinct(), ProjectSettings.Offered(row.Own, ["net11.0", "net10.0", "net9.0", "net8.0", "netstandard2.0", "net48"], row.Runtimes)), row => row.Case);

    [Fact]
    public void A_project_has_the_settings_its_language_knows() =>
        Cases.Each<(string Project, bool Nullable, bool Strict, bool Unsafe)>([("A.csproj", true, false, true), ("A.vbproj", false, true, false), ("A.fsproj", true, false, false)], row =>
        {
            string[] names = [.. ProjectSettings.Of(row.Project, multiTargeted: false).Select(s => s.Name)];
            Assert.Equal((row.Nullable, row.Strict, row.Unsafe), (names.Contains(MSBuildNames.Nullable), names.Contains(MSBuildNames.OptionStrict), names.Contains(MSBuildNames.AllowUnsafeBlocks)));
        });

    [Fact]
    public void The_assemblies_a_project_opens_its_internals_to_are_read_of_its_items()
    {
        string text = Project("  <ItemGroup>\n    <InternalsVisibleTo Include=\"Shop.Tests; Shop\" />\n    <InternalsVisibleTo Include=\"Signed, PublicKey=00\" />\n    <!-- <InternalsVisibleTo Include=\"Gone\" /> -->\n  </ItemGroup>\n");
        Assert.Equal(["Shop.Tests", "Shop", "Signed"], ProjectEdits.Friends(text));
    }

    private static string Project(string inside) => $"<Project Sdk=\"Microsoft.NET.Sdk\">\n{inside}</Project>\n";

    private static string Written(string text, PropertyChange change)
    {
        (string? written, Words? problem) = ProjectEdits.WithProperties(text, "A.csproj", [change]);
        Assert.True(problem is null, $"The change was refused: {problem?.English}");
        return written!;
    }

    /// <summary>Whether one stretch put into a text is all another has more than it.</summary>
    private static bool OnlyAdded(string before, string after)
    {
        int head = before.Zip(after).TakeWhile(p => p.First == p.Second).Count();
        return after.Length > before.Length && after.EndsWith(before[head..], StringComparison.Ordinal);
    }
}
