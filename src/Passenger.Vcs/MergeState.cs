using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>What git is in the middle of, stopped for its conflicts (a rebase also at a step of its list).</summary>
public enum MergeOperation
{
    None,
    Merge,
    Rebase,
    CherryPick,
    Revert,
}

/// <summary>Git's own words for what it is in the middle of.</summary>
public static class MergeOperations
{
    /// <summary>The command git runs the operation by, which its <c>--abort</c> and <c>--continue</c> take ("cherry-pick");
    /// null with nothing under way.</summary>
    public static string? Command(this MergeOperation operation) => operation switch
    {
        MergeOperation.Merge => "merge",
        MergeOperation.Rebase => "rebase",
        MergeOperation.CherryPick => "cherry-pick",
        MergeOperation.Revert => "revert",
        _ => null,
    };
}

/// <summary>What the working tree is in the middle of and the names git's two sides go by: <see cref="Ours"/> is HEAD's
/// side (the branch checked out; during a rebase the branch rebased onto), <see cref="Theirs"/> the side brought in
/// (the merged branch; the rebased one), <see cref="Commit"/> the commit a rebase, a cherry-pick or a revert stopped at,
/// <see cref="Message"/> the commit message git wrote for finishing it, <see cref="Stop"/> the step of a rebase's list it
/// stopped at, where it stopped for no conflicts, and <see cref="Subject"/> the subject of the commit a rebase stopped at.</summary>
public sealed record MergeState(MergeOperation Operation, string Ours, string? Theirs, string? Commit, string? Message, RebaseStop? Stop = null, string? Subject = null)
{
    public static MergeState Idle { get; } = new(MergeOperation.None, "HEAD", null, null, null);

    /// <summary>Whether a commit finishes the operation, which git makes only of the whole index.</summary>
    public bool CommitsWhole => Operation is MergeOperation.Merge or MergeOperation.CherryPick or MergeOperation.Revert;

    /// <summary>What is under way in a person's words, its conflicts resolved or not; null with nothing under way.</summary>
    public Words? UnderWay => Operation switch
    {
        MergeOperation.Merge => GitWords.MergingInto(Named(Theirs), Named(Ours)),
        MergeOperation.Rebase => Stop switch
        {
            { Step: RebaseStep.Edit } => GitWords.RebasingStoppedEdit(Named(Theirs), Named(Ours), Named(Commit)),
            { Step: RebaseStep.Break } => GitWords.RebasingStoppedBreak(Named(Theirs), Named(Ours)),
            { Step: RebaseStep.Exec } exec => GitWords.RebasingStoppedExec(Named(Theirs), Named(Ours), Named(exec.Command)),
            _ => Commit is null ? GitWords.RebasingOnto(Named(Theirs), Named(Ours)) : GitWords.RebasingStoppedAt(Named(Theirs), Named(Ours), Named(Commit)),
        },
        MergeOperation.CherryPick => GitWords.CherryPicking(Named(Commit)),
        MergeOperation.Revert => GitWords.Reverting(Named(Commit)),
        _ => null,
    };

    /// <summary>The commit a rebase stopped at, by its hash and its subject where git said it.</summary>
    private string StoppedAt => Subject is null ? $"{Commit}" : $"{Commit} {Subject}";

