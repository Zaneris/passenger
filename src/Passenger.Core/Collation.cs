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
    private static readonly ConcurrentDictionary<string, StringComparer> NumberedByCulture = new(StringComparer.Ordinal);

    /// <summary>The order of the language in force.</summary>
    public static StringComparer Shown => Of(UiLanguage.InForce);

    /// <summary>The order of <paramref name="language"/>, made once for its culture.</summary>
    public static StringComparer Of(UiLanguage language) =>
        ByCulture.GetOrAdd(language.Asked.Name, _ => StringComparer.Create(language.Asked, CompareOptions.None));

    /// <summary>The order of the language in force for a table's column of text: a run of digits read as its number (item2
    /// before item10) and a letter's case set aside, so rows alike in all but case keep their order.</summary>
    public static StringComparer ShownNumbered
    {
        get
        {
            CultureInfo asked = UiLanguage.InForce.Asked;
            return NumberedByCulture.GetOrAdd(asked.Name, _ => StringComparer.Create(asked, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering));
        }
    }
}
