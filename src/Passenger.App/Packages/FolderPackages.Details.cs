using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.Packages;

public sealed partial class FolderPackages
{
    /// <summary>Each package version's details as read from a feed (by the feed's name and "id/version"), each read once
    /// until the sources are read again; one no feed answered is asked again the next time.</summary>
    private Dictionary<string, Task<FeedDetails>> details = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A package version's license, project page, release notes and dependencies from <paramref name="feed"/>
    /// (All Feeds: the first the package source mapping allows that has it), with the feeds that did not answer.</summary>
    public Task<FeedDetails> DetailsAsync(IPackageFeed feed, string id, string version)
    {
        string key = $"{feed.Name}|{Key(id, version)}";
        if (details.TryGetValue(key, out Task<FeedDetails>? read) && !(read.IsCompletedSuccessfully && read.Result is { Found: null, Failed.Count: > 0 }))
        {
            return read;
        }
        return details[key] = BackgroundWork.Run(() => ReadDetailsAsync(feed, id, version));
    }

    private static async Task<FeedDetails> ReadDetailsAsync(IPackageFeed feed, string id, string version)
    {
        try
        {
            return feed is FeedSet set ? await set.DetailsEachAsync(id, version, CancellationToken.None)
                : new FeedDetails(await feed.DetailsAsync(id, version, CancellationToken.None), []);
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return FeedDetails.None with { Failed = [(feed.Name, RefusedException.Of(failed))] };
        }
    }
}
