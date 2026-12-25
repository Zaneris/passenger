namespace Passenger.Vcs;

/// <summary>What each side of a merge added since the two went apart (full paths), told by what becomes of it where the same
/// thing was made twice: the side that stays as it is, whose commit is <paramref name="BaseAt"/>, and the one whose is made
/// again on top. <paramref name="KeepsYours"/>: whether the side that stays is the one the Conflicts dialog calls yours.
/// <paramref name="MergedOn"/>: the remote's branch that has the merge already, null for none.</summary>
public sealed record AddedApart(IReadOnlyList<string> OnTop, IReadOnlyList<string> Base, string BaseAt, bool KeepsYours, string? MergedOn);

/// <summary>Which side of a merge stays as it is, others having it already, and which is made again on top of it.</summary>
public static class MergeSides
{
    /// <summary>The names a default branch goes by where no remote says which it is.</summary>
    private static readonly string[] Usual = ["main", "master"];

    /// <summary>Whether HEAD's side stays: a rebase and a cherry-pick put a commit on HEAD, and a branch is merged into the
    /// default one (<paramref name="defaults"/>, as the remotes name it), which others have. Not where what comes in is that
    /// branch's own from its remote (<paramref name="othersShared"/>), as a pull brings it: then HEAD's is what is new.</summary>
    public static bool HeadStays(MergeOperation operation, string? branch, IReadOnlyList<string> defaults, bool othersShared) =>
        operation is MergeOperation.Rebase or MergeOperation.CherryPick
        || branch is not null && !othersShared && (defaults.Count > 0 ? defaults : Usual).Contains(branch, StringComparer.Ordinal);
}

public sealed partial class Git
{
    /// <summary>What each side added in the merge, rebase or cherry-pick under way, else in the last merge on HEAD's own line;
    /// null where there is none, or the two share no history. A <see cref="GitUnreadException"/> where git could not say.</summary>
    public async Task<AddedApart?> AddedApartAsync(MergeOperation operation)
    {
        string? merge = operation is MergeOperation.None ? await LastMergeAsync() : null;
        (string head, string brought) = operation switch
        {
            MergeOperation.Merge => ("HEAD", "MERGE_HEAD"),
            MergeOperation.Rebase => ("HEAD", "REBASE_HEAD"),
            MergeOperation.CherryPick => ("HEAD", "CHERRY_PICK_HEAD"),
            _ => merge is null ? (string.Empty, string.Empty) : ($"{merge}^1", $"{merge}^2"),
        };
        if (head.Length == 0 || await CommitOfAsync(head) is not { } ours || await CommitOfAsync(brought) is not { } other || await MergeBaseAsync(ours, other) is not { } since)
        {
            return null;
        }
        string? branch = await BranchAsync();
        bool shared = branch is not null && (await RemotesHoldingAsync(other, $"refs/remotes/*/{branch}")).Count > 0;
        bool headStays = MergeSides.HeadStays(operation, branch, await DefaultBranchesAsync(), shared);
        (string stays, string onTop) = headStays ? (ours, other) : (other, ours);
        return new AddedApart(await AddedAsync(since, onTop), await AddedAsync(since, stays), stays, headStays && operation is not MergeOperation.Rebase,
            merge is null ? null : (await RemotesHoldingAsync(merge, "refs/remotes")).FirstOrDefault());
    }

    /// <summary>The remotes' branches that have a commit, as git shortens them (origin/main), as last fetched, of those
    /// <paramref name="refs"/> names (git's pattern).</summary>
    private async Task<IReadOnlyList<string>> RemotesHoldingAsync(string commit, string refs) =>
        [.. Sure(await RunAsync(Root, ["for-each-ref", $"--contains={commit}", "--format=%(symref)%(refname:short)", refs])).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(name => !name.StartsWith("refs/", StringComparison.Ordinal))];

    /// <summary>The default branches the remotes name (each one's HEAD), without the remote's name; none where none was fetched.</summary>
    private async Task<IReadOnlyList<string>> DefaultBranchesAsync() =>
        [.. Sure(await RunAsync(Root, ["for-each-ref", "--format=%(symref)", "refs/remotes/*/HEAD"])).Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(named => named.Split('/', 4)).Where(parts => parts.Length == 4).Select(parts => parts[3])];

    private async Task<string?> LastMergeAsync() =>
        Sure(await RunAsync(Root, ["rev-list", "--first-parent", "--min-parents=2", "--max-count=1", "HEAD"])).Output.Trim() is { Length: > 0 } merge ? merge : null;

    private async Task<IReadOnlyList<string>> AddedAsync(string since, string at) =>
        [.. Sure(await RunAsync(Root, ["diff", "--name-only", "--diff-filter=A", "--no-renames", "-z", "--end-of-options", since, at, "--"])).Output
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(f => System.IO.Path.GetFullPath(System.IO.Path.Join(Root, f)))];
}
