using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Charts;
using Passenger.App.Profiling;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Telemetry;

/// <summary>A running .NET program's System.Diagnostics.Metrics instruments charted over its run (<see cref="LiveMetrics"/>),
/// read only while its host shows it (<see cref="Show"/>): the meters .NET and ASP.NET Core ship, and each meter of the
/// program's own as it is published; or what another source feeds it (<see cref="ShowFed"/>, a Godot game's monitors). An
/// instrument is a row under its meter, its latest value beside a line of its last minutes, a histogram's median with its
/// 95th percentile and how many it measured a second, a count there before the pane read it how far it went since; an
/// interval's series of one instrument are one value (<see cref="Combined"/>). A program with none to read says why, and
/// one the debugger holds paused, which answers no session's start, is read once it runs (<see cref="Paused"/>).</summary>
public sealed class MetricsPane : DockPanel
{
    /// <summary>How many readings a line keeps: two minutes of the runtime's one a second.</summary>
    private const int Kept = 120;

    /// <summary>Where each shipped meter comes among the headings, the program's own after them.</summary>
    private static readonly Dictionary<string, int> ShippedOrder = LiveMetrics.Shipped.Select((meter, at) => (meter, at)).ToDictionary(m => m.meter, m => m.at, StringComparer.Ordinal);

    /// <summary>The least a chart gives way to before its row's name is cut.</summary>
    private const double ChartLeast = 64;

    /// <summary>The column the charts' names share, as wide as the widest of them, so the charts stand in one column.</summary>
    private const string Names = "MetricNames";

