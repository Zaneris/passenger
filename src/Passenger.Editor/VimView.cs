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

    /// <summary>CTRL-D and CTRL-U: how many rows the view shows whole, half of which they scroll unless a count says.</summary>
    int RowsShown(TextSnapshot text);

    /// <summary>'scrolloff': how many rows are in sight whole, those the view pins at its top left out.</summary>
    int RowsInSight(TextSnapshot text);

    /// <summary>zt, zz and zb: the view scrolled so an offset's line stands at its top (right under what is then pinned
    /// there), in the middle of what is in sight or at its foot, 'scrolloff's rows kept beyond it.</summary>
    void Place(TextSnapshot text, int offset, VimScreenLine at);

    /// <summary>zh, zl, zs and ze: the first column shown whole; set, as far as the view scrolls sideways.</summary>
    int LeftColumn { get; set; }

    /// <summary>How many columns the view shows whole; 0 where its lines wrap, so it scrolls nowhere sideways.</summary>
    int ColumnsShown { get; }

    /// <summary>CTRL-F and CTRL-B: how many rows a page <paramref name="down"/> or up turns, two rows of the page left in
    /// sight in the next.</summary>
    int PageRows(TextSnapshot text, bool down);

    /// <summary>CTRL-D and CTRL-U: the view scrolled <paramref name="rows"/> rows down (up where negative), as far as the
    /// text goes.</summary>
    void Scroll(int rows);

    /// <summary>Where the mark <paramref name="name"/> stands in the text now, carried through the edits since it was
    /// set; null where it was never set.</summary>
    int? Mark(char name, TextSnapshot text);

    /// <summary>Sets the mark <paramref name="name"/> at an offset of the text shown, <paramref name="text"/>.</summary>
    void SetMark(char name, int offset, TextSnapshot text);

    /// <summary>Takes the mark <paramref name="name"/> away, as a delete of its line does; nothing where it is not set.</summary>
    void EraseMark(char name);

    /// <summary>Whether the mark <paramref name="name"/> stands on a line past the text's end, where a delete or an undo
    /// took its line and Vim keeps it by its number: a jump to it fails as to no line.</summary>
    bool MarkPastEnd(char name);

    /// <summary>Sets the mark <paramref name="name"/> on line <paramref name="line"/> of <paramref name="text"/> at
    /// <paramref name="column"/>, kept however short the line is; past the text's end, carried by as many lines as come or
    /// go above it (<see cref="MarkPastEnd"/>).</summary>
    void SetMarkAt(char name, int line, int column, TextSnapshot text);

    /// <summary>The step of the host's undo the text's last change went into, which its next undo takes back: the same
    /// object while it is that step; null with none.</summary>
    object? UndoStep { get; }

    /// <summary>The host's changes of the text apart from Vim mode's own (undos, redos, the lines = asked laid out) made in
    /// turn while Vim mode stood in normal mode, the last where nothing changed the text since: given once, then none till
    /// the next.</summary>
    IReadOnlyList<VimHostChange> TakeChanges();

    /// <summary>The edits the host's own Backspace made in insert mode since Vim mode last asked, in the text before them (a
    /// whole indent's blanks, a pair's both ends): given once, then none till the next.</summary>
    IReadOnlyList<TextEdit> TakeBackspaced();

    /// <summary>The lines closed folds hide in <paramref name="text"/>, in order and never touching, each shown on the
    /// line before it: what Vim mode takes as one line with that line (<see cref="TextEditing.ShownLine"/>).</summary>
    IReadOnlyList<(int First, int Last)> Folded(TextSnapshot text);

    /// <summary>Opens the closed fold <paramref name="line"/> of <paramref name="text"/> shows or hides, and any holding
    /// it; nothing where none does.</summary>
    void OpenFold(TextSnapshot text, int line);

    /// <summary>The fold regions of <paramref name="text"/>, open or closed, in the order they start: each from the line it
    /// shows on to its last, whether it is closed, and its depth among the regions holding it, the outermost's 1.</summary>
    IReadOnlyList<(int First, int Last, bool Closed, int Depth)> Folds(TextSnapshot text);

    /// <summary>Runs one of the editor's folding actions (<see cref="FoldActions"/>) as at line <paramref name="line"/> of
    /// <paramref name="text"/>.</summary>
    void RunFolding(TextSnapshot text, int line, string action);

    /// <summary>Folds every region of <paramref name="text"/> deeper than <paramref name="level"/> and unfolds the rest, as
    /// the editor's Expand All to Level does (<see cref="FoldActions.ToLevel"/>), whatever the level.</summary>
    void FoldToLevel(TextSnapshot text, int level);
}

