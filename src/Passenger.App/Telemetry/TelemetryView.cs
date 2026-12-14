using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.App.Aspire;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Telemetry;

/// <summary>The pages of a run's telemetry.</summary>
public enum TelemetryPage
{
    Logs,
    Traces,
    Metrics,
}

/// <summary>A run's structured logs and traces as its dashboard keeps them (<see cref="TelemetrySource"/>), one view for
/// every kind of run, its two pages in one place through <see cref="Both"/>. A page streams only while its host shows it
/// (<see cref="Watch"/>), every resource's or one's; a log's trace and a span's logs are a click apart.</summary>
public sealed class TelemetryView : IDisposable
{
    private readonly OutputView logDetails = new(toolbar: false);
    private readonly OutputView spanDetails = new(toolbar: false);
    private readonly TextBlock logsStatus = Said();
    private readonly TextBlock tracesStatus = Said();
    private readonly Button logTrace;
    private readonly Button spanLogs;
    private readonly Button? logSource;
    private readonly Button? spanSource;
    private readonly TelemetryNavigation? navigation;
    private TelemetrySignal? logSignal;
    private TelemetrySignal? spanSignal;
    private readonly object gate = new();
    private IReadOnlyList<AspireTrace> traces = [];

    /// <summary>The lists' items, kept by their keys through each snapshot (<see cref="RunRows.Put"/>), so a click survives one.</summary>
    private readonly ObservableCollection<RunItem<AspireStructuredLog>> logItems = [];
    private readonly ObservableCollection<RunItem<AspireTrace>> traceItems = [];
    private readonly ObservableCollection<RunItem<SpanRow>> spanItems = [];
    private CancellationTokenSource? reading;
    private (TelemetrySource Source, TelemetryPage Page, string? Resource)? watched;
    private (TelemetrySource Source, string? Resource)? shownFor;
    private Action? pending;

    /// <summary>Log batches heard and not yet listed, each with the stream it came on and the resource it is shown for,
    /// listed together as one landing.</summary>
    private readonly List<(AspireLogBatch Batch, string? Resource, CancellationToken Stream)> heardLogs = [];

    /// <summary>The logs stream whose first landing lists its logs anew: a stream read again sends what is kept from the start.</summary>
    private CancellationToken freshLogs;
    private AspireStructuredLog? reselectLog;
    private bool queued;
    private bool disposed;
    private DockPanel? both;
    private ContentControl? body;
    private Button? refresh;
    private Action<TelemetryPage>? choose;

    /// <summary>A log's trace, or a span's logs, asked for before the other page streamed them: chosen as they come.</summary>
    private (string TraceId, string? SpanId)? wantedTrace;
    private (string TraceId, string? SpanId)? wantedLogs;

    /// <summary>The pages, their two buttons (a log's trace, a span's logs) running a host's actions of those ids through
    /// <paramref name="request"/> when it gives them, else this view's own.</summary>
    public TelemetryView(string? showTrace = null, string? showLogs = null, Func<string, bool>? request = null)
        : this(null, showTrace, showLogs, request) { }

