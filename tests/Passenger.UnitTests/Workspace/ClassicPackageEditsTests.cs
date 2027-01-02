using System.Reflection;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.UnitTests.Workspace;

/// <summary>What a change of a packages.config writes into its files: the list, the project file and the configuration.</summary>
public class ClassicPackageEditsTests
{
    private const string Project = """
        <?xml version="1.0" encoding="utf-8"?>
        <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
          <Import Project="$(MSBuildExtensionsPath)\Microsoft.Common.props" />
          <ItemGroup>
            <Reference Include="Some.Library, Version=1.0.0.0, Culture=neutral, PublicKeyToken=0011223344556677, processorArchitecture=MSIL">
              <HintPath>..\packages\Some.1.0.0\lib\net45\Some.Library.dll</HintPath>
              <Private>True</Private>
            </Reference>
            <Reference Include="System" />
          </ItemGroup>
          <ItemGroup>
            <Compile Include="Code.cs" />
          </ItemGroup>
          <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
        </Project>

        """;

    private static ClassicContents Some(string version, params string[] targets) => new(new ClassicPackage("Some", version, false),
        [new ClassicLibrary("lib/net45/Some.Library.dll", $"Some.Library, Version={version}.0, Culture=neutral, PublicKeyToken=0011223344556677")], [], [], targets, []);

    [Fact]
    public void A_list_takes_packages_in_order_of_their_names_and_moves_and_loses_one_with_the_rest_as_it_was()
    {
        const string list = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n  <package id=\"Alpha\" version=\"1.0.0\" targetFramework=\"net48\" />\n  <!-- kept -->\n  <package id=\"Omega\" version=\"3.0.0\" targetFramework=\"net472\" />\n</packages>\n";
        string? put = ClassicPackageEdits.WithListed(list, [new ClassicPackage("Beta", "2.0.0", true), new ClassicPackage("omega", "3.1.0", false)], [], "net48");
        Assert.Equal(list.Replace("  <package id=\"Omega\" version=\"3.0.0\" targetFramework=\"net472\" />", "  <package id=\"Beta\" version=\"2.0.0\" targetFramework=\"net48\" developmentDependency=\"true\" />\n"
            + "  <package id=\"Omega\" version=\"3.1.0\" targetFramework=\"net48\" />", StringComparison.Ordinal), put);
        Assert.Equal(["Beta", "Omega"], ClassicPackages.Read(ClassicPackageEdits.WithListed(put!, [], new HashSet<string> { "Alpha" }, "net48")!)!.Select(p => p.Id));
        Assert.Equal(["New"], ClassicPackages.Read(ClassicPackageEdits.WithListed("<packages />", [new ClassicPackage("New", "1.0.0", false)], [], "net48")!)!.Select(p => p.Id));
    }

    [Fact]
    public void A_package_moved_keeps_its_references_place_and_what_the_person_wrote_in_it()
    {
        string? moved = ClassicPackageEdits.WithPackages(Project, @"..\packages", [Some("1.2.0")], ["Some.1.0.0"]);
        Assert.Equal(Project.Replace("Version=1.0.0.0", "Version=1.2.0.0", StringComparison.Ordinal).Replace("Some.1.0.0", "Some.1.2.0", StringComparison.Ordinal), moved);
    }

    [Fact]
    public void A_packages_build_files_are_imported_with_a_check_and_go_with_it()
    {
        string put = ClassicPackageEdits.WithPackages(Project, @"..\packages", [Some("1.0.0", "build/Some.targets")], ["Some.1.0.0"])!;
        Assert.Contains(@"<Import Project=""..\packages\Some.1.0.0\build\Some.targets"" Condition=""Exists('..\packages\Some.1.0.0\build\Some.targets')"" />", put, StringComparison.Ordinal);
        Assert.Contains(@"<Error Condition=""!Exists('..\packages\Some.1.0.0\build\Some.targets')""", put, StringComparison.Ordinal);
        string gone = ClassicPackageEdits.WithPackages(put, @"..\packages", [], ["Some.1.0.0"])!;
        Assert.DoesNotContain("Some", gone, StringComparison.Ordinal);
        Assert.DoesNotContain("<Target", gone, StringComparison.Ordinal);
        Assert.Contains("<Reference Include=\"System\" />", gone, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_library_and_the_frameworks_own_it_needs_are_referred_to_once()
    {
        ClassicContents other = new(new ClassicPackage("Other", "2.0.0", false), [new ClassicLibrary("lib/net45/Other.dll", "Other, Version=2.0.0.0, Culture=neutral, PublicKeyToken=null")],
            ["System", "System.Net.Http"], [], [], ["analyzers/dotnet/cs/Other.Checks.dll"]);
        string put = ClassicPackageEdits.WithPackages(Project, @"..\packages", [other], [])!;
        Assert.Equal([@"..\packages\Some.1.0.0\lib\net45\Some.Library.dll", @"..\packages\Other.2.0.0\lib\net45\Other.dll"], ClassicPackageEdits.HintPaths(put));
        Assert.Equal(1, put.Split("<Reference Include=\"System\"").Length - 1);
        Assert.Contains("<Reference Include=\"System.Net.Http\" />", put, StringComparison.Ordinal);
        Assert.Contains(@"<Analyzer Include=""..\packages\Other.2.0.0\analyzers\dotnet\cs\Other.Checks.dll"" />", put, StringComparison.Ordinal);
        Assert.Equal(put, ClassicPackageEdits.WithPackages(put, @"..\packages", [other], ["Other.2.0.0"]));
    }

    [Fact]
    public void A_configuration_takes_a_redirect_and_moves_the_one_it_has()
    {
        AssemblyName library = new("Some.Library, Version=1.2.0.0, Culture=neutral, PublicKeyToken=0011223344556677");
        const string Bare = "<?xml version=\"1.0\"?>\n<configuration>\n  <startup />\n</configuration>\n";
        Assert.Null(AssemblyRedirects.With(Bare, [library], []));
        string first = AssemblyRedirects.With(Bare, [library], [library])!;
        Assert.Contains("<assemblyIdentity name=\"Some.Library\" publicKeyToken=\"0011223344556677\" culture=\"neutral\" />", first, StringComparison.Ordinal);
        Assert.Contains("<bindingRedirect oldVersion=\"0.0.0.0-1.2.0.0\" newVersion=\"1.2.0.0\" />", first, StringComparison.Ordinal);
        Assert.Null(AssemblyRedirects.With(first, [library], [library]));
        // To the version the project has, newer or older, whether or not another library asks for a different one.
        foreach (string version in (string[])["2.0.0.0", "1.0.0.0"])
        {
            AssemblyName moved = new($"Some.Library, Version={version}, Culture=neutral, PublicKeyToken=0011223344556677");
            Assert.Equal(first.Replace("1.2.0.0", version, StringComparison.Ordinal), AssemblyRedirects.With(first, [moved], [moved]));
            Assert.Equal(first.Replace("1.2.0.0", version, StringComparison.Ordinal), AssemblyRedirects.With(first, [moved], []));
        }
        string wider = first.Replace("0.0.0.0-1.2.0.0", "0.0.0.0-9.0.0.0", StringComparison.Ordinal);
        Assert.Null(AssemblyRedirects.With(wider, [library], []));
    }
}
