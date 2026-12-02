using System.Collections.Concurrent;
using System.Globalization;

namespace Passenger.Core;

/// <summary>The order a person reads a list of words in, one comparer wherever one is sorted: their language's collation,
/// as the system's ICU has it for the culture they asked for (<see cref="UiLanguage.Asked"/>: German's "Ä" beside "A",
/// Chinese by pinyin for zh-Hans), a letter's case and accents told apart only where the letters are alike. Code names,
/// paths and identifiers keep ordinal order (<see cref="PathNames.Comparer"/> for paths).</summary>
public static class Collation
{
    private static readonly ConcurrentDictionary<string, StringComparer> ByCulture = new(StringComparer.Ordinal);

    /// <summary>The order of the language in force.</summary>
    public static StringComparer Shown => Of(UiLanguage.InForce);

    /// <summary>The order of <paramref name="language"/>, made once for its culture.</summary>
    public static StringComparer Of(UiLanguage language) =>
        ByCulture.GetOrAdd(language.Asked.Name, _ => StringComparer.Create(language.Asked, CompareOptions.None));
}
