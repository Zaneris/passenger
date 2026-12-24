using System.Collections.Concurrent;
using Passenger.App.Packages;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Conversion;

/// <summary>What the folder's feeds say of a package for a step, each package and version asked once: its versions, and the
/// frameworks one serves, by the folders of the package where it was restored before, else by the feed's own description.
/// A feed that can't answer leaves it unsaid.</summary>
internal sealed class PackageLook(Func<Task<IPackageFeed>> feeds) : IPackageLook
{
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<string>>> versions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<IReadOnlyList<string>?>> frameworks = new(StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<string>> VersionsAsync(string id, CancellationToken cancel) => versions.GetOrAdd(id, async _ =>
    {
        try
        {
            return [.. (await (await feeds()).VersionsEachAsync(id, prerelease: false, cancel)).Chosen];
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return [];
        }
    });

    public Task<IReadOnlyList<string>?> FrameworksAsync(string id, string version, CancellationToken cancel) => frameworks.GetOrAdd($"{id}/{version}", async _ =>
    {
        if (PackageFolders.All.Select(f => Path.Combine(f, id.ToLowerInvariant(), version.ToLowerInvariant())).FirstOrDefault(Directory.Exists) is { } restored)
        {
            return Served(restored);
        }
        try
        {
            IReadOnlyList<string> named = [.. (await (await feeds()).DependenciesAsync(id, version, cancel))?.Groups.Select(g => g.Framework).OfType<string>() ?? []];
            return named.Count > 0 ? named : null;
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return null;
        }
    });

    /// <summary>The frameworks a restored package has assemblies for, none for one that has no assemblies to reference (a tool of
    /// the build's); assemblies in no framework's folder are .NET Framework's, as packages first were.</summary>
    internal static IReadOnlyList<string> Served(string package)
    {
        string[] folders = [.. ((string[])["lib", "ref"]).Select(f => Path.Combine(package, f)).Where(Directory.Exists)];
        List<string> served = [.. folders.SelectMany(Directory.EnumerateDirectories).Select(Path.GetFileName).OfType<string>()];
        return folders.Any(f => Directory.EnumerateFiles(f, "*.dll").Any()) ? [.. served, "net20"] : served;
    }
}
