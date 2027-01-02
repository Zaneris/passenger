namespace Passenger.Tests;

/// <summary>What Passenger unpacks from outside its own release (a workbook, a package, an extension, a PDB's embedded text,
/// a module's embedded PDB, a feed's gzipped answer, Godot's templates) is unpacked only through Core's held ways,
/// Streams.Unpacking, ZipEntries and PortablePdbs, each held to the most its reader takes, so a few packed bytes that
/// unpack without end cost no more than that.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class ArchiveRulesTests
{
    /// <summary>A packed stream unpacked or an archive read: a decompressing stream, Zstandard's decoder, a zip, a tar,
    /// HttpClient unpacking an answer itself, or System.Reflection.Metadata unpacking a module's embedded PDB.</summary>
    private const string Unpacks = @"CompressionMode\.Decompress|\bZstandard(Decoder|Stream)\b|\bZipArchive(Entry)?\b|\bZipFile\b|\bTar(Reader|File)\b|\bAutomaticDecompression\b"
        + @"|\bReadEmbeddedPortablePdbDebugDirectoryData\b|\bTryOpenAssociatedPortablePdb\b";

    /// <summary>The files of src that unpack apart from the held ways, each with why it may.</summary>
    private static readonly (string File, string Why)[] Homes =
    [
        ("src/Passenger.Core/Streams.cs", "the held way for a packed stream"),
        ("src/Passenger.Core/ZipEntries.cs", "the held way for a zip's entries"),
        ("src/Passenger.Core/PortablePdbs.cs", "inflates an embedded text into the length its blob says, at most MostEmbedded, and opens a module's "
            + "embedded PDB only once what it says it unpacks to is checked against MostEmbeddedPdb, framework-free for the extension and the WPF inspector"),
        ("src/Passenger.Workspace/UnityNewProjects.cs", "reads a Unity editor's template archive unpacked through Streams.Unpacking, held to MostUnpacked, its package.json to MostManifest"),
        ("src/Passenger.Workspace/GodotBinaryResource.cs", "decodes a resource's blocks into a buffer of the length its header says, at most MostStream"),
        ("src/Passenger.App/Endpoints/EndpointClient.cs", "reads at most MostRead of what HttpClient unpacks"),
        ("src/Passenger.App/Containers/ContainerFilesPane.cs", "reads the tar docker cp writes, packed by nothing, its entry held to Largest"),
        ("src/Passenger.App/History/LocalHistory.cs", "unpacks its own store, which it alone writes"),
        ("src/Passenger.App/Workspace/ProjectBuilds.cs", "unpacks its own kept builds, which it alone writes"),
        ("src/Passenger.Profiler/HeapWire.cs", "unpacks what Passenger's own dump tool packed"),
        ("src/Passenger.App/Updates/ReleaseAssets.cs", "unpacks Passenger's release files once checked by the SHA-256 their build or the release's SHA256SUMS gives"),
        ("src/Passenger.Core/ReleasePatch.cs", "unpacks each stream of a release's patch held to the size the release's list gives its file, in a window of 128 MB"),
        ("src/Passenger.Core/ReleasePatch.Making.cs", "packs a release's patch, unpacking nothing"),
        ("src/Passenger.Core/PatchedRelease.cs", "writes Velopack's package, which it reads back through ZipEntries"),
        ("src/Passenger.Win32/Carried.cs", "unpacks what its own assembly carries"),
        ("src/Passenger.App/Updates/LinuxUpdater.cs", "unpacks Passenger's release once checked by the release's SHA256SUMS"),
        ("src/Passenger.Workspace/Conversion/FrameworkAssemblies.cs", "unpacks nothing: System.IO.Compression.ZipFile is one of the assemblies it names"),
        ("src/Passenger.WindowsForms/Streams.cs", "hands on what a person's own app asks of .NET, with the path put right; Passenger reads nothing through it"),
        ("src/Passenger.WebView2/OwnAddress.cs", "hands on to a web view, as it is read, what a person's own app answers a page of its own with, or the web in its place; nothing of it is gathered"),
        ("src/Passenger.WindowsForms.SqlServer/Values/Collation.cs", "its own table of letters, a resource of the assembly"),
    ];

    [Fact]
    public void What_comes_from_outside_is_unpacked_only_held_to_the_most_its_reader_takes() => Cases.All(
        ("nothing is unpacked or read from an archive outside the held ways and the homes named", Nothing_is_unpacked_or_read_from_an_archive_outside_the_held_ways_and_the_homes_named),
        ("each home named still unpacks", Each_home_named_still_unpacks));

    /// <summary>src's C# unpacks a stream or reads an archive only in Core's Streams and ZipEntries and the homes named: an
    /// entry opened or a stream unpacked elsewhere holds to no most, so a workbook of a few kilobytes may unpack until the
    /// window runs out of memory. Read from the code as written, comments passed over.</summary>
    private static void Nothing_is_unpacked_or_read_from_an_archive_outside_the_held_ways_and_the_homes_named()
    {
        List<string> found = SourceFiles.Lines(Unpacks, homes: [.. Homes.Select(h => h.File)]);
        Assert.True(found.Count == 0, "These unpack a stream or read an archive held to no most, so a few packed bytes may unpack until Passenger "
            + "runs out of memory or disk: read a zip through ZipEntries (each entry opened with the most its reader takes), unpack a "
            + $"stream through Streams.Unpacking, open a module's PDB through PortablePdbs:\n{string.Join('\n', found)}");
    }

    /// <summary>Every home named still unpacks, so one that no longer does is taken off the list rather than left to let a
    /// later change through unread.</summary>
    private static void Each_home_named_still_unpacks()
    {
        string[] idle = [.. Homes.Where(h => SourceFiles.Lines(Unpacks, under: [h.File]).Count == 0).Select(h => $"{h.File}: {h.Why}")];
        Assert.True(idle.Length == 0, $"These homes unpack nothing any more, so the list lets through what it no longer needs to: take them off it:\n{string.Join('\n', idle)}");
    }
}
