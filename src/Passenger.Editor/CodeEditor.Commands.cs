using Avalonia;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

public sealed partial class CodeEditor
{
    /// <summary>Text the last whole-line copy put on the clipboard, shared by every editor of every window, as the
    /// clipboard it marks is the system's: pasting exactly that text pastes it as lines, above the caret's line.</summary>
    private static string? lineCopy;

    /// <summary>The last text copied in an editor that was no whole lines, and the column its first line's code stands at, wherever
    /// on that line the copy began: a block pasted from it moves by that.</summary>
    private static (string Text, int Level)? levelCopy;

    /// <summary>Runs an action from <see cref="EditorActions"/>; <paramref name="extend"/> makes a
    /// movement extend the selection. Returns false for an action that is not the editor's, or one
    /// with nothing to do that a host may want instead (Escape with one plain caret).</summary>
    public bool TryExecute(string action, bool extend = false)
    {
        formattedKey = null;
        TextSnapshot text = document.Snapshot;
        if (RunChoiceKey(action) || RunSnippetKey(action) || RunFolding(action))
        {
            return true;
        }
        if (extend && columnMode && vim is null && ExtendColumn(action, text))
        {
            return true;
        }
        switch (action)
        {
            case EditorActions.Left:
                StepHorizontally(text, forward: false, extend);
                return true;
            case EditorActions.Right:
                StepHorizontally(text, forward: true, extend);
                return true;
            case EditorActions.WordLeft:
                Move(s => TextNavigation.PreviousWord(text, s.Caret), extend);
                return true;
            case EditorActions.WordRight:
                Move(s => TextNavigation.NextWord(text, s.Caret, WordStop), extend);
                return true;
            case EditorActions.LineStart:
                MoveToRowStart(extend);
                return true;
            case EditorActions.LineEnd:
                MoveToRowEnd(extend);
                return true;
            case EditorActions.TextStart:
                Move(_ => 0, extend);
                return true;
            case EditorActions.TextEnd:
                Move(_ => text.Length, extend);
                return true;
            case EditorActions.Up:
                MoveVertically(-1, extend);
                return true;
            case EditorActions.Down:
                MoveVertically(1, extend);
                return true;
            case EditorActions.PageUp:
                ScrollTo(scroll - new Vector(0, PageLines * metrics.LineHeight));
                MoveVertically(-PageLines, extend);
                return true;
            case EditorActions.PageDown:
                ScrollTo(scroll + new Vector(0, PageLines * metrics.LineHeight));
                MoveVertically(PageLines, extend);
                return true;
            case EditorActions.ScrollUp:
                ScrollTo(scroll - new Vector(0, metrics.LineHeight));
                return true;
            case EditorActions.ScrollDown:
                ScrollTo(scroll + new Vector(0, metrics.LineHeight));
                return true;
            case EditorActions.SelectAll:
                SetSelections(SelectionSet.Single(new Selection(0, text.Length)), reveal: false);
                return true;
            case EditorActions.SelectNextOccurrence:
                if (selections.Count >= SelectionSet.MaxCount && selections.Items.All(s => !s.IsEmpty))
                {
                    CaretLimitReached?.Invoke(this, EventArgs.Empty);
                    return true;
                }
                bool fromCarets = selections.Items.Any(s => s.IsEmpty);
                bool wholeWords = ReferenceEquals(selections, wordOccurrences);
                SetSelections(SelectionCommands.SelectNextOccurrence(text, selections, wholeWords), reveal: true);
                wordOccurrences = fromCarets || wholeWords ? selections : null;
                return true;
            case EditorActions.UnselectOccurrence:
                bool ofWords = ReferenceEquals(selections, wordOccurrences);
                SetSelections(SelectionCommands.UnselectLast(selections), reveal: true);
                wordOccurrences = ofWords ? selections : null;
                return true;
            case EditorActions.SelectAllOccurrences:
                SetSelections(SelectionCommands.SelectAllOccurrences(text, selections, ReferenceEquals(selections, wordOccurrences), out bool every), reveal: false);
                if (every)
                {
                    CaretLimitReached?.Invoke(this, EventArgs.Empty);
                }
                return true;
            case EditorActions.CaretPerLine:
                SetSelections(SelectionCommands.CaretPerLine(text, selections, out bool lines), reveal: false);
                if (lines)
                {
                    CaretLimitReached?.Invoke(this, EventArgs.Empty);
                }
                return true;
            case EditorActions.CloneCaretAbove:
                CloneCaret(-1);
                return true;
            case EditorActions.CloneCaretBelow:
                CloneCaret(1);
                return true;
            case EditorActions.Escape:
                if (selections.HasMultiple)
                {
                    SetSelections(selections.OnlyPrimary(), reveal: true);
                    return true;
                }
                if (!selections.Primary.IsEmpty)
                {
                    SetSelections(SelectionSet.Single(selections.Primary.Caret), reveal: true);
                    return true;
                }
                if (UsagesKept)
                {
                    SetUsageHighlights([]);
                    return true;
                }
                return false;
            case EditorActions.MatchBrace:
                MatchBrace();
                return true;
            case EditorActions.Copy:
                CopyToClipboard();
                return true;
            case EditorActions.Undo or EditorActions.Redo:
                bool redo = action == EditorActions.Redo;
                bool own = followingVim || vim is not { Mode: VimMode.Normal };
                if (!own)
                {
                    vim?.Undoing(document.Snapshot, selections, VimView);
                }
                vimView?.Undoing(selections.Primary.Caret);
                SelectionSet? carets = redo ? document.Redo() : document.Undo();
                if (carets is not null)
                {
                    if (ReferenceEquals(text, document.Snapshot))
                    {
                        vimView?.HeardUnchanged(redo ? ChangeReason.Redo : ChangeReason.Undo, own);
                    }
                    if (!own && vimView?.Change is { } change && vim?.UndoneCaret(change, document.Snapshot, VimView) is int at)
                    {
                        // In normal mode the caret goes where Vim's undo and redo leave the cursor.
                        carets = SelectionSet.Single(at);
                    }
                    SetSelectionsQuietly(carets);
                }
                vimView?.Undone(carets?.Primary.Caret);
                if (!own)
                {
                    SayVimUndid(redo, done: carets is not null);
                }
                return true;
        }

        if (IsReadOnly)
        {
            return IsEdit(action);
        }
        string eol = document.LineEnding;
        if (action is EditorActions.NewLine or EditorActions.Indent or EditorActions.Paste or EditorActions.PasteAsPlainText)
        {
            LeaveEndTag();
            text = document.Snapshot;
        }
        switch (action)
        {
            case EditorActions.Backspace:
                if (!StepsBackOverEndTag())
                {
                    EditPlan? backspace = TextEditing.Backspace(document.Snapshot, selections, Indent);
                    if (backspace is not null && vim is { Mode: VimMode.Insert })
                    {
                        // Vim mode follows what it took, so . takes it again where it went past the insert's start.
                        vimView?.Backspaced(backspace.Edits);
                    }
                    Apply(backspace);
                }
                return true;
            case EditorActions.Delete:
                Apply(TextEditing.Delete(text, selections));
                return true;
            case EditorActions.DeleteWordLeft:
                Apply(TextEditing.DeleteWord(text, selections, backward: true, WordStop));
                return true;
            case EditorActions.DeleteWordRight:
                Apply(TextEditing.DeleteWord(text, selections, backward: false, WordStop));
                return true;
            case EditorActions.NewLine:
                NewLine(TextEditing.NewLine(text, selections, eol, Indent, Markup));
                return true;
            case EditorActions.StartNewLine:
                Apply(TextEditing.StartNewLine(text, selections, eol, Indent, above: false, Markup));
                return true;
            case EditorActions.StartNewLineBefore:
                Apply(TextEditing.StartNewLine(text, selections, eol, Indent, above: true));
                return true;
            case EditorActions.Indent:
                if (!StepsOverTypedCloser())
                {
                    Apply(TextEditing.Indent(text, selections, Indent, Folding.Hidden));
                }
                return true;
            case EditorActions.Outdent:
                Apply(TextEditing.Outdent(text, selections, Indent, Folding.Hidden));
                return true;
            case EditorActions.Duplicate:
                Apply(TextEditing.Duplicate(text, selections, eol, Folding.Hidden));
                return true;
            case EditorActions.DeleteLine:
                Apply(TextEditing.DeleteLines(text, selections, Folding.Hidden));
                return true;
            case EditorActions.MoveLineUp:
                Apply(TextEditing.MoveLines(text, selections, eol, up: true, Folding.Hidden));
                return true;
            case EditorActions.MoveLineDown:
                Apply(TextEditing.MoveLines(text, selections, eol, up: false, Folding.Hidden));
                return true;
            case EditorActions.ToggleLineComment:
                Apply(LineComments(text, add: null));
                return true;
            case EditorActions.ToggleBlockComment:
                Apply(BlockComment is { } block ? TextEditing.ToggleBlockComment(text, selections, block.Start, block.End) : null);
                return true;
            case EditorActions.Comment or EditorActions.Uncomment:
                Apply(LineComments(text, add: action == EditorActions.Comment));
                return true;
            case EditorActions.JoinLines:
                Apply(TextEditing.JoinLines(text, selections));
                return true;
            case EditorActions.ToggleCase:
                Apply(TextEditing.ToggleCase(text, selections));
                return true;
            case EditorActions.SplitLine:
                Apply(TextEditing.SplitLine(text, selections, eol, Indent, Markup));
                return true;
            case EditorActions.DeleteToLineStart:
                Apply(TextEditing.DeleteToLineStart(text, selections, Folding.Hidden));
                return true;
            case EditorActions.DeleteToLineEnd:
                Apply(TextEditing.DeleteToLineEnd(text, selections, Folding.Hidden));
                return true;
            case EditorActions.Transpose:
                Apply(TextEditing.Transpose(text, selections));
                return true;
            case EditorActions.ToggleOverwrite:
                Overwrite = !Overwrite;
                return true;
            case EditorActions.ToggleColumnMode:
                ColumnMode = !ColumnMode;
                return true;
            case EditorActions.CutToLineEnd:
                (EditPlan? plan, string removed) = TextEditing.CutToLineEnd(text, selections, Folding.Hidden);
                if (plan is not null)
                {
                    SetClipboard(removed, wholeLines: false);
                    Apply(plan);
                }
                return true;
            case EditorActions.Cut:
                CopyToClipboard();
                Apply(TextEditing.Cut(text, selections, Folding.Hidden));
                return true;
            case EditorActions.Paste:
                BackgroundWork.Track(PasteFromClipboardAsync(plain: false));
                return true;
            case EditorActions.PasteAsPlainText:
                BackgroundWork.Track(PasteFromClipboardAsync(plain: true));
                return true;
            case EditorActions.ExpandWord or EditorActions.ExpandWordBackward:
                ExpandWord(backward: action == EditorActions.ExpandWordBackward);
                return true;
        }
        return false;
    }

