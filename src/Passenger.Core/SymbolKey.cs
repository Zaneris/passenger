using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Passenger.Core;

/// <summary>A library's portable PDB as a symbol server keeps it, named by the assembly's debug directory: its key (the
/// file's name, its id with FFFFFFFF where a Windows PDB's age would be, the name again) and the checksums of it the
/// assembly holds, which NuGet's server asks a request to name. Every request Passenger makes of a symbol server is this
/// one's (<see cref="FetchAsync"/>), of the servers <see cref="Servers"/> lets be asked.</summary>
public sealed record SymbolKey(string Name, Guid Id, uint Stamp, IReadOnlyList<string> Checksums)
{
    /// <summary>The one symbol server every request for a library's symbols goes to in place of those Settings lists: a
    /// stand-in's address (the test run's, where nothing listens).</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_SYMBOLS";

    /// <summary>A symbol server's answer may be some tens of megabytes, a slow server's some seconds coming.</summary>
    private static readonly HttpClient Served = OutboundHttp.Client(TimeSpan.FromSeconds(30), most: 256L << 20);

    /// <summary>The server <see cref="Variable"/> names (<see cref="EnvironmentValues.Address(string, string)"/>), its
    /// folder's address; null while it is unset.</summary>
    public static Uri? StandIn =>
        EnvironmentValues.Address(Variable, "of the symbol server every request for a library's symbols goes to instead") is { } named ? WebAddress.Folder(named) : null;

    /// <summary>A symbol server's address as requests are made of it, the folder it names: one that is HTTPS, or http on
    /// this machine; null for any other, which is never asked.</summary>
    public static Uri? Server(string address) => WebAddress.Of(address) is { } server && WebAddress.Secure(server) ? WebAddress.Folder(server) : null;

    /// <summary>The symbol servers asked in turn of those listed, each by <see cref="Server"/>: one it refuses passed over,
    /// said in <paramref name="passedOver"/>.</summary>
    public static IReadOnlyList<Uri> Servers(IEnumerable<string> addresses, Action<string>? passedOver = null)
    {
        List<Uri> servers = [];
        foreach (string address in addresses)
        {
            if (Server(address) is { } server)
            {
                servers.Add(server);
                continue;
            }
            passedOver?.Invoke($"Symbol server {address} passed over: no HTTPS address, nor http on this machine");
        }
        return servers;
    }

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

    /// <summary>The PDB asked of each symbol server in turn (<see cref="Servers"/>), the first answer that is the PDB this key
    /// names; null where none gives it. A server that cannot be reached, or gives something else, is passed over, said in
    /// <paramref name="log"/>; <paramref name="cancel"/> ends the asking.</summary>
    public async Task<byte[]?> FetchAsync(IReadOnlyList<Uri> servers, Action<string>? log, CancellationToken cancel)
    {
        foreach (Uri server in servers)
        {
            try
            {
                using HttpRequestMessage request = RequestAt(server);
                using HttpResponseMessage response = await Served.SendAsync(request, cancel).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    log?.Invoke($"Symbol server {server} has no {Name} of id {Id:N} ({(int)response.StatusCode})");
                    continue;
                }
                byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
                if (!IsNamed(bytes))
                {
                    log?.Invoke($"Symbol server {server} gave a {Name} that is not the one of id {Id:N}");
                    continue;
                }
                log?.Invoke($"Symbol server {server} gave {Name} of id {Id:N}");
                return bytes;
            }
            catch (Exception error) when (error is HttpRequestException or IOException || error is TaskCanceledException && !cancel.IsCancellationRequested)
            {
                log?.Invoke($"Symbol server {server} was not reached for {Name}: {error.Message}");
            }
        }
        return null;
    }

    /// <summary>The request for it of a symbol server, whose address ends in '/'.</summary>
    private HttpRequestMessage RequestAt(Uri server)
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

    /// <summary>Whether bytes are the portable PDB this key names.</summary>
    private bool IsNamed(byte[] bytes)
    {
        try
        {
            using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.Create(bytes));
            return Names(provider.GetMetadataReader());
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }
}
