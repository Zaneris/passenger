using System.Globalization;
using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What a publish does, as the Publish dialog shows it and a profile keeps it: the configuration, the target
/// framework (a multi-targeted project's), the runtime (none for a portable app), framework-dependent or self-contained, the
/// SDK's single-file, ReadyToRun and trimming, the output folder as the profile names it (null while it is MSBuild's own
/// default, which the profile then leaves to MSBuild), and a container profile's image or what ClickOnce installs (each null
/// for any other's).</summary>
public sealed record PublishOptions(
    string Configuration,
    string? Framework,
    string? Runtime,
    bool SelfContained,
    bool SingleFile,
    bool ReadyToRun,
    bool Trimmed,
    string? Folder,
    ContainerImage? Image = null,
    ClickOnceApp? ClickOnce = null);

/// <summary>What an older project's profile has ClickOnce install: its version, which an installed app is updated to where it is
/// higher than its own, and the certificate file that signs it as the profile or project names it; null where it names none.</summary>
public sealed record ClickOnceApp(string Version, string? KeyFile)
{
    /// <summary>Whether the version's last number counts by itself (written "1.0.0.*"), one higher after each publish, so that
    /// each reaches those who have the one before.</summary>
    public bool Counts { get; init; }

    /// <summary>Whether a version is one ClickOnce takes: four numbers, each up to 65535.</summary>
    public static bool Takes(string version) => version.Split('.') is { Length: 4 } parts && parts.All(p => ushort.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _));
}

/// <summary>A container profile's image as its profile names it: its repository and tag, several tags between semicolons
/// (empty where it leaves them to the SDK: the assembly's name, latest), the registry it is pushed to (null for the engine
/// on this machine), and the runtime it is made for, several for an image of more than one platform (empty: the SDK's own).</summary>
public sealed record ContainerImage(string Repository, string Tag, string? Registry, string Runtimes = "")
{
    /// <summary>Why a platform named can't be made here, null where each can: the SDK builds and pushes an image of Linux or
    /// Windows alike, but one of Windows goes into no engine here, which runs Linux containers.</summary>
    public Words? WhyNotPlatform()
    {
        string[] platforms = Runtimes.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (platforms.FirstOrDefault(r => !r.StartsWith("linux-", StringComparison.Ordinal) && !r.StartsWith("win-", StringComparison.Ordinal)) is { } other)
        {
            return LaunchWords.NoContainerPlatform(other);
        }
        return Registry is null && platforms.FirstOrDefault(r => r.StartsWith("win-", StringComparison.Ordinal)) is { } windows
            ? LaunchWords.WindowsImagePushedOnly(windows)
            : null;
    }
}

/// <summary>What a profile's evaluation and the Publish dialog's options make of each other, from their values alone.</summary>
public static partial class PublishProfiles
{
    /// <summary>The runtimes offered beside the project's own: this machine's, then the systems .NET runs on.</summary>
    public static IReadOnlyList<string> CommonRuntimes { get; } =
        [RuntimeInformation.RuntimeIdentifier, "win-x64", "win-arm64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64", "linux-musl-x64", "linux-musl-arm64"];

    /// <summary>Those of them a project's app runs on: of a Windows Forms app with the package it runs with elsewhere, the systems that serves, and of any other for Windows' desktop, Windows' own.</summary>
    public static IReadOnlyList<string> RuntimesOf(ProjectModel project) =>
        project.HasFormsPackage ? [.. CommonRuntimes.Where(runtime => !runtime.Contains("-musl-", StringComparison.Ordinal))]
            : project.Evaluated?.Dependencies is { Count: > 0 } each && each.All(d => FrameworkNames.UsesWpf(d.FrameworkReferences) || FrameworkNames.UsesWindowsForms(d.FrameworkReferences))
                ? [.. CommonRuntimes.Where(runtime => runtime.StartsWith("win-", StringComparison.Ordinal))] : CommonRuntimes;

    /// <summary>The method a profile that publishes the project's container image names (the SDK's DefaultContainer's).</summary>
    public const string ContainerMethod = "Container";

    /// <summary>The method a profile names that publishes an app for ClickOnce to install, as Visual Studio writes it.</summary>
    public const string ClickOnceMethod = "ClickOnce";