    /// <summary>Applies edits made outside the keyboard (a replace, a fix from the language server)
    /// as one undo step, the carets carried through them or set to <paramref name="after"/>.</summary>
    public void ApplyEdits(IReadOnlyList<TextEdit> edits, SelectionSet? after = null)
    {
        if (edits.Count == 0 || IsReadOnly)
        {
            return;
        }
        List<TextEdit> sorted = edits.OrderBy(e => e.Start).ToList();
        document.BreakUndoGroup();
        Apply(new EditPlan(sorted, after ?? TextEditing.MapThrough(selections, sorted), EditKind.Other));
        document.BreakUndoGroup();
    }

    /// <summary>Types text at every caret as if from the keyboard, the editor's typing help included.</summary>
    public void Type(string typed) => Apply(TextEditing.Type(document.Snapshot, selections, typed, ClosesWhole(typed)));

    /// <summary>The highlighter's word whether a closer is its code's own (<see cref="IBraceMatcher.ClosesWhole"/>), for a
    /// closer typed; null for anything else typed, or where no highlighter tells.</summary>
    private Func<int, bool>? ClosesWhole(string typed)
    {
        if (typed is not (")" or "]" or "}") || highlighter is not IBraceMatcher matcher)
        {
            return null;
        }
        TextSnapshot text = document.Snapshot;
        return at => matcher.ClosesWhole(text, at);
    }

