using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Run;

/// <summary>A project's properties as MSBuild evaluated them for a publish: the values asked for that have one, or why the
/// project could not be evaluated (MSBuild's own words, or why its host could not ask).</summary>
public sealed record PublishProperties(IReadOnlyDictionary<string, string> Values, Words? Problem);

/// <summary>A publish profile of a project: its name, its .pubxml and, for one that publishes elsewhere than to a folder
/// (Web Deploy, FTP, Azure: its WebPublishMethod), that method, which Passenger does not publish by yet, or that the file does
/// not read; one whose method is Container publishes the project's image (<see cref="Container"/>).</summary>
public sealed record PublishProfileFile(string Name, string Path, Words? Remote, bool Container = false)
{
    /// <summary>Whether its method is ClickOnce, which publishes a project from before the SDK alone.</summary>
    public bool ClickOnce { get; init; }

    /// <summary>Why it can't publish such a project (<paramref name="older"/>), or any other, here; null where it can.</summary>
    public Words? WhyNot(bool older) => older && ClickOnce ? OperatingSystem.IsWindows() ? null : LaunchWords.ClickOnceOnWindows
        : Remote is { } method ? LaunchWords.ProfilePublishesBy(Name, method) : null;
}

/// <summary>What a publish makes: the app in a folder, its container image (the SDK's PublishContainer, into the engine on
/// this machine or pushed to a registry), an AppHost's files through Aspire's own publishers (Docker Compose's and the
/// rest its code adds), or a folder ClickOnce installs an older project's app from.</summary>
public enum PublishKind
{
    Folder,
    Container,
    AppHost,
    ClickOnce,
}

/// <summary>A publish to run: the project, the profile it publishes with (none for MSBuild's defaults), the configuration and
/// the framework given on the command line (the SDK takes neither from a profile: the CLI's PublishRelease chooses Release,
/// and a multi-targeted project's outer build never reads it), each the profile's own when null, and the folder it lands
/// in, as MSBuild resolved it.</summary>
public sealed record PublishRequest(string Project, string? Profile, string? Configuration = null, string? Framework = null)
{
    /// <summary>The SDK's own container profile, which every project that publishes has with no file of its own.</summary>
    public const string SdkContainerProfile = "DefaultContainer";

    /// <summary>The folder the publish puts the app in, resolved before it starts (an AppHost's, the one its files land in);
    /// null until then.</summary>
    public string? Folder { get; init; }

    /// <summary>Whether the project is of the format from before the SDK, published by Passenger's own targets.</summary>
    public bool Older { get; init; }

    /// <summary>Whether an older project's profile asks for what is in the folder to be deleted (DeleteExistingFiles), which takes
    /// away what an earlier publish put there alone (<see cref="PublishedFolder"/>).</summary>
    public bool Clears { get; init; }

    /// <summary>What signs a ClickOnce publish, once resolved; null for any other.</summary>
    public ClickOnceSigning? Signing { get; init; }

    /// <summary>The profile's file of a ClickOnce publish whose version counts by itself, and the number it is published as, once
    /// resolved; null for any other.</summary>
    public (string File, int Number)? Counted { get; init; }

    /// <summary>What it makes, the profile's (or the AppHost's) once resolved.</summary>
    public PublishKind Kind { get; init; }

    /// <summary>The system an app published with native AOT into a folder is made for ("win-x64"), once resolved; null for any other publish.</summary>
    public string? AotFor { get; init; }

    /// <summary>What the Build window says as it begins, beside what is known of the project.</summary>
    public IReadOnlyList<Words> Told { get; init; } = [];

    /// <summary>Whether its profile is the SDK's own container profile with no file in the project, which the command then
    /// leaves out: its container target is all that profile gives, and the SDK warns of a profile it cannot find.</summary>
    public bool BuiltInProfile { get; init; }

    /// <summary>A container publish's image as the SDK names it ("web:latest"), once resolved.</summary>
    public string? Image { get; init; }

    /// <summary>The registry a container publish pushes its image to; null for the engine on this machine.</summary>
    public string? Registry { get; init; }

    /// <summary>The engine on this machine a container publish loads its image into, as the SDK names it
    /// (<see cref="EngineState.LocalRegistry"/>), once asked; null before, and for a push to a registry.</summary>
    public string? LocalRegistry { get; init; }

    /// <summary>Where an AppHost's publishers write, which Passenger then lands in <see cref="Folder"/>.</summary>
    public string? Staging { get; init; }

    /// <summary>The step of an AppHost's pipeline it runs, with those it runs after: publish, or a deploy step it declares.</summary>
    public string Step { get; init; } = Aspire.AppHostPipeline.Publish;

    /// <summary>What an AppHost's step needs of this machine, its logins looked for again as it starts.</summary>
    public Aspire.DeployNeeds Needs { get; init; }

    /// <summary>Whether it runs an AppHost's deploy step rather than its publish.</summary>
    public bool Deploys => Kind == PublishKind.AppHost && Step != Aspire.AppHostPipeline.Publish;

