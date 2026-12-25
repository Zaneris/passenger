namespace Passenger.Vcs;

/// <summary>The files each side of a merge added since the two went apart (full paths), and the commit theirs ends at.</summary>
public sealed record AddedApart(IReadOnlyList<string> Yours, IReadOnlyList<string> Theirs, string TheirsAt);

public sealed partial class Git
{
    /// <summary>What each side added in the merge under way (a rebase's yours being the commit put on theirs), else in the last
    /// merge on HEAD's own line; null where there is none, or the two share no history. A <see cref="GitUnreadException"/> where
    /// git could not say.</summary>
    public async Task<AddedApart?> AddedApartAsync(MergeOperation operation)
    {
        (string yours, string theirs) = operation switch
        {
            MergeOperation.Merge => ("HEAD", "MERGE_HEAD"),
            MergeOperation.Rebase => ("REBASE_HEAD", "HEAD"),
            MergeOperation.CherryPick => ("HEAD", "CHERRY_PICK_HEAD"),
            _ => await LastMergeAsync() is { } merge ? ($"{merge}^1", $"{merge}^2") : (string.Empty, string.Empty),
        };
        return yours.Length > 0 && await CommitOfAsync(yours) is { } ours && await CommitOfAsync(theirs) is { } other && await MergeBaseAsync(ours, other) is { } since
            ? new AddedApart(await AddedAsync(since, ours), await AddedAsync(since, other), other) : null;
    }

    private async Task<string?> LastMergeAsync() =>
        Sure(await RunAsync(Root, ["rev-list", "--first-parent", "--min-parents=2", "--max-count=1", "HEAD"])).Output.Trim() is { Length: > 0 } merge ? merge : null;

    private async Task<IReadOnlyList<string>> AddedAsync(string since, string at) =>
        [.. Sure(await RunAsync(Root, ["diff", "--name-only", "--diff-filter=A", "--no-renames", "-z", "--end-of-options", since, at, "--"])).Output
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(f => System.IO.Path.GetFullPath(System.IO.Path.Join(Root, f)))];
}
