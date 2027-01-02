using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NuGet.Common;
using NuGet.Configuration;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>Where a nuget.config file stands in NuGet's order: the solution's folder, a folder above it, the user's own,
/// or the machine's, which is never written.</summary>
public enum ConfigPlace
{
    Solution,
    Folder,
    User,
    Machine,
}

/// <summary>A user name and password for a feed, held in memory only and written nowhere but the nuget.config a person
/// saves them to, with the ways of signing in they are for (<c>ValidAuthenticationTypes</c>; every way where the file says
/// none). Its text names the user and never the password, so a log line or a record printed leaks nothing.</summary>
public sealed class FeedCredentials(string username, string password, IEnumerable<string>? ways = null)
{
    private readonly HashSet<string> only = new(ways ?? [], StringComparer.OrdinalIgnoreCase);

    public string Username { get; } = username;

    public string Password { get; } = password;

    /// <summary>Whether they are given for a way of signing in, as HTTP names it (Basic, Negotiate, NTLM).</summary>
    public bool For(string way) => only.Count == 0 || only.Contains(way);

    /// <summary>Who they sign in as, the password by its SHA-256 alone: alike for the same user and password whichever read
    /// of the files or provider gave them, so a feed's refusal of them holds until either changes (<see cref="FeedSignIns"/>).</summary>
    internal string Who { get; } = $"{username}\n{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)))}";

    /// <summary>The account they name, for a feed that takes one (Negotiate, NTLM): a domain before a '\' apart.</summary>
    public NetworkCredential Account() => Username.IndexOf('\\') is > 0 and int domain
        ? new NetworkCredential(Username[(domain + 1)..], Password, Username[..domain]) : new NetworkCredential(Username, Password);

    /// <summary>The value of an HTTP Basic Authorization header.</summary>
    public string Basic() => Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Username}:{Password}"));

    public override string ToString() => $"credentials of {Username}";
}

/// <summary>A feed as one nuget.config names it in its packageSources: its key and value as written, whether the file
/// disables it, whether the file holds credentials for it (and whose), and its insecure-connection switch.</summary>
public sealed record ConfigFeed(string Name, string Value, bool DisabledHere, string? Username, bool HasPassword, bool AllowInsecure);

/// <summary>A nuget.config in effect for the folder, as the Sources tab lists it: its feeds, the feeds it disables
/// (its own or another file's), whether it clears the feeds of the files after it, and its globalPackagesFolder and
/// repositoryPath; or why it does not read.</summary>
public sealed record ConfigFile(string Path, ConfigPlace Place, IReadOnlyList<ConfigFeed> Feeds, IReadOnlyList<string> DisabledNames, bool Clears,
    string? GlobalPackagesFolder, string? RepositoryPath, string? Problem)
{
    public bool ReadOnly => Place == ConfigPlace.Machine;

    /// <summary>The feeds whose credentials the file holds, by name, whether its packageSources name them or not.</summary>
    public IReadOnlyList<string> Credentialed { get; init; } = [];

    public bool Disables(string feed) => DisabledNames.Contains(feed, StringComparer.OrdinalIgnoreCase);

    /// <summary>The URL the file gives a feed of that name, or null where its packageSources name none.</summary>
    public string? ValueOf(string feed) => Feeds.FirstOrDefault(f => NuGetConfigNames.SameKey(f.Name, feed))?.Value;
}

/// <summary>A feed in effect, as NuGet's own reading of the files gives it: its name, where it is (a local folder made
/// absolute, or a URL), whether it is enabled, the file that names it, and its credentials from packageSourceCredentials
/// or a NuGetPackageSourceCredentials_ variable.</summary>
public sealed record FeedSource(string Name, string Source, bool Enabled, string? DefinedIn, int ProtocolVersion, bool AllowInsecure, bool SkipCertificateCheck, FeedCredentials? Credentials)
{
    /// <summary>How long after a version is published the feed lets it be chosen for the person (nuget.config's
    /// <c>minPublishAgeHours</c>); none by default.</summary>
    public TimeSpan MinPublishAge { get; init; }

