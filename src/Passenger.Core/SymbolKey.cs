using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Passenger.Core;

/// <summary>A library's portable PDB as a symbol server keeps it, named by the assembly's debug directory: its key (the
/// file's name, its id with FFFFFFFF where a Windows PDB's age would be, the name again) and the checksums of it the
/// assembly holds, which NuGet's server asks a request to name. Every request Passenger makes of a symbol server is this
/// one's (<see cref="RequestAt"/>).</summary>
public sealed record SymbolKey(string Name, Guid Id, uint Stamp, IReadOnlyList<string> Checksums)
{
    /// <summary>The portable PDB an assembly names; null for one that names none.</summary>
    public static SymbolKey? Of(PEReader assembly)
    {
        IReadOnlyList<DebugDirectoryEntry> entries = assembly.ReadDebugDirectory();
        // A portable PDB's CodeView entry says so by its minor version, 'PM'.
        if (entries.FirstOrDefault(e => e.Type == DebugDirectoryEntryType.CodeView && e.MinorVersion == 0x504d) is not { DataSize: > 0 } codeView)
        {
            return null;
        }
        CodeViewDebugDirectoryData named = assembly.ReadCodeViewDebugDirectoryData(codeView);
        List<string> checksums = [];
        foreach (DebugDirectoryEntry entry in entries.Where(e => e.Type == DebugDirectoryEntryType.PdbChecksum))
        {
            PdbChecksumDebugDirectoryData checksum = assembly.ReadPdbChecksumDebugDirectoryData(entry);
            checksums.Add($"{checksum.AlgorithmName}:{Convert.ToHexString(checksum.Checksum.AsSpan())}");
        }
        string name = Path.GetFileName(named.Path.Replace('\\', '/'));
        return name.Length == 0 ? null : new SymbolKey(name, named.Guid, codeView.Stamp, checksums);
    }

    /// <summary>The request for it of a symbol server, whose address ends in '/'.</summary>
    public HttpRequestMessage RequestAt(Uri server)
    {
        HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, new Uri(server, $"{Uri.EscapeDataString(Name)}/{Id:N}FFFFFFFF/{Uri.EscapeDataString(Name)}"));
        if (Checksums.Count > 0)
        {
            request.Headers.Add("SymbolChecksum", string.Join(';', Checksums));
        }
        return request;
    }

    /// <summary>Whether a portable PDB read is this one, by the id the assembly names it by.</summary>
    public bool Names(MetadataReader pdb) => pdb.DebugMetadataHeader is { } header && new BlobContentId(header.Id) == new BlobContentId(Id, Stamp);
}
