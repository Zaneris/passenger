using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.Updates;

/// <summary>Where Passenger asks for its releases, GitHub's unless <c>PASSENGER_RELEASES</c> names another host: the latest
/// release's own file first (<see cref="Latest"/>), GitHub's API's list of them where it can't be read (<see cref="Listing"/>),
/// and how long a check waits for its answers.</summary>
public sealed record ReleaseFeed(Uri Listing, TimeSpan Timeout)
{
    [IdentifierHome]
    public const string Variable = "PASSENGER_RELEASES";

    /// <summary>The file of its own every release carries, which names the release (tools/release-file.py).</summary>
    public const string OwnFile = "Passenger-release.json";

    /// <summary>GitHub's list of the releases, newest first, a page of the newest 30.</summary>
    public static readonly Uri GitHub = new("https://api.github.com/repos/Zaneris/passenger/releases");

    /// <summary>The releases page, for a release that names neither its own page nor a download for this system.</summary>
    public static readonly Uri GitHubReleases = new("https://github.com/Zaneris/passenger/releases");

    /// <summary>How long a check waits for its answers: long enough for GitHub over a slow line, where ten seconds were too
    /// few for a good third of checks. Nothing waits on it meanwhile, a check a person asked for saying it is under way.</summary>
    public static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(30);

    /// <summary>Where a release's files download from, each under its tag (v0.2.0/SHA256SUMS): GitHub's for GitHub's feed,
    /// else the same path on the feed's own host.</summary>
    public Uri Downloads => Listing == GitHub ? new Uri("https://github.com/Zaneris/passenger/releases/download/") : new Uri(Listing, "/Zaneris/passenger/releases/download/");

    /// <summary>The latest release's own file, through the link GitHub keeps to the latest release's files, which its API's
    /// limit on questions does not count: GitHub's for GitHub's feed, else the same path on the feed's own host.</summary>
    public Uri Latest => Listing == GitHub ? new Uri(GitHubReleases, $"releases/latest/download/{OwnFile}") : new Uri(Listing, $"/Zaneris/passenger/releases/latest/download/{OwnFile}");

    /// <summary>The Atom feed of the releases, the newest ten, which names previews too and which GitHub's API's limit on
    /// questions does not count either: GitHub's for GitHub's feed, else the same path on the feed's own host.</summary>
    public Uri Tags => Listing == GitHub ? new Uri("https://github.com/Zaneris/passenger/releases.atom") : new Uri(Listing, "/Zaneris/passenger/releases.atom");

    /// <summary>GitHub's, or the one <c>PASSENGER_RELEASES</c> names (<see cref="EnvironmentValues.Address(string, string)"/>).</summary>
    public static ReleaseFeed Default =>
        new(EnvironmentValues.Address(Variable, "of the releases as GitHub's API lists them") ?? GitHub, AnswerLimit);
}

/// <summary>A release newer than the running Passenger: its version ("0.2.0"), its tag ("v0.2.0"), and what its link
/// opens, this system's download when the release has it, else the release's page.</summary>
public sealed record LatestRelease(string Version, string Tag, Uri Link, string? Asset)
{
    /// <summary>Whether it is a preview of a release still to come ("1.0.0-preview.2").</summary>
    public bool Preview => VersionOrder.IsPrerelease(Version);

    /// <summary>The release's page on GitHub, its notes.</summary>
    public Uri Page { get; init; } = ReleaseFeed.GitHubReleases;

    /// <summary>Every file the release carries that downloads over http or https, by name: what an update downloads.</summary>
    public IReadOnlyList<ReleaseFile> Files { get; init; } = [];

    /// <summary>What updating to it fixes of security: what the newest security release between the running version and it
    /// says it fixes, its notes' Security section's first line (<see cref="ReleaseNotes.SecurityOf"/>), empty where they say
    /// nothing more; null where no release after the running one is a security release.</summary>
    public string? Security { get; init; }

    /// <summary>The file the release carries by this name, or null.</summary>
    public ReleaseFile? File(string name) => Files.FirstOrDefault(f => f.Name == name);
}

/// <summary>A file a release carries: its name, where it downloads from, and its size as GitHub gives it.</summary>
public sealed record ReleaseFile(string Name, Uri Url, long Size);

/// <summary>What asking for the latest release came to, with a line for the IDE's log.</summary>
public abstract record ReleaseAnswer(string Said)
{
    /// <summary>A release newer than the running one, offered.</summary>
    public sealed record Newer(LatestRelease Release, string Said) : ReleaseAnswer(Said);

