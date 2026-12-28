using Passenger.App.Editors;
using Passenger.App.Migrations;
using Passenger.App.MSBuild;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>A package moved to a version in projects; or, with <see cref="Frameworks"/>, a vulnerable version they get only
/// through others fixed by a reference of their own at that version (<see cref="TransitiveFix"/>).</summary>
public sealed record PackageUpdate(string Id, string Version, IReadOnlyList<string> Projects)
{
    /// <summary>The frameworks a fix references the package in (none for the project's whole); null for an update.</summary>
    public IReadOnlyList<string>? Frameworks { get; init; }

    /// <summary>The frameworks whose own central version it moves, the others' left as they are (<see cref="FrameworkVersions"/>);
    /// null for one version that is every framework's.</summary>
    public IReadOnlyList<string>? Within { get; init; }
}

/// <summary>A run of package updates as it is named: one command of Undo and one Local History set by <see cref="Name"/>,
/// the words it says while it works, and the action its work is held under, which an agent's ide_action is answered by.</summary>
public sealed record UpdateRun(Words Name, Words Stage, string Action)
{
    /// <summary>Update All, every update the Updates tab lists.</summary>
    public static UpdateRun All { get; } = new(PackagesWords.UpdateAll, PackagesWords.UpdatingAll, AppActions.NuGetUpdateAll);
}

public sealed record PackageUpdateResult(int Updated, IReadOnlyList<Words> Skipped, int Remaining, Words? Failure)
{
    public Words Message
    {
        get
        {
            Words updated = Skipped.Count > 0 ? PackagesWords.UpdatedSkipped(PackagesWords.Updated(Updated), Skipped.Aggregate(Clauses.Then)) : PackagesWords.Updated(Updated);
            return Failure is { } failure ? Clauses.Then(Clauses.Then(updated, failure), PackagesWords.Remaining(Remaining)) : updated;
        }
    }
}

public sealed partial class FolderPackages
{
    private CancellationTokenSource? bulkStopping;
    private UpdateRun? bulkRun;
    private CommandHistory.Recording? bulkRecording;
    private PackageOutcome? bulkLastChange;
    private readonly Dictionary<string, byte[]?> bulkSnapshots = new(PathNames.Comparer);

    /// <summary>The projects whose versions a change of the run moved since they were last restored.</summary>
    private readonly HashSet<string> bulkStale = new(PathNames.Comparer);

    /// <summary>Fresh evaluations use the same solution properties as the session's project model.</summary>
    public Func<ProjectModel, IReadOnlyDictionary<string, string>>? EvaluationProperties { get; set; }