    /// <summary>What the publish's dotnet is given beside Passenger's own environment: the engine's CLI first on PATH.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>What an AppHost's dotnet run is given for the build configuration chosen (<see cref="WorkspaceModel.ConfigurationArgumentsFor"/>),
    /// so its steps run on the build its runs make; none for the one MSBuild takes.</summary>
    public IReadOnlyList<string> Configured { get; init; } = [];

    public string Name => System.IO.Path.GetFileNameWithoutExtension(Project);

    /// <summary>What tells its project apart from another of its name (<see cref="ProjectModel.Apart"/>), as it is published.</summary>
    public string? Apart { get; init; }

    /// <summary>Its project as words name it alone.</summary>
    public string Called => Apart is null ? Name : $"{Name} ({Apart})";

    /// <summary>How the publish is named in the status bar and the Build window: "Hello (FolderProfile)", an AppHost's deploy
    /// step "Hello.AppHost (deploy)".</summary>
    public string Shown => Profile is not null ? $"{Called} ({Profile})" : Deploys ? $"{Called} ({Step})" : Called;

    /// <summary>The dotnet publish command line: the same as a person types to publish with the profile, ending as a build's
    /// does (<see cref="BuildOutput.Tail"/>), Windows targeting given where the project host gave it.</summary>
    public IReadOnlyList<string> Arguments(bool windowsTargeting) => Kind == PublishKind.AppHost
        ? ["run", "--project", Project, "--no-launch-profile", .. Configured, .. windowsTargeting ? (string[])[PropertySwitch.Of(MSBuildNames.EnableWindowsTargeting, "true")] : [], "--",
            .. Aspire.AppHostPipeline.RunArguments(Step, Staging ?? Folder ?? string.Empty)]
        : ["publish", Project, .. Command(), .. BuildOutput.Tail(windowsTargeting)];

    /// <summary>What follows dotnet publish and the project: its configuration, framework and profile, and a container
    /// profile's target, which the SDK runs from its profile only in a web project.</summary>
    public IReadOnlyList<string> Command()
    {
        List<string> arguments = ["-c", Configuration ?? "Release"];
        if (Framework is not null)
        {
            arguments.AddRange(["-f", Framework]);
        }
        if (Profile is not null && !BuiltInProfile)
        {
            arguments.Add(PropertySwitch.Of(MSBuildNames.PublishProfile, Profile));
        }
        if (Kind == PublishKind.Container)
        {
            arguments.Add($"-t:{MSBuildNames.PublishContainer}");
            if (LocalRegistry is { } engine)
            {
                arguments.Add(PropertySwitch.Of(MSBuildNames.LocalRegistry, engine));
            }
        }
        return arguments;
    }
}

/// <summary>A project's publish profiles, the SDK's own .pubxml files under Properties/PublishProfiles (the folder the SDK
/// imports PublishProfile from), read and written as MSBuild reads them: their values are always MSBuild's evaluation of
/// the project with the profile (through the project host), never the file's text read here, so a path or a condition in
/// one resolves as the publish resolves it.</summary>
public static partial class PublishProfiles
{
    /// <summary>What a profile's or a project's evaluation is asked for.</summary>
    private static readonly string[] Names =
    [
        MSBuildNames.Configuration, MSBuildNames.LastUsedBuildConfiguration, MSBuildNames.TargetFramework, MSBuildNames.TargetFrameworks,
        MSBuildNames.RuntimeIdentifier, MSBuildNames.RuntimeIdentifiers, MSBuildNames.SelfContained, MSBuildNames.PublishSingleFile,
        MSBuildNames.PublishReadyToRun, MSBuildNames.PublishTrimmed, MSBuildNames.PublishAot, MSBuildNames.PublishDir, MSBuildNames.PublishUrl,
        MSBuildNames.WebPublishMethod, CarriedProperties.PublishProfileRootFolder, MSBuildNames.NETCoreSdkRuntimeIdentifier,
        CarriedProperties.ContainerRepository, MSBuildNames.ContainerImageTag, MSBuildNames.ContainerRegistry, MSBuildNames.AssemblyName,
        MSBuildNames.ContainerImageTags, MSBuildNames.ContainerRuntimeIdentifier, MSBuildNames.ContainerRuntimeIdentifiers,
        MSBuildNames.DeleteExistingFiles, MSBuildNames.SignManifests, MSBuildNames.ManifestKeyFile, MSBuildNames.ManifestCertificateThumbprint,
        MSBuildNames.ApplicationVersion, MSBuildNames.ApplicationRevision,
    ];

    /// <summary>What a profile's file names a folder publish by: Visual Studio's WebPublishMethod or PublishProtocol, or none.</summary>
    private static readonly string[] Methods = [MSBuildNames.WebPublishMethod, MSBuildNames.PublishProtocol, MSBuildNames.PublishProvider];

    /// <summary>The runtime identifier of the image the SDK makes where a publish names none: Linux on this machine's processor.</summary>
    public static string ImageRuntime { get; } = $"linux-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";

