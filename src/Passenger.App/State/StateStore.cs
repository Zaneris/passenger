using System.Text.Json.Nodes;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Docking;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Updates;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.State;

/// <summary>The IDE's own state, in one folder: the app's documents at its top (the settings, the person's one layout
/// every folder opens on, where the window last stood, the recent solutions, the release last announced, Find in
/// Files' mask, Rename's options, the folders trusted),
/// and each folder's under <c>workspaces/&lt;name&gt;-&lt;hash&gt;/</c>, held only while a window has the folder open. Only
/// the windows a person uses keep one, all of a process's windows over the same folder sharing it (<see cref="Open"/>), so
/// each document is held once and what one window keeps another reads at once; a headless IDE starts on the defaults,
/// keeping only its folders' caches, and those only on a state of its own (<see cref="NamedApart"/>): with none it reads
/// the person's, and writes nothing there.</summary>
public sealed class StateStore
{
    /// <summary>The settings' file at the store's top.</summary>
    public const string SettingsFile = "settings.json";

    /// <summary>The file of the templates New Solution and New Project made something from lately (<see cref="Templates"/>).</summary>
    public const string TemplatesFile = "recentTemplates.json";

    /// <summary>The file of the folders and solutions opened lately (<see cref="Recent"/>).</summary>
    public const string RecentFile = "recentSolutions.json";

    /// <summary>The file of what New Solution made for Git with the last solution (<see cref="NewSolution"/>).</summary>
    public const string NewSolutionFile = "newSolution.json";

    /// <summary>The stores open in this process by their folder, each shared by the windows keeping their state there. UI
    /// thread only.</summary>
    private static readonly Dictionary<string, StateStore> Shared = new(StringComparer.Ordinal);

    /// <summary>The documents of each folder a window has open or is opening, with how many windows hold them. UI thread only.</summary>
    private readonly Dictionary<string, (ProjectState Documents, int Holds)> projects = new(StringComparer.Ordinal);
    private readonly string key;
    private readonly KeptDocuments documents;
    private int users;

    private StateStore(string root, string key)
    {
        Root = root;
        this.key = key;
        documents = new(root);
        Settings = SettingsStore.Kept(new StateDocument<AppSettings>(Path.Combine(root, SettingsFile)));
        Layout = documents.Of<DockLayout>("layout.json");
        Placement = documents.Of<WindowPlacementState>("windowPlacement.json");
        Recent = documents.Of<RecentSolutionsState>(RecentFile);
        Updates = documents.Of<UpdatesState>("updates.json");
        Find = documents.Of<FindSettingsState>("find.json");
        Refactorings = documents.Of<RenameSettings>("refactorings.json");
        Previews = documents.Of<PreviewsState>("previews.json");
        LiveTree = documents.Of<Passenger.App.LiveTree.LiveTreeState>("liveTree.json");
        Banners = documents.Of<BannersState>("banners.json", formerly: Path.Combine(root, "dotnet.json"));
        Trust = documents.Of<TrustState>("trust.json");
        Templates = documents.Of<Passenger.App.Templates.RecentTemplatesState>(TemplatesFile);
        NewSolution = documents.Of<Passenger.App.Templates.RepositoryChoices>(NewSolutionFile);
        FirstTimeAnswers = documents.Of<Settings.FirstTimeAnswersState>(ProjectState.FirstTimeAnswersFile);
        AgentOffers = documents.Of<Agents.AgentOffersState>("agentOffers.json");
        DatabaseLogins = documents.Of<Database.LoginServersState>("databaseLogins.json");
        // Before this process writes any: a change is written a moment after it is made, and only through this store.
        UsedBefore = new[] { Path.Combine(root, SettingsFile), Layout.Path, Recent.Path, Updates.Path }.Any(File.Exists)
            || Directory.Exists(Path.Combine(root, "workspaces"));
    }

    /// <summary>Whether a Passenger kept its state here before this process opened the store: one of the app's documents,
    /// or a folder's, was there already (the logs, which every start writes, are none).</summary>
    public bool UsedBefore { get; }

    /// <summary>The variable that names the folder in the user's local application data's place.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_SETTINGS";

    /// <summary>The folder: PASSENGER_SETTINGS names it, else a portable copy's data folder (<see cref="ThisCopy.Data"/>),
    /// else the user's local application data.</summary>
    public static string DefaultRoot => Named ?? PersonsRoot;

    /// <summary>A folder or file of the state's cache, which keeps what Passenger can make again (a definition's copy, a
    /// decoded sound, an engine's API): <paramref name="parts"/> under the state folder in force. UiRulesTests fails a
    /// cache's path built anywhere else.</summary>
    public static string Cache(params ReadOnlySpan<string> parts) => CacheIn(DefaultRoot, parts);

    /// <summary>A folder or file of the cache of the state folder <paramref name="stateFolder"/> (a window's).</summary>
    public static string CacheIn(string stateFolder, params ReadOnlySpan<string> parts) => Path.Combine([stateFolder, "cache", .. parts]);

