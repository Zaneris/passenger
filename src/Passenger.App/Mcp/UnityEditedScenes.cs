using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>What Passenger's Unity package answers of the scene the Unity Editor edits, as unity_editor gives it to an agent:
/// its GameObjects with their components, held to what an answer holds (<see cref="AgentAnswers.MostCharacters"/>), or one
/// GameObject's components with their serialized properties; whether it is saved; or what a change came to. Pure.</summary>
public static class UnityEditedScenes
{
    /// <summary>The package's answer as the agent reads it.</summary>
    public static UnityEditorAnswer Of(JsonElement read)
    {
        string scene = JsonMembers.Text(read, "scene") ?? string.Empty;
        bool? unsaved = JsonMembers.Bool(read, "unsaved");
        if (JsonMembers.Text(read, "said") is { } said)
        {
            return new UnityEditorAnswer(said, scene, unsaved, JsonMembers.Text(read, "object"));
        }
        string held = unsaved == true ? $"{scene} as the Unity Editor holds it, with changes not yet saved" : $"{scene} as the Unity Editor holds it, saved";
        if (JsonMembers.Text(read, "object") is { } named)
        {
            List<UnityComponent> components = [.. JsonMembers.Items(read, "components").Select(c => new UnityComponent(JsonMembers.Text(c, "type") ?? string.Empty,
                JsonMembers.Value(c, "properties") is not { ValueKind: JsonValueKind.Array } ? null : [.. JsonMembers.Items(c, "properties").Select(p => new UnityProperty(JsonMembers.Text(p, "path") ?? string.Empty,
                    JsonMembers.Text(p, "type") ?? string.Empty, JsonMembers.Value(p, "value") is { ValueKind: not JsonValueKind.Null } value ? value : null))]))];
            string beyond = JsonMembers.Bool(read, "beyond") == true ? "; its properties past the first 500 left out" : string.Empty;
            return new UnityEditorAnswer($"{named} in {held}{beyond}", scene, unsaved, named, Components: components);
        }
        List<UnityGameObject> objects = [];
        int room = AgentAnswers.MostCharacters;
        int left = JsonMembers.Number(read, "beyond") ?? 0;
        foreach (JsonElement listed in JsonMembers.Items(read, "objects"))
        {
            UnityGameObject one = new(JsonMembers.Text(listed, "path") ?? string.Empty, JsonMembers.Texts(listed, "components"), JsonMembers.Bool(listed, "inactive") == true ? true : null);
            // A GameObject's entry as its JSON writes it: its path, its components' names, and the members' names and marks.
            room -= one.Path.Length + one.Components.Sum(c => c.Length + 3) + 40;
            if (room < 0)
            {
                left++;
                continue;
            }
            objects.Add(one);
        }
        string more = left > 0 ? $"; {Numbers.Said(left)} more GameObjects left out: read one by its object for its components" : string.Empty;
        return new UnityEditorAnswer($"{held}{more}", scene, unsaved, Objects: objects);
    }
}

/// <summary>What unity_editor came to: in words, with the scene (or prefab) and GameObject it reached; a read with the scene's
/// GameObjects, or with one GameObject's components and their properties.</summary>
public sealed record UnityEditorAnswer(string Said, string? Scene = null, bool? Unsaved = null, string? Object = null,
    IReadOnlyList<UnityGameObject>? Objects = null, IReadOnlyList<UnityComponent>? Components = null);

/// <summary>A GameObject of the scene: its path from the scene's root, its components' types, and whether it is inactive.</summary>
public sealed record UnityGameObject(string Path, IReadOnlyList<string> Components, bool? Inactive = null);

/// <summary>A component of a GameObject (its own properties under GameObject) and its serialized properties; none for one
/// whose script is missing.</summary>
public sealed record UnityComponent(string Type, IReadOnlyList<UnityProperty>? Properties);

/// <summary>A serialized property: its path in its component, Unity's type of it, and its value as JSON, none for a struct.</summary>
public sealed record UnityProperty(string Path, string Type, JsonElement? Value = null);
