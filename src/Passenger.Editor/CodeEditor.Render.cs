using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>What a row draws: its view (<see cref="ViewsOf"/>), and what goes over and beside it. A frame walks the rows
/// it shows, never the lines a fold hides between them, and finds the carets, selections and markers on a row by halving
/// rather than by looking at each. A line's number and marks are drawn on its first row, what follows its code (a fold's
/// placeholder, annotations) after its last.</summary>
public sealed partial class CodeEditor
{
    private readonly FrameKept<(string Text, int Style), TextLine> labels = new();
    private readonly FrameKept<(int Number, bool Current), TextLine> numbers = new();
    private readonly Dictionary<TokenKind, TextRunProperties> runProperties = [];

    /// <summary>The look control characters' marks are drawn in, upright in the comments' quiet colour, which every theme
    /// gives readable on the editor's ground, made once per theme.</summary>
    private TextRunProperties? controlMarks;
    private (TextRunProperties Current, TextRunProperties Other) numberRuns;

    /// <summary>The diff tints of the lines on screen, found again for each frame.</summary>
    private readonly Dictionary<int, IBrush> changeTints = [];
    private double measuredWidth;
    private bool showWhitespaces;

    /// <summary>Whether spaces are drawn as dots and tabs as arrows (Show Whitespaces).</summary>
    public bool ShowWhitespaces
    {
        get => showWhitespaces;
        set
        {
            showWhitespaces = value;
            Redraw();
        }
    }

    /// <summary>How many times the editor has drawn its ground: each has the compositor draw the whole editor again, every
    /// row's text over it.</summary>
    public long GroundsDrawn { get; private set; }

    /// <summary>The editor's own drawing: the ground under the text and the gutter's. The rows draw themselves over it
    /// (<see cref="PrepareFrame"/>), so this is drawn again only for a change, never for a scroll.</summary>
    public override void Render(DrawingContext context)
    {
        GroundsDrawn++;
        Size size = Bounds.Size;
        context.FillRectangle(palette.Background, new Rect(size));
        context.FillRectangle(palette.Gutter, new Rect(0, 0, GutterWidth, size.Height));
    }