    /// <summary>Whether a profile's file publishes by a method, its WebPublishMethod asked first.</summary>
    private static bool MethodIs(IReadOnlyDictionary<string, string> raw, string method) =>
        string.Equals(raw.GetValueOrDefault(MSBuildNames.WebPublishMethod) ?? raw.GetValueOrDefault(MSBuildNames.PublishProtocol), method, StringComparison.OrdinalIgnoreCase);

    /// <summary>The version ClickOnce gives what a project publishes: its ApplicationVersion, whose last number is its
    /// ApplicationRevision where it is written as "*".</summary>
    private static string VersionOf(IReadOnlyDictionary<string, string> evaluated) =>
        Given(evaluated.GetValueOrDefault(MSBuildNames.ApplicationVersion))?.Replace("*", Given(evaluated.GetValueOrDefault(MSBuildNames.ApplicationRevision)) ?? "0", StringComparison.Ordinal) ?? "1.0.0.0";

    /// <summary>The number a version that counts by itself is published as; null for one that doesn't.</summary>
    internal static int? CountOf(IReadOnlyDictionary<string, string> evaluated) => Given(evaluated.GetValueOrDefault(MSBuildNames.ApplicationVersion))?.EndsWith('*') != true ? null
        : int.TryParse(evaluated.GetValueOrDefault(MSBuildNames.ApplicationRevision), NumberStyles.None, CultureInfo.InvariantCulture, out int revision) ? revision : 0;

    /// <summary>Whether a folder has a version of an app that ClickOnce installs from it: what is installed updates to a higher
    /// one alone.</summary>
    internal static bool HasVersion(string folder, IReadOnlyDictionary<string, string> evaluated, string version) =>
        Given(evaluated.GetValueOrDefault(MSBuildNames.AssemblyName)) is { } app && Directory.Exists(System.IO.Path.Combine(folder, "Application Files", $"{app}_{version.Replace('.', '_')}"));

    internal static bool HasVersion(string folder, IReadOnlyDictionary<string, string> evaluated) => HasVersion(folder, evaluated, VersionOf(evaluated));

    /// <summary>The configurations a project declares, as its build configurations are offered: the SDK's Debug and Release
    /// where its evaluation is not in.</summary>
    public static IReadOnlyList<string> DeclaredConfigurations(ProjectModel project) =>
        [.. BuildConfigurations.Declared([(project.Property(CarriedProperties.Configurations), null)]).Select(c => c.Configuration)];

    /// <summary>The configuration a publish takes unless told another: Release, else the one named for release (Godot's
    /// ExportRelease), else the first declared.</summary>
    public static string ReleaseOf(IReadOnlyList<string> declared) =>
        declared.FirstOrDefault(c => c.Equals("Release", StringComparison.OrdinalIgnoreCase))
        ?? declared.FirstOrDefault(c => c.Contains("Release", StringComparison.OrdinalIgnoreCase)) ?? declared.FirstOrDefault() ?? "Release";

    /// <summary>What a profile's evaluation makes of the dialog's options: its configuration (one it sets itself, else Release,
    /// as dotnet publish takes), framework, runtime, deployment and the SDK's options; the folder is what the file names, an
    /// <paramref name="older"/> project's by <see cref="FolderNamedBy"/>.</summary>
    public static PublishOptions Options(IReadOnlyDictionary<string, string> evaluated, IReadOnlyDictionary<string, string> raw, string? framework, bool older = false)
    {
        string configuration = raw.ContainsKey(MSBuildNames.Configuration) ? evaluated.GetValueOrDefault(MSBuildNames.Configuration) ?? "Release"
            : evaluated.GetValueOrDefault(MSBuildNames.LastUsedBuildConfiguration) ?? "Release";
        string? runtime = evaluated.GetValueOrDefault(MSBuildNames.RuntimeIdentifier);
        bool selfContained = True(evaluated, MSBuildNames.SelfContained) && runtime is not null;
        ClickOnceApp? clickOnce = older && (raw.Count == 0 || MethodIs(raw, ClickOnceMethod))
            ? new ClickOnceApp(VersionOf(evaluated), True(evaluated, MSBuildNames.SignManifests) ? Given(evaluated.GetValueOrDefault(MSBuildNames.ManifestKeyFile)) : null) { Counts = CountOf(evaluated) is not null } : null;
        string? folder = raw.GetValueOrDefault(FolderNamedBy(raw, older, clickOnce is not null));
        ContainerImage? image = MethodIs(raw, ContainerMethod)
            ? new ContainerImage(evaluated.GetValueOrDefault(CarriedProperties.ContainerRepository) ?? string.Empty,
                Given(evaluated.GetValueOrDefault(MSBuildNames.ContainerImageTags)) ?? evaluated.GetValueOrDefault(MSBuildNames.ContainerImageTag) ?? string.Empty,
                evaluated.GetValueOrDefault(MSBuildNames.ContainerRegistry) is { Length: > 0 } registry ? registry : null,
                Given(evaluated.GetValueOrDefault(MSBuildNames.ContainerRuntimeIdentifiers)) ?? evaluated.GetValueOrDefault(MSBuildNames.ContainerRuntimeIdentifier) ?? string.Empty)
            : null;
        return new PublishOptions(configuration, framework, runtime, selfContained, True(evaluated, MSBuildNames.PublishSingleFile) && runtime is not null,
            True(evaluated, MSBuildNames.PublishReadyToRun) && runtime is not null, True(evaluated, MSBuildNames.PublishTrimmed) && selfContained, image is null ? folder : null, image, clickOnce);
    }

