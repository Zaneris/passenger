using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Passenger.WindowsForms.Build;

/// <summary>Where a person changes a package an app is built with: the line that names it, in the project or among the versions of all projects, or that of what brings it, as
/// the restore wrote it down (project.assets.json).</summary>
internal static class PackagePlaces
{
    /// <summary>The place of a package, and what brings it where the project doesn't name it itself.</summary>
    /// <param name="files">The files that may name it, by their paths, those looked in first in front; the first is taken where none does.</param>
    public static (string File, int Line, int Column, string? By) Of(string package, JsonElement assets, IReadOnlyList<(string Path, string Text)> files)
    {
        string by = Bringer(package, assets) ?? package;
        foreach ((string path, string text) in files)
        {
            if (Named(text, by) is { } line)
            {
                return (path, line.LineNumber, line.LinePosition - 1, Given(by));
            }
        }
        return (files[0].Path, 1, 1, Given(by));

        string? Given(string named) => named.Equals(package, StringComparison.OrdinalIgnoreCase) ? null : named;
    }

    /// <summary>What the project names itself, by which a package comes: the package where that is one of these, else the nearest one that needs it.</summary>
    private static string? Bringer(string package, JsonElement assets)
    {
        Dictionary<string, List<string>> needs = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty library in Members(assets, "targets").SelectMany(target => target.Value.EnumerateObject()))
        {
            if (library.Value.TryGetProperty("dependencies", out JsonElement needed))
            {
                string name = library.Name.Split('/')[0];
                (needs.TryGetValue(name, out List<string>? had) ? had : needs[name] = []).AddRange(needed.EnumerateObject().Select(each => each.Name));
            }
        }
        Queue<(string Name, string From)> left = new(Members(assets, "projectFileDependencyGroups").SelectMany(group => group.Value.EnumerateArray()).Select(each => each.GetString()!.Split(' ')[0]).Select(name => (name, name)));
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        while (left.TryDequeue(out (string Name, string From) next))
        {
            if (next.Name.Equals(package, StringComparison.OrdinalIgnoreCase))
            {
                return next.From;
            }
            foreach (string needed in seen.Add(next.Name) && needs.TryGetValue(next.Name, out List<string>? all) ? all : [])
            {
                left.Enqueue((needed, next.From));
            }
        }
        return null;
    }

    private static IEnumerable<JsonProperty> Members(JsonElement assets, string name) => assets.TryGetProperty(name, out JsonElement held) ? held.EnumerateObject() : [];

    /// <summary>The element of an MSBuild file that names a package, or a project by its file's name; null where none does.</summary>
    private static IXmlLineInfo? Named(string text, string name)
    {
        try
        {
            return XDocument.Parse(text, LoadOptions.SetLineInfo).Descendants().FirstOrDefault(each => each.Name.LocalName switch
            {
                "PackageReference" or "PackageVersion" => Includes(each).Equals(name, StringComparison.OrdinalIgnoreCase),
                "ProjectReference" => Path.GetFileNameWithoutExtension(Includes(each).Replace('\\', '/')).Equals(name, StringComparison.OrdinalIgnoreCase),
                _ => false,
            });
        }
        catch (XmlException)
        {
            return null;
        }

        static string Includes(XElement each) => ((string?)each.Attribute("Include") ?? (string?)each.Attribute("Update") ?? string.Empty).Trim();
    }
}
