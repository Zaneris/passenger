using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Vcs;

/// <summary>How many lines a change adds and removes, counted one way wherever it is said: the lines of a diff's changes
/// on either side (<see cref="FileDiff.Hunks"/>), a changed line one of each, so a file's number in a list is its diff's
/// own. Two texts whose lines differ in their separators alone, or in the last line's, change none.</summary>
public readonly record struct LinesChanged(int Added, int Removed)
{
    /// <summary>Whether no line changed.</summary>
    public bool IsNone => Added == 0 && Removed == 0;

    /// <summary>The lines of a diff's changes, or of those chosen of them.</summary>
    public static LinesChanged Of(IReadOnlyList<DiffHunk> changes)
    {
        int added = 0;
        int removed = 0;
        foreach (DiffHunk change in changes)
        {
            added += change.NewCount;
            removed += change.OldCount;
        }
        return new LinesChanged(added, removed);
    }

    /// <summary>The lines from one text to another, an empty one for a side with no file: a new file's all added, a deleted
    /// one's all removed.</summary>
    public static LinesChanged Between(string before, string after) =>
        before.Length == 0 ? new(LineDiff.Count(after), 0)
        : after.Length == 0 ? new(0, LineDiff.Count(before))
        : Of(LineDiff.Hunks(LineDiff.Lines(before), LineDiff.Lines(after)));

    public static LinesChanged operator +(LinesChanged one, LinesChanged other) => new(one.Added + other.Added, one.Removed + other.Removed);
}

/// <summary>The two versions of a file its lines are counted between, as its diff shows them: at <paramref name="Before"/>,
/// where it was <paramref name="From"/>, and at <paramref name="After"/>, each a revision, <see cref="Index"/> or
/// <see cref="WorkingTree"/>, null for a side with no file.</summary>
public readonly record struct FileVersions(string? Before, string From, string? After, string Path)
{
    /// <summary>The last commit's version.</summary>
    public const string Head = "HEAD";

    /// <summary>The version git's index holds, as git names it.</summary>
    public const string Index = "";

    /// <summary>The file as it is now: its open text, else the disk's; no revision git takes.</summary>
    public const string WorkingTree = ":";

    /// <summary>Whether a change is one of lines at all: no submodule's, none in conflict, which has three versions, and none
    /// of a file stored through a filter that runs only once the folder is trusted.</summary>
    public static bool HasLines(FileChange change) => change is { Kind: not ChangeKind.Conflicted, Submodule: SubmoduleChange.None, Filter: null };

    /// <summary>What a commit did to a file: its first parent's version and its own; null for a change of no lines.</summary>
    public static FileVersions? In(CommitInfo commit, FileChange change) =>
        Between(change, commit.Parents.Count > 0 ? commit.Parents[0] : null, commit.Hash);

    /// <summary>What a stash holds of a file: the version it was made on and the stash's, a new file's in its third parent.</summary>
    public static FileVersions? In(StashInfo stash, FileChange change) =>
        change.Kind is ChangeKind.Unversioned ? new(null, change.Path, $"{stash.Commit}^3", change.Path) : Between(change, $"{stash.Commit}^1", stash.Commit);

    /// <summary>A change between two versions, an added file with none before and a deleted one with none after.</summary>
    public static FileVersions? Between(FileChange change, string? before, string? after) => !HasLines(change) ? null
        : new(change.Kind is ChangeKind.Added ? null : before, change.From ?? change.Path, change.Kind is ChangeKind.Deleted ? null : after, change.Path);
}

/// <summary>An open file's text as the editor has it, and the encoding it is read in.</summary>
public sealed record OpenText(TextSnapshot Text, Encoding Encoding);

/// <summary>What a file's lines were counted as (none where it is not text, or git is told it is not: a link, a file stored
/// through a filter, one its attributes call binary), and of what: each side's commit and blob, or the text or the disk's
/// file it was read from.</summary>
public sealed record LinesCounted(LinesChanged? Lines)
{
    /// <summary>The commit the earlier version is of (null for none), and its blob there (empty for none).</summary>
    internal string? BeforeAt { get; init; }

    internal string BeforeBlob { get; init; } = string.Empty;

    /// <summary>What the later version was read from: a commit, the index as it stood, an open text or a file's stamp; null
    /// where it may have changed unseen since.</summary>
    internal object? AfterAt { get; init; }

    internal string AfterBlob { get; init; } = string.Empty;

    /// <summary>Whether the file has no earlier version.</summary>
    public bool IsNew => BeforeBlob.Length == 0;

    /// <summary>Whether they were counted of this very text.</summary>
    public bool IsOf(TextSnapshot text) => ReferenceEquals(AfterAt, text);

    /// <summary>Counted anew by its open text's own comparison as it is edited.</summary>
    public LinesCounted Edited(LinesChanged lines, TextSnapshot text) => this with { Lines = lines, AfterAt = text };
}
