using System.Globalization;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>A stretch where two texts' lines differ: lines from <see cref="OldStart"/> of the first replaced by
/// lines from <see cref="NewStart"/> of the second (either count may be zero), lines from zero.</summary>
public readonly record struct DiffHunk(int OldStart, int OldCount, int NewStart, int NewCount);

/// <summary>Lines compared by Myers' diff (the shortest edit), which is what Git shows: the hunks between two texts,
/// and the edits that turn one into the other. Any thread may compare; the memory it takes grows with the texts, never
/// with how much of them differs.</summary>
public static class LineDiff
{
    /// <summary>The most edits a stretch's comparison looks for before it splits the stretch where its searches got
    /// furthest rather than on a shortest edit, so a file edited all over (or a huge one) costs a bounded time.</summary>
    private const int MostEdits = 4000;

    /// <summary>The most steps a search takes once one of the comparison's searches has failed to meet: what Git's xdiff
    /// allows each, so a text edited all over costs a few hundred points per edit rather than thousands.</summary>
    private const int FarSteps = 256;

    /// <summary>How many points this thread's comparisons have visited, each one diagonal's step of a search: what a
    /// comparison costs, counted rather than timed.</summary>
    internal static long Visited => visited;

    [ThreadStatic]
    private static long visited;

    /// <summary>The hunks between two texts' <see cref="Lines"/>, which a caller may keep to compare again.</summary>
    public static IReadOnlyList<DiffHunk> Hunks(string[] before, string[] after) => Hunks(before, after, MostEdits);

