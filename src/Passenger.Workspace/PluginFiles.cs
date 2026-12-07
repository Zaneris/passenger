using System.Reflection;

namespace Passenger.Workspace;

/// <summary>A file of a plugin of Passenger's as an install writes it into an engine's project (Godot's addon, Unity's
/// package): its path, its text, and whether it is new to the project.</summary>
public sealed record PluginFile(string Path, string Text, bool Made);

/// <summary>A plugin of Passenger's installed into an engine's project one way for every engine: the files Passenger carries,
/// each by its path in the plugin's folder with '/' between folders, written where the project's copy lacks them or holds
/// them otherwise (line breaks aside), so an earlier copy is updated in place and never doubled. Each engine finds its
/// plugin's folder and tells a newer Passenger's copy, which no install writes over, by its own identity and version.</summary>
public static class PluginFiles
{
    /// <summary>A plugin's files as an assembly carries them, every resource named under <paramref name="prefix"/> (its folder
    /// in the assembly's project, ending in '/'): each by its path in the plugin's folder with '/' between folders, with its
    /// text, in the order of their paths.</summary>
    public static IReadOnlyList<(string Name, string Text)> Carried(Assembly assembly, string prefix) =>
        [.. assembly.GetManifestResourceNames()
            .Select(resource => (Resource: resource, Name: resource.Replace('\\', '/')))
            .Where(carried => carried.Name.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(carried => carried.Name, StringComparer.Ordinal)
            .Select(carried =>
            {
                using Stream stream = assembly.GetManifestResourceStream(carried.Resource)
                    ?? throw new System.Diagnostics.UnreachableException($"{assembly.GetName().Name} carries no {carried.Resource}");
                using StreamReader reader = new(stream);
                return (carried.Name[prefix.Length..], reader.ReadToEnd());
            })];

    /// <summary>The carried files to write into a plugin's folder, a file's text now read by <paramref name="read"/> (null
    /// where there is none).</summary>
    public static IReadOnlyList<PluginFile> Differing(string folder, IReadOnlyList<(string Name, string Text)> carried, Func<string, string?> read)
    {
        List<PluginFile> files = [];
        foreach ((string name, string text) in carried)
        {
            string path = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
            string? now = read(path);
            if (now is null || Differs(now, text))
            {
                files.Add(new PluginFile(path, text, now is null));
            }
        }
        return files;
    }

    /// <summary>Whether a file's text is other than the carried one's, line breaks aside.</summary>
    public static bool Differs(string now, string carried) => now.ReplaceLineEndings("\n") != carried.ReplaceLineEndings("\n");
}
