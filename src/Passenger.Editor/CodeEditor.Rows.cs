using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The rows on screen as visuals of their own, each recorded once and then moved by the compositor: a scroll
/// moves the layer that holds them and records only the rows come into view (<see cref="PrepareFrame"/>). An edit, a move
/// of the carets or a change of what lies on the text records again only the rows whose drawing it changed, each row's
/// drawing told by what it is drawn from (<see cref="KeyOf"/>); a change of the look records them all (<see cref="Redraw"/>).
/// A row draws in the editor's x and its own y: its gutter clipped to it, its text and what lies on it clipped to the
/// text's side of the gutter; the carets, a snippet's fields, a diff's rules and the fold preview are an overlay.</summary>
public sealed partial class CodeEditor
{
    /// <summary>The layer the scroll moves, the rows standing in it where the text puts them.</summary>
    private readonly Layer rowsLayer = new();

    /// <summary>Holds the rows, cut at the code map's left edge: no letter or line's ground shows past it.</summary>
    private readonly Layer rowsClip = new() { ClipToBounds = true };
    private readonly Painted overlay;

    private readonly List<RowSlot> slots = [];
    private readonly Dictionary<int, RowSlot> keptSlots = [];
    private readonly List<int> unplaced = [];
    private readonly Action<TimeSpan> prepareFrame;

    /// <summary>Whether a frame has been asked for, every row then drawn again, or the overlay.</summary>
    private bool framePending;
    private bool rowsStale = true;
    private bool rowsChanged;
    private bool overlayStale = true;

    /// <summary>The frames prepared, by which a row, a label and a shape say when they were last drawn.</summary>
    private long frameNumber;

    /// <summary>What the rows drawn last were drawn with, any of which changed draws them all again.</summary>
    private (Size Size, double Gutter, double ScrollX, bool Focused, Palette? Palette, Metrics Metrics, bool OverGutter, LineNumbering Numbers) drawnWith;

    /// <summary>What the frame being drawn shows: its rows' first and the offsets they span, which lines bear a caret, the
    /// tints, and the look of a focused or unfocused editor.</summary>
    private TextSnapshot? frameText;
    private int frameRow;
    private int frameStart;
    private int frameEnd;
    private bool frameCaretLineMarked;
    private bool frameFocused;
    private BracePair? frameBraced;
    private LineTints? frameMarked;
    private Dictionary<int, IBrush>? frameTints;
    private Size frameSize;
    private double frameGutter;

    /// <summary>The scroll the rows were last placed for.</summary>
    private double frameScrollY = double.NaN;

    private int frameHoveredNumberLine = -1;

    /// <summary>The top of the gutter's row being drawn, in the text's rows: where the columns' frame measures a line from.</summary>
    private double gutterTop;

    /// <summary>How many rows the editor has drawn, each with its gutter: what a frame records.</summary>
    public long RowsDrawn { get; private set; }

    /// <summary>The rows' layer, the caret's block's guide and the line length guide below the rows, the overlay and what
    /// the host stands in the gutter, under the scroll bars and the stripe.</summary>
    private void AddLayers()
    {
        rowsClip.Add(rowsLayer);
        rowsClip.Add(rulerBelow);
        rowsClip.Add(activeGuide);
        VisualChildren.Insert(0, rowsClip);
        VisualChildren.Insert(1, overlay);
        VisualChildren.Insert(2, standing);
        LogicalChildren.Add(standing);
    }

    /// <summary>Asks the next frame to draw every row again: what a change to what they show needs.</summary>
    private void Redraw()
    {
        rowsStale = true;
        overlayStale = true;
        InvalidateVisual();
        RequestFrame();
    }

    /// <summary>Asks the next frame to draw again the rows whose drawing changed: an edit, the carets moved, what lies on the
    /// text set anew.</summary>
    private void RedrawChanged()
    {
        rowsChanged = true;
        overlayStale = true;
        RequestFrame();
    }

    /// <summary>Asks the next frame to draw the overlay again: the carets' blink, the fold preview.</summary>
    private void RedrawOverlay()
    {
        overlayStale = true;
        RequestFrame();
    }

