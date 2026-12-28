using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The sticky lines: the headings of the blocks holding the first line in sight, pinned at the view's top once they
/// are scrolled out of it. They stand over rows of the view, so whatever brings a row into sight, turns a page or asks what
/// is in sight goes through the members here that know them: <see cref="StickyAt"/>, <see cref="TopShowing"/>,
/// <see cref="PageRows"/>, <see cref="ScrollDownKeeping"/>.</summary>
public sealed partial class CodeEditor
{
    public const int MostStickyLines = 5;

    private readonly StickyRows sticky;
    private int stickyLimit;

    /// <summary>The blocks of lines the frame last drawn read none of, as a jump asks what will be pinned over its place.</summary>
    private readonly GuidePage sought = new();

    /// <summary>Whether the caret's row stood clear of the sticky lines, as the last frame drawn showed it or a scroll brought
    /// it (<see cref="HoldClear"/>), and whether the view has been scrolled since.</summary>
    private bool caretSeen;
    private bool viewScrolled;

    /// <summary>The most sticky lines the editor pins, 0 for none; never more than a third of the view.</summary>
    public int StickyLineLimit
    {
        get => stickyLimit;
        set
        {
            int limit = Math.Clamp(value, 0, MostStickyLines);
            if (stickyLimit != limit)
            {
                stickyLimit = limit;
                RedrawChanged();
            }
        }
    }

    /// <summary>The lines pinned in the last frame drawn (from zero), outermost first.</summary>
    internal IReadOnlyList<int> StickyLines => sticky.Lines;

    /// <summary>How many rows may be pinned in the view as high as it is: a jump puts its place a third of the way down. A
    /// Markdown file has none, its preview led by the line at the view's top.</summary>
    private int StickyRoom => stickyLimit == 0 || guideReading is BlockReading.None or BlockReading.Fenced ? 0
        : Math.Clamp((int)(Viewport.Height / (3 * metrics.LineHeight)), 0, stickyLimit);

    /// <summary>How far down the view the sticky lines reach, where what is in sight begins.</summary>
    private double StickyHeight
    {
        get
        {
            Span<int> lines = stackalloc int[MostStickyLines];
            return StickyAt(scroll.Y, lines) * metrics.LineHeight;
        }
    }

    /// <summary>The row at a height of the rows, half a pixel's rounding left out.</summary>
    private int RowAtTop(double y) => (int)((y + 0.5) / metrics.LineHeight);

    /// <summary>How many rows are pinned in a view whose top is at <paramref name="y"/>, and their lines: the headings of the
    /// first line in sight below them, the fewest rows that hold them all, never over the text's last row.</summary>
    private int StickyAt(double y, Span<int> lines)
    {
        int first = RowAtTop(y);
        int room = Math.Min(StickyRoom, RowCount - 1 - first);
        if (room <= 0 || y <= 0)
        {
            return 0;
        }
        RowMap rows = Rows;
        int count = 0;
        for (int pinned = 0; pinned <= room; pinned++)
        {
            count = HeadingsOver(rows.LineOfRow(first + pinned).Line, lines[..room]);
            if (count <= pinned)
            {
                break;
            }
        }
        return count;
    }

    /// <summary>The headings of the blocks holding a line, outermost first: the member's, then as many of the innermost as
    /// there is room for.</summary>
    private int HeadingsOver(int line, Span<int> into)
    {
        TextSnapshot text = document.Snapshot;
        GuidePage page = guides;
        if (!page.IsOf(this) || page.PartOf(line) < 0)
        {
            page = sought;
            if (!page.IsOf(this) || page.PartOf(line) < 0)
            {
                page.Begin(this, levels: false);
                page.Include(line, Math.Min(text.LineCount - 1, line + GuideMargin));
                page.ReadParts();
            }
        }
        return page.Parts[page.PartOf(line)].Blocks.Headings(text, line, page.Tab, into, highlighter as IMemberTeller);
    }

    /// <summary>How far down the rows the view's top goes to show a row of a line right under what is then pinned, the rows
    /// above the line with its first.</summary>
    private double TopShowing(int row, int line)
    {
        Span<int> lines = stackalloc int[MostStickyLines];
        int above = Rows.RowOf(line) == row ? Rows.AboveOf(line) : 0;
        return Math.Max(0, row - above - HeadingsOver(line, lines[..StickyRoom])) * metrics.LineHeight;
    }

    /// <summary>How many rows a page down or up turns, so that <paramref name="kept"/> rows of the page left are in sight in
    /// the next, below the lines pinned there.</summary>
    private int PageRows(bool down, int kept)
    {
        int shown = Math.Max(1, (int)(Viewport.Height / metrics.LineHeight));
        Span<int> lines = stackalloc int[MostStickyLines];
        int pinned = 0;
        if (StickyRoom > 0)
        {
            int last = Math.Clamp(RowAtTop(scroll.Y) + shown - kept, 0, RowCount - 1);
            pinned = down ? HeadingsOver(Rows.LineOfRow(last).Line, lines[..StickyRoom]) : StickyAt(scroll.Y, lines);
        }
        return Math.Max(1, shown - kept - pinned);
    }

