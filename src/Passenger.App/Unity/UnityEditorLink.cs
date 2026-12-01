using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>The window's door for Passenger's package in the Unity Editor (<c>Unity/Package</c>), listed in Passenger's state
/// under <see cref="ListingFolder"/>, which the package reads: the link every engine's plugin speaks
/// (<see cref="EditorLink{TPeer}"/>), its hello naming Unity's version, the package's, and whether the editor plays.</summary>
internal sealed class UnityEditorLink() : EditorLink<UnityEditorPeer>(ListingFolder, new EditorLinkWords(UnityWording.AskedBeforeHello,
    UnityWording.NamedAnotherProject, UnityWording.TakesNoRequest, UnityWording.WindowOpenOnNone, UnityWording.WindowOpenOn, UnityWording.EditorUnanswered,
    UnityWording.EditorRefusedUnsaid))
{
    /// <summary>The folder of Passenger's state that lists the windows listening, which the package reads.</summary>
    public const string ListingFolder = "unity-editors";

    /// <summary>How long the editor has to answer a request: it runs them between its frames, which a busy editor draws
    /// seconds apart (an import, a compilation).</summary>
    public static readonly TimeSpan Answering = TimeSpan.FromSeconds(10);

    protected override UnityEditorPeer Made(TcpClient client, Stream stream) => new(client, stream, Words);

    protected override JsonObject Welcome(UnityEditorPeer peer, JsonElement hello)
    {
        peer.Unity = JsonMembers.Text(hello, "unity");
        peer.Package = JsonMembers.Number(hello, "package") ?? 0;
        peer.Playing = JsonMembers.Bool(hello, "playing") == true;
        peer.Paused = JsonMembers.Bool(hello, "paused") == true;
        return new JsonObject { ["passenger"] = Product.Version };
    }
}

/// <summary>One Unity Editor linked to the window through Passenger's package: Unity's version, the package's, and whether
/// it plays or is paused, as it last said.</summary>
internal sealed class UnityEditorPeer(TcpClient client, Stream stream, EditorLinkWords words) : EditorPeer(client, stream, words)
{
    /// <summary>Unity's version as the editor says it (7000.0.0a22).</summary>
    public string? Unity { get; set; }

    /// <summary>The package's link version.</summary>
    public int Package { get; set; }

    /// <summary>Whether the editor is in Play mode, or entering it.</summary>
    public bool Playing { get; set; }

    /// <summary>Whether its Play mode is paused.</summary>
    public bool Paused { get; set; }
}