    /// <summary>Asks the next frame to move the rows where the view now stands, drawing only those come into view.</summary>
    private void Scrolled()
    {
        overlayStale = true;
        RequestFrame();
    }

    /// <summary>A frame, prepared before the next is rendered; none while the editor is in no window, whose showing it
    /// asks for one (<see cref="OnAttachedToVisualTree"/>). A closed window is still found above its editor.</summary>
    private void RequestFrame()
    {
        if (framePending || !this.IsAttachedToVisualTree() || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }
        framePending = true;
        top.RequestAnimationFrame(prepareFrame);
    }

    /// <summary>The rows on screen given visuals, those that show what they showed kept where they stand now, the rest
    /// drawn again or anew; the layers moved to the scroll, and what the frame's rows draw with worked out once. One asked
    /// for before the editor left its window is let go: a closed window's fonts may be gone.</summary>
    private void PrepareFrame()
    {
        framePending = false;
        if (!this.IsAttachedToVisualTree())
        {
            return;
        }
        StepAutoscroll();
        WrapOnScreen();
        Size size = Bounds.Size;
        double gutter = GutterWidth;
        double lineHeight = metrics.LineHeight;
        TextSnapshot text = document.Snapshot;
        bool focused = IsFocused;
        (Size, double, double, bool, Palette?, Metrics, bool, LineNumbering) drawing = (size, gutter, scroll.X, focused, palette, metrics, overGutter, lineNumbers);
        bool stale = rowsStale || drawing != drawnWith;
        int hoveredNumberLine = HoveredNumberLine();
        bool moved = frameText is null || scroll.Y != frameScrollY || rowsChanged || hoveredNumberLine != frameHoveredNumberLine;
        if (!stale && !moved)
        {
            // The carets' blink or the fold preview: the rows and what they were drawn with stand.
            if (overlayStale)
            {
                overlayStale = false;
                Frames++;
                overlay.Redraw();
            }
            return;
        }
        if (sticky is not null && (rowsStale || gutter != drawnWith.Gutter || metrics != drawnWith.Metrics ||
            palette != drawnWith.Palette || lineNumbers != drawnWith.Numbers))
        {
            sticky.Text = null;
        }
        rowsStale = false;
        rowsChanged = false;
        overlayStale = false;
        drawnWith = drawing;
        frameScrollY = scroll.Y;
        frameHoveredNumberLine = hoveredNumberLine;
        Frames++;
        int row = Math.Max(0, (int)(scroll.Y / lineHeight));
        long now = ++frameNumber;
        long keepFrom = now;
        foreach (RowSlot slot in slots)
        {
            if (slot.Span is not null)
            {
                keepFrom = Math.Min(keepFrom, slot.Drawn);
            }
        }
        foreach (AboveSlot slot in aboveSlots)
        {
            if (slot.Span is not null)
            {
                keepFrom = Math.Min(keepFrom, slot.Drawn);
            }
        }
        labels.Begin(now, keepFrom);
        rowGaps.Begin(now, keepFrom);
        numbers.Begin(now, keepFrom);
        shapes.Begin(now, keepFrom);
        gutterLabels.Begin(now, keepFrom);
        gutterFrame?.Keep(now, keepFrom);

        List<RowSpan> shown = RowsOnScreen(text, row, Math.Max(0, (int)((scroll.Y + size.Height) / lineHeight)), rowsShown, rowsShownAt, aboveShown);
        int first = shown.Count > 0 ? shown[0].Line : 0;
        int last = shown.Count > 0 ? shown[^1].Line : -1;
        LineView[] lineViews = ViewsOf(text, shown, scroll.X - TextPadLeft, Math.Max(0, size.Width - gutter));
        frameText = text;
        frameRow = row;
        frameStart = shown.Count > 0 ? lineViews[0].Span.Start : 0;
        frameEnd = shown.Count > 0 ? lineViews[shown.Count - 1].Span.EndIncludingBreak : 0;
        // A caret after the last row's placeholder stands past the lines its fold hides.
        if (shown.Count > 0 && shown[^1].IsLast && AfterFold(text, shown[^1].Line) is int past)
        {
            frameEnd = Math.Max(frameEnd, past);
        }
        CaretLines(text, frameStart, frameEnd);
        frameNumberedFrom = NumberedFrom(text);
        frameCaretLineMarked = marksCaretLine && NoneSelected();
        frameFocused = focused;
        frameBraced = MatchedBraces;
        frameMarked = TintsOf(first, last);
        frameTints = ChangeBackgrounds ? ChangeTints(first, last) : null;
        frameSize = size;
        frameGutter = gutter;
        double widest = 0;
        for (int i = 0; i < shown.Count; i++)
        {
            widest = Math.Max(widest, shown[i].Indent + lineViews[i].Width + HintsWidth(GapsOn(shown[i])));
        }

        ReadGuides(text, shown);
        PlaceRows(shown, lineViews, rowsShownAt, stale, now);
        PlaceAbove(text, aboveShown, stale, now);
        rowsClip.Place(new Rect(0, 0, Math.Max(0, size.Width - MapRoom), size.Height));
        rowsLayer.Place(new Rect(0, -scroll.Y, size.Width, size.Height));
        PlaceGuides(stale);
        RefreshSticky(text, guides.Count > 0 ? guides.Parts[0].Blocks : null);
        overlay.Place(new Rect(size));
        overlay.Redraw();
        PlaceStanding();

        views.EndFrame();
        // The widest line drawn since the text changed, so a long line deleted gives its width back, but the view stays.
        widestLine = widestStale ? Math.Max(widest, scroll.X + Viewport.Width - MapRoom - TextPadLeft - (metrics.CharWidth * 4)) : Math.Max(widestLine, widest);
        widestStale = false;
        if (widestLine != measuredWidth)
        {
            // The widest line drawn changed: the horizontal extent follows, outside the frame.
            measuredWidth = widestLine;
            Avalonia.Threading.Dispatcher.UIThread.Post(UpdateScrollBars);
        }
        RefreshStripe();
        RefreshMap();
    }

