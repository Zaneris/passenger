using System.Runtime.CompilerServices;
using Passenger.App.Aspire;
using Passenger.App.Aspire.Protocol;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Avalonia.Controls;

namespace Passenger.App;

public partial class MainWindow
{
    /// <summary>The aspire CLI this window runs for AppHosts it did not start: the PATH's, unless one is
    /// given.</summary>
    public string? AspireCliFrom { get; init; }

    private AspireClient AspireCli() => new(AspireCliFrom);

    /// <summary>What the Aspire window shows of the session's AppHosts, which the Aspire actions read: its view's model.</summary>
    public AspireModel Aspire => Bottom.Aspire;

    /// <summary>The Aspire window's view, built as it is first shown or asked for (a person's action on its toolbar's menus).</summary>
    public AspireView AspireWindow => aspireView ?? (AspireView)Dock[ToolWindowIds.Aspire].Content;

    public AspireController AspireRuntime => session.Aspire;
    private AspireView? aspireView;
    private bool choosingAspireProfile;
    private EventHandler? aspireDisplayChanged;

    private async Task<Words?> ProfileAspireAsync(RunConfiguration configuration, string? arguments)
    {
        if (choosingAspireProfile)
        {
            return LaunchWords.ChoosingAspireService;
        }
        choosingAspireProfile = true;
        ProjectSession current = session;
        try
        {
            if (current.Aspire.FindApp(configuration.Project) is null)
            {
                return await buildRun.ProfileAspireAsync(configuration, arguments);
            }
            IReadOnlyList<AspireResource> resources = await ReadAspireResourcesAsync(configuration.Project);
            if (session != current || current.IsEnded)
            {
                return Refusals.SolutionClosed;
            }
            AspireSelection[] choices = resources.Select(resource => new AspireSelection(configuration.Project, resource))
                .Where(selection => current.Aspire.FindService(selection)?.ProcessId is > 0).ToArray();
            if (choices.Length == 0)
            {
                return AspireWords.NoServicesToProfile;
            }
            AspireServiceDialog dialog = new(choices);
            AspireSelection? selected = await dialog.ShowDialog<AspireSelection?>(this);
            return selected is null ? AspireWords.ProfilingCanceled : await ProfileAspireServiceAsync(current, selected);
        }
        catch (Exception error) when (AspireFailure(error))
        {
            return RefusedException.Of(error);
        }
        finally
        {
            choosingAspireProfile = false;
        }
    }

    /// <summary>A resource's source gone to from the Aspire window: a folder (a JavaScript or Python app's, an executable's
    /// working folder) chosen in the Explorer, in its Files view where no project holds it; a file opened.</summary>
    private void GoToAspireSource(LinkTarget link)
    {
        if (link is FileLink { Path: { } folder } && Directory.Exists(folder))
        {
            ShowToolWindow(ToolWindowIds.Explorer);
            Explorer.Locate(folder);
            return;
        }
        OpenLink(link);
    }

    /// <summary>The Aspire window's view over the session's model, as it is first shown: its actions bound once, and its
    /// showing and hiding followed by the session's display.</summary>
    private AspireView MakeAspire()
    {
        AspireView view = aspireView = new AspireView(Bottom.Aspire);
        view.Metrics.Paused = MetricsPaused;
        view.BindActions(Actions, id => Request(id), RowMenuItem);
        GreyToolbar(view);
        view.RowChosen += (_, _) => lastServiceWindow = ToolWindowIds.Aspire;
        view.Browse = BrowsePage;
        view.LinkClicked += (_, link) => GoToAspireSource(link);
        view.FollowLinks(() => session);
        view.AttachedToVisualTree += (_, _) => aspireDisplayChanged?.Invoke(this, EventArgs.Empty);
        view.DetachedFromVisualTree += (_, _) => aspireDisplayChanged?.Invoke(this, EventArgs.Empty);
        return view;
    }

    /// <summary>Whether the Aspire window shows its resources now: shown, and its view in a window and visible there.</summary>
    private bool AspireDisplayed => Dock.IsShown(ToolWindowIds.Aspire) && aspireView is { } view
        && TopLevel.GetTopLevel(view) is not null && view.IsEffectivelyVisible;

