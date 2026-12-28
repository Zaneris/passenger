using System.Text;

namespace Passenger.Core;

/// <summary>What is typed in a filter over a list, read one way by every filter: each word looked for on its own, wherever in
/// a row's words it stands, all of them wanted, case and accents ignored as <see cref="WordsMatch"/> ignores them. A row's
/// words are read as they are, nothing made of them, so a filter may ask at each key.</summary>
public sealed class TypedWords
{
    /// <summary>No word typed, which leaves every row.</summary>
    public static readonly TypedWords None = new(string.Empty);

    /// <summary>The words last read, as a filter asks the same of every row.</summary>
    private static volatile TypedWords last = None;

    private readonly string typed;

    private TypedWords(string typed)
        : this(typed, WordsMatch.Folded(typed).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
    {
    }

    private TypedWords(string typed, string[] words)
    {
        this.typed = typed;
        Words = words;
    }

    /// <summary>The words of what is typed, folded; none where nothing but space is.</summary>
    public IReadOnlyList<string> Words { get; }

    /// <summary>Whether no word is typed, so the filter leaves every row.</summary>
    public bool IsEmpty => Words.Count == 0;

    public static TypedWords Of(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return None;
        }
        TypedWords read = last;
        return read.typed == typed ? read : last = new TypedWords(typed);
    }

    /// <summary>Whether each word is held by one of a row's words (its name, its place, its code); every row's are while none
    /// is typed.</summary>
    public bool Fit(params ReadOnlySpan<string?> row)
    {
        foreach (string word in Words)
        {
            bool held = false;
            foreach (string? words in row)
            {
                held |= !held && Holds(words, word);
            }
            if (!held)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether a row's own name holds one of the words.</summary>
    public bool HoldsAny(string name) => Words.Any(word => Holds(name, word));

    /// <summary>The words still looked for under a tree's row, those the row's own name holds taken out: a row under it is
    /// found by its name with the names above it ("cart adds" finds Adds in CartTests). The same words where it holds none.</summary>
    public TypedWords Under(string name)
    {
        string[] left = [.. Words.Where(word => !Holds(name, word))];
        return left.Length == Words.Count ? this : new TypedWords(string.Join(' ', left), left);
    }

    /// <summary>Whether a row's words hold a folded word anywhere.</summary>
    public static bool Holds(ReadOnlySpan<char> text, string word)
    {
        if (Ascii.IsValid(word) && text.Contains(word, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (Ascii.IsValid(text))
        {
            return false;
        }
        for (int at = 0; at <= text.Length - word.Length; at++)
        {
            int held = 0;
            while (held < word.Length && WordsMatch.Fold(text[at + held]) == word[held])
            {
                held++;
            }
            if (held == word.Length)
            {
                return true;
            }
        }
        return false;
    }
}
