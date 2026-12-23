using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A worktree's removal: under way, or why the last one left it there.</summary>
public sealed record WorktreeRemoval(Words? Stayed = null)
{
    public bool IsUnderWay => Stayed is null;
}

/// <summary>One worktree Open Worktree… offers: what it has checked out, what it says beside that, whether it is this
/// window's or another window has it open, and when it was last used: opened in Passenger, else made, null where neither
/// is known.</summary>
public sealed record WorktreeRow(Words Label, Words Detail, WorktreeInfo Worktree, bool Here, bool Elsewhere = false, DateTimeOffset? Used = null)
{
    /// <summary>Its removal, or null where none was asked for since it was made.</summary>
    public WorktreeRemoval? Removal { get; init; }

    /// <summary>Whether it is going, so nothing opens it.</summary>
    public bool Going => Removal is { IsUnderWay: true };

    /// <summary>Rows as their worktrees' removals now stand: each marked by its own, and one that was going and is no more
    /// left out.</summary>
    public static IReadOnlyList<WorktreeRow> Following(IReadOnlyList<WorktreeRow> rows, Func<WorktreeInfo, WorktreeRemoval?> removalOf) =>
        [.. rows.Select(row => row with { Removal = removalOf(row.Worktree) }).Zip(rows).Where(each => each.First.Removal is not null || !each.Second.Going).Select(each => each.First)];

    /// <summary>When Passenger last opened each worktree, from the paths the recent list keeps with when each was opened: the
    /// latest opening of its folder or of a solution, project or folder inside it, one inside a worktree nested in another
    /// counting for the nested one alone.</summary>
    public static IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> LastOpened(IReadOnlyList<WorktreeInfo> worktrees, IEnumerable<KeyValuePair<string, DateTimeOffset>> openings)
    {
        Dictionary<string, WorktreeInfo> byFolder = new(PathNames.Comparer);
        foreach (WorktreeInfo worktree in worktrees)
        {
            byFolder.TryAdd(PathNames.Canonical(worktree.Folder), worktree);
        }
        Dictionary<WorktreeInfo, DateTimeOffset> opened = [];
        foreach ((string path, DateTimeOffset at) in openings)
        {
            if (Worktrees.Holding(path, byFolder.Keys) is { } folder)
            {
                WorktreeInfo worktree = byFolder[folder];
                opened[worktree] = opened.TryGetValue(worktree, out DateTimeOffset before) && before > at ? before : at;
            }
        }
        return opened;
    }

    /// <summary>Rows in the order the list shows them: this window's first, or the main one where the window shows none, then
    /// the last used first, those with no time known last, as git lists them.</summary>
    public static IReadOnlyList<WorktreeRow> Ordered(IReadOnlyList<WorktreeRow> rows)
    {
        bool here = rows.Any(w => w.Here);
        return [.. rows.OrderByDescending(w => here ? w.Here : w.Worktree.IsMain).ThenByDescending(w => w.Used)];
    }
}
