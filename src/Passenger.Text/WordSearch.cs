using Passenger.Core;

namespace Passenger.Text;

/// <summary>What a person typed to find a setting in words of their own: each word looked for as <see cref="WordsMatch"/>
/// matches, the little ones ("turn", "off", "make") passed over unless nothing else was typed, and, where nothing holds
/// them all, how near something comes to them (<see cref="Near"/>).</summary>
public sealed class WordSearch
{
    /// <summary>The fewest letters of a word another form of it is found by.</summary>
    private const int Stem = 4;

    private readonly string[] pieces;

    /// <param name="little">The words passed over, apart by spaces, in each language a person may type them in.</param>
    public WordSearch(string typed, params ReadOnlySpan<string> little)
    {
        string[] all = Split(typed);
        HashSet<string> passed = new(StringComparer.Ordinal);
        foreach (string words in little)
        {
            passed.UnionWith(Split(words));
        }
        string[] telling = [.. all.Where(word => !passed.Contains(word))];
        Words = telling.Length > 0 ? telling : all;
        pieces = [.. Words.SelectMany(Pieces)];
    }

    /// <summary>The words looked for, folded; none where nothing was typed.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>Whether folded text holds every word.</summary>
    public bool Finds(string folded) => Words.All(word => WordsMatch.Holds(folded, word));

    /// <summary>How many of the words folded text comes near to, by a word of its own beginning as each does; 0 where that is
    /// fewer than half of them.</summary>
    public int Near(string folded)
    {
        int near = pieces.Count(piece => IsWide(piece) ? WordsMatch.Holds(folded, piece) : Begins(folded, piece[..Math.Min(piece.Length, Math.Max(Stem, (piece.Length * 2 + 2) / 3))]));
        return near * 2 >= pieces.Length ? near : 0;
    }

    private static string[] Split(string words) => WordsMatch.Folded(words).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A word as nearness asks for it: whole, or each pair of its characters where it is written in a script that
    /// puts no spaces between words.</summary>
    private static IEnumerable<string> Pieces(string word) =>
        IsWide(word) && word.Length > 2 ? Enumerable.Range(0, word.Length - 1).Select(at => word.Substring(at, 2)) : [word];

    private static bool IsWide(string word) => TextNavigation.ColumnAfter(word, 0, 1) > word.Length;

    /// <summary>Whether a word of folded text begins with a stem.</summary>
    private static bool Begins(string folded, string stem)
    {
        for (int at = folded.IndexOf(stem, StringComparison.Ordinal); at >= 0; at = folded.IndexOf(stem, at + 1, StringComparison.Ordinal))
        {
            if (at == 0 || !char.IsLetterOrDigit(folded[at - 1]))
            {
                return true;
            }
        }
        return false;
    }
}
