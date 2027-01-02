using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>How a list of branches and tags stands and what a typed name finds in it, the same for the branch popup, the branches
/// panel's search, Compare with and Get from Branch or Tag and New Worktree: the branch checked out first, the favourites, those
/// committed to last, then the rest by name, tags by name after the branches.</summary>
public static class BranchLists
{
    /// <summary>How many branches of a kind are listed for having been committed to last, before the rest by name.</summary>
    public const int Recent = 10;

    /// <summary>Branches and tags in every list's order, given with the one committed to last first: the local ones, the remotes',
    /// then the tags.</summary>
    public static IReadOnlyList<BranchInfo> Ordered(IReadOnlyList<BranchInfo> recentFirst, GitBranchesState favorites)
    {
        List<BranchInfo> ordered = [];
        foreach (RefKind kind in (ReadOnlySpan<RefKind>)[RefKind.Local, RefKind.Remote])
        {
            // OrderBy keeps those of one rank as they were given, the one committed to last first.
            List<BranchInfo> its = [.. recentFirst.Where(b => b.Kind == kind).OrderBy(b => b.IsCurrent ? 0 : favorites.Holds(b) ? 1 : 2)];
            int recent = Math.Min(its.Count, its.Count(b => b.IsCurrent || favorites.Holds(b)) + Recent);
            ordered.AddRange(its.Take(recent));
            ordered.AddRange(its.Skip(recent).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase));
        }
        ordered.AddRange(recentFirst.Where(b => b.Kind == RefKind.Tag).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase));
        return ordered;
    }

    /// <summary>Those a typed name finds, the best way first, each way's in the order given; all of them with nothing typed.</summary>
    public static IReadOnlyList<T> Found<T>(IEnumerable<T> branches, string typed, Func<T, string> name) =>
        [.. branches.Select(b => (Branch: b, Way: WayOf(typed, name(b)))).Where(b => b.Way is not null).OrderBy(b => b.Way).Select(b => b.Branch)];

    /// <summary>Whether a typed name finds a branch.</summary>
    public static bool Finds(string typed, string name) => WayOf(typed, name) is not null;

    /// <summary>How a typed name finds a branch: 0 with every word typed at the start of one of the name's, 1 with each somewhere in
    /// it, 2 with its letters in order (its humps among them); null where it doesn't.</summary>
    private static int? WayOf(string typed, string name)
    {
        TypedWords words = TypedWords.Of(typed);
        if (words.IsEmpty)
        {
            return 0;
        }
        if (words.Fit(name))
        {
            return words.Words.All(word => StartsAWord(name, word)) ? 0 : 1;
        }
        return FuzzyMatch.Name(string.Concat(words.Words), name) is not null ? 2 : null;
    }

    /// <summary>Whether a word stands in a name at its start or after what parts a branch's name (feature/log-in, v1.0).</summary>
    private static bool StartsAWord(string name, string word)
    {
        for (int at = 0; at < name.Length; at++)
        {
            if ((at == 0 || name[at - 1] is '/' or '-' or '_' or '.' or ' ' or '#') && name.AsSpan(at).StartsWith(word, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What a local branch is said beside its name to track, and the other worktree that has it checked out, named as
    /// <paramref name="worktrees"/> name it; null for neither.</summary>
    public static Words? Beside(BranchInfo branch, IReadOnlyList<WorktreeInfo> worktrees)
    {
        if (branch.Kind != RefKind.Local)
        {
            return null;
        }
        Words? elsewhere = branch.CheckedOutElsewhere is { } at
            ? ToolWindowWords.InWorktree(worktrees.FirstOrDefault(w => PathNames.Same(w.Folder, at)) is { } its ? BranchesPanel.Named(its, worktrees)
                : Words.Verbatim(Path.GetFileName(Path.TrimEndingDirectorySeparator(at))))
            : null;
        Words[] said = [.. ((Words?[])[branch.Upstream is { } upstream ? Words.Verbatim(upstream) : null, elsewhere]).OfType<Words>()];
        return said.Length > 0 ? said.Aggregate(Clauses.Beside) : null;
    }
}
