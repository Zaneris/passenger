using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

namespace Passenger.Core;

/// <summary>Every request Passenger itself makes of a host (its updates, JSON schemas, Source Link, package feeds): nothing
/// in it but the request, what its caller adds and a User-Agent naming Passenger and its version; no cookie an earlier
/// answer set and no trace header from an activity that happens to be current; an answer read whole held to the most
/// its client takes; and a request to this machine never through a proxy (<see cref="Proxy"/>).</summary>
public static partial class OutboundHttp
{
    /// <summary>The proxy the window put in force (<see cref="Use"/>), asked on any thread.</summary>
    private static IWebProxy? chosen;

    /// <summary>The proxy a request Passenger makes goes through, asked as each connection is made, so a change of Settings
    /// is in force from then on: the environment's where it names one (<c>http_proxy</c>, <c>https_proxy</c> or
    /// <c>all_proxy</c>, in either case), else Settings', else the system's whole; a request to this machine never through
    /// any (<see cref="PassingThisMachineBy"/>), as a proxy on another machine would reach its own.</summary>
    public static IWebProxy Proxy { get; } = new Following();

    /// <summary>The proxy Settings chose, which every request goes through where the environment names none: null for the
    /// system's own (<see cref="None"/> for no proxy, <see cref="Custom"/> for one the person named).</summary>
    public static void Use(IWebProxy? choice) => Volatile.Write(ref chosen, choice);

    /// <summary>No proxy at all: every request goes to its host directly.</summary>
    public static IWebProxy None { get; } = new Direct();

    /// <summary>The proxy Settings' fields name: an HTTP proxy at <paramref name="host"/>:<paramref name="port"/>, with the
    /// username and password given where one is, a request to a host <paramref name="noProxyFor"/> names (its name, or a
    /// suffix of it after a leading dot or star) sent directly instead.</summary>
    public static IWebProxy Custom(string host, int port, string? username, string? password, IReadOnlyList<string>? noProxyFor)
    {
        WebProxy proxy = new(new UriBuilder("http", host, port).Uri) { Credentials = username is { Length: > 0 } ? new NetworkCredential(username, password ?? string.Empty) : null };
        return noProxyFor is { Count: > 0 } ? new Bypassed(proxy, noProxyFor) : proxy;
    }

    /// <summary>Where Settings keeps a proxy's username and password, which a 407 names: the window gives it (Settings |
    /// General | Network), Settings alone where none is given, as Core does not name the window's pages.</summary>
    public static Func<Words>? AuthenticationWhere { get; set; }

    /// <summary>A proxy that passes this machine by (<see cref="WebAddress.OnThisMachine"/>), and is <paramref name="proxy"/>
    /// for every other host.</summary>
    public static IWebProxy PassingThisMachineBy(IWebProxy proxy) => new ThisMachineDirect(proxy);

