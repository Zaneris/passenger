using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Inlay hints (parameter and type names, colours' swatches): a chip inside a line, part of no document. The line is
/// drawn in pieces, each moved right by the hints before it, so every column's x, every x's column and every range's
/// stretches go through <see cref="XWith"/>, <see cref="ColumnWith"/> and <see cref="Across"/>. The hints at an offset
/// are a place of their own for the caret (<see cref="leaning"/>). An input method's composition is one more gap, where
/// the primary caret stands, so the text after it moves aside as typed text would.</summary>
public sealed partial class CodeEditor
{
    private TextRunProperties? hintRun;
    private bool showParameterHints = true;
    private bool showTypeHints = true;

    /// <summary>The offsets of carets standing on the other side of the hints there than a caret stands by default,
    /// stepped across by Left or Right; any other move or edit of the carets clears them.</summary>
    private HashSet<int> leaning = [];

    /// <summary>What the next <see cref="SetSelections"/> leaves in <see cref="leaning"/>: set by a step across hints.</summary>
    private HashSet<int>? nextLeaning;

    /// <summary>The stretches <see cref="Across"/> found last, made again for each range.</summary>
    private readonly List<(double From, double To)> acrossBoxes = [];

    /// <summary>Whether parameter name hints are drawn; off, the lines stand as typed.</summary>
    public bool ShowParameterHints
    {
        get => showParameterHints;
        set
        {
            if (showParameterHints != value)
            {
                showParameterHints = value;
                // A hint takes room on its row.
                Rewrap();
            }
            Redraw();
        }
    }

    /// <summary>Whether type name hints are drawn.</summary>
    public bool ShowTypeHints
    {
        get => showTypeHints;
        set
        {
            if (showTypeHints != value)
            {
                showTypeHints = value;
                Rewrap();
            }
            Redraw();
        }
    }

    /// <summary>The hints the wraps were last made with: those the decorations held at the last change or set, so a set
    /// wraps again only the lines whose hints are drawn otherwise.</summary>
    private HintList wrappedHints = HintList.Empty;

    /// <summary>The hints, in offset order, a type's before a parameter's name at the same offset (it ends the text before):
    /// the decorations', carried through each edit ahead of everyone who hears of it (<see cref="OnChangedFirst"/>).</summary>
    public IReadOnlyList<InlayHint> InlayHints => decorations.InlayHints;

    /// <summary>The host's hints for the text as it stands, taken as they are when in order (a <see cref="HintList"/> always
    /// is); with soft wrap on, only the lines whose hints are drawn otherwise are wrapped again.</summary>
    public void SetInlayHints(IReadOnlyList<InlayHint> hints) => decorations.SetInlayHints(hints);

    /// <summary>A hint where it stands on its line: the column it goes at, the room it takes, its label, whether it ends
    /// the text before it (a type) rather than starting the text after it, and whether it is the input method's
    /// composition rather than a hint.</summary>
    private readonly record struct Gap(int Column, double Width, TextLine Label, bool PadLeft, bool Trailing, InlayHint Hint = default, bool Composing = false);

    private bool Shows(InlayHint hint) => hint.Kind switch
    {
        InlayHintKind.Type => showTypeHints,
        InlayHintKind.Parameter => showParameterHints,
        _ => true,
    };

    /// <summary>Whether a hint ends the text before it (a type, a value) rather than beginning the text after it.</summary>
    private static bool Trails(InlayHint hint) => HintList.Trails(hint);

    /// <summary>The hints on a row, in column order, and the composition where the primary caret stands among them.</summary>
    private Gap[] GapsOn(RowSpan span)
    {
        Gap[] hints = HintsOn(span);
        int caret = selections.Primary.Caret;
        if (Preedit.Length == 0 || !IsOn(span, caret, LeansBack(caret)))
        {
            return hints;
        }
        TextLine composed = PreeditLabel();
        Gap composing = new(caret - span.Start, composed.WidthIncludingTrailingWhitespace, composed, false, false, Composing: true);
        bool after = StandsAfterHints(caret);
        int at = 0;
        while (at < hints.Length && (hints[at].Column < composing.Column || (after && hints[at].Column == composing.Column)))
        {
            at++;
        }
        return [.. hints[..at], composing, .. hints[at..]];
    }

    /// <summary>Whether a caret at an offset is on a row: where a row wraps, on the row after unless it leans back.</summary>
    private static bool IsOn(RowSpan span, int offset, bool beforeWrap) =>
        (offset > span.Start || (offset == span.Start && !(span.Row > 0 && beforeWrap)))
        && (offset < span.End || (offset == span.End && (span.IsLast || beforeWrap)));

    /// <summary>The composition as it is drawn.</summary>
    private TextLine PreeditLabel() => labels.Get((Preedit, -9), () => Format(Preedit, [], RunWith(palette.Preedit)));

    /// <summary>The first hint at or after an offset, shown or not.</summary>
    private int FirstHintFrom(int offset) => Sorted.FirstAtOrAfter(decorations.InlayHints, static h => h.Offset, offset);

    /// <summary>The hints shown on a row: those at a wrap go on the row it starts. Kept for the row while the text, the hints
    /// and how they are drawn stand and the row is on screen (<see cref="rowGaps"/>), so a frame that draws them again makes
    /// none of them again.</summary>
    private Gap[] HintsOn(RowSpan span)
    {
        HintList hints = decorations.InlayHints;
        int low = FirstHintFrom(span.Start);
        int end = span.IsLast ? span.End : span.End - 1;
        if (low >= hints.Count || hints[low].Offset > end)
        {
            return [];
        }
        (HintList, TextSnapshot, bool, bool, double, double) drawn = (hints, document.Snapshot, showTypeHints, showParameterHints, metrics.CharWidth, FontSize);
        if (!rowGapsOf.Equals(drawn))
        {
            rowGaps.Clear();
            rowGapsOf = drawn;
        }
        if (rowGaps.TryGet((span.Start, span.End), out Gap[]? kept) && Drawn(kept))
        {
            return kept;
        }
        int count = 0;
        for (int i = low; i < hints.Count && hints[i].Offset <= end; i++)
        {
            count += Shows(hints[i]) ? 1 : 0;
        }
        Gap[] gaps = count == 0 ? [] : new Gap[count];
        int at = 0;
        for (int i = low; i < hints.Count && hints[i].Offset <= end; i++)
        {
            InlayHint hint = hints[i];
            if (!Shows(hint))
            {
                continue;
            }
            double width = HintWidth(hint, out TextLine label);
            gaps[at++] = new Gap(hint.Offset - span.Start, width, label, hint.PadLeft, Trails(hint), hint);
        }
        return rowGaps.Add((span.Start, span.End), gaps);
    }

    /// <summary>The room a hint takes on its row, its label padded, and the label; a swatch's, its chip and half a
    /// character after it, with no words.</summary>
    private double HintWidth(InlayHint hint, out TextLine label)
    {
        double pad = metrics.CharWidth / 2;
        if (hint.Kind == InlayHintKind.Swatch)
        {
            label = swatchLabel ??= Format(string.Empty, [], hintRun ??= HintRun());
            return SwatchChipWidth + pad;
        }
        label = labels.TryGet((hint.Label, -6), out TextLine? known) ? known : labels.Add((hint.Label, -6), Format(hint.Label, [], hintRun ??= HintRun()));
        double inner = hint.Icon is null ? label.WidthIncludingTrailingWhitespace : IconSide;
        return inner + pad + (hint.PadLeft ? pad : 0) + (hint.PadRight ? pad : 0);
    }

    /// <summary>How wide and high a hint's icon is drawn: the chip's height less a little room above and below.</summary>
    private double IconSide => Math.Max(1, metrics.LineHeight - (2 * ChipInset) - 2);

    /// <summary>A swatch's label, which says nothing: its colour is drawn from the hint's own.</summary>
    private TextLine? swatchLabel;

    /// <summary>How far a swatch's square stands in from its chip's edges.</summary>
    private const double SwatchInset = 2;

    /// <summary>A swatch's chip: a square of the chip's height, the colour's square within it.</summary>
    private double SwatchChipWidth => metrics.LineHeight - (2 * ChipInset);

    /// <summary>A swatch's chip on its row, from the left of its gap.</summary>
    private Rect SwatchChip(double left, double top) => new(left, top + ChipInset, SwatchChipWidth, metrics.LineHeight - (2 * ChipInset));

    /// <summary>A press on a colour's swatch: the swatch, and its chip's box in the editor.</summary>
    public event EventHandler<SwatchClick>? SwatchClicked;

    /// <summary>Whether a press at a point was on a swatch, which is then told to <see cref="SwatchClicked"/>.</summary>
    private bool ClickSwatch(Point point)
    {
        if (SwatchClicked is null || GapUnder(point) is not ({ Kind: InlayHintKind.Swatch } swatch, Rect gap))
        {
            return false;
        }
        SwatchClicked(this, new SwatchClick(swatch, SwatchChip(gap.X, gap.Y)));
        return true;
    }

    /// <summary>The pointer moved: over a swatch a click opens, it takes the hand.</summary>
    private void FollowSwatch(Point position)
    {
        if (SwatchClicked is not null && drag.Mode == DragMode.None && position.X >= GutterWidth && GapUnder(position) is ({ Kind: InlayHintKind.Swatch }, _))
        {
            Cursor = HandCursor;
        }
    }

    /// <summary>Where the swatch at an offset is drawn, its chip's box in the editor; null where none stands there or its
    /// row is not laid out.</summary>
    public Rect? SwatchBox(int offset)
    {
        TextSnapshot text = document.Snapshot;
        double top = PointOf(offset).Y;
        if (RowSpanAt(text, new Point(0, top + (metrics.LineHeight / 2))) is not { } span)
        {
            return null;
        }
        LineView view = ViewOf(text, span);
        double shift = 0;
        foreach (Gap gap in GapsOn(span))
        {
            if (gap.Hint is { Kind: InlayHintKind.Swatch } swatch && swatch.Offset == offset)
            {
                return SwatchChip(TextLeft - scroll.X + span.Indent + view.DistanceOf(gap.Column) + shift, top);
            }
            shift += gap.Width;
        }
        return null;
    }

    /// <summary>The first hint shown from an index of the hints on.</summary>
    private int ShownHintFrom(HintList hints, int index)
    {
        while (index < hints.Count && !Shows(hints[index]))
        {
            index++;
        }
        return index;
    }

    /// <summary>Whether a row's hints kept have their labels still, kept on for this frame: a frame lets go of the labels it
    /// did not draw.</summary>
    private bool Drawn(Gap[] gaps)
    {
        foreach (Gap gap in gaps)
        {
            if (gap.Hint.Kind == InlayHintKind.Swatch)
            {
                continue;
            }
            if (!labels.TryGet((gap.Hint.Label, -6), out TextLine? label) || !ReferenceEquals(label, gap.Label))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Each row's hints as <see cref="HintsOn"/> found them, by where the row starts and ends, while what they were
    /// found for (<see cref="rowGapsOf"/>: the hints, the text, which are shown, the font) stands; let go with the labels
    /// they draw, as their row leaves the screen.</summary>
    private readonly FrameKept<(int Start, int End), Gap[]> rowGaps = new();

    private (HintList?, TextSnapshot?, bool, bool, double, double) rowGapsOf;

    /// <summary>How many rows' hints are kept: those of the rows on screen and of the rows the last frames drew.</summary>
    public int RowHintsKept => rowGaps.Count;

    /// <summary>Whether shown hints stand at an offset, and whether one of them ends the text before it (a type).</summary>
    private (bool Any, bool Trailing) HintsAt(int offset)
    {
        HintList hints = decorations.InlayHints;
        bool any = false;
        bool trailing = false;
        for (int i = FirstHintFrom(offset); i < hints.Count && hints[i].Offset == offset; i++)
        {
            if (Shows(hints[i]))
            {
                any = true;
                trailing |= Trails(hints[i]);
            }
        }
        return (any, trailing);
    }

    /// <summary>Whether a caret at an offset stands after the hints there: by default after a parameter's name, which
    /// begins its argument, and before a type, which ends the name it types; the other side once stepped across.</summary>
    private bool StandsAfterHints(int offset)
    {
        bool natural = !HintsAt(offset).Trailing;
        return leaning.Contains(offset) ? !natural : natural;
    }

    /// <summary>Left or Right over hints, soft wraps, folds and changes of direction: the hints at an offset are one place of
    /// their own, and so is the end of a row a line wraps after (coming before the next row's start, then its hints), so a
    /// caret before them steps to after them and back without moving in the text, and one stepping onto such an offset, or
    /// where the text turns, stands beside what it passed. A placeholder is stepped over whole, from its line's end to the
    /// place after it and back, the fold left folded.</summary>
    private void StepHorizontally(TextSnapshot text, bool forward, bool extend)
    {
        // Vim's insert and replace mode keep Left and Right to their line: where every caret stands at its edge nothing moves, the insert going on.
        bool inLine = !extend && vim is { Mode: VimMode.Insert or VimMode.Replace };
        if (inLine && selections.Items.All(s => s.IsEmpty && Vim.StaysInLine(text, s.Caret, forward)))
        {
            return;
        }
        document.BreakUndoGroup();
        HashSet<int>? lean = null;
        HashSet<int>? wrapLean = null;
        SelectionSet moved = selections.With(s =>
        {
            if (!extend && !s.IsEmpty)
            {
                return s.MoveTo(forward ? s.End : s.Start, extend: false);
            }
            int caret = s.Caret;
            bool after = StandsAfterHints(caret);
            bool beforeWrap = LeansBack(caret);
            int to;
            bool toAfter;
            if (forward && beforeWrap && IsWrapAt(text, caret))
            {
                // From the end of the row before a wrap to the start of the next, before its hints.
                to = caret;
                toAfter = false;
            }
            else if (HintsAt(caret).Any && after != forward)
            {
                to = caret;
                toAfter = forward;
            }
            else if (forward && PastFold(text, caret) is var past && past != caret)
            {
                to = past;
                toAfter = false;
            }
            else if (!forward && FoldBefore(text, caret) is int folded)
            {
                // Back to the line's end, after any hints there, which the placeholder follows.
                to = text.GetLine(folded).End;
                toAfter = true;
            }
            else if (!forward && !beforeWrap && IsWrapAt(text, caret))
            {
                to = caret;
                toAfter = after;
                (wrapLean ??= []).Add(caret);
            }
            else
            {
                to = inLine && Vim.StaysInLine(text, caret, forward) ? caret : forward ? TextNavigation.NextGrapheme(text, caret) : TextNavigation.PreviousGrapheme(text, caret);
                // At either end of the text, or of a line Vim keeps it to, there is nowhere to go: the caret keeps its side.
                toAfter = to == caret ? after : !forward;
                // Stepped forward onto a wrap or a change of direction, it stands against the character it passed.
                if (forward && to != caret && (IsWrapAt(text, to) || TurnsAt(text, to)))
                {
                    (wrapLean ??= []).Add(to);
                }
            }
            if (HintsAt(to) is { Any: true, Trailing: bool trailing } && toAfter == trailing)
            {
                (lean ??= []).Add(to);
            }
            return s.MoveTo(to, extend);
        });
        nextLeaning = lean;
        nextWrapLeaning = wrapLean;
        SetSelections(moved, reveal: true);
    }

    /// <summary>Whether a row of the offset's line starts at it, its line wrapping there.</summary>
    private bool IsWrapAt(TextSnapshot text, int offset)
    {
        int line = text.GetLineFromOffset(offset);
        return WrapOf(line) is { } wrap && wrap.Starts.BinarySearch(offset - text.GetLineStart(line)) >= 0;
    }

    /// <summary>Whether a point on the text is past the middle of the hints at the offset it falls at, where a click
    /// leaves the caret after them.</summary>
    private bool PastHintsAt(Point point, int offset)
    {
        TextSnapshot text = document.Snapshot;
        if (RowSpanAt(text, point) is not { } span || offset < span.Start || offset > span.End)
        {
            return false;
        }
        LineView view = ViewOf(text, span);
        Gap[] gaps = HintsOn(span);
        int column = offset - span.Start;
        double before = span.Indent + XWith(view, gaps, column, afterHints: false);
        double after = span.Indent + XWith(view, gaps, column, afterHints: true);
        return after > before && point.X - TextLeft + scroll.X >= (before + after) / 2;
    }

    /// <summary>The row under a point, or null below the last.</summary>
    private RowSpan? RowSpanAt(TextSnapshot text, Point point)
    {
        (int line, int row) = Rows.LineOfRow(RowAtY(point.Y));
        return line < 0 || line >= text.LineCount || row < 0 ? null : RowSpanOf(text, line, row);
    }

    /// <summary>The carets for a click at an offset, standing on the side of the hints there that the click was nearer.</summary>
    private void LeanFor(Point point, int offset)
    {
        if (HintsAt(offset) is { Any: true, Trailing: bool trailing } && PastHintsAt(point, offset) == trailing)
        {
            nextLeaning = [offset];
        }
    }

    /// <summary>A hint's <see cref="InlayHint.ClickAction"/> gesture pressed on it, which the host runs in place of the
    /// action at the text.</summary>
    public event EventHandler<InlayHint>? HintClicked;

    /// <summary>The hint under a point whose click the gesture of <paramref name="action"/> is, if any.</summary>
    private InlayHint? ClickedHint(Point point, string? action) =>
        action is not null && HintClicked is not null && point.X >= GutterWidth && decorations.InlayHints.Count > 0
        && HintUnder(point) is { ClickAction: { } taken } hint && taken == action ? hint : null;

    /// <summary>The hint drawn under a point, if any: what a hover card over it describes.</summary>
    private InlayHint? HintUnder(Point point) => GapUnder(point)?.Hint;

    /// <summary>The hint drawn under a point, if any, and the room its gap takes on its row, in the editor.</summary>
    private (InlayHint Hint, Rect Gap)? GapUnder(Point point)
    {
        TextSnapshot text = document.Snapshot;
        if (RowSpanAt(text, point) is not { } span)
        {
            return null;
        }
        LineView view = ViewOf(text, span);
        double x = point.X - TextLeft + scroll.X - span.Indent;
        double top = (RowAtY(point.Y) * metrics.LineHeight) - scroll.Y;
        double shift = 0;
        foreach (Gap gap in GapsOn(span))
        {
            double at = view.DistanceOf(gap.Column) + shift;
            if (x >= at && x < at + gap.Width && !gap.Composing)
            {
                return (gap.Hint, new Rect(TextLeft - scroll.X + span.Indent + at, top, gap.Width, metrics.LineHeight));
            }
            shift += gap.Width;
        }
        return null;
    }

    /// <summary>A column's x on a line with hints: after the hints at it, or before them (a range's end, or a caret
    /// standing before a type). A composition at the column always counts, being typed where the caret stands.</summary>
    private static double XWith(LineView layout, Gap[] gaps, int column, bool afterHints = true)
    {
        double x = layout.DistanceOf(column);
        foreach (Gap gap in gaps)
        {
            if (gap.Column > column)
            {
                break;
            }
            if (gap.Column < column || afterHints || gap.Composing)
            {
                x += gap.Width;
            }
        }
        return x;
    }

    /// <summary>The stretches a range of the text covers across a row, left to right, the range held to the row: from its
    /// start's x to its end's, the end's before any hint there; on a row whose text is laid out of its order (right-to-left
    /// text in it), each stretch the row draws the range's characters in, moved right by the hints left of it. A range
    /// running on through the line break also fills from the row's end to <paramref name="edge"/>. Read before the next
    /// call, which makes them again.</summary>
    private ReadOnlySpan<(double From, double To)> Across(LineView view, Gap[] gaps, double left, int start, int end, double? edge = null)
    {
        RowSpan span = view.Span;
        int from = Math.Max(start, span.Start) - span.Start;
        int to = Math.Min(end, span.End) - span.Start;
        List<(double From, double To)> boxes = acrossBoxes;
        boxes.Clear();
        if (!view.Reordered)
        {
            boxes.Add((left + XWith(view, gaps, from), edge ?? left + XWith(view, gaps, to, afterHints: false)));
            return CollectionsMarshal.AsSpan(boxes);
        }
        if (to > from)
        {
            view.Bounds(from, to, boxes);
            Span<(double From, double To)> laid = CollectionsMarshal.AsSpan(boxes);
            for (int i = 0; i < laid.Length; i++)
            {
                (double x1, double x2) = laid[i];
                laid[i] = (left + x1 + HintsLeftOf(view, gaps, x1, pastHints: true), left + x2 + HintsLeftOf(view, gaps, x2, pastHints: false));
            }
        }
        else if (edge is null)
        {
            double x = left + XWith(view, gaps, from);
            boxes.Add((x, x));
        }
        if (edge is double through)
        {
            // A row's last column stands at its right end however its text is laid out.
            boxes.Add((left + XWith(view, gaps, span.Length, afterHints: false), through));
        }
        return Joined(boxes);
    }

    /// <summary>Stretches laid left to right with those that touch or overlap made one, so a range is filled once wherever
    /// it runs on across a change of direction.</summary>
    private static ReadOnlySpan<(double From, double To)> Joined(List<(double From, double To)> boxes)
    {
        Span<(double From, double To)> all = CollectionsMarshal.AsSpan(boxes);
        int last = 0;
        for (int i = 1; i < all.Length; i++)
        {
            if (all[i].From <= all[last].To + Slack)
            {
                all[last].To = Math.Max(all[last].To, all[i].To);
            }
            else
            {
                all[++last] = all[i];
            }
        }
        return all[..Math.Min(all.Length, last + 1)];
    }

    /// <summary>How far the hints left of an x on a row move it right: those standing before it, and with
    /// <paramref name="pastHints"/> those standing at it.</summary>
    private static double HintsLeftOf(LineView layout, Gap[] gaps, double x, bool pastHints)
    {
        double shift = 0;
        foreach (Gap gap in gaps)
        {
            double at = layout.DistanceOf(gap.Column);
            if (at < x - Slack || (pastHints && at <= x + Slack))
            {
                shift += gap.Width;
            }
        }
        return shift;
    }

    /// <summary>The column nearest an x on a line with hints; an x over a hint is the column the hint stands at.</summary>
    private static int ColumnWith(LineView layout, Gap[] gaps, double x, int length) => ColumnWith(layout, gaps, x, length, out _);

    /// <summary><see cref="ColumnWith(LineView, Gap[], double, int)"/>, and whether the x is on the trailing side of the
    /// character before the column (<paramref name="back"/>).</summary>
    private static int ColumnWith(LineView layout, Gap[] gaps, double x, int length, out bool back)
    {
        double shift = 0;
        back = false;
        foreach (Gap gap in gaps)
        {
            double at = layout.DistanceOf(gap.Column) + shift;
            if (x < at)
            {
                break;
            }
            if (x < at + gap.Width)
            {
                return gap.Column;
            }
            shift += gap.Width;
        }
        return Math.Clamp(layout.ColumnAt(x - shift, out back), 0, length);
    }

    /// <summary>Where a caret at a column stands against the character before it on a row whose text changes direction
    /// there: that character's trailing edge as the row draws it, moved right by the hints left of it; null where the row's
    /// text is in its order or the column starts the row, the caret then standing where it stands either way.</summary>
    private static double? EdgeBack(TextSnapshot text, RowSpan span, LineView view, Gap[] gaps, int column)
    {
        if (!view.Reordered || column <= 0)
        {
            return null;
        }
        int before = Math.Max(0, TextNavigation.PreviousGrapheme(text, span.Start + column) - span.Start);
        double edge = view.EdgeAfter(before, column);
        return edge + HintsLeftOf(view, gaps, edge, pastHints: false);
    }

    /// <summary>Whether the text changes direction at a column of a row, so a caret there stands in one of two places: against
    /// the character before it, or before the one after.</summary>
    private static bool TurnsAt(TextSnapshot text, RowSpan span, LineView view, Gap[] gaps, int column) =>
        EdgeBack(text, span, view, gaps, column) is double back && Math.Abs(back - XWith(view, gaps, column, afterHints: false)) > Slack;

    /// <summary>Whether the text turns at an offset (<see cref="TurnsAt(TextSnapshot, RowSpan, LineView, Gap[], int)"/>) on
    /// the row it stands on, the row's start excepted.</summary>
    private bool TurnsAt(TextSnapshot text, int offset)
    {
        (RowSpan span, _) = RowOfOffset(text, offset, beforeWrap: false);
        if (offset <= span.Start || offset > span.End || IsHidden(span.Line))
        {
            return false;
        }
        LineView view = ViewOf(text, span);
        return view.Reordered && TurnsAt(text, span, view, GapsOn(span), offset - span.Start);
    }

    private static double HintsWidth(Gap[] gaps)
    {
        double width = 0;
        foreach (Gap gap in gaps)
        {
            width += gap.Width;
        }
        return width;
    }

    /// <summary>A line with hints: its text in pieces between them, each moved right by the hints before it, and
    /// each hint's label on its chip in the room left. Each of the line's runs is drawn once, in the piece it is in; only
    /// a run a hint stands inside (a stretch of one colour) is drawn in each piece it spans, clipped to it.</summary>
    private void DrawWithHints(DrawingContext context, LineView layout, Gap[] gaps, double left, double y)
    {
        double top = y + (metrics.LineHeight - layout.Height) / 2;
        TextLine line = layout.Text!.Line;
        // Where each hint stands, read once: the line's layout walks its runs for each.
        Span<double> boundaries = gaps.Length <= 64 ? stackalloc double[gaps.Length] : new double[gaps.Length];
        for (int i = 0; i < gaps.Length; i++)
        {
            boundaries[i] = layout.DistanceOf(gaps[i].Column);
        }
        double x = layout.X + line.Start;
        int piece = 0;
        double shift = 0;
        // By index: an enumerator of the runs would be made for each line each frame.
        IReadOnlyList<TextRun> runs = line.TextRuns;
        for (int r = 0; r < runs.Count; r++)
        {
            if (runs[r] is not DrawableTextRun drawable)
            {
                continue;
            }
            double end = x + drawable.Size.Width;
            // The piece the run begins in: past every hint at or before its start.
            while (piece < gaps.Length && boundaries[piece] <= x + Slack)
            {
                shift += gaps[piece++].Width;
            }
            double baseline = top + line.Baseline - drawable.Baseline;
            if (piece == gaps.Length || end <= boundaries[piece] + Slack)
            {
                drawable.Draw(context, new Point(left + shift + x, baseline));
            }
            else
            {
                // A hint inside the run: drawn in each piece it reaches, each clipped to its piece and moved with it.
                double from = piece == 0 ? double.NegativeInfinity : boundaries[piece - 1];
                double moved = shift;
                for (int at = piece; ; at++)
                {
                    double to = at < gaps.Length ? boundaries[at] : double.PositiveInfinity;
                    double clipFrom = Math.Max(from, x - metrics.CharWidth);
                    double clipTo = Math.Min(to, end + metrics.CharWidth);
                    if (clipTo > clipFrom)
                    {
                        using (context.PushClip(new Rect(left + moved + clipFrom, y, clipTo - clipFrom, metrics.LineHeight)))
                        {
                            drawable.Draw(context, new Point(left + moved + x, baseline));
                        }
                    }
                    if (at == gaps.Length || to >= end)
                    {
                        break;
                    }
                    moved += gaps[at].Width;
                    from = to;
                }
            }
            x = end;
        }
        double before = 0;
        for (int i = 0; i < gaps.Length; i++)
        {
            DrawHint(context, gaps[i], left + before + boundaries[i], y);
            before += gaps[i].Width;
        }
    }

    /// <summary>How far past a hint's place a run may begin, or before it end, and still count as beside it: a run's width
    /// summed and a column's distance read are the same place by different sums.</summary>
    private const double Slack = 0.01;

    private void DrawHint(DrawingContext context, Gap gap, double x, double y)
    {
        if (gap.Composing)
        {
            // Underlined until the input method commits it.
            gap.Label.Draw(context, new Point(x, y + (metrics.LineHeight - gap.Label.Height) / 2));
            context.FillRectangle(palette.Preedit, new Rect(x, y + metrics.LineHeight - 2, gap.Width, 1));
            return;
        }
        if (gap.Hint.Kind == InlayHintKind.Swatch)
        {
            DrawSwatch(context, gap.Hint, x, y);
            return;
        }
        double pad = metrics.CharWidth / 2;
        double start = x + (gap.PadLeft ? pad : 0);
        if (gap.Hint.Icon is { } icon)
        {
            double side = IconSide;
            DrawChip(context, start, side + pad, y);
            icon.Draw(context, new Rect(start + pad / 2, y + (metrics.LineHeight - side) / 2, side, side), palette.InlayHint, LayoutHelper.GetLayoutScale(this));
            return;
        }
        DrawChip(context, start, gap.Label.WidthIncludingTrailingWhitespace + pad, y);
        gap.Label.Draw(context, new Point(start + pad / 2, y + (metrics.LineHeight - gap.Label.Height) / 2));
    }

    /// <summary>A swatch on its chip: a square of its colour laid over the editor's own ground, so a colour that lets light
    /// through shows as it would over the code (a transparent one an empty square), ringed in the hints' own colour so a
    /// colour near the chip's still shows.</summary>
    private void DrawSwatch(DrawingContext context, InlayHint swatch, double x, double y)
    {
        Rect square = DrawChip(context, x, SwatchChipWidth, y).Deflate(SwatchInset);
        context.FillRectangle(palette.Background, square, 2);
        if (Color.TryParse(swatch.Label, out Color colour))
        {
            context.FillRectangle(new ImmutableSolidColorBrush(colour), square, 2);
        }
        context.DrawRectangle(null, palette.PenOf(palette.InlayHint, 1), square.Deflate(0.5), 2, 2);
    }

    /// <summary>A hint's label: a little smaller than the code, in its own muted colour.</summary>
    private GenericTextRunProperties HintRun() => new(Typeface, FontSize * 0.88, foregroundBrush: palette.InlayHint);
}