    /// <summary>The name a new profile is offered: FolderProfile (ContainerProfile for an image, ClickOnceProfile for ClickOnce), as
    /// the SDK's profiles are commonly named, with a number after it while one of that name is there.</summary>
    public static string NewName(IReadOnlyCollection<PublishProfileFile> existing, PublishKind kind = PublishKind.Folder)
    {
        string stem = kind switch
        {
            PublishKind.Container => "ContainerProfile",
            PublishKind.ClickOnce => "ClickOnceProfile",
            _ => "FolderProfile",
        };
        for (int number = 0; ; number++)
        {
            string name = number == 0 ? stem : string.Create(CultureInfo.InvariantCulture, $"{stem}{number}");
            if (!existing.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return name;
            }
        }
    }

    /// <summary>Why a project is not offered to publish, as Publish… greys it: a test project, a library that does not ask to
    /// be published, one that says IsPublishable false, a Windows desktop app off Windows, or one not read yet or that did
    /// not evaluate; null when it is.</summary>
    public static Words? WhyNot(ProjectModel project)
    {
        string name = project.Apart is null ? System.IO.Path.GetFileNameWithoutExtension(project.Path) : project.Shown;
        if (!project.Exists)
        {
            return LaunchWords.PublishNotOnDisk(name);
        }
        if (project.Problem is { } problem)
        {
            return LaunchWords.PublishDidNotLoad(name, problem);
        }
        if (!project.IsEvaluated)
        {
            return LaunchWords.PublishStillRead(name);
        }
        if (project.IsTestProject)
        {
            return LaunchWords.PublishTestProject(name);
        }
        string? publishable = project.Property(CarriedProperties.IsPublishable);
        if (string.Equals(publishable, "false", StringComparison.OrdinalIgnoreCase))
        {
            return LaunchWords.PublishNotPublishable(name);
        }
        if (!project.IsRunnable && !string.Equals(project.OwnProperty(CarriedProperties.IsPublishable), "true", StringComparison.OrdinalIgnoreCase))
        {
            return LaunchWords.PublishLibrary(name);
        }
        if (project.WindowsOnly is [(_, string desktop), ..])
        {
            return LaunchWords.PublishWindowsOnly(name, desktop);
        }
        if (project.LacksFormsPackage())
        {
            return ProjectWords.FormsLacksPackage(FormsPackage.Id);
        }
        return null;
    }

    /// <summary>The folder the SDK imports a project's profiles from: Properties/PublishProfiles, or under its own
    /// AppDesignerFolder, as evaluated.</summary>
    public static string Folder(string project, IReadOnlyDictionary<string, string>? evaluated) =>
        FolderAt(project, evaluated?.GetValueOrDefault(CarriedProperties.PublishProfileRootFolder));

    /// <summary>The folder the SDK imports a project's profiles from, as its own evaluation found it (<see
    /// cref="Folder(string, IReadOnlyDictionary{string, string}?)"/>); Properties/PublishProfiles until it is evaluated.</summary>
    public static string Folder(ProjectModel project) => FolderAt(project.Path, project.Property(CarriedProperties.PublishProfileRootFolder));

