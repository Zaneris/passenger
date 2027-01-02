using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>A package's versions taken out of a Directory.Packages.props, and what below that file still names it, which keeps
/// them there.</summary>
public sealed class CentralVersionsGoneTests
{
    private const string Id = "Passenger.Sample";

    [Fact]
    public void A_packages_versions_go_every_one_and_every_other_character_stays() => Cases.Each<(string With, string? Without)>(
    [
        ("<Project>\r\n\r\n  <!-- a -->\r\n  <PackageVersion Include=\"Passenger.Sample\" Version=\"1.0.0\" />\r\n\r\n</Project>", "<Project>\r\n\r\n  <!-- a -->\r\n\r\n</Project>"),
        ("<Project>\n\t<PackageVersion Include=\"Other\" Version=\"1\"/>\n\t<PackageVersion Include=\"passenger.sample\">\n\t\t<Version>1</Version>\n\t</PackageVersion>\n</Project>\n", "<Project>\n\t<PackageVersion Include=\"Other\" Version=\"1\"/>\n</Project>\n"),
        // One for each framework, an Update under a condition: all go.
        ("<Project>\n<ItemGroup Condition=\"'$(TargetFramework)' == 'net10.0'\">\n<PackageVersion Include=\"Passenger.Sample\" Version=\"1\" />\n</ItemGroup>\n<ItemGroup>\n<PackageVersion Include=\"Passenger.Sample\" Version=\"2\" />\n"
            + "<PackageVersion Update=\"Passenger.Sample\" Version=\"3\" Condition=\"$(CI)\" />\n</ItemGroup>\n</Project>",
            "<Project>\n<ItemGroup Condition=\"'$(TargetFramework)' == 'net10.0'\">\n</ItemGroup>\n<ItemGroup>\n</ItemGroup>\n</Project>"),
        ("<Project><PackageVersion Include=\"Other; Passenger.Sample;More\" Version=\"1\" /></Project>", "<Project><PackageVersion Include=\"Other;More\" Version=\"1\" /></Project>"),
        ("<Project><PackageVersion Include=\"Passenger.Sample.More\" Version=\"1\" /><PackageReference Include=\"Passenger.Sample\" /></Project>", null),
        ("<Project><PackageVersion Include=\"Passenger.Sample\"", null),
    ], row => Assert.Equal(row.Without, ProjectEdits.WithoutPackageVersions(row.With, Id)));

    [Fact]
    public void What_below_the_versions_file_names_a_package_is_found_wherever_it_is_written() => Cases.Each<(string What, (string Path, string Text)[] Files, string? By, bool Unread)>(
    [
        ("a project left out", [("Tools/Tools.csproj", Reference("PackageReference"))], "Tools.csproj", false),
        ("a project under a hidden folder, in Visual Basic", [(".build/Build.vbproj", Reference("PackageReference"))], "Build.vbproj", false),
        ("a reference under a condition", [("App/App.csproj", $"<Project><ItemGroup Condition=\"false\"><PackageReference Include=\"Other;{Id.ToLowerInvariant()}\" /></ItemGroup></Project>")], "App.csproj", false),
        ("a Directory.Build.props", [("src/Directory.Build.props", Reference("PackageReference"))], "Directory.Build.props", false),
        ("the versions file's own global reference", [("Directory.Packages.props", Reference("GlobalPackageReference"))], "Directory.Packages.props", false),
        ("a targets file outside, imported", [("App/App.csproj", "<Project><Import Project=\"$(MSBuildThisFileDirectory)..\\..\\shared\\Common.targets\" /></Project>"), ("../shared/Common.targets", Reference("PackageReference"))], "Common.targets", false),
        ("a property a reference names", [("App/App.csproj", $"<Project><PropertyGroup><Mocks>{Id}</Mocks></PropertyGroup><ItemGroup><PackageReference Include=\"$(Mocks)\" /></ItemGroup></Project>")], "App.csproj", false),
        ("a file-based program", [("tools/clean.cs", $"#:package {Id}\nSystem.Console.WriteLine();\n")], "clean.cs", false),
        ("an import nothing finds, which may name it", [("App/App.csproj", "<Project><Import Project=\"$(Elsewhere)/Lost.targets\" /></Project>")], "App.csproj", true),
        ("nothing: its version, a using, a comment, a longer name", [("App/App.csproj", $"<Project><!-- {Id} --><ItemGroup><Using Include=\"{Id}\" /><PackageReference Include=\"{Id}.More\" /></ItemGroup></Project>")], null, false),
        ("nothing: a folder with versions of its own, and a build's output", [("Other/Directory.Packages.props", "<Project />"), ("Other/Other.csproj", Reference("PackageReference")), ("App/obj/App.csproj.nuget.g.props", Reference("PackageReference"))], null, false),
        ("nothing: a function's answer and MSBuild's own files", [("App/App.csproj", "<Project><Import Project=\"$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))\" /><Import Project=\"$(MSBuildToolsPath)/Microsoft.CSharp.targets\" /></Project>")], null, false),
    ], row =>
    {
        string top = PathNames.Canonical(Directory.CreateTempSubdirectory("namings-").FullName);
        try
        {
            string root = Directory.CreateDirectory(Path.Combine(top, "root")).FullName;
            string props = Path.Combine(root, "Directory.Packages.props");
            File.WriteAllText(props, $"<Project><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"1\" /></ItemGroup></Project>");
            foreach ((string path, string text) in row.Files)
            {
                string file = Path.GetFullPath(Path.Combine(root, path));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, text);
            }
            PackageNaming? by = PackageNamings.Of([props], [Id], []).GetValueOrDefault(Id);
            Assert.True(Path.GetFileName(by?.File) == row.By && (by?.Unread ?? false) == row.Unread, $"{row.What}: {by?.File ?? "nothing"} is said to name it{(by?.Unread == true ? ", unread" : string.Empty)}");
        }
        finally
        {
            Directory.Delete(top, recursive: true);
        }
    });

    private static string Reference(string item) => $"<Project><ItemGroup><{item} Include=\"{Id}\" /></ItemGroup></Project>";
}
