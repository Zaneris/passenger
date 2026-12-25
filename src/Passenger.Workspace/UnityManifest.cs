using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Where a Unity project's package comes from: a registry, the editor itself, a folder under the project's
/// Packages, a folder or tarball elsewhere, or a Git repository.</summary>
public enum UnityPackageSource
{
    Registry,
    Builtin,
    Embedded,
    Local,
    LocalTarball,
    Git,
}

/// <summary>A registry the manifest names for the packages its scopes match (<c>scopedRegistries</c>).</summary>
public sealed record UnityScopedRegistry(string Name, string Url, IReadOnlyList<string> Scopes)
{
    /// <summary>Its place among the manifest's registries as read; -1 for one not of a manifest's yet.</summary>
    public int At { get; init; } = -1;
}

/// <summary>A package the manifest's <c>dependencies</c> name, with what it gives for it: a version, a <c>file:</c> path
/// or a Git address.</summary>
public sealed record UnityDependency(string Name, string Given)
{
    public UnityPackageSource Source => UnityManifest.SourceOf(Given);
}

/// <summary>A Unity project's package manifest, Packages/manifest.json: the packages it depends on and the registries it
/// names, Unity's own for every package no scope matches. Changed only as text where its values stand (<see cref="With"/>),
/// which Unity resolves and fetches as its editor next refreshes.</summary>
public sealed record UnityManifest(IReadOnlyList<UnityDependency> Dependencies, IReadOnlyList<UnityScopedRegistry> Scoped, string? Registry)
{
    /// <summary>The manifest's file, under the project's Packages.</summary>
    public const string File = "manifest.json";

    /// <summary>The lock file Unity writes beside it as it resolves (<see cref="UnityPackagesLock"/>).</summary>
    public const string LockFile = "packages-lock.json";

    /// <summary>Unity's own registry, the one a manifest naming no other takes every package no scope matches from.</summary>
    public const string UnityRegistry = "https://packages.unity.com";

    public static UnityManifest None { get; } = new([], [], null);

    /// <summary>The member naming the scoped registries.</summary>
    private const string RegistriesMember = "scopedRegistries";

    /// <summary>The member naming the packages Unity keeps at the very version <c>dependencies</c> asks for, each of which is
    /// to be one of those or Unity resolves none of the manifest.</summary>
    public const string PinnedMember = "pinnedPackages";

    /// <summary>The member naming the packages whose tests the Test Framework loads.</summary>
    public const string TestablesMember = "testables";

    /// <summary>The packages kept at the very version asked for.</summary>
    public IReadOnlyList<string> Pinned { get; init; } = [];

    /// <summary>The packages whose tests are loaded, an embedded one's always.</summary>
    public IReadOnlyList<string> Testables { get; init; } = [];

    /// <summary>A project's manifest file.</summary>
    public static string PathIn(string project) => Path.Combine(project, UnityProject.Packages, File);

    /// <summary>A project's lock file.</summary>
    public static string LockIn(string project) => Path.Combine(project, UnityProject.Packages, LockFile);

    /// <summary>The registry every package no scope matches comes from: the manifest's own, else Unity's.</summary>
    public string Default => Registry is { Length: > 0 } named ? named : UnityRegistry;

    /// <summary>The manifest a text gives, or none with why where it does not read as JSON or its root is no object.</summary>
    public static (UnityManifest Manifest, Words? Problem) Read(string text)
    {
        if (Parsed(text) is not { } read)
        {
            return (None, JsonText.TryRead(text, out _, out Words? unread) ? JsonText.RootNotObject : JsonText.NotJson(unread));
        }
        using JsonDocument document = read;
        JsonElement root = document.RootElement;
        List<UnityDependency> dependencies = [.. JsonMembers.Properties(root, "dependencies")
            .Where(p => p.Value.ValueKind == JsonValueKind.String && p.Name.Length > 0)
            .Select(p => new UnityDependency(p.Name, p.Value.GetString() ?? string.Empty))];
        List<UnityScopedRegistry> scoped = [.. JsonMembers.Items(root, RegistriesMember)
            .Select((registry, at) => (Registry: registry, At: at))
            .Where(r => JsonMembers.Text(r.Registry, "url") is { Length: > 0 })
            .Select(r => new UnityScopedRegistry(JsonMembers.Text(r.Registry, "name") ?? JsonMembers.Text(r.Registry, "url")!, JsonMembers.Text(r.Registry, "url")!, JsonMembers.Texts(r.Registry, "scopes")) { At = r.At })];
        return (new UnityManifest(dependencies, scoped, JsonMembers.Text(root, "registry"))
        {
            Pinned = JsonMembers.Texts(root, PinnedMember),
            Testables = JsonMembers.Texts(root, TestablesMember),
        }, null);
    }

