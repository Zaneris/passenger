using System.Globalization;
using System.Text.Json;
using Passenger.App.EditorLinks;
using Passenger.App.LiveTree;
using Passenger.Core;
using Passenger.Inspector;

namespace Passenger.App.Unity;

/// <summary>A Unity Editor's Play mode as the Live Visual Tree and agents' app_ tools read it, through Passenger's package
/// linked to the window (scene, object): each loaded scene with its GameObjects under it as their transforms nest them, each
/// by the component that says most of it, every component among its classes, shown while active in the hierarchy; one
/// looked at closely, its components' serialized properties as Unity's Inspector shows them and its project script. Up
/// while the editor plays, ended as it stops or goes; its tree asked again as the package tells the hierarchy changed.
/// On the UI thread.</summary>
internal sealed class UnityPlayMode : ILiveScene
{
    internal UnityPlayMode(string name, UnityEditorPeer editor)
    {
        Name = name;
        Editor = editor;
    }

    /// <summary>The Unity Editor configuration's name.</summary>
    public string Name { get; }

    /// <summary>The editor's link it reads through, the latest where the editor linked again as it played.</summary>
    internal UnityEditorPeer Editor { get; private set; }

    public LiveAppState State { get; private set; } = LiveAppState.Waiting;

    public Words? Problem => null;

    public int? ProcessId => Editor.Editor;

    public string Framework => Editor.Unity is { } version ? $"Unity {version}" : "Unity";

    public event EventHandler? StateChanged;

    public event EventHandler? TreeChanged;

    /// <summary>Taken as the window's Play mode: up from now, the Live Visual Tree shown with its tree.</summary>
    internal void Begin()
    {
        UiThread.Check();
        if (State == LiveAppState.Waiting)
        {
            State = LiveAppState.Connected;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The editor linked again while it plays: read through its new link.</summary>
    internal void Relinked(UnityEditorPeer editor)
    {
        UiThread.Check();
        Editor = editor;
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The package told the hierarchy changed.</summary>
    internal void Changed()
    {
        UiThread.Check();
        TreeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The editor stopped playing, or went.</summary>
    internal void End()
    {
        UiThread.Check();
        if (State != LiveAppState.Ended)
        {
            State = LiveAppState.Ended;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<AppTree> TreeAsync()
    {
        JsonElement answer = await AskAsync("scene", []);
        List<Element> elements = [];
        List<int> held = [];
        HashSet<long> scenes = [];
        foreach (JsonElement node in JsonMembers.Items(answer, "nodes"))
        {
            held.Add(JsonMembers.Number(node, "children") is int children and >= 0 ? children : 0);
            if (JsonMembers.Text(node, "scene") is { } scene)
            {
                // A scene has no id of Unity's that outlives it: the window's own, by its place among those loaded.
                long id = SceneIds + scenes.Count;
                scenes.Add(id);
                elements.Add(new Element(id, "Scene", JsonMembers.Text(node, "name") ?? scene, [], false, false, true, []));
                continue;
            }
            // Unity records no place in a file for a GameObject, so none is sourced: the tree opens its first levels.
            elements.Add(new Element(IdOf(node), JsonMembers.Text(node, "type") ?? "GameObject", JsonMembers.Text(node, "name"), [.. JsonMembers.Texts(node, "components")],
                false, false, JsonMembers.Bool(node, "active") != false, [])
            {
                Deeper = JsonMembers.Bool(node, "deeper") == true ? true : null,
            });
        }
        sceneIds = scenes;
        try
        {
            return AppTree.Flat(elements, held);
        }
        catch (JsonException misread)
        {
            throw new LiveAppException(UnityWording.SceneMisread(Name, Words.Verbatim(misread.Message)));
        }
    }

    public async Task<ElementDetails> DetailsAsync(long element)
    {
        if (sceneIds.Contains(element))
        {
            throw new LiveAppException(UnityWording.SceneHasNoProperties);
        }
        JsonElement answer = await AskAsync("object", new() { ["id"] = ((ulong)element).ToString(CultureInfo.InvariantCulture) });
        string type = JsonMembers.Text(answer, "type") ?? "GameObject";
        string? script = JsonMembers.Text(answer, "script");
        SourcePlace? source = script is { Length: > 0 } && Path.IsPathRooted(script) ? new SourcePlace(PathNames.Canonical(script), 0, 0) : null;
        List<PropertyValue> properties = [.. JsonMembers.Items(answer, "properties").Select(p => new PropertyValue(JsonMembers.Text(p, "name") ?? string.Empty,
            JsonMembers.Text(p, "owner") ?? string.Empty, false, JsonMembers.Text(p, "type") ?? string.Empty, JsonMembers.Text(p, "value") ?? string.Empty,
            JsonMembers.Text(p, "owner") ?? string.Empty, null, null))];
        Box none = new(0, 0, 0, 0);
        Edges flat = new(0, 0, 0, 0);
        return new ElementDetails(element, type, type, JsonMembers.Text(answer, "name"), [], [], source, source is null ? UnityWording.NoProjectScript.Shown : null, null,
            new LayoutInfo(none, null, 0, 0, flat, null, null, string.Empty, string.Empty), properties, []);
    }

    /// <summary>Where the window's ids of the scenes begin, far from any GameObject's entity id.</summary>
    private const long SceneIds = long.MinValue;

    /// <summary>The scenes' ids in the tree read last.</summary>
    private HashSet<long> sceneIds = [];

    /// <summary>A GameObject's entity id as the package writes it, Unity's unsigned number kept whole in the tree's.</summary>
    private static long IdOf(JsonElement node) =>
        ulong.TryParse(JsonMembers.Text(node, "id"), NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) ? unchecked((long)id) : 0;

    /// <summary>A request of the package, its refusal or silence said as the Live Visual Tree says an app's.</summary>
    private async Task<JsonElement> AskAsync(string method, System.Text.Json.Nodes.JsonObject parameters)
    {
        UiThread.Check();
        if (State != LiveAppState.Connected)
        {
            throw new LiveAppException(LiveTreeWords.HasEnded(Name));
        }
        try
        {
            return await Editor.RequestAsync(method, parameters, UnityEditorLink.Answering);
        }
        catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
        {
            throw new LiveAppException(((IWordedFailure)refused).Why);
        }
    }
}