/// <summary>A view of the text with no screen: every line one row, and every line shown but those its closed folds hide
/// (<see cref="Fold"/>), for Vim mode's tests and any host without an editor.</summary>
public sealed class VimTextView(IndentOptions indent, string lineEnding = "\n", MarkupKind markup = MarkupKind.None) : IVimView
{
    /// <summary>The text edited, carried through the edits made to it (<see cref="Follow"/>), and the marks on it: made
    /// afresh for a text other than the one the marks were set on.</summary>
    private (TextDocument Text, VimMarks Marks)? marked;

    /// <summary>The fold regions, closed or opened: from the end of the line each shows on to the end of its last line,
    /// carried through edits as an editor's regions are (<see cref="FoldList.Through"/>).</summary>
    private List<FoldRegion> folds = [];

    /// <summary>The host's changes apart from Vim mode's keys, till Vim mode takes them (<see cref="TakeChanges"/>).</summary>
    private readonly List<VimHostChange> hostChanges = [];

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

    /// <summary>Every line, as no screen cuts the text short.</summary>
    public int RowsShown(TextSnapshot text) => VimMotions.LastLine(text, KeepsFinalLineBreak) + 1;

    public int RowsInSight(TextSnapshot text) => RowsShown(text);

    public void Place(TextSnapshot text, int offset, VimScreenLine at)
    {
    }

    public int LeftColumn { get; set; }

    public int ColumnsShown => 0;

    public int PageRows(TextSnapshot text, bool down) => Math.Max(1, RowsShown(text) - 2);

    public void Scroll(int rows)
    {
    }

    public int? Mark(char name, TextSnapshot text) => marked?.Marks.Place(name, text);

    public void SetMark(char name, int offset, TextSnapshot text)
    {
        if (marked is not { } held || held.Text.Snapshot.Length != text.Length || held.Text.Snapshot.ToString() != text.ToString())
        {
            Hold(text);
            held = marked!.Value;
        }
        held.Marks.Set(name, offset);
    }

    public void EraseMark(char name) => marked?.Marks.Erase(name);

    public bool MarkPastEnd(char name) => marked?.Marks.IsPastEnd(name) == true;

    public void SetMarkAt(char name, int line, int column, TextSnapshot text)
    {
        if (marked is not { } held || held.Text.Snapshot.Length != text.Length || held.Text.Snapshot.ToString() != text.ToString())
        {
            Hold(text);
            held = marked!.Value;
        }
        held.Marks.SetAt(name, line, column, text, KeepsFinalLineBreak);
    }

    public object? UndoStep => marked?.Text.NextUndo;

    public IReadOnlyList<VimHostChange> TakeChanges()
    {
        VimHostChange[] taken = [.. hostChanges];
        hostChanges.Clear();
        return taken;
    }

    /// <summary>The edits a host's Backspace made in insert mode, for Vim mode to take (<see cref="TakeBackspaced"/>).</summary>
    private readonly List<TextEdit> backspaced = [];

    /// <summary>The host's own Backspace made <paramref name="edits"/> in insert mode, which Vim mode takes at its next key.</summary>
    public void Backspaced(IReadOnlyList<TextEdit> edits) => backspaced.AddRange(edits);

    public IReadOnlyList<TextEdit> TakeBackspaced()
    {
        TextEdit[] taken = [.. backspaced];
        backspaced.Clear();
        return taken;
    }

    /// <summary>Holds <paramref name="text"/> from here on, with an editor's history of undo: each change carried
    /// (<see cref="Follow(IReadOnlyList{TextEdit}, TextSnapshot, EditKind)"/>) a step of it, or joined to the step before as
    /// an editor joins them, which the host's <see cref="Undo"/> and <see cref="Redo"/> take back and make again.</summary>
    public void Hold(TextSnapshot text)
    {
        TextDocument document = new(text.ToString());
        marked = (document, new VimMarks(document));
        hostChanges.Clear();
    }