    private int PageLines => Math.Max(1, (int)(Viewport.Height / metrics.LineHeight) - 1);

    /// <summary>Applies a plan an edit by the code's structure made (Move Statement's lines), as one undo step, what keeps
    /// offsets in the text it moves going with it.</summary>
    public void ApplyPlan(EditPlan plan)
    {
        document.BreakUndoGroup();
        Apply(plan);
        document.BreakUndoGroup();
    }

    private void Apply(EditPlan? plan)
    {
        if (plan is null || IsReadOnly)
        {
            return;
        }
        UnfoldEditedAfter(plan);
        IReadOnlyList<FoldRegion> foldsBefore = FoldRegions;
        SelectionSet caretsBefore = selections;
        editing = true;
        try
        {
            document.Edit(plan.Edits, selections, plan.Selections, StepOf(plan.Kind));
        }
        finally
        {
            editing = false;
        }
        KeepSplitBlocks(plan);
        KeepTypedClosers(plan);
        FollowMoves(foldsBefore, plan);
        // Where a row wraps or the text turns, a caret the edit leaves stands beside the text it typed.
        nextWrapLeaning = CaretsLeaningBack(caretsBefore, plan.Selections);
        SetSelections(plan.Selections, reveal: true);
    }

    private void Move(Func<Selection, int> to, bool extend)
    {
        document.BreakUndoGroup();
        SetSelections(selections.With(s => s.MoveTo(to(s), extend)), reveal: true);
    }