    /// <summary>Gives each row shown a slot: the one that drew it, if all need not be drawn again, which draws it again only
    /// where what it is drawn from changed; else a free one, which draws it; slots left over draw nothing.</summary>
    private void PlaceRows(List<RowSpan> shown, LineView[] views, List<int> at, bool stale, long now)
    {
        keptSlots.Clear();
        foreach (RowSlot slot in slots)
        {
            if (!stale && slot.Span is { } span)
            {
                keptSlots[span.Start] = slot;
            }
            slot.Showing = false;
        }
        unplaced.Clear();
        for (int i = 0; i < shown.Count; i++)
        {
            if (keptSlots.TryGetValue(shown[i].Start, out RowSlot? kept) && kept.Span == shown[i])
            {
                kept.Showing = true;
                kept.Index = i;
                Place(kept, at[i]);
                ulong key = KeyOf(shown[i], views[i]);
                if (key != kept.Key)
                {
                    kept.Key = key;
                    kept.Drawn = now;
                    kept.Visual.Redraw();
                }
            }
            else
            {
                unplaced.Add(i);
            }
        }
        int next = 0;
        foreach (int i in unplaced)
        {
            while (next < slots.Count && slots[next].Showing)
            {
                next++;
            }
            if (next == slots.Count)
            {
                RowSlot added = new(this);
                slots.Add(added);
                rowsLayer.Add(added.Visual);
            }
            RowSlot slot = slots[next];
            slot.Showing = true;
            slot.Forget();
            slot.Span = shown[i];
            slot.Index = i;
            slot.Drawn = now;
            slot.Key = KeyOf(shown[i], views[i]);
            Place(slot, at[i]);
            slot.Visual.Redraw();
        }
        foreach (RowSlot slot in slots)
        {
            if (!slot.Showing && slot.Span is not null)
            {
                slot.LetGo();
            }
        }
    }