    /// <summary>The folder a Passenger keeps its state in where PASSENGER_SETTINGS names none: a portable copy's data folder,
    /// else the user's local application data's.</summary>
    public static string PersonsRoot => ThisCopy.Data ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Passenger");

    /// <summary>Whether a folder is where the person's own state is kept, as Passenger finds it (<see cref="PersonsRoot"/>) or
    /// as the engines' plugins find it with no PASSENGER_SETTINGS, by the environment's folders (LOCALAPPDATA on Windows, HOME
    /// on macOS, XDG_DATA_HOME else HOME elsewhere).</summary>
    public static bool IsPersons(string folder)
    {
        string? home = Environment.GetEnvironmentVariable("HOME");
        string? data = Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_DATA_HOME");
        string? plugins = OperatingSystem.IsWindows() ? data
            : OperatingSystem.IsMacOS() ? (home is { Length: > 0 } ? Path.Combine(home, "Library", "Application Support") : null)
            : data is { Length: > 0 } && Path.IsPathRooted(data) ? data : home is { Length: > 0 } ? Path.Combine(home, ".local", "share") : null;
        string canonical = PathNames.Canonical(Path.GetFullPath(folder));
        return PathNames.Same(canonical, PathNames.Canonical(PersonsRoot))
            || (plugins is { Length: > 0 } && PathNames.Same(canonical, PathNames.Canonical(Path.Combine(plugins, "Passenger"))));
    }

