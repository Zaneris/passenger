using System.Globalization;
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

    /// <summary>A package's document from its registry, or why not: missing where the registry has no such package.</summary>
    public static async Task<(UnityPackageDocument? Document, Words? Why)> DocumentAsync(string registry, string name, CancellationToken cancel)
    {
        if (AddressOf(registry) is not { } address)
        {
            return (null, UnityPackagesWords.NotWebAddress(Words.Verbatim(registry)));
        }
        (byte[]? bytes, Words? why) = await OutboundHttp.ReadAsync(Http, new Uri(address, Uri.EscapeDataString(name)), MostDocumentBytes,
            UnityPackagesWords.PackageDocument(Words.Verbatim(name)), UnityPackagesWords.NotInRegistry(Words.Verbatim(name), Words.Verbatim(registry)), cancel).ConfigureAwait(false);
        return bytes is null ? (null, why) : UnityRegistryAnswers.Document(bytes) is { } document ? (document, null) : (null, UnityPackagesWords.UnreadAnswer(Words.Verbatim(registry)));
    }

    /// <summary>What a registry finds for some words: its search's answer (<c>/-/v1/search</c>), else, where it has none, the
    /// packages of its listing of every one (<c>/-/all</c>) the words find; or why not, a registry with neither saying so.</summary>
    public static async Task<(IReadOnlyList<UnityRegistryPackage> Found, Words? Why)> SearchAsync(string registry, string words, CancellationToken cancel)
    {
        if (AddressOf(registry) is not { } address)
        {
            return ([], UnityPackagesWords.NotWebAddress(Words.Verbatim(registry)));
        }
        Words none = UnityPackagesWords.NoSearch(Words.Verbatim(registry));
        Uri search = new(address, string.Create(CultureInfo.InvariantCulture, $"-/v1/search?text={Uri.EscapeDataString(words.Trim())}&size={SearchSize}"));
        (byte[]? bytes, Words? why) = await OutboundHttp.ReadAsync(Http, search, MostDocumentBytes, UnityPackagesWords.SearchAnswer(Words.Verbatim(registry)), none, cancel).ConfigureAwait(false);
        if (bytes is not null)
        {
            return (UnityRegistryAnswers.Search(bytes), null);
        }
        if (why != none)
        {
            return ([], why);
        }
        (bytes, why) = await OutboundHttp.ReadAsync(Http, new Uri(address, "-/all"), MostListingBytes, UnityPackagesWords.SearchAnswer(Words.Verbatim(registry)), none, cancel).ConfigureAwait(false);
        return bytes is null ? ([], why) : (UnityRegistryAnswers.All(bytes, words), null);
    }
}