    /// <summary>Whether the debugger holds a program the Stats tabs chart paused, whose metrics wait for it to run.</summary>
    private bool MetricsPaused(int process, Profiler.ProfilePlace? place) =>
        session is { IsEnded: false } current && current.Debug.Debugging(process, place?.Where) is { State: DebugState.Paused };

    private void BindAspire(ProjectSession next)
    {
        Bottom.ResetAspire(AspireCli());
        Bottom.RunWindow.Telemetry.Paused = MetricsPaused;
        // A program the Stats tabs chart is read once the debugger lets it run, and said to be paused while it holds it.
        next.Debug.StateChanged += (_, _) => WhileBound(next, () =>
        {
            aspireView?.Metrics.DebuggerChanged();
            containersView?.Metrics.DebuggerChanged();
            Bottom.RunWindow.Telemetry.Metrics?.DebuggerChanged();
        });
        AspireModel model = Bottom.Aspire;
        aspireView?.Bind(model);
        ConditionalWeakTable<AspireInteractions, object> boundConnections = new();
        string[] ownedAppHosts = [];
        LookForLeftovers(next);
        aspireEngine?.Dispose();
        (aspireEngine, aspireEngineFor) = (null, null);
        next.Aspire.ContainersElsewhere += (_, said) =>
        {
            if (session == next && !next.IsEnded)
            {
                Say(said);
            }
        };
        next.Aspire.ContainersChanged += (_, _) =>
        {
            if (session == next && !next.IsEnded)
            {
                containersView?.Regroup();
            }
        };
        next.Aspire.DashboardPlaced += (_, app) =>
        {
            if (session == next && !next.IsEnded)
            {
                model.TelemetryMoved(app.Configuration.Project);
                model.DashboardMoved(app.Configuration.Project);
                if (app.DashboardAwaited)
                {
                    OpenDashboardOnceAnswering(app);
                }
            }
        };
        // Open browser after launch, an AppHost's own: its dashboard.
        next.Aspire.Started += (_, app) => WhileBound(next, () =>
        {
            if (app.Configuration.LaunchBrowser)
            {
                OpenDashboardOnceAnswering(app);
            }
        });
        next.Aspire.ContainerEnginesChanged += (_, _) =>
        {
            if (session == next && !next.IsEnded)
            {
                containersView?.OtherEnginesChanged();
            }
        };
        model.LeftUnstarted = (path, resource) => next.Aspire.FindApp(path)?.IsLeftUnstarted(resource) == true;
        model.TelemetryProvider = path => next.Aspire.FindApp(path)?.Telemetry;
        model.DashboardProvider = path => next.Aspire.FindApp(path) is { Stopping: false, Dashboard: { } dashboard } ? dashboard.Page : null;
        model.ProgramOf = selected => AspireController.ProgramOf(selected.Resource) ?? next.Aspire.FindService(selected)?.ProcessId;
        model.SelectContainer = id => IdeErrors.Observe(ShowAspireContainerAsync(next, id));
        if (aspireDisplayChanged is not null)
        {
            Dock.LayoutChanged -= aspireDisplayChanged;
        }
        aspireDisplayChanged = (_, _) => UpdateDisplay();
        Dock.LayoutChanged += aspireDisplayChanged;
        next.Tests.BeginAspireTest = next.Aspire.BeginTestAsync;
        model.ResourceProvider = (path, cancel) => next.Aspire.FindApp(path) is { IsTest: false } app
            ? app.Interactions?.GetResourcesAsync(cancel)
                ?? Task.FromResult<IReadOnlyList<AspireResource>>([])
            : null;
        model.ConsoleProvider = (selected, cancel) => next.Aspire.FindApp(selected.AppHostPath)?.Interactions?.WatchConsoleAsync(selected.Resource, cancel);
        next.Aspire.Cli = AspireCliFrom;
        next.Aspire.ConnectInteractions = async (app, cancel) =>
        {
            if (app.ResourceServiceEndpoint is not { } endpoint)
            {
                return null;
            }
            AspireInteractions connection = await AspireInteractions.StartAsync(endpoint, app.ResourceServiceKey, this, app.Configuration.Name, cancel);
            if (connection.Failure is { } failure)
            {
                connection.Dispose();
                throw new AspireConnectionException(failure);
            }
            return connection;
        };

        void BindConnection(AspireAppRun app, AspireInteractions connection)
        {
            if (boundConnections.TryGetValue(connection, out _))
            {
                return;
            }
            boundConnections.Add(connection, new object());
            connection.Failed += (_, message) =>
            {
                if (session == next && !next.IsEnded && next.Aspire.FindApp(app.Configuration.Project) == app)
                {
                    app.Console.Say(AspireWords.InteractionsFailed(message), error: true);
                }
            };
            // Taken whether or not the window shows, as its run follows the stream: a view built later shows what came.
            connection.ResourcesChanged += (_, snapshot) =>
            {
                if (session == next && !next.IsEnded && next.Aspire.FindApp(app.Configuration.Project) == app
                    && model.SelectedApp is { } selected && PathNames.Same(selected.AppHostPath, app.Configuration.Project))
                {
                    model.ApplyResourceSnapshot(snapshot);
                }
            };
        }
        Func<AspireSelection, string, Func<bool>, CancellationToken, Task> executeCommand = async (selected, command, isCurrent, cancel) =>
        {
            await ResourceCommandAsync(next, selected, command, isCurrent, cancel);
        };
        model.AppSelectionChanged += (_, app) =>
        {
            AspireAppRun? owned = app is null ? null : next.Aspire.FindApp(app.AppHostPath);
            model.SetAppHostConsole(app is null ? next.Aspire.LastAppConsole : owned?.Console);
            model.ArgumentCommand = owned?.Interactions is null ? null : executeCommand;
            UpdateDisplay();
        };
        AspireResourceRun? selectedResourceService = null;
        string? selectedResourceKey = null;
        model.ResourceSelectionChanged += (_, selection) =>
        {
            if (session != next)
            {
                return;
            }
            string? key = selection is null ? null : $"{selection.AppHostPath}::{selection.Resource.Name}";
            bool again = key == selectedResourceKey;
            selectedResourceKey = key;
            // The same resource raised again (its list read again) takes back no other program's Debug tab chosen since.
            if (again && next.Aspire.OtherProgramChosen)
            {
                return;
            }
            AspireResourceRun? service = selection is null ? null : next.Aspire.FindService(selection);
            if (service == selectedResourceService)
            {
                return;
            }
            selectedResourceService = service;
            next.Aspire.SelectService(service);
            if (service?.DebugTab is { IsLive: true } tab)
            {
                BackgroundWork.Track(next.Debug.ChooseAsync(tab));
            }
        };
        model.EndsNow = (selected, command) => session == next && next.Aspire.EndsNow(selected, command);
        next.Aspire.RestartCommand = (app, starts, build, cancel) => RestartAspireCommandAsync(next, app, starts, build, cancel);
        next.Aspire.Changed += (_, _) =>
        {
            FollowEngineForAspire(next);
            if (session == next && !next.IsEnded)
            {
                AspireApp? previous = model.SelectedApp;
                AspireApp[] external = model.Apps
                    .Where(app => !ownedAppHosts.Any(path => PathNames.Same(path, app.AppHostPath))
                        && next.Aspire.FindApp(app.AppHostPath) is null).ToArray();
                ownedAppHosts = next.Aspire.Apps.Select(app => app.Configuration.Project).ToArray();
                bool connected = false;
                foreach (AspireAppRun app in next.Aspire.Apps)
                {
                    if (app.Interactions is { } connection && !boundConnections.TryGetValue(connection, out _))
                    {
                        BindConnection(app, connection);
                        connected |= previous is null || PathNames.Same(previous.AppHostPath, app.Configuration.Project);
                    }
                }
                model.SetAppHostConsole(model.SelectedApp is { } selected ? next.Aspire.FindApp(selected.AppHostPath)?.Console ?? next.Aspire.LastAppConsole : next.Aspire.LastAppConsole);
                model.SetApps(next.Aspire.Apps.Select(app => new AspireApp(app.Configuration.Project,
                    app.ProcessId ?? app.Runner.ProcessId ?? 0, app.IsTest ? AspireStates.Testing : app.Interactions is null ? AspireStates.Starting : AspireStates.Running)).Concat(external));
                UpdateDisplay();
                if (connected || previous != model.SelectedApp)
                {
                    model.ArgumentCommand = model.SelectedApp is { } chosen
                        && next.Aspire.FindApp(chosen.AppHostPath)?.Interactions is not null ? executeCommand : null;
                    model.Refresh();
                }
                ShowStop();
                ShowChosenConfiguration(next.Configurations);
                RunConfigurationsDialog?.ShowRunningAppHosts(next.Aspire.Apps.Where(app => !app.IsTest && app.Runner.IsRunning).Select(app => app.Configuration.Project));
            }
        };
        UpdateDisplay();

        void UpdateDisplay()
        {
            bool visible = session == next && !next.IsEnded && AspireDisplayed;
            model.SetDisplayVisible(visible);
            foreach (AspireAppRun app in next.Aspire.Apps)
            {
                app.Interactions?.SetWatching(visible && model.SelectedApp is { } selected && PathNames.Same(selected.AppHostPath, app.Configuration.Project));
            }
        }
    }