    /// <summary>Stops the next change joining the step of undo before it, as an editor's does where Vim's mode changes or a
    /// command of several edits begins or ends.</summary>
    public void BreakUndo() => marked?.Text.BreakUndoGroup();

    /// <summary>Where the history held stands now, for <see cref="JoinUndoSince"/>.</summary>
    public long UndoPlace => marked?.Text.UndoPlace ?? 0;

    /// <summary>The steps of undo made since <paramref name="place"/> joined into one, as an editor joins a command's several
    /// edits.</summary>
    public void JoinUndoSince(long place) => marked?.Text.JoinUndoSince(place);

    /// <summary>A step of undo of nothing in the history held, as an editor takes one for a change that changed nothing
    /// (<see cref="VimResult.TakesStep"/>), between the carets before and after it.</summary>
    public void Unchanged(EditKind kind, SelectionSet before, SelectionSet after)
    {
        if (marked is { } held)
        {
            hostChanges.Clear();
            held.Text.Unchanged(before, after, kind);
        }
    }

    /// <summary>The host's undo from a caret: the last step of the history taken back, the folds and marks carried through it
    /// as an editor carries them, and the change given to Vim mode at its next key with the marks and caret as it began
    /// (<see cref="TakeChanges"/>); the text it leaves and the carets it puts back, as an editor's (where <paramref name="vim"/>
    /// stands in normal mode, where it leaves its cursor), null where there is nothing to undo or no history is held.</summary>
    public (TextSnapshot Text, SelectionSet Carets)? Undo(int caret, Vim? vim = null) => Took(redo: false, caret, vim);

    /// <summary>The host's redo, as <see cref="Undo"/> is.</summary>
    public (TextSnapshot Text, SelectionSet Carets)? Redo(int caret, Vim? vim = null) => Took(redo: true, caret, vim);

    /// <summary>A change the host makes apart from Vim mode's keys (the lines = asked laid out), a step of the history, given
    /// to Vim mode at its next key as an editor's is; the text it makes.</summary>
    public TextSnapshot Change(TextSnapshot text, IReadOnlyList<TextEdit> edits)
    {
        TextSnapshot after = text.Apply(edits);
        if (marked is not { } held)
        {
            FollowFolds(edits, after);
            return after;
        }
        DocumentChangedEventArgs? change = Heard(held.Text, () => held.Text.Edit(edits, SelectionSet.Single(0), SelectionSet.Single(0)));
        if (change is not null)
        {
            Heard(held, change, null);
        }
        return held.Text.Snapshot;
    }

    private (TextSnapshot Text, SelectionSet Carets)? Took(bool redo, int caret, Vim? vim)
    {
        if (marked is not { } held)
        {
            return null;
        }
        vim?.Undoing(held.Text.Snapshot, SelectionSet.Single(caret), this);
        (IReadOnlyList<(char Name, int Offset)> Marks, int Caret) began = (held.Marks.All(held.Text.Snapshot), caret);
        SelectionSet? done = null;
        DocumentChangedEventArgs? change = Heard(held.Text, () => done = redo ? held.Text.Redo() : held.Text.Undo());
        if (done is null)
        {
            return null;
        }
        if (change is not null)
        {
            Heard(held, change, began);
        }
        else
        {
            // A step of nothing taken back or made again raises no change: Vim mode is given one of no edits.
            TextSnapshot now = held.Text.Snapshot;
            Add(new VimHostChange(now, [], now, redo ? ChangeReason.Redo : ChangeReason.Undo, redo ? held.Text.NextUndo : held.Text.NextRedo)
            {
                Marks = began.Marks,
                CaretBefore = began.Caret,
            });
        }
        if (vim?.UndoneCaret(hostChanges[^1], held.Text.Snapshot, this) is int at)
        {
            done = SelectionSet.Single(at);
        }
        hostChanges[^1] = hostChanges[^1] with { CaretAfter = done.Primary.Caret };
        return (held.Text.Snapshot, done);
    }