    private static string FolderAt(string project, string? root) => root is { Length: > 0 }
        ? System.IO.Path.GetFullPath(Slashed(root), System.IO.Path.GetDirectoryName(project)!)
        : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(project)!, "Properties", "PublishProfiles");

    /// <summary>The profiles in that folder, by name: each a .pubxml, with the method of one that publishes elsewhere.</summary>
    public static IReadOnlyList<PublishProfileFile> Find(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }
        List<PublishProfileFile> found = [];
        foreach (string path in Directory.EnumerateFiles(folder, "*.pubxml").Order(StringComparer.OrdinalIgnoreCase))
        {
            string? remote = null;
            bool container = false;
            bool clickOnce = false;
            bool unread = false;
            try
            {
                IReadOnlyDictionary<string, string> raw = PubXml.Read(File.ReadAllText(path));
                remote = Methods.Select(raw.GetValueOrDefault).FirstOrDefault(m => m is { Length: > 0 } && !string.Equals(m, "FileSystem", StringComparison.OrdinalIgnoreCase));
                container = string.Equals(remote, ContainerMethod, StringComparison.OrdinalIgnoreCase);
                remote = container ? null : remote;
                clickOnce = string.Equals(remote, ClickOnceMethod, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception error) when (error is XmlException or IOException or UnauthorizedAccessException)
            {
                unread = true;
            }
            found.Add(new PublishProfileFile(System.IO.Path.GetFileNameWithoutExtension(path), PathNames.Canonical(path), unread ? LaunchWords.ProfileFileUnread : remote, container) { ClickOnce = clickOnce });
        }
        return found;
    }

    /// <summary>The global properties a publish gives a project's evaluation: the solution's, Windows targeting where the host
    /// gave it, dotnet publish's own, and the profile, configuration, framework and runtime asked for.</summary>
    public static Dictionary<string, string> Globals(WorkspaceModel? workspace, ProjectModel project, string? profile, string? configuration, string? framework,
        string? runtime = null)
    {
        Dictionary<string, string> globals = ProjectModels.Properties(workspace, project);
        // A publish names its configuration alone, as its command line does: the platform is the project's own.
        globals.Remove(MSBuildNames.Platform);
        globals[MSBuildNames.IsPublishing] = "true";
        if (profile is not null)
        {
            globals[MSBuildNames.PublishProfile] = profile;
        }
        if (configuration is not null)
        {
            globals[MSBuildNames.Configuration] = configuration;
        }
        if (framework is not null)
        {
            globals[MSBuildNames.TargetFramework] = framework;
        }
        if (runtime is not null)
        {
            globals[MSBuildNames.RuntimeIdentifier] = runtime;
        }
        return globals;
    }

    /// <summary>The project evaluated with these global properties, as the project host's MSBuild sees it: the values asked
    /// for that have one, or why it could not be.</summary>
    public static async Task<PublishProperties> EvaluateAsync(string folder, string project, IReadOnlyDictionary<string, string> globals, CancellationToken cancel)
    {
        try
        {
            ProjectHost host = await ProjectHosts.ForAsync(folder, cancel);
            PropertiesAnswer answer = await host.PropertiesAsync(project, globals, Names, cancel);
            return new PublishProperties(answer.Values, answer.Problem);
        }
        catch (ProjectHostFailed failed)
        {
            return new PublishProperties(new Dictionary<string, string>(), LaunchWords.MSBuildUnread(failed.Why));
        }
    }

    /// <summary>A publish worked out as MSBuild sees it: the configuration and framework the profile names (Release when it
    /// names none, as dotnet publish takes; the framework a multi-targeted project runs when it names none), the folder it
    /// lands in, and a container profile's image and registry (the SDK's DefaultContainer one with no file of its own); or
    /// why it cannot be (no such profile, a project or profile that does not read).</summary>
    public static async Task<(PublishRequest? Resolved, Words? Problem)> ResolveAsync(string open, WorkspaceModel? workspace, ProjectModel project,
        PublishRequest request, CancellationToken cancel)
    {
        bool multi = project.TargetFrameworks.Count > 1;
        string? framework = request.Framework;
        try
        {
            if (multi && framework is null && request.Profile is { } named && File.Exists(Path(project.Path, null, named)))
            {
                // The outer build of a multi-targeted project never imports the profile: its framework is read from the file.
                framework = PubXml.Read(File.ReadAllText(Path(project.Path, null, named))).GetValueOrDefault(MSBuildNames.TargetFramework);
            }
            framework = multi ? framework is { Length: > 0 } ? framework : project.RunFramework : null;
            PublishProperties read = await EvaluateAsync(open, project.Path, Globals(workspace, project, request.Profile, request.Configuration, framework), cancel);
            if (read.Problem is { } problem)
            {
                return (null, LaunchWords.PublishUnread(request.Called, problem));
            }
            string? configuration = request.Configuration;
            PublishKind kind = PublishKind.Folder;
            bool builtIn = false;
            if (request.Profile is { } profile)
            {
                string file = Path(project.Path, read.Values, profile);
                IReadOnlyDictionary<string, string> raw;
                if (File.Exists(file))
                {
                    raw = PubXml.Read(await File.ReadAllTextAsync(file, cancel));
                }
                else if (string.Equals(profile, PublishRequest.SdkContainerProfile, StringComparison.OrdinalIgnoreCase))
                {
                    raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [MSBuildNames.WebPublishMethod] = ContainerMethod };
                    builtIn = true;
                }
                else
                {
                    return (null, LaunchWords.PublishProfileGone(request.Called, profile, file));
                }
                kind = MethodIs(raw, ContainerMethod) ? PublishKind.Container
                    : project.Evaluated?.IsClassic == true && MethodIs(raw, ClickOnceMethod) ? PublishKind.ClickOnce : PublishKind.Folder;
                configuration ??= raw.ContainsKey(MSBuildNames.Configuration) ? read.Values.GetValueOrDefault(MSBuildNames.Configuration)
                    : raw.GetValueOrDefault(MSBuildNames.LastUsedBuildConfiguration) is { Length: > 0 } last ? last : null;
            }
            configuration ??= PublishProfiles.ReleaseOf(PublishProfiles.DeclaredConfigurations(project));
            if (!string.Equals(read.Values.GetValueOrDefault(MSBuildNames.Configuration), configuration, StringComparison.OrdinalIgnoreCase))
            {
                read = await EvaluateAsync(open, project.Path, Globals(workspace, project, request.Profile, configuration, framework), cancel);
            }
            // Off the window's thread, as the folder may be a share that is away.
            bool there = kind == PublishKind.ClickOnce && FolderOf(project.Path, read.Values) is { } landing && read.Values is var values
                && await BackgroundWork.Run(() => HasVersion(landing, values), cancel).WaitAsync(cancel);
            return (request with
            {
                Configuration = configuration,
                Framework = framework,
                Folder = FolderOf(project.Path, read.Values),
                Older = project.Evaluated?.IsClassic == true,
                Clears = project.Evaluated?.IsClassic == true && Clears(read.Values),
                Kind = kind,
                AotFor = kind == PublishKind.Folder && string.Equals(read.Values.GetValueOrDefault(MSBuildNames.PublishAot), "true", StringComparison.OrdinalIgnoreCase)
                    ? read.Values.GetValueOrDefault(MSBuildNames.RuntimeIdentifier) is { Length: > 0 } system ? system : read.Values.GetValueOrDefault(MSBuildNames.NETCoreSdkRuntimeIdentifier) : null,
                Signing = kind == PublishKind.ClickOnce ? ClickOnceSigning.Of(project.Path, read.Values) : null,
                Counted = kind == PublishKind.ClickOnce && request.Profile is { } counting && CountOf(read.Values) is { } number ? (Path(project.Path, read.Values, counting), number) : null,
                // Of this publish alone: Rerun asks with the request last worked out.
                Told = there ? [LaunchWords.ClickOnceVersionThere(VersionOf(read.Values))] : [],
                BuiltInProfile = builtIn,
                Image = kind == PublishKind.Container ? ImageOf(read.Values, request.Name) : null,
                Registry = kind == PublishKind.Container && read.Values.GetValueOrDefault(MSBuildNames.ContainerRegistry) is { Length: > 0 } registry ? registry.Trim() : null,
            }, null);
        }
        catch (Exception error) when (error is XmlException or IOException or UnauthorizedAccessException)
        {
            return (null, LaunchWords.PublishProfileUnread(request.Called, request.Profile ?? string.Empty, RefusedException.Of(error)));
        }
    }

    /// <summary>Whether a profile asks for what is in its folder to be deleted before it is published there.</summary>
    public static bool Clears(IReadOnlyDictionary<string, string> evaluated) =>
        string.Equals(evaluated.GetValueOrDefault(MSBuildNames.DeleteExistingFiles), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>A container publish's image as the SDK names it: its repository (the assembly's name, lower case, where the
    /// project and profile name none) with its tag (latest where they name none), or with each of its several, by commas.</summary>
    public static string ImageOf(IReadOnlyDictionary<string, string> evaluated, string project)
    {
        string repository = evaluated.GetValueOrDefault(CarriedProperties.ContainerRepository) is { Length: > 0 } named ? named.Trim()
            : (evaluated.GetValueOrDefault(MSBuildNames.AssemblyName) is { Length: > 0 } assembly ? assembly : project).ToLowerInvariant().Replace(' ', '-');
        string[] tags = evaluated.GetValueOrDefault(MSBuildNames.ContainerImageTags) is { Length: > 0 } several
            ? several.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [evaluated.GetValueOrDefault(MSBuildNames.ContainerImageTag) is { Length: > 0 } given ? given.Trim() : "latest"];
        return string.Join(", ", tags.Select(tag => $"{repository}:{tag}"));
    }

    /// <summary>Where a profile of a project is, by its name.</summary>
    public static string Path(string project, IReadOnlyDictionary<string, string>? evaluated, string profile) =>
        System.IO.Path.Combine(Folder(project, evaluated), $"{profile}.pubxml");

    /// <summary>The folder a publish puts the app in, from its evaluation: PublishDir, from the project's folder; never a web
    /// profile's PublishUrl, which dotnet publish does not copy to.</summary>
    public static string? FolderOf(string project, IReadOnlyDictionary<string, string> evaluated) =>
        evaluated.GetValueOrDefault(MSBuildNames.PublishDir) is { } named ? Full(project, named) : null;

    /// <summary>Where Visual Studio copies a web profile's app on to after the publish (its FileSystem PublishUrl), which
    /// dotnet publish leaves where it published it; null for any other profile, and where it publishes there itself.</summary>
    public static string? VisualStudioCopy(string project, IReadOnlyDictionary<string, string> evaluated) =>
        string.Equals(evaluated.GetValueOrDefault(MSBuildNames.WebPublishMethod), "FileSystem", StringComparison.OrdinalIgnoreCase)
            && evaluated.GetValueOrDefault(MSBuildNames.PublishUrl) is { Length: > 0 } url && Full(project, url) is var to && !(FolderOf(project, evaluated) is { } lands && PathNames.Same(lands, to)) ? to : null;

    /// <summary>A folder as a profile names it, made a full path from the project's folder, as MSBuild's tasks take it.</summary>
    public static string Full(string project, string named) =>
        System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Slashed(named.Trim()), System.IO.Path.GetDirectoryName(project)!));

    /// <summary>A folder as a new profile names it: from the project's folder when it is inside the open folder (as a
    /// repository's profiles go everywhere it does), else in full; with forward slashes, which every system's MSBuild reads,
    /// and a slash at its end, as PublishDir has.</summary>
    public static string Named(string project, string full, string? open)
    {
        string folder = System.IO.Path.GetDirectoryName(project)!;
        string named = open is not null && PathNames.IsUnder(full, open) || PathNames.Same(full, folder) ? System.IO.Path.GetRelativePath(folder, full) : full;
        named = named.Replace('\\', '/');
        return named.EndsWith('/') ? named : named + "/";
    }

    /// <summary>A path MSBuild wrote with Windows' separators, in this system's.</summary>
    private static string Slashed(string path) => OperatingSystem.IsWindows() ? path : path.Replace('\\', '/');
}

