using System.Text.Json;
using System.Text.Json.Nodes;

namespace Passenger.WindowsForms.Build;

/// <summary>Names the assemblies written for Windows Forms in the .deps.json of what runs over them, the designer's host or an app, each below its folder, so the
/// runtime it starts on has them among its own and the notices know whose they are: in place of its own where it has one too (System.Drawing.Primitives,
/// Microsoft.Win32.Registry, System.Security.Principal.Windows), as the newer file. What answers Win32 and draws is left out of the host's, so it never stands for what a program's own
/// dependencies bring: it is loaded apart (Passenger.FormsLayer).</summary>
public static class Dependencies
{
    /// <summary>A file version past any of Microsoft's, by which the host takes the file over the runtime's of the same assembly.</summary>
    private const string Newest = "9999.0.0.0";

    /// <summary>What the name of an assembly's package begins with where it is Passenger's own, which no notice names.</summary>
    private const string Ours = "Passenger.";

    private static readonly string[] Apart = ["Passenger.Win32/", "SkiaSharp", "HarfBuzzSharp"];

    /// <summary>Names files in the .deps.json at <paramref name="deps"/>, below <paramref name="folder"/>: each package as
    /// Id/Version, the files of it after it, and the first two numbers of its version those of its assemblies.</summary>
    public static void Write(string deps, string folder, IReadOnlyList<string> packages)
    {
        List<(string Package, List<string> Files)> given = [];
        foreach (string each in packages)
        {
            if (!each.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                given.Add((each, []));
            }
            else if (given.Count > 0)
            {
                given[^1].Files.Add(Path.GetFileName(each));
            }
            else
            {
                throw new EditException($"{each} is a file of no package named before it");
            }
        }
        JsonObject root = JsonNode.Parse(File.ReadAllText(deps)) as JsonObject ?? throw new EditException($"{deps} is no JSON object");
        string target = (string?)root["runtimeTarget"]?["name"] ?? throw new EditException($"{deps} names no target");
        JsonObject libraries = root["targets"]?[target] as JsonObject ?? throw new EditException($"{deps} has nothing for {target}");
        HashSet<string> names = new(given.SelectMany(package => package.Files), StringComparer.OrdinalIgnoreCase);
        foreach (string library in libraries.Select(library => library.Key).ToArray())
        {
            if (Apart.Any(apart => library.StartsWith(apart, StringComparison.Ordinal)) || given.Any(package => package.Package == library))
            {
                libraries.Remove(library);
                (root["libraries"] as JsonObject)?.Remove(library);
                continue;
            }
            (libraries[library]!["dependencies"] as JsonObject)?.Where(each => Apart.Any(apart => (each.Key + "/").StartsWith(apart, StringComparison.Ordinal))).Select(each => each.Key).ToList()
                .ForEach(each => ((JsonObject)libraries[library]!["dependencies"]!).Remove(each));
            // A self-contained host names its runtime's files here too: those written take their place.
            if (libraries[library]!["runtime"] is JsonObject runtime)
            {
                runtime.Select(asset => asset.Key).Where(asset => names.Contains(Path.GetFileName(asset))).ToList().ForEach(asset => runtime.Remove(asset));
            }
        }
        foreach ((string package, List<string> files) in given)
        {
            JsonObject assets = [];
            foreach (string name in files.Order(StringComparer.Ordinal))
            {
                assets[$"{folder}/{name}"] = new JsonObject { ["assemblyVersion"] = $"{Version.Parse(package[(package.IndexOf('/', StringComparison.Ordinal) + 1)..].Split('-')[0]).ToString(2)}.0.0", ["fileVersion"] = Newest, ["localPath"] = $"{folder}/{name}" };
            }
            libraries[package] = new JsonObject { ["runtime"] = assets };
            (root["libraries"] as JsonObject)![package] = new JsonObject { ["type"] = package.StartsWith(Ours, StringComparison.Ordinal) ? "project" : "package", ["serviceable"] = false, ["sha512"] = string.Empty, ["path"] = package.ToLowerInvariant() };
        }
        File.WriteAllText(deps, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
