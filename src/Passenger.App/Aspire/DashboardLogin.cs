using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Passenger.Core;

namespace Passenger.App.Aspire;

/// <summary>An AppHost's dashboard opened in the browser signed in, with its token on no command line, which any process
/// may read: the browser is given an address of Passenger's own on loopback (<see cref="Next"/>), which answers once, and
/// only for a while, with a redirect to the dashboard's login and its token, and nothing after. A dashboard open to anyone
/// (no token) is opened at its page. Ended with its run.</summary>
public sealed class DashboardLogin : IDisposable
{
    /// <summary>How long an address given for the browser answers, unused.</summary>
    private static readonly TimeSpan Lasts = TimeSpan.FromMinutes(2);

    private const string Route = "/dashboard/";

    private readonly Dictionary<string, long> given = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource closing = new();
    private TcpListener? listener;

    /// <param name="page">Where the browser opens the dashboard, its origin.</param>
    /// <param name="token">What its login takes; null where its pages are open to anyone.</param>
    public DashboardLogin(Uri page, string? token)
    {
        Page = page;
        Login = token is null ? null : new Uri(page, "/login?t=" + Uri.EscapeDataString(token));
    }

    /// <summary>The dashboard's page, which a person reads as its address.</summary>
    public Uri Page { get; }

    /// <summary>Its login with its token, given the browser only through a redirect.</summary>
    private Uri? Login { get; }

    /// <summary>An address that opens the dashboard signed in once: the page itself where it takes no token.</summary>
    public Uri Next()
    {
        if (Login is null)
        {
            return Page;
        }
        string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        int port;
        lock (given)
        {
            ObjectDisposedException.ThrowIf(closing.IsCancellationRequested, this);
            if (listener is null)
            {
                TcpListener taking = listener = new TcpListener(IPAddress.Loopback, 0);
                taking.Start();
                // Not held: it answers as long as the run lasts, which nothing drawn waits for.
                IdeErrors.Observe(BackgroundWork.Unheld(() => Accepting.EachAsync(taking.AcceptTcpClientAsync, Serve, taking.Stop, "the Aspire dashboard's login", closing.Token)));
            }
            given[key] = Stopwatch.GetTimestamp();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        return new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{Route}{key}"));
    }

    /// <summary>Whether an address is this dashboard's login (as its AppHost writes it), which <see cref="Next"/> opens.</summary>
    public bool Opens(Uri address) => Login is { } login && address.Scheme == login.Scheme && address.Port == login.Port
        && WebAddress.OnThisMachine(address) && address.PathAndQuery == login.PathAndQuery;

    // Not held: a browser's request takes as long as it takes.
    private void Serve(TcpClient client) => IdeErrors.Observe(BackgroundWork.Unheld(() => ServeAsync(client)));

    /// <summary>One request: an address given and unspent within its while redirected to the login, spent; anything else not found.</summary>
    private async Task ServeAsync(TcpClient client)
    {
        await using AspireExecutionConnection connection = new(client, closing.Token);
        try
        {
            await connection.ReadHeadAsync();
            connection.ResponseHeaders["Cache-Control"] = "no-store";
            connection.ResponseHeaders["Referrer-Policy"] = "no-referrer";
            connection.StatusCode = 404;
            if (connection.Method == "GET" && connection.Path.StartsWith(Route, StringComparison.Ordinal) && Spend(connection.Path[Route.Length..]))
            {
                connection.StatusCode = 302;
                connection.ResponseHeaders["Location"] = Login!.AbsoluteUri;
            }
            await connection.WriteResponseAsync([]);
            await connection.CloseAsync();
        }
        catch (AspireExecutionConnection.RequestException refused)
        {
            connection.StatusCode = refused.StatusCode;
            await Answered(connection.WriteResponseAsync([]));
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The browser or the run went.
        }
    }

    /// <summary>Whether a key was given and is unspent within its while; spent by asking.</summary>
    private bool Spend(string key)
    {
        lock (given)
        {
            return given.Remove(key, out long at) && Stopwatch.GetElapsedTime(at) < Waits.Of(Lasts);
        }
    }

    private static async Task Answered(Task answer)
    {
        try
        {
            await answer;
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // The browser went before its refusal.
        }
    }

    public void Dispose()
    {
        lock (given)
        {
            closing.Cancel();
            listener?.Dispose();
            given.Clear();
        }
    }
}
