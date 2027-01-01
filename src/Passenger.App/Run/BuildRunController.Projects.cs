using System.Diagnostics;
using Passenger.App.Debugging;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.App.Web;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Run and Debug of a run of several parts (<see cref="RunPart"/>): each .NET project it starts worked out as its own
/// configuration would launch it (its launch profile's, with the person's changes), any other part as its kind runs (a
/// script or install by its package's manager, a command), the projects built at once, then each part started in order once
/// the one before it is ready (<see cref="PartReadiness"/>). Debug debugs the projects and a Compose part's .NET services
/// marked Start, each in a Debug tab of its own; every other part runs in a tab of the Run window of its own
/// (<see cref="PartRun"/>), or of the Terminal window where its configuration says. Stop ends them together, a part's tab
/// restarts or ends it alone, and a start of the run again ends its last.</summary>
public sealed partial class BuildRunController
{
    /// <summary>The programs a multi-project configuration's Debug started under the debugger, by their tabs' names: the
    /// configuration and the project's own configuration, which a restart for Hot Reload launches again in its place.</summary>
    private readonly Dictionary<string, (RunConfiguration Profile, RunConfiguration Project, int Place)> profileTabs = new(StringComparer.Ordinal);

    /// <summary>What each run of several parts' last start started, by its name: its programs debugged, by their tabs' names,
    /// and those run, each in its tab of the Run or Terminal window, in the order they started, with what those said of their
    /// start.</summary>
    private readonly Dictionary<string, (IReadOnlyList<string> Debugged, IReadOnlyList<INamedRun> Ran, IReadOnlyList<Words> Notes)> profileStarts = new(StringComparer.Ordinal);

    /// <summary>The folder's (<see cref="ProjectSession.PartRuns"/>), which end with it.</summary>
    private List<PartRun> partRuns => session.PartRuns;

    /// <summary>The parts of runs of several parts and the copies of games in tabs of the Run window.</summary>
    public IReadOnlyList<PartRun> PartRuns => partRuns;

    /// <summary>The programs a multi-project configuration runs in tabs of the Terminal window, while each runs: the
    /// configuration, the project's own configuration and its place, which a restart for Hot Reload starts again.</summary>
    private readonly Dictionary<TerminalRun, (RunConfiguration Profile, RunConfiguration Project, int Place)> profileRuns = [];

    /// <summary>Starts a multi-project configuration: its projects run, or with <paramref name="debug"/> those it marks Start
    /// debugged and the rest run; under Hot Reload as Settings says, or as <paramref name="hotReload"/> does, each run one held
    /// at its start and attached to quietly. Null once every one has started, else why the first that could not did not, those
    /// before it running on.</summary>
    private async Task<Words?> StartProjectsAsync(RunConfiguration chosen, bool debug, bool? hotReload, CancellationToken cancellation)
    {
        string doing = debug ? "debug" : "run";
        string action = debug ? AppActions.Debug : AppActions.RunProgram;
        if (parts.Work.Begin(action, LaunchWords.WorkingOut(doing, chosen.Name)) is not { } work)
        {
            return Said(parts.Work.Busy(action));
        }
        using (work)
        using (cancellation.Register(work.Cancel))
        using (BackgroundWork.Scope())
        {
            Words? refused = await WithStepsAsync(chosen, work, doing, () => StartProjectsAsync(chosen, debug, hotReload ?? parts.Settings().HotReload, work), () => EndLastStartAsync(chosen, debug, work));
            return refused is null ? null : Said(refused);
        }
    }

    /// <summary>Ends what the last start of a run of several parts runs; null once it has ended, else why another cannot start.</summary>
    private async Task<Words?> EndLastStartAsync(RunConfiguration chosen, bool debug, Working work)
    {
        if (session.Configurations.WhyNotHere(chosen) is { } why)
        {
            return debug ? LaunchWords.CannotDebugHere(chosen.Name, why) : LaunchWords.CannotRunHere(chosen.Name, why);
        }
        // A start of it again ends its last, as a configuration's start does, one that waits for that given up.
        await TakeOverAsync(chosen.Name, work);
        if (session.IsEnded || work.IsStopped)
        {
            return Canceled(work, chosen.Name);
        }
        if (IsRunningConfiguration(chosen.Name))
        {
            work.Say(LaunchWords.EndingLastStart(chosen.Name));
            if (!await EndsAsync(chosen.Name, work, says => EndProjectsAsync(chosen.Name, says)))
            {
                return Canceled(work, chosen.Name);
            }
            if (session.IsEnded)
            {
                return Refusals.SolutionClosed;
            }
        }
        return null;
    }