    public Task<IReadOnlyList<AspireResource>> ReadAspireResourcesAsync(string appHost, CancellationToken cancel = default) =>
        session.Aspire.FindApp(appHost) is { IsTest: false } app
            ? app.Interactions?.GetResourcesAsync(cancel)
                ?? Task.FromException<IReadOnlyList<AspireResource>>(new RefusedException(Refusals.AppHostStarting))
            : AspireCli().GetResourcesAsync(appHost, cancel);

    private async Task<AspireSelection> ReadAspireSelectionAsync(string appHost, string resource, CancellationToken cancel)
    {
        IReadOnlyList<AspireResource> resources = await ReadAspireResourcesAsync(appHost, cancel);
        AspireResource selected = resources.FirstOrDefault(candidate => candidate.Name == resource)
            ?? throw new RefusedException(AspireWords.ResourceGone);
        return new(AspireClient.CanonicalAppHost(appHost), selected);
    }

    /// <summary>An agent's run of an AppHost resource's command (container_action), as the Aspire window's menu runs it
    /// but asking no one: the agent's call is its confirmation, and a command that asks for input the person gives is
    /// refused. What it answered, its output after it; a failure is thrown.</summary>
    public async Task<string> ExecuteAspireResourceCommandAsync(string appHost, string resource, string command, CancellationToken cancel = default)
    {
        ProjectSession current = session;
        AspireSelection selection = await ReadAspireSelectionAsync(appHost, resource, cancel);
        if (session != current || current.IsEnded)
        {
            throw new RefusedException(Refusals.SolutionClosed);
        }
        return await ResourceCommandAsync(current, selection, command, () => true, cancel, forAgent: true);
    }

