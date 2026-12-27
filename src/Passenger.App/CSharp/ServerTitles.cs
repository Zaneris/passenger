using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>The C# server's titles of the actions Passenger runs and the containers its symbols come with
/// (<see cref="RoslynNames"/>), as the server words them in the language it speaks: each English matched through the
/// server's own wordings of it, which its extension reads from Roslyn's resources (<see cref="LearnAsync"/>), so Code
/// Cleanup, Optimize Imports, the refactorings and Go to Symbol read the server in any language. In English, or where no
/// server could say, a title is matched as written. The servers of one process speak one language, so the last to start
/// says for all.</summary>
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
        (RoslynNames.RemoveUnnecessaryUsings, true), (RoslynNames.RenameFile, true), (RoslynNames.SortUsings, true), (RoslynNames.Suppress, false), (RoslynNames.Configure, false), .. RoslynNames.Generate.Select(g => (g, false)),
        (RoslynNames.FixAll, true), (RoslynNames.InProject, true), (RoslynNames.InFile, true), (RoslynNames.Project, true),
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

    /// <summary>What fills each hole of a server's text that is wholly one of the wordings of this English (a container's
    /// type and project), by argument index; null where it is none.</summary>
    public static IReadOnlyDictionary<int, string>? Holes(string text, string english)
    {
        IReadOnlyList<WordingFormat> formats = known?.Formats.GetValueOrDefault((english, true)) is { Count: > 0 } said ? said
            : WordingFormat.Read(english) is { } own ? [own] : [];
        return formats.Select(format => format.Match(text, whole: true)).FirstOrDefault(holes => holes is not null);
    }

    /// <summary>The title of the fix a fix-all makes everywhere, or a title that is none as it is.</summary>
    public static string FixOf(string title) => Holes(title, RoslynNames.FixAll) is { } holes && holes.TryGetValue(0, out string? fix) ? fix : title;

    /// <summary>A server's title as the window says it: a fix of Passenger's own, which its extension offers in English, in
    /// the language in force, a fix-all around one too; the server's as it words them.</summary>
    public static Words Shown(string title)
    {
        string fix = FixOf(title);
        foreach (Func<string, Wording> own in Own)
        {
            if (WordingFormat.Read(own("{0}").English)?.Match(fix, whole: true) is { } holes)
            {
                Words said = own(holes.GetValueOrDefault(0, string.Empty)).Said;
                return fix == title ? said : AssistWords.FixAll(said);
            }
        }
        return Words.Verbatim(title);
    }

    /// <summary>The fixes the extension offers as code actions, by what fills their one hole.</summary>
    private static readonly Func<string, Wording>[] Own = [Wordings.SourceGeneratedJson, Wordings.EndpointJson, static _ => Wordings.AppBaseDirectory, static _ => Wordings.ArrayByNew];

    private static bool Matches(string title, string english, bool whole) =>
        known?.Formats.GetValueOrDefault((english, whole)) is { } formats
            ? formats.Any(f => f.Match(title, whole) is not null)
            : whole ? title == english : title.StartsWith(english, StringComparison.Ordinal);
}
