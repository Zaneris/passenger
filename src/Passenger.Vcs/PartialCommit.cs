using System.Globalization;
using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Vcs;

/// <summary>A file's chosen changes, tied to the texts reviewed so a later edit cannot silently enter the commit: each a
/// change of <see cref="FileDiff.Hunks"/> whole, or a part of one chosen line by line (<see cref="LinesChosen"/>).</summary>
public sealed record PartialCommit(FileDiff Diff, IReadOnlyList<DiffHunk> Hunks, string? From = null)
{
    /// <summary>The encoding the file is read in where its editor has one, chosen or found, in which its bytes make the text the
    /// changes are of; null to find it from them.</summary>
    public Encoding? ReadAs { get; init; }

    /// <summary>The last commit's text with just the chosen changes, retaining each side's line separators.</summary>
    public string Content()
    {
        string after = Diff.Text.ToString();
        LineStarts oldStarts = new(Diff.Head);
        LineStarts newStarts = new(after);
        StringBuilder content = new();
        int copied = 0;
        bool bare = false;
        foreach (DiffHunk hunk in Hunks.OrderBy(h => h.OldStart).ThenBy(h => h.NewStart))
        {
            int start = Offset(oldStarts, Diff.Head.Length, hunk.OldStart);
            int end = Offset(oldStarts, Diff.Head.Length, hunk.OldStart + hunk.OldCount);
            int added = Offset(newStarts, after.Length, hunk.NewStart);
            int addedEnd = Offset(newStarts, after.Length, hunk.NewStart + hunk.NewCount);
            bare |= hunk.NewCount == 0 && added == after.Length && after.Length > 0 && after[^1] != '\n';
            Append(Diff.Head, copied, start - copied);
            Append(after, added, addedEnd - added);
            copied = end;
        }
        Append(Diff.Head, copied, Diff.Head.Length - copied);
        // The last lines deleted from a file that ends in no break leave it ending in none, unless one of them stays.
        if (bare && copied == Diff.Head.Length && content.Length > 0 && content[^1] == '\n')
        {
            content.Length -= content.Length > 1 && content[^2] == '\r' ? 2 : 1;
        }
        return content.ToString();

        // A line that ended its own text in no break ends in one where others follow it.
        void Append(string text, int from, int count)
        {
            if (count > 0 && content.Length > 0 && content[^1] != '\n')
            {
                string broken = text.Contains('\n') ? text : after;
                content.Append(broken.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
            }
            content.Append(text, from, count);
        }
    }

    /// <summary>The changes of <paramref name="next"/>, another text of the file against the same last commit, that the
    /// chosen ones still make: each touching a chosen change's lines of the last commit and no change left out. None
    /// where the last commit's text is another.</summary>
    public IReadOnlyList<DiffHunk> Following(FileDiff next)
    {
        if (!ReferenceEquals(next.Head, Diff.Head) && next.Head != Diff.Head)
        {
            return [];
        }
        HashSet<DiffHunk> chosen = [.. Hunks];
        List<DiffHunk> kept = [];
        int at = 0;
        foreach (DiffHunk hunk in next.Hunks)
        {
            while (at < Diff.Hunks.Count && End(Diff.Hunks[at]) < hunk.OldStart)
            {
                at++;
            }
            bool taken = false;
            bool left = false;
            for (int i = at; i < Diff.Hunks.Count && Diff.Hunks[i].OldStart <= End(hunk); i++)
            {
                taken |= chosen.Contains(Diff.Hunks[i]);
                left |= !chosen.Contains(Diff.Hunks[i]);
            }
            if (taken && !left)
            {
                kept.Add(hunk);
            }
        }
        return kept;
    }

    /// <summary>The changes of <paramref name="diff"/> that lines of the file as it is now name, as "3,12-14" (lines
    /// counted from 1), chosen line by line (<see cref="LinesChosen"/>): a change one that only deletes lines met by either
    /// line beside where they were. Why not, saying where the changes are, where the ranges do not read or one touches no
    /// change.</summary>
    public static (IReadOnlyList<DiffHunk> Hunks, string? Why) Touched(FileDiff diff, string ranges)
    {
        List<(int First, int Last)> lines = [];
        foreach (string given in ranges.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (Range(given) is not (int first, int last))
            {
                return ([], $"{given} is not a line or a range of lines, as 3 or 12-14");
            }
            if (!diff.Hunks.Any(h => Lines(h).First <= last && Lines(h).Last >= first))
            {
                string where = diff.Hunks.Count == 0 ? "it has none" : $"{(diff.Hunks.Count == 1 ? "its one change is" : "its changes are")} at {Plural.Listed([.. diff.Hunks.Select(Placed)])}";
                return ([], $"no change is at line{(first == last ? string.Create(CultureInfo.InvariantCulture, $" {first}") : string.Create(CultureInfo.InvariantCulture, $"s {first}-{last}"))}: {where}");
            }
            lines.Add((first - 1, last - 1));
        }
        return lines.Count == 0 ? ([], "no lines are named") : (LinesChosen(diff, lines, []), null);

        static (int, int)? Range(string given)
        {
            string[] ends = given.Split('-', StringSplitOptions.TrimEntries);
            return ends.Length <= 2 && Line(ends[0], out int first) && Line(ends[^1], out int last) && first <= last ? (first, last) : null;
        }

        static bool Line(string text, out int line) =>
            int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out line) && line > 0;

        // A deletion lies between the line before it and the line after, which is where a unified diff's "+N,0" names it.
        static (int First, int Last) Lines(DiffHunk hunk) => hunk.NewCount == 0 ? (Math.Max(1, hunk.NewStart), hunk.NewStart + 1) : (hunk.NewStart + 1, hunk.NewStart + hunk.NewCount);
    }

