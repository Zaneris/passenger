using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package as a search lists it: its id, its newest version, what it says it is, who made it, how much it is
/// used, and the feeds that have it.</summary>
public sealed record PackageSummary(string Id, string Version, string Description, string Authors, long Downloads)
{
    public IReadOnlyList<string> Feeds { get; init; } = [];

    /// <summary>Why a newer version than <see cref="Version"/> is not offered: the feeds' minimum publish age holds it back;
    /// null where none is.</summary>
    public Words? HeldBack { get; init; }
}

/// <summary>Why a feed could not answer, in Passenger's own words: its message their English, so the NuGet window says it
/// in the person's language and an agent and a log in English.</summary>
public sealed class FeedUnanswered(Words why, HttpStatusCode? status = null) : HttpRequestException(why.English, null, status), IWordedFailure
{
    public Words Why => why;

    /// <summary>Why a feed failed, said in each reader's language: Passenger's own words where it said why or has them for a
    /// common failure of .NET's (<see cref="SystemFailures"/>), else the failure's own message as written.</summary>
    public static Words Of(Exception failed) => SystemFailures.Of(failed);

    /// <summary>Several feeds' failures said together, each after its feed's name.</summary>
    public static Words Joined(IEnumerable<(string Feed, Words Problem)> failed) =>
        failed.Select(f => NuGetWords.FeedProblem(Words.Verbatim(f.Feed), f.Problem)).Aggregate(Clauses.Then);
}

/// <summary>A feed that offers no part of the protocol it needs to answer, in Passenger's own words.</summary>
public sealed class FeedUnserved(Words why) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why => why;
}

/// <summary>A feed asked nothing, as only the nuget.config of a folder that isn't trusted names it.</summary>
public sealed class FeedUntrusted() : InvalidOperationException(NuGetWords.WaitsForTrust.English), IWordedFailure
{
    public Words Why => NuGetWords.WaitsForTrust;

    /// <summary>Refuses a feed that waits for a folder's trust (<see cref="FeedSource.WaitsFor"/>) while the folder has none.</summary>
    internal static void Check(string? waitsFor)
    {
        if (waitsFor is not null && !WorkspaceTrust.Trusts(waitsFor))
        {
            throw new FeedUntrusted();
        }
    }
}

/// <summary>A folder feed whose folder is not there, in Passenger's own words.</summary>
public sealed class FeedFolderGone(Words why) : DirectoryNotFoundException(why.English), IWordedFailure
{
    public Words Why => why;
}

/// <summary>Where packages are found: a v3 feed (nuget.org's protocol), a v2 feed (OData), or a folder of .nupkg files.</summary>
public interface IPackageFeed
{
    string Name { get; }

    /// <summary>The packages a query finds, the most used first.</summary>
    Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel);

    /// <summary>A package's versions that can be installed, newest first: none its owner unlisted.</summary>
    Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel);

    /// <summary>A package's versions as <see cref="VersionsAsync"/> gives them, each with when the feed says it was published;
    /// null where the feed says nothing of it.</summary>
    async Task<IReadOnlyList<(string Version, DateTimeOffset? Published)>> PublishedAsync(string id, bool prerelease, CancellationToken cancel) =>
        [.. (await VersionsAsync(id, prerelease, cancel)).Select(version => (version, (DateTimeOffset?)null))];

    /// <summary>A package's versions with those too new to be chosen for the person (<see cref="FeedVersions.TooNew"/>), the
    /// one way every choice of a version for the person reads them; a feed of its own holds none back.</summary>
    async Task<FeedVersions> VersionsEachAsync(string id, bool prerelease, CancellationToken cancel) => new(await VersionsAsync(id, prerelease, cancel), []);

    /// <summary>What a version of a package depends on, as its own metadata says, by target framework; null when the feed
    /// has no such version, or cannot say.</summary>
    async Task<PackageDependencies?> DependenciesAsync(string id, string version, CancellationToken cancel) =>
        (await DetailsAsync(id, version, cancel))?.Dependencies;

    /// <summary>What a version of a package's metadata says of its license, project page, release notes and dependencies;
    /// null when the feed has no such version, or cannot say.</summary>
    Task<PackageDetails?> DetailsAsync(string id, string version, CancellationToken cancel) => Task.FromResult<PackageDetails?>(null);

    /// <summary>The paths of the files in a version's package, read without fetching the package; null where the feed says
    /// nothing of them.</summary>
    Task<IReadOnlyList<string>?> FilesAsync(string id, string version, CancellationToken cancel) => Task.FromResult<IReadOnlyList<string>?>(null);

    /// <summary>The versions among those asked that the feed says their owner deprecated, each keyed as asked; none where
    /// the feed cannot say.</summary>
    Task<IReadOnlyDictionary<string, Deprecation>> DeprecationsAsync(string id, IReadOnlyCollection<string> versions, CancellationToken cancel) =>
        Task.FromResult(FeedDeprecations.None.Deprecated);

    /// <summary>A version's own icon. The feed returns the file the package carries. The read stops at
    /// <see cref="PackageIconFiles.Most"/> bytes. Null when the feed has no icon or cannot return it. The bytes are untrusted
    /// and are not yet known to be a picture.</summary>
    Task<byte[]?> IconAsync(string id, string version, CancellationToken cancel) => Task.FromResult<byte[]?>(null);
}

/// <summary>A package version's dependencies as its nuspec groups them: by target framework (null for the group that
/// names none), each a package id and the range of its versions.</summary>
public sealed record PackageDependencies(IReadOnlyList<DependencyGroup> Groups)
{
    /// <summary>The range a framework's group gives a package, the first group naming it when none is the framework's
    /// (a package's groups are near-alike across frameworks); null when no group depends on it.</summary>
    public string? RangeOf(string id, string? framework = null)
    {
        DependencyGroup? own = framework is null ? null : Groups.FirstOrDefault(g => string.Equals(g.Framework, framework, StringComparison.OrdinalIgnoreCase)
            || g.Framework is { } named && string.Equals(FrameworkNames.Short(named), framework, StringComparison.OrdinalIgnoreCase));
        return (own is null ? Groups : [own, .. Groups]).SelectMany(g => g.Packages)
            .FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Range;
    }

    /// <summary>A nuspec's dependencies element read: its groups, or its flat list as one group of no framework.</summary>
    public static PackageDependencies FromNuspec(XElement? dependencies)
    {
        if (dependencies is null)
        {
            return new PackageDependencies([]);
        }
        static (string Id, string Range) Dependency(XElement element) => ((string?)element.Attribute("id") ?? string.Empty, (string?)element.Attribute("version") ?? string.Empty);
        List<XElement> groups = [.. dependencies.Elements().Where(e => e.Name.LocalName == "group")];
        return groups.Count == 0
            ? new PackageDependencies([new DependencyGroup(null, [.. dependencies.Elements().Where(e => e.Name.LocalName == "dependency").Select(Dependency)])])
            : new PackageDependencies([.. groups.Select(g => new DependencyGroup((string?)g.Attribute("targetFramework"),
                [.. g.Elements().Where(e => e.Name.LocalName == "dependency").Select(Dependency)]))]);
    }
}

/// <summary>A target framework's dependencies in a package's metadata.</summary>
public sealed record DependencyGroup(string? Framework, IReadOnlyList<(string Id, string Range)> Packages);

/// <summary>What a search of several feeds found: the packages, each once with the feeds that have it; the feeds that
/// did not answer, and why; and how many packages the package source mapping left out.</summary>
public sealed record FeedSearch(IReadOnlyList<PackageSummary> Packages, IReadOnlyList<(string Feed, Words Problem)> Failed, int Unmapped);

/// <summary>A package's versions and the feeds that could not answer, so a partial answer stays distinguishable.</summary>
public sealed record FeedVersions(IReadOnlyList<string> Versions, IReadOnlyList<(string Feed, Words Problem)> Failed)
{
    /// <summary>The versions too new to be chosen for the person, by version, each with why: published more recently than
    /// the minimum publish age of every feed that has it (nuget.config's <c>minPublishAgeHours</c>), or on a feed that
    /// gives no date where it asks one. Named on its own, such a version is taken.</summary>
    public IReadOnlyDictionary<string, Words> TooNew { get; init; } = new Dictionary<string, Words>();

