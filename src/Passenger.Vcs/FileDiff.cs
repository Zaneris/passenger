using Passenger.Core;
using Passenger.Text;

namespace Passenger.Vcs;

/// <summary>How a diff marks the differences inside changed lines (Highlighting Differences): none (the lines alone),
/// the words or the characters that changed, or no highlighting at all.</summary>
public enum DiffHighlighting
{
    Lines,
    Words,
    Characters,
    None,
}

/// <summary>Each side's changed words, as offsets into its text.</summary>
public sealed record InlineChanges(IReadOnlyList<InlineChange> Left, IReadOnlyList<InlineChange> Right)
{
    public static InlineChanges Empty { get; } = new([], []);
}

/// <summary>A file's text compared with the last commit's: the hunks between them and the change bars they make, kept
/// with both texts, so a popup, a rollback or a diff of that same text acts on them without comparing again. Immutable,
/// and worked out off the window's thread.</summary>
public sealed class FileDiff
{
    /// <summary>After this many changes too big to compare word by word, the rest are shown by their lines alone.</summary>
    private const int MostTooBig = 3;

    private readonly string[] headLines;
    private readonly LineStarts headStarts;

    /// <summary>The lines of <see cref="Text"/>, those alike in the last commit's text the very strings of its lines.</summary>
    private readonly string[] textLines;

    private FileDiff(string head, string[] headLines, LineStarts headStarts, TextSnapshot text, string[] textLines, IReadOnlyList<DiffHunk> hunks)
    {
        Head = head;
        this.headLines = headLines;
        this.headStarts = headStarts;
        Text = text;
        this.textLines = textLines;
        Hunks = hunks;
        Marks = [.. hunks.Select(h => h.OldCount == 0 ? new ChangeMark(h.NewStart, h.NewCount, ChangeMarkKind.Added)
            : h.NewCount == 0 ? new ChangeMark(h.NewStart, 0, ChangeMarkKind.Deleted)
            : new ChangeMark(h.NewStart, h.NewCount, ChangeMarkKind.Modified))];
    }

    /// <summary>The last commit's text, empty for a file it does not have.</summary>
    public string Head { get; }

    /// <summary>The file's text the hunks are of.</summary>
    public TextSnapshot Text { get; }

    public IReadOnlyList<DiffHunk> Hunks { get; }

    /// <summary>The change bars for the file's side: lines added, lines modified, and a mark where lines went.</summary>
    public IReadOnlyList<ChangeMark> Marks { get; }

    /// <summary>Whether git stores the file's lines alike whichever of LF and CRLF ends them, as it stores the last
    /// commit's (<see cref="Git.BreaksStoredAlikeAsync"/>): then a line's separator changing between the two is nothing git
    /// keeps, and <see cref="SeparatorChanges"/> says none.</summary>
    public bool BreaksStoredAlike { get; private init; }

    public static FileDiff Compare(string head, TextSnapshot text) =>
        Compare(head, LineDiff.Lines(head), new LineStarts(head), text, LineDiff.Lines(text.ToString()), breaksAlike: false);

    /// <summary>Another text of the file compared with the same last commit, whose lines are split already, its separators
    /// stored as this one's are: only the lines between what the two texts begin and end alike with are read from it, so a
    /// key costs a reference a line and the lines it changed, never a copy of the file.</summary>
    public FileDiff Compare(TextSnapshot text) => Compare(Head, headLines, headStarts, text, LinesOf(text), BreaksStoredAlike);

    private static FileDiff Compare(string head, string[] headLines, LineStarts headStarts, TextSnapshot text, string[] lines, bool breaksAlike)
    {
        IReadOnlyList<DiffHunk> hunks = LineDiff.Hunks(headLines, lines);
        Share(headLines, lines, hunks);
        return new(head, headLines, headStarts, text, lines, hunks) { BreaksStoredAlike = breaksAlike };
    }

