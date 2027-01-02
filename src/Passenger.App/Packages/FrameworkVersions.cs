using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>One of a package's central versions where its file gives it more than one, or gives it to some frameworks alone:
/// where the version is written, which frameworks take it there, and in which projects (each with its framework as its
/// evaluation names it, null for a project of one).</summary>
public sealed record FrameworkVersion(string File, int Line, InstalledVersion At, CentralScope Scope, IReadOnlyList<string> Frameworks,
    IReadOnlyList<(string Project, string? Framework)> Uses)
{
    /// <summary>The frameworks, as a list's line and a sentence name them.</summary>
    public string Named => string.Join(", ", Frameworks);

    /// <summary>The newest version offered in the line this one keeps to (<see cref="FrameworkVersions.Newest"/>); null where it
    /// has that, or something other than the framework decides it.</summary>
    public string? MovesTo { get; init; }
}

/// <summary>The central versions that are a framework's own: each judged by itself, kept to the line the person chose for its
/// framework, and moved where it is written, the others left as they are. Which framework takes which is what the
/// evaluation of each says (<see cref="CentralVersion.Scope"/>), never a condition's text.</summary>
public static class FrameworkVersions
{
    private static readonly ProjectFact<IReadOnlyList<(string Id, FrameworkVersion Version)>> Facts = new(Read);

    /// <summary>The versions of a package projects reference it at that are a framework's own, in the order their files write
    /// them; none where one version is every framework's.</summary>
    public static IReadOnlyList<FrameworkVersion> Of(IEnumerable<ProjectModel> projects, string id) =>
        [.. projects.SelectMany(Facts.Of).Where(f => f.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(f => f.Version)
            .GroupBy(v => (File: PathNames.Canonical(v.File), v.Line, v.At.Given)).OrderBy(g => g.Key.File, PathNames.Comparer).ThenBy(g => g.Key.Line)
            .Select(g => g.First() with
            {
                Scope = g.Any(v => v.Scope == CentralScope.Apart) ? CentralScope.Apart : CentralScope.Framework,
                Frameworks = [.. g.SelectMany(v => v.Frameworks).Distinct(StringComparer.OrdinalIgnoreCase)],
                Uses = [.. g.SelectMany(v => v.Uses)],
            })];

    /// <summary><see cref="Of(IEnumerable{ProjectModel}, string)"/> in one project.</summary>
    public static IReadOnlyList<FrameworkVersion> Of(ProjectModel project, string id) => Of([project], id);

    /// <summary>The central versions a project's frameworks would each take of a package it need not reference, where they are
    /// their own: "net10.0 10.0.4, net11.0 11.0.0"; null where one is every framework's, or none is given.</summary>
    public static string? Given(ProjectModel project, string id) => CentralPackages.PropsOf(project) is not null && project.Evaluated is { } evaluated
        && evaluated.Dependencies.SelectMany(d => d.Central.Where(c => c.Scope != CentralScope.Every && c.Name.Equals(id, StringComparison.OrdinalIgnoreCase))
            .Select(c => $"{d.Framework ?? string.Join(", ", project.TargetFrameworks)} {c.Version}")).ToArray() is { Length: > 0 } given ? string.Join(", ", given) : null;

    /// <summary>The oldest central version some frameworks of a project would each take as their own of a package it references in
    /// none of them; null where they have none.</summary>
    public static string? OldestIn(ProjectModel project, string id, IReadOnlyList<string> frameworks) => project.Evaluated?.Dependencies
        .Where(d => frameworks.Count == 0 || d.Framework is null || frameworks.Contains(d.Framework, StringComparer.OrdinalIgnoreCase))
        .SelectMany(d => d.Central.Where(c => c.Scope != CentralScope.Every && c.Name.Equals(id, StringComparison.OrdinalIgnoreCase))).Select(c => c.Version).Min(VersionOrder.Instance);

    /// <summary>What projects have of a package that is no framework's own version, which moves in all its frameworks together.</summary>
    public static Dictionary<string, IReadOnlyList<InstalledVersion>> Rest(IReadOnlyDictionary<string, IReadOnlyList<InstalledVersion>> installed, IReadOnlyList<FrameworkVersion> own)
    {
        HashSet<(string, string?)> uses = [.. own.SelectMany(v => v.Uses)];
        return installed.Select(p => (p.Key, Left: (IReadOnlyList<InstalledVersion>)[.. p.Value.Where(v => !uses.Contains((p.Key, v.Framework)))]))
            .Where(p => p.Left.Count > 0).ToDictionary(p => p.Key, p => p.Left, PathNames.Comparer);
    }

    /// <summary>Each version with the one it moves to unasked (<see cref="FrameworkVersion.MovesTo"/>).</summary>
    public static IReadOnlyList<FrameworkVersion> Moving(IReadOnlyList<FrameworkVersion> own, OfferedVersions offered) =>
        [.. own.Select(v => v with { MovesTo = v.Scope == CentralScope.Framework ? Newest(v, own, offered) : null })];

    /// <summary>The newest version offered in the line a framework is kept to: its major version's, or its minor's where another
    /// framework is kept to another minor of the same major; null where none there is newer.</summary>
    private static string? Newest(FrameworkVersion version, IReadOnlyList<FrameworkVersion> own, OfferedVersions offered) => version.At.Version is not { } held ? null
        : offered.For([version.At]).FirstOrDefault(v => version.At.Takes(v) && VersionOrder.InLine(v, held, own.Select(o => o.At.Version).OfType<string>())) is { } newest
            && VersionOrder.Instance.Compare(newest, held) > 0 ? newest : null;

    private static IReadOnlyList<(string Id, FrameworkVersion Version)> Read(ProjectModel project)
    {
        if (CentralPackages.PropsOf(project) is not { } props || project.Evaluated is not { } evaluated)
        {
            return [];
        }
        List<(string Id, FrameworkVersion Version)> read = [];
        foreach (FrameworkDependencies each in evaluated.Dependencies)
        {
            Dictionary<string, CentralVersion> own = each.Central.Where(c => c.Scope != CentralScope.Every).ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
            if (own.Count == 0)
            {
                continue;
            }
            IReadOnlyList<string> frameworks = each.Framework is { } named ? [named] : project.TargetFrameworks;
            foreach (PackageDependency package in each.Packages.Where(p => !p.Implicit))
            {
                // One a VersionOverride of the project's own takes the place of is the project's.
                if (own.TryGetValue(package.Name, out CentralVersion? central) && central.Version == package.Version)
                {
                    read.Add((package.Name, new FrameworkVersion(central.File ?? props, central.Line, new InstalledVersion(null, central.Version), central.Scope, frameworks,
                        [(project.Path, each.Framework)])));
                }
            }
        }
        return read;
    }
}
