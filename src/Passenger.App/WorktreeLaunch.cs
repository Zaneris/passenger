using Passenger.App.State;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary><c>--worktree NAME</c>: the worktree of the repository Passenger is started in whose branch, else whose
/// folder, is named NAME, opened as Open Worktree… opens one (<see cref="MainWindow.SameInWorktree"/>): on the solution or
/// project a window of the repository shows (<see cref="FromWindows"/>), else on the one Recent Solutions last had for it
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
        WorktreeInfo[] there = [.. (await git.WorktreesAsync()).Where(w => w.Gone is null)];
        // A branch is what the worktree is for, so it wins over another worktree's folder of the same name.
        WorktreeInfo named = there.FirstOrDefault(w => w.BranchName == name) ?? there.FirstOrDefault(w => w.Name == name)
            ?? throw new MalformedException(CommandLineWords.NoWorktreeNamed(Words.Verbatim(name),
                Words.Verbatim(string.Join(", ", there.Select(w => w.BranchName is { } branch ? $"{branch} ({w.Name})" : w.Name)))));
        string folder = PathNames.Canonical(named.Folder);
        IReadOnlyList<string> worktrees = [.. there.Select(w => PathNames.Canonical(w.Folder))];
        RecentSolutionsState? recent = StateDocument<RecentSolutionsState>.KeptUnwritten(Path.Combine(StateStore.DefaultRoot, StateStore.RecentFile));
        return new Found(folder, worktrees, FromRecent(folder, worktrees, recent));
    }

    /// <summary>The solution or project in <paramref name="worktree"/> at the path of the one the first of
    /// <paramref name="windows"/> (front first) on a worktree of the repository shows, or null where none shows one or the
    /// worktree has none there.</summary>
    public static string? FromWindows(string worktree, IReadOnlyList<string> worktrees, IEnumerable<MainWindow> windows)
    {
        foreach (MainWindow window in windows)
        {
            if (window.WorkspaceModel?.OpenedAs is { } shown && WorkspaceModel.Opens(shown)
                && window.Vcs.Repository?.Root is { } top && worktrees.Any(w => PathNames.Same(w, top)))
            {
                return MoreThanFolder(MainWindow.SameInWorktree(shown, top, worktree), worktree);
            }
        }
        return null;
    }

    /// <summary>The solution or project in <paramref name="worktree"/> at the path of the newest recent one in a worktree of
    /// the repository, or null where none is recent or the worktree has none there.</summary>
    private static string? FromRecent(string worktree, IReadOnlyList<string> worktrees, RecentSolutionsState? recent)
    {
        foreach ((string path, RecentSolution _) in recent?.Newest() ?? [])
        {
            // A worktree may lie inside another's folder: the path's own is the innermost.
            if (WorkspaceModel.Opens(path) && worktrees.Where(w => PathNames.IsUnder(path, w)).MaxBy(w => w.Length) is { } top)
            {
                return MoreThanFolder(MainWindow.SameInWorktree(path, top, worktree), worktree);
            }
        }
        return null;
    }

    /// <summary>What the worktree opens on where it is more than its folder, else null.</summary>
    private static string? MoreThanFolder(string opened, string worktree) => PathNames.Same(opened, worktree) ? null : opened;
}
