using System.Diagnostics.Tracing;
using System.Globalization;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>An instrument's value over its last interval, as the runtime's metrics told it (one series of its tags): a
/// counter's rate a second, a gauge's or an up-down counter's value (or its change alone, <see cref="MetricKind.Change"/>), a
/// histogram's median and 95th percentile, each in the instrument's unit, with how many it measured (<paramref name="Count"/>;
/// none measured, no median).</summary>
public sealed record MetricReading(string Meter, string Instrument, string Unit, MetricKind Kind, string Tags, double Value, double? Upper, double? Count = null)
{
    /// <summary>The meter and the instrument as a person reads them, where Passenger names them in words of its own (a Godot
    /// game's monitors); null for a program's, read as it names them.</summary>
    public (Words Meter, Words Instrument)? Named { get; init; }
}

/// <summary>What an instrument measures, as its readings say it.</summary>
public enum MetricKind
{
    /// <summary>A counter: its rate a second.</summary>
    Rate,

    /// <summary>A gauge or an up-down counter: its value.</summary>
    Gauge,

    /// <summary>An up-down counter the program made before the session: how far it went up or down since the session began,
    /// as its runtime counts it from there and tells nothing of what it stood at.</summary>
    Change,

    /// <summary>A histogram: its median, its 95th percentile beside.</summary>
    Histogram,
}

/// <summary>What a program's metrics told of their session, on the thread that reads them: each interval's readings together,
/// a meter of the program's that the session does not read, and why the runtime refused the session.</summary>
public sealed record MetricsHeard(Action<IReadOnlyList<MetricReading>> Collected, Action<string> Published, Action<string> Refused)
{
    /// <summary>The program has more than the session asked its runtime to tell of, the rest left out.</summary>
    public Action<MetricsLimit>? Limited { get; init; }
}

/// <summary>What a session's runtime tells no more than so many of, as each costs the program memory.</summary>
public enum MetricsLimit
{
    /// <summary>Series of every kind (<see cref="LiveMetrics.MaxTimeSeries"/>).</summary>
    Series,

    /// <summary>A histogram's series (<see cref="LiveMetrics.MaxHistograms"/>).</summary>
    Histograms,
}

/// <summary>A running .NET program's System.Diagnostics.Metrics instruments heard live with no change to it: the runtime's
/// MetricsEventSource over an EventPipe session at its own diagnostic port, every second, for the meters a caller names.
/// Nothing is asked of the program while no one looks: the session lasts from <see cref="AttachAsync"/> to
/// <see cref="DisposeAsync"/>. Where another tool reads them already, the runtime refuses the session, saying so.</summary>
public sealed class LiveMetrics : IAsyncDisposable
{
    /// <summary>The most time series a program's runtime tells one session of.</summary>
    public const int MaxTimeSeries = 1000;

    /// <summary>The most of those that are histograms', each of which has the program keep its measurements by size.</summary>
    public const int MaxHistograms = 10;

    private const string Provider = "System.Diagnostics.Metrics";

    /// <summary>The meters every service has as .NET and ASP.NET Core ship them.</summary>
    public static readonly IReadOnlyList<string> Shipped =
        ["Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.Routing", "System.Net.Http", "System.Runtime"];

    /// <summary>Asked beside other meters, every meter the program has and makes, which a runtime from .NET 9 on takes; one
    /// before reads only those named, the rest told of (<see cref="MetricsHeard.Published"/>).</summary>
    public const string Every = "*";

    private readonly LiveSession session;

    private LiveMetrics(LiveSession session) => this.session = session;

    /// <inheritdoc cref="LiveSession.Ended"/>
    public Task Ended => session.Ended;

    /// <summary>The session id a program in a container is read under, the same for every Passenger there.</summary>
    public const string ContainerSession = "passenger-container-metrics";

