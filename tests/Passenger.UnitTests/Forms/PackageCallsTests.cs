extern alias FormsBuild;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using FormsBuild::Passenger.WindowsForms.Build;

namespace Passenger.UnitTests.Forms;

/// <summary>What a package calls of Windows' that isn't there off Windows, told only where it is sure to be meant for Windows alone, and the line that brings the package.</summary>
public sealed class PackageCallsTests
{
    private const string Block = "[DllImport(\"user32.dll\")] static extern bool BlockInput(bool on);", Shown = "[DllImport(\"user32.dll\")] static extern bool ShowWindow(nint window, int how);";

    /// <summary>The libraries of a package, each the code of its one class, and the functions told of.</summary>
    private static readonly (string What, string[] Libraries, string[] Lacking)[] Rows =
    [
        ("a public method calls it", [$"{Block} public static void Lock() => BlockInput(true);"], ["BlockInput"]),
        ("by another of its own, in a lambda", [$"{Block} public static void Lock() => Own(); static void Own() {{ System.Action later = () => BlockInput(true); later(); }}"], ["BlockInput"]),
        ("in an event's own method", [$"{Block} public override string ToString() => BlockInput(true) ? \"on\" : \"off\";"], ["BlockInput"]),
        ("it is there", [$"{Shown} public static void Show() => ShowWindow(0, 1);"], []),
        ("nobody calls it", [$"{Block} public static void Lock() {{ }}"], []),
        ("nobody can come to it", [$"{Block} static void Lock() => BlockInput(true);"], []),
        ("it asks which system it runs on", [$"{Block} public static void Lock() {{ if (System.OperatingSystem.IsWindows()) {{ BlockInput(true); }} }}"], []),
        ("another library of the package asks", [$"{Block} public static void Lock() => BlockInput(true);", "public static bool Here => System.OperatingSystem.IsWindows();"], []),
        ("it asks of Windows' version alone", [$"{Block} public static void Lock() {{ if (System.Environment.OSVersion.Version.Major > 5) {{ BlockInput(true); }} }}"], ["BlockInput"]),
        ("it has another system's function too", [$"{Block} [DllImport(\"libc\")] static extern int getpid(); public static void Lock() {{ BlockInput(true); getpid(); }}"], []),
        ("it is a library's of its own", ["[DllImport(\"scale\")] static extern int Weigh(); public static int Read() => Weigh();"], []),
    ];

    [Fact]
    public Task Only_a_package_made_for_Windows_alone_is_told_of() => Cases.EachAsync(Rows, row =>
    {
        PEReader[] libraries = [.. row.Libraries.Select(Compiled)];
        Assert.Equal(row.Lacking, Libraries.Lacking(libraries, ["ShowWindow"]).Select(each => each.Function));
        Array.ForEach(libraries, each => each.Dispose());
        return Task.CompletedTask;
    }, row => row.What);

    private const string Restored = """
        {
          "targets": { "net11.0-windows7.0": {
            "Grid/1.0.0": { "type": "package" }, "Theme/2.0.0": { "type": "package", "dependencies": { "Skin": "1.0.0" } }, "Skin/1.0.0": { "type": "package", "dependencies": { "Grid": "1.0.0" } },
            "Shared/1.0.0": { "type": "project", "dependencies": { "Hook": "3.0.0" } }, "Hook/3.0.0": { "type": "package" } } },
          "projectFileDependencyGroups": { "net11.0-windows7.0": [ "Theme >= 2.0.0", "Shared >= 1.0.0" ] }
        }
        """;

    private const string Project = "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"theme\" />\n    <ProjectReference Include=\"..\\Shared\\Shared.csproj\" />\n  </ItemGroup>\n</Project>\n";

    private const string Versions = "<Project>\n  <ItemGroup>\n    <PackageVersion Include=\"Other\" Version=\"1.0.0\" />\n\n    <PackageVersion Include=\"Theme\" Version=\"2.0.0\" />\n  </ItemGroup>\n</Project>\n";

    [Fact]
    public Task A_package_is_told_at_the_line_that_brings_it() => Cases.EachAsync(((string Package, bool IsCentral, (string, int, string?) At)[])[
        ("Theme", false, ("App.csproj", 3, null)), ("Theme", true, ("Versions.props", 5, null)), ("Grid", false, ("App.csproj", 3, "Theme")), ("Hook", false, ("App.csproj", 4, "Shared")), ("Nobodys", false, ("App.csproj", 1, null)),
    ], row =>
    {
        using JsonDocument assets = JsonDocument.Parse(Restored);
        (string file, int line, _, string? by) = PackagePlaces.Of(row.Package, assets.RootElement, [.. row.IsCentral ? [("Versions.props", Versions)] : Array.Empty<(string, string)>(), ("App.csproj", Project)]);
        Assert.Equal(row.At, (file, line, by));
        return Task.CompletedTask;
    });

    private static PEReader Compiled(string code)
    {
        CSharpCompilation library = CSharpCompilation.Create("Library", [CSharpSyntaxTree.ParseText($"using System.Runtime.InteropServices;\npublic class C {{ {code} }}", cancellationToken: TestContext.Current.CancellationToken)],
            WindowsCallsTests.References, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        MemoryStream file = new();
        Assert.True(library.Emit(file, cancellationToken: TestContext.Current.CancellationToken).Success, "the library doesn't compile");
        file.Position = 0;
        return new PEReader(file);
    }
}
