using System.Net.Sockets;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>The sources of exactly one start in the Run window. Its runtime and metric endpoint end with the program.
/// A dashboard kept after a natural exit also keeps the last exported readings until Stop.</summary>
internal sealed class RunTelemetry : IDisposable
{
    private readonly bool local;

    private RunTelemetry(LaunchPlan plan, bool local, bool watched)
    {
        Name = plan.Name;
        Project = plan.Project;
        Dashboard = plan.Dashboard;
        Problem = plan.TelemetryProblem;
        this.local = local;
        Watched = watched ? plan.ProgramName : null;
    }

    public string Name { get; }
    public string? Project { get; }
    public RunDashboard? Dashboard { get; }
    public Words? Problem { get; }
    public int? Process { get; private set; }
    public string? Watched { get; }
    public ExportedMetrics? Exports { get; private set; }
    public Words? MetricsProblem { get; private set; }
    public bool Available => Process is not null || Dashboard?.Telemetry is not null;

    public static RunTelemetry? Prepare(LaunchPlan plan, Dictionary<string, string> variables, bool watched = false)
    {
        bool local = plan is { Built: not null, Godot: null, Functions: false, Device: null, MacCatalyst: null, Package: null }
            && (plan.ByAppHost || plan.Leading > 0 && plan.Arguments.Contains(plan.Built))
            && (plan.RunsOn is null || !FrameworkNames.IsNetFramework(plan.RunsOn));
        if (!local && plan.Dashboard is null)
        {
            return null;
        }
        RunTelemetry run = new(plan, local, watched);
        if (local && plan.OtlpMetrics)
        {
            IReadOnlyDictionary<string, string> own = OtlpEnvironment.Effective(variables);
            if (OtlpEnvironment.KeepsMetrics(own, plan.Dashboard?.Sent.Contains("metrics") == true) is { } kept)
            {
                run.MetricsProblem = TelemetryWords.MetricsKept(kept);
            }
            else
            {
                try
                {
                    run.Exports = new ExportedMetrics(variables, own);
                }
                catch (SocketException failed)
                {
                    run.MetricsProblem = TelemetryWords.MetricsListenerFailed(RefusedException.Of(failed));
                }
            }
        }
        return run;
    }

    /// <summary>Called only once the program has started. A late exit can only close its own listener.</summary>
    public void Started(int? process, Task ended, Action changed)
    {
        Process = local ? process : null;
        changed();
        IdeErrors.Observe(EndedAsync());

        async Task EndedAsync()
        {
            await ended.Ended();
            Process = null;
            if (Dashboard is { IsStopped: false } dashboard && Exports?.Finish() == true)
            {
                dashboard.Stopped += OnStopped;
            }
            else
            {
                Dispose();
            }
            changed();
        }
    }

    private void OnStopped(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        Dashboard?.Stopped -= OnStopped;
        Process = null;
        Exports?.Dispose();
        Exports = null;
    }
}
