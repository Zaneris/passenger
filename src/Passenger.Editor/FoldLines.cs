using System.Collections;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The folded regions of one text in its lines: the lines they hide as ranges in order, never touching, with the
/// lines hidden before each. Read from the folded regions alone (of a <see cref="FoldList"/>, passing over its runs with
/// none), then carried through each edit (<see cref="Through"/>), which reads again only the regions starting on the
/// lines it reaches. Never changed once made.</summary>
internal sealed class FoldLines
{
    public FoldLines(TextSnapshot text, IReadOnlyList<FoldRegion> folds)
        : this(text, folds, LineRanges.Of(Read(text, folds, 0, folds.Count)))
    {
    }

    private FoldLines(TextSnapshot text, IReadOnlyList<FoldRegion> folds, LineRanges hidden)
    {
        Text = text;
        Folds = folds;
        Hidden = hidden;
    }

    public TextSnapshot Text { get; }

    public IReadOnlyList<FoldRegion> Folds { get; }

    /// <summary>The lines the folds hide, each range shown on the line before it.</summary>
    public LineRanges Hidden { get; }

    public int HiddenCount => Hidden.Lines;

    /// <summary>A region's first line; past every line for one starting past the text.</summary>
    public static int StartLineOf(TextSnapshot text, FoldRegion region) => region.Start <= text.Length ? text.GetLineFromOffset(region.Start) : int.MaxValue;

    /// <summary>A region's last line; none for one ending past the text.</summary>
    public static int EndLineOf(TextSnapshot text, FoldRegion region) => region.End <= text.Length ? text.GetLineFromOffset(region.End) : -1;

    /// <summary>These lines for the text a change made and the regions carried through it, as many in the same order: the
    /// ranges before the lines its edits reach kept, those after them moved by the lines it added, and those between, with
    /// every region starting on their lines or the edits', read again where the regions now stand.</summary>
    public FoldLines Through(DocumentChangedEventArgs change, IReadOnlyList<FoldRegion> folds)
    {
        if (change.Edits.Count == 0)
        {
            return new FoldLines(change.After, folds, Hidden);
        }
        (int from, int to, _) = TextEdit.Reach(change.Edits);
        int first = Text.GetLineFromOffset(from);
        int last = Text.GetLineFromOffset(to);
        // A range ending before the edits' first line holds no region they reach, nor one starting past the line after their last.
        int reachedFrom = Hidden.FirstEndingAtOrAfter(first);
        int reachedTo = Hidden.FirstStartingAfter(last + 1);
        if (reachedFrom < reachedTo)
        {
            first = Math.Min(first, Hidden[reachedFrom].First - 1);
            last = Math.Max(last, Hidden[reachedTo - 1].Last);
        }
        int regionsFrom = Sorted.FirstAtOrAfter(Folds, static r => r.Start, Text.GetLineStart(first));
        int regionsTo = last + 1 < Text.LineCount ? Sorted.FirstAtOrAfter(Folds, static r => r.Start, Text.GetLineStart(last + 1)) : Folds.Count;
        List<(int First, int Last)>? read = Read(change.After, folds, regionsFrom, regionsTo);
        return new FoldLines(change.After, folds, Hidden.Replaced(reachedFrom, reachedTo, read, change.After.LineCount - Text.LineCount));
    }

    /// <summary>Whether a fold hides a line.</summary>
    public bool IsHidden(int line)
    {
        int k = RangeAtOrBefore(line);
        return k >= 0 && line <= Hidden[k].Last;
    }

    /// <summary>The line itself, or for one a fold hides the line its fold starts on, which shows.</summary>
    public int Shown(int line)
    {
        int k = RangeAtOrBefore(line);
        return k >= 0 && line <= Hidden[k].Last ? Hidden[k].First - 1 : line;
    }

    /// <summary>The row a line shows on among the lines left showing; a folded line is on its fold's first line's.</summary>
    public int RowOf(int line)
    {
        int k = RangeAtOrBefore(line);
        if (k < 0)
        {
            return line;
        }
        return line <= Hidden[k].Last ? Hidden[k].First - 1 - Hidden.LinesBefore(k) : line - Hidden.LinesBefore(k + 1);
    }

    /// <summary>The line a row of the lines left showing is, past the last row the lines past the end.</summary>
    public int LineOfRow(int row)
    {
        // A range comes before the row's line when its first line, less the lines folded before it, is at most the row.
        int low = Sorted.FirstAfter(Hidden.Count, Hidden, static (hidden, k) => hidden[k].First - hidden.LinesBefore(k), row);
        return row + Hidden.LinesBefore(low);
    }

