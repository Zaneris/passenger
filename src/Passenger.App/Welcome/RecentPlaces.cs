using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Welcome;

/// <summary>One recent folder or solution: its name as the window showed it, when it was last opened, whether a window
/// still had it open as Passenger last quit, and the repository and linked worktree it was last found in
/// (<see cref="RecentPlace"/>).</summary>
public sealed record RecentSolution
{
    public string Name { get; init; } = string.Empty;

    public DateTimeOffset Opened { get; init; }

    public bool Open { get; init; }

    public string? Repository { get; init; }

    public string? Worktree { get; init; }
}

/// <summary>Where a recent folder, solution or project stands on disk: whether it is there; the repository it is in, by the
/// folder Git keeps its worktrees' shared state in, and its worktree where that is a linked one, as they were when it last
/// was; and whether that worktree is one Git no longer lists, so it was removed rather than is away.</summary>
public sealed record RecentPlace(bool Missing, string? Repository = null, string? Worktree = null, bool Removed = false);

/// <summary>Where the recent ones stand on disk, asked off the window's thread and kept for the process, so every list marks
/// one gone alike (<see cref="RecentRow.Missing"/>) and none waits for a drive or a share: a list shows what the last look
/// found, and is shown again as this one lands. Paths that start alike (a drive, a share, a mounted volume) are asked one
/// after another, and apart from the rest, so a share that answers late holds back its own alone.</summary>
public static class RecentPlaces
{
    private static readonly ConcurrentDictionary<string, bool> missing = new(StringComparer.Ordinal);

    private static readonly SharedWork<string, IReadOnlyDictionary<string, RecentPlace>> looks = new();

    /// <summary>Whether the last look found nothing at a path; one not looked at yet is taken to be there.</summary>
    public static bool IsMissing(string path) => missing.GetValueOrDefault(path);

    /// <summary>Looks at each: a task for each start, done once its own were asked. One under way for the same start and
    /// paths is waited for rather than begun again.</summary>
    public static IReadOnlyList<Task<IReadOnlyDictionary<string, RecentPlace>>> Look(IEnumerable<(string Path, RecentSolution Entry)> recent) =>
        [.. recent.GroupBy(one => StartOf(one.Path), StringComparer.Ordinal).Select(start =>
        {
            (string Path, RecentSolution Entry)[] asked = [.. start];
            return looks.Take(string.Join('\n', asked.Select(one => one.Path)), () => Task.FromResult(Ask(asked)));
        })];

    private static IReadOnlyDictionary<string, RecentPlace> Ask((string Path, RecentSolution Entry)[] asked)
    {
        Dictionary<string, RecentPlace> found = new(StringComparer.Ordinal);
        foreach ((string path, RecentSolution entry) in asked)
        {
            RecentPlace place = found[path] = Of(path, entry);
            missing[path] = place.Missing;
        }
        return found;
    }

    /// <summary>What the disk says of one now. Off the window's thread.</summary>
    public static RecentPlace Of(string path, RecentSolution entry)
    {
        bool folder = Directory.Exists(path);
        if (!folder && !File.Exists(path))
        {
            return new RecentPlace(Missing: true, entry.Repository, entry.Worktree,
                Removed: entry is { Repository: { } kept, Worktree: { } worktree } && Worktrees.Lists(kept, worktree) == false);
        }
        string? top = (folder ? path : Path.GetDirectoryName(path)) is { } at ? WorkspaceTrust.WorkTreeOf(at) : null;
        string? repository = top is null ? null : Worktrees.CommonOf(top);
        // A main worktree's own .git is the repository, which goes with it: nothing else says whether it was removed.
        return new RecentPlace(Missing: false, repository, repository is null || PathNames.Same(repository, Path.Combine(top!, ".git")) ? null : top);
    }

    /// <summary>What a path starts at that may be away or slow on its own: its drive or share on Windows, its first two names
    /// elsewhere (/Volumes/Backup, /mnt/work).</summary>
    private static string StartOf(string path) => OperatingSystem.IsWindows()
        ? Path.GetPathRoot(path)!.ToUpperInvariant()
        : string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Take(2));
}