    /// <summary>Moves packages to their versions in projects (and makes the fixes among them) as one run, named
    /// <paramref name="run"/>: project by project, each read again first, its moves one change, stopped by the first
    /// that fails or an edit the person makes to a file it wrote, the whole one command of Undo.</summary>
    public async Task<PackageUpdateResult> UpdateAsync(IReadOnlyList<PackageUpdate> updates,
        Func<ProjectModel, string, string, CommandHistory.Recording?, CancellationToken, Task<bool>>? before, UpdateRun run)
    {
        if (IsBusy || Commands is null)
        {
            return new PackageUpdateResult(0, [], updates.Sum(u => u.Projects.Count), PackagesWords.UnderWayOrNoHistory(Refusals.PackageChangeUnderWay));
        }
        IsBusy = true;
        changing = run.Stage;
        using IDisposable held = BackgroundWork.Scope();
        using Working? working = Work?.Begin(run.Action, run.Stage);
        using CancellationTokenSource stopping = working is null ? new() : CancellationTokenSource.CreateLinkedTokenSource(working.Stopping);
        bulkStopping = stopping;
        bulkRun = run;
        using CancellationTokenRegistration stop = stopping.Token.Register(manager.Stop);
        int updated = 0;
        int remaining = updates.Sum(u => u.Projects.Count);
        List<Words> skipped = [];
        Words? failure = null;
        List<string> written = [];
        ChangeBegun?.Invoke(this, run.Stage);
        try
        {
            if (SaveFirst is { } save && await save(working, stopping.Token) is { } unsaved)
            {
                failure = unsaved;
            }
            else
            {
                using CommandHistory.Recording recording = Commands.RecordWrites(run.Name);
                bulkRecording = recording;
                string[] paths = [.. updates.SelectMany(u => u.Projects).Distinct(PathNames.Comparer).OrderBy(p => p, PathNames.Comparer)];
                foreach (string path in paths)
                {
                    stopping.Token.ThrowIfCancellationRequested();
                    ProjectModel? project = Projects.FirstOrDefault(p => PathNames.Same(p.Path, path) && p.Exists);
                    PackageUpdate[] asked = [.. updates.Where(u => u.Projects.Contains(path, PathNames.Comparer))];
                    if (project is null)
                    {
                        skipped.Add(PackagesWords.ProjectGone(Words.Verbatim(Path.GetFileName(path))));
                        remaining -= asked.Length;
                        continue;
                    }
                    Words named = Words.Verbatim(project.Shown);
                    working?.Say(PackagesWords.UpdatingIn(named));
                    if (SaveFirst is { } saveProject && await saveProject(working, stopping.Token) is { } unsavedProject)
                    {
                        failure = PackagesWords.InProject(named, unsavedProject);
                        break;
                    }
                    stopping.Token.ThrowIfCancellationRequested();
                    if (ChangedBulkFile() is { } changed)
                    {
                        failure = changed;
                        break;
                    }
                    project = await FreshAsync(project, stopping.Token);
                    List<(string Id, string Version)> targets = [];
                    HashSet<string> centrally = new(StringComparer.OrdinalIgnoreCase);
                    foreach (PackageUpdate target in asked.Where(a => a.Frameworks is null && a.Within is null))
                    {
                        InstalledVersion[] at = await StandingAsync(project, target.Id, centrally);
                        if (at.Length == 0 || at.Any(v => v.Version is null) || InstalledVersion.Lowered(target.Version, at).Count > 0)
                        {
                            skipped.Add(PackagesWords.SkippedRemoved(named, Words.Verbatim(target.Id)));
                            remaining--;
                            continue;
                        }
                        if (at.FirstOrDefault(v => !v.Takes(target.Version)) is { } keeping)
                        {
                            skipped.Add(PackagesWords.SkippedOutside(named, Words.Verbatim(target.Id), Words.Verbatim(target.Version), Words.Verbatim(keeping.Given ?? string.Empty)));
                            remaining--;
                            continue;
                        }
                        if (InstalledVersion.Move(target.Version, at) == PackageMove.None)
                        {
                            remaining--;
                            continue;
                        }
                        bulkLastChange = null;
                        if (before is not null && !await before(project, target.Id, target.Version, recording, stopping.Token))
                        {
                            if (bulkLastChange is { Done: false } failed)
                            {
                                failure = stopping.IsCancellationRequested ? PackagesWords.StoppedIn(named) : PackagesWords.InProject(named, failed.Failure(PackagesWords.UpdateFailed)!);
                                break;
                            }
                            if (bulkLastChange is { Done: true })
                            {
                                updated++;
                            }
                            skipped.Add(PackagesWords.SkippedDeclined(named, Words.Verbatim(target.Id)));
                            remaining--;
                            project = await FreshAsync(project, stopping.Token);
                            continue;
                        }
                        targets.Add((target.Id, target.Version));
                    }
                    if (failure is not null)
                    {
                        break;
                    }
                    stopping.Token.ThrowIfCancellationRequested();
                    // A provider check may itself have updated a set, so compare again before writing this project's batch.
                    project = await FreshAsync(project, stopping.Token);
                    List<(string Id, string Version)> eligible = [];
                    foreach ((string id, string version) in targets)
                    {
                        InstalledVersion[] at = await StandingAsync(project, id, centrally);
                        if (at.Length > 0 && at.All(v => v.Version is not null) && InstalledVersion.Move(version, at) == PackageMove.Update)
                        {
                            eligible.Add((id, version));
                        }
                        else
                        {
                            skipped.Add(PackagesWords.SkippedHandled(named, Words.Verbatim(id)));
                            remaining--;
                        }
                    }
                    if (eligible.Count > 0)
                    {
                        PackageOutcome outcome = await InstallSetAsync(project, eligible, recording, Alongside(project, eligible, updates), centrally);
                        written.AddRange(outcome.Written);
                        if (!outcome.Done)
                        {
                            failure = stopping.IsCancellationRequested ? PackagesWords.StoppedIn(named) : PackagesWords.InProject(named, outcome.Failure(PackagesWords.UpdateFailed)!);
                            break;
                        }
                        updated += eligible.Count;
                        remaining -= eligible.Count;
                    }
                    if (asked.Where(a => a.Within is not null).ToArray() is { Length: > 0 } own)
                    {
                        project = await FreshAsync(project, stopping.Token);
                        PackageOutcome? outcome = await UpdateInFrameworksAsync(project, own, recording, moved => updated += moved, skipped);
                        written.AddRange(outcome?.Written ?? []);
                        if (outcome is { Done: false })
                        {
                            failure = stopping.IsCancellationRequested ? PackagesWords.StoppedIn(named) : PackagesWords.InProject(named, outcome.Failure(PackagesWords.UpdateFailed)!);
                            break;
                        }
                        remaining -= own.Length;
                    }
                    foreach (PackageUpdate fix in asked.Where(a => a.Frameworks is not null))
                    {
                        // What the updates and the fixes before it wrote, read again.
                        project = await FreshAsync(project, stopping.Token);
                        InstalledVersion[] at = await VersionsInAsync(project, fix.Id);
                        if (at.Any(v => v.Framework is null || fix.Frameworks!.Count == 0 || fix.Frameworks.Contains(v.Framework, StringComparer.OrdinalIgnoreCase)))
                        {
                            skipped.Add(PackagesWords.SkippedReferenced(named, Words.Verbatim(fix.Id)));
                            remaining--;
                            continue;
                        }
                        PackageOutcome outcome = await InstallAsync(project, fix.Id, fix.Version, recording, fix.Frameworks);
                        written.AddRange(outcome.Written);
                        if (!outcome.Done)
                        {
                            failure = stopping.IsCancellationRequested ? PackagesWords.StoppedIn(named) : PackagesWords.InProject(named, outcome.Failure(PackagesWords.FixFailed)!);
                            break;
                        }
                        updated++;
                        remaining--;
                    }
                    if (failure is not null)
                    {
                        break;
                    }
                }
                if (failure is null && !stopping.IsCancellationRequested)
                {
                    failure = await StaleRestoredAsync(recording, written);
                }
                if (failure is not null && bulkStale.Count > 0)
                {
                    failure = Clauses.Then(failure, PackagesWords.NotRestoredSince(Plural.Listed(Words.Names(bulkStale.Order(PathNames.Comparer).Select(Path.GetFileNameWithoutExtension).OfType<string>())), bulkStale.Count));
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            failure = PackagesWords.Stopped;
        }
        catch (ProjectHostFailed failed)
        {
            failure = PackagesWords.CouldNotRecheck(failed.Why);
        }
        finally
        {
            bulkRecording = null;
            bulkLastChange = null;
            bulkSnapshots.Clear();
            bulkStale.Clear();
            bulkStopping = null;
            bulkRun = null;
            IsBusy = false;
            changing = null;
        }
        PackageUpdateResult result = new(updated, skipped, remaining, failure);
        foreach (Words line in skipped)
        {
            Line?.Invoke(this, line);
        }
        Line?.Invoke(this, result.Message);
        working?.Tell(failure is null, result.Message);
        Changed?.Invoke(this, new PackageOutcome(failure is null, [.. written.Distinct(PathNames.Comparer)], [result.Message]) { Name = run.Name });
        return result;
    }

    /// <summary>What moves a project's references of a package to the newest version its feeds offer each, as the Updates tab
    /// moves them: together, and each framework's own by itself; none where there is no newer one.</summary>
    public async Task<IReadOnlyList<PackageUpdate>> UpdatesOfAsync(ProjectModel project, string id, CancellationToken cancel) =>
        UpdatesOf(project, id, await VersionsInAsync(project, id), (await (await FeedAsync(null)).VersionsEachAsync(id, prerelease: true, cancel)).Answered());

    /// <summary><see cref="UpdatesOfAsync"/> of a project with these versions of it, by what the feeds answered.</summary>
    public static IReadOnlyList<PackageUpdate> UpdatesOf(ProjectModel project, string id, IReadOnlyList<InstalledVersion> at, FeedVersions answer, bool prereleases = false)
    {
        OfferedVersions offered = answer.Offered(prereleases);
        IReadOnlyList<FrameworkVersion> own = FrameworkVersions.Moving(FrameworkVersions.Of(project, id), offered);
        IReadOnlyList<InstalledVersion>? together = own.Count == 0 ? at
            : FrameworkVersions.Rest(new Dictionary<string, IReadOnlyList<InstalledVersion>> { [project.Path] = at }, own).GetValueOrDefault(project.Path);
        return [.. together is { Count: > 0 } && offered.Update(together) is { } version ? [new PackageUpdate(id, version, [project.Path])] : Array.Empty<PackageUpdate>(),
            .. own.Where(v => v.MovesTo is not null).Select(v => new PackageUpdate(id, v.MovesTo!, [project.Path]) { Within = v.Frameworks })];
    }

    private Words? ChangedBulkFile() => bulkSnapshots.FirstOrDefault(file => !Same(Bytes(file.Key), file.Value)).Key is { } changed
        ? PackagesWords.ChangedDuring(Words.Verbatim(PathNames.Shown(changed, root())), bulkRun?.Name ?? Words.Verbatim(string.Empty)) : null;

    /// <summary>The projects whose versions the run moved since they were last restored, restored together as one change of
    /// the run's, so what does not restore with them is found now, not by the next build: null once restored, or where none
    /// moved, else which are not and why.</summary>
    private async Task<Words?> StaleRestoredAsync(CommandHistory.Recording recording, List<string> written)
    {
        ProjectModel[] stale = [.. Projects.Where(p => p.Exists && bulkStale.Contains(p.Path)).OrderBy(p => p.Path, PathNames.Comparer)];
        if (stale.Length == 0)
        {
            return null;
        }
        Words named = FewNames.Of([.. stale.Select(p => p.Name)]);
        PackageOutcome outcome = await ChangeAsync(PackagesWords.Restoring(named), PackagesWords.Restore(named), stale[0], recording, _ => Task.FromResult(true),
            reached: _ => Task.FromResult<IReadOnlyList<ProjectModel>>(stale), last: true);
        written.AddRange(outcome.Written);
        if (!outcome.Done)
        {
            return PackagesWords.DoNotRestore(named, stale.Length, outcome.Failure(PackagesWords.RestoreFailed)!);
        }
        bulkStale.Clear();
        return outcome.Unrestored;
    }

    /// <summary>What a project has of a package a run moves: its references' versions, else its central version alone, which
    /// a run names it for only where the project is pinned to it or no project references it; that package is then named
    /// among those moved <paramref name="centrally"/>.</summary>
    private static async Task<InstalledVersion[]> StandingAsync(ProjectModel project, string id, HashSet<string> centrally)
    {
        InstalledVersion[] at = await VersionsInAsync(project, id);
        if (at.Length > 0 || !CentralPackages.PlacesOf(project).TryGetValue(id, out CentralPlace? place))
        {
            centrally.Remove(id);
            return at;
        }
        centrally.Add(id);
        RestoredVersions restored = await BackgroundWork.Run(() => Restored(project));
        return [Resolved(place.At, restored.VersionsOf(id))];
    }

    /// <summary>What a project has of a package, which decides the versions it is offered (<see cref="OfferedVersions"/>): its
    /// references' versions, else its central version, else those it gets through others; none where it has none of it.</summary>
    public async Task<IReadOnlyList<InstalledVersion>> HadAsync(ProjectModel project, string id) =>
        await StandingAsync(project, id, []) is { Length: > 0 } at ? at
            : [.. ((await BroughtAsync(project)).GetValueOrDefault(id) ?? []).Select(u => new InstalledVersion(u.Framework, u.Version))];

    /// <summary>Under central package management, the rest of EF Core's set among the updates, moved with a project's moves
    /// of it in one change, so a stop between projects never leaves the set half moved (its central versions are the
    /// folder's, whichever project references each); none otherwise.</summary>
    private static IReadOnlyList<(string Id, string Version)> Alongside(ProjectModel project, IReadOnlyList<(string Id, string Version)> moves, IReadOnlyList<PackageUpdate> updates) =>
        CentralPackages.PropsOf(project) is not null && moves.Any(m => EfProviders.InSet(m.Id))
            ? [.. updates.Where(u => EfProviders.InSet(u.Id) && !moves.Any(m => m.Id.Equals(u.Id, StringComparison.OrdinalIgnoreCase))).Select(u => (u.Id, u.Version))]
            : [];

    private async Task<ProjectModel> FreshAsync(ProjectModel project, CancellationToken cancel)
    {
        ProjectHost host = await ProjectHosts.ForAsync(project.Folder, cancel);
        EvaluatedProject? latest = null;
        IReadOnlyDictionary<string, string> properties = EvaluationProperties?.Invoke(project) ?? ProjectModels.Properties(null, project);
        await BackgroundWork.Run(() => host.EvaluateAsync([project.Path], properties,
            answer => latest = answer, cancel), cancel);
        if (latest is not { Complete: true, Problem: null })
        {
            throw new ProjectHostFailed(latest?.Problem is { } problem ? Words.Verbatim(problem) : PackagesWords.NotEvaluatedWhole);
        }
        return ProjectModel.From(project.Path, latest);
    }

    /// <summary>A project's references of a package, each framework's, a range as its restore resolved it.</summary>
    internal static async Task<InstalledVersion[]> VersionsInAsync(ProjectModel project, string id)
    {
        RestoredVersions restored = await BackgroundWork.Run(() => Restored(project));
        return [.. References(project).Where(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            .Select(r => r.Version.IsRanged && restored.Of(r.Version.Framework, id) is { } resolved && r.Version.Range!.Contains(resolved)
                ? r.Version with { Resolved = resolved } : r.Version)];
    }
}
