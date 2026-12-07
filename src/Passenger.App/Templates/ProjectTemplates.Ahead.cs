using System.Collections.Concurrent;
using System.Text.Json;
using Avalonia.Threading;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Templates;

/// <summary>The templates read ahead of New Solution and New Project, so the dialog opens with them listed: once the IDE
/// has started, in the background, and again when what they come from changes (dotnet new's installed packages, the
/// .NET install's SDKs and templates), heard by their watchers or found moved as a window comes in front (<see
/// cref="LookAgain"/>). What has been read is kept per SDK for a dialog to show at once. The process's, as dotnet new's
/// home is.</summary>
public static partial class ProjectTemplates
{
    /// <summary>How long the watch waits for the writes an install makes to end before reading again.</summary>
    private static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(500);

    /// <summary>The newest catalog read of each SDK and hive in each language, kept while it is read again, for a dialog to
    /// show at once.</summary>
    private static readonly ConcurrentDictionary<(string Sdk, string? Hive, string Language), TemplateCatalog> Newest = new();

    /// <summary>The SDK each folder's dotnet said last.</summary>
    private static readonly ConcurrentDictionary<string, string> Sdks = new(PathNames.Comparer);

    /// <summary>The folders the templates were last asked for, newest first: read again when what they come from changes.</summary>
    private static readonly List<string> Asked = [];

    /// <summary>What the watches below are held by.</summary>
    private static readonly Lock WatchGate = new();

    /// <summary>The watches on the folders the templates of the .NETs read come from (<see cref="WorkloadFolders"/>), by
    /// each one's canonical path, kept for the process's life.</summary>
    private static readonly Dictionary<string, InstallFolders> InstallWatches = new(PathNames.Comparer);

    /// <summary>The watch on packages.json in the home or hive dotnet new reads, with that folder: watched again where
    /// the hive changes.</summary>
    private static (string Root, WatchedFile Watch)? packagesWatch;

    private static volatile string? lastSdk;

    /// <summary>The template home the templates were last read ahead for (<see cref="Hive"/>, dotnet new's own as the empty
    /// string); null before any read ahead, or once one failed.</summary>
    private static string? preloaded;

    /// <summary>1 once anything read is watched, so a change of <see cref="Hive"/> moves the watch on its packages.json.</summary>
    private static int watching;
    private static long changes;

    /// <summary>The templates were read again after an install or an SDK changed them; raised on the UI thread.</summary>
    public static event Action? Changed;

    /// <summary>The templates as last read for a folder's SDK, else for the SDK read last, at once: what a dialog opens
    /// with; null when none have been read.</summary>
    public static TemplateCatalog? Ready(string folder)
    {
        foreach (string? sdk in (string?[])[Sdks.GetValueOrDefault(folder), lastSdk])
        {
            if (sdk is not null && Newest.TryGetValue((sdk, Hive, UiLanguage.InForce.Tag), out TemplateCatalog? catalog))
            {
                return catalog;
            }
        }
        return null;
    }

    /// <summary>The templates as dotnet new last listed them for a folder's SDK, from its cache without listing them
    /// again: what a dialog opened before any read is done shows meanwhile; null when dotnet new keeps none for it.</summary>
    public static async Task<TemplateCatalog?> LastListedAsync(string folder)
    {
        string sdk = await SdkAsync(folder);
        UiLanguage language = UiLanguage.InForce;
        if (Newest.TryGetValue((sdk, Hive, language.Tag), out TemplateCatalog? read))
        {
            return read;
        }
        return TemplateRoot(Hive) is { } root && CacheFile(root, sdk) is { } cache ? await ParseAsync(cache, sdk, folder, language) : null;
    }

    /// <summary>Reads the templates of the SDK a folder builds with ahead of the dialog, once the window is up and below
    /// its input and drawing, once a process for each template home in force (<see cref="Hive"/>): after that, the watch
    /// keeps them fresh.</summary>
    public static void Preload(string folder)
    {
        string home = Hive ?? "";
        if (Interlocked.Exchange(ref preloaded, home) == home)
        {
            return;
        }
        Dispatcher.UIThread.Post(() => IdeErrors.Observe(PreloadAsync(folder, home)), DispatcherPriority.Background);
    }

