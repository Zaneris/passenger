using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>The central versions that move a package though a project references none of it: by package, each project
/// pinned to one (<see cref="CentralPackages.Pins"/>), which gets the package only through others; and each version no
/// project references nor is pinned to, which moves alone.</summary>
public sealed record CentralStandings(IReadOnlyDictionary<string, Dictionary<string, CentralPlace>> Pinned, IReadOnlyDictionary<string, List<CentralPlace>> Unreferenced)
{
    public static CentralStandings None { get; } = new(new Dictionary<string, Dictionary<string, CentralPlace>>(), new Dictionary<string, List<CentralPlace>>());
}

/// <summary>Packages moved by their central versions alone, and the projects a change reaches beyond the one it is made in:
/// those whose restore comes out otherwise since, their lock files and pinned versions, restored with it.</summary>
public sealed partial class FolderPackages
{
    /// <summary>The central versions that move packages without a reference (<see cref="CentralStandings"/>), read off the
    /// window's thread from what the projects reference and get through others; which none references is said only once
    /// every project is evaluated.</summary>
    public async Task<CentralStandings> CentralAsync(Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive)
    {
        ProjectModel[] each = [.. Projects.Where(p => p.Exists)];
        return each.Any(p => CentralPackages.PropsOf(p) is not null) ? await BackgroundWork.Run(() => Standings(each, installed, transitive)) : CentralStandings.None;
    }