    /// <summary>The versions that may be chosen for the person, newest first: those not <see cref="TooNew"/>.</summary>
    public IReadOnlyList<string> Chosen => TooNew.Count == 0 ? Versions : [.. Versions.Where(v => !TooNew.ContainsKey(v))];

    /// <summary>The versions that may be chosen for the person (<see cref="Chosen"/>), as each project is offered them.</summary>
    public OfferedVersions Offered(bool prereleases) => new(Chosen, prereleases);

    /// <summary>Whether every feed asked failed, so the answer says nothing of the package.</summary>
    public bool NoneAnswered { get; init; }

    /// <summary>The answer, refused where no feed answered (<see cref="NoneAnswered"/>), saying why each failed.</summary>
    public FeedVersions Answered() =>
        NoneAnswered ? throw new FeedUnanswered(FeedUnanswered.Joined(Failed)) : this;
}

/// <summary>The feeds the NuGet window searches at once: All Feeds, or the one chosen. Each is asked in parallel; a
/// package found in several is listed once, at its newest version; one the package source mapping keeps from a feed is
/// not offered from it, since restore would never take it from there.</summary>
public sealed class FeedSet(string name, IReadOnlyList<IPackageFeed> feeds, Func<string, string, bool> allows, Func<string, string, TimeSpan>? ages = null) : IPackageFeed
{
    /// <summary>The chooser's every-feed choice.</summary>
    public const string All = "All Feeds";

    public string Name => name;

    public IReadOnlyList<IPackageFeed> Feeds => feeds;

    public async Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel)
    {
        FeedSearch found = await SearchEachAsync(query, prerelease, cancel);
        return found.Packages.Count == 0 && found.Failed.Count > 0 && found.Failed.Count == feeds.Count
            ? throw new FeedUnanswered(FeedUnanswered.Joined(found.Failed))
            : found.Packages;
    }

    public async Task<FeedSearch> SearchEachAsync(string query, bool prerelease, CancellationToken cancel)
    {
        (IPackageFeed Feed, IReadOnlyList<PackageSummary>? Found, Words? Problem)[] answers = await Task.WhenAll(feeds.Select(async feed =>
        {
            try
            {
                return (feed, await feed.SearchAsync(query, prerelease, cancel), (Words?)null);
            }
            catch (Exception failed) when (!cancel.IsCancellationRequested && IsFeedFailure(failed))
            {
                return (feed, (IReadOnlyList<PackageSummary>?)null, FeedUnanswered.Of(failed));
            }
        }));
        cancel.ThrowIfCancellationRequested();
        Dictionary<string, PackageSummary> merged = new(StringComparer.OrdinalIgnoreCase);
        List<string> order = [];
        int unmapped = 0;
        foreach ((IPackageFeed feed, IReadOnlyList<PackageSummary>? found, _) in answers)
        {
            foreach (PackageSummary hit in found ?? [])
            {
                if (!allows(feed.Name, hit.Id))
                {
                    unmapped++;
                    continue;
                }
                if (!merged.TryGetValue(hit.Id, out PackageSummary? known))
                {
                    merged[hit.Id] = hit with { Feeds = [feed.Name] };
                    order.Add(hit.Id);
                    continue;
                }
                PackageSummary newer = VersionOrder.Instance.Compare(hit.Version, known.Version) > 0 ? hit : known;
                merged[hit.Id] = newer with { Downloads = Math.Max(hit.Downloads, known.Downloads), Feeds = [.. known.Feeds, feed.Name] };
            }
        }
        // By how well the id matches before downloads, which a private feed never counts, so its packages do not sink.
        string wanted = query.Trim();
        int Match(string id) => id.Equals(wanted, StringComparison.OrdinalIgnoreCase) ? 0
            : id.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) ? 1
            : id.Contains(wanted, StringComparison.OrdinalIgnoreCase) ? 2
            : 3;
        IReadOnlyList<PackageSummary> packages = [.. order.Select(id => merged[id])
            .OrderBy(p => feeds.Count > 1 ? Match(p.Id) : 0)
            .ThenByDescending(p => feeds.Count > 1 ? p.Downloads : 0)];
        if (ages is not null && packages.Any(p => p.Feeds.Any(f => ages(f, p.Id) > TimeSpan.Zero)))
        {
            packages = await Task.WhenAll(packages.Select(async p => p.Feeds.Any(f => ages(f, p.Id) > TimeSpan.Zero) ? await OldEnoughAsync(p, prerelease, cancel) : p));
        }
        return new FeedSearch(packages, [.. answers.Where(a => a.Problem is not null).Select(a => (a.Feed.Name, a.Problem!))], unmapped);
    }

    /// <summary>A package found at the newest version the feeds' minimum publish age lets be chosen for the person, saying
    /// why a newer one is held back; as found where its versions cannot be read, or every one is too new.</summary>
    private async Task<PackageSummary> OldEnoughAsync(PackageSummary found, bool prerelease, CancellationToken cancel)
    {
        FeedVersions versions = await VersionsEachAsync(found.Id, prerelease, cancel);
        return versions.TooNew.TryGetValue(found.Version, out Words? why) && versions.Chosen.FirstOrDefault() is { } chosen
            ? found with { Version = chosen, HeldBack = NuGetWords.HeldBackVersion(Words.Verbatim(found.Version), why) }
            : found;
    }

    public async Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel)
    {
        return (await VersionsEachAsync(id, prerelease, cancel)).Answered().Versions;
    }

    /// <summary>A package's versions from the allowed feeds, preserving failures beside successful answers, with those too
    /// new to be chosen for the person: a version is chosen where one feed that has it lets it be, as restore's own choice
    /// takes it, a feed of a minimum publish age (<paramref name="ages"/>, none for a package its exceptions name) only once
    /// that long has passed since it says the version was published.</summary>
    public async Task<FeedVersions> VersionsEachAsync(string id, bool prerelease, CancellationToken cancel)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        (IReadOnlyList<string> Found, IReadOnlyDictionary<string, Words> Young, Words? Problem)[] answers = await Task.WhenAll(feeds.Where(f => allows(f.Name, id)).Select(async feed =>
        {
            try
            {
                TimeSpan age = ages?.Invoke(feed.Name, id) ?? TimeSpan.Zero;
                if (age <= TimeSpan.Zero)
                {
                    return (await feed.VersionsAsync(id, prerelease, cancel), (IReadOnlyDictionary<string, Words>)new Dictionary<string, Words>(), (Words?)null);
                }
                IReadOnlyList<(string Version, DateTimeOffset? Published)> dated = await feed.PublishedAsync(id, prerelease, cancel);
                Dictionary<string, Words> young = new(StringComparer.OrdinalIgnoreCase);
                foreach ((string version, DateTimeOffset? published) in dated)
                {
                    if (published is not { } at)
                    {
                        young[version] = NuGetWords.NoPublishDate(Words.Verbatim(feed.Name), Durations.Words(age));
                    }
                    else if (now - at < age)
                    {
                        young[version] = NuGetWords.PublishedWithinAge(Durations.Words(now - at), Words.Verbatim(feed.Name), Durations.Words(age));
                    }
                }
                return ([.. dated.Select(d => d.Version)], young, (Words?)null);
            }
            catch (Exception failed) when (!cancel.IsCancellationRequested && IsFeedFailure(failed))
            {
                return ((IReadOnlyList<string>)[], new Dictionary<string, Words>(), FeedUnanswered.Of(failed));
            }
        }));
        IPackageFeed[] asked = [.. feeds.Where(f => allows(f.Name, id))];
        string[] versions = [.. answers.SelectMany(a => a.Found).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(v => v, VersionOrder.Instance)];
        Dictionary<string, Words> tooNew = new(StringComparer.OrdinalIgnoreCase);
        foreach (string version in versions)
        {
            Words?[] why = [.. answers.Where(a => a.Found.Contains(version, StringComparer.OrdinalIgnoreCase)).Select(a => a.Young.GetValueOrDefault(version))];
            if (why.All(w => w is not null))
            {
                tooNew[version] = why[0]!;
            }
        }
        return new FeedVersions(versions, [.. answers.Select((a, i) => (Feed: asked[i].Name, a.Problem)).Where(a => a.Problem is not null).Select(a => (a.Feed, a.Problem!))])
        {
            TooNew = tooNew,
            NoneAnswered = asked.Length > 0 && answers.All(a => a.Problem is not null),
        };
    }

    /// <summary>A version's dependencies from the first feed the package source mapping allows that has it.</summary>
    public Task<PackageDependencies?> DependenciesAsync(string id, string version, CancellationToken cancel) =>
        FirstAsync(feeds.Where(f => allows(f.Name, id)), feed => feed.DependenciesAsync(id, version, cancel), cancel);

    /// <summary>The files of a version's package from the first feed the package source mapping allows that says them.</summary>
    public Task<IReadOnlyList<string>?> FilesAsync(string id, string version, CancellationToken cancel) =>
        FirstAsync(feeds.Where(f => allows(f.Name, id)), feed => feed.FilesAsync(id, version, cancel), cancel);

    /// <summary>A version's icon from the first feed in <see cref="PackageSummary.Feeds"/> that has the file. No other feed is asked.
    /// A feed that did not name the package receives no request for it.</summary>
    public Task<byte[]?> IconAsync(string id, string version, IReadOnlyList<string> listedBy, CancellationToken cancel) =>
        FirstAsync(feeds.Where(f => listedBy.Contains(f.Name, StringComparer.OrdinalIgnoreCase) && allows(f.Name, id)), feed => feed.IconAsync(id, version, cancel), cancel);

    /// <summary>The first answer from the feeds, asked in turn. A feed that does not answer is skipped. Null when no feed has an answer.</summary>
    private static async Task<T?> FirstAsync<T>(IEnumerable<IPackageFeed> asked, Func<IPackageFeed, Task<T?>> ask, CancellationToken cancel) where T : class
    {
        foreach (IPackageFeed feed in asked)
        {
            try
            {
                if (await ask(feed) is { } found)
                {
                    return found;
                }
            }
            catch (Exception failed) when (!cancel.IsCancellationRequested && IsFeedFailure(failed))
            {
                // A feed that does not answer: the next is asked.
            }
        }
        return null;
    }

    /// <summary>A version's details from the first feed the package source mapping allows that has it, asked in turn, with
    /// the feeds asked before it that did not answer.</summary>
    public async Task<FeedDetails> DetailsEachAsync(string id, string version, CancellationToken cancel)
    {
        List<(string Feed, Words Problem)> failed = [];
        foreach (IPackageFeed feed in feeds.Where(f => allows(f.Name, id)))
        {
            try
            {
                if (await feed.DetailsAsync(id, version, cancel) is { } found)
                {
                    return new FeedDetails(found, failed);
                }
            }
            catch (Exception failure) when (!cancel.IsCancellationRequested && IsFeedFailure(failure))
            {
                failed.Add((feed.Name, FeedUnanswered.Of(failure)));
            }
        }
        return new FeedDetails(null, failed);
    }

    public async Task<PackageDetails?> DetailsAsync(string id, string version, CancellationToken cancel) => (await DetailsEachAsync(id, version, cancel)).Found;

    /// <summary>The deprecated versions among those asked, from the feeds the package source mapping allows, asked at once
    /// (a version any of them deprecates is deprecated, the first one's words kept), with the feeds that did not answer.</summary>
    public async Task<FeedDeprecations> DeprecationsEachAsync(string id, IReadOnlyCollection<string> versions, CancellationToken cancel)
    {
        IPackageFeed[] asked = [.. feeds.Where(f => allows(f.Name, id))];
        (IReadOnlyDictionary<string, Deprecation> Found, Words? Problem)[] answers = await Task.WhenAll(asked.Select(async feed =>
        {
            try
            {
                return (await feed.DeprecationsAsync(id, versions, cancel), (Words?)null);
            }
            catch (Exception failed) when (!cancel.IsCancellationRequested && IsFeedFailure(failed))
            {
                return (FeedDeprecations.None.Deprecated, FeedUnanswered.Of(failed));
            }
        }));
        Dictionary<string, Deprecation> merged = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string version, Deprecation deprecation) in answers.SelectMany(a => a.Found))
        {
            merged.TryAdd(version, deprecation);
        }
        return new FeedDeprecations(merged, [.. answers.Select((a, i) => (Feed: asked[i].Name, a.Problem)).Where(a => a.Problem is not null).Select(a => (a.Feed, a.Problem!))]);
    }

    public async Task<IReadOnlyDictionary<string, Deprecation>> DeprecationsAsync(string id, IReadOnlyCollection<string> versions, CancellationToken cancel) =>
        (await DeprecationsEachAsync(id, versions, cancel)).Deprecated;

    /// <summary>What a feed throws when it cannot answer: it is down, refuses, says what is no feed, or is no folder.</summary>
    public static bool IsFeedFailure(Exception failed) =>
        failed is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException or System.Xml.XmlException
            or IOException or UnauthorizedAccessException or UriFormatException or NotSupportedException;
}

