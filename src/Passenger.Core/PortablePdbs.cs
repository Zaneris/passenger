using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;

namespace Passenger.Core;

/// <summary>What a build's portable PDB embeds of its sources: the code a source generator wrote is embedded whole, so the
/// code a program runs is read there as its build made it; and a module's own portable PDB, beside it or embedded in it,
/// one embedded opened only once what it says it unpacks to is held to <see cref="MostEmbeddedPdb"/>. Framework-free, since
/// Passenger's extension inside Roslyn's server and the WPF inspector compile it in.</summary>
public static class PortablePdbs
{
    /// <summary>The kind of custom debug information that holds a document's embedded text.</summary>
    private static readonly Guid EmbeddedSource = new("0E8A571B-6926-466E-B4AD-8AB04611F5FE");

    private static readonly Guid Sha256Kind = new("8829D00F-11B8-4213-878B-770E8597AC16");
    private static readonly Guid Sha1Kind = new("FF1816EC-AA5E-4D10-87F7-6F4963833460");

    /// <summary>The most a document's embedded text unpacks to, 64 MB: as large as the editor opens a file as text
    /// (<c>OpenDocument.LargestText</c>). A PDB from a package or a symbol server saying more is read as embedding none.</summary>
    public const int MostEmbedded = 64 * 1024 * 1024;

    /// <summary>The most a module's embedded PDB unpacks to, 256 MB, where the largest portable PDB a package carries is a few
    /// megabytes: System.Reflection.Metadata makes room for all a module says before it unpacks a byte, so one saying more is
    /// read as embedding none.</summary>
    public const int MostEmbeddedPdb = 256 * 1024 * 1024;

    /// <summary>The signature before an embedded PDB's length and its deflated bytes, "MPDB".</summary>
    private const uint EmbeddedPdbSignature = 0x4244504D;

    /// <summary>The first bytes of a PDB in Windows' own format, a multi-stream file of pages, as DebugType full and pdbonly write
    /// it on Windows.</summary>
    public static ReadOnlySpan<byte> WindowsMagic => "Microsoft C/C++ MSF 7.00\r\n\u001aDS\0\0\0"u8;