    internal TelemetryView(TelemetryNavigation? navigation, string? showTrace = null, string? showLogs = null, Func<string, bool>? request = null)
    {
        this.navigation = navigation;
        StructuredLogs = List(logItems, log => Words.Verbatim(log.ToString()), TelemetryWords.StructuredLogs);
        TraceList = List(traceItems, Said, TelemetryWords.Traces);
        SpanList = List(spanItems, span => Said(span.Span), TelemetryWords.SpanHierarchy, span => span.Depth);
        StructuredLogs.SelectionChanged += (_, _) => ShowLog();
        TraceList.SelectionChanged += (_, _) => ShowTrace();
        SpanList.SelectionChanged += (_, _) => ShowSpan();
        logTrace = PageTool(IconKeys.Locate, TelemetryWords.ShowLogTrace, showTrace, "telemetryShowTrace", ShowSelectedTrace, request);
        spanLogs = PageTool(IconKeys.DocumentText, TelemetryWords.ShowSpanLogs, showLogs, "telemetryShowLogs", ShowRelatedLogs, request);
        ToolButtons.Grey(logTrace, Refusals.NoRowChosen, TelemetryWords.ShowLogTrace);
        ToolButtons.Grey(spanLogs, Refusals.NoRowChosen, TelemetryWords.ShowSpanLogs);
        foreach (OutputView output in new[] { logDetails, spanDetails })
        {
            output.LinkClicked += (_, link) => LinkClicked?.Invoke(this, link);
            output.Links.Folders = () => Folders?.Invoke() ?? [];
        }
        if (navigation is not null)
        {
            navigation.Attach(StructuredLogs);
            navigation.Attach(SpanList);
            logSource = ToolButtons.Of(AppActions.GoToTelemetrySource, IconKeys.CompiledCode, TelemetryWords.GoToSource, _ => navigation.Open());
            spanSource = ToolButtons.Of(AppActions.GoToTelemetrySource, IconKeys.CompiledCode, TelemetryWords.GoToSource, _ => navigation.Open());
        }
        LogsPage = WithHeader(PageBar(logsStatus, logTrace, logSource), Split(StructuredLogs, logDetails));
        PaneSplit traceBody = new(new Border { Classes = { StyleClasses.Framed }, Child = TraceList }, Split(SpanList, spanDetails), "*,1,2*");
        TracesPage = WithHeader(PageBar(tracesStatus, spanLogs, spanSource), traceBody);
        Clear();
    }

    public ListBox StructuredLogs { get; }
    public ListBox TraceList { get; }
    public ListBox SpanList { get; }

    /// <summary>The structured logs listed, oldest first.</summary>
    public IReadOnlyList<AspireStructuredLog> Logs => [.. logItems.Select(item => item.Data)];

    /// <summary>The traces listed, newest first.</summary>
    public IReadOnlyList<AspireTrace> Traces => [.. traceItems.Select(item => item.Data)];

    /// <summary>The chosen trace's spans as a tree, each at its depth.</summary>
    public IReadOnlyList<SpanRow> Spans => [.. spanItems.Select(item => item.Data)];

    public AspireStructuredLog? SelectedLog => (StructuredLogs.SelectedItem as RunItem<AspireStructuredLog>)?.Data;
    public AspireTrace? SelectedTrace => (TraceList.SelectedItem as RunItem<AspireTrace>)?.Data;
    public SpanRow? SelectedSpan => (SpanList.SelectedItem as RunItem<SpanRow>)?.Data;

    /// <summary>The list item that shows a record (a log; a trace or a span by its id), whose row a click finds.</summary>
    public object? ItemOf(object record) => record switch
    {
        AspireStructuredLog log => logItems.FirstOrDefault(item => ReferenceEquals(item.Data, log))
            ?? logItems.FirstOrDefault(item => JsonElement.DeepEquals(item.Data.Data, log.Data)),
        AspireTrace trace => traceItems.FirstOrDefault(item => item.Key == trace.TraceId),
        SpanRow span => spanItems.FirstOrDefault(item => item.Key == span.Span.SpanId),
        _ => null,
    };

    /// <summary>The logs page: the retained logs, the chosen one's details, its trace a click away.</summary>
    public Control LogsPage { get; }

    /// <summary>The traces page: the retained traces, the chosen one's spans as a tree, a span's details and logs.</summary>
    public Control TracesPage { get; }

    /// <summary>What the logs page says: how many are retained, or why there are none.</summary>
    public string LogsStatus => logsStatus.Text ?? string.Empty;

    /// <summary>What the traces page says.</summary>
    public string TracesStatus => tracesStatus.Text ?? string.Empty;

    /// <summary>The folders a path in a record's details is a link from.</summary>
    public Func<IReadOnlyList<string>>? Folders { get; set; }

    /// <summary>A link in a record's details clicked.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>The other page asked for (a log's trace, a span's logs), which the host shows.</summary>
    public event EventHandler<TelemetryPage>? PageWanted;

