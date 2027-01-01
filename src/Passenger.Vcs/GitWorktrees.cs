using System.Text;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>A working tree of a repository as git lists it: its folder, the commit it has checked out and its branch (none
/// where detached), whether it is the repository's main one, and why it is locked or may be pruned (its folder gone),
/// where it is.</summary>
public sealed record WorktreeInfo(string Folder, string? Head, string? Branch, bool IsMain, string? Locked = null, Words? Gone = null)
{
    /// <summary>When it was added, for a linked one git keeps that of (<see cref="Git.WorktreesAsync"/>); null where unknown.</summary>
    public DateTimeOffset? Made { get; init; }

    /// <summary>Whether it is a bare repository's own folder, which git lists first with no checkout: no worktree to open,
    /// list or work in.</summary>
    public bool Bare { get; init; }

    /// <summary>The name it is shown by: its folder's.</summary>
    public string Name => Path.GetFileName(Path.TrimEndingDirectorySeparator(Folder));

    /// <summary>Its branch's short name (feature for refs/heads/feature), or null where detached.</summary>
    public string? BranchName => Branch is { } full && full.StartsWith("refs/heads/", StringComparison.Ordinal) ? full["refs/heads/".Length..] : Branch;
}

/// <summary>A new working tree to add: its folder, the branch it checks out, made from <paramref name="From"/> where it
/// is a new one (null for one that is there).</summary>
public sealed record WorktreePlan(string Folder, string Branch, string? From);

public sealed partial class Git
{
    /// <summary>The repository's working trees, the main one first, as git lists them, each linked one with when it was
    /// made (<see cref="Worktrees.Made"/>).</summary>
    public Task<IReadOnlyList<WorktreeInfo>> WorktreesAsync() => DatedAsync(Root, CommonDir);

    /// <summary>The working trees of the repository kept in <paramref name="common"/> (<see cref="CommonDir"/>), as
    /// <see cref="WorktreesAsync()"/> lists them from one: asked where the one it was read from is gone. None where git
    /// cannot say, the repository gone too.</summary>
    public static Task<IReadOnlyList<WorktreeInfo>> WorktreesAsync(string common) => DatedAsync(common, common);

    private static async Task<IReadOnlyList<WorktreeInfo>> DatedAsync(string from, string common)
    {
        IReadOnlyList<WorktreeInfo> read = (await ListedAsync(from)).Listed;
        if (read.Count == 0)
        {
            return [];
        }
        return await BackgroundWork.Run<IReadOnlyList<WorktreeInfo>>(() =>
        {
            IReadOnlyDictionary<string, DateTimeOffset> made = Worktrees.Made(common);
            return [.. read.Select(w => made.TryGetValue(System.IO.Path.GetFullPath(w.Folder), out DateTimeOffset at) ? w with { Made = at } : w)];
        });
    }

    /// <summary>The repository's working trees as git lists them, with no dates, and why git listed none where it failed.</summary>
    public Task<(IReadOnlyList<WorktreeInfo> Listed, Words? Unread)> WorktreesListedAsync() => ListedAsync(Root);

    private static async Task<(IReadOnlyList<WorktreeInfo> Listed, Words? Unread)> ListedAsync(string from)
    {
        // Lines, not -z, which git 2.36 brought.
        GitResult listed = await RunAsync(from, ["worktree", "list", "--porcelain"]);
        return listed.Succeeded ? (Worktrees.Read(listed.Output), null) : ([], listed.Said);
    }

    /// <summary>The folders of the working trees there to work in, this one's among them: each git lists for the repository
    /// whose own <c>.git</c> leads back to it (<see cref="Worktrees.CommonOf"/>), so neither a folder that only says it is one
    /// nor another's that the repository's files name counts. Canonical paths; none where git could not list them, saying
    /// why, or did not list this one.</summary>
    public async Task<(IReadOnlyList<string> Folders, Words? Unread)> WorktreeFoldersAsync()
    {
        (IReadOnlyList<WorktreeInfo> listed, Words? unread) = await WorktreesListedAsync();
        IReadOnlyList<string> folders = await BackgroundWork.Run<IReadOnlyList<string>>(() =>
        {
            string[] own = [.. listed.Where(w => w.Gone is null && !w.Bare && FoundPaths.Askable(w.Folder, [Root])).Select(w => PathNames.Canonical(w.Folder))
                .Where(folder => Worktrees.CommonOf(folder) is { } common && PathNames.Same(common, CommonDir))];
            return own.Contains(Root, PathNames.Comparer) ? own : [];
        });
        return (folders, unread);
    }

    /// <summary>Whether the repository has a working tree besides its main one, read where git keeps a folder for each such
    /// (its common folder's worktrees, one whose folder is gone too), so asking costs no git; true where that cannot be read.</summary>
    public bool HasLinkedWorktrees
    {
        get
        {
            try
            {
                return RemoteVolume.Near(CommonDir, () => Directory.EnumerateDirectories(System.IO.Path.Combine(CommonDir, "worktrees")).Any(), true);
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // Taken as having one, so Open Worktree… lists what git lists.
                return true;
            }
        }
    }

    /// <summary>What git keeps of the repository's linked working trees (its common folder's worktrees, one whose folder is
    /// gone too), read without git: each one's name, where its folder is, what it has checked out and whether it is locked, in
    /// ordinal order. A worktree made (whole only once git unlocks it), removed, locked or checked out anew, by Passenger or
    /// another program, changes it though no ref moves; empty with none, or where they cannot be read.</summary>
    public string LinkedWorktreesStamp => RemoteVolume.Near(CommonDir, StampWorktrees, string.Empty);

    private string StampWorktrees()
    {
        try
        {
            StringBuilder stamp = new();
            foreach (string kept in Directory.EnumerateDirectories(System.IO.Path.Combine(CommonDir, "worktrees")).Order(StringComparer.Ordinal))
            {
                stamp.Append(System.IO.Path.GetFileName(kept)).Append('\0').Append(Of(kept, "gitdir")).Append('\0').Append(Of(kept, "HEAD"))
                    .Append('\0').Append(File.Exists(System.IO.Path.Combine(kept, "locked")) ? '1' : '0').Append('\n');
            }
            return stamp.ToString();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }

        static string Of(string kept, string name)
        {
            try
            {
                return File.ReadAllText(System.IO.Path.Combine(kept, name));
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }
    }

    /// <summary>A working tree added as planned: an existing branch checked out in a new folder, or a new branch made from
    /// a revision and checked out there.</summary>
    public Task<GitResult> AddWorktreeAsync(WorktreePlan plan) => plan.From is { } from
        ? RunAsync(Root, ["worktree", "add", "-b", plan.Branch, "--end-of-options", plan.Folder, from])
        : RunAsync(Root, ["worktree", "add", "--end-of-options", plan.Folder, plan.Branch]);

    /// <summary>How many files a working tree has changed or new, as git status lists them (a rename once); null with git's
    /// reason where it could not say.</summary>
    public async Task<(int? Count, Words? Unsaid)> WorktreeChangesAsync(string folder)
    {
        GitResult status = await RunAsync(folder, ["status", "--porcelain", "-z", "--untracked-files=normal"]);
        if (!status.Succeeded)
        {
            return (null, status.SaidInLine);
        }
        string[] entries = status.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        int count = 0;
        for (int i = 0; i < entries.Length; i++, count++)
        {
            // A rename's or a copy's old name follows it as an entry of its own.
            if (entries[i].Length > 0 && entries[i][0] is 'R' or 'C')
            {
                i++;
            }
        }
        return (count, null);
    }

    /// <summary>A working tree whose folder is gone forgotten by git: that one alone, where its git removes one gone, else
    /// with every other one gone (prune), as an older git does.</summary>
    public async Task<GitResult> ForgetWorktreeAsync(string folder)
    {
        GitResult removed = await RunAsync(Root, ["worktree", "remove", "--end-of-options", folder], answers: [128]);
        return removed.Succeeded || Directory.Exists(folder) ? removed : await RunAsync(Root, ["worktree", "prune"]);
    }
}

/// <summary>What git says of working trees, read apart from any git.</summary>
public static class Worktrees
{
    /// <summary>The working tree of <paramref name="folders"/> a path is in or is, or null where it is in none: one may lie
    /// inside another's folder, as agents make them under a dot folder, so the path's own is the innermost. Canonical paths.</summary>
    public static string? Holding(string path, IEnumerable<string> folders) =>
        folders.Where(folder => PathNames.Within(path, folder)).MaxBy(folder => folder.Length);

    /// <summary>The folder git keeps what a working tree shares with its repository's others in, as the tree's own files say
    /// (<see cref="GitFolders"/>); null where it is none, or they cannot be read. A canonical path.</summary>
    public static string? CommonOf(string tree)
    {
        try
        {
            return GitFolders.Of(tree) is { } git && FoundPaths.Askable(git, [tree]) && GitFolders.CommonOf(git) is var common && FoundPaths.Askable(common, [tree])
                ? PathNames.Canonical(common)
                : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Whether git still lists a folder among the linked working trees of the repository kept in
    /// <paramref name="common"/>, there or not: false once `git worktree remove` or `prune` forgot it. Null where that cannot
    /// be told, the repository itself not there (its drive away) or a file of it unread. Off the window's thread.</summary>
    public static bool? Lists(string common, string folder)
    {
        try
        {
            if (!File.Exists(Path.Combine(common, "HEAD")))
            {
                return null;
            }
            string kept = Path.Combine(common, "worktrees");
            // Git takes the folder itself away with the last of them.
            return Directory.Exists(kept) && Directory.GetDirectories(kept).Select(one => Path.Combine(one, "gitdir")).Where(File.Exists)
                .Select(file => Path.GetDirectoryName(Path.GetFullPath(File.ReadAllText(file).Trim(), Path.GetDirectoryName(file)!)))
                .Any(listed => listed is not null && PathNames.Same(PathNames.Canonical(listed), folder));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>When each linked working tree was made, by its folder: git keeps no date, but writes the gitdir file it keeps
    /// for one (worktrees/NAME/gitdir in its common folder, naming the working tree's .git) as it adds it, and again only as
    /// it moves or repairs it, never for a commit, a status or a checkout there. None for one whose file cannot be read or
    /// names no path, the rest keeping theirs; none at all where the folder of them cannot be listed.</summary>
    public static IReadOnlyDictionary<string, DateTimeOffset> Made(string common)
    {
        Dictionary<string, DateTimeOffset> made = new(PathNames.Comparer);
        string[] kept;
        try
        {
            kept = Directory.GetDirectories(Path.Combine(common, "worktrees"));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return made;
        }
        foreach (string one in kept)
        {
            try
            {
                string file = Path.Combine(one, "gitdir");
                // A NUL is in no path: a damaged file's worktree has no date, as one unread.
                if (File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } named && !named.Contains('\0')
                    && Path.GetDirectoryName(Path.GetFullPath(named, one)) is { } folder)
                {
                    made[folder] = new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero);
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // It has no date: a list ordered by it keeps git's order for it.
            }
        }
        return made;
    }

    /// <summary>The working trees `git worktree list --porcelain` wrote: each a run of lines (worktree, HEAD, branch or
    /// detached, bare, locked, prunable), ended by an empty one; the first is the main one, or a bare repository's own.</summary>
    public static IReadOnlyList<WorktreeInfo> Read(string output)
    {
        List<WorktreeInfo> found = [];
        string? folder = null;
        string? head = null;
        string? branch = null;
        string? locked = null;
        Words? gone = null;
        bool bare = false;
        foreach (string line in output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.Length == 0)
            {
                if (folder is not null)
                {
                    found.Add(new WorktreeInfo(folder, head, branch, found.Count == 0, locked, gone) { Bare = bare });
                }
                (folder, head, branch, locked, gone, bare) = (null, null, null, null, null, false);
                continue;
            }
            int space = line.IndexOf(' ', StringComparison.Ordinal);
            string key = space < 0 ? line : line[..space];
            string value = space < 0 ? string.Empty : line[(space + 1)..];
            switch (key)
            {
                case "worktree":
                    folder = PathNames.Unslashed(value);
                    break;
                case "HEAD":
                    head = value;
                    break;
                case "branch":
                    branch = value;
                    break;
                case "bare":
                    bare = true;
                    break;
                case "locked":
                    locked = value;
                    break;
                case "prunable":
                    gone = value.Length > 0 ? Words.Verbatim(value) : GitWords.WorktreeFolderGone;
                    break;
            }
        }
        if (folder is not null)
        {
            found.Add(new WorktreeInfo(folder, head, branch, found.Count == 0, locked, gone) { Bare = bare });
        }
        return found;
    }

    /// <summary>The folder a new working tree for a branch goes in by default: beside the repository's main one, named for
    /// the repository and the branch (passenger-feature-login for feature/login).</summary>
    public static string Beside(string main, string branch)
    {
        string top = Path.TrimEndingDirectorySeparator(main);
        string name = $"{Path.GetFileName(top)}-{FileNames.Safe(branch.Replace('/', '-'))}";
        return Path.Combine(Path.GetDirectoryName(top) ?? top, name);
    }
}
