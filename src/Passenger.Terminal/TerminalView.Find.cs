using System.Text;
using Avalonia;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Terminal;

/// <summary>Find over the terminal: the scrollback's and the screen's text as a search reads it (<see cref="SearchText"/>),
/// every match marked behind its text as the editor marks one (<see cref="FindMarks"/>), the one shown scrolled to
/// (<see cref="ShowMatches"/>), each held by its lines' numbers, so it stays on its text as output streams.</summary>
public sealed partial class TerminalView
{
    private IReadOnlyList<TerminalRange> matches = [];
    private int currentMatch = -1;
    private IBrush searchMatch = Brushes.Transparent;
    private IBrush searchCurrent = Brushes.Transparent;

    /// <summary>What the terminal holds changed: output came, another session is shown, its lines were numbered again by a
    /// reflow, or Clear Buffer emptied it.</summary>
    public event EventHandler? LinesChanged;

    /// <summary>The matches marked, in the order of the text, and which of them is the one shown (-1 for none).</summary>
    public IReadOnlyList<TerminalRange> Matches => matches;

    public int CurrentMatch => currentMatch;

    /// <summary>The text Find searches, the session's kept lines as they stand; null with no session.</summary>
    public TerminalSearchText? SearchText() => session is null ? null : TerminalSearchText.Of(session.Screen);

    /// <summary>Marks a search's matches, the one at <paramref name="current"/> (-1 for none) as the one shown, scrolled to
    /// where <paramref name="reveal"/> says, as stepping to it does.</summary>
    public void ShowMatches(IReadOnlyList<TerminalRange> found, int current, bool reveal)
    {
        matches = found;
        currentMatch = current >= 0 && current < found.Count ? current : -1;
        if (reveal && currentMatch >= 0)
        {
            Reveal(found[currentMatch].FromLine);
        }
        InvalidateVisual();
    }

    /// <summary>Scrolls a line into view where it is not, to a third of the way down, as the editor's search shows a line.</summary>
    private void Reveal(long line)
    {
        if (session is null)
        {
            return;
        }
        TerminalScreen screen = session.Screen;
        long top = TopLine;
        if (line >= top && line < top + screen.Rows)
        {
            return;
        }
        long to = Math.Clamp(line - (screen.Rows / 3), screen.FirstLine, screen.ScreenTop);
        heldTop = to < screen.ScreenTop ? to : null;
        RestartBlink();
        FollowInputMethod();
    }

    /// <summary>Tells Find what the terminal holds changed; where its lines were numbered again or are another session's,
    /// the matches marked, which name lines by number, go at once.</summary>
    private void FollowText(bool renumbered = false)
    {
        if (renumbered && matches.Count > 0)
        {
            matches = [];
            currentMatch = -1;
            InvalidateVisual();
        }
        LinesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The matches on a line drawn at <paramref name="y"/>, behind its text where the line draws it, the one shown
    /// outlined in the cursor's colour.</summary>
    private void DrawMatches(DrawingContext context, TerminalLine shown, long line, double y)
    {
        if (matches.Count == 0)
        {
            return;
        }
        for (int i = Sorted.FirstAtOrAfter(matches, m => m.ToLine, line); i < matches.Count && matches[i].FromLine <= line; i++)
        {
            TerminalRange match = matches[i];
            int from = line == match.FromLine ? match.FromColumn : 0;
            int to = line == match.ToLine ? match.ToColumn : int.MaxValue - 1;
            foreach ((int first, int last) in Stretches(shown, from, Math.Min(to, shown.Cells.Length - 1)))
            {
                FindMarks.Draw(context, new Rect(Pad + (first * cellWidth), y + 1, (last - first + 1) * cellWidth, cellHeight - 2), i == currentMatch, searchMatch,
                    searchCurrent, PenOf(cursor));
            }
        }
    }
}

/// <summary>A stretch of the terminal's lines, by their numbers, from a cell to a cell, both in it.</summary>
public readonly record struct TerminalRange(long FromLine, int FromColumn, long ToLine, int ToColumn);

/// <summary>The terminal's kept lines as Find reads them: a line a program wrote a line of the text, its rows joined where
/// it wrapped, each row's trailing blanks left out (as copying gives them), and where each row starts in it, by which a
/// match is placed back on the rows and columns it covers. Made of the lines as they stand; <see cref="Stands"/> says
/// whether they still do.</summary>
public sealed class TerminalSearchText
{
    private readonly TerminalScreen screen;
    private readonly int version;
    private readonly long first;

    /// <summary>Where each row's text starts in <see cref="Text"/>, the oldest kept row first.</summary>
    private readonly int[] starts;

    private TerminalSearchText(TerminalScreen screen, TextSnapshot text, int[] starts)
    {
        this.screen = screen;
        version = screen.Version;
        first = screen.FirstLine;
        Text = text;
        this.starts = starts;
    }

    public TextSnapshot Text { get; }

    /// <summary>Whether the lines are still as they were read: no output, reflow or clearing since.</summary>
    public bool Stands => screen.Version == version && screen.FirstLine == first;

    public static TerminalSearchText Of(TerminalScreen screen)
    {
        long last = screen.ScreenTop + screen.Rows - 1;
        int[] starts = new int[(int)(last - screen.FirstLine + 1)];
        StringBuilder text = new();
        for (long line = screen.FirstLine; line <= last; line++)
        {
            TerminalLine row = screen.LineAt(line);
            starts[line - screen.FirstLine] = text.Length;
            bool wraps = row.Wrapped && line < last;
            text.Append(row.Text(wrapping: wraps));
            if (!wraps && line < last)
            {
                text.Append('\n');
            }
        }
        return new TerminalSearchText(screen, TextSnapshot.From(text.ToString()), starts);
    }

    /// <summary>Where a match covers the rows: from its first character's cell to its last's (a wide one's second half
    /// too); an empty match covers none, its end before its start.</summary>
    public TerminalRange RangeOf(TextRange match)
    {
        (long fromLine, int fromColumn) = PlaceOf(match.Start);
        if (match.Length == 0)
        {
            return new TerminalRange(fromLine, fromColumn, fromLine, fromColumn - 1);
        }
        (long toLine, int toColumn) = PlaceOf(match.End - 1);
        TerminalLine row = screen.LineAt(toLine);
        if (toColumn < row.Cells.Length && row.Cells[toColumn].Width == 2)
        {
            toColumn++;
        }
        return new TerminalRange(fromLine, fromColumn, toLine, toColumn);
    }

    /// <summary>Where a cell of a line starts in <see cref="Text"/>: a line before the oldest kept the text's start, one
    /// past the last its end.</summary>
    public int OffsetOf(long line, int column)
    {
        if (line < first)
        {
            return 0;
        }
        if (line - first >= starts.Length)
        {
            return Text.Length;
        }
        int row = (int)(line - first);
        int end = row + 1 < starts.Length ? starts[row + 1] : Text.Length;
        return Math.Min(starts[row] + screen.LineAt(line).IndexOf(column), end);
    }

    /// <summary>The line and column a character of <see cref="Text"/> stands in.</summary>
    private (long Line, int Column) PlaceOf(int offset)
    {
        int row = Math.Max(0, Sorted.FirstAfter(starts.AsSpan(), offset) - 1);
        long line = first + row;
        return (line, screen.LineAt(line).ColumnOf(offset - starts[row]));
    }
}