    /// <summary>The page shown in <see cref="Both"/>, which a host with one place for telemetry gives it.</summary>
    public TelemetryPage Shown { get; private set; }

    /// <summary>Run adds the selected program's metrics beside the two dashboard pages.</summary>
    internal AppMetrics? MetricsPage { get; init; }

    /// <summary>The pages in one place, their tabs over them as a tool window's are.</summary>
    public Control Both
    {
        get
        {
            if (both is null)
            {
                ToolTabs.Strip<TelemetryPage> strip = new();
                if (MetricsPage is null)
                {
                    strip.Margin = new Thickness(Gaps.Normal, 0);
                    strip.Add(TelemetryPage.Logs, TelemetryWords.StructuredLogs, name: "telemetryLogs");
                    strip.Add(TelemetryPage.Traces, TelemetryWords.Traces, name: "telemetryTraces");
                }
                else
                {
                    strip.Add(TelemetryPage.Traces, TelemetryWords.AppTraces, name: "telemetryTraces");
                    strip.Add(TelemetryPage.Metrics, TelemetryWords.AppMetrics, name: "telemetryMetrics");
                    strip.Add(TelemetryPage.Logs, TelemetryWords.AppLogs, name: "telemetryLogs");
                }
                strip.Choice = Shown;
                body = new ContentControl { Content = LogsPage };
                strip.Chosen += (_, chosen) => Choose(chosen);
                PageWanted += (_, wanted) => Choose(wanted);
                Control bar = strip;
                if (MetricsPage is not null)
                {
                    refresh = PageTool(IconKeys.Rerun, ToolWindowWords.Refresh, null, "telemetryRefresh", Refresh, null);
                    refresh.IsVisible = false;
                    bar = ToolBars.Flow(strip, ToolFlow.Spring(), refresh, MetricsPage.Sources);
                }
                Border tabBar = ToolBars.Top(bar);
                both = WithHeader(tabBar, body);
                choose = Choose;

                void Choose(TelemetryPage chosen)
                {
                    Shown = chosen;
                    SelectSource();
                    strip.Choice = chosen;
                    if (MetricsPage is not null)
                    {
                        MetricsPage.Sources.IsVisible = chosen == TelemetryPage.Metrics;
                    }
                    DisplayPage();
                    ShownChanged?.Invoke(this, chosen);
                }
            }
            return both;
        }
    }

    /// <summary>Run can show configuration help in place of a page without a source.</summary>
    internal void DisplayPage(Control? instead = null)
    {
        if (body is not null)
        {
            body.Content = instead ?? Shown switch
            {
                TelemetryPage.Traces => TracesPage,
                TelemetryPage.Metrics => MetricsPage,
                _ => LogsPage,
            };
        }
    }

    /// <summary>The page <see cref="Both"/> shows was chosen, which the host streams.</summary>
    public event EventHandler<TelemetryPage>? ShownChanged;

    /// <summary>Shows a page in <see cref="Both"/>.</summary>
    public void ShowPage(TelemetryPage page)
    {
        _ = Both;
        choose!(page);
    }

    /// <summary>Streams a page from the source (every resource's records, or <paramref name="resource"/>'s alone), or nothing:
    /// called by the host as what it shows changes. The same source, page and resource again keep the stream.</summary>
    public void Watch(TelemetrySource? source, TelemetryPage? page, string? resource = null)
    {
        UiThread.Check();
        (TelemetrySource, TelemetryPage, string?)? next = !disposed && source is not null && page is { } shown && shown != TelemetryPage.Metrics
            ? (source, shown, resource) : null;
        if (reading is not null && watched == next)
        {
            return;
        }
        Stop();
        // Another run's or resource's records are none of these: the pages start empty for them, a page switch keeps them.
        if (next is { } coming && shownFor != (coming.Item1, coming.Item3))
        {
            Clear();
            shownFor = (coming.Item1, coming.Item3);
        }
        watched = next;
        if (next is not { } stream)
        {
            return;
        }
        reading = new CancellationTokenSource();
        if (refresh is not null)
        {
            refresh.IsVisible = true;
        }
        IdeErrors.Observe(WatchAsync(stream.Item1, stream.Item2, stream.Item3, reading.Token));
    }