    /// <summary>A slot's visual at a row, across the editor, the rows below drawn over those above as they would be in one
    /// pass down the screen.</summary>
    private void Place(RowSlot slot, int row)
    {
        slot.Row = row;
        if (slot.Visual.ZIndex != row)
        {
            slot.Visual.ZIndex = row;
        }
        slot.Visual.Place(new Rect(0, row * metrics.LineHeight, frameSize.Width, metrics.LineHeight));
    }

    /// <summary>A row the frame shows, its gutter clipped to it and its text to the text's side of the gutter, where a glyph
    /// reaching past the row is drawn over the row above or below it as it would be in one pass.</summary>
    private void DrawRow(DrawingContext context, RowSlot slot)
    {
        if (ShownSpan(slot) is not { } span)
        {
            return;
        }
        RowsDrawn++;
        slot.Drawn = frameNumber;
        slot.Forget();
        double lineHeight = metrics.LineHeight;
        double gutter = frameGutter;
        DrawGutterRow(context, slot.Row, span.Line, span.Row == 0);
        using (context.PushClip(new Rect(gutter, -lineHeight, Math.Max(0, frameSize.Width - gutter), 3 * lineHeight)))
        {
            DrawTextRow(context, slot, span);
        }
    }

    /// <summary>The slot's row as it stands in the frame shown, or null for one free or left behind by another frame.</summary>
    private RowSpan? ShownSpan(RowSlot slot) =>
        slot.Span is { } span && slot.Index < rowsShown.Count && rowsShown[slot.Index] == span && frameText is not null ? span : null;

    /// <summary>A row the frame shows and what lies on it, at the top of its own visual: behind the text the current
    /// line, the tints, changes, uses, braces, selections and matches; over it links and squiggles; after it the fold's
    /// placeholder and the annotations.</summary>
    private void DrawTextRow(DrawingContext context, RowSlot slot, RowSpan span)
    {
        TextSnapshot text = frameText!;
        double width = frameSize.Width;
        double gutter = frameGutter;
        double lineHeight = metrics.LineHeight;
        int line = span.Line;
        LineView view = frameViews[slot.Index];
        const double y = 0;
        double from = TextLeft - scroll.X + span.Indent;
        Gap[] gaps = GapsOn(span);

        if (frameCaretLineMarked && caretLines.Contains(line))
        {
            context.FillRectangle(palette.CurrentLine, new Rect(gutter, y, width - gutter, lineHeight));
        }
        if (frameTints is not null && frameTints.TryGetValue(line, out IBrush? change))
        {
            context.FillRectangle(change, new Rect(gutter, y, width - gutter, lineHeight));
        }
        DrawInlineChanges(context, view, gaps, from, y);
        if (frameMarked!.Of(line) is { } tint)
        {
            context.FillRectangle(tint, new Rect(gutter, y, width - gutter, lineHeight));
        }
        else
        {
            foreach ((int partLine, TextRange part, IBrush brush) in frameMarked.Parts)
            {
                if (partLine == line)
                {
                    FillRange(context, view, gaps, from, y, part, brush);
                }
            }
        }
        DrawUsages(context, view, gaps, from, y);
        if (frameBraced is { } pair)
        {
            DrawBraces(context, view, gaps, from, y, pair);
        }
        DrawSelections(context, view, gaps, from, y, width, frameFocused);
        DrawHighlights(context, view, gaps, from, y);
        DrawChoices(context, view, gaps, from, y);
        DrawGuides(context, span);
        if (showWhitespaces)
        {
            DrawWhitespace(context, text, view, gaps, from, y);
        }
        if (gaps.Length == 0)
        {
            view.Draw(context, from, y + (lineHeight - view.Height) / 2);
        }
        else
        {
            DrawWithHints(context, view, gaps, from, y);
        }
        DrawLinks(context, text, view, gaps, from, y);
        DrawMarkers(context, text, view, gaps, from, y, gutter, width);
        DrawFaded(context, view, gaps, from, y);
        if (!span.IsLast)
        {
            if (caretLines.Contains(line))
            {
                DrawWrapSign(context, from + XWith(view, gaps, span.Length, afterHints: false), y);
            }
            return;
        }
        double end = from + view.CodeWidth + HintsWidth(gaps);
        bool folded = false;
        if (FoldedAt(line) is { } fold)
        {
            Rect chip = DrawPlaceholder(context, fold, end, y);
            slot.Placeholder = (line, chip.Translate(new Vector(0, slot.Row * lineHeight)));
            end = chip.Right;
            folded = true;
        }
        LineOrdered<LineAnnotation> annotations = decorations.AnnotationsByLine;
        int annotation = annotations.From(line);
        int after = annotation;
        while (after < annotations.Count && annotations.LineOf(after) == line)
        {
            after++;
        }
        if (after > annotation)
        {
            DrawAnnotations(context, annotations, annotation, after, end, y, slot, afterChip: folded);
        }
    }