    private async Task<Words?> StartProjectsAsync(RunConfiguration chosen, bool debug, bool hotReload, Working work)
    {
        List<PartStart> starts = [];
        HashSet<string> named = new(StringComparer.Ordinal);
        foreach (RunPart part in chosen.Starts.Where(s => s.Action != ProjectLaunchAction.None))
        {
            if (part.Kind == RunPartKind.Compose)
            {
                // Its containers' start reads its files and builds its .NET services itself, as its own configuration's does.
                string composed = RunConfiguration.UniqueName(session.Configurations.NameOf(part), named);
                named.Add(composed);
                starts.Add(new PartStart(part, composed, null, null, null, debug && part.Action == ProjectLaunchAction.Start, []));
                continue;
            }
            if (part.Kind != RunPartKind.Project)
            {
                (ProcessStartInfo? start, IReadOnlyList<Words> notes, Words? problem) = await PartStartAsync(part, work);
                if (Checkpoint(work, chosen.Name) is { } left)
                {
                    return left;
                }
                if (start is null)
                {
                    return LaunchWords.CannotStartPart(chosen.Name, session.Configurations.NameOf(part), problem!);
                }
                string its = RunConfiguration.UniqueName(session.Configurations.NameOf(part), named);
                named.Add(its);
                starts.Add(new PartStart(part, its, null, null, start, false, notes));
                continue;
            }
            (RunConfiguration? configuration, Words? unmade) = session.Configurations.ProjectOf(part);
            if (configuration is null)
            {
                return LaunchWords.CannotStartPart(chosen.Name, Path.GetFileNameWithoutExtension(part.Project), unmade!);
            }
            (LaunchPlan? plan, Words? unplanned) = await ResolvePlanAsync(configuration, null, work.Stopping, starts: true);
            if (Checkpoint(work, chosen.Name) is { } stopped)
            {
                return stopped;
            }
            if (plan is null)
            {
                return LaunchWords.CannotStartPart(chosen.Name, configuration.Name, unplanned!);
            }
            if (plan.Godot is not null)
            {
                return LaunchWords.CannotStartPart(chosen.Name, configuration.Name, LaunchWords.GameStartsApart);
            }
            if (debug && part.Action == ProjectLaunchAction.Start && NotDebugged(plan, configuration.Name) is { } notDebugged)
            {
                return LaunchWords.CannotStartPart(chosen.Name, configuration.Name, notDebugged);
            }
            // What a start does before such a program runs is its own configuration's, never a part's plain start.
            if ((plan.Device is not null ? LaunchWords.DeviceAppStartsApart
                : plan.MacCatalyst is not null ? LaunchWords.CatalystAppStartsApart
                : plan.Package is not null ? LaunchWords.PackageStartsApart : null) is { } apart)
            {
                return LaunchWords.CannotStartPart(chosen.Name, configuration.Name, apart);
            }
            // Its program goes by its own configuration's name (or the part's own), set apart where the run starts that one twice.
            string name = RunConfiguration.UniqueName(part.Name.Length > 0 ? part.Name : configuration.Name, named);
            named.Add(name);
            LaunchPlan placed = Placed(plan, part, name, chosen.Name, starts.Count + 1);
            starts.Add(new PartStart(part, name, configuration, placed, null, debug && part.Action == ProjectLaunchAction.Start, []));
        }
        // One build of every project, as each alone would build, the dashboards of those that collect coming up meanwhile.
        BuiltEdits? edits = null;
        bool followsEdits = starts.Any(s => s.Debugged) || hotReload;
        using CancellationTokenSource collecting = CancellationTokenSource.CreateLinkedTokenSource(work.Stopping);
        Task<LaunchPlan>?[] told = [.. starts.Select(s => s is { Configuration: { } c, Plan: { } p } && Collects(c, p) ? CollectAsync(p, collecting.Token) : null)];
        // The dashboards come up for each start, its program's once it has started.
        RunDashboard?[] dashboards = new RunDashboard?[starts.Count];
        try
        {
            // Those built as one build configuration are built together, each as its own configuration names.
            foreach (IGrouping<(string? Framework, string? Output, string? As), (BuildStep Step, WorkspaceModel? Workspace)> together in starts
                .Where(s => s.Plan?.Build is not null).Select(s => (Step: s.Plan!.Build!, s.Plan.Workspace))
                .DistinctBy(each => (each.Step.Project, each.Step.Framework, each.Step.Output, each.Workspace?.Build?.Chosen.Key))
                .GroupBy(each => (each.Step.Framework, each.Step.Output, each.Workspace?.Build?.Chosen.Key)))
            {
                BuildOutcome built = await BuildForAsync([.. together.Select(each => each.Step.Project)], work.Stopping, work, together.Key.Framework, together.Key.Output,
                    followsEdits ? () =>
                    {
                        edits?.Dispose();
                        edits = session.Debug.Building(debug ? session.Debug.HotReloadOn() : true);
                    } : null, together.First().Workspace);
                if (!built.Succeeded)
                {
                    return Checkpoint(work, chosen.Name) ?? built.Message;
                }
            }
            for (int i = 0; i < starts.Count; i++)
            {
                if (told[i] is not { } collected)
                {
                    continue;
                }
                if (!collected.IsCompleted)
                {
                    work.Say(LaunchWords.StartingDashboard(starts[i].Name));
                }
                try
                {
                    starts[i] = starts[i] with { Plan = await collected };
                }
                catch (OperationCanceledException) when (work.Stopping.IsCancellationRequested)
                {
                    return Checkpoint(work, chosen.Name) ?? StoppedStarting(chosen.Name);
                }
                told[i] = null;
                dashboards[i] = starts[i].Plan!.Dashboard;
            }
            if (Checkpoint(work, chosen.Name) is { } left)
            {
                return left;
            }
            // Each part not debugged nor run in the terminal has a Run window tab, waiting its turn; a Compose part's is its log.
            EndPartRuns(ended: true);
            PartRun?[] tabs = [.. starts.Select((s, i) => s.Part.Kind == RunPartKind.Compose ? ContainersPart(s.Name, chosen.Name, i + 1, s.Part)
                : s.Debugged || s.Configuration?.Console == ConsoleKind.Terminal ? null
                : new PartRun(s.Name, chosen.Name, i + 1, s.Part) { Project = s.Configuration })];
            foreach (PartRun tab in tabs.OfType<PartRun>())
            {
                partRuns.Add(tab);
                Follow(tab);
            }
            if (tabs.Any(t => t is not null))
            {
                // Those run after it stand after its own.
                PartRun[] after = [.. (StartingOf(chosen.Name)?.Tabs ?? []).Where(t => t.State == PartState.Waiting)];
                parts.Views.RunWindow.ShowParts([.. partRuns.Except(after), .. after]);
                parts.Dock.Come(ToolWindowIds.Run);
            }
            List<string> inTabs = [];
            List<INamedRun> ran = [];
            profileStarts[chosen.Name] = (inTabs, ran, []);
            for (int i = 0; i < starts.Count; i++)
            {
                // Stopped as the one before it started, whatever that came to: nothing more of the run starts.
                if (Checkpoint(work, chosen.Name) is { } stopped)
                {
                    LeaveOut(i);
                    return stopped;
                }
                PartStart start = starts[i];
                PartRun? tab = tabs[i];
                // Each program follows its own copy of the edits since the build: the last takes the first's.
                BuiltEdits? its = edits is null || start.Plan is null ? null : i == LastPlanned(starts) ? Take(ref edits) : session.Debug.Copied(edits);
                work.Say(LaunchWords.StartingCopy(start.Name, i + 1, starts.Count));
                // What the parts after it wait for, heard from its first line.
                using PartReadiness readiness = new(start.Part, start.Name, start.Configuration is not null, start.Plan?.Served?.Address);
                if (tab is not null)
                {
                    readiness.Hear(tab.Console);
                }
                Words? notStarted;
                Task<int>? exit = null;
                Task ended;
                if (start.Debugged && start.Plan is not null)
                {
                    LaunchPlan plan = start.Plan;
                    profileTabs[plan.Name] = (chosen, start.Configuration!, i + 1);
                    debugged.Remove(plan.Name);
                    inTabs.Add(plan.Name);
                    readiness.HearPlaced(session.Debug, plan.Name);
                    notStarted = await LaunchDebuggedAsync(start.Configuration!, plan, work, its, copies: chosen.Name);
                    DebugTab? launched = session.Debug.Tabs.FirstOrDefault(t => t.Name == plan.Name);
                    ended = DebugEnded(session.Debug.SessionNamed(plan.Name));
                    if (notStarted is null && launched is not null)
                    {
                        // Heard from its placing already, unless its launch went through a tab it did not place.
                        readiness.Hear(launched.Console);
                        if (launched.Plan?.Dashboard == dashboards[i])
                        {
                            // Debug's own Stop of the session takes it down (DebugController.StopAsync).
                            Keep(Take(ref dashboards[i]), ended, () => launched.Session?.EndedAsAsked == true, said => launched.Console.Say(said));
                        }
                    }
                }
                else if (tab is null)
                {
                    LaunchPlan plan = start.Plan!;
                    notStarted = await RunProjectAsync(chosen, start.Configuration!, plan, i + 1, Reloaded(start, hotReload), work, its, ran);
                    TerminalRun? run = notStarted is null && ran.Count > 0 && ran[^1] is TerminalRun last && last.Name == plan.Name ? last : null;
                    exit = run?.Ended;
                    ended = exit ?? Task.CompletedTask;
                    if (run is not null)
                    {
                        readiness.Watch(run);
                        Keep(Take(ref dashboards[i]), run.Ended, () => run.WasStopped, said => parts.Say(said));
                    }
                }
                else
                {
                    tab.StartedBy = Mcp.AgentCall.Current?.Connection;
                    notStarted = start.Plan is { } plan ? await RunProjectInTabAsync(tab, plan, Reloaded(start, hotReload), work, its)
                        : tab.IsContainers ? await StartContainersPartAsync(tab, work, start.Debugged ? RunStart.Debug : hotReload ? RunStart.HotReload : RunStart.Run)
                        : await tab.StartAsync(start.Start!, start.Part.Environment);
                    if (notStarted is null && tab.IsContainers && start.Debugged && session.ContainerRun is { } containers)
                    {
                        inTabs.AddRange(containers.Held.Where(s => containers.HeldFor(s) == RunStart.Debug).Select(containers.SessionName));
                    }
                    exit = tab.Ended;
                    ended = exit;
                    if (notStarted is null)
                    {
                        ran.Add(tab);
                        RunningChanged?.Invoke(this, EventArgs.Empty);
                        if (start is { Plan: null, Start: { } begun } && start.Part.Browser.Length > 0)
                        {
                            parts.OpenBrowser(new LaunchPlan { Name = start.Name, Program = begun.FileName, WorkingDirectory = begun.WorkingDirectory, BrowserUrl = start.Part.Browser, BrowserService = start.Name }, tab.Ended);
                        }
                        Keep(Take(ref dashboards[i]), tab.Ended, () => tab.WasStopped, said => parts.Say(said));
                    }
                }
                if (notStarted is not null)
                {
                    return Unstarted(i, notStarted);
                }
                // The last part holds nothing back; a Compose part's start returns once its services are up.
                if (i < starts.Count - 1 && start.Part.Ready is not (ReadyWhen.Started or ReadyWhen.Healthy))
                {
                    work.Say(readiness.Waiting);
                    tab?.Set(PartState.Starting);
                    if (await readiness.ReadyAsync(exit, ended, work.Stopping) is { } unready)
                    {
                        return Checkpoint(work, chosen.Name) ?? Unstarted(i + 1, unready);
                    }
                }
                tab?.Set(tab.IsRunning ? PartState.Running : PartState.Ended);
            }
            RunningChanged?.Invoke(this, EventArgs.Empty);
            // What a program run in the terminal says of its start goes with the status, its tab being the program's own.
            List<Words> notes = [.. starts.Where(s => !s.Debugged).SelectMany(s => s.Plan?.Notes ?? s.Notes)];
            profileStarts[chosen.Name] = (inTabs, ran, notes);
            parts.Say(notes.Aggregate(Started(chosen.Name, inTabs, [.. ran.Select(r => r.Name)], [.. ran.Select(r => r is TerminalRun)]), (said, note) => Clauses.Then(said, note)),
                ran.Count > 0 && inTabs.Count == 0 ? StatusPlace.Window(parts.Dock, ran.All(r => r is TerminalRun) ? ToolWindowIds.Terminal : ToolWindowIds.Run) : null);
            return null;

            // The tabs from a part on, which start no more.
            void LeaveOut(int at)
            {
                foreach (PartRun waiting in tabs.Skip(at).OfType<PartRun>())
                {
                    waiting.Set(PartState.Ended);
                }
            }

            // Why the run stopped short at a part, those before it running on.
            Words Unstarted(int at, Words why)
            {
                List<string> started = [.. starts.Take(at).Select(s => s.Name)];
                LeaveOut(at);
                return started.Count == 0 || at >= starts.Count ? why : LaunchWords.PartDidNotStart(part: starts[at].Name, why: why, started: Plural.Listed(Words.Names(started)), count: started.Count);
            }
        }
        finally
        {
            edits?.Dispose();
            // What came up for a start that went no further, or for a program that did not start, is taken down.
            if (told.Any(t => t is not null))
            {
                await collecting.CancelAsync();
                foreach (Task<LaunchPlan>? left in told)
                {
                    await AbandonAsync(left);
                }
            }
            foreach (RunDashboard? unused in dashboards)
            {
                unused?.Dispose();
            }
        }

        bool Reloaded(PartStart start, bool on) => on && start.Configuration!.NamesNoOtherProgram(session.Projects) && start.Plan is { Functions: false } plan
            && plan.OnNetFramework is null;
    }