    private void Refresh()
    {
        if (watched is { } current)
        {
            Stop();
            Watch(current.Source, current.Page, current.Resource);
        }
    }

    /// <summary>Empties both pages and stops streaming.</summary>
    public void Clear()
    {
        UiThread.Check();
        Stop();
        logSignal = null;
        spanSignal = null;
        navigation?.Select(null);
        SourceState(logSource, null);
        SourceState(spanSource, null);
        watched = null;
        shownFor = null;
        logItems.Clear();
        traces = [];
        traceItems.Clear();
        spanItems.Clear();
        logDetails.Clear();
        spanDetails.Clear();
        wantedTrace = null;
        wantedLogs = null;
        reselectLog = null;
        ShownWords.Set(logsStatus, TextBlock.TextProperty, TelemetryWords.LogsStreamHere);
        ShownWords.Set(tracesStatus, TextBlock.TextProperty, TelemetryWords.TracesStreamHere);
    }

    /// <summary>Says why there is nothing to stream (no run collects telemetry), in place of the pages' words.</summary>
    public void Unavailable(string why)
    {
        Clear();
        ShownWords.Set(logsStatus, TextBlock.TextProperty, Words.Verbatim(why));
        ShownWords.Set(tracesStatus, TextBlock.TextProperty, Words.Verbatim(why));
    }

    private void Stop()
    {
        reading?.Cancel();
        reading?.Dispose();
        reading = null;
        if (refresh is not null)
        {
            refresh.IsVisible = false;
        }
    }

    private async Task WatchAsync(TelemetrySource source, TelemetryPage page, string? resource, CancellationToken cancel)
    {
        TextBlock label = page == TelemetryPage.Traces ? tracesStatus : logsStatus;
        ShownWords.Set(label, TextBlock.TextProperty, MetricsPage is null || (page == TelemetryPage.Logs ? logItems.Count : traces.Count) > 0 ? TelemetryWords.Connecting
            : page == TelemetryPage.Logs ? TelemetryWords.WaitingForLog : TelemetryWords.WaitingForTrace);
        try
        {
            if (page == TelemetryPage.Logs)
            {
                freshLogs = cancel;
                await AspireTelemetry.WatchLogsAsync(source.Endpoint, source.ApiKey, batch => Heard(batch, resource, cancel), cancel).ConfigureAwait(false);
            }
            else
            {
                await AspireTelemetry.WatchTracesAsync(source.Endpoint, source.ApiKey, all => Post(() =>
                {
                    if (disposed || cancel.IsCancellationRequested)
                    {
                        return;
                    }
                    IReadOnlyList<AspireTrace> found = resource is null ? all : [.. all.Where(trace => trace.Spans.Any(span => TelemetrySource.Of(span.Service, span.Source, resource)))];
                    traces = found;
                    AspireTrace? chosen = SelectedTrace;
                    RunRows.Put(traceItems, Keyed(found, trace => trace.TraceId));
                    // Only a chosen trace a snapshot changed (a late span) is walked again, the span chosen kept.
                    if (!ReferenceEquals(SelectedTrace, chosen))
                    {
                        ShowTrace(again: true);
                    }
                    ShownWords.Set(tracesStatus, TextBlock.TextProperty, traces.Count == 0 && MetricsPage is not null
                        ? TelemetryWords.WaitingForTrace : TelemetryWords.LiveTraces(traces.Count));
                    ChooseWantedTrace();
                }, cancel), cancel).ConfigureAwait(false);
            }
            UiThread.Post(() =>
            {
                if (!disposed && !cancel.IsCancellationRequested)
                {
                    ShownWords.Set(label, TextBlock.TextProperty, TelemetryWords.Ended);
                }
            });
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or TimeoutException or ArgumentException
            or NotSupportedException or System.Net.Http.HttpRequestException)
        {
            Words reason = source.Unread(error);
            UiThread.Post(() =>
            {
                if (!disposed && !cancel.IsCancellationRequested)
                {
                    ShownWords.Set(label, TextBlock.TextProperty, TelemetryWords.FailedReconnect(reason));
                }
            });
        }
    }