    /// <summary>Where a change of a diff lies in the file as it is now, by the lines an agent names it by, from 1.</summary>
    public static string Placed(DiffHunk hunk) => hunk.NewCount switch
    {
        0 => hunk.NewStart == 0 ? "before line 1" : string.Create(CultureInfo.InvariantCulture, $"between lines {hunk.NewStart} and {hunk.NewStart + 1}"),
        1 => string.Create(CultureInfo.InvariantCulture, $"line {hunk.NewStart + 1}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"lines {hunk.NewStart + 1}-{hunk.NewStart + hunk.NewCount}"),
    };

    /// <summary>The changes of <paramref name="diff"/> that chosen lines take, from 0: of <paramref name="file"/>'s lines
    /// of the file as it is now, a changed line its replacement and an added line itself; of <paramref name="head"/>'s
    /// lines of the last commit, a changed line its replacement and a deleted line its deletion. A change every line of
    /// one side of is chosen, or one that only deletes lines a file's line beside it is, goes whole; any other only as
    /// its lines chosen, a change's lines paired in order, its replaced lines first and the rest added or deleted.</summary>
    public static IReadOnlyList<DiffHunk> LinesChosen(FileDiff diff, IReadOnlyList<(int First, int Last)> file, IReadOnlyList<(int First, int Last)> head)
    {
        List<DiffHunk> chosen = [];
        foreach (DiffHunk hunk in diff.Hunks)
        {
            bool[] mine = [.. Enumerable.Range(hunk.NewStart, hunk.NewCount).Select(line => file.Any(r => r.First <= line && line <= r.Last))];
            bool[] theirs = [.. Enumerable.Range(hunk.OldStart, hunk.OldCount).Select(line => head.Any(r => r.First <= line && line <= r.Last))];
            bool deletionMet = hunk.NewCount == 0 && file.Any(r => r.First <= hunk.NewStart && r.Last >= hunk.NewStart - 1);
            if (deletionMet || mine.Length > 0 && mine.All(m => m) || theirs.Length > 0 && theirs.All(t => t))
            {
                chosen.Add(hunk);
                continue;
            }
            int paired = Math.Min(hunk.OldCount, hunk.NewCount);
            for (int i = 0; i < paired; i++)
            {
                if (mine[i] || theirs[i])
                {
                    chosen.Add(new DiffHunk(hunk.OldStart + i, 1, hunk.NewStart + i, 1));
                }
            }
            for (int i = paired; i < hunk.NewCount; i++)
            {
                if (mine[i])
                {
                    chosen.Add(new DiffHunk(hunk.OldStart + paired, 0, hunk.NewStart + i, 1));
                }
            }
            for (int i = paired; i < hunk.OldCount; i++)
            {
                if (theirs[i])
                {
                    chosen.Add(new DiffHunk(hunk.OldStart + i, 1, hunk.NewStart + paired, 0));
                }
            }
        }
        return chosen;
    }

    /// <summary>A change's parts line by line, as <see cref="LinesChosen"/> pairs them: each replaced line with its
    /// replacement, then the lines added together, or each line deleted.</summary>
    private static IEnumerable<DiffHunk> Parts(DiffHunk hunk)
    {
        int paired = Math.Min(hunk.OldCount, hunk.NewCount);
        for (int i = 0; i < paired; i++)
        {
            yield return new DiffHunk(hunk.OldStart + i, 1, hunk.NewStart + i, 1);
        }
        if (hunk.NewCount > paired)
        {
            yield return new DiffHunk(hunk.OldStart + paired, 0, hunk.NewStart + paired, hunk.NewCount - paired);
        }
        for (int i = paired; i < hunk.OldCount; i++)
        {
            yield return new DiffHunk(hunk.OldStart + i, 1, hunk.NewStart + paired, 0);
        }
    }

    /// <summary>What the index is to hold of a file once a commit took some of its changes, each text as git keeps it:
    /// <paramref name="staged"/>, what it held, with the changes <paramref name="committed"/> made to the last commit's
    /// <paramref name="head"/> taken in, so a staged change the commit left out stays staged. Where both changed the same
    /// lines of the last commit, the committed lines are taken. Null where the three can't be read alike: UTF-16 or UTF-32
    /// (by a byte order mark) in one but not all, or a wide text that does not read back byte for byte.</summary>
    public static byte[]? Restaged(byte[] head, byte[] staged, byte[] committed) =>
        Merged([head, staged, committed], texts => Restaged(texts[0], texts[1], texts[2]));

    /// <summary>What the index is to hold of a file once the chosen changes are staged on top of what it held or, with
    /// <paramref name="stages"/> false, taken out of it, line by line (<see cref="StagedLines"/>), each text as git keeps
    /// it: the last commit's, the index's and the <paramref name="file"/>'s the changes are of. Null where they can't be read
    /// alike, or their lines are not those the changes are of.</summary>
    public byte[]? Staged(byte[] head, byte[] held, byte[] file, bool stages) =>
        Merged([head, held, file], texts => StagedLines.Of(texts[0], texts[1], texts[2], Diff.Hunks, Hunks, stages));

    /// <summary>Texts as git keeps them merged by their lines; null where they can't be read alike.</summary>
    private static byte[]? Merged(byte[][] texts, Func<string[][], List<string>?> merge)
    {
        Encoding? wide = Wide(texts[0]);
        // Latin-1 gives each byte a character of its own, so a UTF-8 or 8-bit text splits at its line feeds and comes back whole.
        Encoding reading = wide ?? Encoding.Latin1;
        if (!texts.All(bytes => Wide(bytes)?.CodePage == wide?.CodePage && reading.GetBytes(reading.GetString(bytes)).AsSpan().SequenceEqual(bytes)))
        {
            return null;
        }
        return merge([.. texts.Select(bytes => Lines(reading.GetString(bytes)))]) is { } merged ? reading.GetBytes(string.Concat(merged)) : null;
    }

    /// <summary><see cref="Restaged(byte[], byte[], byte[])"/> over lines that keep their breaks. Changes of the two
    /// sides that only meet, one ending where the other begins, are both taken; those that share a line of the last
    /// commit, or both add lines at one place, make one stretch, which is the committed side's where it changed any of it.</summary>
    private static List<string> Restaged(string[] head, string[] staged, string[] committed)
    {
        IReadOnlyList<DiffHunk> kept = LineDiff.Hunks(head, staged);
        IReadOnlyList<DiffHunk> taken = LineDiff.Hunks(head, committed);
        List<string> lines = [];
        int at = 0;
        int i = 0;
        int j = 0;
        int keptShift = 0;
        int takenShift = 0;
        while (i < kept.Count || j < taken.Count)
        {
            // The stretch begins at the first change left, one adding lines before one replacing lines at the same place.
            bool keptFirst = j == taken.Count || i < kept.Count && (kept[i].OldStart, kept[i].OldCount > 0).CompareTo((taken[j].OldStart, taken[j].OldCount > 0)) <= 0;
            DiffHunk first = keptFirst ? kept[i++] : taken[j++];
            int start = first.OldStart;
            int end = End(first);
            int keptGrowth = keptFirst ? first.NewCount - first.OldCount : 0;
            int takenGrowth = keptFirst ? 0 : first.NewCount - first.OldCount;
            bool anyTaken = !keptFirst;
            while (true)
            {
                if (i < kept.Count && Overlaps(kept[i], start, end))
                {
                    end = Math.Max(end, End(kept[i]));
                    keptGrowth += kept[i].NewCount - kept[i].OldCount;
                    i++;
                }
                else if (j < taken.Count && Overlaps(taken[j], start, end))
                {
                    end = Math.Max(end, End(taken[j]));
                    takenGrowth += taken[j].NewCount - taken[j].OldCount;
                    anyTaken = true;
                    j++;
                }
                else
                {
                    break;
                }
            }
            lines.AddRange(head.AsSpan(at, start - at));
            lines.AddRange(anyTaken ? committed.AsSpan(start + takenShift, end - start + takenGrowth) : staged.AsSpan(start + keptShift, end - start + keptGrowth));
            at = end;
            keptShift += keptGrowth;
            takenShift += takenGrowth;
        }
        lines.AddRange(head.AsSpan(at));
        return lines;
    }

    /// <summary>What the index is to hold of a file once some of its changes are taken out of it, each text as git keeps it:
    /// <paramref name="staged"/>, what it held, with each part of its changes from the last commit's <paramref name="head"/>
    /// (<see cref="Parts"/>, lines added together one part) that shares lines of the last commit with one of
    /// <paramref name="changes"/> (by their lines there) put back as the last commit has it. Null where the two can't be
    /// read alike, as <see cref="Restaged(byte[], byte[], byte[])"/>.</summary>
    public static byte[]? Unstaged(byte[] head, byte[] staged, IReadOnlyList<DiffHunk> changes) =>
        Merged([head, staged], texts => Unstaged(texts[0], texts[1], changes));

    private static List<string> Unstaged(string[] before, string[] held, IReadOnlyList<DiffHunk> changes)
    {
        List<string> lines = [];
        int at = 0;
        foreach (DiffHunk part in LineDiff.Hunks(before, held).SelectMany(Parts))
        {
            bool taken = changes.Any(c => Overlaps(part, c.OldStart, End(c)) || Overlaps(c, part.OldStart, End(part)));
            lines.AddRange(before.AsSpan(at, part.OldStart - at));
            lines.AddRange(taken ? before.AsSpan(part.OldStart, part.OldCount) : held.AsSpan(part.NewStart, part.NewCount));
            at = End(part);
        }
        lines.AddRange(before.AsSpan(at));
        return lines;
    }

    /// <summary>A text's encoding where it is UTF-16 or UTF-32, by its byte order mark; null for any other.</summary>
    private static Encoding? Wide(byte[] bytes) => FileText.Bom(bytes) is { CodePage: not 65001 } encoding ? encoding : null;

    /// <summary>Whether a change of the last commit's lines meets a stretch of them: lines added at a place meet a stretch
    /// only inside it, and lines added at that same place.</summary>
    private static bool Overlaps(DiffHunk hunk, int start, int end) => (hunk.OldCount > 0, start < end) switch
    {
        (true, true) => hunk.OldStart < end && start < End(hunk),
        (true, false) => hunk.OldStart < start && start < End(hunk),
        (false, true) => start < hunk.OldStart && hunk.OldStart < end,
        (false, false) => hunk.OldStart == start,
    };

    /// <summary>A text's lines, each with the break that ends it: a line feed, or a carriage return in a text of those alone.</summary>
    private static string[] Lines(string text)
    {
        List<string> lines = [];
        char ending = text.Contains('\n', StringComparison.Ordinal) ? '\n' : '\r';
        for (int start = 0; start < text.Length;)
        {
            int feed = text.IndexOf(ending, start);
            int end = feed < 0 ? text.Length : feed + 1;
            lines.Add(text[start..end]);
            start = end;
        }
        return [.. lines];
    }

    private static int End(DiffHunk hunk) => hunk.OldStart + hunk.OldCount;

    private static int Offset(LineStarts starts, int length, int line) => line < starts.Count ? starts[line] : length;
}
