using System.Globalization;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Profiler;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Passenger.Workspace;

namespace Passenger.App.Aspire;

/// <summary>Owns AppHosts and their DCP-requested service processes for one workspace.</summary>
public sealed partial class AspireController(ProjectSession workspace, string stateFolder) : IAsyncDisposable
{
    private readonly List<AspireAppRun> apps = [];
    private readonly HashSet<string> startingPaths = new(PathNames.Comparer);
    private readonly CancellationTokenSource lifetime = new();
    private bool disposed;
    private Task? closing;
    private AspireContainerOwnership? containers;
    internal CancellationToken ClosingToken => lifetime.Token;

    /// <summary>The session containers the folder's AppHosts' orchestrators made, recorded as each run's resources tell of
    /// them and taken down with the run (<see cref="AspireContainerOwnership"/>).</summary>
    internal AspireContainerOwnership Containers
    {
        get
        {
            if (containers is null)
            {
                containers = new(stateFolder, workspace.Containers.Engine, lifetime.Token);
                containers.Elsewhere += (_, made) =>
                {
                    if (FindApp(made.AppHost) is { } app)
                    {
                        Words said = AspireWords.ContainersElsewhere(app.Configuration.Name, made.Containers, string.Join(", ", AspireContainerOwnership.Runtimes),
                            AspireVariables.ContainerRuntime);
                        app.Console.Say(said, error: true);
                        ContainersElsewhere?.Invoke(this, said);
                    }
                };
                containers.OtherEnginesChanged += (_, _) => ContainerEnginesChanged?.Invoke(this, EventArgs.Empty);
            }
            return containers;
        }
    }

    /// <summary>What a run's orchestrator made on an engine Passenger reaches no way, in words for the status bar.</summary>
    public event EventHandler<Words>? ContainersElsewhere;

    /// <summary>The engines besides the window's that hold the folder's AppHosts' containers: the runtime an orchestrator
    /// chose where it is not the engine Passenger's docker reaches (Podman's beside Docker's).</summary>
    public IReadOnlyList<Containers.ContainerEngine> ContainerEngines => containers?.OtherEngines ?? [];

    /// <summary><see cref="ContainerEngines"/> changed. On the UI thread.</summary>
    public event EventHandler? ContainerEnginesChanged;

    public IReadOnlyList<AspireAppRun> Apps => apps.AsReadOnly();
    public OutputView? LastAppConsole { get; private set; }
    public AspireResourceRun? SelectedService { get; private set; }
    public LiveApp? SelectedInspection => SelectedService?.Inspection;

    /// <summary>A service launched with the inspector in it, given its XAML Hot Reload by the folder's session.</summary>
    public Action<LiveApp>? Inspected { get; set; }
    public bool IsRunning => apps.Any(app => !app.Stopping && (app.Runner.IsRunning || app.IsTest));
    public event EventHandler? Changed;

    /// <summary>A service's app told of failed bindings: raised once for all told at once (thousands, as a window opens), on
    /// the UI thread, for Problems' Bindings alone, never the AppHost's whole state.</summary>
    public event EventHandler? BindingsChanged;

    private bool bindingsDue;

    private void BindingsFailed()
    {
        if (bindingsDue)
        {
            return;
        }
        bindingsDue = true;
        UiThread.Post(() =>
        {
            bindingsDue = false;
            if (!disposed)
            {
                BindingsChanged?.Invoke(this, EventArgs.Empty);
            }
        });
    }

    /// <summary>Restarts starts of a service through its AppHost (the window's resource commands): stopped, their project
    /// built again when asked, and started, or restarted; done once asked.</summary>
    public Func<AspireAppRun, IReadOnlyList<AspireResourceRun>, bool, CancellationToken, Task>? RestartCommand { get; set; }

    /// <summary>Attaches to a service held at its start as the start comes, once: the run of services' one attach
    /// (BuildRunController's), null once attached, else why not.</summary>
    public Func<AspireAppRun, AspireResourceRun, RunStart, CancellationToken, Task<Words?>>? AttachStart { get; set; }

    /// <summary>What a person chose for a service of a configuration's run as it ran (debugged, or not), which its first start
    /// in a run that brings the configuration up again keeps; null when nothing was chosen.</summary>
    public Func<string, string, bool?>? Chosen { get; set; }
    public Func<AspireAppRun, CancellationToken, Task<AspireInteractions?>>? ConnectInteractions { get; set; }

    /// <summary>The aspire CLI an AppHost of another language runs through (<see cref="AspireAppHosts.RunsThroughCli"/>): the
    /// window's (a test's stand-in), else the PATH's.</summary>
    public string? Cli { get; set; }