    /// <summary>The state folder made the person's alone as Passenger starts (<see cref="Containers.OwnFiles.Folder"/>, one an
    /// earlier Passenger made put right), its logs with all they hold (<see cref="Containers.OwnFiles.Tree"/>): Local History
    /// in it keeps copies of a folder's files, .env and appsettings among them, and the logs what programs said. False where
    /// it could not be, said on the standard error.</summary>
    public static bool Own()
    {
        try
        {
            Containers.OwnFiles.Folder(DefaultRoot);
            Containers.OwnFiles.Tree(IdeLog.Folder);
            return true;
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"passenger: the state folder {DefaultRoot}{(Named is null ? "" : $", which {Variable} names,")} could not be made the person's alone: {refused.Message}");
            return false;
        }
    }

    /// <summary>The folder PASSENGER_SETTINGS names, or null where it names none or this portable copy's own data folder,
    /// which it gave the programs it starts (<see cref="NameWhole"/>).</summary>
    public static string? Named => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } folder
        && !(ThisCopy.Data is { } data && PathNames.Same(folder, data)) ? folder : null;

    /// <summary>The folder PASSENGER_SETTINGS names where it is not the person's own (<see cref="IsPersons"/>): a state of an
    /// agent's or a test's own, where a Passenger nobody sees keeps its folders' caches, never a change to its settings;
    /// null where its state is the person's, whose caches it reads alone.</summary>
    public static string? NamedApart => Named is { } named && !IsPersons(named) ? named : null;

    /// <summary>Makes a folder PASSENGER_SETTINGS names by a relative path the one it names from the folder Passenger was
    /// started in, before Passenger leaves that folder for the person's home, and names a portable copy's data folder where
    /// it names none: this process and every program it starts (a terminal's shell, a Godot editor's addon, another
    /// Passenger) then take the same folder.</summary>
    public static void NameWhole()
    {
        if (Named is { } named && !Path.IsPathFullyQualified(named))
        {
            OwnEnvironment.Set(Variable, Path.GetFullPath(named));
        }
        else if (Named is null && ThisCopy.Data is { } data)
        {
            OwnEnvironment.Set(Variable, data);
        }
    }

    public string Root { get; }

    /// <summary>The settings every window keeping its state here follows.</summary>
    public SettingsStore Settings { get; }

    /// <summary>The store of a state folder, shared by every window of this process that keeps its state there; let go
    /// with <see cref="Release"/>.</summary>
    public static StateStore Open(string root)
    {
        UiThread.Check();
        string key = Path.GetFullPath(root);
        if (!Shared.TryGetValue(key, out StateStore? store))
        {
            store = new StateStore(root, key);
            Shared[key] = store;
        }
        store.users++;
        return store;
    }

    /// <summary>A window's hold let go: the last one writes what is waiting and stops watching the settings.</summary>
    public void Release()
    {
        UiThread.Check();
        if (--users > 0)
        {
            return;
        }
        Flush();
        Settings.Dispose();
        if (Shared.TryGetValue(key, out StateStore? open) && open == this)
        {
            Shared.Remove(key);
        }
    }

    /// <summary>The person's one layout of the tool windows, which every folder opens on, each window's change merged in.</summary>
    public StateDocument<DockLayout> Layout { get; }

    /// <summary>Where the person's window last stood, which the next start's window opens at.</summary>
    public StateDocument<WindowPlacementState> Placement { get; }

    /// <summary>The folders and solutions opened lately, which a start reopens.</summary>
    public StateDocument<RecentSolutionsState> Recent { get; }

    /// <summary>The newest release the window has said is out, which it says once.</summary>
    public StateDocument<UpdatesState> Updates { get; }

    /// <summary>Find in Files' file mask, the masks used lately and whether directories are searched recursively, and the
    /// side of a search's usages the Find window shows alone, which every folder shares.</summary>
    public StateDocument<FindSettingsState> Find { get; }

    /// <summary>Rename's options as they were left, which every folder shares.</summary>
    public StateDocument<RenameSettings> Refactorings { get; }

    /// <summary>Which kinds of file show their preview beside their editor, as the person left them.</summary>
    public StateDocument<PreviewsState> Previews { get; }

    /// <summary>The Live Visual Tree's split for each kind of source, as the person dragged it.</summary>
    public StateDocument<Passenger.App.LiveTree.LiveTreeState> LiveTree { get; }

    /// <summary>What the person hid of the banners over the window's middle, each by what it said.</summary>
    public StateDocument<BannersState> Banners { get; }

    /// <summary>The folders the person trusted, and those they opened without trusting.</summary>
    public StateDocument<TrustState> Trust { get; }

    /// <summary>The templates New Solution and New Project made something from lately, which their lists show first.</summary>
    public StateDocument<Passenger.App.Templates.RecentTemplatesState> Templates { get; }

    /// <summary>What New Solution made for Git with the last solution, which it offers next.</summary>
    public StateDocument<Passenger.App.Templates.RepositoryChoices> NewSolution { get; }

    /// <summary>The first-time questions answered once for every folder (<see cref="Settings.FirstTimeQuestions"/>).</summary>
    public StateDocument<Settings.FirstTimeAnswersState> FirstTimeAnswers { get; }

    /// <summary>The agents the offer to connect them has named, and whether it is never to come again.</summary>
    public StateDocument<Agents.AgentOffersState> AgentOffers { get; }

    /// <summary>Where each of DB Deck's connections' logins belongs, whichever folder has it.</summary>
    public StateDocument<Database.LoginServersState> DatabaseLogins { get; }

    /// <summary>A folder's own documents, held for a window that has the folder open or is opening it until it lets them go
    /// (<see cref="LetGo"/>); every window holding the folder shares them. Those held now are kept where they were held, those
    /// held anew all in the state folder (<see cref="HoldAsync"/> takes the folder's .passenger).</summary>
    public ProjectState Hold(string folder) => Hold(folder, null);

    /// <summary>A folder's own documents held as <see cref="Hold"/> holds them, those the person arranged in the folder's
    /// .passenger where the store keeps them there and the folder is trusted: made, with an earlier Passenger's documents
    /// moved in, in a Passenger the person sees, off the window's thread first (<see cref="PassengerFolder.Placed"/>).</summary>
    public async Task<ProjectState> HoldAsync(string folder)
    {
        UiThread.Check();
        if (projects.ContainsKey(folder) || !KeepsInFoldersAt(Root) || !WorkspaceTrust.Trusts(folder))
        {
            return Hold(folder);
        }
        string root = Root;
        PassengerPlace? place = await BackgroundWork.Run(() => PassengerFolder.Placed(root, folder));
        return Hold(folder, place);
    }

    private ProjectState Hold(string folder, PassengerPlace? place)
    {
        UiThread.Check();
        ProjectState documents = projects.TryGetValue(folder, out (ProjectState Documents, int Holds) held) ? held.Documents
            : new ProjectState(Root, folder, place);
        projects[folder] = (documents, held.Holds + 1);
        return documents;
    }

    /// <summary>A folder's documents, held in the state folder while it was untrusted, are in its .passenger from now on, joined
    /// with what that held: on the window's thread, for each window holding them to take before anything else changes them.</summary>
    public event Action<string, ProjectState, PassengerPlace>? Placed;

    /// <summary>The moves of folders just trusted under way, by folder.</summary>
    private readonly Dictionary<string, Task> placing = new(StringComparer.Ordinal);

    /// <summary>Has a folder held here, trusted since, keep its documents in its .passenger as one opened trusted does
    /// (<see cref="HoldAsync"/>), told as <see cref="Placed"/>. Done at once where they are there already, or stay in the
    /// state folder.</summary>
    public Task PlaceAsync(string folder)
    {
        UiThread.Check();
        if (placing.TryGetValue(folder, out Task? under))
        {
            return under;
        }
        if (!projects.TryGetValue(folder, out (ProjectState Documents, int Holds) held) || held.Documents.InFolder || !KeepsInFoldersAt(Root) || !WorkspaceTrust.Trusts(folder))
        {
            return Task.CompletedTask;
        }
        Task moving = MoveAsync(folder, held.Documents);
        if (!moving.IsCompleted)
        {
            placing[folder] = moving;
        }
        return moving;
    }

    private async Task MoveAsync(string folder, ProjectState was)
    {
        try
        {
            string root = Root;
            while (true)
            {
                was.Flush();
                object[] moved = was.Arranged;
                if (await BackgroundWork.Run(() => PassengerFolder.Placed(root, folder)) is not { } place)
                {
                    return;
                }
                ProjectState now = new(root, folder, place);
                await now.ReadAsync();
                if (!projects.TryGetValue(folder, out (ProjectState Documents, int Holds) held) || held.Documents != was || !WorkspaceTrust.Trusts(folder))
                {
                    return;
                }
                // What was set while they were read goes in too, told from what did by what moved.
                if (moved.SequenceEqual(was.Arranged, ReferenceEqualityComparer.Instance))
                {
                    projects[folder] = (now, held.Holds);
                    was.Leave();
                    Placed?.Invoke(folder, now, place);
                    return;
                }
            }
        }
        finally
        {
            placing.Remove(folder);
        }
    }

    /// <summary>The state folders taken as the person's own by a test (<see cref="TakeAsPersons"/>), canonical, with how many
    /// holds each has and how many of those take the Passenger for one nobody sees.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Holds, int Unseen)> TakenAsPersons = new(PathNames.Comparer);

    /// <summary>Whether the store at a folder keeps a folder's own documents in the folder's .passenger: the person's own
    /// (<see cref="IsPersons"/>), never one an agent's, a test's or a launched Passenger's own state names, which keeps them
    /// beside the rest. On any thread.</summary>
    public static bool KeepsInFoldersAt(string root) => IsPersons(root) || TakenAsPersons.ContainsKey(PathNames.Canonical(Path.GetFullPath(root)));

    /// <summary>Whether this Passenger makes a folder's .passenger, and moves an earlier Passenger's documents in, for the
    /// store at a folder: one the person sees alone, as what an agent's or a screenshot's moved would be old by the time the
    /// person opens the folder. On any thread.</summary>
    public static bool MovesIntoFoldersAt(string root) =>
        TakenAsPersons.TryGetValue(PathNames.Canonical(Path.GetFullPath(root)), out (int Holds, int Unseen) taken) ? taken.Unseen == 0 : !PassengerApp.ShowsNoWindow;

    /// <summary>A test's stand-in: the state folder <paramref name="root"/> taken as the person's own while the hold lasts,
    /// so the windows keeping state there keep each folder's documents in its .passenger; <paramref name="seen"/> false, by a
    /// Passenger nobody sees.</summary>
    public static IDisposable TakeAsPersons(string root, bool seen = true)
    {
        string taken = PathNames.Canonical(Path.GetFullPath(root));
        int unseen = seen ? 0 : 1;
        TakenAsPersons.AddOrUpdate(taken, (1, unseen), (_, held) => (held.Holds + 1, held.Unseen + unseen));
        return new PersonsHold(taken, unseen);
    }

    /// <summary>A state folder's hold as the person's own, let go once.</summary>
    private sealed class PersonsHold(string taken, int unseen) : IDisposable
    {
        private int ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0 && TakenAsPersons.AddOrUpdate(taken, (0, 0), (_, held) => (held.Holds - 1, held.Unseen - unseen)).Holds <= 0)
            {
                TakenAsPersons.TryRemove(taken, out _);
            }
        }
    }

    /// <summary>A window's hold on a folder's documents let go: the last one writes what is waiting and drops them, so a
    /// folder no window has open keeps nothing here.</summary>
    public void LetGo(string folder)
    {
        UiThread.Check();
        if (!projects.TryGetValue(folder, out (ProjectState Documents, int Holds) held))
        {
            return;
        }
        if (held.Holds > 1)
        {
            projects[folder] = (held.Documents, held.Holds - 1);
            return;
        }
        projects.Remove(folder);
        held.Documents.Flush();
        held.Documents.Dispose();
    }

    /// <summary>The folders whose documents the store holds now.</summary>
    public IReadOnlyCollection<string> Folders => projects.Keys;

    /// <summary>Writes every change still waiting, now.</summary>
    public void Flush()
    {
        Settings.Flush();
        documents.Flush();
        foreach ((ProjectState documents, _) in projects.Values)
        {
            documents.Flush();
        }
    }

    /// <summary>Writes, for 2 s at most, each change still waiting, of any document: one set a moment before, whose timer
    /// the process would not wait for, or one whose write failed (a program holding its file sharing no deletion).
    /// Passenger's last wait as it ends, after which no try would come.</summary>
    public static void LandWaiting() => StateFile.LandWaiting();

    /// <summary>The step from a file written before documents had versions to the first version, which has its shape.</summary>
    public static void Unversioned(JsonObject document)
    {
    }
}