/// <summary>A .pubxml's text, read and changed as a project file is: the properties of its unconditioned property groups by
/// name, and a change that sets or takes out only the properties it names, every other character of the file as it was.</summary>
public static class PubXml
{
    /// <summary>What a new profile's file starts as.</summary>
    public const string Empty = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project>\n  <PropertyGroup>\n  </PropertyGroup>\n</Project>\n";

    /// <summary>The properties its unconditioned property groups set, by name, each as written (the last of a name).</summary>
    public static IReadOnlyDictionary<string, string> Read(string text)
    {
        Dictionary<string, string> found = new(StringComparer.OrdinalIgnoreCase);
        XDocument document = XDocument.Parse(text);
        foreach (XElement property in Groups(document).SelectMany(g => g.Elements()))
        {
            found[property.Name.LocalName] = property.Value.Trim();
        }
        return found;
    }

    /// <summary>The text with each property given set to its value (the last of that name in an unconditioned group
    /// changed in place, else added to the first group, indented as its others are) or, given null, taken out with its
    /// line. An XmlException when the text does not read.</summary>
    public static string Apply(string text, IReadOnlyList<(string Name, string? Value)> properties)
    {
        XDocument document = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
        XElement project = document.Root ?? throw new UnreachableException("The profile has no Project element");
        XNamespace space = project.Name.Namespace;
        XElement? group = Groups(document).FirstOrDefault();
        if (group is null)
        {
            group = new XElement(space + "PropertyGroup", new XText("\n  "));
            project.AddFirst(new XText("\n  "), group);
        }
        foreach ((string name, string? value) in properties)
        {
            XElement? had = Groups(document).SelectMany(g => g.Elements()).LastOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
            if (value is null)
            {
                if (had is not null)
                {
                    if (had.PreviousNode is XText indent && string.IsNullOrWhiteSpace(indent.Value))
                    {
                        indent.Remove();
                    }
                    had.Remove();
                }
                continue;
            }
            if (had is not null)
            {
                if (had.Value != value)
                {
                    had.Value = value;
                }
                continue;
            }
            string indentation = group.Elements().LastOrDefault()?.PreviousNode is XText before && string.IsNullOrWhiteSpace(before.Value)
                ? before.Value
                : group.PreviousNode is XText outer && string.IsNullOrWhiteSpace(outer.Value) ? outer.Value + "  " : "\n    ";
            XElement added = new(space + name, value);
            if (group.Elements().LastOrDefault() is { } last)
            {
                last.AddAfterSelf(new XText(indentation), added);
            }
            else if (group.LastNode is XText closing && string.IsNullOrWhiteSpace(closing.Value))
            {
                closing.AddBeforeSelf(new XText(indentation), added);
            }
            else
            {
                group.Add(new XText(indentation), added, new XText(indentation.Length >= 2 ? indentation[..^2] : "\n"));
            }
        }
        // Its declaration as it was, the rest through a writer that keeps its breaks.
        string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        int start = text.IndexOf("<?xml", StringComparison.Ordinal);
        StringBuilder written = new(document.Declaration is null || start < 0 ? null : text[start..(text.IndexOf("?>", start, StringComparison.Ordinal) + 2)]);
        XmlWriterSettings settings = new() { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Replace, NewLineChars = newline };
        using (XmlWriter writer = XmlWriter.Create(written, settings))
        {
            document.Save(writer);
        }
        return text.EndsWith('\n') && written.Length > 0 && written[^1] != '\n' ? written.Append(newline).ToString() : written.ToString();
    }

