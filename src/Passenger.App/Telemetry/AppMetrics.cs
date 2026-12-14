using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>Run's two independent metric sources. Only the selected one is read, while this page is visible.</summary>
internal sealed class AppMetrics : Panel
{
    private readonly EmptyState unavailable = Configuration();
    private RunTelemetry? program;
    private ExportedMetrics? exports;
    private CancellationTokenSource? watching;
    private int? process;
    private long through;
    private bool? chosen;

    public AppMetrics()
    {
        Sources.Add(false, TelemetryWords.RuntimeInstruments, "metricsRuntime");
        Sources.Add(true, TelemetryWords.ExportedMetrics, "metricsExported");
        Sources.Chosen += (_, exported) =>
        {
            chosen = exported;
            Show();
        };
        unavailable.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.Add(Charts);
        Children.Add(unavailable);
    }

    public Segments<bool> Sources { get; } = new() { IsVisible = false };
    public MetricsPane Charts { get; } = new();
    public event EventHandler<string>? ActionRequested;

    internal static EmptyState Configuration()
    {
        EmptyState state = new();
        state.Offer(AppActions.EditConfigurations, ActionTitles.EditConfigurations);
        return state;
    }

    public void Follow(RunTelemetry? selected)
    {
        if (program != selected || process != selected?.Process || exports != (Sources.HasChoice && Sources.Choice ? selected?.Exports : null))
        {
            program = selected;
            process = selected?.Process;
            Show();
        }
    }

    private void Show()
    {
        exports?.Changed -= Read;
        exports = null;
        watching?.Cancel();
        watching?.Dispose();
        watching = null;
        Charts.Stop();
        if (program is null)
        {
            return;
        }
        Sources.Choice = chosen ?? (program.Exports is not null || program.MetricsProblem is not null);
        unavailable.IsVisible = Sources.Choice && program.Exports is null && process is not null;
        Charts.IsVisible = !unavailable.IsVisible;
        if (unavailable.IsVisible)
        {
            unavailable.Say(program.MetricsProblem ?? TelemetryWords.EnableMetrics);
        }
        else if (Sources.Choice && program.Exports is { } source)
        {
            exports = source;
            through = 0;
            exports.Changed += Read;
            Read(exports, EventArgs.Empty);
        }
        else if (program.Watched is { } child && process is int parent)
        {
            watching = new CancellationTokenSource();
            IdeErrors.Observe(WatchAsync(program.Name, parent, child, watching.Token));
        }
        else
        {
            Charts.Show(program.Name, process);
        }
    }

    private void Read(object? sender, EventArgs e)
    {
        if (exports is not null && exports == sender)
        {
            Charts.Read(exports, ref through);
        }
    }

    /// <summary>A dotnet watch start's runtime is its child, which a rebuild can replace.</summary>
    private async Task WatchAsync(string name, int parent, string child, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                int? id = await BackgroundWork.Run(() => DotnetProcesses.Under(parent).FirstOrDefault(p => p.Program.Equals(child, StringComparison.OrdinalIgnoreCase))?.Id);
                stop.ThrowIfCancellationRequested();
                Charts.Show(name, id, TelemetryWords.WaitingForMetrics(Words.Verbatim(name)));
                await Task.Delay(TimeSpan.FromSeconds(1), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }
}