/// <summary>A folder's documents. Those the person arranged or chose, in its .passenger where the folder keeps them there
/// (<see cref="Place"/>, <see cref="PassengerFolder"/>), else beside the rest: its window's workspace, breakpoints, bookmarks
/// and run configurations, Find in Files' scope, the Unit Tests window's view, its repository's first-time answers, favourite
/// branches, the Commit window's state, its games' muting, its endpoints' OpenAPI documents, publish profiles and DB Deck's
/// connections and consoles. In the state folder always (<see cref="Folder"/>): what a program measured or made (projects as
/// MSBuild last evaluated and built them, tests found, their results and the lines they run, the profiler's recordings), the person's consent (what its
/// .http requests may take, the tools its agents are always allowed, DB Deck's trusted host keys and sign-ins' servers), and
/// what the person last looked for, what ran on its connections, the consoles last used and their parameters' values. No layout: every folder opens on the
/// person's one (<see cref="StateStore.Layout"/>); the layout.json an earlier Passenger kept is passed over.</summary>
public sealed class ProjectState : IDisposable
{
    /// <summary>The files of <see cref="ProjectModels"/>, <see cref="ProjectBuilds"/> and <see cref="Workspace"/>.</summary>
    private const string ModelsFile = "projectModels.json", BuildsFile = "projectBuilds.json";

