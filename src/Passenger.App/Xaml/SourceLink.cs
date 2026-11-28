using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Xaml;

/// <summary>A library's own files, read where its build says they are: what a theme's XAML compiled away (Fluent's
/// Button.xaml) for go to declaration into a control's template. Its answer is a local file to open read-only.</summary>
public interface ILibraryFiles
{
    /// <summary>A file of the project an assembly was built from, by its path in that project (<c>/Controls/Button.xaml</c>);
    /// null when it cannot be had, with why in <paramref name="why"/>.</summary>
    Task<string?> FileAsync(string assembly, string assemblyName, string path, IProgress<Words>? why, CancellationToken cancel);
}

/// <summary>A library's files through its Source Link: the portable PDB its assembly names, from NuGet's symbol server
/// (<c>PASSENGER_SYMBOLS</c> names another), its Source Link map from the build's paths to the repository's, and the
/// project folder its documents are in; each file downloaded once over HTTPS (<see cref="OutboundHttp"/>) into
/// MetadataAsSource/SourceLink/, which the
/// editor shows read-only, written whole or not at all and never outside its assembly version's folder.</summary>
public sealed class SourceLink : ILibraryFiles
{
    [IdentifierHome]
    public const string Variable = "PASSENGER_SYMBOLS";

    private static readonly Guid SourceLinkKind = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");

    /// <summary>A library's portable PDB is some megabytes, the largest some tens of them.</summary>
    private static readonly HttpClient Http = OutboundHttp.Client(TimeSpan.FromSeconds(20), most: 256 * 1024 * 1024);

    private static readonly Uri NuGets = new("https://symbols.nuget.org/download/symbols/");

    /// <summary>The symbol server asked for PDBs: NuGet's, or the one <see cref="Variable"/> names
    /// (<see cref="EnvironmentValues.Address(string, string)"/>).</summary>
    public static Uri Server =>
        EnvironmentValues.Address(Variable, "of the symbol server PDBs are asked for at instead") is { } named ? WebAddress.Folder(named) : NuGets;

