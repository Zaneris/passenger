using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Containers;

/// <summary>A .NET service of a container run: its Compose service, the project it runs and that project's assembly,
/// where Passenger's build puts it (mounted into the container in fast mode), what the configuration does with it, the
/// stage fast mode stops its image at, and the folder its image's paths map back to (<see cref="Paths"/>).</summary>
public sealed record DotnetService(string Service, string Project, string Assembly, string Output, ServiceStart Action, string? Stage, ContainerPaths Paths)
    : IRunService
{
    /// <summary>Whether this run starts it.</summary>
    public bool Starts => Action != ServiceStart.DontStart;

    /// <summary>Why fast mode cannot run it (built for one runtime, a Dockerfile with no runtime stage), kept for a service
    /// marked Don't start, which its run refuses only when a start of it is asked later; null when it can run.</summary>
    public Words? Unfit { get; init; }

    /// <summary>The build configuration its project builds in under the folder's choice, as its evaluation says: what its
    /// image built as deployed is given for a Dockerfile's BUILD_CONFIGURATION; null where the evaluation named none.</summary>
    public string? Configuration { get; init; }

    string IRunService.Name => Service;
}

/// <summary>What a container configuration runs, worked out once from Compose's own model of its files: the Compose
/// words every command takes (<c>compose -p NAME -f … -f override --env-file … --profile …</c>, the override Passenger
/// wrote into the folder's state last), the services it starts, the .NET ones Passenger builds on the host, those Compose
/// watches, the browser's address once known, and the paths of its images. Data; <see cref="ContainerRun"/> runs it.</summary>
public sealed record ContainerPlan(string Name, string Folder, string ProjectName, IReadOnlyList<string> Compose, IReadOnlyList<string> Start,
    IReadOnlyList<DotnetService> Dotnet, IReadOnlyList<string> Backing, IReadOnlyList<string> Watched, ContainerMode Mode, bool KeepBacking,
    string? BrowserUrl, string? LaunchService, int? LaunchPort, ContainerPaths Paths)
{
    /// <summary>The workspace it was worked out in, whose build configuration its builds are given, its configuration's own
    /// where it names one (<see cref="ProjectSession.WorkspaceOfAsync"/>); null for the folder's.</summary>
    public WorkspaceModel? Workspace { get; init; }

    /// <summary>The projects Run builds first: each one's of <see cref="Running"/>, once, in fast mode (images mode builds its
    /// images as Compose says, from their Dockerfiles).</summary>
    public IReadOnlyList<string> Builds => Mode == ContainerMode.Fast
        ? [.. Running.Select(d => d.Project).Distinct(StringComparer.Ordinal)]
        : [];

    /// <summary>The .NET services <c>up</c> brings up (<see cref="Touched"/>), those marked Don't start aside: those fast mode
    /// runs from Passenger's build, and Rerun may restart.</summary>
    public IEnumerable<DotnetService> Running => Dotnet.Where(d => d.Starts && Touched.Contains(d.Service));

    /// <summary>Writes Passenger's override into the state, which <see cref="Compose"/> names: after the host's build, with the
    /// services held at their start (for the debugger or the profiler), and those of them whose code the debugger may change
    /// (DOTNET_MODIFIABLE_ASSEMBLIES=debug, which a profiled service goes without, since it would measure code built for
    /// changing); each .NET service as the plan has it now (one started later run from Passenger's build).</summary>
    public Task WriteOverride(IReadOnlyCollection<string> held, IReadOnlyCollection<string> modifiable, DevelopmentCertificate.Exported? certificate, CancellationToken cancel) =>
        Writer(Dotnet, held, modifiable, certificate, cancel);

    /// <summary>What <see cref="WriteOverride"/> writes with, given the plan's .NET services.</summary>
    public Func<IReadOnlyList<DotnetService>, IReadOnlyCollection<string>, IReadOnlyCollection<string>, DevelopmentCertificate.Exported?, CancellationToken, Task> Writer { get; init; } =
        (_, _, _, _, _) => Task.CompletedTask;

    /// <summary>Writes the override again as it was last written, with the ports chosen since (<see cref="ChosenPorts.Again"/>),
    /// building no image again.</summary>
    public Func<CancellationToken, Task> WriteOverrideAgain { get; init; } = _ => Task.CompletedTask;

    /// <summary>The services held at their start by Passenger's hook; null for a plan that writes no override.</summary>
    public ContainerStartHolds? Holds { get; init; }

    /// <summary>The services its files have the engine start again by itself (<see cref="ComposeService.RestartedByEngine"/>).</summary>
    public IReadOnlyList<string> RestartedByEngine { get; init; } = [];

    /// <summary>The host ports Passenger chose for the published ports the files leave to the engine; null where it chooses
    /// none, Compose being too old to put a service's ports in place of its files'.</summary>
    public ChosenPorts? Ports { get; init; }

    /// <summary>The plan with .NET services it left unstarted (marked Don't start) started from now, run from Passenger's build
    /// as the rest are: the override gives them fast mode's stage and mounts, Rerun builds and restarts them, Stop takes them.</summary>
    public ContainerPlan StartingLater(IReadOnlyCollection<string> later) => this with
    {
        Dotnet = [.. Dotnet.Select(d => d.Action == ServiceStart.DontStart && later.Contains(d.Service) ? d with { Action = ServiceStart.Run } : d)],
        Start = Start.Count == 0 ? Start : [.. Start.Concat(later).Distinct(StringComparer.Ordinal)],
        Touched = [.. Touched.Concat(later).Distinct(StringComparer.Ordinal)],
        Notes = [.. Notes.Where(note => !later.Any(service => note == DependedOn(service)))],
    };

    /// <summary>What the run says of a .NET service marked Don't start that a service it starts depends on.</summary>
    public static Words DependedOn(string service) => LaunchWords.DependedOn(service);

    /// <summary>The .NET services Debug debugs: those the configuration marks Debug, else every .NET service it starts (Run
    /// with Hot Reload: every one it starts).</summary>
    public IReadOnlyList<DotnetService> Debugged(bool marked) =>
        [.. Dotnet.Where(d => d.Starts && (Start.Count == 0 || Start.Contains(d.Service)))
            .Where(d => !marked || d.Action == ServiceStart.Debug || !Dotnet.Any(m => m.Action == ServiceStart.Debug && (Start.Count == 0 || Start.Contains(m.Service))))];

    /// <summary>The one .NET service Profile records, the profiler window following one program: of those marked Debug (else
    /// every .NET service it starts), the launched service, else the first; null when it starts none.</summary>
    public DotnetService? Profiled() => Debugged(marked: true) is { } candidates ? candidates.FirstOrDefault(d => d.Service == LaunchService) ?? candidates.FirstOrDefault() : null;

    /// <summary>Whether this run starts a .NET service (as itself, not as another's dependency alone).</summary>
    public bool Starts(string service) => Dotnet.Any(d => d.Service == service && d.Starts) && (Start.Count == 0 || Start.Contains(service));

    /// <summary>The <c>dotnet publish -t:PublishContainer</c> words that make an SDK container's image as deployed, or null.</summary>
    public IReadOnlyList<string>? Publish { get; init; }

    /// <summary>The folder's place in the state for its container runs, where the development certificate is exported.</summary>
    public string State { get; init; } = string.Empty;

    /// <summary>The .NET services that serve HTTPS (Kestrel told an https address or port, or a port of HTTPS's), which take
    /// the development certificate, or are told to serve HTTP instead when there is none.</summary>
    public IReadOnlyList<string> Https { get; init; } = [];

    /// <summary>The services <c>up</c> makes: those it starts and what they depend on (every service when it names none),
    /// whose containers it would make again over any of the project's it finds.</summary>
    public IReadOnlyList<string> Touched { get; init; } = [];

    /// <summary>What the run says of itself as it comes up (a service marked Don't start that another depends on, one run as
    /// the person on this Linux engine), after its status.</summary>
    public IReadOnlyList<Words> Notes { get; init; } = [];

    /// <summary>The dashboard it runs beside its services when its configuration collects logs and traces; null when not.</summary>
    public ContainerTelemetry? Telemetry { get; init; }
}

/// <summary>Works out a container configuration's <see cref="ContainerPlan"/>: Compose's model of its files (a Dockerfile
/// or SDK container configuration's is a compose file Passenger writes for it, one service), the project each service
/// runs (its Dockerfile's <c>ENTRYPOINT ["dotnet", "X.dll"]</c> by assembly, else its <c>dotnet publish X.csproj</c>, else
/// the Docker Compose project's, else the person's choice), each project's build output and Visual Studio's container
/// properties through MSBuild, and the override file of Passenger's own, which every command takes as one more <c>-f</c>.
/// Throws a <see cref="LaunchException"/> saying why it cannot run.</summary>
public static class ContainerPlans
{
    /// <summary>Where fast mode mounts Passenger's build of a service's project inside its container.</summary>
    public const string AppFolder = "/passenger/app";

    /// <summary>The argument a Dockerfile Visual Studio writes builds its project's configuration by.</summary>
    public const string BuildConfigurationArgument = "BUILD_CONFIGURATION";

    public static async Task<ContainerPlan> ResolveAsync(RunConfiguration configuration, IReadOnlyList<ProjectModel> projects, WorkspaceModel? workspace,
        string stateFolder, ContainerEngine engine, IReadOnlyList<string> labels, CancellationToken cancel, IReadOnlyList<(string Project, string File)>? loaded = null)
    {
        string folder = workspace?.Folder ?? throw new LaunchException(Refusals.NoFolderTo("run"));
        string state = StateOf(stateFolder, folder);
        Directory.CreateDirectory(state);
        string file = Slug(configuration.Name);
        List<string> files;
        string runsIn;
        Dictionary<string, string> fixedProjects = new(configuration.ServiceProjects, StringComparer.Ordinal);
        IReadOnlyDictionary<string, string> properties = new Dictionary<string, string>();
        ProjectModel? single = null;
        IReadOnlyList<string> uncarried = [];
        ContainerMode mode = configuration.Mode;
        IReadOnlyList<string>? publish = null;
        if (configuration.Kind == RunKind.Compose)
        {
            files = [.. configuration.ComposeFiles];
            if (files.Count == 0)
            {
                throw new LaunchException(LaunchWords.NoComposeFile(configuration.Name));
            }
            if (files.FirstOrDefault(f => !File.Exists(f)) is { } missing)
            {
                throw new LaunchException(LaunchWords.ComposeFileMissing(configuration.Name, missing));
            }
            runsIn = Path.GetDirectoryName(files[0])!;
        }
        else
        {
            single = projects.FirstOrDefault(p => PathNames.Same(p.Path, configuration.Project))
                ?? throw new LaunchException(LaunchWords.ProjectNotLoaded(configuration.Name, Path.GetFileName(configuration.Project)));
            properties = await LaunchPlan.EvaluateAsync(single, FrameworkOf(configuration, single),
                [
                    CarriedProperties.TargetPath, MSBuildNames.TargetDir, MSBuildNames.AssemblyName, CarriedProperties.DockerfileContext, CarriedProperties.DockerfileFile,
                    CarriedProperties.DockerfileFastModeStage, CarriedProperties.ContainerDevelopmentMode, MSBuildNames.DockerfileBuildArguments, MSBuildNames.DockerfileRunArguments,
                    MSBuildNames.DockerfileTag, CarriedProperties.ContainerBaseImage, MSBuildNames.ContainerPort, MSBuildNames.RuntimeIdentifier, MSBuildNames.SelfContained,
                    MSBuildNames.Configuration,
                ],
                workspace, cancel, configuration.Kind == RunKind.SdkContainer ? MSBuildNames.ComputeContainerBaseImage : null);
            if (configuration.Kind == RunKind.Dockerfile && string.Equals(properties.GetValueOrDefault(CarriedProperties.ContainerDevelopmentMode), "Regular", StringComparison.OrdinalIgnoreCase))
            {
                mode = ContainerMode.Images;
            }
            // As deployed, the SDK makes the image itself (PublishContainer, into the engine), named for the run alone.
            if (configuration.Kind == RunKind.SdkContainer && mode == ContainerMode.Images)
            {
                string repository = $"passenger-{Slug(configuration.Name)}-{ContainerLabels.FolderValue(workspace.Folder)[..8]}";
                properties = new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase) { ["PassengerImage"] = $"{repository}:{SdkImageTag}" };
                IReadOnlyList<string> configured = workspace.PublishArgumentsFor(single.Path, properties.GetValueOrDefault(MSBuildNames.Configuration));
                publish = ["publish", single.Path, $"-t:{MSBuildNames.PublishContainer}", .. configured, PropertySwitch.Of(CarriedProperties.ContainerRepository, repository),
                    PropertySwitch.Of(MSBuildNames.ContainerImageTag, SdkImageTag),
                    PropertySwitch.Of(MSBuildNames.LocalRegistry, (await engine.StateAsync(cancel: cancel)).LocalRegistry), "-nologo"];
            }
            string service = DockerFiles.ServiceName(single.Name.Split(' ')[0]);
            fixedProjects[service] = single.Path;
            string composed = Path.Combine(state, $"{file}.compose.yaml");
            (JsonObject written, uncarried) = SingleService(configuration, single, properties, service, workspace, mode, FrameworkOf(configuration, single));
            WriteJson(composed, written);
            files = [composed];
            runsIn = single.Folder;
        }
        // A .dcproj's name is given before Compose reads the files, so its model takes that name over the files' own.
        string? ownName = ContainerConfigurations.ProjectNameOf(configuration);
        List<string> compose = Words(files, configuration, runsIn, ownName);
        ComposeModel model;
        try
        {
            model = await ComposeModel.ReadAsync(engine, compose, runsIn, cancel);
        }
        catch (ContainerCommandException said)
        {
            throw new ComposeModelException(configuration.Name, said.Message);
        }
        string projectName = ownName ?? (model.Name.Length > 0 ? model.Name : Slug(Path.GetFileName(runsIn)));
        if (ownName is null)
        {
            compose.InsertRange(1, ["-p", projectName]);
        }

