using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Endpoints;

/// <summary>What a request takes from the person's computer beyond the open folder, which the folder must allow before
/// it goes: an environment variable (<see cref="Missing"/> when it is not set, so it goes empty) or a file outside the
/// folder.</summary>
public sealed record EndpointRead(bool IsFile, string Name, bool Missing = false)
{
    /// <summary>The read allowed for a host, as the folder's state keeps it: "localhost:5000 env API_TOKEN".</summary>
    public string Key(string host) => $"{host} {(IsFile ? "file" : "env")} {Name}";

    /// <summary>What the question says of it.</summary>
    public Words Said => IsFile ? EndpointWords.ReadFile(Name) : Missing ? EndpointWords.ReadUnsetVariable(Name) : EndpointWords.ReadVariable(Name);
}

/// <summary>A request ready to send: every variable resolved, and the file its body is (<c>&lt; file</c>), read only as it
/// is sent; what it reads from the person's computer to get there; and the host it goes to.</summary>
public sealed record EndpointCall(string Method, string Url, IReadOnlyList<KeyValuePair<string, string>> Headers, string Body)
{
    /// <summary>The file whose text is the body, read as it is sent, or null when <see cref="Body"/> is it.</summary>
    public string? BodyFile { get; init; }

    public IReadOnlyList<EndpointRead> Reads { get; init; } = [];

    /// <summary>The values its request variables took from earlier requests' exchanges, each with the header it went in.</summary>
    public IReadOnlyList<RequestValue> Taken { get; init; } = [];

    /// <summary>Where it goes: the URL's host and port, as the question names it and the folder's state keeps it.</summary>
    public string Host => new Uri(Url).Authority;
}

/// <summary>How a test sends: how long it waits, whether it follows a redirect, and whether it takes a certificate the
/// system does not trust (a development server's own).</summary>
public sealed record SendOptions
{
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
    public bool FollowRedirects { get; init; } = true;
    public bool AcceptAnyCertificate { get; init; }
}

