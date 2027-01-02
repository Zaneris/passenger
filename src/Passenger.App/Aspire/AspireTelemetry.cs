using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>View-scoped Dashboard streams. Snapshots are bounded recent history, not lossless telemetry storage.</summary>
public static class AspireTelemetry
{
    /// <summary>How long a snapshot's read is given before it is said to have run out of time.</summary>
    private static readonly TimeSpan SnapshotLimit = TimeSpan.FromSeconds(30);

    /// <summary>Calls back on the reader thread with what each envelope changed of the recent logs kept, until canceled. Does
    /// not retry.</summary>
    public static Task WatchLogsAsync(Uri baseUri, string dashboardApiKey,
        Action<AspireLogBatch> changed, CancellationToken cancel)
        => LogsAsync(baseUri, dashboardApiKey, new RecentLogs(), changed, cancel);

    /// <summary>Reads bounded recent logs without opening a live stream. An unresolved OTLP resource filter returns no records; call again explicitly to refresh.</summary>
    public static async Task<IReadOnlyList<AspireStructuredLog>> ReadLogsAsync(Uri baseUri, string dashboardApiKey,
        string? resource = null, string? traceId = null, int limit = 200, CancellationToken cancel = default)
    {
        RecentLogs kept = new();
        await LogsAsync(baseUri, dashboardApiKey, kept, _ => { }, cancel, follow: false,
            SnapshotQuery(resource, traceId, Math.Clamp(limit, 1, AspireClient.LogLimit))).ConfigureAwait(false);
        return kept.Kept;
    }

    private static Task LogsAsync(Uri baseUri, string dashboardApiKey, RecentLogs logs,
        Action<AspireLogBatch> changed, CancellationToken cancel, bool follow = true, string? query = null)
    {
        ArgumentNullException.ThrowIfNull(changed);
        AspireRecords records = new(dashboardApiKey);
        return ReadAsync(baseUri, dashboardApiKey, "logs", envelope =>
        {
            List<AspireStructuredLog> added = [];
            List<AspireStructuredLog> evicted = [];
            foreach ((JsonElement row, string resource, string service, _) in Records(records, envelope, "resourceLogs", "scopeLogs", "logRecords"))
            {
                (byte[] json, string resourceName, string serviceName) = records.Log(row, resource, service);
                added.Add(logs.Add(json, resourceName, serviceName, resource, evicted));
            }
            changed(new AspireLogBatch(added, evicted));
        }, cancel, follow, query);
    }

    /// <summary>The recent logs a reader keeps, oldest first, within the dashboard's bounds: each log counted as it comes and
    /// goes (its bytes, its resource), so a log costs what it adds, never a look over all those kept.</summary>
    private sealed class RecentLogs
    {
        private readonly Queue<(AspireStructuredLog Log, string Resource, int Bytes)> logs = new();
        private readonly Dictionary<string, int> resources = new(StringComparer.Ordinal);
        private int bytes;
        private long heard;

        public IReadOnlyList<AspireStructuredLog> Kept => Array.AsReadOnly(logs.Select(item => item.Log).ToArray());

        /// <summary>Keeps a log, the oldest past the bounds evicted into <paramref name="evicted"/>, oldest first.</summary>
        public AspireStructuredLog Add(byte[] json, string resourceName, string serviceName, string resource, List<AspireStructuredLog> evicted)
        {
            AspireStructuredLog log = new(json, resourceName, serviceName) { Sequence = ++heard };
            int size = json.Length;
            logs.Enqueue((log, resource, size));
            bytes += size;
            resources[resource] = resources.GetValueOrDefault(resource) + 1;
            while (logs.Count > AspireClient.LogLimit || bytes > AspireClient.ResponseByteLimit || resources.Count > AspireClient.ResourceLimit)
            {
                (AspireStructuredLog old, string from, int oldBytes) = logs.Dequeue();
                bytes -= oldBytes;
                if (resources[from] == 1)
                {
                    resources.Remove(from);
                }
                else
                {
                    resources[from]--;
                }
                evicted.Add(old);
            }
            return log;
        }
    }

    /// <summary>Assembles recent traces by trace/span identity. Late spans update retained traces; evicted spans are not recovered.</summary>
    public static Task WatchTracesAsync(Uri baseUri, string dashboardApiKey,
        Action<IReadOnlyList<AspireTrace>> changed, CancellationToken cancel)
        => TracesAsync(baseUri, dashboardApiKey, changed, cancel);