/// <summary>What feeds made of the credentials and accounts sent them this session, shared by every client of a feed: one a
/// feed refused is never tried on it again until the person refreshes (<see cref="Forget"/>), as a domain counts each failed
/// logon toward locking the account out; and a feed's sign-ins go one request at a time (<see cref="TurnAsync"/>), so many
/// asked at once cost it one failed logon, not one each.</summary>
public static class FeedSignIns
{
    /// <summary>Who the person's own account is among those a feed is sent; no user name holds a NUL.</summary>
    internal const string OwnAccount = "\0own";

    /// <summary>What stands for the credentials a provider gave anew, once a feed refused those too: none is asked for again until
    /// the person refreshes.</summary>
    internal const string GivenAnew = "\0anew";

    private static readonly ConcurrentDictionary<string, bool> Refusals = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, bool> Taken = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Turns = new(StringComparer.Ordinal);

    /// <summary>Forgets what every feed refused and took, and what credential providers gave, so each tries its credentials again:
    /// the person's Refresh.</summary>
    public static void Forget()
    {
        CredentialProviders.Default.Forget();
        Refusals.Clear();
        Taken.Clear();
    }

    /// <summary>Whether the feed refused them this session.</summary>
    internal static bool Refused(Uri feed, string who) => Refusals.ContainsKey(Key(feed, who));

    internal static void Refuse(Uri feed, string who)
    {
        Refusals[Key(feed, who)] = true;
        Taken.TryRemove(Key(feed, who), out _);
    }

    /// <summary>Whether the feed took them this session, so they go without waiting a turn.</summary>
    internal static bool Took(Uri feed, string who) => Taken.ContainsKey(Key(feed, who));

    internal static void Take(Uri feed, string who) => Taken[Key(feed, who)] = true;

    /// <summary>The feed's turn to sign in, once the request before has; the caller releases it.</summary>
    internal static async Task<SemaphoreSlim> TurnAsync(Uri feed, CancellationToken cancel)
    {
        SemaphoreSlim turn = Turns.GetOrAdd(feed.AbsoluteUri, _ => new SemaphoreSlim(1, 1));
        await turn.WaitAsync(cancel);
        return turn;
    }

    private static string Key(Uri feed, string who) => $"{feed.AbsoluteUri}\n{who}";
}

/// <summary>A feed's HTTP: its requests, made as <see cref="OutboundHttp"/> makes them, with its credentials sent to its
/// own host alone: those of its nuget.config, as Basic or where it takes an account (Negotiate, NTLM) as one; else, as NuGet
/// does, the person's own account where the feed takes one and the folder asking is trusted; else what a credential provider
/// gives, by the ways it gives them for. What the feed refused this session is not sent it again (<see cref="FeedSignIns"/>).
/// The certificate check its configuration may turn off, and HTTP refused unless the feed allows insecure connections.
/// Credentials are never logged.</summary>
public sealed class FeedClient
{
    /// <summary>The most a feed's answer is read to, unpacked where it came gzipped: one read whole is at most a registration
    /// page of some megabytes.</summary>
    public const int MostAnswer = 64 * 1024 * 1024;

