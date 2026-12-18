using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A vulnerable version of a package a referenced package brings in, as the restore and the audit say it: the
/// version that fixes it (null where no version offered does, or <see cref="VersionsRead"/> is false, its versions unread,
/// which says nothing of a fix), and by project the reference that fixes it there.</summary>
public sealed record BroughtVulnerability(
    string Dependency,
    string Version,
    string? Fixed,
    bool VersionsRead,
    IReadOnlyDictionary<string, TransitiveFix> ByProject);

/// <summary>Which referenced package brings in a vulnerable one: each use a project's restore resolved
/// (<see cref="TransitiveUse.BroughtBy"/>) in a framework where it references none of it, at a version the audit calls
/// vulnerable, named for each package some project references among what brings it in (a project reference marks none).</summary>
public static class BroughtVulnerabilities
{
    /// <summary>The packages whose versions <see cref="Of"/> needs to name a fix: those a referenced package brings in
    /// vulnerable.</summary>
    public static IReadOnlySet<string> Wanted(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        VulnerabilityData known) =>
        new HashSet<string>(Uses(transitive, installed, known).Select(u => u.Dependency), StringComparer.OrdinalIgnoreCase);

    /// <summary>By the referenced package that brings them in, each dependency at each version once. <paramref name="offered"/>
    /// holds the versions read of each package <see cref="Wanted"/> names whose feeds answered, none too new to be chosen.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> Of(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        IReadOnlyDictionary<string, IReadOnlyList<string>> frameworks,
        VulnerabilityData known,
        IReadOnlyDictionary<string, IReadOnlyList<string>> offered) =>
        Uses(transitive, installed, known).GroupBy(u => u.Parent, StringComparer.OrdinalIgnoreCase).ToDictionary(parent => parent.Key,
            parent => (IReadOnlyList<BroughtVulnerability>)[.. parent.GroupBy(u => (u.Dependency, u.Use.Version))
                .OrderBy(g => g.Key.Dependency, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key.Version, VersionOrder.Instance)
                .Select(found =>
                {
                    (string dependency, string version) = found.Key;
                    IReadOnlyList<string>? versions = offered.GetValueOrDefault(dependency);
                    Dictionary<string, TransitiveFix> byProject = new(PathNames.Comparer);
                    foreach (IGrouping<string, Found> project in found.GroupBy(u => u.Project, PathNames.Comparer))
                    {
                        if (versions is not null && TransitiveFix.Of(dependency, [.. project.Select(u => u.Use)], Own(installed, dependency, project.Key),
                            frameworks.GetValueOrDefault(project.Key) ?? [], known, versions) is { } fix)
                        {
                            byProject[project.Key] = fix;
                        }
                    }
                    return new BroughtVulnerability(dependency, version, versions is null ? null : known.FixedVersion(dependency, version, versions), versions is not null, byProject);
                })], StringComparer.OrdinalIgnoreCase);

    /// <summary>Each vulnerable use a referenced package brings in, once for each such package.</summary>
    private static IEnumerable<Found> Uses(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        VulnerabilityData known)
    {
        foreach ((string dependency, Dictionary<string, IReadOnlyList<TransitiveUse>> byProject) in transitive)
        {
            foreach ((string project, IReadOnlyList<TransitiveUse> uses) in byProject)
            {
                foreach (TransitiveUse use in TransitiveFix.Left(uses, Own(installed, dependency, project)))
                {
                    if (known.Of(dependency, use.Version).Count == 0)
                    {
                        continue;
                    }
                    foreach (string parent in use.BroughtBy.Where(installed.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        yield return new Found(parent, dependency, project, use);
                    }
                }
            }
        }
    }

    /// <summary>A project's own references of a package, none where it has none.</summary>
    private static IReadOnlyList<InstalledVersion> Own(Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed, string id, string project) =>
        installed.GetValueOrDefault(id)?.GetValueOrDefault(project) ?? [];

    /// <summary>A vulnerable use of <see cref="Dependency"/> in a project that <see cref="Parent"/> brings in.</summary>
    private sealed record Found(string Parent, string Dependency, string Project, TransitiveUse Use);
}