    public bool IsHttp => Source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || Source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Why the credentials NuGet gives the feed by its name are not sent to it (<see cref="FeedCredentialHosts"/>);
    /// null where they are, or there are none.</summary>
    public Words? Withheld { get; init; }

    /// <summary>The folder asking, whose trust lets the person's own account sign in to the feed (<see cref="FeedClient"/>); null
    /// where a nuget.config or a variable gives credentials for it, read or not, as the account is never sent in their place.</summary>
    public string? AccountFor { get; init; }

    /// <summary>The folder whose trust the feed waits for, as only a nuget.config of the folder's names its address; null where the
    /// person's own configuration does.</summary>
    public string? WaitsFor { get; init; }

    /// <summary>Whether it is asked nothing now, its folder not being trusted.</summary>
    public bool Waits => WaitsFor is { } folder && !WorkspaceTrust.Trusts(folder);
}

/// <summary>Where a feed's credentials go: only to the host they were stored for, matched by the feed's URL, never by its
/// name alone, so a nuget.config nearer the folder (a repository's) naming a feed of the person's at another server never
/// takes the credentials the person keeps for it. A credential's URL is the one the file holding it gives the feed, else one
/// a file after it in NuGet's order gives it; credentials from NuGet's environment variable take the URL the person's own
/// files (the user's, the machine's) give it. Pure.</summary>
internal static class FeedCredentialHosts
{
    /// <summary>The variable before a feed's name that gives NuGet its credentials.</summary>
    public const string Variable = "NuGetPackageSourceCredentials_";

    /// <summary>Why a feed at <paramref name="source"/> is not sent the credentials NuGet gives it by its name, from the
    /// environment where <paramref name="fromEnvironment"/>, else from the first of <paramref name="files"/> (NuGet's order)
    /// holding them; null where they go to it.</summary>
    public static Words? Withholds(string feed, string source, IReadOnlyList<ConfigFile> files, bool fromEnvironment)
    {
        int holding = fromEnvironment ? -1 : IndexOf(files, f => f.Credentialed.Any(name => NuGetConfigNames.SameKey(name, feed)));
        Words holder = fromEnvironment ? NuGetWords.VariableHolds(Words.Verbatim(Variable + feed)) : holding < 0 ? NuGetWords.NoNuGetConfig : Words.Verbatim(files[holding].Path);
        IEnumerable<ConfigFile> scope = fromEnvironment ? files.Where(f => f.Place is ConfigPlace.User or ConfigPlace.Machine)
            : holding < 0 ? [] : files.Skip(holding);
        string? stored = scope.Select(f => f.ValueOf(feed)).FirstOrDefault(value => value is not null);
        if (stored is null)
        {
            return NuGetWords.CredentialsForNoUrl(Words.Verbatim(feed), holder, fromEnvironment ? "person" : "file");
        }
        return Origin(stored) is { } kept && Origin(source) is { } asked && kept.Equals(asked, StringComparison.OrdinalIgnoreCase) ? null
            : NuGetWords.CredentialsForAnother(Words.Verbatim(feed), holder, Words.Verbatim(Origin(stored) ?? stored), Words.Verbatim(Origin(source) ?? source));
    }

    /// <summary>A URL's scheme and host (with its port), or null for one that is no absolute URL.</summary>
    private static string? Origin(string url) => Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ? uri.GetLeftPart(UriPartial.Authority) : null;

    private static int IndexOf(IReadOnlyList<ConfigFile> files, Func<ConfigFile, bool> holds)
    {
        for (int at = 0; at < files.Count; at++)
        {
            if (holds(files[at]))
            {
                return at;
            }
        }
        return -1;
    }
}

/// <summary>The package sources a folder's restore uses, read through NuGet's own configuration, with its
/// packageSourceMapping. Read off the window's thread; a snapshot, read again after any change.</summary>
public sealed class PackageSourceSet
{
    private readonly PackageSourceMapping? mapping;

