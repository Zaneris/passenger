using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A project's packages as it moves to modern .NET: what .NET has itself goes, by the SDK's own lists; one that serves it
/// stays as it is; one that doesn't moves to its first version that does; and where none does, or no feed can say, that is
/// said and nothing changed.</summary>
public static class ModernPackages
{
    /// <summary>What becomes of a package: its move (null for one left as it is), and what a person has to look at.</summary>
    public sealed record Outcome(MovedPackage? Move, Words? Note);

    /// <summary>The packages a .NET has itself, each with the newest version it stands for, as the SDK lists them for its
    /// restore (PrunePackageData, or the reference packs); none where the SDK doesn't.</summary>
    /// <param name="desktop">Whether the project uses Windows Forms or WPF.</param>
    public static IReadOnlyDictionary<string, string> InFramework(string sdk, int major, bool desktop)
    {
        Dictionary<string, string> has = new(StringComparer.OrdinalIgnoreCase);
        foreach (string framework in (string[])["Microsoft.NETCore.App", .. desktop ? [FrameworkNames.WindowsDesktop] : (string[])[]])
        {
            string listed = Path.Combine(sdk, "PrunePackageData", $"{ModernProject.Said(major)}.0", framework, "PackageOverrides.txt");
            string packs = Path.Combine(sdk, "..", "..", "packs", framework + ".Ref");
            string? file = File.Exists(listed) ? listed : Directory.Exists(packs)
                ? VersionOrder.NewestFirst(Directory.EnumerateDirectories(packs).Select(Path.GetFileName).OfType<string>().Where(v => VersionOrder.Major(v) == major))
                    .Select(v => Path.Combine(packs, v, "data", "PackageOverrides.txt")).FirstOrDefault(File.Exists) : null;
            foreach (string[] parts in file is null ? [] : File.ReadLines(file).Select(l => l.Split('|')).Where(p => p.Length == 2))
            {
                has[parts[0].Trim()] = parts[1].Trim();
            }
        }
        return has;
    }

    /// <summary>The version of a package a project gets for its types: the newest the feeds offer for the .NET, else the newest before it.
    /// Where they say none, the one the types were read from, which is said not to be looked up.</summary>
    /// <param name="offered">What the feeds say, newest first; null where none could say.</param>
    public static (string Version, bool IsLookedUp) Added(string id, int major, ModernTypes there, IReadOnlyList<string>? offered)
    {
        IReadOnlyList<string> released = [.. (offered ?? []).Where(v => !VersionOrder.IsPrerelease(v))];
        return (released.FirstOrDefault(v => VersionOrder.Major(v) == major) ?? released.FirstOrDefault(v => VersionOrder.Major(v) < major)) is { } newest ? (newest, true) : (there.Packages[id], false);
    }

    public static async Task<Outcome> OfAsync(string id, string version, int major, IReadOnlyDictionary<string, string> inFramework, IPackageLook feeds, CancellationToken cancel)
    {
        if (inFramework.TryGetValue(id, out string? had) && (version.Length == 0 || VersionOrder.Instance.Compare(version, had) <= 0))
        {
            return new Outcome(new MovedPackage(id, version, null), null);
        }
        if (version.Length == 0 || version.IndexOfAny(['*', '[', '(', '$']) >= 0)
        {
            return new Outcome(null, ConversionWords.PackageUnread(id));
        }
        IReadOnlyList<string>? now = await feeds.FrameworksAsync(id, version, cancel).ConfigureAwait(false);
        if (now is not null && Serves(now, major))
        {
            return new Outcome(null, null);
        }
        if (await feeds.VersionsAsync(id, cancel).ConfigureAwait(false) is not { } versions)
        {
            return new Outcome(null, ConversionWords.PackageUnread(id));
        }
        IReadOnlyList<string> newer = [.. versions.Where(v => VersionOrder.Instance.Compare(v, version) > 0).Reverse()];
        if (newer.Count == 0 || await ServesAsync(newer[^1]).ConfigureAwait(false) is not { } newest)
        {
            return new Outcome(null, now is null ? ConversionWords.PackageUnread(id) : ConversionWords.PackageServesNone(id, ModernProject.Release(major)));
        }
        if (!newest)
        {
            return new Outcome(null, ConversionWords.PackageServesNone(id, ModernProject.Release(major)));
        }
        // Once a package serves it, its later versions do: the first that does is found by halving.
        int low = 0, high = newer.Count - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (await ServesAsync(newer[middle]).ConfigureAwait(false) == true)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }
        return now is null ? new Outcome(null, ConversionWords.PackageUnread(id)) : new Outcome(new MovedPackage(id, version, newer[high]), null);

        async Task<bool?> ServesAsync(string one) => await feeds.FrameworksAsync(id, one, cancel).ConfigureAwait(false) is { } frameworks ? Serves(frameworks, major) : null;
    }

    /// <summary>Whether a package for these target frameworks serves a .NET's Windows projects: one of .NET Standard, of that .NET
    /// or an earlier, or of none, which serves any.</summary>
    public static bool Serves(IReadOnlyList<string> frameworks, int major) => frameworks.Count == 0 || frameworks.Any(written =>
    {
        string name = written.Trim().TrimStart('.');
        if (name.Length == 0 || name.StartsWith(FrameworkNames.NetStandard.TrimStart('.'), StringComparison.OrdinalIgnoreCase) || name.StartsWith("any", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        string? platform = FrameworkNames.PlatformOf(written);
        return FrameworkNames.VersionOf(written) is { } version && version.Major <= major && (platform is null || platform.StartsWith("windows", StringComparison.OrdinalIgnoreCase));
    });
}