    /// <summary>Reads bounded recent traces, or one trace with all retained spans, without CLI subprocesses. An unresolved OTLP resource filter returns no recent traces; missing explicit trace IDs remain errors.</summary>
    public static async Task<IReadOnlyList<AspireTrace>> ReadTracesAsync(Uri baseUri, string dashboardApiKey,
        string? resource = null, string? traceId = null, int limit = 10, CancellationToken cancel = default)
    {
        ValidateTraceId(traceId);
        IReadOnlyList<AspireTrace> result = [];
        await TracesAsync(baseUri, dashboardApiKey, traces => result = traces, cancel, follow: false,
            SnapshotQuery(resource, null, Math.Clamp(limit, 1, AspireClient.TraceLimit)), traceId).ConfigureAwait(false);
        return resource is null ? result : Array.AsReadOnly(result.Where(trace => trace.Spans.Any(span => Telemetry.TelemetrySource.Of(span.Service, span.Source, resource))).ToArray());
    }

    private static Task TracesAsync(Uri baseUri, string dashboardApiKey,
        Action<IReadOnlyList<AspireTrace>> changed, CancellationToken cancel, bool follow = true, string? query = null, string? requestedTraceId = null)
    {
        ArgumentNullException.ThrowIfNull(changed);
        RecentTraces traces = new();
        AspireRecords records = new(dashboardApiKey);
        return ReadAsync(baseUri, dashboardApiKey, follow ? "spans" : requestedTraceId is null ? "traces" : $"traces/{requestedTraceId.ToLowerInvariant()}", envelope =>
        {
            Span<char> identity = stackalloc char[32];
            foreach ((JsonElement row, string resource, string service, string? activitySource) in Records(records, envelope, "resourceSpans", "scopeSpans", "spans"))
            {
                string traceId = traces.Known(records.RequiredIdentity(row, "traceId", identity));
                string spanId = new(records.RequiredIdentity(row, "spanId", identity[..16]));
                ulong start = records.Nanoseconds(row, "startTimeUnixNano");
                ulong end = records.Nanoseconds(row, "endTimeUnixNano");
                if (end < start)
                {
                    throw new AspireDataException(AspireWords.TelemetrySpanBackwards);
                }
                int status = JsonMembers.Number(JsonMembers.Value(row, "status"), "code") ?? 0;
                (byte[] json, string writtenSpanId, string? parentSpanId, string? name, string source, string writtenService) =
                    records.Span(row, resource, service, traceId, spanId, start, end, status);
                AspireSpan span = new(json, writtenSpanId, parentSpanId, name, source, writtenService) { ActivitySource = activitySource };
                traces.Add(traceId, new KeptSpan(span, spanId, resource, start, end, json.Length, status == 2));
            }
            changed(traces.Snapshot());
        }, cancel, follow, query);
    }

    /// <summary>A span a reader keeps, with what its trace is made from and what its bounds count, each read once.</summary>
    private readonly record struct KeptSpan(AspireSpan Span, string Id, string Source, ulong Start, ulong End, int Bytes, bool Failed);

    /// <summary>The recent traces a reader keeps, newest first, within the dashboard's bounds: each span counted as it comes
    /// and goes (its bytes, its resource), each trace moved to the front in place and made again only when an envelope
    /// touched it. One over its share of the bounds keeps its root and its first spans, others kept or not (#4164).</summary>
    private sealed class RecentTraces
    {
        private sealed class Kept(LinkedListNode<string> place)
        {
            public LinkedListNode<string> Place { get; } = place;
            public Dictionary<string, KeptSpan> Spans { get; } = new(StringComparer.Ordinal);
            public AspireTrace? Made { get; set; }

            /// <summary>Its spans' bytes, together.</summary>
            public int Bytes { get; set; }

            /// <summary>Its spans by when they began, once it is over what is kept of one and its later ones go.</summary>
            public SortedSet<(ulong Start, string Id)>? Order { get; set; }

            /// <summary>How many spans went so, when the last of them ended, and whether one failed: the trace's still.</summary>
            public (int Count, ulong End, bool Failed) Let { get; set; }
        }

