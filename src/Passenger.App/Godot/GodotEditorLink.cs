using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.Core;

namespace Passenger.App.Godot;

/// <summary>The window's door for Passenger's addon in Godot's editor (<c>Godot/Addon/passenger.gd</c>), listed in Passenger's
/// state under <see cref="ListingFolder"/>, which the addon reads: the link every engine's plugin speaks
/// (<see cref="EditorLink{TPeer}"/>), its hello naming Godot's version and the addon's.</summary>
internal sealed class GodotEditorLink() : EditorLink<GodotEditorPeer>(ListingFolder, new EditorLinkWords(GodotWording.AskedBeforeHello,
    GodotWording.NamedAnotherProject, GodotWording.TakesNoRequest, GodotWording.WindowOpenOnNone, GodotWording.WindowOpenOn, GodotWording.EditorUnanswered,
    GodotWording.EditorRefusedUnsaid))
{
    /// <summary>The folder of Passenger's state that lists the windows listening, which the addon reads.</summary>
    public const string ListingFolder = "godot-editors";

    protected override GodotEditorPeer Made(TcpClient client, Stream stream) => new(client, stream, Words);

    protected override JsonObject Welcome(GodotEditorPeer peer, JsonElement hello)
    {
        peer.Godot = JsonMembers.Text(hello, "godot");
        peer.Addon = JsonMembers.Number(hello, "addon") ?? 0;
        return new JsonObject
        {
            ["passenger"] = Product.Version,
            ["said"] = GodotWording.PlayBuildsHere.Shown,
        };
    }
}

/// <summary>One Godot editor connected to the window through Passenger's addon: its process, Godot's version and the
/// addon's, what it relays and what it said of its scenes.</summary>
internal sealed class GodotEditorPeer(TcpClient client, Stream stream, EditorLinkWords words) : EditorPeer(client, stream, words)
{
    /// <summary>Godot's version as the editor says it.</summary>
    public string? Godot { get; set; }

    /// <summary>The addon's version.</summary>
    public int Addon { get; set; }

    /// <summary>The games its sessions play, relayed into the window by session id, on the window's thread.</summary>
    public Dictionary<int, GodotGame> Games { get; } = [];

    /// <summary>The scene the editor edits, as it last said, which its games' live editing is set back to.</summary>
    public string EditedScene { get; set; } = string.Empty;

    /// <summary>The edits made since Play's last build, kept for each game it starts held, which takes its own copy.</summary>
    public Debugging.BuiltEdits? Kept { get; set; }

    /// <summary>The region made for the recorder of the game Play starts held, which its attach takes.</summary>
    public RecorderRegion? Recorder { get; set; }

    /// <summary>Whether the next Play Passenger asked for is debugged (true) or only run (false); null for the editor's own
    /// Play, which Settings decides.</summary>
    public bool? Debugs { get; set; }

    /// <summary>Whether the next Play Passenger asked for builds first, as its configuration says; null for the editor's own
    /// Play, which always does.</summary>
    public bool? Builds { get; set; }

    /// <summary>The scenes the editor has open, by res:// path, as it last said.</summary>
    public IReadOnlyCollection<string> OpenScenes { get; set; } = [];

    /// <summary>The scenes it holds unsaved edits in, as it last said; none from a Godot that cannot say (<see cref="SaysUnsaved"/>).</summary>
    public IReadOnlyCollection<string> UnsavedScenes { get; set; } = [];

    /// <summary>Whether its Godot says which scenes hold unsaved edits (4.7 and newer).</summary>
    public bool SaysUnsaved { get; set; }

    /// <summary>The resource file its inspector shows, by res:// path, or null.</summary>
    public string? Inspected { get; set; }

    /// <summary>The scene and node Passenger last asked the editor to select, whose selection the editor then tells back and
    /// Passenger does not follow; null once told or for none.</summary>
    public (string Scene, string Node)? SelectionAsked { get; set; }

    /// <summary>Whether Passenger asked the editor to play, its game yet to begin.</summary>
    public bool PlayAsked { get; set; }

    /// <summary>Whether a game the editor plays because Passenger asked still plays, which Stop ends in the editor.</summary>
    public bool PlaysForPassenger { get; set; }
}
