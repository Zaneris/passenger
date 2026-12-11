using System.IO.Compression;
using System.Reflection.Metadata;
using System.Text;

namespace Passenger.Core;

/// <summary>What a build's portable PDB embeds of its sources: the code a source generator wrote is embedded whole, so the
/// code a program runs is read there as its build made it. Framework-free, since Passenger's extension inside Roslyn's
/// server compiles it in.</summary>
public static class PortablePdbs
{
    /// <summary>The kind of custom debug information that holds a document's embedded text.</summary>
    private static readonly Guid EmbeddedSource = new("0E8A571B-6926-466E-B4AD-8AB04611F5FE");

    /// <summary>The most a document's embedded text unpacks to, 64 MB: as large as the editor opens a file as text
    /// (<c>OpenDocument.LargestText</c>). A PDB from a package or a symbol server saying more is read as embedding none.</summary>
    public const int MostEmbedded = 64 * 1024 * 1024;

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

    /// <summary>The text a PDB's reader embeds of one of its documents; null where it embeds none, or none Passenger reads
    /// (<see cref="EmbeddedBytes"/>). A blob that does not inflate throws <see cref="InvalidDataException"/>, one cut short
    /// <see cref="EndOfStreamException"/> or <see cref="BadImageFormatException"/>.</summary>
    public static string? EmbeddedText(MetadataReader reader, DocumentHandle document)
    {
        foreach (CustomDebugInformationHandle information in reader.GetCustomDebugInformation(document))
        {
            CustomDebugInformation embedded = reader.GetCustomDebugInformation(information);
            if (reader.GetGuid(embedded.Kind) == EmbeddedSource)
            {
                BlobReader blob = reader.GetBlobReader(embedded.Value);
                return EmbeddedBytes(blob.ReadInt32(), blob.ReadBytes(blob.RemainingBytes)) is { } bytes ? Encoding.UTF8.GetString(bytes) : null;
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
}