/// <summary>What came back, or why nothing did (<see cref="Error"/>); headers are the response's and its content's.</summary>
public sealed record EndpointResponse
{
    public int Status { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public IReadOnlyList<KeyValuePair<string, string>> Headers { get; init; } = [];
    public string Body { get; init; } = string.Empty;

    /// <summary>The body as it came, its bytes as read: what a save writes, a binary one's whole.</summary>
    public byte[] Bytes { get; init; } = [];

    public long Size { get; init; }

    /// <summary>The address that answered, the last a redirect led to.</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>The body the request went with: as written, or its file's text, read as it was sent.</summary>
    public string RequestBody { get; init; } = string.Empty;

    /// <summary>Whether the body is only the first <see cref="EndpointClient.MostRead"/> bytes of a longer answer.</summary>
    public bool Cut { get; init; }

    /// <summary>What the person should know of how it came (a redirect followed without the request's headers, or not
    /// followed), one line each.</summary>
    public IReadOnlyList<Words> Notes { get; init; } = [];

    public TimeSpan Elapsed { get; init; }
    public Words? Error { get; init; }

    /// <summary>Whether nothing took the connection at the request's address (refused, nothing listening there).</summary>
    public bool Unreached { get; init; }

    public string? ContentType => Headers.FirstOrDefault(h => h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Value;

    /// <summary>The most of a body shown, in characters: a text box laid out over more holds the UI thread up.</summary>
    public const int MostShown = 256 * 1024;

    /// <summary>Whether the body is bytes and no text, shown as its type and size alone.</summary>
    public bool IsBinary => FileText.LooksBinary(Bytes);

    /// <summary>The body as it reads best: JSON indented, anything else as it came; a longer one's first
    /// <see cref="MostShown"/> characters as they came, saying how much more there is; a binary one its type and size alone.</summary>
    public string Pretty
    {
        get
        {
            if (IsBinary)
            {
                return EndpointWords.BinaryBody(ContentType ?? DefaultType, Sizes.Words(Size)).Shown;
            }
            if (Body.Length > MostShown)
            {
                string shown = TextCuts.To(Body, MostShown, string.Empty);
                return $"{shown}\n{EndpointWords.MoreCharacters(Body.Length - shown.Length).Shown}";
            }
            string trimmed = Body.TrimStart();
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                try
                {
                    using JsonDocument document = JsonDocument.Parse(Body);
                    return JsonSerializer.Serialize(document.RootElement, Indented);
                }
                catch (JsonException)
                {
                }
            }
            return Body;
        }
    }

    /// <summary>The type an answer whose own says none is read as.</summary>
    private const string DefaultType = "application/octet-stream";

    /// <summary>The name its body is offered to be saved under: the one its Content-Disposition gives, else its address's
    /// last part, else "response", with the extension its type has where the name has none.</summary>
    public string FileName
    {
        get
        {
            string last = Uri.TryCreate(Url, UriKind.Absolute, out Uri? address) ? Uri.UnescapeDataString(address.Segments[^1]).Trim('/') : string.Empty;
            string given = (Disposed() ?? last).TrimEnd('.', ' ');
            string named = given.Length == 0 ? "response" : FileNames.Safe(given);
            string? type = ContentType is { } said && MediaTypeHeaderValue.TryParse(said, out MediaTypeHeaderValue? parsed) ? parsed.MediaType : null;
            return Path.HasExtension(named) ? named : named + ExtensionOf(type, IsBinary);
        }
    }

    /// <summary>The file name a Content-Disposition header gives, its folders left out; null without one.</summary>
    private string? Disposed()
    {
        string? header = Headers.FirstOrDefault(h => h.Key.Equals("Content-Disposition", StringComparison.OrdinalIgnoreCase)).Value;
        if (header is null || !ContentDispositionHeaderValue.TryParse(header, out ContentDispositionHeaderValue? disposition))
        {
            return null;
        }
        string? name = (disposition.FileNameStar ?? disposition.FileName)?.Trim().Trim('"').Replace('\\', '/');
        name = name?[(name.LastIndexOf('/') + 1)..].Trim();
        return name is { Length: > 0 } ? name : null;
    }

    /// <summary>The extension a file of a media type takes, as the editor's pages are served (<see cref="Editors.ServedPage.TypeOf"/>):
    /// a JSON or XML kind's by its suffix, text's ".txt", anything else's ".bin"; with no type, as its bytes look.</summary>
    private static string ExtensionOf(string? type, bool binary) =>
        type is null ? binary ? ".bin" : ".txt"
        : type.EndsWith("+json", StringComparison.OrdinalIgnoreCase) ? ".json"
        : type.EndsWith("+xml", StringComparison.OrdinalIgnoreCase) ? ".xml"
        : Extensions.FirstOrDefault(e => string.Equals(Editors.ServedPage.TypeOf(e), type, StringComparison.OrdinalIgnoreCase))
            ?? (type.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ? ".txt" : ".bin");

    /// <summary>The extensions a saved body is named with, each the first of its type.</summary>
    private static readonly string[] Extensions =
        [".json", ".xml", ".html", ".css", ".js", ".txt", ".csv", ".svg", ".png", ".jpg", ".gif", ".webp", ".avif", ".bmp", ".ico", ".pdf",
            ".wasm", ".woff", ".woff2", ".ttf", ".otf", ".mp4", ".webm", ".mp3", ".ogg", ".wav"];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
}

/// <summary>Sends one request on a client of its own: each test makes its handler and <see cref="HttpClient"/>, sends,
/// reads the whole response and disposes both before it answers, so no connection, cookie or pooled socket outlives
/// the test and one test never sees another's state.</summary>
public static class EndpointClient
{
    /// <summary>The most of an answer's body read, decompressed: the rest is left unread, so a huge, endless or
    /// highly compressed answer neither fills memory nor holds the test.</summary>
    public const int MostRead = 16 * 1024 * 1024;

    /// <summary>The most of a body's file sent, in characters, so a device or a disk image named as one is refused.</summary>
    public const int MostSent = 16 * 1024 * 1024;

    /// <summary>The most redirects followed, as a browser stops after twenty.</summary>
    public const int MostRedirects = 20;

    /// <summary>The headers .NET keeps on a request's content rather than on the request.</summary>
    private static readonly HashSet<string> ContentHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Allow", "Content-Disposition", "Content-Encoding", "Content-Language", "Content-Length", "Content-Location",
        "Content-MD5", "Content-Range", "Content-Type", "Expires", "Last-Modified",
    };

