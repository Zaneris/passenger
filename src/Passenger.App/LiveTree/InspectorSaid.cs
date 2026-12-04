using System.Text.Json.Serialization;
using Passenger.App.LiveTree;
using Passenger.Core;

namespace Passenger.Inspector;

/// <summary>An inspector's words as the window says them: <see cref="InspectorWords"/>' key with the arguments the inspector
/// gave, each words in turn, a number or text, in the person's language; as written where they are a name or the framework's
/// own, and in the inspector's English where this build's resources lack the key or take other arguments; or the window's
/// own, where it answers in an inspector's place (a Godot game's and a Unity scene's elements, a Windows Forms element's
/// designer code).</summary>
public sealed partial record InspectorSaid
{
    [JsonIgnore]
    public Core.Words Said => Own ?? Core.Words.Of(Kept(), typeof(InspectorWords).Assembly);

    /// <summary>The window's own words, where it answers in an inspector's place.</summary>
    [JsonIgnore]
    private Core.Words? Own { get; init; }

    /// <summary>Words the window says itself where an inspector's would be, as they are.</summary>
    public static InspectorSaid Of(Core.Words words) => new(words.English) { Own = words };

    private KeptWords Kept() => Key is { } key
        ? new KeptWords(English, typeof(InspectorWords).FullName, key, [.. (Arguments ?? []).Select(a => new KeptArgument(a.Name, a.Text, a.Number, Words: a.Words?.Kept()))])
        : new KeptWords(English);
}
