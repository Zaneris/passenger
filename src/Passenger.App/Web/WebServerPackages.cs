using Passenger.App.Updates;
using Passenger.Core;

namespace Passenger.App.Web;

/// <summary>The web language servers' npm packages: carried under <c>web/</c> as one archive of their node_modules (its
/// thousands of files would make every download slow to unpack) with the SHA-256 its build wrote beside it, and unpacked
/// into the state's cache the first time a server is wanted, once a version (<see cref="ReleaseAssets.CarriedAsync"/>):
/// checked against that hash, made whole through a temporary folder renamed into place, held while this Passenger runs and
/// removed once no Passenger of its version does. Every server starts from the copy there (<see cref="Modules"/>), which
/// no edit changes (<see cref="Holds"/>). The unpack is one for the process however many windows ask, run on the thread
/// pool to its end even where its asker stops waiting. Any thread.</summary>
public static class WebServerPackages
{
    /// <summary>The archive's name under <c>web/</c>, its SHA-256 beside it with <c>.sha256</c> added; the build's
    /// <c>WebServersArchive</c>.</summary>
    public const string Archive = "node_modules.tar.gz";

    /// <summary>The variable naming, by its full path, the folder the packages are unpacked into in place of the state's
    /// cache: a test run's one copy for every Passenger it starts.</summary>
    [IdentifierHome]
    public const string CacheVariable = "PASSENGER_WEB_SERVERS";

    /// <summary>A file the archive holds, which a copy unpacked whole has.</summary>
    private static readonly string Marker = Path.Combine("node_modules", "typescript-language-server", "package.json");

    /// <summary>The unpack under way, or done while its copy stands, by cache. Unheld: every window's servers ask it, and a
    /// window's thread may never run again to take its end; each server's start holds the quiet while it waits.</summary>
    private static readonly SharedWork<string, string> Unpacking =
        new(unpacked => unpacked.IsCompletedSuccessfully && File.Exists(Path.Combine(unpacked.Result, Marker)), PathNames.Comparer, unheld: true);

    /// <summary>The archive's SHA-256, read from beside it once; null where the app has none.</summary>
    private static readonly Lazy<string?> Hash = new(() => ReleaseAssets.CarriedHash(Carried));

    /// <summary>A cache a test gives in place of <see cref="Cache"/>, null for none.</summary>
    private static string? given;

    /// <summary>The cache last asked for, and its canonical path.</summary>
    private static CanonicalCache? canonical;

    private sealed record CanonicalCache(string Cache, string Canonical);

    /// <summary>The archive, carried beside the app.</summary>
    public static string Carried => Path.Combine(WebLanguages.Carried, Archive);

    /// <summary>The folder the packages are unpacked into, a version's folder each: the one <see cref="Named"/>, else the
    /// state's cache's <c>web/</c>.</summary>
    public static string Cache => given ?? Named ?? State.StateStore.Cache("web");

    /// <summary>The folder <see cref="CacheVariable"/> names, null where it names none; a value that is no full path is
    /// fatal as Passenger starts, as a malformed flag is.</summary>
    [VerbatimWords("a stand-in variable's value refused as Passenger starts, read in English by the developer or test run that set it")]
    public static string? Named => Environment.GetEnvironmentVariable(CacheVariable) switch
    {
        null or "" => null,
        { } named when Path.IsPathFullyQualified(named) => named,
        { } other => throw new FormatException($"{CacheVariable} is \"{other}\": it names a folder by its full path, or is unset"),
    };

    /// <summary>The packages' node_modules as they are unpacked, by its canonical path: there once <see cref="ReadyAsync"/>
    /// has ended.</summary>
    public static string Modules => Path.Combine(Folder, "node_modules");

    /// <summary>Whether the packages are there unpacked as the disk says now, a look quick enough for any thread; a server
    /// waits for <see cref="ReadyAsync"/> all the same, which holds them for this Passenger.</summary>
    public static bool Unpacked => File.Exists(Path.Combine(Folder, Marker));

    /// <summary>The folder this build's archive is unpacked into.</summary>
    private static string Folder => ReleaseAssets.FolderOf(Canonical(), Hash.Value is { } hash ? ReleaseAssets.CarriedName(hash) : "none");

    /// <summary>Whether a file (a canonical path) is in a copy the servers run from, which no edit may change.</summary>
    public static bool Holds(string path) => PathNames.IsUnder(path, Canonical());

    /// <summary><see cref="Cache"/> as the disk names it, as the servers name their files.</summary>
    private static string Canonical()
    {
        string cache = Cache;
        return canonical is { } known && known.Cache == cache ? known.Canonical : (canonical = new CanonicalCache(cache, PathNames.Canonical(cache))).Canonical;
    }

    /// <summary>Ends once the packages are unpacked (<see cref="Modules"/>), unpacking them now where they are not, at once
    /// where this process knows they are; throws <see cref="ReleaseAssetException"/> saying why they cannot be.
    /// <paramref name="cancel"/> ends the wait alone.</summary>
    public static Task ReadyAsync(CancellationToken cancel)
    {
        string cache = Canonical();
        return Unpacking.Take(cache, () => ReleaseAssets.CarriedAsync(Carried, cache, Marker, WebWords.TheServers, CancellationToken.None)).WaitAsync(cancel);
    }

    /// <summary>Unpacks into <paramref name="cache"/> in place of <see cref="Cache"/> until disposed, this process's copy
    /// forgotten as it begins and ends, so the next server finds the copy on disk again: a test's.</summary>
    public static IDisposable Give(string cache)
    {
        given = cache;
        Unpacking.Forget();
        return new Given();
    }

    private sealed class Given : IDisposable
    {
        public void Dispose()
        {
            given = null;
            Unpacking.Forget();
        }
    }
}
