using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A package of a project to be published with native AOT (<paramref name="ForAot"/>), or trimmed, that doesn't say
/// it works so, and what brings it in, none where the project names it; or, once the native AOT compiler has been through the
/// project's program, whatever the package says, how much it found in it (<paramref name="Found"/>).</summary>
public sealed record UnstatedPackage(string Project, string Id, string Version, IReadOnlyList<string> BroughtBy, bool ForAot, AotFound? Found = null)
{
    /// <summary>What a person or an agent is told of it by itself.</summary>
    public Words Said => Found is not { } found ? PackagesWords.AotUnstated(package: Words.Verbatim(Id), way: Way)
        : PackagesWords.AotFound(package: Words.Verbatim(Id), count: found.Count) is var said && found.Unplaced == 0 ? said
        : Clauses.Below(said, found.LedBack ? PackagesWords.AotFoundUnplaced(count: found.Unplaced) : PackagesWords.AotFoundNotLedBack(count: found.Count, size: Sizes.Words(AotCompiler.Bound)));

    private string Way => ForAot ? "aot" : "trimmed";

    /// <summary>What is told at each reference of a project: of its own package, and of all it brings in, together; whether any of
    /// it stands at no line of code, so nowhere but there.</summary>
    public static IEnumerable<(string Reference, Words Said, bool Alone)> ByReference(IEnumerable<UnstatedPackage> unstated) =>
        unstated.SelectMany(p => p.BroughtBy.DefaultIfEmpty(p.Id).Select(by => (By: by, Package: p))).GroupBy(p => p.By, StringComparer.OrdinalIgnoreCase).Select(each =>
        {
            UnstatedPackage? own = each.Select(p => p.Package).FirstOrDefault(p => p.BroughtBy.Count == 0);
            UnstatedPackage[] brought = [.. each.Select(p => p.Package).Where(p => p.BroughtBy.Count > 0 && p.Found is null)];
            Words? of = brought.Length == 0 ? null
                : PackagesWords.AotUnstatedBroughtIn(by: Words.Verbatim(each.Key), packages: Plural.Listed(Words.Names([.. brought.Select(p => p.Id)])), count: brought.Length, way: brought[0].Way);
            Words[] all = [.. new[] { own?.Said, of }.OfType<Words>(), .. each.Where(p => p.Package is { BroughtBy.Count: > 0, Found: not null }).Select(p => p.Package.Said)];
            return (each.Key, all.Aggregate(Clauses.Below), each.Any(p => p.Package.Found is { Unplaced: > 0 }));
        });
}

/// <summary>How many of a package's warnings the native AOT compiler has in a program, and how many of them no one call brings in,
/// or all where memory was too short to tell (<paramref name="LedBack"/> false).</summary>
public sealed record AotFound(int Count, int Unplaced, bool LedBack = true);

/// <summary>The packages of the folder's projects for native AOT, or trimmed, that don't say they work so, by what their
/// restores wrote and the packages' own assemblies say, and where the native AOT compiler has been through a project's
/// program (<paramref name="looked"/>), those it found something in instead. A project for neither costs a look at its
/// properties.</summary>
public sealed class UnstatedPackages(Func<IReadOnlyList<ProjectModel>> projects, FolderPackages packages, Func<string, AotProgram?> looked) : LookedAgain<UnstatedPackage>
{
    /// <summary>A project's own, for its file's marks.</summary>
    public IEnumerable<UnstatedPackage> Of(string project) => Now.Where(p => PathNames.Same(p.Project, project));

    /// <summary>A package's, whichever projects have it, for the NuGet window.</summary>
    public UnstatedPackage? Named(string id) => Now.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a project is to run as native AOT (true) or trimmed (false), its author's own doing; null for neither.</summary>
    private static bool? ForAot(ProjectModel project) => !project.Exists ? null
        : Says(project, MSBuildNames.PublishAot) || Says(project, MSBuildNames.IsAotCompatible) ? true
        : Says(project, MSBuildNames.PublishTrimmed) && !Says(project, MSBuildNames.SuppressTrimAnalysisWarnings) ? false : null;

    private static bool Says(ProjectModel project, string property) => string.Equals(project.Property(property), "true", StringComparison.OrdinalIgnoreCase);

    protected override async Task<IReadOnlyList<UnstatedPackage>> FindAsync()
    {
        IReadOnlyList<ProjectModel> now = projects();
        Dictionary<string, AotProgram> programs = now.Select(p => looked(p.Path)).OfType<AotProgram>().ToDictionary(p => p.Project, PathNames.Comparer);
        // Which are for AOT is asked there too: a look comes with every evaluation that lands, whatever the solution holds.
        return now.Count == 0 ? [] : await BackgroundWork.Run(() => now.SelectMany(project => ForAot(project) is not { } aot ? []
            : programs.GetValueOrDefault(project.Path) is { } program ? Found(program, packages.RestoredSince(project))
            : AotStatements.Unstated(packages.RestoredSince(project), PackageFolders.All, aot).Select(p => new UnstatedPackage(project.Path, p.Id, p.Version, p.BroughtBy, aot))).ToArray());
    }

    /// <summary>What the compiler found, by package; what it found in no package the restore names, by its assembly.</summary>
    private static IEnumerable<UnstatedPackage> Found(AotProgram program, RestoredVersions restored)
    {
        ILookup<string, PackageAssemblies> known = restored.Assemblies().ToLookup(p => p.Id, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> unplaced = program.Unplaced.ToDictionary(u => u.From, u => u.Findings.Count, StringComparer.OrdinalIgnoreCase);
        return program.Calls.Select(c => (c.From, c.Findings)).Concat(program.Unplaced.Select(u => (u.From, u.Findings))).GroupBy(f => f.From, StringComparer.OrdinalIgnoreCase).Select(from =>
            new UnstatedPackage(program.Project, from.Key, known[from.Key].FirstOrDefault()?.Version ?? string.Empty, known[from.Key].FirstOrDefault()?.BroughtBy ?? [], ForAot: true,
                new AotFound(from.SelectMany(f => f.Findings).Distinct().Count(), unplaced.GetValueOrDefault(from.Key), program.LedBack)));
    }

    protected override bool Same(IReadOnlyList<UnstatedPackage> one, IReadOnlyList<UnstatedPackage> other) => one.Select(Key).SequenceEqual(other.Select(Key));

    private static (string, string, string, string, bool, AotFound?) Key(UnstatedPackage of) => (of.Project, of.Id, of.Version, string.Join('\n', of.BroughtBy), of.ForAot, of.Found);
}
