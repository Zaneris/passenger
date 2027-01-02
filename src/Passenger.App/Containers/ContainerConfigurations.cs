using System.Globalization;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Containers;

/// <summary>The container run configurations a workspace makes as it opens: one for each compose file (its overrides with
/// it) beside the solution, the folder or a project; one for each Docker Compose project (.dcproj), from its own properties
/// and each of its launch profiles; one for each runnable project with a Dockerfile; and one for each project the .NET SDK
/// makes a container of (<see cref="AsksForSdkContainer"/>); a project whose launch profile is a Docker or SdkContainer one
/// has that profile's instead. A project's properties are MSBuild's evaluation of it (<see cref="ProjectModel.Property"/>),
/// the rest the files' text, on the window's thread: the few files it reads are kept by their stamps.</summary>
public static class ContainerConfigurations
{
    private static readonly FileMemo<string> Texts = new();

    public static bool IsComposeProject(string path) => WorkspaceModel.IsComposeProject(path);

    /// <summary>Whether a file may be a project's Dockerfile: one of the names looked for beside it, or one an evaluation names.</summary>
    public static bool MayBeDockerfile(string path) => Path.GetFileName(path) is var name
        && (name.Contains("Dockerfile", StringComparison.OrdinalIgnoreCase) || name.Contains("Containerfile", StringComparison.OrdinalIgnoreCase));

    /// <summary>Every container configuration the workspace's files make; <paramref name="projects"/> are those loaded.</summary>
    public static IReadOnlyList<RunConfiguration> Generate(WorkspaceModel workspace, IReadOnlyList<ProjectModel> projects, GenerationKept? kept = null)
    {
        List<RunConfiguration> made = [.. kept?.ComposeOf(workspace, projects) ?? Composed(workspace, projects, kept)];
        foreach (ProjectModel project in projects.Where(p => p.Exists && p.IsRunnable && kept?.MakesNoContainer(p) != true))
        {
            IReadOnlyList<LaunchProfile> profiles = LaunchProfile.Read(project);
            string? dockerfile = profiles.Any(p => p.Is(LaunchProfile.DockerCommand)) ? null : Dockerfile(project);
            bool sdk = !profiles.Any(p => p.Is(LaunchProfile.SdkContainerCommand)) && AsksForSdkContainer(project);
            if (dockerfile is null && !sdk)
            {
                kept?.MadeNoContainer(project);
                continue;
            }
            bool web = (dockerfile is not null || sdk) && IsWeb(project, projects);
            if (dockerfile is not null)
            {
                made.Add(new RunConfiguration
                {
                    Name = $"{project.Name}: Dockerfile",
                    Kind = RunKind.Dockerfile,
                    Project = project.Path,
                    Dockerfile = dockerfile,
                    // Every port its image exposes, each on a port the engine chooses (publishAllPorts).
                    RunArguments = "-P",
                    LaunchBrowser = web,
                    BrowserUrl = web ? ServiceUrl : string.Empty,
                    Origin = ContainerWords.ForDockerfile(project.Name, Path.GetFileName(dockerfile)),
                    Unsupported = WindowsContainer(project),
                });
            }
            if (sdk)
            {
                made.Add(new RunConfiguration
                {
                    Name = SdkContainerName(project.Name),
                    Kind = RunKind.SdkContainer,
                    Project = project.Path,
                    RunArguments = "-P",
                    LaunchBrowser = web,
                    BrowserUrl = web ? ServiceUrl : string.Empty,
                    Origin = ContainerWords.ForSdkContainer(project.Name),
                });
            }
        }
        return made;
    }

    /// <summary>The configurations of the folder's compose files and Docker Compose projects, kept with the projects they
    /// were found for where <paramref name="kept"/> keeps them.</summary>
    private static List<RunConfiguration> Composed(WorkspaceModel workspace, IReadOnlyList<ProjectModel> projects, GenerationKept? kept)
    {
        List<RunConfiguration> made = [];
        HashSet<string> covered = new(StringComparer.Ordinal);
        foreach (string dcproj in workspace.ComposeProjects)
        {
            foreach (RunConfiguration configuration in FromComposeProject(dcproj))
            {
                covered.UnionWith(configuration.ComposeFiles);
                made.Add(configuration);
            }
        }
        IEnumerable<string?> folders = (string?[])[workspace.Folder, workspace.Solution is { } solution ? Path.GetDirectoryName(solution.Path) : null,
            .. projects.SelectMany(p => (string?[])[p.Folder, Path.GetDirectoryName(p.Folder)])];
        foreach (string folder in folders.OfType<string>().Where(f => PathNames.Within(f, workspace.Folder)).Distinct(StringComparer.Ordinal))
        {
            // The files docker compose reads in the folder, as a configuration of it reads them.
            if (ComposeFiles.Unasked(folder) is not [string file, ..] files || covered.Contains(file))
            {
                continue;
            }
            covered.UnionWith(files);
            string relative = PathNames.Relative(file, workspace.Folder) ?? file;
            made.Add(new RunConfiguration
            {
                Name = $"Compose: {relative}",
                Kind = RunKind.Compose,
                ComposeFiles = [.. files],
                // The first .NET service's published port, once it answers; none for an application that publishes none.
                LaunchBrowser = true,
                BrowserUrl = ServiceUrl,
                Origin = files.Count > 1 ? ContainerWords.ForComposeFiles(relative, Words.Verbatim(string.Join(", ", files.Skip(1).Select(Path.GetFileName))))
                    : ContainerWords.ForComposeFile(relative),
            });
        }
        kept?.Composed(workspace, projects, made);
        return made;
    }

