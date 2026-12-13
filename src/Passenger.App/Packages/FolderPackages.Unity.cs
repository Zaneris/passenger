using System.Collections.Concurrent;
using System.Text.Json;
using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>A Unity project's packages as its files say (<see cref="UnityPackageEntry.Of"/>): its manifest as read, or why
/// not, and the version of the editor it was last opened with, which a registry's version may need a newer one than.</summary>
public sealed record UnityListing(string Project, UnityManifest Manifest, IReadOnlyList<UnityPackageEntry> Packages, string? Editor, Words? Problem)
{
    /// <summary>How many packages the manifest names no more that Unity has yet to take out (<see cref="UnityPackageEntry.Dropped"/>).</summary>
    public int Dropped { get; init; }

    /// <summary>How many of the manifest's changes Unity has yet to resolve: packages added or moved, and those taken out.</summary>
    public int Unresolved => Packages.Count(p => p.Unresolved) + Dropped;

    /// <summary>The registries a package of the project may come from, each by the name the window gives it, said in the
    /// language in force whenever it is shown: Unity's own (or the manifest's), then each scoped one.</summary>
    public IReadOnlyList<(Words Name, string Url)> Registries =>
        [(Manifest.Registry is { Length: > 0 } own ? Words.Verbatim(own) : UnityPackagesWords.UnityRegistry, Manifest.Default),
            .. Manifest.Scoped.Select(r => (Words.Verbatim(r.Name), r.Url))];

    /// <summary>A registry's name as the window gives it, by its address; the address itself for one the manifest names not.</summary>
    public Words NameOf(string registry) => Registries.FirstOrDefault(r => UnityRegistries.Same(r.Url, registry)).Name ?? Words.Verbatim(registry);
}

/// <summary>A Unity project's packages: listed from its manifest, the lock file Unity wrote as it resolved it and the packages
/// embedded under its Packages folder, their versions from the registries the manifest names, and one added, moved or taken
/// out by its manifest's line alone, through the one way every package change goes, which Unity then resolves and fetches.
/// Nothing of it is read or asked while the folder is not trusted.</summary>
public sealed partial class FolderPackages
{
    /// <summary>The Unity project the folder is or lies in, whose packages the Unity Packages window lists and changes; null
    /// for none.</summary>
    public Func<string?> UnityProject { get; init; } = () => null;

    /// <summary>Each package's document as its registry last answered it, by registry and name, until listed afresh.</summary>
    private readonly ConcurrentDictionary<(string Registry, string Name), Task<(UnityPackageDocument? Document, Words? Why)>> unityDocuments = new();

    /// <summary>The project's packages as its files now say (<see cref="UnityPackageEntry.Of"/>), read off the window's
    /// thread, the registries' answers asked afresh from then on; null with no Unity project, or why not listed (the folder
    /// not trusted, its manifest missing or unread).</summary>
    public async Task<UnityListing?> UnityListedAsync()
    {
        if (UnityProject() is not { } project)
        {
            return null;
        }
        unityDocuments.Clear();
        if (Unread() is { } why)
        {
            return new UnityListing(project, UnityManifest.None, [], null, why);
        }
        return await BackgroundWork.Run(() => ListUnity(project));
    }

    private static UnityListing ListUnity(string project)
    {
        string manifestPath = UnityManifest.PathIn(project);
        string? text = ReadText(manifestPath);
        (UnityManifest manifest, Words? problem) = text is null ? (UnityManifest.None, UnityPackagesWords.NoManifest(Words.Verbatim(PathNames.Shown(manifestPath, project)))) : UnityManifest.Read(text);
        IReadOnlyDictionary<string, UnityLockedPackage> locked = ReadText(UnityManifest.LockIn(project)) is { } lockText ? UnityPackagesLock.Read(lockText) : new Dictionary<string, UnityLockedPackage>();
        IReadOnlyList<(string Name, string Version)> embedded = Embedded(project);
        return new UnityListing(project, manifest, UnityPackageEntry.Of(manifest, locked, embedded), Passenger.Workspace.UnityProject.EditorVersion(project), problem)
        {
            Dropped = UnityPackageEntry.Dropped(manifest, locked, embedded),
        };
    }