    /// <summary>The file of <see cref="RunSecrets"/>, beside the state folder's place's other documents.</summary>
    public const string RunSecretsFile = "runSecrets.json";

    /// <summary>The file of <see cref="ShareFiles"/>, beside the state folder's place's other documents.</summary>
    public const string ShareFilesFile = "shareFiles.json";

    /// <summary>The file of <see cref="Workspace"/>, which an older Passenger kept beside the state folder's place too.</summary>
    public const string WorkspaceFile = "workspace.json";

    /// <summary>The files of the documents kept where <see cref="Place"/> is, by their names, as the move in of an earlier
    /// Passenger's copies them (<see cref="PassengerFolder"/>).</summary>
    public const string BreakpointsFile = "breakpoints.json", BookmarksFile = "bookmarks.json", RunConfigurationsFile = "runConfigurations.json",
        FindFile = "find.json", UnitTestsFile = "unitTests.json", FirstTimeAnswersFile = "firstTimeAnswers.json", GitBranchesFile = "gitBranches.json",
        CommitFile = "commit.json", GodotFile = "godot.json", EndpointsFile = "endpoints.json", DatabaseFile = "database.json", PublishFile = "publish.json",
        ConsoleCopiesFile = "consoleCopies.json";

    /// <summary>Every file kept where <see cref="Place"/> is.</summary>
    public static IReadOnlyList<string> PlacedFiles { get; } = [WorkspaceFile, BreakpointsFile, BookmarksFile, RunConfigurationsFile, FindFile, UnitTestsFile,
        FirstTimeAnswersFile, GitBranchesFile, CommitFile, GodotFile, EndpointsFile, DatabaseFile, PublishFile];

    private readonly KeptDocuments documents;
    private readonly KeptDocuments? placed;
    private readonly KeptPaths? paths;

    /// <summary>Whether the folder's documents are others' now (<see cref="Leave"/>).</summary>
    private volatile bool left;

    /// <summary>A folder's documents, those it keeps in its .passenger at <paramref name="place"/> (null for none, all in the
    /// state folder at <paramref name="root"/>), their paths written from its top.</summary>
    internal ProjectState(string root, string folder, PassengerPlace? place = null)
    {
        Folder = FolderOf(root, folder);
        Place = place?.Documents ?? Folder;
        paths = place?.Paths;
        documents = new(Folder, gone: () => left);
        placed = place is null ? null : new(place.Documents, place.Paths);
        KeptDocuments arranged = placed ?? documents;
        ProjectModels = documents.Of<ProjectModelCache>(ModelsFile);
        ProjectBuilds = documents.Of<ProjectBuildCache>(BuildsFile);
        Workspace = arranged.Of<WorkspaceState>(WorkspaceFile, formerly: placed is null ? Folder + ".json" : null);
        Breakpoints = arranged.Of<BreakpointsState>(BreakpointsFile);
        Bookmarks = arranged.Of<BookmarksState>(BookmarksFile);
        RunConfigurations = arranged.Of<RunConfigurationsState>(RunConfigurationsFile);
        RunSecrets = placed is null ? null : documents.Of<RunSecretsState>(RunSecretsFile);
        Find = arranged.Of<FindScopeState>(FindFile);
        FindApart = placed is null ? Find : documents.Of<FindScopeState>(FindFile);
        UnitTests = arranged.Of<Testing.UnitTestsState>(UnitTestsFile);
        UnitTestResults = documents.Of<Testing.TestResultsState>("unitTestResults.json");
        RunnerFound = documents.Of<Testing.RunnerFoundState>("runnerFound.json");
        UncheckedPackages = documents.Of<Packages.UncheckedPackagesState>("uncheckedPackages.json");
        TestReach = documents.Of<Testing.TestReachState>("testReach.json");
        FirstTimeAnswers = arranged.Of<Settings.FirstTimeAnswersState>(FirstTimeAnswersFile);
        GitBranches = arranged.Of<ToolWindows.GitBranchesState>(GitBranchesFile);
        Commit = arranged.Of<Vcs.CommitState>(CommitFile);
        Godot = arranged.Of<Passenger.App.Godot.GodotState>(GodotFile);
        Endpoints = documents.Of<Passenger.App.Endpoints.EndpointsState>(EndpointsFile);
        EndpointDocuments = placed?.Of<Passenger.App.Endpoints.EndpointsState>(EndpointsFile) ?? Endpoints;
        Database = arranged.Of<Passenger.App.Database.DatabaseState>(DatabaseFile);
        DatabaseApart = placed is null ? Database : documents.Of<Passenger.App.Database.DatabaseState>(DatabaseFile);
        ConsoleCopies = placed is null ? null : documents.Of<Passenger.App.Database.ConsoleCopiesState>(ConsoleCopiesFile);
        Publish = arranged.Of<Run.PublishState>(PublishFile);
        AgentTools = documents.Of<Mcp.AgentToolsAllowedState>("agentTools.json");
        ShareFiles = documents.Of<ShareFilesState>(ShareFilesFile);
        Snapshots = documents.Of<Profiling.SnapshotsState>("snapshots.json");
    }