    /// <summary>Visual Studio's address for a container's web app, filled from the port the engine published.</summary>
    public const string ServiceUrl = "{Scheme}://{ServiceHost}:{ServicePort}";

    /// <summary>A Docker or SdkContainer launch profile as a container configuration of its project: its ports (httpPort to
    /// the container's 8080, sslPort to its 8081 when it serves HTTPS, every exposed one with publishAllPorts), its env
    /// files and <c>docker run</c> words, its environment and browser.</summary>
    public static RunConfiguration From(ProjectModel project, LaunchProfile profile)
    {
        List<string> run = [];
        if (profile.HttpPort is { } http)
        {
            run.Add(string.Create(CultureInfo.InvariantCulture, $"-p {http}:8080"));
        }
        if (profile.UseSsl && profile.SslPort is { } ssl)
        {
            run.Add(string.Create(CultureInfo.InvariantCulture, $"-p {ssl}:8081"));
        }
        if (profile.PublishAllPorts || (profile.HttpPort is null && profile.SslPort is null))
        {
            run.Add("-P");
        }
        foreach (string file in (profile.EnvironmentFiles ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            run.Add($"--env-file \"{file}\"");
        }
        if (profile.RunArguments is { Length: > 0 } words)
        {
            run.Add(words);
        }
        Dictionary<string, string> environment = new(profile.EnvironmentVariables);
        if (profile.UseSsl)
        {
            environment.TryAdd(AspNetCoreVariables.HttpsPorts, "8081");
        }
        string url = profile.LaunchUrl is { Length: > 0 } launch
            ? launch.Contains('{', StringComparison.Ordinal) || Uri.TryCreate(launch, UriKind.Absolute, out _) ? launch : $"{ServiceUrl}/{launch.TrimStart('/')}"
            : ServiceUrl;
        return new RunConfiguration
        {
            Name = profile.Name,
            Kind = profile.Is(LaunchProfile.SdkContainerCommand) ? RunKind.SdkContainer : RunKind.Dockerfile,
            Project = project.Path,
            LaunchProfile = profile.Name,
            Environment = environment,
            RunArguments = string.Join(' ', run),
            LaunchBrowser = profile.LaunchBrowser,
            BrowserUrl = url,
        };
    }

    /// <summary>A Docker Compose project's configurations: one of its own properties (its files, the service it launches
    /// and that service's URL), and one for each DockerCompose profile of its launchSettings.json (the services each starts,
    /// debugs or leaves, the Compose profiles it turns on).</summary>
    public static IReadOnlyList<RunConfiguration> FromComposeProject(string dcproj)
    {
        if (Text(dcproj) is not { } text || ComposeProjectFile.Read(text) is not { } read)
        {
            return [];
        }
        string folder = Path.GetDirectoryName(dcproj)!;
        List<string> files = ComposeFilesOf(dcproj, read);
        string name = Path.GetFileNameWithoutExtension(dcproj);
        string service = read.ServiceName;
        string url = read.ServiceUrl;
        bool browser = read.LaunchesBrowser;
        RunConfiguration own = new()
        {
            Name = name,
            Kind = RunKind.Compose,
            Project = dcproj,
            ComposeFiles = files,
            LaunchService = service,
            LaunchBrowser = browser,
            BrowserUrl = url.Length > 0 ? url : browser ? ServiceUrl : string.Empty,
            Origin = ContainerWords.ForComposeProject(Path.GetFileName(dcproj)),
        };
        List<RunConfiguration> made = [own];
        foreach (LaunchProfile profile in LaunchProfile.Read(LaunchProfile.SettingsIn(folder)).Where(p => p.Is(LaunchProfile.DockerComposeCommand)))
        {
            Dictionary<string, ServiceStart> actions = profile.ServiceActions.ToDictionary(told => told.Key, told => told.Value switch
            {
                "StartDebugging" => ServiceStart.Debug,
                "DoNotStart" => ServiceStart.DontStart,
                _ => ServiceStart.Run,
            });
            string action = profile.ComposeLaunchAction ?? string.Empty;
            made.Add(own with
            {
                Name = $"{name}: {profile.Name}",
                LaunchProfile = profile.Name,
                ServiceActions = actions,
                Profiles = [.. profile.ComposeProfiles],
                LaunchService = profile.ComposeLaunchService ?? service,
                LaunchBrowser = action.Length > 0 ? string.Equals(action, ComposeProjectFile.LaunchBrowserAction, StringComparison.OrdinalIgnoreCase) : browser,
                BrowserUrl = profile.ComposeLaunchUrl ?? own.BrowserUrl,
                Origin = ContainerWords.FromComposeProfile(profile.Name, Path.GetFileName(dcproj)),
            });
        }
        return made;
    }

    /// <summary>A Docker Compose project's compose files, as its runs take them: its base file (DockerComposeBaseFilePath's,
    /// .yml else .yaml), the override beside it where there is one, then its AdditionalComposeFilePaths.</summary>
    private static List<string> ComposeFilesOf(string dcproj, ComposeProjectFile read)
    {
        string named = Path.Combine(Path.GetDirectoryName(dcproj)!, read.BaseFilePath.Replace('\\', '/'));
        string file = new[] { ".yml", ".yaml" }.Select(e => named + e).FirstOrDefault(f => NamedPaths.IsFile(f, dcproj)) ?? named + ".yml";
        List<string> files = [.. ((string?[])[file, Override(file, dcproj)]).OfType<string>().Select(Canonical)];
        files.AddRange(read.AdditionalFiles.Select(more => Canonical(Path.Combine(Path.GetDirectoryName(dcproj)!, more.Replace('\\', '/')))));
        return files;

        string Canonical(string path) => NamedPaths.Canonical(path, dcproj);
    }

    /// <summary>What a Docker Compose project holds as the Solution view shows it, by path: the files its ItemGroups name, and
    /// those its runs read that it names not, as Visual Studio's SDK adds them: its compose files, the override under the
    /// file it overrides, and its launch profiles' file; none for one that is not there or does not read.</summary>
    public static IReadOnlyList<EvaluatedItem> ItemsOf(string dcproj)
    {
        if (Text(dcproj) is not { } text || ComposeProjectFile.Read(text) is not { } read)
        {
            return [];
        }
        string folder = Path.GetDirectoryName(dcproj)!;
        List<EvaluatedItem> items = [.. read.Items.Select(i => new EvaluatedItem(i.Type, NamedPaths.Canonical(Path.Combine(folder, i.Include.Replace('\\', '/')), dcproj), i.Link, i.DependentUpon))];
        List<string> files = ComposeFilesOf(dcproj, read);
        string? overriding = Override(files[0], dcproj) is { } beside ? NamedPaths.Canonical(beside, dcproj) : null;
        foreach (string file in files.Append(LaunchProfile.SettingsIn(folder)).Where(f => NamedPaths.IsFile(f, dcproj)))
        {
            if (!items.Any(i => PathNames.Same(i.Path, file)))
            {
                bool over = overriding is not null && PathNames.Same(file, overriding);
                items.Add(new EvaluatedItem(MSBuildNames.None, NamedPaths.Canonical(file, dcproj), DependentUpon: over ? Path.GetFileName(files[0]) : null));
            }
        }
        return items;
    }

    /// <summary>The name a Docker Compose project's configuration gives its Compose project (its DockerComposeProjectName),
    /// read as it runs; null for any other configuration, and for one whose .dcproj names none.</summary>
    public static string? ProjectNameOf(RunConfiguration configuration) =>
        configuration.Kind == RunKind.Compose && IsComposeProject(configuration.Project) && Text(configuration.Project) is { } text
            ? ComposeProjectFile.Read(text)?.ProjectName
            : null;

    /// <summary>A Docker Compose project's override beside its base file, as Visual Studio pairs them: the base's name
    /// with <c>.override.yml</c> (docker-compose.override.yml for docker-compose.yml), else <c>.override.yaml</c>; null
    /// where it has neither.</summary>
    private static string? Override(string file, string dcproj)
    {
        string stem = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file));
        return new[] { ".override.yml", ".override.yaml" }.Select(extension => stem + extension).FirstOrDefault(f => NamedPaths.IsFile(f, dcproj));
    }

    /// <summary>A project's Dockerfile: the one its evaluated DockerfileFile names (from the project's folder), else
    /// the one beside it (<see cref="DockerfileBeside"/>); null for none.</summary>
    public static string? Dockerfile(ProjectModel project) => RemoteVolume.Near(project.Folder, () => DockerfileThere(project), null);

    private static string? DockerfileThere(ProjectModel project)
    {
        if (project.Property(CarriedProperties.DockerfileFile) is { } named)
        {
            string file = Path.GetFullPath(Path.Combine(project.Folder, named.Trim().Replace('\\', '/')));
            if (File.Exists(file))
            {
                return PathNames.Canonical(file);
            }
        }
        return DockerfileBeside(project.Path);
    }

    /// <summary>The Dockerfile beside a project that builds it: the one named after it, else Dockerfile or Containerfile, but not
    /// where that builds another project of the folder; null for none.</summary>
    public static string? DockerfileBeside(string project)
    {
        string named = NamedDockerfile(project), folder = Path.GetDirectoryName(project)!;
        string? found = new[] { named, Path.Combine(folder, "Dockerfile"), Path.Combine(folder, "Containerfile") }.FirstOrDefault(File.Exists);
        if (found is null || found == named || ProjectsBeside(project) is not { Count: > 0 } others)
        {
            return found;
        }
        string text = Text(found) ?? string.Empty;
        return others.Any(other => Names(text, other)) && !Names(text, project) ? null : found;
    }

    /// <summary>Where the Dockerfile of a project that isn't alone in its folder is: named after the project.</summary>
    public static string NamedDockerfile(string project) => Path.ChangeExtension(project, null) + ".Dockerfile";

    /// <summary>The other projects in a project's folder.</summary>
    public static IReadOnlyList<string> ProjectsBeside(string project)
    {
        try
        {
            return [.. Directory.EnumerateFiles(Path.GetDirectoryName(project)!).Where(file => WorkspaceModel.IsProject(file) && !PathNames.Same(file, project))];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether a Dockerfile names a project, by its file or the assembly it is built to.</summary>
    private static bool Names(string dockerfile, string project)
    {
        return Holds(Path.GetFileName(project)) || Holds(Path.GetFileNameWithoutExtension(project) + ".dll");

        // Whole: Web.csproj is none of MyWeb.csproj's.
        bool Holds(string name)
        {
            for (int at = dockerfile.IndexOf(name, StringComparison.Ordinal); at >= 0; at = dockerfile.IndexOf(name, at + 1, StringComparison.Ordinal))
            {
                if ((at == 0 || !InName(dockerfile[at - 1])) && (at + name.Length == dockerfile.Length || !InName(dockerfile[at + name.Length])))
                {
                    return true;
                }
            }
            return false;
        }

        static bool InName(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_';
    }

    /// <summary>Whether the .NET SDK makes the project's container and the project asks it to: EnableSdkContainerSupport
    /// evaluates true (the SDK turns it on for every executable, which alone asks for nothing) and the project's own files
    /// set it, or name the image (ContainerRepository, the older ContainerImageName) or its base (ContainerBaseImage).</summary>
    public static bool AsksForSdkContainer(ProjectModel project) =>
        string.Equals(project.Property(CarriedProperties.EnableSdkContainerSupport), "true", StringComparison.OrdinalIgnoreCase)
        && (string.Equals(project.OwnProperty(CarriedProperties.EnableSdkContainerSupport), "true", StringComparison.OrdinalIgnoreCase)
            || project.OwnProperty(CarriedProperties.ContainerRepository) is not null
            || project.OwnProperty(CarriedProperties.ContainerImageName) is not null
            || project.OwnProperty(CarriedProperties.ContainerBaseImage) is not null);

    /// <summary>Why a project's Dockerfile cannot run here: its DockerDefaultTargetOS says it builds a Windows container,
    /// where Passenger runs Linux ones; null otherwise.</summary>
    private static Words? WindowsContainer(ProjectModel project) =>
        string.Equals(project.Property(CarriedProperties.DockerDefaultTargetOS), "Windows", StringComparison.OrdinalIgnoreCase)
            ? ContainerWords.WindowsContainer(project.Name)
            : null;

    /// <summary>Whether a project is an ASP.NET Core app, whose container serves a page: as Add Docker Support decides its
    /// image (<see cref="DockerFiles.Describe"/>), through the projects it references and the packages its restore took.</summary>
    public static bool IsWeb(ProjectModel project, IReadOnlyList<ProjectModel> all) => DockerFiles.Describe(project, all).Web;

    /// <summary>A file's text, read again only once it changed since (<see cref="FileMemo{T}"/>); null for one that is not there.</summary>
    public static string? Text(string path) => NamedPaths.IsUnasked(path) ? null : Texts.Read(path, File.ReadAllText);

    /// <summary>The name of a project's SDK container configuration, which the window and agents find it by.</summary>
    [VerbatimWords("a run configuration's name, kept and found by as written")]
    private static string SdkContainerName(string project) => $"{project}: SDK container";
}
