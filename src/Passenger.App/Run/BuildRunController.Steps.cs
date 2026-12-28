using System.Diagnostics;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>The configurations a configuration names to run before it starts and after it ends (<see cref="RunSteps"/>), for
/// Run, Debug and Profile alike: each in a tab of the Run window of its own beside the program's, or of the Terminal window
/// where it uses one, one once the one before it has ended. One before that fails or is stopped keeps the rest from
/// starting. Those after run once the program has ended, by itself or by a first Stop; a second Stop, a start of the
/// configuration again, or its folder's end leaves them out. A restart Hot Reload makes for an edit runs none again.</summary>
public sealed partial class BuildRunController
{
    /// <summary>One start of a configuration with steps, from the first of them to the last.</summary>
    private sealed class StepsRun(RunStep step)
    {
        public RunStep Step { get; } = step;

        /// <summary>Its steps' tabs in the Run window, and the program's own over the window's console, in the order they run.</summary>
        public List<PartRun> Tabs { get; } = [];

        public PartRun? Main { get; set; }

        /// <summary>Whether its steps before run or its program starts, or starts again by Hot Reload: other configurations' starts
        /// may be under way beside it, as Run, Debug and Profile each have one.</summary>
        public bool Starting { get; set; }

        /// <summary>Whether another start of the configuration takes its place, or nothing of it is to run on.</summary>
        public bool Over { get; set; }

        /// <summary>How often a person or an agent has pressed Stop since its program started.</summary>
        public int Stops { get; set; }

        /// <summary>A restart of its program that Hot Reload makes, which its end waits for; null for none under way.</summary>
        public Task? Restarting { get; set; }
    }

    /// <summary>The starts with steps under way, by their configurations' names.</summary>
    private readonly Dictionary<string, StepsRun> stepped = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The start with steps of a configuration that is under way, its program not yet running; null for none.</summary>
    private StepsRun? StartingOf(string configuration) => stepped.GetValueOrDefault(configuration) is { Starting: true } run ? run : null;

    /// <summary>The steps of a configuration's run in the Terminal window, while each runs, by that configuration's name.</summary>
    private readonly List<(string Configuration, TerminalRun Run)> stepsInTerminal = [];

    /// <summary>A configuration started by <paramref name="start"/> once what runs of it has ended (by <paramref name="end"/>, or
    /// as a start of any ends it, <see cref="EndRunningAsync"/>) and its steps before have run, those after following its
    /// end; its program in a tab of its own where it runs <paramref name="beside"/> others. Null once it runs, else why not.</summary>
    public async Task<Words?> WithStepsAsync(RunConfiguration chosen, Working work, string doing, Func<Task<Words?>> start, Func<Task<Words?>>? end = null,
        bool beside = false)
    {
        StepsRun? last = LeaveStepsOut(chosen.Name);
        if (await (end?.Invoke() ?? EndRunningAsync(chosen, work, doing)) is { } left)
        {
            // What runs of it runs on, its steps after too.
            last?.Over = false;
            return left;
        }
        if (await RunBeforeAsync(chosen, work, doing, beside) is { } why)
        {
            return why;
        }
        try
        {
            Words? refused = await start();
            ProgramStarted(chosen, refused);
            return refused;
        }
        finally
        {
            NotStartedAfterAll(chosen);
        }
    }

    /// <summary>The steps after of a configuration's run under way are not to run, as it is started again; that run, or null.</summary>
    private StepsRun? LeaveStepsOut(string configuration)
    {
        StepsRun? last = stepped.GetValueOrDefault(configuration);
        last?.Over = true;
        return last;
    }

    /// <summary>A start with steps left by a failure before its program ran has none more to run.</summary>
    private void NotStartedAfterAll(RunConfiguration chosen)
    {
        if (StartingOf(chosen.Name) is { } left)
        {
            Finish(left);
        }
    }

