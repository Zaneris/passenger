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

    private static IEnumerable<NativeObject> Objects(string file)
    {
        byte[] bytes = File.ReadAllBytes(file);
        return (Path.GetExtension(file) == ".lib" ? NativeLibrary.Members(bytes) : [bytes]).Select(NativeObject.Read).OfType<NativeObject>();
    }

    private static IEnumerable<string> WindowsNames() =>
        Directory.EnumerateFiles(Path.Combine(LinkedAppsTests.Root(), "src", "Passenger.AotLinker", "names", PublishedApps.Processor), "*.def").SelectMany(f => File.ReadLines(f).Skip(2));
}