    /// <summary>The packages no feed's minimum publish age holds back, as the files' <c>minPublishAgeExceptions</c> name them.</summary>
    private readonly MinPublishAgeExceptions? exceptions;

    private PackageSourceSet(string root, IReadOnlyList<ConfigFile> files, IReadOnlyList<FeedSource> feeds, PackageSourceMapping? mapping,
        IReadOnlyList<(string Feed, IReadOnlyList<string> Patterns)> patterns, string? problem, IReadOnlyList<FeedSource>? audits = null,
        MinPublishAgeExceptions? exceptions = null)
    {
        this.exceptions = exceptions;
        Root = root;
        Files = files;
        Feeds = feeds;
        AuditSources = audits ?? [];
        this.mapping = mapping;
        MappingPatterns = mapping?.IsEnabled == true ? patterns : [];
        Problem = problem;
    }

    /// <summary>Before anything is read: no files and no feeds.</summary>
    public static PackageSourceSet None { get; } = new(string.Empty, [], [], null, [], null);

    /// <summary>The folder the files were looked for from.</summary>
    public string Root { get; }

    /// <summary>The files in effect, NuGet's order: the folder's first, the machine's last.</summary>
    public IReadOnlyList<ConfigFile> Files { get; }

    /// <summary>Every feed in effect, enabled or not, in the order NuGet takes them.</summary>
    public IReadOnlyList<FeedSource> Feeds { get; }

    public IEnumerable<FeedSource> Enabled => Feeds.Where(f => f.Enabled);

    /// <summary>The feeds the files' auditSources name, asked for known vulnerabilities in place of the package sources;
    /// none when no file names any.</summary>
    public IReadOnlyList<FeedSource> AuditSources { get; }

    /// <summary>Where vulnerable packages are learnt of: the audit sources, else every enabled package source.</summary>
    public IReadOnlyList<FeedSource> Audited => AuditSources.Count > 0 ? AuditSources : [.. Enabled];

    /// <summary>Why the files could not be read as a whole, or null.</summary>
    public string? Problem { get; }

    /// <summary>Whether a packageSourceMapping names the feeds each package may come from.</summary>
    public bool Mapped => mapping?.IsEnabled == true;

    /// <summary>The mapping's patterns by feed, as the files give them.</summary>
    public IReadOnlyList<(string Feed, IReadOnlyList<string> Patterns)> MappingPatterns { get; }

    /// <summary>Whether a package may come from a feed: always without a mapping, else when a pattern of that feed's is
    /// the package's longest match, as restore decides.</summary>
    public bool Allows(string feed, string id) =>
        mapping?.IsEnabled != true || mapping.GetConfiguredPackageSources(id).Contains(feed, StringComparer.OrdinalIgnoreCase);

