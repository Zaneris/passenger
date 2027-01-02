using System.Text;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Tables;

/// <summary>The grid as a screen reader reads it (<see cref="AccessibleText"/>): a read-only document of its column titles'
/// line, the one its rows are sorted by saying so, and a line for each row on screen, a row's cells' words between tabs, the
/// caret on the chosen cell; read again as the grid scrolls or shows another table, so a sheet of a million rows costs a
/// reader only what is on screen. Made the first time a reader asks, so a grid no reader reads tells nothing as it moves.</summary>
public sealed partial class CellGrid
{
    /// <summary>The most of a cell's words a reader's line holds: a long cell's first, as the cell shows it cut short.</summary>
    private const int MostReadCell = 256;

    private GridText? accessibleText;

    /// <summary>The grid's words as each system's screen-reader bridge reads them.</summary>
    public AccessibleText AccessibleText => accessibleText ??= new GridText(this);

    protected override AutomationPeer OnCreateAutomationPeer() => AccessibleTextPeer.For(this, AccessibleText);

    /// <summary>Tells a reader the rows on screen or the table changed, where one reads the grid.</summary>
    private void ReaderFollows() => accessibleText?.Follow();

    /// <summary>Tells a reader the chosen cells moved, where one reads the grid.</summary>
    private void ReaderMoved() => accessibleText?.Moved();

    /// <summary>Where the cells of the columns whose titles <paramref name="chosen"/> takes are drawn now, the titles themselves
    /// left out: what a picture of the table mustn't show of them.</summary>
    internal IEnumerable<Rect> CellsUnder(Func<string, bool> chosen)
    {
        if (table is not { RowCount: > 0 } shown)
        {
            yield break;
        }
        Func<int, int, string> cells = shown.Cells();
        double[] edges = Lists ? FollowTitles() : lefts;
        Rect body = Body;
        for (int column = 0; column < shown.ColumnCount && column + 1 < edges.Length; column++)
        {
            Rect drawn = new Rect(body.X + edges[column] - scroll.X, body.Y, edges[column + 1] - edges[column], Math.Min(body.Height, (shown.RowCount * RowHeight) - scroll.Y)).Intersect(body);
            if (drawn is { Width: > 0, Height: > 0 } && chosen(cells(-1, column)))
            {
                yield return drawn;
            }
        }
    }

    /// <summary>The titles' line and each row on screen with where it is drawn, a cell under a title <paramref name="secret"/>
    /// takes told as <paramref name="masked"/>.</summary>
    internal IEnumerable<(string Line, Rect Box)> Told(Func<string, bool> secret, string masked)
    {
        if (table is not { ColumnCount: > 0 } shown)
        {
            yield break;
        }
        Func<int, int, string> cells = shown.Cells();
        string[] titles = [.. Enumerable.Range(0, shown.ColumnCount).Select(column => Shown(cells(-1, column)))];
        (int first, int end) = RowsOnScreen();
        Rect body = Body;
        yield return (string.Join(" | ", titles), new Rect(body.X, 0, body.Width, HeaderHeight));
        for (int row = first; row < end; row++)
        {
            string[] line = [.. titles.Select((title, column) => shown.IsAbsent(row, column) ? string.Empty : secret(title) ? masked : TextCuts.To(Shown(cells(row, column)), MostReadCell))];
            yield return (string.Join(" | ", line), new Rect(body.X, body.Y + (row * RowHeight) - scroll.Y, body.Width, RowHeight).Intersect(body));
        }
    }

    /// <summary>The rows a reader's text holds: those on screen, the first and one past the last.</summary>
    private (int First, int End) RowsOnScreen()
    {
        if (table is not { RowCount: > 0 } shown)
        {
            return (0, 0);
        }
        int first = Math.Min(shown.RowCount, (int)(scroll.Y / RowHeight));
        int end = Math.Min(shown.RowCount, (int)Math.Ceiling((scroll.Y + Math.Max(RowHeight, Body.Height)) / RowHeight));
        return (first, Math.Max(first, end));
    }

    private sealed class GridText(CellGrid grid) : AccessibleText
    {
        /// <summary>The words as last read: the table and rows they were read from, the text, and each line's start, a
        /// line's cells' starts in it; null until a reader asks.</summary>
        private Reading? read;

        private Reading Now => read ??= ReadNow();

        public override int Length => Now.Text.Length;