    /// <summary>Runs a configuration's steps before, in their order; null once each has ended with exit code 0, or with none,
    /// else why its start goes no further, said in the tab of the one that kept it too.</summary>
    private async Task<Words?> RunBeforeAsync(RunConfiguration chosen, Working work, string doing, bool beside = false)
    {
        startedBy[chosen.Name] = work.Id;
        if (stepped.Remove(chosen.Name, out StepsRun? last))
        {
            last.Over = true;
            await EndStepsAsync(last);
        }
        if (!chosen.HasSteps)
        {
            return null;
        }
        if (Untrusted() is { } untrusted)
        {
            return untrusted;
        }
        (RunStep? step, Words? problem) = RunSteps.Of(chosen, session.Configurations.All, session.Projects);
        if (step is null)
        {
            return LaunchWords.CannotRun(chosen.Name, problem!);
        }
        StepsRun run = stepped[chosen.Name] = new StepsRun(step) { Starting = true };
        HashSet<string> named = new(StringComparer.Ordinal) { chosen.Name };
        RunStep[] before = [.. RunStep.InOrder(step.Before)];
        RunStep[] after = [.. RunStep.InOrder(step.After)];
        foreach (RunStep each in before)
        {
            AddTab(each);
        }
        // The program's own tab where the Run window's console is its: a debugged one's is in the Debug window.
        if (doing == "run" && chosen is { Console: ConsoleKind.Internal, IsMultiple: false, PlaysInEditor: false, GodotCopies: 1 } && !session.Aspire.IsAspire(chosen))
        {
            run.Main = beside ? TakeBesideTab(chosen, run.Tabs.Count + 1) : ConsoleTab(chosen.Name, run.Tabs.Count + 1, PartOf(chosen));
            run.Tabs.Add(run.Main);
        }
        foreach (RunStep each in after)
        {
            AddTab(each);
        }
        if (run.Main is { Beside: not null })
        {
            EndRunsOver();
        }
        else
        {
            EndPartRuns(ended: true);
        }
        partRuns.AddRange(run.Tabs);
        ShowBeside(run.Tabs);
        if (run.Tabs.Count > 0)
        {
            parts.Views.RunWindow.ShowPart(run.Tabs[0]);
        }
        parts.Dock.Come(ToolWindowIds.Run);
        foreach (RunStep each in step.Before)
        {
            if (await RunStepAsync(run, each, chosen.Name, work, before: true) is { } failed)
            {
                Words said = LaunchWords.NotStartedForStep(chosen.Name, failed.Why);
                (failed.Tab?.Console ?? parts.Views.Run).Say(said, error: true);
                Finish(run);
                return session.IsEnded ? Refusals.SolutionClosed : said;
            }
        }
        return Checkpoint(work, chosen.Name) is { } stopped ? Left(stopped) : null;

        Words Left(Words why)
        {
            Finish(run);
            return why;
        }

        void AddTab(RunStep each)
        {
            if (each.Configuration.Console == ConsoleKind.Terminal)
            {
                return;
            }
            string name = RunConfiguration.UniqueName(each.Configuration.Name, named);
            named.Add(name);
            PartRun tab = new(name, chosen.Name, run.Tabs.Count + 1, PartOf(each.Configuration)) { Step = each };
            run.Tabs.Add(tab);
            Follow(tab);
        }
    }

    /// <summary>A configuration as a part, for its tab.</summary>
    private static RunPart PartOf(RunConfiguration configuration) => new(configuration.Project, ProjectLaunchAction.Start, string.Empty)
    {
        Kind = configuration.IsShell ? RunPartKind.Command : configuration.IsScript ? RunPartKind.Script : RunPartKind.Project,
    };

    /// <summary>The program of a configuration with steps started, its end then waited for, or did not, when none after runs.</summary>
    private void ProgramStarted(RunConfiguration chosen, Words? refused)
    {
        if (StartingOf(chosen.Name) is not { } run)
        {
            return;
        }
        run.Starting = false;
        if (refused is not null)
        {
            Finish(run);
            return;
        }
        if (run.Main is { } main)
        {
            // One that ended meanwhile says so already.
            main.Set(main.IsRunning ? PartState.Running : PartState.Ended);
            parts.Views.RunWindow.ShowPart(main);
        }
        IdeErrors.Observe(RunAfterAsync(run));
    }

