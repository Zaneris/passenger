using System.Text;
using Passenger.Core;

namespace Passenger.App.Endpoints;

/// <summary>What was changed of a request in its window, each part null where it stands as the file has it: a header with
/// whether it is on, a criterion as it was typed.</summary>
public sealed record RequestChange(string? Method, string? Url, IReadOnlyList<(bool On, string Key, string Value)>? Headers, string? Body, IReadOnlyList<string>? Criteria)
{
    public bool IsEmpty => this is { Method: null, Url: null, Headers: null, Body: null, Criteria: null };

    /// <summary>The change with every header and query value the file does not hold yet left out where it is a
    /// <paramref name="secret"/> written out (by its name and value), and the address where its password is one: the file keeps
    /// what it had there. <paramref name="left"/> names each.</summary>
    public RequestChange WithoutSecrets(EndpointRequest was, Func<string, string, bool> secret, out IReadOnlyList<Words> left)
    {
        List<Words> named = [];
        IReadOnlyList<(bool On, string Key, string Value)>? headers = Headers is null ? null : Kept(Headers, was.Headers, secret, named);
        string? url = Url is null ? null : AddressKept(Url, was.Url, secret, named);
        left = [.. named.Distinct()];
        return this with
        {
            Headers = headers?.SequenceEqual(was.Headers.Select(h => (true, h.Key, h.Value))) == true ? null : headers,
            Url = url == was.Url ? null : url,
        };
    }

