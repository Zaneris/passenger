using System.Reflection.Metadata;
using Passenger.Core;

namespace Passenger.Debugger;

/// <summary>What a module's symbols say of a document beyond its lines, for a frame whose file is on no disk the client
/// reads (a library's, built elsewhere): its text where the symbols carry it, as a decompile's always do, the address its
/// Source Link maps it to, and the hash of its text. Read from the symbols as they were loaded, each once.</summary>
public partial class ModuleMetadataReader
{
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
        Dictionary<string, string> map = SourceLinkMaps.Read(reader);
        _sources = (reader, documents, map);
        return (documents, map);
    }

    /// <summary>Whether the symbols carry a document's text.</summary>
    public bool EmbedsSource(string document) => Document(document) is { } at && PortablePdbs.EmbedsText(at.Reader, at.Handle);

    /// <summary>A document's text as the symbols carry it (<see cref="PortablePdbs.EmbeddedText"/>), or null where they carry
    /// none Passenger reads.</summary>
    public string? EmbeddedSource(string document) => Document(document) is { } at ? PortablePdbs.EmbeddedText(at.Reader, at.Handle) : null;

    /// <summary>A document of the symbols by its name, with the reader of them it is of.</summary>
    private (MetadataReader Reader, DocumentHandle Handle)? Document(string document) =>
        Sources() is { } sources && sources.Documents.TryGetValue(document, out DocumentHandle handle) && _pdbMetadataReader is { } reader ? (reader, handle) : null;

    /// <summary>The address the symbols' Source Link maps a document to: an exact entry, else the longest pattern ending in *
    /// that it starts with, the rest put in the *'s place; null where none does.</summary>
    public string? SourceLinkOf(string document)
    {
        if (Sources() is not { SourceLink.Count: > 0 } sources)
        {
            return null;
        }
        return SourceLinkMaps.AddressOf(sources.SourceLink, document.Replace('\\', '/'));
    }

    /// <summary>The document whose text's recorded hash is one of those given, by its name; null for none.</summary>
    public string? DocumentHashed(IReadOnlyList<(string Algorithm, string Hash)> hashes) =>
        Sources() is { } sources ? sources.Documents.Keys.FirstOrDefault(document => ChecksumOf(document) is { } recorded && hashes.Contains(recorded)) : null;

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
