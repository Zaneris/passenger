using System.Diagnostics.Tracing;
using System.Globalization;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing;

namespace Passenger.Profiler;

/// <summary>An instrument's value over its last interval, as the runtime's metrics told it (one series of its tags): a
/// counter's rate a second, a gauge's or an up-down counter's value, a histogram's median and 95th percentile, each in the
/// instrument's unit, with how many it measured (<paramref name="Count"/>; none measured, no median).</summary>
public sealed record MetricReading(string Meter, string Instrument, string Unit, MetricKind Kind, string Tags, double Value, double? Upper, double? Count = null);

/// <summary>What an instrument measures, as its readings say it.</summary>
public enum MetricKind
{
    /// <summary>A counter: its rate a second.</summary>
    Rate,

    /// <summary>A gauge or an up-down counter: its value.</summary>
    Gauge,

    /// <summary>A histogram: its median, its 95th percentile beside.</summary>
    Histogram,
}

/// <summary>What a program's metrics told of their session, on the thread that reads them: each interval's readings together,
/// a meter of the program's that the session does not read, and why the runtime refused the session.</summary>
public sealed record MetricsHeard(Action<IReadOnlyList<MetricReading>> Collected, Action<string> Published, Action<string> Refused);

/// <summary>A running .NET program's System.Diagnostics.Metrics instruments heard live with no change to it: the runtime's
/// MetricsEventSource over an EventPipe session at its own diagnostic port, every second, for the meters a caller names.
/// Nothing is asked of the program while no one looks: the session lasts from <see cref="AttachAsync"/> to
/// <see cref="DisposeAsync"/>. Where another tool reads them already, the runtime refuses the session, saying so.</summary>
public sealed class LiveMetrics : IAsyncDisposable
{
    private const string Provider = "System.Diagnostics.Metrics";

    /// <summary>The meters every service has as .NET and ASP.NET Core ship them.</summary>
    public static readonly IReadOnlyList<string> Shipped =
        ["Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Server.Kestrel", "Microsoft.AspNetCore.Routing", "System.Net.Http", "System.Runtime"];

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
            ["MaxTimeSeries"] = "1000",
            ["MaxHistograms"] = "10",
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

    /// <summary>A stream's events heard, each interval's readings told together.</summary>
    private static void Hear(EventPipeEventSource source, string session, IReadOnlyCollection<string> meters, MetricsHeard heard)
    {
        HashSet<string> asked = new(meters, StringComparer.Ordinal);
        List<MetricReading> interval = [];
        HashSet<string> told = new(StringComparer.Ordinal);
        Dictionary<(string Meter, string Instrument), string> types = [];
        Dictionary<(string Meter, string Instrument, string Tags), double> dips = [];
        source.Dynamic.All += data =>
        {
            if (data.ProviderName != Provider)
            {
                return;
            }
            if (Read(data, session) is { } reading)
            {
                interval.Add(Leveled(data, reading, types, dips));
            }
            // CollectionStop, a stop of its task as the trace names it.
            else if (data.EventName is "Collection/Stop" or "CollectionStop" && Ours(data, session) && interval.Count > 0)
            {
                heard.Collected([.. interval]);
                interval.Clear();
            }
            else if (data.EventName == "InstrumentPublished" && Ours(data, session) && data.PayloadByName("meterName") is string meter)
            {
                if (data.PayloadByName("instrumentName") is string instrument && data.PayloadByName("instrumentType") is string type)
                {
                    types[(meter, instrument)] = type;
                }
                if (!asked.Contains(meter) && told.Add(meter))
                {
                    heard.Published(meter);
                }
            }
            else if (Refusal(data, session) is { } why)
            {
                heard.Refused(why);
            }
        };
    }

    /// <summary>A count of things under way as its runtime tells a plain up-down counter's level: the sum of the deltas it
    /// heard, from nothing, since this session began — not the level the count stood at then. The backtick keeps an
    /// observable one out, whose type is named ObservableUpDownCounter and whose level the app itself reports.</summary>
    private const string UpDownCounter = "UpDownCounter`";

    /// <summary>A reading of a count of things under way, raised by the least dip of its series below zero: a thing under
    /// way as the reading starts is counted as it ends and not as it began (its coming was never heard), which dips the
    /// sum below zero without the count's doing, so the dip is the level the count stood at when the session began — held
    /// for the series and taken off every reading of it, so one after stands as far above it. An instrument whose level
    /// the app itself reports (an observable one, a gauge) is told as it is, below zero included.</summary>
    private static MetricReading Leveled(TraceEvent data, MetricReading reading, Dictionary<(string Meter, string Instrument), string> types,
        Dictionary<(string Meter, string Instrument, string Tags), double> dips)
    {
        if (data.EventName != "UpDownCounterRateValuePublished" || reading.Kind != MetricKind.Gauge
            || types.GetValueOrDefault((reading.Meter, reading.Instrument)) is not { } type
            || !type.StartsWith(UpDownCounter, StringComparison.Ordinal))
        {
            return reading;
        }
        (string Meter, string Instrument, string Tags) series = (reading.Meter, reading.Instrument, reading.Tags);
        double dip = Math.Min(dips.GetValueOrDefault(series), reading.Value);
        dips[series] = dip;
        return dip < 0 ? reading with { Value = reading.Value - dip } : reading;
    }

    private static bool Ours(TraceEvent data, string session) => data.PayloadByName("sessionId") as string == session;

    /// <summary>One of MetricsEventSource's readings of this session; null for another event, or one with no value.</summary>
    internal static MetricReading? Read(TraceEvent data, string session)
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
            "UpDownCounterRateValuePublished" when Number(data.PayloadByName("value")) is double level => new MetricReading(meter, instrument, unit, MetricKind.Gauge, tags, level, null),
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
