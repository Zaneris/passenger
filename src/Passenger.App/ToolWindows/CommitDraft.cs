using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>What is typed and chosen for a repository's next commit, kept by the Commit window for each by its top (<see cref="CommitView"/>):
/// the one place for it, so nothing of one repository's goes into another's commit, nor is lost while another's tab is shown.
/// While it is the one shown, the window's own boxes say it, and it holds what they said as they were last left.</summary>
internal sealed class CommitDraft
{
    public string Message { get; set; } = string.Empty;

    public bool Amend { get; set; }

    /// <summary>How often the person turned Amend, by which a commit tells that it was turned since it was pressed.</summary>
    public int AmendTurns { get; set; }

    /// <summary>What Amend was ticked for: the branch checked out (null for none) and its last commit, which follows a commit made on it.</summary>
    public (string? Branch, string? Commit)? AmendsOn { get; set; }

    /// <summary>The message Amend put in the box as it was ticked, and what the box held before; null while it gave none.</summary>
    public (string? Before, string? Given)? AmendGave { get; set; }

    /// <summary>The merge's message the box was given, taken away again if the merge ends some other way.</summary>
    public string? Prefilled { get; set; }

    /// <summary>Whether this commit is to be signed, where the person turned it; null as git's config has it.</summary>
    public bool? Sign { get; set; }

    /// <summary>Why the last commit was not made for its signing.</summary>
    public string? Unsigned { get; set; }

    /// <summary>Whether the moves go first, where the window offers it, and with which message, as typed and as the window last wrote it.</summary>
    public bool MovesFirst { get; set; } = true;

    [VerbatimWords("a commit's message, in English as it stays in the repository")]
    public string MovesMessage { get; set; } = string.Empty;

    public string MovesWritten { get; set; } = string.Empty;

    /// <summary>Each file's box as last listed, and whether it was a new file then.</summary>
    public Dictionary<string, (bool Chosen, bool New)> Boxes { get; } = new(PathNames.Comparer);
}
