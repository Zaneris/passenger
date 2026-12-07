using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>The C# server's titles of the actions Passenger runs (<see cref="RoslynNames"/>), as the server words them in
/// the language it speaks: each English title matched through the server's own wordings of it, which its extension reads
/// from Roslyn's resources (<see cref="LearnAsync"/>), so Code Cleanup, Optimize Imports and the refactorings find their
/// actions in any language. In English, or where no server could say, a title is matched as written. The servers of one
/// process speak one language, so the last to start says for all.</summary>
internal static class ServerTitles
{
    /// <summary>The server's culture, and each title's wordings there by its English and whether it is matched whole.</summary>
    private sealed record Known(string Culture, IReadOnlyDictionary<(string English, bool Whole), IReadOnlyList<WordingFormat>> Formats);

    private static volatile Known? known;

    /// <summary>Every title Passenger matches, whole or as how a title begins.</summary>
    private static readonly (string English, bool Whole)[] Titles =
    [
        (RoslynNames.ExtractMethod, true), (RoslynNames.ExtractInterface, false), (RoslynNames.IntroduceLocal, false), (RoslynNames.Inline, false),
        (RoslynNames.IntroduceField, false), (RoslynNames.IntroduceConstant, false), (RoslynNames.IntroduceParameter, false), (RoslynNames.EncapsulateField, false),
        (RoslynNames.RemoveUnnecessaryUsings, true), (RoslynNames.SortUsings, true), .. RoslynNames.Generate.Select(g => (g, false)),
    ];

    /// <summary>Takes a server's wordings of the titles: none where it speaks English, or cannot say (no extension).</summary>
    public static async Task LearnAsync(RoslynSession session, CancellationToken cancel)
    {
        if (session.Server.Locale == ServerLocales.English)
        {
            known = null;
            return;
        }
        try
        {
            WordingsFound found = await session.WordingsAsync([.. Titles.Select(t => new WordingAsked(t.English, t.Whole))], cancel);
            known = new Known(found.Culture, Titles.Zip(found.Formats).ToDictionary(p => p.First,
                p => (IReadOnlyList<WordingFormat>)[.. p.Second.Select(WordingFormat.Read).OfType<WordingFormat>()]));
        }
        catch (LanguageServerFailed)
        {
            // A server without Passenger's extension: its titles are matched as written.
            known = null;
        }
    }

    /// <summary>Whether a server's title is one of the title of this English, as the server words it.</summary>
    public static bool Is(string title, string english) => Matches(title, english, whole: true);

    /// <summary>Whether a server's title begins as one of the titles beginning with this English does, as the server words it.</summary>
    public static bool Begins(string title, string english) => Matches(title, english, whole: false);

    private static bool Matches(string title, string english, bool whole) =>
        known?.Formats.GetValueOrDefault((english, whole)) is { } formats
            ? formats.Any(f => f.Match(title, whole) is not null)
            : whole ? title == english : title.StartsWith(english, StringComparison.Ordinal);
}
