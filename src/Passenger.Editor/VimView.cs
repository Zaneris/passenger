using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Which line shown H, M and L go to: counted from the top, the middle, or counted from the bottom.</summary>
public enum VimScreenLine
{
    Top,
    Middle,
    Bottom,
}

/// <summary>What Vim mode asks of the editor it edits in: how it indents and breaks lines, and what is on screen.</summary>
public interface IVimView
{
    IndentOptions Indent { get; }

    string LineEnding { get; }

    MarkupKind Markup { get; }

    /// <summary>The line comment's mark of the language edited, which gq keeps at the start of every line it wraps a
    /// comment to; null for Vim's own marks.</summary>
    string? LineComment { get; }

    /// <summary>The width gq wraps at where textwidth is not set (a file's max_line_length); 0 for Vim's 79.</summary>
    int LineLength { get; }

    /// <summary>Why the text refuses every change (a file shown read-only), in the host's words, empty where it has none;
    /// null where the text takes changes.</summary>
    Words? Refuses { get; }

    /// <summary>Whether the file keeps a final line break, as Vim's 'eol' says: then the text's final line break ends it,
    /// the empty line after it no line; else a final line break begins an empty last line, which a caret stands on.</summary>
    bool KeepsFinalLineBreak { get; }

    /// <summary>gj and gk: the offset <paramref name="rows"/> rows of the screen below (above when negative), wrapped
    /// lines' rows counted, at the x the offset is drawn at; the offset itself where there is no such row.</summary>
    int RowsAway(TextSnapshot text, int offset, int rows);

    /// <summary>H, M and L: the line of the row <paramref name="count"/> - 1 rows below the top shown whole (above the
    /// bottom one), or of the middle row shown.</summary>
    int LineShown(TextSnapshot text, VimScreenLine at, int count);

    /// <summary>Where the mark <paramref name="name"/> stands in the text now, carried through the edits since it was
    /// set; null where it was never set.</summary>
    int? Mark(char name, TextSnapshot text);

    /// <summary>Sets the mark <paramref name="name"/> at an offset of the text shown, <paramref name="text"/>.</summary>
    void SetMark(char name, int offset, TextSnapshot text);

    /// <summary>Takes the mark <paramref name="name"/> away, as a delete of its line does; nothing where it is not set.</summary>
    void EraseMark(char name);

    /// <summary>The lines closed folds hide in <paramref name="text"/>, in order and never touching, each shown on the
    /// line before it: what Vim mode takes as one line with that line (<see cref="TextEditing.ShownLine"/>).</summary>
    IReadOnlyList<(int First, int Last)> Folded(TextSnapshot text);

    /// <summary>Opens the closed fold <paramref name="line"/> of <paramref name="text"/> shows or hides, and any holding
    /// it; nothing where none does.</summary>
    void OpenFold(TextSnapshot text, int line);

    /// <summary>The fold regions of <paramref name="text"/>, open or closed, in the order they start: each from the line it
    /// shows on to its last, and whether it is closed.</summary>
    IReadOnlyList<(int First, int Last, bool Closed)> Folds(TextSnapshot text);

    /// <summary>Runs one of the editor's folding actions (<see cref="FoldActions"/>) as at line <paramref name="line"/> of
    /// <paramref name="text"/>.</summary>
    void RunFolding(TextSnapshot text, int line, string action);
}

/// <summary>A view of the text with no screen: every line one row, and every line shown but those its closed folds hide
/// (<see cref="Fold"/>), for Vim mode's tests and any host without an editor.</summary>
public sealed class VimTextView(IndentOptions indent, string lineEnding = "\n", MarkupKind markup = MarkupKind.None) : IVimView
{
    /// <summary>Each mark's character and the start of its line, carried through edits (<see cref="Follow"/>), and the
    /// column it was set in.</summary>
    private readonly Dictionary<char, (int At, int LineStart, int Column)> marks = [];

    /// <summary>The fold regions, closed or opened: from the end of the line each shows on to the end of its last line,
    /// carried through edits as an editor's regions are (<see cref="FoldList.Through"/>).</summary>
    private List<FoldRegion> folds = [];

    public string? LineComment { get; init; }

    public int LineLength { get; init; }

    public Words? Refuses { get; init; }

    public bool KeepsFinalLineBreak { get; init; } = true;

    public IndentOptions Indent { get; } = indent;

    public string LineEnding { get; } = lineEnding;

    public MarkupKind Markup { get; } = markup;

    public int RowsAway(TextSnapshot text, int offset, int rows)
    {
        if (VimMotions.LinesAway(text, offset, rows, KeepsFinalLineBreak) is not { } line)
        {
            return offset;
        }
        return VimMotions.OffsetAtColumn(text, line, TextNavigation.VisualColumn(text, offset, Indent.TabWidth), Indent.TabWidth);
    }

    public int LineShown(TextSnapshot text, VimScreenLine at, int count)
    {
        int last = VimMotions.LastLine(text, KeepsFinalLineBreak);
        return at switch
        {
            VimScreenLine.Top => Math.Min(count - 1, last),
            VimScreenLine.Bottom => Math.Max(last - count + 1, 0),
            _ => last / 2,
        };
    }

    public int? Mark(char name, TextSnapshot text) => marks.TryGetValue(name, out (int At, int LineStart, int Column) held) ? VimMarks.Place(text, held.At, held.LineStart, held.Column) : null;

    public void SetMark(char name, int offset, TextSnapshot text)
    {
        int lineStart = VimMotions.LineOf(text, Math.Min(offset, text.Length)).Start;
        marks[name] = (offset, lineStart, offset - lineStart);
    }

    public void EraseMark(char name) => marks.Remove(name);

