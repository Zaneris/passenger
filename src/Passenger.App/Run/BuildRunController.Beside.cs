using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A shell command or a package's script runs beside whatever else does (#3776, #3809): in a console of its own in the
/// Run window, or a tab more of the Terminal window where it uses one, with its own Stop and Rerun. The Run window's own
/// console stays an app's: either is started while the other runs, and each is a tab while both are there.</summary>
public sealed partial class BuildRunController
{
    /// <summary>Whether a configuration runs in a console of its own, never the Run window's: a shell command or a script.</summary>
    private static bool RunsBeside(RunConfiguration chosen) => chosen.IsShell || chosen.IsScript;

    /// <summary>The shell command or script Run last started, running or not, while nothing it started since has the Run
    /// window's console or the terminal: what an agent's output reads.</summary>
    public INamedRun? LastBeside { get; private set; }

    /// <summary>The tab of a configuration run beside others, running or not; null for none.</summary>
    private PartRun? BesideTab(string configuration) => partRuns.FindLast(p => p.Beside is not null && p.Run == configuration);

    /// <summary>The program Profile started that writes to the Run window's console, while it runs; null for none.</summary>
    private Profiling.ProfiledProgram? ProfiledInConsole => session.Profiled is { Run.HasExited: false, Terminal: null } profiled ? profiled : null;

    /// <summary>The configuration whose program the Run window's console has now, Run's or Profile's; null for none.</summary>
    private string? InConsole => RunsInConsole && session.InTerminal is null ? Containers?.Plan.Name ?? ran : ProfiledInConsole?.Name;

    /// <summary>Runs a shell command or a script beside what runs; null once it runs, else why it could not, said in its tab
    /// too.</summary>
    private async Task<Words?> RunBesideAsync(RunConfiguration chosen, string? arguments, Working work)
    {
        if (Untrusted() is { } untrusted)
        {
            return untrusted;
        }
        using IDisposable held = BackgroundWork.Scope();
        bool inTerminal = chosen.Console == ConsoleKind.Terminal;
        string? others = InConsole ?? partRuns.Find(p => p.IsRunning && p.Run != chosen.Name)?.Run;
        PartRun? tab = inTerminal ? null : StartingOf(chosen.Name)?.Main;
        if (!inTerminal)
        {
            if (tab is null)
            {
                tab = TakeBesideTab(chosen, partRuns.Count + 1);
                EndRunsOver();
                partRuns.Add(tab);
                ShowBeside([tab]);
            }
            tab.StartedBy = Mcp.AgentCall.Current?.Connection;
            parts.Views.RunWindow.ShowPart(tab);
            parts.Dock.Come(ToolWindowIds.Run);
        }
        work.Say(LaunchWords.Starting(chosen.Name));
        (INamedRun? run, Words? refused, Words? running) = chosen.RunsNoShellCommand ? (null, LaunchWords.NamesNoShellCommand, null)
            : await StartAloneAsync(chosen, tab, chosen.Name, work, arguments, beside: true);
        if (run is null)
        {
            Words why = chosen.IsShell && !work.IsStopped ? LaunchWords.CannotRun(chosen.Name, refused!) : refused!;
            tab?.Console.Say(why, error: true);
            tab?.Set(PartState.Ended);
            return why;
        }
        tab?.Set(tab.IsRunning ? PartState.Running : PartState.Ended);
        (LastBeside, lastEnd) = (run, run.Ended);
        RunningChanged?.Invoke(this, EventArgs.Empty);
        Running(work, others is null ? running ?? LaunchWords.Running(chosen.Name) : LaunchWords.RunningBeside(window: inTerminal ? "terminal" : "run", copy: chosen.Name, name: others));
        IdeErrors.Observe(SaidOnceEnded());
        return null;

        async Task SaidOnceEnded()
        {
            int code = await run.Ended;
            if (!session.IsEnded)
            {
                parts.Say(Exited(chosen.Name, code), StatusPlace.Window(parts.Dock, inTerminal ? ToolWindowIds.Terminal : ToolWindowIds.Run));
                // A window that came for it alone, with nothing to read in it, goes back.
                if (partRuns is [var only] && only == tab && tab.Console is { Offered: null } console && !console.Sink.HasWritten)
                {
                    parts.Dock.Go(ToolWindowIds.Run);
                }
            }
        }
    }

