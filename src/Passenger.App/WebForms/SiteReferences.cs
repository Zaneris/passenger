using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Host;
using Passenger.Xaml.Pages;

namespace Passenger.App.WebForms;

/// <summary>.NET Framework's reference assemblies for a web site of no project file, which no restore of its own brings: the package a
/// classic project's restore brings, from the folder's own feeds, once as the first page that lacks it opens, in a trusted
/// folder. A UI-thread object.</summary>
internal sealed class SiteReferences(ProjectSession session, string scratch)
{
    /// <summary>Each framework's asked for, and once it ended why it didn't come.</summary>
    private readonly Dictionary<string, Words?> asked = new(StringComparer.Ordinal);

    /// <summary>One that was asked for came, or didn't: what lacked it is read again.</summary>
    public event EventHandler? Ended;

    /// <summary>Why a framework's controls (net48) aren't known, for the page that asks, the first asking bringing its package where the
    /// folder is trusted; null while it comes.</summary>
    public Words? WhyNot(string framework)
    {
        UiThread.Check();
        if (!session.Trusted || session.Folder is not { } folder)
        {
            return PageWords.FrameworkUntrusted(package: Words.Verbatim(PackageOf(framework)));
        }
        if (asked.TryAdd(framework, null))
        {
            IdeErrors.Observe(BringAsync(framework, session.Solution?.Path is { } solution ? Path.GetDirectoryName(solution)! : folder));
        }
        return asked[framework];
    }

    private static string PackageOf(string framework) => NetFrameworkBuilds.ReferencesPackage + framework;

    private async Task BringAsync(string framework, string root)
    {
        string package = PackageOf(framework);
        IReadOnlyList<Words> refused;
        try
        {
            refused = await BackgroundWork.Run(() => PackagesFolders.DownloadAsync([new ClassicPackage(package, NetFrameworkBuilds.ReferencesVersion, Development: false)], root, Path.Combine(scratch, FileNames.Hash(root, 12))));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or TimeoutException || ChildFailures.Of(error))
        {
            refused = [RefusedException.Of(error)];
        }
        asked[framework] = refused.Count == 0 ? null : PageWords.FrameworkUnrestored(package: Words.Verbatim(package), why: refused[0]);
        Ended?.Invoke(this, EventArgs.Empty);
    }
}
