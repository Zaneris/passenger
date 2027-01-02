using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>Packages moved in some frameworks alone, where Directory.Packages.props gives each its own version
/// (<see cref="FrameworkVersions"/>).</summary>
public sealed partial class FolderPackages
{
    /// <summary>Moves packages' central versions in the frameworks named alone, as one change: each written in the one element
    /// its framework takes, the others as they were; the project is restored, and those that take the same with it.</summary>
    public async Task<PackageOutcome> MoveInFrameworksAsync(ProjectModel project, IReadOnlyList<(string Id, string Version, IReadOnlyList<string> Frameworks)> packages,
        CommandHistory.Recording? within = null)
    {
        Words place = PackagesWords.FileFor(Words.Verbatim(Path.GetFileName(CentralPackages.PropsOf(project) ?? project.Path)),
            Words.Verbatim(string.Join(", ", packages.SelectMany(p => p.Frameworks).Distinct(StringComparer.OrdinalIgnoreCase))));
        Words moves = Moves([.. packages.Select(p => (p.Id, p.Version))]);
        CentralWrites writes = CentralWrites.None;
        PackageOutcome outcome = await ChangeAsync(PackagesWords.Moving(moves, place), PackagesWords.Move(moves, place), project, within,
            made => manager.RestoreAsync(project.Path, made.Floats, LockOf(project)), () => manager.RestoreAsync(project.Path),
            async () => writes = await FrameworkWritesAsync(project, packages), made => ReachedAsync(project, made, dependents: false));
        return outcome with { Moved = writes.Moved };
    }

    /// <summary>Where each framework's version is written, as the project evaluates once the open files are saved, and the files'
    /// texts with it moved; a refusal saying why where one cannot be.</summary>
    private async Task<CentralWrites> FrameworkWritesAsync(ProjectModel project, IReadOnlyList<(string Id, string Version, IReadOnlyList<string> Frameworks)> packages)
    {
        try
        {
            ProjectModel fresh = await FreshAsync(project, CancellationToken.None);
            List<(string Id, string Version, FrameworkVersion At)> moving = [];
            foreach ((string id, string version, IReadOnlyList<string> frameworks) in packages)
            {
                if (OwnIn(fresh, id, frameworks) is not { } at)
                {
                    return CentralWrites.Refusing(PackagesWords.VersionUnread(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(CentralPackages.PropsOf(project) ?? project.Path))));
                }
                moving.Add((id, version, at));
            }
            // A version written as a property moves where that is set for the framework, which each one's own evaluation says.
            Dictionary<string, MSBuildInsight> each = new(StringComparer.OrdinalIgnoreCase);
            if (await BackgroundWork.Run(() => CentralWrites.NamesProperty(moving)))
            {
                foreach (string framework in fresh.TargetFrameworks)
                {
                    (MSBuildInsight? insight, Words? unread) = await InsightAsync(project, framework);
                    if (unread is not null || insight is null)
                    {
                        return CentralWrites.Refusing(unread ?? PackagesWords.DoesNotEvaluate(Words.Verbatim(project.Shown)));
                    }
                    each[framework] = insight;
                }
            }
            return await BackgroundWork.Run(() => CentralWrites.OfFrameworks(moving, each));
        }
        catch (ProjectHostFailed failed)
        {
            return CentralWrites.Refusing(PackagesWords.VersionsUnread(Words.Verbatim(project.Shown), failed.Why));
        }
    }

    /// <summary>The version of a package that is the frameworks' own in a project; null where they have none.</summary>
    internal static FrameworkVersion? OwnIn(ProjectModel project, string id, IReadOnlyList<string> frameworks) =>
        FrameworkVersions.Of(project, id).FirstOrDefault(v => v.Frameworks.Intersect(frameworks, StringComparer.OrdinalIgnoreCase).Any());

    /// <summary>Why a package cannot move in every framework of a project at once: each has a version of its own, so the one to
    /// move is to be named; null where one version is every framework's.</summary>
    private static Words? AsksFramework(ProjectModel project, IEnumerable<string> ids) => ids.Select(id => (Id: id, Own: FrameworkVersions.Of(project, id))).FirstOrDefault(p => p.Own.Count > 0)
        is { Id: { } package, Own: { } own } ? PackagesWords.NamesFrameworks(Words.Verbatim(package), Words.Verbatim(Path.GetFileName(own[0].File)),
            Words.Verbatim(string.Join(", ", own.Select(v => $"{v.Named} {v.At.Shown}")))) : null;

    /// <summary>A run's moves of frameworks' own versions in a project, as one change: those that no longer raise theirs passed
    /// over (another project's change moved them, or the person did), <paramref name="moved"/> told how many went.</summary>
    private async Task<PackageOutcome?> UpdateInFrameworksAsync(ProjectModel project, IReadOnlyList<PackageUpdate> asked, CommandHistory.Recording recording, Action<int> moved, List<Words> skipped)
    {
        List<(string Id, string Version, IReadOnlyList<string> Frameworks)> eligible = [];
        foreach (PackageUpdate update in asked)
        {
            FrameworkVersion? own = OwnIn(project, update.Id, update.Within!);
            if (own is null)
            {
                skipped.Add(PackagesWords.SkippedRemoved(Words.Verbatim(project.Shown), Words.Verbatim(update.Id)));
            }
            else if (InstalledVersion.Move(update.Version, [own.At]) == PackageMove.Update)
            {
                eligible.Add((update.Id, update.Version, update.Within!));
            }
        }
        if (eligible.Count == 0)
        {
            return null;
        }
        PackageOutcome outcome = await MoveInFrameworksAsync(project, eligible, recording);
        if (outcome.Done)
        {
            moved(eligible.Count);
        }
        return outcome;
    }
}