    /// <summary>A text's JSON document whose root is an object, read as Unity reads its manifest; null where it is not one.</summary>
    public static JsonDocument? Parsed(string text) => Parsed(Encoding.UTF8.GetBytes(text));

    /// <summary>A JSON document in UTF-8 whose root is an object, comments and trailing commas passed over; null where it is not one.</summary>
    public static JsonDocument? Parsed(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            JsonDocument document = JsonDocument.Parse(utf8, LenientJson.Document);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }
            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Where a dependency's value has its package come from: a <c>file:</c> path a folder or a tarball, a Git
    /// address, else a version of a registry's.</summary>
    public static UnityPackageSource SourceOf(string given)
    {
        string value = given.Trim();
        if (value.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return value.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
                ? UnityPackageSource.LocalTarball : UnityPackageSource.Local;
        }
        return IsGit(value) ? UnityPackageSource.Git : UnityPackageSource.Registry;
    }

    /// <summary>Whether a dependency's value is a Git repository's address, which no registry's version is: one with a
    /// scheme (<c>https://</c>, <c>ssh://</c>, <c>git+https://</c>, <c>git:</c>) or a host before a colon (<c>git@</c>).</summary>
    private static bool IsGit(string value) => value.Contains("://", StringComparison.Ordinal)
        || value.StartsWith("git@", StringComparison.OrdinalIgnoreCase) || value.StartsWith("git:", StringComparison.OrdinalIgnoreCase);

    /// <summary>The scoped registry a package comes from: the one whose scope is the closest match of its name, the name
    /// itself or a namespace it is in; null where none matches, so the default registry has it.</summary>
    public UnityScopedRegistry? ScopedOf(string name)
    {
        UnityScopedRegistry? closest = null;
        int longest = -1;
        foreach (UnityScopedRegistry registry in Scoped)
        {
            foreach (string scope in registry.Scopes)
            {
                bool matches = name.Equals(scope, StringComparison.Ordinal)
                    || (name.Length > scope.Length && name[scope.Length] == '.' && name.StartsWith(scope, StringComparison.Ordinal));
                if (matches && scope.Length > longest)
                {
                    (closest, longest) = (registry, scope.Length);
                }
            }
        }
        return closest;
    }

    /// <summary>The address of the registry a package comes from (<see cref="ScopedOf"/>, else <see cref="Default"/>).</summary>
    public string RegistryOf(string name) => ScopedOf(name)?.Url ?? Default;

    /// <summary>The manifest's text with a package's dependency set to <paramref name="given"/> (a version, a path, an
    /// address), added after its last where it has none, or taken out with its line for null, its name in the pinned and the
    /// testable packages with it; every other character as it was. Null with why where the text does not read as JSON or its
    /// root or its dependencies are no object.</summary>
    public static (string? Text, Words? Problem) With(string text, string name, string? given)
    {
        (string? set, Words? problem) = JsonText.SetMember(text, ["dependencies", name], given is null ? null : JsonValue.Create(given));
        if (set is null || given is not null)
        {
            return (set, problem);
        }
        foreach (string member in (string[])[PinnedMember, TestablesMember])
        {
            set = WithListed(set, member, name, false).Text ?? set;
        }
        return (set, null);
    }

    /// <summary>The manifest's text with a package named by <see cref="PinnedMember"/> or <see cref="TestablesMember"/>, or no
    /// more; every other character as it was. Null with why where the text does not read as JSON or the member is no list.</summary>
    public static (string? Text, Words? Problem) WithListed(string text, string member, string name, bool listed)
    {
        if (!listed)
        {
            return JsonText.ChangeItems(text, [member], item => item is JsonValue value && value.TryGetValue(out string? named) && named == name ? null : item);
        }
        using JsonDocument? read = Parsed(text);
        return JsonMembers.Texts(read?.RootElement, member).Contains(name, StringComparer.Ordinal) ? (text, null) : JsonText.AddToArray(text, [member], JsonValue.Create(name)!);
    }

