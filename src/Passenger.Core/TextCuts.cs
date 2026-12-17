using System.Globalization;

namespace Passenger.Core;

/// <summary>A text cut short where it runs long, as Passenger shows one: at most so many characters, its end marked, cut at
/// a whole character, so neither a surrogate pair nor a letter and its marks are split. Framework-free and linked into the
/// inspectors and the project host.</summary>
public static class TextCuts
{
    /// <summary>A text as it is where it holds at most <paramref name="longest"/> characters, else as much of it as fits
    /// before <paramref name="mark"/> within them, cut at a whole character.</summary>
    public static string To(string text, int longest, string mark = "…")
    {
        if (text.Length <= longest)
        {
            return text;
        }
        int room = Math.Max(0, longest - mark.Length);
        int end = 0;
        while (end < text.Length && end + StringInfo.GetNextTextElementLength(text.AsSpan(end)) is var next && next <= room)
        {
            end = next;
        }
        return text[..end] + mark;
    }

    /// <summary>A path of at most <paramref name="longest"/> characters, the names in its middle cut as a path drawn in too
    /// narrow a room is cut ("/Users/me/…/themes/mine"): its last name and the one above it kept, and those at its start that
    /// fit before them; a last name too long alone cut at its end.</summary>
    public static string PathTo(string path, int longest, string mark = "…")
    {
        const string separators = "/\\";
        int last = path.AsSpan(0, Math.Max(0, path.Length - 1)).LastIndexOfAny(separators);
        if (path.Length <= longest || last <= 0)
        {
            return To(path, longest, mark);
        }
        int above = path.AsSpan(0, last).LastIndexOfAny(separators);
        int kept = above > 0 && mark.Length + path.Length - above <= longest ? above : last;
        int room = longest - mark.Length - (path.Length - kept);
        if (room < 0)
        {
            return To(string.Concat(mark, path.AsSpan(kept)), longest, mark);
        }
        int start = path.AsSpan(0, Math.Min(room, kept)).LastIndexOfAny(separators) + 1;
        return string.Concat(path.AsSpan(0, start), mark, path.AsSpan(kept));
    }

    /// <summary>A text's first <paramref name="characters"/> whole characters, a surrogate pair or a letter with its marks
    /// each one; all of a shorter text.</summary>
    public static string First(string text, int characters)
    {
        int end = 0;
        for (int taken = 0; taken < characters && end < text.Length; taken++)
        {
            end += StringInfo.GetNextTextElementLength(text.AsSpan(end));
        }
        return text[..end];
    }

    /// <summary>A line as a place in it is shown: its white space at either end left out and, where it still holds more than
    /// <paramref name="longest"/> characters, the part from <paramref name="before"/> characters before column
    /// <paramref name="at"/> (from 0, in the line as given) to <paramref name="longest"/> in all, nearer its start where the
    /// line ends sooner, each end it cuts marked, cut at whole characters and at no white space.</summary>
    public static LineCut Around(string line, int at, int longest, int before, string mark = "…")
    {
        int start = line.Length - line.AsSpan().TrimStart().Length;
        int end = Math.Max(start, line.AsSpan().TrimEnd().Length);
        if (end - start <= longest)
        {
            return new LineCut(line[start..end], -start, 0, end - start);
        }
        int from = Math.Clamp(at - before, start, end - longest);
        int to = from + longest;
        if (from > start)
        {
            from = WholeFrom(line, from, start);
            while (from < to && char.IsWhiteSpace(line[from]))
            {
                from++;
            }
        }
        if (to < end)
        {
            to = WholeBefore(line, to, from);
            while (to > from && char.IsWhiteSpace(line[to - 1]))
            {
                to--;
            }
        }
        string head = from > start ? mark : string.Empty;
        string tail = to < end ? mark : string.Empty;
        return new LineCut(string.Concat(head, line.AsSpan(from, to - from), tail), head.Length - from, head.Length, head.Length + to - from);
    }

