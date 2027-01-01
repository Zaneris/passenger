using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Passenger.App.State;
using Passenger.Core;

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

    /// <summary>The most files held back in a repository.</summary>
    public const int MostHeld = 500;

    /// <summary>Whether a commit made here is signed off (git commit --signoff), as the Commit window's Sign-off was left.</summary>
    public bool SignOff { get; init; }

    /// <summary>Whether the Commit window lists its files under their folders, as its Group By menu was left.</summary>
    public bool GroupsByDirectory { get; init; }

    /// <summary>The messages committed from the Commit window, newest first, each once, by the repository's top folder.</summary>
    [KeptPath]
    public Dictionary<string, List<string>> Messages { get; init; } = [];

    /// <summary>The files unticked in the Commit window, each whole or some of its changes, by the repository's top folder:
    /// left out of its commits until ticked again, or until their changes are gone for good (<see cref="HeldBack"/>).</summary>
    [KeptPath]
    public Dictionary<string, List<HeldFile>> Held { get; init; } = [];

    /// <summary>The stashes a checkout made that are unstashed as the branch they were made on is checked out again.</summary>
    public List<ReturningStash> Returning { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>By repository: its messages, the person's first, and the files held back by path.</summary>
    public static CommitState Joined(CommitState own, CommitState shared, CommitState last, Joining joining) => Joining.Whole(own, shared, last) with
    {
        Messages = own.Messages.Keys.Union(shared.Messages.Keys).ToDictionary(r => r, r => Joining.Members(Of(own.Messages, r), Of(shared.Messages, r), Of(last.Messages, r))),
        Held = own.Held.Keys.Union(shared.Held.Keys).ToDictionary(r => r, r => Joining.Entries(Of(own.Held, r), Of(shared.Held, r), Of(last.Held, r), f => f.Path, StringComparer.Ordinal)),
        Returning = Joining.Entries(own.Returning, shared.Returning, last.Returning, r => r),
    };

    private static List<T> Of<T>(Dictionary<string, List<T>> kept, string repository) => kept.GetValueOrDefault(repository) ?? [];

    public CommitState Clamped() => this with
    {
        Returning = [.. (Returning ?? []).Where(r => r is { Repository.Length: > 0, Branch.Length: > 0, Stash.Length: > 0 }).TakeLast(MostRepositories)],
        Messages = (Messages ?? []).Where(m => m.Key.Length > 0 && m.Value is not null).Take(MostRepositories)
            .ToDictionary(m => m.Key, m => m.Value.Where(t => t is { Length: > 0 and <= LongestMessage }).Distinct(StringComparer.Ordinal).Take(MostMessages).ToList()),
        Held = (Held ?? []).Where(h => h.Key.Length > 0 && h.Value is not null).Take(MostRepositories)
            .ToDictionary(h => h.Key, h => h.Value.Where(f => f is { Path.Length: > 0 } && (f.Changes is null || f.Changes.Count > 0 && f.Changes.All(Hashed)))
                .Select(f => f.Made is { } made && (made.Count is 0 or > HeldBack.MostMade || !made.All(Hashed)) ? f with { Made = null } : f)
                .DistinctBy(f => f.Path, StringComparer.Ordinal).Take(MostHeld).ToList()),
    };

    private static bool Hashed(string change) => change is { Length: HeldBack.ChangeLength };
}

/// <summary>A stash a checkout made of the changes on <paramref name="Branch"/> in the repository whose top is
/// <paramref name="Repository"/>, by its commit, to unstash as that branch is checked out again.</summary>
public sealed record ReturningStash([property: KeptPath] string Repository, string Branch, string Stash);

/// <summary>A file held back from the Commit window's commits, by its path from the repository's top as git names it: whole,
/// or only the changes of it whose hashes are <paramref name="Changes"/> (<see cref="HeldBack.ChangesOf"/>), each held while
/// the file makes it.</summary>
public sealed record HeldFile(string Path, List<string>? Changes = null)
{
    /// <summary>When the file was first seen no longer changed (stashed, checked out over, committed or put back), its hold
    /// kept for its change to come back; null while the file holds a change seen to be the one held.</summary>
    public DateTimeOffset? Gone { get; init; }

    /// <summary>Held whole, the hashes of the changes the file made as last read, which its change is known by once gone;
    /// null where none were read.</summary>
    public List<string>? Made { get; init; }

    /// <summary>The file's stamp as <see cref="Made"/> was read, for the window's life.</summary>
    [JsonIgnore]
    public FileStamp? MadeFrom { get; init; }
}
