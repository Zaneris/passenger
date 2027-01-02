namespace Passenger.Text;

/// <summary>Text written with other line breaks than a document's, made the document's: a paste, or what a language
/// server writes.</summary>
public static class LineEndings
{
    /// <summary>Text with each of its breaks ("\r\n" or "\n") written as <paramref name="eol"/>.</summary>
    public static string In(string text, string eol) =>
        text.Contains('\n', StringComparison.Ordinal) ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", eol, StringComparison.Ordinal) : text;

    /// <summary>Where <paramref name="written"/> occurs in a text, whichever of the two breaks ends each of its lines there: in
    /// order, matched ordinally, each after the last one's end.</summary>
    public static IEnumerable<TextRange> Occurrences(TextSnapshot text, string written)
    {
        string[] lines = LinesOf(written);
        if (lines.Length == 1)
        {
            foreach (int at in text.Occurrences(written))
            {
                yield return new TextRange(at, written.Length);
            }
            yield break;
        }
        // Found by the longest of its lines, which the fewest places have, then held to the lines around it.
        int longest = Array.IndexOf(lines, lines.MaxBy(line => line.Length));
        int seen = -1;
        int after = 0;
        foreach (int at in text.Occurrences(lines[longest].Length == 0 ? "\n" : lines[longest], overlapping: true))
        {
            int first = text.GetLineFromOffset(at) - longest;
            if (first <= seen)
            {
                continue;
            }
            seen = first;
            if (At(text, lines, first) is { } found && found.Start >= after)
            {
                after = found.Start + found.Length;
                yield return found;
            }
        }
    }

    /// <summary>The range some lines have from the text's line <paramref name="first"/> on, the first of them ending it, the last
    /// beginning its own; null where the text has others.</summary>
    private static TextRange? At(TextSnapshot text, string[] lines, int first)
    {
        if (first < 0 || first + lines.Length > text.LineCount)
        {
            return null;
        }
        int start = text.GetLine(first).End - lines[0].Length;
        for (int i = 0; i < lines.Length; i++)
        {
            LineSpan line = text.GetLine(first + i);
            int from = i == 0 ? start : line.Start;
            bool whole = i > 0 && i < lines.Length - 1;
            if (from < line.Start || from + lines[i].Length > line.End || (whole && line.Length != lines[i].Length) || text.GetText(from, lines[i].Length) != lines[i])
            {
                return null;
            }
        }
        return new TextRange(start, text.GetLineStart(first + lines.Length - 1) + lines[^1].Length - start);
    }

    /// <summary>What replaces <paramref name="had"/>, a text's as it is there: <paramref name="written"/> with the breaks of the
    /// lines it leaves alone, or writes one for one, as they were, and those it adds as <paramref name="eol"/>.</summary>
    public static string Through(string had, string written, string eol)
    {
        string[] old = LinesOf(had);
        string[] now = LinesOf(written);
        int most = Math.Min(old.Length, now.Length);
        int before = 0;
        while (before < most && old[before] == now[before])
        {
            before++;
        }
        int behind = 0;
        while (behind < most - before && old[^(behind + 1)] == now[^(behind + 1)])
        {
            behind++;
        }
        string[] breaks = [.. Breaks(had)];
        System.Text.StringBuilder made = new(now[0]);
        for (int i = 0; i < now.Length - 1; i++)
        {
            bool same = i < before || old.Length == now.Length;
            int was = same ? i : i - now.Length + old.Length;
            made.Append(was < breaks.Length && (same || (was >= before && i + 1 >= now.Length - behind)) ? breaks[was] : eol).Append(now[i + 1]);
        }
        return made.ToString();
    }

    private static string[] LinesOf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static IEnumerable<string> Breaks(string text)
    {
        for (int at = text.IndexOf('\n', StringComparison.Ordinal); at >= 0; at = text.IndexOf('\n', at + 1))
        {
            yield return at > 0 && text[at - 1] == '\r' ? "\r\n" : "\n";
        }
    }

    /// <summary>Edits to a text, sorted, with every break they write, or make with the text beside them, in the text's
    /// <paramref name="eol"/>: a server that diffs its own text ends an edit at the '\r' of a "\r\n" it wrote where the
    /// text has '\n', or begins one with the '\n' after a '\r' the text has. Edits that touch are made one, so a break
    /// split between them is seen whole. An edit that comes to nothing in the text's breaks is left out.</summary>
    public static List<TextEdit> Fit(TextSnapshot text, IEnumerable<TextEdit> edits, string eol)
    {
        List<TextEdit> joined = [];
        foreach (TextEdit edit in edits.Where(e => e.Length > 0 || e.Text.Length > 0).OrderBy(e => e.Start))
        {
            if (joined.Count > 0 && joined[^1].End == edit.Start)
            {
                joined[^1] = new TextEdit(joined[^1].Start, edit.End - joined[^1].Start, joined[^1].Text + edit.Text);
            }
            else
            {
                joined.Add(edit);
            }
        }
        List<TextEdit> fitted = [];
        foreach (TextEdit edit in joined)
        {
            int start = edit.Start;
            string written = edit.Text;
            bool lineFeedAfter = edit.End < text.Length && text[edit.End] == '\n';
            char first = written.Length > 0 ? written[0] : lineFeedAfter ? '\n' : '\0';
            if (start > 0 && text[start - 1] == '\r' && first == '\n')
            {
                start--;
                written = "\r" + written;
            }
            // A '\r' written before the text's '\n' is the first half of one break with it, so it stays only for "\r\n".
            string made = written.EndsWith('\r') && lineFeedAfter ? In(written[..^1], eol) + eol[..^1] : In(written, eol);
            if (edit.End - start != made.Length || text.GetText(start, made.Length) != made)
            {
                fitted.Add(new TextEdit(start, edit.End - start, made));
            }
        }
        return fitted;
    }
}