    /// <summary>A resource command a person or an agent runs: Restart of a .NET service of the AppHost the window runs goes
    /// through its run of services, as a container's Restart does (its session ended first, held again where debugged, one
    /// attached as it ran attached again); any other goes to the AppHost, an agent's asking no one; Stop or Restart of one that
    /// shuts down already ends it at once. What it said, else throws why not.</summary>
    private async Task<string> ResourceCommandAsync(ProjectSession current, AspireSelection selection, string command, Func<bool> isCurrent, CancellationToken cancel,
        bool forAgent = false)
    {
        if (current.Aspire.EndNow(selection, command))
        {
            return $"{selection.Resource.DisplayName}: ended at once";
        }
        if (command is "restart" or "resource-restart" && current.Aspire.FindService(selection) is IRunService service
            && current.Aspire.FindApp(selection.AppHostPath) is { IsTest: false } app)
        {
            return await buildRun.RestartServiceAsync(app, service.Name, service) is { } failed ? throw new RefusedException(failed) : $"{app.Name}: restarted {service.Name}";
        }
        return await ExecuteAspireCommandAsync(current, selection, command, isCurrent, cancel, forAgent);
    }

    private async Task<string> ExecuteAspireCommandAsync(ProjectSession current, AspireSelection selection, string command, Func<bool> isCurrent, CancellationToken cancel,
        bool forAgent = false)
    {
        if (session != current || current.IsEnded || !isCurrent())
        {
            throw new RefusedException(AspireWords.SelectionChanged);
        }
        AspireResourceCommand advertised = selection.Resource.Commands.FirstOrDefault(candidate => candidate.Name == command)
            ?? throw new RefusedException(AspireWords.CommandNotAdvertised);
        if (forAgent && advertised.HasArguments)
        {
            throw new RefusedException(AspireWords.CommandAsksInput(advertised.DisplayName));
        }
        AspireAppRun? app = current.Aspire.FindApp(selection.AppHostPath);
        if (app?.Interactions is not { } connection)
        {
            if (advertised.HasArguments)
            {
                throw new RefusedException(AspireWords.CommandNeedsOwnRun);
            }
            await AspireCli().ExecuteCommandAsync(selection.AppHostPath, selection.Resource, command, cancel);
            return "Resource command completed";
        }
        ResourceCommandResponse? result = await connection.ExecuteCommandAsync(AspireCli(), selection, command,
            () => session == current && !current.IsEnded && isCurrent(), cancel, confirmed: forAgent);
        if (result is null)
        {
            return "Resource command canceled";
        }
        ShowAspireCommandResult(app, command, result);
        return $"{result.Kind}{(result.Message.Length > 0 ? $": {result.Message}" : string.Empty)}"
            + (result.Result is { Value.Length: > 0 } output ? $"\n{output.Value}" : string.Empty);
    }