    /// <summary>Up and Down go by rows of text, a wrapped line's included and the rows above lines passed by, and keep
    /// returning to the x a vertical run of moves started from, even through shorter rows. In Vim's insert and replace mode
    /// Up and Down keep to the text's lines, as Vim's do: a caret on the first row or the last line stays, and where every
    /// caret stays nothing moves, the insert going on.</summary>
    private void MoveVertically(int rows, bool extend)
    {
        TextSnapshot text = document.Snapshot;
        bool inLines = !extend && Math.Abs(rows) == 1 && vim is { Mode: VimMode.Insert or VimMode.Replace };
        HashSet<int> lean = [];
        bool stayed = true;
        SelectionSet moved = selections.With(s =>
        {
            (int row, double caretX) = Place(text, s.Caret, LeansBack(s.Caret));
            double x = double.IsNaN(s.PreferredX) ? caretX : s.PreferredX;
            int target = TextRowsAway(row, rows);
            int offset;
            if (inLines && (target < 0 || target >= RowCount))
            {
                return Stays(s);
            }
            if (target < 0)
            {
                offset = 0;
            }
            else if (target >= RowCount)
            {
                offset = text.Length;
            }
            else
            {
                offset = OffsetAtRow(text, target, x, out bool before, pastFolds: true);
                if (inLines && Vim.PastLastLine(text, text.GetLineFromOffset(offset), VimView.KeepsFinalLineBreak))
                {
                    return Stays(s);
                }
                if (before)
                {
                    lean.Add(offset);
                }
            }
            stayed = false;
            return s.MoveTo(offset, extend) with { PreferredX = x };
        });
        if (inLines && stayed)
        {
            return;
        }
        document.BreakUndoGroup();
        nextWrapLeaning = lean;
        SetSelections(moved, reveal: true);

        Selection Stays(Selection s)
        {
            if (LeansBack(s.Caret))
            {
                lean.Add(s.Caret);
            }
            return s;
        }
    }

    private void CloneCaret(int direction)
    {
        TextSnapshot text = document.Snapshot;
        if (selections.Count >= SelectionSet.MaxCount)
        {
            CaretLimitReached?.Invoke(this, EventArgs.Empty);
            return;
        }
        Selection edge = direction < 0 ? selections.Items[0] : selections.Items[^1];
        (int at, double caretX) = Place(text, edge.Caret, LeansBack(edge.Caret));
        int row = TextRowsAway(at, direction);
        if (row < 0 || row >= RowCount)
        {
            return;
        }
        double x = double.IsNaN(edge.PreferredX) ? caretX : edge.PreferredX;
        int offset = OffsetAtRow(text, row, x, out bool before, pastFolds: true);
        // The carets there stand where they did, the new one before its wrap when it lands at a row's end.
        HashSet<int> lean = [.. wrapLeaning];
        if (before)
        {
            lean.Add(offset);
        }
        nextWrapLeaning = lean;
        SetSelections(selections.Add(Selection.At(offset) with { PreferredX = x }), reveal: true);
    }

