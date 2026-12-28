using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Telemetry;

/// <summary>A run's Telemetry beside its console, the Run and Debug windows' alike: the one <see cref="TelemetryView"/>, made
/// the first time the pane has something of a run to show. The Run window's follows a start (<see cref="Program"/>), its
/// metrics beside its records, and says why where a page has none; the Debug window's a run's records
/// (<see cref="Source"/>). Records stream and metrics are read only while their page is shown in a window.</summary>
public sealed class TelemetryPane : Panel
{
    private readonly bool forRun;
    private TelemetryView? view;
    private TelemetrySource? source;
    private RunTelemetry? program;

    /// <summary>The start whose metrics are charted, and what looks for the program dotnet watch runs for it.</summary>
    private RunTelemetry? charting;
    private CancellationTokenSource? looking;
    private EmptyState? unavailable;

    /// <summary>The pane and all it stands in, any of which docking may hide while the pane stays in the window.</summary>
    private Visual[] held = [];

    public TelemetryPane() : this(forRun: false) { }

    internal TelemetryPane(bool forRun) => this.forRun = forRun;

    /// <inheritdoc cref="MetricsPane.Paused"/>
    internal Func<int, ProfilePlace?, bool>? Paused { get; set; }

    /// <summary>The project file of the program shown, in whose code a signal is looked for; null for a program of none.</summary>
    internal string? Project { get; set; }

    /// <summary>The log, span or metric chosen, and what is asked of it.</summary>
    internal TelemetryNavigation Navigation { get; } = new();

    /// <summary>The folder open as it is read, from which the files a record names are found and named.</summary>
    internal Func<ProjectSession>? Session { get; set; }

    /// <summary>A link in a record's details clicked.</summary>
    internal event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>The program's metrics, in the Run window, once the view is made.</summary>
    public MetricsPane? Metrics => view?.MetricsPage;

    /// <summary>One of the window's actions a page offers in place of what it lacks (Edit Configurations).</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The start shown, none for null; told again as its program ends or its dashboard goes. What another start left
    /// is let go of, though the pane is hidden.</summary>
    internal RunTelemetry? Program
    {
        get => program;
        set
        {
            TelemetrySource? next = value?.Dashboard?.Telemetry;
            if (program != value || next != source)
            {
                view?.Clear();
                program = value;
                Project = value?.Project;
                source = next;
            }
            Follow();
        }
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
                view = new TelemetryView(Navigation, ofOneProgram: true)
                {
                    MetricsPage = forRun ? new MetricsPane
                    {
                        SeparateSeries = true,
                        Navigation = Navigation,
                        Paused = (process, where) => Paused?.Invoke(process, where) == true,
                    } : null,
                };
                if (Session is { } session)
                {
                    view.FollowLinks(session, () => Path.GetDirectoryName(Project));
                }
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
        held = [this, .. this.GetVisualAncestors()];
        foreach (Visual each in held)
        {
            each.PropertyChanged += OnHeldChanged;
        }
        Follow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        foreach (Visual each in held)
        {
            each.PropertyChanged -= OnHeldChanged;
        }
        held = [];
        Follow();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnHeldChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty)
        {
            Follow();
        }
    }

    /// <summary>Whether the pane is seen: in a window, neither it nor anything it stands in hidden.</summary>
    private bool Seen => held.Length > 0 && held.All(each => each.IsVisible);

    /// <summary>Reads what the page shown needs while the pane is seen, else nothing.</summary>
    private void Follow()
    {
        bool shows = Seen && (source is not null || program is not null);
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
        if (shows && !charts && program is not null && Unavailable(program, pages.Shown) is { } why)
        {
            pages.DisplayPage(Saying(why));
            pages.Watch(null, null);
            return;
        }
        pages.DisplayPage();
        pages.Watch(shows && !charts ? source : null, pages.Shown);
    }

    /// <summary>Why a page has no records, in its place, with the way to turn their collection on.</summary>
    private EmptyState Saying(Words why)
    {
        if (unavailable is null)
        {
            unavailable = new EmptyState();
            unavailable.Offer(AppActions.EditConfigurations, ActionTitles.EditConfigurations);
            unavailable.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        }
        unavailable.Say(why);
        return unavailable;
    }

    /// <summary>Why a start has no logs, or no traces, to show; null where its dashboard takes them.</summary>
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
        return dashboard.Sent.Contains(logs ? OtlpEnvironment.Logs : OtlpEnvironment.Traces) ? null : TelemetryWords.SignalElsewhere(logs ? OtelVariables.LogsEndpoint : OtelVariables.TracesEndpoint);
    }

    /// <summary>Charts a start's program, or none; the last readings of one that ended stay while they are looked at.</summary>
    private void Chart(MetricsPane metrics, RunTelemetry? selected)
    {
        if (charting != selected || selected?.Process is null)
        {
            looking?.Cancel();
            looking?.Dispose();
            looking = null;
        }
        if (charting != selected)
        {
            charting = selected;
            metrics.Stop();
            if (selected is { Untold: null, Watched: { } app, Process: int watch })
            {
                looking = new CancellationTokenSource();
                IdeErrors.Observe(ChartWatchedAsync(metrics, selected.Name, watch, app, looking.Token));
            }
        }
        if (selected?.Untold is { } why)
        {
            metrics.Show(null, null, why);
        }
        else if (selected is not null && looking is null && (selected.Process is not null || !metrics.HasCharts))
        {
            metrics.Show(selected.Name, selected.Process);
        }
    }

    /// <summary>Charts the app dotnet watch runs, found under it again each second while someone looks, as an edit it cannot
    /// apply has it start another.</summary>
    private static async Task ChartWatchedAsync(MetricsPane metrics, string name, int watch, string app, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                int? process = await BackgroundWork.Run(() => DotnetProcesses.Under(watch, app), stop);
                stop.ThrowIfCancellationRequested();
                metrics.Show(name, process, TelemetryWords.WaitingForMetrics(Words.Verbatim(name)));
                await Task.Delay(TimeSpan.FromSeconds(1), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }
}
