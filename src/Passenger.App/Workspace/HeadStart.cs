using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Passenger.App.CSharp;
using Passenger.Core;
using Passenger.Host;
using Passenger.Lsp;
using Passenger.Packages;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The opening of the folder a windowless Passenger's command line names, begun on workers as the process starts,
/// while its window is still being built: the folder read for its solution and projects, the project host started, the
/// projects evaluated and built at design time there (a Unity project's as Unity compiled them), and a C# language server
/// started and loading them, the evaluations and builds its state keeps of the folder (the person's, where it has none of
/// its own) taken as made where they still stand. The window's session takes each part up as it opens that folder, in
/// place of beginning it (an evaluation or build as from a cache, its stamps checked, so what changed since is done again;
/// the server only if it loads what the session would, given the session's options, everything it said meanwhile held for
/// the session to hear), and <see cref="EndAsync"/> ends the server it did not take. A part that cannot be done is left to
/// the session, which says why. Not a UI-thread object.</summary>
public sealed class HeadStart
{
    private readonly Lock gate = new();

    /// <summary>Stops the language server's start: the session that took it cancelled, or nothing took it.</summary>
    private readonly CancellationTokenSource stop = new();

    private (Task<RoslynSession?> Started, IReadOnlyDictionary<string, object> Options)? server;

    /// <summary>The cache of the state this Passenger keeps, where what restores the solution's projects is written; a person's, only read, is left alone.</summary>
    private string cache = Path.GetTempPath();

    /// <summary>Whose turn it is to restore the folder's projects, the session's too once it takes this up.</summary>
    public RestoreTurns Restores { get; } = new();

    /// <summary>The first look of the session that takes this up at what the packages.config lists lack, what they lack brought.</summary>
    private readonly TaskCompletionSource<Task> packages = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The session that takes this up brings the packages.config packages, done as <paramref name="brought"/> is, which the
    /// first design-time builds wait for.</summary>
    public void PackagesBroughtBy(Task brought) => packages.TrySetResult(brought);

    private Task<ProjectHost?> hosting = Task.FromResult<ProjectHost?>(null);
    private bool ended;

    /// <summary>When the design-time builds begun ahead were asked of the host, so before any read what it read; set
    /// before <see cref="Builds"/> ends.</summary>
    private DateTime buildsBegan;

    /// <summary>What the store kept of the folder (the one the window keeps its caches in, else the person's), read as the
    /// head start begins.</summary>
    private Task<(ProjectModelCache? Evaluated, ProjectBuildCache? Built)> kept = Task.FromResult<(ProjectModelCache?, ProjectBuildCache?)>((null, null));

    /// <summary>The build configuration the store keeps chosen for the folder, read as the head start begins.</summary>
    private Task<KeptBuildChoice?> keptChoice = Task.FromResult<KeptBuildChoice?>(null);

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

    /// <summary>The build configuration the folder's window opens on, which every evaluation and build begun ahead is made
    /// under (<see cref="ChooseAsync"/>).</summary>
    public Task<BuildChoice?> Choice { get; private set; } = Task.FromResult<BuildChoice?>(null);

    /// <summary>The projects' complete evaluations, and the SDK they were made with; none where the host could not
    /// evaluate them.</summary>
    public Task<ProjectModelCache> Evaluations { get; private set; } = null!;

    /// <summary>The projects' design-time builds, as the language server loads them; none without a language server, or
    /// where the host could not build them.</summary>
    public Task<ProjectBuildCache> Builds { get; private set; } = null!;

    /// <summary>The projects whose design-time builds have failed so far, each with why, in the order they ended.</summary>
    public IReadOnlyCollection<(string Project, string Why)> FailedBuilds => failedBuilds;

    private readonly ConcurrentQueue<(string Project, string Why)> failedBuilds = new();

