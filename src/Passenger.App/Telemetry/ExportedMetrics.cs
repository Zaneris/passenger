using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Google.Protobuf;
using Passenger.App.Aspire;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Telemetry;

/// <summary>One program's opt-in OTLP/HTTP destination. The dashboard's read API has no metrics stream. Keep a bounded
/// history here while the program runs, including before the page first opens. Only a visible page subscribes to changes.
/// A new start gets a new loopback port, key and history, even for two copies of the same project.</summary>
internal sealed class ExportedMetrics : IDisposable
{
    private const int MaximumSeries = 128;
    private const int MaximumPoints = 8192;
    private const int MaximumBody = 1024 * 1024;
    private const string Protobuf = "application/x-protobuf";
    private readonly Lock gate = new();
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource closing = new();
    private readonly byte[] key;
    private readonly Func<string, string> mask;
    private readonly Dictionary<ExportedSeries, Queue<Reading>> retained = [];
    private readonly record struct Reading(long Sequence, double Value, MetricSample? Sample);
    private long sequence;
    private bool full;
    private bool failed;
    private bool queued;
    private int clients;

    public ExportedMetrics(Dictionary<string, string> variables, IReadOnlyDictionary<string, string> own)
    {
        string secret = RandomNumberGenerator.GetHexString(64);
        key = Encoding.ASCII.GetBytes(secret);
        mask = ContainerSecrets.Masking(known: [secret]);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string endpoint = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{OtlpEnvironment.MetricsPath}");
        OtlpEnvironment.OfferMetrics(variables, own, endpoint, secret);
        // Not held: the listener waits for exports for the entire run.
        IdeErrors.Observe(BackgroundWork.Unheld(ListenAsync));
    }

    public event EventHandler? Changed;

    private async Task ListenAsync()
    {
        try
        {
            await Accepting.EachAsync(listener.AcceptTcpClientAsync, Serve, listener.Stop, "Run OTLP metrics", closing.Token);
        }
        catch (InvalidOperationException) when (closing.IsCancellationRequested)
        {
            // A failed start can close the listener before its first accept.
        }
        if (!closing.IsCancellationRequested)
        {
            Failed();
        }
    }

    private void Serve(TcpClient client)
    {
        if (Interlocked.Increment(ref clients) > 4)
        {
            Interlocked.Decrement(ref clients);
            client.Dispose();
            return;
        }
        IdeErrors.Observe(ServeAsync(client));
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            await using AspireExecutionConnection request = new(client, closing.Token);
            bool authenticated = false;
            try
            {
                await request.ReadHeadAsync();
                if (request.Method != "POST" || request.Path != OtlpEnvironment.MetricsPath)
                {
                    request.StatusCode = 404;
                }
                else if (request.Header(OtlpEnvironment.MetricsKey) is not [string sent] ||
                    !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(sent), key))
                {
                    request.StatusCode = 401;
                }
                else
                {
                    authenticated = true;
                    if (request.Header("Content-Type") is not [string type] || !type.Split(';', 2)[0].Trim().Equals(Protobuf, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new AspireExecutionConnection.RequestException(415);
                    }
                    byte[] body = await request.ReadBodyAsync();
                    Take(request.Header("Content-Encoding") switch
                    {
                        [] => body,
                        [string encoding] when encoding.Equals("gzip", StringComparison.OrdinalIgnoreCase) => Inflated(body),
                        _ => throw new AspireExecutionConnection.RequestException(415),
                    });
                    request.ResponseHeaders["Content-Type"] = Protobuf;
                }
            }
            catch (Exception refusal) when (refusal is AspireExecutionConnection.RequestException or InvalidProtocolBufferException or InvalidDataException or PastMostException)
            {
                request.StatusCode = refusal switch
                {
                    AspireExecutionConnection.RequestException reason => reason.StatusCode,
                    PastMostException => 413,
                    _ => 400,
                };
                if (authenticated)
                {
                    Failed();
                }
            }
            // An empty protobuf message is a successful ExportMetricsServiceResponse.
            await request.WriteResponseAsync([]);
            await request.CloseAsync();
        }
        catch (Exception ended) when (ended is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The exporter or its run went away.
        }
        finally
        {
            Interlocked.Decrement(ref clients);
        }
    }

    private static byte[] Inflated(byte[] body)
    {
        using Stream input = Streams.Unpacking(new MemoryStream(body), Packing.GZip, MaximumBody, TelemetryWords.ExportedMetrics);
        using MemoryStream unpacked = new();
        input.CopyTo(unpacked);
        return unpacked.ToArray();
    }

    private void Take(byte[] body)
    {
        (ExportedSeries Series, double Value, MetricSample? Sample)[] points = [.. OtlpPoints.Read(body, mask).Take(MaximumPoints + 1)];
        if (points.Length > MaximumPoints)
        {
            throw new AspireExecutionConnection.RequestException(413);
        }
        lock (gate)
        {
            if (closing.IsCancellationRequested)
            {
                return;
            }
            failed = false;
            foreach ((ExportedSeries series, double value, MetricSample? sample) in points)
            {
                if (!retained.TryGetValue(series, out Queue<Reading>? line))
                {
                    if (retained.Count >= MaximumSeries)
                    {
                        full = true;
                        continue;
                    }
                    retained[series] = line = new(MetricsPane.Kept);
                }
                if (line.Count == MetricsPane.Kept)
                {
                    line.Dequeue();
                }
                line.Enqueue(new Reading(++sequence, value, sample));
            }
            Notify();
        }
    }

    private void Failed()
    {
        lock (gate)
        {
            if (closing.IsCancellationRequested)
            {
                return;
            }
            failed = true;
            Notify();
        }
    }

    /// <summary>At most one landing pending, whichever page is listening when it lands.</summary>
    private void Notify()
    {
        if (!queued && Changed is not null)
        {
            queued = true;
            UiThread.Post(() =>
            {
                lock (gate)
                {
                    queued = false;
                }
                Changed?.Invoke(this, EventArgs.Empty);
            });
        }
    }

    /// <summary>The readings since the visible page last caught up, or the retained history when first shown.</summary>
    public Words Read(ref long through, out List<(ExportedSeries Series, double[] Values, MetricSample? Sample)> readings)
    {
        lock (gate)
        {
            long previous = through;
            readings = [];
            foreach ((ExportedSeries series, Queue<Reading> line) in retained)
            {
                double[] added = [.. line.Where(point => point.Sequence > previous).Select(point => point.Value)];
                if (added.Length != 0)
                {
                    readings.Add((series, added, line.LastOrDefault(point => point.Sample is not null).Sample));
                }
            }
            through = sequence;
            return failed ? TelemetryWords.ExportFailed : full ? TelemetryWords.SeriesLimit(MaximumSeries)
                : sequence == 0 ? TelemetryWords.WaitingForExport : TelemetryWords.ExportedReadings;
        }
    }

    /// <summary>Close the endpoint as the program ends. True if a kept dashboard has readings to show.</summary>
    public bool Finish()
    {
        if (!closing.IsCancellationRequested)
        {
            closing.Cancel();
            listener.Dispose();
        }
        lock (gate)
        {
            return retained.Count != 0;
        }
    }

    public void Dispose()
    {
        Finish();
        lock (gate)
        {
            retained.Clear();
            Changed = null;
        }
    }
}
