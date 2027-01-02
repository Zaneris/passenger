using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.MSBuild;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Packages;

/// <summary>The folder's NuGet, whoever asks of it (the NuGet window, MSBuild files' code help, Migrations, an agent): the
/// package sources its nuget.config files give, read when first asked for and again after one changes, their feeds, the
/// audit's known vulnerabilities, the versions their owners deprecated, and the one way a package goes in, moves or comes
/// out of a project, through the .NET command line (under central package management written by Passenger, then
/// restored), one change at a time, each one command of Undo. A session's own, ended with it; a UI-thread object.</summary>
public sealed partial class FolderPackages
{
    /// <summary>What a package change's work is held under in the window, which no action names.</summary>
    public const string Changing = "nuget.change";

    private readonly Func<IReadOnlyList<ProjectModel>> projects;
    private readonly Func<string?> root;
    private readonly PackageManager manager;
    private Dictionary<string, IPackageFeed> feeds = new(StringComparer.OrdinalIgnoreCase);
    private Task? reading;

    /// <summary>The audit's known vulnerabilities, read once the sources are, the first time they are asked for.</summary>
    private Task<VulnerabilityData>? audit;

    /// <summary>The package change under way, as its work says it.</summary>
    private Words? changing;

    private (Task Until, TaskCompletionSource Reached)? holdNext;

    /// <summary>The Local History set each command's package changes are named in, so a command of several is one set.</summary>
    private readonly ConditionalWeakTable<CommandHistory.Recording, LocalHistory.Activity> named = [];

    /// <summary>Each assets file as last read, with the time it was written and its length then, so a list made again reads
    /// only what a restore wrote since.</summary>
    private readonly ConcurrentDictionary<string, (DateTime Written, long Length, RestoredVersions Read)> assetsRead = new(PathNames.Comparer);

    /// <param name="projects">The folder's projects, whose packages are listed and changed.</param>
    /// <param name="root">The folder NuGet's configuration is read from: the solution's, else the one open.</param>
    /// <param name="restores">Whose turn it is to restore the folder's projects.</param>
    public FolderPackages(Func<IReadOnlyList<ProjectModel>> projects, Func<string?> root, RestoreTurns restores)
    {
        this.projects = projects;
        this.root = root;
        manager = new PackageManager(restores);
        manager.Line += (_, line) => Line?.Invoke(this, line);
    }

    /// <summary>Gives the commands that change packages the open solution's properties, as its projects are read with them
    /// (<see cref="EvaluationProperties"/>).</summary>
    public Action<ProcessStartInfo>? GiveSolution
    {
        get => manager.GiveSolution;
        set => manager.GiveSolution = value;
    }

    /// <summary>A line a package change's command printed, for the NuGet window's log.</summary>
    public event EventHandler<Words>? Line;

    /// <summary>Raised as the sources read are taken, for whatever shows their feeds.</summary>
    public event EventHandler? SourcesChanged;

    /// <summary>Raised as a package change begins, with what it is.</summary>
    public event EventHandler<Words>? ChangeBegun;

    /// <summary>Raised after every package change begun, done, failed or refused as the open files would not save, with the
    /// files it wrote, before whoever asked for it is answered: the window takes them into its editors and reads the
    /// solution again.</summary>
    public event EventHandler<PackageOutcome>? Changed;

    /// <summary>Raised as nuget.config files the Sources tab wrote have landed, done or not: the window takes those open
    /// into its editors.</summary>
    public event EventHandler<IReadOnlyList<string>>? ConfigsWritten;

    /// <summary>Where a package change is recorded as one command of Undo, unless its caller records it; null records none.</summary>
    public CommandHistory? Commands { get; set; }

    /// <summary>The folder's Local History, which keeps each package change as one set named as its command, or null.</summary>
    public Func<LocalHistory?>? History { get; set; }

    /// <summary>Saves the open files and waits for the saves still landing before a change rewrites a project or a
    /// nuget.config, so what is rewritten, and what the restore then reads, holds their edits. Null once all are on disk,
    /// else why not, and nothing is changed.</summary>
    public Func<Working?, CancellationToken, Task<Words?>>? SaveFirst { get; set; }

    /// <summary>The window's work under way, which a package change shows itself in until it ends.</summary>
    public ActionWork? Work { get; set; }

    /// <summary>Why the packages the folder's projects take cannot be known: its projects are never read while it is not
    /// trusted; null while they are.</summary>
    public Func<Words?> Unread { get; init; } = () => null;

    /// <summary>The folder's projects whose packages are not among those listed, and why (<see cref="ProjectSession.LeftOut"/>).</summary>
    public Func<IReadOnlyList<ProjectLeftOut>> LeftOut { get; init; } = () => [];

    /// <summary>A feed searched in place of the folder's (a test's).</summary>
    public IPackageFeed? Given { get; set; }

    /// <summary>The folder's package sources as last read.</summary>
    public PackageSourceSet Sources { get; private set; } = PackageSourceSet.None;

    /// <summary>Whether the sources read are those of the folder NuGet's configuration is read from now.</summary>
    public bool IsCurrent => Sources != PackageSourceSet.None && Sources.Root == (root() ?? string.Empty);

    /// <summary>The folder's projects, whose packages are listed and changed.</summary>
    public IReadOnlyList<ProjectModel> Projects => projects();

    /// <summary>The folder NuGet's configuration is read from. The projects restore into its package cache. Null when no folder is open.</summary>
    public string? Root => root();

    /// <summary>Whether a package change is under way.</summary>
    public bool IsBusy { get; private set; }

