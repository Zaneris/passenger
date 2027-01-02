using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>The central versions no project of the open folder references or is pinned to: those that can go, and those that
/// stay, as a file below names the package all the same (<see cref="PackageNamings"/>).</summary>
public sealed record UnreferencedVersions(IReadOnlyList<(string Id, CentralPlace At)> Goes, IReadOnlyList<(string Id, CentralPlace At, PackageNaming By)> Stays)
{
    /// <summary>Why none can go whatever names it, where a project's restore is missing that would say what it is pinned to.</summary>
    public Words? Refused { get; init; }

    /// <summary>The files those that can go stand in.</summary>
    public IReadOnlyList<string> From => [.. Goes.Select(g => g.At.File).Distinct(PathNames.Comparer)];

    /// <summary>Why none goes; null where one does.</summary>
    public Words? WhyNone => Refused ?? (Goes.Count > 0 ? null : Refusals.NoUnreferencedPackages);
}

/// <summary>Central versions taken out: those nothing uses, and a package's with its last reference.</summary>
public sealed partial class FolderPackages
{
    /// <summary>Takes a package out of a project; dotnet remove package restores nothing, so where the project has a lock file
    /// it is restored with those the change reaches. The last reference of a package under central package management takes
    /// its central version along, in the same change (<see cref="WithLastReferenceAsync"/>).</summary>
    public Task<PackageOutcome> RemoveAsync(ProjectModel project, string id, CommandHistory.Recording? within = null) => TakesList(project)
        ? UnlistAsync(PackagesWords.Removing(Words.Verbatim(id), Words.Verbatim(project.Shown)), PackagesWords.Remove(Words.Verbatim(id), Words.Verbatim(project.Shown)), project, within, id)
        : ChangeAsync(PackagesWords.Removing(Words.Verbatim(id), Words.Verbatim(project.Shown)), PackagesWords.Remove(Words.Verbatim(id), Words.Verbatim(project.Shown)), project, within,
            _ => manager.RemoveAsync(project.Path, id), own: () => WithLastReferenceAsync(project, id), reached: writes => ReachedAsync(project, writes, itself: true));

    /// <summary>Takes packages' central versions out of the files that give them, where nothing uses them, as one change: those
    /// something names after all are left, and with none to take out it is refused, saying what names the first.
    /// <paramref name="from"/> names the files.</summary>
    public async Task<PackageOutcome> RemoveUnreferencedAsync(IReadOnlyCollection<string> ids, Words from)
    {
        Words named = FewNames.Of([.. ids]);
        Words name = PackagesWords.Remove(named, from);
        if (Unread() is { } refused)
        {
            return new PackageOutcome(false, [], []) { Name = name, Refused = refused };
        }
        return await ChangeAsync(PackagesWords.Removing(named, from), name, null, [], null, _ => Task.FromResult(true), own: async () =>
        {
            UnreferencedVersions found = await UnreferencedAsync(ids);
            return found.Goes.Count > 0 ? await BackgroundWork.Run(() => CentralWrites.Without(found.Goes.Select(g => (g.Id, FilesGiving(g.Id, g.At.File)))))
                : CentralWrites.Refusing(found.Refused is null && found.Stays is [(string id, CentralPlace at, PackageNaming by), ..] ? StaysSaid(id, at.File, by) : found.WhyNone!);
        });
    }

    /// <summary>What of the central versions no open project uses can go, among <paramref name="ids"/> or all, with the files
    /// below looked through for what names them, off the window's thread.</summary>
    public async Task<UnreferencedVersions> UnreferencedAsync(IReadOnlyCollection<string>? ids = null)
    {
        CentralStandings standings = await CentralAsync(await InstalledAsync(), await TransitiveAsync());
        (string Id, CentralPlace At)[] alone = [.. standings.Unreferenced.Where(u => ids is null || ids.Contains(u.Key, StringComparer.OrdinalIgnoreCase))
            .SelectMany(u => u.Value.Select(at => (u.Key, at))).OrderBy(u => u.Key, StringComparer.OrdinalIgnoreCase)];
        if (alone.Length == 0)
        {
            return new UnreferencedVersions([], []);
        }
        ProjectModel[] each = [.. Projects.Where(p => p.Exists)];
        if (await BackgroundWork.Run(() => each.FirstOrDefault(Unrestored)) is { } unrestored)
        {
            return new UnreferencedVersions([], []) { Refused = PackagesWords.NotRestored(Words.Verbatim(unrestored.Name)) };
        }
        IReadOnlyDictionary<string, PackageNaming> named = await BackgroundWork.Run(() => PackageNamings.Of(alone.SelectMany(a => PropsOver(each, a.At.File)), alone.Select(a => a.Id), each.Select(p => p.Path)));
        return new UnreferencedVersions([.. alone.Where(a => !named.ContainsKey(a.Id))], [.. alone.Where(a => named.ContainsKey(a.Id)).Select(a => (a.Id, a.At, named[a.Id]))]);
    }