    /// <summary>What goes over the rows: the carets, a snippet's fields and a diff's rules on the text's side of the gutter,
    /// and the fold preview and autoscroll's mark over all.</summary>
    private void DrawOverlay(DrawingContext context)
    {
        if (frameText is not { } text)
        {
            return;
        }
        OverlaysDrawn++;
        double gutter = frameGutter;
        Size size = frameSize;
        double left = TextLeft - scroll.X;
        using (context.PushClip(new Rect(gutter, 0, Math.Max(0, size.Width - MapRoom - gutter), size.Height)))
        {
            if (frameFocused && caretOn)
            {
                DrawCarets(context, text, frameStart, frameEnd, frameRow, rowsShownAt.Count > 0 ? rowsShownAt[^1] : frameRow - 1, left);
            }
            DrawSnippet(context, text, left);
            if (ChangeBackgrounds && rowsShown.Count > 0)
            {
                DrawChangeRules(context, rowsShown[0].Line, rowsShown[^1].Line, gutter, size.Width);
            }
        }
        DrawFoldPreview(context);
        DrawAutoscrollMark(context);
    }

    /// <summary>Where a change's edits reach in the text before it, and how many characters and lines it adds.</summary>
    private static (int First, int Last, int Shift, int Lines) Reach(DocumentChangedEventArgs change) =>
        (change.Edits[0].Start, change.Edits[^1].End, change.After.Length - change.Before.Length, change.After.LineCount - change.Before.LineCount);

    /// <summary>The rows the slots draw carried through an edit, as the views are: a row of a line it did not reach is the
    /// same row, moved with the text after it; one it reached is let go, its drawing with it, for the next frame to give
    /// the slot a row or leave it empty.</summary>
    private void FollowSlots(DocumentChangedEventArgs change)
    {
        IReadOnlyList<TextEdit> edits = change.Edits;
        if (edits.Count == 0 || !ReferenceEquals(frameText, change.Before))
        {
            return;
        }
        TextSnapshot before = change.Before;
        (int first, int last, int shift, int lines) = Reach(change);
        if (sticky is { Count: > 0 } pinned && pinned.Text == before && first > pinned.HeaderEnd)
        {
            pinned.Text = change.After;
        }
        FollowAboveSlots(change, first, last, lines);
        foreach (RowSlot slot in slots)
        {
            if (slot.Span is not { } span || span.Line >= before.LineCount)
            {
                continue;
            }
            LineSpan line = before.GetLine(span.Line);
            if (line.Start > last)
            {
                slot.Span = span with { Start = span.Start + shift, Line = span.Line + lines };
                slot.Placeholder = slot.Placeholder is { } chip ? (chip.Line + lines, chip.Chip) : null;
            }
            else if (line.EndIncludingBreak >= first)
            {
                slot.LetGo();
            }
        }
        frameText = change.After;
    }

