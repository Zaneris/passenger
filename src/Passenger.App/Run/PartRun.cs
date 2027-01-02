using System.Diagnostics;
using System.Globalization;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>Where a part of a run of several parts stands, as its tab in the Run window says it.</summary>
public enum PartState
{
    /// <summary>Waiting for the part before it to be ready.</summary>
    Waiting,
    Starting,

    /// <summary>Running, and ready as far as the parts after it are concerned.</summary>
    Running,
    Ended,
}

/// <summary>A part of a run of several parts, or a copy of a game its configuration runs several of (<see cref="Copy"/>), or a
/// configuration run before or after another (<see cref="Step"/>) or beside one (<see cref="Beside"/>), in a tab of the Run window: its own console, the program running in it (a ProcessRunner of its own, which Stop and Restart
/// end and start again), what it runs and where it stands; a Compose part shows the Run window's own console, where its
/// run's log is followed (<see cref="OfContainers"/>), as a game Run started there does once a copy runs beside it
/// (<see cref="OfConsole"/>). Its tab's Rerun restarts it alone and its Stop ends it alone; the run's Stop ends every part.
/// A UI-thread object.</summary>
public sealed class PartRun : INamedRun, IDisposable
{
    public PartRun(string name, string run, int place, RunPart part)
        : this(name, run, place, part, new OutputView(runs: ConsoleRuns.RunWindow) { RerunsWhileRunning = true }, null)
    {
    }

    private PartRun(string name, string run, int place, RunPart part, OutputView console, ProcessRunner? runner)
    {
        Name = name;
        Run = run;
        Place = place;
        Part = part;
        Console = console;
        owned = runner is null;
        console.Program = name;
        Runner = runner ?? new ProcessRunner(Console, takesInput: true);
        Runner.Exited += OnExited;
    }

    /// <summary>A Compose part, whose containers' log the Run window's console follows through its runner while
    /// <paramref name="ours"/> says the folder's container run is this part's; <paramref name="stop"/> takes them down.</summary>
    public static PartRun OfContainers(string name, string run, int place, RunPart part, OutputView console, ProcessRunner runner, Func<bool> ours, Action stop) =>
        new(name, run, place, part, console, runner) { ours = ours, stopContainers = stop };

    /// <summary>The game the Run window's console runs, through its runner, while <paramref name="ours"/> says the console's
    /// program is its: shown as the first of its configuration's copies (<paramref name="copy"/>) once another runs beside it.</summary>
    public static PartRun OfConsole(string name, RunPart part, OutputView console, ProcessRunner runner, Func<bool> ours, RunConfiguration project, GameCopy copy) =>
        new(name, copy.Configuration, copy.Place, part, console, runner) { ours = ours, Project = project, Copy = copy };

    /// <summary>The program of a configuration with steps run before or after it, over the Run window's console its own start
    /// uses, while <paramref name="ours"/> says it is its (<see cref="IsMain"/>): shown among the tabs of its steps.</summary>
    public static PartRun OfMain(string name, int place, RunPart part, OutputView console, ProcessRunner runner, Func<bool> ours) =>
        new(name, name, place, part, console, runner) { ours = ours, IsMain = true };

    private readonly bool owned;
    private Func<bool> ours = () => true;
    private Action? stopContainers;
    private int? exitCode;

    private void OnExited(object? sender, int code)
    {
        exitCode = code;
        Set(PartState.Ended);
    }

    /// <summary>What its tab and the status bar call it.</summary>
    public string Name { get; }

    /// <summary>The run of several parts it is a part of, by its configuration's name.</summary>
    public string Run { get; }

    /// <summary>Its place in the run, from one.</summary>
    public int Place { get; }

    public RunPart Part { get; }

    /// <summary>For a .NET project or a game's copy, the configuration it starts as, which a restart builds and starts again.</summary>
    public RunConfiguration? Project { get; init; }

    /// <summary>For a copy of a game its configuration runs several of, which copy it is; null for a part of a run.</summary>
    public GameCopy? Copy { get; init; }