    /// <summary>A feed's answers are read as they come, none past <see cref="MostAnswer"/>.</summary>
    private static readonly HttpClient Shared = OutboundHttp.Client(TimeSpan.FromSeconds(30), most: MostAnswer);

    /// <summary><see cref="Shared"/> for the feeds whose configuration turns the certificate check off.</summary>
    private static readonly HttpClient Unchecked = OutboundHttp.Client(TimeSpan.FromSeconds(30), most: MostAnswer, anyCertificate: true);

    private const string Basic = "Basic";

    /// <summary>The ways an account signs in, in the order they are tried.</summary>
    private static readonly string[] AccountWays = ["Negotiate", "NTLM"];

    private readonly HttpClient http;
    private readonly bool anyCertificate;
    private readonly bool configured;
    private FeedCredentials? credentials;
    private SignedIn? signedIn;

    /// <summary>A client an account signed in to the feed with: the credentials', or the person's own where none are given.</summary>
    private sealed record SignedIn(HttpClient Client, FeedCredentials? Given)
    {
        public string Who => Given?.Who ?? FeedSignIns.OwnAccount;
    }

    public FeedClient(string name, Uri index, HttpClient? http = null, FeedCredentials? credentials = null, bool allowInsecure = false, bool skipCertificateCheck = false)
    {
        Name = name;
        Index = index;
        this.credentials = credentials;
        configured = credentials is not null;
        AllowInsecure = allowInsecure;
        anyCertificate = skipCertificateCheck;
        this.http = http ?? (skipCertificateCheck ? Unchecked : Shared);
    }

    public string Name { get; }

    /// <summary>The feed's own URL: a v3 feed's service index, a v2 feed's root.</summary>
    public Uri Index { get; }

    public bool AllowInsecure { get; }

    /// <summary>Where the window asks a credential provider for what the feed's nuget.config does not give.</summary>
    public CredentialProviders Providers { get; init; } = CredentialProviders.Default;

    /// <summary>Why the credentials NuGet gives the feed by its name are not sent to it (<see cref="FeedSource.Withheld"/>).</summary>
    public Words? Withheld { get; init; }

    /// <summary>The folder whose trust lets the person's own account sign in (<see cref="FeedSource.AccountFor"/>); null for never.</summary>
    public string? AccountFor { get; init; }

    /// <summary>The folder without whose trust the feed is asked nothing (<see cref="FeedSource.WaitsFor"/>); null for a feed of the person's.</summary>
    public string? WaitsFor { get; init; }

    private bool TakesAccount => AccountFor is { } folder && WorkspaceTrust.Trusts(folder);

