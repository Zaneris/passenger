using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A scene of a Unity project's build's scene list: its path from the project, and whether the build takes it.</summary>
public sealed record UnityBuildScene(string Path, bool Enabled);

/// <summary>What a Unity project defines outside its code that its scripts name by strings, read from its settings as Unity
/// writes them: its tags and layers (TagManager.asset, beside the tags Unity always has), the scenes of its build's scene list
/// (EditorBuildSettings.asset), the Input Manager's axes and buttons (InputManager.asset), and the Input System's actions of its
/// .inputactions assets. Each null where its file is not there, so a name of that kind is told of nothing. Pure.</summary>
public sealed record UnityProjectNames(IReadOnlyList<string>? Tags, IReadOnlyList<string>? Layers, IReadOnlyList<string>? Scenes, IReadOnlyList<string>? Inputs,
    IReadOnlyList<string>? Actions)
{
    public static readonly string TagManager = Path.Combine("ProjectSettings", "TagManager.asset");

    public static readonly string BuildSettings = Path.Combine("ProjectSettings", "EditorBuildSettings.asset");

    public static readonly string InputManager = Path.Combine("ProjectSettings", "InputManager.asset");

    /// <summary>The extension of an Input System's actions asset.</summary>
    public const string ActionsExtension = ".inputactions";

    /// <summary>The tags every project has, which TagManager.asset lists none of.</summary>
    public static readonly IReadOnlyList<string> BuiltInTags = ["Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController"];

    /// <summary>A project's names from its settings' texts (null for a file not there) and its actions assets' texts.</summary>
    public static UnityProjectNames Read(string? tagManager, string? buildSettings, string? inputManager, IEnumerable<string> actionAssets)
    {
        IReadOnlyList<string>? actions = [.. actionAssets.SelectMany(ActionsOf).Distinct(StringComparer.Ordinal)];
        return new UnityProjectNames(
            tagManager is null ? null : [.. BuiltInTags, .. Sequence(tagManager, "tags").Where(t => t.Length > 0 && !BuiltInTags.Contains(t, StringComparer.Ordinal))],
            tagManager is null ? null : [.. Sequence(tagManager, "layers").Where(l => l.Length > 0)],
            buildSettings is null ? null : ScenesOf(buildSettings),
            inputManager is null ? null : [.. Keyed(inputManager, "m_Name").Distinct(StringComparer.Ordinal)],
            actions.Count == 0 ? null : actions);
    }

    /// <summary>The items of a top-level sequence of a settings object (<c>  tags:</c> then <c>  - Enemy</c> each), as YAML reads them.</summary>
    private static IEnumerable<string> Sequence(string text, string key)
    {
        bool inside = false;
        foreach (string line in text.Split('\n'))
        {
            string read = line.TrimEnd('\r');
            if (read.StartsWith("  ", StringComparison.Ordinal) && read.Length > 2 && read[2] is not ' ' and not '-')
            {
                inside = read == $"  {key}:";
                continue;
            }
            if (inside && read.StartsWith("  - ", StringComparison.Ordinal) || inside && read == "  -")
            {
                yield return YamlScalars.Read(read.Length > 4 ? read[4..] : string.Empty);
            }
        }
    }

    /// <summary>Each value of a key wherever it stands in a settings object (<c>m_Name</c> of each axis).</summary>
    private static IEnumerable<string> Keyed(string text, string key)
    {
        foreach (string line in text.Split('\n'))
        {
            string read = line.Trim();
            if (read.StartsWith(key + ":", StringComparison.Ordinal) && YamlScalars.Read(read[(key.Length + 1)..]) is { Length: > 0 } value)
            {
                yield return value;
            }
        }
    }

    /// <summary>The names a scene of the build's scene list is loaded by: its name, its path from the project with and without
    /// its extension, and from its Assets folder with and without it.</summary>
    private static IReadOnlyList<string> ScenesOf(string text)
    {
        List<string> names = [];
        foreach (string path in BuildScenes(text).Select(s => s.Path))
        {
            string bare = path[..^".unity".Length];
            names.Add(Path.GetFileNameWithoutExtension(path));
            names.Add(path);
            names.Add(bare);
            if (path.StartsWith("Assets/", StringComparison.Ordinal))
            {
                names.Add(path["Assets/".Length..]);
                names.Add(bare["Assets/".Length..]);
            }
        }
        return [.. names.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The scenes of the build's scene list (EditorBuildSettings.asset's text), in its order, each with whether the
    /// build takes it (its <c>enabled</c>); a path that names no scene passed over.</summary>
    public static IReadOnlyList<UnityBuildScene> BuildScenes(string text)
    {
        List<UnityBuildScene> scenes = [];
        bool enabled = true;
        foreach (string line in text.Split('\n'))
        {
            string read = line.Trim();
            // Each scene's entry begins "- enabled: 1", its path after it.
            if (read.StartsWith("- ", StringComparison.Ordinal))
            {
                enabled = true;
                read = read[2..].TrimStart();
            }
            if (read.StartsWith("enabled:", StringComparison.Ordinal))
            {
                enabled = YamlScalars.Read(read["enabled:".Length..]) != "0";
            }
            else if (read.StartsWith("path:", StringComparison.Ordinal) && YamlScalars.Read(read["path:".Length..]) is { } path
                && path.EndsWith(".unity", StringComparison.Ordinal))
            {
                scenes.Add(new UnityBuildScene(path, enabled));
            }
        }
        return scenes;
    }

    /// <summary>An actions asset's actions, each by its name and by its map's name before it (<c>Player/Jump</c>), as
    /// FindAction takes either; none for a text that does not read as one.</summary>
    private static IEnumerable<string> ActionsOf(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException)
        {
            yield break;
        }
        using (document)
        {
            foreach (JsonElement map in JsonMembers.Items(document.RootElement, "maps"))
            {
                string? mapName = JsonMembers.Text(map, "name");
                foreach (string action in JsonMembers.Items(map, "actions").Select(a => JsonMembers.Text(a, "name")).OfType<string>())
                {
                    yield return action;
                    if (mapName is not null)
                    {
                        yield return $"{mapName}/{action}";
                    }
                }
            }
        }
    }
}