    /// <summary>The configured patterns that lose their last feed or move to remaining feeds after a deletion, read from
    /// the files as they stand now: one nested too deeply since is a <see cref="NuGetConfigurationException"/>.</summary>
    public (IReadOnlyList<string> Lost, IReadOnlyList<(string Pattern, IReadOnlyList<string> Feeds)> Reassigned) PatternsLosingFeed(string path, string name)
    {
        if (!Mapped)
        {
            return ([], []);
        }
        NuGetSettings.RefuseTooDeep(Files.Select(file => file.Path));

        // NuGet's own reading of the file as it would be, with the feeds' names alone: no address or credential is copied.
        XElement root = XDocument.Load(path).Root!;
        XElement preview = new("configuration");
        if (NuGetConfigNames.Section(root, NuGetConfigNames.PackageSources) is { } sourceSection)
        {
            preview.Add(new XElement(sourceSection.Name, sourceSection.Elements()
                .Where(element => NuGetConfigNames.Is(element, "clear") || NuGetConfigNames.Is(element, "add"))
                .Select(element =>
                NuGetConfigNames.Is(element, "clear") ? new XElement(element.Name)
                : new XElement(element.Name, new XAttribute("key", NuGetConfigNames.KeyOf(element)!),
                    new XAttribute("value", "https://example.invalid/" + Uri.EscapeDataString(NuGetConfigNames.KeyOf(element)!))))));
        }
        preview.Add(NuGetConfigNames.Section(root, NuGetConfigNames.DisabledPackageSources));
        preview.Add(NuGetConfigNames.Section(root, NuGetConfigNames.Mapping));
        Passenger.Workspace.XmlText edited = new(preview.ToString());
        NuGetConfigEditor.Remove(edited, name);

        DirectoryInfo scratch = Directory.CreateTempSubdirectory("passenger-nuget-preview-");
        try
        {
            string proposal = Path.Combine(scratch.FullName, Path.GetFileName(path));
            AtomicFile.Write(proposal, Encoding.UTF8.GetBytes(edited.Text));
            ISettings settings = Settings.LoadSettingsGivenConfigPaths(
                [.. Files.Select(file => PathNames.Same(file.Path, path) ? proposal : file.Path)]);
            PackageSourceMapping after = PackageSourceMapping.GetPackageSourceMapping(settings);
            string[] remaining = [.. new PackageSourceProvider(settings).LoadPackageSources()
                .Where(feed => feed.IsEnabled).Select(feed => feed.Name)];
            string[] enabled = [.. Enabled.Select(feed => feed.Name)];
            // A trailing * stands for the pattern's own range, so a narrower pattern cannot mask a lost prefix.
            List<string> lost = [];
            List<(string Pattern, IReadOnlyList<string> Feeds)> reassigned = [];
            foreach (string pattern in MappingPatterns.SelectMany(entry => entry.Patterns).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string[] before = [.. enabled.Where(feed => Allows(feed, pattern))];
                string[] next = [.. remaining.Where(feed => !after.IsEnabled
                    || after.GetConfiguredPackageSources(pattern).Contains(feed, StringComparer.OrdinalIgnoreCase))];
                if (before.Length > 0 && next.Length == 0)
                {
                    lost.Add(pattern);
                }
                else if (before.Contains(name, StringComparer.OrdinalIgnoreCase) && next.Length > 0
                    && (!next.Contains(name, StringComparer.OrdinalIgnoreCase)
                        || next.Any(feed => !before.Contains(feed, StringComparer.OrdinalIgnoreCase))))
                {
                    reassigned.Add((pattern, next));
                }
            }
            return (lost, reassigned);
        }
        finally
        {
            try
            {
                scratch.Delete(recursive: true);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                PassengerLog.Write($"NuGet: the trial copy {scratch.FullName} of a nuget.config, which names no address or credential, stays: {held.Message}");
            }
        }
    }

    /// <summary>How long after a version of a package is published a feed lets it be chosen for the person: its minimum
    /// publish age, none for a package the exceptions name, as NuGet's own choice of a version reads them.</summary>
    public TimeSpan MinPublishAgeOf(string feed, string id) =>
        exceptions?.FindException(id) is not null ? TimeSpan.Zero
        : Feeds.FirstOrDefault(f => f.Name.Equals(feed, StringComparison.OrdinalIgnoreCase))?.MinPublishAge ?? TimeSpan.Zero;

