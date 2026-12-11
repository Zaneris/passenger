using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>One worktree Open Worktree… offers: what it has checked out, what it says beside that, whether it is this
/// window's or another window has it open, and when it was last used: opened in Passenger, else made, null where neither
/// is known.</summary>
public sealed record WorktreeRow(Words Label, Words Detail, WorktreeInfo Worktree, bool Here, bool Elsewhere = false, DateTimeOffset? Used = null)
{
    /// <summary>When Passenger last opened each worktree, from the paths the recent list keeps with when each was opened: the
    /// latest opening of its folder or of a solution, project or folder inside it, one inside a worktree nested in another
    /// counting for the nested one alone.</summary>
    public static IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> LastOpened(IReadOnlyList<WorktreeInfo> worktrees, IEnumerable<KeyValuePair<string, DateTimeOffset>> openings)
    {
        (WorktreeInfo Worktree, string Folder)[] folders = [.. worktrees.Select(w => (w, PathNames.Canonical(w.Folder))).OrderByDescending(w => w.Item2.Length)];
        Dictionary<WorktreeInfo, DateTimeOffset> opened = [];
        foreach ((string path, DateTimeOffset at) in openings)
        {
            foreach ((WorktreeInfo worktree, string folder) in folders)
            {
                if (PathNames.Same(path, folder) || PathNames.IsUnder(path, folder))
                {
                    opened[worktree] = opened.TryGetValue(worktree, out DateTimeOffset before) && before > at ? before : at;
                    break;
                }
            }
        }
        return opened;
    }

    /// <summary>Rows in the order the list shows them: this window's first, then the last used first, those with no time
    /// known last, as git lists them.</summary>
    public static IReadOnlyList<WorktreeRow> Ordered(IEnumerable<WorktreeRow> rows) => [.. rows.OrderByDescending(w => w.Here).ThenByDescending(w => w.Used)];
}