    /// <summary>A GET of one of the feed's URLs, answered (whatever its status) once credentials have been tried. Until the
    /// feed has taken them, credentials are tried by one request at a time, and none it refused are tried again.</summary>
    public async Task<HttpResponseMessage> GetAsync(Uri url, CancellationToken cancel)
    {
        FeedUntrusted.Check(WaitsFor);
        if (url.Scheme == Uri.UriSchemeHttp && !AllowInsecure)
        {
            throw new FeedUnanswered(NuGetWords.OverHttp(Words.Verbatim(Name)));
        }
        bool own = OfFeed(url);
        if (own && await SignedInAsync(url, cancel) is { } signed)
        {
            return signed;
        }
        FeedCredentials? held = own ? Volatile.Read(ref credentials) : null;
        SemaphoreSlim? turn = null;
        try
        {
            if (held is not null && !FeedSignIns.Took(Index, held.Who))
            {
                turn = await FeedSignIns.TurnAsync(Index, cancel);
                if (await SignedInAsync(url, cancel) is { } meanwhile)
                {
                    return meanwhile;
                }
                held = Volatile.Read(ref credentials);
            }
            FeedCredentials? asked = held is not null && !FeedSignIns.Refused(Index, held.Who) ? held : null;
            HttpResponseMessage response = await SendAsync(http, url, asked, cancel);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                Took(asked);
                return response;
            }
            string[] ways = Ways(response);
            // The address off the feed's host: the one asked for, wherever it sent the request on to, or one the feed sent it on to.
            Uri? elsewhere = !own ? url : response.RequestMessage?.RequestUri is { } sentOn && !OfFeed(sentOn) ? sentOn : null;
            response.Dispose();
            // A URL off the feed's host comes from the feed's own answers, which may name any host: never one to give credentials.
            if (elsewhere is not null)
            {
                throw new FeedUnanswered(NuGetWords.CredentialsElsewhere(Words.Verbatim(elsewhere.Authority), Words.Verbatim(Name), Words.Verbatim(Index.Authority)),
                    HttpStatusCode.Unauthorized);
            }
            if (turn is null)
            {
                turn = await FeedSignIns.TurnAsync(Index, cancel);
                if (await SignedInAsync(url, cancel) is { } meanwhile)
                {
                    return meanwhile;
                }
            }
            return await SignInTurnAsync(url, asked, ways, cancel);
        }
        finally
        {
            turn?.Release();
        }
    }

    /// <summary>The feed's answer once what it has not refused this session signs in, in the feed's turn: the credentials
    /// held (a nuget.config's, or a provider's given before), else the person's own account where the folder is trusted, else
    /// a credential provider's, asked anew once where the feed refuses what it gave. Each the feed refuses is remembered
    /// (<see cref="FeedSignIns"/>), and its refusal thrown.</summary>
    private async Task<HttpResponseMessage> SignInTurnAsync(Uri url, FeedCredentials? asked, string[] ways, CancellationToken cancel)
    {
        FeedCredentials? held = Volatile.Read(ref credentials);
        bool refused = held is not null && FeedSignIns.Refused(Index, held.Who);
        if (refused && configured)
        {
            // Refused before: nothing more is tried with them until the person refreshes.
            throw Refused();
        }
        FeedCredentials? sent = held;
        if (held is null || held == asked || refused)
        {
            if (!refused)
            {
                NetworkCredential? account = held is not null ? held.Account()
                    : TakesAccount && !FeedSignIns.Refused(Index, FeedSignIns.OwnAccount) ? CredentialCache.DefaultNetworkCredentials : null;
                string[] tried = [.. ways.Where(w => held?.For(w) != false)];
                if (await SignInAsync(url, account, tried, held, cancel) is { } signing)
                {
                    return signing;
                }
                if (held is not null || account is not null && tried.Length > 0)
                {
                    FeedSignIns.Refuse(Index, held?.Who ?? FeedSignIns.OwnAccount);
                }
                if (configured)
                {
                    throw Refused();
                }
            }
            sent = await Providers.GetAsync(Index, isRetry: false, cancel)
                ?? throw new FeedUnanswered(NuGetWords.NeedsCredentials(Words.Verbatim(Name), Withheld ?? (ways.Length == 0 || AccountFor is null ? NuGetWords.NoneInConfig
                    : TakesAccount ? NuGetWords.AccountRefused : NuGetWords.AccountUntrusted)), HttpStatusCode.Unauthorized);
            Volatile.Write(ref credentials, sent);
        }
        // What a provider gave before may have run out since: refused, it is asked once more, past that.
        bool anew = false;
        while (true)
        {
            if (!FeedSignIns.Refused(Index, sent!.Who))
            {
                HttpResponseMessage response = await SendAsync(http, url, sent, cancel);
                if (response.StatusCode != HttpStatusCode.Unauthorized)
                {
                    Took(sent);
                    return response;
                }
                ways = Ways(response);
                response.Dispose();
                if (await SignInAsync(url, sent.Account(), [.. ways.Where(sent.For)], sent, cancel) is { } signed)
                {
                    return signed;
                }
                FeedSignIns.Refuse(Index, sent.Who);
            }
            if (configured || anew || FeedSignIns.Refused(Index, FeedSignIns.GivenAnew)
                || await Providers.GetAsync(Index, isRetry: true, cancel) is not { } given || FeedSignIns.Refused(Index, given.Who))
            {
                FeedSignIns.Refuse(Index, FeedSignIns.GivenAnew);
                throw Refused();
            }
            anew = true;
            sent = given;
            Volatile.Write(ref credentials, sent);
        }
    }

    private FeedUnanswered Refused() => new(configured ? NuGetWords.ConfiguredRefused(Words.Verbatim(Name)) : NuGetWords.GivenRefused(Words.Verbatim(Name)), HttpStatusCode.Unauthorized);

    /// <summary>The feed's answer through the client an account signed in with; null where none has (or the person's own
    /// account no longer may), or where its handler signed in again and was refused, the account then not tried again.</summary>
    private async Task<HttpResponseMessage?> SignedInAsync(Uri url, CancellationToken cancel)
    {
        if (Volatile.Read(ref signedIn) is not { } signed || (signed.Given is null && !TakesAccount))
        {
            return null;
        }
        HttpResponseMessage answered = await SendAsync(signed.Client, url, null, cancel);
        if (answered.StatusCode != HttpStatusCode.Unauthorized)
        {
            return answered;
        }
        answered.Dispose();
        if (Interlocked.CompareExchange(ref signedIn, null, signed) == signed)
        {
            FeedSignIns.Refuse(Index, signed.Who);
        }
        return null;
    }

    /// <summary>Notes credentials the feed took as Basic, so they go without waiting a turn.</summary>
    private void Took(FeedCredentials? sent)
    {
        if (sent?.For(Basic) == true)
        {
            FeedSignIns.Take(Index, sent.Who);
        }
    }

    /// <summary>Whether an address is on the feed's own host.</summary>
    private bool OfFeed(Uri address) => string.Equals(address.GetLeftPart(UriPartial.Authority), Index.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);

    /// <summary>The ways an account may sign in that an answer asks for (its WWW-Authenticate).</summary>
    private static string[] Ways(HttpResponseMessage response) =>
        [.. AccountWays.Where(way => response.Headers.WwwAuthenticate.Any(asked => asked.Scheme.Equals(way, StringComparison.OrdinalIgnoreCase)))];

    /// <summary>The feed's answer once an account signed in, kept for what is asked of it next; null where it takes none, or
    /// not this one. What signs in holds the account for the feed's own address alone, wherever it sends the request on to.
    /// <paramref name="given"/> is the credentials the account is of, null for the person's own.</summary>
    private async Task<HttpResponseMessage?> SignInAsync(Uri url, NetworkCredential? account, string[] ways, FeedCredentials? given, CancellationToken cancel)
    {
        if (account is null || ways.Length == 0)
        {
            return null;
        }
        // Windows' own Negotiate goes on to NTLM; elsewhere each is asked for by itself.
        foreach (string[] tried in OperatingSystem.IsWindows() ? [ways] : ways.Select(way => new[] { way }))
        {
            CredentialCache held = new();
            foreach (string way in tried)
            {
                held.Add(new Uri(Index.GetLeftPart(UriPartial.Authority)), way, account);
            }
            HttpClient client = OutboundHttp.Client(TimeSpan.FromSeconds(30), most: MostAnswer, anyCertificate: anyCertificate, signingIn: held);
            HttpResponseMessage answered = await SendAsync(client, url, null, cancel);
            // An account the feed knows and lets read nothing leaves it to the credentials a provider gives.
            if (answered.StatusCode != HttpStatusCode.Unauthorized && !(given is null && answered.StatusCode == HttpStatusCode.Forbidden))
            {
                SignedIn made = new(client, given);
                Volatile.Write(ref signedIn, made);
                FeedSignIns.Take(Index, made.Who);
                return answered;
            }
            answered.Dispose();
            client.Dispose();
        }
        return null;
    }

    /// <summary>A JSON answer, or null where there is none (a package the feed does not have).</summary>
    public async Task<T?> GetJsonAsync<T>(Uri url, JsonSerializerOptions options, CancellationToken cancel) where T : class
    {
        using HttpResponseMessage response = await GetAsync(url, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        await using Stream body = await Body(response, cancel);
        return await JsonSerializer.DeserializeAsync<T>(body, options, cancel);
    }

    /// <summary>An XML answer, or null where there is none.</summary>
    public async Task<XDocument?> GetXmlAsync(Uri url, CancellationToken cancel)
    {
        using HttpResponseMessage response = await GetAsync(url, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        await using Stream body = await Body(response, cancel);
        return await XDocument.LoadAsync(body, LoadOptions.None, cancel);
    }

    /// <summary>A file's bytes. Null when the answer is not a success, or when the file is longer than <paramref name="most"/>.
    /// The body is not read when the feed states a length over that limit.</summary>
    public async Task<byte[]?> GetBytesAsync(Uri url, long most, CancellationToken cancel)
    {
        using HttpResponseMessage response = await GetAsync(url, cancel);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > most)
        {
            return null;
        }
        await using Stream body = await Body(response, cancel);
        return await Streams.BoundedAsync(body, most, cancel);
    }

    /// <summary>The body, unpacked when it came gzipped whatever was asked for (nuget.org's SemVer 2 registrations), never
    /// past <see cref="MostAnswer"/>, the feed named where it would pass it.</summary>
    private async Task<Stream> Body(HttpResponseMessage response, CancellationToken cancel)
    {
        Stream body = await response.Content.ReadAsStreamAsync(cancel);
        return response.Content.Headers.ContentEncoding.Contains("gzip", StringComparer.OrdinalIgnoreCase)
            ? Streams.Unpacking(body, Packing.GZip, MostAnswer, Words.Verbatim(Name)) : body;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient through, Uri url, FeedCredentials? with, CancellationToken cancel)
    {
        using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, url);
        if (with?.For(Basic) == true)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue(Basic, with.Basic());
        }
        return await through.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
    }
}

/// <summary>A feed through NuGet's v3 protocol, by what its service index names: the search, the registrations (whether
/// each version is listed), the flat container (for a feed without registrations) and the known vulnerabilities.</summary>
public sealed class V3Feed(FeedClient client) : IPackageFeed
{
    /// <summary>nuget.org's service index.</summary>
    public static readonly Uri NuGetOrg = new("https://api.nuget.org/v3/index.json");

    private (Uri? Search, Uri? Registrations, Uri? Flat, Uri? Vulnerabilities)? services;

    public string Name => client.Name;