    /// <summary>The touched lines commented or uncommented with the language's line comment, or wrapped in its block
    /// comment where it has none; the separate Comment and Uncomment actions (<paramref name="add"/> given) only ever
    /// add or only ever remove, unlike the toggle.</summary>
    private EditPlan? LineComments(TextSnapshot text, bool? add) =>
        LineCommentPrefix is { } prefix ? TextEditing.ToggleLineComment(text, selections, prefix, add: add, folded: Folding.Hidden)
        : BlockComment is { } block ? TextEditing.ToggleLineComment(text, selections, block.Start, block.End, add, Folding.Hidden)
        : null;

    private void CopyToClipboard()
    {
        (string copied, bool wholeLines) = TextEditing.Copy(document.Snapshot, selections, document.LineEnding, Folding.Hidden);
        SetClipboard(copied, wholeLines);
        if (!wholeLines && !selections.HasMultiple)
        {
            LineSpan first = document.Snapshot.GetLine(document.Snapshot.GetLineFromOffset(selections.Primary.Start));
            levelCopy = (copied, Indent.Columns(document.Snapshot.GetText(first.Start, TextNavigation.IndentEnd(document.Snapshot, first) - first.Start)));
        }
    }

    private void SetClipboard(string copied, bool wholeLines)
    {
        levelCopy = null;
        lineCopy = wholeLines ? copied : null;
        Copied?.Invoke(this, new CopiedText(copied, wholeLines));
        UnawaitedWork.Observe(ClipboardText.CopyAsync(this, copied));
    }

    /// <summary>The clipboard's text pasted at the carets, whole lines above the caret's line where this IDE copied it as
    /// them; reindented as the language reindents a paste unless <paramref name="plain"/>.</summary>
    private async Task PasteFromClipboardAsync(bool plain)
    {
        if (await ClipboardText.ReadAsync(this) is not { Length: > 0 } pasted)
        {
            return;
        }
        string normalized = pasted.Replace("\r\n", "\n");
        bool wholeLines = lineCopy is not null && normalized == lineCopy.Replace("\r\n", "\n");
        Paste(pasted, wholeLines, plain);
    }

    /// <summary>Text pasted at the carets as Paste pastes the clipboard's, whole lines above the caret's line where it was
    /// copied as them, and put on the clipboard; Paste from History's choice. A read-only editor refuses it.</summary>
    public void PasteText(string pasted, bool wholeLines)
    {
        if (IsReadOnly)
        {
            return;
        }
        SetClipboard(pasted, wholeLines);
        LeaveEndTag();
        Paste(pasted, wholeLines, plain: false);
    }