    /// <summary>Reads the folder's nuget.config files again (after one changed, here or on disk); false when a later read
    /// took its place.</summary>
    public async Task<bool> ReloadSourcesAsync()
    {
        string folder = root() ?? string.Empty;
        using IDisposable held = BackgroundWork.Scope();
        Task<PackageSourceSet> read = BackgroundWork.Run(() => folder.Length == 0 ? PackageSourceSet.None : PackageSourceSet.Load(folder));
        reading = read;
        PackageSourceSet loaded = await read;
        if (reading != read)
        {
            return false;
        }
        Dictionary<string, IPackageFeed> made = new(StringComparer.OrdinalIgnoreCase);
        foreach (FeedSource source in loaded.Feeds)
        {
            // A feed kept when nothing about it changed, so its service index is not asked for again.
            made[source.Name] = feeds.TryGetValue(source.Name, out IPackageFeed? kept) && Sources.Feeds.Contains(source) ? kept : PackageFeeds.For(source);
        }
        Sources = loaded;
        feeds = made;
        audit = null;
        deprecations = new(StringComparer.OrdinalIgnoreCase);
        details = new(StringComparer.OrdinalIgnoreCase);
        nativeVersions = new();
        SourcesChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>A feed by its name, or All Feeds when none is given, the folder's sources read first when they are not.</summary>
    public async Task<IPackageFeed> FeedAsync(string? name)
    {
        if (Given is { } given)
        {
            return given;
        }
        if (!IsCurrent)
        {
            await ReloadSourcesAsync();
        }
        return Chosen(name ?? FeedSet.All);
    }

    /// <summary>A feed by its name in the folder's configuration, or All Feeds.</summary>
    public IPackageFeed Chosen(string name)
    {
        IPackageFeed[] enabled = [.. Sources.Enabled.Select(f => feeds[f.Name])];
        if (name.Equals(FeedSet.All, StringComparison.OrdinalIgnoreCase))
        {
            return new FeedSet(FeedSet.All, enabled, Sources.Allows, Sources.MinPublishAgeOf);
        }
        return enabled.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } one
            ? new FeedSet(one.Name, [one], Sources.Allows, Sources.MinPublishAgeOf)
            : throw new ArgumentException($"No enabled feed is named {name}; the folder's nuget.config files enable {string.Join(", ", enabled.Select(f => f.Name))}");
    }

    /// <summary>The known vulnerabilities, read from the audit's feeds the first time they are asked for after the sources
    /// were read.</summary>
    public Task<VulnerabilityData> Audit()
    {
        IReadOnlyList<FeedSource> audited = Sources.Audited;
        return audit ??= BackgroundWork.Run(() => VulnerabilityData.ReadAsync(audited, CancellationToken.None));
    }

    /// <summary>The known vulnerabilities of the folder's audit feeds, its sources read first when they are not; none when
    /// no feed could say.</summary>
    public async Task<VulnerabilityData> VulnerabilitiesAsync()
    {
        if (!IsCurrent)
        {
            await ReloadSourcesAsync();
        }
        try
        {
            return await Audit();
        }
        catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
        {
            return VulnerabilityData.None;
        }
    }

    /// <summary>The vulnerabilities as far as they are known: none until they are read, or when they could not be.</summary>
    public VulnerabilityData Known => audit is { IsCompletedSuccessfully: true } read ? read.Result : VulnerabilityData.None;

    /// <summary>The audit as asked for since the sources were read (<see cref="Audit"/>), read or still being read; null
    /// until something asks for it, which this never does.</summary>
    public Task<VulnerabilityData>? AuditAsked => audit;

    /// <summary>Whether the audit's feeds are still being asked for the known vulnerabilities, so no version is known safe.</summary>
    public bool IsAuditing => audit is { IsCompleted: false };

    /// <summary>The packages the projects reference: by package, each project's reference for each of its frameworks.</summary>
    public Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> Installed()
    {
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = new(StringComparer.OrdinalIgnoreCase);
        foreach (ProjectModel project in Projects)
        {
            foreach (IGrouping<string, InstalledVersion> package in References(project).GroupBy(r => r.Id, r => r.Version, StringComparer.OrdinalIgnoreCase))
            {
                if (!installed.TryGetValue(package.Key, out Dictionary<string, IReadOnlyList<InstalledVersion>>? byProject))
                {
                    installed[package.Key] = byProject = [];
                }
                byProject[project.Path] = [.. package];
            }
        }
        return installed;
    }

    /// <summary>The packages the projects reference (<see cref="Installed"/>), a version given as a range or floating
    /// taken as its project's restore resolved it, read off the window's thread from that project's project.assets.json.</summary>
    public async Task<Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>>> InstalledAsync()
    {
        Dictionary<string, Dictionary<string, IReadOnlyList<InstalledVersion>>> installed = Installed();
        ProjectModel[] ranged = [.. Projects.Where(p => installed.Values.Any(byProject => byProject.TryGetValue(p.Path, out IReadOnlyList<InstalledVersion>? at)
            && at.Any(v => v.IsRanged)))];
        if (ranged.Length == 0)
        {
            return installed;
        }
        Dictionary<string, RestoredVersions> restored = await BackgroundWork.Run(() => ranged.ToDictionary(p => p.Path, Restored, PathNames.Comparer));
        foreach ((string id, Dictionary<string, IReadOnlyList<InstalledVersion>> byProject) in installed)
        {
            foreach ((string path, RestoredVersions versions) in restored)
            {
                if (byProject.TryGetValue(path, out IReadOnlyList<InstalledVersion>? at))
                {
                    byProject[path] = [.. at.Select(v => v.IsRanged ? v with { Resolved = versions.Of(v.Framework, id) } : v)];
                }
            }
        }
        return installed;
    }

