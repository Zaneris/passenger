using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using Passenger.App.Godot;
using Passenger.App.EditorLinks;
using Passenger.App.Unity;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The person's engine editor as an agent acts in it, the folder's project's (where it holds both, the one the
/// scene's path is in): Godot's through Passenger's addon, the Unity Editor's through its package outside Play mode. Its
/// scenes are opened, read as it holds them and changed each as one step of its own Undo, so the person undoes it there;
/// Godot's are selected in and played there, debugged here, and Unity's saved.</summary>
public sealed partial class PassengerTools
{
    /// <summary>engine_editor's actions that change no scene, which never ask the person (<see cref="ConnectedTool"/>).</summary>
    internal static readonly IReadOnlySet<string> EngineEditorReads = new HashSet<string>(StringComparer.Ordinal) { "open", "read", "select" };

    private static readonly string[] UnityEditorActions = ["open", "read", "save", "set", "add", "add_component", "move", "remove"];

    /// <summary>How long Godot's editor has to answer an act.</summary>
    private static readonly TimeSpan GodotEditorLimit = TimeSpan.FromSeconds(30);

    /// <summary>How long a game played in the editor has to come in, built here first.</summary>
    private static TimeSpan GodotPlayLimit => Waits.Of(TimeSpan.FromMinutes(5));

    [McpServerTool(Name = McpTools.EngineEditor, Title = "Act in Godot's or Unity's editor"), Description(
        "Acts in the person's Godot editor or Unity Editor (outside Play mode) through Passenger's plugin, on the folder's " +
        "project (where it holds both, the one scene is in). scene, where given, is opened first (in Unity never over unsaved " +
        "changes); each change is one step of the editor's Undo, written to the file only once the scene is saved; open, read and " +
        "select never ask. object and to are paths from the scene root (. the root; in Unity a second of one name Name[1]). " +
        "action: open (scene; in Unity a .prefab opens Prefab Mode), read (the scene as the editor holds it, unsaved changes too: " +
        "in Godot each node with its path, type, script and stored properties, and the connections and selection; in Unity each " +
        "GameObject with its path and components, or object with its components' serialized properties: path, type, value), set " +
        "(object's properties), add (object, of type: in Godot a class, script class or res:// scene, in Unity a .prefab or " +
        "component types joined by commas; with properties), move (object under to, else its parent, at index), remove (object, or " +
        "in Unity its component type). In Godot also select (object), play (scene, else the main one: played there, debugged here, " +
        "the app_ tools reaching it) and connect (object's signal to method on to); in Unity save and add_component (type to " +
        "object, with properties). Values: in Godot as a .tscn writes them (12, true, \"text\", Vector2(4, 8), res://icon.svg); in " +
        "Unity properties keyed Component.path (Transform.m_LocalPosition, GameObject.m_Name, Type[1] for a second), valued as read " +
        "gives them (3, true, [1, 2, 3], an enum's name, a path for a reference, null).")]
    public Task<EngineEditorAnswer> EngineEditor(string action, string? scene = null, string? @object = null, JsonElement? properties = null,
        string? type = null, string? to = null, int? index = null, string? signal = null, string? method = null, CancellationToken cancel = default) =>
        OnUi(cancel, () => window.EditsGodot(scene)
            ? GodotEditorAsync(action, scene, @object, properties, type, to, index, signal, method, cancel)
            : UnityEditorAsync(action, scene, @object, properties, type, to, index, cancel));

