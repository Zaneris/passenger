using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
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
        public TextSnapshot? Text;
        public int Colouring;
        public int First;
        public int HeaderEnd;
    }

    // Leave room for a jump, which puts its target a third of the way down the view.
    private int StickyCapacity => Math.Min(stickyLimit, Math.Max(0, (int)(Viewport.Height / (3 * LineHeight))));

    private void RefreshSticky(TextSnapshot text, CodeBlocks? scopes)
    {
        if (stickyLimit == 0)
        {
            return;
        }
        // A worker may still be reading the new page. Keep the old drawing across nearby scroll
        // steps or an edit below its headers. Never retain it across a jump or a document change.
        if (scopes is null && sticky is { Count: > 0 } previous && previous.Text == text &&
            guideReading != BlockReading.None && rowsShown.Count > 0 &&
            rowsShown[0].Line > previous.Lines[previous.Count - 1] && Math.Abs(rowsShown[0].Line - previous.First) <= 8)
        {
            return;
        }
        Span<int> lines = stackalloc int[MostSticky];
        int count = scopes is null ? 0 : scopes.Headers(rowsShown[0].Line, lines[..StickyCapacity]);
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
        held.First = count > 0 ? rowsShown[0].Line : 0;
        if (held.Count == count && held.Text == text && held.Colouring == colouring &&
            held.Layer.Bounds.Width == frameSize.Width && held.Layer.Bounds.Height == count * LineHeight &&
            lines[..count].SequenceEqual(held.Lines.AsSpan(0, count)))
        {
            return;
        }
        lines[..count].CopyTo(held.Lines);
        held.Count = count;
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
            if (ShowsNumbers)
            {
                using TextLine number = Format((line.Line + 1).ToString(CultureInfo.InvariantCulture), [], numberRuns.Other);
                number.Draw(context, new Point(NumbersRight - number.WidthIncludingTrailingWhitespace, y + (LineHeight - number.Height) / 2));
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
        LineSpan line = text.GetLine(held.Lines[(int)(point.Y / LineHeight)]);
        Focus();
        CancelChoices();
        GoTo(new TextPosition(line.Line, TextNavigation.IndentEnd(text, line) - line.Start));
        return true;
    }
}
