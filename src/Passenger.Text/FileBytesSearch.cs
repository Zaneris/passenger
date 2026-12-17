namespace Passenger.Text;

/// <summary>One worker's search of files' bytes for a query's matches, as Find in Files reads a file the editor does not
/// hold: the bytes looked at for the query's run first (<see cref="MatchFilter"/>), and only those that may hold a match
/// read as text, as <see cref="FileText.FromBytes"/> reads them, and searched. It keeps its buffer of characters for the
/// next file: one thread's at a time.</summary>
public sealed class FileBytesSearch(SearchPattern pattern, MatchFilter? filter)
{
    private char[] chars = [];

    /// <summary>How many files it read as text.</summary>
    public int Decoded { get; private set; }

    /// <summary>A file's text and its matches, at most <paramref name="limit"/>; null where its bytes hold no match or are
    /// binary. <paramref name="configured"/> is the encoding its .editorconfig names, asked only of bytes not UTF-8.</summary>
    public (string Text, SearchResult Found)? Search(ReadOnlySpan<byte> bytes, Func<FileEncoding?> configured, int limit)
    {
        if ((filter is not null && !filter.MayMatch(bytes, ref chars)) || FileText.FromBytes(bytes, null, configured) is not { } file)
        {
            return null;
        }
        Decoded++;
        return (file.Text, TextSearch.FindAll(file.Text, pattern, limit));
    }
}
