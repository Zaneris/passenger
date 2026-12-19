using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Vcs;

/// <summary>How a folder's commits are made beyond their files: whether they are signed off, whether the Commit window
/// lists the files under their folders, the messages committed from it in each repository the folder holds, the files and
/// changes left out of its commits in each, and the stashes a checkout made to unstash on returning.</summary>
public sealed record CommitState : IStateDocument<CommitState>
{
    /// <summary>The most messages kept for a repository, the most repositories, and the longest message kept.</summary>
    public const int MostMessages = 50;

    public const int MostRepositories = 50;

    public const int LongestMessage = 20_000;

    /// <summary>The most files held back in a repository, and the longest text a change held back keeps of either side.</summary>
    public const int MostHeld = 500;

    public const int LongestHeldChange = 20_000;

    /// <summary>Whether a commit made here is signed off (git commit --signoff), as the Commit window's Sign-off was left.</summary>
    public bool SignOff { get; init; }

    /// <summary>Whether the Commit window lists its files under their folders, as its Group By menu was left.</summary>
    public bool GroupsByDirectory { get; init; }

    /// <summary>The messages committed from the Commit window, newest first, each once, by the repository's top folder.</summary>
    public Dictionary<string, List<string>> Messages { get; init; } = [];

    /// <summary>The files unticked in the Commit window, each whole or some of its changes, by the repository's top folder:
    /// left out of its commits until ticked again, or until their changes are gone (<see cref="HeldBack"/>).</summary>
    public Dictionary<string, List<HeldFile>> Held { get; init; } = [];

    /// <summary>The stashes a checkout made that are unstashed as the branch they were made on is checked out again.</summary>
    public List<ReturningStash> Returning { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public CommitState Clamped() => this with
    {
        Returning = [.. (Returning ?? []).Where(r => r is { Repository.Length: > 0, Branch.Length: > 0, Stash.Length: > 0 }).TakeLast(MostRepositories)],
        Messages = (Messages ?? []).Where(m => m.Key.Length > 0 && m.Value is not null).Take(MostRepositories)
            .ToDictionary(m => m.Key, m => m.Value.Where(t => t is { Length: > 0 and <= LongestMessage }).Distinct(StringComparer.Ordinal).Take(MostMessages).ToList()),
        Held = (Held ?? []).Where(h => h.Key.Length > 0 && h.Value is not null).Take(MostRepositories)
            .ToDictionary(h => h.Key, h => h.Value.Where(f => f is { Path.Length: > 0 } && (f.Changes is null || f.Changes.Count > 0 && f.Changes.All(c => c is { Was: not null, Is: not null })))
                .DistinctBy(f => f.Path, StringComparer.Ordinal).Take(MostHeld).ToList()),
    };
}

/// <summary>A stash a checkout made of the changes on <paramref name="Branch"/> in the repository whose top is
/// <paramref name="Repository"/>, by its commit, to unstash as that branch is checked out again.</summary>
public sealed record ReturningStash(string Repository, string Branch, string Stash);

/// <summary>A file held back from the Commit window's commits, by its path from the repository's top as git names it: whole,
/// or only <paramref name="Changes"/> of it.</summary>
public sealed record HeldFile(string Path, List<HeldChange>? Changes = null);

/// <summary>A change of a file held back, by what it does: the lines of the last commit it replaces (<paramref name="Was"/>)
/// and the lines it puts there (<paramref name="Is"/>), each side's lines joined by line feeds. It is held while the file makes it.</summary>
public sealed record HeldChange(string Was, string Is);