    /// <summary>Scrolls down by <paramref name="by"/>, or as far as leaves an offset's row in sight.</summary>
    public void ScrollDownKeeping(int offset, double by)
    {
        TextSnapshot text = document.Snapshot;
        double most = TopShowing(RowOfOffset(text, offset, LeansBack(offset)).Row, text.GetLineFromOffset(offset));
        ScrollTo(new Vector(scroll.X, Math.Min(scroll.Y + by, Math.Max(scroll.Y, most))));
        HoldClear(offset);
    }

    /// <summary>The next frame keeps the caret's line clear of what it pins, a scroll having brought it (or an offset on its
    /// line) into sight: blocks read from other lines, or folds come since, may pin more than the scroll counted.</summary>
    private void HoldClear(int offset)
    {
        TextSnapshot text = document.Snapshot;
        if (text.GetLineFromOffset(offset) == text.GetLineFromOffset(selections.Primary.Caret))
        {
            (caretSeen, viewScrolled) = (true, false);
        }
    }

    /// <summary>Pins the lines of the view as it stands. Whether more were pinned over the caret's line, which was in sight,
    /// with no scroll since (an edit opened a block, the language's folds came): the view then stands clear of them.</summary>
    private bool PlaceSticky()
    {
        Span<int> lines = stackalloc int[MostStickyLines];
        int count = StickyAt(scroll.Y, lines);
        sticky.Pin(lines[..count]);
        bool seen = caretSeen && !viewScrolled;
        viewScrolled = false;
        caretSeen = false;
        if (StickyRoom == 0)
        {
            return false;
        }
        TextSnapshot text = document.Snapshot;
        int caret = selections.Primary.Caret;
        int row = RowNear(text, caret, LeansBack(caret));
        int first = RowAtTop(scroll.Y);
        if (seen && row >= first && row < first + count)
        {
            ScrollTo(new Vector(scroll.X, TopShowing(row, text.GetLineFromOffset(caret))));
            return true;
        }
        caretSeen = row >= first + count && (row + 1) * metrics.LineHeight <= scroll.Y + Viewport.Height + 0.5;
        return false;
    }

    /// <summary>A pinned line pressed: the caret at its code, the line right under what stays pinned.</summary>
    private void GoToSticky(int line)
    {
        TextSnapshot text = document.Snapshot;
        if (line >= text.LineCount)
        {
            return;
        }
        Focus();
        CancelChoices();
        LineSpan span = text.GetLine(line);
        int from = selections.Primary.Caret;
        GoTo(new TextPosition(line, TextNavigation.IndentEnd(text, span) - span.Start));
        TellLeft(from);
        ScrollTo(new Vector(scroll.X, TopShowing(Rows.RowOf(line), line)));
        HoldClear(span.Start);
    }

    /// <summary>The pinned lines over the rows and what stands in the gutter beside them, which take the pointer from what they
    /// cover: each its number and its code from its indent, however far the text is scrolled sideways, laid out again only
    /// where its words, colours or number changed. Nothing here is read to a screen reader, whose text is the document's.</summary>
    private sealed class StickyRows(CodeEditor editor) : Control, ICustomHitTest
    {
        private readonly int[] lines = new int[MostStickyLines];
        private readonly Row[] rows = [.. Enumerable.Range(0, MostStickyLines).Select(_ => new Row())];
        private int count;
        private double gutter;
        private double width;
        private int over = -1;

        /// <summary>One pinned line as laid out: its words, their colours, and its number.</summary>
        private sealed class Row
        {
            public string Words = string.Empty;
            public LineRun[] Runs = [];
            public TextLine? Code;
            public TextLine? Number;
            public (int Value, bool From) Numbered = (-1, false);
        }

        public IReadOnlyList<int> Lines => new ArraySegment<int>(lines, 0, count);

        /// <summary>How far down the view the lines pinned in the last frame reach.</summary>
        public double Reach => count * editor.metrics.LineHeight;

        /// <summary>The line pinned at a point, null where none is.</summary>
        public int? LineAt(Point point) => HitTest(point) ? lines[Math.Min(count - 1, (int)(point.Y / editor.metrics.LineHeight))] : null;

        public bool HitTest(Point point) => point.Y >= 0 && point.Y < Reach && point.X >= 0 && point.X < Bounds.Width - editor.MapRoom;

        /// <summary>Pins lines, drawing again only where one, its words or its number changed.</summary>
        public void Pin(ReadOnlySpan<int> pinned)
        {
            double across = Math.Max(0, Bounds.Width - editor.MapRoom);
            bool changed = pinned.Length != count || gutter != editor.GutterWidth || width != across;
            (gutter, width) = (editor.GutterWidth, across);
            for (int i = 0; i < pinned.Length; i++)
            {
                bool another = i >= count || lines[i] != pinned[i];
                lines[i] = pinned[i];
                changed |= Lay(rows[i], pinned[i], colours: another) || another;
            }
            count = pinned.Length;
            if (changed)
            {
                InvalidateVisual();
            }
        }