    private static CentralStandings Standings(IReadOnlyList<ProjectModel> projects, Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive)
    {
        Dictionary<string, Dictionary<string, CentralPlace>> pinned = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, List<CentralPlace>> alone = new(StringComparer.OrdinalIgnoreCase);
        HashSet<(string Id, string File)> used = [];
        foreach (ProjectModel project in projects)
        {
            bool pins = CentralPackages.Pins(project);
            HashSet<string> added = new(project.Evaluated?.Dependencies.SelectMany(d => d.Packages).Where(p => p.Implicit).Select(p => p.Name) ?? [], StringComparer.OrdinalIgnoreCase);
            foreach ((string id, CentralPlace place) in CentralPackages.PlacesOf(project))
            {
                if (installed.GetValueOrDefault(id)?.ContainsKey(project.Path) == true || added.Contains(id))
                {
                    used.Add((id.ToUpperInvariant(), place.File));
                }
                else if (pins && transitive.GetValueOrDefault(id)?.GetValueOrDefault(project.Path) is { } uses)
                {
                    used.Add((id.ToUpperInvariant(), place.File));
                    (pinned.TryGetValue(id, out Dictionary<string, CentralPlace>? byProject) ? byProject
                        : pinned[id] = new Dictionary<string, CentralPlace>(PathNames.Comparer))[project.Path] = place with { At = Resolved(place.At, uses.Select(u => u.Version)) };
                }
                else if (!alone.TryGetValue(id, out List<CentralPlace>? places))
                {
                    alone[id] = [place];
                }
                else if (!places.Any(p => PathNames.Same(p.File, place.File)))
                {
                    places.Add(place);
                }
            }
        }
        bool known = projects.All(p => p.Evaluated is { Complete: true });
        return new CentralStandings(pinned, alone.Select(a => (a.Key, Places: a.Value.Where(p => known && !used.Contains((a.Key.ToUpperInvariant(), p.File))).ToList()))
            .Where(a => a.Places.Count > 0).ToDictionary(a => a.Key, a => a.Places, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>A central version given as a range or floating with the version a restore resolved for it, where one of
    /// <paramref name="restored"/> is in it.</summary>
    private static InstalledVersion Resolved(InstalledVersion at, IEnumerable<string> restored) =>
        at.IsRanged && restored.FirstOrDefault(at.Range!.Contains) is { } resolved ? at with { Resolved = resolved } : at;

    /// <summary>Whether a package a project references in none of its frameworks has a central version the project pins what it
    /// gets through others to, so that version alone moves it wherever the project gets it (<see cref="IsPinnedAsync"/>).</summary>
    public static bool MayPin(ProjectModel project, string id) => CentralPackages.Pins(project) && CentralPackages.PlacesOf(project).ContainsKey(id)
        && !References(project).Any(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a project gets a package only through others at its central version, as its restore resolved it: a
    /// change of it there moves that version, in the file it stands in, and writes no reference.</summary>
    public async Task<bool> IsPinnedAsync(ProjectModel project, string id) => MayPin(project, id) && await BackgroundWork.Run(() => RestoredSince(project).Holds(id));

    /// <summary>Moves packages' central versions alone, once for every project that takes each, no reference written, with
    /// those <paramref name="alongside"/>: the change made as <paramref name="project"/> evaluates them, which is restored
    /// with it where it is pinned to one.</summary>
    public async Task<PackageOutcome> MoveCentralAsync(ProjectModel project, IReadOnlyList<(string Id, string Version)> packages, CommandHistory.Recording? within = null,
        IReadOnlyList<(string Id, string Version)>? alongside = null)
    {
        Words place = CentralPackages.PlacesOf(project).GetValueOrDefault(packages[0].Id)?.Named ?? Words.Verbatim(project.Shown);
        Words moves = Moves(packages);
        bool pinned = (await Task.WhenAll(packages.Select(p => IsPinnedAsync(project, p.Id)))).Any(gets => gets);
        PackageOutcome outcome = await WrittenChangeAsync(PackagesWords.Moving(moves, place), PackagesWords.Move(moves, place), project, within, () => [],
            CentralPackages.PropsOf(project) ?? string.Empty, alongside ?? [],
            writes => pinned ? manager.RestoreAsync(project.Path, writes.Floats, LockOf(project)) : Task.FromResult(true), packages,
            writes => ReachedAsync(project, writes, itself: !pinned, dependents: false));
        return outcome with { Central = place };
    }

    /// <summary>How a project's restore keeps its lock file, as its evaluation and the disk have it.</summary>
    private static LockUse LockOf(ProjectModel project) =>
        string.Equals(project.Property(CarriedProperties.RestoreLockedMode), "true", StringComparison.OrdinalIgnoreCase) ? LockUse.Locked
            : File.Exists(project.LockFile) ? LockUse.Written : LockUse.None;

    /// <summary>The projects a change made in one reaches, <paramref name="itself"/> among them where asked: those with a lock
    /// file, or pinning what they get through others, that reference or get a package whose central version it moved; and
    /// where the project's own references change (<paramref name="dependents"/>), those with a lock file that reference it,
    /// directly or through others, whose lock files name what it asks for. Read off the window's thread.</summary>
    private Task<IReadOnlyList<ProjectModel>> ReachedAsync(ProjectModel changed, CentralWrites writes, bool itself = false, bool dependents = true)
    {
        IReadOnlyList<ProjectModel> all = Projects;
        // A run restores every project it moved a version of, so what no longer restores is found by it.
        bool every = bulkRecording is not null;
        return BackgroundWork.Run<IReadOnlyList<ProjectModel>>(() =>
        {
            HashSet<string> referring = dependents ? ProjectModel.Dependents(all, changed.Path) : [];
            string[] written = [.. writes.Texts.Keys.Where(w => !PathNames.Same(w, changed.Path)).Select(PathNames.Canonical)];
            return [.. all.Where(p => p.Exists && (itself || !PathNames.Same(p.Path, changed.Path)) && Reaches(p))];

            bool Reaches(ProjectModel project)
            {
                bool locks = File.Exists(project.LockFile);
                if (locks && (referring.Contains(project.Path) || (dependents && PathNames.Same(project.Path, changed.Path))))
                {
                    return true;
                }
                bool pins = CentralPackages.Pins(project);
                if (!(locks || pins || every) || project.Evaluated?.Inputs.Any(i => written.Contains(PathNames.Canonical(i.Path), PathNames.Comparer)) != true)
                {
                    return false;
                }
                return writes.Moved is not { } moved || References(project).Any(r => moved.Contains(r.Id, StringComparer.OrdinalIgnoreCase))
                    || ((locks || pins) && (moved.Any(RestoredSince(project).Holds) || (locks && moved.Any(LockedPackages.In(project.LockFile).Contains))));
            }
        });
    }

    /// <summary>Restores the projects a change reached, together, each alone, its lock file written again: null once every
    /// one is restored, else which are not and why, what the others came to kept.</summary>
    private async Task<Words?> RestoreReachedAsync(IReadOnlyList<ProjectModel> reached, bool again)
    {
        List<string> said = [];
        EventHandler<Words> heard = (_, line) =>
        {
            if (line.IsVerbatim)
            {
                said.Add(line.Key);
            }
        };
        Line?.Invoke(this, PackagesWords.RestoringReached(FewNames.Of([.. reached.Select(p => p.Name)])));
        manager.Line += heard;
        bool done;
        try
        {
            done = await manager.RestoreTogetherAsync([.. reached.Select(p => p.Path)], again, reached.Max(LockOf));
        }
        finally
        {
            manager.Line -= heard;
        }
        if (done || manager.Stopped)
        {
            return null;
        }
        Problem[] errors = [.. ProblemReader.All(said).Where(p => p.Severity == ProblemSeverity.Error)];
        string[] left = [.. reached.Where(p => errors.Any(e => e.Path is { } at && PathNames.Same(at, p.Path))).Select(p => p.Name)];
        Words why = errors is [{ } first, ..] ? Words.Verbatim(first.Code is { } code ? $"{code}: {first.Message}" : first.Message) : PackagesWords.RestoreFailed;
        string[] named = left.Length > 0 ? left : [.. reached.Select(p => p.Name)];
        return PackagesWords.DoNotRestore(FewNames.Of(named), named.Length, why);
    }
}
