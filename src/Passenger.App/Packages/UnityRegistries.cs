using System.Globalization;
using System.Net;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>The registries a Unity project's manifest names, Unity's own among them, asked through the npm protocol Unity's
/// Package Manager reads them with, over <see cref="OutboundHttp"/>: a package's document for its versions, a search where
/// the registry offers one. Their answers are read as data (<see cref="UnityRegistryAnswers"/>); Passenger never fetches a
/// package itself. Unity's own is asked at <see cref="Variable"/>'s address where one is named. Called on any thread.</summary>
public static class UnityRegistries
{
    /// <summary>The variable naming the address Unity's own registry is asked at instead (a stand-in's).</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_UNITY_REGISTRY";

    /// <summary>How many packages a search asks for.</summary>
    private const int SearchSize = 50;

    private const long MostDocumentBytes = 16 * 1024 * 1024;

    /// <summary>The most a listing of every package a registry has is read to.</summary>
    private const long MostListingBytes = 64 * 1024 * 1024;

    private static readonly HttpClient Http = OutboundHttp.Client(TimeSpan.FromSeconds(30), MostListingBytes);

    /// <summary>Unity's own registry's stand-in where <see cref="Variable"/> names one (<see cref="EnvironmentValues.Address(string, string)"/>), else null.</summary>
    public static Uri? StandIn => EnvironmentValues.Address(Variable, "Unity's registry is asked at instead");

    /// <summary>Where a registry the manifest names is asked: Unity's own at its stand-in's address where one is named; null
    /// for an address that is no web address (http or https), which is never asked.</summary>
    public static Uri? AddressOf(string registry)
    {
        string asked = StandIn is { } standIn && Same(registry, UnityManifest.UnityRegistry) ? standIn.ToString() : registry;
        return Uri.TryCreate(asked.TrimEnd('/') + "/", UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
            ? address : null;
    }

    /// <summary>Whether two registry addresses are one, a trailing slash or letter case aside.</summary>
    public static bool Same(string one, string other) => one.TrimEnd('/').Equals(other.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>What a registry answers at a path below its address, asked with the login Unity keeps for it where there is one
    /// (<see cref="UnityLogins"/>), which a redirect elsewhere never takes along, as .NET sends none past the first server;
    /// or why not, that it wants a login or refused the one held among it.</summary>
    private static async Task<(byte[]? Bytes, Words? Why)> AskAsync(Words shown, Uri registry, string path, long most, Words named, Words missing, UnityLogins logins, CancellationToken cancel)
    {
        using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, new Uri(registry, path));
        bool given = logins.Give(request, registry);
        OutboundAnswer answer = await OutboundHttp.AskAsync(Http, request, most, named, missing, cancel).ConfigureAwait(false);
        if (answer.Status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden))
        {
            return (answer.Bytes, answer.Why);
        }
        Words file = Words.Verbatim(RecentRow.Home(logins.File));
        return (null, given ? UnityPackagesWords.LoginRefused(shown, file) : UnityPackagesWords.LoginWanted(shown, file));
    }

    /// <summary>A package's document from its registry (<paramref name="shown"/>, as the window names it), or why not:
    /// missing where the registry has no such package.</summary>
    public static async Task<(UnityPackageDocument? Document, Words? Why)> DocumentAsync(Words shown, string registry, string name, UnityLogins logins, CancellationToken cancel)
    {
        if (AddressOf(registry) is not { } address)
        {
            return (null, UnityPackagesWords.NotWebAddress(shown));
        }
        Words missing = UnityPackagesWords.NotInRegistry(Words.Verbatim(name), shown);
        (byte[]? bytes, Words? why) = await AskAsync(shown, address, Uri.EscapeDataString(name), MostDocumentBytes,
            UnityPackagesWords.PackageDocument(Words.Verbatim(name)), missing, logins, cancel).ConfigureAwait(false);
        return bytes is null ? (null, Unanswered(shown, why, missing))
            : UnityRegistryAnswers.Document(bytes) is { } document ? (document, null) : (null, UnityPackagesWords.UnreadAnswer(shown));
    }

    /// <summary>What a registry (<paramref name="shown"/>, as the window names it) finds for some words: its search's answer
    /// (<c>/-/v1/search</c>), else, where it has none, the packages of its listing of every one (<c>/-/all</c>) the words
    /// find; or why not, and whether that is that it offers neither search.</summary>
    public static async Task<(IReadOnlyList<UnityRegistryPackage> Found, Words? Why, bool Searchless)> SearchAsync(Words shown, string registry, string words,
        UnityLogins logins, CancellationToken cancel)
    {
        if (AddressOf(registry) is not { } address)
        {
            return ([], UnityPackagesWords.NotWebAddress(shown), false);
        }
        Words none = UnityPackagesWords.NoSearch(shown);
        string search = string.Create(CultureInfo.InvariantCulture, $"-/v1/search?text={Uri.EscapeDataString(words.Trim())}&size={SearchSize}");
        (byte[]? bytes, Words? why) = await AskAsync(shown, address, search, MostDocumentBytes, UnityPackagesWords.SearchAnswer(shown), none, logins, cancel).ConfigureAwait(false);
        if (bytes is not null)
        {
            return (UnityRegistryAnswers.Search(bytes), null, false);
        }
        if (why != none)
        {
            return ([], Unanswered(shown, why, none), false);
        }
        (bytes, why) = await AskAsync(shown, address, "-/all", MostListingBytes, UnityPackagesWords.SearchAnswer(shown), none, logins, cancel).ConfigureAwait(false);
        return bytes is null ? ([], Unanswered(shown, why, none), why == none) : (UnityRegistryAnswers.All(bytes, words), null, false);
    }

    /// <summary>Why a registry gave no answer, in its name: its own word where it answered so (<paramref name="answered"/>),
    /// else what kept an answer from coming.</summary>
    private static Words? Unanswered(Words registry, Words? why, Words answered) =>
        why is null || why == answered ? why : UnityPackagesWords.RegistryUnanswered(registry, why);
}