    /// <summary>Begins opening the folder or solution the command line names, with a C# language server when
    /// <paramref name="languageServer"/>, taking up the evaluations and builds of it the store at <paramref name="keptIn"/>
    /// keeps (<see cref="State.ProjectState.CachesOf"/>), read alone where the store is the person's (<paramref name="ours"/>
    /// false); null when it names none, none that is there, or one not trusted (<see cref="WorkspaceTrust"/>), whose code
    /// nothing runs before the session asks.</summary>
    public static HeadStart? Begin(LaunchOptions launch, bool languageServer, string? keptIn = null, bool ours = true)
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
            + (keptIn is null ? string.Empty : $", those {(ours ? "kept" : "the person's state keeps")} in {keptIn} taken where they stand{(ours ? string.Empty : ", nothing written there")}"));
        head.Start(languageServer, keptIn, ours);
        return head;
    }

    private void Start(bool languageServer, string? keptIn, bool ours)
    {
        long began = Stopwatch.GetTimestamp();
        // Not held: nothing drawn waits for these, and the session that takes one up waits for it as its own.
        if (keptIn is not null)
        {
            cache = ours ? State.StateStore.CacheIn(keptIn) : cache;
            kept = BackgroundWork.Unheld(() => State.ProjectState.CachesOf(keptIn, Folder, ours));
            keptChoice = BackgroundWork.Unheld(() => State.ProjectState.ChoiceOf(keptIn, Folder));
        }
        Read = BackgroundWork.Unheld(() => WorkspaceModel.Read(Folder, Named));
        hosting = BackgroundWork.Unheld(HostAsync);
        Choice = BackgroundWork.Unheld(ChooseAsync);
        Evaluations = BackgroundWork.Unheld(EvaluateAsync);
        Builds = languageServer ? BackgroundWork.Unheld(BuildAsync) : Task.FromResult(new ProjectBuildCache());
        if (languageServer)
        {
            IReadOnlyDictionary<string, object> options = CSharpService.StartOptions(new Settings.AppSettings());
            server = (BackgroundWork.Unheld(() => StartServerAsync(options, began)), options);
        }
    }

    /// <summary>The folder's project host; null for a folder with no solution or project, or when it will not start.</summary>
    private async Task<ProjectHost?> HostAsync()
    {
        WorkspaceModel read = await Read;
        if (read.Solution is null && Projects(read).Count == 0)
        {
            return null;
        }
        try
        {
            return await ProjectHosts.ForAsync(Folder);
        }
        catch (ProjectHostFailed)
        {
            return null;
        }
    }

    /// <summary>The read as its projects are evaluated, under the configuration chosen (<see cref="Choice"/>).</summary>
    private async Task<WorkspaceModel> AsEvaluatedAsync() => (await Read) with { Build = await Choice };

    /// <summary>The read as its projects are built at design time: under the configuration chosen, each project as evaluated
    /// ahead where the choice maps projects, so each build is told what the solution maps the projects it references to
    /// (<see cref="ProjectModels.Built"/>), which only evaluations say.</summary>
    private async Task<WorkspaceModel> AsBuiltAsync()
    {
        WorkspaceModel read = await AsEvaluatedAsync();
        if (read.Build is not { MapsApart: true })
        {
            return read;
        }
        IReadOnlyDictionary<string, EvaluatedProject> evaluated = (await Evaluations).Projects;
        return read.WithProjects(p => evaluated.TryGetValue(p.Path, out EvaluatedProject? project) ? ProjectModel.From(p.Path, project) : p);
    }