    /// <summary>An act in Godot's editor: a node by its path, a new one's under the path before its last name, named by it.</summary>
    private async Task<EngineEditorAnswer> GodotEditorAsync(string action, string? scene, string? node, JsonElement? properties, string? type, string? to,
        int? index, string? signal, string? method, CancellationToken cancel)
    {
        string act = action.Trim().ToLowerInvariant();
        (string game, string? res) = window.GodotSceneOf(scene);
        if (act == "play")
        {
            return new EngineEditorAnswer(await PlayInGodotEditorAsync(game, res, cancel));
        }
        string request = act switch
        {
            "open" => res is null ? throw new ArgumentException("open names the scene to open") : "scene_open",
            "read" => "scene_read",
            "select" => "scene_select",
            "set" or "add" or "move" or "remove" or "connect" => "scene_change",
            _ => throw new ArgumentException($"{action} is no action in Godot's editor: open, read, select, play, set, add, move, remove or connect"),
        };
        GodotEditorPeer editor = await window.GodotEditorForAgentAsync(game);
        string? name = null;
        if (act == "add" && node is { } added)
        {
            int last = added.LastIndexOf('/');
            (node, name) = (last > 0 ? added[..last] : ".", added[(last + 1)..] is { Length: > 0 } named ? named : null);
        }
        JsonObject asked = new() { ["action"] = act, ["scene"] = res ?? string.Empty, ["node"] = node ?? "." };
        if (properties is { ValueKind: JsonValueKind.Object } given)
        {
            // Each value as the text a .tscn writes, which the addon reads by its property's type.
            asked["properties"] = new JsonObject([.. given.EnumerateObject().Select(p =>
                KeyValuePair.Create(p.Name, (JsonNode?)(JsonMembers.Scalar(given, p.Name) ?? p.Value.GetRawText())))]);
        }
        Given(asked, ("type", type), ("name", name), ("to", to), ("signal", signal), ("method", method));
        if (index is int at)
        {
            asked["index"] = at;
        }
        AgentCall.Say(act == "read" ? "Reading the scene Godot's editor edits" : $"Asking Godot's editor to {act}");
        JsonElement answer;
        try
        {
            answer = await editor.RequestAsync(request, asked, GodotEditorLimit, cancel);
        }
        catch (EditorRefused refused)
        {
            throw new InvalidOperationException(refused.Message);
        }
        return act == "read" ? GodotEditedScenes.Of(answer)
            : new EngineEditorAnswer(JsonMembers.Text(answer, "said") ?? $"{act} done", Scene: JsonMembers.Text(answer, "scene"), Object: JsonMembers.Text(answer, "node"));
    }

    /// <summary>An act in the Unity Editor outside Play mode, through Passenger's package (<c>edit</c>).</summary>
    private async Task<EngineEditorAnswer> UnityEditorAsync(string action, string? scene, string? @object, JsonElement? properties, string? type, string? to,
        int? index, CancellationToken cancel)
    {
        string act = action.Trim().ToLowerInvariant();
        if (!UnityEditorActions.Contains(act))
        {
            throw new ArgumentException($"{action} is no action in the Unity Editor: {string.Join(", ", UnityEditorActions)}");
        }
        (UnityEditorPeer editor, string project) = await window.UnityEditorForAgentAsync();
        JsonObject asked = new() { ["action"] = act };
        Given(asked, ("scene", scene is null ? null : window.UnityAssetOf(project, scene)), ("object", @object), ("type", type), ("to", to));
        if (index is int at)
        {
            asked["index"] = at;
        }
        if (properties is { ValueKind: JsonValueKind.Object } given)
        {
            asked["properties"] = JsonNode.Parse(given.GetRawText());
        }
        AgentCall.Say(act == "read" ? "Reading the scene the Unity Editor edits" : $"Asking the Unity Editor to {act}");
        try
        {
            return UnityEditedScenes.Of(await editor.RequestAsync("edit", asked, act is "open" or "save" ? UnityEditorLink.Opening : UnityEditorLink.Answering, cancel));
        }
        catch (EditorRefused refused)
        {
            throw new InvalidOperationException(refused.Message);
        }
    }

    /// <summary>An editor's request given each value the agent gave.</summary>
    private static void Given(JsonObject asked, params (string Key, string? Value)[] values)
    {
        foreach ((string key, string? value) in values)
        {
            if (value is not null)
            {
                asked[key] = value;
            }
        }
    }

    /// <summary>A scene played in the person's editor, debugged here once it came in: what it came to.</summary>
    private async Task<string> PlayInGodotEditorAsync(string game, string? scene, CancellationToken cancel)
    {
        GodotGame? before = Session.Game;
        if (await window.PlayInGodotEditorForAgentAsync(game, scene, cancel) is { } refused)
        {
            throw new RefusedException(refused);
        }
        AgentCall.Say("Waiting for the game Godot's editor plays");
        await When(() => Session.Game is { Relayed: true } game && game != before, GodotPlayLimit, cancel, On(h => Session.LiveAppChanged += h, h => Session.LiveAppChanged -= h));
        if (Session.Game is not { Relayed: true } played || played == before)
        {
            throw new TimeoutException($"Godot's editor took the play, and its game did not come in within {Durations.Said(GodotPlayLimit)}: {window.StatusEnglish}");
        }
        // Held at its start for the debugger, it is either attached to or let go saying why.
        await When(() => played.Debugged is not null || played.Undebugged is not null, AppUiLimit, cancel, On(h => played.DebuggedChanged += h, h => played.DebuggedChanged -= h));
        string debugged = played.Debugged is not null ? ", debugged here" : played.Undebugged is { } why ? $", undebugged: {why}" : ", the debugger yet to attach";
        return $"{played.Name} plays in Godot's editor{debugged}; the app_ tools reach it as app {played.Name}, and stop ends it";
    }
}