        private readonly Dictionary<string, Kept> traces = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Kept>.AlternateLookup<ReadOnlySpan<char>> byChars;
        private readonly LinkedList<string> recent = new();
        private readonly Dictionary<string, int> sources = new(StringComparer.Ordinal);
        private int bytes;
        private int count;

        public RecentTraces()
        {
            byChars = traces.GetAlternateLookup<ReadOnlySpan<char>>();
        }

        /// <summary>A trace's id as the trace kept has it, made a string only for a trace not kept.</summary>
        public string Known(ReadOnlySpan<char> traceId) => byChars.TryGetValue(traceId, out string? kept, out _) ? kept : new string(traceId);

        public void Add(string traceId, KeptSpan span)
        {
            if (traces.TryGetValue(traceId, out Kept? kept))
            {
                recent.Remove(kept.Place);
                recent.AddFirst(kept.Place);
            }
            else
            {
                traces.Add(traceId, kept = new Kept(recent.AddFirst(traceId)));
            }
            if (kept.Spans.Remove(span.Id, out KeptSpan previous))
            {
                Forget(previous);
                kept.Bytes -= previous.Bytes;
                kept.Order?.Remove((previous.Start, previous.Id));
            }
            kept.Spans.Add(span.Id, span);
            kept.Bytes += span.Bytes;
            kept.Order?.Add((span.Start, span.Id));
            kept.Made = null;
            bytes += span.Bytes;
            count++;
            sources[span.Source] = sources.GetValueOrDefault(span.Source) + 1;
            while (kept.Spans.Count > 1 && (kept.Spans.Count > AspireClient.TraceSpanLimit || kept.Bytes > AspireClient.ResponseByteLimit / 2))
            {
                LetLast(kept);
            }
            while (traces.Count > AspireClient.TraceLimit || count > AspireClient.SpanLimit || bytes > AspireClient.ResponseByteLimit
                || sources.Count > AspireClient.ResourceLimit)
            {
                string oldest = recent.Last!.Value;
                if (traces.Count == 1)
                {
                    // Alone, it is over by its resources.
                    if (kept.Spans.Count == 1)
                    {
                        return;
                    }
                    LetLast(kept);
                    continue;
                }
                recent.RemoveLast();
                foreach (KeptSpan removed in traces[oldest].Spans.Values)
                {
                    Forget(removed);
                }
                traces.Remove(oldest);
            }
        }

        /// <summary>Lets a trace's last span to begin go, never its root, which an app sends after all it holds.</summary>
        private void LetLast(Kept kept)
        {
            kept.Order ??= [.. kept.Spans.Values.Select(each => (each.Start, each.Id))];
            (ulong Start, string Id) last = kept.Order.Reverse().FirstOrDefault(each => kept.Spans[each.Id].Span.ParentSpanId is not null, kept.Order.Max);
            kept.Order.Remove(last);
            kept.Spans.Remove(last.Id, out KeptSpan gone);
            kept.Bytes -= gone.Bytes;
            Forget(gone);
            kept.Let = (kept.Let.Count + 1, Math.Max(kept.Let.End, gone.End), kept.Let.Failed || gone.Failed);
        }

        private void Forget(KeptSpan span)
        {
            bytes -= span.Bytes;
            count--;
            if (sources[span.Source] == 1)
            {
                sources.Remove(span.Source);
            }
            else
            {
                sources[span.Source]--;
            }
        }

        /// <summary>The traces kept, newest first, each untouched since the last snapshot the same object as in it.</summary>
        public IReadOnlyList<AspireTrace> Snapshot()
        {
            AspireTrace[] made = new AspireTrace[recent.Count];
            int at = 0;
            foreach (string id in recent)
            {
                Kept kept = traces[id];
                made[at++] = kept.Made ??= Trace(id, kept.Spans.Values, kept.Let);
            }
            return Array.AsReadOnly(made);
        }
    }

