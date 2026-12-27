using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml.Syntax;

namespace Passenger.App.Workspace;

/// <summary>A program's package with no native library for the system Run starts it on, the version that has one as far as
/// the feeds have said, and where the project's file names it or what brings it in; no place where another file does.</summary>
public sealed record ShownMissingNative(ProjectMissingNative Missing, NativeVersion? Newer, TextPosition? At)
{
    public Words Said => Missing.Said(Newer);
}

/// <summary>The packages of the folder's programs and tests with no native library for the system Run starts them on, by
/// what their restores wrote, looked at again after what may change that: projects evaluated, a restore written. What
/// Problems' Toolset, the project file's marks and an agent's diagnostics say; a start says it from the restore as it
/// stands (<see cref="NotesAsync"/>). The feeds are asked for the version that has it afterwards, never waited for.</summary>
public sealed class MissingNatives(Func<IReadOnlyList<ProjectModel>> projects, FolderPackages packages) : LookedAgain<ShownMissingNative>
{
    /// <summary>What a project's own lacks, for its file's marks.</summary>
    public IEnumerable<ShownMissingNative> Of(string project) => Now.Where(shown => PathNames.Same(shown.Missing.Project.Path, project));

    /// <summary>What a start of a project's program in a target framework (the project's one where null) says of its packages
    /// with no native library here: read from its restore, the feeds not asked.</summary>
    public async Task<IReadOnlyList<Words>> NotesAsync(ProjectModel project, string? framework) =>
        RuntimeOf(project) is not { } runtime ? []
            : [.. (await BackgroundWork.Run(() => packages.MissingNatives(project, runtime, f => framework is null || f.Equals(framework, StringComparison.OrdinalIgnoreCase))))
                .Select(missing => missing.Said(packages.KnownNativeVersion(missing)))];

    /// <summary>The runtime identifier Run starts a project's program as: the one it builds for, else its processor's where
    /// that is emulated here, else the SDK's; null for a project that runs nothing on this machine itself.</summary>
    private static string? RuntimeOf(ProjectModel project)
    {
        if (!project.Exists || !project.OwnsConfiguration || project.RunsInBrowser || project.IsAndroidApp)
        {
            return null;
        }
        Dictionary<string, string> properties = new(StringComparer.Ordinal);
        foreach (string name in (string[])[MSBuildNames.RuntimeIdentifier, MSBuildNames.PlatformTarget, MSBuildNames.NETCoreSdkRuntimeIdentifier])
        {
            if (project.Property(name) is { Length: > 0 } value)
            {
                properties[name] = value;
            }
        }
        string machine = properties.GetValueOrDefault(MSBuildNames.NETCoreSdkRuntimeIdentifier) ?? System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier;
        return properties.GetValueOrDefault(MSBuildNames.RuntimeIdentifier)
            ?? (X64Programs.Builds(properties) ? machine.Replace("-arm64", $"-{X64Programs.X64}", StringComparison.OrdinalIgnoreCase)
                : X86Programs.Builds(properties) && OperatingSystem.IsWindows() ? $"win-{AppHosts.X86}" : machine);
    }

    protected override async Task<IReadOnlyList<ShownMissingNative>> FindAsync()
    {
        IReadOnlyList<ProjectModel> now = projects();
        // Each project's runtime worked out there too: a look comes with every import written, whatever the solution holds.
        (ProjectMissingNative Missing, TextPosition? At)[] found = now.Count == 0 ? [] : await BackgroundWork.Run(() => now.SelectMany(project => RuntimeOf(project) is { } runtime
            ? packages.MissingNatives(project, runtime, framework => project.RunsOnlyOnWindows(framework) is null) : []).Select(m => (m, Placed(m))).ToArray());
        foreach ((ProjectMissingNative missing, _) in found.Where(f => packages.KnownNativeVersion(f.Missing) is null))
        {
            IdeErrors.Observe(AskAsync(missing));
        }
        return [.. found.Select(f => new ShownMissingNative(f.Missing, packages.KnownNativeVersion(f.Missing), f.At))];
    }

    /// <summary>Asks the feeds for the version that has a library, and shows it beside what stands by then.</summary>
    private async Task AskAsync(ProjectMissingNative missing)
    {
        if (await packages.NativeVersionAsync(missing) is not null)
        {
            UiThread.Post(() => Take([.. Now.Select(shown => shown with { Newer = packages.KnownNativeVersion(shown.Missing) })]));
        }
    }

    /// <summary>Where a project's file names the package, or the first that brings it in; null where it names neither, or does
    /// not read.</summary>
    private static TextPosition? Placed(ProjectMissingNative missing)
    {
        try
        {
            return FileText.Load(missing.Project.Path) is { } file && MSBuildDocument.ReferenceOf(XmlTree.Parse(file.Text), missing) is { } range
                ? TextSnapshot.From(file.Text).GetPosition(range.Start) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    protected override bool Same(IReadOnlyList<ShownMissingNative> one, IReadOnlyList<ShownMissingNative> other) =>
        one.Select(Key).SequenceEqual(other.Select(Key));

    private static (string, string, TextPosition?) Key(ShownMissingNative shown) => (shown.Missing.Project.Path, shown.Said.English, shown.At);
}
