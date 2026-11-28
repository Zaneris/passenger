using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>The changes of project.godot a Godot project's page asks for, each a <see cref="GodotPageEdit"/>: its words and
/// its change of the file's text, written through Workspace's <see cref="GodotWrites"/> where Godot's own save puts it.</summary>
public static class GodotPageEdits
{
    /// <summary>An autoload made a global the project's scripts name, or a node alone.</summary>
    public static GodotPageEdit Autoload(GodotPageAutoload autoload, bool global)
    {
        string made = global ? "true" : "false";
        string file = GodotProject.FileName;
        return new GodotPageEdit(global ? GodotWording.MakeAutoloadGlobalAsked : GodotWording.MakeAutoloadNodeAsked,
            global ? GodotWording.MakeAutoloadGlobalQuestion(autoload.Name, autoload.Res ?? string.Empty, file) : GodotWording.MakeAutoloadNodeQuestion(autoload.Name, autoload.Res ?? string.Empty, file),
            global ? GodotWording.MakeGlobal : GodotWording.MakeNode, global ? GodotWording.MakeAutoloadGlobalCommand(autoload.Name) : GodotWording.MakeAutoloadNodeCommand(autoload.Name),
            GodotWording.AutoloadLeft(autoload.Name, autoload.Global ? "true" : "false"), GodotWording.AutoloadAlready(autoload.Name, made, file),
            GodotWording.AutoloadMade(autoload.Name, made, file), text => GodotWrites.WithAutoloadGlobal(text, autoload.Name, global));
    }

    /// <summary>A scene made the main scene, written by its uid where project.godot names the main scene so already.</summary>
    public static GodotPageEdit MainScene(GodotPageScene scene, bool byUid) => new(GodotWording.ChangeMainSceneAsked,
        GodotWording.ChangeMainSceneQuestion(scene.Res, GodotProject.FileName),
        GodotWording.MakeMainScene, GodotWording.MakeMainSceneCommand(scene.Res), GodotWording.MainSceneLeft, GodotWording.MainSceneAlready(scene.Res),
        GodotWording.MainSceneMade(scene.Res, GodotProject.FileName), text => GodotWrites.WithMainScene(text, byUid && scene.Uid is { } uid ? uid : scene.Res));

    /// <summary>An input action added, with no events, last in the Input Map.</summary>
    public static GodotPageEdit AddAction(string name) => new(GodotWording.AddActionAsked,
        GodotWording.AddActionQuestion(name, GodotProject.FileName), GodotWording.AddAction, GodotWording.AddActionCommand(name),
        GodotWording.ActionNotAdded(name), GodotWording.ActionAlready(GodotProject.FileName, name), GodotWording.ActionAdded(name, GodotProject.FileName),
        text => GodotWrites.WithAction(text, name))
    {
        Refused = GodotWrites.WhyNotActionName(name),
    };

    /// <summary>An input action taken out of the Input Map with its events.</summary>
    public static GodotPageEdit RemoveAction(GodotPageAction action) => new(GodotWording.RemoveActionAsked,
        GodotWording.RemoveActionQuestion(action.Name, action.Events.Count, GodotProject.FileName),
        GodotWording.RemoveAction, GodotWording.RemoveActionCommand(action.Name), GodotWording.ActionKept(action.Name), GodotWording.NoSuchAction(GodotProject.FileName, action.Name),
        GodotWording.ActionRemoved(action.Name, GodotProject.FileName), text => GodotWrites.WithoutSetting(text, "input", action.Name));

    /// <summary>A key or mouse button (<see cref="GodotInputEvents.Givable"/>) added last to an action's events.</summary>
    public static GodotPageEdit AddEvent(GodotPageAction action, string given) => new(GodotWording.AddEventAsked,
        GodotWording.AddEventQuestion(given, action.Name, GodotProject.FileName), GodotWording.AddEvent, GodotWording.AddEventCommand(given, action.Name),
        GodotWording.EventNotAdded(given, action.Name), GodotWording.NoSuchAction(GodotProject.FileName, action.Name), GodotWording.EventAdded(action.Name, given),
        text => GodotInputEvents.Written(given) is { } written ? GodotWrites.WithEvent(text, action.Name, written) : null)
    {
        Refused = GodotInputEvents.Written(given) is null ? GodotWording.NoSuchEvent(given) : null,
    };

    /// <summary>An event of an action, by its place among them, taken out.</summary>
    public static GodotPageEdit RemoveEvent(GodotPageAction action, int index) => new(GodotWording.RemoveEventAsked,
        GodotWording.RemoveEventQuestion(action.Events[index], action.Name, GodotProject.FileName), GodotWording.RemoveEvent,
        GodotWording.RemoveEventCommand(action.Events[index], action.Name), GodotWording.EventKept(action.Name, action.Events[index]),
        GodotWording.EventGone(GodotProject.FileName, action.Name), GodotWording.EventRemoved(action.Name, action.Events[index]),
        text => GodotWrites.WithoutEvent(text, action.Name, index));

    /// <summary>A layer of a kind (<see cref="GodotDefinitions.LayerKinds"/>) named, or its name taken out where none is given.</summary>
    public static GodotPageEdit NameLayer(string kind, int number, string name)
    {
        Words layer = GodotWording.Layer(GodotChecks.LayersOf(kind), number);
        string trimmed = name.Trim();
        string file = GodotProject.FileName;
        return new GodotPageEdit(trimmed.Length == 0 ? GodotWording.ClearLayerNameAsked : GodotWording.NameLayerAsked,
            trimmed.Length == 0 ? GodotWording.ClearLayerNameQuestion(layer, file) : GodotWording.NameLayerQuestion(layer, trimmed, file),
            trimmed.Length == 0 ? GodotWording.ClearName : GodotWording.NameLayer, trimmed.Length == 0 ? GodotWording.ClearLayerNameCommand(layer) : GodotWording.NameLayerCommand(layer, trimmed),
            GodotWording.LayerLeft(layer), trimmed.Length == 0 ? GodotWording.LayerHasNoName(layer) : GodotWording.LayerNamedAlready(layer, trimmed),
            trimmed.Length == 0 ? GodotWording.LayerNameCleared(layer, file) : GodotWording.LayerNamed(layer, trimmed, file),
            text => GodotWrites.WithLayerName(text, kind, number, trimmed))
        {
            Refused = number < 1 || number > GodotDefinitions.LayerCount(kind) ? GodotWording.LayersCount(GodotChecks.LayersOf(kind), GodotDefinitions.LayerCount(kind)) : null,
        };
    }
}
