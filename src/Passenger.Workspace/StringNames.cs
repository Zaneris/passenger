using System.Text.RegularExpressions;

namespace Passenger.Workspace;

/// <summary>A string in code, as it may give classes and ids: where what it says begins and ends, where other code is put
/// into it, and whether a string is joined to it just before or just after.</summary>
internal readonly ref struct CodeString(string text, int start, int end, ReadOnlySpan<(int Start, int End)> holes, bool joined, bool goesOn)
{
    /// <summary>The text it is in.</summary>
    public string Text { get; } = text;
    public int Start { get; } = start;
    public int End { get; } = end;

    /// <summary>What is put into it (<c>${…}</c>, <c>{…}</c>), in the order written, its marks included.</summary>
    public ReadOnlySpan<(int Start, int End)> Holes { get; } = holes;
    public bool Joined { get; } = joined;
    public bool GoesOn { get; } = goesOn;
}

/// <summary>The words of a string in code (<see cref="CodeString"/>) and the names they may give: one of a word whole, and one
/// put together from a word and what is put into it or joined to it. Pure, each string passed once.</summary>
internal static partial class StringNames
{
    /// <summary>A word of a string: where it is, where the first code put into it begins and the last ends (none: -1), and
    /// whether it is whole, with nothing put into it or joined to it.</summary>
    public readonly record struct Word(int Start, int End, int FirstHole, int LastHole, bool Whole);

    public static List<Word> WordsOf(CodeString said, StyleReading reading)
    {
        List<Word> words = [];
        ReadOnlySpan<(int Start, int End)> holes = said.Holes;
        int i = said.Start;
        while (i < said.End)
        {
            int from = i;
            while (i < said.End && char.IsWhiteSpace(said.Text[i]))
            {
                i++;
            }
            int word = i;
            (int first, int last) = (-1, -1);
            int put = 0;
            while (i < said.End && !char.IsWhiteSpace(said.Text[i]))
            {
                if (holes.Length > 0 && holes[0].Start == i)
                {
                    first = first < 0 ? i : first;
                    put += holes[0].End - i;
                    i = last = holes[0].End;
                    holes = holes[1..];
                    continue;
                }
                i++;
            }
            reading.Over(i - from - put);
            if (i > word)
            {
                words.Add(new Word(word, i, first, last, first < 0 && !(said.Joined && word == said.Start) && !(said.GoesOn && i == said.End)));
            }
        }
        return words;
    }

    /// <summary>The names a string may give: each of its words, where all could be names, and one put together, by what it
    /// begins and ends with; <paramref name="partsAlone"/> the ones put together only.</summary>
    public static void Perhaps(CodeString said, StyleReading reading, List<StyleGuess> guesses, bool partsAlone = false)
    {
        string text = said.Text;
        List<Word> words = WordsOf(said, reading);
        if (!partsAlone && words.Any(w => w.Whole && !Named().IsMatch(text.AsSpan(w.Start, w.End - w.Start))))
        {
            return;
        }
        foreach (Word word in words)
        {
            if (word.Whole)
            {
                if (!partsAlone)
                {
                    bool marked = text[word.Start] is '.' or '#';
                    int at = word.Start + (marked ? 1 : 0);
                    string name = text[at..word.End];
                    guesses.Add(new StyleGuess(name, string.Empty, at, name.Length, name, marked ? text[word.Start] == '#' : null));
                }
                continue;
            }
            string begins = (word.FirstHole >= 0 ? text[word.Start..word.FirstHole] : said.GoesOn && word.End == said.End ? text[word.Start..word.End] : string.Empty).TrimStart('.', '#');
            string ends = word.LastHole >= 0 ? text[word.LastHole..word.End] : said.Joined && word.Start == said.Start ? text[word.Start..word.End] : string.Empty;
            // Joined on both sides, a string is neither what a name begins with nor what it ends with.
            if (PutTogether(begins, ends) && begins != ends)
            {
                guesses.Add(new StyleGuess(begins, ends, word.Start, word.End - word.Start));
            }
        }
    }

    /// <summary>Whether a name may be put together from what it begins and ends with: each part that is given ends or begins
    /// at a '-' or a '_', as any name may begin with a letter.</summary>
    public static bool PutTogether(string begins, string ends) =>
        Part().IsMatch(begins + ends) && (begins.Length == 0 || begins[^1] is '-' or '_') && (ends.Length == 0 || ends[0] is '-' or '_');

    /// <summary>A word that could be a class or an id, or a selector of one.</summary>
    [GeneratedRegex(@"^[.#]?-{0,2}[A-Za-z_\u0080-\uFFFF][\w\u0080-\uFFFF:/-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    /// <summary>The parts of a name put together: two characters of one at least.</summary>
    [GeneratedRegex(@"[\w\u0080-\uFFFF][\w\u0080-\uFFFF-]", RegexOptions.CultureInvariant)]
    private static partial Regex Part();
}
