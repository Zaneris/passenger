using Passenger.App.State;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary><c>--worktree NAME</c>: the worktree of the repository Passenger is started in whose branch, else whose
/// folder, is named NAME, opened as Open Worktree… opens one: by a window of the repository (<see cref="WindowOn"/>,
/// <see cref="MainWindow.OpenWorktreeApart"/>), else on the solution or project Recent Solutions last had for it
/// (<see cref="Found.Workspace"/>), else on its folder.</summary>
public static class WorktreeLaunch
{
    /// <summary>A worktree found: its folder, every worktree's folder of its repository, and the solution or project in it
    /// at the path of the one Recent Solutions last had for the repository, or null; canonical paths.</summary>
    public sealed record Found(string Folder, IReadOnlyList<string> Worktrees, string? Workspace);

    /// <summary>The worktree named in the repository <paramref name="from"/> is in, refused, saying why, where it is in no
    /// repository git reads or none of its worktrees is named so.</summary>
    public static Found Find(string name, string from) =>
        // Main's thread, before any window, as the command line is read: nothing else waits on it.
        Synchronously.Run(() => FindAsync(name, from));

    private static async Task<Found> FindAsync(string name, string from)
    {
        GitLookup lookup = await Git.OpenAsync(from);
        if (lookup.Tree is not { } git)
        {
            throw new MalformedException(lookup.Refused is { } why
                ? CommandLineWords.WorktreeUnread(Words.Verbatim(from), why)
                : CommandLineWords.WorktreeNoRepository(Words.Verbatim(from)));
        }
        (IReadOnlyList<WorktreeInfo> listed, Words? unread) = await git.WorktreesListedAsync();
        if (unread is not null)
        {
            throw new MalformedException(CommandLineWords.WorktreeUnread(Words.Verbatim(from), unread));
        }
        // A bare repository is listed first, as its own folder, with no checkout to open.
        WorktreeInfo[] there = [.. listed.Where(w => w.Gone is null && !(w.IsMain && PathNames.Same(PathNames.Canonical(w.Folder), git.CommonDir)))];
        // A branch is what the worktree is for, so it wins over another worktree's folder of the same name.
        WorktreeInfo named = there.FirstOrDefault(w => w.BranchName == name) ?? there.FirstOrDefault(w => w.Name == name)
            ?? throw new MalformedException(CommandLineWords.NoWorktreeNamed(Words.Verbatim(name),
                Words.Verbatim(string.Join(", ", there.Select(w => w.BranchName is { } branch ? $"{branch} ({w.Name})" : w.Name)))));
        string folder = PathNames.Canonical(named.Folder);
        IReadOnlyList<string> worktrees = [.. there.Select(w => PathNames.Canonical(w.Folder))];
        RecentSolutionsState? recent = StateDocument<RecentSolutionsState>.KeptUnwritten(Path.Combine(StateStore.DefaultRoot, StateStore.RecentFile));
        return new Found(folder, worktrees, FromRecent(folder, worktrees, recent));
    }

    /// <summary>The first of <paramref name="windows"/> (front first) on a worktree of the repository, which opens another
    /// of its worktrees as its Open Worktree… does; null where none is on one.</summary>
    public static MainWindow? WindowOn(IReadOnlyList<string> worktrees, IEnumerable<MainWindow> windows) =>
        windows.FirstOrDefault(w => w.Vcs.Repository?.Root is { } top && worktrees.Any(t => PathNames.Same(t, top)));

    /// <summary>The worktree of <paramref name="worktrees"/> a path is in, or null where it is in none: a worktree may lie
    /// inside another's folder, so the path's own is the innermost.</summary>
    public static string? TopOf(string path, IReadOnlyList<string> worktrees) =>
        worktrees.Where(w => PathNames.Within(path, w)).MaxBy(w => w.Length);

    /// <summary>The solution or project in <paramref name="worktree"/> at the path of the newest recent one in a worktree of
    /// the repository, or null where none is recent or the worktree has none there.</summary>
    private static string? FromRecent(string worktree, IReadOnlyList<string> worktrees, RecentSolutionsState? recent)
    {
        foreach ((string path, RecentSolution _) in recent?.Newest() ?? [])
        {
            if (WorkspaceModel.Opens(path) && TopOf(path, worktrees) is { } top)
            {
                return MoreThanFolder(MainWindow.SameInWorktree(path, top, worktree), worktree);
            }
        }
        return null;
    }

    /// <summary>What the worktree opens on where it is more than its folder, else null.</summary>
    private static string? MoreThanFolder(string opened, string worktree) => PathNames.Same(opened, worktree) ? null : opened;
}