    private static List<(bool On, string Key, string Value)> Kept(IEnumerable<(bool On, string Key, string Value)> pairs, IEnumerable<KeyValuePair<string, string>> had,
        Func<string, string, bool> secret, List<Words> left)
    {
        // What the file has that is not here as it was, whose value a secret typed over it gives way to.
        List<KeyValuePair<string, string>> over = [.. had];
        foreach ((_, string key, string value) in pairs)
        {
            over.Remove(new(key, value));
        }
        List<(bool, string, string)> kept = [];
        foreach ((bool on, string key, string value) in pairs)
        {
            if (!secret(key, value) || had.Any(h => h.Value == value))
            {
                kept.Add((on, key, value));
                continue;
            }
            left.Add(Words.Verbatim(key));
            int at = over.FindIndex(h => string.Equals(h.Key, key, StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                kept.Add((on, over[at].Key, over[at].Value));
                over.RemoveAt(at);
            }
        }
        return kept;
    }

    /// <summary>An address as typed, but for its secrets: its query's parts stay as written, each value left out as a header's
    /// is, and with a password written out before its host the file's own stands before the query.</summary>
    private static string AddressKept(string url, string was, Func<string, string, bool> secret, List<Words> left)
    {
        (string head, KeyValuePair<string, string>[] query) = Split(url);
        (string hadHead, KeyValuePair<string, string>[] had) = Split(was);
        int before = left.Count;
        List<(bool On, string Key, string Value)> kept = Kept(query.Select(p => (true, p.Key, p.Value)), had, secret, left);
        if (head != hadHead && PasswordOf(head) is { Length: > 0 } password && !password.Contains("{{", StringComparison.Ordinal))
        {
            head = hadHead;
            left.Add(EndpointWords.AddressName);
        }
        return left.Count == before ? url : kept.Count == 0 ? head : $"{head}?{string.Join('&', kept.Select(p => p.Value.Length == 0 ? p.Key : $"{p.Key}={p.Value}"))}";
    }

    private static (string Head, KeyValuePair<string, string>[] Query) Split(string url)
    {
        int mark = url.IndexOf('?', StringComparison.Ordinal);
        return mark < 0 ? (url, []) : (url[..mark], [.. url[(mark + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.IndexOf('=', StringComparison.Ordinal) is >= 0 and int equals ? new KeyValuePair<string, string>(part[..equals], part[(equals + 1)..]) : new(part, string.Empty))]);
    }

    /// <summary>The password an address gives before its host (<c>https://name:password@host</c>), one sent with no scheme
    /// written too; null for none.</summary>
    private static string? PasswordOf(string head)
    {
        int from = head.IndexOf("://", StringComparison.Ordinal);
        string host = head[(from < 0 ? 0 : from + 3)..].TrimStart('/').Split('/')[0];
        int at = host.LastIndexOf('@');
        int colon = host.IndexOf(':', StringComparison.Ordinal);
        return colon >= 0 && colon < at ? host[(colon + 1)..at] : null;
    }
}

/// <summary>A request changed in the .http file it is written in: only the lines of the parts changed are, so the file's
/// comments, variables, blank lines and response handlers stay as written.</summary>
public static class HttpFileEdit
{
    /// <summary>A file's text with <paramref name="change"/> made to the request, found where it stands now by what it was as
    /// it was opened; one no longer there as it was is written again after the rest, changed, so nothing typed is lost
    /// (<paramref name="added"/>). Null where the file would not read back as it was typed (a line of the body that begins
    /// another request).</summary>
    public static string? Changed(string text, EndpointRequest was, RequestChange change, out bool added)
    {
        EndpointRequest? now = HttpFile.Parse(was.File, text).Requests.Where(r => Same(r, was)).MinBy(r => Math.Abs(r.Line - was.Line));
        added = now is null;
        string end = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string written = now is null ? Added(text, was, end) : text;
        now ??= HttpFile.Parse(was.File, written).Requests[^1];
        string[] lines = written.Replace("\r\n", "\n").Split('\n');
        string changed = string.Join(end, With(lines, now, change));
        EndpointRequest wanted = Wanted(now, change);
        IReadOnlyList<EndpointRequest> before = HttpFile.Parse(was.File, written).Requests;
        IReadOnlyList<EndpointRequest> after = HttpFile.Parse(was.File, changed).Requests;
        int at = before.TakeWhile(r => r.Line != now.Line).Count();
        return after.Count == before.Count && Same(after[at], wanted) ? changed : null;
    }

    /// <summary>Whether two requests are written alike, wherever each stands.</summary>
    internal static bool Same(EndpointRequest one, EndpointRequest other) => one.Name == other.Name && one.Method == other.Method && one.Url == other.Url
        && one.Body == other.Body && one.Headers.SequenceEqual(other.Headers) && one.Expectations.Select(e => e.ToString()).SequenceEqual(other.Expectations.Select(e => e.ToString()));

    /// <summary>A request with a change made to it, as its file would read back.</summary>
    internal static EndpointRequest Wanted(EndpointRequest now, RequestChange change) => now with
    {
        Method = change.Method ?? now.Method,
        Url = change.Url?.Trim() ?? now.Url,
        Headers = change.Headers is { } headers ? [.. headers.Where(h => h.On && h.Key.Length > 0).Select(h => new KeyValuePair<string, string>(h.Key, h.Value))] : now.Headers,
        Body = change.Body?.TrimEnd() ?? now.Body,
        Expectations = change.Criteria is { } criteria ? [.. criteria.Select(Expectation.Read)] : now.Expectations,
    };

    /// <summary>The file's text with the request as it was written after it, a separator between them.</summary>
    private static string Added(string text, EndpointRequest was, string end)
    {
        StringBuilder written = new(text);
        if (text.Trim().Length > 0)
        {
            written.Append(text.EndsWith('\n') ? string.Empty : end).Append(text.TrimEnd().EndsWith("###", StringComparison.Ordinal) ? string.Empty : $"{end}###{end}");
        }
        return written.Append(Written(was, end)).ToString();
    }

    /// <summary>A request as a file holds it: its name, its criteria, its request line, its headers and its body.</summary>
    internal static string Written(EndpointRequest request, string end)
    {
        StringBuilder written = new();
        if (request.Name.Length > 0)
        {
            written.Append("# @name ").Append(request.Name).Append(end);
        }
        foreach (Expectation criterion in request.Expectations)
        {
            written.Append("# @expect ").Append(criterion).Append(end);
        }
        written.Append(request.Method).Append(' ').Append(request.Url).Append(end);
        foreach ((string key, string value) in request.Headers)
        {
            written.Append(key).Append(": ").Append(value).Append(end);
        }
        return (request.Body.Length > 0 ? written.Append(end).Append(request.Body.Replace("\n", end, StringComparison.Ordinal)).Append(end) : written).ToString();
    }

    private static List<string> With(string[] lines, EndpointRequest now, RequestChange change)
    {
        HttpLines at = now.Lines;
        List<string> made = [];
        for (int i = 0; i < lines.Length; i++)
        {
            // Written again below: a URL whole on its first line now, the headers, the body.
            bool again = (change.Url is not null && i > at.Request && i <= at.UrlEnd) || (change.Headers is not null && at.Headers.Contains(i))
                || (change.Body is not null && at.Body.Contains(i));
            if (change.Criteria is { } criteria && i == (at.Criteria is [var top, ..] ? top : at.Request))
            {
                made.AddRange(criteria.Select(c => $"# @expect {c}"));
            }
            if (change.Criteria is not null && at.Criteria.Contains(i))
            {
                continue;
            }
            if (i == at.Request && (change.Method ?? change.Url) is not null)
            {
                made.Add(RequestLine(lines[i], change.Method ?? now.Method, change.Url?.Trim() ?? FirstOf(lines[i], now)));
            }
            else if (!again)
            {
                made.Add(lines[i]);
            }
            if (i == at.UrlEnd && change.Headers is { } headers)
            {
                made.AddRange(headers.Where(h => h.Key.Length > 0).Select(h => HeaderLine(h, lines, now)));
            }
            if (change.Body is { } body && i == (at.Body is [.., var last] ? last : at.Headers is [.., var lastHeader] ? lastHeader : at.UrlEnd))
            {
                if (at.Body.Count == 0 && body.Trim().Length > 0)
                {
                    made.Add(string.Empty);
                }
                made.AddRange(body.Trim().Length > 0 ? body.TrimEnd().Split('\n') : []);
            }
        }
        return made;
    }

    /// <summary>What a request's first line holds of its URL, the rest on the lines after it.</summary>
    private static string FirstOf(string line, EndpointRequest now) => now.Lines.UrlEnd == now.Lines.Request ? now.Url : HttpFile.RequestLine(line.Trim()).Url;

    /// <summary>A request line, its HTTP version kept where it names one.</summary>
    private static string RequestLine(string was, string method, string url) =>
        was.TrimEnd().LastIndexOf(' ') is > 0 and var last && was.TrimEnd()[(last + 1)..] is var version && version.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase)
            ? $"{method} {url} {version}" : $"{method} {url}";

    /// <summary>A header's line, as it is written where the file has it; one turned off a comment, which sends nothing.</summary>
    private static string HeaderLine((bool On, string Key, string Value) header, string[] lines, EndpointRequest now)
    {
        int at = header.On ? now.Headers.TakeWhile(h => h.Key != header.Key || h.Value != header.Value).Count() : now.Headers.Count;
        return at < now.Headers.Count ? lines[now.Lines.Headers[at]] : $"{(header.On ? string.Empty : "# ")}{header.Key}: {header.Value}";
    }
}