    /// <summary>Whether it is the tab of a configuration's own program beside its steps', which its own start and Stop run.</summary>
    public bool IsMain { get; private init; }

    /// <summary>For a configuration run before or after another's program, that step; null for any other.</summary>
    public RunStep? Step { get; init; }

    /// <summary>For a shell command or a package's script run as a configuration of its own, that configuration; null for any
    /// other. It runs on as another program starts in the window's console or ends there.</summary>
    public RunConfiguration? Beside { get; init; }

    /// <summary>The folder a shell command or a script last started in, where a relative path in its output is looked for first;
    /// null for any other.</summary>
    internal string? WorksIn { get; set; }

    /// <summary>What its program was last started by; null before, and for one that is no project's.</summary>
    public LaunchPlan? Plan { get; internal set; }

    public OutputView Console { get; }

    public ProcessRunner Runner { get; }

    /// <summary>What it has to show beside its console; null before its program starts, and for one with nothing.</summary>
    internal Telemetry.RunTelemetry? Telemetry { get; set; }

    /// <summary>The app it runs with Passenger's inspector in it, as last started; null for any other program.</summary>
    public LiveTree.LiveApp? App { get; set; }

    /// <summary>The agent whose call started it, by its connection; null for a person's run.</summary>
    public Mcp.AgentConnection? StartedBy { get; set; }

    public PartState State { get; private set; } = PartState.Waiting;

    /// <summary>Whether its program has run: one that ended without may never have had its turn.</summary>
    public bool HasRun { get; private set; }

    /// <summary>Where it stands changed, for its tab's words.</summary>
    public event EventHandler? StateChanged;

    public bool IsRunning => Runner.IsRunning && ours();

    public int? ProcessId => Runner.ProcessId;

    /// <summary>The end of its program last started, with its exit code; -1 for one that never started.</summary>
    public Task<int> Ended => Runner.Ended;

    public bool WasStopped => Runner.WasStopped;

    public StopWay? Stopped => Runner.Stopped;

    public void Stop(Func<Words>? says = null)
    {
        Telemetry?.Dashboard?.Dispose();
        if (stopContainers is { } down)
        {
            down();
            return;
        }
        Runner.Stop(says);
    }

    public void End()
    {
        if (stopContainers is { } down)
        {
            down();
            return;
        }
        Runner.End();
    }

    /// <summary>Whether it shows the Run window's own console, a Compose part's.</summary>
    public bool IsContainers => stopContainers is not null;

    /// <summary>Starts its program in its console, which says what is started below what the last start wrote; null once it
    /// runs, else why not.</summary>
    public async Task<Words?> StartAsync(ProcessStartInfo start, IReadOnlyDictionary<string, string>? environment)
    {
        exitCode = null;
        Set(PartState.Starting);
        Console.SetRunning(true);
        Words? refused = await Runner.StartAsync(start, environment);
        if (refused is not null)
        {
            Set(PartState.Ended);
        }
        return refused;
    }

    /// <summary>It stands as said now.</summary>
    public void Set(PartState state)
    {
        if (state == State)
        {
            return;
        }
        State = state;
        HasRun |= state == PartState.Running;
        if (state == PartState.Ended)
        {
            Console.SetRunning(false);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Its exit code once it has ended with one.</summary>
    public int? ExitCode => exitCode;

    /// <summary>Where it stands in words, as an agent reads it: its exit code once it has ended.</summary>
    public string Said => State switch
    {
        PartState.Waiting => "waiting",
        PartState.Starting => "starting",
        PartState.Running => "running",
        _ => exitCode is { } code ? string.Create(CultureInfo.InvariantCulture, $"ended {code}") : HasRun ? "ended" : "not started",
    };

    public void Dispose()
    {
        Telemetry?.Dashboard?.Dispose();
        Telemetry = null;
        Runner.Exited -= OnExited;
        if (owned)
        {
            Runner.Dispose();
        }
    }
}
