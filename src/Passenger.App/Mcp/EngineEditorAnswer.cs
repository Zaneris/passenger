namespace Passenger.App.Mcp;

/// <summary>What engine_editor came to, Godot's editor's or the Unity Editor's: in words, with the scene (or prefab) and the
/// node or GameObject it reached; a read with what each engine's scene holds, Godot's nodes with their connections and
/// selection, Unity's GameObjects or one GameObject's components and their properties.</summary>
public sealed record EngineEditorAnswer(string Said, string? Scene = null, bool? Unsaved = null, string? Object = null,
    IReadOnlyList<GodotSceneNode>? Nodes = null, IReadOnlyList<string>? Connections = null, IReadOnlyList<string>? Selected = null,
    IReadOnlyList<UnityGameObject>? Objects = null, IReadOnlyList<UnityComponent>? Components = null);