    /// <summary>The folder's place in the state folder, <c>workspaces/&lt;name&gt;-&lt;hash&gt;</c>.</summary>
    public string Folder { get; }

    /// <summary>Where the documents the person arranged or chose are: the folder's in its .passenger, else
    /// <see cref="Folder"/>.</summary>
    public string Place { get; }

    /// <summary>The copies of DB Deck's consoles (<see cref="Passenger.App.Database.ConsoleCopies"/>); null where the consoles are in the state folder themselves.</summary>
    public StateDocument<Passenger.App.Database.ConsoleCopiesState>? ConsoleCopies { get; }

    /// <summary>Whether the folder keeps its documents in its .passenger.</summary>
    public bool InFolder => placed is not null;

    /// <summary>The top the folder's .passenger is at, whose paths its documents are written from; null where it keeps them
    /// in the state folder.</summary>
    public string? Top => paths?.Top;

    /// <summary>Whether the folder's .passenger went with its top: nothing is written there, nor made again.</summary>
    public bool Gone => paths?.Gone == true;

    /// <summary>Where a store keeps an open folder's own things, <c>workspaces/&lt;name&gt;-&lt;hash&gt;</c>: its
    /// documents, and the profiler's snapshots of its programs, which a window keeps whether or not it keeps state.</summary>
    public static string FolderOf(string root, string folder)
    {
        string hash = FileNames.Hash(folder, 12);
        return Path.Combine(root, "workspaces", $"{Path.GetFileName(folder)}-{hash}");
    }

    /// <summary>The folder's projects as MSBuild last evaluated and built them at design time, as the store at
    /// <paramref name="root"/> keeps them now, each null where none is: read on any thread, holding none of the folder's
    /// documents, for the opening begun ahead of a window (<see cref="HeadStart"/>), which the window holds once
    /// it opens the folder; where the store is not this Passenger's to keep (<paramref name="ours"/> false, the person's),
    /// read with nothing there written (<see cref="StateDocument{T}.KeptUnwritten"/>).</summary>
    public static (ProjectModelCache? Evaluated, ProjectBuildCache? Built) CachesOf(string root, string folder, bool ours = true)
    {
        string kept = FolderOf(root, folder);
        string models = Path.Combine(kept, ModelsFile);
        string builds = Path.Combine(kept, BuildsFile);
        return ours ? (new StateDocument<ProjectModelCache>(models).KeptNow(), new StateDocument<ProjectBuildCache>(builds).KeptNow())
            : (StateDocument<ProjectModelCache>.KeptUnwritten(models), StateDocument<ProjectBuildCache>.KeptUnwritten(builds));
    }

    /// <summary>The build configuration the store at <paramref name="root"/> keeps chosen for the folder
    /// (<see cref="WorkspaceState.Build"/>), null where it keeps none: read on any thread with nothing there written, for the
    /// opening begun ahead of a window, which the window's own document holds once it opens the folder; from the folder's
    /// .passenger where a window on that store would read it there (<see cref="PassengerFolder.KeptIn"/>).</summary>
    public static KeptBuildChoice? ChoiceOf(string root, string folder) =>
        (PassengerFolder.KeptIn(root, folder) is { } kept
            ? StateDocument<WorkspaceState>.KeptUnwritten(Path.Combine(kept.Documents, WorkspaceFile), kept.Paths)
            : StateDocument<WorkspaceState>.KeptUnwritten(Path.Combine(FolderOf(root, folder), WorkspaceFile)))?.Build;

    /// <summary>The first-time questions' answers the store at <paramref name="root"/> keeps for the repository whose top the
    /// folder is, for a window keeping none of its state: read there with nothing written, what is set held in memory. On any
    /// thread.</summary>
    internal static StateDocument<Settings.FirstTimeAnswersState> AnswersUnwritten(string root, string folder) => PassengerFolder.KeptIn(root, folder) is { } kept
        ? new(Path.Combine(kept.Documents, FirstTimeAnswersFile), paths: kept.Paths, unwritten: true)
        : new(Path.Combine(FolderOf(root, folder), FirstTimeAnswersFile), unwritten: true);

    /// <summary>The file the store at <paramref name="root"/> keeps the folder's commits' state in (<see cref="Commit"/>), which
    /// a window keeping none of the folder's state reads the person's holds from, with how it writes its paths: in the
    /// folder's .passenger where a window on that store would read it there. On any thread, writing nothing.</summary>
    public static (string File, KeptPaths? Paths) CommitOf(string root, string folder) => PassengerFolder.KeptIn(root, folder) is { } kept
        ? (Path.Combine(kept.Documents, CommitFile), kept.Paths) : (Path.Combine(FolderOf(root, folder), CommitFile), null);