    /// <summary>Each document of the PDB at <paramref name="pdb"/> whose name <paramref name="named"/> takes and whose text it
    /// embeds, by its name as the PDB records it; none where the PDB is not there, is being written, or is no portable one.</summary>
    public static IReadOnlyList<(string Document, string Text)> EmbeddedSources(string pdb, Func<string, bool> named)
    {
        List<(string, string)> found = [];
        try
        {
            using FileStream stream = File.OpenRead(pdb);
            using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(stream);
            MetadataReader reader = provider.GetMetadataReader();
            foreach (DocumentHandle handle in reader.Documents)
            {
                string name = reader.GetString(reader.GetDocument(handle).Name);
                if (named(name) && EmbeddedText(reader, handle) is { } text)
                {
                    found.Add((name, text));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidDataException)
        {
            // No PDB a build finished writing: nothing of it is read.
        }
        return found;
    }

    /// <summary>The text a PDB's reader embeds of one of its documents, every reader's of it (the debugger's, the XAML
    /// core's): its bytes as UTF-8, else in the encoding a byte order mark at their start names, the mark no part of the
    /// text, as an editor reads the file; null where it embeds none, or none Passenger reads (<see cref="EmbeddedBytes"/>).
    /// A blob that does not inflate throws <see cref="InvalidDataException"/>, one cut short <see cref="EndOfStreamException"/>
    /// or <see cref="BadImageFormatException"/>.</summary>
    public static string? EmbeddedText(MetadataReader reader, DocumentHandle document)
    {
        if (EmbeddedBlob(reader, document) is not { } found)
        {
            return null;
        }
        BlobReader blob = found;
        if (EmbeddedBytes(blob.ReadInt32(), blob.ReadBytes(blob.RemainingBytes)) is not { } bytes)
        {
            return null;
        }
        using StreamReader text = new(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return text.ReadToEnd();
    }

    /// <summary>The hash of a document's text a PDB records, by the debug protocol's name of its algorithm and in hex; null for one it
    /// records none of, or of an algorithm the protocol does not name.</summary>
    public static (string Algorithm, string Hash)? ChecksumOf(MetadataReader reader, DocumentHandle document)
    {
        Document read = reader.GetDocument(document);
        if (read.Hash.IsNil || read.HashAlgorithm.IsNil)
        {
            return null;
        }
        Guid algorithm = reader.GetGuid(read.HashAlgorithm);
        string? named = algorithm == Sha256Kind ? "SHA256" : algorithm == Sha1Kind ? "SHA1" : null;
        return named is null ? null : (named, Convert.ToHexString(reader.GetBlobBytes(read.Hash)));
    }

    /// <summary>Whether a PDB's reader embeds a text of one of its documents, read or not.</summary>
    public static bool EmbedsText(MetadataReader reader, DocumentHandle document) => EmbeddedBlob(reader, document) is not null;

    /// <summary>The blob of a document's embedded text, or null where its PDB embeds none.</summary>
    private static BlobReader? EmbeddedBlob(MetadataReader reader, DocumentHandle document)
    {
        foreach (CustomDebugInformationHandle information in reader.GetCustomDebugInformation(document))
        {
            CustomDebugInformation embedded = reader.GetCustomDebugInformation(information);
            if (reader.GetGuid(embedded.Kind) == EmbeddedSource)
            {
                return reader.GetBlobReader(embedded.Value);
            }
        }
        return null;
    }

    /// <summary>An embedded text's bytes from its blob's format (0 for the rest as it is, else the length it inflates to) and
    /// the rest, inflated into that length and no further: null, as no text Passenger reads, where it says more than
    /// <see cref="MostEmbedded"/> or inflates to more than it says.</summary>
    public static byte[]? EmbeddedBytes(int format, byte[] rest)
    {
        if (format == 0)
        {
            return rest;
        }
        if (format is < 0 or > MostEmbedded)
        {
            return null;
        }
        byte[] inflated = new byte[format];
        using DeflateStream deflate = new(new MemoryStream(rest), CompressionMode.Decompress);
        deflate.ReadExactly(inflated);
        return deflate.ReadByte() < 0 ? inflated : null;
    }

    /// <summary>A module's embedded portable PDB, opened from its debug directory's <paramref name="entry"/>; null where the
    /// entry says it unpacks past <see cref="MostEmbeddedPdb"/>.</summary>
    public static MetadataReaderProvider? Embedded(PEReader module, DebugDirectoryEntry entry) =>
        UnpacksPast(module, entry) ? null : module.ReadEmbeddedPortablePdbDebugDirectoryData(entry);

    /// <summary>The file name of the PDB an image names, <paramref name="named"/> being a path of the system that built it, whose separators
    /// may be neither of this one's.</summary>
    public static string FileNamed(string named) => named[(named.LastIndexOfAny(['/', '\\']) + 1)..];

    /// <summary>A module's portable PDB as System.Reflection.Metadata finds it, the file beside it its CodeView entry names,
    /// else the one embedded; where that says it unpacks past <see cref="MostEmbeddedPdb"/>, the file beside it alone, of the
    /// module's id. <paramref name="open"/> gives a file's stream, null where it is not there.</summary>
    public static bool TryOpenAssociated(PEReader module, string path, Func<string, Stream?> open, [NotNullWhen(true)] out MetadataReaderProvider? provider)
    {
        IReadOnlyList<DebugDirectoryEntry> entries = module.ReadDebugDirectory();
        if (!entries.Any(e => UnpacksPast(module, e)))
        {
            return module.TryOpenAssociatedPortablePdb(path, open, out provider, out _) && provider is not null;
        }
        provider = null;
        foreach (DebugDirectoryEntry entry in entries.Where(e => e.IsPortableCodeView))
        {
            CodeViewDebugDirectoryData named = module.ReadCodeViewDebugDirectoryData(entry);
            string beside = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, FileNamed(named.Path));
            if (open(beside) is not { } stream)
            {
                continue;
            }
            MetadataReaderProvider read = MetadataReaderProvider.FromPortablePdbStream(stream);
            bool same = false;
            try
            {
                same = read.GetMetadataReader().DebugMetadataHeader is { } header && new BlobContentId(header.Id) == new BlobContentId(named.Guid, entry.Stamp);
            }
            finally
            {
                if (!same)
                {
                    read.Dispose();
                }
            }
            if (same)
            {
                provider = read;
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether an embedded PDB's entry says it unpacks past <see cref="MostEmbeddedPdb"/>, read where
    /// System.Reflection.Metadata reads it (a loaded image's at its address, a file's at its place in the file); an entry it
    /// cannot read there, or of another kind, is left to the library, which refuses one it cannot read itself.</summary>
    private static bool UnpacksPast(PEReader module, DebugDirectoryEntry entry)
    {
        if (entry.Type != DebugDirectoryEntryType.EmbeddedPortablePdb || entry.DataSize < 8 || !module.IsEntireImageAvailable)
        {
            return false;
        }
        PEMemoryBlock image = module.GetEntireImage();
        int at = module.IsLoadedImage ? entry.DataRelativeVirtualAddress : entry.DataPointer;
        if (at < 0 || at > image.Length - 8)
        {
            return false;
        }
        BlobReader header = image.GetReader(at, 8);
        return header.ReadUInt32() == EmbeddedPdbSignature && header.ReadInt32() is < 0 or > MostEmbeddedPdb;
    }
}