    /// <summary>Text pasted at the carets, then its lines moved to the level it lands on (<see cref="PastedBlock"/>), each a
    /// step of Undo, but in Vim's insert session, whose one step they are part of. A block with no indentation of its own is told to the
    /// host, which lays it out as part of that second step (<see cref="PastedFlat"/>).</summary>
    private void Paste(string pasted, bool wholeLines, bool plain)
    {
        TextSnapshot before = document.Snapshot;
        EditPlan plan = TextEditing.Paste(before, selections, pasted, wholeLines, document.LineEnding, Folding.Hidden);
        long begun = document.UndoPlace;
        Apply(plan);
        TextSnapshot after = document.Snapshot;
        if (plain || !ReindentsPaste || IsReadOnly || ReferenceEquals(before, after) || !plan.Edits.Any(e => e.Text.Contains('\n', StringComparison.Ordinal) || e.Text is [' ' or '\t', ..]))
        {
            return;
        }
        IReadOnlyList<TextEdit> puts = plan.Edits;
        PastedStrings? strings = Strings();
        if (PastedBlock.Conversions(before, puts, after, Indent, strings) is { Count: > 0 } converted)
        {
            // The document's own indentation is part of the paste's step.
            FormatLeftBlock(after, converted);
            document.JoinUndoSince(begun);
            after = document.Snapshot;
            puts = PastedBlock.Rewritten(puts, converted, after);
            strings = Strings();
        }
        if (!MovesPaste || !puts.Any(e => e.Text.Contains('\n', StringComparison.Ordinal)))
        {
            return;
        }
        LevelReading reading = guideReading switch
        {
            BlockReading.Brackets => LevelReading.Brackets,
            BlockReading.Elements => LevelReading.Elements,
            _ => LevelReading.Indentation,
        };
        int? copied = levelCopy is { } copy && copy.Text.Replace("\r\n", "\n") == pasted.Replace("\r\n", "\n") ? copy.Level : null;
        List<TextEdit> moves = PastedBlock.Moves(before, puts, after, wholeLines, Indent, reading, Markup, strings, copied);
        document.BreakUndoGroup();
        long place = document.UndoPlace;
        FormatLeftBlock(after, moves);
        if (puts is [{ } one] && PastedBlock.IsFlat(one.Text) && PastedFlat is { } flat)
        {
            int start = moves.Count > 0 && moves[0].Start <= one.Start ? moves[0].Start : one.Start;
            formattedKey = place;
            flat(this, TextRange.FromBounds(start, one.Start + one.Text.Length + moves.Sum(m => m.Text.Length - m.Length)));
        }

        PastedStrings? Strings() => StringsOfPaste?.Invoke(puts[0].Start, MapEnd(puts));
    }

    /// <summary>Where the last of a paste's edits ends in the text they make.</summary>
    private static int MapEnd(IReadOnlyList<TextEdit> edits) => edits[^1].Start + edits[^1].Text.Length + edits.SkipLast(1).Sum(e => e.Text.Length - e.Length);

    /// <summary>Cyclic Expand Word's last step: where the word it finishes begins, as typed, the round of words it steps
    /// through (<see cref="WordExpansion"/>), the one it shows (0 for the word as typed), and the text's version and caret
    /// it left, so a press at once after steps on from there.</summary>
    private sealed record Expansion(int Start, string Begun, IReadOnlyList<string> Words, int Index, int Version, int Caret);

    private Expansion? expansion;

    /// <summary>The other texts whose words Cyclic Expand Word offers after this one's above the caret: the other open files'.</summary>
    public Func<IEnumerable<string>>? WordsElsewhere { get; set; }

    /// <summary>The word begun at the caret finished as the next word of its round, or the one before; each press one more
    /// step of the same undo, the word as typed coming round again after the last.</summary>
    private void ExpandWord(bool backward)
    {
        if (selections.HasMultiple || !selections.Primary.IsEmpty)
        {
            return;
        }
        int caret = selections.Primary.Caret;
        Expansion? going = expansion is { } last && last.Version == document.Version && last.Caret == caret ? last : null;
        if (going is null)
        {
            if (WordExpansion.At(document.Snapshot.ToString(), caret, WordsElsewhere?.Invoke() ?? []) is not { Words.Count: > 0 } found)
            {
                return;
            }
            going = new Expansion(found.Start, found.Begun, found.Words, 0, 0, 0);
        }
        int round = going.Words.Count + 1;
        int index = (((going.Index + (backward ? -1 : 1)) % round) + round) % round;
        string word = index == 0 ? going.Begun : going.Words[index - 1];
        Apply(new EditPlan([new TextEdit(going.Start, caret - going.Start, word)], SelectionSet.Single(going.Start + word.Length), EditKind.Joined));
        expansion = going with { Index = index, Version = document.Version, Caret = going.Start + word.Length };
    }

    private static bool IsEdit(string action) => action.StartsWith("editor.", StringComparison.Ordinal);
}

/// <summary>Text an editor put on the clipboard, and whether it was whole lines, which a paste puts above the caret's line.</summary>
public readonly record struct CopiedText(string Text, bool WholeLines);
