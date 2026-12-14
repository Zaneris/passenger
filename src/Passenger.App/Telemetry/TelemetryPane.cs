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
    private AppMetrics? metrics;
    private EmptyState? unavailable;
    private Visual[] parents = [];

    public TelemetryPane() : this(forRun: false) { }

    internal TelemetryPane(bool forRun) => this.forRun = forRun;

    internal Func<int, ProfilePlace?, bool>? Paused { get; set; }
    internal string? Project { get; set; }
    internal TelemetryNavigation Navigation { get; } = new();
    internal Func<IReadOnlyList<string>>? Folders { get; set; }
    internal event EventHandler<LinkTarget>? LinkClicked;
    public MetricsPane? Metrics => metrics?.Charts;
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
                if (forRun)
                {
                    metrics = new AppMetrics { Charts = { Paused = (process, where) => Paused?.Invoke(process, where) == true } };
                    metrics.Charts.Navigation = Navigation;
                    metrics.ActionRequested += Requested;
                }
                view = new TelemetryView(Navigation) { MetricsPage = metrics, Folders = () => Folders?.Invoke() ?? [] };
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

    private void Requested(object? sender, string action) => ActionRequested?.Invoke(this, action);

    /// <summary>Streams its source's page shown while the pane is in a window and shown, else nothing.</summary>
    private void Follow()
    {
        bool shows = parents.Length > 0 && parents.All(parent => parent.IsVisible) && (source is not null || program is not null);
        if (view is null && !shows)
        {
            return;
        }
        TelemetryView pages = View;
        Navigation.HasTraces = shows && program is not null && Unavailable(program, TelemetryPage.Traces) is null;
        bool charts = pages.Shown == TelemetryPage.Metrics;
        if (!shows)
        {
            Navigation.Select(null);
        }
        else if (!charts)
        {
            pages.SelectSource();
        }
        metrics?.Follow(shows && charts ? program : null);
        if (shows && program is not null)
        {
            Words? reason = charts ? null : Unavailable(program, pages.Shown);
            if (reason is not null)
            {
                if (unavailable is null)
                {
                    unavailable = AppMetrics.Configuration();
                    unavailable.ActionRequested += Requested;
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
}
