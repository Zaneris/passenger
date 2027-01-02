namespace Passenger.Win32;

/// <summary>How characters of a rich text look (CHARFORMAT): the font by its name, its size in twips, the box's own colors where none is given, and
/// whether they may be changed.</summary>
internal sealed record Look(string Font, int Size)
{
    public bool IsBold { get; init; }

    public bool IsItalic { get; init; }

    public bool IsUnderlined { get; init; }

    public bool IsStruck { get; init; }

    public bool IsProtected { get; init; }

    public bool IsLink { get; init; }

    /// <summary>Whether they take no room and show nowhere, though the text holds them.</summary>
    public bool IsHidden { get; init; }

    /// <summary>Where the words of a link lead that says it apart from them, as its own hidden words before them have it too; empty where it says none that can be followed, and null
    /// for what is no such link.</summary>
    public string? Address { get; init; }

    /// <summary>COLORREFs.</summary>
    public uint? Color { get; init; }

    public uint? Back { get; init; }

    /// <summary>How far above the line they stand, or below it, in twips.</summary>
    public int Raised { get; init; }

    /// <summary>Whether they are set small above the line (1) or below it (-1); their size is told as it was.</summary>
    public int Script { get; init; }
}

/// <summary>How a paragraph stands (PARAFORMAT): its side, its bullet, how far in it is from the left, its other lines from its first, and from the right,
/// and its tabs, all in twips.</summary>
internal sealed record Stance
{
    /// <summary>Both sides at once is drawn as the left, as Windows' box does.</summary>
    public const int Left = 1, Right = 2, Center = 3, Both = 4;

    public int Side { get; init; } = Left;

    public bool HasBullet { get; init; }

    public int Start { get; init; }

    public int Hanging { get; init; }

    public int End { get; init; }

    public IReadOnlyList<int> Tabs { get; init; } = [];
}

/// <summary>What each character of a text has, one after the other of the same kept as one run. The end of the text, where one types on, has its own, so a run
/// is always there.</summary>
internal sealed class Runs<T>(T first) where T : class
{
    private readonly List<(int Length, T Has)> runs = [(1, first)];
    private int all = 1;

    /// <summary>The run a character is in and where that begins, looked for from the nearer end: a log is written at its own.</summary>
    private (int Run, int From) Find(int character)
    {
        if (character < all / 2)
        {
            int run = 0, from = 0;
            for (; run < runs.Count - 1 && character >= from + runs[run].Length; run++)
            {
                from += runs[run].Length;
            }
            return (run, from);
        }
        int last = runs.Count - 1, begins = all - runs[last].Length;
        while (last > 0 && character < begins)
        {
            begins -= runs[--last].Length;
        }
        return (last, begins);
    }

    public T At(int character) => runs[Find(character).Run].Has;

    /// <summary>Each run between two places, cut to them.</summary>
    public IEnumerable<(int From, int To, T Has)> Between(int from, int to)
    {
        (int run, int at) = Find(from);
        for (; run < runs.Count && at < to; run++)
        {
            (int length, T has) = runs[run];
            (int begins, int ends) = (Math.Max(from, at), Math.Min(to, at + length));
            if (begins < ends)
            {
                yield return (begins, ends, has);
            }
            at += length;
        }
    }

    /// <summary>Changes what those between two places have.</summary>
    public void Change(int from, int to, Func<T, T> into) => Put(from, Math.Min(to, all) - from, [.. Between(from, to).Select(run => (run.To - run.From, into(run.Has)))]);

    /// <summary>Takes some away at a place and puts others there.</summary>
    public void Put(int at, int removed, IReadOnlyList<(int Length, T Has)> added)
    {
        (int run, int from) = Find(at);
        (int last, int lastFrom) = Find(at + removed);
        // One more to each side, as what is put there may be as they are.
        (int first, int until) = (Math.Max(0, run - 1), Math.Min(runs.Count, last + 2));
        List<(int Length, T Has)> made = [];
        void Add(int length, T has)
        {
            if (length > 0 && made.Count > 0 && made[^1].Has.Equals(has))
            {
                made[^1] = (made[^1].Length + length, has);
            }
            else if (length > 0)
            {
                made.Add((length, has));
            }
        }
        for (int i = first; i < run; i++)
        {
            Add(runs[i].Length, runs[i].Has);
        }
        Add(at - from, runs[run].Has);
        foreach ((int length, T has) in added)
        {
            Add(length, has);
        }
        Add(lastFrom + runs[last].Length - (at + removed), runs[last].Has);
        for (int i = last + 1; i < until; i++)
        {
            Add(runs[i].Length, runs[i].Has);
        }
        runs.RemoveRange(first, until - first);
        runs.InsertRange(first, made);
        all += added.Sum(put => put.Length) - removed;
    }
}
