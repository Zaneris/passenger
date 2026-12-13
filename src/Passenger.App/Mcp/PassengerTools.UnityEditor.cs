using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using Passenger.App.EditorLinks;
using Passenger.App.Unity;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The person's Unity Editor as an agent acts in it outside Play mode, through Passenger's package there: its scenes
/// and prefabs opened, read as it holds them, changed each as one step of its own Undo, so the person undoes it there, and
/// saved.</summary>
public sealed partial class PassengerTools
{
    /// <summary>unity_editor's actions that change nothing of the person's work, which never ask the person (<see cref="ConnectedTool"/>).</summary>
    internal static readonly IReadOnlySet<string> UnityEditorReads = new HashSet<string>(StringComparer.Ordinal) { "open", "read" };

    private static readonly IReadOnlySet<string> UnityEditorActions = new HashSet<string>(StringComparer.Ordinal)
    {
        "open", "read", "save", "set", "add", "add_component", "move", "remove",
    };

    [McpServerTool(Name = McpTools.UnityEditor, Title = "Act in the Unity Editor"), Description(
        "Acts in the person's Unity Editor on the folder's Unity project, outside Play mode, through Passenger's Unity package. action: " +
        "open (scene: a .unity, or a .prefab in Prefab Mode), read (the open scene or prefab as the editor holds it, unsaved changes " +
        "too: each GameObject's path and components; with object, its components' serialized properties: path, Unity's type, value), " +
        "save, and, each one step of Unity's Undo: set (object's properties), add (a GameObject at object's path, of type: a .prefab " +
        "to instance, or component types joined by commas; properties), add_component (type to object; properties), move (object " +
        "under to, / the root; index), remove (object, or its component type). A scene given is opened first, never over unsaved " +
        "changes. Paths run from the root, names joined by / (a second of one name Name[1]); properties are keyed Component.path " +
        "(Transform.m_LocalPosition, GameObject.m_Name, Type[1] for a second), valued as read gives them (3, true, \"text\", [1, 2, 3], " +
        "an enum's name, an asset's or GameObject's path, null). open and read never ask.")]
    public Task<UnityEditorAnswer> UnityEditor(string action, string? scene = null, string? @object = null, string? type = null, string? to = null,
        int? index = null, JsonElement? properties = null, CancellationToken cancel = default) => OnUi(cancel, async () =>
    {
        string act = action.Trim().ToLowerInvariant();
        if (!UnityEditorActions.Contains(act))
        {
            throw new ArgumentException($"{action} is no action: {string.Join(", ", UnityEditorActions)}");
        }
        await Session.WorkspaceRead.WaitAsync(cancel);
        (UnityEditorPeer editor, string project) = await window.UnityEditorForAgentAsync();
        JsonObject asked = new() { ["action"] = act };
        foreach ((string key, string? value) in new[] { ("scene", scene is null ? null : window.UnityAssetOf(project, scene)), ("object", @object), ("type", type), ("to", to) })
        {
            if (value is not null)
            {
                asked[key] = value;
            }
        }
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
    }, projects: false);
}