    private bool NoneSelected()
    {
        IReadOnlyList<Selection> items = selections.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (!items[i].IsEmpty)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The first selection that ends at or after an offset; selections never overlap, so their ends rise with
    /// their starts.</summary>
    private int FirstSelectionEndingFrom(int offset) => Sorted.FirstAtOrAfter(selections.Items, static s => s.End, offset);

    /// <summary>The first caret at or after an offset; carets of selections that never overlap rise in order too.</summary>
    private int FirstCaretFrom(int offset) => Sorted.FirstAtOrAfter(selections.Items, static s => s.Caret, offset);

    /// <summary>The lines with a caret on them on screen, found again for each frame.</summary>
    private readonly HashSet<int> caretLines = [];

    /// <summary>The lines with a caret on them between two offsets: those on screen, a caret after a placeholder on its line;
    /// in visual mode its cursors' lines, where its selections end past them.</summary>
    private HashSet<int> CaretLines(TextSnapshot text, int start, int end)
    {
        HashSet<int> lines = caretLines;
        lines.Clear();
        IReadOnlyList<int> cursors = VisualCursors;
        if (cursors.Count > 0)
        {
            foreach (int cursor in cursors)
            {
                if (cursor >= start && cursor <= end)
                {
                    AddCaretLine(text, cursor);
                }
            }
            return lines;
        }
        IReadOnlyList<Selection> items = selections.Items;
        for (int i = FirstCaretFrom(start); i < items.Count && items[i].Caret <= end; i++)
        {
            AddCaretLine(text, items[i].Caret);
        }
        return lines;
    }

    /// <summary>Whether the frame shown marks a line as a caret's, its number and its ground.</summary>
    internal bool ShowsCaretLine(int line) => caretLines.Contains(line);

    private void AddCaretLine(TextSnapshot text, int caret)
    {
        int line = text.GetLineFromOffset(caret);
        caretLines.Add(IsHidden(line) && FoldBefore(text, caret) is int shown ? shown : line);
    }

    /// <summary>The shapes a caret is drawn in: a bar before its character, a block over it, a line under it.</summary>
    internal enum CaretShape
    {
        Bar,
        Block,
        Underline,
    }

    /// <summary>The shape the last frame drew the carets in.</summary>
    internal CaretShape CaretDrawn { get; private set; }

    /// <summary>How many times the overlay, the carets' layer, has been drawn.</summary>
    internal long OverlaysDrawn { get; private set; }

    /// <summary>The shape an empty caret takes, as Neovim's default 'guicursor' gives Vim's modes: a block in normal and
    /// visual mode, an underline in replace mode and while an operator waits for its motion, a bar in insert mode;
    /// overwrite's block with Vim mode off.</summary>
    private CaretShape ShapeNow => vim switch
    {
        null => overwrite ? CaretShape.Block : CaretShape.Bar,
        { Mode: VimMode.Replace } or { Mode: VimMode.Normal, AwaitsMotion: true } => CaretShape.Underline,
        { Mode: VimMode.Insert } => CaretShape.Bar,
        _ => CaretShape.Block,
    };

    /// <summary>The carets on rows <paramref name="first"/> to <paramref name="last"/>, each on the row it stands on.</summary>
    private void DrawCarets(DrawingContext context, TextSnapshot text, int start, int end, int first, int last, double left)
    {
        IReadOnlyList<Selection> items = selections.Items;
        IReadOnlyList<int> cursors = VisualCursors;
        CaretDrawn = cursors.Count > 0 ? CaretShape.Block : ShapeNow;
        if (cursors.Count > 0)
        {
            // Visual mode's cursors are blocks inside what it selects, as normal mode's caret is.
            foreach (int cursor in cursors)
            {
                (int cursorRow, double cursorX) = CaretPlace(text, cursor);
                if (cursor >= start && cursor <= end && cursorRow >= first && cursorRow <= last)
                {
                    DrawCellCaret(context, text, cursor, cursorRow, cursorX, (cursorRow * metrics.LineHeight) - scroll.Y, left, CaretShape.Block);
                }
            }
            return;
        }
        for (int i = FirstCaretFrom(start); i < items.Count && items[i].Caret <= end; i++)
        {
            (int row, double x) = CaretPlace(text, items[i].Caret);
            if (row < first || row > last)
            {
                continue;
            }
            double y = (row * metrics.LineHeight) - scroll.Y;
            if (CaretDrawn != CaretShape.Bar && items[i].IsEmpty)
            {
                DrawCellCaret(context, text, items[i].Caret, row, x, y, left, CaretDrawn);
                continue;
            }
            context.FillRectangle(palette.Caret, new Rect(Math.Round(left + x), y, CaretWidth, metrics.LineHeight));
        }
    }

    private void DrawSelections(DrawingContext context, LineView view, Gap[] gaps, double left, double y, double width, bool focused)
    {
        RowSpan span = view.Span;
        IBrush brush = focused ? palette.Selection : palette.SelectionInactive;
        IReadOnlyList<Selection> items = selections.Items;
        for (int i = FirstSelectionEndingFrom(span.Start); i < items.Count && items[i].Start < span.EndIncludingBreak; i++)
        {
            Selection s = items[i];
            // One starting at the next line's start covers none of this line, its break included.
            if (s.IsEmpty || (s.End == span.Start && span.Length > 0))
            {
                continue;
            }
            // A selection that runs on through the line break fills to the edge.
            foreach ((double x1, double x2) in Across(view, gaps, left, s.Start, s.End, s.End > span.End ? width : null))
            {
                if (x2 > x1)
                {
                    context.FillRectangle(brush, new Rect(x1, y, x2 - x1, metrics.LineHeight));
                }
            }
        }
    }

    private void DrawHighlights(DrawingContext context, LineView view, Gap[] gaps, double left, double y)
    {
        RowSpan span = view.Span;
        IReadOnlyList<TextRange> ranges = Highlights;
        for (int i = Sorted.FirstAfter(ranges, static r => r.End, span.Start); i < ranges.Count && ranges[i].Start <= span.End; i++)
        {
            foreach ((double x1, double x2) in Across(view, gaps, left, ranges[i].Start, ranges[i].End))
            {
                if (x2 <= x1)
                {
                    continue;
                }
                FindMarks.Draw(context, new Rect(x1, y + 1, x2 - x1, metrics.LineHeight - 2), i == CurrentHighlight, palette.SearchMatch, palette.SearchCurrent,
                    palette.PenOf(palette.Caret, 1));
            }
        }
    }

    /// <summary>A row's whitespace: a dot in the middle of each space and an arrow across each tab, in their own
    /// colour. Only the columns on screen of a long line are read.</summary>
    private void DrawWhitespace(DrawingContext context, TextSnapshot text, LineView view, Gap[] gaps, double left, double y)
    {
        RowSpan span = view.Span;
        int from = 0;
        int to = span.Length;
        if (view.Long is not null)
        {
            from = view.From;
            to = view.To;
        }
        if (to <= from)
        {
            return;
        }
        char[] buffer = System.Buffers.ArrayPool<char>.Shared.Rent(to - from);
        try
        {
            text.CopyTo(span.Start + from, buffer.AsSpan(0, to - from));
            // On the pixel grid, so a dot and an arrow's shaft are drawn crisp in their colour.
            double middle = Math.Floor(y + (metrics.LineHeight / 2));
            double dot = Math.Max(2, Math.Round(metrics.FontSize / 7));
            IPen? arrow = null;
            for (int i = 0; i < to - from; i++)
            {
                char c = buffer[i];
                if (c is not (' ' or '\t' or ' ' or '　'))
                {
                    continue;
                }
                int column = from + i;
                double x1 = left + XWith(view, gaps, column);
                double x2 = left + XWith(view, gaps, column + 1, afterHints: false);
                if (c != '\t')
                {
                    context.FillRectangle(palette.Whitespace, new Rect(Math.Round(((x1 + x2) / 2) - (dot / 2)), middle - Math.Floor(dot / 2), dot, dot));
                    continue;
                }
                arrow ??= palette.PenOf(palette.Whitespace, 1);
                double shaft = middle + 0.5;
                double tail = x1 + (metrics.CharWidth * 0.3);
                double head = Math.Max(tail + 2, x2 - (metrics.CharWidth * 0.3));
                double barb = Math.Min(3, metrics.CharWidth * 0.35);
                ShapeKey key = new(ShapeKind.Tab, head - tail, barb, 0, 0);
                if (!shapes.TryGet(key, out StreamGeometry? shape))
                {
                    shape = shapes.Add(key, new StreamGeometry());
                    using StreamGeometryContext path = shape.Open();
                    path.BeginFigure(new Point(0, 0), false);
                    path.LineTo(new Point(head - tail, 0));
                    path.EndFigure(false);
                    path.BeginFigure(new Point(head - tail - barb, -barb), false);
                    path.LineTo(new Point(head - tail, 0));
                    path.LineTo(new Point(head - tail - barb, barb));
                    path.EndFigure(false);
                }
                DrawShape(context, null, arrow, shape, tail, shaft);
            }
        }
        finally
        {
            System.Buffers.ArrayPool<char>.Shared.Return(buffer);
        }
    }

    /// <summary>The soft-wrap sign after a row its line goes on from: a small return arrow, in its own colour.</summary>
    private void DrawWrapSign(DrawingContext context, double x, double y)
    {
        double size = Math.Max(4, Math.Round(metrics.CharWidth * 0.7));
        double left = x + (metrics.CharWidth * 0.4);
        double top = y + ((metrics.LineHeight - size) / 2);
        double barb = Math.Max(2, size / 3);
        ShapeKey key = new(ShapeKind.Wrap, size, barb, 0, 0);
        if (!shapes.TryGet(key, out StreamGeometry? sign))
        {
            sign = shapes.Add(key, new StreamGeometry());
            using StreamGeometryContext path = sign.Open();
            path.BeginFigure(new Point(size, 0), false);
            path.LineTo(new Point(size, size));
            path.LineTo(new Point(0, size));
            path.EndFigure(false);
            path.BeginFigure(new Point(barb, size - barb), false);
            path.LineTo(new Point(0, size));
            path.LineTo(new Point(barb, size + barb));
            path.EndFigure(false);
        }
        DrawShape(context, null, palette.PenOf(palette.SoftWrapSign, 1), sign, left, top);
    }

    /// <summary>The ranges the document's owner fades (<see cref="DocumentDecorations.Faded"/>), drawn as unnecessary code is:
    /// the background laid over them, half see-through.</summary>
    private void DrawFaded(DrawingContext context, LineView view, Gap[] gaps, double left, double y)
    {
        RowSpan span = view.Span;
        foreach (TextRange range in decorations.Faded)
        {
            if (range.Start > span.End || (!span.IsLast && range.Start == span.End))
            {
                break;
            }
            if (range.End <= span.Start)
            {
                continue;
            }
            foreach ((double x1, double x2) in Across(view, gaps, left, range.Start, range.End))
            {
                context.FillRectangle(palette.Faded, new Rect(x1, y, Math.Max(0, x2 - x1), metrics.LineHeight));
            }
        }
    }

    /// <summary>The line under an error, a warning or a suggestion, each its own shape as well as its colour
    /// (<see cref="Underlines"/>), on a line one reaches from the lines above from the line's code on, never through its
    /// indent; unnecessary code is faded by laying the background over it, half see-through, and so is a marker's own
    /// <see cref="Marker.Faded"/> text under its line. Every fade is laid first, then the lines from the severest down, each
    /// where no severer one is drawn, so where several mark the same code its severest reads whole, whichever came last.</summary>
    private void DrawMarkers(DrawingContext context, TextSnapshot text, LineView view, Gap[] gaps, double left, double y, double clipLeft, double clipRight)
    {
        RowSpan span = view.Span;
        MarkerList markers = decorations.Markers;
        rowMarks.Clear();
        for (int i = markers.FirstReaching(span.Start); i < markers.Count; i++)
        {
            Marker marker = markers[i];
            // One starting where a row wraps is the next row's.
            if (marker.Range.Start > span.End || (!span.IsLast && marker.Range.Start == span.End))
            {
                break;
            }
            if (marker.Range.End < span.Start)
            {
                continue;
            }
            int from = Math.Max(marker.Range.Start, span.Start) - span.Start;
            int to = Math.Min(marker.Range.End, span.End) - span.Start;
            if (marker.Range.Start < span.Start && span.Row == 0)
            {
                int code = TextNavigation.IndentEnd(text, text.GetLine(span.Line)) - span.Start;
                if (code >= to)
                {
                    // A line it reaches only in its indent, or a blank one, has nothing of it to underline.
                    continue;
                }
                from = code;
            }
            rowMarks.Add((marker.Kind, marker.Kind == MarkerKind.Unnecessary || marker.Faded, span.Start + from, span.Start + to));
        }
        foreach ((_, bool fades, int start, int end) in rowMarks)
        {
            if (fades)
            {
                ReadOnlySpan<(double From, double To)> boxes = Across(view, gaps, left, start, end);
                foreach ((double x1, double right) in boxes)
                {
                    context.FillRectangle(palette.Faded, new Rect(x1, y, MarkedEnd(boxes.Length, x1, right) - x1, metrics.LineHeight));
                }
            }
        }
        underlined.Clear();
        foreach (MarkerKind kind in (ReadOnlySpan<MarkerKind>)[MarkerKind.Error, MarkerKind.Warning, MarkerKind.Info])
        {
            int severer = underlined.Count;
            IBrush brush = kind switch
            {
                MarkerKind.Error => palette.Error,
                MarkerKind.Warning => palette.Warning,
                _ => palette.Info,
            };
            foreach ((MarkerKind marked, _, int start, int end) in rowMarks)
            {
                if (marked != kind)
                {
                    continue;
                }
                ReadOnlySpan<(double From, double To)> boxes = Across(view, gaps, left, start, end);
                foreach ((double x1, double right) in boxes)
                {
                    double x2 = MarkedEnd(boxes.Length, x1, right);
                    DrawUnderlineBeside(context, Underlines.Of(kind), brush, x1, x2, severer, y + metrics.LineHeight - 3, clipLeft, clipRight);
                    underlined.Add((x1, x2));
                }
            }
        }
    }

    /// <summary>The markers on the row being drawn: each one's kind, whether it fades its text, and its stretch of the text.</summary>
    private readonly List<(MarkerKind Kind, bool Fades, int Start, int End)> rowMarks = [];

    /// <summary>The stretches of the row being drawn already underlined, by a severer marker first.</summary>
    private readonly List<(double From, double To)> underlined = [];

    /// <summary>The pieces of an underline left to draw beside those severer ones already drawn.</summary>
    private readonly List<(double From, double To)> pieces = [];

    /// <summary>Where a marker's box ends: a zero-width one alone (a missing semicolon) a character on, so it still has
    /// something to see.</summary>
    private double MarkedEnd(int boxes, double x1, double x2) => boxes == 1 && x2 - x1 < metrics.CharWidth / 2 ? x1 + metrics.CharWidth : x2;

    /// <summary>An underline from x1 to x2, drawn where none of the first <paramref name="severer"/> stretches underlined on
    /// the row already is.</summary>
    private void DrawUnderlineBeside(DrawingContext context, Underline shape, IBrush brush, double x1, double x2, int severer, double y, double clipLeft, double clipRight)
    {
        pieces.Clear();
        pieces.Add((x1, x2));
        for (int i = 0; i < severer; i++)
        {
            (double from, double to) = underlined[i];
            for (int at = pieces.Count - 1; at >= 0; at--)
            {
                (double start, double end) = pieces[at];
                if (to <= start || from >= end)
                {
                    continue;
                }
                pieces.RemoveAt(at);
                if (from > start)
                {
                    pieces.Add((start, from));
                }
                if (to < end)
                {
                    pieces.Add((to, end));
                }
            }
        }
        foreach ((double start, double end) in pieces)
        {
            DrawUnderline(context, shape, brush, start, end, y, clipLeft, clipRight);
        }
    }

    /// <summary>A line's annotations after its code, a few spaces on, each in its look; after a fold's chip, a space on, as
    /// what the fold hides is said beside it (a stack trace's folded frames).</summary>
    private void DrawAnnotations(DrawingContext context, LineOrdered<LineAnnotation> annotations, int from, int to, double x, double y, RowSlot slot, bool afterChip)
    {
        x += metrics.CharWidth * (afterChip ? 1 : 3);
        for (int i = from; i < to; i++)
        {
            LineAnnotation annotation = annotations[i];
            bool ground = annotation.Look == LineAnnotationLook.ErrorOnGround;
            bool chip = annotation.Look is LineAnnotationLook.Chip or LineAnnotationLook.ErrorChip;
            TextLine text = AnnotationLabel(annotation);
            double top = y + (metrics.LineHeight - text.Height) / 2;
            if (ground)
            {
                context.FillRectangle(palette.ErrorGround, new Rect(x - metrics.CharWidth / 2, y + 1, text.WidthIncludingTrailingWhitespace + metrics.CharWidth, metrics.LineHeight - 2), ChipRadius);
            }
            else if (chip)
            {
                DrawChip(context, x - metrics.CharWidth / 2, text.WidthIncludingTrailingWhitespace + metrics.CharWidth, y);
            }
            text.Draw(context, new Point(x, top));
            slot.Annotations.Add((annotation, new Rect(x - metrics.CharWidth / 2, (slot.Row * metrics.LineHeight) + y, text.WidthIncludingTrailingWhitespace + metrics.CharWidth, metrics.LineHeight)));
            x += text.WidthIncludingTrailingWhitespace + metrics.CharWidth * 2;
        }
    }

    /// <summary>The chip words beside the code stand on (an inlay hint, a folded region's placeholder, an annotation of the
    /// chip's look), one shape for each: from <paramref name="left"/>, <paramref name="width"/> wide, within the row whose
    /// top is <paramref name="y"/>. Its box, which a click on it is read against.</summary>
    private Rect DrawChip(DrawingContext context, double left, double width, double y)
    {
        Rect chip = new(left, y + ChipInset, width, metrics.LineHeight - (2 * ChipInset));
        context.FillRectangle(palette.InlayHintBack, chip, ChipRadius);
        return chip;
    }

    /// <summary>How far a chip stands in from its row's top and bottom.</summary>
    private const double ChipInset = 2;

    /// <summary>How round a chip's corners are, and those of a ground drawn under words beside the code.</summary>
    private const float ChipRadius = 3;

    /// <summary>An annotation's words, formatted in its look: a chip's upright in a folded placeholder's colour (an error
    /// chip's in the error colour), an error's and a changed value's in their own.</summary>
    private TextLine AnnotationLabel(LineAnnotation annotation)
    {
        bool chip = annotation.Look == LineAnnotationLook.Chip;
        bool errorChip = annotation.Look == LineAnnotationLook.ErrorChip;
        bool error = annotation.Look is LineAnnotationLook.ErrorOnGround or LineAnnotationLook.Error;
        bool changed = annotation.Look == LineAnnotationLook.Changed;
        int style = chip ? -8 : errorChip ? -9 : error ? -4 : changed ? -5 : -3;
        string said = annotation.Text.Shown;
        return labels.TryGet((said, style), out TextLine? text)
            ? text
            : labels.Add((said, style), Format(said, [], chip ? RunWith(palette.Annotation) : errorChip ? RunWith(palette.Error) : error ? annotationRuns.Error
                : changed ? annotationRuns.Changed : annotationRuns.Value));
    }

    /// <summary>An underline from x1 to x2 in its shape, drawn only where it can be seen: whole repeats of its pattern off
    /// either edge are left out, so one under a line of a million characters costs the screen's width. Made at the origin
    /// for its length and placed there, so a scroll draws again the underlines it moved without making them.</summary>
    private void DrawUnderline(DrawingContext context, Underline shape, IBrush brush, double x1, double x2, double y, double clipLeft, double clipRight)
    {
        double period = Underlines.Period(shape);
        double skipped = Math.Floor((clipLeft - period - x1) / period);
        if (skipped > 0)
        {
            x1 += skipped * period;
        }
        x2 = Math.Min(x2, clipRight + period);
        if (x2 <= x1)
        {
            return;
        }
        double length = x2 - x1;
        ShapeKey key = new(ShapeKind.Underline, length, (int)shape, 0, 0);
        if (!shapes.TryGet(key, out StreamGeometry? line))
        {
            line = shapes.Add(key, new StreamGeometry());
            using StreamGeometryContext path = line.Open();
            Underlines.Trace(path, shape, length);
        }
        DrawShape(context, null, palette.PenOf(brush, 1), line, x1, y);
    }

    /// <summary>A shape made at the origin, drawn with its origin at a point: the text's and the gutter columns' alike.</summary>
    internal static void DrawShape(DrawingContext context, IBrush? brush, IPen? pen, StreamGeometry shape, double x, double y)
    {
        using (context.PushTransform(Matrix.CreateTranslation(x, y)))
        {
            context.DrawGeometry(brush, pen, shape);
        }
    }

    /// <summary>The shapes drawn (squiggles, tabs' arrows, wrap signs, fold chevrons), by what they are and how large.</summary>
    private readonly FrameKept<ShapeKey, StreamGeometry> shapes = new();

    /// <summary>How many shapes (squiggles, tabs' arrows, wrap signs, fold chevrons, the gutter columns' marks) the editor
    /// has made to draw: what a frame that moved none should leave as it was.</summary>
    public long ShapesMade => shapes.Made + (gutterFrame?.ShapesMade ?? 0);

    /// <summary>What a shape the editor draws is: its kind and the numbers that place and size it.</summary>
    private readonly record struct ShapeKey(ShapeKind Kind, double A, double B, double C, double D);

    private enum ShapeKind
    {
        Underline,
        Tab,
        Wrap,
        Open,
        Folded,
    }

    /// <summary>The text's I-beam and a link's hand, made once.</summary>
    private static Cursor? ibeam;
    private static Cursor? hand;

    private static Cursor IbeamCursor => ibeam ??= new Cursor(StandardCursorType.Ibeam);

    private static Cursor HandCursor => hand ??= new Cursor(StandardCursorType.Hand);

    /// <summary>A diff side's tint for each line from <paramref name="first"/> to <paramref name="last"/> inside a change,
    /// the first change's that holds it.</summary>
    private Dictionary<int, IBrush> ChangeTints(int first, int last)
    {
        Dictionary<int, IBrush> tints = changeTints;
        tints.Clear();
        LineOrdered<ChangeMark> changes = decorations.ChangesByLine;
        for (int i = changes.From(first); i < changes.Count && changes.LineOf(i) <= last; i++)
        {
            ChangeMark change = changes[i];
            IBrush brush = change.Kind switch
            {
                ChangeMarkKind.Added => palette.DiffAdded,
                ChangeMarkKind.Deleted => palette.DiffDeleted,
                ChangeMarkKind.Conflict => palette.DiffConflict,
                _ => palette.DiffModified,
            };
            for (int line = Math.Max(first, change.Line); line <= Math.Min(last, change.Line + change.Count - 1); line++)
            {
                tints.TryAdd(line, brush);
            }
        }
        return tints;
    }

    /// <summary>The changed words on a row, over its line's tint and behind its text; changes never overlap, so their ends
    /// rise with their starts and the first on the row is found by halving.</summary>
    private void DrawInlineChanges(DrawingContext context, LineView view, Gap[] gaps, double left, double y)
    {
        IReadOnlyList<InlineChange> changes = InlineChanges;
        if (changes.Count == 0)
        {
            return;
        }
        RowSpan span = view.Span;
        for (int i = Sorted.FirstAfter(changes, static c => c.Range.End, span.Start); i < changes.Count && changes[i].Range.Start < span.End; i++)
        {
            IBrush brush = changes[i].Kind switch
            {
                ChangeMarkKind.Added => palette.WordAdded,
                ChangeMarkKind.Deleted => palette.WordDeleted,
                ChangeMarkKind.Conflict => palette.WordConflict,
                _ => palette.WordModified,
            };
            FillRange(context, view, gaps, left, y, changes[i].Range, brush);
        }
    }

    /// <summary>A diff side's rule where the other side has lines this one has none of.</summary>
    private void DrawChangeRules(DrawingContext context, int first, int last, double gutter, double width)
    {
        LineOrdered<ChangeMark> changes = decorations.ChangesByLine;
        for (int i = changes.From(first); i < changes.Count && changes.LineOf(i) <= last + 1; i++)
        {
            ChangeMark change = changes[i];
            if (change.Count == 0 && change.Line >= first && change.Line <= last + 1)
            {
                IBrush brush = change.Kind switch
                {
                    ChangeMarkKind.Added => palette.ChangeAdded,
                    ChangeMarkKind.Deleted => palette.ChangeDeleted,
                    ChangeMarkKind.Conflict => palette.ChangeConflict,
                    _ => palette.ChangeModified,
                };
                context.FillRectangle(brush, new Rect(gutter, TopOf(change.Line) - scroll.Y - 1, width - gutter, 2));
            }
        }
    }

    /// <summary>The font and colour a token kind is drawn in, made once per theme; kinds drawn alike share theirs, by which
    /// neighbouring runs of one look on a line are formatted and drawn as one (<see cref="ColouredRuns"/>).</summary>
    private TextRunProperties Run(TokenKind kind)
    {
        if (!rainbowBraces && kind is TokenKind.Brace1 or TokenKind.Brace2 or TokenKind.Brace3 or TokenKind.Brace4 or TokenKind.Brace5 or TokenKind.Brace6)
        {
            kind = TokenKind.Text;
        }
        if (!runProperties.TryGetValue(kind, out TextRunProperties? props))
        {
            if (TextLooks.TryGet(kind, out TextLook own))
            {
                return runProperties[kind] = OwnRun(own);
            }
            IBrush brush = palette.Syntax(kind);
            SyntaxStyle? style = palette.Style(TokenKinds.StyledAs(kind));
            int set = style is not null ? 0 : kind switch
            {
                TokenKind.UserInput or TokenKind.Italic => 1,
                TokenKind.Heading or TokenKind.Bold => 2,
                _ => 0,
            };
            if (!runLooks.TryGetValue((brush, style, set), out props))
            {
                runLooks[(brush, style, set)] = props = style is { } styled ? StyledRunWith(brush, styled) : set switch
                {
                    1 => ItalicRunWith(brush),
                    2 => BoldRunWith(brush),
                    _ => RunWith(brush),
                };
            }
            runProperties[kind] = props;
        }
        return props;
    }

    /// <summary>A look a highlighter gave (<see cref="TextLooks"/>): its colours the theme's tokens' or its own, the text's
    /// where it gives none, its ground drawn behind the text.</summary>
    private GenericTextRunProperties OwnRun(TextLook look)
    {
        IBrush fore = Brush(look.Fore) ?? palette.Text;
        if (look.Opacity < 1 && fore is ISolidColorBrush solid)
        {
            fore = new ImmutableSolidColorBrush(solid.Color, solid.Opacity * look.Opacity);
        }
        TextDecorationCollection? lines = null;
        if (look.Style.HasFlag(LookStyle.Underline))
        {
            (lines ??= []).AddRange(TextDecorations.Underline);
        }
        if (look.Style.HasFlag(LookStyle.Strike))
        {
            (lines ??= []).AddRange(TextDecorations.Strikethrough);
        }
        Typeface face = new(FontFamily, look.Style.HasFlag(LookStyle.Italic) ? FontStyle.Italic : FontStyle.Normal,
            look.Style.HasFlag(LookStyle.Bold) ? FontWeight.Bold : FontWeight.Normal);
        return new GenericTextRunProperties(face, FontSize, textDecorations: lines, foregroundBrush: fore, backgroundBrush: Brush(look.Back),
            fontFeatures: ligatures ? null : NoLigatures);

        IBrush? Brush(LookColour colour) =>
            colour.Token is { } token ? Tokens.Find(this, token)?.ToImmutable()
            : colour.Argb != 0 ? new ImmutableSolidColorBrush(Color.FromUInt32(colour.Argb))
            : null;
    }

    /// <summary>The run properties made for each look: a brush, the theme's style or none, and the kind's own (plain, italic, bold).</summary>
    private readonly Dictionary<(IBrush Brush, SyntaxStyle? Style, int Set), TextRunProperties> runLooks = [];

    private static readonly FontFeatureCollection NoLigatures =
        [new FontFeature { Tag = "calt", Value = 0 }, new FontFeature { Tag = "liga", Value = 0 }];

    private GenericTextRunProperties RunWith(IBrush brush) =>
        new(Typeface, FontSize, foregroundBrush: brush, fontFeatures: ligatures ? null : NoLigatures);

    private GenericTextRunProperties ItalicRunWith(IBrush brush) =>
        new(new Typeface(FontFamily, FontStyle.Italic), FontSize, foregroundBrush: brush, fontFeatures: ligatures ? null : NoLigatures);

    private GenericTextRunProperties BoldRunWith(IBrush brush) =>
        new(new Typeface(FontFamily, FontStyle.Normal, FontWeight.Bold), FontSize, foregroundBrush: brush, fontFeatures: ligatures ? null : NoLigatures);

    /// <summary>A kind the scheme gives a style of its own (JetBrains Mono's bold and italic keep its columns).</summary>
    private GenericTextRunProperties StyledRunWith(IBrush brush, SyntaxStyle style) =>
        new(new Typeface(FontFamily, style.HasFlag(SyntaxStyle.Italic) ? FontStyle.Italic : FontStyle.Normal,
            style.HasFlag(SyntaxStyle.Bold) ? FontWeight.Bold : FontWeight.Normal), FontSize, foregroundBrush: brush, fontFeatures: ligatures ? null : NoLigatures);

    /// <summary>How a kind's text is set beside its colour, from the theme's <c>Passenger.SyntaxStyle.{Kind}</c>: "Bold",
    /// "Italic" or "Bold Italic".</summary>
    [Flags]
    private enum SyntaxStyle
    {
        Bold = 1,
        Italic = 2,
    }


    /// <summary>Every brush the editor paints with, from the look in force's <c>Passenger.Editor.*</c>,
    /// <c>Passenger.Syntax.*</c> and other tokens, never a colour of its own, so the look always draws the editor (a
    /// token the theme left out draws nothing), each taken as an immutable brush. Read again as the editor joins a
    /// window.</summary>
    private sealed class Palette
    {
        private static readonly IBrush None = Brushes.Transparent;
        private readonly Dictionary<TokenKind, IBrush> syntax = [];
        private readonly Dictionary<TokenKind, SyntaxStyle> styles = [];
        private readonly Dictionary<(IBrush Brush, double Thickness), IPen> pens = [];

        /// <summary>Each level's quiet guide, and the brackets' brush it was made from.</summary>
        private readonly IBrush?[] quietLevels = new IBrush?[BraceLevels.Most];
        private readonly IBrush?[] quietOf = new IBrush?[BraceLevels.Most];

        /// <summary>Every resource the palette was read from, in order, to tell a theme's change from none.</summary>
        private List<object?> found = [];

        public static Palette Default { get; } = new();

        public IBrush Background { get; private init; } = None;
        public IBrush Gutter { get; private init; } = None;
        public IBrush Text { get; private init; } = None;
        public IBrush LineNumber { get; private init; } = None;
        public IBrush LineNumberCurrent { get; private init; } = None;
        public IBrush CurrentLine { get; private init; } = None;
        public IBrush Selection { get; private init; } = None;
        public IBrush SelectionInactive { get; private init; } = None;
        public IBrush Caret { get; private init; } = None;

        /// <summary>Normal mode's block caret: the caret's colour, faded so the character under it shows through.</summary>
        public IBrush BlockCaret { get; private init; } = None;
        public IBrush Preedit { get; private init; } = None;
        public IBrush SearchMatch { get; private init; } = None;
        public IBrush Error { get; private init; } = None;
        public IBrush Warning { get; private init; } = None;
        public IBrush Info { get; private init; } = None;
        public IBrush Faded { get; private init; } = None;
        public IBrush SearchCurrent { get; private init; } = None;
        public IBrush Annotation { get; private init; } = None;

        /// <summary>A value after a line that changed since it was last shown.</summary>
        public IBrush ChangedValue { get; private init; } = None;
        public IBrush Bookmark { get; private init; } = None;
        public IBrush DiffAdded { get; private init; } = None;
        public IBrush DiffModified { get; private init; } = None;
        public IBrush DiffDeleted { get; private init; } = None;
        public IBrush DiffConflict { get; private init; } = None;
        public IBrush WordAdded { get; private init; } = None;
        public IBrush WordModified { get; private init; } = None;
        public IBrush WordDeleted { get; private init; } = None;
        public IBrush WordConflict { get; private init; } = None;
        public IBrush ChangeAdded { get; private init; } = None;
        public IBrush ChangeModified { get; private init; } = None;
        public IBrush ChangeDeleted { get; private init; } = None;
        public IBrush ChangeConflict { get; private init; } = None;
        public IBrush ErrorGround { get; private init; } = None;
        public IBrush InlayHint { get; private init; } = None;
        public IBrush InlayHintBack { get; private init; } = None;
        public IBrush UsageRead { get; private init; } = None;
        public IBrush UsageWrite { get; private init; } = None;
        public IBrush UsageReadMark { get; private init; } = None;
        public IBrush UsageWriteMark { get; private init; } = None;
        public IBrush MatchedBrace { get; private init; } = None;
        public IBrush Whitespace { get; private init; } = None;
        public IBrush IndentGuide { get; private init; } = None;
        public IBrush ActiveIndentGuide { get; private init; } = None;
        public IBrush Ruler { get; private init; } = None;
        public IBrush SoftWrapSign { get; private init; } = None;
        public IBrush LinkUnderline { get; private init; } = None;
        public IBrush PopupBorder { get; private init; } = None;

        /// <summary>The code map's slider (the scroll bar's thumb), under the pointer, and its edge's line.</summary>
        public IBrush MapSlider { get; private init; } = None;
        public IBrush MapSliderHover { get; private init; } = None;
        public IBrush MapEdge { get; private init; } = None;

        /// <summary>The look's popup corners (the host's <c>Passenger.PopupRadius</c>), which the fold preview's card takes.</summary>
        public double PopupRadius { get; private init; } = 4;

        /// <summary>The room between the gutter and the text (the host's <c>Passenger.EditorTextPadding</c>).</summary>
        public double TextPadding { get; private init; } = 6;
        public IBrush SmartStepTarget { get; private init; } = None;
        public IBrush SmartStepChosen { get; private init; } = None;
        public IBrush SmartStepBorder { get; private init; } = None;

        public IBrush Syntax(TokenKind kind) => syntax.TryGetValue(kind, out IBrush? brush) ? brush : Text;

        /// <summary>A block's guide at a depth: its brackets' colour (<see cref="BraceLevels"/>), quieter but for the caret's
        /// block (<see cref="QuietGuide"/>), each made once.</summary>
        public IBrush Level(int depth, bool active)
        {
            int level = BraceLevels.Of(depth, BraceLevels.InForce);
            IBrush brush = Syntax(BraceLevels.Kinds[level]);
            if (active || brush is not ISolidColorBrush solid)
            {
                return brush;
            }
            if (quietLevels[level] is not { } quiet || !ReferenceEquals(quietOf[level], brush))
            {
                quietOf[level] = brush;
                quietLevels[level] = quiet = new ImmutableSolidColorBrush(solid.Color, solid.Opacity * QuietGuide);
            }
            return quiet;
        }

        /// <summary>A pen of a brush and a thickness, made once for each, immutable as a frame's drawing keeps it.</summary>
        public IPen PenOf(IBrush brush, double thickness)
        {
            if (!pens.TryGetValue((brush, thickness), out IPen? pen))
            {
                pens[(brush, thickness)] = pen = new ImmutablePen((IImmutableBrush)brush.ToImmutable(), thickness);
            }
            return pen;
        }

        /// <summary>The style the theme sets a kind in, or null for the kind's own.</summary>
        public SyntaxStyle? Style(TokenKind kind) => styles.TryGetValue(kind, out SyntaxStyle style) ? style : null;

        public static Palette From(Control control)
        {
            Palette defaults = Default;
            List<object?> found = [];
            Dictionary<IBrush, IBrush> fixedOf = new(ReferenceEqualityComparer.Instance);
            // Fixed, so drawing one adds no resource to a row's drawing to be tracked, and one brush stays one look.
            IBrush? F(string key)
            {
                IBrush? brush = Tokens.Find(control, key);
                found.Add(brush);
                if (brush is null)
                {
                    return null;
                }
                if (!fixedOf.TryGetValue(brush, out IBrush? still))
                {
                    fixedOf[brush] = still = brush.ToImmutable();
                }
                return still;
            }
            // Read first, so a guide a theme leaves out takes the colour it stands in.
            IBrush whitespace = F(TokenKeys.Editor_Whitespace) ?? defaults.Whitespace;
            IBrush lineNumber = F(TokenKeys.Editor_LineNumber) ?? defaults.LineNumber;
            Palette palette = new()
            {
                Background = F(TokenKeys.Editor_Background) ?? defaults.Background,
                Gutter = F(TokenKeys.Editor_Gutter) ?? defaults.Gutter,
                Text = F(TokenKeys.Editor_Text) ?? defaults.Text,
                LineNumber = lineNumber,
                LineNumberCurrent = F(TokenKeys.Editor_LineNumberCurrent) ?? defaults.LineNumberCurrent,
                CurrentLine = F(TokenKeys.Editor_CurrentLine) ?? defaults.CurrentLine,
                Selection = F(TokenKeys.Editor_Selection) ?? defaults.Selection,
                SelectionInactive = F(TokenKeys.Editor_SelectionInactive) ?? defaults.SelectionInactive,
                Caret = F(TokenKeys.Editor_Caret) ?? defaults.Caret,
                BlockCaret = Fade(F(TokenKeys.Editor_Caret), 0.35) ?? defaults.BlockCaret,
                Preedit = F(TokenKeys.Editor_Text) ?? defaults.Preedit,
                SearchMatch = F(TokenKeys.Editor_SearchMatch) ?? defaults.SearchMatch,
                Error = F(TokenKeys.Editor_Error) ?? defaults.Error,
                Warning = F(TokenKeys.Editor_Warning) ?? defaults.Warning,
                Info = F(TokenKeys.Editor_Info) ?? defaults.Info,
                Faded = Fade(F(TokenKeys.Editor_Background), 0.5) ?? defaults.Faded,
                SearchCurrent = F(TokenKeys.Editor_SearchCurrent) ?? defaults.SearchCurrent,
                Annotation = F(TokenKeys.Editor_InlineValue) ?? defaults.Annotation,
                ChangedValue = F(TokenKeys.Debug_Changed) ?? defaults.ChangedValue,
                Bookmark = F(TokenKeys.Editor_Bookmark) ?? defaults.Bookmark,
                DiffAdded = F(TokenKeys.Diff_Added) ?? defaults.DiffAdded,
                DiffModified = F(TokenKeys.Diff_Modified) ?? defaults.DiffModified,
                DiffDeleted = F(TokenKeys.Diff_Deleted) ?? defaults.DiffDeleted,
                DiffConflict = F(TokenKeys.Diff_Conflict) ?? defaults.DiffConflict,
                WordAdded = F(TokenKeys.Diff_AddedWord) ?? defaults.WordAdded,
                WordModified = F(TokenKeys.Diff_ModifiedWord) ?? defaults.WordModified,
                WordDeleted = F(TokenKeys.Diff_DeletedWord) ?? defaults.WordDeleted,
                WordConflict = F(TokenKeys.Diff_ConflictWord) ?? defaults.WordConflict,
                ChangeAdded = F(TokenKeys.Vcs_Added) ?? defaults.ChangeAdded,
                ChangeModified = F(TokenKeys.Vcs_Modified) ?? defaults.ChangeModified,
                ChangeDeleted = F(TokenKeys.Vcs_Deleted) ?? defaults.ChangeDeleted,
                ChangeConflict = F(TokenKeys.Vcs_Conflict) ?? defaults.ChangeConflict,
                ErrorGround = F(TokenKeys.Editor_ExceptionBack) ?? defaults.ErrorGround,
                InlayHint = F(TokenKeys.Editor_InlayHint) ?? defaults.InlayHint,
                InlayHintBack = F(TokenKeys.Editor_InlayHintBack) ?? defaults.InlayHintBack,
                UsageRead = F(TokenKeys.Editor_UsageRead) ?? defaults.UsageRead,
                UsageWrite = F(TokenKeys.Editor_UsageWrite) ?? defaults.UsageWrite,
                UsageReadMark = F(TokenKeys.Editor_UsageReadMark) ?? defaults.UsageReadMark,
                UsageWriteMark = F(TokenKeys.Editor_UsageWriteMark) ?? defaults.UsageWriteMark,
                MatchedBrace = F(TokenKeys.Editor_MatchedBrace) ?? defaults.MatchedBrace,
                Whitespace = OnAnyGround(whitespace, F(TokenKeys.Editor_Background) ?? defaults.Background),
                IndentGuide = F("Passenger." + IndentGuideToken) ?? whitespace,
                ActiveIndentGuide = F("Passenger." + ActiveIndentGuideToken) ?? lineNumber,
                Ruler = F("Passenger." + RulerToken) ?? whitespace,
                SoftWrapSign = F(TokenKeys.Editor_SoftWrapSign) ?? defaults.SoftWrapSign,
                LinkUnderline = F(TokenKeys.Editor_LinkUnderline) ?? defaults.LinkUnderline,
                PopupBorder = F(TokenKeys.Editor_PopupBorder) ?? defaults.PopupBorder,
                MapSlider = F(TokenKeys.ScrollThumb) ?? defaults.MapSlider,
                MapSliderHover = F(TokenKeys.ScrollThumbHover) ?? defaults.MapSliderHover,
                MapEdge = F(TokenKeys.Separator) ?? defaults.MapEdge,
                PopupRadius = control.TryFindResource(TokenKeys.PopupRadius, control.ActualThemeVariant, out object? radius) && radius is CornerRadius corners
                    ? corners.TopLeft : defaults.PopupRadius,
                TextPadding = control.TryFindResource(TokenKeys.EditorTextPadding, control.ActualThemeVariant, out object? padding) && padding is double room
                    ? room : defaults.TextPadding,
                SmartStepTarget = F(TokenKeys.Editor_SmartStepTarget) ?? defaults.SmartStepTarget,
                SmartStepChosen = F(TokenKeys.Editor_SmartStepChosen) ?? defaults.SmartStepChosen,
                SmartStepBorder = F(TokenKeys.Editor_SmartStepBorder) ?? defaults.SmartStepBorder,
            };
            foreach (TokenKind kind in Enum.GetValues<TokenKind>())
            {
                if (F($"Passenger.Syntax.{kind}") is { } brush)
                {
                    palette.syntax[kind] = brush;
                }
                object? set = control.TryFindResource($"Passenger.SyntaxStyle.{kind}", control.ActualThemeVariant, out object? style) ? style : null;
                found.Add(set);
                if (set is string named)
                {
                    palette.styles[kind] = (named.Contains("Bold", StringComparison.Ordinal) ? SyntaxStyle.Bold : 0)
                        | (named.Contains("Italic", StringComparison.Ordinal) ? SyntaxStyle.Italic : 0);
                }
            }
            found.Add(padding);
            palette.found = found;
            return palette;
        }

        /// <summary>Whether another palette was read from the very resources this one was, so nothing need be drawn again.</summary>
        public bool SameAs(Palette other) => found.SequenceEqual(other.found, ReferenceEqualityComparer.Instance);

        /// <summary>A colour chosen on the editor's background, for what is drawn on highlights and selections too.</summary>
        private static IBrush OnAnyGround(IBrush shown, IBrush background) => shown is ISolidColorBrush { Opacity: 1 } solid && background is ISolidColorBrush ground
            ? new SolidColorBrush(SeenThrough.Of(solid.Color, ground.Color)).ToImmutable() : shown;

        private static IBrush? Fade(IBrush? brush, double opacity) =>
            brush is ISolidColorBrush solid ? new SolidColorBrush(solid.Color, opacity).ToImmutable() : null;
    }
}
