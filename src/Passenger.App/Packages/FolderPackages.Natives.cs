using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>A package of a project with no native library for the system its program is run on or published for
/// (<see cref="NativeLibraries"/>): the runtime identifier, the target frameworks (none where it is every framework's) and
/// what brings it in where the project names it in none of its references.</summary>
public sealed record ProjectMissingNative(ProjectModel Project, string Runtime, string Id, string Version, IReadOnlyList<string> Frameworks, IReadOnlyList<string> BroughtBy)
{
    /// <summary>What a person or an agent is told of it, one sentence everywhere: the package, the system, and the version
    /// that has the library, as far as <paramref name="newer"/> knows one.</summary>
    public Words Said(NativeVersion? newer)
    {
        string known = newer switch { { Sure: true } => "has", { } => "newest", null => "none" };
        Words fixedAt = Words.Verbatim(newer?.Version ?? string.Empty);
        Words system = Words.Verbatim(NativeLibraries.Named(Runtime));
        return BroughtBy.Count == 0
            ? PackagesWords.NoNativeLibrary(package: Words.Verbatim(Id), version: Words.Verbatim(Version), system: system, known: known, newer: fixedAt)
            : PackagesWords.NoNativeLibraryBroughtIn(package: Words.Verbatim(Id), version: Words.Verbatim(Version), by: Plural.Listed(Words.Names(BroughtBy)), system: system, known: known, newer: fixedAt);
    }
}

public sealed partial class FolderPackages
{
    /// <summary>The newer versions the feeds were asked for, by package, version and runtime identifier; asked again once the
    /// sources are read again.</summary>
    private ConcurrentDictionary<(string Id, string Version, string Runtime), Task<NativeVersion?>> nativeVersions = new();

    /// <summary>The packages of a project with no native library for a runtime identifier, as its restore resolved them, in
    /// the target frameworks <paramref name="counts"/> takes; none before it is restored. It reads the disk.</summary>
    public IReadOnlyList<ProjectMissingNative> MissingNatives(ProjectModel project, string runtime, Func<string, bool> counts) =>
        [.. RestoredSince(project).WithoutNative(runtime)
            .Where(m => (m.Framework ?? project.TargetFrameworks.FirstOrDefault()) is not { } framework || TakesNatives(framework) && counts(framework))
            .GroupBy(m => (m.Id, m.Version)).Select(each => new ProjectMissingNative(project, runtime, each.Key.Id, each.Key.Version,
                [.. each.Select(m => m.Framework).OfType<string>()], [.. each.SelectMany(m => m.BroughtBy).Distinct(StringComparer.OrdinalIgnoreCase)]))];

    /// <summary>Whether a target framework's program loads the libraries a package has under runtimes for its system: .NET's
    /// own on a desktop or a server.</summary>
    private static bool TakesNatives(string framework) =>
        !FrameworkNames.IsNetFramework(framework) && FrameworkNames.PlatformOf(framework) is null or FrameworkNames.Windows or FrameworkNames.Macos;

    /// <summary>The version that has what a package lacks (<see cref="NativeVersion.AfterAsync"/>), asked of the folder's
    /// feeds once; null where none has, or no feed answered.</summary>
    public async Task<NativeVersion?> NativeVersionAsync(ProjectMissingNative missing)
    {
        // The sources first: reading them lets go of what was answered before.
        IPackageFeed feed = await FeedAsync(null);
        return await nativeVersions.GetOrAdd(KeyOf(missing), _ => BackgroundWork.Run(async () =>
        {
            try
            {
                return await NativeVersion.AfterAsync(feed, missing.Id, missing.Version, missing.Runtime, CancellationToken.None);
            }
            catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
            {
                return null;
            }
        }));
    }

    private static (string, string, string) KeyOf(ProjectMissingNative missing) => (missing.Id, missing.Version, missing.Runtime);

    /// <summary>That version as far as the feeds have answered; null until they have, or where none has it.</summary>
    public NativeVersion? KnownNativeVersion(ProjectMissingNative missing) =>
        nativeVersions.TryGetValue(KeyOf(missing), out Task<NativeVersion?>? asked) && asked.IsCompletedSuccessfully ? asked.Result : null;

    /// <summary>Moves a package to the version that has its library, as any other change of a package
    /// (<see cref="InstallAsync"/>): its reference or central version moved, in the frameworks alone whose version is their
    /// own, or, brought in by another, referenced where it is brought in (<see cref="TransitiveFix.FrameworksOf"/>).</summary>
    public Task<PackageOutcome> MoveToNativeAsync(ProjectMissingNative missing, NativeVersion newer)
    {
        InstalledVersion[] referenced = [.. References(missing.Project).Where(r => r.Id.Equals(missing.Id, StringComparison.OrdinalIgnoreCase)).Select(r => r.Version)];
        string?[] where = missing.Frameworks.Count == 0 ? [null] : [.. missing.Frameworks];
        IReadOnlyList<string> frameworks = missing.BroughtBy.Count > 0
            ? TransitiveFix.FrameworksOf([.. where.Select(f => new TransitiveUse(f, missing.Version, missing.BroughtBy))], referenced, missing.Project.TargetFrameworks)
            : OwnIn(missing.Project, missing.Id, missing.Frameworks) is null ? [] : missing.Frameworks;
        return InstallAsync(missing.Project, missing.Id, newer.Version, frameworks: frameworks);
    }
}