    /// <summary>The words the Conflicts dialog and the merge window use for the sides.
    /// <paramref name="stash"/> names the stash an unstash with conflicts applied, which git keeps no record of, and <paramref name="putBack"/> the one
    /// git keeps of changes set aside for what has finished (<see cref="Git.PutBackInConflictAsync"/>), which are the person's own.</summary>
    public ConflictSides Sides(string? stash, string? putBack = null) => Operation switch
    {
        MergeOperation.Merge => new(GitWords.SidesMerge(Named(Theirs), Named(Ours)), Ours, Theirs, GitWords.SideYoursBranch(Named(Ours)), GitWords.SideChangesFromBranch(Named(Theirs)),
            Swapped: false),
        // Rebasing, "yours" is the branch being rebased, which git calls theirs.
        MergeOperation.Rebase => new(Commit is null ? GitWords.SidesRebase(Named(Theirs), Named(Ours)) : GitWords.SidesRebaseStopped(Named(Theirs), Named(Ours), Named(StoppedAt)),
            Theirs, Ours, Commit is null ? GitWords.SideRebasing(Named(Theirs)) : GitWords.SideRebasingCommit(Named(Commit), Named(Theirs)),
            GitWords.SideRebasedAndFrom(Named(Ours)), Swapped: true),
        MergeOperation.CherryPick => new(GitWords.SidesCherryPick(Named(Commit)), Ours, null, GitWords.SideLocalChanges, GitWords.SideFromCherryPick(Named(Commit)), Swapped: false),
        MergeOperation.Revert => new(GitWords.SidesRevert(Named(Commit)), Ours, null, GitWords.SideLocalChanges, GitWords.SideChangesFrom(Named(Commit)), Swapped: false),
        // Put back onto the branch, the person's changes are git's theirs.
        MergeOperation.None when putBack is not null => new(GitWords.SidesPutBack(branch: Named(Ours), stash: Named(putBack)), null, Ours, GitWords.SideUncommitted,
            GitWords.SideBranchNow(Named(Ours)), Swapped: true),
        _ when stash is not null => new(GitWords.SidesUnstash(Named(stash)), Ours, null, GitWords.SideLocalChangesUnstash, GitWords.SideFromStash, Swapped: false),
        _ => new(GitWords.SidesConflicts, Ours, null, GitWords.SideYourVersion, GitWords.SideTheirVersion, Swapped: false),
    };

    /// <summary>A branch, commit or command named in the words, as written, a side that is no branch in the reader's
    /// language; nothing where git named none.</summary>
    internal static Words Named(string? name) => name == DetachedHead ? GitWords.DetachedHead : Words.Verbatim(name ?? string.Empty);

    /// <summary>What git's state names a side that is no branch (a rebase of a detached HEAD), said in the reader's language
    /// where the words name it (<see cref="Named"/>).</summary>
    [VerbatimWords("a side's name as the state keeps it, which the words name in the reader's language")]
    public const string DetachedHead = "detached HEAD";
}

/// <summary>The steps of a rebase's list that stop it with no conflicts, handing the tree to the person.</summary>
public enum RebaseStep
{
    Edit,
    Break,
    Exec,
}

/// <summary>A step of an interactive rebase's list that stopped it with the tree handed to the person, who may commit
/// there (amend the commit to edit, or add commits of their own) before it goes on: an edit, a break, or an exec that
/// failed or left changes, <see cref="Command"/> its command.</summary>
public sealed record RebaseStop(RebaseStep Step, string? Command = null)
{
    /// <summary>The stop the last step a rebase did makes, read from its done list (git-rebase-todo's lines as it did
    /// them, a step's word or its letter first); null for any other step, which stops only for conflicts.</summary>
    public static RebaseStop? Of(string? done)
    {
        string? last = done?.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !l.StartsWith('#'));
        if (last is null)
        {
            return null;
        }
        int space = last.IndexOfAny([' ', '\t']);
        string word = space < 0 ? last : last[..space];
        return word switch
        {
            "edit" or "e" => new RebaseStop(RebaseStep.Edit),
            "break" or "b" => new RebaseStop(RebaseStep.Break),
            "exec" or "x" when space > 0 => new RebaseStop(RebaseStep.Exec, last[(space + 1)..].Trim()),
            _ => null,
        };
    }
}

/// <summary>A conflict's two sides as the person sees them: what is under way, the branch each column of the Conflicts
/// dialog names (Yours, Theirs), the merge window's titles over its left and right sides, and whether yours is git's
/// "theirs" (a rebase).</summary>
public sealed record ConflictSides(Words Description, string? Yours, string? Theirs, Words LeftTitle, Words RightTitle, bool Swapped)
{
    public Words YoursColumn => Yours is null ? GitWords.ColumnYours : GitWords.ColumnYoursOf(MergeState.Named(Yours));

    public Words TheirsColumn => Theirs is null ? GitWords.ColumnTheirs : GitWords.ColumnTheirsOf(MergeState.Named(Theirs));

    /// <summary>Whether yours has the file, git's ours or theirs as the sides are swapped.</summary>
    public bool YoursHas(GitConflict conflict) => Swapped ? conflict.HasTheirs : conflict.HasOurs;

    public bool TheirsHas(GitConflict conflict) => Swapped ? conflict.HasOurs : conflict.HasTheirs;
}
