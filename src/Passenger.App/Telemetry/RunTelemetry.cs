using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>The runtime and optional dashboard of one start. A kept dashboard can outlive the process.</summary>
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
    public Words? Problem { get; }
    public int? Process { get; private set; }
    public string? Watched { get; }
    public bool Available => Process is not null || Dashboard?.Telemetry is not null;

    public static RunTelemetry? Started(LaunchPlan plan, int? process, Task ended, Action changed, bool watched = false)
    {
        bool local = plan is { Built: not null, Godot: null, Functions: false, Device: null, MacCatalyst: null, Package: null }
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
        }
        return run;

        async Task EndedAsync()
        {
            await ended.Ended();
            run.Process = null;
            changed();
        }
    }
}
