using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Endpoints;

/// <summary>The folder's web routes, as the C# server's extension last read them (<see cref="Handlers.WebRoutes"/>), by
/// project: a project's are read again only once a file of it changed (<see cref="Stale"/>), and every project's at first.
/// A read's answer clears only what no change made due again while it read (<see cref="Changes"/>).</summary>
public sealed class RouteCatalog
{
    private readonly Dictionary<string, IReadOnlyList<WebRoute>> byProject = new(PathNames.Comparer);

    /// <summary>The projects whose routes are due again, each with the change that last made it so.</summary>
    private readonly Dictionary<string, int> stale = new(PathNames.Comparer);
    private bool unread = true;

    /// <summary>The change that last made every project due.</summary>
    private int forgotten;

    /// <summary>Every route read, by project then as their code declares them.</summary>
    public IReadOnlyList<WebRoute> All { get; private set; } = [];

    /// <summary>Whether the routes have been read once.</summary>
    public bool HasRead => !unread;

    /// <summary>Whether a read is due: none yet, or a project's file changed since.</summary>
    public bool Wants => unread || stale.Count > 0;

    /// <summary>How many changes have made routes due, each <see cref="Stale"/> and <see cref="Forget"/>.</summary>
    public int Changes { get; private set; }

    /// <summary>The web projects read, with their routes or none.</summary>
    public IEnumerable<string> Projects => byProject.Keys;

    /// <summary>What the next read asks for: every project (none named) until the first, then the stale ones; as of the
    /// changes made so far.</summary>
    public RoutesAsked ToRead() => new(unread ? [] : [.. stale.Keys], Changes);

    /// <summary>A read's answer for what it asked: the projects asked for that it no longer finds are gone, and what a change
    /// made due after it was asked stays due.</summary>
    public void Took(RoutesFound found, RoutesAsked asked)
    {
        if (asked.Projects.Count == 0)
        {
            byProject.Clear();
            unread = forgotten > asked.Changes;
        }
        foreach (string project in asked.Projects.Count == 0 ? [.. stale.Keys] : asked.Projects)
        {
            byProject.Remove(project);
            if (stale.TryGetValue(project, out int since) && since <= asked.Changes)
            {
                stale.Remove(project);
            }
        }
        // Refresh by declaration, even when the same library is mapped into several hosts.
        ILookup<string, WebRoute> declared = found.Routes.ToLookup(r => r.DeclaringProject, PathNames.Comparer);
        foreach (string project in found.Projects)
        {
            byProject[project] = [.. declared[project]];
        }
        All = [.. byProject
            .OrderBy(p => Path.GetFileNameWithoutExtension(p.Key), StringComparer.OrdinalIgnoreCase)
            .SelectMany(p => p.Value)];
    }

    /// <summary>A project's file changed: its routes are read again at the next read (none for a project that is no web
    /// project, which the read finds out cheaply).</summary>
    public void Stale(string project) => stale[project] = ++Changes;

    /// <summary>Every project is read again, as at first (a new language server, a project come or gone).</summary>
    public void Forget()
    {
        unread = true;
        forgotten = ++Changes;
        stale.Clear();
    }

    public bool IsWeb(string project) => byProject.ContainsKey(project);
}

/// <summary>What a read of the routes asks for (every project when it names none), and how many changes it reads as of
/// (<see cref="RouteCatalog.Changes"/>).</summary>
public sealed record RoutesAsked(IReadOnlyList<string> Projects, int Changes);

/// <summary>How a route and an .http file's requests meet: a request calls a route when its method is one the route takes
/// and its URL's path, after its host, fits the route's template (a parameter's segment taking any value, a
/// <c>{{variable}}</c> too); and the request the gutter's send makes for a route that none calls.</summary>
public static partial class RouteRequests
{
    /// <summary>The method a route's request is sent with: its first, else GET (POST for a hub's negotiation).</summary>
    public static string MethodOf(WebRoute route) => route.Kind == RouteKinds.SignalR ? "POST" : route.Methods.FirstOrDefault() ?? "GET";

