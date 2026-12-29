using System.Reflection.PortableExecutable;
using Passenger.AotLinker.Build;
using Passenger.TestTables;

namespace Passenger.AotLinkerTests;

/// <summary>Every name .NET's own libraries ask for, whichever part of .NET an app uses, is given by somebody: what a new .NET adds is named here
/// before an app of anybody's stops at its link for it. A name given and wrong is not seen so: <see cref="LinkedAppsTests"/> is for that.</summary>
public sealed class AskedNamesTests(PublishedApps apps)
{
    [Fact]
    public void Nothing_a_library_of_dotnets_asks_for_is_left_without_an_answer()
    {
        apps.Needed();
        Cases.Each(PublishedApps.Frameworks, framework =>
        {
            // What the compiler makes of a program and of a library is asked for too.
            string[] native = [.. ((string[])["Checks", "Library"]).Select(app => Path.Combine(Path.GetDirectoryName(apps.Of(app, framework))!, "obj"))
                .SelectMany(o => Directory.EnumerateFiles(o, "*.obj", SearchOption.AllDirectories)).Where(o => Path.GetFileName(Path.GetDirectoryName(o)) == "native")];
            string link = Directory.EnumerateFiles(Path.GetDirectoryName(native[0])!, "link.rsp").Single();
            string folder = Path.GetDirectoryName(File.ReadLines(link).Select(l => l.Trim('"')).Single(l => Path.GetFileName(l) == "bootstrapper.obj"))!;
            NativeObject[] libraries = [.. Directory.EnumerateFiles(folder).Where(f => Path.GetExtension(f) is ".lib" or ".obj").SelectMany(Objects)];
            Assert.True(libraries.Length > 100, $"{folder} holds {libraries.Length} objects, so nothing was read");

            HashSet<string> given = [.. libraries.SelectMany(l => l.Given), .. native.SelectMany(Objects).SelectMany(o => o.Given), .. Objects(Path.Combine(apps.Tools, PublishedApps.Processor, "start.obj")).SelectMany(o => o.Given),
                .. LinkFile.OtherNames.Select(n => n[..n.IndexOf('=')]), .. WindowsNames(), "__ImageBase"];
            string[] nobodys = [.. libraries.SelectMany(l => l.Asked).Distinct().Where(n => !given.Contains(n) && !(n.StartsWith("__imp_", StringComparison.Ordinal) && given.Contains(n["__imp_".Length..]))).Order(StringComparer.Ordinal)];
            Assert.True(nobodys.Length == 0, $"{framework} asks for what nobody gives: {string.Join(", ", nobodys)}");
        });
    }

    /// <summary>What .NET's libraries have our programs ask Windows for and not those of Microsoft's linker, whose own library has it in the program, each with why any
    /// Windows has it. A name taken from wherever this Windows happens to have it links as well, and then doesn't start on another: kernel32's __chkstk, which
    /// Nano Server lacks, was one.</summary>
    private static readonly Dictionary<string, string> OnlyOurs = new(StringComparer.Ordinal)
    {
        ["advapi32.dll!SystemFunction036"] = "RtlGenRandom, which Microsoft documents by this name in this DLL",
        ["ntdll.dll!__C_specific_handler"] = "the handler of Windows' own code, kernel32's and ntdll's __try, for as long as there is Windows for 64 bits",
        ["ucrtbase.dll!memcpy"] = "the C runtime that is part of Windows since 10, whose sets of DLLs leave out only what a compiler calls by itself",
        ["ucrtbase.dll!memmove"] = "as memcpy",
        ["ucrtbase.dll!memcmp"] = "as memcpy",
        ["ucrtbase.dll!memchr"] = "as memcpy",
        ["ucrtbase.dll!strstr"] = "as memcpy",
        ["ucrtbase.dll!wcsrchr"] = "as memcpy",
    };

    [Fact]
    public void A_program_asks_windows_for_nothing_that_only_this_package_would_but_what_is_named()
    {
        apps.Needed();
        HashSet<string> starts = [.. Objects(Path.Combine(apps.Tools, PublishedApps.Processor, "start.obj")).SelectMany(o => o.Asked)];
        Cases.Each(PublishedApps.Frameworks.SelectMany(f => (string[])["Checks.exe", "Library.dll", "Web.exe", "Window.exe"], (f, a) => (Framework: f, App: a)), row =>
        {
            using PEReader program = new(new MemoryStream(File.ReadAllBytes(Path.Combine(apps.Of(Path.GetFileNameWithoutExtension(row.App), row.Framework), row.App))));
            string[] asked = [.. ImportedLibraries.Of(program).Select(l => (Library: l.Library.ToLowerInvariant(), l.Names)).Where(l => !l.Library.StartsWith("api-ms-win-", StringComparison.Ordinal))
                .SelectMany(l => l.Names.Where(n => l.Library is "ntdll.dll" or "ucrtbase.dll" || n.StartsWith('_') || starts.Contains(n)).Select(n => $"{l.Library}!{n}")).Order(StringComparer.Ordinal)];
            Assert.Contains("ntdll.dll!__C_specific_handler", asked);
            string[] unknown = [.. asked.Where(a => !OnlyOurs.ContainsKey(a))];
            Assert.True(unknown.Length == 0, $"{row.App} asks for {string.Join(", ", unknown)}: find who promises it (names/exports.py settles where a name comes from), or have it in src/lib.rs, and only then name it here with why");
        }, row => $"{row.Framework} {row.App}");
    }

    private static IEnumerable<NativeObject> Objects(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        return (Path.GetExtension(file) == ".lib" ? NativeLibrary.Members(bytes) : [bytes]).Select(NativeObject.Read).OfType<NativeObject>();
    }

    private static IEnumerable<string> WindowsNames() =>
        Directory.EnumerateFiles(Path.Combine(LinkedAppsTests.Root(), "src", "Passenger.AotLinker", "names", PublishedApps.Processor), "*.def").SelectMany(f => File.ReadLines(f).Skip(2));
}
