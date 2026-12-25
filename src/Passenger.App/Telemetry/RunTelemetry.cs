using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>What one start of the Run window has to show beside its console: its program's runtime, whose metrics are read
/// while it runs on this machine's .NET, and the dashboard its logs and traces go to, where it has one, which can outlive
/// the program. Of the UI thread.</summary>
internal sealed class RunTelemetry
{
    private RunTelemetry(LaunchPlan plan, int? process, bool watched)
    {
        Name = plan.Name;
        Project = plan.Project;
        Dashboard = plan.Dashboard;
        Problem = plan.TelemetryProblem;
        Process = process;
        Watched = watched ? plan.ProgramName : null;
    }

    public string Name { get; }
    public string? Project { get; }
    public RunDashboard? Dashboard { get; }

    /// <summary>Why its logs and traces, asked for, are not collected; null where they are, or none asked.</summary>
    public Words? Problem { get; }

    /// <summary>Its .NET program, while it runs.</summary>
    public int? Process { get; private set; }

    /// <summary>The app dotnet watch runs for it, by its program's name, <see cref="Process"/> being dotnet watch; null for a
    /// start of its own.</summary>
    public string? Watched { get; }

    /// <summary>Why its runtime tells no metrics, where its build has it tell none; null otherwise.</summary>
    public Words? Untold { get; private set; }

    /// <summary>Whether there is anything to show beside the console.</summary>
    public bool Available => Process is not null || Dashboard?.Telemetry is not null;

    /// <summary>What a start has to show, <paramref name="changed"/> called as its program ends; null for one with neither a
    /// .NET program of this machine's nor a dashboard (a game, a device's app, a script).</summary>
    public static RunTelemetry? Started(LaunchPlan plan, int? process, Task ended, Action changed, bool watched = false)
    {
        UiThread.Check();
        bool local = plan is { Built: not null, Godot: null, Unity: null, Functions: false, Device: null, MacCatalyst: null, Package: null }
            && (plan.ByAppHost || plan.Leading > 0 && plan.Arguments.Contains(plan.Built))
            && (plan.RunsOn is null || !FrameworkNames.IsNetFramework(plan.RunsOn));
        if (!local && plan.Dashboard is null)
        {
            return null;
        }
        RunTelemetry run = new(plan, local ? process : null, watched);
        if (run.Process is not null)
        {
            IdeErrors.Observe(EndedAsync());
            IdeErrors.Observe(ReadBuildAsync());
        }
        return run;

        async Task EndedAsync()
        {
            await ended.Ended();
            run.Process = null;
            changed();
        }

        async Task ReadBuildAsync()
        {
            if (await BackgroundWork.Run(() => plan.Configured()?.Switch(RuntimeSwitches.EventSource) == false))
            {
                run.Untold = TelemetryWords.MetricsTurnedOff(plan.Name);
                changed();
            }
        }
    }
}