    /// <summary>A change of the held text apart from Vim mode's keys, which the folds and marks are carried through and
    /// Vim mode is given at its next key, with the marks and caret as an undo or redo began (<paramref name="began"/>).</summary>
    private void Heard((TextDocument Text, VimMarks Marks) held, DocumentChangedEventArgs change, (IReadOnlyList<(char Name, int Offset)> Marks, int Caret)? began)
    {
        FollowFolds(change.Edits, change.After);
        held.Marks.Rebase(change.After, KeepsFinalLineBreak);
        Add(new VimHostChange(change.Before, change.Edits, change.After, change.Reason, change.Reason == ChangeReason.Undo ? held.Text.NextRedo : held.Text.NextUndo)
        {
            Marks = began?.Marks,
            CaretBefore = began?.Caret ?? 0,
        });
    }

    private void Add(VimHostChange change)
    {
        if (hostChanges.Count >= VimHostChange.MostKept)
        {
            hostChanges.RemoveAt(0);
        }
        hostChanges.Add(change);
    }

    /// <summary>The change <paramref name="act"/> made of <paramref name="document"/>, null where it made none.</summary>
    private static DocumentChangedEventArgs? Heard(TextDocument document, Action act)
    {
        DocumentChangedEventArgs? heard = null;
        void Hear(object? sender, DocumentChangedEventArgs e) => heard = e;
        document.Changed += Hear;
        try
        {
            act();
        }
        finally
        {
            document.Changed -= Hear;
        }
        return heard;
    }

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

    public IReadOnlyList<(int First, int Last, bool Closed, int Depth)> Folds(TextSnapshot text) => FoldActions.Lines(text, folds);

    public void RunFolding(TextSnapshot text, int line, string action)
    {
        if (FoldActions.Folded(text, folds, line, action) is { } folded)
        {
            folds = [.. folds.Select((f, i) => f with { Folded = folded[i] })];
        }
    }

    public void FoldToLevel(TextSnapshot text, int level)
    {
        bool[] folded = FoldActions.ToLevel(folds, level);
        folds = [.. folds.Select((f, i) => f with { Folded = folded[i] })];
    }

    /// <summary>The folds and marks carried through edits made to the text (sorted, in the old text's coordinates): the
    /// marks by the anchors an editor carries them by, then each on a line joined to the one above carried along
    /// (<see cref="VimMarks.Rebase"/>); <paramref name="after"/> is the text the edits made, from the carets
    /// <paramref name="before"/> to <paramref name="carets"/>, which the host's undo puts back as an editor's does.</summary>
    public void Follow(IReadOnlyList<TextEdit> edits, TextSnapshot after, EditKind kind = EditKind.Other, SelectionSet? before = null, SelectionSet? carets = null)
    {
        FollowFolds(edits, after);
        if (marked is { } held && edits.Count > 0)
        {
            hostChanges.Clear();
            held.Text.Edit(edits, before ?? SelectionSet.Single(0), carets ?? SelectionSet.Single(0), kind);
            held.Marks.Rebase(held.Text.Snapshot, KeepsFinalLineBreak);
        }
    }

    /// <summary>The folds carried through edits made to the text.</summary>
    private void FollowFolds(IReadOnlyList<TextEdit> edits, TextSnapshot after) =>
        // A fold whose last lines a change took ends at the end of the line before them, as a region ends at a line's end.
        folds = [.. folds.Select(f => f with { Start = TextEditing.MapOffset(f.Start, edits, afterInsertions: true), End = TextEditing.MapOffset(f.End, edits, afterInsertions: false) })
            .Select(f => f.End > f.Start && f.End <= after.Length && VimMotions.LineOf(after, f.End) is { Line: > 0 } line && line.Start == f.End
                ? f with { End = after.GetLine(line.Line - 1).End } : f)];

    /// <summary>The folds and marks carried through a plan, the marks on lines it moves (<see cref="EditPlan.Moved"/>)
    /// going with them.</summary>
    public void Follow(EditPlan plan, TextSnapshot after, EditKind? kind = null, SelectionSet? before = null)
    {
        IReadOnlyList<(char Name, int LineStart, int Column)> moved = plan.Moved.Count > 0 ? marked?.Marks.MovedBy(plan.Moved) ?? [] : [];
        Follow(plan.Edits, after, kind ?? plan.Kind, before, plan.Selections);
        marked?.Marks.SetMoved(moved);
    }
}