    /// <summary>Rerun of a configuration run beside others, in its tab again: what runs of it ended first, asked for again
    /// ended at once, the others running on. Null once it runs again, else why not, said.</summary>
    private async Task<Words?> RerunBesideAsync(RunConfiguration chosen)
    {
        await TakeOverAsync(chosen.Name, null);
        if (!session.IsEnded && (BesideTab(chosen.Name) is { IsRunning: true } || copyRuns.Any(c => c.Configuration == chosen.Name)))
        {
            LeaveStepsOut(chosen.Name);
            bool goesOn = await ShutDownAsync(chosen.Name, AppActions.RunProgram, AppActions.Rerun, said => parts.Say(said),
                says => Task.WhenAll(EndCopyRunsAsync(chosen.Name, says), EndPartRunsAsync(chosen.Name, says)), BesideTab(chosen.Name));
            if (!goesOn && !session.IsEnded)
            {
                return Said(StoppedRestarting(chosen.Name));
            }
        }
        return session.IsEnded ? Refusals.SolutionClosed : await RunAsync(chosen, null, null, cancellation: default, scene: null);
    }

    /// <summary>The tab a configuration runs in beside others, taken out of those there where it has one, its console empty.</summary>
    private PartRun TakeBesideTab(RunConfiguration chosen, int place)
    {
        if (BesideTab(chosen.Name) is { IsRunning: false } last)
        {
            partRuns.Remove(last);
            last.Console.Clear();
            last.Set(PartState.Waiting);
            return last;
        }
        PartRun tab = new(chosen.Name, chosen.Name, place, PartOf(chosen)) { Beside = chosen };
        Follow(tab);
        return tab;
    }

    /// <summary>The Run window's console as the tab of the configuration whose program it runs, beside other tabs.</summary>
    private PartRun ConsoleTab(string configuration, int place, RunPart part) =>
        PartRun.OfMain(configuration, place, part, parts.Views.Run, session.Runner, () => RunsInConsole && session.InTerminal is null && InConsole == configuration);

    /// <summary>The Run window shows <paramref name="own"/>, a start's tabs, with those of what else runs beside others there, a
    /// run of several parts' too where it is one run beside it, and its console's own, its program <paramref name="console"/>'s
    /// or the one it runs. The tab shown stays so where it is among them.</summary>
    private void ShowBeside(IReadOnlyList<PartRun> own, string? console = null)
    {
        PartRun? was = parts.Views.RunWindow.ShownPart;
        bool beside = own.Any(p => p.Beside is not null);
        List<PartRun> shown = [.. partRuns.Where(p => own.Contains(p) || (p.IsMain ? p.IsRunning
            : beside || p is { Beside: not null, IsRunning: true } || stepped.Values.Any(r => r.Tabs.Contains(p) && r.Tabs.Exists(t => t.IsRunning))))];
        if (shown.Count > 0 && (console ?? InConsole) is { } configuration && !shown.Exists(p => p.Console == parts.Views.Run))
        {
            PartRun main = ConsoleTab(configuration, 0, PartOf(session.Configurations.All.FirstOrDefault(c => c.Name == configuration) ?? new RunConfiguration()));
            partRuns.Insert(0, main);
            shown.Insert(0, main);
            if ((console is null ? null : parts.Work.Of(AppActions.RunProgram) ?? parts.Work.Of(AppActions.Profile)) is { } starting)
            {
                main.Set(PartState.Starting);
                IdeErrors.Observe(FollowOnceStarted(starting));
            }
            else
            {
                main.Set(PartState.Running);
            }
        }
        parts.Views.RunWindow.ShowParts(shown);
        if (was is not null)
        {
            parts.Views.RunWindow.ShowPart(was);
        }

        async Task FollowOnceStarted(Working starting)
        {
            await starting.Ended;
            FollowConsoleTab(started: true);
        }
    }

    /// <summary>The tab of the Run window's console says whether its program runs, one whose start is over
    /// (<paramref name="started"/>) and that doesn't having ended; one among its steps' is followed with them.</summary>
    private void FollowConsoleTab(bool started = false)
    {
        foreach (PartRun main in partRuns.FindAll(p => p.IsMain && !KeptForSteps(p)))
        {
            if (main.IsRunning || ProfiledInConsole?.Name == main.Run)
            {
                main.Set(PartState.Running);
            }
            else if (started || main.State == PartState.Running && editorConsole != main.Run)
            {
                main.Set(PartState.Ended);
            }
        }
    }

    /// <summary>The Run window's tabs of each run of which nothing runs any more let go of, those of one that does kept
    /// whole.</summary>
    private void EndRunsOver()
    {
        foreach (string run in partRuns.Select(p => p.Run).Distinct(StringComparer.Ordinal).Where(r => !partRuns.Exists(p => p.Run == r && p.IsRunning)).ToList())
        {
            EndPartRuns(ended: true, run);
        }
    }
}
