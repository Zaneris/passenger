using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Telemetry;

/// <summary>A run's Telemetry beside its console, the Run and Debug windows' alike: the one <see cref="TelemetryView"/>, made
/// the first time the pane has a run's records to show, streaming them only while the pane is shown in a window.</summary>
public sealed class TelemetryPane : Panel
{
    private readonly bool forRun;
    private TelemetryView? view;
    private TelemetrySource? source;
    private RunTelemetry? program;
    private RunTelemetry? charting;
    private CancellationTokenSource? watching;
    private EmptyState? unavailable;
    private Visual[] parents = [];

    public TelemetryPane() : this(forRun: false) { }

    internal TelemetryPane(bool forRun) => this.forRun = forRun;

    internal Func<int, ProfilePlace?, bool>? Paused { get; set; }
    internal string? Project { get; set; }
    internal TelemetryNavigation Navigation { get; } = new();
    internal Func<IReadOnlyList<string>>? Folders { get; set; }
    internal event EventHandler<LinkTarget>? LinkClicked;
    public MetricsPane? Metrics => view?.MetricsPage;
    public event EventHandler<string>? ActionRequested;

    /// <summary>The selected start changed, or one of its sources ended. Clear the old records even when hidden.</summary>
    internal void ForProgram(RunTelemetry? selected)
    {
        TelemetrySource? next = selected?.Dashboard?.Telemetry;
        if (program != selected || next != source)
        {
            view?.Clear();
            program = selected;
            Project = selected?.Project;
            source = next;
        }
        Follow();
    }

    /// <summary>The records shown: a run's dashboard's, or none.</summary>
    public TelemetrySource? Source
    {
        get => source;
        set
        {
            if (source != value)
            {
                source = value;
                view?.Clear();
                Follow();
            }
        }
    }

    /// <summary>Its view, made as it is first asked for.</summary>
    public TelemetryView View
    {
        get
        {
            if (view is null)
            {
                view = new TelemetryView(Navigation)
                {
                    MetricsPage = forRun ? new MetricsPane
                    {
                        SeparateSeries = true,
                        Navigation = Navigation,
                        Paused = (process, where) => Paused?.Invoke(process, where) == true,
                    } : null,
                    Folders = () => Folders?.Invoke() ?? [],
                };
                view.LinkClicked += (_, target) => LinkClicked?.Invoke(this, target);
                view.ShownChanged += (_, _) => Follow();
                Children.Add(view.Both);
                if (program is { Dashboard: null, Problem: null })
                {
                    view.ShowPage(TelemetryPage.Metrics);
                }
            }
            return view;
        }
    }

    /// <summary>Whether its view has been made.</summary>
    public bool HasView => view is not null;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Docking can hide an ancestor without detaching the tool window or changing the pane's own visibility.
        parents = [this, .. this.GetVisualAncestors()];
        foreach (Visual parent in parents)
        {
            parent.PropertyChanged += VisibilityChanged;
        }
        Follow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (Visual parent in parents)
        {
            parent.PropertyChanged -= VisibilityChanged;
        }
        parents = [];
        Follow();
        base.OnDetachedFromVisualTree(e);
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            Follow();
        }
    }

    /// <summary>Streams its source's page shown while the pane is in a window and shown, else nothing.</summary>
    private void Follow()
    {
        bool shows = parents.Length > 0 && parents.All(parent => parent.IsVisible) && (source is not null || program is not null);
        if (view is null && !shows)
        {
            return;
        }
        TelemetryView pages = View;
        bool charts = pages.Shown == TelemetryPage.Metrics;
        if (!shows)
        {
            Navigation.Select(null);
        }
        else if (!charts)
        {
            pages.SelectSource();
        }
        if (pages.MetricsPage is { } metrics)
        {
            Chart(metrics, shows && charts ? program : null);
        }
        if (shows && program is not null)
        {
            Words? reason = charts ? null : Unavailable(program, pages.Shown);
            if (reason is not null)
            {
                if (unavailable is null)
                {
                    unavailable = new EmptyState();
                    unavailable.Offer(AppActions.EditConfigurations, ActionTitles.EditConfigurations);
                    unavailable.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
                }
                unavailable.Say(reason);
                pages.DisplayPage(unavailable);
                pages.Watch(null, null);
                return;
            }
            pages.DisplayPage();
        }
        pages.Watch(shows && !charts ? source : null, pages.Shown);
    }

    private static Words? Unavailable(RunTelemetry run, TelemetryPage page)
    {
        if (run.Dashboard is not { } dashboard)
        {
            return run.Problem ?? TelemetryWords.EnableLogsAndTraces;
        }
        if (dashboard.IsStopped)
        {
            return TelemetryWords.DashboardStopped;
        }
        bool logs = page == TelemetryPage.Logs;
        return dashboard.Sent.Contains(logs ? "logs" : "traces") ? null
            : TelemetryWords.SignalElsewhere(logs ? OtelVariables.LogsEndpoint : OtelVariables.TracesEndpoint);
    }

    /// <summary>Only the visible Metrics page follows a runtime. A dashboard can remain after its program exits.</summary>
    private void Chart(MetricsPane metrics, RunTelemetry? selected)
    {
        if (charting != selected || selected?.Process is null && watching is not null)
        {
            charting = selected;
            watching?.Cancel();
            watching?.Dispose();
            watching = null;
            metrics.Stop();
            if (selected is { Watched: { } child, Process: int parent })
            {
                watching = new CancellationTokenSource();
                IdeErrors.Observe(WatchAsync(metrics, selected.Name, parent, child, watching.Token));
            }
        }
        if (selected is not null && watching is null)
        {
            metrics.Show(selected.Name, selected.Process);
        }
    }

    /// <summary>A dotnet watch start's runtime is its child, which a rebuild can replace.</summary>
    private static async Task WatchAsync(MetricsPane metrics, string name, int parent, string child, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                int? id = await BackgroundWork.Run(() => DotnetProcesses.Under(parent).FirstOrDefault(p => p.Program.Equals(child, StringComparison.OrdinalIgnoreCase))?.Id);
                stop.ThrowIfCancellationRequested();
                metrics.Show(name, id, TelemetryWords.WaitingForMetrics(Words.Verbatim(name)));
                await Task.Delay(TimeSpan.FromSeconds(1), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }
}