        List<DotnetService> dotnet = [];
        foreach (ComposeService service in model.Services)
        {
            if (DotnetProject(service, projects, workspace, configuration, fixedProjects) is not { } project)
            {
                continue;
            }
            IReadOnlyDictionary<string, string> its = single is not null && PathNames.Same(project.Path, single.Path) ? properties
                : await LaunchPlan.EvaluateAsync(project, project.TargetFrameworks.Count > 1 ? project.DefaultFramework : null,
                    [
                        CarriedProperties.TargetPath, MSBuildNames.TargetDir, MSBuildNames.AssemblyName, CarriedProperties.DockerfileFastModeStage,
                        MSBuildNames.RuntimeIdentifier, MSBuildNames.SelfContained, MSBuildNames.Configuration,
                    ],
                    workspace, cancel);
            string output = its.GetValueOrDefault(MSBuildNames.TargetDir) is { Length: > 0 } dir ? Path.TrimEndingDirectorySeparator(dir)
                : Path.GetDirectoryName(its.GetValueOrDefault(CarriedProperties.TargetPath) ?? string.Empty) ?? project.Folder;
            string assembly = its.GetValueOrDefault(MSBuildNames.AssemblyName) is { Length: > 0 } named ? named : Path.GetFileNameWithoutExtension(project.Path);
            ServiceStart action = configuration.ServiceActions.GetValueOrDefault(service.Name, ServiceStart.Run);
            DockerfileStages? stages = service.DockerfilePath is { } dockerfile && File.Exists(dockerfile) ? DockerfileStages.Read(File.ReadAllText(dockerfile)) : null;
            string? stage = null;
            Words? unfit = null;
            if (mode == ContainerMode.Fast)
            {
                if (its.GetValueOrDefault(MSBuildNames.RuntimeIdentifier) is { Length: > 0 } || string.Equals(its.GetValueOrDefault(MSBuildNames.SelfContained), "true", StringComparison.OrdinalIgnoreCase))
                {
                    unfit = its.GetValueOrDefault(MSBuildNames.RuntimeIdentifier) is { Length: > 0 } r ? LaunchWords.FastModeOneRuntimeOf(configuration.Name, service.Name, project.Shown, r, RunConfigurations.Place)
                        : LaunchWords.FastModeOneRuntime(configuration.Name, service.Name, project.Shown, RunConfigurations.Place);
                }
                else if (stages is not null && (stage = stages.FastStage(its.GetValueOrDefault(CarriedProperties.DockerfileFastModeStage))?.Name) is null)
                {
                    unfit = LaunchWords.FastModeNoRuntimeStage(configuration.Name, service.Name, RunConfigurations.Place);
                }
                // One marked Don't start is refused only when a start of it is asked, later in the run.
                if (unfit is not null && action != ServiceStart.DontStart)
                {
                    throw new LaunchException(unfit);
                }
            }
            ContainerPaths paths = stages is not null && service.Context is { } context ? ContainerPaths.For(stages, context) : ContainerPaths.None;
            dotnet.Add(new DotnetService(service.Name, project.Path, assembly, output, action, stage, paths)
            {
                Unfit = unfit,
                Configuration = its.GetValueOrDefault(MSBuildNames.Configuration) is { Length: > 0 } built ? built : null,
            });
        }
        HashSet<string> dotnetNames = [.. dotnet.Select(d => d.Service)];
        bool dontStarts = configuration.ServiceActions.Values.Any(a => a == ServiceStart.DontStart);
        List<string> start = configuration.Services.Count > 0 ? [.. configuration.Services.Where(s => configuration.ServiceActions.GetValueOrDefault(s) != ServiceStart.DontStart)]
            : dontStarts ? [.. model.Services.Select(s => s.Name).Where(s => configuration.ServiceActions.GetValueOrDefault(s) != ServiceStart.DontStart)]
            : [];
        // up given no service would start them all, those marked Don't start among them.
        if (start.Count == 0 && (configuration.Services.Count > 0 || dontStarts))
        {
            throw new LaunchException(LaunchWords.StartsNothing(configuration.Name, RunConfigurations.Place));
        }
        List<string> touched = start.Count == 0 ? [.. model.Services.Select(s => s.Name)] : Needed(model, start);
        List<string> backing = [.. model.Services.Select(s => s.Name).Where(s => !dotnetNames.Contains(s))];
        List<string> watched = [.. model.Services.Where(s => s.Watches && !dotnetNames.Contains(s.Name) && (start.Count == 0 || start.Contains(s.Name))).Select(s => s.Name)];
        List<Words> notes = [.. dotnet.Where(d => !d.Starts && touched.Contains(d.Service)).Select(d => ContainerPlan.DependedOn(d.Service))];
        if (uncarried.Count > 0)
        {
            notes.Add(LaunchWords.RunArgumentsUncarried(configuration.Name, string.Join(", ", uncarried)));
        }
        if (model.ScheduledJobs.Count > 0)
        {
            notes.Add(LaunchWords.ScheduledJobsLeftOut(configuration.Name, string.Join(", ", model.ScheduledJobs)));
        }
        EngineState engineState = await engine.StateAsync(cancel: cancel);
        // An image this engine cannot run would only stop as its container starts, and stop again at each restart.
        if (engineState.Amd64 is Amd64Runs.Emulated or Amd64Runs.Never
            && touched.Select(s => (Service: s, Is: BackingService.OfImage(model[s]?.Image)?.X64Only)).FirstOrDefault(s => s.Is is not null) is ({ } unrunnable, { } what))
        {
            throw new LaunchException(LaunchWords.CannotRunService(configuration.Name, unrunnable, Refusals.X64OnlyUnrunnable(what, engineState)));
        }
        string? owner = OperatingSystem.IsLinux() ? DotnetProcesses.UserAndGroup : null;
        // As deployed, the image's own user could not read what is kept for the person alone (RunsAs).
        if (mode == ContainerMode.Images && RunsAs(engineState, owner) is { } user)
        {
            foreach (DotnetService runs in dotnet.Where(d => d.Starts && touched.Contains(d.Service)))
            {
                Words[] kept = [.. Serves(model[runs.Service]!) ? [LaunchWords.DevelopmentCertificate] : Array.Empty<Words>(),
                    .. !Development(model[runs.Service]!) || UserSecrets(projects.FirstOrDefault(p => PathNames.Same(p.Path, runs.Project))) is null ? Array.Empty<Words>() : [LaunchWords.UserSecrets]];
                if (kept.Length > 0)
                {
                    notes.Add(engineState.Rootless ? LaunchWords.RunsAsRoot(runs.Service, Plural.Listed(kept)) : LaunchWords.RunsAsYou(runs.Service, user, Plural.Listed(kept)));
                }
            }
        }

        ContainerTelemetry? telemetry = configuration.Telemetry ? ContainerTelemetry.New() : null;
        if (telemetry is not null && model[ContainerTelemetry.Service] is not null)
        {
            throw new LaunchException(LaunchWords.DashboardNameTaken(configuration.Name, ContainerTelemetry.Service));
        }
        string overrideFile = Path.Combine(state, $"{file}.override.yaml");
        compose.InsertRange(compose.IndexOf("--project-directory"), ["-f", overrideFile]);
        // Written once the host's build is done: what fast mode mounts (its static web assets' folders) is that build's.
        bool pin = Overrides(engineState.ComposeVersion);
        // Each port Passenger pins is chosen once for the plan: every override it writes after (a hold, a restart) keeps it.
        ChosenPorts? pinned = pin ? new ChosenPorts(model.Services) : null;
        (IReadOnlyList<DotnetService> Now, IReadOnlyCollection<string> Held, IReadOnlyCollection<string> Modifiable, DevelopmentCertificate.Exported? Certificate,
            Dictionary<string, IReadOnlyDictionary<string, string>> Images)? last = null;
        ContainerStartHolds holds = new(Path.Combine(state, $"{file}.hold"), mode, engineState);
        async Task WriteOverride(IReadOnlyList<DotnetService> now, IReadOnlyCollection<string> held, IReadOnlyCollection<string> modifiable, DevelopmentCertificate.Exported? certificate,
            CancellationToken stop)
        {
            last = (now, held, modifiable, certificate, []);
            await WriteAgain(stop);
            // A hold is its image's to refuse too, read as the override just written builds it: one its image turns off goes unheld.
            List<ComposeService> holding = [.. model.Services.Where(s => held.Contains(s.Name) && now.Any(d => d.Service == s.Name && d.Starts))];
            if (holding.Count == 0)
            {
                return;
            }
            Dictionary<string, IReadOnlyDictionary<string, string>> images = await ImageEnvironmentsAsync(engine, compose, runsIn, holding, projectName, mode, stop);
            if (holding.Any(s => HeldStart.DebuggerOff(Started(s, images)) is not null || images.GetValueOrDefault(s.Name)?.ContainsKey(RuntimeVariables.StartupHooks) == true))
            {
                last = (now, held, modifiable, certificate, images);
                await WriteAgain(stop);
            }
        }
        // As last written, its images' environments as read then: an image built again would leave a container kept naming one gone.
        async Task WriteAgain(CancellationToken stop)
        {
            if (last is { } was)
            {
                WriteJson(overrideFile, await OverrideAsync(model, projectName, was.Now, mode, labels, projects, state, pinned, was.Held, was.Modifiable, was.Certificate,
                    engineState, owner, telemetry, was.Images, stop, loaded ?? [], holds), overriding: true);
            }
        }
        if (mode == ContainerMode.Images || dotnet.Count == 0)
        {
            await WriteOverride(dotnet, [], [], null, cancel);
        }