    /// <summary>The manifest's text with the scoped registry at <paramref name="at"/> as <paramref name="now"/> has it, taken
    /// out for null, or for no place one added after the last; what else a registry of the file's holds, and every other
    /// registry, as it was. Null with why where the text does not read as JSON or its registries are no list.</summary>
    public static (string? Text, Words? Problem) WithRegistry(string text, int? at, UnityScopedRegistry? now)
    {
        if (Parsed(text) is not { } read)
        {
            return (null, Read(text).Problem);
        }
        using JsonDocument document = read;
        List<(int Read, JsonObject Value)> registries = [];
        try
        {
            foreach ((int place, JsonElement had) in JsonMembers.Items(document.RootElement, RegistriesMember).Index())
            {
                if (had.ValueKind == JsonValueKind.Object && Object(had.GetRawText()) is { } registry && (place != at || now is not null))
                {
                    registries.Add((place, place == at ? Written(registry, now!) : registry));
                }
            }
            if (at is null && now is not null)
            {
                registries.Add((-1, Written([], now)));
            }
            return JsonText.ItemsInPlace(text, [RegistriesMember], registries, item => item.StartsWith('{'), (item, value) => JsonNode.DeepEquals(Object(item), value));
        }
        catch (ArgumentException)
        {
            // A registry naming a member twice, which no one reading of keeps.
            return (null, JsonText.MemberNotList(Words.Verbatim(RegistriesMember)));
        }

        static JsonObject? Object(string item) => JsonNode.Parse(item, documentOptions: LenientJson.Document) as JsonObject;

        static JsonObject Written(JsonObject registry, UnityScopedRegistry now)
        {
            registry["name"] = now.Name;
            registry["url"] = now.Url;
            registry["scopes"] = new JsonArray([.. now.Scopes.Select(scope => (JsonNode)JsonValue.Create(scope)!)]);
            return registry;
        }
    }
}

/// <summary>A package as a Unity project's lock file says Unity resolved it: its version (a path or address for one of
/// those), how deep among the dependencies it lies (0 for one the manifest names), where it came from, the packages it
/// depends on with their versions, and its registry's address for one from a registry.</summary>
public sealed record UnityLockedPackage(string Name, string Version, int Depth, UnityPackageSource? Source, IReadOnlyDictionary<string, string> Dependencies, string? Url);

/// <summary>A Unity project's lock file, Packages/packages-lock.json, which Unity writes as it resolves the manifest and
/// never takes a change of by hand: read only.</summary>
public static class UnityPackagesLock
{
    /// <summary>The packages a lock file's text says Unity resolved, by name; none where it does not read.</summary>
    public static IReadOnlyDictionary<string, UnityLockedPackage> Read(string text)
    {
        Dictionary<string, UnityLockedPackage> locked = new(StringComparer.Ordinal);
        if (UnityManifest.Parsed(text) is not { } read)
        {
            return locked;
        }
        using JsonDocument document = read;
        foreach (JsonProperty package in JsonMembers.Properties(document.RootElement, "dependencies"))
        {
            if (package.Value.ValueKind != JsonValueKind.Object || package.Name.Length == 0)
            {
                continue;
            }
            Dictionary<string, string> dependencies = new(StringComparer.Ordinal);
            foreach (JsonProperty dependency in JsonMembers.Properties(package.Value, "dependencies"))
            {
                if (dependency.Value.ValueKind == JsonValueKind.String)
                {
                    dependencies[dependency.Name] = dependency.Value.GetString() ?? string.Empty;
                }
            }
            locked[package.Name] = new UnityLockedPackage(package.Name, JsonMembers.Text(package.Value, "version") ?? string.Empty,
                JsonMembers.Number(package.Value, "depth") ?? 0, SourceNamed(JsonMembers.Text(package.Value, "source")), dependencies, JsonMembers.Text(package.Value, "url"));
        }
        return locked;
    }

    /// <summary>A source as the lock file names it; null for one it names otherwise.</summary>
    private static UnityPackageSource? SourceNamed(string? source) => source switch
    {
        "registry" => UnityPackageSource.Registry,
        "builtin" => UnityPackageSource.Builtin,
        "embedded" => UnityPackageSource.Embedded,
        "local" => UnityPackageSource.Local,
        "local-tarball" => UnityPackageSource.LocalTarball,
        "git" => UnityPackageSource.Git,
        _ => null,
    };
}

