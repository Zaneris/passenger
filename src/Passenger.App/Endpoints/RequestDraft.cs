namespace Passenger.App.Endpoints;

/// <summary>A request as its window opens on it and leaves it: the request, with each row of its query and its headers,
/// those turned off among them, the URL whose host it was given (<see cref="Host"/>), and where the value made up for its
/// path stands in what follows its host (null for none).</summary>
public sealed record RequestDraft(EndpointRequest Request, string Host, IReadOnlyList<(bool On, string Key, string Value)> Query, IReadOnlyList<(bool On, string Key, string Value)> Headers)
{
    /// <summary>Whether it still goes to the host it was given, which its app may answer at another address of; one the person
    /// typed is where they mean.</summary>
    public bool GoesToApp => RouteRequests.SameHost(Request.Url, Host);

    public (int Start, int Length)? PathValue { get; init; }

    /// <summary>A request as its file has it, every row on.</summary>
    public static RequestDraft Of(EndpointRequest request) =>
        new(request, request.Url, [.. RequestQuery.Split(request.Url).Pairs.Select(p => (true, p.Key, p.Value))], [.. request.Headers.Select(h => (true, h.Key, h.Value))]);

    /// <summary>The request given another address, where it goes to the one it was given.</summary>
    public RequestDraft At(string address) =>
        GoesToApp ? this with { Request = Request with { Url = RouteRequests.WithHost(Request.Url, address) }, Host = address } : this;

    /// <summary>Whether another holds the same method, address, rows, body and criteria.</summary>
    public bool Same(RequestDraft other) => Request.Method == other.Request.Method && Request.Url == other.Request.Url && Request.Body == other.Request.Body
        && Query.SequenceEqual(other.Query) && Headers.SequenceEqual(other.Headers)
        && Request.Expectations.Select(e => e.ToString()).SequenceEqual(other.Request.Expectations.Select(e => e.ToString()));
}

/// <summary>A URL's query taken apart and put together, as an .http file writes it.</summary>
public static class RequestQuery
{
    /// <summary>A URL's part before its query, and the query's pairs as written, {{variables}} and escapes kept.</summary>
    public static (string Base, List<(string Key, string Value)> Pairs) Split(string url)
    {
        int mark = url.IndexOf('?');
        if (mark < 0)
        {
            return (url, []);
        }
        List<(string, string)> pairs = [];
        foreach (string part in url[(mark + 1)..].Split('&'))
        {
            if (part.Length > 0)
            {
                int equals = part.IndexOf('=');
                pairs.Add(equals < 0 ? (part, string.Empty) : (part[..equals], part[(equals + 1)..]));
            }
        }
        return (url[..mark], pairs);
    }

    /// <summary>A URL with these pairs as its query, none where there are none.</summary>
    public static string Join(string head, IEnumerable<KeyValuePair<string, string>> pairs)
    {
        string query = string.Join("&", pairs.Select(p => p.Value.Length == 0 ? p.Key : $"{p.Key}={p.Value}"));
        return query.Length == 0 ? head : $"{head}?{query}";
    }
}