    /// <summary>The packages embedded in a project, each a folder of its own under Packages whose package.json names it,
    /// with the version it gives.</summary>
    private static IReadOnlyList<(string Name, string Version)> Embedded(string project)
    {
        List<(string, string)> found = [];
        try
        {
            foreach (string folder in Directory.EnumerateDirectories(Path.Combine(project, Passenger.Workspace.UnityProject.Packages)))
            {
                if (ReadText(Path.Combine(folder, UnityPackage.Manifest)) is { } text && UnityManifest.Parsed(text) is { } read)
                {
                    using JsonDocument document = read;
                    if (JsonMembers.Text(document.RootElement, "name") is { Length: > 0 } name)
                    {
                        found.Add((name, JsonMembers.Text(document.RootElement, "version") ?? string.Empty));
                    }
                }
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // A Packages folder that can't be listed embeds nothing the view can show.
        }
        return found;
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? FileText.Load(path)?.Text : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A package's document from the registry its name maps to, asked once a listing, or why not.</summary>
    public Task<(UnityPackageDocument? Document, Words? Why)> UnityDocumentAsync(UnityListing listing, string name, CancellationToken cancel)
    {
        string registry = listing.Manifest.RegistryOf(name);
        Task<(UnityPackageDocument?, Words?)> asked = unityDocuments.GetOrAdd((registry, name),
            key => UnityRegistries.DocumentAsync(listing.NameOf(key.Registry), key.Registry, key.Name, CancellationToken.None));
        return asked.WaitAsync(cancel);
    }

    /// <summary>What registries of a listing find for a query, each package once with the registry that has it: a registry's
    /// search where it offers one; where none, the package of the query's whole name from the registry its name maps to,
    /// at its newest version the project's editor takes, a name it lacks said as its want of a search is; and why a
    /// registry did not answer.</summary>
    public async Task<(IReadOnlyList<(UnityRegistryPackage Package, string Registry)> Found, IReadOnlyList<Words> Problems)> UnitySearchAsync(UnityListing listing,
        IReadOnlyList<(Words Name, string Url)> registries, string query, bool prerelease, CancellationToken cancel)
    {
        string asked = query.Trim();
        bool whole = asked.Contains('.', StringComparison.Ordinal) && !asked.Contains(' ', StringComparison.Ordinal);
        List<(UnityRegistryPackage, string)> found = [];
        List<Words> problems = [];
        foreach ((Words named, string url) in registries)
        {
            (IReadOnlyList<UnityRegistryPackage> packages, Words? why, bool searchless) = await UnityRegistries.SearchAsync(named, url, asked, cancel);
            if (searchless && whole && UnityRegistries.Same(listing.Manifest.RegistryOf(asked), url)
                && (await UnityDocumentAsync(listing, asked, cancel)).Document is { } document)
            {
                packages = [new UnityRegistryPackage(document.Name, document.NewestFor(listing.Editor, prerelease) ?? document.Latest ?? string.Empty, document.DisplayName, document.Description)];
                why = null;
            }
            if (why is not null)
            {
                problems.Add(why);
            }
            found.AddRange(packages.Where(p => !found.Any(f => f.Item1.Name == p.Name)).Select(p => (p, url)));
        }
        return (found, problems);
    }

    /// <summary>Sets packages' lines of a Unity project's manifest, each to what it gives (a version, a path, a Git address):
    /// a package added after the last where the manifest has none, moved there where it has, or for null taken out with its
    /// line. One change, written where the lines stand, one command of Undo and one set of Local History, which Unity resolves
    /// as its editor next refreshes; refused while the folder is not trusted.</summary>
    public async Task<PackageOutcome> UnitySetAsync(string project, IReadOnlyList<(string Name, string? Given)> lines, Words stage, Words named,
        CommandHistory.Recording? within = null)
    {
        string manifest = PathNames.Canonical(UnityManifest.PathIn(project));
        if (Unread() is { } why)
        {
            return new PackageOutcome(false, [], []) { Name = named, Refused = why, Manifest = manifest };
        }
        return await ChangeAsync(stage, named, [manifest], null, within, () => Task.FromResult(true), null, () => WriteManifestAsync(project, manifest, lines), null, manifest);
    }

    /// <summary>One package's line of a listed project's manifest set to <paramref name="given"/> (a version, a path, an
    /// address), or for null taken out (<see cref="UnitySetAsync(string, IReadOnlyList{ValueTuple{string, string}}, Words, Words, CommandHistory.Recording?)"/>),
    /// the change named for what it does: an add, a move or a removal.</summary>
    public Task<PackageOutcome> UnitySetAsync(UnityListing listing, string name, string? given)
    {
        Words package = Words.Verbatim(name);
        bool has = listing.Manifest.Dependencies.Any(d => d.Name == name);
        Words? at = given is null ? null : Words.Verbatim(given);
        return UnitySetAsync(listing.Project, [(name, given)],
            at is null ? UnityPackagesWords.Removing(package) : has ? UnityPackagesWords.Moving(package, at) : UnityPackagesWords.Adding(package, at),
            at is null ? UnityPackagesWords.RemoveNamed(package) : has ? UnityPackagesWords.MoveNamed(package, at) : UnityPackagesWords.AddNamed(package, at));
    }

    /// <summary>The manifest's lines of packages written, off the window's thread, its save waited for: null once written
    /// (or already as asked), else why not. The log says what Passenger wrote.</summary>
    private async Task<Words?> WriteManifestAsync(string project, string manifest, IReadOnlyList<(string Name, string? Given)> lines)
    {
        Line?.Invoke(this, UnityPackagesWords.PassengerWrites(Plural.Listed(Words.Names(lines.Select(l => l.Name))), Words.Verbatim(PathNames.Shown(manifest, project))));
        Words? refused = await BackgroundWork.Run(() =>
        {
            try
            {
                if (!File.Exists(manifest) || FileText.Load(manifest) is not { } had)
                {
                    return UnityPackagesWords.NoManifest(Words.Verbatim(PathNames.Shown(manifest, project)));
                }
                string text = had.Text;
                foreach ((string name, string? given) in lines)
                {
                    (string? set, Words? problem) = UnityManifest.With(text, name, given);
                    if (set is null)
                    {
                        return UnityPackagesWords.ManifestUnwritten(problem ?? Words.Verbatim(string.Empty));
                    }
                    text = set;
                }
                if (text != had.Text)
                {
                    FileText.SaveOver(manifest, had, text);
                }
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return UnityPackagesWords.ManifestUnwritten(SystemFailures.Of(error));
            }
        });
        if (refused is not null)
        {
            return refused;
        }
        return await EditorArea.LandedAsync([manifest], null) is [(string path, Exception unlanded), ..]
            ? PackagesWords.CouldNotWrite(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(unlanded))
            : null;
    }
}