    /// <summary>The property a profile names its folder by: PublishDir, but PublishUrl in one of a project from before the SDK, as
    /// Visual Studio writes and publishes by it there, where the file has no PublishDir of its own and isn't ClickOnce's, whose
    /// PublishUrl is where its app is installed from.</summary>
    private static string FolderNamedBy(IReadOnlyDictionary<string, string> raw, bool older, bool clickOnce) => older && !clickOnce && !raw.ContainsKey(MSBuildNames.PublishDir) ? MSBuildNames.PublishUrl : MSBuildNames.PublishDir;

    private static string? Given(string? value) => value?.Trim() is { Length: > 0 } given ? given : null;

    private static bool True(IReadOnlyDictionary<string, string> values, string name) =>
        string.Equals(values.GetValueOrDefault(name), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>A version's first three numbers, and its last.</summary>
    private static (string First, string Last) Parted(string version) => version.LastIndexOf('.') is > 0 and int at ? (version[..at], version[(at + 1)..]) : (version, "0");

    /// <summary>What a profile is changed by: its configuration always, SelfContained wherever a runtime is chosen (left out, the
    /// SDK publishes a single file self-contained), and each other property the dialog shows where the file sets it already or
    /// the option differs from what the profile (or, for a new one, the project) made of it. Only a multi-targeted project's
    /// framework is named. A new one names its folder target, or the SDK's Container method; an <paramref name="older"/>
    /// project's is written as Visual Studio writes it, with none of the SDK's.</summary>
    public static IReadOnlyList<(string Name, string? Value)> Properties(PublishOptions options, PublishOptions? before, IReadOnlyDictionary<string, string> raw,
        bool multiTargeted, bool fresh, bool older = false)
    {
        if (older)
        {
            List<(string, string?)> own = [(MSBuildNames.LastUsedBuildConfiguration, options.Configuration)];
            if (raw.ContainsKey(MSBuildNames.Configuration))
            {
                own.Add((MSBuildNames.Configuration, options.Configuration));
            }
            if (options.Folder is { Length: > 0 } named)
            {
                own.Add((FolderNamedBy(raw, older, options.ClickOnce is not null), named));
            }
            if (options.ClickOnce is { } app)
            {
                if (app.Counts)
                {
                    // Still written as counting, as Visual Studio writes it, its number apart.
                    (string first, string last) = Parted(app.Version);
                    (string? firstBefore, string? lastBefore) = before?.ClickOnce is { } had ? Parted(had.Version) : default;
                    if (raw.ContainsKey(MSBuildNames.ApplicationVersion) || first != firstBefore)
                    {
                        own.Add((MSBuildNames.ApplicationVersion, $"{first}.%2a"));
                    }
                    if (raw.ContainsKey(MSBuildNames.ApplicationRevision) || last != lastBefore)
                    {
                        own.Add((MSBuildNames.ApplicationRevision, last));
                    }
                }
                else if (raw.ContainsKey(MSBuildNames.ApplicationVersion) || app.Version != before?.ClickOnce?.Version)
                {
                    own.Add((MSBuildNames.ApplicationVersion, app.Version));
                }
                if (app.KeyFile is { } key && (raw.ContainsKey(MSBuildNames.ManifestKeyFile) || key != before?.ClickOnce?.KeyFile))
                {
                    own.AddRange([(MSBuildNames.SignManifests, "true"), (MSBuildNames.ManifestKeyFile, key)]);
                }
                return fresh ? [.. own, (MSBuildNames.PublishProtocol, ClickOnceMethod)] : own;
            }
            return fresh ? [.. own, (MSBuildNames.WebPublishMethod, "FileSystem")] : own;
        }
        List<(string, string?)> set = [(MSBuildNames.Configuration, options.Configuration)];
        if (raw.ContainsKey(MSBuildNames.LastUsedBuildConfiguration))
        {
            set.Add((MSBuildNames.LastUsedBuildConfiguration, options.Configuration));
        }
        if (multiTargeted)
        {
            Changed(MSBuildNames.TargetFramework, options.Framework, before?.Framework);
        }
        bool runtime = options.Runtime is not null;
        Changed(MSBuildNames.RuntimeIdentifier, options.Runtime, before?.Runtime);
        string selfContained = Word(options.SelfContained && runtime);
        if (runtime)
        {
            set.Add((MSBuildNames.SelfContained, selfContained));
        }
        else
        {
            Changed(MSBuildNames.SelfContained, selfContained, Word(before?.SelfContained == true));
        }
        if (raw.ContainsKey(MSBuildNames.PublishSelfContained))
        {
            set.Add((MSBuildNames.PublishSelfContained, selfContained));
        }
        Changed(MSBuildNames.PublishSingleFile, Word(options.SingleFile && runtime), Word(before?.SingleFile == true));
        Changed(MSBuildNames.PublishReadyToRun, Word(options.ReadyToRun && runtime), Word(before?.ReadyToRun == true));
        Changed(MSBuildNames.PublishTrimmed, Word(options.Trimmed && options.SelfContained && runtime), Word(before?.Trimmed == true));
        if (options.Folder is { Length: > 0 } folder)
        {
            Changed(MSBuildNames.PublishDir, folder, before?.Folder);
        }
        if (options.Image is { } image)
        {
            Changed(CarriedProperties.ContainerRepository, Given(image.Repository), Given(before?.Image?.Repository));
            Either(MSBuildNames.ContainerImageTag, MSBuildNames.ContainerImageTags, Given(image.Tag), Given(before?.Image?.Tag));
            Changed(MSBuildNames.ContainerRegistry, Given(image.Registry), Given(before?.Image?.Registry));
            Either(MSBuildNames.ContainerRuntimeIdentifier, MSBuildNames.ContainerRuntimeIdentifiers, Given(image.Runtimes), Given(before?.Image?.Runtimes));
            // An image of several platforms is restored for each: the restore reads RuntimeIdentifiers, never the container's.
            Changed(MSBuildNames.RuntimeIdentifiers, Several(image.Runtimes), Several(before?.Image?.Runtimes));
        }
        if (fresh && options.Image is not null)
        {
            set.Add((MSBuildNames.WebPublishMethod, ContainerMethod));
        }
        else if (fresh)
        {
            set.Add((MSBuildNames.PublishProtocol, "FileSystem"));
            set.Add((MSBuildNames.PublishTargetId, "Folder"));
        }
        return set;

        static string? Several(string? value) => Given(value) is { } given && given.Contains(';', StringComparison.Ordinal) ? given : null;

        // One value in the property of one, several between semicolons in the property of several, the other taken out.
        void Either(string one, string several, string? value, string? was)
        {
            bool many = value?.Contains(';', StringComparison.Ordinal) == true;
            bool wasMany = was?.Contains(';', StringComparison.Ordinal) == true;
            Changed(one, many ? null : value, wasMany ? null : was);
            Changed(several, many ? value : null, wasMany ? was : null);
        }

        void Changed(string name, string? value, string? was)
        {
            if (raw.ContainsKey(name) || !string.Equals(value, was, StringComparison.OrdinalIgnoreCase))
            {
                // None where the project sets one (its own RuntimeIdentifier) is said as empty, which takes it away.
                set.Add((name, value ?? (raw.ContainsKey(name) ? null : string.Empty)));
            }
        }

        static string Word(bool value) => value ? "true" : "false";
    }
}