    /// <summary>What a row is drawn from, mixed into one number: its view, its hints, whether a caret is on it, and every
    /// tint, change, use, bracket, selection, match, choice, link, squiggle, placeholder and annotation on it by where it
    /// stands on the row; the number its line shows, and its fold's chevron. The rest a row draws with is the frame's
    /// (<see cref="drawnWith"/>), whose change draws every row again.</summary>
    private ulong KeyOf(RowSpan span, LineView view)
    {
        RowKey key = new();
        int start = span.Start;
        int end = span.End;
        int line = span.Line;
        key.Add(line);
        key.Add(span.Row);
        key.Add(span.Row == 0 && line == frameHoveredNumberLine);
        key.Add(span.Length);
        key.Add(span.IsLast);
        key.Add(span.Indent);
        key.Add(view.Text);
        key.Add(view.X);
        foreach (Gap gap in GapsOn(span))
        {
            key.Add(gap.Column);
            key.Add(gap.Width);
            key.Add(gap.Label);
            // A swatch's colour is its hint's label, never its own words.
            key.Add(gap.Hint.Label);
            key.Add(gap.Hint.Icon);
            key.Add(gap.PadLeft);
            key.Add(gap.Composing);
        }
        bool caret = caretLines.Contains(line);
        key.Add(caret);
        key.Add(caret && frameCaretLineMarked);
        if (frameTints is not null && frameTints.TryGetValue(line, out IBrush? change))
        {
            key.Add(change);
        }
        IReadOnlyList<InlineChange> inline = InlineChanges;
        for (int i = Sorted.FirstAfter(inline, static c => c.Range.End, start); i < inline.Count && inline[i].Range.Start < end; i++)
        {
            key.Add(inline[i].Range, start, end);
            key.Add((int)inline[i].Kind);
        }
        if (frameMarked!.Of(line) is { } tint)
        {
            key.Add(tint);
        }
        foreach ((int partLine, TextRange part, IBrush brush) in frameMarked.Parts)
        {
            if (partLine == line)
            {
                key.Add(part, start, end);
                key.Add(brush);
            }
        }
        IReadOnlyList<UsageHighlight> uses = UsageHighlights;
        for (int i = Sorted.FirstAfter(uses, static u => u.Range.End, start); i < uses.Count && uses[i].Range.Start <= end; i++)
        {
            key.Add(uses[i].Range, start, end);
            key.Add(uses[i].IsWrite);
        }
        if (frameBraced is { } pair)
        {
            foreach (TextRange bracket in (ReadOnlySpan<TextRange>)[pair.Touched, pair.Matching])
            {
                if (bracket.Start >= start && bracket.Start < end)
                {
                    key.Add(bracket, start, end);
                }
            }
        }
        IReadOnlyList<Selection> items = selections.Items;
        for (int i = FirstSelectionEndingFrom(start); i < items.Count && items[i].Start < span.EndIncludingBreak; i++)
        {
            key.Add(items[i].Range, start, end);
            key.Add(items[i].End > end);
        }
        IReadOnlyList<TextRange> found = Highlights;
        for (int i = Sorted.FirstAfter(found, static r => r.End, start); i < found.Count && found[i].Start <= end; i++)
        {
            key.Add(found[i], start, end);
            key.Add(i == CurrentHighlight);
        }
        if (choosing is { } session)
        {
            for (int i = 0; i < session.Ranges.Count; i++)
            {
                if (session.Ranges[i].End >= start && session.Ranges[i].Start <= end)
                {
                    key.Add(session.Ranges[i], start, end);
                    key.Add(i == session.Current);
                }
            }
        }
        if (decorations.Links is { } links)
        {
            foreach (TextLink link in links(frameText!, line))
            {
                key.Add(link.Range, start, end);
            }
        }
        if (pointed.Link is { } reach && reach.Range.Start < end && reach.Range.End > start)
        {
            key.Add(reach.Range, start, end);
        }
        MarkerList markers = decorations.Markers;
        for (int i = markers.FirstReaching(start); i < markers.Count && markers[i].Range.Start <= end; i++)
        {
            key.Add(markers[i].Range, start, end);
            key.Add((int)markers[i].Kind);
            key.Add(markers[i].Faded);
        }
        foreach (TextRange faded in decorations.Faded)
        {
            if (faded.Start > end)
            {
                break;
            }
            if (faded.End > start)
            {
                key.Add(faded, start, end);
            }
        }
        if (span.IsLast)
        {
            if (FoldedAt(line) is { } fold)
            {
                key.Add(fold.Placeholder);
            }
            LineOrdered<LineAnnotation> annotations = decorations.AnnotationsByLine;
            for (int i = annotations.From(line); i < annotations.Count && annotations.LineOf(i) == line; i++)
            {
                key.Add(annotations[i].Text);
                key.Add((int)annotations[i].Look);
            }
        }
        if (span.Row == 0)
        {
            key.Add(FoldedAt(line) is not null);
            key.Add(FirstStartingOn(frameText!, line));
            (int number, bool from) = NumberOf(line, frameNumberedFrom);
            key.Add(number);
            key.Add(from);
        }
        AddGuides(ref key, span);
        return key.Value;
    }