    /// <summary>The place of the last part a build's edits follow, a .NET project's, which takes the edits themselves.</summary>
    private static int LastPlanned(IReadOnlyList<PartStart> starts) => starts.Select((s, i) => (s, i)).LastOrDefault(each => each.s.Plan is not null).i;

    /// <summary>One part of a run of several parts as its start was worked out: its name, a .NET project's configuration and
    /// plan, or any other's start, whether it is debugged, and what its start says.</summary>
    private sealed record PartStart(RunPart Part, string Name, RunConfiguration? Configuration, LaunchPlan? Plan, ProcessStartInfo? Start, bool Debugged,
        IReadOnlyList<Words> Notes);

    /// <summary>How a part that is no .NET project starts: a script by its package's own manager, its package's install by it,
    /// a command as a terminal finds its program, in its folder (the open folder's where it names none); with what is said of
    /// its start, or why it cannot start.</summary>
    private async Task<(ProcessStartInfo? Start, IReadOnlyList<Words> Notes, Words? Problem)> PartStartAsync(RunPart part, Working work)
    {
        string top = session.Folder ?? Path.GetDirectoryName(part.Project) ?? string.Empty;
        if (part.Kind == RunPartKind.Command)
        {
            IReadOnlyList<string> words = CommandLine.Split(part.Command);
            string folder = part.Folder.Length > 0 ? part.Folder : top;
            if (words.Count == 0 || words[0].Length == 0)
            {
                return (null, [], LaunchWords.NamesNoCommand);
            }
            if (!Directory.Exists(folder))
            {
                return (null, [], LaunchWords.FolderGone(PathNames.Shown(folder, session.Folder)));
            }
            string named = words[0];
            // A program named by a path is the folder's; one named alone is found as a terminal finds it.
            string? program = named.IndexOfAny(['/', '\\']) >= 0 ? Path.GetFullPath(named, folder) : Programs.Command(named);
            if (program is null || !FileLinks.LeadsToFile(program))
            {
                return (null, [], named.IndexOfAny(['/', '\\']) >= 0 ? LaunchWords.ProgramNotFound(named) : Refusals.OrInShell(LaunchWords.ProgramNotOnPath(named)));
            }
            return (ChildProcesses.ThePersons(ChildProcesses.TakesAsking(ChildProcesses.Command(program, words.Skip(1), folder)), parts.Unseen), [], null);
        }
        work.Say(LaunchWords.ReadingPackage(session.Configurations.NameOf(part)));
        (NodePackage? package, NodeRuntime node, IReadOnlyList<Words> needs) = await PackageReadAsync(top, part.Project);
        if (package is null)
        {
            return (null, [], LaunchWords.PackageUnread(PathNames.Shown(part.Project, session.Folder)));
        }
        if (part.Kind == RunPartKind.Script && !package.Scripts.Any(s => s.Name == part.Script))
        {
            return (null, [], LaunchWords.NoScriptNamed(package.Name, part.Script));
        }
        (ProcessStartInfo? start, Words? problem) = part.Kind == RunPartKind.Install
            ? ScriptRuns.Install(package, node)
            : ScriptRuns.Start(package, part.Script, CommandLine.Split(part.Arguments), node);
        if (start is not null && part.Kind == RunPartKind.Script)
        {
            ChildProcesses.ThePersons(ChildProcesses.TakesAsking(start), parts.Unseen);
        }
        return (start, needs, problem);
    }