    /// <summary>Reads the sources for a folder; NuGet makes the user's nuget.config, naming nuget.org, when there is
    /// none.</summary>
    public static PackageSourceSet Load(string root)
    {
        ISettings settings;
        try
        {
            settings = NuGetSettings.Load(root);
        }
        catch (Exception failed) when (failed is NuGetConfigurationException or IOException or UnauthorizedAccessException or XmlException)
        {
            return new PackageSourceSet(root, [], [], null, [], failed.Message);
        }
        string user = NuGetEnvironment.GetFolderPath(NuGetFolderPath.UserSettingsDirectory);
        string machine = NuGetEnvironment.GetFolderPath(NuGetFolderPath.MachineWideConfigDirectory);
        List<ConfigFile> files = [];
        foreach (string path in settings.GetConfigFilePaths())
        {
            string file = PathNames.Canonical(path);
            ConfigPlace place = PathNames.IsUnder(file, PathNames.Canonical(machine)) ? ConfigPlace.Machine
                : PathNames.IsUnder(file, PathNames.Canonical(user)) ? ConfigPlace.User
                : PathNames.Same(Path.GetDirectoryName(file)!, PathNames.Canonical(root)) ? ConfigPlace.Solution
                : ConfigPlace.Folder;
            files.Add(Read(file, place));
        }
        List<FeedSource> feeds = [];
        List<FeedSource> audits = [];
        try
        {
            PackageSourceProvider provider = new(settings);
            IReadOnlyList<PackageSource> persons = Persons(files);
            foreach (PackageSource source in provider.LoadPackageSources())
            {
                (FeedCredentials? credentials, Words? withheld) = Credentials(source, files);
                feeds.Add(new FeedSource(source.Name, source.Source, source.IsEnabled,
                    files.FirstOrDefault(f => f.Feeds.Any(feed => feed.Name.Equals(source.Name, StringComparison.OrdinalIgnoreCase)))?.Path,
                    source.ProtocolVersion, source.AllowInsecureConnections, source.DisableTLSCertificateValidation, credentials)
                {
                    Withheld = withheld,
                    AccountFor = source.Credentials is null ? root : null,
                    WaitsFor = IsAmong(persons, source) ? null : root,
                    MinPublishAge = source.MinPublishAge,
                });
            }
            foreach (PackageSource source in provider.LoadAuditSources())
            {
                (FeedCredentials? credentials, Words? withheld) = Credentials(source, files);
                audits.Add(new FeedSource(source.Name, source.Source, true, null, source.ProtocolVersion, source.AllowInsecureConnections,
                    source.DisableTLSCertificateValidation, credentials)
                {
                    Withheld = withheld, AccountFor = source.Credentials is null ? root : null, WaitsFor = IsAmong(persons, source) ? null : root,
                });
            }
        }
        catch (Exception failed) when (failed is NuGetConfigurationException or InvalidOperationException or ArgumentException)
        {
            return new PackageSourceSet(root, files, feeds, null, [], failed.Message);
        }
        PackageSourceMapping? mapping;
        MinPublishAgeExceptions exceptions;
        List<(string Feed, IReadOnlyList<string> Patterns)> patterns = [];
        try
        {
            exceptions = MinPublishAgeExceptions.GetMinPublishAgeExceptions(settings);
            mapping = PackageSourceMapping.GetPackageSourceMapping(settings);
            foreach (PackageSourceMappingSourceItem item in settings.GetSection(NuGetConfigNames.Mapping)?.Items.OfType<PackageSourceMappingSourceItem>() ?? [])
            {
                patterns.Add((item.Key, [.. item.Patterns.Select(p => p.Pattern)]));
            }
        }
        catch (Exception failed) when (failed is NuGetConfigurationException or InvalidOperationException or ArgumentException)
        {
            return new PackageSourceSet(root, files, feeds, null, [], failed.Message);
        }
        return new PackageSourceSet(root, files, feeds, mapping, patterns, null, audits, exceptions);
    }

    /// <summary>The sources of the person's own configuration (the user's, the machine's), by themselves, whatever a folder's file
    /// says of them.</summary>
    private static IReadOnlyList<PackageSource> Persons(IReadOnlyList<ConfigFile> files)
    {
        PackageSourceProvider own = new(Settings.LoadSettingsGivenConfigPaths([.. files.Where(f => f.Place is ConfigPlace.User or ConfigPlace.Machine).Select(f => f.Path)]));
        return [.. own.LoadPackageSources(), .. own.LoadAuditSources()];
    }

    /// <summary>Whether a source is one of these by its address, its certificate checked as theirs is.</summary>
    private static bool IsAmong(IReadOnlyList<PackageSource> sources, PackageSource source) => sources.Any(own =>
        own.Source.TrimEnd('/').Equals(source.Source.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) && (own.DisableTLSCertificateValidation || !source.DisableTLSCertificateValidation));