    /// <summary>Nothing newer to offer: the latest is this version or an older one, a pre-release this copy doesn't get or a
    /// draft, or there is no release at all.</summary>
    public sealed record Current(string Said) : ReleaseAnswer(Said);

    /// <summary>The question went unanswered or its answer did not read: no network, a refusal, an error, no answer in
    /// time.</summary>
    public sealed record Failed(Words Reason, string Said) : ReleaseAnswer(Said);
}

/// <summary>Which previews a check offers (<see cref="Settings.AppSettings.PreviewsFor"/>).</summary>
public enum PreviewsTaken
{
    /// <summary>None: stable releases alone.</summary>
    None,

    /// <summary>Those before the next stable release, which goes first once it is out: a preview's copy whose person set nothing.</summary>
    UntilStable,

    /// <summary>Every one: the newest release wins, a preview or not.</summary>
    Every,
}

/// <summary>What a check came to, and what it keeps of GitHub's list of releases for the next.</summary>
public sealed record ReleaseCheck(ReleaseAnswer Answer, GitHubListing Kept)
{
    /// <summary>For a preview's copy, the newest stable security release its version is above by order alone (0.5.11 under
    /// 1.0.0-preview.1): one out after the preview was made has fixes it lacks. Null where there is none.</summary>
    public ListedSecurity? Below { get; init; }
}

/// <summary>What a check reads of the releases, the latest release's own file or GitHub's list of them, whatever version
/// runs: the newest release offered (null where none is, <paramref name="Unoffered"/> saying why for the log) and the newest
/// security release up to it.</summary>
public sealed record ReleaseListing(ListedRelease? Latest, ListedSecurity? Security, string? Unoffered = null);

/// <summary>A release offered: its version ("0.2.0"), its tag ("v0.2.0"), its page and the files it carries.</summary>
public sealed record ListedRelease(string Version, string Tag, Uri Page, IReadOnlyList<ReleaseFile> Files);

/// <summary>A security release: its version, its tag and what it fixes (<see cref="ReleaseNotes.SecurityOf"/>).</summary>
public sealed record ListedSecurity(string Version, string Tag, string Fixes);

/// <summary>What GitHub's list, or the releases' feed, says of previews: the newest and the newest security release up to it,
/// null where none is, and the ETag of what they were read from.</summary>
public sealed record PreviewListing(string ETag, ListedRelease? Latest, ListedSecurity? Security);

/// <summary>What a check keeps of GitHub's list of releases, across restarts: the list as last read and the ETag GitHub
/// gave it, which the next question sends, so a list unchanged comes back as 304 Not Modified without its body; and the
/// moment GitHub's API said to ask no sooner than, before which no check asks it.</summary>
public sealed record GitHubListing(string? ETag = null, ReleaseListing? Read = null, DateTimeOffset? AskAfter = null)
{
    public static GitHubListing None { get; } = new();

    /// <summary>The previews as last read, with the ETag of their own list: a Passenger that knows no previews may have kept
    /// a newer list's since, leaving these as they were.</summary>
    public PreviewListing? Previews { get; init; }

    /// <summary>The previews as the releases' feed last named them (<see cref="ReleaseFeed.Tags"/>), with the feed's ETag; null
    /// where it was not read, or named one not out yet, which the feed may say no more of once it is.</summary>
    public PreviewListing? Feed { get; init; }

    /// <summary>The previews of the list <see cref="ETag"/> names; null where that list was read by a Passenger that knows none.</summary>
    [JsonIgnore]
    public PreviewListing? PreviewsRead => Previews is { } read && read.ETag == ETag ? read : null;

    /// <summary>The longest GitHub's word is taken for: a day, as long as checks are apart, where GitHub asks an hour at
    /// most; a longer wait kept is a clock set back since.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromDays(1);

    /// <summary>The moment GitHub's API is not asked before, where one holds at <paramref name="now"/>.</summary>
    public DateTimeOffset? Holds(DateTimeOffset now) => AskAfter is { } after && after > now && after - now <= Longest ? after : null;
}

/// <summary>Finds the latest release: its own file first (<see cref="ReleaseFeed.Latest"/>), read through GitHub's download
/// link, which its API's limit of questions from a network does not count; GitHub's API's list of releases only where that
/// file can't be read (a release before it carried one), as GitHub asks: with the ETag of the list as last read, and not
/// again before the moment its answer named (<see cref="GitHubListing"/>). The link never leads to a preview: a copy that
/// gets them reads the newest's name in the releases' feed and that one's own file, the list where either is unread. Each a GET as <see cref="OutboundHttp"/> makes it, with no token. Drafts are never offered,
/// nor any pre-release but a preview (<c>v1.0.0-preview.1</c>), which only such a copy hears of.</summary>
public static partial class Releases
{
    /// <summary>The feed's own timeout, or a download's stall, is the one that applies.</summary>
    private static readonly HttpClient Http = OutboundHttp.Client(System.Threading.Timeout.InfiniteTimeSpan, most: 4 * 1024 * 1024);

