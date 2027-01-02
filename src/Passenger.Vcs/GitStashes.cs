using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>What a stash's reflog subject says: the branch it was made on (null where it was made on a detached head or
/// git wrote another subject) and its message.</summary>
public sealed record StashSaid(string? Branch, string Message)
{
    /// <summary>A stash's subject as git writes it: "On main: message" for one given a message, "WIP on main: 1a2b3c4
    /// subject" for one made without, and "(no branch)" for a detached head's; any other kept whole as its message.</summary>
    public static StashSaid Of(string subject)
    {
        foreach (string lead in (string[])["WIP on ", "On "])
        {
            int colon = subject.IndexOf(": ", StringComparison.Ordinal);
            if (subject.StartsWith(lead, StringComparison.Ordinal) && colon > lead.Length)
            {
                string branch = subject[lead.Length..colon];
                return new StashSaid(branch == "(no branch)" ? null : branch, subject[(colon + 2)..]);
            }
        }
        return new StashSaid(null, subject);
    }
}

public sealed partial class Git
{
    /// <summary>The stash git keeps of changes a merge or rebase had set aside (<c>--autostash</c>), where the files in conflict are of putting them back: it holds
    /// each as their side does. Git keeps no other record of it; null where the conflicts are of something else.</summary>
    public async Task<StashInfo?> PutBackInConflictAsync()
    {
        StashInfo[] kept = [.. (await StashesAsync()).Where(s => s.Message == "autostash")];
        if (kept.Length == 0)
        {
            return null;
        }
        // Each line: its mode, its blob, its stage (3 is theirs) and, past a tab, its path.
        (string Blob, string Path)[] theirs = [.. Sure(await RunAsync(Root, ["ls-files", "--unmerged", "-z"])).Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t', 2)).Where(parts => parts.Length == 2 && parts[0].EndsWith(" 3", StringComparison.Ordinal)).Select(parts => (parts[0].Split(' ')[1], parts[1]))];
        foreach (StashInfo stash in theirs.Length == 0 ? [] : kept)
        {
            GitResult held = Sure(await RunAsync(Root, ["cat-file", "--batch-check=%(objectname)"], string.Join('\n', theirs.Select(t => $"{stash.Commit}:{t.Path}")) + "\n"));
            if (held.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).SequenceEqual(theirs.Select(t => t.Blob), StringComparer.Ordinal))
            {
                return stash;
            }
        }
        return null;
    }

    /// <summary>The files a stash holds, in their paths' order: those it changed against the head it was made on, renames
    /// found, each by its path in the stash, and the files git did not track that it put away, unversioned.</summary>
    public async Task<IReadOnlyList<FileChange>> StashFilesAsync(StashInfo stash)
    {
        // A stash's commit holds the files as they were, its first parent the head it was made on, its third the new files.
        List<FileChange> changes = NameStatus(Sure(await RunAsync(Root, ["diff", "--name-status", "-z", "-M", "--end-of-options", $"{stash.Commit}^1", stash.Commit, "--"])).Output);
        if (await ParentsAsync(stash.Commit) is [_, _, { } untracked, ..])
        {
            IReadOnlyList<string> kept = await FilesOfAsync(untracked) ?? throw new GitUnreadException(GitWords.UnreadUnsaid);
            DiskNames names = new(Root);
            changes.AddRange(kept.Select(path => new FileChange(names.Full(path), ChangeKind.Unversioned)));
        }
        changes.Sort((a, b) => PathNames.Comparer.Compare(a.Path, b.Path));
        return changes;
    }

    /// <summary>Why files cannot be written out here as a revision has them: in a folder not trusted, one git stores through
    /// a filter, which runs only once the folder is trusted, in git's words; null where each can be.</summary>
    public async Task<Words?> WhyNotWrittenOutAsync(IReadOnlyList<string> paths) => (await UnfilteredAsync([.. paths.Select(Relative)]))?.Said;

    /// <summary>A stash's commit put back at the top of the list under its message (git stash store), as a drop taken back
    /// does; refused where git no longer has the commit.</summary>
    public Task<GitResult> StoreStashAsync(string commit, string message) => RunAsync(Root, ["stash", "store", "-m", message, commit]);
}
