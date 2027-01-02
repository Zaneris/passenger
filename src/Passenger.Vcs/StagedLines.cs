using System.Text;
using Passenger.Text;

namespace Passenger.Vcs;

/// <summary>What git's index is to hold of a file once lines of its change are staged or unstaged on top of what it
/// holds already. The index's text is read as the last commit's with parts of the file's change taken line by line, so
/// lines added at one place are told apart, and each part keeps the side it had unless it is chosen. A line it holds
/// that neither the last commit nor the file has (one edited since it was staged) gives way to the line it became, and
/// stays while that is not chosen.</summary>
internal sealed class StagedLines
{
    /// <summary>How many steps a stretch's lines are matched in at most: past it the lines are merged by their stretch.</summary>
    private const long MostSteps = 16_000_000;

    /// <summary>How many lines alike in all three may lie between changes matched together: a diff puts a line added among
    /// others like it at any of them, so the index's and the file's need not have one at the same place.</summary>
    private const int Near = 100;

    private readonly string[] head, held, file;
    private readonly IReadOnlyList<DiffHunk> changes;
    private readonly bool[] chosenNew, chosenOld;
    private readonly bool stages;
    private readonly List<string> lines = [];

    /// <summary>Whether the last line written had others after it in the index, whose break then is no end of the file's.</summary>
    private bool cut;

    private StagedLines(string[] head, string[] held, string[] file, IReadOnlyList<DiffHunk> changes, IReadOnlyList<DiffHunk> chosen, bool stages)
    {
        (this.head, this.held, this.file, this.changes, this.stages) = (head, held, file, changes, stages);
        chosenNew = new bool[file.Length];
        chosenOld = new bool[head.Length];
        foreach (DiffHunk hunk in chosen)
        {
            Array.Fill(chosenNew, true, hunk.NewStart, hunk.NewCount);
            Array.Fill(chosenOld, true, hunk.OldStart, hunk.OldCount);
        }
    }

    /// <summary>The index's lines with <paramref name="chosen"/>, parts of <paramref name="changes"/> (the last commit's
    /// lines against the file's), staged or, with <paramref name="stages"/> false, unstaged. Each line keeps its break. Null
    /// where the changes are not of these lines (a filter of git's stores others), or a stretch is too long to match.</summary>
    public static List<string>? Of(string[] head, string[] held, string[] file, IReadOnlyList<DiffHunk> changes, IReadOnlyList<DiffHunk> chosen, bool stages) =>
        AreOf(head, file, changes) ? new StagedLines(head, held, file, changes, chosen, stages).Merged() : null;

    private static bool AreOf(string[] head, string[] file, IReadOnlyList<DiffHunk> changes)
    {
        int old = 0, now = 0;
        foreach (DiffHunk hunk in changes.Append(new DiffHunk(head.Length, 0, file.Length, 0)))
        {
            if (hunk.OldStart - old != hunk.NewStart - now || hunk.OldStart + hunk.OldCount > head.Length || hunk.NewStart + hunk.NewCount > file.Length)
            {
                return false;
            }
            for (; old < hunk.OldStart; old++, now++)
            {
                if (!Alike(head[old], file[now]))
                {
                    return false;
                }
            }
            (old, now) = (hunk.OldStart + hunk.OldCount, hunk.NewStart + hunk.NewCount);
        }
        return true;
    }

    private List<string>? Merged()
    {
        IReadOnlyList<DiffHunk> staged = LineDiff.Hunks([.. head.Select(Bare)], [.. held.Select(Bare)]);
        int i = 0, j = 0, at = 0, heldAt = 0, fileAt = 0;
        while (i < staged.Count || j < changes.Count)
        {
            int start = Math.Min(i < staged.Count ? staged[i].OldStart : int.MaxValue, j < changes.Count ? changes[j].OldStart : int.MaxValue);
            int end = start, heldGrowth = 0, from = j;
            while (true)
            {
                if (i < staged.Count && staged[i].OldStart <= (long)end + Near)
                {
                    end = Math.Max(end, staged[i].OldStart + staged[i].OldCount);
                    heldGrowth += staged[i].NewCount - staged[i++].OldCount;
                }
                else if (j < changes.Count && changes[j].OldStart <= (long)end + Near)
                {
                    end = Math.Max(end, changes[j].OldStart + changes[j++].OldCount);
                }
                else
                {
                    break;
                }
            }
            // Lines no stretch reaches are the index's own, alike in the last commit but for their breaks.
            Keep(heldAt, start - at);
            (heldAt, fileAt) = (heldAt + start - at, fileAt + start - at);
            int count = end - start + heldGrowth;
            List<Item> items = Items(start, end, fileAt, from, j);
            if (!items.Any(item => item.Chosen))
            {
                Keep(heldAt, count);
            }
            else if (!Match(items, heldAt, count))
            {
                return null;
            }
            fileAt += items.Count(item => item.New >= 0);
            (at, heldAt) = (end, heldAt + count);
        }
        Keep(heldAt, held.Length - heldAt);
        return Ended();
    }