        public override int LineCount => Now.Starts.Length;

        public override LineSpan Line(int line)
        {
            Reading words = Now;
            int at = Math.Clamp(line, 0, words.Starts.Length - 1);
            bool last = at == words.Starts.Length - 1;
            int end = last ? words.Text.Length : words.Starts[at + 1] - 1;
            return new LineSpan(at, words.Starts[at], end - words.Starts[at], last ? 0 : 1);
        }

        public override int LineOf(int offset)
        {
            int[] starts = Now.Starts;
            return Math.Clamp(Sorted.FirstAfter(starts.AsSpan(), offset) - 1, 0, starts.Length - 1);
        }

        public override string Read(int start, int length)
        {
            string text = Now.Text;
            int from = Math.Clamp(start, 0, text.Length);
            return text.Substring(from, Math.Clamp(length, 0, text.Length - from));
        }

        protected override void CopyTo(int start, Span<char> into) => Now.Text.AsSpan(start, into.Length).CopyTo(into);

        /// <summary>On the chosen cell; on the titles' line in a tool window's table while it has no row chosen.</summary>
        public override int Caret => grid.Lists && !grid.rowChosen ? 0 : OffsetOf(grid.caret) ?? 0;

        public override IReadOnlyList<TextRange> Selected
        {
            get
            {
                (int top, int left, int bottom, int right) = grid.Chosen;
                if ((top == bottom && left == right) || (grid.Lists && !grid.rowChosen))
                {
                    return [];
                }
                Reading words = Now;
                int first = Math.Max(top, words.First);
                int last = Math.Min(bottom, words.End - 1);
                return first > last || OffsetOf((first, left)) is not int start || EndOf((last, right)) is not int end ? [] : [TextRange.FromBounds(start, end)];
            }
        }

        public override bool IsReadOnly => true;

        [VerbatimWords("a screen reader's call refused, which UI Automation or AppKit carries to the reader as an error code, never as words")]
        public override void Replace(TextRange range, string text) => throw new InvalidOperationException("A table's cells are written in their own boxes");

        /// <summary>A rectangle for each row the range reaches on screen, the titles' line's over the header the grid draws.</summary>
        public override IReadOnlyList<Rect> BoundsOf(TextRange range)
        {
            Reading words = Now;
            Rect body = grid.Body;
            List<Rect> drawn = [];
            for (int line = LineOf(range.Start); line <= LineOf(Math.Max(range.Start, range.End - 1)); line++)
            {
                if (line == 0)
                {
                    if (grid.HeaderHeight > 0)
                    {
                        drawn.Add(new Rect(body.X, 0, body.Width, grid.HeaderHeight));
                    }
                    continue;
                }
                double y = body.Y + ((words.First + line - 1) * RowHeight) - grid.scroll.Y;
                Rect row = new Rect(body.X, y, body.Width, RowHeight).Intersect(body);
                if (row.Height > 0)
                {
                    drawn.Add(row);
                }
            }
            return drawn;
        }

        public override int OffsetAt(Point point)
        {
            if (grid.table is not { RowCount: > 0 } || point.Y < grid.HeaderHeight)
            {
                return 0;
            }
            return OffsetOf(grid.CellAt(point)) ?? 0;
        }

        public override TextRange Shown => new(0, Length);

        /// <summary>Chooses the cells a range starts and ends in, as a click and a Shift+click on them would.</summary>
        public override void Select(TextRange range)
        {
            if (CellOf(range.Start) is not { } from)
            {
                return;
            }
            grid.Choose(from, range.Length > 0 && CellOf(Math.Max(range.Start, range.End - 1)) is { } to ? to : from);
        }

        public override void Show(TextRange range)
        {
            if (CellOf(range.Start) is { } cell)
            {
                grid.Reveal(cell);
            }
        }

        /// <summary>The words read again where the rows on screen or the table changed since they were read, a reader told.</summary>
        /// <param name="again">Whether to read them again whatever changed: the words of the same rows changed.</param>
        public void Follow(bool again = false)
        {
            if (read is not { } was)
            {
                return;
            }
            (int first, int end) = grid.RowsOnScreen();
            if (!again && ReferenceEquals(was.Of, grid.table) && was.First == first && was.End == end)
            {
                return;
            }
            read = ReadNow();
            OnChanged(0, was.Text.Length, read.Text.Length);
            OnCaretMoved();
        }