    /// <summary>A request of a file made ready in an environment's variables and its file's requests' last exchanges, or
    /// why it cannot be sent, with the request to send first where a request variable's has not been; what it reads of the
    /// person's environment, and a body's file outside <paramref name="root"/>, are its <see cref="EndpointCall.Reads"/>.
    /// Reads env files' values already given and no file, so it can run anywhere.</summary>
    public static (EndpointCall? Call, Words? Problem, string? SendFirst) Prepare(EndpointRequest request, string method, string url,
        IEnumerable<KeyValuePair<string, string>> headers, string body, IReadOnlyDictionary<string, string> variables, string? root,
        FileRequests? requests = null)
    {
        HttpVariables.Filling filling = new() { Requests = requests ?? FileRequests.None };
        string resolvedUrl = HttpVariables.Resolve(url, variables, filling).Trim();
        List<KeyValuePair<string, string>> resolvedHeaders = [];
        foreach ((string name, string value) in headers)
        {
            int taken = filling.Taken.Count;
            KeyValuePair<string, string> resolved = new(HttpVariables.Resolve(name, variables, filling), HttpVariables.Resolve(value, variables, filling));
            for (int i = taken; i < filling.Taken.Count; i++)
            {
                filling.Taken[i] = filling.Taken[i] with { Header = resolved.Key };
            }
            resolvedHeaders.Add(resolved);
        }
        string resolvedBody = HttpVariables.Resolve(body, variables, filling);
        if (filling.Overflowed)
        {
            return (null, EndpointWords.VariablesOverflow(HttpVariables.MostFilledIn), null);
        }
        HashSet<string> unresolved = filling.Unresolved;
        if (unresolved.Count > 0)
        {
            return (null, EndpointWords.NoValueFor(string.Join(", ", unresolved.Select(u => "{{" + u + "}}")), unresolved.First(), HttpVariables.PublicFile), null);
        }
        if (filling.Unread is [(string unread, Words why), ..])
        {
            return (null, EndpointWords.RequestValueMissing(Words.Code(unread), why), null);
        }
        if (filling.Unsent is [(string unsent, string first), ..])
        {
            return (null, EndpointWords.RequestNotSent(Words.Code(unsent), Words.Code(first)), first);
        }
        List<EndpointRead> reads = [.. filling.Environment.Select(name => new EndpointRead(IsFile: false, name, filling.Unset.Contains(name)))];
        if (resolvedHeaders.FirstOrDefault(h => h.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Value is { } contentType)
        {
            resolvedBody = MultipartBody.Framed(resolvedBody, contentType);
        }
        // A body "< ./file.json" alone is that file's text; one outside the folder (a link's too) is the person's to allow.
        string? bodyFile = null;
        if (resolvedBody.Trim() is ['<', ' ', .. string included] && !included.Contains('\n'))
        {
            bodyFile = PathNames.Canonical(Path.GetFullPath(included.Trim(), Path.GetDirectoryName(request.File)!));
            if (root is null || !PathNames.IsUnder(bodyFile, PathNames.Canonical(root)))
            {
                reads.Add(new EndpointRead(IsFile: true, bodyFile));
            }
            resolvedBody = string.Empty;
        }
        resolvedUrl = WithScheme(resolvedUrl);
        if (!Uri.TryCreate(resolvedUrl, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
        {
            // As written where an earlier exchange gave it a value, which may be a secret.
            return (null, EndpointWords.NoHttpUrl(filling.Taken.Count > 0 ? url.Trim() : resolvedUrl), null);
        }
        return (new EndpointCall(method.Trim().ToUpperInvariant(), uri.AbsoluteUri, resolvedHeaders, resolvedBody)
        {
            BodyFile = bodyFile,
            Reads = reads,
            Taken = filling.Taken,
        }, null, null);
    }

    /// <summary>A resolved URL as it goes: http's where it names no scheme.</summary>
    internal static string WithScheme(string url) => url.Contains("://", StringComparison.Ordinal) ? url : "http://" + url;

    /// <summary>Sends the call, its body's file read first, within the timeout and the stop. A redirect is followed (when
    /// the options say so) with the request's headers only to the same origin (scheme, host and port): to another, it goes
    /// without them, and not at all when it would carry the body there; each such turn is one of the answer's
    /// <see cref="EndpointResponse.Notes"/>.</summary>
    public static async Task<EndpointResponse> SendAsync(EndpointCall call, SendOptions options, CancellationToken cancel)
    {
        Stopwatch clock = Stopwatch.StartNew();
        // The timeout holds the whole exchange, the body's file and the answer's reading included, which HttpClient's own does not.
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(options.Timeout);
        string body = call.Body;
        if (call.BodyFile is { } file)
        {
            // Not held, on a thread of its own: opening or reading a file of a share that never answers waits for good.
            Task<(string? Text, Words? Error)> reading = BackgroundWork.UnheldThread(() => ReadText(file));
            try
            {
                (string? text, Words? error) = await reading.WaitAsync(limit.Token).ConfigureAwait(false);
                if (text is null)
                {
                    return new EndpointResponse { Error = EndpointWords.BodyFileUnread(file, error!), Elapsed = clock.Elapsed };
                }
                body = text;
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                return new EndpointResponse { Error = EndpointWords.BodyFileNotReadIn(file, Durations.Words(options.Timeout)), Elapsed = clock.Elapsed };
            }
        }
        string sent = body;
        try
        {
            using SocketsHttpHandler handler = new()
            {
                // Followed here, since .NET's own takes every header but Authorization to whatever host it is sent to.
                AllowAutoRedirect = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = options.Timeout,
                Proxy = OutboundHttp.Proxy,
            };
            if (options.AcceptAnyCertificate)
            {
                handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
            }
            using HttpClient client = new(handler, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            Uri first = new(call.Url);
            Uri at = first;
            string method = call.Method;
            bool withHeaders = true;
            List<Words> notes = [];
            HttpResponseMessage response;
            for (int redirects = 0; ; redirects++)
            {
                (HttpRequestMessage? message, Words? refused) = Message(method, at, withHeaders ? call.Headers : [], body);
                if (message is null)
                {
                    return new EndpointResponse { Error = refused, Elapsed = clock.Elapsed };
                }
                using (message)
                {
                    response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
                }
                if (!options.FollowRedirects || Redirect(response, at) is not { } next)
                {
                    break;
                }
                int status = (int)response.StatusCode;
                // A 303, and a 301 or 302 after a POST, goes on as a GET with no body; the rest keep both.
                bool asGet = status == 303 ? method != "HEAD" : status is 301 or 302 && method == "POST";
                // By origin, as what a request reads is allowed to one server: another port of the same host is another server.
                bool sameOrigin = next.Scheme == first.Scheme && next.Port == first.Port && string.Equals(next.Host, first.Host, StringComparison.OrdinalIgnoreCase);
                Words? stop = redirects == MostRedirects ? EndpointWords.NotFollowedMost(next.ToString(), MostRedirects)
                    : at.Scheme == Uri.UriSchemeHttps && next.Scheme != Uri.UriSchemeHttps ? EndpointWords.NotFollowedHttps(next.ToString())
                    : !sameOrigin && !asGet && body.Length > 0 ? EndpointWords.NotFollowedBody(Origin(next), status.ToString(CultureInfo.InvariantCulture))
                    : null;
                if (stop is not null)
                {
                    notes.Add(stop);
                    break;
                }
                if (!sameOrigin && withHeaders && call.Headers.Count > 0)
                {
                    notes.Add(EndpointWords.RedirectedWithoutHeaders(Origin(next)));
                    withHeaders = false;
                }
                if (asGet)
                {
                    method = "GET";
                    body = string.Empty;
                }
                response.Dispose();
                at = next;
            }
            using (response)
            {
                (byte[] bytes, bool cut) = await ReadAtMostAsync(response.Content, limit.Token).ConfigureAwait(false);
                return new EndpointResponse
                {
                    Status = (int)response.StatusCode,
                    Reason = response.ReasonPhrase ?? string.Empty,
                    Version = $"HTTP/{response.Version}",
                    Headers = [.. Flatten(response.Headers), .. Flatten(response.Content.Headers)],
                    Body = Decode(bytes, response.Content.Headers.ContentType),
                    Bytes = bytes,
                    Size = bytes.LongLength,
                    Url = at.AbsoluteUri,
                    RequestBody = sent,
                    Cut = cut,
                    Notes = notes,
                    Elapsed = clock.Elapsed,
                };
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new EndpointResponse { Error = EndpointWords.NoAnswerWithin(Durations.Words(options.Timeout)), Elapsed = clock.Elapsed };
        }
        catch (HttpRequestException error)
        {
            return new EndpointResponse
            {
                Error = SystemFailures.Of(error.InnerException ?? error),
                Unreached = error.HttpRequestError is HttpRequestError.ConnectionError,
                Elapsed = clock.Elapsed,
            };
        }
        catch (Exception error) when (error is InvalidOperationException or NotSupportedException or FormatException or IOException)
        {
            return new EndpointResponse { Error = SystemFailures.Of(error), Elapsed = clock.Elapsed };
        }
    }

    /// <summary>A URL's scheme, host and port, as a note names where a redirect went; never its user name or password.</summary>
    private static string Origin(Uri url) => $"{url.Scheme}://{url.Authority}";

    /// <summary>One request of the exchange, or why its headers cannot be sent.</summary>
    private static (HttpRequestMessage? Message, Words? Refused) Message(string method, Uri url, IReadOnlyList<KeyValuePair<string, string>> headers, string body)
    {
        HttpRequestMessage message = new(new HttpMethod(method), url);
        if (body.Length > 0 || headers.Any(h => ContentHeaders.Contains(h.Key)))
        {
            message.Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        }
        foreach ((string name, string value) in headers)
        {
            bool added = ContentHeaders.Contains(name) && message.Content is not null
                ? message.Content.Headers.TryAddWithoutValidation(name, value)
                : message.Headers.TryAddWithoutValidation(name, value);
            if (!added)
            {
                message.Dispose();
                return (null, EndpointWords.HeaderNotSent(name, value));
            }
        }
        return (message, null);
    }

    /// <summary>Where a redirect answer sends the request next, or null for an answer that is none.</summary>
    internal static Uri? Redirect(HttpResponseMessage response, Uri from) =>
        (int)response.StatusCode is 300 or 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location
            && (location.IsAbsoluteUri ? location : new Uri(from, location)) is { Scheme: "http" or "https" } next
            ? next
            : null;

    /// <summary>A body's file as text, or why it could not be read: past <see cref="MostSent"/> characters, or at once,
    /// unopened, a FIFO, a device or a socket, whose open or reading may never end.</summary>
    private static (string? Text, Words? Error) ReadText(string file)
    {
        if (FileKinds.Of(file) is { } kind && kind is not (FileKind.File or FileKind.Folder))
        {
            return (null, kind switch
            {
                FileKind.Fifo => EndpointWords.IsFifo,
                FileKind.Device => EndpointWords.IsDevice,
                FileKind.Socket => EndpointWords.IsSocket,
                _ => EndpointWords.NotRegularFile,
            });
        }
        try
        {
            using FileStream stream = new(file, new FileStreamOptions { Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete });
            if (!stream.CanSeek)
            {
                return (null, EndpointWords.PipeOrDevice);
            }
            using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            StringBuilder text = new();
            char[] chunk = new char[64 * 1024];
            int count;
            while ((count = reader.Read(chunk, 0, chunk.Length)) > 0)
            {
                text.Append(chunk, 0, count);
                if (text.Length > MostSent)
                {
                    return (null, EndpointWords.OverSize(Sizes.Words(MostSent)));
                }
            }
            return (text.ToString(), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return (null, SystemFailures.Of(error));
        }
    }

    private static async Task<(byte[] Bytes, bool Cut)> ReadAtMostAsync(HttpContent content, CancellationToken cancel)
    {
        await using Stream stream = await content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        using MemoryStream read = new();
        byte[] buffer = new byte[81920];
        while (read.Length <= MostRead)
        {
            int count = await stream.ReadAsync(buffer, cancel).ConfigureAwait(false);
            if (count == 0)
            {
                return (read.ToArray(), false);
            }
            read.Write(buffer, 0, count);
        }
        return (read.GetBuffer()[..MostRead], true);
    }

    private static IEnumerable<KeyValuePair<string, string>> Flatten(HttpHeaders headers) =>
        headers.Select(h => new KeyValuePair<string, string>(h.Key, string.Join(", ", h.Value)));

    /// <summary>An answer's body as text, as a browser reads one: in the encoding the byte order mark it starts with says,
    /// the mark left out, else in its type's charset, else UTF-8.</summary>
    public static string Decode(byte[] bytes, MediaTypeHeaderValue? type)
    {
        if (FileText.Bom(bytes) is null && type?.CharSet is { Length: > 0 } charset)
        {
            try
            {
                return Encoding.GetEncoding(charset.Trim('"')).GetString(bytes);
            }
            catch (ArgumentException)
            {
            }
        }
        return FileText.Decoded(bytes);
    }
}