    private static IEnumerable<XElement> Groups(XDocument document) =>
        document.Root?.Elements().Where(e => e.Name.LocalName == "PropertyGroup" && e.Attribute("Condition") is null) ?? [];
}

/// <summary>A folder's publishing as it keeps it: the profile each project last published with, by the project's path, the
/// folder each AppHost last published to, the projects that go without the package that links them, the export each Unity project's dialog closed with last, those that last built a
/// Unity or Godot project's game, and the project published last, which Publish Again publishes where none is meant.</summary>
public sealed record PublishState : IStateDocument<PublishState>
{
    [KeptPath]
    public Dictionary<string, string> Profiles { get; init; } = [];

    [KeptPath(Values = true)]
    public Dictionary<string, string> Outputs { get; init; } = [];

    [KeptPath]
    public Dictionary<string, UnityExportKept> Unity { get; init; } = [];

    /// <summary>The export each Unity project's player was last built by.</summary>
    [KeptPath]
    public Dictionary<string, UnityExportKept> UnityBuilt { get; init; } = [];

    /// <summary>The export each Godot project's game was last built by.</summary>
    [KeptPath]
    public Dictionary<string, GodotExportKept> GodotBuilt { get; init; } = [];

    /// <summary>The projects published with native AOT on Windows without the package that links them there, as the person chose.</summary>
    [KeptPath]
    public IReadOnlyList<string> WithoutAotLinker { get; init; } = [];