    /// <summary>The last folded range starting at or before a line, or -1.</summary>
    public int RangeAtOrBefore(int line) => Hidden.FirstStartingAfter(line) - 1;

    /// <summary>The lines the folded regions from one place in the list up to another hide, those that overlap or follow
    /// at once joined; null with none.</summary>
    private static List<(int First, int Last)>? Read(TextSnapshot text, IReadOnlyList<FoldRegion> folds, int from, int to)
    {
        List<(int First, int Last)>? ranges = null;
        FoldList? runs = folds as FoldList;
        for (int i = runs?.NextFolded(from) ?? from; i < to; i = runs?.NextFolded(i + 1) ?? i + 1)
        {
            FoldRegion region = folds[i];
            if (!region.Folded)
            {
                continue;
            }
            int start = StartLineOf(text, region);
            int last = EndLineOf(text, region);
            // A region that hides nothing (its lines deleted, waiting for the regions found again) hides no line.
            if (start != int.MaxValue && last > start)
            {
                TextEditing.Join(ranges ??= [], start + 1, last);
            }
        }
        return ranges;
    }
}

/// <summary>Ranges of lines in order, never touching, kept in runs that the lists made from one another share, with the
/// lines the ranges before each hold: ranges put in the place of others (<see cref="Replaced"/>) copy the runs they are
/// in, the runs before them kept and, where as many are put as taken, those after them moved down whole by a shift each:
/// a run shared holds none of the ranges put. Never changed once made.</summary>
internal sealed class LineRanges : IReadOnlyList<(int First, int Last)>
{
    internal const int RunLength = 64;

    public static readonly LineRanges Empty = new([], 0, null);

    /// <summary>Every run <see cref="RunLength"/> ranges long but the last, so a range's run is its index's quotient.</summary>
    private readonly Run[] runs;

    private readonly RangeSums lines;

    private LineRanges(Run[] runs, int count, LineRanges? from)
    {
        this.runs = runs;
        Count = count;
        lines = Sums(0, static (_, first, last) => last - first + 1, from, from?.lines);
    }

    public int Count { get; }

    public (int First, int Last) this[int index] => runs[index / RunLength].At(index % RunLength);

    /// <summary>How many lines the ranges hold together.</summary>
    public int Lines => lines.Total;

    /// <summary>How many lines the ranges before the one at an index hold; at the count, all of them.</summary>
    public int LinesBefore(int index) => lines.Before(index);

    /// <summary>Ranges in order, never touching, as a list of runs.</summary>
    public static LineRanges Of(IReadOnlyList<(int First, int Last)>? ranges) => Empty.Replaced(0, 0, ranges, 0);

    /// <summary>The first range ending at a line or after it, by its place; the count with none.</summary>
    public int FirstEndingAtOrAfter(int line) => Sorted.FirstAtOrAfter(Count, this, static (ranges, k) => ranges[k].Last, line);

    /// <summary>The first range starting after a line, by its place; the count with none.</summary>
    public int FirstStartingAfter(int line) => Sorted.FirstAfter(Count, this, static (ranges, k) => ranges[k].First, line);

    /// <summary>The ranges with those from <paramref name="from"/> up to <paramref name="to"/> given again as
    /// <paramref name="given"/> (none where null), which stand in order between the ranges beside them, and those from
    /// <paramref name="to"/> on moved <paramref name="added"/> lines down.</summary>
    public LineRanges Replaced(int from, int to, IReadOnlyList<(int First, int Last)>? given, int added)
    {
        int gave = given?.Count ?? 0;
        if (from == to && gave == 0 && (added == 0 || to == Count))
        {
            return this;
        }
        bool even = gave == to - from;
        int count = Count - (to - from) + gave;
        if (count == 0)
        {
            return Empty;
        }
        // The runs before the first range given again are kept; with as many given as taken, those after the last move whole.
        int head = from / RunLength;
        int tail = even ? (to + RunLength - 1) / RunLength : runs.Length;
        Run[] made = new Run[((count - 1) / RunLength) + 1];
        Array.Copy(runs, made, head);
        int end = even ? Math.Min(tail * RunLength, count) : count;
        int at = head * RunLength;
        for (int run = head; at < end; run++)
        {
            (int First, int Last)[] ranges = new (int First, int Last)[Math.Min(RunLength, end - at)];
            for (int i = 0; i < ranges.Length; i++, at++)
            {
                if (at < from)
                {
                    ranges[i] = this[at];
                }
                else if (at < from + gave)
                {
                    ranges[i] = given![at - from];
                }
                else
                {
                    (int first, int last) = this[at - gave + to - from];
                    ranges[i] = (first + added, last + added);
                }
            }
            made[run] = new Run(ranges, 0);
        }
        for (int run = tail; run < runs.Length; run++)
        {
            made[run] = runs[run] with { Shift = runs[run].Shift + added };
        }
        return new LineRanges(made, count, this);
    }

