using System.Net;
using System.Net.Sockets;
using NuGet.Configuration;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>Whether the package feeds a folder restores from can be reached at all, as with no network none can: tried by a
/// connection alone, nothing asked over it. NuGet, which finds out by trying each again and again, is spared most of that.</summary>
public static class FeedReach
{
    /// <summary>How long a feed has to take a connection.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    /// <summary>Whether any of the feeds on the web that the configuration over <paramref name="root"/> names takes no connection, or the
    /// proxy NuGet reaches it through doesn't; on any thread.</summary>
    public static async Task<bool> AnyAwayAsync(string root, CancellationToken cancel)
    {
        IEnumerable<Uri> feeds = PackageSourceSet.Load(root).Enabled.Where(f => f.IsHttp).Select(f => Uri.TryCreate(f.Source, UriKind.Absolute, out Uri? feed) ? feed : null).OfType<Uri>()
            .DistinctBy(f => f.Authority, StringComparer.OrdinalIgnoreCase);
        bool[] away = await Task.WhenAll(feeds.Select(feed => IsAwayAsync(feed, cancel))).ConfigureAwait(false);
        return away.Contains(true);
    }

    private static async Task<bool> IsAwayAsync(Uri feed, CancellationToken cancel)
    {
        Uri asked = ProxyCache.Instance.GetProxy(feed) is IWebProxy proxy && !proxy.IsBypassed(feed) && proxy.GetProxy(feed) is { } through ? through : feed;
        using Socket tried = new(SocketType.Stream, ProtocolType.Tcp);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Waits.Of(Limit));
        try
        {
            await tried.ConnectAsync(asked.IdnHost, asked.Port, limit.Token).ConfigureAwait(false);
            return false;
        }
        catch (Exception unreached) when (unreached is SocketException or OperationCanceledException)
        {
            return true;
        }
    }
}
