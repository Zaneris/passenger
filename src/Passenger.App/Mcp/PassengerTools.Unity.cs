using Passenger.App.LiveTree;
using Passenger.App.Unity;

namespace Passenger.App.Mcp;

/// <summary>The Play mode of the Unity Editor linked to the window as an agent's app_ tools read it, as they read a Godot
/// game's scene: its scenes and GameObjects (app_tree), one GameObject's components' properties (app_details), one set as
/// it plays (app_type's property).</summary>
public sealed partial class PassengerTools
{
    /// <summary>The Unity Editor's Play mode an app_ tool's app names: its configuration's name, or none while no other app or
    /// game runs; null where it names another or none plays. Throws where the editor has stopped playing.</summary>
    private UnityPlayMode? UnityPlayOf(string? app)
    {
        if (Session.UnityPlay is not { } play
            || !(app is null ? !Session.Inspecting.Any(a => a.App.State is LiveAppState.Waiting or LiveAppState.Connected) : play.Name.Equals(app, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        return play.State == LiveAppState.Connected ? play
            : throw new InvalidOperationException($"{play.Name} has stopped playing: ide_action {AppActions.UnityPlay} plays it again");
    }

    /// <summary>A GameObject as app_details reads it: its components' serialized properties, each by its component.</summary>
    private async Task<AppElementDetails> SceneDetailsAsync(UnityPlayMode play, string control, string? window, string? properties)
    {
        AppNode element = await SceneNodeAsync(play, control, window);
        return NodeDetails(element, await play.DetailsAsync(element.Element.Id), properties);
    }

    /// <summary>A GameObject's property set as it plays, as the Live Visual Tree's are typed.</summary>
    private async Task<string> SceneSetAsync(UnityPlayMode play, string? control, string? window, string property, string text)
    {
        if (control is not { Length: > 0 })
        {
            throw new ArgumentException("Name the GameObject (control) whose property to set");
        }
        return await NodeSetAsync(play, await SceneNodeAsync(play, control, window), property, text);
    }

    /// <summary>The GameObject a query names in the scenes the editor plays, within the scene named, if any.</summary>
    private async Task<AppNode> SceneNodeAsync(UnityPlayMode play, string control, string? window)
    {
        List<AppNode> nodes = AppQuery.Flatten(await play.TreeAsync());
        AppNode? named = window is { Length: > 0 } ? Window(nodes, window, play.Name, own: false) : null;
        return AppQuery.One(Within(nodes, named), control);
    }
}