    /// <summary>The most the list may be: a release's notes and downloads are some tens of kilobytes, so a page of 30 a
    /// few megabytes at most, and anything far past that is no list of Passenger's releases.</summary>
    private const long ListingLimit = 8 * 1024 * 1024;

    /// <summary>The most a release's own file may be: its files' names and one release's notes, some kilobytes.</summary>
    private const long OwnLimit = 1024 * 1024;

    /// <summary>The most the releases' feed may be: ten releases' notes, some hundred kilobytes.</summary>
    private const long FeedLimit = 2 * 1024 * 1024;

    /// <summary>The most previews a feed names that are asked for their own file.</summary>
    private const int MostTried = 10;

    /// <summary>The format of the release's own file this Passenger reads.</summary>
    public const int OwnFormat = 1;

    private const string GitHubJson = "application/vnd.github+json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>The download the release workflow names for this system and processor ("Passenger-macos-arm64.dmg"), the
    /// same in every release, or null for one it builds none for: a portable copy's, its portable build
    /// (<see cref="ThisCopy.Data"/>). The system's processor, not the process's: x64 Passenger under Rosetta or Windows'
    /// emulation is offered the native build.</summary>
    public static string? ThisSystemsAsset() => ThisSystemsAsset(portable: ThisCopy.Data is not null);

    /// <summary>This system's download, the installed build's (an installer, a disk image, the archive install.sh installs)
    /// or the <paramref name="portable"/> one, which runs where it is unpacked: Windows' zip of the app's folder, macOS's
    /// zip of the app, and Linux's archive, which is both.</summary>
    public static string? ThisSystemsAsset(bool portable)
    {
        string? processor = RuntimeInformation.OSArchitecture switch
        {
            Architecture.Arm64 => "arm64",
            Architecture.X64 => "x64",
            _ => null,
        };
        return processor is null ? null
            : OperatingSystem.IsMacOS() ? $"Passenger-macos-{processor}.{(portable ? "zip" : "dmg")}"
            : OperatingSystem.IsWindows() ? (portable ? $"Passenger-windows-{processor}-portable.zip" : $"Passenger-windows-{processor}.exe")
            : OperatingSystem.IsLinux() ? $"Passenger-linux-{processor}.tar.gz"
            : null;
    }

