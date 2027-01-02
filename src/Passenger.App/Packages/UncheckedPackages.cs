using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>The feed NuGet was to learn of vulnerable packages from as a restore went without that look, as it couldn't be reached
/// (<see cref="RestoreTurns.Unchecked"/>): kept until the look is made up for, which the folder's next opening does too.</summary>
public sealed record UncheckedPackagesState : IStateDocument<UncheckedPackagesState>
{
    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public static bool IsSnapshot => true;

    public string? Feed { get; init; }

    public UncheckedPackagesState Clamped() => this;
}

/// <summary>Makes up for the look for known vulnerabilities that a restore went without (<see cref="FeedReach"/>): what was restored then
/// stands, so nothing would ever restore it again by itself, and none would read as none found. Said in Problems until the feed
/// answers again, looked at as the projects have loaded, the window comes in front or the network changes; then all is restored
/// once more with that look, and its warnings come as every restore's do.</summary>
public sealed class UncheckedPackages(ProjectSession session) : LookedAgain<string>
{
    protected override async Task<IReadOnlyList<string>> FindAsync()
    {
        RestoreTurns turns = session.DesignTimeBuilds.Restores;
        if (!session.Trusted || session.IsEnded || session.Workspace is not { } read || session.Folder is not { } folder)
        {
            return [];
        }
        StateDocument<UncheckedPackagesState>? kept = session.State?.UncheckedPackages;
        if ((turns.Unchecked ?? (kept is null ? null : (await kept.ValueAsync()).Feed)) is not { } feed)
        {
            return [];
        }
        kept?.Set(new UncheckedPackagesState { Feed = feed });
        if (session.CSharp is { IsReady: false } || turns.IsTaken
            || await BackgroundWork.Run(() => FeedReach.OfAsync(read.RestoreRoot, CancellationToken.None)) is { Unchecked: not null })
        {
            return [feed];
        }
        bool restored = await BackgroundWork.Run(() => RestoreAsync(read, folder, session.DesignTimeBuilds.Cache, turns));
        if (session.IsEnded || !restored)
        {
            return [feed];
        }
        turns.Unchecked = null;
        kept?.Set(new UncheckedPackagesState());
        return [];
    }

    /// <summary>Restores all that is loaded as a person's own restore would; whether it ran to its end, whatever it came to.</summary>
    private static async Task<bool> RestoreAsync(WorkspaceModel read, string folder, string cache, RestoreTurns turns)
    {
        using IDisposable turn = await turns.TakeAsync(null, turns.Ended).ConfigureAwait(false);
        EvaluatedProject[] evaluated = [.. read.Projects.Select(p => p.Evaluated).OfType<EvaluatedProject>()];
        string[] restored = [.. evaluated.Where(p => p.Properties.GetValueOrDefault(CarriedProperties.ProjectAssetsFile)?.Value is { Length: > 0 } assets && File.Exists(assets)).Select(p => p.Path)];
        foreach (string path in await SolutionRestores.PathsAsync(restored, () => ProjectHosts.ForAsync(folder), read, cache).ConfigureAwait(false))
        {
            if (!await SolutionRestores.RunAsync(path, folder, read, FirstRestore.Locks(evaluated), null, static _ => { }, turns.Ended).ConfigureAwait(false))
            {
                return false;
            }
        }
        IdeErrors.Write($"Restored {folder} once more, for the look for known vulnerabilities that a restore went without");
        return true;
    }

    protected override bool Same(IReadOnlyList<string> one, IReadOnlyList<string> other) => one.SequenceEqual(other, StringComparer.Ordinal);
}