        public void Moved()
        {
            if (read is null)
            {
                return;
            }
            OnCaretMoved();
            if (IsByPieces)
            {
                // The caret goes before the anchor does: asked now, one cell looks like the two of a range.
                UiThread.Post(TellCell);
            }
        }

        /// <summary>Tells the chosen cell with its column: of a move in a text VoiceOver would say what was passed over, the cell that was left or the whole row.</summary>
        private void TellCell()
        {
            if (grid.table is { RowCount: > 0 } shown && grid.Chosen is var (top, left, bottom, right) && top == bottom && left == right)
            {
                Func<int, int, string> cells = shown.Cells();
                string cell = shown.IsAbsent(top, left) ? string.Empty : CellGrid.Shown(cells(top, left));
                Announcer.Of(TopLevel.GetTopLevel(grid))?.Tell(Words.Joined(", ", TextCuts.To(cell, MostReadCell), CellGrid.Shown(cells(-1, left))), Urgency.Polite, about: grid);
            }
        }

        public override bool IsByPieces => OperatingSystem.IsMacOS() && !grid.Lists;

        /// <summary>Where a cell's words start in the text; null for a row off screen.</summary>
        private int? OffsetOf((int Row, int Column) cell)
        {
            Reading words = Now;
            int line = cell.Row - words.First + 1;
            return line < 1 || line >= words.Starts.Length ? null : words.Starts[line] + words.Cells[line - 1][Math.Clamp(cell.Column, 0, Math.Max(0, words.Cells[line - 1].Length - 1))];
        }

        /// <summary>Where a cell's words end in the text; null for a row off screen.</summary>
        private int? EndOf((int Row, int Column) cell)
        {
            Reading words = Now;
            int line = cell.Row - words.First + 1;
            if (line < 1 || line >= words.Starts.Length)
            {
                return null;
            }
            int[] cells = words.Cells[line - 1];
            int lineEnd = Line(line).End;
            return cell.Column + 1 < cells.Length ? words.Starts[line] + cells[cell.Column + 1] - 1 : lineEnd;
        }

        /// <summary>The cell an offset falls in; null on the titles' line.</summary>
        private (int Row, int Column)? CellOf(int offset)
        {
            Reading words = Now;
            int line = LineOf(offset);
            if (line < 1 || line > words.Cells.Length)
            {
                return null;
            }
            int[] cells = words.Cells[line - 1];
            int at = offset - words.Starts[line];
            int column = Math.Max(0, Sorted.FirstAfter(cells.AsSpan(), at) - 1);
            return (words.First + line - 1, column);
        }

        private Reading ReadNow()
        {
            Table? shown = grid.table;
            (int first, int end) = grid.RowsOnScreen();
            StringBuilder text = new();
            List<int> starts = [0];
            List<int[]> cells = [];
            if (shown is not null)
            {
                Func<int, int, string> read = shown.Cells();
                for (int column = 0; column < shown.ColumnCount; column++)
                {
                    if (column > 0)
                    {
                        text.Append('\t');
                    }
                    string title = CellGrid.Shown(read(-1, column));
                    Cut(text, shown.Sort is { } sort && sort.Column == column ? ColumnTitles.SortedSaid(Words.Verbatim(title), sort.Descending).Shown : title);
                }
                for (int row = first; row < end; row++)
                {
                    text.Append('\n');
                    int start = text.Length;
                    starts.Add(start);
                    int[] at = new int[shown.ColumnCount];
                    for (int column = 0; column < shown.ColumnCount; column++)
                    {
                        if (column > 0)
                        {
                            text.Append('\t');
                        }
                        at[column] = text.Length - start;
                        Cut(text, CellGrid.Shown(shown.IsAbsent(row, column) ? string.Empty : read(row, column)));
                    }
                    cells.Add(at);
                }
            }
            return new Reading(shown, first, end, text.ToString(), [.. starts], [.. cells]);
        }

        /// <summary>A cell's words in a line, a long one's first, so one cell never makes a line a reader waits for.</summary>
        private static void Cut(StringBuilder text, string words) => text.Append(words.Length <= MostReadCell ? words : TextCuts.To(words, MostReadCell));

        /// <param name="Cells">Each row's cells' starts in its line.</param>
        private sealed record Reading(Table? Of, int First, int End, string Text, int[] Starts, int[][] Cells);
    }
}
