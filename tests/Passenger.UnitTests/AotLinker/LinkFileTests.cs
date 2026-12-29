extern alias AotLinkerBuild;

using AotLinkerBuild::Passenger.AotLinker.Build;
using Passenger.TestTables;

namespace Passenger.UnitTests.AotLinker;

/// <summary>What the package Passenger.AotLinker makes of the .NET SDK's list of what to link: LLVM's linker is told the same in its own way, with the
/// package's files in the place of what Microsoft's tools bring.</summary>
public sealed class LinkFileTests : IDisposable
{
    private readonly string parts = Directory.CreateTempSubdirectory("parts-").FullName;

    public LinkFileTests() => File.WriteAllText(Path.Combine(parts, "kernel32.lib"), string.Empty);

    /// <summary>A line of the SDK's, and what becomes of it; null where nothing does. PARTS is the package's folder.</summary>
    private static readonly (string Given, string? Becomes)[] Lines =
    [
        ("\"obj\\app.obj\"", "\"listed obj\\app.obj\""),
        // Named alone it is Windows' own, or else one the app's own folders of libraries have.
        ("\"kernel32.lib\"", "\"PARTS/kernel32.lib\""),
        ("\"theirs.lib\"", "\"listed theirs.lib\""),
        ("/OUT:\"bin\\my app.exe\"", "/OUT:\"bin\\my app.exe\""),
        ("/LIBPATH:\"C:\\some libs\"", "/LIBPATH:\"C:\\some libs\""),
        ("/MERGE:.managedcode=.text /MERGE:hydrated=.bss", "/MERGE:hydrated=.bss"),
        ("/SOURCELINK:\"obj\\app.sourcelink.json\"", "/pdbstream:sourcelink=\"obj\\app.sourcelink.json\""),
        ("/NODEFAULTLIB:libucrt.lib", null),
        ("/DEFAULTLIB:ucrt.lib", null),
        ("/ENTRY:wmainCRTStartup /NOEXP /NOIMPLIB /STACK:1572864", "/ENTRY:wmainCRTStartup /NOEXP /NOIMPLIB /STACK:1572864"),
    ];

    [Fact]
    public void Each_line_says_the_same_to_the_other_linker()
    {
        string[] none = For([]);
        Cases.Each(Lines, row => Assert.Equal(row.Becomes is { } line ? [line] : [], For([row.Given]).Except(none)));
        Assert.All((string[])["\"PARTS/start.obj\"", "\"PARTS/ucrt.lib\"", "\"PARTS/ucrtbase.lib\"", "\"PARTS/ntdll.lib\"", "/NODEFAULTLIB"], line => Assert.Contains(line, none));
    }

    /// <summary>LLVM's linker takes the last /guard: for the whole answer.</summary>
    [Fact]
    public void Control_flow_guard_is_asked_for_once_with_all_that_was_asked()
    {
        Cases.Each<(string[] Given, string[] Asked)>(
        [
            ([], []),
            (["/guard:cf"], ["/guard:cf,longjmp"]),
            (["/guard:cf", "/CETCOMPAT", "/guard:ehcont"], ["/guard:cf,longjmp,ehcont"]),
            (["/GUARD:CF,EHCONT"], ["/guard:cf,longjmp,ehcont"]),
            (["/guard:no"], []),
        ], row => Assert.Equal(row.Asked, For(row.Given).Where(l => l.StartsWith("/guard", StringComparison.OrdinalIgnoreCase))));
    }

    [Fact]
    public void A_dll_loaded_only_once_used_is_refused() =>
        Assert.Equal("PAL0003", Assert.Throws<NotLinked>(() => For(["/DELAYLOAD:user32.dll"])).Code);

    private string[] For(string[] given) =>
        [.. new LinkFile(parts, isArm: false).For(given, path => "listed " + path).Select(l => l.Replace(parts + Path.DirectorySeparatorChar, "PARTS/", StringComparison.Ordinal))];

    public void Dispose() => Directory.Delete(parts, recursive: true);
}