    /// <summary>What a run of several parts says once its programs have started: those debugged, each in a Debug tab, and
    /// those run, each in a tab of the Run window or, where <paramref name="inTerminal"/> says, of the Terminal window.</summary>
    public static Words Started(string name, IReadOnlyList<string> debugged, IReadOnlyList<string> ran, IReadOnlyList<bool> inTerminal)
    {
        List<string> windows = [.. ran.Where((_, i) => !inTerminal[i])];
        List<string> terminal = [.. ran.Where((_, i) => inTerminal[i])];
        string without = debugged.Count > 0 ? "without" : "other";
        Words said = ((Words?[])[
            debugged.Count == 0 ? null : LaunchWords.PartsDebugged(names: Plural.Listed(Words.Names(debugged)), count: debugged.Count),
            windows.Count == 0 ? null : LaunchWords.PartsInRun(without: without, names: Plural.Listed(Words.Names(windows)), count: windows.Count),
            terminal.Count == 0 ? null : LaunchWords.PartsInTerminal(without: without, names: Plural.Listed(Words.Names(terminal)), count: terminal.Count),
        ]).OfType<Words>().Aggregate(Clauses.Then);
        return LaunchWords.PartsStarted(debugged.Count > 0 ? "debug" : "run", name, said);
    }

    /// <summary>What a run of several parts says once its programs have started (<see cref="Started"/>), in English, as an
    /// agent reads it.</summary>
    public static string ProjectsStarted(string name, IReadOnlyList<string> debugged, IReadOnlyList<string> ran, IReadOnlyList<bool> inTerminal) =>
        Started(name, debugged, ran, inTerminal).English;