        /// <summary>The highlighter's colours moved: a pinned line whose own did is laid out again, off screen as it is.</summary>
        public void Recolour()
        {
            bool changed = false;
            TextSnapshot text = editor.document.Snapshot;
            for (int i = 0; i < count && lines[i] < text.LineCount; i++)
            {
                // One an edit moved is laid out with the next frame, which finds it where it stands.
                changed |= Shows(rows[i], text, text.GetLine(lines[i])) && Lay(rows[i], lines[i], colours: true);
            }
            if (changed)
            {
                InvalidateVisual();
            }
        }

        /// <summary>Everything laid out again at the next frame: another look.</summary>
        public void Forget()
        {
            foreach (Row row in rows)
            {
                row.Code?.Dispose();
                row.Number?.Dispose();
                (row.Code, row.Number, row.Words) = (null, null, string.Empty);
            }
            InvalidateVisual();
        }

        /// <summary>Lays a row out for a line where its words, its colours (looked at only where <paramref name="colours"/>
        /// says they may be others) or its number are not those it shows; whether they were not.</summary>
        private bool Lay(Row row, int line, bool colours)
        {
            TextSnapshot text = editor.document.Snapshot;
            LineSpan span = text.GetLine(line);
            int length = Length(text, span);
            bool laid = false;
            bool same = Shows(row, text, span);
            if (!same || colours)
            {
                IReadOnlyList<SyntaxSpan> spans = editor.Colours(text, span.Start, length);
                int index = 0;
                if (!same || !SameRuns(spans, ref index, span.Start, span.Start + length, row.Runs))
                {
                    index = 0;
                    row.Words = same ? row.Words : text.GetText(span.Start, length);
                    row.Runs = Runs(spans, ref index, span.Start, span.Start + length);
                    row.Code?.Dispose();
                    row.Code = editor.Format(row.Words, row.Runs, null);
                    laid = true;
                }
            }
            (int Value, bool From) numbered = editor.NumberOf(line, editor.frameNumberedFrom);
            if (editor.ShowsNumbers && (row.Number is null || numbered != row.Numbered))
            {
                row.Numbered = numbered;
                row.Number?.Dispose();
                row.Number = editor.Format(numbered.Value.ToString(CultureInfo.InvariantCulture), [], editor.numberRuns.Other);
                laid = true;
            }
            return laid;
        }

        /// <summary>How much of a line is laid out: a long one no further than a formatted line goes.</summary>
        private static int Length(TextSnapshot text, LineSpan line) => line.Length <= LongLineLength ? line.Length
            : char.IsHighSurrogate(text[line.Start + LongLineLength - 1]) ? LongLineLength - 1 : LongLineLength;

        /// <summary>Whether a row shows a line's words as they are, read with nothing made.</summary>
        private static bool Shows(Row row, TextSnapshot text, LineSpan line)
        {
            (int start, int length, string words) = (line.Start, Length(text, line), row.Words);
            if (row.Code is null || length != words.Length)
            {
                return false;
            }
            Span<char> part = stackalloc char[256];
            for (int at = 0; at < length; at += part.Length)
            {
                Span<char> read = part[..Math.Min(part.Length, length - at)];
                text.CopyTo(start + at, read);
                if (!words.AsSpan(at, read.Length).SequenceEqual(read))
                {
                    return false;
                }
            }
            return true;
        }

        public override void Render(DrawingContext context)
        {
            if (count == 0)
            {
                return;
            }
            Palette palette = editor.palette;
            double line = editor.metrics.LineHeight;
            double height = Reach;
            context.FillRectangle(palette.Background, new Rect(0, 0, width, height));
            context.FillRectangle(palette.Gutter, new Rect(0, 0, gutter, height));
            for (int i = 0; i < count; i++)
            {
                Row row = rows[i];
                double y = i * line;
                if (i == over)
                {
                    context.FillRectangle(palette.CurrentLine, new Rect(0, y, width, line));
                }
                if (editor.ShowsNumbers && row.Number is { } number)
                {
                    number.Draw(context, new Point(editor.NumbersRight - number.WidthIncludingTrailingWhitespace, y + ((line - number.Height) / 2)));
                }
                if (row.Code is { } code)
                {
                    using (context.PushClip(new Rect(gutter, y, Math.Max(0, width - gutter), line)))
                    {
                        code.Draw(context, new Point(editor.TextLeft, y + ((line - code.Height) / 2)));
                    }
                }
            }
            context.FillRectangle(palette.MapEdge, new Rect(0, height - 1, width, 1));
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            Cursor = HandCursor;
            Over(RowOf(e));
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            Over(-1);
        }

        /// <summary>A press is the pinned line's, whichever button's: none reaches the text or the gutter's marks under it.</summary>
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            e.Handled = true;
            int row = RowOf(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && row >= 0 && row < count)
            {
                editor.GoToSticky(lines[row]);
            }
        }

        private int RowOf(PointerEventArgs e) => (int)(e.GetPosition(this).Y / editor.metrics.LineHeight);

        private void Over(int row)
        {
            if (row != over)
            {
                over = row;
                InvalidateVisual();
            }
        }
    }
}
