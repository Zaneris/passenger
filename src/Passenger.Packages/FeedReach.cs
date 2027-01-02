using System.Net;
using System.Net.Sockets;
using NuGet.Configuration;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>Whether a feed a restore asks can't be reached, and, where none of those NuGet learns of known vulnerabilities from can
/// (the audit sources, else the feeds), their names: with one that answers NuGet looks there, and says itself what didn't.</summary>
public sealed record FeedsReached(bool Away, string? Unchecked);

/// <summary>Whether the package feeds a folder restores from can be reached at all, as with no network none can: tried by a
/// connection alone, nothing asked over it. NuGet, which finds out by trying each again and again, is spared most of that.</summary>
public static class FeedReach
{
    /// <summary>How long a feed has to take a connection.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    /// <summary>How the feeds on the web that the configuration over <paramref name="root"/> names can be reached now, each by itself or
    /// through the proxy NuGet takes for it; on any thread.</summary>
    public static async Task<FeedsReached> OfAsync(string root, CancellationToken cancel)
    {
        PackageSourceSet sources = PackageSourceSet.Load(root);
        (string Name, Uri At)[] feeds = OnTheWeb(sources.Enabled), audited = OnTheWeb(sources.Audited);
        Uri[] each = [.. feeds.Concat(audited).Select(f => f.At).DistinctBy(f => f.Authority, StringComparer.OrdinalIgnoreCase)];
        bool[] gone = await Task.WhenAll(each.Select(feed => IsAwayAsync(feed, cancel))).ConfigureAwait(false);
        HashSet<string> away = new(each.Where((_, i) => gone[i]).Select(f => f.Authority), StringComparer.OrdinalIgnoreCase);
        return new FeedsReached(away.Count > 0,
            audited.Length > 0 && audited.All(f => away.Contains(f.At.Authority)) ? string.Join(", ", audited.Select(f => f.Name)) : null);
    }

    private static (string Name, Uri At)[] OnTheWeb(IEnumerable<FeedSource> sources) =>
        [.. sources.Where(f => f.IsHttp && Uri.TryCreate(f.Source, UriKind.Absolute, out _)).Select(f => (f.Name, new Uri(f.Source)))];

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
