using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

namespace Passenger.Core;

/// <summary>Every request Passenger itself makes of a host (its updates, JSON schemas, Source Link, package feeds): nothing
/// in it but the request, what its caller adds and a User-Agent naming Passenger and its version; no cookie an earlier
/// answer set and no trace header from an activity that happens to be current; an answer read whole held to the most
/// its client takes; and a request to this machine never through a proxy the environment names (<see cref="Proxy"/>).</summary>
public static partial class OutboundHttp
{
    /// <summary>The proxy a request Passenger makes goes through: where the environment names one (<c>http_proxy</c>,
    /// <c>https_proxy</c> or <c>all_proxy</c>, in either case), which .NET asks for every host <c>no_proxy</c> leaves out,
    /// loopback and <c>*.localhost</c> too, that one with this machine passed by (<see cref="PassingThisMachineBy"/>), as a
    /// proxy on another machine would reach its own; else the system's whole, so its failover between proxies holds.</summary>
    public static IWebProxy Proxy { get; } = NamedInEnvironment() ? PassingThisMachineBy(HttpClient.DefaultProxy) : HttpClient.DefaultProxy;

    /// <summary>A proxy that passes this machine by (<see cref="WebAddress.OnThisMachine"/>), and is <paramref name="proxy"/>
    /// for every other host.</summary>
    public static IWebProxy PassingThisMachineBy(IWebProxy proxy) => new ThisMachineDirect(proxy);

    /// <summary>A client kept for the process: its requests give up after <paramref name="timeout"/> (never where the caller
    /// holds its own) and an answer read whole is <paramref name="most"/> bytes at most; with <paramref name="anyCertificate"/>
    /// it takes a certificate unchecked; without <paramref name="followsRedirects"/> it hands a redirect to its caller; with
    /// <paramref name="to"/> it sends each request where that says (a stand-in for a host); with <paramref name="signingIn"/>
    /// it answers a host asking to sign in with what it holds for that host.</summary>
    public static HttpClient Client(TimeSpan timeout, long most, bool anyCertificate = false, bool followsRedirects = true, Func<Uri, Uri>? to = null, CredentialCache? signingIn = null)
    {
        SocketsHttpHandler handler = new()
        {
            AllowAutoRedirect = followsRedirects,
            UseCookies = false,
            ActivityHeadersPropagator = null,
            // A host whose address changes is reached at its new one by a client kept for the process.
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            Proxy = Proxy,
            Credentials = signingIn,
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

    /// <summary>What an address answers as <see cref="ReadAsync(HttpClient, Uri, long, Words, Words, CancellationToken)"/>
    /// reads it, the request asking for <paramref name="accepting"/>'s media type where one is given (GitHub's API's own).</summary>
    public static async Task<(byte[]? Bytes, Words? Why)> ReadAsync(HttpClient client, Uri address, long most, Words named, Words missing, string? accepting, CancellationToken cancel)
    {
        using HttpRequestMessage request = Request(HttpMethod.Get, address);
        if (accepting is not null)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accepting));
        }
        OutboundAnswer answer = await AskAsync(client, request, most, named, missing, cancel).ConfigureAwait(false);
        return (answer.Bytes, answer.Why);
    }

    /// <summary>What a request made by <see cref="Request"/> is answered, its caller's own headers added (a conditional
    /// request's If-None-Match), read as <see cref="ReadAsync(HttpClient, Uri, long, Words, Words, CancellationToken)"/>
    /// reads it, with the answer's status and headers, for what its caller reads of them (a 304, a word on when to ask
    /// again); both null where no answer came.</summary>
    public static async Task<OutboundAnswer> AskAsync(HttpClient client, HttpRequestMessage request, long most, Words named, Words missing, CancellationToken cancel)
    {
        string address = request.RequestUri?.ToString() ?? string.Empty;
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            HttpStatusCode status = response.StatusCode;
            if (status == HttpStatusCode.NotFound)
            {
                return new(null, missing, status, response.Headers);
            }
            if (!response.IsSuccessStatusCode)
            {
                return new(null, Answers(address, ((int)status).ToString(CultureInfo.InvariantCulture), response.ReasonPhrase ?? string.Empty), status, response.Headers);
            }
            if (response.Content.Headers.ContentLength is > 0 and var length && length > most)
            {
                return new(null, TooLarge(named, Sizes.Words(length), Sizes.Words(most)), status, response.Headers);
            }
            Stream stream = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                return await Streams.BoundedAsync(stream, most, cancel).ConfigureAwait(false) is { } bytes
                    ? new(bytes, null, status, response.Headers)
                    : new(null, MoreThan(named, Sizes.Words(most)), status, response.Headers);
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException || (error is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            return new(null, error is TaskCanceledException ? NoAnswerIn(address, Durations.Words(client.Timeout)) : Unread(address, SystemFailures.Of(error)), null, null);
        }
    }

    /// <summary>Whether a variable .NET reads a proxy from is set, in lower case or upper.</summary>
    private static bool NamedInEnvironment() => ((string[])["http_proxy", "https_proxy", "all_proxy"])
        .Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)) || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name.ToUpperInvariant())));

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

/// <summary>What a request <see cref="OutboundHttp.AskAsync"/> made came to: the answer's body read whole, or why not; and
/// its status and headers, null where no answer came.</summary>
public sealed record OutboundAnswer(byte[]? Bytes, Words? Why, HttpStatusCode? Status, HttpResponseHeaders? Headers);