    /// <summary>The lines of another text of the file, as <see cref="LineDiff.Lines"/> splits them: those wholly inside
    /// what it begins and ends with as this text does taken from this one's, the rest read from it.</summary>
    private string[] LinesOf(TextSnapshot text)
    {
        int count = text.Length == 0 ? 0 : text.LineCount - (text[text.Length - 1] == '\n' ? 1 : 0);
        string[] before = textLines;
        (int start, int end) = Text.AlikeWith(text);
        int most = Math.Min(before.Length, count);
        // A line ends inside the start alike where its line feed is there, and begins inside the end alike after one that is.
        int front = Math.Min(most, text.GetLineFromOffset(start));
        int back = Math.Clamp(count - 1 - text.GetLineFromOffset(text.Length - end), 0, most - front);
        string[] lines = new string[count];
        Array.Copy(before, lines, front);
        for (int line = front; line < count - back; line++)
        {
            lines[line] = text.GetLineText(line);
        }
        Array.Copy(before, before.Length - back, lines, count - back, back);
        return lines;
    }

    /// <summary>Each line outside the hunks made the last commit's own string for it, so the text's lines keep only those
    /// it changed and the next comparison finds the rest alike by reference.</summary>
    private static void Share(string[] headLines, string[] lines, IReadOnlyList<DiffHunk> hunks)
    {
        int head = 0;
        int line = 0;
        foreach (DiffHunk hunk in hunks)
        {
            ShareUntil(hunk.NewStart);
            head = hunk.OldStart + hunk.OldCount;
            line = hunk.NewStart + hunk.NewCount;
        }
        ShareUntil(lines.Length);

        void ShareUntil(int end)
        {
            for (; line < end && head < headLines.Length; line++, head++)
            {
                if (string.Equals(lines[line], headLines[head], StringComparison.Ordinal))
                {
                    lines[line] = headLines[head];
                }
            }
        }
    }

    /// <summary>This comparison with git's answer for whether it stores the file's lines alike whichever of LF and CRLF ends
    /// them (<see cref="BreaksStoredAlike"/>).</summary>
    public FileDiff StoringBreaksAlike(bool alike) =>
        alike == BreaksStoredAlike ? this : new(Head, headLines, headStarts, Text, textLines, Hunks) { BreaksStoredAlike = alike };

    /// <summary>How the lines alike on both sides changed their separators, in words, which the hunks never show (a file
    /// turned from LF to CRLF); null where none did, or none git keeps.</summary>
    public Words? SeparatorChanges()
    {
        TextSnapshot text = Text;
        int lines = text.Length == 0 ? 0 : text.LineCount - (text[text.Length - 1] == '\n' ? 1 : 0);
        return LineDiff.SeparatorChanges(Hunks, headLines.Length, lines, HeadSeparator, line => text.GetLine(line).BreakLength switch
        {
            0 => string.Empty,
            1 => "LF",
            _ => "CRLF",
        }, BreaksStoredAlike);
    }

    /// <summary>A line of the last commit's text's separator: "LF", "CRLF", or empty for a last line that ends with none.</summary>
    private string HeadSeparator(int line)
    {
        if (line + 1 >= headStarts.Count)
        {
            return string.Empty;
        }
        int feed = headStarts[line + 1] - 1;
        return feed > headStarts[line] && Head[feed - 1] == '\r' ? "CRLF" : "LF";
    }

    /// <summary>The words (or characters) that differ inside every change with lines on both sides: on the last commit's
    /// side as offsets into <see cref="Head"/>, on the file's into <see cref="Text"/>. None for
    /// <see cref="DiffHighlighting.Lines"/> and <see cref="DiffHighlighting.None"/>. Worked out off the window's thread: its
    /// time is bounded by the words compared, never by how much of them differs.</summary>
    public InlineChanges InnerChanges(DiffHighlighting highlighting)
    {
        List<InlineChange> left = [];
        List<InlineChange> right = [];
        int tooBig = 0;
        foreach (DiffHunk hunk in Hunks)
        {
            if (tooBig >= MostTooBig)
            {
                break;
            }
            if (!Inner(hunk, highlighting, left, right))
            {
                tooBig++;
            }
        }
        return new InlineChanges(left, right);
    }