    /// <summary>The runtime's metrics of <paramref name="meters"/> asked under a session id: its messages, time series and
    /// instruments published, at the interval and limits dotnet-counters asks for.</summary>
    public static EventPipeProvider[] Providers(string session, IReadOnlyCollection<string> meters) =>
    [
        new EventPipeProvider(Provider, EventLevel.Informational, 0x7, new Dictionary<string, string>
        {
            ["SessionId"] = session,
            ["Metrics"] = string.Join(',', meters.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
            ["RefreshInterval"] = "1",
            ["MaxTimeSeries"] = MaxTimeSeries.ToString(CultureInfo.InvariantCulture),
            ["MaxHistograms"] = MaxHistograms.ToString(CultureInfo.InvariantCulture),
        }),
    ];

    /// <summary>Starts hearing a running program's instruments of <paramref name="meters"/> at its diagnostic port, once it is
    /// past its start where its runtime could hang (<paramref name="waiting"/> told what it waits for). A program gone, with
    /// no port to reach, or whose runtime takes no session in time, is a <see cref="ProfilingException"/> saying why
    /// (<see cref="SessionStarts"/>).</summary>
    public static async Task<LiveMetrics> AttachAsync(int processId, IReadOnlyCollection<string> meters, MetricsHeard heard, Action<SessionWait>? waiting = null,
        CancellationToken cancel = default)
    {
        string session = Guid.NewGuid().ToString();
        return new LiveMetrics(await LiveSession.AtPortAsync(processId, Providers(session, meters), circularBufferMB: 16, ProfilerWords.MetricsUnread,
            source => Hear(source, session, meters, heard), waiting, cancel));
    }

    /// <summary>Starts hearing a program in a container (<paramref name="place"/>) through Passenger's tools there (their
    /// <see cref="ContainerToolsWords.Trace"/> with <see cref="ContainerToolsWords.Metrics"/>: the meters .NET ships, at the
    /// program's own diagnostic port, its stream on their output). Tools that cannot start or reach it are a
    /// <see cref="ProfilingException"/> with their last word.</summary>
    public static async Task<LiveMetrics> AttachAsync(int processId, ProfilePlace place, MetricsHeard heard, CancellationToken cancel = default) =>
        new(await LiveSession.InContainerAsync(processId, place, ContainerToolsWords.Metrics, ProfilerWords.ReadingMetrics,
            source => Hear(source, ContainerSession, Shipped, heard), cancel));

    /// <summary>A stream's events heard, each interval's readings told together, then the meters published by its end that the
    /// session reads nothing of.</summary>
    private static void Hear(EventPipeEventSource source, string session, IReadOnlyCollection<string> meters, MetricsHeard heard)
    {
        HashSet<string> asked = new(meters, StringComparer.Ordinal);
        List<MetricReading> interval = [];
        HashSet<string> unread = new(StringComparer.Ordinal);
        HashSet<string> told = new(StringComparer.Ordinal);
        UpDownCounters counters = new();
        source.Dynamic.All += data =>
        {
            if (data.ProviderName != Provider)
            {
                return;
            }
            if (Read(data, session, counters) is { } reading)
            {
                interval.Add(reading);
            }
            else if (Refusal(data, session) is { } why)
            {
                heard.Refused(why);
            }
            else if (Ours(data, session))
            {
                Told(data);
            }
        };

        void Told(TraceEvent data)
        {
            switch (data.EventName)
            {
                case "InitialInstrumentEnumerationComplete":
                    counters.Listening = true;
                    break;
                case "InstrumentPublished" when data.PayloadByName("meterName") is string meter && !asked.Contains(meter):
                    unread.Add(meter);
                    break;
                // Said of an instrument just published, where the session reads its meter.
                case "BeginInstrumentReporting" when data.PayloadByName("meterName") is string meter:
                    unread.Remove(meter);
                    counters.Began(data);
                    break;
                case "TimeSeriesLimitReached":
                    heard.Limited?.Invoke(MetricsLimit.Series);
                    break;
                case "HistogramLimitReached":
                    heard.Limited?.Invoke(MetricsLimit.Histograms);
                    break;
                // CollectionStop, a stop of its task as the trace names it.
                case "Collection/Stop" or "CollectionStop":
                    if (interval.Count > 0)
                    {
                        heard.Collected([.. interval]);
                        interval.Clear();
                    }
                    foreach (string meter in unread.Where(told.Add))
                    {
                        heard.Published(meter);
                    }
                    unread.Clear();
                    break;
            }
        }
    }

    /// <summary>A session's up-down counters, told apart by whether the value its runtime tells is the count itself: one the
    /// program observes, or made once the session listened, which counted all of it; any other's is counted from there.</summary>
    private sealed class UpDownCounters
    {
        private readonly HashSet<(object?, object?, object?)> whole = [];

        /// <summary>Whether the session has gone through the instruments there as it began.</summary>
        public bool Listening { get; set; }

        /// <summary>An instrument the session begins to read.</summary>
        public void Began(TraceEvent data)
        {
            if (Listening || data.PayloadByName("instrumentType") is string type && type.StartsWith("Observable", StringComparison.Ordinal))
            {
                whole.Add(Named(data));
            }
        }

        public MetricKind KindOf(TraceEvent data) => whole.Contains(Named(data)) ? MetricKind.Gauge : MetricKind.Change;

        /// <summary>An instrument by its meter, its name and the number a runtime from .NET 9 on gives it.</summary>
        private static (object?, object?, object?) Named(TraceEvent data) =>
            (data.PayloadByName("meterName"), data.PayloadByName("instrumentName"), data.PayloadByName("instrumentId"));
    }

    private static bool Ours(TraceEvent data, string session) => data.PayloadByName("sessionId") as string == session;

    /// <summary>One of MetricsEventSource's readings of this session; null for another event, or one with no value.</summary>
    private static MetricReading? Read(TraceEvent data, string session, UpDownCounters counters)
    {
        if (!Ours(data, session) || data.PayloadByName("meterName") is not string meter || data.PayloadByName("instrumentName") is not string instrument)
        {
            return null;
        }
        string unit = data.PayloadByName("unit") as string ?? string.Empty;
        string tags = data.PayloadByName("tags") as string ?? string.Empty;
        return data.EventName switch
        {
            "CounterRateValuePublished" when Number(data.PayloadByName("rate")) is double rate => new MetricReading(meter, instrument, unit, MetricKind.Rate, tags, rate, null),
            // An up-down counter's level is its value (.NET 8 on); a runtime before told its change alone.
            "UpDownCounterRateValuePublished" when Number(data.PayloadByName("value")) is double level => new MetricReading(meter, instrument, unit, counters.KindOf(data), tags, level, null),
            "UpDownCounterRateValuePublished" when Number(data.PayloadByName("rate")) is double rate => new MetricReading(meter, instrument, unit, MetricKind.Rate, tags, rate, null),
            "GaugeValuePublished" when Number(data.PayloadByName("lastValue")) is double last => new MetricReading(meter, instrument, unit, MetricKind.Gauge, tags, last, null),
            "HistogramValuePublished" when data.PayloadByName("quantiles") is string quantiles && Quantile(quantiles, "0.5") is double median
                => new MetricReading(meter, instrument, unit, MetricKind.Histogram, tags, median, Quantile(quantiles, "0.95"), Number(data.PayloadByName("count"))),
            "HistogramValuePublished" when Number(data.PayloadByName("count")) is 0 => new MetricReading(meter, instrument, unit, MetricKind.Histogram, tags, 0, null, 0),
            _ => null,
        };
    }

    /// <summary>Why the runtime refused this session, in its own terms; null for any other event.</summary>
    private static string? Refusal(TraceEvent data, string session) => data.EventName switch
    {
        "MultipleSessionsNotSupportedError" when data.PayloadByName("runningSessionId") is string running && running != session
            => "Another tool reads this program's metrics, which its runtime lets one session at a time do",
        "Error" when Ours(data, session) && data.PayloadByName("errorMessage") is string { Length: > 0 } message => message.Split('\n')[0].Trim(),
        _ => null,
    };

    /// <summary>A quantile of a histogram's ("0.5=1.2;0.95=3.4;0.99=5.6"), or null where it says none.</summary>
    private static double? Quantile(string quantiles, string named)
    {
        foreach (string part in quantiles.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = part.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0 && part[..equals] == named)
            {
                return Number(part[(equals + 1)..]);
            }
        }
        return null;
    }

    /// <summary>A value as the event writes it (a number, or a number in words); null for none, or a number that is none.</summary>
    private static double? Number(object? value) => value switch
    {
        int number => number,
        long number => number,
        double number when double.IsFinite(number) => number,
        string said when double.TryParse(said, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) => number,
        _ => null,
    };

    /// <inheritdoc cref="LiveSession.DisposeAsync"/>
    public ValueTask DisposeAsync() => session.DisposeAsync();
}