    /// <summary>The latest snapshot onto the UI thread, one at a time: a burst of records lands as its last.</summary>
    private void Post(Action update, CancellationToken cancel)
    {
        lock (gate)
        {
            if (cancel.IsCancellationRequested)
            {
                return;
            }
            pending = update;
            if (queued)
            {
                return;
            }
            queued = true;
        }
        UiThread.Post(Land);
    }

    /// <summary>A log batch heard on the reader's thread, listed with those heard since at the next landing.</summary>
    private void Heard(AspireLogBatch batch, string? resource, CancellationToken stream)
    {
        lock (gate)
        {
            if (stream.IsCancellationRequested)
            {
                return;
            }
            heardLogs.Add((batch, resource, stream));
            if (queued)
            {
                return;
            }
            queued = true;
        }
        UiThread.Post(Land);
    }

    /// <summary>What came since the last landing, on the UI thread: the log batches in order, then the latest traces.</summary>
    private void Land()
    {
        Action? apply;
        (AspireLogBatch Batch, string? Resource, CancellationToken Stream)[] logs;
        lock (gate)
        {
            apply = pending;
            pending = null;
            logs = [.. heardLogs];
            heardLogs.Clear();
            queued = false;
        }
        if (logs.Length > 0)
        {
            ListLogs(logs);
        }
        apply?.Invoke();
    }

    /// <summary>Lists what log batches changed, costing what came, never what is kept: each log added after those listed
    /// (keyed by its arrival, given off the UI thread), each evicted taken from the front, where the oldest are; a stream's
    /// first batch, what it keeps from the start, lists its logs anew, the log chosen kept chosen.</summary>
    private void ListLogs(IReadOnlyList<(AspireLogBatch Batch, string? Resource, CancellationToken Stream)> heard)
    {
        bool listed = false;
        foreach ((AspireLogBatch batch, string? resource, CancellationToken stream) in heard)
        {
            if (disposed || stream.IsCancellationRequested)
            {
                continue;
            }
            listed = true;
            if (stream == freshLogs)
            {
                freshLogs = default;
                reselectLog = wantedLogs is null ? SelectedLog : null;
                logItems.Clear();
            }
            foreach (AspireStructuredLog log in batch.Added)
            {
                if (resource is null || TelemetrySource.Of(log.ServiceName, log.ResourceName, resource))
                {
                    RunItem<AspireStructuredLog> item = new(log.Sequence.ToString(System.Globalization.CultureInfo.InvariantCulture), log);
                    logItems.Add(item);
                    if (reselectLog is not null && JsonElement.DeepEquals(log.Data, reselectLog.Data))
                    {
                        reselectLog = null;
                        StructuredLogs.SelectedItem = item;
                    }
                }
            }
            foreach (AspireStructuredLog gone in batch.Evicted)
            {
                if (logItems.Count > 0 && ReferenceEquals(logItems[0].Data, gone))
                {
                    logItems.RemoveAt(0);
                }
            }
        }
        if (!listed)
        {
            return;
        }
        ShownWords.Set(logsStatus, TextBlock.TextProperty, logItems.Count == 0 && MetricsPage is not null
            ? TelemetryWords.WaitingForLog : TelemetryWords.LiveLogs(logItems.Count));
        if (wantedLogs is { } wanted && Correlated(wanted.TraceId, wanted.SpanId) is { } found)
        {
            wantedLogs = null;
            StructuredLogs.SelectedItem = ItemOf(found);
        }
    }

