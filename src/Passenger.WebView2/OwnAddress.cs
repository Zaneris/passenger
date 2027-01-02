using System.IO.Compression;
using System.Net;
using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>The address of a page the program answers for itself, as the web view has it and as the program and the web do.</summary>
internal static class OwnAddress
{
    public const string Web = "https://";
    private const string Plain = "http", Secure = "https";

    public static bool IsWeb(Uri address) => address.Scheme is Plain or Secure;

    public static Uri Of(Uri address) => new(IWebPages.Own + address.AbsoluteUri);

    /// <summary>By https again, for one of the program's own; any other as it is.</summary>
    public static Uri Known(Uri address) => address.Scheme is IWebPages.Own + Plain or IWebPages.Own + Secure ? new Uri(Known(address.AbsoluteUri)) : address;

    /// <summary>The same of what stands in a header, as Origin and Referer do.</summary>
    public static string Known(string address) => address.StartsWith(IWebPages.Own + Plain, StringComparison.Ordinal) ? address[IWebPages.Own.Length..] : address;

    /// <summary>Scheme, host and port alone, which are what a page is another's by.</summary>
    public static string SiteOf(Uri address) => address.GetLeftPart(UriPartial.Authority);

    /// <summary>Whether two addresses are of one site: of one host, or of a part of it.</summary>
    public static bool IsNear(Uri one, Uri other) => one.IdnHost == other.IdnHost || one.IdnHost.EndsWith("." + other.IdnHost, StringComparison.Ordinal) || other.IdnHost.EndsWith("." + one.IdnHost, StringComparison.Ordinal);

    /// <summary>What a header says; empty for none.</summary>
    public static string Header(this WebAsked asked, string name) => FirstOf(asked.Headers, name);

    public static string Header(this WebAnswer answer, string name) => FirstOf(answer.Headers, name);

    private static string FirstOf(IReadOnlyList<KeyValuePair<string, string>> all, string name) => all.FirstOrDefault(each => Is(each, name)).Value ?? string.Empty;

    public static string WithoutPlace(Uri address) => address.AbsoluteUri.Split('#')[0];

    /// <summary>Where an answer sends whoever asked; null for one that is the thing itself.</summary>
    public static Uri? LedOn(WebAnswer answer, Uri from) => answer.Status is 301 or 302 or 303 or 307 or 308 && answer.Headers.FirstOrDefault(each => Is(each, "Location")).Value is { } to && Uri.TryCreate(from, to, out Uri? on) ? on : null;

    /// <summary>An answer as the web view takes it: unpacked, which it does for the web's own alone, and open to the pages it was to be open to, by their address there. One that says nothing
    /// of how long it holds is asked for each time, as WebView2 does.</summary>
    public static WebAnswer Read(WebAnswer answer)
    {
        const string Packed = "Content-Encoding", Long = "Content-Length", Open = "Access-Control-Allow-Origin", Holds = "Cache-Control";
        string? how = answer.Headers.FirstOrDefault(each => Is(each, Packed)).Value;
        Stream? content = answer.Content;
        content = content is null ? null : how?.ToUpperInvariant() switch
        {
            "GZIP" => new GZipStream(content, CompressionMode.Decompress),
            "BR" => new BrotliStream(content, CompressionMode.Decompress),
            "DEFLATE" => new ZLibStream(content, CompressionMode.Decompress),
            _ => content,
        };
        IEnumerable<KeyValuePair<string, string>> headers = answer.Headers.Where(each => !Is(each, Packed) && !(Is(each, Long) && content != answer.Content))
            .Select(each => Is(each, Open) && each.Value.StartsWith(Plain, StringComparison.Ordinal) ? KeyValuePair.Create(each.Key, IWebPages.Own + each.Value) : each);
        return answer with { Headers = [.. headers, .. answer.Headers.Any(each => Is(each, Holds)) ? [] : new[] { KeyValuePair.Create(Holds, "no-store"), KeyValuePair.Create(PageScript.Put, Holds) }], Content = content };
    }

    private static bool Is(KeyValuePair<string, string> header, string name) => string.Equals(header.Key, name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Who asks for a part of a page.</summary>
/// <param name="Site">Scheme, host and port, as the web knows them; "null" for a page of none, as one of a text or a file is.</param>
/// <param name="IsOwn">Whether it is a page the program answered for, and none of the web's.</param>
/// <param name="IsKnown">Whether the request says so itself; one that says nothing is taken for the page's that is there.</param>
internal sealed record Asker(string? Site, bool IsOwn, bool IsKnown)
{
    public const string Header = "Origin", Nobody = "null";

    /// <param name="page">Whose page is there, where it is one of the program's own.</param>
    public static Asker Of(WebAsked asked, string? page)
    {
        string told = asked.Header(Header) is { Length: > 0 } origin ? origin : asked.Header("Referer");
        return told.Length == 0 ? new Asker(page, page is not null, IsKnown: false)
            : Uri.TryCreate(told, UriKind.Absolute, out Uri? from) ? new Asker(OwnAddress.SiteOf(OwnAddress.Known(from)), from.Scheme.StartsWith(IWebPages.Own, StringComparison.Ordinal), IsKnown: true)
            : new Asker(Nobody, IsOwn: false, IsKnown: true);
    }

    public bool IsAt(Uri address) => Site == OwnAddress.SiteOf(address);

    /// <summary>Whether a script of the asker's reads an answer from there (Access-Control-Allow-Origin).</summary>
    public bool MayRead(WebAnswer answer, Uri address) => IsAt(address) || answer.Header("Access-Control-Allow-Origin") is { Length: > 0 } leave && (leave == "*" || leave == Site);
}

/// <summary>What a page of the program's own asks for and the program leaves to the web: asked here, as such a page's web view asks nobody for it, and only as a browser would.</summary>
internal static class WebItself
{
    private const string Method = "Access-Control-Request-Method", Headers = "Access-Control-Request-Headers";

    // Sent on by an answer to another address, a request is another one, and is looked at again before it goes.
    private static readonly HttpClient Client = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, UseCookies = false, AllowAutoRedirect = false });