    /// <summary>This system and its own processor as a release's files for it are named, by its runtime (osx-arm64).</summary>
    public static string ThisSystem => $"{(OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsWindows() ? "win" : "linux")}-{(RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")}";

    /// <summary>The latest release's download for this system and its own processor (<see cref="ThisSystemsAsset"/>), else
    /// the latest release's page; a preview's copy is led to that preview's own.</summary>
    public static Uri ThisSystemsDownload => DownloadFor(Product.Version);

    /// <summary><see cref="ThisSystemsDownload"/> of a copy of the version <paramref name="running"/>.</summary>
    public static Uri DownloadFor(string running) => new(ReleaseFeed.GitHubReleases, (ThisSystemsAsset(), VersionOrder.IsPrerelease(running)) switch
    {
        ({ } asset, false) => $"releases/latest/download/{asset}",
        (null, false) => "releases/latest",
        ({ } asset, true) => $"releases/download/v{running}/{asset}",
        (null, true) => $"releases/tag/v{running}",
    });

    /// <summary>Asks the feed for the latest release, <paramref name="previews"/> among them where it says, and compares it
    /// with <paramref name="running"/>, off the caller's thread, GitHub's list asked as <paramref name="kept"/> allows, on
    /// <paramref name="clock"/>'s time, with what the check keeps of it for the next. Never throws: a failure, the feed's
    /// timeout and <paramref name="cancel"/> included, is an answer.</summary>
    public static async Task<ReleaseCheck> AskAsync(ReleaseFeed feed, string running, PreviewsTaken previews, GitHubListing kept, TimeProvider clock, CancellationToken cancel)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(feed.Timeout);
        Uri asking = feed.Latest;
        ReleaseAnswer.Newer? stable = null;
        try
        {
            OwnRead own = await ReadOwnAsync(feed.Latest, feed, previews: false, limit.Token).ConfigureAwait(false);
            Words? unfed = null;
            if (own.Listing is { } listing)
            {
                ReleaseAnswer latest = Compare(listing, running);
                stable = latest as ReleaseAnswer.Newer;
                if (previews == PreviewsTaken.None || (previews == PreviewsTaken.UntilStable && stable is not null))
                {
                    return new(latest, kept) { Below = SecurityBelow(listing, running) };
                }
                asking = feed.Tags;
                FeedRead read = await ReadFeedAsync(feed, kept.Feed, limit.Token).ConfigureAwait(false);
                if (read.Previews is { } named)
                {
                    return Newest(listing, named, running, previews, $"from {feed.Tags}, as this copy gets previews{read.Noted}", kept with { Feed = read.Kept });
                }
                unfed = read.Why;
            }
            Words why = own.Why ?? UpdatesWords.NoAnswerGiven;
            string because = own.Listing is null ? $"{feed.Latest} could not be read: {why.English}"
                : $"this copy gets previews and {feed.Tags} could not be read: {(unfed ?? UpdatesWords.NoAnswerGiven).English}";
            if (kept.Holds(clock.GetUtcNow()) is { } until)
            {
                Words waits = UpdatesWords.TakesNoQuestions(Moments.Words(until));
                return new(Else(stable, new ReleaseAnswer.Failed(own.Missing || own.Listing is not null ? waits : Clauses.Then(why, waits),
                    $"did not ask {feed.Listing} for the latest release, which GitHub asked not to before {Moments.Said(until)}, as {because}")), kept);
            }
            asking = feed.Listing;
            return await AskGitHubAsync(feed, running, previews, own.Listing, kept, clock, because, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new(Else(stable, Failed(asking, UpdatesWords.NoAnswerIn(Durations.Words(feed.Timeout)))), kept);
        }
        catch (OperationCanceledException)
        {
            return new(Failed(asking, UpdatesWords.WindowClosedFirst), kept);
        }
        catch (NotSupportedException error)
        {
            return new(Else(stable, Failed(asking, RefusedException.Of(error))), kept);
        }
    }

    /// <summary>What a check answers whose question of previews failed: the newer stable release found before it, its line
    /// for the log saying so, else the failure.</summary>
    private static ReleaseAnswer Else(ReleaseAnswer.Newer? stable, ReleaseAnswer.Failed failed) =>
        stable is null ? failed : stable with { Said = $"{stable.Said}; previews are not known: {failed.Said}" };

    /// <summary>What <see cref="ReleaseCheck.Below"/> is of the stable releases read.</summary>
    private static ListedSecurity? SecurityBelow(ReleaseListing stable, string running) =>
        VersionOrder.IsPrerelease(running) && stable.Security is { } security && VersionOrder.Instance.Compare(security.Version, running) < 0 ? security : null;

    /// <summary>The newest preview the releases' feed names that is out, by its own file, or why the feed tells of none. The
    /// feed only names candidates, by version and never in its order or by its links: one whose file is missing (a tag alone,
    /// a draft, a release taken back) or names another release is passed over for the next; a file GitHub doesn't
    /// answer for leaves the question open.</summary>
    private static async Task<FeedRead> ReadFeedAsync(ReleaseFeed feed, PreviewListing? kept, CancellationToken cancel)
    {
        using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, feed.Tags);
        if (kept is not null && EntityTagHeaderValue.TryParse(kept.ETag, out EntityTagHeaderValue? etag))
        {
            request.Headers.IfNoneMatch.Add(etag);
        }
        OutboundAnswer answer = await OutboundHttp.AskAsync(Http, request, FeedLimit, UpdatesWords.ListOfReleases, UpdatesWords.NoReleases(Words.Verbatim(feed.Tags.ToString())), cancel).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotModified && kept is not null)
        {
            return new(kept, kept, null, "; the feed is as it was last read");
        }
        if (answer.Bytes is not { } bytes)
        {
            return FeedRead.Not(answer.Why ?? UpdatesWords.NoAnswerGiven);
        }
        IReadOnlyList<string> versions;
        try
        {
            versions = PreviewsNamed(bytes);
        }
        catch (XmlException error)
        {
            return FeedRead.Not(UpdatesWords.NotReleases(RefusedException.Of(error)));
        }
        string? given = answer.Headers?.ETag?.ToString();
        List<string> passed = [];
        foreach (string version in versions)
        {
            string tag = $"v{version}";
            OwnRead own = await ReadOwnAsync(new Uri(feed.Downloads, $"{tag}/{ReleaseFeed.OwnFile}"), feed, previews: true, cancel).ConfigureAwait(false);
            if (own.Listing is { Latest: { } latest } listing && latest.Tag == tag)
            {
                return Told(new PreviewListing(given ?? string.Empty, latest, listing.Security));
            }
            if (!own.Answered)
            {
                return FeedRead.Not(own.Why ?? UpdatesWords.NoAnswerGiven);
            }
            passed.Add($"{tag} ({own.Why?.English ?? $"its file names {own.Listing?.Latest?.Tag}"})");
        }
        return Told(new PreviewListing(given ?? string.Empty, null, null));

        FeedRead Told(PreviewListing previews) =>
            new(previews, given is null || passed.Count > 0 ? null : previews, null, passed.Count == 0 ? string.Empty : $"; passed over {string.Join(", ", passed)}");
    }

    /// <summary>The previews an Atom feed of releases names by its entries' ids (<c>tag:github.com,2008:Repository/1/v1.0.0-preview.2</c>),
    /// newest first. Throws an <see cref="XmlException"/> for what is no such feed.</summary>
    private static IReadOnlyList<string> PreviewsNamed(byte[] bytes)
    {
        XNamespace atom = "http://www.w3.org/2005/Atom";
        using MemoryStream stream = new(bytes);
        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        XElement feed = XDocument.Load(reader).Root is { } root && root.Name == atom + "feed" ? root : throw new XmlException();
        return [.. feed.Elements(atom + "entry").Select(entry => (entry.Element(atom + "id")?.Value ?? string.Empty).Trim())
            .Select(id => Previewed(id[(id.LastIndexOf('/') + 1)..])).OfType<string>()
            .Distinct(StringComparer.Ordinal).OrderByDescending(version => version, VersionOrder.Instance).Take(MostTried)];
    }

    /// <summary>A release's own file at an address, read, or why not: <see cref="OwnRead.Missing"/> where the release carries
    /// none (one from before the file, or no release at all); a preview's taken where <paramref name="previews"/> says.</summary>
    private static async Task<OwnRead> ReadOwnAsync(Uri address, ReleaseFeed feed, bool previews, CancellationToken cancel)
    {
        Words missing = UpdatesWords.NoReleases(Words.Verbatim(address.ToString()));
        (byte[]? bytes, Words? unread) = await OutboundHttp.ReadAsync(Http, address, OwnLimit, Words.Verbatim(ReleaseFeed.OwnFile), missing, cancel).ConfigureAwait(false);
        if (bytes is null)
        {
            return new(null, unread ?? UpdatesWords.NoAnswerGiven, unread == missing, unread == missing);
        }
        try
        {
            OwnRelease? read = JsonSerializer.Deserialize<OwnRelease>(bytes, Json);
            return read is null ? new(null, UpdatesWords.NotReleases(Words.Verbatim("null")), false, true)
                : read.Format != OwnFormat ? new(null, UpdatesWords.NotReleases(Words.Verbatim($"format {read.Format.ToString(CultureInfo.InvariantCulture)}")), false, true)
                : Of(read, feed, previews) is { } listing ? new(listing, null, false, true)
                : new(null, UpdatesWords.NotReleases(Words.Verbatim($"tag '{read.Tag}'")), false, true);
        }
        catch (JsonException error)
        {
            return new(null, UpdatesWords.NotReleases(RefusedException.Of(error)), false, true);
        }
    }

    /// <summary>The release a release's own file names, its files downloading from the feed's place for its tag, and the
    /// newest security release up to it by its notes; null where its tag names no release offered, a preview only where
    /// <paramref name="previews"/> are.</summary>
    private static ReleaseListing? Of(OwnRelease read, ReleaseFeed feed, bool previews)
    {
        string? VersionOf(string tag) => Offered(tag) ?? (previews ? Previewed(tag) : null);
        if (read.Tag is not { } tag || VersionOf(tag) is not { } version)
        {
            return null;
        }
        ReleaseFile[] files = [.. (read.Files ?? []).Select(file => file?.Name is { Length: > 0 } name && name is not ("." or "..") && name.IndexOfAny(['/', '\\']) < 0
            ? new ReleaseFile(name, new Uri(feed.Downloads, $"{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(name)}"), file.Size) : null).OfType<ReleaseFile>()];
        ListedSecurity? security = read.Security is { Tag: { } marked, Notes: { } notes } && VersionOf(marked) is { } number
            && VersionOrder.Instance.Compare(number, version) <= 0 && ReleaseNotes.SecurityOf(notes) is { } fixes
            ? new ListedSecurity(number, marked, fixes) : null;
        return new ReleaseListing(new ListedRelease(version, tag, new Uri(ReleaseFeed.GitHubReleases, $"releases/tag/{Uri.EscapeDataString(tag)}"), files), security);
    }

    /// <summary>Asks GitHub's list of releases, with the ETag of the list <paramref name="kept"/>, a 304 Not Modified read from
    /// it, and keeps what the answer says: the list and its ETag, and when GitHub said to ask again, which a refusal for its
    /// limit is said by. <paramref name="own"/> is what the latest release's own file said, where it was read, and
    /// <paramref name="because"/> why the list is asked, for the log.</summary>
    private static async Task<ReleaseCheck> AskGitHubAsync(ReleaseFeed feed, string running, PreviewsTaken previews, ReleaseListing? own, GitHubListing kept, TimeProvider clock,
        string because, CancellationToken cancel)
    {
        ReleaseAnswer.Newer? stable = own is null ? null : Compare(own, running) as ReleaseAnswer.Newer;
        Words missing = UpdatesWords.NoReleases(Words.Verbatim(feed.Listing.ToString()));
        using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, feed.Listing);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(GitHubJson));
        // Unchanged tells nothing of previews to a reading that knows none.
        ReleaseListing? known = previews == PreviewsTaken.None || kept.PreviewsRead is not null ? kept.Read : null;
        if (known is not null && EntityTagHeaderValue.TryParse(kept.ETag, out EntityTagHeaderValue? etag))
        {
            request.Headers.IfNoneMatch.Add(etag);
        }
        OutboundAnswer answer = await OutboundHttp.AskAsync(Http, request, ListingLimit, UpdatesWords.ListOfReleases, missing, cancel).ConfigureAwait(false);
        DateTimeOffset now = clock.GetUtcNow();
        GitHubListing next = kept with { AskAfter = AskAgainAt(answer, now) };
        string from = $"from {feed.Listing}, as {because}";
        if (answer.Status == HttpStatusCode.NotModified && known is not null)
        {
            return Newest(own ?? known, kept.PreviewsRead, running, previews, $"{from}; the list is as it was last read", next);
        }
        if (answer.Bytes is not { } bytes)
        {
            if (answer.Status == HttpStatusCode.NotFound)
            {
                return new(own is null ? new ReleaseAnswer.Current($"{missing.English}, as {because}") : Compare(own, running), next);
            }
            Words why = answer.Why ?? UpdatesWords.NoAnswerGiven;
            return new(Else(stable, Failed(feed.Listing, next.Holds(now) is { } until ? UpdatesWords.TakesNoQuestions(Moments.Words(until)) : why, $"{why.English}; {because}")), next);
        }
        try
        {
            GitHubRelease[]? releases = JsonSerializer.Deserialize<GitHubRelease[]>(bytes, Json);
            if (releases is null)
            {
                return new(Else(stable, Failed(feed.Listing, UpdatesWords.NotReleases(Words.Verbatim("null")))), next);
            }
            ReleaseListing listing = Listed(releases);
            string? given = answer.Headers?.ETag?.ToString();
            PreviewListing listed = PreviewsListed(releases, given ?? string.Empty);
            return Newest(own ?? listing, listed, running, previews, from,
                next with { ETag = given, Read = given is null ? null : listing, Previews = given is null ? null : listed });
        }
        catch (JsonException error)
        {
            return new(Else(stable, Failed(feed.Listing, UpdatesWords.NotReleases(RefusedException.Of(error)))), next);
        }
    }

    /// <summary>The newer of the latest stable release and the newest preview, where <paramref name="previews"/> are offered,
    /// compared with <paramref name="running"/>: a stable release goes before any preview for a copy that takes them until
    /// one. Its line for the log says <paramref name="from"/>.</summary>
    private static ReleaseCheck Newest(ReleaseListing stable, PreviewListing? listed, string running, PreviewsTaken previews, string from, GitHubListing next)
    {
        ReleaseAnswer answer = Compare(stable, running);
        if (previews != PreviewsTaken.None && listed?.Latest is { } preview && !(previews == PreviewsTaken.UntilStable && answer is ReleaseAnswer.Newer)
            && (stable.Latest is not { } release || VersionOrder.Instance.Compare(preview.Version, release.Version) > 0))
        {
            answer = Compare(new ReleaseListing(preview, listed.Security), running);
        }
        return new(answer with { Said = $"{answer.Said} ({from})" }, next) { Below = SecurityBelow(stable, running) };
    }

    /// <summary>The moment GitHub's answer says to ask no sooner than: its Retry-After where it refused, else its limit's
    /// reset where none of the limit is left, held to <see cref="GitHubListing.Longest"/>; null where it says neither.</summary>
    private static DateTimeOffset? AskAgainAt(OutboundAnswer answer, DateTimeOffset now)
    {
        if (answer.Headers is not { } headers)
        {
            return null;
        }
        DateTimeOffset? at = null;
        if (answer.Status is { } status && (int)status >= 400 && headers.RetryAfter is { } after)
        {
            at = after.Date ?? (after.Delta is { } delta ? now + delta : null);
        }
        else if (Header(headers, "x-ratelimit-remaining") == "0"
            && long.TryParse(Header(headers, "x-ratelimit-reset"), NumberStyles.None, CultureInfo.InvariantCulture, out long reset)
            && reset <= DateTimeOffset.MaxValue.ToUnixTimeSeconds() - 1)
        {
            at = DateTimeOffset.FromUnixTimeSeconds(reset + 1);
        }
        return at is { } when && when > now ? (when - now > GitHubListing.Longest ? now + GitHubListing.Longest : when) : null;
    }

    private static string? Header(HttpResponseHeaders headers, string name) =>
        headers.TryGetValues(name, out IEnumerable<string>? values) ? values.FirstOrDefault()?.Trim() : null;

    /// <summary>The newest stable release listed and the newest security release up to it, read whatever version runs.</summary>
    private static ReleaseListing Listed(IReadOnlyList<GitHubRelease?> listed)
    {
        IReadOnlyList<(GitHubRelease Release, string Version)> offered = NewestFirst(listed, Offered);
        return offered.Count > 0 ? new(Of(offered[0].Release, offered[0].Version), SecurityIn(offered))
            : new(null, null, listed.Count == 0 ? "no release is out"
                : $"no release listed is offered, each a draft, a pre-release or no version: {string.Join(", ", listed.Select(r => $"'{r?.TagName}'"))}");
    }

    /// <summary>The newest preview of the list <paramref name="etag"/> names and the newest security release it holds: one of
    /// a version up to its own that was out by the time it was, as a preview lacks what a release fixed after it.</summary>
    private static PreviewListing PreviewsListed(IReadOnlyList<GitHubRelease?> listed, string etag)
    {
        if (NewestFirst(listed, Previewed) is not [var (preview, version), ..])
        {
            return new(etag, null, null);
        }
        return new(etag, Of(preview, version), SecurityIn(NewestFirst(listed, release => Offered(release) ?? Previewed(release))
            .Where(r => VersionOrder.Instance.Compare(r.Version, version) <= 0 && (r.Release.PublishedAt is not { } at || preview.PublishedAt is not { } then || at <= then))));
    }

    /// <summary>The releases listed that <paramref name="versionOf"/> gives a version, newest first.</summary>
    private static IReadOnlyList<(GitHubRelease Release, string Version)> NewestFirst(IReadOnlyList<GitHubRelease?> listed, Func<GitHubRelease, string?> versionOf)
    {
        List<(GitHubRelease Release, string Version)> found = [];
        foreach (GitHubRelease? release in listed)
        {
            if (release is not null && versionOf(release) is { } version)
            {
                found.Add((release, version));
            }
        }
        return [.. found.OrderByDescending(r => r.Version, VersionOrder.Instance)];
    }

    /// <summary>A release of GitHub's list, its page and the files it carries.</summary>
    private static ListedRelease Of(GitHubRelease release, string version) =>
        new(version, release.TagName!, WebAddress.Of(release.HtmlUrl) ?? ReleaseFeed.GitHubReleases,
            [.. (release.Assets ?? []).Select(a => a.Name is { Length: > 0 } name && WebAddress.Of(a.BrowserDownloadUrl) is { } url
                ? new ReleaseFile(name, url, a.Size) : null).OfType<ReleaseFile>()]);

    /// <summary>The first of these releases whose notes mark it a security release, or null.</summary>
    private static ListedSecurity? SecurityIn(IEnumerable<(GitHubRelease Release, string Version)> newestFirst)
    {
        foreach ((GitHubRelease marked, string version) in newestFirst)
        {
            if (marked.Body is { } body && ReleaseNotes.SecurityOf(body) is { } fixes)
            {
                return new(version, marked.TagName!, fixes);
            }
        }
        return null;
    }

    /// <summary>The latest release offered where it is newer than <paramref name="running"/>, a security update where the
    /// newest security release up to it is newer than <paramref name="running"/>, saying what that one fixes.</summary>
    private static ReleaseAnswer Compare(ReleaseListing listing, string running)
    {
        if (listing.Latest is not { } latest)
        {
            return new ReleaseAnswer.Current(listing.Unoffered ?? "no release is out");
        }
        if (VersionOrder.Instance.Compare(latest.Version, running) <= 0)
        {
            return new ReleaseAnswer.Current($"Passenger {running} is up to date: the latest release is {latest.Tag}");
        }
        ListedSecurity? marked = listing.Security is { } newest && VersionOrder.Instance.Compare(newest.Version, running) > 0 ? newest : null;
        string? asset = ThisSystemsAsset();
        Uri? download = latest.Files.FirstOrDefault(f => f.Name == asset)?.Url;
        Uri link = download ?? latest.Page;
        string security = marked is null ? string.Empty
            : marked.Tag == latest.Tag ? ", a security release"
            : $", a security update as {marked.Tag} is a security release";
        return new ReleaseAnswer.Newer(new LatestRelease(latest.Version, latest.Tag, link, download is null ? null : asset) { Page = latest.Page, Files = latest.Files, Security = marked?.Fixes },
            $"Passenger {latest.Version} is out ({latest.Tag}; this is {running}){security}: {link}");
    }

    /// <summary>A release's version where it may be offered, a release that is neither a draft nor a pre-release by GitHub's
    /// mark or its tag's label; null for any other.</summary>
    private static string? Offered(GitHubRelease release) => !release.Draft && !release.Prerelease ? Offered(release.TagName) : null;

    /// <summary>A tag's version where it names a release that may be offered, one with no pre-release label.</summary>
    private static string? Offered(string? tag) =>
        Tag().Match(tag ?? string.Empty) is { Success: true } version && !version.Groups["label"].Success ? version.Groups["version"].Value : null;

    /// <summary>A preview's version ("1.0.0-preview.1"), null for a draft and for any other release.</summary>
    private static string? Previewed(GitHubRelease release) => release.Draft ? null : Previewed(release.TagName);

    /// <summary>A tag's version where it names a preview, null for any other.</summary>
    private static string? Previewed(string? tag) => PreviewTag().Match(tag ?? string.Empty) is { Success: true } preview ? preview.Groups[1].Value : null;

    private static ReleaseAnswer.Failed Failed(Uri asked, Words reason, string? detail = null) =>
        new(reason, $"could not ask {asked} for the latest release: {detail ?? reason.English}");

    /// <summary>A release's tag: a version of two to four numbers, a v before it or not, a pre-release label and build
    /// metadata after it or not.</summary>
    [GeneratedRegex(@"^[vV]?(?<version>\d+(?:\.\d+){1,3})(?<label>-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$")]
    private static partial Regex Tag();

    /// <summary>A preview's tag, as the release workflow takes one (tools/release-common.sh).</summary>
    [GeneratedRegex(@"\Av([0-9]+\.[0-9]+\.[0-9]+-preview\.[1-9][0-9]*)\z")]
    private static partial Regex PreviewTag();

    /// <summary>What a release's own file says (tools/release-file.py): its format, its tag, its files by name and size, and
    /// the newest security release up to it with its notes.</summary>
    private sealed record OwnRelease(int Format, string? Tag, OwnEntry?[]? Files, OwnSecurity? Security);

    private sealed record OwnEntry(string? Name, long Size);

    private sealed record OwnSecurity(string? Tag, string? Notes);

    /// <summary>A release's own file as a check read it: the release it names, or why not, whether it was missing, and whether
    /// it was answered for, missing or not.</summary>
    private sealed record OwnRead(ReleaseListing? Listing, Words? Why, bool Missing, bool Answered);

    /// <summary>What the releases' feed told: the newest preview (none in it where none is out), what is kept of it for the next
    /// check, and a word for the log; or why it told nothing.</summary>
    private sealed record FeedRead(PreviewListing? Previews, PreviewListing? Kept, Words? Why, string Noted)
    {
        public static FeedRead Not(Words why) => new(null, null, why, string.Empty);
    }

    /// <summary>What Passenger reads of GitHub's release: its tag and page, whether it is a draft or a pre-release, its
    /// downloads by name, its notes, and when it came out.</summary>
    private sealed record GitHubRelease(string? TagName, string? HtmlUrl, bool Draft, bool Prerelease, GitHubAsset[]? Assets, string? Body, DateTimeOffset? PublishedAt);

    private sealed record GitHubAsset(string? Name, string? BrowserDownloadUrl, long Size);
}
