using System.Collections;
using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A file's one blame carried through its edits: the lines as git blamed the text it read, and the changes made
/// since, taken in only as it is read (<see cref="Now"/>), so a key costs a change kept. A line an edit touched or made is
/// one not committed yet, as git blames a working tree's; the lines it did not touch keep their commits. A change is
/// carried at the cost of the lines it reached (<see cref="Runs"/>), never a copy of the file's.</summary>
internal sealed class CarriedBlame(IReadOnlyList<BlameLine> lines, TextSnapshot text)
{
    /// <summary>What git says of a line not committed yet.</summary>
    private static readonly BlameLine Uncommitted = new(new string('0', 40), "Not Committed Yet", default, string.Empty);

    private readonly List<DocumentChangedEventArgs> since = [];
    private readonly List<Splice> splices = [];
    private Runs lines = Runs.Of(lines);
    private TextSnapshot text = text;

    /// <summary>Keeps a change of the text to take in as the blame is next read.</summary>
    public void Follow(DocumentChangedEventArgs change) => since.Add(change);

    /// <summary>The blame of the text as it stands, line by line: the changes kept since taken in, in order, from the text
    /// blamed; null where they no longer lead to it.</summary>
    public IReadOnlyList<BlameLine>? Now(TextSnapshot now)
    {
        foreach (DocumentChangedEventArgs change in since)
        {
            if (ReferenceEquals(change.Before, text))
            {
                lines = lines.Spliced(Splices(change, lines.Count));
                text = change.After;
            }
        }
        since.Clear();
        return ReferenceEquals(text, now) ? lines : null;
    }

    /// <summary>What a change does to a text's blame of <paramref name="count"/> lines, in the order of its lines: the lines
    /// each run of edits touched, as they stand after it, not committed yet in place of those they were; a line that lines
    /// were put in above or below (a paste at its start, Enter at its end) kept as it was.</summary>
    private List<Splice> Splices(DocumentChangedEventArgs change, int count)
    {
        TextSnapshot before = change.Before;
        IReadOnlyList<TextEdit> edits = change.Edits;
        splices.Clear();
        int i = 0;
        while (i < edits.Count)
        {
            int first = before.GetLineFromOffset(edits[i].Start);
            int last = before.GetLineFromOffset(edits[i].End);
            int added = Breaks(edits[i].Text) - (last - first);
            int j = i + 1;
            while (j < edits.Count && before.GetLineFromOffset(edits[j].Start) <= last)
            {
                int end = before.GetLineFromOffset(edits[j].End);
                added += Breaks(edits[j].Text) - (end - before.GetLineFromOffset(edits[j].Start));
                last = Math.Max(last, end);
                j++;
            }
            LineSpan at = before.GetLine(first);
            bool lone = j == i + 1 && edits[i].Length == 0 && added > 0;
            // Whole lines put in before a line's start, or after its end, leave the line as it was.
            splices.Add(lone && edits[i].Start == at.Start && edits[i].Text.EndsWith('\n') ? new Splice(Math.Min(first, count), 0, added)
                : lone && edits[i].Start == at.End && edits[i].Text.StartsWith('\n') ? new Splice(Math.Min(first + 1, count), 0, added)
                : new Splice(Math.Min(first, count), Math.Min(last + 1, count) - Math.Min(first, count), last - first + 1 + added));
            i = j;
        }
        return splices;
    }

    private static int Breaks(string text) => text.AsSpan().Count('\n');

    /// <summary><see cref="Removed"/> lines from line <see cref="At"/> on of a blame, from zero, in the place of which go
    /// <see cref="Added"/> lines not committed yet.</summary>
    private readonly record struct Splice(int At, int Removed, int Added);

    /// <summary>A file's lines' commits in order: stretches of git's answer as it gave them and stretches of lines not
    /// committed yet, in chunks that the blames carried through later changes share. A change makes again only the chunks
    /// holding the lines it reached, every other chunk kept, so it costs those lines and a list of the chunks whatever the
    /// file's length. A line is found by halving. Never changed once made.</summary>
    private sealed class Runs : IReadOnlyList<BlameLine>
    {
        private const int ChunkLength = 32;

        /// <summary>Git's answer, line by line, which the stretches of committed lines are of.</summary>
        private readonly IReadOnlyList<BlameLine> blamed;

        private readonly Chunk[] chunks;

        /// <summary>How many lines the chunks before each hold; one more than the chunks, the last all of them.</summary>
        private readonly int[] before;

        private Runs(IReadOnlyList<BlameLine> blamed, Chunk[] chunks)
        {
            this.blamed = blamed;
            this.chunks = chunks;
            before = new int[chunks.Length + 1];
            for (int k = 0; k < chunks.Length; k++)
            {
                before[k + 1] = before[k] + chunks[k].Count;
            }
        }

        public static Runs Of(IReadOnlyList<BlameLine> blamed) => new(blamed, blamed.Count == 0 ? [] : [Chunk.Of([new Run(0, blamed.Count)])]);

        public int Count => before[^1];

