using System.Diagnostics;
using System.Text.Json;
using Passenger.App.Containers;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The window's Containers: its tool window over the person's container engine, the actions on the row chosen
/// there (Start, Stop, Restart, Pause, Remove, Scale, Pull, Prune, Inspect, Open Shell), what the status bar and Problems
/// say of the engine when it cannot serve, and the engine's check before a run of tests that use Testcontainers.</summary>
public partial class MainWindow
{
    private ContainersView? containersView;

    /// <summary>The container engine the window asks: the person's, unless one is given.</summary>
    public ContainerEngine Engine { get; init; } = ContainerEngine.Shared;

    /// <summary>The Containers tool window, built as it is first shown or asked for (an agent's or a run's action on a row).</summary>
    public ContainersView ContainersWindow => containersView ?? (ContainersView)Dock[ToolWindowIds.Containers].Content;

    private void AddContainers()
    {
        // The actions first: the window's toolbar and menu take their titles, and they act on its row chosen.
        ContainerRow? Chosen() => containersView?.Chosen;
        Words? NoShell(ActionContext _) => Chosen()?.Container is not { } container ? ContainerWords.NoContainerChosen : container.IsRunning ? null : Refusals.NotRunning(container.Name);
        foreach ((string id, Words title, string action) in (ReadOnlySpan<(string, Words, string)>)[
            (AppActions.ContainerStart, ActionTitles.ContainerStart, "start"),
            (AppActions.ContainerStop, ActionTitles.ContainerStop, "stop"),
            (AppActions.ContainerRestart, ActionTitles.ContainerRestart, "restart"),
            (AppActions.ContainerPause, ActionTitles.ContainerPause, "pause"),
            (AppActions.ContainerRemove, ActionTitles.ContainerRemove, "remove"),
            (AppActions.ContainerPull, ActionTitles.ContainerPull, "pull")])
        {
            actions!.Add(new IdeAction(id, title, ActionGroups.Containers, context => IdeErrors.Observe(id == AppActions.ContainerRemove ? RemoveAsync(Chosen()!) : ContainerActAsync(id, action, Chosen()!)))
            {
                WhyNot = _ => ContainerCommands.For(action, Chosen(), (containersView?.EngineOf(Chosen()) ?? Engine).Known) is { Words: null } refused
                    ? refused.WhyNot ?? ContainerWords.Cannot(action, Chosen()?.Name ?? string.Empty) : ContainerCommands.NothingToDo(action, Chosen()),
                Works = id,
            });
        }
        actions!.Add(new IdeAction(AppActions.ContainersRefresh, ActionTitles.ContainersRefresh, ActionGroups.Containers, context => IdeErrors.Observe(ContainersWindow.RefreshAsync())));
        actions.Add(new IdeAction(AppActions.ContainerScale, ActionTitles.ContainerScale, ActionGroups.Containers, context => IdeErrors.Observe(ScaleAsync(Chosen()!)))
        {
            WhyNot = _ => Chosen() is { Kind: ContainerRowKind.Service, Project: not null } chosen
                ? chosen.LeftUnstarted ? ContainerCommands.NotStarted(chosen) : null : ContainerWords.NoServiceChosen,
            Works = AppActions.ContainerScale,
        });
        actions.Add(new IdeAction(AppActions.ContainerPrune, ActionTitles.ContainerPrune, ActionGroups.Containers, context => IdeErrors.Observe(PruneAsync(Chosen())))
        {
            // An engine not asked yet is asked as Prune runs: only one known not to serve refuses, saying why.
            WhyNot = _ => Engine.Known is { IsReady: false } known ? known.Problem ?? Refusals.EngineNotRunning : null,
            Works = AppActions.ContainerPrune,
        });
        // A Dockerfile's base images are asked of Docker Scout only as the person asks, which then follows its saves.
        actions.Add(new IdeAction(AppActions.ScoutBaseImages, ActionTitles.ScoutBaseImages, ActionGroups.Containers, context =>
        {
            if (Editors.Active is { } file && session.Web?.Checks.Scout(file) == true)
            {
                status.Text = ContainerWords.ScoutChecking(Path.GetFileName(file.Path));
            }
        })
        {
            WhyNot = _ => Editors.Active is not { } file ? Refusals.NoFile
                : Languages.Language.ForPath(file.Path) != Languages.Language.Dockerfile ? ContainerWords.NotADockerfile
                : Engine.Known is { IsWslc: true } ? Refusals.WslcNoScout : null,
            Words = ["docker scout", "CVE", "Vulnerabilities", "Base Image"],
        });
        actions.Add(new IdeAction(AppActions.ContainerInspect, ActionTitles.ContainerInspect, ActionGroups.Containers, context => IdeErrors.Observe(InspectAsync(Chosen()!)))
        {
            WhyNot = _ => Chosen() is { Kind: not ContainerRowKind.Group and not ContainerRowKind.Project and not ContainerRowKind.AppHost } ? null
                : ContainerWords.NothingChosen,
        });
        actions.Add(new IdeAction(AppActions.ContainerShell, ActionTitles.ContainerShell, ActionGroups.Containers, context => IdeErrors.Observe(OpenShellAsync(Chosen()!.Container!))) { WhyNot = NoShell, Words = ["docker exec", "Attach"] });
        foreach (string tab in ContainersView.Pages)
        {
            // Log and Stats are every row's; the rest are a chosen row's, which a window not yet built has none of.
            string shows = ContainersView.PageAction(tab);
            Words title = shows switch
            {
                AppActions.ContainersLog => ActionTitles.ContainersLog,
                AppActions.ContainersStats => ActionTitles.ContainersStats,
                AppActions.ContainersFiles => ActionTitles.ContainersFiles,
                AppActions.ContainersDetails => ActionTitles.ContainersDetails,
                AppActions.ContainersTelemetry => ActionTitles.ContainersTelemetry,
                _ => throw new UnreachableException($"No title for the Containers window's {tab} tab"),
            };
            actions.Add(new IdeAction(shows, title, ActionGroups.Containers, _ =>
            {
                ShowToolWindow(ToolWindowIds.Containers);
                ContainersWindow.ShowTab(tab);
            })
            {
                WhyNot = _ => tab is RunWindows.LogTab or RunWindows.StatsTab ? null
                    : containersView is { } view ? view.WhyNotTab(tab) : ContainerWords.NoTab(tab),
            });
        }
        actions.Add(new IdeAction(AppActions.ContainersLogFind, ActionTitles.ContainersLogFind, ActionGroups.Containers, _ =>
        {
            ShowToolWindow(ToolWindowIds.Containers);
            ContainersWindow.ShowTab(RunWindows.LogTab);
            ContainersWindow.Log.OpenFind();
        }));
        actions.Add(new IdeAction(AppActions.ContainersShowTrace, ActionTitles.ContainersShowTrace, ActionGroups.Containers, _ => ContainersWindow.Telemetry.ShowSelectedTrace())
        {
            WhyNot = _ => containersView?.Telemetry.SelectedLog is { TraceId.Length: > 0 } ? null : Telemetry.TelemetryWords.NoLogWithTrace,
        });
        actions.Add(new IdeAction(AppActions.ContainersShowRelatedLogs, ActionTitles.ContainersShowRelatedLogs, ActionGroups.Containers, _ => ContainersWindow.Telemetry.ShowRelatedLogs())
        {
            WhyNot = _ => containersView?.Telemetry is { SelectedTrace: not null, SelectedSpan: not null } ? null : Telemetry.TelemetryWords.NoTraceSpan,
        });

        AddServiceActions();
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Containers, ToolWindowTitles.Containers, IconKeys.Containers, MakeContainers, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Containers,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.WithContainers,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowContainers,
            Menus = [new MenuPlace("Tools", 0, 5)],
            Chosen = () => containersView?.Chosen,
            ExpandAll = () => ContainersWindow.ExpandAll(),
            CollapseAll = () => ContainersWindow.CollapseAll(),
            // Prune concerns every container, so it is the window's rather than a row's.
            Options = () => [RowMenuItem(AppActions.ContainerPrune)],
        });
    }

    /// <summary>The Containers window's view, as it is first shown or asked for.</summary>
    private ContainersView MakeContainers()
    {
        ContainersView view = new(new ContainersParts(() => Engine, work, Say, BrowsePage, () => StateFolder, id => actions![id]!.Title.Shown, RowMenuItem));
        containersView = view;
        view.Metrics.Paused = MetricsPaused;
        view.RowChosen += (_, _) => lastServiceWindow = ToolWindowIds.Containers;
        view.AppHostOf = container => session is { IsEnded: false } current
            && current.Aspire.Apps.FirstOrDefault(app => app.KnownContainerIds.Any(id => ContainerRow.SameId(id, container.Id))) is { } run
            ? (run.Configuration.Project, run.Configuration.Name) : null;
        // Those an orchestrator ran on its own runtime, where it is not the engine docker reaches.
        view.OtherEngines = () => session is { IsEnded: false } current ? current.Aspire.ContainerEngines : [];
        view.ActionRequested += (_, action) => Request(action);
        view.LinkClicked += (_, link) => OpenLink(link);
        view.Log.Console.Links.Follow(() => session, () => null);
        view.Telemetry.FollowLinks(() => session, () => null);
        // A project's row is a container run's, whose services each have a project, or the dashboard of one program's run.
        BindTelemetry(view.Telemetry, ToolWindowIds.Containers, () => session.ContainerRun is { } run && run.Plan.ProjectName == view.ChosenProject ? run : null,
            () => session.Dashboards.FirstOrDefault(dashboard => dashboard.ProjectName == view.ChosenProject)?.Project);
        view.TelemetryOf = project => session.ContainerRun is { } run && run.Plan.ProjectName == project ? run.Telemetry
            : session.Dashboards.FirstOrDefault(dashboard => dashboard.ProjectName == project)?.Telemetry;
        view.UnstartedOf = project => buildRun.Containers is { } run && run.Plan.ProjectName == project ? run.Unstarted : [];
        view.DotnetOf = DotnetInContainerAsync;
        view.StateRead += (_, state) => ShowEngine(state);
        view.Files.Opened += (_, copy) => OpenCopy(copy);
        view.Files.Problem += (_, problem) => status.Text = problem;
        // The window's first use of it: Inspect's copies an earlier Passenger wrote unmasked go before anything reads them.
        view.AttachedToVisualTree += (_, _) => IdeErrors.Observe(ForgetUnmaskedCopiesAsync());
        // Added after the window marks its tool windows' buttons (ShowActionWork): its own marked as it is built.
        ActionButtons.ShowMarked(view, actions!);
        GreyToolbar(view);
        return view;
    }

    /// <summary>A .NET service of the folder's container run, by its Compose project and service: its program in its
    /// container and where Passenger's tools reach it, as the Requests window finds it, or why it is not reached yet; null
    /// for any other service, or once the run has ended.</summary>
    private async Task<DotnetLookup?> DotnetInContainerAsync(string project, string service)
    {
        if (session.ContainerRun is not { IsStopped: false } run || run.Plan.ProjectName != project || run.ServiceNamed(service) is null)
        {
            return null;
        }
        if (session.Running.FirstOrDefault(p => p.Kind == RunningKind.Service && p.Services == run && p.Service?.Name == service)?.Service is not { } running)
        {
            return DotnetLookup.Missing(Refusals.NotRunning(service, run.Name));
        }
        ServiceProgram? found;
        try
        {
            found = await run.ProgramAsync(running, Task.CompletedTask, CancellationToken.None);
        }
        catch (Exception error) when (error is ServiceUnreachedException || run.Refused(error))
        {
            return DotnetLookup.Missing(ContainerWords.ServiceSaid(service, RefusedException.Of(error)));
        }
        if (session.ContainerRun != run || run.IsStopped)
        {
            return null;
        }
        return found is { WhyNot: null, Recorded: { } place } ? DotnetLookup.Found(found.Id, place)
            : DotnetLookup.Missing(found?.WhyNot is { } why ? Run.LaunchWords.ServiceNoted(service, why) : Refusals.NotRunning(service, run.Name));
    }

    /// <summary>The window's folder opened: when it holds a Compose file or a Dockerfile, the engine is asked once, off the
    /// UI thread, so a missing or stopped one is said before anything needs it.</summary>
    private void CheckEngineFor(string? folder)
    {
        string[] names = [.. ComposeFiles.Names, "Dockerfile"];
        if (folder is null || !names.Any(name => RemoteVolume.FileThere(Path.Combine(folder, name))))
        {
            return;
        }
        ProjectSession asking = session;
        ContainerEngine engine = Engine;
        IdeErrors.Observe(ShowOnceRead());

        async Task ShowOnceRead()
        {
            EngineState state = await BackgroundWork.Run(() => engine.StateAsync());
            if (session == asking)
            {
                ShowEngine(state);
            }
        }
    }

    /// <summary>The engine's state, said in the status bar while it cannot serve (with where a click starts it, or shows
    /// what to do) and listed in Problems' Containers tab, which empties once it can; when a Dockerfile went unchecked, what
    /// the engine cannot check of it too (Podman's missing BuildKit, while Settings would check with it).</summary>
    private void ShowEngine(EngineState state, bool dockerfile = false)
    {
        UiThread.Check();
        string where = state.Context ?? state.EngineName;
        if (state.Problem is not { } problem)
        {
            bool limited = dockerfile && settings.BuildKitChecks && state.Limit is not null;
            Bottom.Problems.ShowContainers(limited ? [new Problem(ProblemSeverity.Warning, state.Limit!.English, null, null, new TextPosition(0, 0), where) { Worded = state.Limit }] : []);
            if (limited)
            {
                status.Say(state.Limit!, ProblemSeverity.Warning, StatusPlace.Problems(Dock, Bottom.Problems, ProblemsTab.Containers));
            }
            return;
        }
        Bottom.Problems.ShowContainers([new Problem(ProblemSeverity.Warning, problem.English, null, null, new TextPosition(0, 0), where) { Worded = problem }]);
        status.Say(problem, ProblemSeverity.Warning, EnginePlace(state));
    }

    /// <summary>Where a click on the engine's problem goes: Docker Desktop started, where it is installed and Docker is
    /// not running; otherwise Problems' Containers tab, which says what to do.</summary>
    private StatusPlace EnginePlace(EngineState state) =>
        state is { Status: EngineStatus.NotRunning, IsPodman: false, IsWslc: false } && EngineState.DesktopApp is { } desktop
            ? new StatusPlace(ContainerWords.StartDockerDesktop, () => StartDesktop(desktop))
            : StatusPlace.Problems(Dock, Bottom.Problems, ProblemsTab.Containers);

    /// <summary>Starts Docker Desktop, which outlives the IDE: through LaunchServices on macOS, as a child that ends
    /// nothing of Passenger's on Windows.</summary>
    private void StartDesktop(string desktop)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                IdeErrors.Observe(ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/open", ["-a", desktop]), limit: TimeSpan.FromSeconds(30)));
            }
            else
            {
                ChildProcesses.StartApart(ChildProcesses.Command(desktop, []));
            }
            status.Text = ContainerWords.StartingDockerDesktop;
        }
        catch (Exception failed) when (ChildFailures.Of(failed))
        {
            status.Text = ContainerWords.DockerDesktopDidNotStart(RefusedException.Of(failed));
        }
    }

    /// <summary>A session's test runner asks the window's engine before a run of tests that use Testcontainers, and what
    /// the engine finds in its open Dockerfiles and compose files is listed in Problems' Containers tab.</summary>
    private void BindContainers(ProjectSession next)
    {
        Bottom.Problems.ShowContainerFiles([]);
        if (next.Web is { } web)
        {
            web.Checks.Changed += (_, _) => WhileBound(next, () => Bottom.Problems.ShowContainerFiles(web.Checks.Problems));
            web.Checks.Limited += (_, state) => WhileBound(next, () => ShowEngine(state, dockerfile: true));
        }
        next.Tests.ContainerEngine = async cancel =>
        {
            EngineState state = await Engine.StateAsync(again: true, cancel);
            UiThread.Post(() =>
            {
                if (session == next)
                {
                    ShowEngine(state);
                }
            });
            return state.IsWslc ? (Refusals.WslcNoDockerApi, null)
                : state.Status is EngineStatus.Ready or EngineStatus.NoCompose ? (null, state.Endpoint) : (state.Problem, null);
        };
        CheckEngineFor(next.Folder);
        buildRun.RunningChanged += (_, _) => WhileBound(next, () => containersView?.ProgramsChanged());
    }

    /// <summary>Prune, asked first: what the chosen heading (or the chosen object's kind) gathers that nothing uses. The
    /// engine's answer is held work, so its question or refusal is shown before anything waiting for the window goes on.</summary>
    private async Task PruneAsync(ContainerRow? chosen)
    {
        ContainerEngine engine = Engine;
        (Words what, IReadOnlyList<string> words) pruning;
        Task<bool> answer;
        using (Working? reading = BeginWork(AppActions.ContainerPrune, LaunchWords.AskingEngine))
        {
            if (reading is null)
            {
                return;
            }
            if (await BackgroundWork.Run(() => engine.StateAsync()) is { IsReady: false } state)
            {
                status.Say(state.Problem ?? Refusals.EngineNotRunning, ProblemSeverity.Warning, EnginePlace(state));
                reading.Tell(false, state.Problem ?? Refusals.EngineNotRunning);
                return;
            }
            string kind = chosen?.Object?.Kind ?? (chosen?.Kind == ContainerRowKind.Group ? chosen.Label : "container");
            pruning = ContainerCommands.Prune(kind);
            ConfirmDialog asked = new(ContainerWords.PruneTitle, ContainerWords.PruneAsks(pruning.what), ContainerWords.Prune) { Lasting = true };
            Asked = asked;
            // The work ends as the dialog asks: the prune after it is begun again under the same id.
            answer = asked.AskAsync(this);
        }
        IReadOnlyList<string> words = pruning.words;
        if (!await answer)
        {
            return;
        }
        ContainerRow row = chosen ?? new ContainerRow(ContainerRowKind.Group, 0, "group:Containers", "Containers");
        await ContainersWindow.ActAsync(AppActions.ContainerPrune, "prune", row, words);
    }

    /// <summary>Remove: an image or network at once, as each can be made again; a container, a Compose service's or a whole
    /// Compose project, its volumes kept, and a volume only once asked, since what is written in them goes too.</summary>
    private async Task<Words?> RemoveAsync(ContainerRow row)
    {
        if (RemoveQuestion(row) is ({ } what, { } question))
        {
            ConfirmDialog asked = new(ContainerWords.RemoveTitle(what), question, ContainerWords.Remove) { Lasting = true };
            Asked = asked;
            if (!await asked.AskAsync(this))
            {
                return ContainerWords.NotRemoved;
            }
        }
        return await ContainerActAsync(AppActions.ContainerRemove, "remove", row);
    }

    /// <summary>What Remove asks of a row first, naming what goes; null for a network, removed at once, as the next run makes
    /// it again.</summary>
    private static (string? What, Words? Question) RemoveQuestion(ContainerRow row)
    {
        Words containers = FewNames.Of([.. row.Containers.Select(c => c.Name)]);
        return row switch
        {
            { Object: { Kind: "volume" } volume } => ("volume", ContainerWords.RemoveVolumeAsks(volume.Name)),
            { Object: { Kind: "image" } image } => ("image", ContainerWords.RemoveImageAsks(image.Name)),
            { Kind: ContainerRowKind.Project, Project: { } project } => ("project",
                ContainerWords.RemoveProjectAsks(count: row.Containers.Count, project: project.Name, containers: containers)),
            { Service: { } service, Project: not null } => ("service",
                ContainerWords.RemoveServiceAsks(count: row.Containers.Count, service: service, containers: containers)),
            { Container: { } one } => ("container", ContainerWords.RemoveContainerAsks(one.IsRunning ? "true" : "false", one.Name)),
            _ => (null, null),
        };
    }

    /// <summary>The question Prune or Remove asked last.</summary>
    public ConfirmDialog? Asked { get; private set; }

    /// <summary>Scale: how many containers a Compose service runs, asked for, then <c>docker compose up --scale</c>.</summary>
    private async Task ScaleAsync(ContainerRow service)
    {
        string? count = await AskNameAsync(ContainerWords.ContainersOf(service.Name), service.Containers.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            text => int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && n is >= 0 and <= 100
                ? null : ContainerWords.ScaleRange);
        if (count is null || service.Project is not { } project)
        {
            return;
        }
        await ContainersWindow.ActAsync(AppActions.ContainerScale, "scale", service,
            [.. project.Arguments, "up", "-d", "--no-recreate", "--scale", $"{service.Service}={count}", "--", service.Service!]);
    }

    /// <summary>Inspect: what the engine says of a container, image, volume or network, as JSON in a read-only tab, each
    /// secret in its environment and its command lines masked
    /// (<see cref="ContainerSecrets.Mask(System.Text.Json.Nodes.JsonNode)"/>), so no copy of it is written to disk.</summary>
    private async Task InspectAsync(ContainerRow row)
    {
        IReadOnlyList<string> words = row.Container is { } container ? ["inspect", container.Id]
            : row.Object is { Kind: "volume" } volume ? ["volume", "inspect", volume.Name]
            : row.Object is { Kind: "network" } network ? ["network", "inspect", network.Id]
            : row.Object is { } image ? ["image", "inspect", image.Id] : [];
        if (words.Count == 0)
        {
            return;
        }
        ContainerEngine engine = row.Container?.Engine ?? Engine;
        await ForgetUnmaskedCopiesAsync();
        string copy = Path.Combine(ContainerSecrets.InspectCopies(StateFolder), $"{FileNames.Safe(row.Name)}.json");
        string? problem = await BackgroundWork.Run(async () =>
        {
            try
            {
                System.Text.Json.Nodes.JsonNode? said = System.Text.Json.Nodes.JsonNode.Parse((await engine.JsonAsync(words)).GetRawText());
                ContainerSecrets.Mask(said);
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                AtomicFile.Write(copy, System.Text.Encoding.UTF8.GetBytes(said?.ToJsonString(Inspected) + "\n"));
                return null;
            }
            catch (Exception failed) when (failed is ContainerCommandException or TimeoutException or JsonException or IOException)
            {
                return failed.Message;
            }
        });
        if (problem is not null)
        {
            status.Text = ContainerWords.NotInspected(row.Name, problem);
            return;
        }
        OpenCopy(copy);
    }

    /// <summary>Inspect's copies an earlier Passenger wrote before it masked them, removed off the UI thread once a process
    /// for the window's state (<see cref="ContainerSecrets.ForgetUnmasked"/>): as the window starts and at its Containers
    /// window's first use. A tab that showed one closes, since its text holds the secret, and the status bar says why.</summary>
    private async Task ForgetUnmaskedCopiesAsync()
    {
        string state = StateFolder;
        IReadOnlyList<string> removed = await BackgroundWork.Run(() => ContainerSecrets.ForgetUnmasked(state));
        if (removed.Count == 0)
        {
            return;
        }
        foreach (OpenDocument shown in Editors.Documents.Where(d => removed.Contains(d.Path)).ToList())
        {
            Editors.CloseDeleted(shown);
        }
        status.Text = (removed.Count == 1 ? ContainerWords.RemovedUnmaskedCopy(Path.GetFileName(removed[0])) : ContainerWords.RemovedUnmaskedCopies(removed.Count));
    }

    /// <summary>Inspect's JSON as it reads: indented, its characters (a masked secret's dots, an image's names) as they are.</summary>
    private static readonly JsonSerializerOptions Inspected = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Opens a copy Passenger wrote under its cache (a container's file, Inspect's JSON), read-only as every such
    /// copy is: a tab that shows it already takes the copy's new text, which no watcher reports outside the folder.</summary>
    private void OpenCopy(string copy)
    {
        string full = PathNames.Canonical(copy);
        if (Editors.Find(full) is { } open && open.ChangedOnDisk())
        {
            open.Reload(overUnsaved: true);
        }
        OpenInEditor(full, null);
    }

    /// <summary>Open Shell: <c>docker exec -it … sh</c> in a Terminal tab of the container's name; an image with no shell
    /// is said, rather than a tab that ends at once.</summary>
    public async Task<TerminalRun?> OpenShellAsync(ContainerInfo container)
    {
        ContainerEngine engine = container.Engine ?? Engine;
        Words? problem = await BackgroundWork.Run<Words?>(async () =>
        {
            try
            {
                ChildResult tried = await engine.RunAsync(["exec", container.Id, "sh", "-c", "exit 0"]);
                string said = ContainerEngine.Said(tried);
                return tried.Succeeded ? null
                    : said.Contains("executable file not found", StringComparison.Ordinal) || said.Contains("no such file", StringComparison.OrdinalIgnoreCase)
                    ? ContainerWords.NoShell(container.Image, container.Name)
                    : ContainerEngine.SaysNotRunning(said) ? ContainerWords.StartForShell(container.Name) : Words.Verbatim(said);
            }
            catch (Exception failed) when (ChildFailures.Of(failed))
            {
                return RefusedException.Of(failed);
            }
        });
        if (problem is not null)
        {
            status.Text = problem;
            return null;
        }
        try
        {
            Words shell = ContainerWords.ShellTab(container.Name);
            TerminalRun run = await TerminalPanel.RunAsync(shell.English, engine.Command(["exec", "-it", container.Id, "sh"]), shell);
            TerminalPanel.FocusView();
            return run;
        }
        catch (LaunchException failed)
        {
            status.Text = failed.Why;
            return null;
        }
    }
}