    /// <summary>Waits for the program of a start to end, however it does, and runs its steps after, in their order, one that
    /// fails holding back none of the rest.</summary>
    private async Task RunAfterAsync(StepsRun run)
    {
        string name = run.Step.Configuration.Name;
        while (true)
        {
            Task[] ends = [.. EndsOf(name).Where(e => !e.IsCompleted)];
            if (run.Restarting is { } restarting)
            {
                await restarting;
            }
            else if (ends.Length > 0)
            {
                await Task.WhenAll(ends);
            }
            else
            {
                break;
            }
        }
        foreach (RunStep each in run.Step.After)
        {
            if (Over())
            {
                break;
            }
            // Another action's start under way has the work: this one's turn comes with its end.
            Working? work;
            while ((work = parts.Work.Begin(AppActions.RunProgram, LaunchWords.RunningStep("after", name, each.Configuration.Name))) is null && !Over())
            {
                await (parts.Work.Of(AppActions.RunProgram)?.Ended ?? Task.CompletedTask);
            }
            using (work)
            {
                if (Over() || work is null)
                {
                    break;
                }
                if (await RunStepAsync(run, each, name, work, before: false) is { } failed)
                {
                    parts.Say(failed.Why, StatusPlace.Window(parts.Dock, ToolWindowIds.Run));
                    if (failed.Stopped)
                    {
                        break;
                    }
                }
            }
        }
        if (stepped.GetValueOrDefault(name) == run)
        {
            stepped.Remove(name);
        }
        Finish(run);

        // A first Stop ends the program alone.
        bool Over() => run.Over || run.Stops > 1 || session.IsEnded;
    }

    /// <summary>The ends of what runs of a configuration by its own start: in the Run console or the terminal, a tab, the
    /// debugger, the profiler or as an AppHost's, its steps left out.</summary>
    private IEnumerable<Task> EndsOf(string name) =>
    [
        .. RunsInConsole && (Containers?.Plan.Name ?? ran) == name ? [session.RunProgram.Ended] : Array.Empty<Task>(),
        .. copyRuns.Where(c => c.Configuration == name).Select(c => (Task)c.Run.Ended),
        .. partRuns.Where(p => p.Run == name && p is { Step: null, IsMain: false, IsRunning: true }).Select(p => (Task)p.Ended),
        .. session.Debug.CopiesOf(name).Select(c => DebugEnded(c.Tab.Session)),
        .. session.Profiled is { } profiled && profiled.Name == name ? [profiled.Landed] : Array.Empty<Task>(),
        .. session.Configurations.All.FirstOrDefault(c => c.Name == name) is { Aspire: true } host
            ? session.Aspire.Apps.Where(a => !a.IsTest && PathNames.Same(a.Configuration.Project, host.Project)).Select(a => (Task)a.Runner.Ended) : [],
    ];

    /// <summary>What kept a step from coming to a good end, the tab it ran in, and whether a person or an agent stopped it.</summary>
    private sealed record StepFailed(Words Why, PartRun? Tab, bool Stopped);

    /// <summary>Runs one step with its own around it; null once each has ended with exit code 0, else what came of the first
    /// that did not.</summary>
    private async Task<StepFailed?> RunStepAsync(StepsRun run, RunStep step, string of, Working work, bool before)
    {
        foreach (RunStep each in step.Before)
        {
            if (await RunStepAsync(run, each, step.Configuration.Name, work, before: true) is { } failed)
            {
                return failed with { Why = LaunchWords.NotStartedForStep(step.Configuration.Name, failed.Why) };
            }
        }
        work.Say(LaunchWords.RunningStep(before ? "before" : "after", of, step.Configuration.Name));
        PartRun? tab = run.Tabs.FirstOrDefault(t => t.Step == step);
        StepFailed? own = await RunStepProgramAsync(run, step.Configuration, tab, of, work, before);
        foreach (RunStep each in own is { Stopped: true } || session.IsEnded ? [] : step.After)
        {
            StepFailed? after = await RunStepAsync(run, each, step.Configuration.Name, work, before: false);
            own ??= after;
        }
        return own;
    }

    private async Task<StepFailed?> RunStepProgramAsync(StepsRun run, RunConfiguration step, PartRun? tab, string of, Working work, bool before)
    {
        string when = before ? "before" : "after";
        if (tab is not null)
        {
            // The program's output stays shown as those after it run, each saying in its tab that it runs.
            ShowStep(run, tab, choose: before || run.Main is null);
        }
        (INamedRun? program, Words? refused, _) = await StartAloneAsync(step, tab, run.Step.Configuration.Name, work);
        if (program is null)
        {
            tab?.Set(PartState.Ended);
            return work.IsStopped || session.IsEnded ? new StepFailed(LaunchWords.StepStopped(when, of, step.Name), tab, Stopped: true)
                : new StepFailed(LaunchWords.StepNotStarted(when: when, of: of, step: step.Name, why: refused!), tab, Stopped: false);
        }
        tab?.Set(PartState.Running);
        RunningChanged?.Invoke(this, EventArgs.Empty);
        int code;
        // Stop asks it itself as it gives the start up, and asked twice it would be ended at once.
        using (work.Stopping.Register(() => UiThread.Post(() =>
        {
            if (program is { IsRunning: true, Stopped: null })
            {
                program.Stop();
            }
        })))
        {
            code = await program.Ended;
        }
        tab?.Set(PartState.Ended);
        return program.WasStopped || work.IsStopped || session.IsEnded ? new StepFailed(LaunchWords.StepStopped(when, of, step.Name), tab, Stopped: true)
            : code != 0 ? new StepFailed(LaunchWords.StepExited(when: when, of: of, step: step.Name, code: code.ToString(System.Globalization.CultureInfo.InvariantCulture)), tab, Stopped: false)
            : null;
    }

