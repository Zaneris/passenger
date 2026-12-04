namespace Passenger.Text;

/// <summary>Where an entry of a Go to list comes from, as <see cref="GoToRank"/> ranks it, the person's own first.</summary>
public enum CodeOrigin
{
    /// <summary>The person's own: a file of the open folder, or one a project links in from elsewhere.</summary>
    Own,

    /// <summary>What a generator or a build wrote: a source generator's document, a build's output.</summary>
    Generated,

    /// <summary>A package's file.</summary>
    Package,
}

/// <summary>The one order of every Go to list (Go to File, Go to Symbol, Go to Everything, an agent's find_symbol): a name
/// typed whole first, in its own letter case before another; then the person's own code before generated code, and that
/// before a package's; then how well the query names it (<see cref="FuzzyMatch"/>: its start, its humps, anywhere in it,
/// its letters in order, a shorter name or path first). Higher ranks first; an entry the query names none of these ways
/// has no rank and goes after all that have one.</summary>
public readonly record struct GoToRank(int Whole, CodeOrigin Origin, int Score) : IComparable<GoToRank>
{
    /// <summary>A file's rank by its path from the open folder, as Go to File reads it; null where the query names it no way.</summary>
    public static GoToRank? OfFile(string query, string relativePath, CodeOrigin origin) =>
        FuzzyMatch.Score(query, relativePath) is { } score ? OfFile(query, relativePath, origin, score) : null;

    /// <summary><see cref="OfFile(string, string, CodeOrigin)"/> for a file whose letters were read as the folder was indexed
    /// (<see cref="FuzzyMatch.Score(string, ulong, string, PathLetters)"/>), nothing allocated.</summary>
    public static GoToRank? OfFile(string query, ulong wanted, string relativePath, PathLetters letters, CodeOrigin origin) =>
        FuzzyMatch.Score(query, wanted, relativePath, letters) is { } score ? OfFile(query, relativePath, origin, score) : null;

    /// <summary>A symbol's rank by its name read up to its parameters or type parameters ("Add(int)", "List&lt;T&gt;"); null
    /// where the query names it no way.</summary>
    public static GoToRank? OfName(string query, string name, CodeOrigin origin)
    {
        int cut = name.AsSpan().IndexOfAny('(', '<');
        string read = cut > 0 ? name[..cut] : name;
        return FuzzyMatch.Name(query, read) is { } score ? new GoToRank(WholeIn(query, read, read), origin, score) : null;
    }

    /// <summary>Entries best first by their ranks, those of none after them all, each kept in its given order among its
    /// equals, for a list to order further among those.</summary>
    public static IOrderedEnumerable<T> Ordered<T>(IEnumerable<T> entries, Func<T, GoToRank?> rank) => entries.OrderByDescending(rank);

    public int CompareTo(GoToRank other) =>
        Whole != other.Whole ? Whole.CompareTo(other.Whole)
        : Origin != other.Origin ? ((int)other.Origin).CompareTo((int)Origin)
        : Score.CompareTo(other.Score);

    private static GoToRank OfFile(string query, string relativePath, CodeOrigin origin, int score)
    {
        ReadOnlySpan<char> name = Path.GetFileName(relativePath.AsSpan());
        return new GoToRank(WholeIn(query, name, Path.GetFileNameWithoutExtension(name)), origin, score);
    }

    /// <summary>How whole a name, or its stem, is typed: 2 in its own letter case, 1 in another, 0 in part.</summary>
    private static int WholeIn(string query, ReadOnlySpan<char> name, ReadOnlySpan<char> stem) =>
        name.SequenceEqual(query) || stem.SequenceEqual(query) ? 2
        : name.Equals(query, StringComparison.OrdinalIgnoreCase) || stem.Equals(query, StringComparison.OrdinalIgnoreCase) ? 1
        : 0;
}
