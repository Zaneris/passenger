using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using Microsoft.CodeAnalysis;

namespace Passenger.UnitTests;

/// <summary>Metadata references loaded once per test process, shared across in-memory Roslyn compilations so each case
/// binds against cached platform assemblies instead of rereading PE metadata from disk.</summary>
internal static class PlatformReferences
{
    private static readonly ConcurrentDictionary<string, MetadataReference> ByPath = new(StringComparer.Ordinal);

    /// <summary>Every <c>System.*</c>, <c>netstandard.dll</c> and <c>mscorlib.dll</c> assembly on the runtime's TPA list.</summary>
    public static ImmutableArray<MetadataReference> System { get; } = Load(name =>
        name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll");

    /// <summary>Only <c>System.Runtime.dll</c> and <c>System.Private.CoreLib.dll</c>, for minimal library emits.</summary>
    public static ImmutableArray<MetadataReference> Core { get; } = Load(name =>
        name is "System.Runtime.dll" or "System.Private.CoreLib.dll");

    /// <summary>The core runtime assembly declaring <see cref="object"/>.</summary>
    public static MetadataReference ObjectAssembly { get; } = FromAssembly(typeof(object).Assembly);

    /// <summary>A cached metadata reference for <paramref name="assembly"/>.</summary>
    public static MetadataReference FromAssembly(Assembly assembly) => FromPath(assembly.Location);

    private static MetadataReference FromPath(string path) => ByPath.GetOrAdd(path, static p => MetadataReference.CreateFromFile(p));

    private static ImmutableArray<MetadataReference> Load(Func<string, bool> match) =>
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } name && match(name))
            .Select(FromPath)];
}