    private static void ShowAspireCommandResult(AspireAppRun app, string command, ResourceCommandResponse result)
    {
        app.Console.Append($"{command}: {result.Kind} · {result.Message}\n", error: result.Kind != ResourceCommandResponseKind.Succeeded);
        if (result.Result is { } output && output.Value.Length > 0)
        {
            app.Console.Append(output.Value + "\n");
        }
        if (result.Kind != ResourceCommandResponseKind.Succeeded)
        {
            throw new InvalidOperationException($"{result.Kind}: {result.Message}");
        }
    }

    /// <summary>The Aspire window's (and an agent's) Debug or Attach of a resource that runs: that service of the AppHost the
    /// window runs (<see cref="DebugAspireRunningAsync"/>). Null once done, else why not (said too).</summary>
    private async Task<Words?> DebugAspireServiceAsync(ProjectSession current, AspireSelection selection, bool attach, CancellationToken cancel = default)
    {
        try
        {
            if (session != current || current.IsEnded)
            {
                return Refusals.SolutionClosed;
            }
            (AspireAppRun app, AspireResourceRun service) = RunningOf(current, selection);
            return await DebugAspireRunningAsync(current, app, service, attach);
        }
        catch (Exception error) when (AspireFailure(error))
        {
            if (session == current)
            {
                Say(RefusedException.Of(error));
            }
            return RefusedException.Of(error);
        }
    }

    /// <summary>The AppHost the window runs and its service a resource is, as it runs now; throws why there is none.</summary>
    private static (AspireAppRun App, AspireResourceRun Service) RunningOf(ProjectSession current, AspireSelection selection)
    {
        AspireAppRun app = current.Aspire.FindApp(selection.AppHostPath) is { IsTest: false } owned ? owned
            : throw new RefusedException(NotRunHere(selection.AppHostPath));
        AspireResourceRun service = current.Aspire.FindService(selection)
            ?? throw new RefusedException(Refusals.NotRunning(selection.Resource.DisplayName, app.Name));
        return (app, service);
    }