    [KeptPath]
    public string? Last { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public static IReadOnlyList<string> Sets { get; } = [nameof(WithoutAotLinker)];

    public PublishState Clamped() => this with
    {
        Profiles = (Profiles ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Length: > 0 }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        Outputs = (Outputs ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Length: > 0 }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        WithoutAotLinker = [.. (WithoutAotLinker ?? []).Where(p => p is { Length: > 0 })],
        Unity = Exports(Unity),
        UnityBuilt = Exports(UnityBuilt),
        GodotBuilt = (GodotBuilt ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Preset.Length: > 0 }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
    };

    /// <summary>The state with every path of it that a move of a file or folder took along where it is now.</summary>
    public PublishState Moved(string from, string to)
    {
        return this with
        {
            Profiles = Carried(Profiles, profile => profile),
            Outputs = Carried(Outputs, At),
            Unity = Carried(Unity, export => export with { Folder = At(export.Folder) }),
            UnityBuilt = Carried(UnityBuilt, export => export with { Folder = At(export.Folder) }),
            GodotBuilt = Carried(GodotBuilt, export => export with { Path = export.Path is { } game ? At(game) : null }),
            WithoutAotLinker = [.. WithoutAotLinker.Select(At)],
            Last = Last is { } last ? At(last) : null,
        };

        string At(string path) => PathNames.Moved(path, from, to);

        // What was kept by the new path before, of a project gone since, gives way.
        Dictionary<string, T> Carried<T>(Dictionary<string, T> all, Func<T, T> value)
        {
            Dictionary<string, T> carried = new(all, StringComparer.Ordinal);
            PathNames.MoveKeys(carried, from, to);
            return carried.ToDictionary(p => p.Key, p => value(p.Value), StringComparer.Ordinal);
        }
    }

    private static Dictionary<string, UnityExportKept> Exports(Dictionary<string, UnityExportKept>? read) =>
        (read ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Platform.Length: > 0, Folder.Length: > 0 })
            .ToDictionary(p => p.Key, p => p.Value with { Scenes = [.. (p.Value.Scenes ?? []).Where(s => s is { Length: > 0 })] }, StringComparer.Ordinal);
}

/// <summary>A Unity project's export as its folder keeps it: the platform by its name, the scenes chosen in their order,
/// whether it was a development build, the folder it went to, and what started once it was built.</summary>
public sealed record UnityExportKept(string Platform, IReadOnlyList<string> Scenes, bool Development, [property: KeptPath] string Folder, UnityAfterExport Then);

/// <summary>A Godot project's export as its folder keeps it: its preset, whether it was a debug build, and where the game went
/// (null for the preset's own place).</summary>
public sealed record GodotExportKept(string Preset, bool Debug, [property: KeptPath] string? Path);

/// <summary>The session's memory of what each project last published with, kept with the folder when its window keeps
/// state (<see cref="PublishState"/>). A UI-thread object.</summary>
public sealed class PublishMemory
{
    private readonly Dictionary<string, string> profiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> outputs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UnityExportKept> unity = new(StringComparer.Ordinal);
    private readonly Dictionary<string, UnityExportKept> unityBuilt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GodotExportKept> godotBuilt = new(StringComparer.Ordinal);
    private readonly HashSet<string> withoutAotLinker = new(StringComparer.Ordinal);
    private StateDocument<PublishState>? kept;

    /// <summary>The project published or exported last, a Godot or Unity one by its folder; null for none.</summary>
    public string? Last { get; private set; }

    /// <summary>The folder's documents from now on: what it kept taken first.</summary>
    public void Keep(StateDocument<PublishState> state)
    {
        kept = state;
        Take(state.Value);
    }

    private void Take(PublishState state)
    {
        foreach ((string project, string profile) in state.Profiles)
        {
            profiles[project] = profile;
        }
        foreach ((string project, string folder) in state.Outputs)
        {
            outputs[project] = folder;
        }
        foreach ((string project, UnityExportKept export) in state.Unity)
        {
            unity[project] = export;
        }
        foreach ((string project, UnityExportKept export) in state.UnityBuilt)
        {
            unityBuilt[project] = export;
        }
        foreach ((string project, GodotExportKept export) in state.GodotBuilt)
        {
            godotBuilt[project] = export;
        }
        withoutAotLinker.UnionWith(state.WithoutAotLinker);
        Last = state.Last ?? Last;
    }

    /// <summary>Carries what the projects a move of a file or folder took along published with to where they are now.</summary>
    public void Moved(string from, string to)
    {
        UiThread.Check();
        string?[] paths = [.. profiles.Keys, .. outputs.Keys, .. outputs.Values, .. unity.Keys, .. unityBuilt.Keys, .. unity.Concat(unityBuilt).Select(e => e.Value.Folder),
            .. godotBuilt.Keys, .. godotBuilt.Values.Select(e => e.Path), .. withoutAotLinker, Last];
        if (!paths.OfType<string>().Any(p => PathNames.Within(p, from)))
        {
            return;
        }
        PublishState now = new PublishState
        {
            Profiles = new(profiles), Outputs = new(outputs), Unity = new(unity), UnityBuilt = new(unityBuilt), GodotBuilt = new(godotBuilt), WithoutAotLinker = [.. withoutAotLinker], Last = Last,
        }.Moved(from, to);
        profiles.Clear();
        outputs.Clear();
        unity.Clear();
        unityBuilt.Clear();
        godotBuilt.Clear();
        withoutAotLinker.Clear();
        Take(now);
        kept?.Set(kept.Value.Moved(from, to));
    }