    /// <summary>The hunks between two texts' lines, each stretch searched for at most <paramref name="mostEdits"/> edits.</summary>
    internal static IReadOnlyList<DiffHunk> Hunks(string[] before, string[] after, int mostEdits)
    {
        // The ends that agree are no work: only the middle is compared.
        int prefix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix])
        {
            prefix++;
        }
        int suffix = 0;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
        {
            suffix++;
        }
        int n = before.Length - prefix - suffix;
        int m = after.Length - prefix - suffix;
        if (n == 0 && m == 0)
        {
            return [];
        }
        if (n == 0 || m == 0)
        {
            return [new DiffHunk(prefix, n, prefix, m)];
        }
        return new Comparison(before, after, n, m, mostEdits).Run(prefix, prefix + n, prefix, prefix + m);
    }

    /// <summary>Where some lines of the first text stand in the second, and whether any changed, one line then; null for those
    /// taken out.</summary>
    public static (int First, int Last, bool Changed)? Moved(IReadOnlyList<DiffHunk> hunks, int first, int last)
    {
        int moved = 0;
        foreach (DiffHunk hunk in hunks)
        {
            if (hunk.OldStart > last || hunk.OldCount == 0 && hunk.OldStart == last + 1)
            {
                break;
            }
            if (hunk.OldStart + hunk.OldCount > first && hunk.OldCount > 0 || hunk.OldCount == 0 && hunk.OldStart > first)
            {
                bool gone = hunk.NewCount == 0 && hunk.OldStart <= first && hunk.OldStart + hunk.OldCount > last;
                int at = first < hunk.OldStart ? first + moved : hunk.NewStart + Math.Min(first - hunk.OldStart, Math.Max(0, hunk.NewCount - 1));
                return gone ? null : (at, at, true);
            }
            moved += hunk.NewCount - hunk.OldCount;
        }
        return (first + moved, last + moved, false);
    }

    /// <summary>The lines a comparison sees, without their breaks ("\r\n" or "\n"). A break at the very end ends the last
    /// line rather than starting an empty one, so blank lines added before it count, as Git counts them.</summary>
    public static string[] Lines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }
        string[] lines = new string[Count(text)];
        int start = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            int feed = text.IndexOf('\n', start);
            int end = feed < 0 ? text.Length : feed;
            lines[i] = text[start..(feed > start && text[feed - 1] == '\r' ? feed - 1 : end)];
            start = end + 1;
        }
        return lines;
    }

    /// <summary>How many lines <see cref="Lines"/> finds in a text, counted without splitting it.</summary>
    public static int Count(ReadOnlySpan<char> text) => text.IsEmpty ? 0 : text.Count('\n') + (text[^1] == '\n' ? 0 : 1);

    /// <summary>The edits that turn one text into the other: one per changed stretch of lines, only as wide as the
    /// characters that differ in it, so what lies outside them (carets, breakpoints, folds) keeps its place.</summary>
    public static IReadOnlyList<TextEdit> Edits(string before, string after)
    {
        string[] a = WholeLines(before);
        string[] b = WholeLines(after);
        int[] from = Starts(a);
        int[] to = Starts(b);
        List<TextEdit> edits = [];
        foreach (DiffHunk hunk in Hunks(a, b))
        {
            int oldStart = from[hunk.OldStart];
            int oldEnd = from[hunk.OldStart + hunk.OldCount];
            int newStart = to[hunk.NewStart];
            int newEnd = to[hunk.NewStart + hunk.NewCount];
            while (oldStart < oldEnd && newStart < newEnd && before[oldStart] == after[newStart])
            {
                oldStart++;
                newStart++;
            }
            while (oldEnd > oldStart && newEnd > newStart && before[oldEnd - 1] == after[newEnd - 1])
            {
                oldEnd--;
                newEnd--;
            }
            edits.Add(new TextEdit(oldStart, oldEnd - oldStart, after[newStart..newEnd]));
        }
        return edits;
    }

    /// <summary>The difference as `git diff` prints it: a header naming the file where it was (<paramref name="from"/>, for
    /// one renamed) and where it is, /dev/null on a side with no file (<paramref name="before"/> or <paramref name="after"/>
    /// null), then each hunk with three lines of context around it, hunks whose context touches merged into one, and a last
    /// line with no break marked so. With <paramref name="carriageReturns"/>, a CR ending a line is part of it, as git
    /// compares a file whose breaks it stores as they are, not alike whichever of LF and CRLF ends a line.</summary>
    public static string Unified(string? before, string? after, string name, string? from = null, int context = 3, bool carriageReturns = false)
    {
        string[] a = Compared(before, carriageReturns);
        string[] b = Compared(after, carriageReturns);
        IReadOnlyList<DiffHunk> hunks = Hunks(a, b);
        if (hunks.Count == 0)
        {
            return string.Empty;
        }
        System.Text.StringBuilder text = new();
        text.Append($"--- {(before is null ? "/dev/null" : $"a/{from ?? name}")}\n+++ {(after is null ? "/dev/null" : $"b/{name}")}\n");
        int i = 0;
        while (i < hunks.Count)
        {
            // A run of hunks whose context overlaps is printed as one.
            int j = i;
            while (j + 1 < hunks.Count && hunks[j + 1].OldStart - (hunks[j].OldStart + hunks[j].OldCount) <= context * 2)
            {
                j++;
            }
            int oldFrom = Math.Max(0, hunks[i].OldStart - context);
            int oldTo = Math.Min(a.Length, hunks[j].OldStart + hunks[j].OldCount + context);
            int newFrom = Math.Max(0, hunks[i].NewStart - context);
            int newTo = Math.Min(b.Length, hunks[j].NewStart + hunks[j].NewCount + context);
            text.Append($"@@ -{Range(oldFrom, oldTo)} +{Range(newFrom, newTo)} @@\n");
            int at = oldFrom;
            for (int k = i; k <= j; k++)
            {
                DiffHunk hunk = hunks[k];
                for (; at < hunk.OldStart; at++)
                {
                    Line(' ', a[at]);
                }
                for (int line = hunk.OldStart; line < hunk.OldStart + hunk.OldCount; line++)
                {
                    Line('-', a[line]);
                }
                for (int line = hunk.NewStart; line < hunk.NewStart + hunk.NewCount; line++)
                {
                    Line('+', b[line]);
                }
                at = hunk.OldStart + hunk.OldCount;
            }
            for (; at < oldTo; at++)
            {
                Line(' ', a[at]);
            }
            i = j + 1;
        }
        return text.ToString();

        // A last line with no break keeps a '\n', which no other line holds, so it differs from one with a break, as in git.
        static string[] Compared(string? text, bool carriageReturns)
        {
            if (carriageReturns)
            {
                return [.. WholeLines(text ?? string.Empty).Select(line => line.EndsWith('\n') ? line[..^1] : line + "\n")];
            }
            string[] lines = Lines(text ?? string.Empty);
            if (text is { Length: > 0 } && text[^1] != '\n')
            {
                lines[^1] += "\n";
            }
            return lines;
        }

        void Line(char sign, string line)
        {
            text.Append(sign);
            if (line.EndsWith('\n'))
            {
                text.Append(line.AsSpan(0, line.Length - 1)).Append("\n\\ No newline at end of file\n");
            }
            else
            {
                text.Append(line).Append('\n');
            }
        }

        // A hunk's lines from 1 as git writes them: one alone without its count, none as the line before them.
        static string Range(int from, int to) => (to - from) switch
        {
            1 => string.Create(CultureInfo.InvariantCulture, $"{from + 1}"),
            0 => string.Create(CultureInfo.InvariantCulture, $"{from},0"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{from + 1},{to - from}"),
        };
    }

    /// <summary>How the lines two texts have alike (those no hunk takes in) changed their separators, and whether the texts
    /// end with one, in words ("Line separators changed: 3 lines from LF to CRLF; LF added at the end"), which a comparison
    /// of their lines alone never sees; null where none did. With <paramref name="storedAlike"/>, LF and CRLF count as one
    /// separator, so only one added or removed at the end is said.</summary>
    public static Words? SeparatorChanges(string before, string after, bool storedAlike)
    {
        string[] a = Lines(before);
        string[] b = Lines(after);
        return SeparatorChanges(Hunks(a, b), a.Length, b.Length, Separators(before, a.Length), Separators(after, b.Length), storedAlike);
    }

    /// <summary><see cref="SeparatorChanges(string, string, bool)"/> over each side's lines' separators as their texts end
    /// them: "LF", "CRLF", or empty for a last line that ends with none.</summary>
    public static Words? SeparatorChanges(IReadOnlyList<DiffHunk> hunks, int beforeLines, int afterLines, Func<int, string> before, Func<int, string> after,
        bool storedAlike)
    {
        List<(string From, string To, int Lines)> changed = [];
        void Pair(int line, int other)
        {
            (string from, string to) = (before(line), after(other));
            // Only a last line ends with none: whether a text ends with one is said apart.
            if (from == to || from.Length == 0 || to.Length == 0 || storedAlike)
            {
                return;
            }
            int at = changed.FindIndex(c => c.From == from && c.To == to);
            if (at < 0)
            {
                changed.Add((from, to, 1));
            }
            else
            {
                changed[at] = (from, to, changed[at].Lines + 1);
            }
        }
        int i = 0;
        int j = 0;
        foreach (DiffHunk hunk in hunks)
        {
            for (; i < hunk.OldStart && j < hunk.NewStart; i++, j++)
            {
                Pair(i, j);
            }
            i = hunk.OldStart + hunk.OldCount;
            j = hunk.NewStart + hunk.NewCount;
        }
        for (; i < beforeLines && j < afterLines; i++, j++)
        {
            Pair(i, j);
        }
        List<Words> said = [.. changed.Select(c => TextWords.SeparatorLinesChanged(c.Lines, c.From, c.To))];
        // Whether a text ends with a separator is its last line's, whatever lines were added or removed before it.
        if (beforeLines > 0 && afterLines > 0)
        {
            switch ((before(beforeLines - 1), after(afterLines - 1)))
            {
                case ("", { Length: > 0 } added):
                    said.Add(TextWords.SeparatorAddedAtEnd(added));
                    break;
                case ({ Length: > 0 } removed, ""):
                    said.Add(TextWords.SeparatorRemovedFromEnd(removed));
                    break;
            }
        }
        return said.Count == 0 ? null : TextWords.SeparatorsChanged(said.Aggregate(Clauses.Then));
    }

    /// <summary>Each of a text's <see cref="Lines"/>' separator, as <see cref="SeparatorChanges(IReadOnlyList{DiffHunk}, int, int, Func{int, string}, Func{int, string}, bool)"/> takes them.</summary>
    private static Func<int, string> Separators(string text, int lines)
    {
        string[] separators = new string[lines];
        int start = 0;
        for (int i = 0; i < lines; i++)
        {
            int feed = text.IndexOf('\n', start);
            separators[i] = feed < 0 ? string.Empty : feed > start && text[feed - 1] == '\r' ? "CRLF" : "LF";
            start = feed + 1;
        }
        return line => separators[line];
    }

    /// <summary>The lines each with its own ending, so that together they are the text exactly.</summary>
    private static string[] WholeLines(string text)
    {
        List<string> lines = [];
        int start = 0;
        while (start < text.Length)
        {
            int feed = text.IndexOf('\n', start);
            int end = feed < 0 ? text.Length : feed + 1;
            lines.Add(text[start..end]);
            start = end;
        }
        return [.. lines];
    }

    /// <summary>Where each line starts, and the text's end after the last.</summary>
    private static int[] Starts(string[] lines)
    {
        int[] starts = new int[lines.Length + 1];
        for (int i = 0; i < lines.Length; i++)
        {
            starts[i + 1] = starts[i] + lines[i].Length;
        }
        return starts;
    }

    /// <summary>Myers' comparison in linear space: a stretch is split where the searches from its two ends first meet,
    /// which is on a shortest edit, and each half compared the same way. It holds one furthest point per diagonal for
    /// each search, where keeping every step's to trace the path back costs the edits squared. Searches that have not met
    /// within the steps allowed split the stretch at the point furthest from its corner that either reached, as Git's
    /// xdiff does, until the points visited pass a budget, after which a stretch that will not split is one change.</summary>
    private sealed class Comparison
    {
        private readonly string[] a;
        private readonly string[] b;
        private readonly List<DiffHunk> hunks = [];

        /// <summary>The steps each search of a stretch takes at most, and the points all searches may visit before a
        /// stretch still being split is left one change: eight times what one search that never meets visits, where a
        /// shortest edit of the most edits searched for needs two.</summary>
        private readonly int steps;
        private readonly long mostWork;
        private long work;

        /// <summary>The steps a search takes now: <see cref="steps"/> until one fails to meet, then fewer.</summary>
        private int limit;

        /// <summary>The furthest x reached on each diagonal (x - y, from <see cref="offset"/>) by the search from the top
        /// left and by the search from the bottom right.</summary>
        private readonly int[] down;
        private readonly int[] up;
        private readonly int offset;

        /// <summary>A comparison of a stretch of <paramref name="lines"/> of <paramref name="a"/> with one of
        /// <paramref name="otherLines"/> of <paramref name="b"/>, starting as far into each: its diagonals alone are held, so
        /// a line changed in a long file costs its own comparing.</summary>
        public Comparison(string[] a, string[] b, int lines, int otherLines, int mostEdits)
        {
            this.a = a;
            this.b = b;
            down = new int[lines + otherLines + 3];
            up = new int[lines + otherLines + 3];
            offset = otherLines + 1;
            steps = (mostEdits + 1) / 2;
            limit = steps;
            mostWork = 8L * steps * steps;
        }

        /// <summary>The hunks between two stretches whose first lines differ and whose last lines differ.</summary>
        public List<DiffHunk> Run(int xoff, int xlim, int yoff, int ylim)
        {
            Compare(xoff, xlim, yoff, ylim);
            visited += work;
            return hunks;
        }

        private void Compare(int xoff, int xlim, int yoff, int ylim)
        {
            while (xoff < xlim && yoff < ylim && a[xoff] == b[yoff])
            {
                xoff++;
                yoff++;
            }
            while (xoff < xlim && yoff < ylim && a[xlim - 1] == b[ylim - 1])
            {
                xlim--;
                ylim--;
            }
            if (xoff == xlim || yoff == ylim)
            {
                Add(xoff, xlim - xoff, yoff, ylim - yoff);
                return;
            }
            // A split lies off the stretch's corners, so each half is smaller and the splitting ends.
            if (Split(xoff, xlim, yoff, ylim) is not (int x, int y))
            {
                Add(xoff, xlim - xoff, yoff, ylim - yoff);
                return;
            }
            Compare(xoff, x, yoff, y);
            Compare(x, xlim, y, ylim);
        }

        /// <summary>Lines deleted or inserted, joined to the last hunk when no matching line lies between them.</summary>
        private void Add(int oldStart, int oldCount, int newStart, int newCount)
        {
            if (oldCount == 0 && newCount == 0)
            {
                return;
            }
            if (hunks.Count > 0 && hunks[^1] is { } last && last.OldStart + last.OldCount == oldStart && last.NewStart + last.NewCount == newStart)
            {
                hunks[^1] = new DiffHunk(last.OldStart, last.OldCount + oldCount, last.NewStart, last.NewCount + newCount);
                return;
            }
            hunks.Add(new DiffHunk(oldStart, oldCount, newStart, newCount));
        }

        /// <summary>A point on a shortest edit through the stretch, where the searches from its two ends first meet (the
        /// end of Myers' middle snake); where they have not within <see cref="limit"/> edits each, the point either got
        /// furthest to; null once the comparison has visited <see cref="mostWork"/> points. Both stretches are lines, and
        /// their first lines differ, as do their last.</summary>
        private (int X, int Y)? Split(int xoff, int xlim, int yoff, int ylim)
        {
            int dmin = xoff - ylim;
            int dmax = xlim - yoff;
            int fmid = xoff - yoff;
            int bmid = xlim - ylim;
            int fmin = fmid;
            int fmax = fmid;
            int bmin = bmid;
            int bmax = bmid;
            // On an odd count of diagonals apart, the searches meet on the forward one's step, else on the backward one's.
            bool odd = ((fmid - bmid) & 1) != 0;
            down[offset + fmid] = xoff;
            up[offset + bmid] = xlim;
            for (int step = 1; step <= limit; step++)
            {
                work += ((fmax - fmin + bmax - bmin) / 2) + 2;
                if (work > mostWork)
                {
                    return null;
                }
                // One more edit on each diagonal: past the stretch's corner the range shrinks instead, keeping its parity.
                if (fmin > dmin)
                {
                    fmin--;
                    down[offset + fmin - 1] = -1;
                }
                else
                {
                    fmin++;
                }
                if (fmax < dmax)
                {
                    fmax++;
                    down[offset + fmax + 1] = -1;
                }
                else
                {
                    fmax--;
                }
                for (int d = fmax; d >= fmin; d -= 2)
                {
                    int low = down[offset + d - 1];
                    int high = down[offset + d + 1];
                    int x = low < high ? high : low + 1;
                    int y = x - d;
                    while (x < xlim && y < ylim && a[x] == b[y])
                    {
                        x++;
                        y++;
                    }
                    down[offset + d] = x;
                    if (odd && bmin <= d && d <= bmax && up[offset + d] <= x)
                    {
                        return (x, y);
                    }
                }
                if (bmin > dmin)
                {
                    bmin--;
                    up[offset + bmin - 1] = int.MaxValue;
                }
                else
                {
                    bmin++;
                }
                if (bmax < dmax)
                {
                    bmax++;
                    up[offset + bmax + 1] = int.MaxValue;
                }
                else
                {
                    bmax--;
                }
                for (int d = bmax; d >= bmin; d -= 2)
                {
                    int low = up[offset + d - 1];
                    int high = up[offset + d + 1];
                    int x = low < high ? low : high - 1;
                    int y = x - d;
                    while (x > xoff && y > yoff && a[x - 1] == b[y - 1])
                    {
                        x--;
                        y--;
                    }
                    up[offset + d] = x;
                    if (!odd && fmin <= d && d <= fmax && x <= down[offset + d])
                    {
                        return (x, y);
                    }
                }
            }
            limit = Math.Min(steps, FarSteps);
            return Furthest(xoff, xlim, yoff, ylim, (fmin, fmax), (bmin, bmax));
        }

        /// <summary>Of the points the searches reached on their last step, the one furthest from the corner its search
        /// began at, forward or backward (xdiff's choice), or null where that is a corner of the stretch.</summary>
        private (int X, int Y)? Furthest(int xoff, int xlim, int yoff, int ylim, (int Min, int Max) forward, (int Min, int Max) backward)
        {
            int fbest = -1;
            int fx = xoff;
            for (int d = forward.Max; d >= forward.Min; d -= 2)
            {
                int x = Math.Min(down[offset + d], xlim);
                int y = x - d;
                if (y > ylim)
                {
                    (x, y) = (ylim + d, ylim);
                }
                if (x + y > fbest)
                {
                    (fbest, fx) = (x + y, x);
                }
            }
            int bbest = int.MaxValue;
            int bx = xlim;
            for (int d = backward.Max; d >= backward.Min; d -= 2)
            {
                int x = Math.Max(xoff, up[offset + d]);
                int y = x - d;
                if (y < yoff)
                {
                    (x, y) = (yoff + d, yoff);
                }
                if (x + y < bbest)
                {
                    (bbest, bx) = (x + y, x);
                }
            }
            (int X, int Y) split = xlim + ylim - bbest < fbest - (xoff + yoff) ? (fx, fbest - fx) : (bx, bbest - bx);
            return split == (xoff, yoff) || split == (xlim, ylim) ? null : split;
        }
    }
}