    private void Keep(int from, int count)
    {
        for (int line = from; line < from + count; line++)
        {
            Write(held[line], line);
        }
    }

    private void Write(string line, int heldLine = -1)
    {
        cut = heldLine >= 0 && heldLine < held.Length - 1;
        lines.Add(line);
    }

    /// <summary>The lines, each but the last ending in a break; the last, where lines after it went, with none where the file
    /// ends in none or, unstaging, where it is the last commit's last and that ends in none.</summary>
    private List<string> Ended()
    {
        string first = file.Concat(head).FirstOrDefault(line => Bare(line).Length < line.Length) ?? "\n";
        string broken = first[Bare(first).Length..];
        for (int i = 0; i < lines.Count - 1; i++)
        {
            lines[i] = Bare(lines[i]).Length == lines[i].Length ? lines[i] + broken : lines[i];
        }
        if (cut && lines.Count > 0 && (stages ? file : head) is [.., { } last] && Bare(last).Length == last.Length && (stages || Alike(lines[^1], last)))
        {
            lines[^1] = Bare(lines[^1]);
        }
        return lines;
    }

    /// <summary>A line of a stretch: one both sides have, one of the last commit replaced or deleted, or one added
    /// (<paramref name="Old"/> and <paramref name="New"/> by their lines, -1 for none).</summary>
    private readonly record struct Item(int Old, int New, bool IsChange, bool Chosen);

    private List<Item> Items(int start, int end, int fileAt, int from, int to)
    {
        List<Item> items = [];
        int old = start;
        for (int i = from; i < to; i++)
        {
            DiffHunk hunk = changes[i];
            Both(hunk.OldStart);
            for (int k = 0; k < Math.Max(hunk.OldCount, hunk.NewCount); k++)
            {
                int was = k < hunk.OldCount ? hunk.OldStart + k : -1;
                int now = k < hunk.NewCount ? hunk.NewStart + k : -1;
                items.Add(new Item(was, now, true, now >= 0 ? chosenNew[now] : chosenOld[was]));
            }
            (old, fileAt) = (hunk.OldStart + hunk.OldCount, hunk.NewStart + hunk.NewCount);
        }
        Both(end);
        return items;

        void Both(int until)
        {
            while (old < until)
            {
                items.Add(new Item(old++, fileAt++, false, false));
            }
        }
    }

    /// <summary>How the index has a line of a stretch: as the last commit, as the file, or neither.</summary>
    private enum Side : byte
    {
        Neither,
        Old,
        New,

        /// <summary>A line of the index's own, which no line of the stretch is.</summary>
        Own,
    }

    /// <summary>Writes a stretch: its lines matched to the index's with the fewest the index has of its own or lacks, and of
    /// two such ways the one that has the chosen ones still to stage, or to unstage. False where that takes too many steps.</summary>
    private bool Match(List<Item> items, int from, int count)
    {
        int width = count + 1;
        if ((long)(items.Count + 1) * width > MostSteps)
        {
            return false;
        }
        const long Lacking = 1L << 32;
        Side[] ways = new Side[(items.Count + 1) * width];
        long[] costs = new long[width];
        for (int j = 1; j < width; j++)
        {
            (costs[j], ways[j]) = (j * Lacking, Side.Own);
        }
        for (int i = 1; i <= items.Count; i++)
        {
            Item item = items[i - 1];
            // A line only added is as the last commit, and one only deleted as the file, where the index has nothing of it.
            (Side absent, long lacks) = (item.Old, item.New) switch { (-1, _) => (Side.Old, 0L), (_, -1) => (Side.New, 0L), _ => (Side.Neither, Lacking) };
            long corner = costs[0];
            for (int j = 0; j < width; j++)
            {
                long over = costs[j];
                long best = over + lacks + Against(item, absent);
                Side way = absent;
                if (j > 0 && item.Old >= 0 && Alike(head[item.Old], held[from + j - 1]) && corner + Against(item, Side.Old) is long old && old <= best)
                {
                    (best, way) = (old, Side.Old);
                }
                if (j > 0 && item.New >= 0 && item.IsChange && Alike(file[item.New], held[from + j - 1]) && corner + Against(item, Side.New) is long now && now <= best)
                {
                    (best, way) = (now, Side.New);
                }
                if (j > 0 && costs[j - 1] + Lacking < best)
                {
                    (best, way) = (costs[j - 1] + Lacking, Side.Own);
                }
                (costs[j], corner) = (best, over);
                ways[(i * width) + j] = way;
            }
        }
        List<(int Item, int Held, Side Side)> path = [];
        for ((int i, int j) = (items.Count, count); i > 0 || j > 0;)
        {
            Side way = ways[(i * width) + j];
            bool takes = way is Side.Own || i > 0 && way is Side.Old && items[i - 1].Old >= 0 || i > 0 && way is Side.New && items[i - 1].New >= 0;
            path.Add((way is Side.Own ? -1 : i - 1, takes ? from + j - 1 : -1, way));
            i -= way is Side.Own ? 0 : 1;
            j -= takes ? 1 : 0;
        }
        path.Reverse();
        WriteMatched(items, path);
        return true;

        long Against(Item item, Side side) => item.Chosen && side == (stages ? Side.New : Side.Old) ? 1 : 0;
    }

