using System.Reflection.Metadata;
using System.Text.Json;

namespace Passenger.Core;

/// <summary>A portable PDB's Source Link map, naming each of the build's documents by the address it can be downloaded
/// from: read from the PDB's custom debug information, and asked of a document's path.</summary>
public static class SourceLinkMaps
{
    /// <summary>The kind of custom debug information that holds the map.</summary>
    private static readonly Guid Kind = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");

    /// <summary>The map a PDB holds, each build path with forward slashes: a map that does not read maps nothing, and an
    /// entry whose address is no string is passed over.</summary>
    public static Dictionary<string, string> Read(MetadataReader reader)
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        foreach (CustomDebugInformationHandle handle in reader.GetCustomDebugInformation(EntityHandle.ModuleDefinition))
        {
            CustomDebugInformation information = reader.GetCustomDebugInformation(handle);
            if (reader.GetGuid(information.Kind) != Kind)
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
        return map;
    }

    /// <summary>A build path's address by a map: an exact entry, else the longest pattern ending in * that it starts with,
    /// the rest put in the *'s place; null where none does.</summary>
    public static string? AddressOf(IReadOnlyDictionary<string, string> map, string path)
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