    /// <summary>The words that differ inside one change: on the last commit's side as offsets into <see cref="Before"/> of
    /// it, on the file's into <see cref="Text"/>.</summary>
    public InlineChanges InnerChanges(DiffHunk hunk, DiffHighlighting highlighting)
    {
        List<InlineChange> left = [];
        List<InlineChange> right = [];
        Inner(hunk, highlighting, left, right, inBefore: true);
        return new InlineChanges(left, right);
    }

    /// <summary>A change's differences inside its lines, added to each side's; false when it was too big to compare.</summary>
    private bool Inner(DiffHunk hunk, DiffHighlighting highlighting, List<InlineChange> left, List<InlineChange> right, bool inBefore = false)
    {
        if (hunk.OldCount == 0 || hunk.NewCount == 0 || highlighting is not (DiffHighlighting.Words or DiffHighlighting.Characters))
        {
            return true;
        }
        string[] before = headLines[hunk.OldStart..(hunk.OldStart + hunk.OldCount)];
        string[] after = [.. Enumerable.Range(hunk.NewStart, hunk.NewCount).Select(Text.GetLineText)];
        string oldText = string.Join('\n', before);
        string newText = string.Join('\n', after);
        IReadOnlyList<InlineDiff>? found = highlighting == DiffHighlighting.Words ? WordDiff.Words(oldText, newText) : WordDiff.Characters(oldText, newText);
        if (found is null)
        {
            return false;
        }
        foreach (InlineDiff change in found)
        {
            ChangeMarkKind kind = change.IsInsertion ? ChangeMarkKind.Added : change.IsDeletion ? ChangeMarkKind.Deleted : ChangeMarkKind.Modified;
            if (!change.IsInsertion)
            {
                left.Add(new InlineChange(inBefore ? TextRange.FromBounds(change.OldStart, change.OldEnd)
                    : TextRange.FromBounds(OldOffset(before, hunk.OldStart, change.OldStart), OldOffset(before, hunk.OldStart, change.OldEnd)), kind));
            }
            if (!change.IsDeletion)
            {
                right.Add(new InlineChange(TextRange.FromBounds(NewOffset(after, hunk.NewStart, change.NewStart), NewOffset(after, hunk.NewStart, change.NewEnd)), kind));
            }
        }
        return true;
    }

    /// <summary>An offset into a change's lines joined by line feeds, as an offset into the last commit's text.</summary>
    private int OldOffset(string[] lines, int first, int offset)
    {
        (int line, int column) = Place(lines, offset);
        return headStarts[first + line] + column;
    }

    /// <summary>An offset into a change's lines joined by line feeds, as an offset into the file's text.</summary>
    private int NewOffset(string[] lines, int first, int offset)
    {
        (int line, int column) = Place(lines, offset);
        return Text.GetLineStart(first + line) + column;
    }

    internal static (int Line, int Column) Place(string[] lines, int offset)
    {
        int line = 0;
        while (line < lines.Length - 1 && offset > lines[line].Length)
        {
            offset -= lines[line].Length + 1;
            line++;
        }
        return (line, offset);
    }

    /// <summary>The change a line of the file is in, where lines went being the lines either side of the place; null
    /// for a line as the last commit has it.</summary>
    public DiffHunk? HunkAt(int line) => Hunks.Cast<DiffHunk?>().FirstOrDefault(h => h!.Value.NewCount == 0
        ? line == h.Value.NewStart || line == h.Value.NewStart - 1
        : line >= h.Value.NewStart && line < h.Value.NewStart + h.Value.NewCount);

    /// <summary>Which of its changes git's index holds whole, given the file's differences from the index's text
    /// (<paramref name="fromIndex"/>, of the same text): each whose lines of the file no difference from the index meets.</summary>
    public bool[] HeldIn(FileDiff fromIndex) => [.. Hunks.Select(h => !fromIndex.Hunks.Any(w => Meet(w.NewStart, w.NewCount, h.NewStart, h.NewCount)))];

