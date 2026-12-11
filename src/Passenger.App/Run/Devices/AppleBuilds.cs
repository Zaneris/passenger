using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Run.Devices;

/// <summary>An app a project's build made for an Apple platform: its bundle, the program and the bundle identifier the
/// bundle's Info.plist names (the identifier empty where it could not be read), the runtime identifier it was built for, and
/// whether its build left .NET's own assemblies whole.</summary>
public sealed record AppleBuild(string Bundle, string Executable, string Package, string RuntimeIdentifier, bool Whole);

/// <summary>Where a project's build makes its app for an Apple platform, as MSBuild names it (<see cref="AppleBuilds.AskAsync"/>):
/// the project's and the platform's names as a person reads them, the bundle, the runtime identifier it is built for, and
/// whether its build leaves .NET's own assemblies whole.</summary>
public sealed record AppleBundle(string Name, string Platform, string Bundle, string RuntimeIdentifier, bool Whole);

/// <summary>The app a project's build made for an iOS simulator or for this Mac as Mac Catalyst, read one way for both:
/// MSBuild is asked only the bundle's name, whose targets run no program and write nothing (the manifest's run Xcode's tools
/// and a shell, which a loaded Mac can hold without end), before the build or after it; what the app runs and is called is
/// what the built bundle's own Info.plist says once the build is done.</summary>
public static class AppleBuilds
{
    /// <summary>The longest a start waits for what a built bundle says of itself.</summary>
    public static readonly TimeSpan Reading = TimeSpan.FromSeconds(30);

    /// <summary>The app the project's build made for <paramref name="framework"/>, said to <paramref name="say"/> as it is
    /// read; why not, in words for the person, where MSBuild names no bundle or the bundle's program is not there.</summary>
    public static async Task<(AppleBuild? Built, Words? Problem)> ReadAsync(string project, string framework, TargetPlatform platform,
        IReadOnlyDictionary<string, string> globals, Action<Words> say, CancellationToken cancel)
    {
        (AppleBundle? bundle, Words? unsaid) = await AskAsync(project, framework, platform, globals, say, cancel);
        return bundle is null ? (null, unsaid) : await ReadAsync(bundle, cancel);
    }

    /// <summary>Where the project's build makes its app for <paramref name="framework"/>, MSBuild's answer alone, which holds
    /// before the build as after it: asked ahead of a simulator's boot, as MSBuild asked while one starts takes many times as
    /// long. Why not, in words for the person, where MSBuild names no bundle.</summary>
    public static async Task<(AppleBundle? Bundle, Words? Problem)> AskAsync(string project, string framework, TargetPlatform platform,
        IReadOnlyDictionary<string, string> globals, Action<Words> say, CancellationToken cancel)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        string named = DeviceTargets.Named(platform);
        say(DeviceWords.ReadingApp(name, named));
        MSBuildAnswer said = await MSBuildQuestions.AskAsync(project, framework, globals, new MSBuildQuestion([MSBuildNames.GenerateBundleName])
        {
            Properties = [MSBuildNames.AppBundleDir, MSBuildNames.RuntimeIdentifier, MSBuildNames.LinkMode],
        }, cancel);
        if (!said.Succeeded || said.Property(MSBuildNames.AppBundleDir) is not { Length: > 0 } written)
        {
            return (null, DeviceWords.AppUnsaid(name, named, said.Succeeded ? said.Said.FirstLine : AndroidDevices.ProblemOf(said.Said)));
        }
        string bundle = PathNames.Canonical(Path.TrimEndingDirectorySeparator(Path.GetFullPath(written.Replace('\\', '/'), Path.GetDirectoryName(project)!)));
        return (new AppleBundle(name, named, bundle, said.Property(MSBuildNames.RuntimeIdentifier) ?? string.Empty,
            said.Property(MSBuildNames.LinkMode) is not { Length: > 0 } link || link.Equals("None", StringComparison.OrdinalIgnoreCase)), null);
    }

    /// <summary>The app as its built bundle's Info.plist says it, once the build is done; why not, where the bundle's program
    /// is not there.</summary>
    public static async Task<(AppleBuild? Built, Words? Problem)> ReadAsync(AppleBundle asked, CancellationToken cancel)
    {
        string bundle = asked.Bundle;
        string? program = File.Exists(MacBundles.Info(bundle)) ? await MacBundles.InfoAsync(bundle, MacBundles.ExecutableKey, Reading, cancel) : null;
        string executable = program is { Length: > 0 } ? MacBundles.Program(bundle, program) : string.Empty;
        if (!File.Exists(executable))
        {
            return (null, DeviceWords.AppUnbuilt(asked.Name, asked.Platform, Path.GetFileName(bundle)));
        }
        string package = await MacBundles.InfoAsync(bundle, MacBundles.IdentifierKey, Reading, cancel) ?? string.Empty;
        return (new AppleBuild(bundle, executable, package, asked.RuntimeIdentifier, asked.Whole), null);
    }
}
