using System.Collections.Immutable;
using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Packages put into, moved in and taken out of a project whose packages.config lists them, as in Visual Studio: with those
/// they need, the project's references and imports, and the versions its program is to load.</summary>
public sealed class PackagesConfigTests
{
    /// <summary>A public key made for these tests, of whose private half they have no need: a library signed as it has its versions compared by
    /// .NET Framework.</summary>
    private static readonly ImmutableArray<byte> Key = [.. Convert.FromHexString("00240000048000001401000006020000002400005253413100080000010001004FC77B1E76E8D0E340C04104556BD5BD1A6DD17FC5132FA7912FDC0B48E96D4D25180E386A4701766AC09D8270C16581C3D82CA0236F5B7B1938691009D96A94F450C7916BBC502EC82F1943BCC1F2A032F17C7B721FEF6797A643FACAF8DD6BA0A738CB839C5B7E09455B808969388888C5C5A3E69A921A47B79099EE244164F4748288E4EEDCB92F6132CFE97F8AE381415899F741BFBA7D0CA344D2F750DA71E6E65A3A6D2B5E1902117120FFD3C607EDC70E8B3E7CBC0664E920D664248727FDF49F8A02A901D5C4BE8E3220110439554B09AEA28722AF7125066EF47C37446E4CAA79245B23B08788E0830CA70936A98D00B9F71C5D7EF5E7180B225BB2")];

