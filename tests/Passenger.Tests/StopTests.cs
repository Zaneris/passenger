using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Stop lets a program shut down, as a person presses it: a .NET host stops its services and is disposed of, all it
/// writes meanwhile in its console, and exits with its own code; one that passes over the asking is ended by a second Stop,
/// or at Stop's limit, which its console says; in the Run window, in the terminal and under the debugger, at a breakpoint
/// too; and nothing but the program hears it, another child of Passenger's living on. Its programs share one build.</summary>
[Collection(ProcessAlone.Name)]
public sealed class StopTests : IClassFixture<StopTests.Orders>
{
    private readonly Orders orders;

    public StopTests(Orders orders)
    {
        this.orders = orders;
        orders.Reset();
    }

    private const string Host = "Host";
    private const string Deaf = "Deaf";
    private const string InTerminal = "Host in the terminal";
    private const string Plain = "Plain";
    private const string PlainInTerminal = "Plain in the terminal";

    /// <summary>The program's own exit code once its host has stopped.</summary>
    private const int Own = 3;

    [AvaloniaFact]
    public void Stop_lets_a_program_run_shut_down_and_ends_one_that_does_not()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a host stops its services as it is stopped, its console showing it, and nothing else hears it", () => A_host_shuts_down_in_the_Run_window(window));
            Flow.Step("a rerun starts the program again only once it has shut down", () => A_rerun_waits_for_the_program_to_shut_down(window));
            Flow.Step("a restart asked for again while the program shuts down ends it at once and starts it once", () => A_restart_asked_for_again_waits_no_longer(window));
            Flow.Step("a second Stop ends a program that passes over the first", () => A_second_Stop_ends_a_program_at_once(window));
            Flow.Step("a Stop as a rerun waits for the program ends it and starts nothing", () => A_Stop_during_a_rerun_starts_nothing(window));
            Flow.Step("a program still running at the limit is ended and its console says so", () => A_program_is_ended_at_the_limit(window));
            Flow.Step("a host in the terminal shuts down as it does in the Run window", () => A_host_shuts_down_in_the_terminal(window));
            Flow.Step("a part restarted alone is ended at once as its Rerun is pressed again, the others running on", () => A_part_is_restarted_at_once(window));
            Flow.Step("a Stop as a run's first program is attached to for Hot Reload starts none after it", () => A_Stop_as_a_part_is_attached_to_starts_no_other(window));
            Flow.Step("what runs after a program under dotnet watch has ended takes no Hot Reload from it", () => Nothing_after_a_watched_program_is_reloaded(window));
            Flow.Step("a test run's build stopped as it gets ready builds nothing", () => A_build_stopped_as_it_gets_ready_builds_nothing(window));
            Flow.Step("the parts of a run end at once as their folder closes", () => A_runs_parts_end_with_their_folder(window));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Stop_lets_a_program_debugged_shut_down_and_ends_one_that_does_not()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a host debugged stops its services as it is stopped", () => A_debugged_host_shuts_down(window, paused: false, Host));
            Flow.Step("a host held at a breakpoint goes on from it and stops at no other", () => A_debugged_host_shuts_down(window, paused: true, Host));
            Flow.Step("a host debugged in the terminal goes on from its breakpoint and shuts down there", () => A_debugged_host_shuts_down(window, paused: true, InTerminal));
            Flow.Step("a debugged program with no handler of its own ends as it is asked", () => Cases.All(
                ("running", () => A_debugged_program_that_handles_nothing_ends_as_asked(window, paused: false, Plain)),
                ("held at a breakpoint", () => A_debugged_program_that_handles_nothing_ends_as_asked(window, paused: true, Plain)),
                ("in the terminal", () => A_debugged_program_that_handles_nothing_ends_as_asked(window, paused: false, PlainInTerminal)),
                ("by the person's own Ctrl+C in the terminal", () => The_persons_own_key_ends_a_debugged_program(window))));
            Flow.Step("a debugged program that passes over the first Stop is ended by a second", () => A_second_Stop_ends_a_debugged_program(window));
            Flow.Step("a debug restart asked for again while the program shuts down ends it at once and starts it once", () => A_debug_restart_asked_for_again_waits_no_longer(window));
            Flow.Step("a Stop as a debug restart waits for the program ends it and starts nothing", () => A_Stop_during_a_debug_restart_starts_nothing(window));
            Flow.Step("another start asked for while one waits for the program takes its place, the only one", () => The_last_start_asked_for_is_the_one_that_starts(window));
            Flow.Step("a debugged program still running at the limit is ended and its console says so", () => A_debugged_program_is_ended_at_the_limit(window));
        }
        finally
        {
            window.Close();
        }
    }

    private MainWindow Open()
    {
        MainWindow window = orders.Open(null, languageServer: false);
        string project = PathNames.Canonical(orders.PathOf("Orders.csproj"));
        window.SetConfigurations(
        [
            new RunConfiguration { Name = Host, Project = project },
            new RunConfiguration { Name = Deaf, Project = project, Arguments = "deaf" },
            new RunConfiguration { Name = InTerminal, Project = project, Console = ConsoleKind.Terminal },
            new RunConfiguration { Name = Plain, Project = project, Arguments = "idle" },
            new RunConfiguration { Name = PlainInTerminal, Project = project, Arguments = "idle", Console = ConsoleKind.Terminal },
        ], Host);
        return window;
    }

    private void A_host_shuts_down_in_the_Run_window(MainWindow window)
    {
        Run(window, Host);
        using Process other = Bystander();
        try
        {
            Ui.Run(window, AppActions.Stop);
            Assert.True(window.Runner is { WasStopped: true, Stopped: StopWay.Asked }, $"Stop did not ask the program to end: {window.Runner.Stopped}");
            Assert.True(window.Runner.IsRunning && window.Builds.WhyNotStop() is null, "Stop could not be pressed again while the program shut down");
            Assert.Equal(Own, Ui.Await(window.RunEnd, "the host's end"));
            string shown = Shown(window);
            ShutDown(shown);
            Assert.Contains(ProgramStop.Stopping.Shown, shown, StringComparison.Ordinal);
            Assert.DoesNotContain(AtLimit, shown, StringComparison.Ordinal);
            Assert.True(DotnetProcesses.Runs(other), "Another of Passenger's children ended as Stop asked the program to end");
        }
        finally
        {
            ChildProcesses.Kill(other);
        }
    }

    private void A_rerun_waits_for_the_program_to_shut_down(MainWindow window)
    {
        Run(window, Host);
        File.Delete(orders.Settled);
        int first = window.Runner.ProcessId ?? 0;
        Task again = window.Builds.RerunAsync();
        Assert.Contains(Restarting(ActionTitles.Rerun), Shown(window), StringComparison.Ordinal);
        Ui.WaitFor(() => window.Runner.IsRunning && window.Runner.ProcessId is int id && id != first && Shown(window).Contains(Orders.Up, StringComparison.Ordinal),
            () => $"the host to run again: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        Assert.True(File.Exists(orders.Settled), "Rerun started the program again before its services had stopped");
        Ui.Await(again, "the rerun");
        Ui.Run(window, AppActions.Stop);
        Assert.Equal(Own, Ui.Await(window.RunEnd, "the host's end"));
    }

    private void A_restart_asked_for_again_waits_no_longer(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromMinutes(30));
        Run(window, Deaf);
        foreach ((string first, string second, Words title) in ((string, string, Words)[])
        [
            (AppActions.Rerun, AppActions.Rerun, ActionTitles.Rerun),
            (AppActions.RunProgram, AppActions.RunProgram, ActionTitles.RunProgram),
            (AppActions.RunWindowRerun, AppActions.RunWindowRerun, ActionTitles.Rerun),
            (AppActions.RunProgram, AppActions.Rerun, ActionTitles.RunProgram),
        ])
        {
            int starts = orders.Starts;
            Ask(window, first);
            Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), $"{first} to ask the program to end", TimeSpan.FromMinutes(1));
            SaysItStartsAgain(window, title, Shown(window));
            Ask(window, second);
            Ui.WaitFor(() => orders.Starts > starts && window.Runner.IsRunning && Shown(window).Contains(Orders.Up, StringComparison.Ordinal),
                () => $"the program to run again as {second} was asked for after {first}: {Ui.Said(window)}\n{Shown(window)}", TimeSpan.FromMinutes(2));
            Ui.Settle();
            Assert.True(orders.Starts == starts + 1, $"{first}, then {second}, started the program {orders.Starts - starts} times");
        }
        Ui.Run(window, AppActions.Stop);
        Ui.Run(window, AppActions.Stop);
        Ui.Await(window.RunEnd, "the program's end");
    }

    private void A_part_is_restarted_at_once(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromMinutes(30));
        PartRun[] parts = StartParts(window);
        PartRun shown = window.BottomPanel.RunWindow.ShownPart ?? throw new Xunit.Sdk.XunitException("The Run window shows no part of the run");
        PartRun other = parts.Single(p => p != shown);
        (int? first, int? beside, int starts) = (shown.ProcessId, other.ProcessId, orders.Starts);
        Ask(window, AppActions.RunWindowRerun);
        Ui.PumpUntil(() => Text(shown).Contains(Orders.Asked, StringComparison.Ordinal), "the part to be asked to end", TimeSpan.FromMinutes(1));
        SaysItStartsAgain(window, ActionTitles.Rerun, Text(shown));
        Ask(window, AppActions.RunWindowRerun);
        Ui.WaitFor(() => shown.IsRunning && shown.ProcessId != first && Text(shown).Contains(Orders.Up, StringComparison.Ordinal), () => $"the part to run again:\n{Text(shown)}", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(orders.Starts == starts + 1, $"The part was started {orders.Starts - starts} times");
        Assert.True(other.IsRunning && other.ProcessId == beside, "The run's other part did not run on");
    }

    private void A_debug_restart_asked_for_again_waits_no_longer(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromMinutes(30));
        DebugDeaf(window);
        foreach ((string? first, string second, Words title) in ((string?, string, Words)[])
        [
            (AppActions.Rerun, AppActions.Rerun, ActionTitles.Rerun),
            (AppActions.Debug, AppActions.Debug, ActionTitles.Debug),
            // Hot Reload's own, for an edit it cannot apply.
            (null, AppActions.Rerun, ActionTitles.Rerun),
        ])
        {
            int starts = orders.Starts;
            DebugSession session = window.Debugger.SessionNamed(Deaf)!;
            if (first is null)
            {
                IdeErrors.Observe(window.Builds.RestartDebugAsync(Deaf));
            }
            else
            {
                Ask(window, first);
            }
            Ui.PumpUntil(() => Debugged(window, session).Contains(Orders.Asked, StringComparison.Ordinal), "the restart to ask the program to end", TimeSpan.FromMinutes(1));
            SaysItStartsAgain(window, title, Debugged(window, session));
            Ask(window, second);
            Ui.WaitFor(() => window.Debugger.SessionNamed(Deaf) is { State: DebugState.Running } again && again != session && Debugged(window, again).Contains(Orders.Up, StringComparison.Ordinal),
                () => $"the program to be debugged again as {second} was asked for after {first ?? "Hot Reload's restart"}: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Ui.Settle();
            Assert.True(orders.Starts == starts + 1, $"{first ?? "Hot Reload's restart"}, then {second}, started the program {orders.Starts - starts} times");
        }
    }

    private void A_Stop_during_a_debug_restart_starts_nothing(MainWindow window)
    {
        DebugSession session = window.Debugger.SessionNamed(Deaf) ?? throw new Xunit.Sdk.XunitException("The step before left no program debugged");
        int starts = orders.Starts;
        Ask(window, AppActions.Debug);
        Ui.PumpUntil(() => Debugged(window, session).Contains(Orders.Asked, StringComparison.Ordinal), "the restart to ask the program to end", TimeSpan.FromMinutes(1));
        Ask(window, AppActions.Stop);
        Ui.WaitFor(() => session.State == DebugState.Ended, "the program to end once Stop was pressed");
        Ui.Settle();
        Assert.True(!window.Debugger.IsDebugging && orders.Starts == starts, "The restart debugged the program again though Stop was pressed");
    }

    /// <summary>Rerun then Debug ends debugged, Debug then Run without the debugger, and Run then the Run window's own Stop
    /// starts nothing: each time the program is ended at once and started once at most.</summary>
    private void The_last_start_asked_for_is_the_one_that_starts(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromMinutes(30));
        Run(window, Deaf);
        int starts = orders.Starts;
        Ask(window, AppActions.Rerun);
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "Rerun to ask the program to end", TimeSpan.FromMinutes(1));
        Ask(window, AppActions.Debug);
        Ui.WaitFor(() => window.Debugger.SessionNamed(Deaf) is { State: DebugState.Running } up && Debugged(window, up).Contains(Orders.Up, StringComparison.Ordinal),
            () => $"the program to be debugged in Rerun's place: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(!window.Runner.IsRunning && orders.Starts == starts + 1, $"Rerun, then Debug, started the program {orders.Starts - starts} times");

        DebugSession session = window.Debugger.SessionNamed(Deaf)!;
        Ask(window, AppActions.Debug);
        Ui.PumpUntil(() => Debugged(window, session).Contains(Orders.Asked, StringComparison.Ordinal), "Debug to ask the program to end", TimeSpan.FromMinutes(1));
        Ask(window, AppActions.RunProgram);
        Ui.WaitFor(() => window.Runner.IsRunning && Shown(window).Contains(Orders.Up, StringComparison.Ordinal), () => $"the program to run in Debug's place: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(!window.Debugger.IsDebugging && orders.Starts == starts + 2, $"Debug, then Run, started the program {orders.Starts - starts - 1} times");

        Ask(window, AppActions.RunProgram);
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "Run to ask the program to end", TimeSpan.FromMinutes(1));
        Ask(window, AppActions.RunWindowStop);
        Ui.WaitFor(() => !window.Runner.IsRunning && window.Actions.Work.Of(AppActions.RunProgram) is null, "the Run window's Stop to end the program");
        Assert.True(orders.Starts == starts + 2, "Run started the program again though the Run window's Stop was pressed");
    }

    /// <summary>An action asked for where the window has the keys, what it starts not waited for.</summary>
    private static void Ask(MainWindow window, string action)
    {
        Words? why = window.RunAsChosen(action);
        Assert.True(why is null, $"{action} was refused: {why?.English}");
    }

    /// <summary>A program shutting down to start again: its console and the status bar say so, naming the action that does it
    /// at once, and nothing of Stop's.</summary>
    private static void SaysItStartsAgain(MainWindow window, Words title, string console)
    {
        Assert.Contains(Restarting(title), console, StringComparison.Ordinal);
        Assert.DoesNotContain(ProgramStop.Stopping.Shown, console, StringComparison.Ordinal);
        Assert.Contains(Restarting(title), Ui.Said(window), StringComparison.Ordinal);
    }

    private static string Restarting(Words title) => LaunchWords.ShuttingDownToRestart(title).Shown;

    private void A_second_Stop_ends_a_program_at_once(MainWindow window)
    {
        Run(window, Deaf);
        Ui.Run(window, AppActions.Stop);
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "the program to be asked to end", TimeSpan.FromMinutes(1));
        Assert.True(window.Runner is { IsRunning: true, Stopped: StopWay.Asked }, "A program that passed over the asking was ended by it");
        Ui.Run(window, AppActions.Stop);
        int code = Ui.Await(window.RunEnd, "the program's end once Stop was pressed again");
        Assert.True(window.Runner.Stopped == StopWay.Ended && code != 0, $"The second Stop did not end the program ({window.Runner.Stopped}, {ExitCodes.Said(code)})");
        Assert.DoesNotContain(AtLimit, Shown(window), StringComparison.Ordinal);
    }

    private void A_Stop_during_a_rerun_starts_nothing(MainWindow window)
    {
        Run(window, Deaf);
        int first = window.Runner.ProcessId ?? 0;
        Task<Words?> again = window.Builds.RerunAsync();
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "the rerun to ask the program to end", TimeSpan.FromMinutes(1));
        Ui.Run(window, AppActions.Stop);
        Assert.NotNull(Ui.Await(again, "the rerun to give up"));
        Assert.True(!window.Runner.IsRunning && window.Runner.ProcessId == first, "The rerun started the program again though Stop was pressed");
    }

    private void A_program_is_ended_at_the_limit(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromSeconds(1.5));
        Run(window, Deaf);
        Ui.Run(window, AppActions.Stop);
        int code = Ui.Await(window.RunEnd, "the program's end at the limit");
        Assert.True(window.Runner.Stopped == StopWay.Overran && code != 0, $"The program was not ended at the limit ({window.Runner.Stopped}, {ExitCodes.Said(code)})");
        Assert.Contains(AtLimit, Shown(window), StringComparison.Ordinal);
    }

    private void A_host_shuts_down_in_the_terminal(MainWindow window)
    {
        Assert.True(window.SelectConfiguration(InTerminal));
        Ui.Launched(window, window.RunAsync(), "the host to start in the terminal", TimeSpan.FromMinutes(3));
        TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
        Ui.WaitFor(() => Screen(run).Contains(Orders.Up, StringComparison.Ordinal), () => $"the host to be up; its tab shows:\n{Screen(run)}", TimeSpan.FromMinutes(1));
        Ui.Run(window, AppActions.Stop);
        Assert.Equal(StopWay.Asked, run.Stopped);
        Assert.Equal(Own, Ui.Await(run.Ended, "the host's end in the terminal"));
        ShutDown(Screen(run));
    }

    private void A_runs_parts_end_with_their_folder(MainWindow window)
    {
        int[] processes = [.. window.RunParts.Select(p => p.ProcessId ?? 0)];
        Assert.Equal(2, processes.Length);
        Assert.True(window.Perform(AppActions.CloseSolution), $"The solution did not close: {window.Status}");
        Assert.Null(window.Folder);
        Assert.All(processes, process => Assert.True(Processes.Gone(process), $"A part of the run ran on once its folder closed: {Processes.Describe(process)}"));
    }

    /// <summary>A run of two programs that pass over the asking, each in a tab of its own, up.</summary>
    private PartRun[] StartParts(MainWindow window)
    {
        string command = $"\"{Dotnet.Host()}\" \"{orders.Built}\" deaf".Replace('\\', '/');
        window.Session.Configurations.SetOwnRuns([new RunConfiguration { Name = "Both", Kind = RunKind.Projects, Starts = [Part("first"), Part("second")] }]);
        Assert.True(window.SelectConfiguration("Both"));
        Ui.Launched(window, window.RunAsync(), "the run's parts to start", TimeSpan.FromMinutes(1));
        PartRun[] parts = [.. window.RunParts];
        Assert.Equal(["first", "second"], parts.Select(p => p.Name));
        Ui.WaitFor(() => parts.All(p => Text(p).Contains(Orders.Up, StringComparison.Ordinal)), "each part to be up", TimeSpan.FromMinutes(1));
        return parts;

        RunPart Part(string name) => new(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Command, Command = command, Name = name };
    }

    private void A_Stop_as_a_part_is_attached_to_starts_no_other(MainWindow window)
    {
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            string project = PathNames.Canonical(orders.PathOf("Orders.csproj"));
            RunPart Part(string name) => new(project, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Project, Name = name };
            window.Session.Configurations.SetOwnRuns([new RunConfiguration { Name = "Reloaded", Kind = RunKind.Projects, Starts = [Part("first"), Part("second")] }]);
            Assert.True(window.SelectConfiguration("Reloaded"));
            Task<Words?> starting = window.RunAsync();
            PartRun[] Parts() => [.. window.RunParts.Where(p => p.Run == "Reloaded")];
            Ui.PumpUntil(() => starting.IsCompleted || Parts() is [{ ProcessId: not null }, _], "the first program to start, held for its debugger", TimeSpan.FromMinutes(3));
            Assert.True(!starting.IsCompleted && Parts()[1].State == PartState.Waiting, $"The second program didn't wait for the first's attach: {Ui.Said(window)}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => starting.IsCompleted && !window.Builds.IsRunning, () => $"the run to end: {string.Join(", ", Parts().Select(p => $"{p.Name} {p.State}"))}", TimeSpan.FromMinutes(1));
            Assert.All(Parts(), part => Assert.Equal(PartState.Ended, part.State));
            Assert.False(Parts()[1].HasRun, "Stop, pressed as the first program was attached to, started the second");
        }
        finally
        {
            window.ApplySettings(window.Settings with { HotReload = false });
        }
    }

    private void Nothing_after_a_watched_program_is_reloaded(MainWindow window)
    {
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            Assert.True(window.SelectConfiguration(Host));
            Ui.Launched(window, window.RunAsync(), "the host to start under dotnet watch", TimeSpan.FromMinutes(3));
            Ui.PumpUntil(() => Shown(window).Contains(Orders.Up, StringComparison.Ordinal), "the host to be up", TimeSpan.FromMinutes(2));
            Assert.True(window.Builds.WatchesHotReload, "The host didn't run under dotnet watch");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Builds.IsRunning, "the host and dotnet watch to end", TimeSpan.FromMinutes(1));

            StartParts(window);
            Assert.True(window.Builds.IsRunning && !window.Builds.WatchesHotReload, "Commands run after a watched program ended counted as run under dotnet watch");
            Assert.NotNull(window.Actions.WhyNot(AppActions.ApplyHotReloadChanges, window.Actions.Context()));
            Ui.Run(window, AppActions.Stop);
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Builds.IsRunning, "the commands to end", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.ApplySettings(window.Settings with { HotReload = false });
        }
    }

    private void A_build_stopped_as_it_gets_ready_builds_nothing(MainWindow window)
    {
        using CancellationTokenSource stop = new();
        Task<BuildOutcome> built = window.Builds.BuildTestsAsync([PathNames.Canonical(orders.PathOf("Orders.csproj"))], stop.Token);
        Assert.True(window.Builds.IsBuilding && !window.Session.Builder.IsRunning, "The build was past getting ready as it was stopped");
        stop.Cancel();
        Assert.Equal(BuildStatus.Stopped, Ui.Await(built, "the build to end", TimeSpan.FromMinutes(2)).Status);
    }

    private void A_debugged_host_shuts_down(MainWindow window, bool paused, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        if (paused)
        {
            window.Debugger.Breakpoints.Toggle(orders.Program, orders.LineOf(Orders.Beat));
            window.Debugger.Breakpoints.Toggle(orders.Program, orders.LineOf(Orders.Stopping));
        }
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the host to start under the debugger", TimeSpan.FromMinutes(3));
            DebugSession session = window.Debugger.SessionNamed(configuration) ?? throw new Xunit.Sdk.XunitException($"Debug did not start the host: {Ui.Said(window)}");
            Ui.WaitFor(() => paused ? session.State == DebugState.Paused : Debugged(window, session).Contains(Orders.Up, StringComparison.Ordinal),
                () => $"the host to be {(paused ? "held at the breakpoint" : "up")}; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
            int stops = 0;
            session.StateChanged += (_, _) => stops += session.State == DebugState.Paused ? 1 : 0;
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => session.State == DebugState.Ended, () => $"the host to end; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
            Assert.True(session.ExitCode == Own, $"The host did not exit by itself: {(session.ExitCode is { } code ? ExitCodes.Said(code) : "no code")}\n{Debugged(window, session)}");
            Assert.True(stops == 0, "The program stopped at a breakpoint again as it shut down");
            Ui.WaitFor(() => Debugged(window, session).Contains(Orders.Disposed, StringComparison.Ordinal), () => $"the last the host wrote:\n{Debugged(window, session)}");
            ShutDown(Debugged(window, session));
        }
        finally
        {
            foreach (int line in window.Debugger.Breakpoints.In(orders.Program).Select(b => b.Line).ToList())
            {
                window.Debugger.Breakpoints.Toggle(orders.Program, line);
            }
        }
    }

    /// <summary>A program with no handler of Ctrl+C ends by what it is asked with, never by Stop's limit.</summary>
    private void A_debugged_program_that_handles_nothing_ends_as_asked(MainWindow window, bool paused, string configuration)
    {
        int line = orders.LineOf(Orders.Idled);
        if (paused)
        {
            window.Debugger.Breakpoints.Toggle(orders.Program, line);
        }
        try
        {
            DebugSession session = DebugUntilUp(window, configuration);
            if (paused)
            {
                Ui.WaitFor(() => session.State == DebugState.Paused, "the program to be held at the breakpoint", TimeSpan.FromMinutes(1));
            }
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => session.State == DebugState.Ended, () => $"the program to end; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
            Assert.True(session.Stopped == StopWay.Asked, $"The program did not end by being asked: {session.Stopped}\n{Debugged(window, session)}");
        }
        finally
        {
            if (paused)
            {
                window.Debugger.Breakpoints.Toggle(orders.Program, line);
            }
        }
    }

    /// <summary>Ctrl+C typed to a debugged program in the terminal, with no Stop, ends it as it would with no debugger.</summary>
    private void The_persons_own_key_ends_a_debugged_program(MainWindow window)
    {
        DebugSession session = DebugUntilUp(window, PlainInTerminal);
        if (!window.TerminalPanel.View.IsFocused)
        {
            Ui.Run(window, AppActions.ShowTerminal);
        }
        Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the program");
        Ui.Press(window, "control C");
        Ui.WaitFor(() => session.State == DebugState.Ended, () => $"the program to end by the key; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
        Assert.Null(session.Stopped);
    }

    private void A_second_Stop_ends_a_debugged_program(MainWindow window)
    {
        DebugSession session = DebugDeaf(window);
        Ui.Run(window, AppActions.Stop);
        Ui.PumpUntil(() => Debugged(window, session).Contains(Orders.Asked, StringComparison.Ordinal), "the program to be asked to end", TimeSpan.FromMinutes(1));
        Assert.True(session.State == DebugState.Running && window.Builds.WhyNotStop() is null, $"A program that passed over the asking was ended by it: {session.State}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => session.State == DebugState.Ended, "the program to end once Stop was pressed again");
        Assert.DoesNotContain(AtLimit, Debugged(window, session), StringComparison.Ordinal);
    }

    private void A_debugged_program_is_ended_at_the_limit(MainWindow window)
    {
        using IDisposable limit = Limited(TimeSpan.FromSeconds(1.5));
        DebugSession session = DebugDeaf(window);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => session.State == DebugState.Ended, "the program to end at the limit");
        Assert.Contains(AtLimit, Debugged(window, session), StringComparison.Ordinal);
    }

    private static DebugSession DebugDeaf(MainWindow window) => DebugUntilUp(window, Deaf);

    private static DebugSession DebugUntilUp(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.DebugAsync(), "the program to start under the debugger", TimeSpan.FromMinutes(3));
        DebugSession session = window.Debugger.SessionNamed(configuration) ?? throw new Xunit.Sdk.XunitException($"Debug did not start the program: {Ui.Said(window)}");
        Ui.WaitFor(() => Debugged(window, session).Contains(Orders.Up, StringComparison.Ordinal), "the program to be up", TimeSpan.FromMinutes(1));
        return session;
    }

    /// <summary>A configuration run in the Run window until it says it is up.</summary>
    private static void Run(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.RunAsync(), "the program to start", TimeSpan.FromMinutes(3));
        Ui.WaitFor(() => Shown(window).Contains(Orders.Up, StringComparison.Ordinal), () => $"the program to be up; the Run window shows:\n{Shown(window)}", TimeSpan.FromMinutes(1));
    }

    private static string Text(PartRun part) => part.Console.Document.Snapshot.ToString();

    private static string Shown(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    private static string Screen(TerminalRun run) => string.Join('\n', run.Session.Screen.Lines.Select(l => l.Text()));

    /// <summary>What a debugged program wrote: in its Debug tab's console, and in its terminal's tab where it runs in one.</summary>
    private static string Debugged(MainWindow window, DebugSession session) =>
        window.Debugger.Tabs.Single(t => t.Session == session).Console.Document.Snapshot + (session.Terminal is { } run ? "\n" + Screen(run) : string.Empty);

    /// <summary>The host shut down whole: its service stopped, then it was disposed of, in what its console shows.</summary>
    private static void ShutDown(string shown)
    {
        int settled = shown.IndexOf(Orders.SettledLine, StringComparison.Ordinal);
        Assert.True(settled >= 0 && shown.IndexOf(Orders.Disposed, settled, StringComparison.Ordinal) > settled,
            $"The host's services did not stop and dispose as it was stopped, or their lines did not reach its console:\n{shown}");
    }

    private static string AtLimit => LaunchWords.StoppedAtLimit(Durations.Words(ProgramStop.Limit)).Shown;

    /// <summary>Stop's limit made <paramref name="limit"/> while held: short, or past any wait here, so nothing but what is
    /// asked for again ends a program that passes over the asking.</summary>
    private static IDisposable Limited(TimeSpan limit)
    {
        Environment.SetEnvironmentVariable(ProgramStop.LimitVariable, limit.TotalMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new Undone(() => Environment.SetEnvironmentVariable(ProgramStop.LimitVariable, null));
    }

    private sealed class Undone(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Another child of Passenger's, up, which no Stop of the window's is for: the same program, passing nothing over.</summary>
    private Process Bystander()
    {
        ProcessStartInfo start = ChildProcesses.DotnetCommand([orders.Built, "idle"], orders.Folder);
        start.RedirectStandardOutput = true;
        Process other = ChildProcesses.Start(start);
        Assert.Equal(Orders.Up, Ui.Await(ChildProcesses.Output(other).ReadLineAsync(), "another child of Passenger's to be up"));
        return other;
    }

    /// <summary>One program: a .NET host whose service writes as it stops and as it is disposed of; with "deaf", a program
    /// that passes over Ctrl+C and Ctrl+Break, saying so; with "idle", one that does neither.</summary>
    public sealed class Orders : SharedProject
    {
        public const string Up = "orders up";
        public const string Asked = "orders asked";
        public const string SettledLine = "orders settled";
        public const string Disposed = "orders connection closed";
        public const string Beat = "beats++;";
        public const string Idled = "idled++;";
        public const string Stopping = "await Task.Delay(300, CancellationToken.None);";

        public Orders()
            : base("stop-")
        {
            TestFolders.Write(Folder, "Orders.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>")
                .Replace("</Project>", "  <ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
            TestFolders.Write(Folder, "Program.cs", $$"""
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Hosting;

                if (args is ["idle"])
                {
                    Console.WriteLine("{{Up}}");
                    for (int idled = 0; ;)
                    {
                        {{Idled}}
                        Thread.Sleep(50);
                    }
                }
                if (args is ["deaf"])
                {
                    Console.CancelKeyPress += (_, asked) =>
                    {
                        asked.Cancel = true;
                        Console.WriteLine("{{Asked}}");
                    };
                    File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "starts.txt"), "started\n");
                    Console.WriteLine("{{Up}}");
                    Thread.Sleep(Timeout.Infinite);
                }
                HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
                builder.Services.AddHostedService<Settling>();
                using (IHost host = builder.Build())
                {
                    await host.RunAsync();
                }
                return {{Own}};

                sealed class Settling : BackgroundService, IAsyncDisposable
                {
                    protected override async Task ExecuteAsync(CancellationToken stopping)
                    {
                        Console.WriteLine("{{Up}}");
                        int beats = 0;
                        while (!stopping.IsCancellationRequested)
                        {
                            {{Beat}}
                            await Task.Delay(200, CancellationToken.None);
                        }
                    }

                    public override async Task StopAsync(CancellationToken cancel)
                    {
                        await base.StopAsync(cancel);
                        {{Stopping}}
                        Console.WriteLine("{{SettledLine}}");
                        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "settled.txt"), "settled");
                    }

                    public ValueTask DisposeAsync()
                    {
                        Console.WriteLine("{{Disposed}}");
                        return ValueTask.CompletedTask;
                    }
                }

                """);
        }

        public string Program => PathNames.Canonical(PathOf("Program.cs"));

        public string Built => PathOf($"bin/Debug/{TestProjects.Framework}/Orders.dll");

        /// <summary>What its service writes beside the program once it has stopped.</summary>
        public string Settled => PathOf($"bin/Debug/{TestProjects.Framework}/settled.txt");

        /// <summary>How often the program that passes over the asking was started.</summary>
        public int Starts => File.Exists(PathOf($"bin/Debug/{TestProjects.Framework}/starts.txt")) ? File.ReadAllLines(PathOf($"bin/Debug/{TestProjects.Framework}/starts.txt")).Length : 0;

        public int LineOf(string code) => File.ReadAllLines(Program).ToList().FindIndex(line => line.Contains(code, StringComparison.Ordinal));
    }
}
