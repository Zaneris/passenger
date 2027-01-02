using Passenger.Core;

namespace Passenger.Packages;

/// <summary>The versions of a package that may be offered, newest first, and whether its prereleases are offered wherever it
/// stands (<see cref="Prereleases"/>, the NuGet window's Prerelease). Without that, what is installed decides, each project
/// by its own: a stable version is offered stable ones alone, a prerelease its prereleases too.</summary>
public sealed record OfferedVersions(IReadOnlyList<string> NewestFirst, bool Prereleases)
{
    private IReadOnlyList<string> Stable => [.. NewestFirst.Where(v => !VersionOrder.IsPrerelease(v))];

    /// <summary>The versions offered to a project's references of the package, the one to choose first: the newest first,
    /// but where every reference has a prerelease, the stable ones that update them before all others.</summary>
    public IReadOnlyList<string> For(IReadOnlyList<InstalledVersion> at)
    {
        if (Prereleases)
        {
            return NewestFirst;
        }
        if (at.Count == 0 || !at.All(v => v.IsPrerelease))
        {
            return Stable;
        }
        string[] newer = [.. Stable.Where(v => InstalledVersion.Move(v, at) == PackageMove.Update)];
        return newer.Length == 0 ? NewestFirst : [.. newer, .. NewestFirst.Except(newer, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The versions offered where a version of the package stands, as <see cref="For(IReadOnlyList{InstalledVersion})"/>
    /// orders them.</summary>
    public IReadOnlyList<string> For(string version) => For([new InstalledVersion(null, version)]);

    /// <summary>The version to choose for a project's references: the first offered that every framework's takes; null where
    /// none is.</summary>
    public string? Newest(IReadOnlyList<InstalledVersion> at) => For(at).FirstOrDefault(v => at.All(r => r.Takes(v)));

    /// <summary>The version a project's references are moved to unasked: the one to choose (<see cref="Newest"/>) where that raises
    /// one of them; null where none does.</summary>
    public string? Update(IReadOnlyList<InstalledVersion> at) =>
        Newest(at) is { } taken && at.Any(v => v.Version is { } now && VersionOrder.Instance.Compare(taken, now) > 0) ? taken : null;

    /// <summary>The versions listed to pick from, newest first, where the projects have these: stable ones, and prereleases
    /// where one of them is a prerelease.</summary>
    public IReadOnlyList<string> Listed(IEnumerable<InstalledVersion> had) => Prereleases || had.Any(v => v.IsPrerelease) ? NewestFirst : Stable;
}
