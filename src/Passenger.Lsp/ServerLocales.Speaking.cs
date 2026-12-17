using System.Globalization;
using Passenger.Core;

namespace Passenger.Lsp;

/// <summary>Which of the languages a server carries words of it speaks for each of Passenger's, by the cultures alone: the
/// one rule by which a server is started in a language and by which the build leaves out of roslyn/ the languages none
/// of Passenger's has it speak (<see cref="NeverSpoken"/>, run by tools/Passenger.RoslynPatch, which links this file).</summary>
public static partial class ServerLocales
{
    public const string English = "en";

    /// <summary>The culture of <paramref name="carried"/> (the server's, by their folders' names) the server speaks for a
    /// language: the first of the language's chain it carries, else one region's of the language Passenger's words reach
    /// (Portuguese as Brazil's); English for English, a pseudo-locale, or a language it carries none of.</summary>
    public static string Of(UiLanguage language, IReadOnlyList<string> carried)
    {
        if (language.Reached is not { } reached)
        {
            return English;
        }
        foreach (CultureInfo step in UiLanguage.Chain(language.Asked))
        {
            if (carried.FirstOrDefault(c => c.Equals(step.Name, StringComparison.OrdinalIgnoreCase)) is { } named)
            {
                return named;
            }
        }
        return carried.FirstOrDefault(c => CultureInfo.GetCultureInfo(c).Parent.Name.Equals(reached.Name, StringComparison.OrdinalIgnoreCase)) ?? English;
    }

    /// <summary>The cultures of <paramref name="carried"/> the server speaks for no language a person may ask, given
    /// Passenger's <paramref name="languages"/>: each is spoken, if at all, for a language asked as one of Passenger's or
    /// as one the server carries, whose chains hold every other asker's choice.</summary>
    public static IReadOnlyList<string> NeverSpoken(IReadOnlyList<CultureInfo> languages, IReadOnlyList<string> carried)
    {
        HashSet<string> spoken = new(StringComparer.OrdinalIgnoreCase);
        foreach (string asked in languages.Select(language => language.Name).Concat(carried))
        {
            if (UiLanguage.Of(asked, languages) is { } language)
            {
                spoken.Add(Of(language, carried));
            }
        }
        return [.. carried.Where(culture => !spoken.Contains(culture))];
    }

    /// <summary>The cultures whose words of Roslyn's features the server's folder holds, by their folders' names.</summary>
    public static IReadOnlyList<string> CarriedIn(string serverFolder) => Directory.Exists(serverFolder)
        ? [.. Directory.EnumerateDirectories(serverFolder).Where(d => File.Exists(Path.Combine(d, "Microsoft.CodeAnalysis.Features.resources.dll")))
            .Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
        : [];
}
