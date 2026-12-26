using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A newer version of a package that has a native library for a system, by its files' names
/// (<paramref name="Sure"/>), or the newest one, of whose files no feed says anything.</summary>
public sealed record NativeVersion(string Version, bool Sure)
{
    /// <summary>The first version after one that has a native library for a runtime identifier, among those offered where
    /// that version stands, halving them, as one that has it is followed by others that do; the newest, not sure, where no
    /// feed lists its files; null where none is newer, or the newest has none either. No package is fetched.</summary>
    public static async Task<NativeVersion?> AfterAsync(IPackageFeed feed, string id, string version, string runtime, CancellationToken cancel)
    {
        OfferedVersions offered = new(await feed.VersionsAsync(id, prerelease: true, cancel), Prereleases: false);
        string[] newer = [.. offered.For(version).Where(v => VersionOrder.Instance.Compare(v, version) > 0).Order(VersionOrder.Instance)];
        if (newer.Length == 0)
        {
            return null;
        }
        if (await feed.FilesAsync(id, newer[^1], cancel) is not { } newest)
        {
            return new NativeVersion(newer[^1], Sure: false);
        }
        if (!NativeLibraries.HasFor(newest, runtime))
        {
            return null;
        }
        (int first, int has) = (0, newer.Length - 1);
        while (first < has)
        {
            int middle = (first + has) / 2;
            if (await feed.FilesAsync(id, newer[middle], cancel) is { } files && NativeLibraries.HasFor(files, runtime))
            {
                has = middle;
            }
            else
            {
                first = middle + 1;
            }
        }
        return new NativeVersion(newer[has], Sure: true);
    }
}