    /// <summary>Whether a project is published with native AOT by the .NET SDK alone, as the person chose, and not asked of the package again.</summary>
    public bool GoesWithoutAotLinker(string project) => withoutAotLinker.Contains(project);

    public void GoWithoutAotLinker(string project, bool goes)
    {
        UiThread.Check();
        if (goes ? withoutAotLinker.Add(project) : withoutAotLinker.Remove(project))
        {
            kept?.Set(kept.Value with { WithoutAotLinker = [.. withoutAotLinker.Order(StringComparer.Ordinal)] });
        }
    }

    /// <summary>The export a Unity project's dialog closed with last, which it opens on; null for none, or one of a platform
    /// this Passenger knows no more.</summary>
    public UnityExportRequest? UnityExportOf(string project) => Asked(project, unity.GetValueOrDefault(project));

    /// <summary>The export that last built a Unity project's player, which Publish Again runs; null for none.</summary>
    public UnityExportRequest? UnityBuiltBy(string project) =>
        Asked(project, unityBuilt.GetValueOrDefault(project)) is { } built ? built with { Scenes = built.Scenes is { Count: > 0 } scenes ? scenes : null } : null;

    /// <summary>The export that last built a Godot project's game, by its folder, which Publish Again runs; null for none.</summary>
    public GodotExportRequest? GodotBuiltBy(string folder) =>
        godotBuilt.GetValueOrDefault(folder) is { } export ? new GodotExportRequest(folder, export.Preset, export.Debug, export.Path) : null;

    private static UnityExportRequest? Asked(string project, UnityExportKept? export) =>
        export is not null && UnityPlatforms.Named(export.Platform) is { } platform
            ? new UnityExportRequest(project, platform, export.Scenes, export.Development, export.Folder, export.Then)
            : null;

    private static UnityExportKept Kept(UnityExportRequest request) => new(request.Platform.Name, request.Scenes ?? [], request.Development, request.Folder, request.Then);

    /// <summary>An export built a Unity project's player: what Publish Again runs from now on.</summary>
    public void Built(UnityExportRequest request) =>
        Remember(unityBuilt, request.Project, Kept(request), static state => state.UnityBuilt, static (state, held) => state with { UnityBuilt = held });

    /// <summary>An export built a Godot project's game: what Publish Again runs from now on.</summary>
    public void Built(GodotExportRequest request) =>
        Remember(godotBuilt, request.Folder, new GodotExportKept(request.Preset, request.Debug, request.Path), static state => state.GodotBuilt, static (state, held) => state with { GodotBuilt = held });

    /// <summary>A Unity project's export asked for: what its dialog opens on from now on, kept with the folder.</summary>
    public void ExportedUnity(UnityExportRequest request)
    {
        UiThread.Check();
        UnityExportKept export = Kept(request);
        unity[request.Project] = export;
        if (kept is not null)
        {
            PublishState now = kept.Value;
            kept.Set(now with { Unity = new Dictionary<string, UnityExportKept>(now.Unity, StringComparer.Ordinal) { [request.Project] = export } });
        }
    }

    /// <summary>The profile a project last published with, or null.</summary>
    public string? ProfileOf(string project) => profiles.GetValueOrDefault(project);

    /// <summary>The folder an AppHost last published to, or null.</summary>
    public string? OutputOf(string project) => outputs.GetValueOrDefault(project);

    /// <summary>An AppHost published to a folder: where Publish Again and its dialog publish it from now on.</summary>
    public void PublishedTo(string project, string folder) =>
        Remember(outputs, project, folder, static state => state.Outputs, static (state, held) => state with { Outputs = held });

    /// <summary>A project published with a profile: what Publish Again publishes from now on.</summary>
    public void Published(string project, string profile) =>
        Remember(profiles, project, profile, static state => state.Profiles, static (state, held) => state with { Profiles = held });

    /// <summary>A project published: what it published with remembered in <paramref name="memory"/> and kept in the state's
    /// own (<paramref name="keptIn"/>, written back through <paramref name="keep"/>), the project the last published.</summary>
    private void Remember<T>(Dictionary<string, T> memory, string project, T value,
        Func<PublishState, Dictionary<string, T>> keptIn, Func<PublishState, Dictionary<string, T>, PublishState> keep)
    {
        UiThread.Check();
        memory[project] = value;
        Last = project;
        if (kept is not null)
        {
            PublishState now = kept.Value;
            kept.Set(keep(now, new Dictionary<string, T>(keptIn(now), StringComparer.Ordinal) { [project] = value }) with { Last = project });
        }
    }
}
