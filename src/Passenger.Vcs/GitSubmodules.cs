using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>Where a submodule's commit moved: from the one the repository records (the last commit's, or a commit's
/// parent's) to the one it is at (checked out, or recorded by the commit), either null where the submodule came or went,
/// and the submodule's own commits between, newest first, at most <see cref="Git.MostSubmoduleCommits"/>.</summary>
public sealed record SubmoduleMove(string? From, string? To, IReadOnlyList<SubmoduleCommit> Commits);

/// <summary>A submodule's commit a move went past: its hash, its subject, and whether the move went back past it (the
/// commit recorded has it, the one moved to does not).</summary>
public sealed record SubmoduleCommit(string Hash, string Subject, bool Back);

/// <summary>A repository's submodules: where they are, how one's commit moved, and checking each out at the commit the
/// repository records.</summary>
public sealed partial class Git
{
    /// <summary>The most of a submodule's commits a move lists.</summary>
    public const int MostSubmoduleCommits = 50;

    /// <summary>The submodules <c>.gitmodules</c> declares, by their full paths, read again only once the file changed.</summary>
    private (FileStamp? Stamp, IReadOnlyList<string> Paths) submodules = (null, []);

    /// <summary>The submodules the repository's <c>.gitmodules</c> declares, by their full paths, none without one.</summary>
    public async Task<IReadOnlyList<string>> SubmodulesAsync()
    {
        string declared = System.IO.Path.Combine(Root, ".gitmodules");
        FileStamp? stamp = FileStamp.Of(declared);
        if (stamp is null)
        {
            return submodules.Paths.Count == 0 ? submodules.Paths : (submodules = (null, [])).Paths;
        }
        if (stamp == submodules.Stamp)
        {
            return submodules.Paths;
        }
        GitResult read = await RunAsync(Root, ["config", "--file", ".gitmodules", "--null", "--get-regexp", @"^submodule\..*\.path$"], answers: [1]);
        DiskNames names = new(Root);
        List<string> paths = [];
        foreach (string entry in read.Succeeded ? read.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries) : [])
        {
            // "submodule.NAME.path" then a line break and the path.
            int value = entry.IndexOf('\n', StringComparison.Ordinal);
            if (value > 0 && entry[(value + 1)..] is { Length: > 0 } path && !path.Split('/').Contains(".."))
            {
                paths.Add(names.Full(path));
            }
        }
        submodules = (stamp, paths);
        return paths;
    }

    /// <summary>How a submodule moved from a commit (null: none recorded) to another (null: the one it has checked out),
    /// its commits between read in it where both are known and it has them.</summary>
    public static async Task<SubmoduleMove> SubmoduleMoveAsync(string submodule, string? from, string? to)
    {
        bool checkedOut = File.Exists(System.IO.Path.Combine(submodule, ".git")) || Directory.Exists(System.IO.Path.Combine(submodule, ".git"));
        if (to is null && checkedOut)
        {
            GitResult head = await RunAsync(submodule, ["rev-parse", "--verify", "--quiet", "HEAD"], answers: [1]);
            to = head.Succeeded && head.Output.Trim() is { } hash && GitHashes.IsWhole(hash) ? hash : null;
        }
        List<SubmoduleCommit> commits = [];
        if (from is not null && to is not null && from != to && checkedOut)
        {
            // '>' marks a commit the move went on to, '<' one it went back past; a commit the submodule lacks answers 128.
            GitResult log = await RunAsync(submodule, ["log", "--left-right", $"--max-count={MostSubmoduleCommits}", "--format=%m%x1f%H%x1f%s%x1e",
                "--end-of-options", $"{from}...{to}"], answers: [128]);
            foreach (string record in log.Succeeded ? log.Output.Split('\x1e', StringSplitOptions.RemoveEmptyEntries) : [])
            {
                string[] fields = record.TrimStart('\n').Split('\x1f');
                if (fields is [var side, var hash, var subject] && GitHashes.IsWhole(hash))
                {
                    commits.Add(new SubmoduleCommit(hash, subject, side == "<"));
                }
            }
        }
        return new SubmoduleMove(from, to, commits);
    }

    /// <summary>Changes as they are with each submodule's whose commit moved told where it moved (<see cref="SubmoduleMoveAsync"/>).</summary>
    private static async Task<IReadOnlyList<FileChange>> MovedAsync(IReadOnlyList<FileChange> changes)
    {
        if (!changes.Any(c => c.Moved is not null))
        {
            return changes;
        }
        List<FileChange> told = new(changes.Count);
        foreach (FileChange change in changes)
        {
            told.Add(change.Moved is { } recorded ? change with { Moved = await SubmoduleMoveAsync(change.Path, recorded.From, recorded.To) } : change);
        }
        return told;
    }

    /// <summary>Checks each submodule out at the commit the repository records, setting up (cloning) those not yet, theirs in
    /// turn; canceled, as <see cref="FetchUpstreamAsync"/>.</summary>
    public Task<GitResult> UpdateSubmodulesAsync(CancellationToken cancel = default, GitAsker? asker = null) =>
        RunAsync(Root, ["submodule", "update", "--init", "--recursive"], cancel: cancel, asker: asker);

    /// <summary>Files as <c>--raw -z</c> lists them (":mode mode object object status", then the path, or a rename's or
    /// copy's two): a submodule's (mode 160000) its commits recorded before and after, a side of none null.</summary>
    private List<FileChange> Raw(string output)
    {
        DiskNames names = new(Root);
        List<FileChange> changes = [];
        string[] parts = output.Split('\0');
        for (int i = 0; i + 1 < parts.Length; i++)
        {
            string head = parts[i].TrimStart('\n');
            string[] fields = head.Split(' ');
            if (fields is not [[':', ..] oldMode, var newMode, var oldObject, var newObject, [var status, ..]])
            {
                continue;
            }
            bool gitlink = oldMode == ":160000" || newMode == "160000";
            SubmoduleMove? moved = gitlink ? new SubmoduleMove(Recorded(oldObject), Recorded(newObject), []) : null;
            SubmoduleChange submodule = gitlink ? SubmoduleChange.Submodule | SubmoduleChange.Commit : SubmoduleChange.None;
            switch (status)
            {
                case 'R' or 'C' when i + 2 < parts.Length:
                    changes.Add(new FileChange(names.Full(parts[i + 2]), ChangeKind.Renamed, names.Full(parts[i + 1]), submodule) { Moved = moved });
                    i += 2;
                    break;
                default:
                    ChangeKind kind = status switch { 'A' => ChangeKind.Added, 'D' => ChangeKind.Deleted, _ => ChangeKind.Modified };
                    changes.Add(new FileChange(names.Full(parts[++i]), kind, Submodule: submodule) { Moved = moved });
                    break;
            }
        }
        return changes;

        static string? Recorded(string hash) => hash.All(c => c == '0') ? null : hash;
    }
}
