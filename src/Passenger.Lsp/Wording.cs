using System.Text.Json.Serialization;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.Roslyn.Extension;

/// <summary>The extension's words as the window says them: <see cref="ExtensionWords"/>' key with the arguments the
/// extension gave, each words in turn, a number or text, or words listed in the person's language; or the window's own,
/// where it answers in the extension's place.</summary>
public sealed partial record Wording
{
    /// <summary>The words in each reader's language, the English as the extension wrote it where this build's resources lack
    /// the key or take other arguments.</summary>
    [JsonIgnore]
    public Words Said => Own ?? Words.Of(Kept(), typeof(ExtensionWords).Assembly);

    /// <summary>The window's own words, where it answers in the extension's place (the server not running).</summary>
    [JsonIgnore]
    private Words? Own { get; init; }

    /// <summary>Words the window says itself where the extension's answer would be, as they are.</summary>
    public static Wording Of(Words words) => new(words.English) { Own = words };

    private KeptWords Kept() => Key is { } key
        ? new KeptWords(English, typeof(ExtensionWords).FullName, key, [.. (Arguments ?? []).Select(a => new KeptArgument(a.Name, a.Text, a.Number, Words: a.Words?.Kept()))])
        : Listed is { } items ? new KeptWords(English, Said: new KeptSaid("list", Items: [.. items.Select(i => i.Kept())]))
        : new KeptWords(English);
}