    /// <summary>How long Profile of a configuration waits for the service it records to reach the profiler, counted from DCP's
    /// request to start that service (however long its AppHost takes to ask, which Stop ends): past it the start is given up,
    /// said as the time limit it is.</summary>
    public TimeSpan ProfileLimit { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>What the next profile's time limit waits for besides its time (<see cref="HoldNextProfileLimit"/>).</summary>
    private Task? limitHeld;

    /// <summary>Holds the timer of the next profile's time limit from falling due until <paramref name="until"/> ends too, as
    /// a machine too busy to run it would, for a test of a start that lands past the limit before its timer runs.</summary>
    public void HoldNextProfileLimit(Task until) => limitHeld = until;

    /// <summary>Whether the Debug window's chosen tab is another program's than any service's (a plain launch beside the
    /// AppHost), which the Aspire window's resources read again do not take back: only a person's choice of a resource does.</summary>
    public bool OtherProgramChosen { get; private set; }

    public void SelectService(AspireResourceRun? service)
    {
        UiThread.Check();
        OtherProgramChosen = false;
        if (SelectedService != service)
        {
            SelectedService = service;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SelectDebugger(DebugTab? tab)
    {
        AspireResourceRun? service = tab is null ? null : apps.SelectMany(app => app.Services).FirstOrDefault(service => service.DebugTab == tab);
        SelectService(service);
        OtherProgramChosen = tab is not null && service is null;
    }

    public AspireAppRun? FindApp(string appHost) => apps.FirstOrDefault(app => PathNames.Same(app.Configuration.Project, appHost));

    /// <summary>The run of the AppHost at <paramref name="appHost"/>, which throws, saying so (<see cref="Refusals.AppHostNotOwned"/>),
    /// where the folder's session runs none.</summary>
    public AspireAppRun OwnedApp(string appHost) => FindApp(appHost) ?? throw new RefusedException(Refusals.AppHostNotOwned);

    /// <summary>The process its AppHost says a resource's program runs as (executable.pid), the last it gives; null for none.</summary>
    public static int? ProgramOf(AspireResource resource)
    {
        int? processId = null;
        foreach (System.Text.Json.JsonProperty property in AspireJson.Properties(resource.Data, "properties"))
        {
            if (property.Name != "executable.pid")
            {
                continue;
            }
            if (property.Value.ValueKind == System.Text.Json.JsonValueKind.Number && property.Value.TryGetDouble(out double number)
                && number is > 0 and <= int.MaxValue && number == Math.Truncate(number))
            {
                processId = (int)number;
            }
            else if (property.Value.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(property.Value.GetString(), out int value) && value > 0)
            {
                processId = value;
            }
        }
        return processId;
    }

    public AspireResourceRun? FindService(AspireSelection selection)
    {
        if (FindApp(selection.AppHostPath) is not { } app || selection.Resource.Source is not { } source || !Path.IsPathFullyQualified(source))
        {
            return null;
        }
        if (selection.Resource.State is not (AspireStates.Running or AspireStates.Starting))
        {
            return null;
        }
        AspireResourceRun[] matching = app.Services.Where(service => PathNames.Same(service.Project, source)).ToArray();
        int? processId = ProgramOf(selection.Resource);
        AspireResourceRun[] named = matching.Where(service => processId is int pid
            ? service.ProcessId == pid && (service.ResourceName is null || service.ResourceName == selection.Resource.Name
                || AspireResource.IsNameWithSuffix(selection.Resource.Name, service.ResourceName) || service.ResourceName == selection.Resource.DisplayName)
            : service.ResourceName == selection.Resource.Name).Take(2).ToArray();
        if (named.Length != 1)
        {
            return null;
        }
        AspireResourceRun matched = named[0];
        if (!disposed && !workspace.IsEnded && !lifetime.IsCancellationRequested && !app.Stopping
            && !app.Lifetime.IsCancellationRequested && processId is > 0 && selection.Resource.Uid is { Length: > 0 } uid)
        {
            (string Name, string Project, string IdentityKey) identity = (Name: selection.Resource.Name, Project: matched.Project, IdentityKey: matched.IdentityKey);
            if (app.OwnedResourceIdentities.TryGetValue(uid, out (string Name, string Project, string IdentityKey)? previous)
                && (previous is not { } known || known.Name != identity.Name
                    || !PathNames.Same(known.Project, identity.Project) || known.IdentityKey != identity.IdentityKey))
            {
                app.OwnedResourceIdentities[uid] = null;
            }
            else
            {
                app.OwnedResourceIdentities[uid] = identity;
            }
        }
        return matched;
    }

    public void SetDebugMode(AspireSelection selection, bool debugging)
    {
        UiThread.Check();
        AspireAppRun app = OwnedApp(selection.AppHostPath);
        if (disposed || workspace.IsEnded || lifetime.IsCancellationRequested || app.Stopping || app.Lifetime.IsCancellationRequested)
        {
            throw new RefusedException(Refusals.AppHostChanged);
        }
        if (FindService(selection) is { } service)
        {
            app.Choose(service, debugging);
            return;
        }
        // One its run left unstarted, as its configuration says Don't start: its next start is held as now chosen.
        if (app.UnstartedName(selection.Resource) is { } unstarted)
        {
            app.Choose(unstarted, debugging);
            return;
        }
        if (!AspireStates.IsStopped(selection.Resource.State)
            || selection.Resource.Uid is not { Length: > 0 } uid
            || !app.OwnedResourceIdentities.TryGetValue(uid, out (string Name, string Project, string IdentityKey)? remembered) || remembered is not { } identity
            || identity.Name != selection.Resource.Name || selection.Resource.Source is not { } source
            || !Path.IsPathFullyQualified(source) || !PathNames.Same(identity.Project, source))
        {
            throw new RefusedException(AspireWords.NotOwnedService(selection.Resource.DisplayName));
        }
        // The start it was, its replica's own key (which its restart keeps), so a choice of one replica is its alone.
        app.Choose(selection.Resource.DisplayName, debugging, identity.IdentityKey);
    }

    public bool IsAspire(RunConfiguration configuration) => configuration.Aspire
        || workspace.Projects.Any(project => project.IsAspireHost && PathNames.Same(project.Path, configuration.Project));

    /// <summary>The AppHost's own addresses, as its launch profile gives them, that its dashboard, telemetry and resource
    /// service serve on, which over HTTP serve HTTP.</summary>
    private static readonly string[] AppHostAddresses = [AspNetCoreVariables.Urls, AspireVariables.DashboardOtlpEndpoint, AspireVariables.DashboardOtlpHttpEndpoint,
        AspireVariables.ResourceServiceEndpoint, AspireVariables.DotnetDashboardOtlpEndpoint, AspireVariables.DotnetDashboardOtlpHttpEndpoint, AspireVariables.DotnetResourceServiceEndpoint];

    /// <summary>The AppHosts of an Aspire configuration (it and those it links) that serve HTTPS on this machine, by name, as
    /// their launch profiles say: what the development certificate is checked for before any of them starts. Throws a
    /// <see cref="LaunchException"/> for a single-file AppHost's profile that is not there or does not run it. The
    /// configurations are the window's, the profiles read off its thread.</summary>
    public async Task<IReadOnlyList<string>> ServingHttpsAsync(RunConfiguration configuration)
    {
        RunConfiguration[] candidates = [.. new[] { configuration }.Concat(configuration.LinkedAppHosts
            .Select(path => workspace.Configurations.All.FirstOrDefault(candidate => candidate.Aspire && PathNames.Same(candidate.Project, path)))
            .OfType<RunConfiguration>())];
        return await BackgroundWork.Run(() => (IReadOnlyList<string>)[.. candidates
            .Where(candidate => (Path.GetExtension(candidate.Project).Equals(".cs", StringComparison.OrdinalIgnoreCase)
                ? ReadFileProfile(candidate) : candidate).Environment
                .Where(variable => AppHostAddresses.Contains(variable.Key))
                .SelectMany(variable => variable.Value.Split(';'))
                .Any(url => Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? uri) && uri.Scheme == "https" && WebAddress.OnThisMachine(uri)))
            .Select(candidate => Path.GetFileNameWithoutExtension(candidate.Project))]);
    }

    /// <summary>Starts an Aspire configuration's AppHosts, each built first as it says (<paramref name="build"/> told what to do
    /// as the build saves the files, and the workspace whose build configuration it builds as: each AppHost's configuration's
    /// own, <see cref="ProjectSession.WorkspaceOfAsync"/>), and once each is connected to answers null, else why not. <paramref name="https"/> is
    /// how its HTTPS is served, as the start worked out before: over HTTP, the AppHosts' own addresses and the services they
    /// start serve HTTP for this run.</summary>
    public async Task<Words?> StartAsync(RunConfiguration configuration, RunStart mode,
        Func<BuildStep, Action?, WorkspaceModel?, Task<BuildOutcome>> build, CancellationToken cancellation = default, HttpsChoice? https = null)
    {
        UiThread.Check();
        ObjectDisposedException.ThrowIf(disposed, this);
        using CancellationTokenSource starting = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellation);
        List<AspireAppRun> started = [];
        List<string> reserved = [];
        try
        {
            string[] paths = [configuration.Project, .. configuration.LinkedAppHosts];
            if (paths.Distinct(PathNames.Comparer).Count() != paths.Length)
            {
                return LaunchWords.AppHostLinkedTwice;
            }
            foreach (string path in paths)
            {
                if (startingPaths.Contains(path) || apps.Any(app => PathNames.Same(app.Configuration.Project, path)))
                {
                    return LaunchWords.AppHostAlreadyRunning(Path.GetFileNameWithoutExtension(path));
                }
            }
            foreach (string path in paths)
            {
                startingPaths.Add(path);
                reserved.Add(path);
            }
            string group = Guid.NewGuid().ToString("N");
            RunConfiguration[] configurations = paths.Select(path => PathNames.Same(path, configuration.Project) ? configuration
                : workspace.Configurations.All.FirstOrDefault(candidate => candidate.Aspire && PathNames.Same(candidate.Project, path))
                    ?? throw new LaunchException(LaunchWords.LinkedAppHostUnavailable(Path.GetFileName(path)))).ToArray();
            (string AppHost, string Name)[] candidates = configurations.SelectMany(chosen => chosen.ServiceActions
                .Where(pair => pair.Value == ServiceStart.Debug && chosen.ServiceProjects.ContainsKey(pair.Key))
                .OrderBy(pair => pair.Key == chosen.LaunchService ? 0 : 1)
                .Select(pair => (chosen.Project, pair.Key))).ToArray();
            if (candidates.Length == 0)
            {
                candidates = configurations.Where(chosen => chosen.ServiceProjects.ContainsKey(chosen.LaunchService))
                    .Select(chosen => (chosen.Project, chosen.LaunchService)).ToArray();
            }
            (string AppHost, string Name)? profileTarget = candidates.Length > 0 ? candidates[0] : null;
            https ??= HttpsChoice.None;
            foreach (RunConfiguration chosen in configurations)
            {
                IReadOnlyList<Words> said = started.Count == 0 ? https.Said : [];
                for (int tries = 1; ; tries++)
                {
                    try
                    {
                        started.Add(await StartAppAsync(chosen, mode, group, build, starting.Token, profileTarget, https, said));
                        break;
                    }
                    catch (ResourceServicePortTaken taken) when (tries < ResourceServicePortTaken.Tries)
                    {
                        said = [.. said, taken.Again];
                    }
                }
            }
            if (mode == RunStart.Profile)
            {
                // The AppHost asks in its own time (Stop ends the wait), which no drawing waits on: the hold is let go.
                Task asked;
                BackgroundWork.End();
                try
                {
                    asked = await Task.WhenAny(started.Select(app => (Task)app.ProfileAsked.Task)
                        .Concat(started.Select(app => (Task)app.Runner.Ended))).WaitAsync(starting.Token);
                }
                finally
                {
                    BackgroundWork.Begin();
                }
                if (started.FirstOrDefault(app => ReferenceEquals(asked, app.ProfileAsked.Task)) is not { } profiled)
                {
                    throw new LaunchException(LaunchWords.AppHostEndedBeforeProfiling);
                }
                string service = await profiled.ProfileAsked.Task;
                // The start's landing or its limit falling due, whichever came first where it came (ClaimsProfile), however late this looks.
                Task winner = await Task.WhenAny(profiled.ProfileStarted.Task, profiled.Runner.Ended).WaitAsync(starting.Token);
                if (!ReferenceEquals(winner, profiled.ProfileStarted.Task))
                {
                    throw new LaunchException(LaunchWords.AppHostEndedBeforeProfiled(service));
                }
                if (await profiled.ProfileStarted.Task is { } failed)
                {
                    throw new LaunchException(failed);
                }
            }
            foreach (AspireAppRun app in started)
            {
                Started?.Invoke(this, app);
            }
            return null;
        }
        catch (Exception error) when (error is LaunchException or IOException or InvalidOperationException
            or OperationCanceledException or System.ComponentModel.Win32Exception or TimeoutException or JsonException or ProfilingException)
        {
            foreach (AspireAppRun app in started)
            {
                await StopAppAsync(app);
            }
            return error is OperationCanceledException ? BuildRunController.StoppedStarting(configuration.Name) : RefusedException.Of(error);
        }
        finally
        {
            foreach (string path in reserved)
            {
                startingPaths.Remove(path);
            }
        }
    }

    private async Task<AspireAppRun> StartAppAsync(RunConfiguration configuration, RunStart mode, string group,
        Func<BuildStep, Action?, WorkspaceModel?, Task<BuildOutcome>> build, CancellationToken cancellation, (string AppHost, string Name)? profileTarget, HttpsChoice https,
        IReadOnlyList<Words> said)
    {
        // Followed from the save of the AppHost's build, which builds the services it starts: each start's session copies them.
        BuiltEdits? followed = null;
        AspireAppRun app;
        LaunchPlan plan;
        // What the AppHost and the services it starts build and run as, its configuration's own build configuration where it names one.
        (WorkspaceModel? configured, Words? unconfigured) = await workspace.WorkspaceOfAsync(configuration);
        if (unconfigured is not null)
        {
            throw new LaunchException(unconfigured);
        }
        try
        {
            IReadOnlyList<ProjectModel> projects = workspace.Projects;
            BuiltInputs.Listing began = await BackgroundWork.Run(() => BuiltInputs.Listed(configuration.Project, projects));
            plan = await ResolveAppHostAsync(configuration, configured, BuildAsync, cancellation);
            if (plan.Build is { } step && await BuildAsync(step) is { Succeeded: false } failed)
            {
                throw new LaunchException(failed.Message);
            }
            plan = await BackgroundWork.Run(plan.OnItsRuntime, cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (workspace.IsEnded || disposed)
            {
                throw new LaunchException(Refusals.SolutionClosed);
            }
            if (plan.WhyNot("run") is { } why)
            {
                throw new LaunchException(why);
            }
            app = new(configuration, mode, group, workspace)
            {
                Configured = configured,
                ProfileTarget = profileTarget,
                BuildBegan = began,
                OverHttp = https.OverHttp is not null,
                CertificateGiven = https.Given,
                Restarting = (run, starts, build, cancel) => (RestartCommand ?? throw new RefusedException(AspireWords.RestartUnavailable(run.Name)))(run, starts, build, cancel),
                Built = followed,
            };
            followed = null;
        }
        finally
        {
            followed?.Dispose();
        }
        if (https.OverHttp is { } note)
        {
            app.Notes.Add(note);
        }
        foreach (Words line in said)
        {
            app.Console.Say(line, error: true);
        }
        LastAppConsole = app.Console;
        apps.Add(app);
        // What the AppHost said of the port Passenger chose for its resource service being taken, as its start failed.
        string? taken = null;
        int? chosen = null;
        try
        {
            AspireExecutionServer execution = await StartEndpointAsync(app, cancellation);
            app.Lifetime.Token.ThrowIfCancellationRequested();
            cancellation.ThrowIfCancellationRequested();
            Dictionary<string, string> environment = new(plan.Environment, StringComparer.Ordinal);
            if (app.OverHttp)
            {
                // Its dashboard, telemetry and resource service serve HTTP for this run, which Aspire takes once told it may.
                foreach (string address in AppHostAddresses)
                {
                    if (environment.GetValueOrDefault(address) is { } urls && AspNetCoreVariables.HttpsIn(urls))
                    {
                        environment[address] = AspNetCoreVariables.AsHttp(urls);
                    }
                }
                foreach ((string name, string value) in DevelopmentCertificate.OverHttp(environment))
                {
                    environment[name] = value;
                }
                environment[AspireVariables.AllowUnsecuredTransport] = "true";
            }
            foreach ((string name, string value) in execution.Environment)
            {
                environment[name] = value;
            }
            foreach ((string name, string value) in app.CertificateGiven)
            {
                environment.TryAdd(name, value);
            }
            environment.Remove(AspireVariables.DebugSessionCertificate);
            environment[AspireVariables.DebugSessionRunMode] = mode == RunStart.Debug ? AspireRunModes.Debug : AspireRunModes.NoDebug;
            environment["AppHost__FilePath"] = configuration.Project;
            environment[AspireVariables.TelemetryOptOut] = "1";
            chosen = ConfigureResourceService(app, environment);
            if (chosen is int port)
            {
                app.Runner.Line += (_, line) => taken ??= TakenPorts.SaidIn(line, port) ? line.Trim() : null;
            }
            string? hosting = workspace.Projects.FirstOrDefault(project => PathNames.Same(project.Path, configuration.Project)) is { } host
                ? AppHostSteps.HostingVersionOf(host) : null;
            ConfigureDashboard(app, environment, DashboardAddress.PlacedIn(hosting));
            app.Runner.Exited += (_, _) => BackgroundWork.Track(StopAppAsync(app));
            ProcessStartInfo hostStart = ChildProcesses.TakesAsking(ChildProcesses.Command(plan.Program, plan.Arguments, plan.WorkingDirectory));
            hostStart.Environment.Remove(AspireVariables.DebugSessionCertificate);
            // The runtime its orchestrator is told, where its containers are looked for first when Passenger's docker lacks them.
            app.ContainerRuntime = ((string[])[AspireVariables.ContainerRuntime, AspireVariables.DotnetContainerRuntime])
                .Select(name => environment.GetValueOrDefault(name) ?? (hostStart.Environment.TryGetValue(name, out string? inherited) ? inherited : null))
                .FirstOrDefault(told => told is { Length: > 0 });
            if (await app.Runner.StartAsync(hostStart, environment) is { } refused)
            {
                throw new LaunchException(refused);
            }
            app.ProcessId = app.Runner.ProcessId;
            app.Console.SetRunning(true);
            Changed?.Invoke(this, EventArgs.Empty);
            if (ConnectInteractions is { } connect)
            {
                using CancellationTokenSource connecting = CancellationTokenSource.CreateLinkedTokenSource(cancellation, app.Lifetime.Token);
                Task<AspireInteractions?> pending = connect(app, connecting.Token);
                try
                {
                    if (await Task.WhenAny(pending, app.Runner.Ended).WaitAsync(connecting.Token) != pending)
                    {
                        throw new LaunchException(AspireWords.ExitedBeforeReady);
                    }
                    app.Interactions = await pending;
                    connecting.Token.ThrowIfCancellationRequested();
                    Follow(app);
                }
                catch
                {
                    connecting.Cancel();
                    try
                    {
                        if (await pending is { } late)
                        {
                            await late.DisposeAsync();
                        }
                    }
                    catch (Exception error) when (error is IOException or OperationCanceledException or InvalidOperationException)
                    {
                    }
                    throw;
                }
            }
            Changed?.Invoke(this, EventArgs.Empty);
            return app;
        }
        catch (Exception error) when (taken is not null && chosen is int port && app.Runner.Ended.IsCompleted && !cancellation.IsCancellationRequested
            && error is LaunchException or OperationCanceledException or IOException)
        {
            await StopAppAsync(app);
            throw new ResourceServicePortTaken(port, taken);
        }
        catch
        {
            await StopAppAsync(app);
            throw;
        }

        Task<BuildOutcome> BuildAsync(BuildStep step) => build(step, () =>
        {
            followed?.Dispose();
            followed = workspace.Debug.Kept();
        }, configured);
    }

    /// <summary>The run's resources followed from its connection until it stops, whatever the window shows: each container
    /// the orchestrator makes is known as the stream tells of it, its session containers recorded at once for every end
    /// that takes them down (<see cref="Containers"/>).</summary>
    private void Follow(AspireAppRun app)
    {
        if (app.Interactions is not { } connection)
        {
            return;
        }
        connection.ResourcesChanged += (_, snapshot) =>
        {
            if (disposed || app.Stopping || FindApp(app.Configuration.Project) != app)
            {
                return;
            }
            string[] ids = [.. snapshot.SelectMany(resource => AspireJson.Properties(resource.Data, "properties"))
                .Where(property => property.Name == "container.id" && property.Value.ValueKind == JsonValueKind.String)
                .Select(property => property.Value.GetString()).OfType<string>().Where(value => value.Length > 0).Distinct(StringComparer.Ordinal)];
            // Each health check's run is an update: the Containers window is regrouped only when the containers named change.
            bool moved = !ids.ToHashSet(StringComparer.Ordinal).SetEquals(app.KnownContainerIds);
            app.KnownContainerIds = ids;
            (string, string, string)[] connections = [.. snapshot.Where(r => r.State == AspireStates.Running && connection.ConnectionStrings.ContainsKey(r.Name))
                .Select(r => (r.Name, r.DisplayName, AspireJson.Properties(r.Data, "properties").FirstOrDefault(p => p.Name == "container.image").Value is
                    { ValueKind: JsonValueKind.String } image ? image.GetString() ?? string.Empty : string.Empty))
                .OrderBy(r => r.Name, StringComparer.Ordinal)];
            string[] values = [.. connections.Select(c => connection.ConnectionStrings.GetValueOrDefault(c.Item1) ?? string.Empty)];
            if (!connections.SequenceEqual(app.Connections) || !values.SequenceEqual(app.ConnectionValues, StringComparer.Ordinal))
            {
                app.Connections = connections;
                app.ConnectionValues = values;
                app.ConnectionsTold++;
                ConnectionsChanged?.Invoke(this, app);
            }
            app.Replicas(snapshot);
            BackgroundWork.Track(Reported(Containers.Observe(app.Configuration.Project, snapshot, app.ContainerRuntime)));
            if (moved)
            {
                ContainersChanged?.Invoke(this, app);
            }
            if (app.PlacesDashboard && app.DashboardEndpoint is null
                && DashboardAddress.FromResources(snapshot.Select(resource => resource.Data)) is { } placed)
            {
                app.DashboardEndpoint = placed;
                app.PlaceDashboard(placed);
                DashboardPlaced?.Invoke(this, app);
            }
        };
        app.Following = connection.Follow();
    }

    /// <summary>The resources of a run that tell a connection string and run, or their strings, changed (<see cref="AspireAppRun.Connections"/>).</summary>
    public event EventHandler<AspireAppRun>? ConnectionsChanged;

    /// <summary>The containers a run's resources name changed (<see cref="AspireAppRun.KnownContainerIds"/>).</summary>
    public event EventHandler<AspireAppRun>? ContainersChanged;

    /// <summary>A run's dashboard, placed by its orchestrator, was read where it was placed: its telemetry is there now
    /// (<see cref="AspireAppRun.PlacesDashboard"/>).</summary>
    public event EventHandler<AspireAppRun>? DashboardPlaced;

    /// <summary>An AppHost of a start came up, its start's every AppHost with it.</summary>
    public event EventHandler<AspireAppRun>? Started;

    private static async Task Reported(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            IdeErrors.Write($"Aspire containers: {error.Message}");
        }
    }

    /// <summary>Where the AppHost's resource service listens, and its key: the address its environment gives, else a port
    /// free now that Passenger chose, which it answers, as the AppHost binds it only as it starts.</summary>
    private static int? ConfigureResourceService(AspireAppRun app, IDictionary<string, string> environment)
    {
        Uri? endpoint = null;
        int? chosen = null;
        if (environment.TryGetValue(AspireVariables.ResourceServiceEndpoint, out string? configured))
        {
            Uri.TryCreate(configured.Split(';')[0], UriKind.Absolute, out endpoint);
        }
        if (endpoint is null || endpoint.Port == 0)
        {
            int number = WebAddress.FreeLoopbackPort();
            bool allowHttp = environment.TryGetValue(AspireVariables.AllowUnsecuredTransport, out string? allowed)
                && bool.TryParse(allowed, out bool unsecured) && unsecured;
            endpoint = new Uri(string.Create(CultureInfo.InvariantCulture, $"{(allowHttp ? "http" : "https")}://localhost:{number}"));
            environment[AspireVariables.ResourceServiceEndpoint] = endpoint.AbsoluteUri;
            chosen = number;
        }
        if (!WebAddress.OnThisMachine(endpoint) || endpoint.Scheme is not ("http" or "https"))
        {
            throw new LaunchException(AspireWords.LoopbackOnly);
        }
        app.ResourceServiceEndpoint = endpoint;
        app.ResourceServiceKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        environment[AspireVariables.DashboardResourceServiceKey] = app.ResourceServiceKey;
        return chosen;
    }

    /// <summary>An AppHost's start that ended as the port Passenger chose for its resource service was taken before it bound
    /// it, as it said (<see cref="TakenPorts"/>): another program's socket in the moment between the choice and the bind,
    /// which on Windows any socket on the port is. It is started again on another, a few times at most.</summary>
    private sealed class ResourceServicePortTaken(int port, string said)
        : LaunchException(AspireWords.PortTaken(port.ToString(System.Globalization.CultureInfo.InvariantCulture), said))
    {
        public const int Tries = 3;

        /// <summary>What the console of its next start says first.</summary>
        public Words Again { get; } = AspireWords.PortTakenAgain(port.ToString(System.Globalization.CultureInfo.InvariantCulture), said);
    }

    /// <summary>Where the AppHost's dashboard is called, and its key: the first HTTP address its environment gives, else one
    /// Passenger adds. Where its orchestrator <paramref name="places"/> it, that is port 0, the orchestrator's to choose,
    /// read back from the dashboard's resource (<see cref="Follow"/>); else a port free now, which the dashboard binds only
    /// as it starts. Its key is the dashboard's first and its second (<see cref="AspireVariables.DashboardApiKey"/>, <see
    /// cref="AspireVariables.DashboardSecondApiKey"/>), so it holds whether or not the AppHost keeps user secrets.</summary>
    private static void ConfigureDashboard(AspireAppRun app, IDictionary<string, string> environment, bool places)
    {
        string urls = environment.TryGetValue(AspNetCoreVariables.Urls, out string? configured) ? configured
            : Environment.GetEnvironmentVariable(AspNetCoreVariables.Urls) ?? string.Empty;
        app.DashboardEndpoint = DashboardAddress.FromUrls(urls);
        string? added = null;
        if (app.DashboardEndpoint is null && places)
        {
            app.PlacesDashboard = true;
            added = DashboardAddress.Unplaced;
        }
        else if (app.DashboardEndpoint is null)
        {
            app.DashboardEndpoint = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{WebAddress.FreeLoopbackPort()}"));
            added = app.DashboardEndpoint.AbsoluteUri;
        }
        app.DashboardApiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        environment[AspireVariables.DashboardApiKey] = app.DashboardApiKey;
        environment[AspireVariables.DashboardSecondApiKey] = app.DashboardApiKey;
        if (added is not null)
        {
            environment[AspNetCoreVariables.Urls] = string.IsNullOrWhiteSpace(urls) ? added : $"{urls.TrimEnd(';')};{added}";
        }
        // Its pages' login token: the one it is given, else one of Passenger's, so its dashboard opens signed in.
        string? Named(string name) => environment.TryGetValue(name, out string? value) ? value : Environment.GetEnvironmentVariable(name);
        bool open = bool.TryParse(Named(AspireVariables.DashboardAllowsAnonymous) ?? Named(AspireVariables.DotnetDashboardAllowsAnonymous), out bool anonymous) && anonymous;
        string? token = open ? null : new[] { Named(AspireVariables.DashboardBrowserToken), Named(AspireVariables.DotnetDashboardBrowserToken) }.FirstOrDefault(given => given is { Length: > 0 });
        if (!open && token is null)
        {
            token = environment[AspireVariables.DashboardBrowserToken] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        }
        if (token is not null)
        {
            ContainerSecrets.Mark(token);
        }
        app.DashboardToken = token;
        app.PlaceDashboard(DashboardAddress.PageFrom(environment.TryGetValue(AspNetCoreVariables.Urls, out string? listened) ? listened : urls));
    }

    private Task<AspireExecutionServer> StartEndpointAsync(AspireAppRun app, CancellationToken cancellation)
    {
        return app.EndpointStarting = StartAndPublishAsync();

        async Task<AspireExecutionServer> StartAndPublishAsync()
        {
            using CancellationTokenSource startup = CancellationTokenSource.CreateLinkedTokenSource(cancellation, app.Lifetime.Token);
            AspireExecutionServer execution = await AspireExecutionServer.StartAsync(
                (launch, cancel) => CreateOnUiAsync(app, launch, cancel),
                (handle, cancel) => app.Lifetime.IsCancellationRequested ? Task.CompletedTask : StopForServerAsync(app, handle, cancel), startup.Token).ConfigureAwait(false);
            app.Execution = execution;
            if (startup.IsCancellationRequested)
            {
                await execution.DisposeAsync().ConfigureAwait(false);
                startup.Token.ThrowIfCancellationRequested();
            }
            return execution;
        }
    }

    /// <summary>A session's stop the orchestrator asks, or its connection's end leaves to the server: done once its program has
    /// gone, or once the run itself is ending, whose own end stops every session it has.</summary>
    private async Task StopForServerAsync(AspireAppRun app, AspireProjectSession handle, CancellationToken cancel)
    {
        try
        {
            await UiThread.InvokeAsync(async () =>
            {
                cancel.ThrowIfCancellationRequested();
                if (!app.Lifetime.IsCancellationRequested)
                {
                    await StopResourceAsync(app, handle.Id);
                }
                return true;
            }).WaitAsync(cancel).WaitAsync(app.Lifetime.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (app.Lifetime.IsCancellationRequested && !cancel.IsCancellationRequested)
        {
            // The run ended as the stop waited: its own end (Stop, the folder's) stops the session.
        }
    }

    private async Task<AspireProjectSession> CreateOnUiAsync(AspireAppRun app, AspireProjectLaunch request, CancellationToken cancel)
    {
        Task<AspireProjectSession> creating = UiThread.InvokeAsync(() => StartResourceAsync(app, request, cancel));
        try
        {
            return await creating.WaitAsync(cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // A request can give up after its UI launch succeeds; that late process still belongs to the app.
            IdeErrors.Observe(CleanLateLaunchAsync());
            throw;
        }

        async Task CleanLateLaunchAsync()
        {
            AspireProjectSession handle;
            try
            {
                handle = await creating.ConfigureAwait(false);
            }
            catch (Exception) when (creating.IsFaulted || creating.IsCanceled)
            {
                // The start failed, or was stopped, after its request gave up: it stopped its own service, so none came late.
                return;
            }
            try
            {
                if (!app.Lifetime.IsCancellationRequested)
                {
                    await UiThread.InvokeAsync(async () =>
                    {
                        if (!app.Lifetime.IsCancellationRequested)
                        {
                            await StopResourceAsync(app, handle.Id);
                        }
                        return true;
                    }).WaitAsync(app.Lifetime.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                IdeErrors.Report(error);
            }
        }
    }

    private static async Task DisposeEndpointAsync(Task<AspireExecutionServer> starting)
    {
        try
        {
            AspireExecutionServer execution = await starting.ConfigureAwait(false);
            await execution.DisposeAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<LaunchPlan> ResolveAppHostAsync(RunConfiguration configuration, WorkspaceModel? configured, Func<BuildStep, Task<BuildOutcome>> build,
        CancellationToken cancellation)
    {
        if (AspireAppHosts.RunsThroughCli(configuration.Project))
        {
            return await ThroughCliAsync(configuration, cancellation);
        }
        if (!Path.GetExtension(configuration.Project).Equals(".cs", StringComparison.OrdinalIgnoreCase))
        {
            if (configuration.Program.Length > 0)
            {
                throw new LaunchException(AspireWords.LaunchBuiltTarget);
            }
            return await LaunchPlan.ResolveAsync(configuration, workspace.Projects, configured, stateFolder, cancellation);
        }
        if (configuration.Program.Length > 0 || configuration.Framework.Length > 0)
        {
            throw new LaunchException(AspireWords.FileFramework);
        }
        string folder = Path.GetDirectoryName(configuration.Project)!;
        // What it reads of the disk (the file, its folder, its launch profile) is read off the UI thread.
        configuration = await BackgroundWork.Run(() =>
        {
            if (!AspireAppHosts.IsSingleFile(configuration.Project))
            {
                throw new LaunchException(AspireWords.NoAppHostDirective(Passenger.Host.AspireHosts.Sdk, Passenger.Host.AspireHosts.Package));
            }
            if (AspireAppHosts.SingleFileWhyNot(configuration.Project, Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)) is { } unsupported)
            {
                throw new LaunchException(unsupported);
            }
            return ReadFileProfile(configuration);
        }, cancellation);
        string output = Path.Combine(stateFolder, "aspire", FileNames.Hash(PathNames.Canonical(configuration.Project), 64).ToUpperInvariant(), "output");
        // A build of the Build window's: Stop ends it, Problems lists what it found.
        if (configuration.BuildBeforeLaunch && await build(new BuildStep(configuration.Project, null, output)) is { Succeeded: false } failed)
        {
            throw new LaunchException(failed.Message);
        }
        cancellation.ThrowIfCancellationRequested();
        MSBuildQuestion built = new([]) { Properties = [Passenger.Host.CarriedProperties.TargetPath] };
        MSBuildAnswer evaluated;
        try
        {
            evaluated = await MSBuildQuestions.AskOfProgramAsync(configuration.Project, output, configured?.BuildArgumentsFor(configuration.Project) ?? [], built, cancellation);
        }
        catch (UntrustedFolderException untrusted)
        {
            throw new LaunchException(untrusted.Why);
        }
        string target = evaluated.Property(Passenger.Host.CarriedProperties.TargetPath) ?? string.Empty;
        if (!evaluated.Succeeded || !Path.IsPathFullyQualified(target) || !await BackgroundWork.Run(() => File.Exists(target), cancellation))
        {
            throw new LaunchException(AspireWords.TargetUnresolved(Passenger.Host.CarriedProperties.TargetPath));
        }
        string Expand(string value)
        {
            string expanded = Environment.ExpandEnvironmentVariables(value.Replace($"$({MSBuildNames.ProjectDir})", folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (expanded.Contains("$(", StringComparison.Ordinal))
            {
                throw new LaunchException(AspireWords.FileMacro(MSBuildNames.ProjectDir));
            }
            return expanded;
        }
        return new LaunchPlan
        {
            Name = configuration.Name,
            Program = target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? Dotnet.Host(folder) : target,
            Arguments = [.. target.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? new[] { target } : [],
                .. CommandLine.Split(Expand(configuration.Arguments))],
            WorkingDirectory = configuration.WorkingDirectory.Length == 0 ? folder : PathNames.Canonical(Path.Combine(folder, Expand(configuration.WorkingDirectory))),
            Environment = configuration.Environment.ToDictionary(variable => variable.Key, variable => Expand(variable.Value)),
            Project = configuration.Project,
            Built = target,
        };
    }

    /// <summary>An AppHost of another language, started as aspire run starts it, which builds it and the .NET projects it adds:
    /// the CLI in its folder, told the AppHost, never to ask, and the configuration's arguments for the AppHost, with what the
    /// CLI gives it to run with (<see cref="AspireAppHosts.CliProfile"/>) and the configuration's own over it, so the
    /// addresses Passenger reaches its resource service and dashboard at are those it serves on.</summary>
    private async Task<LaunchPlan> ThroughCliAsync(RunConfiguration configuration, CancellationToken cancellation)
    {
        if (configuration.Program.Length > 0 || configuration.Framework.Length > 0 || configuration.LaunchProfile.Length > 0)
        {
            throw new LaunchException(AspireWords.RunsThroughCli(Path.GetFileName(configuration.Project)));
        }
        string? given = Cli;
        (string? cli, Dictionary<string, string> environment) = await BackgroundWork.Run(() => (given ?? Programs.Command("aspire"), AspireAppHosts.CliProfile(configuration.Project)),
            cancellation);
        if (cli is null)
        {
            throw new LaunchException(Refusals.NoAspireCli(Path.GetFileName(configuration.Project)));
        }
        foreach ((string name, string value) in configuration.Environment)
        {
            environment[name] = value;
        }
        IReadOnlyList<string> arguments = CommandLine.Split(configuration.Arguments);
        return new LaunchPlan
        {
            Name = configuration.Name,
            Program = cli,
            Arguments = ["run", "--apphost", configuration.Project, "--non-interactive", "--nologo", .. arguments.Count > 0 ? ["--", .. arguments] : (string[])[]],
            WorkingDirectory = Path.GetDirectoryName(configuration.Project)!,
            Environment = environment,
            Project = configuration.Project,
        };
    }

    /// <summary>A single-file AppHost's configuration with its launch profile's values (the one it names, else the first) and
    /// the profile's name in <see cref="LaunchProfile.NameVariable"/>, as dotnet run gives them, what the configuration sets
    /// itself kept; as it is with no profile to read and none named.</summary>
    internal static RunConfiguration ReadFileProfile(RunConfiguration configuration)
    {
        IReadOnlyList<LaunchProfile> profiles = LaunchProfile.Read(LaunchProfile.FileSettingsPath(configuration.Project));
        if (profiles.FirstOrDefault(profile => configuration.LaunchProfile.Length == 0 || profile.Name == configuration.LaunchProfile) is not { } chosen)
        {
            return configuration.LaunchProfile.Length == 0 ? configuration
                : throw new LaunchException(AspireWords.ProfileNotFound(configuration.LaunchProfile));
        }
        // A profile naming no command runs the AppHost itself.
        LaunchProfile profile = chosen.Command is null ? chosen with { Command = LaunchProfile.ProjectCommand } : chosen;
        if (!profile.RunsProject)
        {
            throw new LaunchException(AspireWords.FileProfileKind);
        }
        Dictionary<string, string> environment = profile.Environment();
        environment.TryAdd(LaunchProfile.NameVariable, chosen.Name);
        foreach ((string name, string text) in configuration.Environment)
        {
            environment[name] = text;
        }
        return configuration with
        {
            Environment = environment,
            Arguments = configuration.Arguments.Length > 0 ? configuration.Arguments : profile.CommandLineArgs ?? string.Empty,
            WorkingDirectory = configuration.WorkingDirectory.Length > 0 ? configuration.WorkingDirectory : profile.WorkingDirectory ?? string.Empty,
        };
    }

    private async Task<AspireProjectSession> StartResourceAsync(AspireAppRun app, AspireProjectLaunch request, CancellationToken cancellation)
    {
        UiThread.Check();
        // Profile's limit counts from DCP's request for the service it records, which this start claims as it is asked.
        bool profiling = ClaimsProfile(app, request);
        try
        {
            return await StartRequestedAsync(app, request, profiling, cancellation);
        }
        catch (Exception error) when (profiling)
        {
            app.ProfileStarted.TrySetResult(app.PastProfileLimit() ?? (error is OperationCanceledException ? BuildRunController.StoppedStarting(app.Name) : RefusedException.Of(error)));
            throw;
        }
    }

    /// <summary>Whether this start is the one Profile of its configuration records: the first asked for of its run's AppHosts,
    /// or of the service Profile chose; claimed, the profile's time limit counts from now and falls due on its own timer or,
    /// by the clock, as the start lands or fails, whichever comes first, so a start that ends after it is past it however
    /// late the timer or Profile's start runs.</summary>
    private bool ClaimsProfile(AspireAppRun app, AspireProjectLaunch request)
    {
        string path = PathNames.Canonical(request.ProjectPath);
        string? name = request.Environment.FirstOrDefault(variable => variable.Name == OtelVariables.ServiceName)?.Value;
        if (app.Mode != RunStart.Profile || apps.Any(candidate => candidate.Group == app.Group && candidate.ProfileClaimed)
            || app.ProfileTarget is { } selected && !(PathNames.Same(selected.AppHost, app.Configuration.Project) && name == selected.Name
                && app.Configuration.ServiceProjects.TryGetValue(selected.Name, out string? selectedProject) && PathNames.Same(selectedProject, path)))
        {
            return false;
        }
        app.ProfileClaimed = true;
        string service = name ?? Path.GetFileNameWithoutExtension(path);
        TimeSpan limit = Waits.Of(ProfileLimit);
        Words past = AspireWords.NotProfiledWithin(service, Durations.Words(limit));
        app.ProfileDue = (Stopwatch.GetTimestamp(), limit, past);
        app.ProfileAsked.TrySetResult(service);
        Task due = Task.Delay(limit, app.Lifetime.Token);
        if (limitHeld is { } held)
        {
            limitHeld = null;
            due = Task.WhenAll(due, held);
        }
        IdeErrors.Observe(due.ContinueWith(_ => app.ProfileStarted.TrySetResult(past),
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
        return true;
    }

    /// <summary>The launch profile a Functions app runs in, as its AppHost takes one for it: the AppHost's own profile's name
    /// where the app has one of it, else its first that runs a program; null for none.</summary>
    private static LaunchProfile? FunctionsProfile(IReadOnlyList<LaunchProfile> profiles, string? appHosts) =>
        profiles.FirstOrDefault(p => p.Name == appHosts)
        ?? profiles.FirstOrDefault(p => string.IsNullOrEmpty(p.Command) || p.RunsProject || p.Is(LaunchProfile.ExecutableCommand));

    private async Task<AspireProjectSession> StartRequestedAsync(AspireAppRun app, AspireProjectLaunch request, bool profiling, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (app.Stopping || workspace.IsEnded || disposed || app.Resources.Count >= 200)
        {
            throw new LaunchException(AspireWords.StoppingOrLimit);
        }
        string path = PathNames.Canonical(request.ProjectPath);
        if (Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase))
        {
            throw new LaunchException(AspireWords.FileServiceUnsupported);
        }
        ProjectModel? known = workspace.Projects.FirstOrDefault(project => PathNames.Same(project.Path, path));
        bool referenced = workspace.Projects.Any(project => project.ProjectReferences.Any(reference => PathNames.Same(reference, path)));
        if (!WorkspaceModel.IsCSharpProject(path))
        {
            throw new LaunchException(AspireWords.OutsideWorkspace);
        }
        // One the folder holds, or reaches as its solution's and its AppHosts' projects beside it (lent its trust), or one referenced.
        if (known is null && !referenced && !workspace.Reaches(path))
        {
            Words refused = workspace.WhyNotReached(path);
            Say(app, refused);
            throw new LaunchException(refused);
        }
        ProjectModel project = known ?? ProjectModel.Unevaluated(path);
        string? profileName = request.DisableLaunchProfile ? null : request.LaunchProfile ?? app.Configuration.LaunchProfile;
        // What the request loads into the service is the person's own: in the run's folders, the home folder or the system's.
        string[] own = [.. new[] { workspace.Folder, Path.GetDirectoryName(path), Path.GetDirectoryName(app.Configuration.Project) }.OfType<string>(), .. LoadingVariables.PersonsFolders()];
        // The project, its launch profiles and the files the request loads are read off the UI thread.
        (bool exists, LaunchProfile? profile, Words? loads) = await BackgroundWork.Run(() => (File.Exists(path),
            request.Functions ? FunctionsProfile(LaunchProfile.Read(project), profileName)
            : profileName is null ? null : LaunchProfile.Read(project).FirstOrDefault(candidate => candidate.Name == profileName),
            LoadingVariables.WhyNot(request.Environment.Select(variable => (variable.Name, variable.Value)), own)), cancellation);
        if (!exists)
        {
            throw new LaunchException(AspireWords.OutsideWorkspace);
        }
        if (loads is not null)
        {
            throw new LaunchException(Refusals.LoadsOthersCode(project.Shown, loads));
        }
        if (app.Stopping || workspace.IsEnded || disposed)
        {
            throw new LaunchException(AspireWords.StoppingOrLimit);
        }
        RunConfiguration configuration = profile is null
            ? new RunConfiguration { Name = project.Name, Project = path, WorkingDirectory = RunConfiguration.WorkingFolderOf(project) }
            : RunConfiguration.From(project, profile) with { Name = project.Name };
        configuration = configuration with { BuildBeforeLaunch = false, LaunchBrowser = false, Console = ConsoleKind.Internal };
        LaunchPlan plan = await LaunchPlan.ResolveAsync(configuration,
            known is null ? [.. workspace.Projects, project] : workspace.Projects, app.Workspace ?? workspace.Workspace, stateFolder, cancellation);
        Dictionary<string, string> environment = new(plan.Environment, StringComparer.Ordinal);
        foreach (AspireEnvironmentVariable variable in request.Environment)
        {
            environment[variable.Name] = variable.Value;
        }
        if (app.OverHttp)
        {
            // No certificate for this run: a service told to serve HTTPS serves HTTP where it would have.
            foreach ((string name, string value) in DevelopmentCertificate.OverHttp(environment))
            {
                environment[name] = value;
            }
        }
        foreach ((string name, string value) in app.CertificateGiven)
        {
            environment.TryAdd(name, value);
        }
        IReadOnlyList<string> arguments = request.Arguments is { } given
            ? [.. plan.Arguments.Take(plan.Leading), .. given]
            : plan.Arguments;
        plan = plan with { Name = $"{app.Configuration.Name} / {project.Name}", Environment = environment, Arguments = arguments };
        // A project not loaded in the folder, whose evaluation has not said it is a Functions app.
        if (request.Functions && !plan.Functions)
        {
            string func = await BackgroundWork.Run(FunctionsHost.Func, cancellation) ?? throw new LaunchException(Refusals.NoFunc(project.Shown));
            plan = FunctionsHost.Plan(plan, func, [.. plan.Arguments.Skip(plan.Leading)]);
        }
        LaunchPlan stamped = plan;
        string stamp = await BackgroundWork.Run(() => AspireResourceRun.ReadBuiltStamp(stamped), cancellation);
        cancellation.ThrowIfCancellationRequested();
        if (app.Stopping || workspace.IsEnded || app.Resources.Count >= 200)
        {
            throw new LaunchException(AspireWords.EndedDuringLaunch);
        }
        if (UnseenApps.WhyNot(plan, "run") is { } seen)
        {
            throw new LaunchException(seen);
        }
        AspireResourceRun resource = new(request.SessionId, request.DcpInstanceId, path, plan) { BuiltStamp = stamp };
        resource.ResourceName = request.Environment.FirstOrDefault(variable => variable.Name == OtelVariables.ServiceName)?.Value;
        string serviceName = ((IRunService)resource).Name;
        if (app.LeftUnstarted(serviceName, ResourceAction(app.Configuration, resource) == ServiceStart.DontStart))
        {
            throw new LaunchException(app.WhyNotStarted(serviceName));
        }
        app.Resources.Add(resource.Id, resource);
        using CancellationTokenSource starting = CancellationTokenSource.CreateLinkedTokenSource(cancellation, app.Lifetime.Token, resource.Stopping.Token);
        cancellation = starting.Token;
        Words? failure = null;
        try
        {
            // Held as the run decides from its first start (FirstHold); the one Profile records, for the profiler.
            RunStart? chosen = app.Starting(resource, () => FirstHold(app, resource, request));
            RunStart? held = profiling ? RunStart.Profile : chosen;
            if (request.Functions)
            {
                // A Functions app's worker, which func starts, is debugged alone: never profiled, nor attached to quietly.
                held = held == RunStart.Profile ? throw new LaunchException(Refusals.FunctionsUnprofiled(serviceName)) : held == RunStart.Debug ? held : null;
            }
            resource.Inspection = request.Functions ? null : LiveApp.For(plan, workspace.Overlays);
            if (resource.Inspection is { } inspection)
            {
                inspection.BindingFailed += (_, _) => BindingsFailed();
                Inspected?.Invoke(inspection);
            }
            LaunchPlan inspected = resource.Inspection?.Plan ?? plan;
            LaunchPlan unheld = inspected;
            if (request.Functions && held is not null)
            {
                // Never recorded: func gives it startup hooks of its own in place of the one a recorded program needs.
                inspected = FunctionsHost.Debugged(inspected);
            }
            // Held until what attaches lets it go, never where nothing can; the profiler's gets no changeable code to measure.
            else if (held is not null && AspireAppRun.DiagnosticsOff(inspected.Environment) is null)
            {
                Dictionary<string, string> holding = new(inspected.Environment, StringComparer.Ordinal);
                foreach ((string name, string value) in HeldStart.Variables(changeable: held != RunStart.Profile))
                {
                    holding[name] = value;
                }
                inspected = Recorded(resource, inspected with { Environment = holding }, held);
                // Debugged with Hot Reload, it runs its update handlers as each update lands, through Passenger's hook.
                bool reloaded = held == RunStart.HotReload || held == RunStart.Debug && workspace.Debug.HotReloadOn();
                if (reloaded && UpdateHandlerHook.For(inspected) is ({ } hook, { } hooked))
                {
                    (resource.Handlers, inspected) = (hook, hooked);
                }
                // Recorded without it, the hook only places the entry each thread starts through, which recording moves.
                else if (resource.Recorder is not null)
                {
                    inspected = inspected with { Environment = UpdateHandlerHook.Placing(inspected, inspected.Environment) };
                }
                // A web service's pages kept up with its static files and its updates, through the SDK's own browser refresh.
                if (reloaded)
                {
                    (BrowserRefresh? browser, LaunchPlan refreshed, Words? unkept) = await BrowserRefresh.ForAsync(inspected);
                    (resource.Browser, inspected) = (browser, refreshed);
                    if (unkept is not null)
                    {
                        resource.Console.Say(unkept);
                    }
                }
            }
            if (request.Arguments is { Length: > 0 })
            {
                // Those the AppHost marks sensitive are known secrets before its command line is echoed and logged.
                await ArgumentsSaidAsync(app, resource, cancellation);
            }
            await StartedAsync(inspected);
            resource.Held = held == RunStart.Profile ? null : held;
            // The run of services' one attach to this start, whose session (or recording) lets it go: a Functions app's to its worker.
            if (held is { } purpose && (request.Functions && (resource.Worker = await FunctionsHost.StartedWorkerAsync(resource.ProcessId ?? throw new LaunchException(BuildRunController.StoppedStarting(serviceName)), cancellation)) is null
                ? FunctionsHost.NoWorker
                : await (AttachStart ?? throw new LaunchException(AspireWords.DebuggerUnavailable))(app, resource, purpose, cancellation)) is { } unattached)
            {
                if (purpose == RunStart.Profile)
                {
                    throw new LaunchException(unattached);
                }
                // Held for a debugger that could not reach it, it would wait for good: it runs on unheld, said.
                await app.HoldAsync(resource, null, CancellationToken.None);
                resource.Held = null;
                if (request.Functions)
                {
                    await UnheldFunctionsAsync(unheld);
                }
                else
                {
                    await LetGoAsync(resource.ProcessId);
                }
                Say(app, request.Functions ? AspireWords.RunsUndebuggedFunc(serviceName, app.Name, unattached) : AspireWords.RunsUndebugged(serviceName, app.Name, unattached));
            }
            cancellation.ThrowIfCancellationRequested();
            if (profiling)
            {
                app.ProfileStarted.TrySetResult(app.PastProfileLimit());
            }
            Changed?.Invoke(this, EventArgs.Empty);
            return new AspireProjectSession(resource.Id, resource.ProcessId);
        }
        catch (Exception error)
        {
            failure = RefusedException.Of(error);
            await StopResourceAsync(app, resource.Id);
            throw;
        }
        finally
        {
            app.Landed(resource, failure);
        }

        // The resource's program started from the plan, its runner the resource's: only the runner it has now ends it.
        async Task StartedAsync(LaunchPlan started)
        {
            ProcessRunner runner = resource.Runner = new ProcessRunner(resource.Console, takesInput: true);
            runner.OutputLine += (_, output) => app.Execution?.NotifyServiceLog(request.DcpInstanceId, request.SessionId, output.Text, output.IsError);
            runner.Exited += (_, code) =>
            {
                if (resource.Runner == runner)
                {
                    Finished(app, resource, code);
                }
            };
            if (await runner.StartAsync(started.Start(), started.Environment) is { } refused)
            {
                throw new LaunchException(refused);
            }
            resource.ProcessId = runner.ProcessId;
        }

        // A held worker, and each func's host starts as the last times out, waits for a debugger: func starts again unheld.
        async Task UnheldFunctionsAsync(LaunchPlan unheld)
        {
            if (resource.Runner is not { } held)
            {
                return;
            }
            resource.Runner = null;
            resource.Worker = null;
            held.Stop();
            await held.Ended;
            held.Dispose();
            cancellation.ThrowIfCancellationRequested();
            await StartedAsync(unheld);
        }
    }

    /// <summary>What a service's start says of itself the person is to hear, said in the window: a service held at its start
    /// for a debugger that could not reach it, which then runs on unheld; a start refused before it began.</summary>
    public event EventHandler<Words>? Said;

    /// <summary>Says what a service's start says of itself (<see cref="Said"/>), written in its AppHost's console too.</summary>
    private void Say(AspireAppRun app, Words said)
    {
        app.Console.Say(said, error: true);
        Said?.Invoke(this, said);
    }

    /// <summary>How long a start DCP gave arguments waits for its AppHost to say them (<see cref="ArgumentsSaidAsync"/>).</summary>
    private static readonly TimeSpan ArgumentsWait = TimeSpan.FromSeconds(5);

    /// <summary>Waits, up to <see cref="ArgumentsWait"/>, for the AppHost to say the arguments DCP gave a start as its
    /// resource's (<c>resource.appArgs</c>, which DCP's request and the AppHost's word race to bring), so those it marks
    /// sensitive are known secrets (<see cref="Containers.ContainerSecrets.Arguments"/>) wherever its command line is shown;
    /// only where the AppHost has shown it says them (<see cref="AspireInteractions.SaysArguments"/>), and not at all once said.</summary>
    private static async Task ArgumentsSaidAsync(AspireAppRun app, AspireResourceRun resource, CancellationToken cancellation)
    {
        if (app.Interactions is not { SaysArguments: true } interactions)
        {
            return;
        }
        using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        waiting.CancelAfter(Waits.Of(ArgumentsWait));
        try
        {
            while (true)
            {
                (IReadOnlyList<AspireResource> resources, Task moved) = await interactions.FollowedAsync(waiting.Token);
                if (resource.ResourceIn(resources) is { } own && AspireJson.Properties(own.Data, "properties").Any(property => property.Name == "resource.appArgs"))
                {
                    return;
                }
                await moved.WaitAsync(waiting.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            if (waiting.IsCancellationRequested)
            {
                IdeLog.Write(IdeLog.Ide, $"Aspire: {((IRunService)resource).Name} starts with arguments its AppHost had not said within {Durations.Said(Waits.Of(ArgumentsWait))}");
            }
        }
        catch (IOException)
        {
            // The resources' stream has ended: nothing more will be said of them.
        }
    }

    /// <summary>A resource's plan held for the debugger, with the variables that load its recorder added where recording is
    /// on, the region they name kept by the resource for its session to take.</summary>
    private LaunchPlan Recorded(AspireResourceRun resource, LaunchPlan plan, RunStart? held)
    {
        if (held != RunStart.Debug || workspace.Debug.RecorderFor(plan.Environment) is not { } recording)
        {
            return plan;
        }
        resource.Recorder = recording.Region;
        Dictionary<string, string> environment = new(plan.Environment, StringComparer.Ordinal);
        foreach ((string name, string value) in recording.Variables)
        {
            environment[name] = value;
        }
        return plan with { Environment = environment };
    }

    /// <summary>Lets a program held at its runtime's start go (<see cref="HeldStart"/>), its hold cleared for what it starts;
    /// one already going, or gone, is left as it is.</summary>
    private static Task LetGoAsync(int? process) => process is not int id ? Task.CompletedTask : BackgroundWork.Run(async () =>
    {
        if (await HeldStart.LetGoAsync(id) is { } why)
        {
            IdeLog.Write(IdeLog.Ide, string.Create(CultureInfo.InvariantCulture, $"Aspire: process {id} was not let go: {why.English}"));
        }
    });

    /// <summary>What a service is held at its start for, its first start in a run: as a person chose it as the configuration
    /// last ran, else debugged where the configuration marks it Debug, or, with none marked, where DCP's request says;
    /// quietly for Hot Reload under Run with Hot Reload; else unheld (every one but the one profiled under Profile).</summary>
    private RunStart? FirstHold(AspireAppRun app, AspireResourceRun resource, AspireProjectLaunch request)
    {
        if (app.Mode == RunStart.Profile)
        {
            return null;
        }
        bool marked = app.Configuration.ServiceActions.Values.Contains(ServiceStart.Debug);
        bool debugging = Chosen?.Invoke(app.Configuration.Name, ((IRunService)resource).Name)
            ?? (marked ? ResourceAction(app.Configuration, resource) == ServiceStart.Debug : request.Mode == AspireRunModes.Debug);
        return debugging ? RunStart.Debug : app.Mode == RunStart.HotReload ? RunStart.HotReload : null;
    }

    private static ServiceStart? ResourceAction(RunConfiguration configuration, AspireResourceRun resource)
    {
        return resource.ResourceName is { } name && configuration.ServiceActions.TryGetValue(name, out ServiceStart action)
            && configuration.ServiceProjects.TryGetValue(name, out string? project) && PathNames.Same(project, resource.Project)
                ? action : null;
    }

    private void Finished(AspireAppRun app, AspireResourceRun resource, int? exitCode)
    {
        UiThread.Check();
        if (disposed)
        {
            return;
        }
        app.Execution?.NotifyProcessTerminated(resource.InstanceId, resource.Id, exitCode is int code ? unchecked((uint)code) : null);
        resource.Stopping.Cancel();
        // Its own session and recording, as Stop's order ends them: the program has gone by itself.
        BackgroundWork.Track(app.EndSessionsAsync(workspace.Debug, [resource]));
        resource.Inspection?.Dispose();
        resource.Handlers?.Dispose();
        resource.Browser?.Dispose();
        resource.Recorder?.Dispose();
        resource.Runner?.Dispose();
        app.Resources.Remove(resource.Id);
        if (SelectedService == resource)
        {
            SelectedService = null;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The service of a resource whose program shuts down, asked to end: by its project and name, or, among several,
    /// its replica, as its AppHost no longer says it runs; null for none.</summary>
    private AspireResourceRun? ShuttingDown(AspireSelection selection)
    {
        AspireResourceRun[] asked = FindApp(selection.AppHostPath) is { } app && selection.Resource.Source is { } source
            ? [.. app.Services.Where(s => IsAsked(s) && PathNames.Same(s.Project, source) && selection.Resource.IsNamed(((IRunService)s).Name))] : [];
        return asked.Length > 1 ? asked.FirstOrDefault(s => selection.Resource.Name == s.Replica || selection.Resource.Name == s.Instance) : asked.FirstOrDefault();
    }

    private static bool IsAsked(AspireResourceRun service) => service.Runner is { IsRunning: true, Stopped: StopWay.Asked };

    /// <summary>Whether a resource's command, its Stop or its Restart, asked for now ends its service at once, as that shuts
    /// down already (<see cref="EndNow(AspireSelection, string)"/>).</summary>
    public bool EndsNow(AspireSelection selection, string command) =>
        command is "stop" or "resource-stop" or "restart" or "resource-restart" && ShuttingDown(selection) is not null;

    /// <summary>A resource's Stop or Restart asked for again while its service shuts down: its program is ended at once, what
    /// its AppHost was asked first going on from there. False where none shuts down, or for another command.</summary>
    public bool EndNow(AspireSelection selection, string command)
    {
        UiThread.Check();
        if (!EndsNow(selection, command))
        {
            return false;
        }
        ShuttingDown(selection)!.Runner!.End();
        return true;
    }

    /// <summary>Ends a service's start, its session, recording and program, once however many ask, saying what
    /// <paramref name="says"/> gives as its program is asked to end, else Stop's own line.</summary>
    private Task StopResourceAsync(AspireAppRun app, string id, Func<Words>? says = null)
    {
        UiThread.Check();
        if (!app.Resources.TryGetValue(id, out AspireResourceRun? resource))
        {
            return Task.CompletedTask;
        }
        return resource.Ending ??= StopOwnedAsync();

        async Task StopOwnedAsync()
        {
            resource.Stopping.Cancel();
            // Stop's order: its session (its own alone) and its recording, its snapshot read, before its program.
            await app.EndSessionsAsync(workspace.Debug, [resource]);
            DebugSession? left = (resource.DebugTab?.Session ?? resource.Debugged) is { State: not DebugState.Ended } own ? own : null;
            if (resource.Runner is { } runner)
            {
                if (runner.IsRunning)
                {
                    runner.Stop(says);
                    await runner.Ended;
                }
                runner.Dispose();
            }
            if (left is not null)
            {
                // Let run to its program's end, it ends with it.
                left.ProgramGone();
                await left.Over;
            }
            resource.Inspection?.Dispose();
            resource.Handlers?.Dispose();
            resource.Browser?.Dispose();
            resource.Recorder?.Dispose();
            app.Resources.Remove(id);
            if (SelectedService == resource)
            {
                SelectedService = null;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task StopAppAsync(AspireAppRun app, Func<Words>? says = null)
    {
        UiThread.Check();
        if (app.Stopping)
        {
            await app.Stopped.Task;
            return;
        }
        app.Stopping = true;
        app.Lifetime.Cancel();
        try
        {
            // Stop's order, every run of services': the sessions and the recording reaching its services end first.
            await app.EndSessionsAsync(workspace.Debug);
            await StopResourcesAsync();
            app.Runner.Stop(says);
            app.Following?.Dispose();
            if (app.Interactions is { } interactions)
            {
                await interactions.DisposeAsync();
            }
            if (app.Runner.IsRunning)
            {
                await app.Runner.Ended;
            }
            // Its orchestrator, which shuts down with it, is answered until then.
            if (app.EndpointStarting is { } starting)
            {
                await DisposeEndpointAsync(starting);
            }
            await StopResourcesAsync();
            // Its session containers last, once its AppHost has gone.
            await Containers.TakeDownAsync(app.Configuration.Project, "as its AppHost stopped");
        }
        finally
        {
            EndNow(app);
            app.Console.SetRunning(false);
            app.Runner.Dispose();
            app.LetGoBuilt();
            apps.Remove(app);
            app.Stopped.TrySetResult();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        Task StopResourcesAsync() => Task.WhenAll(app.Resources.Keys.ToArray().Select(id => StopResourceAsync(app, id, says)));
    }

    /// <summary>Ends an AppHost's program and its services' at once, those asked to end that have not among them.</summary>
    private static void EndNow(AspireAppRun app)
    {
        foreach (AspireResourceRun resource in app.Resources.Values)
        {
            resource.Runner?.End();
        }
        app.Runner.End();
    }

    /// <summary>Stop of an AppHost (<see cref="StopAppAsync"/>), its services and then its program asked to end; asked again
    /// meanwhile, what still runs of it is ended at once, as is a service that shut down alone already. Their consoles say what
    /// <paramref name="says"/> gives, else Stop's own line.</summary>
    private Task StopAskedAsync(AspireAppRun app, Func<Words>? says = null)
    {
        if (app.Stopping)
        {
            EndNow(app);
        }
        foreach (AspireResourceRun service in app.Resources.Values.Where(IsAsked).ToArray())
        {
            service.Runner!.End();
        }
        return StopAppAsync(app, says);
    }

    public Task StopGroupAsync(string group, Func<Words>? says = null) => Task.WhenAll(apps.Where(app => app.Group == group).ToArray().Select(app => StopAskedAsync(app, says)));
    public Task StopAllAsync() => Task.WhenAll(apps.ToArray().Select(app => StopAskedAsync(app)));

    public Task CloseAsync()
    {
        UiThread.Check();
        if (disposed)
        {
            return closing ?? Task.CompletedTask;
        }
        disposed = true;
        AspireAppRun[] owned = apps.ToArray();
        foreach (AspireAppRun app in owned)
        {
            app.Stopping = true;
            app.LetGoBuilt();
        }
        lifetime.Cancel();
        List<(AspireAppRun App, AspireResourceRun[] Resources, Task Debuggers)> captured = [];
        foreach (AspireAppRun app in owned)
        {
            app.Lifetime.Cancel();
            AspireResourceRun[] resources = app.Resources.Values.ToArray();
            foreach (AspireResourceRun resource in resources)
            {
                resource.Stopping.Cancel();
            }
            // Stop's order: each start's own session (in its tab, or quietly for Hot Reload) ends before its program.
            Task debuggers = app.EndSessionsAsync(workspace.Debug, resources, closing: true);
            foreach (AspireResourceRun resource in resources)
            {
                resource.Inspection?.Dispose();
                // A hook no debugger took waits for its program, held or ended, until it is let go; one a debugger took goes with it too.
                resource.Handlers?.Dispose();
                resource.Browser?.Dispose();
                resource.Recorder?.Dispose();
            }
            captured.Add((app, resources, debuggers));
            app.Resources.Clear();
            app.Interactions?.Dispose();
            app.Console.SetRunning(false);
        }
        apps.Clear();
        startingPaths.Clear();
        SelectedService = null;
        // A recording of a service, the profiler's attach, is let go with the folder's profiler (ProjectSession's end).
        Task rundown = Task.CompletedTask;
        List<Task> endings = [];
        foreach ((AspireAppRun app, AspireResourceRun[] resources, Task debuggers) in captured)
        {
            Task prerequisite = Task.WhenAll(rundown, debuggers);
            List<Task> pending = [prerequisite, app.Runner.DeferStopAfter(prerequisite)];
            foreach (AspireResourceRun resource in resources)
            {
                if (resource.Runner is { } runner)
                {
                    pending.Add(runner.DeferStopAfter(prerequisite));
                    runner.Dispose();
                }
            }
            if (app.EndpointStarting is { } endpoint)
            {
                pending.Add(DisposeEndpointAfterAsync(prerequisite, endpoint));
            }
            if (app.Interactions is { } interactions)
            {
                pending.Add(interactions.DisposeAsync().AsTask());
            }
            app.Following?.Dispose();
            app.Runner.Dispose();
            // Its session containers once its AppHost and its services have gone.
            pending.Add(Containers.TakeDownAsync(app.Configuration.Project, "as the folder closed", Task.WhenAll(pending)));
            endings.Add(CompleteAppAsync(app, pending));
        }
        closing = CompleteAll(endings);
        Changed?.Invoke(this, EventArgs.Empty);
        return closing;

        static async Task CompleteAppAsync(AspireAppRun app, IReadOnlyList<Task> pending)
        {
            try
            {
                await Task.WhenAll(pending).ConfigureAwait(false);
            }
            finally
            {
                app.Stopped.TrySetResult();
            }
        }

        async Task CompleteAll(IReadOnlyList<Task> pending)
        {
            try
            {
                await Task.WhenAll(pending).ConfigureAwait(false);
            }
            finally
            {
                lifetime.Dispose();
            }
        }

        static async Task DisposeEndpointAfterAsync(Task prerequisite, Task<AspireExecutionServer> endpoint)
        {
            try
            {
                await prerequisite.ConfigureAwait(false);
            }
            finally
            {
                await DisposeEndpointAsync(endpoint).ConfigureAwait(false);
            }
        }
    }

    public ValueTask DisposeAsync() => new(CloseAsync());
}

/// <summary>An Aspire AppHost the window started, a run of services (<see cref="ServiceRun"/>) whose services DCP asks the
/// IDE to start on this machine: each start is the controller's (<c>StartResourceAsync</c>), held at its runtime's start as
/// the model says (<see cref="ServiceRun.HeldFor(IRunService)"/>) and attached to as it starts, once (<see cref="AttachesItsStarts"/>).
/// What is its own: a service restarts through its AppHost's resource commands (<see cref="RestartAsync"/>), each start is
/// kept by its replica (<see cref="KeyOf"/>) and its program is the newest started of it, and its session is named by its
/// AppHost too.</summary>
public sealed class AspireAppRun : ServiceRun
{
    /// <summary>The services started at least once in this run, whose hold is the model's from then on.</summary>
    private readonly HashSet<string> decided = new(StringComparer.Ordinal);

    /// <summary>The services it left unstarted, as their configuration says Don't start, until a start of theirs is asked.</summary>
    private readonly HashSet<string> unstarted = new(StringComparer.Ordinal);

    /// <summary>How a resource the run left unstarted is said, where DCP says the start it refused failed, and why.</summary>
    public const string NotStarted = "Not started";

    public static Words NotStartedWhy => Clauses.Then(Refusals.DontStart.Capitalized(), StartsService);

    /// <summary>A service an AppHost's run left unstarted is started by its resource's Start, Debug Service or Run Service
    /// without Debugger, each of which has its AppHost start it.</summary>
    public static Words StartsService => AspireWords.ResourceStarts;

    public override Words StartsIt => StartsService;

    public override bool LeftUnstarted(string name) => unstarted.Contains(name);

    /// <summary>Each replica's next start (by <see cref="AspireResourceRun.IdentityKey"/>), as a restart waits for it: its
    /// failure, or null once started and attached to.</summary>
    private readonly Dictionary<string, TaskCompletionSource<Words?>> nextStarts = new(StringComparer.Ordinal);

    private long started;

    /// <summary>The workspace it was started in, whose build configuration it and the services it starts build and run as.</summary>
    public WorkspaceModel? Configured { get; init; }

    public override WorkspaceModel? Workspace => Configured;

    /// <param name="session">The folder's session, from which its console finds and names the paths its AppHost names, as
    /// every program's console does, the AppHost's folder first (<see cref="ConsoleLinks.Follow"/>).</param>
    internal AspireAppRun(RunConfiguration configuration, RunStart mode, string group, ProjectSession session)
    {
        Configuration = configuration;
        How = mode;
        Group = group;
        Runner = new ProcessRunner(Console, takesInput: true);
        Console.Links.Follow(() => session, () => Path.GetDirectoryName(configuration.Project));
    }

    public RunConfiguration Configuration { get; }
    public RunStart Mode => How;
    public override string Group { get; }
    public override string Name => Configuration.Name;
    public bool IsTest { get; internal init; }

    /// <summary>Whether it and the services it starts serve HTTP for this run where they would serve HTTPS, there being no
    /// trusted development certificate to serve it with (<see cref="HttpsChoice"/>).</summary>
    public bool OverHttp { get; internal init; }

    /// <summary>What it and the services it starts are given to take the development certificate as trusted as its check
    /// found it (<see cref="HttpsChoice.Given"/>), under what their own environments set.</summary>
    internal IReadOnlyDictionary<string, string> CertificateGiven { get; init; } = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty;
    public OutputView Console { get; } = new(runs: ConsoleRuns.AspireAppHost);
    public ProcessRunner Runner { get; }
    public int? ProcessId { get; internal set; }
    internal Uri? ResourceServiceEndpoint { get; set; }
    internal string ResourceServiceKey { get; set; } = string.Empty;
    internal Uri? DashboardEndpoint { get; set; }

    /// <summary>Whether its orchestrator places its dashboard's HTTP address, unknown (<see cref="DashboardEndpoint"/> null)
    /// until the dashboard's resource says where (<see cref="DashboardAddress.FromResources"/>).</summary>
    internal bool PlacesDashboard { get; set; }
    internal string DashboardApiKey { get; set; } = string.Empty;

    /// <summary>What its dashboard's login takes from a browser; null where its pages are open to anyone.</summary>
    internal string? DashboardToken { get; set; }

    /// <summary>Its dashboard opened in the browser signed in, once where a browser opens it is known; null until then.</summary>
    public DashboardLogin? Dashboard { get; private set; }

    /// <summary>Whether its start asked for its dashboard in the browser before its address was placed.</summary>
    internal bool DashboardAwaited { get; set; }

    /// <summary>Where a browser opens its dashboard, once known (null: not yet), its login ended with the run.</summary>
    internal void PlaceDashboard(Uri? page)
    {
        if (Dashboard is null && page is not null)
        {
            Dashboard = new DashboardLogin(page, DashboardToken);
            Lifetime.Token.Register(Dashboard.Dispose);
        }
    }
    public override Telemetry.TelemetrySource? Telemetry => DashboardEndpoint is { } endpoint && DashboardApiKey.Length > 0 ? new(endpoint, DashboardApiKey) : null;
    internal bool ProfileClaimed { get; set; }

    /// <summary>When DCP asked for the service Profile records (a Stopwatch timestamp), its time limit, and the words of a
    /// start past it; null until asked.</summary>
    internal (long Asked, TimeSpan Limit, Words Past)? ProfileDue { get; set; }

    /// <summary>The words of the profile's time limit where a start ending now (landed or failed) is past it by the clock,
    /// else null.</summary>
    internal Words? PastProfileLimit() =>
        ProfileDue is { } due && Stopwatch.GetElapsedTime(due.Asked) >= due.Limit ? due.Past : null;

    internal (string AppHost, string Name)? ProfileTarget { get; init; }

    /// <summary>The inputs of the AppHost's build as it began (the build its first services run too), the projects it
    /// references in turn: its own code changed once a file its folder holds was written after it, came or went.</summary>
    internal BuiltInputs.Listing BuildBegan { get; init; } = new(DateTime.MinValue, new Dictionary<string, IReadOnlySet<string>>());

    /// <summary>The inputs of the build each service project was built by again for a restart as it began, by project.</summary>
    internal Dictionary<string, BuiltInputs.Listing> Rebuilt { get; } = new(PathNames.Comparer);

    /// <summary>The edits followed since the AppHost's build saved the files, the build its services start from, until it stops.</summary>
    internal BuiltEdits? Built { get; set; }

    /// <summary>The edits followed since each service project was built again for a restart, by project, kept in place of
    /// <see cref="Built"/> for its starts.</summary>
    private readonly Dictionary<string, BuiltEdits> rebuiltEdits = new(PathNames.Comparer);

    /// <summary>Each service project's build output as the first start of it since its build had it, by project.</summary>
    private readonly Dictionary<string, string> builtStamps = new(PathNames.Comparer);

    /// <summary>A service project is built again for a restart: its starts from now take the edits followed since its save,
    /// which a run stopped meanwhile lets go at once.</summary>
    internal void Rebuilding(string project, BuiltEdits edits)
    {
        if (Stopping)
        {
            edits.Dispose();
            return;
        }
        if (rebuiltEdits.Remove(project, out BuiltEdits? before))
        {
            before.Dispose();
        }
        rebuiltEdits[project] = edits;
        builtStamps.Remove(project);
    }

    /// <summary>The edits since its project's last build here, its AppHost's or a restart's; none for a start whose output is
    /// not the first start's since then, which runs a build made elsewhere since (another's) that they do not follow.</summary>
    public override BuiltEdits? KeptFor(IRunService service) =>
        service is AspireResourceRun start && (rebuiltEdits.GetValueOrDefault(start.Project) ?? Built) is { } kept
            && (builtStamps.TryAdd(start.Project, start.BuiltStamp) || builtStamps[start.Project] == start.BuiltStamp) ? kept : null;

    /// <summary>Lets go of the edits it follows, as it stops.</summary>
    internal void LetGoBuilt()
    {
        Built?.Dispose();
        Built = null;
        foreach (BuiltEdits edits in rebuiltEdits.Values)
        {
            edits.Dispose();
        }
        rebuiltEdits.Clear();
    }
    internal TaskCompletionSource<Words?> ProfileStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>DCP's request to start the service Profile records, by its name; the profile's time limit counts from it.</summary>
    internal TaskCompletionSource<string> ProfileAsked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public IReadOnlyList<string> KnownContainerIds { get; internal set; } = [];
    internal AspireInteractions? Interactions { get; set; }

    /// <summary>The resources running now that told a connection string (<see cref="AspireInteractions.ConnectionStrings"/>),
    /// by name and the name shown, in order of name.</summary>
    public IReadOnlyList<(string Name, string Shown, string Image)> Connections { get; internal set; } = [];

    /// <summary>The connection strings of <see cref="Connections"/>, in their order, which a change of endpoint or login moves
    /// though no name does.</summary>
    internal IReadOnlyList<string> ConnectionValues { get; set; } = [];

    /// <summary>How many times <see cref="Connections"/> or their strings changed.</summary>
    internal int ConnectionsTold { get; set; }

    /// <summary>The container runtime its orchestrator was told (ASPIRE_CONTAINER_RUNTIME in its environment), else null.</summary>
    internal string? ContainerRuntime { get; set; }

    /// <summary>The run's hold on its resource stream, which stays open while the run is up (<c>AspireController.Follow</c>).</summary>
    internal IDisposable? Following { get; set; }
    internal CancellationTokenSource Lifetime { get; } = new();

    /// <summary>The services it runs now, in the order they started.</summary>
    public override IReadOnlyList<AspireResourceRun> Services => [.. Resources.Values.OrderBy(resource => resource.Sequence)];
    private AspireExecutionServer? execution;
    internal AspireExecutionServer? Execution
    {
        get => Volatile.Read(ref execution);
        set => Volatile.Write(ref execution, value);
    }
    internal Task<AspireExecutionServer>? EndpointStarting { get; set; }
    internal Dictionary<string, AspireResourceRun> Resources { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, (string Name, string Project, string IdentityKey)?> OwnedResourceIdentities { get; } = new(StringComparer.Ordinal);
    internal TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal bool Stopping { get; set; }

    /// <summary>Restarts starts of a service through its AppHost (the controller's, the window's resource commands): their
    /// stops, their project's build when asked, and their starts, or their restarts; done once asked.</summary>
    internal Func<AspireAppRun, IReadOnlyList<AspireResourceRun>, bool, CancellationToken, Task>? Restarting { get; set; }

    public override bool IsStopped => Stopping;

    public override bool AttachesItsStarts => true;

    public override bool RestartsToRunWithoutDebugger => true;

    /// <summary>A service's build is written over its files, which Windows keeps while it runs: built between its stop and
    /// its start (<see cref="RestartAsync"/>'s build).</summary>
    public override bool BuildsBeforeRestart => false;

    /// <summary>In the service's own console, which its resource shows in the Aspire window.</summary>
    public override void Say(IRunService service, Words line, bool error) =>
        ((service as AspireResourceRun ?? ServiceNamed(service.Name) as AspireResourceRun)?.Console ?? Console).Say(line, error);

    /// <summary>By its AppHost too, as two AppHosts may each run a resource of one name, and a replica of several by its own
    /// resource (<see cref="ReplicaOf"/>), so each is debugged in a tab of its own; a start keeps the name it was first given,
    /// which its session goes by.</summary>
    public override string SessionName(IRunService service) => service is AspireResourceRun start
        ? start.SessionName ??= $"{Path.GetFileNameWithoutExtension(Configuration.Project)}: {ReplicaOf(start) ?? service.Name}"
        : $"{Path.GetFileNameWithoutExtension(Configuration.Project)}: {service.Name}";

    /// <summary>The services its AppHost runs as several replicas, by name, as its resources or their starts (each told an
    /// instance of its own) have shown them.</summary>
    private readonly HashSet<string> replicated = new(StringComparer.Ordinal);

    /// <summary>The instance the first start of each service's name was told, which a replica's start tells apart.</summary>
    private readonly Dictionary<string, string> firstInstances = new(StringComparer.Ordinal);

    /// <summary>The replica's resource name of a start of a service its AppHost runs as several (<see cref="AspireResourceRun.Replica"/>),
    /// else null.</summary>
    public override string? ReplicaOf(IRunService service) => service is AspireResourceRun start && replicated.Contains(service.Name) ? start.Replica : null;

    /// <summary>Takes from its AppHost's resources the services it runs as several replicas: project resources sharing a
    /// display name, which is their service's.</summary>
    internal void Replicas(IReadOnlyList<AspireResource> resources)
    {
        foreach (IGrouping<string, AspireResource> service in resources.Where(resource => resource.IsProject).GroupBy(resource => resource.DisplayName, StringComparer.Ordinal))
        {
            if (service.Skip(1).Any())
            {
                replicated.Add(service.Key);
            }
        }
    }

    /// <summary>The newest start still running of the replica a start is (<see cref="KeyOf"/>: the start given, or the one its
    /// restart started), else of a service of that name.</summary>
    internal AspireResourceRun? Newest(IRunService service) => service is AspireResourceRun start
        ? Resources.Values.Where(resource => resource.IdentityKey == start.IdentityKey && !resource.Stopping.IsCancellationRequested).MaxBy(resource => resource.Sequence)
        : ServiceNamed(service.Name) as AspireResourceRun;

    /// <summary>The newest start of a service of that name still running.</summary>
    public override IRunService? ServiceNamed(string name) =>
        Resources.Values.Where(resource => ((IRunService)resource).Name == name && !resource.Stopping.IsCancellationRequested).MaxBy(resource => resource.Sequence);

    public override bool Refused(Exception failure) => failure is IOException or InvalidOperationException or TimeoutException or LaunchException or InvalidDataException
        or System.ComponentModel.Win32Exception;

    /// <summary>Each start by its replica (<see cref="AspireResourceRun.IdentityKey"/>), which its restarts keep: replicas
    /// share their service's name.</summary>
    public override string KeyOf(IRunService service) => service is AspireResourceRun start ? start.IdentityKey : service.Name;

    /// <summary>A start's own session, never another replica's of the same name.</summary>
    public override DebugSession? SessionOf(DebugController debug, IRunService service) =>
        service is AspireResourceRun start ? start.DebugTab?.Session ?? start.Debugged : base.SessionOf(debug, service);

    /// <summary>A start's own session, never another start's of the same name (what ends a session ends or restarts the program
    /// next, asking it to end): in its tab, or where Hot Reload changed its program, which its runtime would then hold for
    /// good, let run to that end, else stopped; quiet (for Hot Reload), let go; closed as the folder ends.</summary>
    protected override Task EndSessionAsync(DebugController debug, IRunService service, bool closing)
    {
        if (service is not AspireResourceRun start)
        {
            return base.EndSessionAsync(debug, service, closing);
        }
        DebugSession? own = start.DebugTab?.Session ?? start.Debugged;
        return own is not { State: not DebugState.Ended } ? Task.CompletedTask
            : closing ? own.CloseAsync()
            : start.DebugTab is null && !debug.HotReloadChanged(own) ? debug.DetachAsync(own)
            : EndWithProgramAsync(debug, start, own);
    }

    /// <summary>A session ended with its program, which its runner asks to end next; the program ended by the debugger where it
    /// cannot be let run to that, and a Functions app's worker, which its func would start again.</summary>
    private static async Task EndWithProgramAsync(DebugController debug, AspireResourceRun start, DebugSession own)
    {
        if (start.DebugTab is { FollowedStarts: true } || own.FunctionsWorker || start.Runner is not { IsRunning: true } || !await own.LetRunToItsEndAsync())
        {
            await (start.DebugTab is { } tab ? debug.StopAsync(tab) : own.StopAsync());
        }
    }

    /// <summary>A start's own quiet session, never another start's of the same name.</summary>
    public override DebugSession? QuietOf(DebugController debug, IRunService service) =>
        service is AspireResourceRun start ? debug.Running.FirstOrDefault(r => r.Session == start.Debugged)?.Session : base.QuietOf(debug, service);

    /// <summary>Nothing to write: a service's next start reads its hold.</summary>
    protected override Task HoldsChangedAsync(CancellationToken cancel) => Task.CompletedTask;

    /// <summary>A service's program on this machine: the newest start of its replica (<see cref="Newest"/>), a Functions
    /// app's worker, with its inspected app, open to Hot Reload when it started held (with DOTNET_MODIFIABLE_ASSEMBLIES=debug).</summary>
    public override Task<ServiceProgram?> ProgramAsync(IRunService service, Task up, CancellationToken stop) =>
        Newest(service) is { ProcessId: int id } running
            ? Task.FromResult<ServiceProgram?>(new ServiceProgram(running.Worker ?? id, null, null)
            {
                HotReload = running.Held is not null && running.Worker is null,
                App = running.Inspection,
                Handlers = running.Handlers,
                Browser = running.Browser,
                Recorder = running.Recorder,
                FunctionsWorker = running.Worker is not null,
                WhyNot = DiagnosticsOff(running.Plan.Environment),
            })
            : throw new ServiceUnreachedException(LaunchWords.NoProgramRunning(NameOf(service)));

    /// <summary>Why no debugger or profiler can reach a program its environment starts with its runtime's diagnostics off
    /// (never held at its start, then, since nothing could let it go); null when they are on.</summary>
    internal static Words? DiagnosticsOff(IReadOnlyDictionary<string, string> environment) => HeldStart.DebuggerOff(environment.GetValueOrDefault);

    /// <summary>Where a service answers: its project resource's URL as the AppHost's resource service gives it, HTTP first;
    /// null before the AppHost's resource service is reached, and for a resource with none.</summary>
    public override async Task<string?> AddressAsync(IRunService service, CancellationToken cancel)
    {
        if (Interactions is not { } interactions)
        {
            return null;
        }
        IReadOnlyList<AspireResource> resources = await interactions.GetResourcesAsync();
        return resources.FirstOrDefault(r => r.IsProject && r.Source is { } source && PathNames.Same(source, service.Project) && r.IsNamed(service.Name)) is { } resource
            && AspireModel.Links(resource) is { Count: > 0 } links
            ? (links.FirstOrDefault(l => l.Scheme == "http") ?? links[0]).GetLeftPart(UriPartial.Authority) : null;
    }

    /// <summary>Restarts services through the AppHost, one after another, each waited for until its next start has started
    /// and been attached to (a held one) as it started; built between its stop and its start when asked, the replicas of a
    /// project given together stopped before its one build, so none runs over the files it writes.</summary>
    public override async Task<Words?> RestartAsync(IReadOnlyList<IRunService> services, CancellationToken cancel, Words? why = null, bool build = false)
    {
        List<AspireResourceRun> starts = [];
        foreach (IRunService service in services)
        {
            // The start given, whose program its ended session may have ended with it, else the newest of its name.
            if ((service as AspireResourceRun ?? ServiceNamed(service.Name)) is not AspireResourceRun running)
            {
                return Refusals.NotRunning(service.Name, Name);
            }
            starts.Add(running);
        }
        IEnumerable<AspireResourceRun[]> rounds = build ? starts.GroupBy(start => start.Project, PathNames.Comparer).Select(project => project.ToArray())
            : starts.Select(start => new[] { start });
        foreach (AspireResourceRun[] round in rounds)
        {
            (string Name, Task<Words?> Next)[] nexts = [.. round.Select(start => (((IRunService)start).Name, NextStart(start)))];
            foreach ((string name, _) in nexts)
            {
                Console.Say(why is null ? AspireWords.ServiceRestarting(name) : AspireWords.ServiceRestartingWhy(name, why));
            }
            await (Restarting ?? throw new RefusedException(AspireWords.RestartUnavailable(Name)))(this, round, build, cancel);
            TimeSpan limit = Waits.Of(StartLimit);
            foreach ((string name, Task<Words?> next) in nexts)
            {
                try
                {
                    if (await next.WaitAsync(limit, cancel) is { } failed)
                    {
                        return LaunchWords.DidNotStartAgain(name, failed);
                    }
                }
                catch (TimeoutException)
                {
                    return LaunchWords.DidNotStartAgainWithin(name, Durations.Words(limit));
                }
            }
            // A start that ended other than by Stop leaves its session ending: said after the restart, its end would be the last word.
            foreach (AspireResourceRun start in round)
            {
                if ((start.DebugTab?.Session ?? start.Debugged) is { State: not DebugState.Ended } own)
                {
                    try
                    {
                        await own.Over.WaitAsync(limit, cancel);
                    }
                    catch (TimeoutException)
                    {
                        // A debugger that hangs holds no restart back: the service runs again.
                        IdeLog.Write(IdeLog.Debugger, $"The session of {((IRunService)start).Name} had not ended {Durations.Said(limit)} after its next start");
                    }
                }
            }
        }
        return null;
    }

    /// <summary>How long a restart waits for its service's next start, which DCP may take a while to ask for.</summary>
    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(3);

    /// <summary>The next start of a service's replica (the start given's, <see cref="AspireResourceRun.IdentityKey"/>), its
    /// failure or null.</summary>
    private Task<Words?> NextStart(AspireResourceRun start)
    {
        if (!nextStarts.TryGetValue(start.IdentityKey, out TaskCompletionSource<Words?>? next))
        {
            nextStarts[start.IdentityKey] = next = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        return next.Task;
    }

    /// <summary>A service's start is under way: numbered, and, its first in this run, what it is held at its start for decided
    /// (<paramref name="first"/>: a person's choice in an earlier run, else the configuration's and DCP's), the model's hold
    /// from then on. What it is held for now.</summary>
    internal RunStart? Starting(AspireResourceRun resource, Func<RunStart?> first)
    {
        resource.Sequence = ++started;
        string name = ((IRunService)resource).Name;
        unstarted.Remove(name);
        if (resource.Instance is { } instance && !firstInstances.TryAdd(name, instance) && firstInstances[name] != instance)
        {
            replicated.Add(name);
        }
        if (decided.Add(name) && first() is { } held)
        {
            Brought([(resource, held)]);
        }
        return HeldFor(resource);
    }

    /// <summary>Whether a service's start is its first in this run and its configuration says Don't start it: refused then,
    /// and decided from then on, so a start asked later (the Aspire window's) runs it, unheld.</summary>
    internal bool LeftUnstarted(string name, bool dontStart)
    {
        if (!dontStart || !decided.Add(name))
        {
            return false;
        }
        unstarted.Add(name);
        return true;
    }

    /// <summary>Whether a resource is a service the run left unstarted, as its configuration says Don't start: DCP's
    /// FailedToStart for the start the run refused, by the service's name (its display name, or the resource's name with
    /// DCP's suffix).</summary>
    public bool IsLeftUnstarted(AspireResource resource) => UnstartedName(resource) is not null;

    /// <summary>The name of the service a resource is that the run left unstarted (<see cref="IsLeftUnstarted"/>), or null.</summary>
    public string? UnstartedName(AspireResource resource) => resource.State == AspireStates.FailedToStart ? unstarted.FirstOrDefault(name =>
        resource.IsNamed(name)) : null;

    /// <summary>A resource's state as Passenger says it everywhere: <see cref="NotStarted"/> for one the run left unstarted,
    /// else DCP's own.</summary>
    public string? StateOf(AspireResource resource) => IsLeftUnstarted(resource) ? NotStarted : resource.State;

    /// <summary>A service's start has landed: started, attached to where held, or failed (<paramref name="failure"/>).</summary>
    internal void Landed(AspireResourceRun resource, Words? failure)
    {
        if (nextStarts.Remove(resource.IdentityKey, out TaskCompletionSource<Words?>? next))
        {
            next.TrySetResult(failure);
        }
    }

    /// <summary>A person's choice of a service: debugged from its next start, or run without the debugger; that of one start
    /// alone given its own key (<see cref="KeyOf"/>: a replica's), else of every start of its name.</summary>
    internal void Choose(string name, bool debugging, string? own = null)
    {
        decided.Add(name);
        IdeErrors.Observe(HoldAsync(name, own, debugging ? RunStart.Debug : null, CancellationToken.None));
    }

    /// <summary>A person's choice of a start that runs: it alone debugged from its next start, or run without the debugger.</summary>
    internal void Choose(AspireResourceRun start, bool debugging) => Choose(((IRunService)start).Name, debugging, KeyOf(start));

    /// <summary>The service's start the session attached to keeps its tab (which the Aspire window chooses) and session.</summary>
    public override void Attached(IRunService service, ServiceProgram program, DebugTab? tab, DebugSession? debugged)
    {
        // A Functions app's program is its worker, which func (the resource's process) started.
        if (Resources.Values.FirstOrDefault(resource => (resource.Worker ?? resource.ProcessId) == program.Id) is not { } run)
        {
            return;
        }
        run.DebugTab = tab;
        run.Debugged = debugged;
        SessionsChanged?.Invoke(this, EventArgs.Empty);
        if (tab is not null)
        {
            tab.StateChanged += (_, _) =>
            {
                if (run.DebugTab == tab && tab.Session is { State: DebugState.Ended })
                {
                    run.DebugTab = null;
                    SessionsChanged?.Invoke(this, EventArgs.Empty);
                }
            };
        }
    }

    /// <summary>A service's start was attached to, or its session ended: what an agent's wait for a resource's session wakes on.</summary>
    public event EventHandler? SessionsChanged;
}

/// <summary>One start of a service DCP asked the IDE for, a service of its AppHost's run (<see cref="IRunService"/>, by its
/// resource's name): its program, console, session and inspected app.</summary>
public sealed class AspireResourceRun(string id, string instanceId, string project, LaunchPlan plan) : IRunService
{
    public string Id { get; } = id;
    public string InstanceId { get; } = instanceId;
    public string Project { get; } = project;
    public LaunchPlan Plan { get; } = plan;
    /// <summary>Its build's output as it started (each assembly's, symbols' and settings' name, length and time), read off
    /// the UI thread before it starts.</summary>
    internal string BuiltStamp { get; init; } = string.Empty;

    /// <summary>Whether Rerun builds it again and restarts it: its output changed since it started (a build of another's),
    /// or a file its build reads was written, came or went since the build it runs began (<paramref name="since"/>). Reads
    /// the disk: off the UI thread.</summary>
    internal bool ChangedSinceStart(IReadOnlyList<ProjectModel> projects, BuiltInputs.Listing since) =>
        BuiltStamp != ReadBuiltStamp(Plan) || BuiltInputs.ChangedSince(Project, since, projects);

    public string? ResourceName { get; internal set; }
    internal string IdentityKey => Plan.Environment.GetValueOrDefault(OtelVariables.ResourceAttributes) is { Length: > 0 } attributes
        ? $"{Project}\n{attributes}" : ResourceName ?? Project;

    /// <summary>The replica its start is, as DCP told it (<c>service.instance.id</c> in OTEL_RESOURCE_ATTRIBUTES, which its
    /// restarts keep): DCP's name for its resource, or that name's suffix after the service's name; null where none is told.</summary>
    internal string? Instance => Plan.Environment.GetValueOrDefault(OtelVariables.ResourceAttributes)?.Split(',').Select(attribute => attribute.Split('=', 2))
        .FirstOrDefault(pair => pair.Length == 2 && pair[0].Trim() == "service.instance.id")?[1].Trim() is { Length: > 0 } instance ? instance : null;

    /// <summary>Its resource among its AppHost's: the one of its project and name, or of several (replicas, which share the
    /// name) the one its <see cref="Instance"/> names; null for none, or several it cannot tell apart.</summary>
    internal AspireResource? ResourceIn(IEnumerable<AspireResource> resources)
    {
        string name = ((IRunService)this).Name;
        AspireResource[] named = [.. resources.Where(resource => resource.Source is { } source && PathNames.Same(source, Project) && resource.IsNamed(name))];
        if (named.Length > 1 && Instance is { } instance)
        {
            named = [.. named.Where(resource => resource.Name == instance || resource.Name == $"{name}-{instance}")];
        }
        return named is [{ } one] ? one : null;
    }

    /// <summary>DCP's name for its resource, which its <see cref="Instance"/> makes as DCP makes it (the service's name, a
    /// dash and the instance, or the instance where that is the name); null where none is told.</summary>
    internal string? Replica => Instance is not { } instance ? null
        : instance.StartsWith($"{((IRunService)this).Name}-", StringComparison.Ordinal) ? instance : $"{((IRunService)this).Name}-{instance}";

    /// <summary>The name its session took (<see cref="AspireAppRun.SessionName"/>), given once.</summary>
    internal string? SessionName { get; set; }

    public int? ProcessId { get; internal set; }

    /// <summary>For a Functions app, its worker, which func (<see cref="ProcessId"/>) started and a debugger attaches to;
    /// null for any other start, and before func started it.</summary>
    public int? Worker { get; internal set; }

    public DebugTab? DebugTab { get; internal set; }

    /// <summary>The session attached to this start (in its tab, or quietly for Hot Reload), which its end lets go.</summary>
    internal DebugSession? Debugged { get; set; }

    /// <summary>What it started held for (the debugger, quietly for Hot Reload), or null when it started unheld.</summary>
    internal RunStart? Held { get; set; }

    /// <summary>Passenger's hook it started with, held for Hot Reload, which its session takes; ended with it.</summary>
    internal UpdateHandlerHook? Handlers { get; set; }

    /// <summary>The SDK's browser refresh it started with, a web service's held for Hot Reload, which its session takes; ended with it.</summary>
    internal BrowserRefresh? Browser { get; set; }

    /// <summary>The region its recorder was started with, held for the debugger while recording was on, which its session
    /// takes; ended with it.</summary>
    internal RecorderRegion? Recorder { get; set; }

    /// <summary>Its start's number in its AppHost's run, the newest of a name its service's program.</summary>
    internal long Sequence { get; set; }
    public LiveApp? Inspection { get; internal set; }
    public OutputView Console { get; } = new();
    internal ProcessRunner? Runner { get; set; }
    internal Task? Ending { get; set; }
    internal CancellationTokenSource Stopping { get; } = new();

    string IRunService.Name => ResourceName ?? Path.GetFileNameWithoutExtension(Project);

    bool IRunService.Starts => true;

    /// <summary>Its build's output as it stands, the run of services' one stamp (<see cref="BuiltInputs.Stamp"/>).</summary>
    internal static string ReadBuiltStamp(LaunchPlan launch) => BuiltInputs.Stamp(Path.GetDirectoryName(launch.Built ?? launch.Program));
}
