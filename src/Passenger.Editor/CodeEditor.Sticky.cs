using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

public sealed partial class CodeEditor
{
    private const int MostSticky = 5;
    private int stickyLimit;
    private StickyRows? sticky;

    /// <summary>Zero disables sticky lines. The host enables them only for views with a code language.</summary>
    public int StickyLineLimit
    {
        get => stickyLimit;
        set
        {
            int limit = Math.Clamp(value, 0, MostSticky);
            if (stickyLimit == limit)
            {
                return;
            }
            stickyLimit = limit;
            if (limit == 0 && sticky is { } old)
            {
                VisualChildren.Remove(old.Layer);
                sticky = null;
            }
            RedrawChanged();
        }
    }

    private sealed class StickyRows(CodeEditor editor)
    {
        public readonly Painted Layer = new(editor.DrawSticky);
        public readonly int[] Lines = new int[MostSticky];
        public int Count;
        public int Hidden;
        public TextSnapshot? Text;
        public int Colouring;
        public int First;
        public int HeaderEnd;
    }

    // Leave room for a jump, which puts its target a third of the way down the view.
    private int StickyCapacity => Math.Min(stickyLimit, Math.Max(0, (int)(Viewport.Height / (3 * LineHeight))));

    /// <summary>The first line in sight under so many pinned rows.</summary>
    private int LineUnder(int pinned)
    {
        // Half a pixel keeps a scroll to a row's very top from reading as the row above it.
        int row = (int)((scroll.Y + 0.5) / LineHeight) + pinned;
        return rowsShown[Math.Min(Sorted.FirstAtOrAfter(rowsShownAt, static at => at, row), rowsShown.Count - 1)].Line;
    }

    /// <summary>The rows pinned once a line stands right under them.</summary>
    private int PinnedOver(int line)
    {
        Span<int> lines = stackalloc int[MostSticky];
        return shownGuides.Text == document.Snapshot && shownGuides.At(line) is { } blocks
            ? blocks.Headers(line, lines[..StickyCapacity], out _) : StickyCapacity;
    }

    /// <summary>Pins the headers of the first line in sight under them, not of the line they cover: the fewest rows
    /// that hold every header of the line below them.</summary>
    private void RefreshSticky(TextSnapshot text, GuidePage? scopes)
    {
        if (stickyLimit == 0)
        {
            return;
        }
        // A worker may still be reading the new page. Keep the old drawing across nearby scroll
        // steps or an edit below its headers. Never retain it across a jump or a document change.
        if (scopes is null && sticky is { Count: > 0 } previous && previous.Text == text &&
            guideLanguage is not null && rowsShown.Count > 0 &&
            LineUnder(previous.Count) is int under && under > previous.Lines[previous.Count - 1] && Math.Abs(under - previous.First) <= 8)
        {
            return;
        }
        Span<int> lines = stackalloc int[MostSticky];
        int count = 0;
        int hidden = 0;
        int capacity = StickyCapacity;
        for (int rows = 0; scopes is not null && rows <= capacity; rows++)
        {
            int line = LineUnder(rows);
            count = scopes.At(line)?.Headers(line, lines[..capacity], out hidden) ?? 0;
            if (count <= rows)
            {
                break;
            }
        }
        if (sticky is null)
        {
            if (count == 0)
            {
                return;
            }
            sticky = new StickyRows(this);
            VisualChildren.Insert(VisualChildren.IndexOf(overlay) + 1, sticky.Layer);
        }
        StickyRows held = sticky;
        held.First = count > 0 ? LineUnder(count) : 0;
        if (held.Count == count && held.Hidden == hidden && held.Text == text && held.Colouring == colouring &&
            held.Layer.Bounds.Width == frameSize.Width && held.Layer.Bounds.Height == count * LineHeight &&
            lines[..count].SequenceEqual(held.Lines.AsSpan(0, count)))
        {
            return;
        }
        lines[..count].CopyTo(held.Lines);
        held.Count = count;
        held.Hidden = hidden;
        held.HeaderEnd = count == 0 ? 0 : text.GetLine(lines[count - 1]).End;
        held.Text = text;
        held.Colouring = colouring;
        held.Layer.Place(new Rect(0, 0, frameSize.Width, count * LineHeight));
        held.Layer.Redraw();
    }

    private void DrawSticky(DrawingContext context)
    {
        if (sticky is not { Count: > 0, Text: { } text } held || text != document.Snapshot)
        {
            return;
        }
        double height = held.Count * LineHeight;
        double width = frameSize.Width;
        context.FillRectangle(palette.Background, new Rect(0, 0, width, height));
        context.FillRectangle(palette.Gutter, new Rect(0, 0, frameGutter, height));
        for (int i = 0; i < held.Count; i++)
        {
            LineSpan line = text.GetLine(held.Lines[i]);
            double y = i * LineHeight;
            if (ShowLineNumbers)
            {
                using TextLine number = Format((line.Line + 1).ToString(CultureInfo.InvariantCulture), [], numberRuns.Other);
                number.Draw(context, new Point(NumbersRight - number.WidthIncludingTrailingWhitespace, y + (LineHeight - number.Height) / 2));
                if (i == 0 && held.Hidden > 0)
                {
                    // In the room between the number and the code, so the header keeps its column.
                    using TextLine more = Format("↑+" + held.Hidden.ToString(CultureInfo.InvariantCulture), [], hintRun ??= HintRun());
                    double pad = metrics.CharWidth / 4;
                    Rect badge = DrawChip(context, NumbersRight + pad + 2, more.WidthIncludingTrailingWhitespace + 2 * pad, y);
                    more.Draw(context, new Point(badge.X + pad, y + (LineHeight - more.Height) / 2));
                }
            }
            // Bound shaping even when a minified file starts a block on a very long line.
            int length = Math.Min(LongLineLength, line.Length);
            if (length < line.Length && char.IsHighSurrogate(text[line.Start + length - 1]))
            {
                length--;
            }
            int index = 0;
            LineRun[] runs = Runs(Colours(text, line.Start, length), ref index, line.Start, line.Start + length);
            using TextLine header = Format(text.GetText(line.Start, length), runs, null);
            using (context.PushClip(new Rect(frameGutter, y, Math.Max(0, width - frameGutter), LineHeight)))
            {
                // Keep the declaration readable while the user scrolls far along a body line.
                header.Draw(context, new Point(TextLeft, y + (LineHeight - header.Height) / 2));
            }
        }
        context.DrawLine(palette.PenOf(palette.Whitespace, 1), new(0, height - 0.5), new(width, height - 0.5));
    }

    private bool PressSticky(Point point)
    {
        if (sticky is not { Count: > 0, Text: { } text } held || text != document.Snapshot ||
            point.Y < 0 || point.Y >= held.Count * LineHeight)
        {
            return false;
        }
        int pressed = (int)(point.Y / LineHeight);
        LineSpan line = text.GetLine(held.Lines[pressed]);
        // The headers around the one pressed stay where they are, as many as there is room for.
        int above = Math.Min(held.Hidden + pressed, StickyCapacity);
        Focus();
        CancelChoices();
        GoTo(new TextPosition(line.Line, TextNavigation.IndentEnd(text, line) - line.Start));
        ScrollTo(new Vector(scroll.X, (Rows.RowOf(line.Line) - above) * LineHeight));
        return true;
    }
}