    /// <summary>The connections the store at <paramref name="root"/> keeps for the folder with the person's marks on them and
    /// on those found, for a window keeping none of its state, whose agent the marks hold all the same: null where none are
    /// kept. On any thread, writing nothing.</summary>
    internal static Database.DatabaseState? DatabasesOf(string root, string folder) => PassengerFolder.KeptIn(root, folder) is { } kept
        ? StateDocument<Database.DatabaseState>.KeptUnwritten(Path.Combine(kept.Documents, DatabaseFile), kept.Paths)
        : StateDocument<Database.DatabaseState>.KeptUnwritten(Path.Combine(FolderOf(root, folder), DatabaseFile));

    /// <summary>The editors' splits, tabs and carets, the recent files and the projects unloaded.</summary>
    public StateDocument<WorkspaceState> Workspace { get; }

    public StateDocument<BreakpointsState> Breakpoints { get; }

    public StateDocument<BookmarksState> Bookmarks { get; }

    /// <summary>The person's own run configurations and the one chosen.</summary>
    public StateDocument<RunConfigurationsState> RunConfigurations { get; }

    /// <summary>The secret values of the run configurations' variables, kept in the state folder apart from them where they are
    /// kept in the folder's .passenger; null where they are kept whole.</summary>
    public StateDocument<RunSecretsState>? RunSecrets { get; }

    /// <summary>Find in Files' scope: the one chosen last, and the project, directory and named scope it showed.</summary>
    public StateDocument<FindScopeState> Find { get; }

    /// <summary>What the person last looked for there, kept in the state folder apart from <see cref="Find"/> where that is
    /// kept in the folder's .passenger, and the same document elsewhere.</summary>
    public StateDocument<FindScopeState> FindApart { get; }

    /// <summary>Find in Files' scope with what was last looked for.</summary>
    public FindScopeState FindScope => FindScopeState.Joined(Find.Value, FindApart.Value);

    /// <summary>Keeps Find in Files' scope and what was last looked for, each where it is kept.</summary>
    public void KeepFindScope(FindScopeState scope)
    {
        if (FindApart == Find)
        {
            Find.Set(scope);
            return;
        }
        (FindScopeState shared, FindScopeState apart) = scope.Split();
        Find.Set(shared);
        // The scope the state folder keeps from before stays as it is, for an earlier Passenger opened again.
        FindScopeState before = FindApart.Value;
        FindApart.Set(before with { Query = apart.Query, Directory = apart.Directory ?? (before.Directory is { } was && FoundPaths.IsShares(was) ? null : before.Directory) });
    }

    /// <summary>How the Unit Tests window groups the folder's tests and which outcomes it shows.</summary>
    public StateDocument<Testing.UnitTestsState> UnitTests { get; }

    /// <summary>Each test's results as its last run left them, which the Unit Tests window shows until it runs again.</summary>
    public StateDocument<Testing.TestResultsState> UnitTestResults { get; }

    /// <summary>The tests a runner found by convention in each built test assembly, with the build they came from.</summary>
    public StateDocument<Testing.RunnerFoundState> RunnerFound { get; }

    /// <summary>The feed a restore's look for known vulnerabilities is still to be made up for, as it couldn't be reached.</summary>
    public StateDocument<Packages.UncheckedPackagesState> UncheckedPackages { get; }

    /// <summary>Which tests run which lines, as continuous testing last mapped them.</summary>
    public StateDocument<Testing.TestReachState> TestReach { get; }

    /// <summary>The first-time questions answered for the repository whose top this folder is, kept here for every folder
    /// opened inside it (<see cref="Settings.FirstTimeQuestions"/>).</summary>
    public StateDocument<Settings.FirstTimeAnswersState> FirstTimeAnswers { get; }

    /// <summary>What is kept of the profiler's recordings beside their traces, their names among it.</summary>
    public StateDocument<Profiling.SnapshotsState> Snapshots { get; }

    /// <summary>The branches marked and unmarked as favourites in the Git log.</summary>
    public StateDocument<ToolWindows.GitBranchesState> GitBranches { get; }

    /// <summary>Whether its commits are signed off, as the Commit window's Sign-off was last left.</summary>
    public StateDocument<Vcs.CommitState> Commit { get; }

    /// <summary>Whether its Godot games' audio is muted as their debugging starts.</summary>
    public StateDocument<Passenger.App.Godot.GodotState> Godot { get; }

    /// <summary>The environment variables and files outside the folder its .http requests may send, each to one host: the
    /// person's consent, kept in the state folder alone.</summary>
    public StateDocument<Passenger.App.Endpoints.EndpointsState> Endpoints { get; }

    /// <summary>The OpenAPI documents named for its web projects, kept with the documents the person arranged; the same
    /// document as <see cref="Endpoints"/> where the folder keeps them in the state folder.</summary>
    public StateDocument<Passenger.App.Endpoints.EndpointsState> EndpointDocuments { get; }