/// <summary>Vim's marks on a document's text, kept as Vim keeps them: each on its line, held by an anchor at the line's
/// start that keeps to it (<see cref="AnchorGravity.Line"/>), so lines put above it push it down and lines taken above it
/// bring it up; in the column it was set in, whatever is put or taken before it on that line; and carried along, its
/// column with it, where its line is joined to the one above (<see cref="Rebase"/>).</summary>
internal sealed class VimMarks(TextDocument document)
{
    private readonly Dictionary<char, (Anchor Line, int Column)> marks = [];

    /// <summary>The marks on lines past the text's end (<see cref="SetAt"/>), each at its line and column.</summary>
    private readonly Dictionary<char, (int Line, int Column)> pastEnd = [];

    /// <summary>The text's last line and whether it held anything, as the marks past its end last saw it.</summary>
    private (int Line, bool Held) seen;

    /// <summary>Where the mark <paramref name="name"/> stands in <paramref name="text"/>, the document's text: its line's
    /// start and its column, never past the line's end; null where it is not set.</summary>
    public int? Place(char name, TextSnapshot text)
    {
        if (!marks.TryGetValue(name, out (Anchor Line, int Column) mark) || !mark.Line.IsLive)
        {
            return null;
        }
        LineSpan line = VimMotions.LineOf(text, Math.Min(mark.Line.Offset, text.Length));
        return (int)Math.Min(line.Start + (long)mark.Column, line.End);
    }

    /// <summary>Sets the mark <paramref name="name"/> at an offset of the document's text.</summary>
    public void Set(char name, int offset)
    {
        TextSnapshot text = document.Snapshot;
        int lineStart = VimMotions.LineOf(text, Math.Clamp(offset, 0, text.Length)).Start;
        Put(name, lineStart, Math.Max(0, offset - lineStart));
    }

    /// <summary>Every mark set, each where it stands in <paramref name="text"/>, the document's text.</summary>
    public IReadOnlyList<(char Name, int Offset)> All(TextSnapshot text) =>
        [.. marks.Keys.Select(name => (name, Place(name, text))).Where(mark => mark.Item2 is not null).Select(mark => (mark.name, mark.Item2!.Value))];

    /// <summary>Takes the mark <paramref name="name"/> away; nothing where it is not set.</summary>
    public void Erase(char name)
    {
        pastEnd.Remove(name);
        if (marks.Remove(name, out (Anchor Line, int Column) mark))
        {
            mark.Line.Remove();
        }
    }

    /// <summary>Whether the mark <paramref name="name"/> stands on a line past the text's end.</summary>
    public bool IsPastEnd(char name) => pastEnd.ContainsKey(name);

    /// <summary>Sets the mark <paramref name="name"/> on line <paramref name="line"/> of <paramref name="text"/>, the
    /// document's text, at <paramref name="column"/>; past its end, carried by as many lines as a change takes or puts
    /// above it (<see cref="Rebase"/>).</summary>
    public void SetAt(char name, int line, int column, TextSnapshot text, bool breakEnds)
    {
        int last = VimMotions.LastLine(text, breakEnds);
        if (line <= last)
        {
            Put(name, text.GetLineStart(line), column);
            return;
        }
        Erase(name);
        pastEnd[name] = (line, column);
        seen = (last, text.Length > 0);
    }

    /// <summary>The marks on lines a plan's moves take (<see cref="EditPlan.Moved"/>), at the line starts in the text after
    /// it they go to, for <see cref="SetMoved"/> once the plan is applied.</summary>
    public IReadOnlyList<(char Name, int LineStart, int Column)> MovedBy(IReadOnlyList<TextMove> moves) =>
        [.. marks.Where(mark => mark.Value.Line.IsLive && MovedTo(mark.Value.Line.Offset, moves) is not null)
            .Select(mark => (mark.Key, MovedTo(mark.Value.Line.Offset, moves)!.Value, mark.Value.Column))];

