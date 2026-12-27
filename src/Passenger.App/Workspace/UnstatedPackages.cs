using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A package of a project to be published with native AOT (<paramref name="ForAot"/>), or trimmed, that doesn't say
/// it works so, and what brings it in, none where the project names it.</summary>
public sealed record UnstatedPackage(string Project, string Id, string Version, IReadOnlyList<string> BroughtBy, bool ForAot)
{
    /// <summary>What a person or an agent is told of it by itself.</summary>
    public Words Said => PackagesWords.AotUnstated(package: Words.Verbatim(Id), way: Way);

    private string Way => ForAot ? "aot" : "trimmed";

    /// <summary>What is told at each reference of a project: of its own package, and of all it brings in, together.</summary>
    public static IEnumerable<(string Reference, Words Said)> ByReference(IEnumerable<UnstatedPackage> unstated) =>
        unstated.SelectMany(p => p.BroughtBy.DefaultIfEmpty(p.Id).Select(by => (By: by, Package: p))).GroupBy(p => p.By, StringComparer.OrdinalIgnoreCase).Select(each =>
        {
            UnstatedPackage? own = each.Select(p => p.Package).FirstOrDefault(p => p.BroughtBy.Count == 0);
            UnstatedPackage[] brought = [.. each.Select(p => p.Package).Where(p => p.BroughtBy.Count > 0)];
            Words? of = brought.Length == 0 ? null
                : PackagesWords.AotUnstatedBroughtIn(by: Words.Verbatim(each.Key), packages: Plural.Listed(Words.Names([.. brought.Select(p => p.Id)])), count: brought.Length, way: brought[0].Way);
            return (each.Key, own is null ? of! : of is null ? own.Said : Clauses.Below(own.Said, of));
        });
}

/// <summary>The packages of the folder's projects for native AOT, or trimmed, that don't say they work so, by what their
/// restores wrote and the packages' own assemblies say. A project for neither costs a look at its properties.</summary>
public sealed class UnstatedPackages(Func<IReadOnlyList<ProjectModel>> projects, FolderPackages packages) : LookedAgain<UnstatedPackage>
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
        (ProjectModel Project, bool Aot)[] asked = [.. projects().Select(p => (p, ForAot(p))).Where(p => p.Item2 is not null).Select(p => (p.p, p.Item2!.Value))];
        return asked.Length == 0 ? [] : await BackgroundWork.Run(() => asked.SelectMany(a => AotStatements.Unstated(packages.RestoredSince(a.Project), PackageFolders.All, a.Aot)
            .Select(p => new UnstatedPackage(a.Project.Path, p.Id, p.Version, p.BroughtBy, a.Aot))).ToArray());
    }

    protected override bool Same(IReadOnlyList<UnstatedPackage> one, IReadOnlyList<UnstatedPackage> other) => one.Select(Key).SequenceEqual(other.Select(Key));

    private static (string, string, string, string, bool) Key(UnstatedPackage of) => (of.Project, of.Id, of.Version, string.Join('\n', of.BroughtBy), of.ForAot);
}