    /// <summary>Whether two stretches of a text's lines meet: a place where lines were added or taken (a count of 0) meets a
    /// stretch only inside it, and another place only where it is the same.</summary>
    private static bool Meet(int start, int count, int otherStart, int otherCount) => (count > 0, otherCount > 0) switch
    {
        (true, true) => start < otherStart + otherCount && otherStart < start + count,
        (true, false) => start < otherStart && otherStart < start + count,
        (false, true) => otherStart < start && start < otherStart + otherCount,
        (false, false) => start == otherStart,
    };

    /// <summary>The change a line of the last commit's text is in, where lines came being the lines either side of the
    /// place; null for a line the file has as it was.</summary>
    public DiffHunk? HeadHunkAt(int line) => Hunks.Cast<DiffHunk?>().FirstOrDefault(h => h!.Value.OldCount == 0
        ? line == h.Value.OldStart || line == h.Value.OldStart - 1
        : line >= h.Value.OldStart && line < h.Value.OldStart + h.Value.OldCount);

    /// <summary>Lines of <see cref="Text"/> (from 0) as the last commit numbers them, for Show History for Selection: each
    /// moved by the changes above it, and a changed one taken as the whole change's lines there. Null when none of them is
    /// in the last commit.</summary>
    public (int First, int Last)? HeadLines(int first, int last)
    {
        int from = Math.Max(0, HeadLine(first, forward: true));
        int to = Math.Min(headLines.Length - 1, HeadLine(last, forward: false));
        return from <= to ? (from, to) : null;
    }

    /// <summary>The last commit's line for a line of the file; for one added since, the committed line after it (or before
    /// it, going back).</summary>
    private int HeadLine(int line, bool forward)
    {
        int shift = 0;
        foreach (DiffHunk hunk in Hunks.OrderBy(h => h.NewStart))
        {
            if (line < hunk.NewStart)
            {
                break;
            }
            if (line < hunk.NewStart + hunk.NewCount)
            {
                return hunk.OldCount == 0
                    ? (forward ? hunk.OldStart : hunk.OldStart - 1)
                    : (forward ? hunk.OldStart : hunk.OldStart + hunk.OldCount - 1);
            }
            shift = hunk.OldStart + hunk.OldCount - (hunk.NewStart + hunk.NewCount);
        }
        return line + shift;
    }

    /// <summary>The lines a change had in the last commit, each but the last ending with <paramref name="lineBreak"/>.</summary>
    public string Before(DiffHunk hunk, string lineBreak = "\n") => string.Join(lineBreak, headLines, hunk.OldStart, hunk.OldCount);

    /// <summary>The edit to <see cref="Text"/> that puts a change's lines back as the last commit has them, keeping the
    /// file's line ending and whether it ends with one.</summary>
    public TextEdit Restore(DiffHunk hunk)
    {
        TextSnapshot text = Text;
        string eol = text.LineCount > 1 && text.GetLine(0).BreakLength == 2 ? "\r\n" : "\n";
        string old = Before(hunk, eol);
        int end = hunk.NewStart + hunk.NewCount;
        if (end < text.LineCount)
        {
            // A line follows the hunk, so every line of it ends with a break.
            int from = text.GetLineStart(hunk.NewStart);
            return new TextEdit(from, text.GetLineStart(end) - from, hunk.OldCount > 0 ? old + eol : string.Empty);
        }
        if (hunk.NewCount == 0)
        {
            return new TextEdit(text.Length, 0, eol + old);
        }
        if (hunk.OldCount == 0 && hunk.NewStart > 0)
        {
            // The last lines were added: they go with the break before them.
            LineSpan before = text.GetLine(hunk.NewStart - 1);
            return new TextEdit(before.Start + before.Length, text.Length - before.Start - before.Length, string.Empty);
        }
        int start = text.GetLineStart(hunk.NewStart);
        return new TextEdit(start, text.Length - start, old);
    }
}