    /// <summary>What taking a package out of a project writes of its central version: nothing where another project uses it, the
    /// project gets it through others at that version, or not every project is read; else the version taken out, or left
    /// where a file below names the package or the file that gives it can't be written, saying so.</summary>
    private async Task<CentralWrites> WithLastReferenceAsync(ProjectModel project, string id)
    {
        ProjectModel[] each = [.. Projects.Where(p => p.Exists)];
        string[] files = [.. GivenIn(project, id).Distinct(PathNames.Comparer)];
        if (files.Length == 0 || each.Any(p => p.Evaluated is not { Complete: true }))
        {
            return CentralWrites.None;
        }
        return await BackgroundWork.Run(() =>
        {
            if (each.Any(p => Uses(p, alone: !PathNames.Same(p.Path, project.Path))))
            {
                return CentralWrites.None;
            }
            if (each.FirstOrDefault(Unrestored) is { } unrestored)
            {
                return Staying(PackagesWords.NotRestored(Words.Verbatim(unrestored.Name)));
            }
            string[] all = [.. files.SelectMany(file => FilesGiving(id, file)).Distinct(PathNames.Comparer)];
            if (PackageNamings.Of(all.SelectMany(file => PropsOver(each, file)), [id], each.Select(p => p.Path), but: project.Path).GetValueOrDefault(id) is { } by)
            {
                return CentralWrites.None with { Along = StaysSaid(id, files[0], by) };
            }
            CentralWrites without = CentralWrites.Without([(id, all)]);
            return without.Refused is { } why ? Staying(why)
                : without with { Along = PackagesWords.VersionWent(PackageOutcome.Named(all)) };
        });

        CentralWrites Staying(Words why) => CentralWrites.None with { Along = PackagesWords.VersionStays(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(files[0])), why) };

        // The project itself still uses the version where the SDK or another package brings the package in at it.
        bool Uses(ProjectModel other, bool alone) => GivenIn(other, id).Any(file => files.Contains(file, PathNames.Comparer))
            && ((alone && References(other).Any(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)))
                || other.Evaluated!.Dependencies.Any(d => d.Packages.Any(p => p.Implicit && p.Name.Equals(id, StringComparison.OrdinalIgnoreCase)))
                || (CentralPackages.Pins(other) && RestoredSince(other).BroughtIn(id)));
    }

    /// <summary>Whether a project pins what it gets through others and has no restore to say what that is.</summary>
    private bool Unrestored(ProjectModel project) => CentralPackages.Pins(project) && !RestoredSince(project).IsRead;

    /// <summary>The files that give a project's evaluation a central version of a package, in any framework or condition.</summary>
    private static IEnumerable<string> GivenIn(ProjectModel project, string id) => CentrallyGiven.Of(project).Where(v => v.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(v => v.File);

    /// <summary>Each package a project's evaluation has a central version of, with each file giving one, read once for each model.</summary>
    private static readonly ProjectFact<IReadOnlyList<(string Id, string File)>> CentrallyGiven = new(project =>
    {
        if (CentralPackages.PropsOf(project) is not { } props)
        {
            return [];
        }
        Dictionary<string, string> canonical = [];
        return [.. (project.Evaluated?.Dependencies ?? []).SelectMany(d => d.Central).Select(v => (v.Name, File(v.File))).Distinct()];

        string File(string? file) => file is null ? props : canonical.TryGetValue(file, out string? held) ? held : canonical[file] = PathNames.Canonical(file);
    });

    /// <summary>Every file that gives a package a version for the projects a file does.</summary>
    private IReadOnlyList<string> FilesGiving(string id, string file) =>
        [.. Projects.Select(p => GivenIn(p, id).ToArray()).Where(given => given.Contains(file, PathNames.Comparer)).SelectMany(given => given).Append(file).Distinct(PathNames.Comparer)];

    /// <summary>The Directory.Packages.props files whose projects a file gives versions, itself among them, below which others may
    /// use these.</summary>
    private static IEnumerable<string> PropsOver(IEnumerable<ProjectModel> projects, string file) =>
        projects.Where(p => CentrallyGiven.Of(p).Any(v => PathNames.Same(v.File, file)))
            .Select(p => CentralPackages.PropsOf(p)).OfType<string>().Append(file);

    /// <summary>Why a central version stays: a file names the package, or can't be read.</summary>
    internal Words StaysSaid(string id, string file, PackageNaming by)
    {
        Words holder = Words.Verbatim(PathNames.Shown(by.File, Root));
        return PackagesWords.VersionStays(Words.Verbatim(id), Words.Verbatim(Path.GetFileName(file)), by.Unread ? PackagesWords.CannotTell(holder) : PackagesWords.NamesPackage(holder));
    }
}
