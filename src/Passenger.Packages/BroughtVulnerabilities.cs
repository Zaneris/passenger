using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A vulnerable package a referenced package brings in, as one restore and the audit say it. Repeated findings of
/// the same dependency, version and fix are one; a different version or fix stays its own. <see cref="Fixed"/> is null
/// where no offered version resolves the advisory, and <see cref="VersionsRead"/> is false where those versions were not
/// read, so that is not read as no fix being offered. <see cref="ByProject"/> is the fix for each project that has one.</summary>
public sealed record BroughtVulnerability(
    string Dependency,
    string Version,
    string? Fixed,
    bool VersionsRead,
    IReadOnlyDictionary<string, TransitiveFix> ByProject);

/// <summary>Which referenced package brings in a vulnerable one, from the restore's <see cref="TransitiveUse.BroughtBy"/>
/// and the audit already read. A name there that no project references (a project reference) marks no package.</summary>
public static class BroughtVulnerabilities
{
    /// <summary>By the referenced package that brings them in. <paramref name="packages"/> is every package some project
    /// references; <paramref name="offered"/> the versions already read for a dependency, and <paramref name="versionsRead"/>
    /// the dependencies whose versions were read. A framework that already references the dependency is left out
    /// (<see cref="TransitiveFix.Left"/>).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<BroughtVulnerability>> Of(
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive,
        IReadOnlySet<string> packages,
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed,
        IReadOnlyDictionary<string, IReadOnlyList<string>> frameworks,
        VulnerabilityData known,
        IReadOnlyDictionary<string, IReadOnlyList<string>> offered,
        IReadOnlySet<string> versionsRead)
    {
        Dictionary<Group, List<(string Project, TransitiveUse Use)>> groups = [];
        foreach ((string dependency, Dictionary<string, IReadOnlyList<TransitiveUse>> byProject) in transitive)
        {
            IReadOnlyList<string> versions = offered.GetValueOrDefault(dependency) ?? [];
            bool read = versionsRead.Contains(dependency);
            foreach ((string project, IReadOnlyList<TransitiveUse> uses) in byProject)
            {
                IReadOnlyList<InstalledVersion> own = Own(installed, dependency, project);
                foreach (TransitiveUse use in TransitiveFix.Left(uses, own))
                {
                    if (known.Of(dependency, use.Version).Count == 0)
                    {
                        continue;
                    }
                    string? fix = read ? known.FixedVersion(dependency, use.Version, versions) : null;
                    foreach (string bringer in use.BroughtBy)
                    {
                        if (Referenced(packages, bringer) is not { } parent)
                        {
                            continue;
                        }
                        Group key = new(parent, dependency, use.Version, fix);
                        if (!groups.TryGetValue(key, out List<(string Project, TransitiveUse Use)>? held))
                        {
                            held = [];
                            groups[key] = held;
                        }
                        if (!held.Any(u => PathNames.Same(u.Project, project) && u.Use == use))
                        {
                            held.Add((project, use));
                        }
                    }
                }
            }
        }
        Dictionary<string, List<BroughtVulnerability>> byParent = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<Group, List<(string Project, TransitiveUse Use)>> group in groups
            .OrderBy(g => g.Key.Dependency, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.Key.Version, VersionOrder.Instance)
            .ThenBy(g => g.Key.Fixed is null)
            .ThenBy(g => g.Key.Fixed ?? string.Empty, VersionOrder.Instance))
        {
            Group key = group.Key;
            Dictionary<string, TransitiveFix> byProject = new(PathNames.Comparer);
            if (key.Fixed is not null)
            {
                IReadOnlyList<string> versions = offered.GetValueOrDefault(key.Dependency) ?? [];
                foreach (IGrouping<string, (string Project, TransitiveUse Use)> project in group.Value.GroupBy(u => u.Project, PathNames.Comparer))
                {
                    TransitiveUse[] projectUses = [.. project.Select(u => u.Use).Distinct()];
                    if (TransitiveFix.Of(key.Dependency, projectUses, Own(installed, key.Dependency, project.Key), frameworks.GetValueOrDefault(project.Key) ?? [], known, versions) is { } made)
                    {
                        byProject[project.Key] = made;
                    }
                }
            }
            if (!byParent.TryGetValue(key.Parent, out List<BroughtVulnerability>? findings))
            {
                findings = [];
                byParent[key.Parent] = findings;
            }
            findings.Add(new BroughtVulnerability(key.Dependency, key.Version, key.Fixed, versionsRead.Contains(key.Dependency), byProject));
        }
        return byParent.ToDictionary(p => p.Key, p => (IReadOnlyList<BroughtVulnerability>)p.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The package id as the projects reference it, where <paramref name="name"/> is one of them.</summary>
    private static string? Referenced(IReadOnlySet<string> packages, string name)
    {
        foreach (string package in packages)
        {
            if (package.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return package;
            }
        }
        return null;
    }

    /// <summary>A project's own references of a dependency, none where it has none.</summary>
    private static IReadOnlyList<InstalledVersion> Own(Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed, string dependency, string project)
    {
        if (!installed.TryGetValue(dependency, out Dictionary<string, IReadOnlyList<InstalledVersion>>? byProject))
        {
            return [];
        }
        foreach ((string path, IReadOnlyList<InstalledVersion> at) in byProject)
        {
            if (PathNames.Same(path, project))
            {
                return at;
            }
        }
        return [];
    }

    /// <summary>One finding's identity: the parent, the dependency, the version resolved and the fix, so a repeated one collapses.</summary>
    private sealed record Group(string Parent, string Dependency, string Version, string? Fixed);
}
