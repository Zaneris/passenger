using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>How a run of line comments folds in every language: two lines or more in a row, each a line comment alone, fold
/// as one region from the end of the first, which shows, to the end of the last, so a block of comments or code commented
/// out folds where it stands. Each language's reading tells which lines those are, in order (<see cref="Add"/>).</summary>
internal struct CommentRun
{
    private int first;
    private int last;
    private bool open;

    /// <summary>Takes the next line, from zero, found to hold a line comment alone: a line after the run's last goes on with
    /// it, any other ends it and begins the next.</summary>
    public void Add(TextSnapshot text, List<FoldRegion> found, int line)
    {
        if (open && line == last + 1)
        {
            last = line;
            return;
        }
        End(text, found);
        (first, last, open) = (line, line, true);
    }

    /// <summary>Folds the run under way where it holds two lines or more, then begins none.</summary>
    public void End(TextSnapshot text, List<FoldRegion> found)
    {
        if (open && last > first)
        {
            found.Add(new FoldRegion(text.GetLine(first).End, text.GetLine(last).End, FoldPlaceholder.Hidden, Kind: FoldKind.Comment));
        }
        open = false;
    }

    /// <summary>Whether the text of a line before <paramref name="column"/> is blank and a line comment's
    /// <paramref name="prefix"/> stands there.</summary>
    public static bool AloneAt(TextSnapshot text, int line, int column, string prefix)
    {
        int start = text.GetLineStart(line);
        int at = start + column;
        if (at + prefix.Length > text.GetLine(line).End)
        {
            return false;
        }
        for (int i = start; i < at; i++)
        {
            if (text[i] is not (' ' or '\t'))
            {
                return false;
            }
        }
        for (int i = 0; i < prefix.Length; i++)
        {
            if (text[at + i] != prefix[i])
            {
                return false;
            }
        }
        return true;
    }
}
