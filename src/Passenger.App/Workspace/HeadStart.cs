using System.Diagnostics;
using System.Globalization;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Host;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The opening of the folder a windowless Passenger's command line names, begun on workers as the process starts,
/// while its window is still being built: the folder read for its solution and projects, the project host started, the
/// projects evaluated and built at design time there (a Unity project's as Unity compiled them), and a C# language server
/// started and loading them, the evaluations and builds a state of its own keeps of the folder taken as made where they
/// still stand. The window's session takes each part up as it opens that folder, in place of beginning it (an evaluation or
/// build as from a cache, its stamps checked, so what changed since is done again; the server only if it loads what the
/// session would, given the session's options, everything it said meanwhile held for the session to hear), and
/// <see cref="EndAsync"/> ends the server it did not take. A part that cannot be done is left to the session, which says
/// why. Not a UI-thread object.</summary>
public sealed class HeadStart
{
    private readonly Lock gate = new();

    /// <summary>Stops the language server's start: the session that took it cancelled, or nothing took it.</summary>
    private readonly CancellationTokenSource stop = new();

    private (Task<RoslynSession?> Started, IReadOnlyDictionary<string, object> Options)? server;
    private Task<ProjectHost?> hosting = Task.FromResult<ProjectHost?>(null);
    private bool ended;

    /// <summary>When the design-time builds begun ahead were asked of the host, so before any read what it read; set
    /// before <see cref="Builds"/> ends.</summary>
    private DateTime buildsBegan;

    /// <summary>What the store the window keeps the folder's caches in kept of it, read as the head start begins.</summary>
    private Task<(ProjectModelCache? Evaluated, ProjectBuildCache? Built)> kept = Task.FromResult<(ProjectModelCache?, ProjectBuildCache?)>((null, null));

    private HeadStart(string folder, string? named)
    {
        Folder = folder;
        Named = named;
    }

    /// <summary>The folder opened, canonical.</summary>
    public string Folder { get; }

    /// <summary>The solution or project the command line named over the folder, or null for the folder's own.</summary>
    public string? Named { get; }

    /// <summary>The folder read as a session reads it (<see cref="WorkspaceModel.Read"/>): its solution, and its projects
    /// walked for.</summary>
    public Task<WorkspaceModel> Read { get; private set; } = null!;

    /// <summary>The projects' complete evaluations, and the SDK they were made with; none where the host could not
    /// evaluate them.</summary>
    public Task<ProjectModelCache> Evaluations { get; private set; } = null!;

    /// <summary>The projects' design-time builds, as the language server loads them; none without a language server, or
    /// where the host could not build them.</summary>
    public Task<ProjectBuildCache> Builds { get; private set; } = null!;

    /// <summary>Begins opening the folder or solution the command line names, with a C# language server when
    /// <paramref name="languageServer"/>, taking up the evaluations and builds of it the store at <paramref name="keptIn"/>
    /// keeps (<see cref="State.ProjectState.CachesOf"/>); null when it names none, none that is there, or one not trusted
    /// (<see cref="WorkspaceTrust"/>), whose code nothing runs before the session asks.</summary>
    public static HeadStart? Begin(LaunchOptions launch, bool languageServer, string? keptIn = null)
    {
        if ((launch.Workspace ?? launch.Folder) is not { } given)
        {
            return null;
        }
        string full = PathNames.Canonical(given);
        bool fileNamed = File.Exists(full) && WorkspaceModel.Opens(full);
        string folder = fileNamed ? Path.GetDirectoryName(full)! : full;
        if (!Directory.Exists(folder) || !WorkspaceTrust.Trusts(folder))
        {
            return null;
        }
        HeadStart head = new(folder, fileNamed ? full : null);
        IdeErrors.Write($"Opening {folder} as Passenger starts, ahead of its window: its projects read and evaluated"
            + (languageServer ? ", built at design time, and loaded by a C# language server started now" : string.Empty)
            + (keptIn is null ? string.Empty : $", those kept in {keptIn} taken where they stand"));
        head.Start(languageServer, keptIn);
        return head;
    }

