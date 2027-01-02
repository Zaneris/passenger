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
    private readonly DetailsTables logDetails = new();
    private readonly DetailsTables spanDetails = new();

    /// <summary>What finds the files a record's code place and its exception's frames name, as a console finds them.</summary>
    private readonly ConsoleLinks links = new();
    private readonly TextBlock logsStatus = Said();
    private readonly TextBlock tracesStatus = Said();
    private readonly Button logTrace;
    private readonly Button spanLogs;

    /// <summary>What a log or span chosen leads to its code by, with the button for it on each page.</summary>
    private readonly TelemetryNavigation navigation;
    private readonly Button logSource;
    private readonly Button spanSource;

    /// <summary>Whether the records are of one program (the Run and Debug windows'), or of a run's many services.</summary>
    private readonly bool ofOneProgram;

    /// <summary>The filters of the two pages, and every log kept, of which the list shows those that fit.</summary>
    private readonly TextBox logFilter = SearchBox.Finding(TelemetryWords.FilterLogs);
    private readonly TextBox traceFilter = SearchBox.Finding(TelemetryWords.FilterTraces);
    private readonly List<AspireStructuredLog> keptLogs = [];
    private TelemetrySignal? logSignal;
    private TelemetrySignal? spanSignal;

    /// <summary>The log, and the span by its id, that the two signals are of.</summary>
    private (AspireStructuredLog? Log, string? Span) signalled;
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

    /// <summary>The log to choose again as a stream read anew sends it, in whichever of its batches.</summary>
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
        : this(new TelemetryNavigation(), ofOneProgram: false, showTrace, showLogs, request) { }

    internal TelemetryView(TelemetryNavigation navigation, bool ofOneProgram, string? showTrace = null, string? showLogs = null, Func<string, bool>? request = null)
    {
        this.navigation = navigation;
        this.ofOneProgram = ofOneProgram;
        navigation.View = this;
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
        // A code place found on disk becomes a link: the tables shown again, kept where nothing they show changed.
        links.Changed += (_, _) =>
        {
            ShowLog();
            ShowSpan();
        };
        navigation.Attach(StructuredLogs, row => (row as RunItem<AspireStructuredLog>)?.Data.Message, ToolWindowWords.CopyMessage,
            () => ListMenus.Item(TelemetryWords.ShowLogTrace, () => Ask(showTrace, ShowSelectedTrace), string.IsNullOrEmpty(SelectedLog?.TraceId) ? TelemetryWords.LogHasNoTrace : null));
        navigation.Attach(SpanList, row => (row as RunItem<SpanRow>)?.Data.Span.Name, SharedWords.CopyName, () => ListMenus.Item(TelemetryWords.ShowSpanLogs, () => Ask(showLogs, ShowRelatedLogs)));
        ListKeys.Act(TraceList, new ListActs { Copied = row => (row as RunItem<AspireTrace>)?.Data is { } trace ? TitleOf(trace) : null, CopyTitle = SharedWords.CopyName });
        logSource = ToolButtons.Of(AppActions.GoToTelemetrySource, IconKeys.CompiledCode, TelemetryWords.GoToSource, _ => navigation.Open());
        spanSource = ToolButtons.Of(AppActions.GoToTelemetrySource, IconKeys.CompiledCode, TelemetryWords.GoToSource, _ => navigation.Open());
        ListFilter.Over(logFilter, StructuredLogs);
        ListFilter.Over(traceFilter, TraceList);
        TypedText.Hear(logFilter, ListKept);
        TypedText.Hear(traceFilter, ListTraces);
        LogsPage = WithHeader(PageBar(logFilter, logsStatus, logTrace, logSource), Split(StructuredLogs, logDetails));
        PaneSplit traceBody = new(new Border { Classes = { StyleClasses.Framed }, Child = TraceList }, Split(SpanList, spanDetails), "*,1,2*");
        TracesPage = WithHeader(PageBar(traceFilter, tracesStatus, spanLogs, spanSource), traceBody);
        Clear();

        // The host's action where it gives one, else the view's own.
        void Ask(string? action, Action own)
        {
            if (action is null || request?.Invoke(action) != true)
            {
                own();
            }
        }
    }

    /// <summary>What leads from a record chosen to its code (<see cref="TelemetryNavigation"/>).</summary>
    internal TelemetryNavigation Navigation => navigation;

    /// <summary>The filter over the logs, and the one over the traces.</summary>
    public TextBox LogFilter => logFilter;
    public TextBox TraceFilter => traceFilter;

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

    /// <summary>The chosen log's details, and the chosen span's.</summary>
    public DetailsTables LogDetails => logDetails;
    public DetailsTables SpanDetails => spanDetails;

    /// <summary>The logs page: the retained logs, the chosen one's details, its trace a click away.</summary>
    public Control LogsPage { get; }

    /// <summary>The traces page: the retained traces, the chosen one's spans as a tree, a span's details and logs.</summary>
    public Control TracesPage { get; }

    /// <summary>What the logs page says: how many are retained, or why there are none.</summary>
    public string LogsStatus => logsStatus.Text ?? string.Empty;

    /// <summary>What the traces page says.</summary>
    public string TracesStatus => tracesStatus.Text ?? string.Empty;

    /// <summary>Has a record's details find the files a code place and a stack frame name as a program's console does, from
    /// the folder <paramref name="session"/> has open, <paramref name="project"/>'s folder first, each named from the open
    /// folder (<see cref="ConsoleLinks.Follow"/>).</summary>
    public void FollowLinks(Func<ProjectSession> session, Func<string?> project) => links.Follow(session, project);

    /// <summary>A link in a record's details clicked.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>The other page asked for (a log's trace, a span's logs), which the host shows.</summary>
    public event EventHandler<TelemetryPage>? PageWanted;

    /// <summary>The page shown in <see cref="Both"/>, which a host with one place for telemetry gives it.</summary>
    public TelemetryPage Shown { get; private set; }

    /// <summary>The program's metrics, a page beside the other two in the Run window; null for a view without them.</summary>
    internal MetricsPane? MetricsPage { get; init; }

    /// <summary>The pages in one place, their tabs over them as a tool window's are.</summary>
    public Control Both
    {
        get
        {
            if (both is null)
            {
                ToolTabs.Strip<TelemetryPage> strip = new() { Margin = new Thickness(Gaps.Normal, 0) };
                strip.Add(TelemetryPage.Logs, TelemetryWords.StructuredLogs, name: "telemetryLogs");
                strip.Add(TelemetryPage.Traces, TelemetryWords.Traces, name: "telemetryTraces");
                if (MetricsPage is not null)
                {
                    strip.Add(TelemetryPage.Metrics, TelemetryWords.Metrics, name: "telemetryMetrics");
                }
                strip.Choice = Shown;
                body = new ContentControl { Content = LogsPage };
                strip.Chosen += (_, chosen) => Choose(chosen);
                PageWanted += (_, wanted) => Choose(wanted);
                Control bar = strip;
                if (ofOneProgram)
                {
                    refresh = PageTool(IconKeys.Rerun, ToolWindowWords.Refresh, null, "telemetryRefresh", Refresh, null);
                    refresh.IsVisible = false;
                    bar = ToolBars.Flow(strip, ToolFlow.Spring(), refresh);
                }
                Border tabBar = ToolBars.Top(bar);
                both = WithHeader(tabBar, body);
                choose = Choose;

                void Choose(TelemetryPage chosen)
                {
                    Shown = chosen;
                    SelectSource();
                    strip.Choice = chosen;
                    DisplayPage();
                    ShownChanged?.Invoke(this, chosen);
                }
            }
            return both;
        }
    }

    /// <summary>Puts the page shown in its place, or <paramref name="instead"/>, what a host says of a page with nothing to
    /// stream.</summary>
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
        signalled = default;
        navigation.Select(null);
        SourceState(logSource, null);
        SourceState(spanSource, null);
        watched = null;
        shownFor = null;
        keptLogs.Clear();
        logItems.Clear();
        traces = [];
        traceItems.Clear();
        spanItems.Clear();
        logDetails.Say(null);
        spanDetails.Say(null);
        wantedTrace = null;
        wantedLogs = null;
        reselectLog = null;
        // Another run's relative paths are of another project.
        links.Forget();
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
        // A dashboard with nothing yet sends nothing, so waiting for the first is what a page says from the start.
        bool logs = page == TelemetryPage.Logs;
        ShownWords.Set(label, TextBlock.TextProperty, !ofOneProgram || (logs ? keptLogs.Count : traces.Count) > 0 ? TelemetryWords.Connecting
            : logs ? TelemetryWords.WaitingForLog : TelemetryWords.WaitingForTrace);
        try
        {
            if (logs)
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
                    ListTraces();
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
        TypedWords words = TypedWords.Of(logFilter.Text);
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
                keptLogs.Clear();
                logItems.Clear();
            }
            foreach (AspireStructuredLog log in batch.Added)
            {
                if (resource is null || TelemetrySource.Of(log.ServiceName, log.ResourceName, resource))
                {
                    keptLogs.Add(log);
                    if (!Fits(log, words))
                    {
                        continue;
                    }
                    RunItem<AspireStructuredLog> item = ItemFor(log);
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
                if (keptLogs.Count > 0 && ReferenceEquals(keptLogs[0], gone))
                {
                    keptLogs.RemoveAt(0);
                }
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
        SayLogs();
        if (wantedLogs is { } wanted && Correlated(wanted.TraceId, wanted.SpanId) is { } found)
        {
            wantedLogs = null;
            StructuredLogs.SelectedItem = ItemOf(found);
        }
    }

    private static RunItem<AspireStructuredLog> ItemFor(AspireStructuredLog log) => new(log.Sequence.ToString(CultureInfo.InvariantCulture), log);

    /// <summary>Whether a log is one the filter's words find: by its message, its severity, the resource that logged it or its trace.</summary>
    private static bool Fits(AspireStructuredLog log, TypedWords words) =>
        words.IsEmpty || words.Fit(log.Message, AspireJson.String(log.Data, "severity"), log.ResourceName, log.TraceId);

    /// <summary>Whether a trace is one the filter's words find: by its title, its id, or a span's name and what sent it.</summary>
    private static bool Fits(AspireTrace trace, TypedWords words) =>
        words.IsEmpty || words.Fit([TitleOf(trace), trace.TraceId, .. trace.Spans.SelectMany(span => (string?[])[span.Name, span.Service, span.Source])]);

    /// <summary>Lists the logs kept that fit the filter, the one chosen kept chosen where it does.</summary>
    private void ListKept()
    {
        TypedWords words = TypedWords.Of(logFilter.Text);
        AspireStructuredLog? chosen = SelectedLog;
        logItems.Clear();
        foreach (AspireStructuredLog log in keptLogs.Where(log => Fits(log, words)))
        {
            logItems.Add(ItemFor(log));
        }
        StructuredLogs.SelectedItem = chosen is null ? null : logItems.FirstOrDefault(item => ReferenceEquals(item.Data, chosen));
        if (watched is not null || keptLogs.Count > 0)
        {
            SayLogs();
        }
    }

    private void SayLogs() => ShownWords.Set(logsStatus, TextBlock.TextProperty, keptLogs.Count == 0 && ofOneProgram ? TelemetryWords.WaitingForLog
        : logItems.Count == 0 && keptLogs.Count > 0 ? SharedWords.NothingMatches : TelemetryWords.LiveLogs(logItems.Count));

    /// <summary>Lists the traces that fit the filter, the one chosen kept chosen where it does.</summary>
    private void ListTraces()
    {
        TypedWords words = TypedWords.Of(traceFilter.Text);
        AspireTrace? chosen = SelectedTrace;
        RunRows.Put(traceItems, Keyed(traces.Where(trace => Fits(trace, words)), trace => trace.TraceId));
        // Only a chosen trace a snapshot changed (a late span) is walked again, the span chosen kept.
        if (!ReferenceEquals(SelectedTrace, chosen))
        {
            ShowTrace(again: true);
        }
        if (watched is not null || traces.Count > 0)
        {
            ShownWords.Set(tracesStatus, TextBlock.TextProperty, traces.Count == 0 && ofOneProgram ? TelemetryWords.WaitingForTrace
                : traceItems.Count == 0 && traces.Count > 0 ? SharedWords.NothingMatches : TelemetryWords.LiveTraces(traceItems.Count));
        }
    }

    private static string TitleOf(AspireTrace trace) => AspireJson.String(trace.Data, "title") ?? trace.TraceId;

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
        // The trace asked for shows, whatever the filter leaves out.
        TypedText.Set(traceFilter, string.Empty);
        ListTraces();
        ChooseWantedTrace();
        PageWanted?.Invoke(this, TelemetryPage.Traces);
    }

    /// <summary>A trace's (and span's) log on the logs page: at once when it is listed, else as the page streams it.</summary>
    public void SelectLogs(string traceId, string? spanId = null)
    {
        UiThread.Check();
        // Wanted though it is listed, as the page's stream begins anew and lists it again.
        wantedLogs = (traceId, spanId);
        TypedText.Set(logFilter, string.Empty);
        ListKept();
        if (Correlated(traceId, spanId) is { } log)
        {
            StructuredLogs.SelectedItem = ItemOf(log);
        }
        PageWanted?.Invoke(this, TelemetryPage.Logs);
    }

    private AspireStructuredLog? Correlated(string traceId, string? spanId) => logItems.Select(item => item.Data)
        .FirstOrDefault(item => item.TraceId == traceId && (spanId is null || item.SpanId == spanId));

    /// <summary>Chooses the trace asked for, and its span, once they are listed: a span comes only as it ends, later than its
    /// logs and its trace's first spans.</summary>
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
        // Shown again as a link is found, the same log stays the one asked about.
        if (!ReferenceEquals(SelectedLog, signalled.Log))
        {
            signalled.Log = SelectedLog;
            logSignal = SelectedLog is { } chosen ? TelemetrySignal.Of(chosen) : null;
        }
        SourceState(logSource, logSignal);
        SelectSource();
        ToolButtons.Grey(logTrace, Refusals.NoRowChosen, TelemetryWords.ShowLogTrace);
        if (SelectedLog is not { } log)
        {
            logDetails.Say(null);
            return;
        }
        reselectLog = null;
        if (wantedLogs is { } wanted && (wanted.TraceId != log.TraceId || wanted.SpanId is not null && log.SpanId != wanted.SpanId))
        {
            wantedLogs = null;
        }
        Show(logDetails, log.Data, log: true);
        ToolButtons.Grey(logTrace, string.IsNullOrEmpty(log.TraceId) ? TelemetryWords.LogHasNoTrace : null, TelemetryWords.ShowLogTrace);
    }

    /// <summary>The chosen trace's spans: anew as it is chosen, the first span chosen; or <paramref name="again"/>, as a
    /// snapshot brings it more, the span chosen kept.</summary>
    private void ShowTrace(bool again = false)
    {
        if (!again)
        {
            spanDetails.Say(null);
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
        // A span comes whole as it ends, so its trace's next snapshot has the same one.
        if (SelectedSpan?.Span.SpanId != signalled.Span)
        {
            signalled.Span = SelectedSpan?.Span.SpanId;
            spanSignal = SelectedSpan is { } chosen ? TelemetrySignal.Of(chosen.Span) : null;
        }
        SourceState(spanSource, spanSignal);
        SelectSource();
        ToolButtons.Grey(spanLogs, Refusals.NoRowChosen, TelemetryWords.ShowSpanLogs);
        if (SelectedSpan is not { } row)
        {
            spanDetails.Say(null);
            return;
        }
        Show(spanDetails, row.Span.Data, log: false);
        ToolButtons.Grey(spanLogs, null, TelemetryWords.ShowSpanLogs);
    }

    /// <summary>A log's or span's details: its own fields by their names, any field it carries beyond them by its own, then
    /// the attributes the program wrote with it, a span's events and links, and the exception it carries with its frames.</summary>
    private void Show(DetailsTables details, JsonElement data, bool log) => details.Show(() =>
    {
        string? thrown = Thrown(data);
        details.Section(log ? TelemetryWords.LogTitle : TelemetryWords.SpanTitle, Own(data, log));
        List<(Words, Control)> attributes = [.. AspireJson.Properties(data, "attributes")
            .Where(attribute => thrown is null || attribute.Name != StackTrace)
            .Select(attribute => (Words.Verbatim(attribute.Name), Value(attribute.Value)))];
        if (attributes.Count > 0)
        {
            details.Section(TelemetryWords.AttributesTitle, attributes);
        }
        if (!log && Events(data, thrown is not null) is { Count: > 0 } events)
        {
            details.Section(TelemetryWords.EventsTitle, events);
        }
        if (!log && Linked(data) is { Count: > 0 } linked)
        {
            details.Section(TelemetryWords.LinksTitle, linked);
        }
        if (thrown is not null)
        {
            details.Block(TelemetryWords.ExceptionTitle, new ThrownView(thrown, links, link => LinkClicked?.Invoke(this, link)));
        }
    });

    /// <summary>A record's own fields, each by its name in the order a person reads them, those it carries beyond them by
    /// their own names after.</summary>
    private List<(Words, Control)> Own(JsonElement data, bool log)
    {
        List<(Words, Control)> rows = [];
        HashSet<string> taken = new(StringComparer.Ordinal) { "attributes", "events", "links", "exception", "durationMs", "startTimeUnixNano", "endTimeUnixNano" };
        if (log)
        {
            Row("timestamp", TelemetryWords.TimeField, Moment);
            Row("severity", TelemetryWords.SeverityField, Plain);
            Row("resourceName", TelemetryWords.ResourceField, Plain);
            Row("serviceName", TelemetryWords.ServiceField, Plain);
            Row("message", TelemetryWords.MessageField, Plain);
        }
        else
        {
            Row("name", TelemetryWords.NameField, Plain);
            Row("service", TelemetryWords.ServiceField, Plain);
            Row("source", TelemetryWords.ResourceField, Plain);
            Row("status", TelemetryWords.StatusField, Plain);
            if (JsonMembers.Value(data, "durationMs") is { ValueKind: JsonValueKind.Number } took && took.TryGetDouble(out double milliseconds))
            {
                rows.Add((TelemetryWords.DurationField, DetailsTables.Words(TelemetryWords.TookMilliseconds(milliseconds))));
            }
            Row("startTime", TelemetryWords.StartedField, Moment);
            Row("endTime", TelemetryWords.EndedField, Moment);
        }
        Row("traceId", TelemetryWords.TraceField, Id);
        Row("spanId", TelemetryWords.SpanField, Id);
        Row("parentSpanId", TelemetryWords.ParentSpanField, Id);
        if (CodePlace(data) is { } place)
        {
            rows.Add((TelemetryWords.CodeField, place));
        }
        foreach (JsonProperty other in data.EnumerateObject().Where(field => !taken.Contains(field.Name) && field.Value.ValueKind is not JsonValueKind.Null))
        {
            rows.Add((Words.Verbatim(other.Name), Value(other.Value)));
        }
        return rows;

        void Row(string field, Words name, Func<string, Control> shown)
        {
            taken.Add(field);
            if (JsonMembers.Value(data, field) is { ValueKind: JsonValueKind.String } value && value.GetString() is { Length: > 0 } text)
            {
                rows.Add((name, shown(text)));
            }
        }
    }

    /// <summary>What the page shown has chosen is what the actions of its code work on.</summary>
    internal void SelectSource()
    {
        navigation.Select(Shown switch { TelemetryPage.Logs => logSignal, TelemetryPage.Traces => spanSignal, _ => null });
    }

    private static void SourceState(Button button, TelemetrySignal? signal) =>
        ToolButtons.Grey(button, signal is null ? Refusals.NoRowChosen : null, TelemetryWords.GoToSource);

    /// <summary>Where the program's code wrote the record, as its code attributes say: a link where the console finds the
    /// file, else its place in words.</summary>
    private Control? CodePlace(JsonElement data)
    {
        if (TelemetrySignal.Place(data) is not { } place)
        {
            return null;
        }
        string written = string.Create(CultureInfo.InvariantCulture, $"{place.Path}:{place.Line}");
        if (LinkTo(place) is not { } file)
        {
            return DetailsTables.Words(Words.Verbatim(written), code: true);
        }
        string shown = string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(file.Path, links.NamedFrom())}:{place.Line}");
        return DetailsTables.Link(Words.Verbatim(shown), Words.Verbatim(written), navigation.Open, "telemetryCode");
    }

    /// <summary>The file a record's code place names, found as a stack frame's is, as the exception card finds where a catch
    /// stands; null where there is none, or while the disk is asked.</summary>
    private FileLink? LinkTo((string Path, int Line) place) =>
        links.In(string.Create(CultureInfo.InvariantCulture, $"   at Code() in {place.Path}:line {place.Line}")).Select(l => l.Target).OfType<FileLink>().FirstOrDefault();

    /// <summary>The file and line a chosen record says it was written at, once the disk has said whether the file is there;
    /// null where it names none, or none that is.</summary>
    internal async Task<FileLink?> WrittenAtAsync(TelemetrySignal signal)
    {
        UiThread.Check();
        if (signal.Written is not { } place)
        {
            return null;
        }
        while (true)
        {
            FileLink? file = LinkTo(place);
            if (file is not null || !links.Looking)
            {
                return file;
            }
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Answered(object? sender, EventArgs e) => answered.TrySetResult();
            links.Changed += Answered;
            await answered.Task;
            links.Changed -= Answered;
        }
    }

    /// <summary>A span's events, each by its name: when it came, then the attributes it was written with, an exception's
    /// stack trace left to the Exception block where it shows one (<paramref name="thrownShown"/>).</summary>
    private static List<(Words, Control)> Events(JsonElement data, bool thrownShown) => [.. AspireJson.Array(data, "events")
        .Where(item => item.ValueKind == JsonValueKind.Object)
        .Select(item => (Words.Verbatim(JsonMembers.Value(item, "name") is { ValueKind: JsonValueKind.String } name ? name.GetString() ?? string.Empty : string.Empty),
            (Control)DetailsTables.Words(EventWords(Nanoseconds(item, "timeUnixNano"), string.Join('\n', Pairs(item, thrownShown ? StackTrace : null))), code: true)))];

    /// <summary>When an event came, over the attributes it was written with, each where it has any.</summary>
    private static Words EventWords(DateTimeOffset? at, string pairs) => at is not { } came ? Words.Verbatim(pairs)
        : pairs.Length == 0 ? Moments.Words(came, MomentParts.Exact) : Clauses.Below(Moments.Words(came, MomentParts.Exact), Words.Verbatim(pairs));

    /// <summary>The attribute OpenTelemetry writes an exception's stack trace in, .NET's ToString of it.</summary>
    private const string StackTrace = "exception.stacktrace";

    /// <summary>A span's links, each the trace and span it links to, with the attributes it was written with.</summary>
    private static List<(Words, Control)> Linked(JsonElement data)
    {
        List<(Words, Control)> rows = [];
        foreach (JsonElement link in AspireJson.Array(data, "links").Where(item => item.ValueKind == JsonValueKind.Object))
        {
            foreach ((string field, Words name) in ((string, Words)[])[("traceId", TelemetryWords.TraceField), ("spanId", TelemetryWords.SpanField)])
            {
                if (JsonMembers.Value(link, field) is { ValueKind: JsonValueKind.String } id)
                {
                    rows.Add((name, Id(id.GetString() ?? string.Empty)));
                }
            }
            if (Pairs(link).ToList() is { Count: > 0 } pairs)
            {
                rows.Add((TelemetryWords.AttributesTitle, DetailsTables.Words(Words.Verbatim(string.Join('\n', pairs)), code: true)));
            }
        }
        return rows;
    }

    /// <summary>An event's or link's attributes as OpenTelemetry writes them, a line each: its key, then its value.</summary>
    private static IEnumerable<string> Pairs(JsonElement item, string? leftOut = null) => AspireJson.Array(item, "attributes")
        .Where(pair => pair.ValueKind == JsonValueKind.Object && JsonMembers.Value(pair, "key") is { ValueKind: JsonValueKind.String } key && key.GetString() != leftOut)
        .Select(pair => $"{JsonMembers.Value(pair, "key")!.Value.GetString()} = {Held(pair)}");

    /// <summary>The value an attribute of OpenTelemetry's holds, as words; empty where it holds none.</summary>
    private static string Held(JsonElement pair) => JsonMembers.Value(pair, "value") is { ValueKind: JsonValueKind.Object } value
        && value.EnumerateObject().FirstOrDefault() is { Value.ValueKind: not JsonValueKind.Undefined } held ? Written(held.Value) : string.Empty;

    /// <summary>The moment a field of nanoseconds since 1970 names, as OpenTelemetry writes one; null where it names none.</summary>
    private static DateTimeOffset? Nanoseconds(JsonElement item, string field) => JsonMembers.Value(item, field) is { ValueKind: JsonValueKind.String or JsonValueKind.Number } value
        && ulong.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out ulong nanoseconds) && nanoseconds / 100 <= (ulong)(DateTimeOffset.MaxValue.Ticks - DateTimeOffset.UnixEpoch.Ticks)
        ? DateTimeOffset.UnixEpoch.AddTicks((long)(nanoseconds / 100)) : null;

    /// <summary>The exception a record carries as .NET writes one, its stack trace in it; null where it carries none.</summary>
    private static string? Thrown(JsonElement data) =>
        JsonMembers.Value(data, "exception") is { ValueKind: JsonValueKind.String } exception && exception.GetString() is { Length: > 0 } said ? said
        : AspireJson.Properties(data, "attributes").Where(attribute => attribute.Name == StackTrace && attribute.Value.ValueKind == JsonValueKind.String)
            .Select(attribute => attribute.Value.GetString()).LastOrDefault(said => !string.IsNullOrEmpty(said))
        ?? ThrownEvent(data);

    /// <summary>The exception a span's "exception" event records, as .NET's OpenTelemetry writes one: its stack trace, else
    /// its type and message; null where the span has none.</summary>
    private static string? ThrownEvent(JsonElement data) => AspireJson.Array(data, "events")
        .Where(item => item.ValueKind == JsonValueKind.Object && JsonMembers.Value(item, "name") is { ValueKind: JsonValueKind.String } name && name.GetString() == "exception")
        .Select(item => Attribute(item, StackTrace) is { Length: > 0 } stack ? stack
            : string.Join(": ", ((string?[])[Attribute(item, "exception.type"), Attribute(item, "exception.message")]).Where(part => !string.IsNullOrEmpty(part))))
        .LastOrDefault(said => said.Length > 0);

    /// <summary>An event's or link's attribute by its key, as OpenTelemetry writes it; null where it has none.</summary>
    private static string? Attribute(JsonElement item, string key) => AspireJson.Array(item, "attributes")
        .Where(pair => pair.ValueKind == JsonValueKind.Object && JsonMembers.Value(pair, "key") is { ValueKind: JsonValueKind.String } named && named.GetString() == key)
        .Select(Held).LastOrDefault();

    /// <summary>A value as the program wrote it: a string's words, anything else its JSON in the code's font.</summary>
    private static Control Value(JsonElement value) => value.ValueKind == JsonValueKind.String ? Plain(value.GetString() ?? string.Empty) : Id(value.GetRawText());

    /// <summary>A value of OpenTelemetry's as words: a string's own, anything else its JSON.</summary>
    private static string Written(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();

    private static Control Plain(string text) => DetailsTables.Words(Words.Verbatim(text));

    private static Control Id(string text) => DetailsTables.Words(Words.Verbatim(text), code: true);

    /// <summary>A moment the record names in ISO 8601, as the person reads one, as written in its tip.</summary>
    private static Control Moment(string text)
    {
        if (!DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset at))
        {
            return Plain(text);
        }
        Control shown = DetailsTables.Words(Moments.Words(at, MomentParts.Exact));
        shown[ShownWords.TipProperty] = Words.Verbatim(text);
        return shown;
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

    /// <summary>A page's bar: its filter, what it says, its buttons at the right.</summary>
    private static Border PageBar(TextBox filter, TextBlock said, params Button[] buttons)
    {
        said.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        ToolFlow.SetFills(said, new ToolLayout.Fills(0, Own: true));
        return ToolBars.Top(ToolBars.Flow([filter, said, ToolFlow.Spring(), .. buttons]));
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

    /// <summary>A trace's row: its title, how long it took, whether a span of it failed, and how many of its spans aren't here.</summary>
    private static Words Said(AspireTrace trace)
    {
        Words row = TelemetryWords.TraceRow(Words.Verbatim(TitleOf(trace)), Took(trace.Data), AspireJson.Boolean(trace.Data, "hasError") ? "true" : "false");
        return trace.LeftOut == 0 ? row : TelemetryWords.TraceRowCut(trace: row, count: trace.LeftOut);
    }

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
