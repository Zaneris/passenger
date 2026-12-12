using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A document a build's symbols name from a folder above its assembly (Unity's of a package,
/// ./Library/PackageCache/…) is the file the nearest folder up from the assembly holds; one named whole, one leading out of
/// the folder it is named from, and one no folder up holds are none.</summary>
public sealed class MappedSourcesTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_document_named_from_a_folder_above_its_assembly_is_the_file_that_folder_holds()
    {
        string source = Path.Combine(root, "Library", "PackageCache", "com.example.kit", "Kit.cs");
        string assembly = Path.Combine(root, "Library", "ScriptAssemblies", "Kit.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
        File.WriteAllText(source, "class Kit;\n");
        File.WriteAllText(Path.Combine(root, "Outside.cs"), "class Outside;\n");

        Assert.Equal(source, MappedSources.FileOf("./Library/PackageCache/com.example.kit/Kit.cs", assembly));
        Assert.Equal(source, MappedSources.FileOf(@"Library\PackageCache\com.example.kit\Kit.cs", assembly));
        Assert.True(MappedSources.FileOf(source, assembly) is null && MappedSources.FileOf("/_/Library/PackageCache/com.example.kit/Kit.cs", assembly) is null
            && MappedSources.FileOf(@"C:\Library\PackageCache\com.example.kit\Kit.cs", assembly) is null,
            "A document named whole (this system's, a deterministic build's, a Windows drive's) was looked for above its assembly, where only one named from a folder is");
        Assert.True(MappedSources.FileOf("../../Outside.cs", assembly) is null,
            "A document leading out of the folder it is named from was found above it, so a build's symbols could name any file of the disk");
        Assert.True(MappedSources.FileOf("./Library/PackageCache/com.example.kit/Gone.cs", assembly) is null && MappedSources.FileOf("./Library/PackageCache", assembly) is null,
            "A document no folder above its assembly holds as a file was given as one");
        // An assembly with no file (one loaded from memory) has its documents read from the folder its build named them from.
        Assert.True(MappedSources.FileIn("./Library/PackageCache/com.example.kit/Kit.cs", root) == source
            && MappedSources.FileIn("../Outside.cs", Path.Combine(root, "Library")) is null && MappedSources.FileIn(source, root) is null,
            "A document named from the folder a build named its paths from was not that folder's file, or one leading out of it or named whole was given");
    }
}
