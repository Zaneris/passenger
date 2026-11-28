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
                failure = Words.Verbatim(unsaved);
            }
            else
            {
                using CommandHistory.Recording recording = Commands.RecordWrites(run.Name.Shown);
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
                    Words named = Words.Verbatim(project.Name);
                    working?.Say(PackagesWords.UpdatingIn(named));
                    if (SaveFirst is { } saveProject && await saveProject(working, stopping.Token) is { } unsavedProject)
                    {
                        failure = PackagesWords.InProject(named, Words.Verbatim(unsavedProject));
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
                    foreach (PackageUpdate target in asked.Where(a => a.Frameworks is null))
                    {
                        InstalledVersion[] at = await VersionsInAsync(project, target.Id);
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
                        InstalledVersion[] at = await VersionsInAsync(project, id);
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
                        PackageOutcome outcome = await InstallSetAsync(project, eligible, recording, Alongside(project, eligible, updates));
                        written.AddRange(outcome.Written);
                        if (!outcome.Done)
                        {
                            failure = stopping.IsCancellationRequested ? PackagesWords.StoppedIn(named) : PackagesWords.InProject(named, outcome.Failure(PackagesWords.UpdateFailed)!);
                            break;
                        }
                        updated += eligible.Count;
                        remaining -= eligible.Count;
                    }
                    bool fixedAny = false;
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
                        fixedAny = true;
                        updated++;
                        remaining--;
                    }
                    if (failure is not null)
                    {
                        break;
                    }
                    if (eligible.Count == 0 && !fixedAny && await RestoredAsync(project, recording, written) is { } broke)
                    {
                        failure = broke;
                        break;
                    }
                }
                foreach (string path in bulkStale.Order(PathNames.Comparer).ToList())
                {
                    if (failure is not null || stopping.IsCancellationRequested)
                    {
                        break;
                    }
                    if (Projects.FirstOrDefault(p => PathNames.Same(p.Path, path) && p.Exists) is { } reached)
                    {
                        failure = await RestoredAsync(reached, recording, written);
                    }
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

    private Words? ChangedBulkFile() => bulkSnapshots.FirstOrDefault(file => !Same(Bytes(file.Key), file.Value)).Key is { } changed
        ? PackagesWords.ChangedDuring(Words.Verbatim(PathNames.Shown(changed, root())), bulkRun?.Name ?? Words.Verbatim(string.Empty)) : null;

    /// <summary>A project whose versions an earlier change of the run moved, restored as one change of the run's, so what
    /// does not restore with them is found now, not by the next build: null once restored, or where none moved, else why
    /// not.</summary>
    private async Task<Words?> RestoredAsync(ProjectModel project, CommandHistory.Recording recording, List<string> written)
    {
        if (!bulkStale.Contains(project.Path))
        {
            return null;
        }
        Words named = Words.Verbatim(project.Name);
        PackageOutcome outcome = await ChangeAsync(PackagesWords.Restoring(named), PackagesWords.Restore(named), project, recording, () => manager.RestoreAsync(project.Path));
        written.AddRange(outcome.Written);
        if (outcome.Done)
        {
            return null;
        }
        bulkStale.Remove(project.Path);
        return PackagesWords.DoesNotRestore(named, outcome.Failure(PackagesWords.RestoreFailed)!);
    }

    /// <summary>Marks the projects a change of the run moved versions of, but the one it restored, to be restored as the run
    /// reaches them or at its end: those under central package management referencing a package <paramref name="moved"/>,
    /// or, where who shares what it moved is not known (null), every project importing a file it <paramref name="written"/>.</summary>
    private void Reached(ProjectModel changed, IReadOnlyCollection<string>? moved, IReadOnlyList<string> written)
    {
        foreach (ProjectModel other in Projects.Where(p => p.Exists && !PathNames.Same(p.Path, changed.Path)))
        {
            if (moved is null
                ? other.Evaluated?.Inputs.Any(i => written.Any(w => PathNames.Same(PathNames.Canonical(i.Path), w))) == true
                : CentralPackages.PropsOf(other) is not null && References(other).Any(r => moved.Contains(r.Id, StringComparer.OrdinalIgnoreCase)))
            {
                bulkStale.Add(other.Path);
            }
        }
    }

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
