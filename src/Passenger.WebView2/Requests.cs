using System.Collections;
using System.Globalization;

namespace Microsoft.Web.WebView2.Core;

// What a page asks for and what a program answers it with (WebResourceRequested), as WebView2 has them.

/// <summary>What a program is asked in time for: where it takes one, it is waited for until it is done with it.</summary>
public partial class CoreWebView2Deferral : IDisposable
{
    private Action? completed;

    internal CoreWebView2Deferral(Action completed) => this.completed = completed;

    public void Complete() => Interlocked.Exchange(ref completed, null)?.Invoke();

    public void Dispose()
    {
        Complete();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Headers one after another.</summary>
public partial class CoreWebView2HttpHeadersCollectionIterator : IEnumerator<KeyValuePair<string, string>>
{
    private readonly KeyValuePair<string, string>[] all;
    private int at = -1;

    internal CoreWebView2HttpHeadersCollectionIterator(IEnumerable<KeyValuePair<string, string>> all) => this.all = [.. all];

    public bool HasCurrentHeader => at < all.Length && all.Length > 0;

    public KeyValuePair<string, string> Current => all[Math.Max(0, at)];

    object IEnumerator.Current => Current;

    public bool MoveNext() => ++at < all.Length;

    public void Reset() => at = -1;

    public void Dispose() => GC.SuppressFinalize(this);
}

/// <summary>Headers in their order, found by any letters' case.</summary>
internal sealed class HeaderList
{
    private readonly List<KeyValuePair<string, string>> all = [];

    /// <summary>Headers as a program writes them, one a line.</summary>
    public static HeaderList Of(string? lines)
    {
        HeaderList made = new();
        foreach (string line in (lines ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = line.IndexOf(':');
            made.Add(colon > 0 ? line[..colon].Trim() : throw new ArgumentException("Value does not fall within the expected range."), line[(colon + 1)..].Trim());
        }
        return made;
    }

    public static HeaderList Of(IEnumerable<KeyValuePair<string, string>> all)
    {
        HeaderList made = new();
        made.all.AddRange(all);
        return made;
    }

    public IReadOnlyList<KeyValuePair<string, string>> All => all;

    public void Add(string name, string value) => all.Add(new(name, value));

    public void Set(string name, string value)
    {
        int at = all.FindIndex(each => Is(each, name));
        if (at < 0)
        {
            Add(name, value);
            return;
        }
        all[at] = new(all[at].Key, value);
    }

    public void Remove(string name) => all.RemoveAll(each => Is(each, name));

    public bool Has(string name) => all.Exists(each => Is(each, name));

    public string First(string name) => Has(name) ? all.Find(each => Is(each, name)).Value : throw new ArgumentException("Value does not fall within the expected range.");

    /// <summary>All of one name, each by the name as it is asked for.</summary>
    public CoreWebView2HttpHeadersCollectionIterator Named(string name) => new(all.Where(each => Is(each, name)).Select(each => KeyValuePair.Create(name, each.Value)));

    private static bool Is(KeyValuePair<string, string> each, string name) => string.Equals(each.Key, name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The headers a page is asked for with.</summary>
public partial class CoreWebView2HttpRequestHeaders : IEnumerable<KeyValuePair<string, string>>
{
    internal CoreWebView2HttpRequestHeaders()
    {
    }

    internal HeaderList Held { get; init; } = new();

    /// <summary>Told as the program changes one, where that goes nowhere: the system's web view takes an address alone.</summary>
    internal Action? Changed { get; init; }

    public string GetHeader(string name) => Held.First(name);

    public CoreWebView2HttpHeadersCollectionIterator GetHeaders(string name) => Held.Named(name);

    public bool Contains(string name) => Held.Has(name);

    public void SetHeader(string name, string value)
    {
        Held.Set(name, value);
        Changed?.Invoke();
    }

    public void RemoveHeader(string name) => Held.Remove(name);

    public CoreWebView2HttpHeadersCollectionIterator GetIterator() => new(Held.All);

    public CoreWebView2HttpHeadersCollectionIterator GetEnumerator() => GetIterator();

    IEnumerator<KeyValuePair<string, string>> IEnumerable<KeyValuePair<string, string>>.GetEnumerator() => GetIterator();

    IEnumerator IEnumerable.GetEnumerator() => GetIterator();
}

/// <summary>The headers of an answer, of which there may be several of one name.</summary>
public partial class CoreWebView2HttpResponseHeaders : IEnumerable<KeyValuePair<string, string>>
{
    internal CoreWebView2HttpResponseHeaders(HeaderList held) => Held = held;

    internal HeaderList Held { get; }

    public void AppendHeader(string name, string value) => Held.Add(name, value);

    public bool Contains(string name) => Held.Has(name);

    public string GetHeader(string name) => Held.First(name);

    public CoreWebView2HttpHeadersCollectionIterator GetHeaders(string name) => Held.Named(name);

    public CoreWebView2HttpHeadersCollectionIterator GetIterator() => new(Held.All);

    public CoreWebView2HttpHeadersCollectionIterator GetEnumerator() => GetIterator();

    IEnumerator<KeyValuePair<string, string>> IEnumerable<KeyValuePair<string, string>>.GetEnumerator() => GetIterator();

    IEnumerator IEnumerable.GetEnumerator() => GetIterator();
}

/// <summary>What a page asks for, or a program for a page.</summary>
public partial class CoreWebView2WebResourceRequest
{
    internal CoreWebView2WebResourceRequest(string uri, string method, Stream? content, HeaderList headers) =>
        (Uri, Method, Content, Headers) = (uri, method, content, new CoreWebView2HttpRequestHeaders { Held = headers, Changed = () => IsChanged = true });

    /// <summary>Whether the program gave it another header.</summary>
    internal bool IsChanged { get; private set; }

    public Stream? Content { get; set; }

    public CoreWebView2HttpRequestHeaders Headers { get; }

    public string Method { get; set; }

    public string Uri { get; set; }
}

/// <summary>What a program answers a page with.</summary>
public partial class CoreWebView2WebResourceResponse
{
    internal CoreWebView2WebResourceResponse(Stream? content, int status, string? reason, HeaderList headers) =>
        (Content, StatusCode, ReasonPhrase, Headers) = (content, status, reason ?? string.Empty, new CoreWebView2HttpResponseHeaders(headers));

    public Stream? Content { get; set; }

    public CoreWebView2HttpResponseHeaders Headers { get; }

    public string ReasonPhrase { get; set; }

    public int StatusCode { get; set; }
}

/// <summary>A page asks for something: a program may answer it itself, at once or once it is done with a deferral.</summary>
public partial class CoreWebView2WebResourceRequestedEventArgs : EventArgs
{
    private int waits;
    private Action<CoreWebView2WebResourceResponse?>? then;

    internal CoreWebView2WebResourceRequestedEventArgs(CoreWebView2WebResourceRequest request, CoreWebView2WebResourceContext context) => (Request, ResourceContext) = (request, context);

    public CoreWebView2WebResourceRequest Request { get; }

    public CoreWebView2WebResourceContext ResourceContext { get; }

    public CoreWebView2WebResourceResponse? Response { get; set; }

    public CoreWebView2WebResourceRequestSourceKinds RequestedSourceKind => CoreWebView2WebResourceRequestSourceKinds.Document;

    public CoreWebView2Deferral GetDeferral()
    {
        waits++;
        return new CoreWebView2Deferral(() =>
        {
            waits--;
            Tell();
        });
    }

    /// <summary>Has what the program answered told once it has, null where it left the page to the web.</summary>
    internal void Tell(Action<CoreWebView2WebResourceResponse?> to)
    {
        then = to;
        Tell();
    }

    private void Tell()
    {
        if (waits == 0 && then is { } told)
        {
            then = null;
            told(Response);
        }
    }
}

public partial class CoreWebView2Environment
{
    public CoreWebView2WebResourceResponse CreateWebResourceResponse(Stream? Content, int StatusCode, string? ReasonPhrase, string? Headers) => new(Content, StatusCode, ReasonPhrase, HeaderList.Of(Headers));

    public CoreWebView2WebResourceRequest CreateWebResourceRequest(string uri, string Method, Stream? postData, string? Headers) => new(uri, Method, postData, HeaderList.Of(Headers));
}

/// <summary>Which of a page's requests the program wants to hear of: by address, where * stands for any letters and ? for one, and by what they are for.</summary>
internal sealed class RequestFilters
{
    private readonly List<(string Pattern, System.Text.RegularExpressions.Regex Addresses, CoreWebView2WebResourceContext For)> all = [];

    public void Add(string pattern, CoreWebView2WebResourceContext context) => all.Add((pattern, Read(pattern), context));

    /// <summary>One that isn't there is refused, as WebView2 does.</summary>
    public void Remove(string pattern, CoreWebView2WebResourceContext context)
    {
        int at = all.FindIndex(each => each.Pattern == pattern && each.For == context);
        all.RemoveAt(at >= 0 ? at : throw new ArgumentException("Value does not fall within the expected range."));
    }

    public bool Has(string uri, CoreWebView2WebResourceContext context) => all.Exists(each => (each.For == CoreWebView2WebResourceContext.All || each.For == context) && each.Addresses.IsMatch(uri));

    /// <summary>The hosts a filter names in full, which are the program's own by that.</summary>
    public IEnumerable<string> Hosts => all.Select(each => HostOf(each.Pattern)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    private static string? HostOf(string pattern)
    {
        const string Separates = "://";
        int from = pattern.IndexOf(Separates, StringComparison.Ordinal);
        if (from < 0 || pattern[..from] is not ("https" or "http"))
        {
            return null;
        }
        string rest = pattern[(from + Separates.Length)..];
        int end = rest.IndexOf('/');
        return end > 0 && rest[..end] is var host && !host.AsSpan().ContainsAny('*', '?') ? host : null;
    }

    private static System.Text.RegularExpressions.Regex Read(string pattern)
    {
        const char Escape = '\\';
        System.Text.StringBuilder made = new("^");
        for (int i = 0; i < pattern.Length; i++)
        {
            bool isPlain = pattern[i] == Escape && i + 1 < pattern.Length;
            char each = pattern[isPlain ? ++i : i];
            made.Append(isPlain || each is not ('*' or '?') ? System.Text.RegularExpressions.Regex.Escape(each.ToString(CultureInfo.InvariantCulture)) : each == '*' ? ".*" : ".");
        }
        return new System.Text.RegularExpressions.Regex(made.Append('$').ToString(), System.Text.RegularExpressions.RegexOptions.NonBacktracking | System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.Singleline);
    }
}