    private void Start(bool languageServer, string? keptIn)
    {
        long began = Stopwatch.GetTimestamp();
        // Not held: nothing drawn waits for these, and the session that takes one up waits for it as its own.
        if (keptIn is not null)
        {
            kept = BackgroundWork.Unheld(() => State.ProjectState.CachesOf(keptIn, Folder));
        }
        Read = BackgroundWork.Unheld(() => WorkspaceModel.Read(Folder, Named));
        hosting = BackgroundWork.Unheld(HostAsync);
        Evaluations = BackgroundWork.Unheld(EvaluateAsync);
        Builds = languageServer ? BackgroundWork.Unheld(BuildAsync) : Task.FromResult(new ProjectBuildCache());
        if (languageServer)
        {
            IReadOnlyDictionary<string, object> options = CSharpService.StartOptions(new Settings.AppSettings());
            server = (BackgroundWork.Unheld(() => StartServerAsync(options, began)), options);
        }
    }

    /// <summary>The folder's project host; null when it will not start, which the session says as it asks for it.</summary>
    private async Task<ProjectHost?> HostAsync()
    {
        try
        {
            return await ProjectHosts.ForAsync(Folder);
        }
        catch (ProjectHostFailed)
        {
            return null;
        }
    }

    /// <summary>The projects the read found that are there, each once.</summary>
    private static List<string> Projects(WorkspaceModel read) =>
        [.. read.Projects.Where(p => p.Exists).Select(p => p.Path).Distinct(StringComparer.Ordinal)];

    /// <summary>The projects the language server loads: those read, but any the solution filter leaves out.</summary>
    private static List<string> Loaded(WorkspaceModel read) =>
        [.. read.Projects.Where(p => p.Exists && read.Filter?.LeavesOut(p) != true).Select(p => p.Path).Distinct(StringComparer.Ordinal)];