    /// <summary>Whether it is a browser's question before a request itself (a preflight).</summary>
    public static bool IsQuestion(WebAsked asked) => asked.Method == HttpMethod.Options.Method && asked.Header(Method).Length > 0;

    /// <summary>Null where nobody answers, as a browser has it.</summary>
    public static async Task<WebAnswer?> AnswerAsync(CoreWebView2WebResourceRequest request)
    {
        try
        {
            using HttpRequestMessage asks = new(new HttpMethod(request.Method), request.Uri);
            if (request.Content is { } sent)
            {
                asks.Content = new StreamContent(sent);
            }
            foreach ((string name, string value) in request.Headers.Held.All)
            {
                if (!asks.Headers.TryAddWithoutValidation(name, value))
                {
                    asks.Content?.Headers.TryAddWithoutValidation(name, value);
                }
            }
            HttpResponseMessage answered = await Client.SendAsync(asks, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            return new WebAnswer((int)answered.StatusCode, answered.ReasonPhrase ?? string.Empty,
                [.. Of(answered).Where(each => !string.Equals(each.Key, "Transfer-Encoding", StringComparison.OrdinalIgnoreCase))], await answered.Content.ReadAsStreamAsync().ConfigureAwait(false));
        }
        catch (Exception failed) when (failed is HttpRequestException or IOException or TaskCanceledException)
        {
            return null;
        }
    }

    private static IEnumerable<KeyValuePair<string, string>> Of(HttpResponseMessage answered) =>
        answered.Headers.NonValidated.Concat(answered.Content.Headers.NonValidated).SelectMany(each => each.Value.Select(value => KeyValuePair.Create(each.Key, value)));

    /// <summary>What a host is asked before a request of another's page (a preflight); null for one such as any form or picture makes, which is sent as it is.</summary>
    public static CoreWebView2WebResourceRequest? QuestionBefore(CoreWebView2WebResourceRequest request, string from)
    {
        string[] own = OwnOf(request);
        if (request.Method is "GET" or "HEAD" or "POST" && own.Length == 0)
        {
            return null;
        }
        HeaderList headers = new();
        headers.Add(Asker.Header, from);
        headers.Add(Method, request.Method);
        if (own.Length > 0)
        {
            headers.Add(Headers, string.Join(',', own));
        }
        return new CoreWebView2WebResourceRequest(request.Uri, HttpMethod.Options.Method, null, headers);
    }

    /// <summary>The headers of a request that a page put there itself and that not anybody may be sent.</summary>
    private static string[] OwnOf(CoreWebView2WebResourceRequest request) => [.. request.Headers.Held.All.Where(each => !IsPlain(each)).Select(each => each.Key.ToLowerInvariant()).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>Whether what a host answered to that lets the request come.</summary>
    public static bool Allows(WebAnswer answer, CoreWebView2WebResourceRequest request, string from)
    {
        const int Good = 200, NoLonger = 300;
        ILookup<string, string> says = answer.Headers.SelectMany(each => each.Value.Split(',', StringSplitOptions.TrimEntries).Select(value => (each.Key, Value: value))).ToLookup(each => each.Key, each => each.Value, StringComparer.OrdinalIgnoreCase);
        bool isWithCookies = request.Headers.Contains("Cookie");
        // A star is no leave for a request with cookies, nor the one for headers a leave for Authorization.
        return answer.Status is >= Good and < NoLonger && (says["Access-Control-Allow-Origin"].Contains(from) || (!isWithCookies && says["Access-Control-Allow-Origin"].Contains("*")))
            && (request.Method is "GET" or "HEAD" or "POST" || Holds("Access-Control-Allow-Methods", request.Method)) && OwnOf(request).All(name => Holds("Access-Control-Allow-Headers", name));

        bool Holds(string by, string what) => says[by].Contains(what, StringComparer.OrdinalIgnoreCase) || (!isWithCookies && what != "authorization" && says[by].Contains("*"));
    }

    /// <summary>A header that is the browser's own, or that a page may send anybody.</summary>
    private static bool IsPlain(KeyValuePair<string, string> header) => header.Key.ToUpperInvariant() switch
    {
        "ACCEPT" or "ACCEPT-LANGUAGE" or "ACCEPT-ENCODING" or "CONTENT-LANGUAGE" or "CONTENT-LENGTH" or "CONNECTION" or "COOKIE" or "HOST" or "ORIGIN" or "RANGE" or "REFERER" or "USER-AGENT" or "CACHE-CONTROL" or "PRAGMA" or "UPGRADE-INSECURE-REQUESTS" or "DNT" or "PRIORITY" => true,
        "CONTENT-TYPE" => header.Value.Split(';')[0].Trim().ToUpperInvariant() is "TEXT/PLAIN" or "MULTIPART/FORM-DATA" or "APPLICATION/X-WWW-FORM-URLENCODED",
        string name => name.StartsWith("SEC-", StringComparison.Ordinal),
    };
}