    public async Task<string?> FileAsync(string assembly, string assemblyName, string path, IProgress<Words>? why, CancellationToken cancel)
    {
        // The path comes from the library's own XAML (an include's Source), so it must not lead out of the version's folder.
        (string? folder, string? local) = await BackgroundWork.Run(() => LibrarySources.Entry("SourceLink", assemblyName, assembly) is { } entry
            ? (entry, LibrarySources.Inside(entry, path.Replace('/', Path.DirectorySeparatorChar)))
            : (null, null));
        if (folder is null || local is null)
        {
            why?.Report(XamlWords.OutsideSources(Words.Verbatim(assemblyName), Words.Verbatim(path)));
            return null;
        }
        if (File.Exists(local))
        {
            return local;
        }
        try
        {
            if (await PdbAsync(assembly, folder, cancel) is not { } pdb)
            {
                why?.Report(XamlWords.NoPdb(Words.Verbatim(assemblyName)));
                return null;
            }
            (Dictionary<string, string> map, string? project) = Read(pdb, assemblyName);
            string relative = PathNames.Relative(local, PathNames.Canonical(folder)) ?? Path.GetFileName(local);
            if (project is null || Map(map, project + relative) is not { } url)
            {
                why?.Report(XamlWords.NoSourceLink(Words.Verbatim(assemblyName), Words.Verbatim(path)));
                return null;
            }
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                why?.Report(XamlWords.NotHttps(Words.Verbatim(assemblyName), Words.Verbatim(url)));
                return null;
            }
            using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, new Uri(url));
            byte[] bytes = await DownloadAsync(request, cancel);
            await BackgroundWork.Run(() => LibrarySources.WriteWhole(local, bytes));
            return local;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or BadImageFormatException or JsonException
            or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            why?.Report(XamlWords.NotDownloaded(Words.Verbatim(assemblyName), Words.Verbatim(error.Message)));
            return null;
        }
    }

    /// <summary>The portable PDB an assembly names in its CodeView entry, downloaded once; null for one with none.</summary>
    private static async Task<string?> PdbAsync(string assembly, string folder, CancellationToken cancel)
    {
        CodeViewDebugDirectoryData codeView;
        List<string> checksums = [];
        using (FileStream stream = File.OpenRead(assembly))
        using (PEReader pe = new(stream))
        {
            IReadOnlyList<DebugDirectoryEntry> entries = pe.ReadDebugDirectory();
            DebugDirectoryEntry? entry = entries.Where(e => e.Type == DebugDirectoryEntryType.CodeView).Cast<DebugDirectoryEntry?>().FirstOrDefault();
            if (entry is not { } found)
            {
                return null;
            }
            codeView = pe.ReadCodeViewDebugDirectoryData(found);
            foreach (DebugDirectoryEntry checksum in entries.Where(e => e.Type == DebugDirectoryEntryType.PdbChecksum))
            {
                PdbChecksumDebugDirectoryData data = pe.ReadPdbChecksumDebugDirectoryData(checksum);
                checksums.Add($"{data.AlgorithmName}:{Convert.ToHexString(data.Checksum.AsSpan())}");
            }
        }
        string name = Path.GetFileName(codeView.Path.Replace('\\', '/'));
        if (LibrarySources.Inside(folder, name) is not { } pdb)
        {
            return null;
        }
        if (File.Exists(pdb))
        {
            return pdb;
        }
        // A portable PDB's key on a symbol server is its id with FFFFFFFF where a Windows PDB's age would be.
        Uri url = new(Server, $"{Uri.EscapeDataString(name)}/{codeView.Guid:N}FFFFFFFF/{Uri.EscapeDataString(name)}");
        using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, url);
        // NuGet's symbol server gives a portable PDB only to a request naming the checksum the assembly holds of it.
        if (checksums.Count > 0)
        {
            request.Headers.Add("SymbolChecksum", string.Join(';', checksums));
        }
        byte[] bytes = await DownloadAsync(request, cancel);
        await BackgroundWork.Run(() => LibrarySources.WriteWhole(pdb, bytes));
        return pdb;
    }

    /// <summary>A file at the address a Source Link maps it to, downloaded over HTTPS alone and written whole into
    /// <paramref name="local"/>; null once written, else why not, <paramref name="file"/> naming it.</summary>
    public static async Task<Words?> DownloadAsync(string url, string local, string file, CancellationToken cancel)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps)
        {
            return XamlWords.NotHttps(Words.Verbatim(file), Words.Verbatim(url));
        }
        try
        {
            using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, address);
            byte[] bytes = await DownloadAsync(request, cancel);
            await BackgroundWork.Run(() => LibrarySources.WriteWhole(local, bytes));
            return null;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException
            or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return XamlWords.NotDownloaded(Words.Verbatim(file), Words.Verbatim(error.Message));
        }
    }

    /// <summary>A request's answer whole; an <see cref="HttpRequestException"/> for one that does not succeed.</summary>
    private static async Task<byte[]> DownloadAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        using HttpResponseMessage response = await Http.SendAsync(request, cancel);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancel);
    }

    /// <summary>A PDB's Source Link map, and the folder of the project the assembly was built from: the one of its
    /// documents' folders named after the assembly, else their common folder.</summary>
    private static (Dictionary<string, string> Map, string? Project) Read(string pdb, string assemblyName)
    {
        using FileStream stream = File.OpenRead(pdb);
        using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(stream);
        MetadataReader reader = provider.GetMetadataReader();
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach (CustomDebugInformationHandle handle in reader.GetCustomDebugInformation(EntityHandle.ModuleDefinition))
        {
            CustomDebugInformation information = reader.GetCustomDebugInformation(handle);
            if (reader.GetGuid(information.Kind) != SourceLinkKind)
            {
                continue;
            }
            using JsonDocument json = JsonDocument.Parse(reader.GetBlobBytes(information.Value));
            foreach (JsonProperty document in JsonMembers.Properties(json.RootElement, "documents"))
            {
                map[document.Name.Replace('\\', '/')] = document.Value.ValueKind == JsonValueKind.String ? document.Value.GetString()! : string.Empty;
            }
        }
        List<string> folders = [.. reader.Documents.Select(d => reader.GetString(reader.GetDocument(d).Name).Replace('\\', '/'))
            .Select(p => p[..(p.LastIndexOf('/') + 1)])];
        string? project = folders.Where(f => f.EndsWith($"/{assemblyName}/", StringComparison.Ordinal)).OrderBy(f => f.Length).FirstOrDefault()
            ?? Common(folders);
        return (map, project);
    }

    private static string? Common(List<string> folders)
    {
        if (folders.Count == 0)
        {
            return null;
        }
        string common = folders[0];
        foreach (string folder in folders)
        {
            while (!folder.StartsWith(common, StringComparison.Ordinal))
            {
                common = common[..(common.TrimEnd('/').LastIndexOf('/') + 1)];
            }
        }
        return common.Length > 0 ? common : null;
    }

    /// <summary>A build path's URL by a Source Link map: an exact entry, else the longest pattern ending in * it starts
    /// with, the rest put in the *'s place.</summary>
    private static string? Map(Dictionary<string, string> map, string path)
    {
        if (map.TryGetValue(path, out string? exact))
        {
            return exact;
        }
        foreach ((string pattern, string url) in map.OrderByDescending(m => m.Key.Length))
        {
            if (pattern.EndsWith('*') && path.StartsWith(pattern[..^1], StringComparison.Ordinal) && url.Contains('*', StringComparison.Ordinal))
            {
                return url.Replace("*", path[(pattern.Length - 1)..], StringComparison.Ordinal);
            }
        }
        return null;
    }
}