    private async Task<ProjectModelCache> EvaluateAsync()
    {
        Dictionary<string, EvaluatedProject> complete = new(StringComparer.Ordinal);
        try
        {
            WorkspaceModel read = await Read;
            if (await hosting is not { } host || Projects(read) is not { Count: > 0 } projects)
            {
                return new ProjectModelCache();
            }
            BuildChoice? build = BuildConfigurationChoices.AsUnityCompiles(read);
            // Kept with this SDK's MSBuild under the same configuration, an evaluation stands while nothing it read has changed.
            if ((await kept).Evaluated is { } cache && cache.Sdk is { } sdk && PathNames.Same(sdk, host.Sdk) && cache.Configured == build?.Chosen.Key)
            {
                foreach (string path in projects)
                {
                    if (cache.Projects.TryGetValue(path, out EvaluatedProject? standing) && ProjectModels.Holds(standing))
                    {
                        complete[path] = standing;
                    }
                }
            }
            List<string> stale = [.. projects.Where(p => !complete.ContainsKey(p))];
            if (stale.Count == 0)
            {
                IdeErrors.Write($"Took the projects of {Folder} as evaluated before ({Numbers.Said(projects.Count)}), ahead of its window: none changed since");
                return new ProjectModelCache { Sdk = host.Sdk, Configured = build?.Chosen.Key, Projects = new(complete, StringComparer.Ordinal) };
            }
            EvaluateDone done = await host.EvaluateAsync(stale, ProjectModels.Properties(read), project =>
            {
                if (project.Complete)
                {
                    lock (complete)
                    {
                        complete[project.Path] = project;
                    }
                }
            }, each: ProjectModels.Each(read with { Build = build }));
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) evaluated {Numbers.Said(stale.Count)} projects of {Folder} ahead of its window in {Numbers.Fixed(done.Seconds, 2)} s{(stale.Count < projects.Count ? $", the other {Numbers.Said(projects.Count - stale.Count)} taken as evaluated before" : string.Empty)}"));
            lock (complete)
            {
                return new ProjectModelCache { Sdk = host.Sdk, Configured = build?.Chosen.Key, Projects = new(complete, StringComparer.Ordinal) };
            }
        }
        catch (Exception unevaluated) when (unevaluated is ProjectHostFailed or IOException or UnauthorizedAccessException)
        {
            // The session evaluates them itself, and says what stops the host.
            return new ProjectModelCache();
        }
    }

    private async Task<ProjectBuildCache> BuildAsync()
    {
        Dictionary<string, KeptBuild> built = new(StringComparer.Ordinal);
        try
        {
            WorkspaceModel read = await Read;
            if (await hosting is not { } host || Loaded(read) is not { Count: > 0 } projects)
            {
                return new ProjectBuildCache();
            }
            buildsBegan = DateTime.UtcNow;
            BuildChoice? build = BuildConfigurationChoices.AsUnityCompiles(read);
            // Kept with this SDK's MSBuild under the same solution and configuration, a build stands while nothing it read has changed.
            if ((await kept).Built is { } cache && cache.Sdk is { } sdk && PathNames.Same(sdk, host.Sdk) && cache.Solution == read.Solution?.Path
                && cache.Configured == build?.Chosen.Key)
            {
                foreach (string path in projects)
                {
                    if (cache.Projects.TryGetValue(path, out KeptBuild? standing) && standing.Stands())
                    {
                        built[path] = standing;
                    }
                }
            }
            List<string> stale = [.. projects.Where(p => !built.ContainsKey(p))];
            if (stale.Count == 0)
            {
                IdeErrors.Write($"Took the projects of {Folder} as built at design time before ({Numbers.Said(projects.Count)}), ahead of its window: none changed since");
                return new ProjectBuildCache { Sdk = host.Sdk, Solution = read.Solution?.Path, Configured = build?.Chosen.Key, Projects = new(built, StringComparer.Ordinal) };
            }
            BuildDone done = await host.BuildAsync(stale, ProjectBuilds.Properties(ProjectModels.Properties(read)), project =>
            {
                if (project.Problem is null)
                {
                    KeptBuild made = KeptBuild.Of(project);
                    lock (built)
                    {
                        built[project.Path] = made;
                    }
                }
            }, each: ProjectModels.Each(read with { Build = build }));
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) built {Numbers.Said(done.Built)} projects of {Folder} at design time ahead of its window in {Numbers.Fixed(done.Seconds, 2)} s{(stale.Count < projects.Count ? $", the other {Numbers.Said(projects.Count - stale.Count)} taken as built before" : string.Empty)}"));
            lock (built)
            {
                return new ProjectBuildCache { Sdk = host.Sdk, Solution = read.Solution?.Path, Configured = build?.Chosen.Key, Projects = new(built, StringComparer.Ordinal) };
            }
        }
        catch (Exception unbuilt) when (unbuilt is ProjectHostFailed or IOException or UnauthorizedAccessException)
        {
            // The session builds them itself as the server asks, and says what stops the host.
            return new ProjectBuildCache();
        }
    }

    /// <summary>The language server, started once the read has found a solution or a project for it to load, and loading
    /// them from the builds begun ahead; what it says is held for the session that takes it up. None for a folder with
    /// neither, which the session starts none for.</summary>
    private async Task<RoslynSession?> StartServerAsync(IReadOnlyDictionary<string, object> options, long began)
    {
        WorkspaceModel read = await Read;
        if (read.Solution is null && read.Projects.Count == 0)
        {
            return null;
        }
        RoslynSession started = await RoslynSession.StartAsync(Folder, read.Solution?.Path, [.. read.Projects.Select(p => p.Path)], CSharpService.LogFolder, stop.Token,
            options, server => server.HoldSaid(), feed: new Feed(this), stateCache: CSharpService.ServerCache);
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) started ahead for {Folder} ")
            + $"{Durations.Said(Stopwatch.GetElapsedTime(began))} after the folder was named, loading its projects");
        return started;
    }

    /// <summary>The server started for the folder, for a session to take once and give these options: how it waits for
    /// that start, which its cancellation stops, to the server when it loads the solution or projects given, in the language
    /// in force, else to none (it loads others or speaks another, its start failed or it ended), the session then starting its own. Null when it was taken or ended,
    /// has another folder, or started with an option these leave out, which it would keep (<see cref="LanguageServer.TakesOptions"/>).</summary>
    internal Func<CancellationToken, Task<RoslynSession?>>? TakeServer(string folder, string? solution, IReadOnlyList<string> projects,
        IReadOnlyDictionary<string, object> options)
    {
        Task<RoslynSession?> started;
        lock (gate)
        {
            if (ended || server is not { } held || !PathNames.Same(folder, Folder) || !LanguageServer.TakesOptions(held.Options, options))
            {
                return null;
            }
            started = held.Started;
            server = null;
        }
        return async cancel =>
        {
            RoslynSession? running;
            await using (cancel.Register(stop.Cancel))
            {
                try
                {
                    running = await started;
                }
                catch (Exception unstarted) when (unstarted is LanguageServerFailed or IOException or UnauthorizedAccessException
                    || (unstarted is OperationCanceledException && !cancel.IsCancellationRequested))
                {
                    // Started again by the session, which says why if that start fails too.
                    return null;
                }
            }
            if (running is not null && (running.Server.Ended is not null || cancel.IsCancellationRequested || running.Solution != solution
                || (solution is null && !running.Projects.SequenceEqual(projects, StringComparer.Ordinal)) || running.Server.Locale != ServerLocales.InForce))
            {
                // Ended, given up as it was taken, or loading what the session does not: the session starts another, or none.
                await running.DisposeAsync();
                cancel.ThrowIfCancellationRequested();
                return null;
            }
            return running;
        };
    }

    /// <summary>Ends the server no session took, at once while it starts, else once its start is done; done once that end
    /// has.</summary>
    public async Task EndAsync()
    {
        Task<RoslynSession?>? left;
        lock (gate)
        {
            ended = true;
            left = server?.Started;
            server = null;
        }
        if (left is null)
        {
            return;
        }
        stop.Cancel();
        RoslynSession? started;
        try
        {
            started = await left;
        }
        catch (Exception unstarted) when (unstarted is OperationCanceledException or LanguageServerFailed or IOException or UnauthorizedAccessException)
        {
            // Never started, or stopped as it started, leaving nothing behind.
            return;
        }
        if (started is not null)
        {
            await started.DisposeAsync();
        }
    }

    /// <summary>The design-time builds begun ahead, as the server started ahead asks for them until a session takes it up
    /// and answers in their place: none when the host could not build them, and the server builds its projects itself.</summary>
    private sealed class Feed(HeadStart head) : IProjectFeed
    {
        public async Task<FedProjects?> ProjectsAsync(CancellationToken cancel)
        {
            ProjectBuildCache builds = await head.Builds;
            WorkspaceModel read = await head.Read;
            if (builds.Sdk is null)
            {
                return null;
            }
            // A build whose inputs changed since it read them (a restore that landed as it ran) is asked for, and made again.
            List<ProjectToOpen> projects = [];
            Dictionary<string, IReadOnlyList<InputRead>> inputs = new(StringComparer.Ordinal);
            foreach (string path in Loaded(read))
            {
                if (builds.Projects.TryGetValue(path, out KeptBuild? kept) && kept.Stands())
                {
                    projects.Add(new ProjectToOpen(path, kept.Read(), ProjectBuilds.Said(kept.Diagnostics)));
                    inputs[path] = ProjectBuilds.AsRead(kept.Inputs);
                }
                else
                {
                    projects.Add(new ProjectToOpen(path, null));
                }
            }
            return new FedProjects([], projects, projects.Any(p => p.Infos is not null) ? head.buildsBegan : null, inputs);
        }

        public async Task<FedProject> InfoAsync(string path, CancellationToken cancel)
        {
            if ((await head.Builds).Projects.TryGetValue(path, out KeptBuild? kept) && kept.Stands())
            {
                return new FedProject(new ProjectInfoResult(kept.Read(), null, ProjectBuilds.Said(kept.Diagnostics)), [], ProjectBuilds.AsRead(kept.Inputs));
            }
            if (await head.hosting is not { } host)
            {
                return new FedProject(new ProjectInfoResult(null, "the project host did not start"), []);
            }
            // One whose build failed ahead, built again for its problem, or whose inputs changed since it was built.
            BuiltProject? built = null;
            try
            {
                await host.BuildAsync([path], ProjectBuilds.Properties(ProjectModels.Properties(await head.Read)), project => built = project, cancel);
            }
            catch (ProjectHostFailed failed)
            {
                return new FedProject(new ProjectInfoResult(null, failed.Reason), []);
            }
            return built switch
            {
                { Problem: { } problem, Diagnostics: var said } => new FedProject(new ProjectInfoResult(null, problem, ProjectBuilds.Said(said)), []),
                { } done => new FedProject(new ProjectInfoResult(done.Infos.ToString(), null, ProjectBuilds.Said(done.Diagnostics)), ProjectBuilds.Changed(done.Inputs), ProjectBuilds.AsRead(done.Inputs)),
                null => new FedProject(new ProjectInfoResult(null, "the project host built nothing of it"), []),
            };
        }
    }
}
