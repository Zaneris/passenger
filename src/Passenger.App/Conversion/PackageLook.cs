using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Conversion;

/// <summary>What the folder's feeds say of a package for a step, each package and version asked once: its versions, and the
/// frameworks one serves, by the folders of the package where it was restored before, else by the feed's own description.
/// What no feed could say is asked again by the next look, and a look that is closed ends no answer another waits for.</summary>
public sealed class PackageLook(Func<Task<IPackageFeed>> feeds) : IPackageLook
{
    private readonly SharedWork<string, IReadOnlyList<string>?> versions = new(Said, StringComparer.OrdinalIgnoreCase);
    private readonly SharedWork<string, IReadOnlyList<string>?> frameworks = new(Said, StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<string>?> VersionsAsync(string id, CancellationToken cancel) =>
        versions.Take(id, () => AskAsync(async feed => (await feed.VersionsEachAsync(id, prerelease: false, CancellationToken.None)).Answered().Chosen)).WaitAsync(cancel);

    public Task<IReadOnlyList<string>?> FrameworksAsync(string id, string version, CancellationToken cancel) => frameworks.Take($"{id}/{version}", async () =>
        PackageFolders.All.Select(f => Path.Combine(f, id.ToLowerInvariant(), version.ToLowerInvariant())).FirstOrDefault(Directory.Exists) is { } restored ? Served(restored)
            : await AskAsync(async feed => (await feed.DependenciesAsync(id, version, CancellationToken.None))?.Groups.Select(g => g.Framework).OfType<string>().ToList() is { Count: > 0 } named ? named : null)).WaitAsync(cancel);

    private static bool Said(Task<IReadOnlyList<string>?> answer) => answer.IsCompletedSuccessfully && answer.Result is not null;

    /// <summary>What the feeds answer; null where none could.</summary>
    private async Task<IReadOnlyList<string>?> AskAsync(Func<IPackageFeed, Task<IReadOnlyList<string>?>> ask)
    {
        try
        {
            return await ask(await feeds());
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return null;
        }
    }

    /// <summary>The frameworks a restored package has assemblies for, none for one that has no assemblies to reference (a tool of
    /// the build's); assemblies in no framework's folder are .NET Framework's, as packages first were.</summary>
    internal static IReadOnlyList<string> Served(string package)
    {
        string[] folders = [.. ((string[])["lib", "ref"]).Select(f => Path.Combine(package, f)).Where(Directory.Exists)];
        List<string> served = [.. folders.SelectMany(Directory.EnumerateDirectories).Select(Path.GetFileName).OfType<string>()];
        return folders.Any(f => Directory.EnumerateFiles(f, "*.dll").Any()) ? [.. served, "net20"] : served;
    }
}
