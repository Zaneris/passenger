using System.Globalization;
using System.Text;

namespace Passenger.Core;

/// <summary>Whether words a person reads hold what they typed, one matcher wherever words are searched (Find Action, Settings,
/// the Step Library, completion of words, a drop-down's search): case and accents ignored, so "debogage" finds "Débogage",
/// "anderung" "Änderung" and Turkish's "noktasi" "noktası", its I, İ, ı and i one letter. Each side is folded (<see
/// cref="Folded"/>), a list's words once as it is made, never at each key: as long as the text, each character its letter
/// without its accents, in lower case. Code names and paths are matched as they are written.</summary>
public static class WordsMatch
{
    /// <summary>Each character of the Basic Multilingual Plane folded, filled as each is first met (by any thread, each
    /// writing the same); 0 where not yet.</summary>
    private static readonly char[] Table = new char[char.MaxValue + 1];

    /// <summary>The text folded for matching: the same text where it is ASCII in lower case already, nothing allocated.</summary>
    public static string Folded(string text)
    {
        int at = 0;
        while (at < text.Length && text[at] < 0x80 && !char.IsAsciiLetterUpper(text[at]))
        {
            at++;
        }
        return at == text.Length ? text : string.Create(text.Length, text, static (into, from) =>
        {
            for (int i = 0; i < from.Length; i++)
            {
                into[i] = Fold(from[i]);
            }
        });
    }

    /// <summary>Whether folded words hold folded typed words anywhere.</summary>
    public static bool Holds(string folded, string typed) => folded.Contains(typed, StringComparison.Ordinal);

    /// <summary>Whether folded words begin with folded typed words.</summary>
    public static bool Begins(string folded, string typed) => folded.StartsWith(typed, StringComparison.Ordinal);

    /// <summary>Whether words hold typed words, each folded now: for a list asked once, never a list asked at each key.</summary>
    public static bool Finds(string words, string typed) => Holds(Folded(words), Folded(typed));

    /// <summary>A character's letter without its accents, in lower case, Turkish's dotless ı an i as its capital I is; a
    /// surrogate as it is.</summary>
    internal static char Fold(char c)
    {
        if (c < 0x80)
        {
            return char.ToLowerInvariant(c);
        }
        if (char.IsSurrogate(c))
        {
            return c;
        }
        if (c == 'ı')
        {
            return 'i';
        }
        char kept = Table[c];
        if (kept != 0)
        {
            return kept;
        }
        string apart = c.ToString().Normalize(NormalizationForm.FormD);
        bool marked = apart.Length > 1 && CharUnicodeInfo.GetUnicodeCategory(apart[0]) != UnicodeCategory.NonSpacingMark;
        for (int i = 1; marked && i < apart.Length; i++)
        {
            marked = CharUnicodeInfo.GetUnicodeCategory(apart[i]) == UnicodeCategory.NonSpacingMark;
        }
        char folded = char.ToLowerInvariant(marked ? apart[0] : c);
        Table[c] = folded;
        return folded;
    }
}