    /// <summary>The configuration the window's session opens on, read as its own read does (<see cref="BuildConfigurationChoices.ReadAsync"/>):
    /// a Unity project's as Unity compiled it; for a solution the one the folder kept, else its default, with what the
    /// solution maps each project to under it now, as the project host reads the solution, never the mapping kept; nothing
    /// for the one MSBuild takes given none where that maps each project as given none; for a folder of no solution the one
    /// kept, as its projects say what they declare only once evaluated.</summary>
    private async Task<BuildChoice?> ChooseAsync()
    {
        WorkspaceModel read = await Read;
        if (read.UnityCompilesAll)
        {
            return BuildConfigurationChoices.AsUnityCompiles(read);
        }
        BuildChoice? kept = BuildConfigurationChoices.OfKept(await keptChoice);
        if (read.Solution is not { } solution || await hosting is not { } host)
        {
            return kept;
        }
        try
        {
            SolutionBuild asked = await host.SolutionBuildAsync(solution.Path, CancellationToken.None,
                kept is null ? null : new SolutionConfiguration(kept.Chosen.Configuration, kept.Chosen.Platform));
            (List<BuildConfiguration> offered, BuildConfiguration? fallback) = BuildConfigurationChoices.OfferedBy(asked);
            if (BuildConfigurations.Chosen(offered, fallback, kept?.Chosen.Key) is not { } chosen)
            {
                return null;
            }
            if (!BuildConfigurationChoices.Answers(asked, chosen))
            {
                asked = await host.SolutionBuildAsync(solution.Path, CancellationToken.None, new SolutionConfiguration(chosen.Configuration, chosen.Platform));
            }
            return asked.Problem is null ? BuildConfigurationChoices.Of(fallback, chosen, ofSolution: true, asked.Mapped) : kept;
        }
        catch (Exception unread) when (unread is ProjectHostFailed or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // The window reads the solution's configurations itself, and says why it could not.
            return kept;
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
        try
        {
            WorkspaceModel read = await AsEvaluatedAsync();
            if (Projects(read) is not { Count: > 0 } projects || await hosting is not { } host)
            {
                return new ProjectModelCache();
            }
            // Kept with this SDK's MSBuild given the same as the solution gives it now, an evaluation stands while nothing it read has changed.
            ProjectModelCache? cache = (await kept).Evaluated is { Sdk: { } sdk } before && PathNames.Same(sdk, host.Sdk) ? before : null;
            Dictionary<string, string> properties = ProjectModels.Properties(read);
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each = ProjectModels.Each(read);
            Dictionary<string, string> given = projects.ToDictionary(p => p, p => ProjectModels.GivenOf(properties, each, p), StringComparer.Ordinal);
            Dictionary<string, EvaluatedProject> complete = await TakenOrMadeAsync(host, projects, cache?.Projects,
                (path, standing) => cache?.Given.GetValueOrDefault(path) == given[path] && ProjectModels.Holds(standing), "evaluated", string.Empty, async (stale, made) =>
            {
                EvaluateDone done = await host.EvaluateAsync(stale, properties, project =>
                {
                    if (project.Complete)
                    {
                        made(project.Path, project);
                    }
                }, each: each);
                return (stale.Count, done.Seconds);
            });
            return new ProjectModelCache { Sdk = host.Sdk, Given = complete.Keys.Where(given.ContainsKey).ToDictionary(p => p, p => given[p], StringComparer.Ordinal), Projects = complete };
        }
        catch (Exception unevaluated) when (unevaluated is ProjectHostFailed or IOException or UnauthorizedAccessException)
        {
            // The session evaluates them itself, and says what stops the host.
            return new ProjectModelCache();
        }
    }

    /// <summary>The builds of the projects that wait for nothing of a first restore (<see cref="FirstRestore.Ready"/>), there before the others';
    /// null where all are made together.</summary>
    private readonly TaskCompletionSource<ProjectBuildCache?> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private async Task<ProjectBuildCache> BuildAsync()
    {
        try
        {
            WorkspaceModel read = await AsBuiltAsync();
            if (Loaded(read) is not { Count: > 0 } projects || await hosting is not { } host)
            {
                return new ProjectBuildCache();
            }
            IReadOnlyDictionary<string, EvaluatedProject>? lastTime = (await kept).Evaluated?.Projects;
            Dictionary<string, KeptBuild> early = new(StringComparer.Ordinal);
            if (FirstRestore.MayLack(projects, path => lastTime?.GetValueOrDefault(path)))
            {
                IReadOnlyDictionary<string, EvaluatedProject> evaluated = (await Evaluations).Projects;
                EvaluatedProject[] known = [.. projects.Select(evaluated.GetValueOrDefault).OfType<EvaluatedProject>()];
                FirstRestore first = new(read, Folder, this.cache, Restores, () => Task.FromResult(host));
                IReadOnlyList<string> waitless = first.Ready(known);
                Task made = first.MadeAsync(known, packages.Task.Unwrap(), Restores.Ended);
                IdeErrors.Observe(made);
                if (waitless.Count > 0 && waitless.Count < projects.Count)
                {
                    buildsBegan = DateTime.UtcNow;
                    early = await MakeAsync([.. waitless]);
                    ready.TrySetResult(CacheOf(early));
                }
                await made;
            }
            if (early.Count == 0)
            {
                buildsBegan = DateTime.UtcNow;
            }
            foreach ((string path, KeptBuild build) in await MakeAsync([.. projects.Where(p => !early.ContainsKey(p))]))
            {
                early[path] = build;
            }
            return CacheOf(early);

            ProjectBuildCache CacheOf(Dictionary<string, KeptBuild> builds) =>
                new() { Sdk = host.Sdk, Solution = read.Solution?.Path, Configured = read.Build?.Chosen.Key, Projects = new Dictionary<string, KeptBuild>(builds, StringComparer.Ordinal) };

            async Task<Dictionary<string, KeptBuild>> MakeAsync(List<string> some)
            {
                // Kept with this SDK's MSBuild under the same solution and configuration, a build stands while nothing it read has changed.
                ProjectBuildCache? cache = (await kept).Built is { Sdk: { } sdk } before && PathNames.Same(sdk, host.Sdk) && before.Solution == read.Solution?.Path
                    && before.Configured == read.Build?.Chosen.Key ? before : null;
                Func<string, bool> there = KeptBuild.PackagesThere();
                // A build stands only for what it was given, as the solution maps the project and what it references now.
                return await TakenOrMadeAsync(host, some, cache?.Projects,
                    (path, standing) => standing.Given == ProjectBuilds.GivenOf(read, path) && standing.Stands(there), "built", " at design time", async (stale, made) =>
                {
                    BuildDone done = await host.BuildAsync(stale, ProjectBuilds.Properties(ProjectModels.Properties(read)), project =>
                    {
                        if ((project.Problem ?? project.Diagnostics?.FirstOrDefault(d => d.Error)?.Message) is { } why)
                        {
                            failedBuilds.Enqueue((project.Path, why));
                        }
                        if (project.Problem is null)
                        {
                            made(project.Path, KeptBuild.Of(project, ProjectBuilds.GivenOf(read, project.Path)));
                        }
                    }, each: ProjectModels.Built(read));
                    return (done.Built, done.Seconds);
                });
            }
        }
        catch (Exception unbuilt) when (unbuilt is ProjectHostFailed or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // The session builds them itself as the server asks, and says what stops the host.
            return new ProjectBuildCache();
        }
        finally
        {
            ready.TrySetResult(null);
        }
    }

    /// <summary>The projects' evaluations or design-time builds begun ahead, by path: each kept <paramref name="before"/>
    /// that still stands taken as it is, the rest made by the host (<paramref name="make"/>: given those to make and where
    /// each one made lands, it answers how many it made and in how many seconds), and the log told which, in the kind's
    /// words (<paramref name="verb"/>, with <paramref name="after"/> following the folder).</summary>
    private async Task<Dictionary<string, T>> TakenOrMadeAsync<T>(ProjectHost host, List<string> projects, IReadOnlyDictionary<string, T>? before, Func<string, T, bool> stands,
        string verb, string after, Func<List<string>, Action<string, T>, Task<(int Made, double Seconds)>> make)
    {
        Dictionary<string, T> all = new(StringComparer.Ordinal);
        foreach (string path in projects)
        {
            if (before is not null && before.TryGetValue(path, out T? standing) && stands(path, standing))
            {
                all[path] = standing;
            }
        }
        List<string> stale = [.. projects.Where(p => !all.ContainsKey(p))];
        if (stale.Count == 0)
        {
            IdeErrors.Write($"Took the projects of {Folder} as {verb}{after} before ({Numbers.Said(projects.Count)}), ahead of its window: none changed since");
            return all;
        }
        (int made, double seconds) = await make(stale, (path, one) =>
        {
            lock (all)
            {
                all[path] = one;
            }
        });
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) {verb} {Numbers.Said(made)} projects of {Folder}{after} ahead of its window in {Numbers.Fixed(seconds, 2)} s{(stale.Count < projects.Count ? $", the other {Numbers.Said(projects.Count - stale.Count)} taken as {verb} before" : string.Empty)}"));
        lock (all)
        {
            return new(all, StringComparer.Ordinal);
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
        public IReadOnlyDictionary<string, string>? Restored => head is { Choice: { IsCompletedSuccessfully: true } chosen, Read: { IsCompletedSuccessfully: true } read }
            ? (read.Result with { Build = chosen.Result }).RestoredWith : null;

        public async Task<RestoreTurn> RestoredByAsync(IReadOnlyList<string> due) => await head.hosting is not { } host ? new RestoreTurn(null, [], null)
            : await SolutionRestores.TurnAsync(due, () => Task.FromResult(host), await head.Read, await head.Choice, head.cache) with { Away = await FeedReach.AnyAwayAsync((await head.Read).RestoreRoot, head.stop.Token) };

        public async Task<FedProjects?> ProjectsAsync(CancellationToken cancel)
        {
            WorkspaceModel read = await head.Read;
            if (await head.ready.Task is { } ahead)
            {
                return Given(Loaded(read).Where(ahead.Projects.ContainsKey), ahead) with
                {
                    Rest = async () => Given(Loaded(read).Where(path => !ahead.Projects.ContainsKey(path)), await head.Builds),
                };
            }
            ProjectBuildCache builds = await head.Builds;
            return builds.Sdk is null ? null : Given(Loaded(read), builds);
        }

        /// <summary>Projects with their builds; one whose inputs changed since its build read them (a restore that landed as it ran) is asked for,
        /// and made again.</summary>
        private FedProjects Given(IEnumerable<string> paths, ProjectBuildCache builds)
        {
            List<ProjectToOpen> projects = [];
            Dictionary<string, IReadOnlyList<InputRead>> inputs = new(StringComparer.Ordinal);
            Func<string, bool> there = KeptBuild.PackagesThere();
            foreach (string path in paths)
            {
                if (builds.Projects.TryGetValue(path, out KeptBuild? kept) && kept.Stands(there))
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
            // One that waits for nothing of the first restore never waits for the builds after it either.
            ProjectBuildCache builds = await head.ready.Task is { } ahead && ahead.Projects.ContainsKey(path) ? ahead : await head.Builds;
            if (builds.Projects.TryGetValue(path, out KeptBuild? kept) && kept.Stands())
            {
                return new FedProject(new ProjectInfoResult(kept.Read(), null, ProjectBuilds.Said(kept.Diagnostics)), [], ProjectBuilds.AsRead(kept.Inputs));
            }
            if (await head.hosting is not { } host)
            {
                return new FedProject(new ProjectInfoResult(null, "the project host did not start"), []);
            }
            // One whose build failed ahead, built again for its problem, or whose inputs changed since it was built.
            BuiltProject? built = null;
            WorkspaceModel read = await head.AsBuiltAsync();
            try
            {
                await host.BuildAsync([path], ProjectBuilds.Properties(ProjectModels.Properties(read)), project => built = project, cancel, ProjectModels.Built(read));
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
