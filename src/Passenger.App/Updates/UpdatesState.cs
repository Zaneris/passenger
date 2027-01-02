using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Updates;

/// <summary>What the update check keeps: the newest release's version it has said is out, so each newer version is
/// announced once, however often Passenger starts while it stays the latest; what it last read of GitHub's list of releases
/// and when GitHub said to ask again (<see cref="GitHubListing"/>); the version a session closed to install, so the next
/// start says whether it did, and why it did not where the install said; the version whose notes What's New showed last
/// (or a fresh state began on), so a newer one shows its own once; and whether the first start's question of the theme
/// still waits for the person.</summary>
public sealed record UpdatesState : IStateDocument<UpdatesState>
{
    public string? Announced { get; init; }

    /// <summary>The newest preview announced, apart, as a preview's version is above that of a stable release still to come
    /// out before its own, which would then go unsaid.</summary>
    public string? AnnouncedPreview { get; init; }

    /// <summary>The newest stable security release a preview's copy was told it lacks the fixes of
    /// (<see cref="ReleaseCheck.Below"/>), said once.</summary>
    public string? LackingSaid { get; init; }

    public GitHubListing? GitHub { get; init; }

    /// <summary>The release a patch failed to make here, downloaded whole at every start from then on.</summary>
    public string? Unpatched { get; init; }

    /// <summary>The version installed whose files were found other than released, for which no patch is asked.</summary>
    public string? Altered { get; init; }

    public string? Installing { get; init; }

    /// <summary>Why the version a session closed to install was not installed, where the install could say: kept as what
    /// it says, so the next start says it in the language then in force.</summary>
    public KeptWords? NotInstalled { get; init; }

    /// <summary>The version whose release notes What's New showed last, or the one a fresh state began on; null in a state
    /// a Passenger before What's New kept, which counts as an older version's.</summary>
    public string? NotesShown { get; init; }

    /// <summary>Whether a start an agent made of a new state left the first start's question of the theme to the person's
    /// next start.</summary>
    public bool FirstStartLeft { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned, KeptAsWords];

    /// <summary>The step from a why kept as a sentence in English to words kept (<see cref="KeptWords"/>), said as written.</summary>
    private static void KeptAsWords(JsonObject document)
    {
        if (document["notInstalled"] is JsonValue said && said.TryGetValue(out string? english))
        {
            document["notInstalled"] = new JsonObject { ["english"] = english };
        }
    }

    public UpdatesState Clamped() => this with
    {
        Announced = string.IsNullOrWhiteSpace(Announced) ? null : Announced.Trim(),
        AnnouncedPreview = string.IsNullOrWhiteSpace(AnnouncedPreview) ? null : AnnouncedPreview.Trim(),
        LackingSaid = string.IsNullOrWhiteSpace(LackingSaid) ? null : LackingSaid.Trim(),
        Unpatched = string.IsNullOrWhiteSpace(Unpatched) ? null : Unpatched.Trim(),
        Altered = string.IsNullOrWhiteSpace(Altered) ? null : Altered.Trim(),
        Installing = string.IsNullOrWhiteSpace(Installing) ? null : Installing.Trim(),
        NotInstalled = string.IsNullOrWhiteSpace(NotInstalled?.English) ? null : NotInstalled,
        NotesShown = string.IsNullOrWhiteSpace(NotesShown) ? null : NotesShown.Trim(),
    };
}