    /// <summary>A line as a place in it (its characters from <paramref name="start"/> to <paramref name="end"/>) is shown in
    /// a room as drawn: whole where it fits; from its start where the place stands in sight so; else from at most
    /// <paramref name="before"/> characters, and a third of the room, before the place, nearer its start where the line ends
    /// sooner; each end cut marked, cut at whole characters and at no white space. <paramref name="reach"/> says how far along
    /// the line each character is drawn, the line's end last, and <paramref name="marked"/> how wide the mark is.</summary>
    public static LineCut Within(string line, int start, int end, ReadOnlySpan<double> reach, double room, double marked, int before, string mark = "…")
    {
        double all = reach[line.Length];
        if (all <= room)
        {
            return new LineCut(line, 0, 0, line.Length);
        }
        int from = 0;
        if (reach[end] + marked > room)
        {
            from = start;
            while (from > 0 && start - from < before && reach[start] - reach[from - 1] <= room / 3)
            {
                from--;
            }
            while (from > 0 && marked + all - reach[from - 1] <= room)
            {
                from--;
            }
            from = from > 0 ? WholeFrom(line, from, 0) : 0;
            while (from > 0 && from < start && char.IsWhiteSpace(line[from]))
            {
                from++;
            }
        }
        double taken = from > 0 ? marked : 0;
        int to = line.Length;
        if (taken + all - reach[from] > room)
        {
            to = from;
            while (to < line.Length && taken + reach[to + 1] - reach[from] + marked <= room)
            {
                to++;
            }
            to = WholeBefore(line, to, from);
            while (to > from && char.IsWhiteSpace(line[to - 1]))
            {
                to--;
            }
        }
        string head = from > 0 ? mark : string.Empty;
        string tail = to < line.Length ? mark : string.Empty;
        return new LineCut(string.Concat(head, line.AsSpan(from, to - from), tail), head.Length - from, head.Length, head.Length + to - from);
    }

    /// <summary>The first place at or after <paramref name="index"/> where a character begins, read from the nearest place
    /// before it that surely begins one: an ASCII character's, else <paramref name="floor"/>'s.</summary>
    private static int WholeFrom(string text, int index, int floor)
    {
        int at = Begun(text, index, floor);
        while (at < index)
        {
            at += Math.Max(1, StringInfo.GetNextTextElementLength(text.AsSpan(at)));
        }
        return Math.Min(at, text.Length);
    }

    /// <summary>The last place at or before <paramref name="index"/> where a character begins, no nearer the start than
    /// <paramref name="floor"/>.</summary>
    private static int WholeBefore(string text, int index, int floor)
    {
        int at = Begun(text, index, floor);
        while (at < index && at + Math.Max(1, StringInfo.GetNextTextElementLength(text.AsSpan(at))) is var next && next <= index)
        {
            at = next;
        }
        return at;
    }

    /// <summary>How far back a character's marks and joiners are looked through for where it begins.</summary>
    private const int LookBack = 256;

    /// <summary>The nearest place at or before <paramref name="index"/>, and no nearer the start than <paramref name="floor"/>,
    /// where a character surely begins: an ASCII character but a line feed, which no mark or joiner before it holds to it;
    /// else <see cref="LookBack"/> before it, so a long line is never read from its start.</summary>
    private static int Begun(string text, int index, int floor)
    {
        int least = Math.Max(floor, index - LookBack);
        for (int at = Math.Min(index, text.Length - 1); at > least; at--)
        {
            if (text[at] < 0x80 && text[at] != '\n')
            {
                return at;
            }
        }
        return least;
    }
}

/// <summary>A line cut around a place in it (<see cref="TextCuts.Around"/>): the text shown, and where in it the line's own
/// characters stand, its marks outside them.</summary>
/// <param name="Shift">How far a column of the line moves in <see cref="Text"/>.</param>
/// <param name="First">Where the line's characters begin in <see cref="Text"/>, after the mark of a start cut away.</param>
/// <param name="Last">Where they end, before the mark of an end cut away.</param>
public readonly record struct LineCut(string Text, int Shift, int First, int Last)
{
    /// <summary>Where a column of the line (from 0) stands in <see cref="Text"/>: one cut away before or after what is shown
    /// at that end of it.</summary>
    public int Of(int column) => Math.Clamp(column + Shift, First, Last);
}
