using System.IO.Compression;
using System.Reflection.Metadata;
using System.Text;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.Debugger;

/// <summary>What a module's symbols say of a document beyond its lines, for a frame whose file is on no disk the client
/// reads (a library's, built elsewhere): its text where the symbols carry it, as a decompile's always do, the address its
/// Source Link maps it to, and the hash of its text. Read from the symbols as they were loaded, each once.</summary>
public partial class ModuleMetadataReader
{
    private static readonly Guid EmbeddedSourceKind = new("0E8A571B-6926-466E-B4AD-8AB04611F5FE");
    private static readonly Guid SourceLinkKind = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");
    private static readonly Guid Sha256Kind = new("8829D00F-11B8-4213-878B-770E8597AC16");
    private static readonly Guid Sha1Kind = new("FF1816EC-AA5E-4D10-87F7-6F4963833460");

    /// <summary>The symbols' documents by name and their Source Link map, read once for the symbols they were read from.</summary>
    private (MetadataReader Reader, Dictionary<string, DocumentHandle> Documents, Dictionary<string, string> SourceLink)? _sources;

    private (Dictionary<string, DocumentHandle> Documents, Dictionary<string, string> SourceLink)? Sources()
    {
        if (_pdbMetadataReader is not { } reader)
        {
            return null;
        }
        if (_sources is { } read && read.Reader == reader)
        {
            return (read.Documents, read.SourceLink);
        }
        Dictionary<string, DocumentHandle> documents = new(StringComparer.Ordinal);
        foreach (DocumentHandle handle in reader.Documents)
        {
            documents.TryAdd(reader.GetString(reader.GetDocument(handle).Name), handle);
        }
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach (CustomDebugInformationHandle handle in reader.GetCustomDebugInformation(EntityHandle.ModuleDefinition))
        {
            CustomDebugInformation information = reader.GetCustomDebugInformation(handle);
            if (reader.GetGuid(information.Kind) != SourceLinkKind)
            {
                continue;
            }
            try
            {
                using JsonDocument json = JsonDocument.Parse(reader.GetBlobBytes(information.Value));
                foreach (JsonProperty document in JsonMembers.Properties(json.RootElement, "documents"))
                {
                    if (document.Value.ValueKind == JsonValueKind.String)
                    {
                        map[document.Name.Replace('\\', '/')] = document.Value.GetString()!;
                    }
                }
            }
            catch (JsonException)
            {
                // A map that does not read maps nothing.
            }
        }
        _sources = (reader, documents, map);
        return (documents, map);
    }

    /// <summary>Whether the symbols carry a document's text.</summary>
    public bool EmbedsSource(string document) => EmbeddedBlob(document) is not null;

    /// <summary>A document's text as the symbols carry it, or null where they carry none.</summary>
    public string? EmbeddedSource(string document)
    {
        if (EmbeddedBlob(document) is not { } blob)
        {
            return null;
        }
        // The blob is a format (0 for text as it is, else its length once inflated) and then the text, deflated or not.
        BlobReader read = blob;
        int format = read.ReadInt32();
        byte[] rest = read.ReadBytes(read.RemainingBytes);
        byte[] bytes;
        if (format == 0)
        {
            bytes = rest;
        }
        else
        {
            using DeflateStream inflating = new(new MemoryStream(rest), CompressionMode.Decompress);
            using MemoryStream inflated = new(format);
            inflating.CopyTo(inflated);
            bytes = inflated.ToArray();
        }
        using StreamReader text = new(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return text.ReadToEnd();
    }

    private BlobReader? EmbeddedBlob(string document)
    {
        if (Sources() is not { } sources || !sources.Documents.TryGetValue(document, out DocumentHandle handle) || _pdbMetadataReader is not { } reader)
        {
            return null;
        }
        foreach (CustomDebugInformationHandle custom in reader.GetCustomDebugInformation(handle))
        {
            CustomDebugInformation information = reader.GetCustomDebugInformation(custom);
            if (reader.GetGuid(information.Kind) == EmbeddedSourceKind)
            {
                return reader.GetBlobReader(information.Value);
            }
        }
        return null;
    }

    /// <summary>The address the symbols' Source Link maps a document to: an exact entry, else the longest pattern ending in *
    /// that it starts with, the rest put in the *'s place; null where none does.</summary>
    public string? SourceLinkOf(string document)
    {
        if (Sources() is not { SourceLink.Count: > 0 } sources)
        {
            return null;
        }
        string path = document.Replace('\\', '/');
        if (sources.SourceLink.TryGetValue(path, out string? exact))
        {
            return exact;
        }
        foreach ((string pattern, string url) in sources.SourceLink.OrderByDescending(m => m.Key.Length))
        {
            if (pattern.EndsWith('*') && path.StartsWith(pattern[..^1], StringComparison.Ordinal) && url.Contains('*', StringComparison.Ordinal))
            {
                return url.Replace("*", path[(pattern.Length - 1)..], StringComparison.Ordinal);
            }
        }
        return null;
    }

    /// <summary>The hash of a document's text the symbols record, by the protocol's name of its algorithm and in hex; null for
    /// one they record none of, or of an algorithm the protocol does not name.</summary>
    public (string Algorithm, string Hash)? ChecksumOf(string document)
    {
        if (Sources() is not { } sources || !sources.Documents.TryGetValue(document, out DocumentHandle handle) || _pdbMetadataReader is not { } reader)
        {
            return null;
        }
        Document read = reader.GetDocument(handle);
        if (read.Hash.IsNil || read.HashAlgorithm.IsNil)
        {
            return null;
        }
        Guid algorithm = reader.GetGuid(read.HashAlgorithm);
        string? named = algorithm == Sha256Kind ? "SHA256" : algorithm == Sha1Kind ? "SHA1" : null;
        return named is null ? null : (named, Convert.ToHexString(reader.GetBlobBytes(read.Hash)));
    }
}