    /// <summary>The marks a plan's moves took put on the lines they went to (<see cref="MovedBy"/>).</summary>
    public void SetMoved(IReadOnlyList<(char Name, int LineStart, int Column)> moved)
    {
        foreach ((char name, int lineStart, int column) in moved)
        {
            Put(name, lineStart, column);
        }
    }

    /// <summary>Each mark a change left inside a line, its own having been joined to the one before it, carried to that
    /// line's start, its column growing by where it landed, so text later put or taken before it leaves it as Vim's; one a
    /// final line break went before (an emptied text's one line given its break) back on the last line, where
    /// <paramref name="breakEnds"/> says that break ends the text.</summary>
    public void Rebase(TextSnapshot text, bool breakEnds)
    {
        if (pastEnd.Count > 0)
        {
            Carry(text, breakEnds);
        }
        List<(char Name, int LineStart, int Column)>? rebased = null;
        foreach ((char name, (Anchor line, int column)) in marks)
        {
            int at = Math.Min(line.Offset, text.Length);
            int start = VimMotions.LineOf(text, at).Start;
            if (line.IsLive && breakEnds && at == text.Length && at > 0 && text[at - 1] is '\n' or '\r')
            {
                (rebased ??= []).Add((name, VimMotions.LineOf(text, at - 1).Start, column));
            }
            else if (line.IsLive && (at > start || (line.Gravity == AnchorGravity.Before && text.Length > 0)))
            {
                (rebased ??= []).Add((name, start, column + at - start));
            }
        }
        foreach ((char name, int lineStart, int column) in rebased ?? [])
        {
            Put(name, lineStart, column);
        }
    }

    /// <summary>The marks past the text's end carried by the lines a change put or took (all of them where it emptied the
    /// text, whose one empty line is none), each that the text now reaches held on its line.</summary>
    private void Carry(TextSnapshot text, bool breakEnds)
    {
        int last = VimMotions.LastLine(text, breakEnds);
        int by = text.Length == 0 && seen.Held && breakEnds ? -(seen.Line + 1) : last - seen.Line;
        seen = (last, text.Length > 0);
        foreach ((char name, (int line, int column)) in pastEnd.ToList())
        {
            if (line + by <= last)
            {
                Put(name, text.GetLineStart(Math.Max(0, line + by)), column);
            }
            else
            {
                pastEnd[name] = (line + by, column);
            }
        }
    }

    /// <summary>A mark held at its line's start; on an emptied text before whatever is put in there, the break its one line
    /// is given first among it, till the text holds anything (<see cref="Rebase"/>).</summary>
    private void Put(char name, int lineStart, int column)
    {
        Erase(name);
        marks[name] = (document.AnchorAt(lineStart, document.Snapshot.Length == 0 ? AnchorGravity.Before : AnchorGravity.Line), column);
    }

    /// <summary>Where a place in text a move takes goes, null where no move takes it.</summary>
    private static int? MovedTo(int offset, IReadOnlyList<TextMove> moves)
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
}

/// <summary>A change the host made to the text Vim mode edits apart from Vim mode's own: its edits, in the text before it,
/// the text it made, whether an undo, a redo or another edit made it, and the step of the host's undo it went into, took
/// back or made again; for an undo or redo the host ran, the marks and caret as it began and the caret it left.</summary>
public sealed record VimHostChange(TextSnapshot Before, IReadOnlyList<TextEdit> Edits, TextSnapshot After, ChangeReason Reason, object? Step)
{
    /// <summary>How many changes a host keeps for Vim mode's next key, as many as a count repeats an undo.</summary>
    public const int MostKept = 1000;

    /// <summary>Every mark at its offset in <see cref="Before"/> as the host's undo or redo began; null where the host noted none.</summary>
    public IReadOnlyList<(char Name, int Offset)>? Marks { get; init; }

    /// <summary>The caret's offset in <see cref="Before"/> as the host's undo or redo began.</summary>
    public int CaretBefore { get; init; }

    /// <summary>The caret's offset in <see cref="After"/> where the host's undo or redo put it; null where it said none.</summary>
    public int? CaretAfter { get; init; }
}

/// <summary>Words Vim mode has for the status bar, and whether they tell of a failure.</summary>
public sealed record VimMessage(Words Text, bool Error);