/// <summary>A package of a Unity project as its packages view lists it: its version (what the manifest asks for, else as
/// resolved), where it comes from, what the manifest gives for it (null for one only others bring in, or one embedded), the
/// packages that bring it in where the manifest names none of it, those it depends on, and the version the lock file says
/// Unity last resolved it at (null where it has not).</summary>
public sealed record UnityPackageEntry(string Name, string Version, UnityPackageSource Source, string? Given, IReadOnlyList<string> BroughtBy,
    IReadOnlyDictionary<string, string> Dependencies)
{
    /// <summary>The version the lock file says Unity last resolved it at, which may lie above what the manifest asks for
    /// (another package needing more); null where Unity has not resolved it.</summary>
    public string? Resolved { get; init; }

    /// <summary>Whether Unity has yet to resolve what the manifest asks for: a package the lock file lacks, or holds lower
    /// than asked or from another source, until Unity resolves the manifest again.</summary>
    public bool Unresolved { get; init; }

    /// <summary>Whether the manifest names it, so a change of its line moves it.</summary>
    public bool Direct => Given is not null;

    /// <summary>Whether it comes only through others the project has.</summary>
    public bool Transitive => Given is null && Source != UnityPackageSource.Embedded;

    /// <summary>Whether its version is a version, where a Git address or a <c>file:</c> path is none.</summary>
    public bool Versioned => Source is not (UnityPackageSource.Git or UnityPackageSource.Local or UnityPackageSource.LocalTarball);

    /// <summary>Its listing of a project, what the manifest now asks for: each package it names (at the version it asks
    /// for, said unresolved until the lock file holds it so), each the lock file says those bring in, and each embedded
    /// package found under Packages, by name; an embedded package is the project's own however the manifest names it, and
    /// one the lock file holds that nothing the manifest names brings in any more is listed no more.</summary>
    public static IReadOnlyList<UnityPackageEntry> Of(UnityManifest manifest, IReadOnlyDictionary<string, UnityLockedPackage> locked,
        IReadOnlyList<(string Name, string Version)> embedded)
    {
        Dictionary<string, UnityPackageEntry> listed = new(StringComparer.Ordinal);
        foreach (UnityDependency dependency in manifest.Dependencies)
        {
            UnityLockedPackage? at = locked.GetValueOrDefault(dependency.Name);
            bool unresolved = UnresolvedAt(dependency, at);
            listed[dependency.Name] = new UnityPackageEntry(dependency.Name, dependency.Source == UnityPackageSource.Registry || at is null ? dependency.Given : at.Version,
                !unresolved && at?.Source is { } source ? source : dependency.Source, dependency.Given, [], !unresolved && at is not null ? at.Dependencies : new Dictionary<string, string>())
            {
                Resolved = at?.Version,
                Unresolved = unresolved,
            };
        }
        HashSet<string> reached = Reached(listed.Keys.Concat(embedded.Select(e => e.Name)), locked);
        foreach (UnityLockedPackage package in locked.Values.Where(p => !listed.ContainsKey(p.Name) && reached.Contains(p.Name)))
        {
            string[] by = [.. locked.Values.Where(p => reached.Contains(p.Name) && p.Dependencies.ContainsKey(package.Name)).Select(p => p.Name).Order(StringComparer.Ordinal)];
            listed[package.Name] = new UnityPackageEntry(package.Name, package.Version, package.Source ?? UnityPackageSource.Registry, null, by, package.Dependencies)
            {
                Resolved = package.Version,
            };
        }
        foreach ((string name, string version) in embedded)
        {
            listed[name] = listed.TryGetValue(name, out UnityPackageEntry? found)
                ? found with { Source = UnityPackageSource.Embedded, Version = version.Length > 0 ? version : found.Version, Given = null, BroughtBy = [], Unresolved = false }
                : new UnityPackageEntry(name, version, UnityPackageSource.Embedded, null, [], new Dictionary<string, string>());
        }
        return [.. listed.Values.OrderBy(p => p.Name, StringComparer.Ordinal)];
    }

    /// <summary>How many of the packages the lock file says Unity resolved for the manifest's own the manifest names no more,
    /// which Unity has yet to take out, embedded packages aside.</summary>
    public static int Dropped(UnityManifest manifest, IReadOnlyDictionary<string, UnityLockedPackage> locked, IReadOnlyList<(string Name, string Version)> embedded) =>
        locked.Values.Count(p => p.Depth == 0 && p.Source != UnityPackageSource.Embedded && !manifest.Dependencies.Any(d => d.Name == p.Name)
            && !embedded.Any(e => e.Name == p.Name));

    /// <summary>Whether the lock file does not yet hold what the manifest asks of a package: none of it, a version below one
    /// asked of a registry, or another address or path.</summary>
    private static bool UnresolvedAt(UnityDependency dependency, UnityLockedPackage? at) => at is null
        || (dependency.Source == UnityPackageSource.Registry
            ? at.Source is not (UnityPackageSource.Registry or UnityPackageSource.Builtin or null) || VersionOrder.Instance.Compare(at.Version, dependency.Given) < 0
            : at.Version != dependency.Given);

    /// <summary>The packages the lock file says <paramref name="first"/> bring in, they among them, each once.</summary>
    private static HashSet<string> Reached(IEnumerable<string> first, IReadOnlyDictionary<string, UnityLockedPackage> locked)
    {
        HashSet<string> reached = new(StringComparer.Ordinal);
        Queue<string> next = new(first);
        while (next.TryDequeue(out string? name))
        {
            if (reached.Add(name) && locked.TryGetValue(name, out UnityLockedPackage? package))
            {
                foreach (string dependency in package.Dependencies.Keys)
                {
                    next.Enqueue(dependency);
                }
            }
        }
        return reached;
    }
}