        DotnetService? launched = dotnet.FirstOrDefault(d => d.Service == configuration.LaunchService) ?? dotnet.FirstOrDefault(d => d.Starts && (start.Count == 0 || start.Contains(d.Service)));
        string? launchService = configuration.LaunchService.Length > 0 ? configuration.LaunchService : launched?.Service;
        int? launchPort = launchService is null ? null : model[launchService]?.Ports.FirstOrDefault(p => p.Protocol == "tcp")?.Target;
        // Every image built from a folder here maps its paths back, a .NET service's or not.
        ContainerPaths all = model.Services
            .Where(s => s.DockerfilePath is { } dockerfile && File.Exists(dockerfile) && dotnet.All(d => d.Service != s.Name))
            .Aggregate(dotnet.Aggregate(ContainerPaths.None, (map, d) => map.With(d.Paths)),
                (map, s) => map.With(ContainerPaths.For(DockerfileStages.Read(File.ReadAllText(s.DockerfilePath!)), s.Context!)));
        return new ContainerPlan(configuration.Name, runsIn, projectName, compose, start, dotnet, backing, watched, mode, configuration.KeepBackingServices,
            configuration.LaunchBrowser && configuration.BrowserUrl.Length > 0 ? configuration.BrowserUrl : null, launchService, launchPort, all)
        {
            Writer = WriteOverride,
            Holds = holds,
            RestartedByEngine = [.. model.Services.Where(s => s.RestartedByEngine).Select(s => s.Name)],
            WriteOverrideAgain = WriteAgain,
            Ports = pinned,
            Publish = publish,
            State = state,
            Https = [.. model.Services.Where(s => dotnet.Any(d => d.Service == s.Name) && Serves(s)).Select(s => s.Name)],
            Touched = touched,
            Notes = notes,
            Telemetry = telemetry,
        };
    }

    /// <summary>The services <c>up</c> of these makes: they and what they depend on, as Compose's model says.</summary>
    private static List<string> Needed(ComposeModel model, IReadOnlyList<string> start)
    {
        List<string> needed = [];
        Queue<string> next = new(start);
        while (next.TryDequeue(out string? service))
        {
            if (!needed.Contains(service))
            {
                needed.Add(service);
                foreach (string on in model[service]?.DependsOn ?? [])
                {
                    next.Enqueue(on);
                }
            }
        }
        return needed;
    }

    /// <summary>The tag of an SDK container's image Passenger has the SDK make, as deployed.</summary>
    public const string SdkImageTag = "passenger";

    /// <summary>The <c>compose [-p NAME] -f … --env-file … --profile … --project-directory …</c> words of files and a configuration.</summary>
    private static List<string> Words(IReadOnlyList<string> files, RunConfiguration configuration, string runsIn, string? project = null) =>
        ComposeFiles.Words(project, files, configuration.EnvFiles, configuration.Profiles, runsIn);

    /// <summary>A Compose configuration's services as Compose's own model has them (Edit Configurations' table), each with
    /// the project it runs as a run would find it, and whether it is built from a Dockerfile here (whose project a person
    /// may choose); a <see cref="ContainerCommandException"/> with what Compose said when it cannot read the files.</summary>
    public static async Task<IReadOnlyList<(ComposeService Service, string? Project, bool Built)>> ServicesAsync(RunConfiguration configuration,
        IReadOnlyList<ProjectModel> projects, ContainerEngine engine, CancellationToken cancel = default)
    {
        List<string> files = [.. configuration.ComposeFiles.Where(File.Exists)];
        if (files.Count == 0)
        {
            throw new ContainerCommandException(configuration.ComposeFiles.Count == 0 ? ContainerWords.NamesNoComposeFile : ContainerWords.ComposeFileMissing(configuration.ComposeFiles[0]));
        }
        string runsIn = Path.GetDirectoryName(files[0])!;
        ComposeModel model = await ComposeModel.ReadAsync(engine, Words(files, configuration, runsIn), runsIn, cancel);
        Dictionary<string, string> chosen = new(configuration.ServiceProjects, StringComparer.Ordinal);
        return [.. model.Services.Select(s => (s, DotnetProject(s, projects, null, configuration, chosen)?.Path, s.DockerfilePath is { } file && File.Exists(file)))];
    }

    /// <summary>The framework a single project's container runs: the one its configuration names, else for the SDK's image, made
    /// for whichever is built, the one the project runs where that is .NET's; a Dockerfile's image is one framework's whatever
    /// is chosen. Null for a project of one.</summary>
    private static string? FrameworkOf(RunConfiguration configuration, ProjectModel project) => configuration.Framework.Length > 0 ? configuration.Framework
        : project.TargetFrameworks.Count < 2 ? null
        : configuration.Kind == RunKind.SdkContainer ? project.DotnetFor(project.RunFramework) : project.DefaultFramework;

    /// <summary>The project a service runs: the person's choice kept in the configuration, else the one its compose files
    /// label it with (<see cref="ComposeLabels.VisualStudioProject"/>), else its Dockerfile's (by ENTRYPOINT's assembly, else
    /// its dotnet publish, the build's arguments put in), else a project of the Docker Compose project named as the service.</summary>
    private static ProjectModel? DotnetProject(ComposeService service, IReadOnlyList<ProjectModel> projects, WorkspaceModel? workspace, RunConfiguration configuration,
        IReadOnlyDictionary<string, string> chosen)
    {
        if (chosen.TryGetValue(service.Name, out string? kept) && projects.FirstOrDefault(p => PathNames.Same(p.Path, kept)) is { } named)
        {
            return named;
        }
        if (service.Labels.GetValueOrDefault(ComposeLabels.VisualStudioProject) is { Length: > 0 } labelled
            && projects.FirstOrDefault(p => string.Equals(Path.GetFileNameWithoutExtension(p.Path), labelled.Trim(), StringComparison.OrdinalIgnoreCase)) is { } label)
        {
            return label;
        }
        if (service.DockerfilePath is { } dockerfile && File.Exists(dockerfile)
            && Web.ComposeDeclarations.Built(TextSnapshot.From(File.ReadAllText(dockerfile)), service.Context!, projects, service.BuildArguments) is { } built)
        {
            return projects.FirstOrDefault(p => PathNames.Same(p.Path, built));
        }
        if (configuration.Project.Length > 0 && ContainerConfigurations.IsComposeProject(configuration.Project))
        {
            string dcproj = Path.GetFileName(configuration.Project);
            return projects.FirstOrDefault(p => DockerFiles.ServiceName(Path.GetFileNameWithoutExtension(p.Path)) == service.Name
                && (ContainerConfigurations.Text(p.Path) ?? string.Empty).Contains(dcproj, StringComparison.OrdinalIgnoreCase));
        }
        return null;
    }

    /// <summary>A Dockerfile or SDK container configuration as a compose file of one service: its image built from the
    /// project's Dockerfile and context (the project's DockerfileFile and DockerfileContext, else the configuration's, else
    /// the Dockerfile beside it and the solution's folder) given the nuget.configs it mounts as build secrets
    /// (<see cref="DockerFiles.NuGetSecrets"/>), or the SDK's base image, with the configuration's environment and
    /// <c>docker run</c> words (<see cref="DockerRunWords"/>), with those words it has no place for.</summary>
    private static (JsonObject Composed, IReadOnlyList<string> Uncarried) SingleService(RunConfiguration configuration, ProjectModel project, IReadOnlyDictionary<string, string> properties, string name,
        WorkspaceModel workspace, ContainerMode mode, string? framework)
    {
        JsonObject service = [];
        JsonObject secrets = [];
        List<int> exposed = [];
        if (configuration.Kind == RunKind.Dockerfile)
        {
            string dockerfile = configuration.Dockerfile.Length > 0 ? configuration.Dockerfile
                : properties.GetValueOrDefault(CarriedProperties.DockerfileFile) is { Length: > 0 } file ? Path.GetFullPath(Path.Combine(project.Folder, file))
                : ContainerConfigurations.Dockerfile(project)
                    ?? throw new LaunchException(LaunchWords.NoDockerfile(configuration.Name, project.Shown));
            string context = configuration.Context.Length > 0 ? configuration.Context
                : properties.GetValueOrDefault(CarriedProperties.DockerfileContext) is { Length: > 0 } given ? Path.GetFullPath(Path.Combine(project.Folder, given))
                : workspace.Solution is { } solution ? Path.GetDirectoryName(solution.Path)! : workspace.Folder;
            JsonObject build = new() { ["context"] = context, ["dockerfile"] = dockerfile };
            JsonObject args = [];
            foreach (string word in CommandLine.Split($"{properties.GetValueOrDefault(MSBuildNames.DockerfileBuildArguments)} {configuration.BuildArguments}"))
            {
                string pair = word.StartsWith("--build-arg", StringComparison.Ordinal) ? word[11..].TrimStart('=') : word;
                if (pair.Split('=', 2) is [{ Length: > 0 } key, var value])
                {
                    args[key] = value;
                }
            }
            if (args.Count > 0)
            {
                build["args"] = args;
            }
            string written = File.Exists(dockerfile) ? File.ReadAllText(dockerfile) : string.Empty;
            JsonArray mounted = [];
            foreach ((string id, string config) in DockerFiles.Mounted(dockerfile, DockerFiles.NuGetSecrets(context, DockerFiles.Describe(project, workspace.Projects))))
            {
                mounted.Add(id);
                secrets[id] = new JsonObject { ["file"] = config };
            }
            if (mounted.Count > 0)
            {
                build["secrets"] = mounted;
            }
            service["build"] = build;
            if (properties.GetValueOrDefault(MSBuildNames.DockerfileTag) is { Length: > 0 } tag && mode == ContainerMode.Images)
            {
                service["image"] = tag;
            }
            DockerfileStages stages = DockerfileStages.Read(written);
            DockerfileStage? running = mode == ContainerMode.Fast ? stages.FastStage(properties.GetValueOrDefault(CarriedProperties.DockerfileFastModeStage)) : stages.Final;
            exposed.AddRange(running is null ? [] : stages.Lineage(running).SelectMany(s => s.Exposed));
        }
        else
        {
            string image = properties.GetValueOrDefault("PassengerImage") is { Length: > 0 } published ? published
                : properties.GetValueOrDefault(CarriedProperties.ContainerBaseImage) is { Length: > 0 } basis ? basis
                : DotnetImages.Runtime(ContainerConfigurations.IsWeb(project, workspace.Projects), DotnetImages.Tag(framework ?? DotnetImages.Newest(project.TargetFrameworks)));
            service["image"] = image;
            exposed.AddRange((properties.GetValueOrDefault(MSBuildNames.ContainerPort) ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => int.TryParse(p.Split(':')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0).Where(n => n > 0));
            if (exposed.Count == 0 && ContainerConfigurations.IsWeb(project, workspace.Projects))
            {
                exposed.Add(8080);
            }
        }
        JsonObject environment = [];
        foreach ((string key, string value) in configuration.Environment)
        {
            environment[key] = value;
        }
        DockerRunWords run = DockerRunWords.Read([.. CommandLine.Split($"{properties.GetValueOrDefault(MSBuildNames.DockerfileRunArguments)} {configuration.RunArguments}")],
            exposed, project.Folder);
        run.SetOn(service, environment);
        if (environment.Count > 0)
        {
            service["environment"] = environment;
        }
        JsonObject composed = new() { ["name"] = $"passenger-{Slug(configuration.Name)}-{ContainerLabels.FolderValue(workspace.Folder)[..8]}", ["services"] = new JsonObject { [name] = service } };
        if (secrets.Count > 0)
        {
            composed["secrets"] = secrets;
        }
        return (composed, run.Uncarried);
    }

    /// <summary>The override Passenger lays over the files: its labels on every service, image and network it makes (an image
    /// built as deployed tagged apart from the one its files name); for each .NET service it starts, in fast mode its image's
    /// runtime stage running <c>dotnet /passenger/app/X.dll</c> as PID 1 over Passenger's build mounted read-only, in images
    /// mode its project's configuration for a Dockerfile's BUILD_CONFIGURATION; the development certificate and user secrets where
    /// they serve (<see cref="RunsAs"/>); one held for the debugger started held, open to Hot Reload; no job, where one is scheduled.</summary>
    public static async Task<JsonObject> OverrideAsync(ComposeModel model, string project, IReadOnlyList<DotnetService> dotnet, ContainerMode mode, IReadOnlyList<string> labels,
        IReadOnlyList<ProjectModel> projects, string state, ChosenPorts? pinned, IReadOnlyCollection<string> held,
        IReadOnlyCollection<string> modifiable, DevelopmentCertificate.Exported? certificate, EngineState engine, string? owner, ContainerTelemetry? telemetry,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> images, CancellationToken cancel, IReadOnlyList<(string Project, string File)>? loaded = null,
        ContainerStartHolds? holds = null)
    {
        JsonObject services = [];
        HashSet<string> heard = new(StringComparer.Ordinal);
        string? user = RunsAs(engine, owner);
        foreach (ComposeService service in model.Services)
        {
            JsonObject entry = new() { ["labels"] = Labels(labels) };
            if (service.Context is not null)
            {
                entry["build"] = new JsonObject { ["labels"] = Labels(labels) };
                // Built again with Passenger's labels, never under the image name its files give, which stays the person's.
                if (mode == ContainerMode.Images)
                {
                    entry["image"] = ImageOf(service, project, mode);
                    entry["pull_policy"] = "build";
                }
            }
            // A .NET service marked Don't start that another depends on runs as its files say: Passenger built nothing for it.
            if (dotnet.FirstOrDefault(d => d.Service == service.Name) is { Starts: true } built)
            {
                JsonObject environment = [];
                bool development = Development(service);
                JsonArray volumes = [];
                if (mode == ContainerMode.Fast)
                {
                    // Its own image stops at the runtime stage, tagged apart; one it only pulls (an SDK's base) runs as it is.
                    if (entry["build"] is JsonObject build)
                    {
                        if (built.Stage is { } stage)
                        {
                            build["target"] = stage;
                        }
                        entry["image"] = ImageOf(service, project, mode);
                        entry["pull_policy"] = "build";
                    }
                    entry["entrypoint"] = new JsonArray("dotnet", $"{AppFolder}/{built.Assembly}.dll");
                    entry["working_dir"] = AppFolder;
                    entry["init"] = true;
                    // The engine gives a port of its own choosing a new one at each restart: chosen once, so a browser stays right.
                    if (pinned is not null && service.Ports.Any(p => ComposeModel.HostPort(p.Published) is null))
                    {
                        entry["ports"] = new JsonArray([.. service.Ports.Select((p, i) =>
                            (JsonNode)Port(p, ComposeModel.HostPort(p.Published) is null ? pinned.Of(service.Name, i, p) : null))]);
                    }
                    volumes.Add(new JsonObject { ["type"] = "bind", ["source"] = built.Output, ["target"] = AppFolder, ["read_only"] = true });
                    if (!service.Environment.ContainsKey(AspNetCoreVariables.AspNetCoreEnvironment) && !service.Environment.ContainsKey(AspNetCoreVariables.DotnetEnvironment))
                    {
                        environment[AspNetCoreVariables.AspNetCoreEnvironment] = "Development";
                        environment[AspNetCoreVariables.DotnetEnvironment] = "Development";
                    }
                    if (development && StaticWebAssets(built, state, $"{model.Name}-{service.Name}") is { } assets)
                    {
                        foreach ((string source, string target) in assets.Mounts)
                        {
                            volumes.Add(new JsonObject { ["type"] = "bind", ["source"] = source, ["target"] = target, ["read_only"] = true });
                        }
                        environment[AspNetCoreVariables.StaticWebAssets] = assets.Manifest;
                    }
                }
                else if (built.Configuration is { } configuration && service.DockerfilePath is { } dockerfile && File.Exists(dockerfile)
                    && DockerfileStages.Read(File.ReadAllText(dockerfile)).Declares(BuildConfigurationArgument))
                {
                    JsonObject build = (JsonObject)(entry["build"] ??= new JsonObject());
                    build["args"] = new JsonObject { [BuildConfigurationArgument] = configuration };
                }
                (string Folder, string Id)? secrets = development ? UserSecrets(projects.FirstOrDefault(p => PathNames.Same(p.Path, built.Project))) : null;
                if (user is not null && (mode == ContainerMode.Fast || Serves(service) || secrets is not null))
                {
                    entry["user"] = user;
                }
                // Held until what attaches lets it go, never where nothing can; the profiler's gets no changeable code to measure.
                if (held.Contains(service.Name) && HeldStart.DebuggerOff(Started(service, images)) is null)
                {
                    foreach ((string name, string value) in HeldStart.Variables(changeable: modifiable.Contains(service.Name)))
                    {
                        environment[name] = value;
                    }
                    if (holds?.Hold(built, Started(service, images), environment, volumes) == true)
                    {
                        environment.Remove(RuntimeVariables.DefaultDiagnosticPortSuspend);
                    }
                }
                else
                {
                    holds?.LetGo(service.Name);
                }
                if (Serves(service) && certificate is { } exported)
                {
                    volumes.Add(new JsonObject { ["type"] = "bind", ["source"] = exported.Folder, ["target"] = "/https", ["read_only"] = true });
                    // PEM, its key unencrypted in the folder only the person enters, mounted read-only: no password anywhere.
                    environment[AspNetCoreVariables.CertificatePath] = $"/https/{Path.GetFileName(exported.Certificate)}";
                    environment[AspNetCoreVariables.CertificateKeyPath] = $"/https/{Path.GetFileName(exported.Key)}";
                }
                else if (Serves(service))
                {
                    OverHttp(service, environment);
                }
                // .NET reads user secrets from APPDATA first, so whichever user the app runs as finds this project's own there.
                if (secrets is { } own)
                {
                    volumes.Add(new JsonObject { ["type"] = "bind", ["source"] = own.Folder, ["target"] = $"{AppData}/Microsoft/UserSecrets/{own.Id}", ["read_only"] = true });
                    environment["APPDATA"] = AppData;
                }
                if (telemetry is not null && telemetry.Tell(service, Configured(service, built, mode, projects, images, loaded ?? []), entry, environment))
                {
                    heard.UnionWith(service.Networks);
                }
                if (volumes.Count > 0)
                {
                    entry["volumes"] = volumes;
                }
                if (environment.Count > 0)
                {
                    entry["environment"] = environment;
                }
            }
            services[service.Name] = entry;
        }
        if (telemetry is not null)
        {
            services[ContainerTelemetry.Service] = telemetry.Entry(Labels(labels), heard);
        }
        JsonObject made = new() { ["services"] = services };
        JsonObject networks = [];
        foreach ((string network, bool external) in model.Networks)
        {
            if (!external)
            {
                networks[network] = new JsonObject { ["labels"] = Labels(labels) };
            }
        }
        if (networks.Count > 0)
        {
            made["networks"] = networks;
        }
        if (model.ScheduledJobs.Count > 0)
        {
            made[JobsKey] = new JsonObject();
        }
        return made;
    }

    /// <summary>What a .NET service's configuration files give of OpenTelemetry's settings (<see cref="OtlpEnvironment.Configured"/>),
    /// as a run of its project reads them (with the files its code adds, <paramref name="loaded"/>'s) in the environment its
    /// container runs in: its files' or its image's, else in fast mode the Development Passenger gives it, as deployed its
    /// host's own default.</summary>
    private static IReadOnlyDictionary<string, ConfiguredSetting> Configured(ComposeService service, DotnetService built, ContainerMode mode, IReadOnlyList<ProjectModel> projects,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> images, IReadOnlyList<(string Project, string File)> loaded)
    {
        ConfigurationProject program = new(built.Project,
            projects.FirstOrDefault(p => PathNames.Same(p.Path, built.Project))?.Property(Passenger.Host.CarriedProperties.UserSecretsId) is { Length: > 0 } id ? id : null, [], [], [])
        {
            Loaded = [.. loaded.Where(l => PathNames.Same(l.Project, built.Project)).Select(l => l.File)],
        };
        string runsIn = mode == ContainerMode.Fast ? AspNetCoreVariables.EnvironmentOf(service.Environment.GetValueOrDefault, "Development")
            : AspNetCoreVariables.EnvironmentOf(Started(service, images), ConfigurationFiles.HostDefault);
        return OtlpEnvironment.Configured(ConfigurationFiles.ReadInRun(program, runsIn, Editors.EditorArea.ReadText), Editors.EditorArea.ReadText);
    }

    /// <summary>The override's key for the files' jobs, which it resets to none.</summary>
    private const string JobsKey = "jobs";

    /// <summary>Who a .NET service's app runs as to read what is kept for the person alone (their build, certificate and user
    /// secrets), a Linux engine keeping the host's owners on a mount: the person, <paramref name="owner"/> (their uid:gid,
    /// given on Linux); on a rootless engine, Docker or Podman, the container's root, which is the person there, its
    /// other users the person's subordinate ids. Null with no owner given, the image's own user reading them.</summary>
    private static string? RunsAs(EngineState engine, string? owner) => owner is null ? null : engine.Rootless ? "0:0" : owner;

    /// <summary>The image a service runs: one built from its folder under Passenger's own tag for the mode, else the one it names.</summary>
    private static string? ImageOf(ComposeService service, string project, ContainerMode mode) =>
        service.Context is null ? service.Image : mode == ContainerMode.Images ? $"{project}-{service.Name}:passenger" : $"{project}-{service.Name}:passenger-fast";

    /// <summary>A variable of a service's runtime as its container starts it: Compose's environment's, else its image's own.</summary>
    private static Func<string, string?> Started(ComposeService service, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> images) =>
        name => service.Environment.TryGetValue(name, out string? set) ? set : images.GetValueOrDefault(service.Name)?.GetValueOrDefault(name);

    /// <summary>The environment each service's image gives its runtime (<c>docker image inspect</c>'s Config.Env), one built
    /// from its folder built first as <c>up</c> builds it. A service whose image is not here (its build failed, which
    /// <c>up</c> then says, or one only pulled that <c>up</c> is yet to pull) is left out, its environment Compose's alone.</summary>
    private static async Task<Dictionary<string, IReadOnlyDictionary<string, string>>> ImageEnvironmentsAsync(ContainerEngine engine, IReadOnlyList<string> compose,
        string folder, IReadOnlyList<ComposeService> services, string project, ContainerMode mode, CancellationToken cancel)
    {
        Dictionary<string, IReadOnlyDictionary<string, string>> read = new(StringComparer.Ordinal);
        string[] built = [.. services.Where(s => s.Context is not null).Select(s => s.Name)];
        try
        {
            if (built.Length > 0)
            {
                await engine.RunAsync([.. compose, "build", "--", .. built], ImageLimit, cancel, folder);
            }
        }
        catch (TimeoutException)
        {
            // Still building after its limit: up builds it again, saying what it does, and the image there now is read.
        }
        foreach (ComposeService service in services)
        {
            if (ImageOf(service, project, mode) is { } image && await EnvironmentAsync(image) is { } variables)
            {
                read[service.Name] = variables;
            }
        }
        return read;

        async Task<Dictionary<string, string>?> EnvironmentAsync(string image)
        {
            JsonElement described;
            try
            {
                described = await engine.JsonAsync(["image", "inspect", image], cancel);
            }
            catch (Exception unread) when (unread is ContainerCommandException or JsonException or TimeoutException)
            {
                return null;
            }
            if (described.ValueKind != JsonValueKind.Array || described.GetArrayLength() == 0
                || JsonMembers.Value(JsonMembers.Object(described[0], "Config"), "Env") is not { ValueKind: JsonValueKind.Array } environment)
            {
                return null;
            }
            Dictionary<string, string> variables = new(StringComparer.Ordinal);
            foreach (string[] pair in environment.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()?.Split('=', 2) : null).OfType<string[]>()
                .Where(p => p.Length == 2))
            {
                variables[pair[0]] = pair[1];
            }
            return variables;
        }
    }

    /// <summary>How long a service's image may take to build before its hold is read without it.</summary>
    private static readonly TimeSpan ImageLimit = TimeSpan.FromMinutes(15);

    /// <summary>Where the container finds an ASP.NET Core app's static web assets in Development, which its build's manifest
    /// names by the host's folders (wwwroot, obj's, packages'): each folder mounted under /passenger/assets, and the manifest
    /// written again with those places into the state, mounted and named by ASPNETCORE_STATICWEBASSETS. Null for an app
    /// with none.</summary>
    [VerbatimWords("a build's static web assets manifest read wrongly, which the log names")]
    private static (IReadOnlyList<(string Source, string Target)> Mounts, string Manifest)? StaticWebAssets(DotnetService built, string state, string name)
    {
        string manifest = Path.Combine(built.Output, $"{built.Assembly}.staticwebassets.runtime.json");
        if (!File.Exists(manifest))
        {
            return null;
        }
        try
        {
            JsonObject read = JsonNode.Parse(File.ReadAllText(manifest)) as JsonObject ?? throw new JsonException("not an object");
            List<(string, string)> mounts = [];
            if (read["ContentRoots"] is JsonArray roots)
            {
                for (int i = 0; i < roots.Count; i++)
                {
                    string root = roots[i]?.GetValue<string>() ?? string.Empty;
                    string target = string.Create(CultureInfo.InvariantCulture, $"/passenger/assets/{i}/");
                    // A root the build named but never made would stop the app as it starts, as it would on this machine.
                    string source = Directory.Exists(root) ? root : Directory.CreateDirectory(Path.Combine(state, "assets", name, i.ToString(CultureInfo.InvariantCulture))).FullName;
                    mounts.Add((Path.TrimEndingDirectorySeparator(source), target.TrimEnd('/')));
                    roots[i] = target;
                }
            }
            string written = Path.Combine(state, $"{name}.staticwebassets.runtime.json");
            OwnFiles.Write(written, read.ToJsonString());
            mounts.Add((written, "/passenger/assets/manifest.json"));
            return (mounts, "/passenger/assets/manifest.json");
        }
        catch (Exception unreadable) when (unreadable is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>A service that serves HTTPS told to serve HTTP for this run, there being no certificate to give it
    /// (<see cref="DevelopmentCertificate.OverHttp"/>).</summary>
    private static void OverHttp(ComposeService service, JsonObject environment)
    {
        foreach ((string name, string value) in DevelopmentCertificate.OverHttp(service.Environment))
        {
            environment[name] = value;
        }
    }

    /// <summary>Whether a service runs in Development (as its files say, read as ASP.NET Core reads them and in any letter
    /// case, or with nothing said, as Passenger runs it), where it reads its user secrets and static web assets.</summary>
    private static bool Development(ComposeService service) =>
        string.Equals(AspNetCoreVariables.EnvironmentOf(service.Environment.GetValueOrDefault, "Development"), "Development", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a service serves HTTPS: Kestrel told so (<see cref="AspNetCoreVariables.ServesHttps"/>), or a port of
    /// HTTPS's.</summary>
    private static bool Serves(ComposeService service) => AspNetCoreVariables.ServesHttps(service.Environment) || service.Ports.Any(p => HttpsPort(p.Target));

    /// <summary>Whether a container's port is one an ASP.NET Core app serves HTTPS on in its container.</summary>
    internal static bool HttpsPort(int port) => port is 443 or 8081;

    /// <summary>Where a .NET service in its container finds its user secrets: APPDATA, which Passenger sets there.</summary>
    public const string AppData = "/passenger/appdata";

    /// <summary>The folder user secrets are kept in on this machine in place of .NET's own (APPDATA's Microsoft/UserSecrets
    /// on Windows, ~/.microsoft/usersecrets elsewhere): read for that alone, so a test's run never mounts the person's own.</summary>
    public const string UserSecretsVariable = Workspace.UserSecrets.Variable;

    /// <summary>The folder of a project's own user secrets on this machine and its id (<see cref="Workspace.UserSecrets.Of"/>),
    /// when it has an id that names one folder (no separator, never a dot or two alone) and that folder is there.</summary>
    private static (string Folder, string Id)? UserSecrets(ProjectModel? project) =>
        project is not null && Workspace.UserSecrets.Of(project.Path, project.Property(Passenger.Host.CarriedProperties.UserSecretsId), Editors.EditorArea.ReadText) is { } id
            && Workspace.UserSecrets.FolderOf(id) is { } folder && Directory.Exists(folder) ? (folder, id) : null;

    /// <summary>The <c>--label</c> words as a Compose service's labels.</summary>
    internal static JsonObject Labels(IReadOnlyList<string> words)
    {
        JsonObject labels = [];
        for (int i = 0; i + 1 < words.Count; i += 2)
        {
            if (words[i] == "--label" && words[i + 1].Split('=', 2) is [var key, var value])
            {
                labels[key] = value;
            }
        }
        return labels;
    }

    /// <summary>A port in Compose's long syntax as its model had it (the host's address, mode, name and application protocol
    /// kept), published on <paramref name="chosen"/> where Passenger chose its port.</summary>
    private static JsonObject Port(ComposePort port, int? chosen)
    {
        JsonObject written = new() { ["target"] = port.Target, ["protocol"] = port.Protocol };
        if ((chosen?.ToString(CultureInfo.InvariantCulture) ?? port.Published) is { Length: > 0 } published)
        {
            written["published"] = published;
        }
        foreach ((string key, string? value) in (ReadOnlySpan<(string, string?)>)[("host_ip", port.HostIp), ("mode", port.Mode), ("name", port.Name), ("app_protocol", port.AppProtocol)])
        {
            if (value is { Length: > 0 })
            {
                written[key] = value;
            }
        }
        return written;
    }

    /// <summary>Whether Compose takes YAML's <c>!override</c> tag (<see cref="SupportedVersions.Compose.Least"/> and later),
    /// which puts a list in place of the file's rather than beside it.</summary>
    private static bool Overrides(string? composeVersion) =>
        composeVersion is { } said && Version.TryParse(new string([.. said.TrimStart('v').TakeWhile(c => char.IsAsciiDigit(c) || c == '.')]), out Version? version)
        && version >= Version.Parse(SupportedVersions.Compose.Least);

    private static void WriteJson(string path, JsonObject json, bool overriding = false)
    {
        // A service's ports Passenger chose replace the file's (YAML's tag, on JSON's flow, which YAML reads alike).
        string text = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        text = overriding ? text.Replace("\"ports\": [", "\"ports\": !override [", StringComparison.Ordinal) : text;
        // The files' jobs taken away whole, the one empty object a service, network or job of Passenger's never is.
        text = overriding ? text.Replace($"\"{JobsKey}\": {{}}", $"\"{JobsKey}\": !reset {{}}", StringComparison.Ordinal) : text;
        // It may hold the configuration's environment: the person's alone to read.
        OwnFiles.Write(path, text);
    }

    /// <summary>A name as Compose takes a project's: lowercase letters, digits, dashes and underscores.</summary>
    public static string Slug(string name)
    {
        System.Text.StringBuilder made = new();
        foreach (char c in name.ToLowerInvariant())
        {
            made.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '-');
        }
        string slug = made.ToString().Trim('-', '_');
        while (slug.Contains("--", StringComparison.Ordinal))
        {
            slug = slug.Replace("--", "-", StringComparison.Ordinal);
        }
        return slug.Length > 0 ? slug : "app";
    }

    /// <summary>The folder's own place in the state, where its override files live.</summary>
    private static string StateFolderOf(string stateFolder, string folder) => State.ProjectState.FolderOf(stateFolder, folder);

    /// <summary>A folder's place in the state for its container runs (<see cref="ContainerPlan.State"/>), where the development
    /// certificate is exported, and which a certificate made since lets go of.</summary>
    public static string StateOf(string stateFolder, string folder) => Path.Combine(StateFolderOf(stateFolder, folder), "containers");
}

/// <summary>Compose would not read a configuration's files: what it said, for Problems' Containers tab.</summary>
public sealed class ComposeModelException(string name, string said) : LaunchException(LaunchWords.ComposeUnread(name, said))
{
    public string Said { get; } = said;
}

/// <summary>The state's files that only the person may read on macOS and Linux (the state folder itself, its logs and Local
/// History, which keeps copies of a folder's .env and appsettings files, the development certificate's copy and its
/// password, a run's override and single service's compose file, which name them and the configuration's environment, a
/// file copied out of a container), and an AppHost's folder of Aspire's secrets Passenger makes, so from the moment each
/// is made: a folder made 0700, a file 0600 as it is created, never set so after its text is in.</summary>
internal static class OwnFiles
{
    public const UnixFileMode OwnersFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public const UnixFileMode OwnersFolder = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Makes a folder only the person enters (one an earlier Passenger made, put right), before anything is
    /// written in it.</summary>
    public static void Folder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }
        Directory.CreateDirectory(path, OwnersFolder);
        File.SetUnixFileMode(path, OwnersFolder);
    }

    /// <summary>Makes a folder only the person enters where it is not there yet, with each folder above it made with it;
    /// one there already is kept as it is (<see cref="Tree"/> puts one right once).</summary>
    public static void Made(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
            return;
        }
        Directory.CreateDirectory(path, OwnersFolder);
    }

    /// <summary>Puts a folder an earlier Passenger made right with all it holds, where its own mode is not yet 0700: each
    /// folder below made 0700 and each file 0600, links passed over, the folder itself last, so one put right is known by
    /// its own mode and walked no more. One not there is left so.</summary>
    public static void Tree(string folder)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(folder) || File.GetUnixFileMode(folder) == OwnersFolder)
        {
            return;
        }
        EnumerationOptions everything = new() { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = true };
        foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", everything))
        {
            UnixFileMode own = entry is DirectoryInfo ? OwnersFolder : OwnersFile;
            if (!FileLinks.Is(entry) && entry.UnixFileMode != own)
            {
                entry.UnixFileMode = own;
            }
        }
        File.SetUnixFileMode(folder, OwnersFolder);
    }

    /// <summary>A file only the person reads, opened to append to, made where it is not there yet.</summary>
    public static FileStream Append(string path, FileShare share)
    {
        FileStreamOptions options = new() { Mode = FileMode.Append, Access = FileAccess.Write, Share = share };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnersFile;
        }
        return new FileStream(path, options);
    }

    /// <summary>Writes a file only the person reads, whole (<see cref="AtomicFile"/>): one there before is replaced, never
    /// written into, since it would keep the mode it had.</summary>
    public static void Write(string path, string text) => Write(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary><see cref="Write(string, string)"/> of bytes.</summary>
    public static void Write(string path, ReadOnlySpan<byte> bytes) => AtomicFile.Write(path, bytes, OwnersFile);

    /// <summary>A new file only the person reads, opened to be written (one there already refused).</summary>
    public static FileStream Create(string path)
    {
        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnersFile;
        }
        return new FileStream(path, options);
    }

    /// <summary>A file another program wrote in such a folder, made only the person's to read too.</summary>
    public static void Keep(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, OwnersFile);
        }
    }
}