    /// <summary>The chosen log's trace, its span chosen, on the traces page.</summary>
    public void ShowSelectedTrace()
    {
        if (SelectedLog is { } log)
        {
            SelectTrace(log.TraceId, log.SpanId);
        }
    }

    /// <summary>A log of the chosen span's trace and span, on the logs page.</summary>
    public void ShowRelatedLogs()
    {
        if (SelectedTrace is { } trace && SelectedSpan is { } row)
        {
            SelectLogs(trace.TraceId, row.Span.SpanId);
        }
    }

    /// <summary>A trace on the traces page, its span chosen: at once when it is listed, else as the page streams it.</summary>
    public void SelectTrace(string? traceId, string? spanId = null)
    {
        UiThread.Check();
        if (traceId is null)
        {
            return;
        }
        wantedTrace = (traceId, spanId);
        ChooseWantedTrace();
        PageWanted?.Invoke(this, TelemetryPage.Traces);
    }

    /// <summary>A trace's (and span's) log on the logs page: at once when it is listed, else as the page streams it.</summary>
    public void SelectLogs(string traceId, string? spanId = null)
    {
        UiThread.Check();
        // A page switch replays the stream. A cached selection must also survive a replay in several batches.
        wantedLogs = (traceId, spanId);
        if (Correlated(traceId, spanId) is { } log)
        {
            StructuredLogs.SelectedItem = ItemOf(log);
        }
        PageWanted?.Invoke(this, TelemetryPage.Logs);
    }

    private AspireStructuredLog? Correlated(string traceId, string? spanId) => logItems.Select(item => item.Data)
        .FirstOrDefault(item => item.TraceId == traceId && (spanId is null || item.SpanId == spanId));

    /// <summary>A log can precede the end of its span. Keep looking after the trace's first, partial snapshot.</summary>
    private void ChooseWantedTrace()
    {
        if (wantedTrace is not { } wanted || traces.FirstOrDefault(trace => trace.TraceId == wanted.TraceId) is not { } trace)
        {
            return;
        }
        TraceList.SelectedItem = ItemOf(trace);
        if (wanted.SpanId is { Length: > 0 } spanId)
        {
            if (spanItems.FirstOrDefault(item => item.Key == spanId) is not { } span)
            {
                return;
            }
            SpanList.SelectedItem = span;
        }
        wantedTrace = null;
    }

