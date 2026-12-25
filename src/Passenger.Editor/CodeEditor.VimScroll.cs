using Avalonia;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The view as Vim mode moves it round the caret: a line brought to the top, the middle or the foot, the view
/// moved sideways, and the rows and columns 'scrolloff' and 'sidescrolloff' keep in sight round the caret, counted from
/// what the lines pinned at the view's top leave.</summary>
public sealed partial class CodeEditor
{
    /// <summary>The height rows show in, the horizontal scroll bar's room left out.</summary>
    private double RowsHeight => Viewport.Height - horizontal.DesiredSize.Height;

    /// <summary>How many rows the view shows whole, the pinned ones among them.</summary>
    internal int WholeRows => Math.Max(1, (int)((RowsHeight + 0.5) / metrics.LineHeight));

    /// <summary>How many rows are in sight whole, below those pinned over the view's top.</summary>
    private int RowsInSight
    {
        get
        {
            Span<int> pinned = stackalloc int[MostStickyLines];
            return Math.Max(1, WholeRows - StickyAt(scroll.Y, pinned));
        }
    }

    /// <summary>How many columns the view shows whole beside the gutter.</summary>
    internal int ColumnsInSight => Math.Max(1, (int)((Viewport.Width - TextPadLeft - RightRoom + 0.5) / metrics.CharWidth));

    /// <summary>The rows Vim's 'scrolloff' keeps in sight above and below the caret, none without Vim mode: where it asks for
    /// all there are, as many as leave the caret in the middle.</summary>
    private (int Above, int Below) RowsKept => vim is null || vimRegisters.Options.ScrollOff is not (> 0 and int rows) ? (0, 0)
        : RowsInSight is var inSight ? (Math.Min(rows, (inSight - 1) / 2), Math.Min(rows, inSight / 2)) : (0, 0);

    /// <summary>The room kept in sight left and right of the caret's place: Vim's 'sidescrolloff' with its own cell in Vim
    /// mode, else a few columns.</summary>
    private (double Left, double Right) RoomBeside
    {
        get
        {
            if (vim is null)
            {
                return (metrics.CharWidth * 4, metrics.CharWidth * 4);
            }
            int columns = Math.Min(vimRegisters.Options.SideScrollOff, (ColumnsInSight - 1) / 2);
            return (columns * metrics.CharWidth, (columns + 1) * metrics.CharWidth);
        }
    }

    /// <summary>Scrolls an offset's line to the view's top, right under what is pinned there, to the middle of what is in
    /// sight or to the view's foot, the rows 'scrolloff' keeps beyond it.</summary>
    private void PlaceLine(TextSnapshot text, int offset, VimScreenLine at)
    {
        if (Bounds.Height <= 0)
        {
            return;
        }
        double height = metrics.LineHeight;
        LineSpan line = text.GetLine(text.GetLineFromOffset(offset));
        int first = Rows.RowOf(line.Line);
        int last = Math.Max(first, RowOfOffset(text, line.End, beforeWrap: true).Row);
        int end = LastVimRow(text);
        (int above, int below) = RowsKept;
        double y = at switch
        {
            VimScreenLine.Top => TopOver(first - above),
            VimScreenLine.Bottom => ((Math.Min(last + below, end) + 1) * height) - RowsHeight,
            _ => MiddleOver(first, last),
        };
        if (above + below >= RowsInSight - 1)
        {
            // The caret kept in the middle, the view stops where the last row stands at its foot.
            y = Math.Min(y, ((end + 1) * height) - RowsHeight);
        }
        ScrollTo(new Vector(scroll.X, Math.Max(0, y)));
        HoldClear(offset);
    }

    /// <summary>The row of the last line Vim counts: the empty one after a final line break that ends the text is none.</summary>
    private int LastVimRow(TextSnapshot text) =>
        RowOfOffset(text, text.GetLine(VimMotions.LastLine(text, VimView.KeepsFinalLineBreak)).End, beforeWrap: true).Row;

    /// <summary>The view's top that shows a row right under what is then pinned; where no scroll leaves it first in sight, as the
    /// row before it is still outside a block that begins on it, the one that shows it whole nearest there.</summary>
    private double TopOver(int row)
    {
        Span<int> pinned = stackalloc int[MostStickyLines];
        for (int count = 0; count <= Math.Min(StickyRoom, row); count++)
        {
            if (StickyAt((row - count) * metrics.LineHeight, pinned) == count)
            {
                return (row - count) * metrics.LineHeight;
            }
        }
        return row <= 0 ? 0 : TopShowing(row, Rows.LineOfRow(row).Line);
    }

    /// <summary>The view's top that puts the rows <paramref name="first"/> to <paramref name="last"/> in the middle of what is
    /// in sight below the lines then pinned; where the lines pinned change with each such scroll, a row under it.</summary>
    private double MiddleOver(int first, int last)
    {
        Span<int> pinned = stackalloc int[MostStickyLines];
        int free = WholeRows - (last - first + 1);
        double? under = null;
        for (int count = 0; count <= MostStickyLines; count++)
        {
            double y = Math.Max(0, first - Math.Max(0, (free + count) / 2)) * metrics.LineHeight;
            int there = StickyAt(y, pinned);
            if ((free + there) / 2 == (free + count) / 2)
            {
                return y;
            }
            under ??= there < count ? y : null;
        }
        return under ?? Math.Max(0, first - Math.Max(0, free / 2)) * metrics.LineHeight;
    }

    /// <summary>Scrolls sideways to put a place of the text at the view's left, past the widest line's end if it takes that.</summary>
    private void ScrollAcrossTo(double x)
    {
        widestLine = Math.Max(widestLine, x + Viewport.Width - MapRoom - TextPadLeft - (metrics.CharWidth * 4));
        ScrollTo(new Vector(x, scroll.Y));
    }
}
