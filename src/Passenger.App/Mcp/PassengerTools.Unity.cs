using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Unity;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The Play mode of the Unity Editor linked to the window as an agent's app_ tools read it, as they read a Godot
/// game's scene: its scenes and GameObjects (app_tree), one GameObject's components' properties (app_details), one set as
/// it plays (app_type's property), its Game view as its cameras draw it (app_screenshot), and clicks, keys, text and the wheel
/// given the game through Unity's Input System as its hardware's are (app_click, app_key, app_type, app_scroll); a click
/// while Select Element is on picks the GameObject drawn there instead.</summary>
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

    /// <summary>The Game view as the game's cameras draw it, whole.</summary>
    private static async Task<CallToolResult> ScenePictureAsync(UnityPlayMode play, string? control, bool area)
    {
        if (control is { Length: > 0 } || area)
        {
            throw new ArgumentException($"{play.Name} is a Unity Editor's Play mode, whose picture Unity draws of its whole Game view: name no control or area");
        }
        UnityPicture picture = await play.PictureAsync();
        string mapped = picture.Width == picture.ViewWidth ? "which app_click's x and y count from its top left"
            : string.Create(CultureInfo.InvariantCulture, $"of its {picture.ViewWidth}x{picture.ViewHeight}, so the pixel px,py is app_click's x,y of px*{(double)picture.ViewWidth / picture.Width:0.###},py*{(double)picture.ViewHeight / picture.Height:0.###}");
        return new CallToolResult
        {
            Content = [ImageContentBlock.FromBytes(picture.Png, "image/png"), new TextContentBlock
            {
                Text = $"{play.Name}'s Game view as its cameras draw it: {picture.Width}x{picture.Height} pixels, {mapped}",
            }],
        };
    }

    /// <summary>A click in the game the editor plays: at a GameObject's middle as its camera, or its canvas, draws it, or at x,y
    /// in the Game view's pixels from its top left.</summary>
    private async Task<string> SceneClickAsync(UnityPlayMode play, string? control, double? x, double? y, string? window, string button, int count,
        IReadOnlyList<string>? modifiers, CancellationToken cancel)
    {
        int pressed = button switch
        {
            "left" => 0,
            "right" => 1,
            "middle" => 2,
            _ => throw new ArgumentException($"No button '{button}': there are left, right and middle"),
        };
        JsonObject asked = await PointedAsync(play, control, x, y, window);
        if (play.Picking)
        {
            // Select Element takes the click, as it takes a person's in the Game view: the game reads none of it.
            int picks = play.Picks;
            await play.PickAtAsync(asked);
            return $"Clicked {play.Name}'s Game view{await PickedAsync(play, picking: true, picks, AppQuery.Flatten(await play.TreeAsync()))}";
        }
        asked["button"] = pressed;
        asked["count"] = Math.Max(1, count);
        asked["modifiers"] = UnityModifiers(modifiers);
        string clicked = count switch
        {
            2 => "Double-clicked",
            >= 3 => "Triple-clicked",
            _ => button == "left" ? "Clicked" : $"{char.ToUpperInvariant(button[0])}{button[1..]}-clicked",
        };
        (JsonElement? done, string? paused) = await SceneInputAsync(play, "click", asked, cancel);
        return done is { } at ? $"{clicked} {PointSaid(play, at)}, through the Input System's mouse" : $"{clicked} in {play.Name}'s game, and {paused}";
    }

    /// <summary>The wheel turned in the game the editor plays, over a GameObject's middle or a point as a click is.</summary>
    private async Task<string> SceneScrollAsync(UnityPlayMode play, string? control, double down, double across, double? x, double? y, string? window,
        IReadOnlyList<string>? modifiers, CancellationToken cancel)
    {
        JsonObject asked = await PointedAsync(play, control, x, y, window);
        asked["dx"] = across;
        asked["dy"] = down;
        asked["modifiers"] = UnityModifiers(modifiers);
        (JsonElement? done, string? paused) = await SceneInputAsync(play, "scroll", asked, cancel);
        string turned = Plural.Listed([.. ((string[])[Notches(down, "down", "up"), Notches(across, "right", "left")]).Where(n => n.Length > 0)]);
        return done is { } at ? $"Scrolled {turned} {PointSaid(play, at)}, through the Input System's mouse" : $"Scrolled {turned} in {play.Name}'s game, and {paused}";
    }

    /// <summary>Keys pressed in the game the editor plays, each chord held a frame, a printable one typing its text too.</summary>
    private async Task<string> SceneKeyAsync(UnityPlayMode play, string keys, string? control, CancellationToken cancel)
    {
        Untargeted(play, control);
        JsonArray pressed = [.. Chords(keys).Select(c => (JsonNode?)new JsonObject
        {
            ["key"] = UnityKeys.NameOf(c.Key),
            ["modifiers"] = new JsonArray([.. c.Held.Select(m => (JsonNode?)UnityKeys.NameOf(m))]),
            ["text"] = c.Text,
        })];
        (JsonElement? done, string? paused) = await SceneInputAsync(play, "key", new() { ["keys"] = pressed }, cancel);
        return done is null ? $"Pressed {keys.Trim()} in {play.Name}'s game, and {paused}" : $"Pressed {keys.Trim()} in {play.Name}'s game, through the Input System's keyboard";
    }

    /// <summary>Text typed into the game the editor plays, a character a frame as the keyboard's text, a newline Enter and a tab Tab.</summary>
    private async Task<string> SceneTypeAsync(UnityPlayMode play, string text, string? control, bool replace, CancellationToken cancel)
    {
        Untargeted(play, control);
        if (replace)
        {
            throw new ArgumentException($"{play.Name} is a Unity Editor's Play mode, whose game takes text where its own code reads it: there is nothing to select first");
        }
        (JsonElement? done, string? paused) = await SceneInputAsync(play, "type", new() { ["text"] = text }, cancel);
        return done is null ? $"Typed into {play.Name}'s game, and {paused}"
            : $"Typed {Plural.Of(text.Length, "character")} into {play.Name}'s game, through the Input System's keyboard";
    }

    /// <summary>Where a pointer's input goes, as the package takes it: a GameObject by its entity id, or x,y in the Game view's
    /// pixels from its top left.</summary>
    private async Task<JsonObject> PointedAsync(UnityPlayMode play, string? control, double? x, double? y, string? window)
    {
        if (control is { Length: > 0 })
        {
            return new JsonObject { ["id"] = ((ulong)(await SceneNodeAsync(play, control, window)).Element.Id).ToString(CultureInfo.InvariantCulture) };
        }
        return x is double across && y is double down ? new JsonObject { ["x"] = across, ["y"] = down }
            : throw new ArgumentException("Name a GameObject (control), or give x and y in the Game view's pixels from its top left, as app_screenshot draws it");
    }

    /// <summary>Where the package says a pointer's input went: the GameObject aimed at, the point, and the Game view's size.</summary>
    private static string PointSaid(UnityPlayMode play, JsonElement done)
    {
        string at = string.Create(CultureInfo.InvariantCulture, $"{JsonMembers.Value(done, "x")?.GetDouble() ?? 0:0.#},{JsonMembers.Value(done, "y")?.GetDouble() ?? 0:0.#}");
        string view = $"{play.Name}'s {JsonMembers.Number(done, "width")}x{JsonMembers.Number(done, "height")} Game view";
        return JsonMembers.Text(done, "on") is { } on ? $"{on} at {at} of {view}" : $"at {at} of {view}";
    }

    /// <summary>Modifiers as the package holds them, by the Input System's keys.</summary>
    private static JsonArray UnityModifiers(IReadOnlyList<string>? modifiers) => [.. (Modifiers(modifiers) ?? []).Select(m => (JsonNode?)UnityKeys.NameOf(m))];

    /// <summary>Keys and text reach whatever the game reads them in, never a GameObject named.</summary>
    private static void Untargeted(UnityPlayMode play, string? control)
    {
        if (control is { Length: > 0 })
        {
            throw new ArgumentException($"{play.Name} is a Unity Editor's Play mode, whose game reads keys and text where its own code does: name no control");
        }
    }

    /// <summary>Input given the game, and what it came to; or, where the debugger holds the editor or the input ran it into a
    /// breakpoint, where it stopped, said at once rather than the answer waited out, which comes only once it runs again.</summary>
    private async Task<(JsonElement? Done, string? Paused)> SceneInputAsync(UnityPlayMode play, string method, JsonObject asked, CancellationToken cancel)
    {
        if (Session.Debug.SessionOfProcess(play.ProcessId) is not { } debugged)
        {
            return (await play.InputAsync(method, asked, cancel), null);
        }
        if (debugged.State == DebugState.Paused)
        {
            throw new InvalidOperationException($"{play.Name} is paused in the debugger, and its game takes no input until it runs: debug_continue");
        }
        using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Task<JsonElement> sent = play.InputAsync(method, asked, giveUp.Token);
        await When(() => sent.IsCompleted || debugged.State == DebugState.Paused, UnityPlayMode.InputLimit, cancel, Ends(sent), StateOf(debugged));
        if (sent.IsCompleted || debugged.State != DebugState.Paused)
        {
            return (await sent, null);
        }
        giveUp.Cancel();
        try
        {
            await sent;
        }
        catch (OperationCanceledException)
        {
            // Given up on: its answer comes once the editor runs again, to no one.
        }
        await StopReadAsync(debugged, cancel);
        (string? reason, string? location) = await StoppedAtAsync(debugged);
        return (null, $"that paused the program{(reason is { } why ? $" ({why})" : string.Empty)}{(location is { } at ? $" at {at}" : string.Empty)} before it was done: "
            + "debug_state shows where, debug_continue lets it go on");
    }
}
