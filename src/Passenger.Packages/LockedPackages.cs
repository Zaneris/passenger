using System.Text.Json;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>The packages a lock file (packages.lock.json) holds, whether its project references them or gets them through
/// others.</summary>
public static class LockedPackages
{
    /// <summary>The ids a lock file holds, every framework's; none where it is not there or does not read as one.</summary>
    public static IReadOnlySet<string> In(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Read(stream);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new HashSet<string>();
        }
    }

    /// <summary>The ids a lock file's text holds, each project it depends on left out.</summary>
    public static IReadOnlySet<string> Read(Stream text)
    {
        HashSet<string> held = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            using JsonDocument read = JsonDocument.Parse(text);
            JsonElement? frameworks = JsonMembers.Object(read.RootElement, "dependencies");
            foreach (JsonProperty framework in JsonMembers.Properties(read.RootElement, "dependencies"))
            {
                held.UnionWith(JsonMembers.Properties(frameworks, framework.Name).Where(p => JsonMembers.Text(p.Value, "type") != "Project").Select(p => p.Name));
            }
        }
        catch (JsonException)
        {
            // A restore writing it, or one cut short: nothing said.
        }
        return held;
    }
}