    public async Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel)
    {
        Uri search = (await ServicesAsync(cancel)).Search ?? throw new FeedUnserved(NuGetWords.NoSearch(Words.Verbatim(Name)));
        Uri url = new($"{search}?q={Uri.EscapeDataString(query)}&take=30&prerelease={(prerelease ? "true" : "false")}&semVerLevel=2.0.0");
        SearchResponse? found = await client.GetJsonAsync<SearchResponse>(url, Json, cancel);
        return [.. (found?.Data ?? []).Select(p => new PackageSummary(p.Id, p.Version, p.Description ?? string.Empty, Authors(p.Authors), p.TotalDownloads ?? 0) { Feeds = [Name] })];
    }

    public async Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel) =>
        [.. (await PublishedAsync(id, prerelease, cancel)).Select(v => v.Version)];

    /// <summary>A package's listed versions, newest first, each with when its registration says it was published; none
    /// dated where the feed has only a flat container.</summary>
    public async Task<IReadOnlyList<(string Version, DateTimeOffset? Published)>> PublishedAsync(string id, bool prerelease, CancellationToken cancel)
    {
        (_, Uri? registrations, Uri? flat, _) = await ServicesAsync(cancel);
        IEnumerable<(string Version, DateTimeOffset? Published)> versions;
        if (registrations is not null)
        {
            if (await client.GetJsonAsync<Registration>(new Uri(registrations, $"{Uri.EscapeDataString(id.ToLowerInvariant())}/index.json"), Json, cancel) is not { } registration)
            {
                return [];
            }
            // A package with many versions has its pages by reference, each fetched on its own.
            RegistrationPage[] pages = await Task.WhenAll((registration.Items ?? []).Select(async page =>
                page.Items is null ? await client.GetJsonAsync<RegistrationPage>(new Uri(page.Id), Json, cancel) ?? page : page));
            versions = pages.SelectMany(p => p.Items ?? []).Select(leaf => leaf.CatalogEntry).Where(entry => entry.Listed != false)
                .Select(entry => (entry.Version, entry.Published));
        }
        else if (flat is not null)
        {
            versions = ((await client.GetJsonAsync<FlatVersions>(new Uri(flat, $"{Uri.EscapeDataString(id.ToLowerInvariant())}/index.json"), Json, cancel))?.Versions ?? [])
                .Select(version => (version, (DateTimeOffset?)null));
        }
        else
        {
            throw new FeedUnserved(NuGetWords.NoRegistrations(Words.Verbatim(Name)));
        }
        return [.. versions.Where(v => prerelease || !VersionOrder.IsPrerelease(v.Version)).OrderByDescending(v => v.Version, VersionOrder.Instance)];
    }

    /// <summary>A version's icon at that version's <c>icon</c> path in the flat container. nuget.org returns each package file
    /// from there. The path is not part of the NuGet protocol. A feed that does not return a file there has no icon.</summary>
    public async Task<byte[]?> IconAsync(string id, string version, CancellationToken cancel)
    {
        (_, _, Uri? flat, _) = await ServicesAsync(cancel);
        // Both values are escaped. They are the feed's own text, and an id that starts with "//" would name another host.
        return flat is null ? null
            : await client.GetBytesAsync(new Uri(flat, $"{Uri.EscapeDataString(id.ToLowerInvariant())}/{Uri.EscapeDataString(version.ToLowerInvariant())}/icon"), PackageIconFiles.Most, cancel);
    }

    /// <summary>A version's details from its nuspec in the flat container, else from its registration's catalog entry.</summary>
    public async Task<PackageDetails?> DetailsAsync(string id, string version, CancellationToken cancel)
    {
        (_, Uri? registrations, Uri? flat, _) = await ServicesAsync(cancel);
        // Escaped, as both may be a feed's own text, and an id that starts with "//" would name another host.
        string lower = Uri.EscapeDataString(id.ToLowerInvariant());
        string at = Uri.EscapeDataString(version.ToLowerInvariant());
        if (flat is not null && await client.GetXmlAsync(new Uri(flat, $"{lower}/{at}/{lower}.nuspec"), cancel) is { Root: { } nuspec }
            && nuspec.Elements().FirstOrDefault(e => e.Name.LocalName == "metadata") is { } metadata)
        {
            return PackageDetails.FromNuspec(metadata);
        }
        return registrations is null ? null : await EntryAsync(registrations, lower, at, PackageDetails.FromCatalogEntry, cancel);
    }

    /// <summary>The files of a version's package, which nuget.org's catalog lists (<c>packageEntries</c>); null for a feed
    /// whose catalog entry has no such list, or that has no registrations.</summary>
    public async Task<IReadOnlyList<string>?> FilesAsync(string id, string version, CancellationToken cancel) =>
        (await ServicesAsync(cancel)).Registrations is not { } registrations ? null
            : await EntryAsync(registrations, Uri.EscapeDataString(id.ToLowerInvariant()), Uri.EscapeDataString(version.ToLowerInvariant()),
                entry => (string[])[.. JsonMembers.Items(entry, "packageEntries").Select(file => JsonMembers.Text(file, "fullName")).OfType<string>()] is { Length: > 0 } files ? files : null, cancel);

    /// <summary>What a version's catalog entry says, which its registration's leaf names by its URL or gives whole; null
    /// where the feed has none. The id and version are escaped, as they stand in the address.</summary>
    private async Task<T?> EntryAsync<T>(Uri registrations, string id, string version, Func<JsonElement, T?> read, CancellationToken cancel) where T : class
    {
        using JsonDocument? leaf = await client.GetJsonAsync<JsonDocument>(new Uri(registrations, $"{id}/{version}.json"), Json, cancel);
        if (leaf is null || JsonMembers.Value(leaf.RootElement, "catalogEntry") is not { } entry)
        {
            return null;
        }
        if (entry.ValueKind == JsonValueKind.String)
        {
            using JsonDocument? fetched = Uri.TryCreate(entry.GetString(), UriKind.Absolute, out Uri? listed) ? await client.GetJsonAsync<JsonDocument>(listed, Json, cancel) : null;
            return fetched is null ? null : read(fetched.RootElement);
        }
        return entry.ValueKind == JsonValueKind.Object ? read(entry) : null;
    }

    /// <summary>The deprecated versions among those asked, from the package's registration: its index, and of the pages it
    /// gives by reference only those that may hold a version asked; none from a feed without registrations, or without the
    /// package.</summary>
    public async Task<IReadOnlyDictionary<string, Deprecation>> DeprecationsAsync(string id, IReadOnlyCollection<string> versions, CancellationToken cancel)
    {
        if (versions.Count == 0 || (await ServicesAsync(cancel)).Registrations is not { } registrations
            || await client.GetJsonAsync<JsonDocument>(new Uri(registrations, $"{Uri.EscapeDataString(id.ToLowerInvariant())}/index.json"), Json, cancel) is not { } index)
        {
            return FeedDeprecations.None.Deprecated;
        }
        List<(string Version, Deprecation Deprecation)> read = [];
        List<Uri> referenced = [];
        using (index)
        {
            foreach (JsonElement page in JsonMembers.Items(index.RootElement, "items"))
            {
                if (JsonMembers.Value(page, "items") is not null)
                {
                    read.AddRange(Deprecation.OnPage(page, versions));
                }
                else if (Deprecation.MayHold(page, versions) && JsonMembers.Text(page, "@id") is { } at)
                {
                    referenced.Add(new Uri(registrations, at));
                }
            }
        }
        // A page it lists that is not there leaves its versions unknown, never not deprecated.
        IReadOnlyList<(string, Deprecation)>[] pages = await Task.WhenAll(referenced.Select(async at =>
        {
            using JsonDocument page = await client.GetJsonAsync<JsonDocument>(at, Json, cancel)
                ?? throw new FeedUnanswered(NuGetWords.PageMissing(Words.Verbatim(Name), Words.Verbatim(at.ToString())), HttpStatusCode.NotFound);
            return (IReadOnlyList<(string, Deprecation)>)[.. Deprecation.OnPage(page.RootElement, versions)];
        }));
        Dictionary<string, Deprecation> found = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string version, Deprecation deprecation) in read.Concat(pages.SelectMany(p => p)))
        {
            found.TryAdd(version, deprecation);
        }
        return found;
    }

    /// <summary>The advisories the feed's VulnerabilityInfo resource gives, by package; none from a feed without the
    /// resource. Its index or a page it lists that is not there (404) is a failed read, never no advisories.</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<Advisory>>> VulnerabilitiesAsync(CancellationToken cancel)
    {
        if ((await ServicesAsync(cancel)).Vulnerabilities is not { } index)
        {
            return new Dictionary<string, IReadOnlyList<Advisory>>();
        }
        IReadOnlyList<VulnerabilityData.IndexPage> pages = await client.GetJsonAsync<List<VulnerabilityData.IndexPage>>(index, VulnerabilityData.Json, cancel)
            ?? throw Missing(index);
        IReadOnlyDictionary<string, IReadOnlyList<Advisory>>[] read = await Task.WhenAll(pages.Select(async page =>
        {
            Uri at = new(index, page.Id);
            return VulnerabilityData.Page(await client.GetJsonAsync<Dictionary<string, List<VulnerabilityData.Entry>>>(at, VulnerabilityData.Json, cancel) ?? throw Missing(at));
        }));
        Dictionary<string, IReadOnlyList<Advisory>> merged = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string id, IReadOnlyList<Advisory> advisories) in read.SelectMany(p => p))
        {
            merged[id] = merged.TryGetValue(id, out IReadOnlyList<Advisory>? known) ? [.. known.Concat(advisories).Distinct()] : advisories;
        }
        return merged;
    }

    /// <summary>A vulnerability resource the feed lists that it does not serve.</summary>
    private FeedUnanswered Missing(Uri at) => new(NuGetWords.VulnerabilitiesMissing(Words.Verbatim(Name), Words.Verbatim(at.ToString())), HttpStatusCode.NotFound);

    private static string Authors(JsonElement? authors) => authors switch
    {
        { ValueKind: JsonValueKind.Array } list => string.Join(", ", list.EnumerateArray().Select(a => a.GetString())),
        { ValueKind: JsonValueKind.String } one => one.GetString() ?? string.Empty,
        _ => string.Empty,
    };

    private async Task<(Uri? Search, Uri? Registrations, Uri? Flat, Uri? Vulnerabilities)> ServicesAsync(CancellationToken cancel)
    {
        if (services is { } known)
        {
            return known;
        }
        ServiceIndex index = await client.GetJsonAsync<ServiceIndex>(client.Index, Json, cancel)
            ?? throw new FeedUnserved(NuGetWords.NoServiceIndex(Words.Verbatim(Name), Words.Verbatim(client.Index.ToString())));
        string? Find(params string[] types) => types.Select(type => index.Resources?.FirstOrDefault(r => r.Type == type)?.Id).FirstOrDefault(id => id is not null);
        Uri? Folder(string? found) => found is null ? null : new Uri(found.EndsWith('/') ? found : found + "/");
        // 3.6.0 is the hive with packages of SemVer 2 versions, which the earlier ones leave out.
        services = (
            Find("SearchQueryService/3.5.0", "SearchQueryService/3.0.0-rc", "SearchQueryService/3.0.0-beta", "SearchQueryService") is { } search ? new Uri(search) : null,
            Folder(Find("RegistrationsBaseUrl/3.6.0", "RegistrationsBaseUrl/3.4.0", "RegistrationsBaseUrl/3.0.0-rc", "RegistrationsBaseUrl/3.0.0-beta", "RegistrationsBaseUrl")),
            Folder(Find("PackageBaseAddress/3.0.0")),
            Find("VulnerabilityInfo/6.7.0") is { } vulnerabilities ? new Uri(vulnerabilities) : null);
        return services.Value;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record ServiceIndex(IReadOnlyList<ServiceResource>? Resources);

    private sealed record ServiceResource([property: JsonPropertyName("@id")] string Id, [property: JsonPropertyName("@type")] string Type);

    private sealed record SearchResponse(IReadOnlyList<SearchHit>? Data);

    /// <summary>A search's package; its authors a list on nuget.org and a string on some private feeds.</summary>
    private sealed record SearchHit(string Id, string Version, string? Description, JsonElement? Authors, long? TotalDownloads);

    private sealed record Registration(IReadOnlyList<RegistrationPage>? Items);

    private sealed record RegistrationPage([property: JsonPropertyName("@id")] string Id, IReadOnlyList<RegistrationLeaf>? Items);

    private sealed record RegistrationLeaf(CatalogEntry CatalogEntry);

    /// <summary>A version as its registration has it; one with no listed flag is listed.</summary>
    private sealed record CatalogEntry(string Version, bool? Listed, DateTimeOffset? Published);

    private sealed record FlatVersions(IReadOnlyList<string>? Versions);
}