    private static AspireTrace Trace(string id, Dictionary<string, KeptSpan>.ValueCollection values, (int Count, ulong End, bool Failed) left)
    {
        KeptSpan[] spans = new KeptSpan[values.Count];
        values.CopyTo(spans, 0);
        Array.Sort(spans, static (one, other) => one.Start != other.Start ? one.Start.CompareTo(other.Start) : string.CompareOrdinal(one.Id, other.Id));
        ulong end = left.End;
        bool failed = left.Failed;
        AspireSpan? root = null;
        AspireSpan[] kept = new AspireSpan[spans.Length];
        for (int i = 0; i < spans.Length; i++)
        {
            end = Math.Max(end, spans[i].End);
            failed |= spans[i].Failed;
            kept[i] = spans[i].Span;
            root ??= spans[i].Span.ParentSpanId is null ? spans[i].Span : null;
        }
        return new AspireTrace(JsonSerializer.SerializeToElement(new
        {
            traceId = id,
            title = (root ?? spans[0].Span).Name,
            durationMs = (end - spans[0].Start) / 1_000_000d,
            hasError = failed,
        }), Array.AsReadOnly(kept)) { LeftOut = left.Count };
    }

    private static async Task ReadAsync(Uri baseUri, string apiKey, string kind, Action<JsonElement> receive, CancellationToken cancel,
        bool follow = true, string? query = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        if (!WebAddress.Local(baseUri))
        {
            throw new ArgumentException("Telemetry requires a known loopback HTTP or HTTPS address without credentials, query, or fragment.", nameof(baseUri));
        }
        using SocketsHttpHandler handler = new() { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(30) };
        using HttpClient client = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
        CancellationToken requested = cancel;
        using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        if (!follow)
        {
            bounded.CancelAfter(SnapshotLimit);
        }
        cancel = bounded.Token;
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(baseUri, $"/api/telemetry/{kind}?{(follow ? "follow=true" : query)}"));
        request.Headers.Add("x-api-key", apiKey);
        request.Headers.Accept.ParseAdd(follow ? "application/x-ndjson" : "application/json");
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            bool missingResource = !follow && (kind is "logs" or "traces")
                && query?.Contains("&resource=", StringComparison.Ordinal) == true
                && response.StatusCode == System.Net.HttpStatusCode.NotFound
                && (string.Equals(response.Content.Headers.ContentType?.MediaType, "application/problem+json", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase));
            if (!response.IsSuccessStatusCode && !missingResource)
            {
                Words status = Words.Verbatim(((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));
                throw new AspireConnectionException(response.Content.Headers.ContentType?.MediaType is { Length: > 0 } media
                    ? AspireWords.TelemetryRequestFailedAs(kind, status, media) : AspireWords.TelemetryRequestFailed(kind, status));
            }
            if (!follow)
            {
                if (!missingResource && !string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
                {
                    throw new AspireDataException(AspireWords.TelemetryNotMedia(Words.Code("application/json")));
                }
                await using Stream snapshot = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
                using MemoryStream body = new();
                byte[] chunk = new byte[8192];
                int length;
                while ((length = await snapshot.ReadAsync(chunk, cancel).ConfigureAwait(false)) > 0)
                {
                    if (body.Length + length > AspireClient.ResponseByteLimit)
                    {
                        throw new AspireDataException(AspireWords.TelemetryTooLarge(Sizes.Words(AspireClient.ResponseByteLimit)));
                    }
                    body.Write(chunk, 0, length);
                }
                using JsonDocument document = JsonDocument.Parse(body.GetBuffer().AsMemory(0, (int)body.Length), new JsonDocumentOptions { MaxDepth = 64 });
                if (missingResource)
                {
                    if (document.RootElement.ValueKind == JsonValueKind.Object && !document.RootElement.EnumerateObject().Any()
                        || AspireJson.String(document.RootElement, "title") == "Resource not found"
                        && JsonMembers.Number(document.RootElement, "status") == 404)
                    {
                        return;
                    }
                    throw new AspireConnectionException(AspireWords.TelemetryNotFound(kind, Plural.Listed(Words.Names(document.RootElement.EnumerateObject().Take(8)
                        .Select(property => property.Name.Length <= 32 && property.Name.All(char.IsAsciiLetter) ? property.Name : "?").ToArray()))));
                }
                if (JsonMembers.Value(document.RootElement, "data") is not { } data)
                {
                    throw new AspireDataException(AspireWords.TelemetryNoData);
                }
                receive(AspireJson.Object(data));
                return;
            }
            if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/x-ndjson", StringComparison.OrdinalIgnoreCase))
            {
                throw new AspireDataException(AspireWords.TelemetryNotMedia(Words.Code("application/x-ndjson")));
            }
            await using Stream stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            using MemoryStream line = new();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
            {
                for (int i = 0; i < read; i++)
                {
                    if (buffer[i] == '\n')
                    {
                        if (line.Length > 0)
                        {
                            using JsonDocument document = JsonDocument.Parse(line.GetBuffer().AsMemory(0, (int)line.Length), new JsonDocumentOptions { MaxDepth = 64 });
                            cancel.ThrowIfCancellationRequested();
                            receive(AspireJson.Object(document.RootElement));
                            line.SetLength(0);
                        }
                    }
                    else
                    {
                        if (line.Length >= AspireClient.LineByteLimit)
                        {
                            throw new AspireDataException(AspireWords.TelemetryLineTooLong(Sizes.Words(AspireClient.LineByteLimit)));
                        }
                        line.WriteByte(buffer[i]);
                    }
                }
            }
            cancel.ThrowIfCancellationRequested();
            throw new AspireConnectionException(AspireWords.TelemetryStreamEnded);
        }
        catch (OperationCanceledException) when (!follow && !requested.IsCancellationRequested)
        {
            throw new AspireTimeoutException(AspireWords.TelemetryNotWithin(Durations.Words(SnapshotLimit)));
        }
        catch (HttpRequestException error)
        {
            Words reason = error.StatusCode is { } status ? Words.Verbatim($"HTTP {((int)status).ToString(CultureInfo.InvariantCulture)}")
                : error.InnerException is System.Net.Sockets.SocketException socket ? Words.Named(socket.SocketErrorCode)
                : Words.Named(error.HttpRequestError);
            throw new AspireConnectionException(AspireWords.TelemetryConnectionFailed(kind, baseUri.GetLeftPart(UriPartial.Authority), reason));
        }
        catch (JsonException malformed)
        {
            throw new AspireDataException(AspireWords.TelemetryMalformed, malformed);
        }
    }