    /// <summary>Writes a stretch's lines as matched, run by run between lines the index shares with either side.</summary>
    private void WriteMatched(List<Item> items, List<(int Item, int Held, Side Side)> path)
    {
        for (int at = 0; at < path.Count;)
        {
            int end = at;
            while (end < path.Count && (path[end].Held < 0 || path[end].Side is Side.Own))
            {
                end++;
            }
            WriteRun(items, path.GetRange(at, end - at));
            if (end < path.Count)
            {
                WriteItem(items[path[end].Item], path[end].Held, path[end].Side);
            }
            at = end + 1;
        }
    }

    private void WriteRun(List<Item> items, List<(int Item, int Held, Side Side)> run)
    {
        List<Item> lacked = [.. run.Where(step => step.Item >= 0).Select(step => items[step.Item])];
        int[] own = [.. run.Where(step => step.Item < 0).Select(step => step.Held)];
        // Each of the index's own lines stands where the line of the file it became does.
        ILookup<int, int> became = Partners(own, lacked).Select((to, i) => (to, own[i])).ToLookup(p => p.to, p => p.Item2);
        foreach (int line in became[-1])
        {
            Write(held[line], line);
        }
        for (int i = 0; i < lacked.Count; i++)
        {
            Item item = lacked[i];
            foreach (int line in item.Chosen ? [] : became[i])
            {
                Write(held[line], line);
            }
            WriteItem(item, -1, item.Old < 0 ? Side.Old : item.New < 0 ? Side.New : Side.Neither);
        }
    }

    /// <summary>For each of the index's own lines of a run, which of the file's lines it lacks there is the most like it, in
    /// their order; -1 with none left.</summary>
    private List<int> Partners(int[] own, List<Item> lacked)
    {
        List<int> partners = [];
        int from = 0;
        for (int i = 0; i < own.Length; i++)
        {
            int found = -1;
            double most = -1;
            for (int k = from; k < lacked.Count; k++)
            {
                if (lacked[k].New >= 0 && Likeness(held[own[i]], file[lacked[k].New]) is double like && like > most)
                {
                    (found, most) = (k, like);
                }
            }
            partners.Add(found);
            from = found < 0 ? from : found;
        }
        return partners;
    }

    private void WriteItem(Item item, int heldLine, Side side)
    {
        Side to = !item.Chosen ? side : stages ? Side.New : Side.Old;
        int line = to is Side.Old ? item.Old : to is Side.New ? item.New : -1;
        if (to == side && heldLine >= 0)
        {
            Write(held[heldLine], heldLine);
        }
        else if (line >= 0)
        {
            Write(to is Side.Old ? head[line] : file[line]);
        }
        else if (to != side)
        {
            cut = true;
        }
    }

    /// <summary>How much of two lines is alike, from their start and from their end, of the longer's length.</summary>
    private static double Likeness(string line, string other)
    {
        ReadOnlySpan<char> one = Bare(line).AsSpan().Trim(), two = Bare(other).AsSpan().Trim();
        int start = one.CommonPrefixLength(two);
        int end = 0;
        while (end < Math.Min(one.Length, two.Length) - start && one[^(end + 1)] == two[^(end + 1)])
        {
            end++;
        }
        return (double)(start + end) / Math.Max(1, Math.Max(one.Length, two.Length));
    }

    private static bool Alike(string line, string other) => Bare(line) == Bare(other);

    /// <summary>A line without the break that ends it.</summary>
    private static string Bare(string line) => line.EndsWith("\r\n", StringComparison.Ordinal) ? line[..^2] : line.Length > 0 && line[^1] is '\n' or '\r' ? line[..^1] : line;
}