    /// <summary>A feed's credentials as NuGet would send them, where they are for its host (<see cref="FeedCredentialHosts"/>),
    /// else none and why; a password NuGet keeps encrypted, which only Windows can read, is none elsewhere.</summary>
    private static (FeedCredentials? Credentials, Words? Withheld) Credentials(PackageSource source, IReadOnlyList<ConfigFile> files)
    {
        if (source.Credentials is not { } given || !given.IsValid())
        {
            return (null, null);
        }
        bool fromEnvironment = Environment.GetEnvironmentVariable(FeedCredentialHosts.Variable + source.Name) is { Length: > 0 };
        if (FeedCredentialHosts.Withholds(source.Name, source.Source, files, fromEnvironment) is { } withheld)
        {
            return (null, withheld);
        }
        try
        {
            return (new FeedCredentials(given.Username, given.Password, given.ValidAuthenticationTypes), null);
        }
        catch (Exception unreadable) when (unreadable is NotSupportedException or PlatformNotSupportedException or System.Security.Cryptography.CryptographicException or FormatException)
        {
            return (null, null);
        }
    }

    /// <summary>One file's own feeds and settings, as written in it.</summary>
    internal static ConfigFile Read(string path, ConfigPlace place)
    {
        XElement root;
        try
        {
            root = XDocument.Load(path).Root ?? throw new UnreachableException("The file has no configuration element");
        }
        catch (Exception failed) when (failed is XmlException or IOException or UnauthorizedAccessException)
        {
            return new ConfigFile(path, place, [], [], false, null, null, failed.Message);
        }
        // A feed named here is disabled whatever value it is given, as restore takes it.
        HashSet<string> disabled = new(NuGetConfigNames.Adds(NuGetConfigNames.Section(root, NuGetConfigNames.DisabledPackageSources))
            .Select(NuGetConfigNames.KeyOf).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        XElement? credentials = NuGetConfigNames.Section(root, NuGetConfigNames.Credentials);
        XElement? sources = NuGetConfigNames.Section(root, NuGetConfigNames.PackageSources);
        List<ConfigFeed> feeds = [];
        foreach (XElement add in NuGetConfigNames.Adds(sources))
        {
            if (NuGetConfigNames.KeyOf(add) is not { } key)
            {
                continue;
            }
            List<(string Key, string Value)> held = [.. Pairs(NuGetConfigNames.CredentialsOf(credentials, key).FirstOrDefault())];
            feeds.Add(new ConfigFeed(key, NuGetConfigNames.ValueOf(add) ?? string.Empty, disabled.Contains(key),
                held.FirstOrDefault(v => NuGetConfigNames.IsUsername(v.Key)).Value, held.Any(v => NuGetConfigNames.IsPassword(v.Key)),
                NuGetConfigNames.IsOn(NuGetConfigNames.Attribute(add, NuGetConfigNames.AllowInsecureConnections)?.Value)));
        }
        List<(string Key, string Value)> config = [.. Pairs(NuGetConfigNames.Section(root, NuGetConfigNames.Config))];
        string? Setting(string name) => config.LastOrDefault(c => NuGetConfigNames.SameKey(c.Key, name)).Value;
        return new ConfigFile(path, place, feeds, [.. disabled], NuGetConfigNames.Clears(sources), Setting(NuGetConfigNames.GlobalPackagesFolder),
            Setting(NuGetConfigNames.RepositoryPath), null)
        {
            Credentialed = [.. NuGetConfigNames.Credentialed(credentials)],
        };
    }

    /// <summary>The keys and values of an element's add elements.</summary>
    private static IEnumerable<(string Key, string Value)> Pairs(XElement? holder) =>
        NuGetConfigNames.Adds(holder).Select(a => (NuGetConfigNames.KeyOf(a) ?? string.Empty, NuGetConfigNames.ValueOf(a) ?? string.Empty));
}
