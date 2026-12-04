using Passenger.Text;

namespace Passenger.Editor;

/// <summary>The editor's folding actions (<see cref="EditorActions.Fold"/>, <see cref="EditorActions.Unfold"/> and their
/// kind) as which of a text's fold regions each leaves folded, run as at a line: what the editor's keys run, and what
/// Vim mode's z commands ask of the folds it edits over (<see cref="IVimView.RunFolding"/>).</summary>
public static class FoldActions
{
    /// <summary>Which of <paramref name="regions"/> are folded once <paramref name="action"/> ran as at
    /// <paramref name="line"/> of <paramref name="text"/>; null for an action that is no folding action.</summary>
    public static bool[]? Folded(TextSnapshot text, IReadOnlyList<FoldRegion> regions, int line, string action)
    {
        bool[] folded = [.. regions.Select(r => r.Folded)];
        switch (action)
        {
            case EditorActions.ToggleFold:
                int around = Around(text, regions, line, _ => true);
                if (around >= 0)
                {
                    folded[around] = !folded[around];
                }
                return folded;
            case EditorActions.Fold:
                int open = Around(text, regions, line, r => !r.Folded);
                if (open >= 0)
                {
                    folded[open] = true;
                }
                return folded;
            case EditorActions.Unfold:
                int shut = Around(text, regions, line, r => r.Folded);
                if (shut >= 0)
                {
                    folded[shut] = false;
                }
                return folded;
            case EditorActions.FoldAll:
                return [.. regions.Select(_ => true)];
            case EditorActions.UnfoldAll:
                return [.. regions.Select(_ => false)];
            case EditorActions.FoldToDefinitions:
                return [.. regions.Select(r => r.Folded || r.Kind is FoldKind.Body or FoldKind.DocComment)];
            case EditorActions.FoldDocComments:
                return [.. regions.Select(r => r.Folded || r.Kind == FoldKind.DocComment)];
            case EditorActions.UnfoldDocComments:
                return [.. regions.Select(r => r.Folded && r.Kind != FoldKind.DocComment)];
            case EditorActions.UnfoldRecursively or EditorActions.FoldRecursively:
                int at = Around(text, regions, line, _ => true);
                bool fold = action == EditorActions.FoldRecursively;
                return at < 0 ? folded : [.. regions.Select((r, i) => Holds(regions[at], r) ? fold : folded[i])];
        }
        if (Level(EditorActions.UnfoldToLevels, action) is int level)
        {
            int within = Around(text, regions, line, _ => true);
            int[] depths = Depths(regions);
            // The region at the line is level 1, what it holds a level deeper at each step in.
            return within < 0 ? folded : [.. regions.Select((r, i) => Holds(regions[within], r) ? depths[i] - depths[within] + 1 > level : folded[i])];
        }
        if (Level(EditorActions.UnfoldAllToLevels, action) is int deepest)
        {
            return ToLevel(regions, deepest);
        }
        return null;
    }

    /// <summary>Which of <paramref name="regions"/> are folded once every region is folded to <paramref name="level"/>:
    /// those deeper than it, the outermost being level 1, and every other unfolded.</summary>
    public static bool[] ToLevel(IReadOnlyList<FoldRegion> regions, int level) => [.. Depths(regions).Select(depth => depth > level)];

    /// <summary>The regions in <paramref name="text"/>'s lines, in their order: each from the line it shows on to its last,
    /// whether it is folded, and its depth among the regions holding it (the outermost's 1), those of one line or past the
    /// text left out.</summary>
    public static IReadOnlyList<(int First, int Last, bool Closed, int Depth)> Lines(TextSnapshot text, IReadOnlyList<FoldRegion> regions)
    {
        List<(int First, int Last, bool Closed, int Depth)> all = [];
        int[] depths = Depths(regions);
        for (int i = 0; i < regions.Count; i++)
        {
            FoldRegion region = regions[i];
            (int first, int last) = LinesOf(text, region);
            if (region.Start <= region.End && last > first)
            {
                all.Add((first, last, region.Folded, depths[i]));
            }
        }
        return all;
    }

    /// <summary>A region's first and last lines in <paramref name="text"/>: past every line for one starting past the
    /// text, before every line (-1) for one ending past it.</summary>
    public static (int First, int Last) LinesOf(TextSnapshot text, FoldRegion region) =>
        (region.Start <= text.Length ? text.GetLineFromOffset(region.Start) : int.MaxValue, region.End <= text.Length ? text.GetLineFromOffset(region.End) : -1);

    /// <summary>The innermost region <paramref name="which"/> takes that holds a line, from its first line through its
    /// last; -1 with none.</summary>
    private static int Around(TextSnapshot text, IReadOnlyList<FoldRegion> regions, int line, Func<FoldRegion, bool> which)
    {
        int best = -1;
        for (int i = 0; i < regions.Count; i++)
        {
            FoldRegion region = regions[i];
            (int first, int last) = LinesOf(text, region);
            if (last < 0 || !which(region))
            {
                continue;
            }
            if (line >= first && line <= last && last > first && (best < 0 || region.End - region.Start < regions[best].End - regions[best].Start))
            {
                best = i;
            }
        }
        return best;
    }

    /// <summary>The level, from 1, an Expand to Level action of a list of them opens to; null for any other action.</summary>
    private static int? Level(IReadOnlyList<string> levels, string action)
    {
        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i] == action)
            {
                return i + 1;
            }
        }
        return null;
    }

    /// <summary>Whether a region lies wholly inside another, or is it.</summary>
    private static bool Holds(FoldRegion outer, FoldRegion inner) => outer.Start <= inner.Start && inner.End <= outer.End;

    /// <summary>Each region's depth among the regions holding it, the outermost's 1: the regions run in the order they start,
    /// each holder before what it holds.</summary>
    private static int[] Depths(IReadOnlyList<FoldRegion> regions)
    {
        int[] depths = new int[regions.Count];
        List<FoldRegion> holding = [];
        for (int i = 0; i < regions.Count; i++)
        {
            FoldRegion region = regions[i];
            while (holding.Count > 0 && !Holds(holding[^1], region))
            {
                holding.RemoveAt(holding.Count - 1);
            }
            holding.Add(region);
            depths[i] = holding.Count;
        }
        return depths;
    }
}
