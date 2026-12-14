namespace Passenger.Vcs;

/// <summary>A line waiting for a commit. Its colour follows the line even when a cut frees its lane.</summary>
public sealed record GraphLine(string Hash, int Colour, bool Cut = false)
{
    internal bool Resumed { get; init; }
}

/// <summary>The dot and the lines above and below it, by lane. ParentLanes are the lanes below joined to the dot.</summary>
public sealed record GraphRow(
    CommitInfo Commit,
    int Lane,
    int Colour,
    IReadOnlyList<GraphLine?> Above,
    IReadOnlyList<GraphLine?> Below,
    IReadOnlyList<int> ParentLanes,
    IReadOnlyList<GraphArrow> Arrows)
{
    // At the foot of the log an arrow can extend beyond both sets of lines.
    public int Width { get; } = Math.Max(
        Math.Max(Above.Count, Below.Count),
        Math.Max(Lane, Arrows.Count == 0 ? -1 : Arrows.Max(a => a.Lane)) + 1);
}

/// <summary>A cut line points down to its parent or up to its child. At the foot of the log the arrow
/// starts at the dot itself, since there is no row below to carry it.</summary>
public sealed record GraphArrow(int Lane, string To, int Colour, bool Down, bool FromDot = false);

public static class CommitGraph
{
    /// <summary>A line longer than about a tall window's rows is hard to follow by eye.
    /// Keep a lane only at each end, with an arrow to the other end.</summary>
    public const int LongLine = 30;

    /// <summary>Only join listed parents where the log cannot read on to an absent one.</summary>
    public static IReadOnlyList<GraphRow> Layout(
        IReadOnlyList<CommitInfo> commits,
        bool onlyListed = false,
        int colourCount = 0) =>
        new Builder(commits, onlyListed, colourCount).Build();

    /// <summary>A file or folder history skips intervening commits. Join each row to the next listed one.</summary>
    public static IReadOnlyList<GraphRow> Line(IReadOnlyList<CommitInfo> commits)
    {
        GraphRow[] rows = new GraphRow[commits.Count];
        IReadOnlyList<GraphLine?> above = [];
        for (int i = 0; i < commits.Count; i++)
        {
            IReadOnlyList<GraphLine?> below = i + 1 < commits.Count ? [new GraphLine(commits[i + 1].Hash, 0)] : [];
            rows[i] = new GraphRow(
                commits[i],
                Lane: 0,
                Colour: 0,
                above,
                below,
                below.Count == 0 ? [] : [0],
                Arrows: []);
            above = below;
        }
        return rows;
    }

    private sealed class Builder(IReadOnlyList<CommitInfo> commits, bool onlyListed, int colourCount)
    {
        private readonly Dictionary<string, int> rowOf = new(commits.Count, StringComparer.Ordinal);
        private readonly List<(string Child, GraphLine Line)>?[] arriving = new List<(string, GraphLine)>?[commits.Count];
        private readonly List<GraphLine?> active = [];
        private readonly bool[] used = new bool[colourCount];
        private IReadOnlyList<GraphLine?> above = [];
        private int nextColour;

        public GraphRow[] Build()
        {
            for (int i = 0; i < commits.Count; i++)
            {
                rowOf.TryAdd(commits[i].Hash, i);
            }

            GraphRow[] rows = new GraphRow[commits.Count];
            for (int i = 0; i < commits.Count; i++)
            {
                rows[i] = Place(i);
                above = rows[i].Below;
            }
            return rows;
        }

        private GraphRow Place(int row)
        {
            CommitInfo commit = commits[row];
            int dot = WaitingFor(commit.Hash) ?? FreeLane();
            int colour = active[dot]?.Colour ?? NewColour();
            List<GraphArrow> arrows = EndLines(commit.Hash);
            List<int> parents = JoinParents(row, dot, colour, arrows);

            if (arriving[row] is { } here)
            {
                foreach ((string child, GraphLine line) in here)
                {
                    int lane = FreeLane(dot);
                    active[lane] = line;
                    arrows.Add(new GraphArrow(lane, child, line.Colour, Down: false));
                }
            }

            while (active.Count > 0 && active[^1] is null)
            {
                active.RemoveAt(active.Count - 1);
            }
            return new GraphRow(
                commit,
                dot,
                colour,
                above,
                [.. active],
                parents,
                arrows);
        }

        private List<int> JoinParents(int row, int dot, int colour, List<GraphArrow> arrows)
        {
            CommitInfo commit = commits[row];
            List<int> parents = new(commit.Parents.Count);
            for (int i = 0; i < commit.Parents.Count; i++)
            {
                string parent = commit.Parents[i];
                bool listed = rowOf.TryGetValue(parent, out int at);
                if (onlyListed && !listed)
                {
                    continue;
                }

                if (row == commits.Count - 1)
                {
                    // Without a row below, start at the dot and keep clear of the incoming arrows.
                    arrows.Add(new GraphArrow(
                        Math.Max(dot + 1, above.Count) + i,
                        parent,
                        i == 0 ? colour : nextColour++,
                        Down: true,
                        FromDot: true));
                    continue;
                }

                // The first visible parent continues straight. Join other lines before any arrows resume.
                bool first = parents.Count == 0;
                bool cut = !listed || at - row > LongLine;
                int existing = first || cut ? -1 : active.FindIndex(line => line?.Hash == parent);
                if (existing >= 0)
                {
                    parents.Add(existing);
                    continue;
                }

                int lane = first ? dot : FreeLane(dot);
                int parentColour = first ? colour : NewColour();
                active[lane] = new GraphLine(parent, parentColour, cut);
                parents.Add(lane);
                if (cut && listed)
                {
                    GraphLine resume = new(parent, parentColour) { Resumed = true };
                    (arriving[at - 1] ??= []).Add((commit.Hash, resume));
                }
            }
            return parents;
        }

        private List<GraphArrow> EndLines(string hash)
        {
            List<GraphArrow> arrows = [];
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] is { Cut: true } line)
                {
                    arrows.Add(new GraphArrow(i, line.Hash, line.Colour, Down: true));
                    active[i] = null;
                }
                else if (active[i]?.Hash == hash)
                {
                    active[i] = null;
                }
            }
            return arrows;
        }

        private int FreeLane(int dot = -1)
        {
            // A lane vacated by an arrow is still clickable in this row.
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] is null && i != dot && (i >= above.Count || above[i] is not { Cut: true }))
                {
                    return i;
                }
            }
            active.Add(null);
            return active.Count - 1;
        }

        // Prefer a continuous line over a resumed one, then the oldest colour.
        private int? WaitingFor(string hash)
        {
            int? best = null;
            (bool Resumed, int Colour) priority = default;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] is not { Cut: false } line || line.Hash != hash)
                {
                    continue;
                }

                (bool, int) candidate = (line.Resumed, line.Colour);
                if (best is null || candidate.CompareTo(priority) < 0)
                {
                    best = i;
                    priority = candidate;
                }
            }
            return best;
        }

        // The number orders lines by age. Skip colours already in view until the palette is full.
        private int NewColour()
        {
            if (colourCount == 0)
            {
                return nextColour++;
            }

            Array.Clear(used);
            foreach (GraphLine? line in active)
            {
                if (line is not null)
                {
                    used[line.Colour % colourCount] = true;
                }
            }
            for (int offset = 0; offset < colourCount; offset++)
            {
                if (!used[(nextColour + offset) % colourCount])
                {
                    nextColour += offset;
                    break;
                }
            }
            return nextColour++;
        }
    }
}