        public BlameLine this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                int k = Sorted.FirstAfter<int>(before, index) - 1;
                Chunk chunk = chunks[k];
                int line = index - before[k];
                int r = Sorted.FirstAfter<int>(chunk.Before, line) - 1;
                return Line(chunk.Runs[r], line - chunk.Before[r]);
            }
        }

        /// <summary>The lines with each splice made, in order: the chunks holding the lines a run of splices reaches made
        /// again from their stretches, cut where the splices cut them, the rest of the chunks as they are.</summary>
        public Runs Spliced(List<Splice> splices)
        {
            if (splices.Count == 0)
            {
                return this;
            }
            List<Run> runs = [];
            if (chunks.Length == 0)
            {
                foreach (Splice splice in splices)
                {
                    Add(runs, new Run(-1, splice.Added));
                }
                return new Runs(blamed, [.. Chunked(runs, [])]);
            }
            List<Chunk> made = new(chunks.Length + 2);
            int kept = 0;
            int s = 0;
            while (s < splices.Count)
            {
                int first = ChunkOf(splices[s].At);
                int last = ChunkOf(LastLine(splices[s]));
                int t = s + 1;
                while (t < splices.Count && ChunkOf(splices[t].At) <= last)
                {
                    last = Math.Max(last, ChunkOf(LastLine(splices[t])));
                    t++;
                }
                for (; kept < first; kept++)
                {
                    made.Add(chunks[kept]);
                }
                runs.Clear();
                Cursor cursor = new(this, first);
                int at = before[first];
                for (int i = s; i < t; i++)
                {
                    cursor.Keep(runs, at, splices[i].At);
                    Add(runs, new Run(-1, splices[i].Added));
                    at = splices[i].At + splices[i].Removed;
                }
                cursor.Keep(runs, at, before[last + 1]);
                Chunked(runs, made);
                kept = last + 1;
                s = t;
            }
            for (; kept < chunks.Length; kept++)
            {
                made.Add(chunks[kept]);
            }
            return new Runs(blamed, [.. made]);
        }

        public IEnumerator<BlameLine> GetEnumerator()
        {
            foreach (Chunk chunk in chunks)
            {
                foreach (Run run in chunk.Runs)
                {
                    for (int i = 0; i < run.Count; i++)
                    {
                        yield return Line(run, i);
                    }
                }
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private BlameLine Line(Run run, int index) => run.From < 0 ? Uncommitted : blamed[run.From + index];

        /// <summary>The chunk holding a line, the last for the place after every line.</summary>
        private int ChunkOf(int line) => line >= Count ? chunks.Length - 1 : Sorted.FirstAfter<int>(before, line) - 1;

        /// <summary>The last line a splice takes out, or the line it puts lines in before.</summary>
        private static int LastLine(Splice splice) => splice.Removed > 0 ? splice.At + splice.Removed - 1 : splice.At;

        /// <summary>A stretch put after those made so far, one with the last where they go on from it.</summary>
        private static void Add(List<Run> runs, Run run)
        {
            if (run.Count == 0)
            {
                return;
            }
            if (runs.Count > 0)
            {
                Run last = runs[^1];
                if ((last.From < 0 && run.From < 0) || (last.From >= 0 && last.From + last.Count == run.From))
                {
                    runs[^1] = last with { Count = last.Count + run.Count };
                    return;
                }
            }
            runs.Add(run);
        }

        /// <summary>Stretches gathered into chunks of at most <see cref="ChunkLength"/>, as even as they cut, after those made.</summary>
        private static List<Chunk> Chunked(List<Run> runs, List<Chunk> made)
        {
            Span<Run> all = CollectionsMarshal.AsSpan(runs);
            int count = (all.Length + ChunkLength - 1) / ChunkLength;
            for (int k = 0; k < count; k++)
            {
                int from = all.Length * k / count;
                int to = all.Length * (k + 1) / count;
                made.Add(Chunk.Of(all[from..to].ToArray()));
            }
            return made;
        }

        /// <summary>The lines of the chunks from one on read forward, a stretch at a time.</summary>
        private struct Cursor(Runs lines, int chunk)
        {
            private int chunk = chunk;
            private int run;
            private int start = lines.before[chunk];

            /// <summary>The lines from <paramref name="from"/> up to <paramref name="to"/> put after those made, as stretches
            /// of those they stand in; never a line before one read already.</summary>
            public void Keep(List<Run> runs, int from, int to)
            {
                while (from < to)
                {
                    Run at = lines.chunks[chunk].Runs[run];
                    if (start + at.Count <= from)
                    {
                        start += at.Count;
                        run++;
                        if (run == lines.chunks[chunk].Runs.Length)
                        {
                            chunk++;
                            run = 0;
                        }
                        continue;
                    }
                    int taken = Math.Min(to, start + at.Count) - from;
                    Add(runs, new Run(at.From < 0 ? -1 : at.From + from - start, taken));
                    from += taken;
                }
            }
        }
    }

    /// <summary>A stretch of lines: <see cref="Count"/> of git's answer from <see cref="From"/> on, or as many not committed
    /// yet where <see cref="From"/> is below zero.</summary>
    private readonly record struct Run(int From, int Count);

    /// <summary>Stretches side by side, and the lines the stretches before each hold.</summary>
    private readonly record struct Chunk(Run[] Runs, int[] Before)
    {
        public int Count => Before[^1];

        public static Chunk Of(Run[] runs)
        {
            int[] before = new int[runs.Length + 1];
            for (int k = 0; k < runs.Length; k++)
            {
                before[k + 1] = before[k] + runs[k].Count;
            }
            return new Chunk(runs, before);
        }
    }
}