    /// <summary>One solution through a package's whole life in it.</summary>
    [AvaloniaFact]
    public void A_package_goes_into_a_projects_list_with_what_it_needs_moves_and_comes_out()
    {
        string folder = PathNames.Canonical(TestFolders.Create("listed-"));
        string feed = Path.Combine(folder, "feed");
        Directory.CreateDirectory(feed);
        foreach (string held in (string[])["microsoft.netframework.referenceassemblies.net48"])
        {
            string cached = Assert.Single(Directory.EnumerateFiles(Path.Combine(TestRun.Packages, held), "*.nupkg", SearchOption.AllDirectories));
            File.Copy(cached, Path.Combine(feed, Path.GetFileName(cached)));
        }
        byte[] some = Library("Some", "1.0.0.0", "public class Thing { public int One => 1; }");
        Pack(feed, "Some", "1.0.0", some);
        Pack(feed, "Some", "2.0.0", Library("Some", "2.0.0.0", "public class Thing { public int One => 1; }"));
        Pack(feed, "Uses", "1.0.0", Library("Uses", "1.0.0.0", "public class User { public Thing Its => new Thing(); }", some), needs: "Some", targets: true);
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"here\" value=\"feed\" /></packageSources>\n  <config><add key=\"globalPackagesFolder\" value=\"cache\" /></config>\n</configuration>\n");
        string project = TestFolders.Write(folder, "App/App.csproj", OldFrameworkProjectsTests.Project("App", "Exe", ["System"], "<Compile Include=\"Program.cs\" />", "<None Include=\"packages.config\" />"));
        string list = TestFolders.Write(folder, "App/packages.config", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<packages>\n</packages>\n");
        TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n    }\n}\n");
        string before = File.ReadAllText(project);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            FolderPackages packages = window.Session.Packages;
            Ui.WaitFor(() => window.Projects is [{ Evaluated.IsClassic: true }], "the project read", TimeSpan.FromMinutes(2));

            Flow.Step("a package goes in with the one it needs, and the project builds with both", () =>
            {
                Done(packages.InstallAsync(window.Projects[0], "Uses", "1.0.0"));
                Assert.Equal([("Some", "1.0.0"), ("Uses", "1.0.0")], Listed());
                Assert.True(File.Exists(Path.Combine(folder, "packages", "Uses.1.0.0", "build", "Uses.targets")), "The package isn't in the packages folder");
                TestFolders.Write(folder, "App/Program.cs", "internal static class Program\n{\n    private static void Main()\n    {\n        System.Console.Write(new User().Its.One);\n    }\n}\n");
                Builds();
                Assert.False(File.Exists(Path.Combine(folder, "App", "App.config")), "A program whose libraries all fit was told of versions");
            });
            Flow.Step("the one it needs moves, and the program is told to load it at its new version", () =>
            {
                Done(packages.InstallAsync(window.Projects[0], "Some", "2.0.0"));
                Assert.Equal([("Some", "2.0.0"), ("Uses", "1.0.0")], Listed());
                Assert.Contains("newVersion=\"2.0.0.0\"", File.ReadAllText(Path.Combine(folder, "App", "App.config")), StringComparison.Ordinal);
                Assert.DoesNotContain("Some.1.0.0", File.ReadAllText(project), StringComparison.Ordinal);
                Builds();
            });
            Flow.Step("one another needs stays, saying which, and that one comes out with its import", () =>
            {
                PackageOutcome needed = Ui.Await(packages.RemoveAsync(window.Projects[0], "Some"), "the package needed to stay", TimeSpan.FromMinutes(2));
                Assert.False(needed.Done);
                Assert.Contains(PackagesWords.NeededBy(packages: Words.Verbatim("Uses"), id: Words.Verbatim("Some")).English, needed.Said.Select(s => s.English));
                Done(packages.RemoveAsync(window.Projects[0], "Uses"));
                Done(packages.RemoveAsync(window.Projects[0], "Some"));
                Assert.Empty(Listed());
                Assert.DoesNotContain("packages\\", File.ReadAllText(project), StringComparison.Ordinal);
            });
        }
        finally
        {
            window.Close();
        }

        void Done(Task<PackageOutcome> change)
        {
            PackageOutcome outcome = Ui.Await(change, "the package's change", TimeSpan.FromMinutes(3));
            Assert.True(outcome.Done, $"{outcome.Ending.English}\n{string.Join("\n", outcome.Said.Select(s => s.English))}");
        }

        IEnumerable<(string, string)> Listed() => ClassicPackages.Read(File.ReadAllText(list))!.Select(p => (p.Id, p.Version));

        void Builds()
        {
            BuildOutcome built = Ui.Await(window.Builds.BuildTestsAsync([project], TestContext.Current.CancellationToken), "the project's build", TimeSpan.FromMinutes(3));
            Assert.True(built.Succeeded, $"The project does not build: {string.Join("\n", built.Problems.Select(p => p.Message))}\n{File.ReadAllText(project)}");
        }
    }

    /// <summary>A library for .NET Framework, signed as <see cref="Key"/>.</summary>
    private static byte[] Library(string name, string version, string code, params byte[][] references)
    {
        string framework = Assert.Single(Directory.EnumerateFiles(Path.Combine(TestRun.Packages, "microsoft.netframework.referenceassemblies.net48"), "mscorlib.dll", SearchOption.AllDirectories));
        using MemoryStream made = new();
        Microsoft.CodeAnalysis.Emit.EmitResult result = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText($"[assembly: System.Reflection.AssemblyVersion(\"{version}\")]\n{code}")],
            [MetadataReference.CreateFromFile(framework), .. references.Select(r => MetadataReference.CreateFromImage(r))],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, cryptoPublicKey: Key, publicSign: true)).Emit(made);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics));
        return made.ToArray();
    }

    private static void Pack(string feed, string id, string version, byte[] library, string? needs = null, bool targets = false)
    {
        using ZipArchive zip = ZipFile.Open(Path.Combine(feed, $"{id}.{version}.nupkg"), ZipArchiveMode.Create);
        using (StreamWriter spec = new(zip.CreateEntry($"{id}.nuspec").Open()))
        {
            spec.Write($"<?xml version=\"1.0\"?>\n<package xmlns=\"http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd\"><metadata><id>{id}</id><version>{version}</version><authors>Passenger Tests</authors><description>For the tests.</description>"
                + $"<dependencies><group targetFramework=\"net48\">{(needs is null ? string.Empty : $"<dependency id=\"{needs}\" version=\"1.0.0\" />")}</group></dependencies></metadata></package>");
        }
        using (Stream entry = zip.CreateEntry($"lib/net48/{id}.dll").Open())
        {
            entry.Write(library);
        }
        if (targets)
        {
            using StreamWriter build = new(zip.CreateEntry($"build/{id}.targets").Open());
            build.Write("<Project xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\" />");
        }
    }
}