    /// <summary>Folds and closes lines <paramref name="first"/> to <paramref name="last"/> of <paramref name="text"/>:
    /// the first shown, the rest hidden behind it.</summary>
    public void Fold(TextSnapshot text, int first, int last) =>
        folds = [.. folds.Append(new FoldRegion(text.GetLine(first).End, text.GetLine(last).End, string.Empty, Folded: true)).OrderBy(f => f.Start).ThenByDescending(f => f.End)];

    public IReadOnlyList<(int First, int Last)> Folded(TextSnapshot text)
    {
        List<(int First, int Last)> hidden = [];
        foreach (FoldRegion fold in folds)
        {
            if (!fold.Folded || fold.Start > fold.End || fold.End > text.Length)
            {
                continue;
            }
            int first = text.GetLineFromOffset(fold.Start) + 1;
            int last = text.GetLineFromOffset(fold.End);
            if (last >= first)
            {
                TextEditing.Join(hidden, first, last);
            }
        }
        return hidden;
    }

    public void OpenFold(TextSnapshot text, int line) =>
        folds = [.. folds.Select(f => f.End <= text.Length && text.GetLineFromOffset(f.Start) <= line && line <= text.GetLineFromOffset(f.End) ? f with { Folded = false } : f)];

    public IReadOnlyList<(int First, int Last, bool Closed)> Folds(TextSnapshot text) => FoldActions.Lines(text, folds);

    public void RunFolding(TextSnapshot text, int line, string action)
    {
        if (FoldActions.Folded(text, folds, line, action) is { } folded)
        {
            folds = [.. folds.Select((f, i) => f with { Folded = folded[i] })];
        }
    }

    /// <summary>The marks carried through edits made to the text (sorted, in the old text's coordinates), as an editor's
    /// anchors carry them: one in text taken out lands where it was taken. Each then keeps the column it reached on a
    /// line it was joined to (<see cref="VimMarks.Rebased"/>), in <paramref name="after"/>, the text the edits made.</summary>
    public void Follow(IReadOnlyList<TextEdit> edits, TextSnapshot after)
    {
        // A fold whose last lines a change took ends at the end of the line before them, as a region ends at a line's end.
        folds = [.. folds.Select(f => f with { Start = TextEditing.MapOffset(f.Start, edits, afterInsertions: true), End = TextEditing.MapOffset(f.End, edits, afterInsertions: false) })
            .Select(f => f.End > f.Start && f.End <= after.Length && VimMotions.LineOf(after, f.End) is { Line: > 0 } line && line.Start == f.End
                ? f with { End = after.GetLine(line.Line - 1).End } : f)];
        foreach (char name in marks.Keys.ToList())
        {
            (int at, int lineStart, int column) = marks[name];
            (at, lineStart) = (TextEditing.MapOffset(at, edits, afterInsertions: false), TextEditing.MapOffset(lineStart, edits, afterInsertions: false));
            marks[name] = VimMarks.Rebased(after, at, lineStart, column) is { } kept ? (at, kept.LineStart, kept.Column) : (at, lineStart, column);
        }
    }

    /// <summary>The marks carried through a plan, those on text it moves (<see cref="EditPlan.Moved"/>) going with it.</summary>
    public void Follow(EditPlan plan, TextSnapshot after)
    {
        Dictionary<char, (int, int, int)> moved = [];
        foreach ((char name, (int at, int lineStart, int column)) in marks)
        {
            if (VimMarks.MovedTo(at, plan.Moved) is { } to)
            {
                moved[name] = (to, VimMarks.MovedTo(lineStart, plan.Moved) ?? to, column);
            }
        }
        Follow(plan.Edits, after);
        foreach ((char name, (int, int, int) held) in moved)
        {
            marks[name] = held;
        }
    }
}

/// <summary>Where Vim keeps a mark: on the line its character goes to, in the column it was set in whatever is put or
/// taken before it on that line, but carried along when that line is joined to the one above.</summary>
internal static class VimMarks
{
    /// <summary>Where a place in text a move takes goes, null where no move takes it.</summary>
    public static int? MovedTo(int offset, IReadOnlyList<TextMove> moves)
    {
        foreach (TextMove move in moves)
        {
            if (offset >= move.From && offset <= move.From + move.Length)
            {
                return move.To + offset - move.From;
            }
        }
        return null;
    }

    /// <summary>Where a mark's line start was carried into the middle of its line, as when that line is joined to the one
    /// above, the line's own start and the column the mark reached there, which text later put or taken before it on the
    /// line leaves as it is; null where its line start is its line's own or on another line.</summary>
    public static (int LineStart, int Column)? Rebased(TextSnapshot text, int at, int lineStart, int column)
    {
        LineSpan line = VimMotions.LineOf(text, Math.Min(at, text.Length));
        lineStart = Math.Min(lineStart, text.Length);
        return lineStart > line.Start && VimMotions.LineOf(text, lineStart).Line == line.Line ? (line.Start, column + lineStart - line.Start) : null;
    }

    /// <summary>A mark's place from its character's offset and its line's start, each carried through the edits since it
    /// was set (a line's start before text put there), and the column it was set in; never past its line's end.</summary>
    public static int Place(TextSnapshot text, int at, int lineStart, int column)
    {
        at = Math.Min(at, text.Length);
        LineSpan line = VimMotions.LineOf(text, at);
        int from = VimMotions.LineOf(text, Math.Min(lineStart, text.Length)).Line == line.Line ? Math.Min(lineStart, text.Length) : line.Start;
        return Math.Min(from + column, line.End);
    }
}

/// <summary>Words Vim mode has for the status bar, and whether they tell of a failure.</summary>
public sealed record VimMessage(Words Text, bool Error);