    private static string SnapshotQuery(string? resource, string? traceId, int limit)
    {
        ValidateTraceId(traceId);
        if (resource is not null && (resource.Length is 0 or > 1024 || resource.Any(char.IsControl)))
        {
            throw new ArgumentException("Invalid Aspire telemetry resource identity", nameof(resource));
        }
        return $"limit={limit.ToString(CultureInfo.InvariantCulture)}"
            + (resource is null ? string.Empty : $"&resource={Uri.EscapeDataString(resource)}")
            + (traceId is null ? string.Empty : $"&traceId={traceId.ToLowerInvariant()}");
    }

    private static void ValidateTraceId(string? traceId)
    {
        if (traceId is not null && (traceId.Length != 32 || !traceId.All(Uri.IsHexDigit)))
        {
            throw new ArgumentException("traceId must contain 32 hexadecimal characters", nameof(traceId));
        }
    }

    /// <summary>Each record of an envelope with its resource as the dashboard names it (its service's name, then its instance
    /// after a dash) and its service's name alone, which a sibling's name with a dash in it can never be mistaken for.</summary>
    private static IEnumerable<(JsonElement Row, string Resource, string Service, string? Scope)> Records(AspireRecords reader, JsonElement envelope, string resources, string scopes, string records)
    {
        foreach (JsonElement group in AspireJson.Array(envelope, resources, required: true))
        {
            if (JsonMembers.Value(group, "resource") is not { } resource)
            {
                throw new AspireDataException(AspireWords.TelemetryNoResource);
            }
            Dictionary<string, string?> attributes = reader.Strings(resource);
            string name = attributes.GetValueOrDefault("service.name") ?? "unknown";
            string? instance = attributes.GetValueOrDefault("service.instance.id");
            string identity = string.IsNullOrEmpty(instance) ? name : $"{name}-{instance}";
            if (identity.Length > 1024 || identity.Any(char.IsControl))
            {
                throw new AspireDataException(AspireWords.TelemetryResourceInvalid);
            }
            foreach (JsonElement scope in AspireJson.Array(group, scopes, required: true))
            {
                string? source = reader.ScopeName(scope);
                foreach (JsonElement row in AspireJson.Array(scope, records, required: true))
                {
                    if (System.Runtime.InteropServices.JsonMarshal.GetRawUtf8Value(row).Length > AspireClient.LineByteLimit)
                    {
                        throw new AspireDataException(AspireWords.TelemetryRecordTooLarge(Sizes.Words(AspireClient.LineByteLimit)));
                    }
                    yield return (AspireJson.Object(row), identity, name, source);
                }
            }
        }
    }
}