    private void ShowLog()
    {
        logDetails.Clear();
        logSignal = SelectedLog is { } chosen ? TelemetrySignal.From(chosen) : null;
        SourceState(logSource, logSignal);
        SelectSource();
        ToolButtons.Grey(logTrace, Refusals.NoRowChosen, TelemetryWords.ShowLogTrace);
        if (SelectedLog is not { } log)
        {
            return;
        }
        reselectLog = null;
        if (wantedLogs is { } wanted && (wanted.TraceId != log.TraceId || wanted.SpanId is not null && log.SpanId != wanted.SpanId))
        {
            wantedLogs = null;
        }
        logDetails.Append(JsonSerializer.Serialize(log.Data, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        AppendSource(logDetails, logSignal);
        AppendException(logDetails, log.Data);
        ToolButtons.Grey(logTrace, string.IsNullOrEmpty(log.TraceId) ? TelemetryWords.LogHasNoTrace : null, TelemetryWords.ShowLogTrace);
    }

    /// <summary>The chosen trace's spans: anew as it is chosen, the first span chosen; or <paramref name="again"/>, as a
    /// snapshot brings it more, the span chosen kept.</summary>
    private void ShowTrace(bool again = false)
    {
        if (!again)
        {
            spanDetails.Clear();
        }
        if (SelectedTrace is not { } trace)
        {
            spanItems.Clear();
            return;
        }
        if (!again && wantedTrace is { } wanted && wanted.TraceId != trace.TraceId)
        {
            // The person chose another trace while the requested span was still in flight.
            wantedTrace = null;
        }
        List<SpanRow> rows = [];
        HashSet<string> visited = new(StringComparer.Ordinal);
        Dictionary<string, AspireSpan[]> children = trace.Spans.GroupBy(span => span.ParentSpanId ?? string.Empty)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        HashSet<string> ids = trace.Spans.Select(span => span.SpanId).ToHashSet(StringComparer.Ordinal);
        foreach (AspireSpan root in trace.Spans.Where(span => span.ParentSpanId is null || !ids.Contains(span.ParentSpanId)))
        {
            Walk(root);
        }
        foreach (AspireSpan orphan in trace.Spans)
        {
            Walk(orphan);
        }
        RunRows.Put(spanItems, Keyed(rows, row => row.Span.SpanId));
        if (!again || SpanList.SelectedItem is null)
        {
            SpanList.SelectedItem = spanItems.FirstOrDefault();
        }

        void Walk(AspireSpan root)
        {
            Stack<(AspireSpan Span, int Depth)> pending = new();
            pending.Push((root, 0));
            while (pending.TryPop(out (AspireSpan Span, int Depth) next))
            {
                if (!visited.Add(next.Span.SpanId))
                {
                    continue;
                }
                rows.Add(new(next.Span, next.Depth));
                if (children.TryGetValue(next.Span.SpanId, out AspireSpan[]? descendants))
                {
                    foreach (AspireSpan child in descendants.Reverse())
                    {
                        pending.Push((child, next.Depth + 1));
                    }
                }
            }
        }
    }

    private void ShowSpan()
    {
        spanDetails.Clear();
        spanSignal = SelectedSpan is { } chosen ? TelemetrySignal.From(chosen.Span) : null;
        SourceState(spanSource, spanSignal);
        SelectSource();
        ToolButtons.Grey(spanLogs, Refusals.NoRowChosen, TelemetryWords.ShowSpanLogs);
        if (SelectedSpan is { } row)
        {
            spanDetails.Append(JsonSerializer.Serialize(row.Span.Data, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            AppendSource(spanDetails, spanSignal);
            AppendException(spanDetails, row.Span.Data);
            ToolButtons.Grey(spanLogs, null, TelemetryWords.ShowSpanLogs);
        }
    }

    private static void AppendException(OutputView output, JsonElement data)
    {
        if (AspireJson.String(data, "exception") is { Length: > 0 } exception)
        {
            output.Append($"\n{exception}\n", error: true);
        }
        foreach (JsonProperty attribute in AspireJson.Properties(data, "attributes"))
        {
            if (attribute.Name == "exception.stacktrace" && attribute.Value.ValueKind == JsonValueKind.String)
            {
                output.Append($"\n{attribute.Value.GetString()}\n", error: true);
            }
        }
    }

    internal void SelectSource()
    {
        navigation?.Select(Shown switch { TelemetryPage.Logs => logSignal, TelemetryPage.Traces => spanSignal, _ => null });
    }

    private static void SourceState(Button? button, TelemetrySignal? signal)
    {
        if (button is not null)
        {
            ToolButtons.Grey(button, signal is null ? Refusals.NoRowChosen : null, TelemetryWords.GoToSource);
        }
    }

    private static void AppendSource(OutputView output, TelemetrySignal? signal)
    {
        if (signal?.Reported is { } link)
        {
            string place = Navigation.FilePlace.Of(link.Path, link.Line).Shown;
            output.Append($"\n{place}\n");
            output.Links.Claim(place, 0, place.Length, link);
        }
    }

    private static TextBlock Said() => new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };

    /// <summary>A page's toolbar button: the host's action of that id when it gives one (shown with its work, its tip naming
    /// the action's keys), else the view's own.</summary>
    private static Button PageTool(string icon, Words tip, string? action, string name, Action own, Func<string, bool>? request)
    {
        if (action is null)
        {
            Button button = ToolButtons.Of(icon, tip, own);
            button.Name = name;
            return button;
        }
        return ToolButtons.Of(action, icon, tip, asked =>
        {
            if (request?.Invoke(asked) != true)
            {
                own();
            }
        });
    }

    /// <summary>A page's bar: what it says, its buttons at the right.</summary>
    private static Border PageBar(TextBlock said, params Button?[] buttons)
    {
        StackPanel right = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Hair, VerticalAlignment = VerticalAlignment.Center, [DockPanel.DockProperty] = Dock.Right };
        foreach (Button button in buttons.OfType<Button>())
        {
            right.Children.Add(button);
        }
        return ToolBars.Top(new DockPanel { Margin = new Thickness(Gaps.Normal, 0), Children = { right, said } });
    }

    private static ListBox List<T>(ObservableCollection<RunItem<T>> items, Func<T, Words> text, Words name, Func<T, int>? depth = null)
        where T : class
    {
        ListBox list = new()
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = items,
        };
        ReusedRows.Use(list, () => Row(text, depth));
        ShownWords.Set(list, AutomationProperties.NameProperty, name);
        return list;
    }

    /// <summary>A row for whichever record the list hands its container, its words shown anew in place as its item changes
    /// (a trace's late spans), set in by its depth where the list has one (a span under its parent's).</summary>
    private static Control Row<T>(Func<T, Words> text, Func<T, int>? depth)
        where T : class
    {
        TextBlock words = new() { VerticalAlignment = VerticalAlignment.Center };
        return new ShrinkingRow { Height = ListRow.Height, Children = { words } }.Showing<RunItem<T>>(item =>
        {
            words.Margin = ListRow.Indent(depth?.Invoke(item.Data) ?? 0);
            ShownWords.Set(words, TextBlock.TextProperty, text(item.Data));
        });
    }

    /// <summary>A trace's row: its title, how long it took, and whether a span of it failed.</summary>
    private static Words Said(AspireTrace trace) =>
        TelemetryWords.TraceRow(Words.Verbatim(AspireJson.String(trace.Data, "title") ?? trace.TraceId), Took(trace.Data), AspireJson.Boolean(trace.Data, "hasError") ? "true" : "false");

    /// <summary>A span's row: its service, its name, how long it took and its status as the program sent them.</summary>
    private static Words Said(AspireSpan span) => TelemetryWords.SpanRow(Words.Verbatim(span.Source ?? string.Empty), Words.Verbatim(span.Name ?? string.Empty),
        Took(span.Data), Words.Verbatim(AspireJson.String(span.Data, "status") ?? string.Empty));

    /// <summary>How long a trace or span took, as its record's durationMs says.</summary>
    private static Words Took(JsonElement data) => AspireJson.DurationMs(data) is { } milliseconds ? TelemetryWords.TookMilliseconds(milliseconds) : TelemetryWords.TookUnknown;

    /// <summary>Each record with its key, a key that recurs numbered after its first, as <see cref="RunRows.Put"/> takes them.</summary>
    private static IReadOnlyList<(string Key, T Data)> Keyed<T>(IEnumerable<T> records, Func<T, string> key)
    {
        Dictionary<string, int> seen = new(StringComparer.Ordinal);
        List<(string, T)> keyed = [];
        foreach (T record in records)
        {
            string named = key(record);
            int count = seen.GetValueOrDefault(named);
            seen[named] = count + 1;
            keyed.Add((count == 0 ? named : string.Create(CultureInfo.InvariantCulture, $"{named}#{count}"), record));
        }
        return keyed;
    }

    private static DockPanel WithHeader(Control header, Control body)
    {
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, body } };
    }

    private static Control Split(Control top, Control bottom)
    {
        Grid split = new() { RowDefinitions = new RowDefinitions("*,1,*") };
        split.Children.Add(new Border { Classes = { StyleClasses.Framed }, Child = top });
        split.Children.Add(new HairlineDivider(GridResizeDirection.Rows) { [Grid.RowProperty] = 1 });
        bottom[Grid.RowProperty] = 2;
        split.Children.Add(bottom);
        return split;
    }

    public void Dispose()
    {
        UiThread.Check();
        disposed = true;
        Stop();
    }

    public sealed record SpanRow(AspireSpan Span, int Depth);
}