    /// <summary>A part's tab greys its Rerun while the folder is not trusted, its end is heard, and its console's links are
    /// found and named as the Run window's own console's are, a relative path looked for in its project's folder first. Its
    /// buttons run the Run window's own Rerun and Stop (<see cref="RerunShownAsync"/>, <see cref="StopShown"/>) on the part
    /// whose tab is shown. A part over the Run window's own console (a Compose part's) is followed by that console's.</summary>
    private void Follow(PartRun tab)
    {
        if (tab.Console == parts.Views.Run)
        {
            return;
        }
        string? folder = tab.Project?.Project is { Length: > 0 } project ? Path.GetDirectoryName(project) : null;
        tab.Console.Links.Follow(() => session, () => tab.WorksIn ?? folder);
        tab.Console.RerunRefused = Untrusted();
        tab.Runner.Exited += (_, _) => RunningChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The console the Run window shows: its chosen part's tab's, else its own.</summary>
    public OutputView ShownConsole => ShownOwnPart()?.Console ?? parts.Views.Run;

    /// <summary>Whether the Run window shows a part's tab of a console of its own.</summary>
    public bool ShowsPart => ShownOwnPart() is not null;

    /// <summary>The Run window's own Rerun: the part whose tab it shows restarted alone, the others running on, else its
    /// console's (<see cref="RerunConsoleAsync"/>).</summary>
    public async Task RerunShownAsync()
    {
        if (ShownOwnPart() is { } part)
        {
            await RerunPartAsync(part);
            return;
        }
        await RerunConsoleAsync();
    }

    /// <summary>The Run window's own Stop: the part whose tab it shows ended alone, else its console's (<see cref="StopConsole"/>).</summary>
    public void StopShown()
    {
        if (ShownOwnPart() is { } part)
        {
            GiveUp(a => a.Name == part.Run);
            SayStopped(part.Run);
            part.Stop();
            SayStopping(part);
            return;
        }
        StopConsole();
    }

    /// <summary>The part whose tab the Run window shows, with a console of its own, or null.</summary>
    private PartRun? ShownOwnPart() => parts.Views.RunWindow.ShownPart is { } shown && shown.Console != parts.Views.Run && partRuns.Contains(shown) ? shown : null;

    /// <summary>The Run console's own Rerun: the part of a run of several parts the Run window shows over the console (a
    /// Compose part's) restarted alone, the others running on, else Rerun.</summary>
    public async Task RerunConsoleAsync()
    {
        if (ShownOverConsole() is { } part)
        {
            await RerunPartAsync(part);
            return;
        }
        await (InConsoleShown is { } shown ? RerunAsync(shown) : RerunAsync());
    }

    /// <summary>The configuration whose program the Run window's own console shows, running or ended; null where it shows none
    /// yet, or what no configuration started.</summary>
    private RunConfiguration? InConsoleShown => parts.Views.Run.Program is { } name ? Ran(name) : null;

    /// <summary>The configuration of a name as it stands now, or as Run ran it last where none listed has it; null for none.</summary>
    private RunConfiguration? Ran(string name) => session.Configurations.All.FirstOrDefault(c => c.Name == name) ?? (ranAs?.Name == name ? ranAs : null);

    /// <summary>Why what the Run window's own console shows can't be started again: no configuration started it (an export).</summary>
    private Words? WhyNotRerunConsole => parts.Views.Run.Program is { } name && InConsoleShown is null ? Refusals.NothingToRerun(name) : null;

    /// <summary>Why the Run window's Rerun can't start the program it shows again; a part's tab always can be.</summary>
    public Words? WhyNotRerunShown() => ShowsPart || ShownOverConsole() is not null ? null : WhyNotRerunConsole;

    /// <summary>Rerun of a part whose tab is shown, the others running on; asked for again while it shuts down to start again,
    /// it is ended at once.</summary>
    private async Task RerunPartAsync(PartRun part)
    {
        if (part.IsMain)
        {
            // Its own program's, whichever configuration is chosen since.
            await (Ran(part.Run) is { } its ? RerunAsync(its) : RerunAsync());
            return;
        }
        if (awaited.FirstOrDefault(a => a.Part == part && GoesOn(a)) is { } shutting)
        {
            shutting.EndNow();
            return;
        }
        await RestartPartAsync(part);
    }

    /// <summary>The Run console's own Stop: the part the Run window shows over the console ended alone (a Compose part's
    /// containers taken down), else what the console runs, Profile's program too.</summary>
    public void StopConsole()
    {
        PartRun? part = ShownOverConsole();
        if (part is null && !RunsInConsole && ProfiledInConsole is { } profiled)
        {
            SayStopped(profiled.Name);
            profiled.Kill();
            return;
        }
        string stopped = part?.Run ?? ran;
        GiveUp(a => a.Name == stopped || part is null && a.Start == AppActions.RunProgram && a.Name == session.Configurations.Chosen?.Name);
        SayStopped(stopped);
        IRunningProgram stopping = part is not null ? part : session.Runner;
        stopping.Stop();
        SayStopping(stopping);
    }

    /// <summary>Has each start that waits for the programs a Stop of the Run window's ends start nothing.</summary>
    private void GiveUp(Predicate<Awaited> stopped)
    {
        foreach (Awaited each in awaited.FindAll(stopped))
        {
            each.GivenUp = true;
        }
    }

    /// <summary>The part of a run of several parts the Run window shows whose console is the window's own, or null.</summary>
    private PartRun? ShownOverConsole() => parts.Views.RunWindow.ShownPart is { } shown && shown.Console == parts.Views.Run && partRuns.Contains(shown) ? shown : null;

    /// <summary>The Run window's part tabs let go of: those of ended parts (<paramref name="ended"/>), or every one, each
    /// running one stopped first; those of one run (or a game's copies) where <paramref name="run"/> names it.</summary>
    private void EndPartRuns(bool ended, string? run = null)
    {
        foreach (PartRun part in partRuns.Where(p => (!ended || !p.IsRunning && !KeptForSteps(p)) && (run is null || p.Run == run)).ToList())
        {
            // One over the Run window's console that ended may be another program's now, which is not its to stop.
            if (part.IsRunning)
            {
                part.Stop();
            }
            partRuns.Remove(part);
            part.Dispose();
        }
        parts.Views.RunWindow.ShowParts(partRuns);
    }

    /// <summary>Ends the parts a run of several parts runs in tabs of the Run window, and what runs <paramref name="beside"/>
    /// others there unless it says not, done once each has ended.</summary>
    private Task EndPartRunsAsync(string? run = null, Func<Words>? says = null, bool beside = true)
    {
        List<PartRun> ending = [.. partRuns.Where(p => (run is null || p.Run == run) && (beside || p.Beside is null) && p is { IsRunning: true, IsMain: false })];
        foreach (PartRun part in ending)
        {
            part.Stop(says);
        }
        return Task.WhenAll(ending.Select(p => p.Ended));
    }

    /// <summary>A part of a run of several parts restarted alone in its tab, the others running on: ended, then started again as
    /// worked out now (a .NET project built again first, under Hot Reload as Settings says), its console saying why where it
    /// cannot. True once it runs again.</summary>
    public async Task<bool> RestartPartAsync(PartRun part)
    {
        UiThread.Check();
        if (Untrusted() is { } untrusted)
        {
            part.Console.Say(untrusted, error: true);
            return false;
        }
        if (part.Beside is { } alone)
        {
            return await RerunBesideAsync(session.Configurations.All.FirstOrDefault(c => c.Name == part.Run) ?? alone) is null;
        }
        if (parts.Work.Begin(AppActions.RunProgram, LaunchWords.Restarting(part.Name)) is not { } work)
        {
            part.Console.Say(parts.Work.Busy(AppActions.RunProgram), error: true);
            return false;
        }
        using (work)
        using (BackgroundWork.Scope())
        {
            // A Compose part comes up again as it last came, its .NET services debugged where they were; a game's copy as it ran.
            RunStart how = session.ContainerRun is { } last && last.Name == part.Name ? last.How : RunStart.Run;
            bool hotReloaded = session.Debug.Running.Any(r => r.Name == part.Name);
            if (part.IsRunning)
            {
                Task ended = part.Ended;
                if (!await EndsAsync(part.Run, work, Stopped, part))
                {
                    return false;
                }

                Task Stopped(Func<Words> says)
                {
                    part.Stop(says);
                    return ended;
                }
            }
            part.Console.Clear();
            Words? refused;
            if (part.Step is { } step)
            {
                (_, refused, _) = await StartAloneAsync(step.Configuration, part, part.Run, work);
            }
            else if (part.IsContainers)
            {
                refused = await StartContainersPartAsync(part, work, how);
            }
            else if (part is { Copy: not null, Project: { } game })
            {
                refused = await RestartCopyAsync(part, game, hotReloaded, work);
            }
            else if (part.Project is { } configuration)
            {
                part.Telemetry?.Dashboard?.Dispose();
                part.Telemetry = null;
                parts.Views.RunWindow.Follow();
                // What it collects may have been changed since, as its Telemetry page offers, while the other parts run on.
                if (session.Configurations.ProjectOf(part.Part).Configuration is { } current && current.Name == configuration.Name)
                {
                    configuration = configuration with { Telemetry = current.Telemetry, Environment = current.Environment };
                }
                BuiltEdits? edits = null;
                bool hotReload = parts.Settings().HotReload && configuration.NamesNoOtherProgram(session.Projects) && !configuration.OnNetFramework(session.Projects);
                (LaunchPlan? plan, Words? problem, _) = await PrepareAsync(configuration, null, work, reading: hotReload ? () =>
                {
                    edits?.Dispose();
                    edits = session.Debug.Building(hotReload: true);
                } : null, collects: true, restarting: part);
                RunDashboard? dashboard = plan?.Dashboard;
                try
                {
                    refused = plan is null ? problem : await RunProjectInTabAsync(part, plan, hotReload && !plan.Functions, work, Take(ref edits));
                    if (refused is null)
                    {
                        Keep(Take(ref dashboard), part.Ended, () => part.WasStopped, said => parts.Say(said));
                    }
                }
                finally
                {
                    dashboard?.Dispose();
                    edits?.Dispose();
                }
            }
            else
            {
                (ProcessStartInfo? start, _, Words? problem) = await PartStartAsync(part.Part, work);
                refused = start is null ? problem : await part.StartAsync(start, part.Part.Environment);
            }
            if (refused is not null)
            {
                part.Console.Say(LaunchWords.PartNotRestarted(part.Name, refused), error: true);
                part.Set(PartState.Ended);
                return false;
            }
            part.Set(PartState.Running);
            RunningChanged?.Invoke(this, EventArgs.Empty);
            parts.Say(LaunchWords.RestartedPart(part.Copy is null ? "part" : "copy", part.Name, part.Run), StatusPlace.Window(parts.Dock, ToolWindowIds.Run));
            return true;
        }
    }

    /// <summary>A Compose part's tab, over the Run window's own console, where the folder's container run follows its log.</summary>
    private PartRun ContainersPart(string name, string run, int place, RunPart part) => PartRun.OfContainers(name, run, place, part, parts.Views.Run, session.Runner,
        () => session.ContainerRun is { IsStopped: false } containers && containers.Name == name, () => IdeErrors.Observe(session.StopContainersAsync()));

    /// <summary>Brings a Compose part's services up as the folder's container run, as its compose files' own configuration
    /// runs (or debugs, as <paramref name="how"/> says) them, the person's choices for it kept, its services those the part
    /// names, every one where it names none: null once they are up, healthy where they check, else why not. Debugged, a part
    /// starting no .NET service runs, as every part of a run's Debug but its .NET programs does.</summary>
    private async Task<Words?> StartContainersPartAsync(PartRun part, Working work, RunStart how)
    {
        RunConfiguration composed = session.Configurations.All.FirstOrDefault(c => c.Kind == RunKind.Compose && RunConfiguration.SameFiles(c.ComposeFiles, part.Part.ComposeFiles)) is { } own
            ? own.Copied() with { Name = part.Name }
            : new RunConfiguration { Name = part.Name, Kind = RunKind.Compose, ComposeFiles = [.. part.Part.ComposeFiles] };
        if (part.Part.Services.Count > 0)
        {
            composed = composed with { Services = [.. part.Part.Services] };
        }
        // The Run window's console is one program's: a plain one there runs on, named, as a container run's start leaves it.
        if (RunsInConsole && session.ContainerRun is not { IsStopped: false })
        {
            return AlreadyRunning();
        }
        part.Set(PartState.Starting);
        Words? refused = await RunContainersAsync(composed, work, how, debugsOrRuns: true);
        part.Set(refused is null ? PartState.Running : PartState.Ended);
        return refused;
    }

    /// <summary>A project's plan as a part of a run starts it, again too: under the part's own name, its environment over the
    /// project's before anything reads where its telemetry goes.</summary>
    private static LaunchPlan Placed(LaunchPlan plan, RunPart part, string name, string run, int place)
    {
        Dictionary<string, string> environment = new(plan.Environment);
        foreach ((string variable, string value) in part.Environment)
        {
            environment[variable] = value;
        }
        return plan with
        {
            Name = name,
            Copy = new GameCopy(run, place),
            Environment = environment,
            BrowserUrl = part.Browser.Length > 0 ? part.Browser : plan.BrowserUrl,
        };
    }

    /// <summary>Runs a .NET project of a run of several parts in its tab of the Run window, the browser opened where its
    /// configuration says once it listens; with <paramref name="reloaded"/>, held at its runtime's start and attached to quietly
    /// for Hot Reload with <paramref name="edits"/>, which it takes. Null once it runs, else why not.</summary>
    private async Task<Words?> RunProjectInTabAsync(PartRun tab, LaunchPlan plan, bool reloaded, Working work, BuiltEdits? edits)
    {
        if (plan.WhyNot("run") is { } why)
        {
            edits?.Dispose();
            return why;
        }
        return await StartInTabAsync(tab, plan, reloaded, work, edits, () => parts.OpenBrowser(plan, tab.Ended));
    }

    /// <summary>Runs one project of a multi-project configuration in a tab of the Terminal window of its own, where its own
    /// configuration runs in the terminal, the browser opened where its configuration says once it listens; with
    /// <paramref name="reloaded"/>, held at its runtime's start and attached to quietly for Hot Reload with
    /// <paramref name="edits"/>, which it takes. Null once it runs, else why not.</summary>
    private async Task<Words?> RunProjectAsync(RunConfiguration profile, RunConfiguration configuration, LaunchPlan plan, int place, bool reloaded, Working work,
        BuiltEdits? edits, List<INamedRun> started)
    {
        if (plan.WhyNot("run") is { } why)
        {
            edits?.Dispose();
            return why;
        }
        ProcessStartInfo start = StartOf(plan, held: reloaded);
        TerminalRun run;
        try
        {
            run = await parts.InTerminal(plan.Name, start);
        }
        catch (LaunchException failed)
        {
            edits?.Dispose();
            return failed.Why;
        }
        run.Plan = plan;
        run.StartedBy = Mcp.AgentCall.Current?.Connection;
        copyRuns.Add((profile.Name, place, run));
        profileRuns[run] = (profile, configuration, place);
        ProjectSession its = session;
        its.PartsInTerminal.Add(run);
        started.Add(run);
        IdeErrors.Observe(ProjectEnded());
        RunningChanged?.Invoke(this, EventArgs.Empty);
        parts.OpenBrowser(plan, run.Ended);
        if (!reloaded)
        {
            edits?.Dispose();
            return null;
        }
        await AttachForHotReloadAsync(plan.Name, run.Debuggee, null, work, edits, LaunchWords.RunningReloaded(plan.Name),
            started: plan);
        return null;

        async Task ProjectEnded()
        {
            await run.Ended;
            copyRuns.RemoveAll(c => c.Run == run);
            profileRuns.Remove(run);
            its.PartsInTerminal.Remove(run);
            RunningChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Hot Reload's restart of one project a multi-project configuration runs with it, for an edit it cannot apply:
    /// ended, its project built again, and started in its tab's place, held and attached to again, the others running on.
    /// True once it runs again; false for a program no such configuration runs.</summary>
    private async Task<bool> RestartProfileRunAsync(TerminalRun running)
    {
        if (!profileRuns.TryGetValue(running, out (RunConfiguration Profile, RunConfiguration Project, int Place) its)
            || parts.Work.Begin(AppActions.RunProgram, LaunchWords.RestartingToApplyGoing(running.Name)) is not { } work)
        {
            return false;
        }
        using (work)
        using (BackgroundWork.Scope())
        {
            parts.Say(LaunchWords.RestartingToApply(running.Name));
            if (!await EndsAsync(its.Profile.Name, work, Stopped))
            {
                return false;
            }
            BuiltEdits? edits = null;
            (LaunchPlan? plan, Words? problem, _) = await PrepareAsync(its.Project, null, work, reading: () =>
            {
                edits?.Dispose();
                edits = session.Debug.Building(hotReload: true);
            }, collects: true);
            if (plan is null)
            {
                edits?.Dispose();
                parts.Say(LaunchWords.CouldNotRestart(running.Name, problem!));
                return false;
            }
            List<INamedRun> again = [];
            bool restarted = await RunProjectAsync(its.Profile, its.Project, plan with { Name = running.Name, Copy = new GameCopy(its.Profile.Name, its.Place) }, its.Place, reloaded: true,
                work, Take(ref edits), again) is null;
            if (restarted)
            {
                INamedRun run = again[0];
                Keep(plan.Dashboard, run.Ended, () => run.WasStopped, said => parts.Say(said));
            }
            else
            {
                plan.Dashboard?.Dispose();
            }
            if (restarted && profileStarts.TryGetValue(its.Profile.Name, out (IReadOnlyList<string> Debugged, IReadOnlyList<INamedRun> Ran, IReadOnlyList<Words> Notes) last))
            {
                profileStarts[its.Profile.Name] = (last.Debugged, [.. last.Ran.Select(r => r == running ? again[0] : r)], last.Notes);
            }
            return restarted;

            Task Stopped(Func<Words> says)
            {
                running.Stop(says);
                return running.Ended;
            }
        }
    }

    /// <summary>What a multi-project configuration's last start started: its programs debugged, by their Debug tabs' names,
    /// those run, each in its tab of the Terminal window (ended since or not), in the order they started, and what those
    /// run said of their start.</summary>
    public (IReadOnlyList<string> Debugged, IReadOnlyList<INamedRun> Ran, IReadOnlyList<Words> Notes) ProjectsOf(string name) =>
        profileStarts.TryGetValue(name, out (IReadOnlyList<string> Debugged, IReadOnlyList<INamedRun> Ran, IReadOnlyList<Words> Notes) started)
            ? ([.. started.Debugged], [.. started.Ran], [.. started.Notes]) : ([], [], []);

    /// <summary>Ends what a multi-project configuration's last start runs and debugs, done once each has ended.</summary>
    private Task EndProjectsAsync(string name, Func<Words> says) =>
        Task.WhenAll([EndCopyRunsAsync(name, says), EndPartRunsAsync(name, says), .. session.Debug.CopiesOf(name).Select(c => session.Debug.StopAsync(c.Tab, now: false, says))]);

    /// <summary>Hot Reload's restart of one project a multi-project configuration debugs, for an edit it cannot apply: its
    /// session stopped, its project built again, and it launched in its tab's place among the others, which debug on. Null once
    /// its session is open, else why not.</summary>
    private async Task<Words?> RestartProfileTabAsync(string name, RunConfiguration profile, RunConfiguration configuration, int place)
    {
        if (parts.Work.Begin(AppActions.Debug, LaunchWords.Restarting(name)) is not { } work)
        {
            return parts.Work.Busy(AppActions.Debug);
        }
        using (work)
        using (BackgroundWork.Scope())
        {
            if (!await EndsAsync(profile.Name, work, says => session.Debug.StopAsync(name, says)))
            {
                return StoppedRestarting(name);
            }
            BuiltEdits? edits = null;
            try
            {
                (LaunchPlan? plan, Words? problem, _) = await PrepareAsync(configuration, null, work, reading: () =>
                {
                    edits?.Dispose();
                    edits = session.Debug.Building(session.Debug.HotReloadOn());
                }, collects: true);
                if (plan is null)
                {
                    return problem;
                }
                profileTabs[name] = (profile, configuration, place);
                Words? refused = await LaunchDebuggedAsync(configuration, plan with { Name = name, Copy = new GameCopy(profile.Name, place) }, work, Take(ref edits), copies: profile.Name);
                if (refused is null && session.Debug.Tabs.FirstOrDefault(t => t.Name == name && t.Plan?.Dashboard == plan.Dashboard) is { } tab)
                {
                    Keep(plan.Dashboard, DebugEnded(session.Debug.SessionNamed(name)), () => tab.Session?.EndedAsAsked == true, said => tab.Console.Say(said));
                }
                else
                {
                    plan.Dashboard?.Dispose();
                }
                return refused;
            }
            finally
            {
                edits?.Dispose();
            }
        }
    }
}
