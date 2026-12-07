using System.Globalization;
using System.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>A .NET format string read as words with holes ("Introduce parameter for '{0}'", in German "Parameter für "{0}"
/// einführen"): whether a text is those words with something in each hole, whole or at its start, what fills each hole,
/// and the format written with given fillings. Doubled braces are literal; a hole's alignment and format are passed over.
/// Compiled into the extension and into Passenger.Lsp, so the server's words are matched one way at both ends.</summary>
public sealed class WordingFormat
{
    /// <summary>The words before, between and after the holes: one more than the holes.</summary>
    private readonly IReadOnlyList<string> literals;

    /// <summary>Each hole's argument index, in the order the holes are written.</summary>
    private readonly IReadOnlyList<int> holes;

    private WordingFormat(IReadOnlyList<string> literals, IReadOnlyList<int> holes)
    {
        this.literals = literals;
        this.holes = holes;
        Words = literals.Sum(l => l.Length);
        HasLetter = literals.Any(l => l.Any(char.IsLetter));
    }

    /// <summary>How many characters of words it holds beside its holes: the more, the surer a match.</summary>
    public int Words { get; }

    /// <summary>Whether its words hold a letter: one of punctuation and holes alone matches too much to tell anything.</summary>
    public bool HasLetter { get; }

    /// <summary>A format string's words and holes; null for one .NET would refuse (a lone brace, a hole with no index).</summary>
    public static WordingFormat? Read(string format)
    {
        List<string> literals = [];
        List<int> holes = [];
        StringBuilder words = new();
        for (int at = 0; at < format.Length; at++)
        {
            char c = format[at];
            if (c is '{' or '}' && at + 1 < format.Length && format[at + 1] == c)
            {
                words.Append(c);
                at++;
                continue;
            }
            if (c == '}')
            {
                return null;
            }
            if (c != '{')
            {
                words.Append(c);
                continue;
            }
            int end = format.IndexOf('}', at);
            int digits = at + 1;
            while (digits < format.Length && char.IsAsciiDigit(format[digits]))
            {
                digits++;
            }
            if (end < 0 || digits == at + 1 || digits >= format.Length || format[digits] is not (',' or ':' or '}')
                || !int.TryParse(format.AsSpan(at + 1, digits - at - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return null;
            }
            literals.Add(words.ToString());
            words.Clear();
            holes.Add(index);
            at = end;
        }
        literals.Add(words.ToString());
        return new WordingFormat(literals, holes);
    }

    /// <summary>What fills each hole where a text is these words, by argument index: the whole text, or (with
    /// <paramref name="whole"/> false) its start, any text after; null where it is not. Each hole takes at least a
    /// character and the least that lets the words after it follow; a hole written twice takes the same text both times.</summary>
    public IReadOnlyDictionary<int, string>? Match(string text, bool whole)
    {
        if (!text.StartsWith(literals[0], StringComparison.Ordinal))
        {
            return null;
        }
        if (holes.Count == 0)
        {
            return !whole || text.Length == literals[0].Length ? new Dictionary<int, string>() : null;
        }
        Dictionary<int, string> filled = [];
        int at = literals[0].Length;
        for (int hole = 0; hole < holes.Count; hole++)
        {
            string next = literals[hole + 1];
            bool last = hole == holes.Count - 1;
            int end;
            if (last && whole)
            {
                end = text.Length - next.Length;
                if (end <= at || !text.EndsWith(next, StringComparison.Ordinal))
                {
                    return null;
                }
            }
            else if (next.Length == 0)
            {
                // Two holes side by side cannot be told apart; one last, its start asked, takes the rest.
                if (!last || text.Length <= at)
                {
                    return null;
                }
                end = text.Length;
            }
            else if (at + 1 > text.Length || (end = text.IndexOf(next, at + 1, StringComparison.Ordinal)) < 0)
            {
                return null;
            }
            string value = text[at..end];
            if (filled.TryGetValue(holes[hole], out string? same) && same != value)
            {
                return null;
            }
            filled[holes[hole]] = value;
            at = end + next.Length;
        }
        return filled;
    }

    /// <summary>The format with each hole filled by its argument's text; a hole with none given keeps its index written.</summary>
    public string Filled(IReadOnlyDictionary<int, string> fillings)
    {
        StringBuilder text = new(literals[0]);
        for (int hole = 0; hole < holes.Count; hole++)
        {
            text.Append(fillings.TryGetValue(holes[hole], out string? value) ? value : string.Create(CultureInfo.InvariantCulture, $"{{{holes[hole]}}}"));
            text.Append(literals[hole + 1]);
        }
        return text.ToString();
    }
}