    /// <summary>Debug or Attach of a start of a service of an AppHost the window runs (a replica of several, by its own), as
    /// it runs now: its live Debug tab chosen when it has one, else the run of services' Debug (restarted held, attached as it
    /// starts) or Attach (as it runs), its tab chosen once attached. Null once done, else why not.</summary>
    private async Task<Words?> DebugAspireRunningAsync(ProjectSession current, AspireAppRun app, AspireResourceRun service, bool attach)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (service.DebugTab is { IsLive: true } existing)
        {
            await current.Debug.ChooseAsync(existing);
            current.Aspire.SelectService(service);
            ShowToolWindow(ToolWindowIds.Debug);
            return null;
        }
        string name = ((IRunService)service).Name;
        Words? problem = attach ? await buildRun.AttachServiceAsync(app, name, service) : await buildRun.DebugServiceAsync(app, name, service);
        if (problem is null && session == current && app.Newest(service) is { } now)
        {
            current.Aspire.SelectService(now);
            ShowToolWindow(ToolWindowIds.Debug);
        }
        return problem;
    }

    /// <summary>The Aspire window's (and an agent's) Profile of a resource that runs: that service of the AppHost the window
    /// runs, recorded as it runs. Null once it records, else why not (said too).</summary>
    private async Task<Words?> ProfileAspireServiceAsync(ProjectSession current, AspireSelection selection)
    {
        try
        {
            if (session != current || current.IsEnded)
            {
                return Refusals.SolutionClosed;
            }
            (AspireAppRun app, AspireResourceRun service) = RunningOf(current, selection);
            return await ProfileAspireRunningAsync(current, app, service);
        }
        catch (Exception error) when (AspireFailure(error))
        {
            if (session == current)
            {
                Say(RefusedException.Of(error));
            }
            return RefusedException.Of(error);
        }
    }

    /// <summary>Profile of a start of a service of an AppHost the window runs (a replica of several, by its own), as it runs:
    /// the run of services' one recording of a service. Null once it records, else why not.</summary>
    private async Task<Words?> ProfileAspireRunningAsync(ProjectSession current, AspireAppRun app, AspireResourceRun service)
    {
        using IDisposable held = BackgroundWork.Scope();
        current.Aspire.SelectService(service);
        return await buildRun.ProfileServiceAsync(app, ((IRunService)service).Name, service);
    }

    /// <summary>The run of services' one recording of a service, either kind's, held at its start or as it runs: the window's
    /// profiler's. Null once it records, else why not.</summary>
    private Task<Words?> RecordRunServiceAsync(ServiceRun run, IRunService service, ServiceProgram program, bool asItRuns, CancellationToken stop) =>
        profiler is { } commands ? commands.RecordServiceAsync(run, service, program, asItRuns, stop) : Task.FromResult<Words?>(LaunchWords.ProfilerUnavailable);

    /// <summary>The Aspire window's (and an agent's) Debug or Run without Debugger of a resource that does not run now (one
    /// the window ran before): the choice kept, and its AppHost asked to start it; one that runs goes through the run of
    /// services (Run without Debugger restarting it unheld). Null once asked, else why not (said too).</summary>
    private async Task<Words?> RestartAspireServiceAsync(ProjectSession current, AspireSelection selection, bool debugging, CancellationToken cancel = default)
    {
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            if (session != current || current.IsEnded)
            {
                return Refusals.SolutionClosed;
            }
            if (current.Aspire.FindService(selection) is { } running && current.Aspire.FindApp(selection.AppHostPath) is { } app)
            {
                return debugging ? await DebugAspireServiceAsync(current, selection, attach: false, cancel)
                    : await buildRun.RunServiceAsync(app, ((IRunService)running).Name, running);
            }
            string owner = current.Aspire.FindApp(selection.AppHostPath)?.Name ?? Path.GetFileNameWithoutExtension(selection.AppHostPath);
            AspireResourceCommand command = StartOf(selection.Resource)
                ?? throw new RefusedException(AspireWords.NoStartCommand(selection.Resource.DisplayName, owner));
            current.Aspire.SetDebugMode(selection, debugging);
            await ExecuteAspireCommandAsync(current, selection, command.Name, () => true, cancel);
            if (session == current && !current.IsEnded)
            {
                Aspire.Refresh();
                Say(debugging ? AspireWords.DebuggingFromStart(selection.Resource.DisplayName, owner) : AspireWords.RunningFromStart(selection.Resource.DisplayName, owner));
            }
            return null;
        }
        catch (Exception error) when (AspireFailure(error))
        {
            if (session == current)
            {
                Say(RefusedException.Of(error));
            }
            return RefusedException.Of(error);
        }
    }

    /// <summary>How starts of an Aspire service restart, the run of services' restart of them (<see cref="AspireAppRun.RestartAsync"/>):
    /// each its own resource's commands (a replica's by its instance), each stopped, their projects built here and each started
    /// where <paramref name="build"/> asks it (an edit's, never building over running files), else each restarted (or started,
    /// stopped); done once asked, throwing why not.</summary>
    private async Task RestartAspireCommandAsync(ProjectSession current, AspireAppRun app, IReadOnlyList<AspireResourceRun> starts, bool build, CancellationToken cancel)
    {
        // By its name, project and instance, whether it runs or not: a session ended first may have ended its program with it.
        IReadOnlyList<AspireResource> resources = await ReadAspireResourcesAsync(app.Configuration.Project, cancel);
        if (session != current || current.IsEnded || app.Stopping)
        {
            throw new RefusedException(AspireWords.AppHostGone);
        }
        (AspireResourceRun Start, AspireSelection Selected)[] each = [.. starts.Select(start => (start, new AspireSelection(app.Configuration.Project,
            start.ResourceIn(resources) ?? throw new RefusedException(AspireWords.NotOneResource(((IRunService)start).Name, app.Configuration.Name)))))];
        if (!build)
        {
            foreach ((_, AspireSelection selected) in each)
            {
                AspireResourceCommand again = selected.Resource.Commands.FirstOrDefault(command => command.Name is "restart" or "resource-restart" && command.Enabled)
                    ?? selected.Resource.Commands.FirstOrDefault(command => command.Name is "start" or "resource-start" && command.Enabled)
                    ?? throw new RefusedException(AspireWords.NoRestartCommand(selected.Resource.DisplayName));
                await ExecuteAspireCommandAsync(current, selected, again.Name, () => !app.Stopping, cancel);
            }
            return;
        }
        foreach ((_, AspireSelection selected) in each)
        {
            AspireResourceCommand stop = selected.Resource.Commands.FirstOrDefault(command => command.Name is "stop" or "resource-stop" && command.Enabled)
                ?? throw new RefusedException(AspireWords.NoStopCommand(selected.Resource.DisplayName));
            await ExecuteAspireCommandAsync(current, selected, stop.Name, () => !app.Stopping, cancel);
        }
        // Their programs gone before the build writes over their files, which Windows locks while they run.
        foreach ((AspireResourceRun start, _) in each)
        {
            if (start.Runner is { } runner)
            {
                // Its program is ended once it has shut down for as long as Stop lets it.
                TimeSpan limit = Run.ProgramStop.Limit + Waits.Of(TimeSpan.FromSeconds(5));
                try
                {
                    await runner.Ended.WaitAsync(limit, cancel);
                }
                catch (TimeoutException)
                {
                    throw new RefusedException(AspireWords.NotStoppedWithin(((IRunService)start).Name, Durations.Words(limit)));
                }
            }
        }
        if (session != current || current.IsEnded)
        {
            throw new RefusedException(Refusals.SolutionClosed);
        }
        foreach (AspireResourceRun start in starts.DistinctBy(start => (start.Project, start.Plan.Framework)))
        {
            IReadOnlyList<Passenger.Workspace.ProjectModel> projects = current.Projects;
            app.Rebuilt[start.Project] = await BackgroundWork.Run(() => BuiltInputs.Listed(start.Project, projects));
            // Its starts from now run this build: their sessions follow the edits from its save.
            if (await buildRun.BuildForAsync(new BuildStep(start.Project, start.Plan.Framework), cancel, () => app.Rebuilding(start.Project, current.Debug.Kept()), app.Workspace)
                is { Succeeded: false } failed)
            {
                throw new RefusedException(failed.Message);
            }
        }
        IReadOnlyList<AspireResource> built = await ReadAspireResourcesAsync(app.Configuration.Project, cancel);
        foreach ((AspireResourceRun start, AspireSelection selected) in each)
        {
            AspireResource resource = selected.Resource;
            AspireResource fresh = One(built, candidate => candidate.Name == resource.Name && candidate.Uid == resource.Uid
                    && AspireJson.String(candidate.Data, "type") == AspireJson.String(resource.Data, "type")
                    && candidate.Source is { } source && PathNames.Same(source, start.Project))
                ?? throw new RefusedException(AspireWords.GoneAfterBuild(((IRunService)start).Name, app.Configuration.Name));
            AspireResourceCommand again = fresh.Commands.FirstOrDefault(command => command.Name is "start" or "resource-start" && command.Enabled)
                ?? fresh.Commands.FirstOrDefault(command => command.Name is "restart" or "resource-restart" && command.Enabled)
                ?? throw new RefusedException(AspireWords.NoEnabledStartCommand(resource.DisplayName));
            await ExecuteAspireCommandAsync(current, new(app.Configuration.Project, fresh), again.Name,
                () => !app.Stopping && current.Aspire.FindApp(app.Configuration.Project) == app, cancel);
        }
    }

    private async Task<AspireSelection> OwnedAspireSelectionAsync(ProjectSession current, AspireAppRun app, AspireResourceRun service, CancellationToken cancel)
    {
        IReadOnlyList<AspireResource> resources = await ReadAspireResourcesAsync(app.Configuration.Project, cancel);
        if (session != current || current.IsEnded || app.Stopping)
        {
            throw new RefusedException(AspireWords.AppHostGone);
        }
        return One(resources.Select(resource => new AspireSelection(app.Configuration.Project, resource)), selection => current.Aspire.FindService(selection) == service)
            ?? throw new RefusedException(AspireWords.NoLongerOneResource(((IRunService)service).Name, app.Configuration.Name));
    }

    /// <summary>The one item that matches, or null when none does or several do: what the caller then says, worded.</summary>
    private static T? One<T>(IEnumerable<T> items, Func<T, bool> matches) where T : class =>
        items.Where(matches).Take(2).ToArray() is [{ } one] ? one : null;

    private static bool AspireFailure(Exception error) => error is IOException or InvalidDataException or InvalidOperationException or TimeoutException
        or OperationCanceledException or System.ComponentModel.Win32Exception;

    /// <summary>What an Aspire start asks before its AppHost starts besides its certificate (which is every run's,
    /// <see cref="BuildRunController"/>'s): the container engine's state, said as a container run's is, and followed while
    /// the folder's AppHosts run. Null unless the folder was closed meanwhile.</summary>
    private async Task<Words?> ShowAspireEngineAsync(RunConfiguration configuration, CancellationToken cancel)
    {
        ProjectSession current = session;
        Containers.EngineState engine = await Engine.StateAsync(again: true, cancel: cancel);
        if (session != current || current.IsEnded)
        {
            return Refusals.SolutionClosed;
        }
        ShowAspireEngine(engine);
        FollowEngineForAspire(current);
        return null;
    }

    /// <summary>The engine's state during an Aspire run, said where a container run's is (the status bar's place and
    /// Problems' Containers tab, <see cref="ShowEngine"/>), in the same words, and on the Aspire window's line; with
    /// <paramref name="changed"/>, only when it differs from what was said last, so an event that finds the engine as it
    /// was leaves the status bar to what an action said since.</summary>
    private void ShowAspireEngine(Containers.EngineState engine, bool changed = false)
    {
        UiThread.Check();
        // An AppHost's orchestrator needs no Compose: an engine without it serves the run.
        if (engine.Status == Containers.EngineStatus.NoCompose)
        {
            engine = engine with { Status = Containers.EngineStatus.Ready, Problem = null };
        }
        if (changed && engine.Problem == aspireEngineSaid)
        {
            return;
        }
        aspireEngineSaid = engine.Problem;
        ShowEngine(engine);
        Bottom.Aspire.SetContainerStatus(engine.Problem is { } problem ? AspireWords.ContainersCannotRun(problem) : AspireWords.EngineRunning(engine.EngineName));
    }

    private IDisposable? aspireEngine;
    private ProjectSession? aspireEngineFor;

    /// <summary>The engine's problem an Aspire run said last, null while the engine serves.</summary>
    private Words? aspireEngineSaid;

    /// <summary>The engine followed while the folder's AppHosts run (its events, ended by the engine's stop and started again
    /// as it comes back), each change of its state said as <see cref="ShowAspireEngine"/> says it; let go once none runs, its
    /// folder is left or the window closes.</summary>
    private void FollowEngineForAspire(ProjectSession current)
    {
        UiThread.Check();
        bool running = session == current && !current.IsEnded && current.Aspire.Apps.Any(app => !app.IsTest && !app.Stopping);
        if (!running)
        {
            if (aspireEngineFor == current)
            {
                aspireEngine?.Dispose();
                (aspireEngine, aspireEngineFor) = (null, null);
            }
            return;
        }
        if (aspireEngine is not null)
        {
            return;
        }
        Containers.ContainerEngine engine = Engine;
        aspireEngineFor = current;
        aspireEngine = engine.Follow(told =>
        {
            if (told.Type != Containers.ContainerEngine.EngineEvent)
            {
                return;
            }
            UiThread.Post(() => BackgroundWork.Track(ReadAgainAsync()));
        });

        async Task ReadAgainAsync()
        {
            Containers.EngineState state = await BackgroundWork.Run(() => engine.StateAsync(again: true));
            if (session == current && !current.IsEnded && aspireEngine is not null)
            {
                ShowAspireEngine(state, changed: true);
            }
        }
    }
}