/// <summary>A .NET service of a container run in its container, as the debugger and the profiler reach it: its container
/// reached through Passenger's tools (with its caveat, an image run under emulation), its program there (by its id there),
/// and when the container started (its log followed from then).</summary>
public sealed record ServiceInContainer(ContainerReach Reach, DotnetProcess Program, string Started);

/// <summary>A service's container as the engine says it stands: its service, state, health, published ports, the
/// container's name and its last exit code.</summary>
public sealed record ServiceState(string Service, string State, string? Health, string Ports, string? Container, int? ExitCode)
{
    /// <summary>Whether its container runs, its health then said beside its state.</summary>
    public bool Runs => State.Equals(ContainerStates.Running, StringComparison.OrdinalIgnoreCase);

    /// <summary>Running, and neither unhealthy nor still starting its health check where it has one.</summary>
    public bool IsUp => Runs && !(Health is { } health
        && (HealthStates.IsUnhealthy(health) || health.Equals(HealthStates.Starting, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether its container runs no more: it exited, or is dead.</summary>
    public bool HasEnded => State.Equals(ContainerStates.Exited, StringComparison.OrdinalIgnoreCase) || State.Equals(ContainerStates.Dead, StringComparison.OrdinalIgnoreCase);
}

/// <summary>A container configuration running, a run of services (<see cref="ServiceRun"/>) whose services run in containers:
/// its plan, Compose's watch of the services that ask for one, and each .NET service's build as it was when started, so
/// Rerun restarts only those whose build changed. Brought up by <see cref="UpAsync"/> (its words in the Run console), taken
/// down by <see cref="StopAsync"/> (<c>docker compose down</c>, its volumes kept, or only the .NET services when backing
/// services are kept). What is its own: a service restarts through Compose (<see cref="RestartAsync"/>), a hold chosen is
/// the override written again, and a service's program is in its container, reached through Passenger's tools there
/// (<see cref="ProgramAsync"/>). A UI-thread object of the session's.</summary>
public sealed class ContainerRun(ContainerPlan plan, ContainerEngine engine, ConsoleSink console) : ServiceRun
{
    private readonly Dictionary<string, string> stamps = new(StringComparer.Ordinal);
    private Process? watching;
    private Task? stopping;

    // Never disposed: a command that took its token may register on it after the run has ended.
    /// <summary>Canceled as the run is taken down (by whoever asks, whatever started it), let go of or its folder ends: its own
    /// <c>up</c>, publish and restarts end with it, whichever start or action began them. One let go of has another, for the starts
    /// asked of it since.</summary>
    private CancellationTokenSource ending = new();

    /// <summary>Whether an <c>up</c>, the start's or a restart's, was ended before it had made all it would: the engine may
    /// finish a container it was making.</summary>
    private bool cut;

    /// <summary>The <c>up</c> commands under way, the start's and restarts', each done once it has ended, having made all it
    /// would make or been ended; on the UI thread.</summary>
    private readonly List<Task> ups = [];

    /// <summary>Done once every <c>up</c> under way now has ended.</summary>
    private Task UpsEnded => Task.WhenAll([.. ups]);

    public ContainerPlan Plan { get; private set; } = plan;

    public override string Name => Plan.Name;

    public override IReadOnlyList<IRunService> Services => Plan.Dotnet;

    /// <summary>The address the browser was opened at, which a restart on an engine that chose another port changes.</summary>
    public string? Address { get; set; }

    public ContainerEngine Engine => engine;

    /// <summary>Where the container tools come from that are put in a service's container to reach its program: its session's.</summary>
    public required ContainerToolsSource Tools { get; init; }

    /// <summary>Whether it was taken down (or is being), or let go of.</summary>
    public override bool IsStopped => stopping is not null;

    /// <summary>Whether Detach let go of it (<see cref="LetGo"/>), its containers left running.</summary>
    public bool IsLetGo { get; private set; }

    /// <summary>Whether an <c>up</c> of it is under way, its start's or a restart's.</summary>
    public bool IsComingUp => !UpsEnded.IsCompleted;

    /// <summary>Detach: it is no longer under way, as Stop leaves it, taking nothing down: Compose's watch ended, and its
    /// containers left running as the folder's (<see cref="FolderContainers"/>), which the folder's end takes down. A service started
    /// again since runs unheld, as nothing attaches to it.</summary>
    public void LetGo()
    {
        if (stopping is not null)
        {
            return;
        }
        if (watching is { } watch)
        {
            ChildProcesses.Kill(watch);
            watching = null;
        }
        IsLetGo = true;
        stopping = Task.CompletedTask;
        ending.Cancel();
        ending = new();
        HoldNothing();
    }

    /// <summary>Done once <see cref="StopAsync"/> has had the engine take it down.</summary>
    public Task Stopped => stopping ?? Task.CompletedTask;

    /// <summary>The services whose container was made held (the override in force when it was made said so), which
    /// <c>docker compose restart</c> holds again whatever was chosen since: one chosen otherwise is made anew instead.</summary>
    private readonly HashSet<string> madeHeld = new(StringComparer.Ordinal);

    protected override void MadeHeld(string service) => madeHeld.Add(service);

    /// <summary>Whether a service started by the engine alone would not run as the run has it: its container was made held, and
    /// waits at its start for what attaches, or it was attached to as it ran.</summary>
    public bool StartsByRun(string service) => madeHeld.Contains(service) || HeldFor(service) is not null || AttachedRunning.Contains(service);

    /// <summary>The .NET services it left unstarted (marked Don't start) and has started since, which a Rerun or a start of its
    /// configuration that takes its place starts again with the rest.</summary>
    public IReadOnlyCollection<string> StartedLater
    {
        get => startedLater;
        init => startedLater.UnionWith(value);
    }

    private readonly HashSet<string> startedLater = new(StringComparer.Ordinal);

    /// <summary>Services started later whose container no <c>up</c> has made yet: their next restart makes it.</summary>
    private readonly HashSet<string> unmade = new(StringComparer.Ordinal);

    /// <summary>Services held at their next start for the profiler alone (a later start's Profile), whose recording lets them go.</summary>
    private readonly HashSet<string> heldOnce = new(StringComparer.Ordinal);

    /// <summary>A .NET service marked Don't start, not started since.</summary>
    public override bool LeftUnstarted(IRunService service) => Dotnet(service).Action == ServiceStart.DontStart;

    /// <summary>A service of a container run left unstarted is started by the Containers window's Start, or its own Run, Debug
    /// or Profile.</summary>
    public static Words StartsService => LaunchWords.ContainerServiceStarts;

    public override Words StartsIt => StartsService;

    /// <summary>The .NET services it left unstarted, by name, which the Containers window lists as not started.</summary>
    public IReadOnlyList<string> Unstarted => [.. Plan.Dotnet.Where(d => d.Action == ServiceStart.DontStart).Select(d => d.Service)];

    public override Words? WhyNotStartedLater(IRunService service) => LeftUnstarted(service) ? Dotnet(service).Unfit : null;

    /// <summary>A service it left unstarted started from now by its next restart (<c>up --detach --no-deps</c>, its image built
    /// first as deployed): the plan runs it from Passenger's build, which in fast mode must be there to run.</summary>
    public override Words? StartLater(IRunService service, bool profiled)
    {
        DotnetService dotnet = Dotnet(service);
        if (!LeftUnstarted(service))
        {
            return null;
        }
        if (dotnet.Unfit is { } unfit)
        {
            return unfit;
        }
        if (Plan.Mode == ContainerMode.Fast && !File.Exists(Path.Combine(dotnet.Output, dotnet.Assembly + ".dll")))
        {
            return LaunchWords.ServiceNotBuiltToStart(service.Name, dotnet.Assembly + ".dll", dotnet.Output);
        }
        Plan = Plan.StartingLater([service.Name]);
        startedLater.Add(service.Name);
        unmade.Add(service.Name);
        if (profiled)
        {
            heldOnce.Add(service.Name);
        }
        return null;
    }

    /// <summary>A hold chosen takes effect as the override, written again, says it at the service's next restart.</summary>
    protected override Task HoldsChangedAsync(CancellationToken cancel) => WriteOverrideAsync(cancel);

    /// <summary>The override as the holds chosen say, each held service's code open to Hot Reload (one held for the profiler
    /// alone, not).</summary>
    private Task WriteOverrideAsync(CancellationToken cancel) => Plan.WriteOverride([.. HeldNames.Union(heldOnce)], [.. HeldNames], Certificate, cancel);

    /// <summary>In fast mode a service's container runs the build here, which an edit's restart builds first; as deployed,
    /// its restart builds its image.</summary>
    public override bool BuildsBeforeRestart => Plan.Mode == ContainerMode.Fast;

    public override WorkspaceModel? Workspace => Plan.Workspace;

    /// <summary>In fast mode, while its build here is the one it started on; as deployed, a restart builds its image again.</summary>
    public override bool RestartsOnItsBuild(IRunService service) => Plan.Mode == ContainerMode.Fast && Changed().All(d => d.Service != service.Name);

    /// <summary>As deployed, a restart builds its services' images again from the files on disk.</summary>
    public override bool BuildsAsItRestarts => Plan.Mode == ContainerMode.Images;

    /// <summary>In the run's console, beside the services' logs, named for the service.</summary>
    public override void Say(IRunService service, Words line, bool error) => console.Say(ContainerWords.ServiceSays(Words.Verbatim(service.Name), line), error);

    public override bool Refused(Exception failure) => failure is IOException or UnauthorizedAccessException or ContainerToolsException or ContainerCommandException
        or TimeoutException;

    /// <summary>A run that starts one service (a gutter icon's configuration) is named for it already.</summary>
    public override string NameOf(IRunService service) => Plan.Start is [{ } only] && only == service.Name ? Name : base.NameOf(service);

    /// <summary>The run's .NET service by its name in the run.</summary>
    private DotnetService Dotnet(IRunService service) => Plan.Dotnet.First(d => d.Service == service.Name);

    /// <summary>Why each service's program was not reached, by service, as last said in the run's console with its container
    /// and that container's start: a lookup made again in the same start says it no more.</summary>
    private readonly Dictionary<string, string> unreachedSaid = new(StringComparer.Ordinal);

    /// <summary>A service's program in its container once Compose has started it, reached through Passenger's tools there:
    /// the adapter run there over docker exec, its console the container's log since its start, its paths mapped back in
    /// images mode; the profiler's tools there too.</summary>
    public override async Task<ServiceProgram?> ProgramAsync(IRunService service, Task up, CancellationToken stop)
    {
        DotnetService dotnet = Dotnet(service);
        ServiceInContainer? found;
        try
        {
            found = await ThereAsync(dotnet, up, stop);
            reached[service.Name] = found is null ? string.Empty : $"{found.Reach.Container}\n{found.Started}";
        }
        catch (Exception failed) when (failed is ContainerToolsException or ContainerCommandException or FileNotFoundException or TimeoutException or JsonException)
        {
            throw new ServiceUnreachedException(RefusedException.Of(failed), failed);
        }
        finally
        {
            toReach.Remove(service.Name);
        }
        if (found is not { } there)
        {
            return null;
        }
        if (there.Program.WhyNot is { } unreached)
        {
            // In the run's console, which still says it once a later word has taken the status bar's place; once a start.
            string said = $"{there.Reach.Container}\n{there.Started}\n{unreached.English}";
            if (unreachedSaid.GetValueOrDefault(service.Name) != said)
            {
                unreachedSaid[service.Name] = said;
                Say(service, unreached, error: false);
            }
        }
        ContainerPaths paths = Plan.Mode == ContainerMode.Images ? dotnet.Paths : ContainerPaths.None;
        AdapterPlace place = there.Reach.Adapter(there.Program.Program, paths) with
        {
            Output = () => engine.Command(["logs", "--follow", "--since", there.Started, there.Reach.Container]),
        };
        return new ServiceProgram(there.Program.Id, place, ProfilePlaceOf(dotnet, there))
        {
            WhyNot = there.Program.WhyNot,
            Notes = [.. ((Words?[])[there.Program.Note, there.Reach.Emulated]).OfType<Words>()],
            Caveat = there.Reach.Emulated,
            HotReload = there.Program.HotReload,
        };
    }

    /// <summary>A service of the run in its container, once Compose has started it (null when Compose ended without it):
    /// reached through Passenger's tools there (<see cref="ContainerTools.ReachAsync"/>, each stage of putting them in said
    /// in the run's console), its program by its assembly as the tools list it there, and when its container started. Off
    /// the UI thread.</summary>
    public Task<ServiceInContainer?> ThereAsync(DotnetService service, Task up, CancellationToken stop)
    {
        ContainerToolsSource source = Tools;
        string? told = null;
        return BackgroundWork.Run(async () =>
        {
            string? container = await ContainerOfAsync(engine, Plan, service.Service, up, stop);
            if (container is null)
            {
                return null;
            }
            ContainerReach reach = await ContainerTools.ReachAsync(engine, container, source, Told, stop);
            DotnetProcess program = await HeldProgramAsync(reach, service, stop);
            // As JSON, RFC 3339 either way: Podman's own docker writes the time itself in Go's words, which its logs --since refuses.
            ChildResult started = await engine.RunAsync(["inspect", "-f", "{{json .State.StartedAt}}", container], cancel: stop);
            return (ServiceInContainer?)new ServiceInContainer(reach, program, started.Output.Trim().Trim('"'));
        }, stop);

        void Told(Words said)
        {
            // A line a stage: a download's percentages are a status's, not the console's.
            if (!Updates.ReleaseAssets.IsProgress(said) && said.English != told)
            {
                told = said.English;
                Say(service, said, error: false);
            }
        }
    }

    /// <summary>Where the profiler records a service of the run: Passenger's tools in its container over docker exec, its
    /// PDBs' paths made this machine's through the service's map in images mode (in fast mode they are this machine's).</summary>
    public Profiler.ProfilePlace ProfilePlaceOf(DotnetService service, ServiceInContainer there) =>
        there.Reach.Recorder(Plan.Mode == ContainerMode.Images ? service.Paths : ContainerPaths.None);

    /// <summary>A service's container once Compose has started it (null when Compose ended without it).</summary>
    internal static async Task<string?> ContainerOfAsync(ContainerEngine engine, ContainerPlan plan, string service, Task up, CancellationToken stop)
    {
        while (true)
        {
            bool ended = up.IsCompleted;
            ChildResult found = await engine.RunAsync([.. plan.Compose, "ps", "-q", "--", service], cancel: stop);
            if (found.Succeeded && found.FirstLine is { Length: > 0 } container)
            {
                return container;
            }
            if (ended)
            {
                return null;
            }
            await Task.WhenAny(up, Task.Delay(TimeSpan.FromMilliseconds(300), stop));
            stop.ThrowIfCancellationRequested();
        }
    }

    /// <summary>The container of each service last reached for the debugger or the profiler, and when it had started, by service.</summary>
    private readonly Dictionary<string, string> reached = new(StringComparer.Ordinal);

    /// <summary>The services this run's own restart started, which it is yet to reach.</summary>
    private readonly HashSet<string> toReach = new(StringComparer.Ordinal);

    private Action<IRunService>? startedAgain;

    /// <summary>What ends the looks under way for the services attached to; the default before the first.</summary>
    private CancellationToken looksUntil;

    /// <summary>The start of each service's container last taken up as its engine's own, by service.</summary>
    private readonly Dictionary<string, string> takenAgain = new(StringComparer.Ordinal);

    /// <summary>Brings the next look at the containers forward (<see cref="LookSoon"/>).</summary>
    private TaskCompletionSource sooner = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>How often each service's container was started by its engine alone since this run last started it.</summary>
    private readonly Dictionary<string, int> engineStarts = new(StringComparer.Ordinal);

    /// <summary>Counts a start of a service's container by its engine alone: which it is since this run last started it, from one.</summary>
    public int CountStart(IRunService service) => engineStarts[service.Name] = engineStarts.GetValueOrDefault(service.Name) + 1;

    /// <summary>Tells <paramref name="started"/>, on the UI thread, of each service held at its start or attached to as it ran whose
    /// container its engine started by itself (its <c>restart:</c> policy, a <c>docker restart</c>), which waits there or runs
    /// on with no debugger (#4348). Told from the containers' own state, looked at from the first attach until the run ends or is
    /// let go of: an event may come before the engine's are followed, and a session outlive its program.</summary>
    public void FollowStarts(Action<IRunService> started)
    {
        startedAgain = started;
        LookSoon();
        if (looksUntil != ending.Token)
        {
            looksUntil = ending.Token;
            IdeErrors.Observe(LookForStartsAsync(ending.Token));
        }
    }

    /// <summary>Has the containers looked at now, and a few times soon after: one was attached to, its session ended, or the engine says
    /// one started.</summary>
    public void LookSoon()
    {
        UiThread.Check();
        sooner.TrySetResult();
    }

    /// <summary>The waits between looks after one brought forward, in seconds, the last for as long as nothing happens: each look is one
    /// <c>docker inspect</c> of every service attached to.</summary>
    private static readonly int[] Looks = [1, 2, 4, 8, 16, 30];

    private async Task LookForStartsAsync(CancellationToken over)
    {
        using IDisposable following = engine.Follow(told =>
        {
            // The engine's events followed anew: what it did meanwhile wasn't heard.
            if (told is { Type: ContainerEngine.EngineEvent, Action: "started" }
                || told is { Type: "container", Action: "start" } && told.Attributes.GetValueOrDefault(ComposeLabels.Project) == Plan.ProjectName)
            {
                UiThread.Post(LookSoon);
            }
        });
        try
        {
            for (int look = 0; ; look++)
            {
                await Task.WhenAny(sooner.Task, Task.Delay(TimeSpan.FromSeconds(Looks[Math.Min(look, Looks.Length - 1)]), over));
                over.ThrowIfCancellationRequested();
                if (sooner.Task.IsCompleted)
                {
                    sooner = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    look = -1;
                }
                await Task.WhenAll([UpsEnded, .. restarts]).WaitAsync(over);
                await LookAsync(over);
            }
        }
        catch (OperationCanceledException)
        {
            // The run ended, or was let go of.
        }
    }

    /// <summary>Looks whether the container of any service attached to runs by another start than the one attached to.</summary>
    private async Task LookAsync(CancellationToken over)
    {
        string[] containers = [.. reached.Where(r => r.Value.Length > 0 && Attaches(r.Key)).Select(r => r.Value.Split('\n')[0])];
        if (containers.Length == 0)
        {
            return;
        }
        ChildResult asked;
        try
        {
            asked = await BackgroundWork.Run(() => engine.RunAsync(["inspect", "-f", "{{.Id}} {{.State.Running}} {{json .State.StartedAt}}", .. containers], ContainerEngine.AskLimit, over));
        }
        catch (Exception unread) when (unread is TimeoutException or FileNotFoundException or System.ComponentModel.Win32Exception)
        {
            // The next look asks again.
            return;
        }
        // One of them gone fails the command, which still answers for the rest.
        foreach (string line in asked.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // A start of this run's own is attached to by what made it, now or already.
            if (line.Split(' ', 3) is [{ } id, "true", { } at] && at.Trim('"') is { } start
                && reached.FirstOrDefault(r => r.Value.Split('\n') is [{ Length: > 0 } was, { } when] && id.StartsWith(was, StringComparison.Ordinal) && when != start).Key is { } name
                && Attaches(name) && takenAgain.GetValueOrDefault(name) != start && ServiceNamed(name) is { } service)
            {
                takenAgain[name] = start;
                startedAgain?.Invoke(service);
            }
        }

        bool Attaches(string name) => !over.IsCancellationRequested && !IsStopped && restarts.Count == 0 && !IsComingUp && !toReach.Contains(name)
            && ServiceNamed(name) is { } service && (HeldFor(service) is not null || AttachedRunning.Contains(KeyOf(service)));
    }

    /// <summary>The services .NET's own hold holds at their start whose files have the engine start them again by itself: it would
    /// leave them waiting with nobody there.</summary>
    public IReadOnlyList<string> WaitWhenRestarted => [.. madeHeld.Where(s => Plan.Holds?.Holds(s) != true && Plan.RestartedByEngine.Contains(s)).Order(StringComparer.Ordinal)];

    /// <summary>A service's hold, once what it was held for has come and is not to come again (the profiler).</summary>
    public override void HoldTaken(IRunService service) => Plan.Holds?.LetGo(service.Name);

    /// <summary>The service's program in its container as the tools list it once its runtime has loaded: held at its start
    /// for the debugger (or, its debugger turned off, saying why), by its assembly; given up on after a minute.</summary>
    internal static async Task<DotnetProcess> HeldProgramAsync(ContainerReach reach, DotnetService service, CancellationToken stop)
    {
        Deadline until = Deadline.In(TimeSpan.FromMinutes(1));
        string assembly = $"{service.Assembly}.dll";
        while (true)
        {
            IReadOnlyList<DotnetProcess> there = await reach.ProcessesAsync(stop);
            if ((there.FirstOrDefault(p => p.CommandLine.Contains(assembly, StringComparison.OrdinalIgnoreCase)) ?? (there is [{ } only] ? only : null)) is { } program)
            {
                return program;
            }
            if (until.Passed)
            {
                throw new ContainerToolsException(ContainerWords.ProgramNotStarted(Words.Verbatim(assembly), Words.Verbatim(reach.Container)));
            }
            await Task.Delay(TimeSpan.FromMilliseconds(250), stop);
        }
    }

    /// <summary>Brings it up as <c>docker compose up --detach --wait</c> (images built as Compose says in images mode, run again
    /// with new ports where a port Passenger chose was taken), its words in the console as they come: null once every service
    /// is up (healthy where it has a check), else what went wrong. <paramref name="alongside"/> runs while it comes up (the
    /// debugger attaching to the services held at their start, which no wait would see healthy before it lets them go): its
    /// problem ends the command. Canceled, the command is ended.</summary>
    public async Task<Words?> UpAsync(CancellationToken cancel, Func<Task, CancellationToken, Task<Words?>>? alongside = null)
    {
        Stamp();
        Plan.Holds?.Keep(ending.Token);
        List<string> words = [.. Plan.Compose, "up", "--detach", "--wait"];
        if (Plan.Mode == ContainerMode.Images)
        {
            words.Add("--build");
        }
        words.AddRange(Plan.Start.Count > 0 ? ["--", .. Plan.Start] : []);
        using CancellationTokenSource upEnding = CancellationTokenSource.CreateLinkedTokenSource(cancel, ending.Token);
        ending.Token.ThrowIfCancellationRequested();
        Task<ChildResult> coming = UpCommandAsync(words, upEnding.Token);
        ChildResult up;
        try
        {
            if (alongside is not null && await alongside(coming, upEnding.Token) is { } unattached)
            {
                await EndedAsync();
                return unattached;
            }
            up = await coming;
        }
        catch (OperationCanceledException)
        {
            // Stopped as it came up: Compose ends first, or it would go on making containers after Stop took the others.
            await EndedAsync();
            throw;
        }

        async Task EndedAsync()
        {
            cut = true;
            await upEnding.CancelAsync();
            try
            {
                await coming;
            }
            catch (OperationCanceledException)
            {
                // Ended for the attach that failed, or the Stop, which say why.
            }
        }
        if (!up.Succeeded)
        {
            // What the services said before they ended is why, which the down that follows would take with them.
            await StreamAsync([.. Plan.Compose, "logs", "--no-color", "--tail", "40"], cancel);
            string last = up.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => !ContainerEngine.ProviderFailed(l)).ToArray()
                is { Length: > 0 } lines
                ? lines.LastOrDefault(l => l.Contains("rror", StringComparison.Ordinal)) ?? lines[^1] : ExitCodes.Said(up.ExitCode);
            return LaunchWords.DidNotComeUp(Plan.Name, ContainerSecrets.InSaid(last, Plan.Folder));
        }
        if (Plan.Watched.Count > 0)
        {
            await WatchAsync();
        }
        if (Plan.Telemetry is { } dashboard)
        {
            (telemetry, Words? why) = await dashboard.ReadAsync(engine, Plan.Compose, Plan.Folder, cancel);
            if (why is not null)
            {
                Notes.Add(LaunchWords.NoLogsAndTraces(why));
            }
        }
        return null;
    }

    /// <summary>An <c>up</c> run into the console, run again while it fails naming a port Passenger chose, which something on
    /// this machine bound after it was chosen: each such port chosen again (<see cref="ChosenPorts.Again"/>), said in the
    /// console, and the override written again, so <c>up</c> makes those services anew on their new ports and leaves the rest
    /// as it made them, their images as it built them. Tried <see cref="UpTries"/> times at most, the last one's failure the run's.
    /// Under way until it ends (<see cref="ups"/>), which Stop and the folder's end wait out; never begun once canceled.</summary>
    private async Task<ChildResult> UpCommandAsync(IReadOnlyList<string> words, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ups.Add(ended.Task);
        try
        {
            for (int tried = 1; ; tried++)
            {
                ChildResult up = await StreamAsync(tried == 1 ? words : [.. words.Take(Plan.Compose.Count + 1), "--no-build", .. words.Skip(Plan.Compose.Count + 1).Where(w => w != "--build")],
                    cancel);
                if (up.Succeeded || tried == UpTries || Plan.Ports?.Again(up.Output) is not { Count: > 0 } again)
                {
                    return up;
                }
                foreach ((string service, int was, int now) in again)
                {
                    console.Say(ContainerWords.PortTakenFirst(Words.Verbatim(service), Words.Verbatim(was.ToString(CultureInfo.InvariantCulture)),
                        Words.Verbatim(now.ToString(CultureInfo.InvariantCulture))));
                }
                try
                {
                    await Plan.WriteOverrideAgain(cancel);
                }
                catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
                {
                    console.Say(ContainerWords.OverrideUnwritten(RefusedException.Of(unwritten)), error: true);
                    return up;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ended before it had made all it would: a take-down after it looks again.
            cut = true;
            throw;
        }
        finally
        {
            ups.Remove(ended.Task);
            ended.TrySetResult();
        }
    }

    /// <summary>How many times an <c>up</c> is run while the ports Passenger chose are found taken.</summary>
    private const int UpTries = 4;

    private TelemetrySource? telemetry;

    /// <summary>Its dashboard's telemetry API once up, while it runs (its configuration's Collect logs and traces).</summary>
    public override TelemetrySource? Telemetry => IsStopped ? null : telemetry;

    /// <summary>Compose's own watch of the services that declare <c>develop.watch</c>, while the run lasts.</summary>
    private async Task WatchAsync()
    {
        try
        {
            ProcessStartInfo start = engine.Command([.. Plan.Compose, "watch", "--no-up", "--", .. Plan.Watched], Plan.Folder);
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            // Its fork off the window's thread (#441); a run stopped meanwhile, whose stop found no watch, ends it here.
            Process started = await ChildProcesses.StartAsync(start);
            if (IsStopped)
            {
                ChildProcesses.Kill(started);
                return;
            }
            watching = started;
            Task pumped = Task.WhenAll(console.PumpAsync(ChildProcesses.Output(started), ConsoleStream.Output), console.PumpAsync(ChildProcesses.Errors(started), ConsoleStream.Output));
            IdeErrors.Observe(Ended());

            // A watch that ends while the run lasts says so, rather than leaving its files unsynced unsaid.
            async Task Ended()
            {
                await pumped;
                await started.WaitForExitAsync();
                if (watching == started && !IsStopped)
                {
                    console.Say(ContainerWords.WatchEnded(Words.Verbatim(string.Join(", ", Plan.Watched)), ExitCodes.Words(started.ExitCode)), error: true);
                }
            }
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            console.Say(ContainerWords.WatchUnstarted(RefusedException.Of(failed)), error: true);
        }
    }

    /// <summary>The <c>docker compose logs -f</c> words that follow every service's output into the Run console.</summary>
    public IReadOnlyList<string> Logs => [.. Plan.Compose, "logs", "--follow", "--no-color", "--tail", "all", .. Logged];

    /// <summary>The services the Run console follows: every one but Passenger's dashboard, whose records are the Telemetry
    /// view's and whose own log names a login address of its container's, not this machine's.</summary>
    private IReadOnlyList<string> Logged => Plan.Telemetry is null ? [] : ["--", .. Plan.Dotnet.Select(d => d.Service), .. Plan.Backing];

    /// <summary>The workspace folder whose label is on what the run made (<see cref="FolderContainers"/>), by which Stop
    /// finds what is its own to take down.</summary>
    public string? LabelledFor { get; init; }

    /// <summary>The development certificate its HTTPS services take, which every override it writes keeps; null when they
    /// serve HTTP for this run, or it has none to serve.</summary>
    public DevelopmentCertificate.Exported? Certificate { get; init; }

    /// <summary>Takes it down: Compose's watch ended, then, once <paramref name="first"/> is done (its debugged services'
    /// sessions ended, so no debugger loses its container under it), the containers and networks it made, by this machine's,
    /// process's and folder's labels (volumes kept, and never the person's own of the same Compose project, which
    /// <c>docker compose down --remove-orphans</c> would take), or only its .NET services' when backing services are kept;
    /// once, whoever asks. Off the UI thread.</summary>
    public Task StopAsync(Task? first = null)
    {
        if (stopping is not null)
        {
            return stopping;
        }
        if (watching is { } watch)
        {
            ChildProcesses.Kill(watch);
            watching = null;
        }
        IReadOnlyList<string>? only = Plan.KeepBacking && Plan.Backing.Count > 0
            ? [.. Plan.Dotnet.Select(d => d.Service), .. Plan.Telemetry is null ? [] : (string[])[ContainerTelemetry.Service]] : null;
        Task up = UpsEnded;
        bool coming = !up.IsCompleted || cut;
        stopping = BackgroundWork.Run(async () =>
        {
            // Compose still bringing it up or making a service anew (ended just below) makes no container after the take-down's look.
            await Task.WhenAny(Task.WhenAll(first ?? Task.CompletedTask, up), Task.Delay(TimeSpan.FromSeconds(10)));
            await FolderContainers.TakeDownAsync(engine, Plan.Compose, LabelledFor, $"as {Plan.Name} stopped", only);
            if (coming)
            {
                // Stopped as an up made containers: one the engine was still making as Compose ended is taken too.
                await Task.Delay(TimeSpan.FromSeconds(2));
                await FolderContainers.TakeDownAsync(engine, Plan.Compose, LabelledFor, $"as {Plan.Name} stopped", only);
            }
        });
        // After stopping is set: a caller its end wakes at once asks again and is given the same take-down.
        ending.Cancel();
        return stopping;
    }

    /// <summary>Lets go of what the run started on this machine (Compose's watch, and its <c>up</c> or restart under way,
    /// ended) as the folder ends; its containers go with the folder's (<see cref="FolderContainers"/>), once the task given
    /// back is done: every <c>up</c> under way, the start's or a restart's, has ended, making nothing after their take-down
    /// looks.</summary>
    public Task Abandon()
    {
        if (watching is { } watch)
        {
            ChildProcesses.Kill(watch);
            watching = null;
        }
        Task up = UpsEnded;
        ending.Cancel();
        return up;
    }

    /// <summary>The .NET services whose build changed since they started (or were last restarted), Rerun's to restart.</summary>
    public IReadOnlyList<DotnetService> Changed() =>
        [.. Plan.Running.Where(d => !stamps.TryGetValue(d.Service, out string? was) || was != BuiltInputs.Stamp(d.Output))];

    /// <summary>Restarts services (their containers kept, the same mount reading the new build), saying so in the console
    /// (<paramref name="why"/>, else that their build changed). A service whose container was made held, or unheld, other
    /// than as it is now chosen is made anew from the override, as are all of them in images mode, from an image built again
    /// from its Dockerfile.</summary>
    public override Task<Words?> RestartAsync(IReadOnlyList<IRunService> services, CancellationToken cancel, Words? why = null, bool build = false) =>
        Restarting(() => RestartNowAsync(services, cancel, why));

    /// <summary>A restart, known to be under way until it ends (<see cref="StillUpAsync"/> waits it out).</summary>
    private async Task<Words?> Restarting(Func<Task<Words?>> restart)
    {
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        restarts.Add(ended.Task);
        try
        {
            return await restart();
        }
        finally
        {
            restarts.Remove(ended.Task);
            ended.TrySetResult();
        }
    }

    /// <summary>The restarts under way, on the UI thread.</summary>
    private readonly List<Task> restarts = [];

    /// <summary>Whether any of its containers is up once the restarts under way have ended (one made anew has none up for a
    /// moment): what tells a log that ended by itself from one that ended as its services did.</summary>
    public async Task<bool> StillUpAsync(CancellationToken cancel)
    {
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, ending.Token);
        while (restarts.Count > 0)
        {
            await Task.WhenAll(restarts.ToArray()).WaitAsync(stop.Token);
        }
        return (await StatesAsync(stop.Token)).Any(s => s.State is ContainerStates.Running or ContainerStates.Restarting or ContainerStates.Created or ContainerStates.Paused);
    }

    /// <summary>The <c>docker compose logs -f</c> words that follow every service's output again from <paramref name="since"/>
    /// (RFC 3339), after the run's log ended while its services ran.</summary>
    public IReadOnlyList<string> LogsSince(string since) => [.. Plan.Compose, "logs", "--follow", "--no-color", "--since", since, .. Logged];

    private async Task<Words?> RestartNowAsync(IReadOnlyList<IRunService> services, CancellationToken cancel, Words? why)
    {
        if (services.Count == 0)
        {
            console.Say(ContainerWords.NoBuildChanged);
            return null;
        }
        Words named = Words.Verbatim(string.Join(", ", services.Select(s => s.Name)));
        Words because = why ?? ContainerWords.BuildsChanged(services.Count);
        console.Say(services.All(s => unmade.Contains(s.Name)) ? ContainerWords.StartingBecause(named, because) : ContainerWords.RestartingBecause(named, because));
        // One started later has no container yet: made, as one whose hold changed since it was made is made anew.
        List<string> made = [.. services.Select(s => s.Name).Where(s => Plan.Mode == ContainerMode.Images || unmade.Contains(s)
            || madeHeld.Contains(s) != (HeldFor(s) is not null || heldOnce.Contains(s)))];
        List<string> kept = [.. services.Select(s => s.Name).Except(made)];
        // One whose hold was taken back since is held again in the container it has.
        if (made.Count > 0 || kept.Any(s => HeldFor(s) is not null && Plan.Holds?.Holds(s) != true))
        {
            await WriteOverrideAsync(cancel);
            Plan.Holds?.Keep(ending.Token);
        }
        // Stop of the run ends its restart too, whoever asked for it.
        using CancellationTokenSource restartEnding = CancellationTokenSource.CreateLinkedTokenSource(cancel, ending.Token);
        HashSet<string> succeeded = new(StringComparer.Ordinal);
        Words? failed = await RestartEachAsync(restartEnding.Token);
        // Only those restarted run the build they have now: one whose restart failed, or another's that changed meanwhile, is still Rerun's.
        Stamp(services.Select(Dotnet).Where(d => succeeded.Contains(d.Service)));
        return failed;

        async Task<Words?> RestartEachAsync(CancellationToken stop)
        {
            foreach ((List<string> named, IReadOnlyList<string> words, bool up) in ((List<string>, IReadOnlyList<string>, bool)[])[
                (kept, [.. Plan.Compose, "restart", "--", .. kept], false),
                // As deployed, a service's image is built again from its Dockerfile and its container made anew from it.
                (made, [.. Plan.Compose, "up", "--detach", .. Plan.Mode == ContainerMode.Images ? (string[])["--build"] : [], "--no-deps", "--force-recreate", "--", .. made], true)])
            {
                if (named.Count == 0)
                {
                    continue;
                }
                ChildResult restarted = up ? await UpCommandAsync(words, stop) : await StreamAsync(words, stop);
                if (!restarted.Succeeded)
                {
                    return LaunchWords.ServicesDidNotRestart(Plan.Name, words[Plan.Compose.Count], ExitCodes.Words(restarted.ExitCode));
                }
                foreach (string service in named)
                {
                    // Held for the profiler alone, once: its recording lets it go, and its next restart makes it anew unheld.
                    bool forProfiler = heldOnce.Remove(service);
                    if (forProfiler || HeldFor(service) is not null)
                    {
                        madeHeld.Add(service);
                    }
                    else
                    {
                        madeHeld.Remove(service);
                    }
                    if (forProfiler || HeldFor(service) is not null || AttachedRunning.Contains(service))
                    {
                        toReach.Add(service);
                    }
                    engineStarts.Remove(service);
                    unmade.Remove(service);
                    succeeded.Add(service);
                }
            }
            return null;
        }
    }

    private void Stamp(IEnumerable<DotnetService>? services = null)
    {
        foreach (DotnetService service in services ?? Plan.Running)
        {
            stamps[service.Service] = BuiltInputs.Stamp(service.Output);
        }
    }

    /// <summary>Restarts services the run does not build (its backing services) as they are, or starts those that were stopped
    /// (<paramref name="start"/>), saying so in the console; null once done, else why not. Stop of the run ends it.</summary>
    public Task<Words?> RestartOthersAsync(IReadOnlyList<string> services, CancellationToken cancel, bool start = false) => services.Count == 0 ? Task.FromResult<Words?>(null)
        : Restarting(async () =>
        {
            using CancellationTokenSource restartEnding = CancellationTokenSource.CreateLinkedTokenSource(cancel, ending.Token);
            string command = start ? "start" : "restart";
            ChildResult restarted = await StreamAsync([.. Plan.Compose, command, "--", .. services], restartEnding.Token);
            return restarted.Succeeded ? null : LaunchWords.ServicesDidNotRestart(Plan.Name, Words.Verbatim(command), ExitCodes.Words(restarted.ExitCode));
        });

    /// <summary>The services' state as the engine says it now, for an agent.</summary>
    public async Task<IReadOnlyList<ServiceState>> StatesAsync(CancellationToken cancel)
    {
        IReadOnlyList<JsonElement> rows = await engine.JsonLinesAsync([.. Plan.Compose, "ps", "--all", "--format", "json"], cancel);
        return [.. rows.Select(r => new ServiceState(JsonMembers.Scalar(r, "Service") ?? string.Empty, JsonMembers.Scalar(r, "State") ?? string.Empty,
            JsonMembers.Scalar(r, "Health") is { Length: > 0 } health ? health : null,
            JsonMembers.Scalar(r, "Publishers") is null ? JsonMembers.Scalar(r, "Ports") ?? string.Empty : Ports(r), JsonMembers.Scalar(r, "Name"),
            int.TryParse(JsonMembers.Scalar(r, "ExitCode"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int code) ? code : null))];

        static string Ports(JsonElement row) => JsonMembers.Value(row, "Publishers") is { ValueKind: JsonValueKind.Array } publishers
            ? string.Join(", ", publishers.EnumerateArray().Where(p => JsonMembers.Scalar(p, "PublishedPort") is not (null or "0"))
                .Select(p => $"{JsonMembers.Scalar(p, "PublishedPort")}->{JsonMembers.Scalar(p, "TargetPort")}/{JsonMembers.Scalar(p, "Protocol")}").Distinct())
            : string.Empty;
    }

    /// <summary>Where a .NET service of the run answers HTTP from this machine: the port the engine published for its
    /// container's ASP.NET Core port (8080, else 80, else the first it published), on the engine's machine
    /// (<see cref="ContainerPort.LinkOn"/>); null when it is not started or publishes none.</summary>
    public override async Task<string?> AddressAsync(IRunService started, CancellationToken cancel)
    {
        if (Plan.Dotnet.FirstOrDefault(s => s.Starts && s.Service == started.Name) is not { } service)
        {
            return null;
        }
        IReadOnlyList<JsonElement> rows = await engine.JsonLinesAsync([.. Plan.Compose, "ps", "--format", "json", "--", service.Service], cancel);
        List<ContainerPort> published = [.. rows.SelectMany(r => JsonMembers.Value(r, "Publishers") is { ValueKind: JsonValueKind.Array } publishers
                ? publishers.EnumerateArray() : Enumerable.Empty<JsonElement>())
            .Where(p => JsonMembers.Scalar(p, "PublishedPort") is not (null or "0"))
            .Select(p => new ContainerPort(JsonMembers.Scalar(p, "PublishedPort")!, JsonMembers.Scalar(p, "TargetPort") ?? string.Empty, JsonMembers.Scalar(p, "Protocol") ?? "tcp"))];
        ContainerPort? chosen = published.FirstOrDefault(p => p.Inside == "8080") ?? published.FirstOrDefault(p => p.Inside == "80") ?? published.FirstOrDefault();
        string? endpoint = (await engine.StateAsync(cancel: cancel)).Endpoint;
        return chosen?.LinkOn(endpoint)?.GetLeftPart(UriPartial.Authority);
    }

    /// <summary>Where an address a service's program names as its own on a line of the run's log (<see cref="Logs"/>) is
    /// reached from here: at the port the container Compose's prefix names (<paramref name="named"/>, <c>web-1</c>) publishes
    /// for it (<see cref="ContainerSnapshot.ReachingAsync"/>); null on a line of no container's (Compose's own words) or
    /// where it publishes none. Any thread.</summary>
    public Task<Uri?> ReachingAsync(string? named, Uri address) => named is null ? Task.FromResult<Uri?>(null)
        : ContainerSnapshot.ReachingAsync(engine, address, c => c.Project == Plan.ProjectName && c.LoggedAs(named));

    /// <summary>The address the browser opens: the plan's, its tokens (<see cref="ServiceUrls"/>) filled from the port the
    /// engine published for the launched service, on the engine's machine (<see cref="ContainerPort.LinkOn"/>), over HTTPS where
    /// that port serves it this run; null without one.</summary>
    public async Task<string?> BrowserUrlAsync(CancellationToken cancel)
    {
        if (Plan.BrowserUrl is not { } url)
        {
            return null;
        }
        if (!ServiceUrls.HasTokens(url))
        {
            return url;
        }
        if (Plan.LaunchService is not { } service || Plan.LaunchPort is not { } port)
        {
            return null;
        }
        if ((await engine.PublishedPortAsync(Plan.Compose, service, port, Plan.Folder, cancel)).Port is not { } published)
        {
            return null;
        }
        string on = published.ToString(CultureInfo.InvariantCulture);
        // A .NET service that serves HTTPS serves HTTP on the same port for a run with no development certificate.
        bool overHttp = Certificate is null && Plan.Https.Contains(service);
        string scheme = (ContainerPlans.HttpsPort(port) && !overHttp) || url.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
        string host = new ContainerPort(on, port.ToString(CultureInfo.InvariantCulture), "tcp").LinkOn((await engine.StateAsync(cancel: cancel)).Endpoint)?.Host
            ?? "localhost";
        return ServiceUrls.Filled(url, scheme, host, on);
    }

    /// <summary>Runs a docker command to its end, its output streamed into the console, its words first.</summary>
    private Task<ChildResult> StreamAsync(IReadOnlyList<string> words, CancellationToken cancel) => StreamAsync(engine.Command(words, Plan.Folder), cancel);

    /// <summary>The SDK's image made, as deployed: <c>dotnet publish -t:PublishContainer</c> into the engine, its words in the
    /// console; null once the image is there, else why not.</summary>
    public async Task<Words?> PublishAsync(CancellationToken cancel)
    {
        if (Plan.Publish is not { } words)
        {
            return null;
        }
        ProcessStartInfo start = ChildProcesses.DotnetCommand(words, Plan.Folder);
        // The SDK loads the image through the engine's CLI, the one Passenger asks.
        if (engine.Cli is { } cli && Path.GetDirectoryName(cli) is { } bin)
        {
            start.Environment["PATH"] = start.Environment.TryGetValue("PATH", out string? path) ? $"{bin}{Path.PathSeparator}{path}" : bin;
        }
        using CancellationTokenSource publishEnding = CancellationTokenSource.CreateLinkedTokenSource(cancel, ending.Token);
        ChildResult published = await StreamAsync(start, publishEnding.Token);
        return published.Succeeded ? null : LaunchWords.NotMadeAsDeployed(Plan.Name, ExitCodes.Words(published.ExitCode));
    }

    /// <summary>A command run into the run's console (<see cref="ConsoleCommand"/>), its words first, its secrets masked as
    /// Compose echoes what it interpolated, Compose's progress on standard error its ordinary text; its exit code and its
    /// last lines, which say why it failed.</summary>
    private async Task<ChildResult> StreamAsync(ProcessStartInfo start, CancellationToken cancel)
    {
        console.Write($"{ChildProcesses.Shown(start)}\n");
        ConsoleOutcome ran = await ConsoleCommand.RunAsync(console, start, cancel, Line, ContainerSecrets.Masking(Plan.Folder), errors: ConsoleStream.Output);
        return new ChildResult(ran.ExitCode, string.Join('\n', ran.Last), string.Empty);

        void Line(string line)
        {
            // An image's build that fails says where in the workspace's files.
            if (Plan.Mode == ContainerMode.Images && BuildOutput.Parse(line, Plan.Paths) is { } problem)
            {
                UiThread.Post(() => ProblemFound?.Invoke(this, problem));
            }
        }
    }

    /// <summary>A compiler's message in an image's build, its file the workspace's; UI thread.</summary>
    public event EventHandler<Problem>? ProblemFound;
}