    /// <summary>A client, to keep for the process, whose requests give up after <paramref name="timeout"/> (infinite where
    /// the caller holds its own) and whose answers read whole may be <paramref name="most"/> bytes at most; with
    /// <paramref name="anyCertificate"/>, one taking a server's certificate unchecked; without <paramref
    /// name="followsRedirects"/>, one handing a redirect to its caller to judge; with <paramref name="to"/>, one sending
    /// each request to the address it gives (a stand-in's); with <paramref name="proxy"/>, that proxy exactly.</summary>
    public static HttpClient Client(TimeSpan timeout, long most, bool anyCertificate = false, bool followsRedirects = true, Func<Uri, Uri>? to = null,
        IWebProxy? proxy = null)
    {
        SocketsHttpHandler handler = new()
        {
            AllowAutoRedirect = followsRedirects,
            UseCookies = false,
            ActivityHeadersPropagator = null,
            // A host whose address changes is reached at its new one by a client kept for the process.
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            Proxy = proxy ?? Proxy,
        };
        if (anyCertificate)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }
        return new HttpClient(to is null ? handler : new Rerouted(handler, to)) { Timeout = timeout, MaxResponseContentBufferSize = most };
    }

    /// <summary>Sends each request to the address a function gives for it.</summary>
    private sealed class Rerouted(HttpMessageHandler inner, Func<Uri, Uri> to) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = to(request.RequestUri!);
            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>A request carrying Passenger's User-Agent (some hosts, GitHub's API among them, refuse one without).</summary>
    public static HttpRequestMessage Request(HttpMethod method, Uri uri)
    {
        HttpRequestMessage request = new(method, uri);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Passenger", Product.Version));
        return request;
    }

    /// <summary>What an address answers, read whole through <paramref name="client"/> and held to <paramref name="most"/>
    /// bytes, refused unread where its length says more; else why not: <paramref name="missing"/> where it answers 404, its
    /// size where past the most (<paramref name="named"/> naming it), its status, or why no answer came.</summary>
    public static Task<(byte[]? Bytes, Words? Why)> ReadAsync(HttpClient client, Uri address, long most, Words named, Words missing, CancellationToken cancel) =>
        ReadAsync(client, address, most, named, missing, accepting: null, cancel);

    /// <summary>What an address answers as <see cref="ReadAsync(HttpClient, Uri, long, string, string, CancellationToken)"/>
    /// reads it, the request asking for <paramref name="accepting"/>'s media type where one is given (GitHub's API's own).</summary>
    public static async Task<(byte[]? Bytes, Words? Why)> ReadAsync(HttpClient client, Uri address, long most, Words named, Words missing, string? accepting, CancellationToken cancel)
    {
        try
        {
            using HttpRequestMessage request = Request(HttpMethod.Get, address);
            if (accepting is not null)
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accepting));
            }
            using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return (null, missing);
            }
            if (response.StatusCode == HttpStatusCode.ProxyAuthenticationRequired)
            {
                return (null, NeedsAuthentication(Words.Verbatim(((int)response.StatusCode).ToString(CultureInfo.InvariantCulture))));
            }
            if (!response.IsSuccessStatusCode)
            {
                return (null, Answers(address.ToString(), ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture), response.ReasonPhrase ?? string.Empty));
            }
            if (response.Content.Headers.ContentLength is > 0 and var length && length > most)
            {
                return (null, TooLarge(named, Sizes.Words(length), Sizes.Words(most)));
            }
            Stream stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                return await Streams.BoundedAsync(stream, most, cancel).ConfigureAwait(false) is { } bytes
                    ? (bytes, null)
                    : (null, MoreThan(named, Sizes.Words(most)));
            }
        }
        catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.ProxyAuthenticationRequired)
        {
            return (null, NeedsAuthentication(Words.Verbatim(((int)error.StatusCode!).ToString(CultureInfo.InvariantCulture))));
        }
        catch (Exception error) when (error is HttpRequestException or IOException || (error is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            return (null, error is TaskCanceledException ? NoAnswerIn(address.ToString(), Durations.Words(client.Timeout)) : Unread(address.ToString(), SystemFailures.Of(error)));
        }
    }

    /// <summary>Why a request failed: the proxy answers 407, which asks for its username and password, and where Settings
    /// keeps them (<see cref="AuthenticationWhere"/>).</summary>
    private static Words NeedsAuthentication(Words status) =>
        NeedsAuthenticationWords(status, AuthenticationWhere is { } where ? where() : InSettings);

    /// <summary>The variable the environment names a proxy in, the first of <c>http_proxy</c>, <c>https_proxy</c> and
    /// <c>all_proxy</c> (in either case) that is set; null where it names none.</summary>
    public static string? EnvironmentNamed() => ((string[])["http_proxy", "https_proxy", "all_proxy"]).FirstOrDefault(name =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name.ToUpperInvariant())));

    /// <summary>Whether a variable .NET reads a proxy from is set.</summary>
    private static bool NamedInEnvironment() => EnvironmentNamed() is not null;

    /// <summary>The proxy a request goes through, asked each time a connection is made: the environment's where it names one,
    /// else Settings', else the system's; this machine always passed by.</summary>
    private sealed class Following : IWebProxy
    {
        private ICredentials? credentials;

        public ICredentials? Credentials
        {
            get => credentials ?? InForce().Credentials;
            set => credentials = value;
        }

        public Uri? GetProxy(Uri destination) => WebAddress.OnThisMachine(destination) ? null : InForce().GetProxy(destination);

        public bool IsBypassed(Uri host) => WebAddress.OnThisMachine(host) || InForce().IsBypassed(host);

        private static IWebProxy InForce() => NamedInEnvironment() ? PassingThisMachineBy(HttpClient.DefaultProxy)
            : Volatile.Read(ref chosen) is { } set ? PassingThisMachineBy(set) : HttpClient.DefaultProxy;
    }

    /// <summary>A proxy sending every request directly to its host.</summary>
    private sealed class Direct : IWebProxy
    {
        public ICredentials? Credentials { get; set; }

        public Uri? GetProxy(Uri destination) => null;

        public bool IsBypassed(Uri host) => true;
    }

    /// <summary>A proxy sending a request to a host a rule names directly, every other through <paramref name="proxy"/>,
    /// each rule as <c>no_proxy</c> reads it: a host's name, or a suffix of it after a leading dot or star.</summary>
    private sealed class Bypassed(IWebProxy proxy, IReadOnlyList<string> rules) : IWebProxy
    {
        public ICredentials? Credentials
        {
            get => proxy.Credentials;
            set => proxy.Credentials = value;
        }

        public Uri? GetProxy(Uri destination) => IsBypassed(destination) ? null : proxy.GetProxy(destination);

        public bool IsBypassed(Uri host) => proxy.IsBypassed(host) || rules.Any(rule => Matches(rule, host.IdnHost));

        private static bool Matches(string rule, string host)
        {
            rule = rule.Trim().TrimStart('.', '*');
            return rule.Length > 0 && (rule == "*" || host.Equals(rule, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + rule, StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed class ThisMachineDirect(IWebProxy proxy) : IWebProxy
    {
        private ICredentials? credentials;

        public ICredentials? Credentials
        {
            get => credentials ?? proxy.Credentials;
            set => credentials = value;
        }

        public Uri? GetProxy(Uri destination) => proxy.GetProxy(destination);

        public bool IsBypassed(Uri host) => WebAddress.OnThisMachine(host) || proxy.IsBypassed(host);
    }
}
