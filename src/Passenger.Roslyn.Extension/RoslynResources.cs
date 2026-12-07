using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Resources;
using Microsoft.CodeAnalysis.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>The words Roslyn's own assemblies carry, each string resource's English beside its wording in a culture, read
/// once a culture: the server's words of a title in the language it speaks (<see cref="FormatsOf"/>), and a title or
/// message in that language said again in English (<see cref="EnglishOf"/>), where one resource's wording holds it, what
/// fills its holes carried over.</summary>
internal static class RoslynResources
{
    /// <summary>A resource's English and its wording in a culture, each as words with holes.</summary>
    private sealed record Worded(string English, string Localized, WordingFormat EnglishFormat, WordingFormat Format);

    private static readonly ConcurrentDictionary<string, IReadOnlyList<Worded>> ByCulture = new(StringComparer.Ordinal);

    /// <summary>Whether a culture's words are English, so nothing needs saying again.</summary>
    public static bool IsEnglish(CultureInfo culture) => culture.Name.Length == 0 || culture.TwoLetterISOLanguageName == "en";

    /// <summary>The wordings in a culture of every resource whose English is <paramref name="english"/> (with
    /// <paramref name="whole"/>) or begins with it.</summary>
    public static IReadOnlyList<string> FormatsOf(CultureInfo culture, string english, bool whole) =>
        [.. In(culture).Where(w => whole ? w.English == english : w.English.StartsWith(english, StringComparison.Ordinal)).Select(w => w.Localized).Distinct(StringComparer.Ordinal)];

    /// <summary>A text in a culture's words said in English: the resource whose wording holds it with the most words, its
    /// English with the same fillings, each said in English too where a resource holds it (a fix-all's title around an
    /// action's); the text as it is where none holds it.</summary>
    public static string EnglishOf(CultureInfo culture, string text, int depth = 2)
    {
        Worded? best = null;
        IReadOnlyDictionary<int, string>? filled = null;
        foreach (Worded worded in In(culture))
        {
            if ((best is null || worded.Format.Words > best.Format.Words) && worded.Format.Match(text, whole: true) is { } fillings)
            {
                (best, filled) = (worded, fillings);
            }
        }
        return best is null ? text
            : best.EnglishFormat.Filled(depth == 0 ? filled! : filled!.ToDictionary(f => f.Key, f => EnglishOf(culture, f.Value, depth - 1)));
    }

    private static IReadOnlyList<Worded> In(CultureInfo culture) => ByCulture.GetOrAdd(culture.Name, _ => Read(culture));

    /// <summary>Every string resource of Roslyn's assemblies loaded in the server, in English and in a culture, each read as
    /// words with holes; one whose words are too few to tell (no letter, or under three characters) left out.</summary>
    private static List<Worded> Read(CultureInfo culture)
    {
        List<Worded> read = [];
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.GetName().Name?.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) == true))
        {
            foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".resources", StringComparison.Ordinal)))
            {
                ResourceManager manager = new(resource[..^".resources".Length], assembly);
                List<(string Key, string Text)> strings = [];
                try
                {
                    if (manager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false) is { } english)
                    {
                        foreach (DictionaryEntry entry in english)
                        {
                            if (entry.Key is string key && entry.Value is string text)
                            {
                                strings.Add((key, text));
                            }
                        }
                    }
                }
                catch (Exception unreadable) when (unreadable is MissingManifestResourceException or BadImageFormatException or IOException or InvalidOperationException)
                {
                    // A resource of another kind than strings (an embedded file named so) holds no words.
                    continue;
                }
                foreach ((string key, string text) in strings)
                {
                    if (WordingFormat.Read(text) is not { HasLetter: true, Words: >= 3 } englishFormat)
                    {
                        continue;
                    }
                    string localized = Localized(manager, key, culture) ?? text;
                    if (WordingFormat.Read(localized) is { HasLetter: true, Words: >= 3 } format)
                    {
                        read.Add(new Worded(text, localized, englishFormat, format));
                    }
                }
            }
        }
        return read;
    }

    private static string? Localized(ResourceManager manager, string key, CultureInfo culture)
    {
        try
        {
            return manager.GetString(key, culture);
        }
        catch (Exception unreadable) when (unreadable is MissingManifestResourceException or MissingSatelliteAssemblyException or InvalidOperationException)
        {
            // Its satellite unreadable, the English stands.
            return null;
        }
    }
}

/// <summary>The server's own wording, in the language it speaks, of each title asked by its English: each resource's whose
/// English is that title or begins with it, which Passenger matches the server's code actions against.</summary>
public sealed class ServerWordings : IExtensionWorkspaceMessageHandler<WordingsAsked, WordingsFound>
{
    public Task<WordingsFound> ExecuteAsync(WordingsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        CultureInfo culture = CultureInfo.CurrentUICulture;
        return Task.FromResult(new WordingsFound(culture.Name,
            [.. message.Asked.Select(a => RoslynResources.IsEnglish(culture) ? (IReadOnlyList<string>)[a.English] : RoslynResources.FormatsOf(culture, a.English, a.Whole))]));
    }
}

/// <summary>Texts the server gave in the language it speaks (code action titles, diagnostics' messages) said in English,
/// each through the resource whose wording holds it; one none holds as it is.</summary>
public sealed class EnglishWords : IExtensionWorkspaceMessageHandler<EnglishAsked, EnglishFound>
{
    public Task<EnglishFound> ExecuteAsync(EnglishAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        CultureInfo culture = CultureInfo.CurrentUICulture;
        return Task.FromResult(new EnglishFound(RoslynResources.IsEnglish(culture) ? message.Texts : [.. message.Texts.Select(t => RoslynResources.EnglishOf(culture, t))]));
    }
}
