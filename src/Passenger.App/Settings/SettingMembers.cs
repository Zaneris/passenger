using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Settings;

/// <summary>Settings told apart as settings.json keeps them: the members whose values differ, each by its path from the
/// file's top, a member of an object after a dot ("xamlFormat.attributeStyle"); and what Restore Defaults puts back, a
/// member at its path (its names one by one, a live template's key among them) as a fresh Passenger has it.</summary>
public static class SettingMembers
{
    public static IReadOnlyList<string> Changed(AppSettings one, AppSettings other)
    {
        List<string> changed = [];
        Compare(Node(one), Node(other), null, changed);
        return changed;
    }

    /// <summary>A member's path as <see cref="Changed"/> writes it, its names one by one.</summary>
    public static IReadOnlyList<string> PathOf(string member) => member.Split('.');

    /// <summary>Whether any member at these paths differs from a fresh Passenger's.</summary>
    public static bool FromDefaults(AppSettings settings, IEnumerable<IReadOnlyList<string>> paths)
    {
        JsonObject now = Node(settings);
        return paths.Any(path => !JsonNode.DeepEquals(At(now, path), At(Fresh, path)));
    }

    /// <summary>The settings with the members at these paths as a fresh Passenger has them, or as <paramref name="from"/>
    /// has them where given: one they have not taken out.</summary>
    public static AppSettings Restored(AppSettings settings, IEnumerable<IReadOnlyList<string>> paths, AppSettings? from = null)
    {
        JsonObject now = Node(settings);
        JsonObject source = from is null ? Fresh : Node(from);
        foreach (IReadOnlyList<string> path in paths)
        {
            if (Parent(now, path) is not { } parent)
            {
                continue;
            }
            parent.Remove(path[^1]);
            if (At(source, path) is { } kept)
            {
                parent[path[^1]] = kept.DeepClone();
            }
        }
        return now.Deserialize<AppSettings>(StateFile.Options) ?? new AppSettings();
    }

    /// <summary>A fresh Passenger's settings, as settings.json keeps them.</summary>
    private static JsonObject Fresh => fresh ??= Node(new AppSettings());

    private static JsonObject? fresh;

    private static JsonNode? At(JsonObject top, IReadOnlyList<string> path) => Parent(top, path)?[path[^1]];

    /// <summary>The object holding a path's last member; null where a member before it is no object.</summary>
    private static JsonObject? Parent(JsonObject top, IReadOnlyList<string> path)
    {
        JsonObject parent = top;
        foreach (string name in path.Take(path.Count - 1))
        {
            if (parent[name] is not JsonObject inner)
            {
                return null;
            }
            parent = inner;
        }
        return parent;
    }

    private static JsonObject Node(AppSettings settings) => (JsonObject)JsonSerializer.SerializeToNode(settings, StateFile.Options)!;

    private static void Compare(JsonNode? one, JsonNode? other, string? path, List<string> changed)
    {
        if (one is JsonObject first && other is JsonObject second)
        {
            foreach (string name in first.Select(m => m.Key).Union(second.Select(m => m.Key), StringComparer.Ordinal))
            {
                Compare(first[name], second[name], path is null ? name : $"{path}.{name}", changed);
            }
        }
        else if (!JsonNode.DeepEquals(one, other))
        {
            changed.Add(path ?? string.Empty);
        }
    }
}
