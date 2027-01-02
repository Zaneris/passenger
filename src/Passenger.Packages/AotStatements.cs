using System.Collections.Concurrent;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>What a package's assemblies say of running in an app trimmed or published with native AOT, as their build wrote
/// it into them (IsTrimmable, IsAotCompatible): nothing said is not that they don't. A package's version never changes, so
/// each file is read once a process.</summary>
public static class AotStatements
{
    private static readonly ConcurrentDictionary<string, (bool Trimmed, bool Aot)?> Read = new(PathNames.Comparer);

    /// <summary>The packages with an assembly that doesn't say it works trimmed, or with <paramref name="aot"/> as native AOT,
    /// each version once with all that brings it in. One whose files aren't in a package folder is passed over.</summary>
    public static IReadOnlyList<PackageAssemblies> Unstated(RestoredVersions restored, IReadOnlyList<string> folders, bool aot) =>
        [.. restored.Assemblies().Where(p => p.Files.Any(f => Of(p, f, folders) is { } said && !(said.Aot || (!aot && said.Trimmed))))
            .GroupBy(p => (p.Id, p.Version)).Select(each => each.First() with { BroughtBy = each.Any(p => p.BroughtBy.Count == 0) ? [] : [.. each.SelectMany(p => p.BroughtBy).Distinct(StringComparer.OrdinalIgnoreCase)] })
            .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)];

    private static (bool Trimmed, bool Aot)? Of(PackageAssemblies package, string file, IReadOnlyList<string> folders)
    {
        string below = Path.Combine(package.Id.ToLowerInvariant(), package.Version.ToLowerInvariant(), file.Replace('/', Path.DirectorySeparatorChar));
        return folders.Select(folder => Path.Combine(folder, below)).FirstOrDefault(File.Exists) is { } path ? Read.GetOrAdd(path, static at => Said(at)) : null;
    }

    private static (bool Trimmed, bool Aot)? Said(string path) => AssemblyFacts.Read(path) is not { } facts ? null
        : (Says(facts, "IsTrimmable"), Says(facts, "IsAotCompatible"));

    private static bool Says(AssemblyFacts facts, string what) =>
        facts.Metadata.Any(m => m.Key == what && string.Equals(m.Value, "true", StringComparison.OrdinalIgnoreCase));
}