    /// <summary>DB Deck's connections made by hand, its consoles, marks and diagrams.</summary>
    public StateDocument<Passenger.App.Database.DatabaseState> Database { get; }

    /// <summary>What ran on the connections, the values given the consoles' parameters, the consoles last used, the host keys
    /// trusted for their tunnels and the servers their cloud sign-ins belong to: the person's trust and data, kept in the state folder apart from
    /// <see cref="Database"/> where that is kept in the folder's .passenger, and the same document elsewhere.</summary>
    public StateDocument<Passenger.App.Database.DatabaseState> DatabaseApart { get; }

    /// <summary>DB Deck's connections followed as others change their file in the folder's .passenger, for every window that has
    /// the folder open; null where they are kept in the state folder, which only the person's own windows write.</summary>
    public FollowedDocument<Passenger.App.Database.DatabaseState>? DatabaseFollowed =>
        placed is null ? null : databaseFollowed ??= new(Database, "DB Deck's connections");

    private FollowedDocument<Passenger.App.Database.DatabaseState>? databaseFollowed;

    /// <summary>Looks again whether a file others write too moved since it was last read, as a window comes in front.</summary>
    public void LookAgain() => databaseFollowed?.LookAgain();

    /// <summary>Writes what waits and is done with the documents, which others hold from now on: what is set in these after
    /// is written nowhere.</summary>
    public void Leave()
    {
        Flush();
        left = true;
        Dispose();
    }

    /// <summary>Lets go of the files followed, as the last window holding the folder's documents lets them go.</summary>
    public void Dispose()
    {
        databaseFollowed?.Dispose();
        databaseFollowed = null;
    }

    /// <summary>The publish profile each project last published with, which Publish Again publishes it with.</summary>
    public StateDocument<Run.PublishState> Publish { get; }

    /// <summary>The answers to agents' tool questions the person kept for the folder (Always for this folder).</summary>
    public StateDocument<Mcp.AgentToolsAllowedState> AgentTools { get; }

    /// <summary>The files on a share the person opened in the folder, which alone are asked of their hosts as it opens.</summary>
    public StateDocument<ShareFilesState> ShareFiles { get; }

    /// <summary>The folder's projects as MSBuild last evaluated them, which it opens on.</summary>
    public StateDocument<ProjectModelCache> ProjectModels { get; }

    /// <summary>The folder's projects' design-time builds, which Roslyn's server loads them from.</summary>
    public StateDocument<ProjectBuildCache> ProjectBuilds { get; }

    /// <summary>The values of the documents kept where <see cref="Place"/> is, a new one of each after a change.</summary>
    internal object[] Arranged => [Workspace.Value, Breakpoints.Value, Bookmarks.Value, RunConfigurations.Value, Find.Value, UnitTests.Value, FirstTimeAnswers.Value,
        GitBranches.Value, Commit.Value, Godot.Value, EndpointDocuments.Value, Database.Value, Publish.Value];

    /// <summary>Reads, off the UI thread and at once, the documents a folder's open restores, so the restore takes them in
    /// with no read of its own. Done at once for those read already.</summary>
    public Task ReadAsync() => Task.WhenAll(Workspace.ValueAsync(), Breakpoints.ValueAsync(), Bookmarks.ValueAsync(),
        RunConfigurations.ValueAsync(), (Task?)RunSecrets?.ValueAsync() ?? Task.CompletedTask, Find.ValueAsync(), FindApart.ValueAsync(), UnitTests.ValueAsync(), UnitTestResults.ValueAsync(), RunnerFound.ValueAsync(), UncheckedPackages.ValueAsync(),
        TestReach.ValueAsync(), GitBranches.ValueAsync(), Commit.ValueAsync(), Godot.ValueAsync(), Endpoints.ValueAsync(), EndpointDocuments.ValueAsync(), Database.ValueAsync(),
        DatabaseApart.ValueAsync(), Publish.ValueAsync(), AgentTools.ValueAsync(), ShareFiles.ValueAsync());

    /// <summary>Writes every change still waiting, now.</summary>
    public void Flush()
    {
        documents.Flush();
        placed?.Flush();
    }
}

/// <summary>The documents a store keeps in one folder, each made at its file there and written with the rest by
/// <see cref="Flush"/>, in the order made.</summary>
internal sealed class KeptDocuments(string folder, KeptPaths? paths = null, bool unwritten = false, Func<bool>? gone = null)
{
    private readonly List<Action> flushes = [];

    /// <summary>The document kept in the folder's file of that name (once in <paramref name="formerly"/>).</summary>
    public StateDocument<T> Of<T>(string file, string? formerly = null) where T : class, IStateDocument<T>, new()
    {
        StateDocument<T> made = new(Path.Combine(folder, file), formerly, paths, gone, unwritten);
        flushes.Add(made.Flush);
        return made;
    }

    /// <summary>Writes every change still waiting, now.</summary>
    public void Flush()
    {
        foreach (Action flush in flushes)
        {
            flush();
        }
    }
}