    /// <summary>A route's title: "GET /todos/{id}".</summary>
    public static string Title(WebRoute route) =>
        $"{(route.Kind == RouteKinds.SignalR ? "HUB" : route.Methods.Count == 0 ? "ANY" : string.Join("|", route.Methods))} {route.Template}{(route.Query is { } query ? "?" + query : string.Empty)}";

    /// <summary>Whether a request sent from the gutter can reach the route: a gRPC method needs a gRPC client.</summary>
    public static bool Sendable(WebRoute route) => route.Kind != RouteKinds.Grpc;

    /// <summary>Whether a route takes a method: any when it names none, else one of its own, in any case.</summary>
    public static bool Takes(WebRoute route, string method)
    {
        IReadOnlyList<string> methods = route.Methods;
        if (methods.Count == 0)
        {
            return true;
        }
        for (int i = 0; i < methods.Count; i++)
        {
            if (string.Equals(methods[i], method, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a request calls a route.</summary>
    public static bool Calls(EndpointRequest request, WebRoute route)
    {
        if (route.Kind == RouteKinds.Grpc || (!Takes(route, request.Method) && !(route.Kind == RouteKinds.SignalR && request.Method == "POST")))
        {
            return false;
        }
        if (PathOf(request.Url) is not { } path)
        {
            return false;
        }
        string template = route.Kind == RouteKinds.SignalR && path.EndsWith("/negotiate", StringComparison.OrdinalIgnoreCase) ? route.Template.TrimEnd('/') + "/negotiate" : route.Template;
        return Fits(template, path) && (route.Query is not { } query || request.Url.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The path a request's URL asks for: after a leading <c>{{variable}}</c> or <c>scheme://host</c>, before its
    /// query; null when it has neither and is no path.</summary>
    public static string? PathOf(string url)
    {
        string rest = url.Trim();
        if (rest.StartsWith("{{", StringComparison.Ordinal))
        {
            int close = rest.IndexOf("}}", StringComparison.Ordinal);
            if (close < 0)
            {
                return null;
            }
            rest = rest[(close + 2)..];
        }
        else if (rest.IndexOf("://", StringComparison.Ordinal) is int scheme and > 0)
        {
            int slash = rest.IndexOf('/', scheme + 3);
            rest = slash < 0 ? "/" : rest[slash..];
        }
        else if (!rest.StartsWith('/'))
        {
            return null;
        }
        int end = rest.IndexOfAny(['?', '#']);
        return "/" + (end < 0 ? rest : rest[..end]).Trim('/');
    }

    /// <summary>Whether a path fits a template, segment by segment as ASP.NET Core's matcher reads it: a literal by its
    /// letters in any case, a parameter by any value, an optional one by none, a catch-all by the rest.</summary>
    public static bool Fits(string template, string path) => RouteTemplate.Of(template).Fits(path);

    [GeneratedRegex(@"(\{[^{}]+\})")]
    internal static partial Regex Parameter();

    /// <summary>The variable a project's requests name its address by, as <c>dotnet new webapi</c>'s .http file does.</summary>
    public static string HostVariable(string project) => Path.GetFileNameWithoutExtension(project) + "_HostAddress";

    /// <summary>The .http file a project's generated requests go to: the one beside it named for it.</summary>
    public static string FileFor(string project) => Path.Combine(Path.GetDirectoryName(project)!, Path.GetFileNameWithoutExtension(project) + ".http");

    /// <summary>Whether a route's request holds something the person may want to change before it goes: a body, or a value in
    /// its path, its query, its headers or a form.</summary>
    public static bool Asks(WebRoute route) => route.Kind != RouteKinds.SignalR
        && (route.BodyType is not null || route.Parameters.Any(p => p.Source is "route" or "query" or "body" or "header" or "form"));

    /// <summary>The request made up for a route no file has one for, in none itself (its line -1): to <paramref name="address"/>,
    /// each value of its path, query, headers and form one its type takes, those it may do without turned off, with its JSON
    /// body (<paramref name="body"/>, shaped from the body's type). <paramref name="file"/> is the .http file it would be
    /// saved in.</summary>
    public static RequestDraft Made(WebRoute route, string? body, string file, string address)
    {
        (int Start, int Length)? value = null;
        StringBuilder path = new();
        int from = 0;
        foreach (Match braced in Parameter().Matches(route.Template))
        {
            path.Append(route.Template, from, braced.Index - from);
            string name = NameIn(braced.Value);
            string made = Uri.EscapeDataString(SampleValue(route.Parameters.FirstOrDefault(p => p.Source == "route" && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? new RouteParameter(name, "route")));
            value ??= (path.Length, made.Length);
            path.Append(made);
            from = braced.Index + braced.Length;
        }
        path.Append(route.Template, from, route.Template.Length - from);
        List<(bool On, string Key, string Value)> query = [];
        if (route.Kind == RouteKinds.SignalR)
        {
            path = new StringBuilder(path.ToString().TrimEnd('/') + "/negotiate");
            query.Add((true, "negotiateVersion", "1"));
        }
        // A page's handler as the route names it, then each value its query takes.
        query.AddRange(RequestQuery.Split("?" + route.Query).Pairs.Select(p => (true, p.Key, p.Value)));
        query.AddRange(Sampled("query"));
        List<(bool On, string Key, string Value)> headers = [(true, "Accept", route.Kind is RouteKinds.RazorPage or RouteKinds.Blazor ? "text/html" : "application/json")];
        headers.AddRange(route.Parameters.Where(p => p.Source == "header").Select(p => (!p.Optional, p.Name, SampleValue(p))));
        string form = RequestQuery.Join(string.Empty, Sampled("form").Where(p => p.On).Select(p => new KeyValuePair<string, string>(p.Key, p.Value))).TrimStart('?');
        if (route.BodyType is not null || form.Length > 0)
        {
            headers.Add((true, "Content-Type", route.BodyType is not null ? "application/json" : "application/x-www-form-urlencoded"));
        }
        string url = RequestQuery.Join(address.TrimEnd('/') + path, query.Where(p => p.On).Select(p => new KeyValuePair<string, string>(p.Key, p.Value)));
        EndpointRequest request = new(file, -1, string.Empty, MethodOf(route), url, [.. headers.Where(h => h.On).Select(h => new KeyValuePair<string, string>(h.Key, h.Value))], body ?? form, []);
        return new RequestDraft(request, address, query, headers) { PathValue = value };

        IEnumerable<(bool On, string Key, string Value)> Sampled(string source) =>
            route.Parameters.Where(p => p.Source == source && !IsFile(p)).Select(p => (!p.Optional, Uri.EscapeDataString(p.Name), Uri.EscapeDataString(SampleValue(p))));
    }

    /// <summary>Whether a form's value is an uploaded file, which no made-up text stands for.</summary>
    private static bool IsFile(RouteParameter parameter) => parameter.Type?.StartsWith("IFormFile", StringComparison.Ordinal) == true;

    /// <summary>A request as it is written at the end of its project's .http file: a comment naming it, its host the project's
    /// address variable where it goes to <paramref name="address"/>, its parts as it has them. The file begins with that
    /// variable where it sets none.</summary>
    public static string Entry(EndpointRequest request, string project, string existing, string address)
    {
        StringBuilder written = new();
        string host = HostVariable(project);
        HttpFile.Preamble(written, existing, host, address);
        EndpointRequest kept = Hosted(request, project, address);
        written.Append("# ").Append(request.Method).Append(' ').Append(PathOf(kept.Url) ?? kept.Url).Append('\n').Append(HttpFileEdit.Written(kept, "\n")).Append("\n###\n");
        return written.ToString();
    }

    /// <summary>A request as <see cref="Entry"/> writes it: sent to its project's address variable where it names
    /// <paramref name="address"/>.</summary>
    public static EndpointRequest Hosted(EndpointRequest request, string project, string address) =>
        SameHost(request.Url, address) ? request with { Url = WithHost(request.Url, "{{" + HostVariable(project) + "}}") } : request;

    /// <summary>A parameter's name in a template's braces: <c>{*rest:int=1?}</c>'s is rest.</summary>
    private static string NameIn(string braced) => braced.Trim('{', '}').TrimStart('*').Split(':', '=', '?')[0];

    /// <summary>A value a route parameter takes, by its constraints or type, for the variable the request names it by.</summary>
    private static string SampleValue(RouteParameter parameter)
    {
        string kind = (parameter.Constraints ?? parameter.Type ?? string.Empty).ToLowerInvariant();
        return kind.Contains("guid", StringComparison.Ordinal) ? Guid.Empty.ToString()
            : kind.Contains("int", StringComparison.Ordinal) || kind.Contains("long", StringComparison.Ordinal) || kind.Contains("decimal", StringComparison.Ordinal)
                || kind.Contains("double", StringComparison.Ordinal) || kind.Contains("float", StringComparison.Ordinal) || kind.Contains("min(", StringComparison.Ordinal) ? "1"
            : kind.Contains("bool", StringComparison.Ordinal) ? "true"
            : kind.Contains("datetime", StringComparison.Ordinal) || kind.Contains("dateonly", StringComparison.Ordinal) ? "2000-01-01"
            : parameter.Name;
    }

    /// <summary>A request's URL sent to another address: its leading <c>{{variable}}</c> or <c>scheme://host</c> replaced and
    /// what follows kept (its path, query and fragment, whichever comes first), a path alone put after it.</summary>
    public static string WithHost(string url, string address)
    {
        string trimmed = url.Trim();
        string rest = trimmed[HostLength(trimmed)..];
        return address.TrimEnd('/') + (rest.Length == trimmed.Length && !rest.StartsWith('/') ? "/" + rest : rest);
    }

    /// <summary>Whether two URLs name one host, a <c>{{variable}}</c> by its name.</summary>
    public static bool SameHost(string url, string other) =>
        url.Trim() is var one && other.Trim() is var two && one.AsSpan(0, HostLength(one)).Equals(two.AsSpan(0, HostLength(two)), StringComparison.OrdinalIgnoreCase);

    /// <summary>A URL without the name and password before its host.</summary>
    public static string WithoutCredentials(string url) =>
        url.AsSpan(0, HostLength(url)).LastIndexOf('@') is >= 0 and int at && url.IndexOf("://", StringComparison.Ordinal) is > 0 and int scheme && scheme < at
            ? string.Concat(url.AsSpan(0, scheme + 3), url.AsSpan(at + 1)) : url;

    /// <summary>How much of a URL its leading <c>{{variable}}</c> or <c>scheme://host</c> is; none of one that names no host.</summary>
    public static int HostLength(string url)
    {
        if (url.StartsWith("{{", StringComparison.Ordinal) && url.IndexOf("}}", StringComparison.Ordinal) is int close and > 0)
        {
            return close + 2;
        }
        if (url.IndexOf("://", StringComparison.Ordinal) is int scheme and > 0)
        {
            int end = url.IndexOfAny(['/', '?', '#'], scheme + 3);
            return end < 0 ? url.Length : end;
        }
        return 0;
    }

    /// <summary>The address a program serves first, by the URLs it was given (ASP.NET Core's <c>ASPNETCORE_URLS</c> or a
    /// profile's <c>applicationUrl</c>), HTTP's before HTTPS's: a wildcard host read as this machine's.</summary>
    public static string? AddressOf(string? urls)
    {
        string[] each = (urls ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? chosen = each.FirstOrDefault(u => u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? each.FirstOrDefault();
        if (chosen is null)
        {
            return null;
        }
        return Wildcard().Replace(chosen, "${scheme}://localhost${port}").TrimEnd('/');
    }

    [GeneratedRegex(@"^(?<scheme>https?)://(?:\*|\+|0\.0\.0\.0|\[::\])(?<port>:\d+)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Wildcard();

    /// <summary>The line a request is on in the text of its file as given.</summary>
    public static EndpointRequest? RequestAt(string path, string text, int line) =>
        HttpFile.Parse(path, text).Requests.LastOrDefault(r => r.Line <= line);

    /// <summary>Where a route is written, as the editor counts the place (the server's place converted by the caller).</summary>
    public static string Where(WebRoute route, string? root) =>
        string.Create(CultureInfo.InvariantCulture, $"{PathNames.Shown(route.Path, root)}:{route.At.Line + 1}");
}

/// <summary>A route's template split into its segments once and kept, by its text, for every path walked against it as
/// spans: a literal compared by its letters in any case, a segment of parameters (and literals) by a regex made once, a
/// catch-all taking the rest, and the segments a path may leave out (an optional parameter, one with a default).</summary>
public sealed class RouteTemplate
{
    /// <summary>The templates split so far: those of a folder's routes, a few hundred, made again only past this many.</summary>
    private const int Kept = 4096;

    private static readonly ConcurrentDictionary<string, RouteTemplate> split = new(StringComparer.Ordinal);

    private readonly Segment[] segments;

    private RouteTemplate(string template)
    {
        List<Segment> parts = [];
        foreach (Range range in template.AsSpan().Split('/'))
        {
            string text = template[range];
            if (text.Length > 0)
            {
                parts.Add(new Segment(text));
            }
        }
        segments = [.. parts];
        Braces = template.AsSpan().Count('{');
    }

    /// <summary>How many '{' it holds: of two templates a path fits, the one with fewer is the literal one, and wins.</summary>
    public int Braces { get; }

    /// <summary>A template's split, made once for its text.</summary>
    public static RouteTemplate Of(string template)
    {
        if (split.TryGetValue(template, out RouteTemplate? known))
        {
            return known;
        }
        if (split.Count >= Kept)
        {
            split.Clear();
        }
        return split.GetOrAdd(template, static text => new RouteTemplate(text));
    }

    /// <summary>Whether a path fits it (<see cref="RouteRequests.Fits"/>), its segments walked in place.</summary>
    public bool Fits(ReadOnlySpan<char> path)
    {
        int at = 0;
        foreach (Range range in path.Split('/'))
        {
            ReadOnlySpan<char> got = path[range];
            if (got.IsEmpty)
            {
                continue;
            }
            if (at >= segments.Length)
            {
                return false;
            }
            Segment want = segments[at];
            if (want.CatchAll)
            {
                return true;
            }
            if (!want.Fits(got))
            {
                return false;
            }
            at++;
        }
        if (at < segments.Length && segments[at].CatchAll)
        {
            return true;
        }
        for (; at < segments.Length; at++)
        {
            if (!segments[at].MayBeLeftOut)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A segment of a template: a literal, or parameters with literals between (<c>{name}.{ext}</c>), each
    /// parameter taking some characters, a request's <c>{{variable}}</c> any.</summary>
    private sealed class Segment
    {
        private readonly string text;
        private readonly Regex? pattern;

        public Segment(string text)
        {
            this.text = text;
            CatchAll = text.StartsWith("{*", StringComparison.Ordinal);
            MayBeLeftOut = text.StartsWith('{') && (text.EndsWith("?}", StringComparison.Ordinal) || text.Contains('=', StringComparison.Ordinal));
            if (text.Contains('{', StringComparison.Ordinal))
            {
                StringBuilder written = new("^");
                string[] parts = RouteRequests.Parameter().Split(text);
                for (int i = 0; i < parts.Length; i++)
                {
                    written.Append(i % 2 == 1 ? ".+" : Regex.Escape(parts[i]));
                }
                // The project's template: on the linear engine, so no template holds a request's match past a moment.
                pattern = new Regex(written.Append('$').ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
            }
        }

        public bool CatchAll { get; }

        public bool MayBeLeftOut { get; }

        public bool Fits(ReadOnlySpan<char> got) => pattern?.IsMatch(got) ?? got.Equals(text, StringComparison.OrdinalIgnoreCase);
    }
}