/// <summary>A feed through NuGet's v2 protocol (OData), page by page; a version published in 1900 or not listed is
/// unlisted.</summary>
public sealed class V2Feed(FeedClient client) : IPackageFeed
{
    private static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";
    private static readonly XNamespace Data = "http://schemas.microsoft.com/ado/2007/08/dataservices";
    private static readonly XNamespace Meta = "http://schemas.microsoft.com/ado/2007/08/dataservices/metadata";

    /// <summary>More pages than a package's versions fill, so a server that pages forever is not followed forever.</summary>
    private const int MostPages = 50;

    public string Name => client.Name;

    private string Root => client.Index.AbsoluteUri.TrimEnd('/');

    public async Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel)
    {
        string filter = prerelease ? "IsAbsoluteLatestVersion" : "IsLatestVersion";
        Uri url = new($"{Root}/Search()?$filter={filter}&searchTerm={Uri.EscapeDataString(Literal(query))}&targetFramework=''&includePrerelease={(prerelease ? "true" : "false")}&$skip=0&$top=30&semVerLevel=2.0.0");
        XDocument? found = await client.GetXmlAsync(url, cancel);
        return [.. Entries(found).Select(e => new PackageSummary(e.Id, e.Version, e.Description, e.Authors, e.Downloads) { Feeds = [Name] })];
    }

    public async Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel) =>
        [.. (await PublishedAsync(id, prerelease, cancel)).Select(v => v.Version)];

    /// <summary>A package's listed versions, newest first, each with its entry's Published date.</summary>
    public async Task<IReadOnlyList<(string Version, DateTimeOffset? Published)>> PublishedAsync(string id, bool prerelease, CancellationToken cancel)
    {
        List<(string Version, DateTimeOffset? Published)> versions = [];
        Uri? next = new($"{Root}/FindPackagesById()?id={Uri.EscapeDataString(Literal(id))}&semVerLevel=2.0.0");
        for (int page = 0; next is not null && page < MostPages; page++)
        {
            XDocument? found = await client.GetXmlAsync(next, cancel);
            versions.AddRange(Entries(found).Where(e => e.Listed && (prerelease || !VersionOrder.IsPrerelease(e.Version))).Select(e => (e.Version, e.Published)));
            next = found?.Root?.Elements(Atom + "link").FirstOrDefault(l => (string?)l.Attribute("rel") == "next")?.Attribute("href") is { } href ? new Uri(client.Index, href.Value) : null;
        }
        return [.. versions.DistinctBy(v => v.Version, StringComparer.OrdinalIgnoreCase).OrderByDescending(v => v.Version, VersionOrder.Instance)];
    }

    /// <summary>A version's details from its entry: its license (LicenseNames, else LicenseUrl), ProjectUrl, ReleaseNotes,
    /// and its Dependencies field, "id:range:framework|…".</summary>
    public async Task<PackageDetails?> DetailsAsync(string id, string version, CancellationToken cancel)
    {
        Uri url = new($"{Root}/Packages(Id={Uri.EscapeDataString(Literal(id))},Version={Uri.EscapeDataString(Literal(version))})");
        XDocument? found = await client.GetXmlAsync(url, cancel);
        XElement? entry = found?.Root?.Name == Atom + "entry" ? found.Root : found?.Root?.Elements(Atom + "entry").FirstOrDefault();
        if (entry?.Element(Meta + "properties") is not { } properties)
        {
            return null;
        }
        string? Field(string name) => properties.Element(Data + name)?.Value;
        string listed = Field("Dependencies") ?? string.Empty;
        PackageDependencies dependencies = new([.. listed.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(d => d.Split(':'))
            .GroupBy(d => d.Length > 2 && d[2].Length > 0 ? d[2] : null)
            .Select(g => new DependencyGroup(g.Key, [.. g.Where(d => d[0].Length > 0).Select(d => (d[0], d.Length > 1 ? d[1] : string.Empty))]))]);
        return new PackageDetails(PackageLicense.Of(Field("LicenseNames"), null, Field("LicenseUrl")), PackagePage.Of(Field("ProjectUrl")),
            PackageDetails.Notes(Field("ReleaseNotes")), dependencies);
    }

    /// <summary>An OData string literal: in quotes, a quote in it doubled.</summary>
    private static string Literal(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static IEnumerable<(string Id, string Version, string Description, string Authors, long Downloads, bool Listed, DateTimeOffset? Published)> Entries(XDocument? feed)
    {
        foreach (XElement entry in feed?.Root?.Elements(Atom + "entry") ?? [])
        {
            XElement? properties = entry.Element(Meta + "properties");
            string? Field(string name) => properties?.Element(Data + name)?.Value;
            string? id = Field("Id") ?? entry.Element(Atom + "title")?.Value;
            string? version = Field("NormalizedVersion") ?? Field("Version");
            if (id is null || version is null)
            {
                continue;
            }
            bool listed = !string.Equals(Field("Listed"), "false", StringComparison.OrdinalIgnoreCase) && Field("Published")?.StartsWith("1900", StringComparison.Ordinal) != true;
            yield return (id, version, Field("Description") ?? entry.Element(Atom + "summary")?.Value ?? string.Empty,
                entry.Element(Atom + "author")?.Element(Atom + "name")?.Value ?? Field("Authors") ?? string.Empty,
                long.TryParse(Field("DownloadCount"), System.Globalization.CultureInfo.InvariantCulture, out long downloads) ? downloads : 0, listed,
                DateTimeOffset.TryParse(Field("Published"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset published)
                    ? published : null);
        }
    }
}

/// <summary>A folder of .nupkg files, the kind a nuget.config can name as a source, flat or in NuGet's id/version/
/// layout: each package's id, version, description and authors read from its .nuspec.</summary>
public sealed class FolderFeed(string folder, string? name = null) : IPackageFeed
{
    public string Name => name ?? folder;

    /// <summary>As a feed's over HTTP: a folder may be another machine's (<see cref="FeedClient.WaitsFor"/>).</summary>
    public string? WaitsFor { get; init; }

    public Task<IReadOnlyList<PackageSummary>> SearchAsync(string query, bool prerelease, CancellationToken cancel) => BackgroundWork.Run(() =>
        (IReadOnlyList<PackageSummary>)[.. Read(prerelease).Select(p => p.Package)
            .Where(p => query.Trim().Length == 0 || p.Id.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(p => p.Version, VersionOrder.Instance).First() with { Feeds = [Name] })], cancel);

    public async Task<IReadOnlyList<string>> VersionsAsync(string id, bool prerelease, CancellationToken cancel) =>
        [.. (await PublishedAsync(id, prerelease, cancel)).Select(v => v.Version)];

    /// <summary>A package's versions, newest first, each published when its .nupkg file was last written, as NuGet dates a
    /// folder's packages.</summary>
    public Task<IReadOnlyList<(string Version, DateTimeOffset? Published)>> PublishedAsync(string id, bool prerelease, CancellationToken cancel) => BackgroundWork.Run(() =>
        (IReadOnlyList<(string Version, DateTimeOffset? Published)>)[.. Read(prerelease).Where(p => p.Package.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            .Select(p => (p.Package.Version, (DateTimeOffset?)p.Written))
            .DistinctBy(v => v.Version, StringComparer.OrdinalIgnoreCase).OrderByDescending(v => v.Version, VersionOrder.Instance)], cancel);

    public Task<PackageDetails?> DetailsAsync(string id, string version, CancellationToken cancel) =>
        BackgroundWork.Run(() => Found(id, version) is { } found ? PackageDetails.FromNuspec(found.Metadata) : null, cancel);

    public Task<IReadOnlyList<string>?> FilesAsync(string id, string version, CancellationToken cancel) => BackgroundWork.Run(() =>
    {
        if (Found(id, version) is not { } found)
        {
            return null;
        }
        try
        {
            using ZipEntries zip = ZipEntries.Open(found.File);
            return (IReadOnlyList<string>?)[.. zip.Entries.Select(e => e.Path)];
        }
        catch (Exception unread) when (unread is InvalidDataException or IOException)
        {
            return null;
        }
    }, cancel);

    /// <summary>A version's icon from its .nupkg. The file is the one the nuspec names in <see cref="PackageIconFiles.NamedBy"/>.</summary>
    public Task<byte[]?> IconAsync(string id, string version, CancellationToken cancel) => BackgroundWork.Run(() =>
    {
        if (Found(id, version) is not { } found || PackageIconFiles.NamedBy(found.Metadata) is not { } named)
        {
            return null;
        }
        try
        {
            using ZipEntries zip = ZipEntries.Open(found.File);
            return zip.Entry(named)?.Bytes(PackageIconFiles.Most);
        }
        catch (Exception unread) when (unread is InvalidDataException or IOException)
        {
            return null;
        }
    }, cancel);

    /// <summary>The package for an id and a version. The result is the nuspec metadata and the package file. Null when the folder has no such package.</summary>
    private (XElement Metadata, string File)? Found(string id, string version)
    {
        foreach ((XElement metadata, string file) in Nuspecs())
        {
            string Field(string field) => metadata.Elements().FirstOrDefault(e => e.Name.LocalName == field)?.Value ?? string.Empty;
            if (Field("id").Equals(id, StringComparison.OrdinalIgnoreCase) && VersionOrder.Instance.Compare(Field("version"), version) == 0)
            {
                return (metadata, file);
            }
        }
        return null;
    }

    /// <summary>Each package's nuspec metadata with its file, the flat layout's then NuGet's own (id/version/id.version.nupkg);
    /// a file that is no package passed over.</summary>
    private IEnumerable<(XElement Metadata, string File)> Nuspecs()
    {
        FeedUntrusted.Check(WaitsFor);
        if (!Directory.Exists(folder))
        {
            throw new FeedFolderGone(NuGetWords.NoFolder(Words.Verbatim(Name), Words.Verbatim(folder)));
        }
        IEnumerable<string> files = Directory.EnumerateFiles(folder, "*.nupkg")
            .Concat(Directory.EnumerateDirectories(folder).SelectMany(Directory.EnumerateDirectories).SelectMany(v => Directory.EnumerateFiles(v, "*.nupkg")));
        foreach (string file in files)
        {
            XElement? metadata = null;
            try
            {
                using ZipEntries zip = ZipEntries.Open(file);
                if (zip.Entries.FirstOrDefault(e => e.Path.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase) && !e.Path.Contains('/', StringComparison.Ordinal)) is { } spec)
                {
                    using Stream stream = spec.Open(ZipEntries.MostManifest);
                    metadata = XDocument.Load(stream).Root!.Elements().First(e => e.Name.LocalName == "metadata");
                }
            }
            catch (Exception error) when (error is InvalidDataException or IOException or System.Xml.XmlException or InvalidOperationException)
            {
                // A file that is not a package is passed over.
            }
            if (metadata is not null)
            {
                yield return (metadata, file);
            }
        }
    }

    /// <summary>Each package with when its file was last written.</summary>
    private IEnumerable<(PackageSummary Package, DateTimeOffset Written)> Read(bool prerelease)
    {
        foreach ((XElement metadata, string file) in Nuspecs())
        {
            string Field(string field) => metadata.Elements().FirstOrDefault(e => e.Name.LocalName == field)?.Value ?? string.Empty;
            PackageSummary package = new(Field("id"), Field("version"), Field("description"), Field("authors"), 0);
            if (prerelease || !VersionOrder.IsPrerelease(package.Version))
            {
                yield return (package, new DateTimeOffset(File.GetLastWriteTimeUtc(file), TimeSpan.Zero));
            }
        }
    }
}

/// <summary>The feed a configured source is: a folder (a path, or a file: URL), a v3 feed (protocolVersion 3, or a URL
/// ending in .json as NuGet decides), or a v2 feed.</summary>
public static class PackageFeeds
{
    public static IPackageFeed For(FeedSource source, HttpClient? http = null)
    {
        if (!source.IsHttp)
        {
            string path = Uri.TryCreate(source.Source, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.LocalPath : source.Source;
            return new FolderFeed(path, source.Name) { WaitsFor = source.WaitsFor };
        }
        FeedClient client = new(source.Name, new Uri(source.Source), http, source.Credentials, source.AllowInsecure, source.SkipCertificateCheck) { Withheld = source.Withheld, AccountFor = source.AccountFor, WaitsFor = source.WaitsFor };
        bool v3 = source.ProtocolVersion == 3 || new Uri(source.Source).AbsolutePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
        return v3 ? new V3Feed(client) : new V2Feed(client);
    }
}