    private readonly StackPanel rows = new() { Margin = new Thickness(Gaps.Normal, Gaps.Tight, Gaps.Normal, Gaps.Normal), [Grid.IsSharedSizeScopeProperty] = true };
    private readonly EmptyState waiting = new();
    private readonly TextBlock status = new WrappingWords { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Normal, Gaps.Small, Gaps.Normal, 0), [DockProperty] = Dock.Top };
    private readonly Dictionary<(string Meter, string Instrument), Chart> charts = [];

    /// <summary>The instruments' lines' one column of axis words, so each line's moments stand where the others' do.</summary>
    private readonly AxisColumn axis = new();
    private readonly Dictionary<string, TextBlock> headings = new(StringComparer.Ordinal);
    private readonly HashSet<string> meters = new(StringComparer.Ordinal);
    private readonly Debounce widen;
    private LiveMetrics? live;
    private string? key;
    private string name = string.Empty;
    private Words said = Words.Verbatim(string.Empty);
    private int process;
    private ProfilePlace? place;

    /// <summary>Each follow begun and each stop counted, so what a follow let go of hears nothing more.</summary>
    private int follows;

    /// <summary>Whether the program's reading waits for the debugger to let it run (<see cref="DebuggerChanged"/>).</summary>
    private bool held;

    /// <summary>Whether the debugger holds a program paused, by its process (in its container, where it has one): its metrics
    /// are read once it runs.</summary>
    public Func<int, ProfilePlace?, bool>? Paused { get; set; }

    public MetricsPane()
    {
        // A meter the program publishes as it runs is read from a moment after, all that came meanwhile at once.
        widen = new Debounce(TimeSpan.FromSeconds(1), () =>
        {
            if (key is not null)
            {
                IdeErrors.Observe(FollowAsync(++follows, again: true));
            }
            return Task.CompletedTask;
        });
        Children.Add(status);
        Children.Add(new Panel { Children = { new ScrollViewer { Content = rows }, waiting } });
        Showing();
    }

    /// <summary>What the pane says of its program: in place of the charts while it has none, over them once it has.</summary>
    public string Said => said.Shown;

    /// <summary>A chart's row as laid out, its room round it included.</summary>
    private const double RowHigh = 44 + (2 * Gaps.Hair);

    /// <summary>The heights at which each of its charts ends whole, from its top (its words and a meter's heading over the
    /// first), at the width it was last measured at, whatever room it had then; a row's alone before it was first measured.</summary>
    private IReadOnlyList<double> rowEnds = [RowHigh];

    /// <summary>The height that shows its first chart whole with what stands over it.</summary>
    public double FirstRowHigh => rowEnds[0];

    /// <summary>The height that shows every chart, with the room under the last.</summary>
    public double WholeHigh { get; private set; } = RowHigh;

    /// <summary>The most of a room that ends at a chart's foot, its charts whole, or all of the pane; 0 where not even the
    /// first chart has room.</summary>
    public double WholeRowsWithin(double room) => room >= WholeHigh ? WholeHigh : rowEnds.LastOrDefault(end => end <= room);

    protected override Size MeasureOverride(Size availableSize)
    {
        // Read whole, as a short pane's own measure cuts the words over its rows.
        status.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        double over = (status.IsVisible ? status.DesiredSize.Height : 0) + rows.Margin.Top;
        Size measured = base.MeasureOverride(availableSize);
        // The rows stand in a scroller, so each reads whole: each chart's foot, or a row's room where none came yet.
        List<double> ends = [];
        foreach (Control row in rows.Children)
        {
            over += row.DesiredSize.Height;
            if (row is Grid)
            {
                ends.Add(over);
            }
        }
        rowEnds = ends.Count == 0 ? [over + RowHigh] : ends;
        WholeHigh = rowEnds[^1] + rows.Margin.Bottom;
        return measured;
    }

    /// <summary>The instruments charted, by name, with how many readings each line holds.</summary>
    public IReadOnlyDictionary<string, int> Charted => charts.ToDictionary(chart => chart.Key.Instrument, chart => chart.Value.Line.Count, StringComparer.Ordinal);

    /// <summary>The words shown beside an instrument's line, or null for one not charted.</summary>
    public string? ValueOf(string instrument) => charts.FirstOrDefault(chart => chart.Key.Instrument == instrument).Value?.Value.Text;

    /// <summary>Reads a program's metrics, or nothing (<paramref name="shown"/> null); without a program it says
    /// <paramref name="none"/>. One in a container (<paramref name="where"/>) is read through Passenger's tools there, the
    /// meters .NET ships alone. The same program again leaves its reading as it is.</summary>
    public void Show(string? shown, int? program, Words? none = null, ProfilePlace? where = null)
    {
        UiThread.Check();
        if (shown is null)
        {
            if (key is not null)
            {
                Stop();
            }
            Say(none ?? Words.Verbatim(string.Empty));
            return;
        }
        string next = string.Create(CultureInfo.InvariantCulture, $"{shown}\n{program}\n{where?.Where}");
        if (next == key)
        {
            return;
        }
        Stop();
        key = next;
        name = shown;
        if (program is not int id)
        {
            Say(none ?? TelemetryWords.NoProgram(Words.Verbatim(shown)));
            return;
        }
        process = id;
        place = where;
        meters.UnionWith([.. LiveMetrics.Shipped, LiveMetrics.Every]);
        if (Paused?.Invoke(id, where) == true)
        {
            held = true;
            Say(Refusals.MetricsWhilePaused(Words.Verbatim(shown)));
            return;
        }
        Say(TelemetryWords.WaitingForMetrics(Words.Verbatim(shown)));
        IdeErrors.Observe(FollowAsync(++follows, again: false));
    }

    /// <summary>The debugger's sessions changed: a program it held paused is read now it runs, and one it pauses is said to be
    /// paused over its charts until it runs again.</summary>
    public void DebuggerChanged()
    {
        UiThread.Check();
        if (key is null || fed || process == 0)
        {
            return;
        }
        bool paused = Paused?.Invoke(process, place) == true;
        if (paused)
        {
            Say(Refusals.MetricsWhilePaused(name));
        }
        else if (held)
        {
            held = false;
            Say(TelemetryWords.WaitingForMetrics(Words.Verbatim(name)));
            IdeErrors.Observe(FollowAsync(++follows, again: false));
        }
        else if (said.Equals(Refusals.MetricsWhilePaused(name)))
        {
            Say(charts.Count == 0 ? TelemetryWords.WaitingForMetrics(Words.Verbatim(name)) : Words.Verbatim(string.Empty));
        }
    }

    /// <summary>Charts what a source of its own feeds it (<see cref="Feed"/>: a game's monitors), or nothing
    /// (<paramref name="shown"/> null), saying <paramref name="waiting"/> until the first readings come and
    /// <paramref name="fedSaid"/> once they have. The same source again leaves its charts as they are.</summary>
    public void ShowFed(string? shown, Words waiting, Words fedSaid)
    {
        UiThread.Check();
        if (shown is null)
        {
            if (key is not null)
            {
                Stop();
            }
            return;
        }
        string next = $"{shown}\nfed";
        if (next == key)
        {
            return;
        }
        Stop();
        key = next;
        name = shown;
        fed = true;
        told = fedSaid;
        Say(waiting);
    }

    /// <summary>Readings a source of its own gave (<see cref="ShowFed"/>), each instrument's added to its line.</summary>
    public void Feed(IReadOnlyList<MetricReading> readings)
    {
        UiThread.Check();
        if (fed)
        {
            Take(readings);
        }
    }

    /// <summary>Whether its readings are fed it (<see cref="ShowFed"/>) rather than read from a program's runtime.</summary>
    private bool fed;

    /// <summary>What a fed source's charts say once its first readings come: how it feeds them.</summary>
    private Words? told;

    /// <summary>The source whose readings it is fed, while it is.</summary>
    public string? Feeding => fed ? name : null;

    /// <summary>Begins reading, in place of the session before (<paramref name="again"/>, with the meters published since).
    /// A start that failed is said at once: asked again, saying so, only while the runtime has yet to open its port (in a
    /// container, a few times, its tools saying no more); left to <see cref="DebuggerChanged"/> once the debugger pauses the
    /// program; else said and left. Let go of (<see cref="Stop"/>, a follow after it), it asks nothing more and says nothing.</summary>
    private async Task FollowAsync(int follow, bool again)
    {
        using IDisposable working = BackgroundWork.Scope();
        using CancellationTokenSource asked = new();
        CancellationTokenSource? dropped = asking;
        asking = asked;
        dropped?.Cancel();
        try
        {
            if (again && live is { } before)
            {
                live = null;
                await before.DisposeAsync();
                // Counted anew from the next session's start, no line of the last one's.
                foreach (Chart counted in charts.Values.Where(chart => chart.Kind == MetricKind.Change))
                {
                    counted.Line.Clear();
                }
            }
            long first = Stopwatch.GetTimestamp();
            bool waited = false;
            for (int attempt = 1; follow == follows; attempt++)
            {
                try
                {
                    LiveMetrics started = place is { } there ? await LiveMetrics.AttachAsync(process, there, Heard(follow), asked.Token)
                        : await LiveMetrics.AttachAsync(process, [.. meters], Heard(follow), wait =>
                        {
                            if (follow == follows)
                            {
                                waited = true;
                                Say(wait.Saying(name, ProfilerWords.ReadingMetrics));
                            }
                        }, asked.Token);
                    if (follow != follows)
                    {
                        await started.DisposeAsync();
                        return;
                    }
                    live = started;
                    if (waited && charts.Count == 0)
                    {
                        Say(TelemetryWords.WaitingForMetrics(Words.Verbatim(name)));
                    }
                    IdeErrors.Observe(EndedAsync(started, follow));
                    return;
                }
                catch (ProfilingException error)
                {
                    if (follow != follows)
                    {
                        return;
                    }
                    if (Paused?.Invoke(process, place) == true)
                    {
                        held = true;
                        Say(Refusals.MetricsWhilePaused(name));
                        return;
                    }
                    bool askAgain = place is null ? SessionStarts.AskAgain(error, Stopwatch.GetElapsedTime(first), HeldStart.PortLimit) : attempt < ContainerAttempts;
                    if (!askAgain)
                    {
                        Say(TelemetryWords.Failed(Words.Verbatim(name), RefusedException.Of(error)));
                        return;
                    }
                    Say(place is null ? TelemetryWords.WaitingForPort(Words.Verbatim(name)) : TelemetryWords.AskingAgain(Words.Verbatim(name), RefusedException.Of(error)));
                    await Task.Delay(TimeSpan.FromMilliseconds(200), asked.Token);
                }
            }
        }
        catch (OperationCanceledException) when (asked.IsCancellationRequested)
        {
            // Let go of as it asked: the pane follows another program, or none.
        }
        finally
        {
            if (asking == asked)
            {
                asking = null;
            }
        }
    }

    /// <summary>What the follow under way asks with, canceled as the pane lets go of it.</summary>
    private CancellationTokenSource? asking;

    /// <summary>How many times a program in a container is asked for its metrics, whose tools say only that they failed.</summary>
    private const int ContainerAttempts = 15;

    /// <summary>What a session hears, taken on the window's thread while it is still the pane's.</summary>
    private MetricsHeard Heard(int follow) => new(
        readings => UiThread.Post(() =>
        {
            if (follow == follows)
            {
                Take(readings);
            }
        }),
        meter => UiThread.Post(() =>
        {
            if (follow == follows && place is null && meters.Add(meter))
            {
                widen.Restart();
            }
        }),
        why => UiThread.Post(() =>
        {
            if (follow == follows)
            {
                Say(TelemetryWords.Failed(Words.Verbatim(name), Words.Verbatim(why)));
            }
        }));

    private async Task EndedAsync(LiveMetrics session, int follow)
    {
        await session.Ended;
        UiThread.Post(() =>
        {
            if (follow == follows && live == session)
            {
                live = null;
                Say(charts.Count == 0 ? TelemetryWords.EndedBefore(Words.Verbatim(name)) : TelemetryWords.EndedAfter(Words.Verbatim(name)));
            }
        });
    }

    /// <summary>Stops reading, the charts let go.</summary>
    public void Stop()
    {
        UiThread.Check();
        follows++;
        CancellationTokenSource? dropped = asking;
        asking = null;
        dropped?.Cancel();
        widen.Stop();
        if (live is { } session)
        {
            live = null;
            IdeErrors.Observe(LetGoAsync(session));
        }
        key = null;
        fed = false;
        told = null;
        held = false;
        process = 0;
        said = Words.Verbatim(string.Empty);
        meters.Clear();
        charts.Clear();
        headings.Clear();
        rows.Children.Clear();
        Showing();
    }

    /// <summary>Stops a session and lets go of its program, held as background work until its runtime took the stop, so
    /// what waits for the IDE to be quiet finds the session gone.</summary>
    private static async Task LetGoAsync(LiveMetrics session)
    {
        using IDisposable working = BackgroundWork.Scope();
        await session.DisposeAsync();
    }

    private void Say(Words words)
    {
        said = words;
        Showing();
    }

    /// <summary>The words in the charts' place while there are none, else over them.</summary>
    private void Showing()
    {
        bool none = charts.Count == 0;
        waiting.Say(said);
        waiting.IsVisible = none;
        ShownWords.Set(status, TextBlock.TextProperty, said);
        status.IsVisible = !none && !said.IsEmpty;
    }

    /// <summary>An interval's readings as one value an instrument: a counter's rates and a gauge's values summed across its
    /// series (a change where one of them is), a histogram's highest series' quantiles with how many all measured; a
    /// histogram that measured nothing has none (<see cref="MetricValue.Idle"/>). The Stats tab's lines and an agent's
    /// telemetry read the same.</summary>
    public static IReadOnlyList<MetricValue> Combined(IReadOnlyList<MetricReading> readings) =>
    [
        .. readings.GroupBy(reading => (reading.Meter, reading.Instrument)).Select(instrument =>
        {
            MetricReading one = instrument.First();
            MetricReading[] measured = [.. instrument.Where(reading => reading.Count is not 0)];
            double? counted = instrument.Any(reading => reading.Count is not null) ? instrument.Sum(reading => reading.Count ?? 0) : null;
            if (measured.Length == 0)
            {
                return new MetricValue(one.Meter, one.Instrument, one.Unit, one.Kind, 0, null, counted, Idle: true) { NamedIn = one.Named };
            }
            double value = one.Kind == MetricKind.Histogram ? measured.Max(reading => reading.Value) : measured.Sum(reading => reading.Value);
            double? upper = one.Kind == MetricKind.Histogram ? measured.Max(reading => reading.Upper ?? reading.Value) : null;
            MetricKind kind = measured.Any(reading => reading.Kind == MetricKind.Change) ? MetricKind.Change : one.Kind;
            return new MetricValue(one.Meter, one.Instrument, one.Unit, kind, value, upper, counted, Idle: false) { NamedIn = one.Named };
        }),
    ];

    /// <summary>An interval's readings, one value an instrument added to its line; the rows laid out again only as one comes.</summary>
    private void Take(IReadOnlyList<MetricReading> readings)
    {
        bool came = false;
        bool first = charts.Count == 0;
        foreach (MetricValue instrument in Combined(readings))
        {
            (string, string) named = (instrument.Meter, instrument.Instrument);
            if (instrument.Idle)
            {
                // A histogram that measured nothing this second has no median to draw: its line waits for the next.
                if (charts.TryGetValue(named, out Chart? idle))
                {
                    ShownWords.Set(idle.Value, TextBlock.TextProperty, TelemetryWords.NoneThisSecond);
                }
                continue;
            }
            if (!charts.TryGetValue(named, out Chart? chart) || chart.Kind != instrument.Kind)
            {
                charts[named] = chart = new Chart(instrument.Named, instrument.Unit, instrument.Kind, axis);
                came = true;
            }
            if (instrument.Upper is double high)
            {
                chart.Line.Add(instrument.Value, high);
            }
            else
            {
                chart.Line.Add(instrument.Value);
            }
            Words words = instrument.Said;
            if (chart.Value.Text != words.Shown)
            {
                ShownWords.Set(chart.Value, TextBlock.TextProperty, words);
            }
        }
        if (came)
        {
            Lay();
        }
        if (first && charts.Count > 0)
        {
            Say(fed && told is { } said ? said
                : TelemetryWords.ReadEverySecond(Words.Verbatim(name), Words.Verbatim(process.ToString(CultureInfo.InvariantCulture)), place is null ? "false" : "true"));
        }
    }

    /// <summary>Each meter's heading over its instruments: the shipped meters in their order, then the program's own by name.</summary>
    private void Lay()
    {
        rows.Children.Clear();
        foreach (IGrouping<string, KeyValuePair<(string Meter, string Instrument), Chart>> meter in charts
            .OrderBy(chart => ShippedOrder.GetValueOrDefault(chart.Key.Meter, ShippedOrder.Count))
            .ThenBy(chart => chart.Key.Meter, StringComparer.Ordinal).ThenBy(chart => chart.Key.Instrument, StringComparer.Ordinal)
            .GroupBy(chart => chart.Key.Meter))
        {
            if (!headings.TryGetValue(meter.Key, out TextBlock? heading))
            {
                headings[meter.Key] = heading = new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = meter.First().Value.Meter, Margin = new Thickness(0, Gaps.Normal, 0, Gaps.Hair) };
            }
            rows.Children.Add(heading);
            foreach (KeyValuePair<(string Meter, string Instrument), Chart> chart in meter)
            {
                rows.Children.Add(chart.Value.Row);
            }
        }
    }

    /// <summary>An instrument's value as a person reads it: a rate a second, a histogram's count a second, median and 95th
    /// percentile, how far a count went up or down.</summary>
    internal static Words Shown(MetricKind kind, string unit, double value, double? upper, double? counted = null) => (kind, counted, upper) switch
    {
        (MetricKind.Histogram, double count, double high) => TelemetryWords.CountedMedianUnder(Number(count), Amount(value, unit), Amount(high, unit)),
        (MetricKind.Histogram, double count, null) => TelemetryWords.CountedMedian(Number(count), Amount(value, unit)),
        (MetricKind.Histogram, null, double high) => TelemetryWords.MedianUnder(Amount(value, unit), Amount(high, unit)),
        (MetricKind.Histogram, null, null) => TelemetryWords.Median(Amount(value, unit)),
        (MetricKind.Rate, _, _) => TelemetryWords.PerSecond(Amount(value, unit)),
        (MetricKind.Change, _, _) => TelemetryWords.SinceReading(value > 0 ? "up" : value < 0 ? "down" : "same", Amount(Math.Abs(value), unit)),
        _ => Amount(value, unit),
    };

    /// <summary>A value in its unit's words: seconds as a while, bytes as their size, a counted thing's ({request}) as its
    /// number alone, any other unit as OpenTelemetry names it.</summary>
    private static Words Amount(double value, string unit) => unit switch
    {
        "s" => Durations.Words(TimeSpan.FromSeconds(value)),
        "By" => Sizes.Words((long)Math.Round(value)),
        "" or ['{', .., '}'] => Number(value),
        _ => TelemetryWords.InUnit(Number(value), unit),
    };

    private static Words Number(double value) => Numbers.Words(value, Math.Abs(value) >= 100 ? 0 : 2);

    /// <summary>An instrument's row: its name and latest value, then its line, a histogram's 95th percentile beside its median.</summary>
    private sealed class Chart
    {
        public Chart((Words Meter, Words Instrument) named, string unit, MetricKind kind, AxisColumn axis)
        {
            Kind = kind;
            Meter = named.Meter;
            Func<double, Words> amount = kind == MetricKind.Rate ? value => TelemetryWords.PerSecond(Amount(value, unit)) : value => Amount(value, unit);
            Func<double[], Words> reading = values => Shown(kind, unit, values[0], values.Length > 1 ? values[1] : null);
            Line = kind == MetricKind.Histogram
                ? new Sparkline(Kept, fromZero: true, fromRight: false, TokenKeys.Link, TokenKeys.Graph_2) { Least = 0, Unit = amount, ReadingWords = reading, Column = axis }
                : new Sparkline(Kept, fromZero: true, fromRight: false, TokenKeys.Link) { Least = 0, Unit = amount, ReadingWords = reading, Column = axis };
            ShownWords.Set(Line, Avalonia.Automation.AutomationProperties.NameProperty, named.Instrument);
            TextBlock title = new() { [ShownWords.TextProperty] = named.Instrument, TextTrimming = TextTrimming.CharacterEllipsis };
            ShownWords.Set(title, ToolTip.TipProperty, unit.Length > 0 ? TelemetryWords.MetricInUnitTip(named.Meter, named.Instrument, Words.Verbatim(unit))
                : TelemetryWords.MetricTip(named.Meter, named.Instrument));
            Value = MutedText.Caption(string.Empty);
            if (kind == MetricKind.Change)
            {
                ShownWords.Set(Value, ToolTip.TipProperty, TelemetryWords.SinceReadingTip);
            }
            StackPanel words = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0), Children = { title, Value } };
            Border frame = new() { Classes = { StyleClasses.Framed }, Child = Line, [Grid.ColumnProperty] = 1 };
            // The names whole in the column they share, up to 280, the line the rest: a narrow pane's lines give way, its names last.
            Row = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = Names, MaxWidth = 280 }, new ColumnDefinition(GridLength.Star) { MinWidth = ChartLeast } },
                Height = 44,
                Margin = new Thickness(0, Gaps.Hair),
                Children = { words, frame },
            };
        }

        /// <summary>Its meter, as the heading over its meter's instruments names it.</summary>
        public Words Meter { get; }
        public MetricKind Kind { get; }
        public Sparkline Line { get; }
        public TextBlock Value { get; }
        public Grid Row { get; }
    }
}

/// <summary>An instrument's value over an interval, its series taken as one (<see cref="MetricsPane.Combined"/>); a histogram
/// that measured nothing is <see cref="Idle"/>, with no value.</summary>
public sealed record MetricValue(string Meter, string Instrument, string Unit, MetricKind Kind, double Value, double? Upper, double? Counted, bool Idle)
{
    /// <summary>The words Passenger names its meter and itself in (<see cref="MetricReading.Named"/>); null for a program's.</summary>
    public (Words Meter, Words Instrument)? NamedIn { get; init; }

    /// <summary>Its meter and itself as a person reads them.</summary>
    public (Words Meter, Words Instrument) Named => NamedIn ?? (Words.Verbatim(Meter), Words.Verbatim(Instrument));

    /// <summary>Its value as a person reads it, as the Stats tab says it.</summary>
    public Words Said => Idle ? TelemetryWords.NoneThisSecond : MetricsPane.Shown(Kind, Unit, Value, Upper, Counted);
}