    /// <summary>What <paramref name="count"/> says of each range's first and last line, summed over the ranges before each.
    /// Given the ranges these were made from and those ranges' sums, a run shared with them keeps its sums, so whoever
    /// gives them says the count of a shared run's lines stands.</summary>
    public RangeSums Sums<TState>(TState state, Func<TState, int, int, int> count, LineRanges? from = null, RangeSums? kept = null)
    {
        if (runs.Length == 0)
        {
            return RangeSums.None;
        }
        Run[]? shared = kept is null ? null : from?.runs;
        bool all = shared?.Length == runs.Length;
        for (int run = 0; run < runs.Length && all; run++)
        {
            all = ReferenceEquals(runs[run].Ranges, shared![run].Ranges);
        }
        if (all)
        {
            return kept!;
        }
        int[][] within = new int[runs.Length][];
        int[] before = new int[runs.Length + 1];
        for (int run = 0; run < runs.Length; run++)
        {
            Run held = runs[run];
            if (shared is not null && run < shared.Length && ReferenceEquals(held.Ranges, shared[run].Ranges))
            {
                within[run] = kept!.Within(run);
            }
            else
            {
                int[] sums = new int[held.Ranges.Length + 1];
                for (int i = 0; i < held.Ranges.Length; i++)
                {
                    (int first, int last) = held.At(i);
                    sums[i + 1] = sums[i] + count(state, first, last);
                }
                within[run] = sums;
            }
            before[run + 1] = before[run] + within[run][^1];
        }
        return new RangeSums(within, before);
    }

    /// <summary>Whether these are the same ranges as others, a run both share where it stood not read.</summary>
    public bool SameAs(LineRanges other)
    {
        if (Count != other.Count)
        {
            return false;
        }
        for (int run = 0; run < runs.Length; run++)
        {
            Run mine = runs[run];
            Run theirs = other.runs[run];
            if (ReferenceEquals(mine.Ranges, theirs.Ranges))
            {
                if (mine.Shift != theirs.Shift)
                {
                    return false;
                }
                continue;
            }
            for (int i = 0; i < mine.Ranges.Length; i++)
            {
                if (mine.At(i) != theirs.At(i))
                {
                    return false;
                }
            }
        }
        return true;
    }

    public IEnumerator<(int First, int Last)> GetEnumerator()
    {
        foreach (Run run in runs)
        {
            for (int i = 0; i < run.Ranges.Length; i++)
            {
                yield return run.At(i);
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Ranges as they stood when the run was made, and the lines the edits before them have added since.</summary>
    private readonly record struct Run((int First, int Last)[] Ranges, int Shift)
    {
        public (int First, int Last) At(int index)
        {
            (int first, int last) = Ranges[index];
            return (first + Shift, last + Shift);
        }
    }
}

/// <summary>What a count of each range of a <see cref="LineRanges"/> comes to over the ranges before each, kept by its
/// runs (<see cref="LineRanges.Sums"/>). Never changed once made.</summary>
internal sealed class RangeSums
{
    public static readonly RangeSums None = new([], [0]);

    /// <summary>Per run, the sums before each of its ranges; one more than them, the last the run's own.</summary>
    private readonly int[][] within;

    /// <summary>The sums of the runs before each; one more than the runs, the last all of them.</summary>
    private readonly int[] before;

    public RangeSums(int[][] within, int[] before)
    {
        this.within = within;
        this.before = before;
    }

    public int Total => before[^1];

    /// <summary>The sum over the ranges before the one at an index; at the count, over all of them.</summary>
    public int Before(int index)
    {
        if (within.Length == 0)
        {
            return 0;
        }
        int run = Math.Min(index / LineRanges.RunLength, within.Length - 1);
        return before[run] + within[run][index - (run * LineRanges.RunLength)];
    }

    /// <summary>A run's sums, for the ranges made from these that share the run.</summary>
    public int[] Within(int run) => within[run];
}
