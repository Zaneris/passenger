using Passenger.Core;

namespace Passenger.Packages;

/// <summary>Whether a place for packages a folder's own text names (an assets file's package folder, the cache its configs
/// name, a package's file in one) may be asked of the disk: where <see cref="FoundPaths"/> lets any path read from text be,
/// or inside the package cache the person's own configuration names (<see cref="NuGetSettings.PersonsPackageCache"/>), which
/// is theirs wherever it lies, a share's too. That configuration is read once, as a place first needs it.</summary>
public sealed class PackagePlaces
{
    private readonly Lazy<string[]> persons = new(() => NuGetSettings.PersonsPackageCache() is { } own ? [own] : []);

    public bool Askable(string path) => FoundPaths.Askable(path) || FoundPaths.Askable(path, persons.Value);
}
