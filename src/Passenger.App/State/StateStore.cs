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
        FirstTimeAnswers = documents.Of<Settings.FirstTimeAnswersState>("firstTimeAnswers.json");
        AgentOffers = documents.Of<Agents.AgentOffersState>("agentOffers.json");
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

    /// <summary>A folder's own documents, held for a window that has the folder open or is opening it until it lets them go
    /// (<see cref="LetGo"/>); every window holding the folder shares them.</summary>
    public ProjectState Hold(string folder)
    {
        UiThread.Check();
        ProjectState documents = projects.TryGetValue(folder, out (ProjectState Documents, int Holds) held) ? held.Documents : new ProjectState(Root, folder);
        projects[folder] = (documents, held.Holds + 1);
        return documents;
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

/// <summary>A folder's documents: what its window had open, its breakpoints, bookmarks, run configurations,
/// Find in Files' scope, the Unit Tests window's grouping and outcomes and its tests' last results, which tests run which
/// lines and the first-time questions answered for the repository it is the top of, the Git log's favourite branches, whether its Godot games start muted, what its .http requests may take from the
/// person's computer, the publish profile each project last published with, the agents' tool answers kept, and its projects as MSBuild last evaluated and
/// built them at design time. No layout: every folder opens on the person's one (<see cref="StateStore.Layout"/>), and the
/// layout.json an earlier Passenger kept here is passed over.</summary>
public sealed class ProjectState
{
    /// <summary>The files of <see cref="ProjectModels"/>, <see cref="ProjectBuilds"/> and <see cref="Workspace"/>.</summary>
    private const string ModelsFile = "projectModels.json", BuildsFile = "projectBuilds.json", WorkspaceFile = "workspace.json", CommitFile = "commit.json";

    private readonly KeptDocuments documents;

    internal ProjectState(string root, string folder)
    {
        Folder = FolderOf(root, folder);
        documents = new(Folder);
        ProjectModels = documents.Of<ProjectModelCache>(ModelsFile);
        ProjectBuilds = documents.Of<ProjectBuildCache>(BuildsFile);
        Workspace = documents.Of<WorkspaceState>(WorkspaceFile, formerly: Folder + ".json");
        Breakpoints = documents.Of<BreakpointsState>("breakpoints.json");
        Bookmarks = documents.Of<BookmarksState>("bookmarks.json");
        RunConfigurations = documents.Of<RunConfigurationsState>("runConfigurations.json");
        Find = documents.Of<FindScopeState>("find.json");
        UnitTests = documents.Of<Testing.UnitTestsState>("unitTests.json");
        UnitTestResults = documents.Of<Testing.TestResultsState>("unitTestResults.json");
        RunnerFound = documents.Of<Testing.RunnerFoundState>("runnerFound.json");
        TestReach = documents.Of<Testing.TestReachState>("testReach.json");
        FirstTimeAnswers = documents.Of<Settings.FirstTimeAnswersState>("firstTimeAnswers.json");
        GitBranches = documents.Of<ToolWindows.GitBranchesState>("gitBranches.json");
        Commit = documents.Of<Vcs.CommitState>(CommitFile);
        Godot = documents.Of<Passenger.App.Godot.GodotState>("godot.json");
        Endpoints = documents.Of<Passenger.App.Endpoints.EndpointsState>("endpoints.json");
        Database = documents.Of<Passenger.App.Database.DatabaseState>("database.json");
        Publish = documents.Of<Run.PublishState>("publish.json");
        AgentTools = documents.Of<Mcp.AgentToolsAllowedState>("agentTools.json");
    }

    /// <summary>The folder the documents are in.</summary>
    public string Folder { get; }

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
    /// opening begun ahead of a window, which the window's own document holds once it opens the folder.</summary>
    public static KeptBuildChoice? ChoiceOf(string root, string folder) =>
        StateDocument<WorkspaceState>.KeptUnwritten(Path.Combine(FolderOf(root, folder), WorkspaceFile))?.Build;

    /// <summary>The file the store at <paramref name="root"/> keeps the folder's commits' state in (<see cref="Commit"/>), which
    /// a window keeping none of the folder's state reads the person's holds from.</summary>
    public static string CommitOf(string root, string folder) => Path.Combine(FolderOf(root, folder), CommitFile);

    /// <summary>The editors' splits, tabs and carets, the recent files and the projects unloaded.</summary>
    public StateDocument<WorkspaceState> Workspace { get; }

    public StateDocument<BreakpointsState> Breakpoints { get; }

    public StateDocument<BookmarksState> Bookmarks { get; }

    /// <summary>The person's own run configurations and the one chosen.</summary>
    public StateDocument<RunConfigurationsState> RunConfigurations { get; }

    /// <summary>Find in Files' scope: the one chosen last, and the project, directory and named scope it showed.</summary>
    public StateDocument<FindScopeState> Find { get; }

    /// <summary>How the Unit Tests window groups the folder's tests and which outcomes it shows.</summary>
    public StateDocument<Testing.UnitTestsState> UnitTests { get; }

    /// <summary>Each test's results as its last run left them, which the Unit Tests window shows until it runs again.</summary>
    public StateDocument<Testing.TestResultsState> UnitTestResults { get; }

    /// <summary>The tests a runner found by convention in each built test assembly, with the build they came from.</summary>
    public StateDocument<Testing.RunnerFoundState> RunnerFound { get; }

    /// <summary>Which tests run which lines, as continuous testing last mapped them.</summary>
    public StateDocument<Testing.TestReachState> TestReach { get; }

    /// <summary>The first-time questions answered for the repository whose top this folder is, kept here for every folder
    /// opened inside it (<see cref="Settings.FirstTimeQuestions"/>).</summary>
    public StateDocument<Settings.FirstTimeAnswersState> FirstTimeAnswers { get; }

    /// <summary>The branches marked and unmarked as favourites in the Git log.</summary>
    public StateDocument<ToolWindows.GitBranchesState> GitBranches { get; }

    /// <summary>Whether its commits are signed off, as the Commit window's Sign-off was last left.</summary>
    public StateDocument<Vcs.CommitState> Commit { get; }

    /// <summary>Whether its Godot games' audio is muted as their debugging starts.</summary>
    public StateDocument<Passenger.App.Godot.GodotState> Godot { get; }

    /// <summary>The environment variables and files outside the folder its .http requests may send, each to one host.</summary>
    public StateDocument<Passenger.App.Endpoints.EndpointsState> Endpoints { get; }

    public StateDocument<Passenger.App.Database.DatabaseState> Database { get; }

    /// <summary>The publish profile each project last published with, which Publish Again publishes it with.</summary>
    public StateDocument<Run.PublishState> Publish { get; }

    /// <summary>The answers to agents' tool questions the person kept for the folder (Always for this folder).</summary>
    public StateDocument<Mcp.AgentToolsAllowedState> AgentTools { get; }

    /// <summary>The folder's projects as MSBuild last evaluated them, which it opens on.</summary>
    public StateDocument<ProjectModelCache> ProjectModels { get; }

    /// <summary>The folder's projects' design-time builds, which Roslyn's server loads them from.</summary>
    public StateDocument<ProjectBuildCache> ProjectBuilds { get; }

    /// <summary>Reads, off the UI thread and at once, the documents a folder's open restores, so the restore takes them in
    /// with no read of its own. Done at once for those read already.</summary>
    public Task ReadAsync() => Task.WhenAll(Workspace.ValueAsync(), Breakpoints.ValueAsync(), Bookmarks.ValueAsync(),
        RunConfigurations.ValueAsync(), Find.ValueAsync(), UnitTests.ValueAsync(), UnitTestResults.ValueAsync(), RunnerFound.ValueAsync(), TestReach.ValueAsync(), GitBranches.ValueAsync(), Commit.ValueAsync(),
        Godot.ValueAsync(), Endpoints.ValueAsync(), Database.ValueAsync(), Publish.ValueAsync(), AgentTools.ValueAsync());

    /// <summary>Writes every change still waiting, now.</summary>
    public void Flush() => documents.Flush();
}

/// <summary>The documents a store keeps in one folder, each made at its file there and written with the rest by
/// <see cref="Flush"/>, in the order made.</summary>
internal sealed class KeptDocuments(string folder)
{
    private readonly List<Action> flushes = [];

    /// <summary>The document kept in the folder's file of that name (once in <paramref name="formerly"/>).</summary>
    public StateDocument<T> Of<T>(string file, string? formerly = null) where T : class, IStateDocument<T>, new()
    {
        StateDocument<T> made = new(Path.Combine(folder, file), formerly);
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