    /// <summary>A step's tab in sight as it begins: chosen before the program starts, beside the program's once it has ended,
    /// whose output stays shown; where another start's console has taken the Run window, that is a tab beside it.</summary>
    private void ShowStep(StepsRun run, PartRun tab, bool choose)
    {
        if (!parts.Views.RunWindow.Parts.Contains(tab))
        {
            ShowBeside([.. run.Tabs.Where(t => !t.IsMain)]);
            choose = choose || parts.Views.RunWindow.ShownPart is not { IsRunning: true };
        }
        if (choose)
        {
            parts.Views.RunWindow.ShowPart(tab);
            parts.Dock.Come(ToolWindowIds.Run);
        }
    }

    /// <summary>Starts one configuration as a step, or <paramref name="beside"/> others, in its tab of the Run window, or of the
    /// Terminal window where it uses one: a project's program built first as its own Run builds it, a script by its package
    /// manager, a shell command by its shell. The program once it runs and what a script's says of it, else why not.</summary>
    private async Task<(INamedRun? Program, Words? Refused, Words? Running)> StartAloneAsync(RunConfiguration step, PartRun? tab, string of, Working work, string? arguments = null,
        bool beside = false)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (await parts.Editors.SaveAllLandedAsync(work, work.Stopping) is { } unsaved)
        {
            return (null, unsaved, null);
        }
        ProcessStartInfo? start;
        Dictionary<string, string> environment = [];
        ShellStart? shell = null;
        Words? running = null;
        if (step.IsShell)
        {
            (shell, Words? problem) = await ShellCommands.StartAsync(step, arguments, session.Folder ?? Environment.CurrentDirectory, parts.StateFolder());
            if (shell is null)
            {
                return (null, problem, null);
            }
            start = ChildProcesses.ThePersons(ChildProcesses.TakesAsking(shell.Start), parts.Unseen);
        }
        else if (step.IsScript)
        {
            (ScriptStart? script, Words? problem) = await ScriptStartAsync(step, arguments, work);
            if (script is null)
            {
                return (null, problem, null);
            }
            running = script.Running;
            foreach (Words note in script.Notes)
            {
                tab?.Console.Say(note);
            }
            start = ChildProcesses.ThePersons(ChildProcesses.TakesAsking(script.Start), parts.Unseen);
            environment = step.Environment;
        }
        else
        {
            (LaunchPlan? plan, Words? problem, _) = await PrepareAsync(step, arguments, work);
            if (plan is null)
            {
                return (null, problem, null);
            }
            // What a start does before such a program runs is its own Run's, never a step's plain start.
            if ((plan.Godot is not null ? LaunchWords.GameStartsApart : plan.Device is not null ? LaunchWords.DeviceAppStartsApart
                : plan.MacCatalyst is not null ? LaunchWords.CatalystAppStartsApart : plan.Package is not null ? LaunchWords.PackageStartsApart : plan.WhyNot("run")) is { } apart)
            {
                return (null, apart, null);
            }
            if (tab is not null)
            {
                return await RunProjectInTabAsync(tab, plan, reloaded: false, work, null) is { } refused ? (null, refused, null) : (tab, null, null);
            }
            start = StartOf(plan, held: false);
        }
        if (work.Stopping.IsCancellationRequested)
        {
            IdeErrors.Observe(shell?.LetGoAsync(Task.CompletedTask) ?? Task.CompletedTask);
            return (null, StoppedStarting(step.Name), null);
        }
        tab?.WorksIn = start.WorkingDirectory;
        (INamedRun? program, Words? unstarted) = tab is not null
            ? await tab.StartAsync(start, environment) is { } refusedInTab ? (null, refusedInTab) : (tab, (Words?)null)
            : await AloneInTerminalAsync(step.Name, of, ChildProcesses.WithVariables(start, environment), beside);
        IdeErrors.Observe(shell?.LetGoAsync(program?.Ended ?? Task.CompletedTask) ?? Task.CompletedTask);
        return (program, unstarted, running);
    }

    /// <summary>A step, or a configuration run <paramref name="beside"/> others, in a tab of the Terminal window, which Stop ends
    /// with the configuration's other runs there.</summary>
    private async Task<(INamedRun? Program, Words? Refused)> AloneInTerminalAsync(string name, string of, ProcessStartInfo start, bool beside)
    {
        TerminalRun run;
        try
        {
            run = await parts.InTerminal(name, start);
        }
        catch (LaunchException failed)
        {
            return (null, failed.Why);
        }
        run.StartedBy = Mcp.AgentCall.Current?.Connection;
        if (beside)
        {
            copyRuns.Add((of, 0, run));
        }
        else
        {
            stepsInTerminal.Add((of, run));
        }
        IdeErrors.Observe(Ended());
        return (run, null);

        async Task Ended()
        {
            await run.Ended;
            stepsInTerminal.RemoveAll(s => s.Run == run);
            copyRuns.RemoveAll(c => c.Run == run);
            RunningChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Nothing more of a start's steps runs: those that waited say they won't.</summary>
    private void Finish(StepsRun run)
    {
        run.Starting = false;
        if (stepped.GetValueOrDefault(run.Step.Configuration.Name) == run)
        {
            stepped.Remove(run.Step.Configuration.Name);
        }
        foreach (PartRun waiting in run.Tabs.Where(t => t.State is PartState.Waiting or PartState.Starting))
        {
            waiting.Set(PartState.Ended);
        }
    }

    /// <summary>Ends the steps of a start that still run, done once each has ended.</summary>
    private static Task EndStepsAsync(StepsRun run)
    {
        PartRun[] ending = [.. run.Tabs.Where(t => t is { IsMain: false, IsRunning: true })];
        foreach (PartRun tab in ending)
        {
            tab.Stop();
        }
        return Task.WhenAll(ending.Select(t => t.Ended));
    }

    /// <summary>Ends the steps that run in the Terminal window, of one configuration's run or of every one.</summary>
    private Task EndStepsInTerminalAsync(string? configuration, Func<Words>? says)
    {
        TerminalRun[] ending = [.. stepsInTerminal.Where(s => configuration is null || s.Configuration == configuration).Select(s => s.Run)];
        foreach (TerminalRun run in ending)
        {
            run.Stop(says);
        }
        return Task.WhenAll(ending.Select(r => r.Ended));
    }

    /// <summary>Stop pressed of what runs of a configuration, or of everything where none is named: a second leaves its steps
    /// after out.</summary>
    private void SayStopped(string? configuration = null)
    {
        foreach (StepsRun run in stepped.Values.Where(r => (!r.Starting || r.Restarting is not null) && (configuration is null || r.Step.Configuration.Name == configuration)))
        {
            run.Stops++;
        }
    }

    /// <summary>A restart of a configuration's program that Hot Reload makes, for as long as it lasts: neither its end nor its
    /// start is one its steps follow.</summary>
    private RestartHold HoldSteps(string configuration) => new(this, stepped.GetValueOrDefault(configuration));

    private sealed class RestartHold : IDisposable
    {
        private readonly BuildRunController builds;
        private readonly StepsRun? run;
        private readonly TaskCompletionSource over = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public RestartHold(BuildRunController builds, StepsRun? run)
        {
            (this.builds, this.run) = (builds, run);
            if (run is not null)
            {
                run.Restarting = over.Task;
                run.Starting = true;
            }
        }

        public void Dispose()
        {
            if (run is not null)
            {
                run.Restarting = null;
                run.Starting = false;
                if (run.Main is { IsRunning: true } main)
                {
                    main.Set(PartState.Running);
                    builds.parts.Views.RunWindow.ShowPart(main);
                }
            }
            over.TrySetResult();
        }
    }

    /// <summary>Whether a tab is one a start with steps under way still needs, shown or not.</summary>
    private bool KeptForSteps(PartRun tab) => stepped.Values.Any(r => r.Tabs.Contains(tab));
}