    private static async Task PreloadAsync(string folder, string home)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            // Not background work: nothing is drawn from it, and holding a settle would outlast a chord's second key.
            TemplateCatalog catalog = await BackgroundWork.Unheld(() => LoadAsync(folder));
            IdeErrors.Write($"New Solution's templates read ahead in {Durations.Said(System.Diagnostics.Stopwatch.GetElapsedTime(started))}: "
                + $"{Numbers.Said(catalog.Templates.Count)} templates in {Numbers.Said(catalog.Families.Count)} families, SDK {catalog.Sdk}");
        }
        catch (Exception error) when (Unreadable(error))
        {
            // The dialog says why when it is opened; until then, a line in the log.
            Interlocked.CompareExchange(ref preloaded, null, home);
            IdeErrors.Write($"The project templates could not be read ahead of New Solution: {error.Message}");
        }
    }

    /// <summary>What a read of the templates fails with when dotnet, its cache or a template's files cannot be read.</summary>
    public static bool Unreadable(Exception error) =>
        error is InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or TimeoutException
            or KeyNotFoundException or System.ComponentModel.Win32Exception;

    /// <summary>A folder the templates were asked for, read again on a change; the last four are kept.</summary>
    private static void Remember(string folder)
    {
        lock (Asked)
        {
            Asked.Remove(folder);
            Asked.Insert(0, folder);
            if (Asked.Count > 4)
            {
                Asked.RemoveAt(Asked.Count - 1);
            }
        }
    }

    /// <summary>The watch on packages.json in the template home dotnet new reads now; null before any templates were read.</summary>
    public static WatchedFile? PackagesWatch
    {
        get
        {
            lock (WatchGate)
            {
                return packagesWatch?.Watch;
            }
        }
    }

    /// <summary>The watch on a folder the templates come from (<see cref="InstallFolders"/>), by its path; null where none
    /// watches it.</summary>
    public static WatchedTree? InstallWatch(string folder)
    {
        lock (WatchGate)
        {
            return InstallWatches.GetValueOrDefault(PathNames.Canonical(folder));
        }
    }

    /// <summary>Looks off the UI thread whether what the templates come from moved since it was last seen, as a window comes
    /// in front, and reads them again only if it did: an install or an SDK whose change the system dropped without a word
    /// (macOS's watcher passes over its word that it did) is found then.</summary>
    public static void LookAgain()
    {
        UiThread.Check();
        WatchedFile? packages;
        InstallFolders[] installs;
        lock (WatchGate)
        {
            (packages, installs) = (packagesWatch?.Watch, [.. InstallWatches.Values]);
        }
        packages?.LookAgain();
        foreach (InstallFolders install in installs)
        {
            install.LookAgain();
        }
    }

    /// <summary>Watches, once there is something read: dotnet new's packages.json in its home or the hive (<see
    /// cref="WatchPackages"/>), which an install or uninstall rewrites, and the folders of <paramref name="folders"/>, the
    /// .NET's own and the user's own where it installs workloads there (<see cref="InstallFolders"/>), which an SDK or a
    /// workload changes, each folder once there. dotnet new list itself writes none of them.</summary>
    private static void Watch(WorkloadFolders? folders)
    {
        Volatile.Write(ref watching, 1);
        WatchPackages();
        foreach (string folder in folders?.All ?? [])
        {
            string canonical = PathNames.Canonical(folder);
            lock (WatchGate)
            {
                // The user's own comes as the SDK first writes there: the next read watches it.
                if (!InstallWatches.ContainsKey(canonical) && Directory.Exists(canonical))
                {
                    InstallWatches[canonical] = new InstallFolders(canonical, Seen);
                }
            }
        }
    }

    /// <summary>The folders a read of a folder's templates is watched in (<see cref="Dotnet.WorkloadsAsync"/>); none with no
    /// .NET to watch, which the read says.</summary>
    private static async Task<WorkloadFolders?> InstallOfAsync(string folder)
    {
        try
        {
            return await Dotnet.WorkloadsAsync(folder);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Watches packages.json in the home or hive dotnet new reads now (<see cref="Hive"/>), letting go of the
    /// watch on one it read before, so an install there is heard whichever was read first. The file as it stands as the
    /// watch begins is no change: the read just before took it in, or a new home's first read will.</summary>
    private static void WatchPackages()
    {
        string? root = TemplateRoot(Hive);
        WatchedFile? before;
        lock (WatchGate)
        {
            if (packagesWatch is { } watched && root is not null && PathNames.Same(watched.Root, root))
            {
                return;
            }
            before = packagesWatch?.Watch;
            packagesWatch = null;
            if (root is not null && Directory.Exists(root))
            {
                WatchedFile watch = new(Path.Combine(root, "packages.json"), "New Solution's templates", _ =>
                {
                    Seen();
                    return true;
                }, asSeen: true);
                packagesWatch = (root, watch);
            }
        }
        before?.Dispose();
    }

    /// <summary>Something the templates come from changed: once its writes have settled, what was read is let go and the
    /// folders asked for are read again, then the dialogs are told.</summary>
    private static void Seen()
    {
        long change = Interlocked.Increment(ref changes);
        // Not background work, as a read ahead isn't: a template installed while a window waits for a key holds nothing.
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            await Task.Delay(Settling);
            if (Interlocked.Read(ref changes) != change)
            {
                return;
            }
            Forget();
            Sdks.Clear();
            Dotnet.ForgetSdks();
            string[] folders;
            lock (Asked)
            {
                folders = [.. Asked];
            }
            foreach (string folder in folders)
            {
                if (!Directory.Exists(folder))
                {
                    lock (Asked)
                    {
                        Asked.Remove(folder);
                    }
                    continue;
                }
                try
                {
                    await LoadAsync(folder);
                }
                catch (Exception error) when (Unreadable(error))
                {
                    IdeErrors.Write($"The project templates could not be read again after a change: {error.Message}");
                }
            }
            UiThread.Post(() => Changed?.Invoke());
        }));
    }

    /// <summary>A folder the templates come from, the .NET install's own or the user's own where it installs workloads
    /// there, watched for an SDK or a workload changing them: its sdk, templates and template-packs folders, each on its own
    /// (what is under their entries is passed over), and the folder itself for one of them come or gone.</summary>
    private sealed class InstallFolders : WatchedTree
    {
        private static readonly string[] Sources = ["sdk", "templates", WorkloadFolders.TemplatePacks];

        private readonly Action moved;
        private bool changed;

        /// <summary>Watches the install in <paramref name="root"/> (canonical), telling <paramref name="moved"/> off the UI
        /// thread of each batch of changes, or of changes lost.</summary>
        public InstallFolders(string root, Action moved)
            : base(root, FolderWatching.Platform, eachFolder: true)
        {
            this.moved = moved;
            Begin();
        }

        protected override string Shown => $"New Solution's templates: the watcher of {Top}";

        /// <summary>Nothing drawn waits on the install's folders, as nothing does on the templates read ahead.</summary>
        protected override bool WalksApart => true;

        protected override bool Kept(string path) => PathNames.Same(path, Top) || IsSource(path);

        protected override bool Records(string at, string name, string path, bool folder) => !PathNames.Same(at, Top) || Sources.Contains(name, PathNames.NamesIn(Top));

        /// <summary>A source folder come or gone, an entry in one, or the install itself, which changes lost are noted at.</summary>
        protected override Notice Noticed(string path, bool created) =>
            PathNames.Same(path, Top) || IsSource(path) || (Path.GetDirectoryName(path) is { } parent && IsSource(parent))
                ? new Notice(Takes: true, Counts: true, PathNames.Canonical(path))
                : default;

        protected override void Take(string path, bool created, Notice notice) => changed = true;

        protected override FolderChanges? Gathered(bool lost, bool overflowed)
        {
            bool any = changed || lost || overflowed;
            changed = false;
            return any ? new FolderChanges(new HashSet<string>(), Structure: false, Projects: false, Git: false) : null;
        }

        protected override void Hand(FolderChanges changes)
        {
            if (!IsDisposed)
            {
                moved();
            }
        }

        protected override void Unwatched(string at, Exception error) =>
            IdeErrors.Write($"New Solution's templates are not watched in {at}: {OutOfWatches(error) ?? error.Message}");

        /// <summary>Whether a path is one of the folders the templates come from, in the install's own folder.</summary>
        private bool IsSource(string path) =>
            Path.GetDirectoryName(path) is { } parent && PathNames.Same(parent, Top) && Sources.Contains(Path.GetFileName(path), PathNames.NamesIn(Top));
    }
}