    /// <summary>A mix of numbers, each changing it: what a row is drawn from, told apart from what it was drawn from.</summary>
    private struct RowKey()
    {
        public ulong Value { get; private set; } = 14695981039346656037;

        public void Add(long part)
        {
            ulong mixed = (Value ^ (ulong)part) * 1099511628211;
            Value = mixed ^ (mixed >> 29);
        }

        public void Add(double part) => Add(BitConverter.DoubleToInt64Bits(part));

        public void Add(bool part) => Add(part ? 3L : 5L);

        /// <summary>An object by which one it is, a string by what it says.</summary>
        public void Add(object? part) => Add(part is string text ? text.GetHashCode(StringComparison.Ordinal)
            : part is null ? 0L : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(part));

        /// <summary>A range by where it stands on a row, from the row's start, as far as the row.</summary>
        public void Add(TextRange range, int start, int end)
        {
            Add(Math.Clamp(range.Start, start, end) - start);
            Add(Math.Clamp(range.End, start, end) - start);
        }
    }

    /// <summary>A visual the editor places itself, holding others.</summary>
    private sealed class Layer : Visual
    {
        public void Place(Rect bounds)
        {
            if (Bounds != bounds)
            {
                Bounds = bounds;
            }
        }

        public void Add(Visual child) => VisualChildren.Add(child);
    }

    /// <summary>A visual the editor draws: a row, or the overlay.</summary>
    private sealed class Painted(Action<DrawingContext> draw) : Visual
    {
        public void Place(Rect bounds)
        {
            if (Bounds != bounds)
            {
                Bounds = bounds;
            }
        }

        public void Redraw() => InvalidateVisual();

        public override void Render(DrawingContext context) => draw(context);
    }

    /// <summary>A row on screen: its visual, the row it draws (none while free), where it stands in the text's rows and
    /// among those the frame shows, and the frame that last drew it.</summary>
    private sealed class RowSlot
    {
        public RowSlot(CodeEditor editor)
        {
            Visual = new Painted(context => editor.DrawRow(context, this));
        }

        public Painted Visual { get; }
        public RowSpan? Span { get; set; }
        public int Row { get; set; }
        public int Index { get; set; }
        public long Drawn { get; set; }
        public bool Showing { get; set; }

        /// <summary>What its row was drawn from, mixed into one number (<see cref="KeyOf"/>).</summary>
        public ulong Key { get; set; }

        /// <summary>The fold's placeholder chip its row drew, and its annotations' boxes, in the text's rows.</summary>
        public (int Line, Rect Chip)? Placeholder { get; set; }

        public List<(LineAnnotation Annotation, Rect Box)> Annotations { get; } = [];

        /// <summary>Lets go of what the row drew, as another row is given the slot, or none.</summary>
        public void Forget()
        {
            Placeholder = null;
            Annotations.Clear();
        }

        /// <summary>Lets go of its row and of the drawing it holds, so the slot shows nothing until given another: a drawing
        /// left standing stays on screen where the row stood, under or over the row that comes there.</summary>
        public void LetGo()
        {
            Span = null;
            Forget();
            Visual.Redraw();
        }
    }
}