    /// <summary>The packages each project gets only through a package or project it references, as its restore resolved
    /// them (<see cref="RestoredVersions.Transitive"/>): by package, each project's uses; read off the window's thread from
    /// the projects' project.assets.json, never restoring, so a project not restored yet gets none.</summary>
    public async Task<Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>>> TransitiveAsync()
    {
        ProjectModel[] each = [.. Projects.Where(p => p.Exists)];
        (string Path, IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> Uses)[] read =
            await BackgroundWork.Run(() => each.Select(p => (p.Path, RestoredSince(p).Transitive())).ToArray());
        Dictionary<string, Dictionary<string, IReadOnlyList<TransitiveUse>>> transitive = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string path, IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> uses) in read)
        {
            foreach ((string id, IReadOnlyList<TransitiveUse> at) in uses)
            {
                (transitive.TryGetValue(id, out Dictionary<string, IReadOnlyList<TransitiveUse>>? byProject) ? byProject
                    : transitive[id] = new Dictionary<string, IReadOnlyList<TransitiveUse>>(PathNames.Comparer))[path] = at;
            }
        }
        return transitive;
    }

    /// <summary>The packages a project gets only through a package or project it references, in the frameworks where none
    /// of its own references stands (<see cref="TransitiveFix.Left"/>), as its restore resolved them: by package, each
    /// framework's use; none before it is restored.</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>>> BroughtAsync(ProjectModel project)
    {
        IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> uses = project.Exists ? await BackgroundWork.Run(() => RestoredSince(project).Transitive()) : new Dictionary<string, IReadOnlyList<TransitiveUse>>();
        ILookup<string, InstalledVersion> referenced = References(project).ToLookup(r => r.Id, r => r.Version, StringComparer.OrdinalIgnoreCase);
        return uses.Select(u => (u.Key, Left: TransitiveFix.Left(u.Value, [.. referenced[u.Key]]))).Where(u => u.Left.Count > 0)
            .ToDictionary(u => u.Key, u => u.Left, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What fixes the vulnerable versions a project gets of a package only through others (<see cref="TransitiveFix.Of"/>),
    /// as its restore resolved them, the audit knows them and the folder's feeds offer versions; null where there is none.</summary>
    public async Task<TransitiveFix?> TransitiveFixAsync(ProjectModel project, string id, CancellationToken cancel)
    {
        if ((await BroughtAsync(project)).GetValueOrDefault(id) is not { } brought)
        {
            return null;
        }
        VulnerabilityData known = await VulnerabilitiesAsync();
        if (!brought.Any(b => known.Of(id, b.Version).Count > 0))
        {
            return null;
        }
        OfferedVersions offered = new(await (await FeedAsync(null)).VersionsAsync(id, prerelease: true, cancel), Prereleases: false);
        return TransitiveFix.Of(id, brought, [.. References(project).Where(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(r => r.Version)],
            project.TargetFrameworks, known, offered);
    }

    /// <summary>What a project's restore resolved: its project.assets.json, where its evaluation says, else in its obj
    /// folder or an artifacts folder above it; none before it is restored, or while its file does not read.</summary>
    internal static RestoredVersions Restored(ProjectModel project) => AssetsOf(project) is { } assets ? Read(assets, null) : RestoredVersions.None;

    /// <summary>What a project's restore resolved (<see cref="Restored"/>), read again only once a restore wrote its file; on any thread.</summary>
    internal RestoredVersions RestoredSince(ProjectModel project) => AssetsOf(project) is { } assets ? Read(assets, assetsRead) : RestoredVersions.None;

    private static string? AssetsOf(ProjectModel project) =>
        project.Property(Passenger.Host.CarriedProperties.ProjectAssetsFile) ?? Passenger.Xaml.Projects.ProjectInputs.FindAssets(project.Path);

    private static RestoredVersions Read(string assets, ConcurrentDictionary<string, (DateTime Written, long Length, RestoredVersions Read)>? kept)
    {
        try
        {
            using FileStream stream = new(assets, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            (DateTime Written, long Length) now = (File.GetLastWriteTimeUtc(assets), stream.Length);
            if (kept is not null && kept.TryGetValue(assets, out (DateTime Written, long Length, RestoredVersions Read) last) && (last.Written, last.Length) == now)
            {
                return last.Read;
            }
            RestoredVersions read = RestoredVersions.Read(stream);
            if (kept is not null)
            {
                kept[assets] = (now.Written, now.Length, read);
            }
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return RestoredVersions.None;
        }
    }

    /// <summary>A project's package references, each framework's as evaluated (but those the SDK adds of itself), or the packages
    /// its packages.config lists.</summary>
    internal static IEnumerable<(string Id, InstalledVersion Version)> References(ProjectModel project) =>
        project.Listed.Count > 0 ? project.Listed.Select(p => (p.Id, new InstalledVersion(null, p.Version)))
            : project.Evaluated is { Dependencies.Count: > 0 } evaluated
            ? evaluated.Dependencies.SelectMany(d => d.Packages.Where(p => !p.Implicit).Select(p => (p.Name, new InstalledVersion(d.Framework, p.Version))))
            : project.Packages.Select(p => (p.Name, new InstalledVersion(null, p.Version)));

    /// <summary>The version a change of a package in a project writes (<see cref="InstalledVersion.Written"/>): a pin kept a pin.</summary>
    private static string Written(ProjectModel project, string id, string version) =>
        InstalledVersion.Written(version, [.. References(project).Where(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(r => r.Version)]);

    /// <summary>Adds a package to a project at a version, or moves it to that version, a pin kept a pin: the one way a
    /// package goes in (<see cref="ChangeAsync"/>). One the project is pinned to moves by its central version alone, no
    /// reference made (<see cref="MoveCentralAsync"/>), one with a version of its own in the <paramref name="frameworks"/> named
    /// in those (<see cref="MoveInFrameworksAsync"/>), one of a packages.config into its list (<see cref="ListAsync"/>); any
    /// other goes in as a reference (<see cref="ReferenceAsync"/>).</summary>
    public Task<PackageOutcome> InstallAsync(ProjectModel project, string id, string version, CommandHistory.Recording? within = null,
        IReadOnlyList<string>? frameworks = null) =>
        TakesList(project) ? ListAsync(PackagesWords.Installing(Words.Verbatim(id), Words.Verbatim(version), Words.Verbatim(project.Shown)),
            PackagesWords.Install(Words.Verbatim(id), Words.Verbatim(version), Words.Verbatim(project.Shown)), project, within, [(id, version)])
        : frameworks is { Count: > 0 } && OwnIn(project, id, frameworks) is not null ? MoveInFrameworksAsync(project, [(id, version, frameworks)], within)
        : MayPin(project, id) ? PinnedOrReferencedAsync(project, id, version, within, frameworks) : ReferenceAsync(project, id, version, within, frameworks);

    private async Task<PackageOutcome> PinnedOrReferencedAsync(ProjectModel project, string id, string version, CommandHistory.Recording? within, IReadOnlyList<string>? frameworks) =>
        await IsPinnedAsync(project, id) ? await MoveCentralAsync(project, [(id, version)], within) : await ReferenceAsync(project, id, version, within, frameworks);

    /// <summary>A package referenced by a project at a version. Passenger writes the files where dotnet add package would
    /// write them otherwise than the evaluation keeps them (<see cref="WrittenChangeAsync"/>), then restores. With
    /// <paramref name="frameworks"/>, a reference in those alone (<see cref="InFrameworksAsync"/>).</summary>
    private Task<PackageOutcome> ReferenceAsync(ProjectModel project, string id, string version, CommandHistory.Recording? within, IReadOnlyList<string>? frameworks)
    {
        if (frameworks is { Count: > 0 })
        {
            return InFrameworksAsync(project, id, version, frameworks, within);
        }
        Words stage = PackagesWords.Installing(Words.Verbatim(id), Words.Verbatim(version), Words.Verbatim(project.Shown));
        Words name = PackagesWords.Install(Words.Verbatim(id), Words.Verbatim(version), Words.Verbatim(project.Shown));
        return Kept(project, [id]) is { } kept
            ? WrittenChangeAsync(stage, name, project, within, () => [(id, Written(project, id, version))], kept, [],
                writes => writes.Left is [(string leftId, string leftVersion)] && !Unchanged(project, leftId, leftVersion) ? manager.InstallAsync(project.Path, leftId, leftVersion, LockOf(project))
                    : manager.RestoreAsync(project.Path, VersionRange.Parse(Written(project, id, version)) is { Floating: true }, LockOf(project)), [])
            : ChangeAsync(stage, name, project, within, _ => manager.InstallAsync(project.Path, id, Written(project, id, version), LockOf(project)),
                own: () => Task.FromResult(BuiltAnywhere(project, [id], CentralWrites.None)));
    }

    /// <summary>What a change writes, with the project, and each it references, said to build on any system where the change gives it
    /// what runs its Windows Forms on macOS and Linux and nothing says so yet: dotnet asks that of each before it reads a package there.</summary>
    private CentralWrites BuiltAnywhere(ProjectModel project, IEnumerable<string> ids, CentralWrites writes)
    {
        if (!ids.Any(FormsPackage.Is) || writes.Refused is not null)
        {
            return writes;
        }
        Dictionary<string, (FileText Had, string Text)> texts = new(writes.Texts);
        foreach (ProjectModel each in project.WithReferenced(Projects))
        {
            string path = PathNames.Canonical(each.Path);
            string written = texts.Keys.FirstOrDefault(key => PathNames.Same(key, path)) ?? path;
            (FileText Had, string Text)? now = texts.TryGetValue(written, out (FileText Had, string Text) moved) ? moved : FileText.Load(path) is { Text: { } read } file ? (file, read) : null;
            if (now is var (had, text) && Lacks(each, text) && ProjectEdits.WithProperty(text, path, MSBuildNames.EnableWindowsTargeting, "true") is { Text: { } saying })
            {
                texts[written] = (had, saying);
            }
        }
        return writes with { Texts = texts };

        // Off Windows its evaluation tells, wherever it is said; on Windows nothing is given, so its own file does.
        bool Lacks(ProjectModel one, string text) => !OperatingSystem.IsWindows() ? one.WindowsTargeting
            : ProjectEdits.PropertyIn(text, MSBuildNames.EnableWindowsTargeting) is null && (PathNames.Same(one.Path, project.Path) || one.TargetFrameworks.Any(f => f.Contains("-windows", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Moves several packages of a project to their versions together, as one change (<see cref="ChangeAsync"/>):
    /// EF Core's packages with the provider that supports them, pins kept pins, written as <see cref="InstallAsync"/>
    /// writes them, with the central versions <paramref name="alongside"/> that move with them though the project need not
    /// reference them; those <paramref name="centrally"/> named move by their central versions alone, as those the project is
    /// pinned to do. One that fails is restored again once put back.</summary>
    public Task<PackageOutcome> InstallSetAsync(ProjectModel project, IReadOnlyList<(string Id, string Version)> packages, CommandHistory.Recording? within = null,
        IReadOnlyList<(string Id, string Version)>? alongside = null, IReadOnlyCollection<string>? centrally = null)
    {
        if (centrally is not null && packages.All(p => centrally.Contains(p.Id)))
        {
            return MoveCentralAsync(project, packages, within, alongside);
        }
        Words stage = PackagesWords.Moving(Moves(packages), Words.Verbatim(project.Shown));
        Words name = PackagesWords.Move(Moves(packages), Words.Verbatim(project.Shown));
        if (TakesList(project))
        {
            return ListAsync(stage, name, project, within, packages);
        }
        Func<IReadOnlyList<(string Id, string Version)>> written = () => [.. packages.Select(p => (p.Id, Written(project, p.Id, p.Version)))];
        Func<IReadOnlyList<(string Id, string Version)>, bool, Task<bool>> dotnet = (left, floating) =>
        {
            bool floats = floating || written().Any(p => VersionRange.Parse(p.Version) is { Floating: true });
            return left.Where(p => !Unchanged(project, p.Id, p.Version)).ToArray() is { Length: > 0 } moving
                ? manager.InstallSetAsync(project.Path, moving, floats, LockOf(project), bulkStopping?.Token ?? CancellationToken.None)
                : manager.RestoreAsync(project.Path, floats, LockOf(project));
        };
        return Kept(project, [.. packages.Select(p => p.Id)]) is { } kept
            ? WrittenChangeAsync(stage, name, project, within, written, kept, alongside ?? [], writes => dotnet(writes.Left, writes.Floats),
                centrally is null ? [] : [.. packages.Where(p => centrally.Contains(p.Id))])
            : ChangeAsync(stage, name, project, within, _ => dotnet(written(), false), () => manager.RestoreAsync(project.Path));
    }

    /// <summary>Whether a change writes what the project gives already in every framework (a floating version kept), which
    /// only a restore resolving it again moves.</summary>
    private static bool Unchanged(ProjectModel project, string id, string version) =>
        References(project).Where(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).Select(r => r.Version.Given).ToArray() is { Length: > 0 } given
            && given.All(g => g == version);

    /// <summary>Whether Passenger writes a change of a project's packages itself, from where its evaluation keeps their
    /// versions: under central package management, its Directory.Packages.props; else, where it references one of them
    /// already (whose version may be a property), empty; null where dotnet add package writes it all.</summary>
    private static string? Kept(ProjectModel project, IReadOnlyList<string> ids) =>
        CentralPackages.PropsOf(project) ?? (References(project).Any(r => ids.Contains(r.Id, StringComparer.OrdinalIgnoreCase)) ? string.Empty : null);

    /// <summary>A change whose files Passenger writes itself (<see cref="CentralWrites"/>), each version where the project's
    /// evaluation keeps it, every other character as it was, those <paramref name="centrally"/> by their central versions
    /// alone; then <paramref name="dotnet"/> moves those it leaves (none under central package management: a restore), and a
    /// restore follows a put back. <paramref name="kept"/> is the Directory.Packages.props, empty without central management.</summary>
    private async Task<PackageOutcome> WrittenChangeAsync(Words stage, Words name, ProjectModel project, CommandHistory.Recording? within,
        Func<IReadOnlyList<(string Id, string Version)>> packages, string kept, IReadOnlyList<(string Id, string Version)> alongside,
        Func<CentralWrites, Task<bool>> dotnet, IReadOnlyList<(string Id, string Version)> centrally, Func<CentralWrites, Task<IReadOnlyList<ProjectModel>>>? reached = null)
    {
        CentralWrites writes = CentralWrites.None;
        PackageOutcome outcome = await ChangeAsync(stage, name, project, within, dotnet, () => manager.RestoreAsync(project.Path),
            async () => writes = BuiltAnywhere(project, packages().Select(p => p.Id), await WritesAsync(project, packages(), centrally, kept, alongside)), reached);
        (string Id, string? Given)[] added = kept.Length == 0 ? [] : [.. packages().Where(p => !References(project).Any(r => r.Id.Equals(p.Id, StringComparison.OrdinalIgnoreCase)))
            .Select(p => (p.Id, FrameworkVersions.Given(project, p.Id)))];
        Words? stays = added.FirstOrDefault(p => p.Given is not null) is not { Given: { } given } own ? null
            : PackagesWords.FrameworksKeep(Words.Verbatim(own.Id), Words.Verbatim(Path.GetFileName(kept)), Words.Verbatim(given));
        return kept.Length > 0 ? outcome with { Moved = writes.Moved, Kept = stays } : outcome;
    }

    /// <summary>Where a project's evaluation keeps each version a change moves, read once the open files are saved, and the
    /// files' texts with them moved: a refusal saying why where one cannot be. Without central package management, a
    /// project whose evaluation cannot be read leaves every package to dotnet add package.</summary>
    private async Task<CentralWrites> WritesAsync(ProjectModel project, IReadOnlyList<(string Id, string Version)> packages,
        IReadOnlyList<(string Id, string Version)> centrally, string kept, IReadOnlyList<(string Id, string Version)> alongside)
    {
        if (kept.Length > 0 && AsksFramework(project, packages.Concat(centrally).Select(p => p.Id)) is { } asks)
        {
            return CentralWrites.Refusing(asks);
        }
        (MSBuildInsight? insight, Words? unread) = await InsightAsync(project);
        if (unread is not null || insight is null)
        {
            return kept.Length > 0 ? CentralWrites.Refusing(unread ?? Words.Verbatim(string.Empty)) : CentralWrites.None with { Left = packages };
        }
        return await BackgroundWork.Run(() =>
        {
            if (kept.Length == 0)
            {
                return CentralWrites.OfReferences(insight, packages);
            }
            HashSet<string> pinned = new(centrally.Select(c => c.Id).Concat(packages.Select(p => p.Id).Where(id => MayPin(project, id) && RestoredSince(project).Holds(id))),
                StringComparer.OrdinalIgnoreCase);
            return CentralWrites.Of(insight, project.Path, kept, [.. packages.Where(p => !pinned.Contains(p.Id))],
                [.. centrally.Concat(packages.Where(p => pinned.Contains(p.Id))).DistinctBy(c => c.Id, StringComparer.OrdinalIgnoreCase)],
                [.. alongside.Where(p => FrameworkVersions.Given(project, p.Id) is null)], [.. packages.Select(p => p.Id).Where(id => FrameworkVersions.Given(project, id) is not null)]);
        });
    }

    /// <summary>A project's evaluation as the session evaluates it, for one framework where given, read once the open files are
    /// saved, or why it could not be.</summary>
    private async Task<(MSBuildInsight? Insight, Words? Unread)> InsightAsync(ProjectModel project, string? framework = null)
    {
        IReadOnlyDictionary<string, string> properties = EvaluationProperties?.Invoke(project) ?? ProjectModels.Properties(null, project);
        if (framework is not null)
        {
            properties = new Dictionary<string, string>(properties, StringComparer.OrdinalIgnoreCase) { [MSBuildNames.TargetFramework] = framework };
        }
        try
        {
            ProjectHost host = await ProjectHosts.ForAsync(project.Folder, CancellationToken.None);
            MSBuildInsight insight = await BackgroundWork.Run(async () => new MSBuildInsight(await host.InspectAsync(project.Path, properties, new Dictionary<string, string>())));
            return (insight, insight.Evaluated ? null : PackagesWords.DoesNotEvaluate(Words.Verbatim(project.Shown)));
        }
        catch (ProjectHostFailed failed)
        {
            return (null, PackagesWords.VersionsUnread(Words.Verbatim(project.Shown), failed.Why));
        }
    }

    /// <summary>A package referenced in some of a project's frameworks alone, at a version, as a vulnerable version they get
    /// through others is fixed: Passenger writes a reference under each framework's condition where the project's own
    /// references are, its version there or under central package management where the evaluation keeps central versions
    /// (<see cref="CentralWrites.InFrameworks"/>), then restores; one change (<see cref="ChangeAsync"/>), the other frameworks'
    /// references as they were.</summary>
    private async Task<PackageOutcome> InFrameworksAsync(ProjectModel project, string id, string version, IReadOnlyList<string> frameworks, CommandHistory.Recording? within)
    {
        Words named = Words.Verbatim(project.Shown);
        Words package = Words.Verbatim(id);
        Words at = Words.Verbatim(version);
        Words? where = frameworks.Count == 0 ? null : Words.Names(frameworks).Aggregate(Clauses.Beside);
        Words name = where is null ? PackagesWords.Install(package, at, named) : PackagesWords.InstallFor(package, at, named, where);
        if (frameworks.FirstOrDefault(f => !project.TargetFrameworks.Contains(f, StringComparer.OrdinalIgnoreCase)) is { } unbuilt)
        {
            return new PackageOutcome(false, [], []) { Name = name, Refused = project.TargetFrameworks.Count > 0
                ? PackagesWords.NotBuiltForBuilds(named, Words.Verbatim(unbuilt), Plural.Listed(Words.Names(project.TargetFrameworks)))
                : PackagesWords.NotBuiltFor(named, Words.Verbatim(unbuilt)) };
        }
        string? props = CentralPackages.PropsOf(project);
        CentralWrites writes = CentralWrites.None;
        PackageOutcome outcome = await ChangeAsync(where is null ? PackagesWords.Installing(package, at, named) : PackagesWords.InstallingFor(package, at, named, where),
            name, project, within, _ => manager.RestoreAsync(project.Path, locks: LockOf(project)),
            () => manager.RestoreAsync(project.Path), async () =>
            {
                (MSBuildInsight? insight, Words? unread) = props is null ? (null, null) : await InsightAsync(project);
                return writes = unread is not null ? CentralWrites.Refusing(unread)
                    : await BackgroundWork.Run(() => CentralWrites.InFrameworks(insight, project.Path, props, id, version, frameworks, FrameworkVersions.OldestIn(project, id, frameworks)));
            });
        return props is not null ? outcome with { Moved = writes.Moved } : outcome;
    }

    /// <summary>A change's own texts written (<see cref="CentralWrites"/>), off the window's thread, their saves waited for:
    /// null once written, else why not. The log says what Passenger wrote for a project.</summary>
    private async Task<Words?> WrittenAsync(ProjectModel? project, CentralWrites writes)
    {
        if (writes.Refused is { } refused)
        {
            return refused;
        }
        if (writes.Texts.Count == 0)
        {
            return null;
        }
        if (project is not null)
        {
            Line?.Invoke(this, PackagesWords.PassengerWrites(PackageOutcome.Named([.. writes.Texts.Keys]), Words.Verbatim(project.Shown)));
        }
        Words? failed = await BackgroundWork.Run(() =>
        {
            try
            {
                foreach ((string path, (FileText had, string text)) in writes.Texts)
                {
                    if (File.Exists(path))
                    {
                        FileText.SaveOver(path, had, text);
                    }
                    else
                    {
                        FileText.SaveNew(path, text);
                    }
                }
                return null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return SystemFailures.Of(error);
            }
        });
        if (failed is not null)
        {
            return failed;
        }
        return await EditorArea.LandedAsync(writes.Texts.Keys, null) is [(string path, Exception unlanded), ..]
            ? PackagesWords.CouldNotWrite(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(unlanded))
            : null;
    }

    /// <summary>Packages moved together, each with the version it moves to.</summary>
    private static Words Moves(IReadOnlyList<(string Id, string Version)> packages) =>
        packages.Select(p => PackagesWords.MoveTo(Words.Verbatim(p.Id), Words.Verbatim(p.Version))).Aggregate(Clauses.Beside);

    /// <summary>Tells of nuget.config files the Sources tab wrote (<see cref="ConfigsWritten"/>), before their sources are
    /// read again.</summary>
    public void Wrote(IReadOnlyList<string> configs) => ConfigsWritten?.Invoke(this, configs);

    /// <summary>Ends a package change still under way, as the folder is left.</summary>
    public void Stop()
    {
        bulkStopping?.Cancel();
        manager.Stop();
    }

    /// <summary>The next package change waits until <paramref name="until"/> has ended before its command runs, as a slow
    /// restore keeps it, for a test of what goes on meanwhile: done once that change is waiting.</summary>
    public Task HoldNextChange(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdNext = (until, reached);
        return reached.Task;
    }

    /// <summary>A package change, whoever asks for it: one at a time (another refused meanwhile, saying what is under way),
    /// the open files saved first, its files (<see cref="PackageFiles"/>, those <paramref name="own"/> writes, and the lock
    /// files of those <paramref name="reached"/>) recorded <paramref name="within"/> the caller's command, else as its own
    /// named <paramref name="name"/>. One that fails puts back what it wrote but a file saved meanwhile, then runs
    /// <paramref name="again"/>; one done restores what it reached, a run at its end (<see cref="bulkStale"/>).</summary>
    private Task<PackageOutcome> ChangeAsync(Words stage, Words name, ProjectModel project, CommandHistory.Recording? within, Func<CentralWrites, Task<bool>> change,
        Func<Task<bool>>? again = null, Func<Task<CentralWrites>>? own = null, Func<CentralWrites, Task<IReadOnlyList<ProjectModel>>>? reached = null, bool last = false) =>
        ChangeAsync(stage, name, project, PackageFiles(project), within, change, again, own, reached, last);

    /// <summary>A package change of <paramref name="changes"/>, a project's, or a Unity project's <paramref name="manifest"/>
    /// of no project, which reaches none and which its outcome names.</summary>
    private async Task<PackageOutcome> ChangeAsync(Words stage, Words name, ProjectModel? project, IReadOnlyList<string> changes, CommandHistory.Recording? within, Func<CentralWrites, Task<bool>> change,
        Func<Task<bool>>? again = null, Func<Task<CentralWrites>>? own = null, Func<CentralWrites, Task<IReadOnlyList<ProjectModel>>>? reached = null, bool last = false, string? manifest = null)
    {
        if (IsBusy && (within is null || !ReferenceEquals(within, bulkRecording)))
        {
            return new PackageOutcome(false, [], []) { Name = name, Manifest = manifest, Refused = Work?.Of(Changing) is { } under ? ActionWork.Busy(under) : PackagesWords.AlreadyUnderWay(changing ?? Words.Verbatim(string.Empty)) };
        }
        IsBusy = true;
        changing = stage;
        ChangeBegun?.Invoke(this, stage);
        using IDisposable held = BackgroundWork.Scope();
        using Working? working = bulkRecording is null ? Work?.Begin(Changing, stage, stoppable: false) : null;
        List<Words> said = [];
        EventHandler<Words> heard = (_, line) => said.Add(line);
        manager.Line += heard;
        IReadOnlyList<string> files = changes;
        CommandHistory.Recording? recorded = null;
        try
        {
            PackageOutcome outcome;
            try
            {
                Words? heldChange = null;
                if (bulkRecording is not null && holdNext is { } hold)
                {
                    holdNext = null;
                    byte[]?[] heldFiles = [.. files.Select(Bytes)];
                    hold.Reached.TrySetResult();
                    await hold.Until;
                    if (Unlike(files, heldFiles).Length > 0)
                    {
                        heldChange = PackagesWords.ChangedWhileWaiting;
                    }
                }
                if (bulkRecording is null && SaveFirst is { } save && await save(working, CancellationToken.None) is { } unsaved)
                {
                    outcome = new PackageOutcome(false, [], []) { Name = name, Refused = unsaved };
                }
                else
                {
                    CentralWrites writes = own is null ? CentralWrites.None : await own();
                    IReadOnlyList<ProjectModel> stale = writes.Refused is not null || project is null ? [] : await (reached?.Invoke(writes) ?? ReachedAsync(project, writes));
                    bool restores = bulkRecording is null || last;
                    files = [.. files.Concat(writes.Texts.Keys).Concat(restores ? stale.Select(p => PathNames.Canonical(p.LockFile)) : []).Distinct(PathNames.Comparer)];
                    // Read once the open files are saved: what the save wrote is not the change's.
                    byte[]?[] before = [.. files.Select(Bytes)];
                    // The change writes through dotnet alone, so a save of one of its files from here is an edit of the person's.
                    ConcurrentDictionary<string, bool> saved = new(PathNames.Comparer);
                    Action<string, byte[]?, byte[]?> saving = (path, _, _) =>
                    {
                        if (files.FirstOrDefault(f => PathNames.Same(f, path)) is { } file)
                        {
                            saved[file] = true;
                        }
                    };
                    CommandHistory.Recording? recording = within ?? (recorded = Commands?.RecordWrites(name));
                    foreach (string file in files)
                    {
                        recording?.Watch(file);
                    }
                    // One set of Local History, named as the command, over the change's own files: a save meanwhile is the person's.
                    using LocalHistory.Activity? history = Naming((recording?.Name ?? name).Shown, files, recording);
                    using IDisposable? owned = history?.Own();
                    // Its own writes before a save is heard as the person's.
                    Words? unwritten = heldChange ?? (bulkStopping?.IsCancellationRequested == true ? PackagesWords.Stopped
                        : bulkRecording is not null && ChangedBulkFile() is { } changed ? changed : await WrittenAsync(project, writes));
                    FileText.Wrote += saving;
                    if (bulkRecording is null && holdNext is { } afterSave)
                    {
                        holdNext = null;
                        afterSave.Reached.TrySetResult();
                        await afterSave.Until;
                    }
                    bool done;
                    Words? unrestored = null;
                    try
                    {
                        if (unwritten is not null)
                        {
                            said.Add(unwritten);
                        }
                        done = unwritten is null && bulkStopping?.IsCancellationRequested != true && await change(writes);
                        if (done && restores && stale.Count > 0)
                        {
                            working?.Say(PackagesWords.RestoringReached(FewNames.Of([.. stale.Select(p => p.Name)])));
                            unrestored = await RestoreReachedAsync(stale, writes.Floats);
                        }
                    }
                    finally
                    {
                        FileText.Wrote -= saving;
                    }
                    // What the put back's restore says is the log's alone: the change's own words say why it failed.
                    manager.Line -= heard;
                    int[] wrote = Unlike(files, before);
                    int[] back = [.. wrote.Where(i => !saved.ContainsKey(files[i]))];
                    if (!done && back.Length > 0 && await PutBackAsync([.. back.Select(i => (files[i], before[i]))]) && again is not null && !manager.Stopped)
                    {
                        await again();
                    }
                    IReadOnlyList<string> written = [.. wrote.Select(i => files[i])];
                    IReadOnlyList<string> meanwhile = done ? [] : [.. wrote.Except(back).Select(i => files[i])];
                    if (meanwhile.Count > 0)
                    {
                        Line?.Invoke(this, PackagesWords.SavedMeanwhile(PackageOutcome.Named(meanwhile)));
                    }
                    outcome = new(done, done ? written : [.. Unlike(files, before).Select(i => files[i])], said) { Name = name, Written = written, Meanwhile = meanwhile, Unrestored = unrestored, Along = done ? writes.Along : null };
                    if (bulkRecording is not null && done && project is not null)
                    {
                        bulkStale.Remove(project.Path);
                        if (!restores)
                        {
                            bulkStale.UnionWith(stale.Select(p => p.Path));
                        }
                    }
                    if (bulkRecording is { } bulk)
                    {
                        for (int i = 0; i < files.Count; i++)
                        {
                            byte[]? afterBytes = Bytes(files[i]);
                            if (saved.ContainsKey(files[i]) || Same(before[i], afterBytes))
                            {
                                if (!bulkSnapshots.ContainsKey(files[i]))
                                {
                                    bulk.Unwritten(files[i]);
                                }
                                continue;
                            }
                            if (bulk.Owns(files[i]) && afterBytes is not null && FileText.FromBytes(afterBytes) is { } after)
                            {
                                string prior = before[i] is { } priorBytes ? FileText.FromBytes(priorBytes)?.Text ?? string.Empty : string.Empty;
                                bulk.Wrote(files[i], TextSnapshot.From(prior), TextSnapshot.From(after.Text));
                            }
                            bulkSnapshots[files[i]] = afterBytes;
                        }
                    }
                }
            }
            finally
            {
                IsBusy = bulkStopping is not null;
                changing = bulkRun?.Stage;
                manager.Line -= heard;
            }
            if (within is not null && ReferenceEquals(within, bulkRecording))
            {
                bulkLastChange = outcome;
            }
            outcome = outcome with { Manifest = manifest };
            Changed?.Invoke(this, outcome);
            if (within is not null && ReferenceEquals(within, bulkRecording))
            {
                within.TakeOpen();
            }
            return outcome;
        }
        finally
        {
            // Ended once the window has taken the files into its editors, so the command holds their reload.
            recorded?.Dispose();
        }
    }

    /// <summary>A change's files named one set of Local History until disposed, the set of its command's earlier changes.</summary>
    private LocalHistory.Activity? Naming(string name, IReadOnlyList<string> files, CommandHistory.Recording? recording)
    {
        if (History?.Invoke() is not { } history)
        {
            return null;
        }
        LocalHistory.Activity over = history.Over(name, files, recording is not null && named.TryGetValue(recording, out LocalHistory.Activity? earlier) ? earlier : null);
        if (recording is not null)
        {
            named.AddOrUpdate(recording, over);
        }
        return over;
    }

    /// <summary>Where the files' bytes are not those read before.</summary>
    private static int[] Unlike(IReadOnlyList<string> files, byte[]?[] before) =>
        [.. Enumerable.Range(0, files.Count).Where(i => !Same(Bytes(files[i]), before[i]))];

    private static bool Same(byte[]? now, byte[]? was) => now is null ? was is null : was is not null && now.AsSpan().SequenceEqual(was);

    /// <summary>A failed change's files written back as they were before it, one it made taken away, off the window's
    /// thread, its saves waited for: whether all landed, the log told which, or why one did not.</summary>
    private async Task<bool> PutBackAsync(IReadOnlyList<(string Path, byte[]? Bytes)> back)
    {
        Words? refused = await BackgroundWork.Run(() =>
        {
            foreach ((string path, byte[]? bytes) in back)
            {
                try
                {
                    if (bytes is null)
                    {
                        File.Delete(path);
                    }
                    else
                    {
                        FileText.Restore(path, bytes);
                    }
                }
                catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
                {
                    return PackagesWords.CouldNotPutBack(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(failed));
                }
            }
            return null;
        });
        if (refused is null && await EditorArea.LandedAsync(back.Select(b => b.Path), null) is [(string path, Exception unlanded), ..])
        {
            refused = PackagesWords.CouldNotPutBack(Words.Verbatim(Path.GetFileName(path)), RefusedException.Of(unlanded));
        }
        Line?.Invoke(this, refused ?? PackagesWords.FailedPutBack(PackageOutcome.Named(back.Select(b => b.Path).ToList())));
        return refused is null;
    }

    private static byte[]? Bytes(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllBytes(file) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The files a package change can write: the project, its lock file (<see cref="ProjectModel.LockFile"/>),
    /// which its restore writes when it restores with one, and under central package management its
    /// Directory.Packages.props (<see cref="CentralPackages.PropsOf(ProjectModel)"/>), where dotnet add package puts the
    /// version.</summary>
    private static IReadOnlyList<string> PackageFiles(ProjectModel project) =>
        [project.Path, PathNames.Canonical(project.LockFile), .. CentralPackages.PropsOf(project) is { } props ? [props] : (string[])[]];
}
