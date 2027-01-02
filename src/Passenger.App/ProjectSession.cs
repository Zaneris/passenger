using Passenger.App.CSharp;
using Passenger.App.Aspire;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.LiveTree;
using Passenger.App.Packages;
using Passenger.App.Navigation;
using Passenger.App.Profiling;
using Passenger.App.Run;
using Passenger.App.Run.Devices;
using Passenger.App.State;
using Passenger.App.Testing;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Profiler;
using Passenger.Workspace;
using Passenger.Workspace.CustomTools;
using Passenger.Xaml.Projects;
using NameReach = Passenger.Languages.CSharp.NameReach;

namespace Passenger.App;

/// <summary>What a window lends each session it makes: its editors (whose open files the session's services follow),
/// where its state and Local History are kept, how folders are watched, the warm language server it may take up, the
/// consoles, Debug window and tests tree its runners, debugger and test runner write to, the build a test run starts
/// with, the tab of the Terminal window a program the debugger launches there runs in, the settings as they stand (the
/// Node.js the web language servers run on, whether remote JSON schemas are downloaded), the window's work under way,
/// which Git's operations and test runs show themselves in, and the container engine the folder's containers run
/// on.</summary>
public sealed record SessionSetup(
    EditorArea Editors,
    string StateFolder,
    HistoryKeeping HistoryKeeping,
    FolderWatching Watching,
    Func<bool> SolutionWide,
    WarmServer? WarmServer,
    ToolViews Views,
    Func<IReadOnlyList<string>, CancellationToken, Task<BuildOutcome>> BuildForTests,
    Func<LaunchPlan, Dap.RunInTerminalArguments, Task<TerminalRun>> RunForDebugger,
    Func<Settings.AppSettings> Settings,
    ActionWork Work,
    Func<Containers.ContainerEngine> Engine)
{
    /// <summary>Where the Dockerfile server asks for image tags in Docker Hub's place: the window's.</summary>
    public Uri? DockerHub { get; init; }

    /// <summary>The user folders every Godot the session starts keeps in place of the person's: the window's.</summary>
    public IReadOnlyDictionary<string, string>? GodotEnvironment { get; init; }

    /// <summary>Whether the session starts the C# language server: the window's <see cref="MainWindow.StartsLanguageServer"/>.</summary>
    public bool StartsLanguageServer { get; init; } = true;

    /// <summary>Whether opening a GDScript starts Godot's headless editor for it: the window's <see cref="MainWindow.GodotHeadlessAtOpen"/>.</summary>
    public bool GodotHeadlessAtOpen { get; init; }

    /// <summary>Whether nobody sees the window, whose Godot then runs headless: the window's <see cref="MainWindow.Unseen"/>.</summary>
    public bool Unseen { get; init; }

    /// <summary>Where the container tools come from that reach a program in a container: the window's.</summary>
    public required Func<Containers.ContainerToolsSource> ContainerTools { get; init; }

    /// <summary>Where the debugger's hosts for programs of another processor come from: the window's.</summary>
    public required Func<Debugging.DebuggerHosts> DebuggerHosts { get; init; }

    /// <summary>The opening of a folder begun as the process started, which the session that opens that folder takes up:
    /// the first of a windowless Passenger's window.</summary>
    public HeadStart? HeadStart { get; init; }
}

/// <summary>Projects whose evaluation landed, as the workspace now has them, and whether which projects hold tests (or the
/// preprocessor symbols their code is read with), or what packages the projects reference, changed with them.</summary>
public sealed record EvaluatedProjects(IReadOnlyList<ProjectModel> Projects, bool TestsChanged, bool PackagesChanged);

/// <summary>One folder or solution open in a window, or a window's nothing before one opens: what the folder has (its
/// solution read, its files indexed and watched, Local History, run configurations, breakpoints, bookmarks, the last
/// build's problems, recent files and the places Back goes to, what it keeps in the store) and what it runs (the language
/// server, Git, its builds and programs, one in the terminal, the debugger, the profiler's run, its tests), made as the
/// folder opens and ended together as it is left (<see cref="LeaveAsync"/>) or its window closes (<see cref="CloseAsync"/>),
/// so nothing of one folder outlives it into the next. The window builds its controllers over the session it has and binds
/// its views to it. A UI-thread object.</summary>
public sealed class ProjectSession : IAsyncDisposable
{
    private readonly SessionSetup setup;

    /// <summary>Bumped by each read of the folder, so a walk for projects that lands after a later read is dropped.</summary>
    private int reads;

    private Task? ending;
    private bool closing;

    /// <summary>The opening of the folder begun as the process started, until the first walk for its projects has landed:
    /// what the session has not taken of it by then is ended.</summary>
    private HeadStart? ahead;

    /// <summary>What the folder's watcher saw before the session made its C# service, while a server started ahead (which
    /// may have read the files already) waited for it.</summary>
    private HeldChanges? unheardAhead;

    /// <summary>The folder held as one the IDE works in, so a path inside it found in a console is asked of the disk
    /// even on a share (<see cref="FoundPaths.Reach"/>).</summary>
    private readonly IDisposable? reached;

    private ProjectSession(SessionSetup setup, string? folder)
    {
        this.setup = setup;
        Folder = folder;
        reached = folder is null ? null : FoundPaths.Reach(folder);
        Volume = folder is null ? null : RemoteVolume.Of(folder);
        Volume?.Back += OnVolumeBack;
        Volume?.Gone += OnVolumeGone;
        worksOn = Volume?.Work();
        Configurations = new RunConfigurations(folder, () => Workspace);
        // Made again as the projects are read, evaluated, unloaded or a single-file AppHost comes: what the folder holds too.
        Configurations.Changed += (_, _) => FollowHolds(projects: true);
        Configurations.Changed += (_, _) => ComposeDotnet.Follow(Configurations.All, Configurations.Chosen);
        // The folder's AppHosts of another language came or went: the open files are read again for them.
        Configurations.Changed += (_, _) =>
        {
            if (!ReferenceEquals(appHostsChecked, Configurations.SingleFileAppHosts))
            {
                appHostsChecked = Configurations.SingleFileAppHosts;
                AppHostChecks.Changed();
                FollowSecrets();
            }
        };
        // A secrets file written by another program (dotnet user-secrets set, aspire secret set): what reads its keys is looked at again.
        Secrets.Changed += _ =>
        {
            CSharp?.ConfigurationChanged();
            AppHostChecks.Changed();
        };
        Aspire = new AspireController(this, setup.StateFolder);
        Aspire.Inspected = app => Reloaded(app);
        StaleAnalyzers = new StaleAnalyzers(() => Projects);
        AspireFiles = new AspireFiles(this);
        // A service an AppHost came to name, or ceased to: its files, configuration and folder beside the open one follow.
        AspireFiles.ServicesChanged += (_, _) =>
        {
            CSharp?.AspireRolesChanged();
            CSharp?.ConfigurationChanged();
            FollowReach();
            LendTrust();
        };
        // An AppHost of another language read again, from the disk or as it is typed in: its services' help follows what it gives them.
        AspireFiles.ScriptsRead += (_, _) => CSharp?.AspireGraphChanged();
        NodeFiles = new Web.NodeFiles(this);
        EditorConfigs = new Settings.FolderEditorConfigs(this);
        Builder = new ProcessRunner(setup.Views.Build, builds: true);
        Runner = new ProcessRunner(setup.Views.Run, takesInput: true);
        Tests = new TestController(setup.Views.TestTree, setup.BuildForTests, () => Projects, () => Workspace, line => setup.Views.Build.Say(line))
        {
            Work = setup.Work,
            OpenTexts = setup.Editors.Texts,
            Refused = () => Trusted ? null : Refusals.Untrusted,
            // The Godot Run starts the game on, found off the window's thread, with the window's user folders for Godot.
            GodotVariables = cancel => BackgroundWork.Run(() => GodotTestRuns.Variables(setup.Settings().GodotExecutable,
                setup.GodotEnvironment ?? new Dictionary<string, string>(), setup.Settings().GodotTestsWindowed && !setup.Unseen), cancel),
            GodotFolders = () => [.. Workspace?.GodotGames ?? [], .. Projects.Select(p => p.NamedGodotFolder).OfType<string>()],
            // A device test project's app runs where Run runs its project, held there as Run's, a simulator booted shut down with the folder.
            Devices = new DeviceTestHosts(project => Targets.InForce(project), project => ProjectModels.Properties(Workspace, project), setup.Unseen, Booted,
                (project, platform, targets) => UiThread.Post(() =>
                {
                    if (!IsEnded)
                    {
                        Targets.List(project, platform, targets);
                    }
                }), (name, app) => UiThread.InvokeAsync<DeviceStart?>(() => IsEnded ? null : StartsOnDevice(name, app))),
        };
        Tests.Finder.StateFolder = setup.StateFolder;
        Continuous = new ContinuousTests(Tests, () => Projects, () => Workspace, line => setup.Views.Build.Say(line))
        {
            Work = setup.Work,
            Refused = () => Trusted ? null : Refusals.Untrusted,
            // Its builds and runs' copies, a cache of the folder's in Passenger's state, never in the folder.
            Root = folder is null ? null : Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "continuous", FileNames.Hash(folder, 12)),
        };
        ContinuousTests.PruneOnce(Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "continuous"));
        // What earlier versions downloaded from their releases or unpacked of what they carried, once no Passenger of theirs runs.
        Updates.ReleaseAssets.PruneOnce(setup.ContainerTools().Cache);
        Updates.ReleaseAssets.PruneOnce(setup.DebuggerHosts().Cache);
        Updates.ReleaseAssets.PruneOnce(Database.DuckDbNative.Current.Cache);
        Updates.ReleaseAssets.PruneOnce(Passenger.App.Web.WebServerPackages.Cache);
        Containers = new Containers.FolderContainers(folder, setup.Engine());
        Vcs.Work = setup.Work;
        Vcs.Watching = setup.Watching;
        // A XAML file's localized strings read from the .resx and XLIFF files as the editor has them.
        Xaml.Snapshots = () => setup.Editors.Texts().Open;
        Xaml.Evaluations = path => evaluations.GetValueOrDefault(path);
        Xaml.Server = () => CSharp?.Session;
        Xaml.Listed = path => ProjectOf(path)?.Path;
        Xaml.Sites = path => Workspace?.WebSites.Select(s => s.Folder).Where(f => PathNames.Within(path, f)).MaxBy(f => f.Length);
        Xaml.OpenFolder = () => Folder;
        Xaml.Projects = () => [.. Projects.Select(p => p.Path).Where(p => p.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))];
        Xaml.LibraryFiles = new Xaml.SourceLink(() => setup.Settings().SymbolServersInForce());
        Models.ChosenFrameworkOf = Frameworks.Named;
        Frameworks.Changed += (_, project) => FollowFramework(project);
        BuildChoices.Changed += (_, _) => FollowBuildChoice();
        GodotScenes = new Godot.GodotSceneIndex { Texts = setup.Editors.Texts, Files = () => (Index.Root, Index.Files), FilesWhole = () => Index.IsWhole, GameOf = GodotOf };
        UnityAssets = new Unity.UnityAssetIndex { Texts = setup.Editors.Texts };
        // Where a GoDotTest game's tests start: read from its scenes and the C# their nodes run.
        Tests.GoDotStartOf = project => UiThread.InvokeAsync(async () => Godot.GodotScripts.ProjectOf(project) is { } folder
            ? await GoDotStartAsync(await GodotScenes.ScenesAsync(folder), await GoDotChosenAsync(project),
                Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } game ? Passenger.App.CSharp.CompilationSymbols.Of(game) : null)
            : Testing.GoDotTests.Start.Main);
        Stylesheets = new Web.PageStylesheets
        {
            Texts = setup.Editors.Texts,
            Files = () => (Index.Root, Index.Files),
            Projects = () => Projects,
            Remote = new Web.RemoteStylesheets(() => setup.Settings().DownloadStylesheets),
            Settled = async cancel =>
            {
                await EvaluatedAsync(cancel);
                await Index.LandedAsync(cancel);
            },
        };
        Stylesheets.Changed += (_, _) =>
        {
            CSharp?.StylesheetsChanged();
            Web?.StylesheetsChanged();
        };
        GodotScenes.Changed += (_, _) => CSharp?.GodotScenesChanged();
        UnityAssets.SettingsChanged += (_, _) =>
        {
            CSharp?.UnitySettingsChanged();
            UnityChecks.Changed();
        };
        UnityEditors.EditorsChanged += (_, _) => UnityChecks.Changed();
        WorkspaceChanged += (_, _) => UnityChecks.Changed();
        GodotApis = new Godot.GodotEngineApis(() => setup.Settings().GodotExecutable, () => setup.GodotEnvironment);
        GodotShaderChecker = new Godot.GodotShaderChecker(GodotApis);
        GodotShaders = new Godot.GodotShaderMarks(GodotScenes, GodotOf, GodotShaderChecker);
        GodotScriptTypes = new Godot.GodotScriptTypes(GodotScenes, GodotOf, GodotApis,
            document => Web?.For(document));
        GodotMarks = new Godot.GodotSceneMarks(GodotScenes, GodotOf, () => CSharp, setup.Editors.Commands)
        {
            Godot = () => setup.Settings().GodotExecutable,
            Shaders = GodotShaderChecker,
        };
        GodotScenes.Changed += (_, _) => GodotFilesChanged();
        GodotScenes.CodeChanged += (_, _) => GodotMarks.CodeWritten();
        Debug = new DebugController(setup.Editors, setup.Views.Debug)
        {
            RunInTerminal = setup.RunForDebugger,
            Folder = folder,
            Own = () => folder is null ? Reached : [folder, .. Reached],
            Server = () => CSharp?.Session,
            ServerOf = document => CSharp?.For(document)?.Lsp,
            Reads = () => Workspace,
            HotReloadOn = () => setup.Settings().HotReloadWhileDebugging,
            Hosts = setup.DebuggerHosts,
            HotReloadOnSave = () => setup.Settings().HotReloadOnSave,
            ShowsElapsed = setup.Settings().ShowElapsedAtStops,
            GreysAhead = setup.Settings().GreyCodeAhead,
            JustMyCode = setup.Settings().JustMyCode,
            RecordsCalls = setup.Settings().RecordCalls,
            CallsASecond = setup.Settings().RecordedCallsASecond,
            SymbolServers = () => setup.Settings().SymbolServersInForce(),
            KeptText = KeptTextAsync,
            // A game's own session, or the GDScript tab beside its C#'s.
            ReloadsScripts = scripts => games.Any(g => g.ReloadsScripts
                && (g.Debugged == scripts || (g.Debugged is not null && Debug?.TabOf(scripts)?.Name == DebugController.ScriptsTab(g.Name)))),
        };
        // Before any other hears it, an app inspected is one Live Visual Tree serves.
        LiveAppChanged += (_, _) => FollowHolds(projects: false);
        InspectedChanged += (_, _) => FollowHolds(projects: false);
        Debug.SelectionChanged += (_, _) =>
        {
            Aspire.SelectDebugger(Debug.Chosen);
            LiveAppChanged?.Invoke(this, EventArgs.Empty);
            InspectedChanged?.Invoke(this, EventArgs.Empty);
        };
        Aspire.Changed += (_, _) =>
        {
            LiveAppChanged?.Invoke(this, EventArgs.Empty);
            InspectedChanged?.Invoke(this, EventArgs.Empty);
        };
        // Kept with the folder from Keep on, while the window keeps state.
        Debug.Breakpoints.Changed += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.Breakpoints.ExceptionsChanged += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.Breakpoints.BindingErrorsChanged += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.Breakpoints.MethodsChanged += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.Breakpoints.Pins.Changed += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.Breakpoints.Pins.Moved += (_, _) => State?.Breakpoints.Set(Debug.Breakpoints.Capture());
        Debug.TabsChanged += (_, _) => OnDebugTabsChanged();
        Debug.TabsChanged += (_, _) => FollowHolds(projects: false);
        Debug.StateChanged += (_, _) => FollowHolds(projects: false);
        Debug.AllEnded += (_, _) => FollowHolds(projects: false);
        Bookmarks.Changed += (_, _) => State?.Bookmarks.Set(Bookmarks.Capture());
        Bookmarks.Changed += (_, _) => FollowBookmarks();
        // What a Git operation changes in the files is one change set of the folder's Local History, under its name.
        Vcs.Activity = name => LocalHistory?.During(name.Shown);
        Vcs.ActivityOver = (name, files) => LocalHistory?.OverOwn(name.Shown, files);
        Vcs.LookFirst = paths => LookFirstAsync(Vcs, paths);
        Vcs.Changed += (_, _) => HeldBack.Follow(Vcs);
        Vcs.Blamed += (_, document) => Blamed?.Invoke(this, document);
        Models.Changed += (_, changed) => OnEvaluated(changed);
        PackagesFolders = new PackagesFolderRestores(this, Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "packagesConfig"));
        UncheckedPackages = new UncheckedPackages(this);
        RestoreTurns restores = setup.HeadStart?.Restores ?? new();
        restores.OpeningChanged += () => UiThread.Post(() => CSharp?.WaitsForRestore(restores.Opening));
        restores.UncheckedChanged += () => UiThread.Post(() => UncheckedPackages.LookAgain());
        Packages = new FolderPackages(() => Projects, () => Solution?.Path is { } solution ? Path.GetDirectoryName(solution) : Folder, restores)
        {
            Work = setup.Work,
            Unread = () => Trusted ? null : Refusals.Untrusted,
            SaveFirst = setup.Editors.SaveAllLandedAsync,
            Commands = setup.Editors.Commands,
            History = () => LocalHistory,
            UnityProject = () => Workspace?.Unity,
            LeftOut = () => LeftOut,
            Classic = new ClassicPackagesOf(() => Solution?.Path is { } solution ? Path.GetDirectoryName(solution) : null,
                () => Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "packagesConfig"), (project, say) => PackagesFolders.BringAsync([project], say, CancellationToken.None)),
        };
        MissingNatives = new MissingNatives(() => Projects, Packages);
        AotReadiness = new AotReadiness(() => (Folder, Workspace, Projects), setup.StateFolder, () => setup.Settings().AnalyzeForAot);
        UnstatedPackages = new UnstatedPackages(() => Projects, Packages, AotReadiness.Whole);
        MissingAotTools = new MissingAotTools(() => (Folder, Workspace, Projects), setup.StateFolder);
        AotProblems = new AotProblems(this, setup.Editors);
        EfProjects = new Migrations.EfProjects(Packages.RestoredSince);
        EfProjects.Landed += (_, _) => FollowHolds(projects: true);
        MSBuild = new MSBuild.MSBuildService(() => Folder, () => Workspace)
        {
            Feed = () => Packages.FeedAsync(null),
            Vulnerabilities = () => Packages.VulnerabilitiesAsync(),
            Brought = path => Projects.FirstOrDefault(p => PathNames.Same(p.Path, path)) is { } project ? Packages.BroughtAsync(project)
                : Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<Passenger.Packages.TransitiveUse>>>(new Dictionary<string, IReadOnlyList<Passenger.Packages.TransitiveUse>>()),
            ReadDeprecations = Packages.DeprecationsReadAsync,
            Deprecated = Packages.DeprecationOf,
            Layers = () => Layers,
            MissingNatives = project => MissingNatives.Of(project),
            Unstated = project => UnstatedPackages.Of(project),
        };
        DesignTimeBuilds = new ProjectBuilds(LoadOrderAsync, () => Workspace, () => opensOn)
        {
            Restores = restores,
            Cache = Passenger.App.State.StateStore.CacheIn(setup.StateFolder),
            Checks = Models.Checks,
        };
        Models.MadeBy = project => madeTaken.GetValueOrDefault(project) ?? [];
        madeLanded = new Passenger.Editor.Debounce(MadeLanding, () =>
        {
            TakeMade();
            return Task.CompletedTask;
        });
        DesignTimeBuilds.MadeChanged += madeLanded.Restart;
    }

    /// <summary>How long the design-time builds landing pause before the projects take what they made, a round's once.</summary>
    private static readonly TimeSpan MadeLanding = TimeSpan.FromMilliseconds(200);

    /// <summary>Takes what the design-time builds made into the projects once their landing pauses (<see cref="TakeMade"/>).</summary>
    private readonly Passenger.Editor.Debounce madeLanded;

    /// <summary>The projects whose builds at design time made other code than their models held, which hold it from now on:
    /// what the Solution view shows of it and the searches take.</summary>
    public event EventHandler<IReadOnlyList<ProjectModel>>? ProjectsBuilt;

    /// <summary>The code each project's builds made as its model last took it (<see cref="TakeMade"/>), by its path: what an
    /// evaluation taken in meanwhile gives its model too, so the window is told of every change of it.</summary>
    private readonly Dictionary<string, IReadOnlyList<Passenger.Host.EvaluatedItem>> madeTaken = new(StringComparer.Ordinal);

    /// <summary>The design-time builds known changed: each project whose builds made other code than its model holds takes
    /// it, an open file of it is read-only from now on, and the window hears whose changed.</summary>
    private void TakeMade()
    {
        if (IsEnded || workspace is not { } before)
        {
            return;
        }
        Dictionary<string, ProjectModel> changed = new(StringComparer.Ordinal);
        foreach (ProjectModel project in before.Projects)
        {
            IReadOnlyList<Passenger.Host.EvaluatedItem> built = DesignTimeBuilds.MadeBy(project.Path);
            if (!built.SequenceEqual(madeTaken.GetValueOrDefault(project.Path) ?? []))
            {
                madeTaken[project.Path] = built;
                changed[project.Path] = project with { Made = built };
            }
        }
        foreach (string gone in madeTaken.Keys.Except(before.Projects.Select(project => project.Path), StringComparer.Ordinal).ToList())
        {
            madeTaken.Remove(gone);
        }
        FollowMade(madeTaken.Values.SelectMany(made => made).Select(made => made.Path));
        if (changed.Count > 0)
        {
            workspace = before.WithProjects(project => changed.GetValueOrDefault(project.Path, project));
            // The XAML of a project whose builds wrote other code reads the assembly attributes MSBuild writes from it.
            FollowEvaluations();
            ProjectsBuilt?.Invoke(this, [.. changed.Values]);
        }
        Xaml.MadeWritten();
    }

    /// <summary>The files its projects' builds made, in place of those named before, the open ones read-only as they say now.</summary>
    private void FollowMade(IEnumerable<string> made)
    {
        if (BuiltCode.Learn(this, made))
        {
            foreach (OpenDocument document in setup.Editors.Documents)
            {
                document.FollowWhereItLies();
            }
        }
    }

    /// <summary>A window's session with no folder open: files may still be open, alone.</summary>
    public static ProjectSession None(SessionSetup setup) => new(setup, null);

    /// <summary>Opens a folder (canonical) with its solution read, or the one named, or none: its Local History, index and
    /// watcher, its configurations, and the language server on its projects; one without a solution (or whose solution
    /// does not read, <paramref name="unread"/>) is walked for them. The projects are as the folder's cache in the store
    /// has them (<paramref name="kept"/>, when the window keeps state) until MSBuild has evaluated them again (<see
    /// cref="Evaluate"/>).</summary>
    public static ProjectSession Open(SessionSetup setup, string folder, string? named, WorkspaceModel? withSolution, UnreadSolution? unread,
        ProjectState? kept = null)
    {
        bool trusted = WorkspaceTrust.Trusts(folder);
        HeadStart? ahead = trusted && setup.HeadStart is { } head && PathNames.Same(head.Folder, folder)
            && (head.Named is null ? named is null : named is not null && PathNames.Same(head.Named, named)) ? head : null;
        ProjectSession session = new(setup, folder)
        {
            NamedSolution = named,
            LocalHistory = History.LocalHistory.Open(folder, setup.StateFolder, setup.HistoryKeeping),
            ahead = ahead,
            Trusted = trusted,
        };
        session.LocalHistory.KeepsNew = setup.Settings().KeepLocalHistory;
        session.LocalHistory.Ignored = session.Ignored;
        session.Vcs.HistoryChanged += (_, _) => session.Ignored.Forget();
        // Where the log's timing of the language server's start (CSharpService) begins.
        IdeErrors.Write($"Opened {folder}{(withSolution is { } read && read.OpenedAs != folder ? $" with {Path.GetFileName(read.OpenedAs)}" : string.Empty)}"
            + (trusted ? string.Empty : ", not trusted: none of its code runs"));
        // The build configuration it kept, which its evaluations and design-time builds are made under from the start.
        if (kept is not null)
        {
            session.BuildChoices.Take(kept.Workspace.Value);
        }
        // A folder without a solution has no projects until the walk for them lands: none to load, run or build meanwhile.
        session.reads++;
        session.Models.Open(folder, kept?.ProjectModels, ahead?.Evaluations);
        session.openedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        // The folder as read ahead, its projects walked for already, when that read has landed.
        WorkspaceModel opening = ahead?.Read is { IsCompletedSuccessfully: true } walked ? walked.Result
            : withSolution ?? new WorkspaceModel(folder, null, []) { Unread = unread };
        OpenedByPerson(opening);
        // A Unity project's as Unity compiled it, else the one chosen ahead where none was kept, which its first evaluations and design-time builds are made in.
        session.BuildChoices.Opens(opening, ahead?.Choice is { IsCompletedSuccessfully: true } chosen ? chosen.Result : null);
        session.Workspace = session.Models.Apply(opening);
        // Its projects' design-time builds as kept, or as begun ahead, which its language server loads: once it has the configuration they stand for.
        session.DesignTimeBuilds.Open(folder, kept?.ProjectBuilds, ahead?.Builds);
        ahead?.PackagesBroughtBy(session.PackagesFolders.FirstLook);
        session.DesignTimeBuilds.RestoresFirst = ahead is null ? session.RestoreFirstAsync : null;
        session.TakeFilter(session.Workspace);
        session.TimeSolutionView();
        session.Configurations.Configure(session.Projects);
        // The single-file AppHosts are found among the files the index's walk lists, never by a walk of their own.
        session.Index.Walked += (_, _) => session.AspireFiles.Walked(folder, session.Index.Files);
        session.Index.Changed += (_, change) => session.AspireFiles.CameAndWent(folder, change.Came, change.Gone);
        // The Node packages too, their scripts run configurations.
        session.Index.Walked += (_, _) => session.NodeFiles.Walked(folder, session.Index.Files);
        session.Index.Changed += (_, change) => session.NodeFiles.CameAndWent(folder, change.Came, change.Gone);
        // And the .editorconfig files Settings says the keys of.
        session.Index.Walked += (_, _) => session.EditorConfigs.Walked();
        session.Index.Changed += (_, change) => session.EditorConfigs.CameAndWent(change.Came, change.Gone);
        // And the files a tool window stands for by their names: .http and .rest files, compose files, Dockerfiles.
        session.Index.Walked += (_, _) => IdeErrors.Observe(session.LookAtFilesAsync(session.Index.Files));
        session.Index.Changed += (_, change) => session.HeldFilesCameOrWent(change.Came, change.Gone);
        // And the projects, programs and Godot projects come or gone, alone or with their folders, which the folder is read again for.
        session.Index.Changed += (_, change) => session.ProjectsCameOrWent(change.Came, change.Gone);
        session.Index.Build(folder);
        session.Watcher = new FolderWatcher(folder, setup.Watching);
        session.Web = new Web.WebLanguages(folder, setup.Settings, setup.Engine)
        {
            DockerHub = setup.DockerHub, GodotEnvironment = setup.GodotEnvironment ?? new Dictionary<string, string>(), Stylesheets = session.Stylesheets,
            GodotHeadlessAtOpen = setup.GodotHeadlessAtOpen, ReadAsConfiguration = path => AppSettingsFiles.Is(path, session.SettingsLoaded),
            FSharpState = Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "fsautocomplete", FileNames.Hash(folder, 12)),
        };
        // A compose file's check reads what each .NET service's project reads, once the language server has loaded it.
        session.Web.Checks.Code = () => new Containers.ComposeCode(session.Projects, session.CSharp is { IsReady: true } csharp ? csharp.Session : null);
        session.Web.Checks.GapsChanged += (_, _) => session.CSharp?.ComposeGapsChanged();
        return session;
    }

    /// <summary>The folder open, canonical; null for a window with none.</summary>
    public string? Folder { get; }

    /// <summary>The volume of another machine's the folder lies on; null for this machine's own.</summary>
    public RemoteVolume? Volume { get; }

    /// <summary><see cref="Volume"/>, away, is back; on the window's thread.</summary>
    public event EventHandler? VolumeBack;

    /// <summary><see cref="Volume"/> isn't answering any more; on the window's thread.</summary>
    public event EventHandler? VolumeGone;

    private void OnVolumeGone() => UiThread.Post(() =>
    {
        if (!IsEnded)
        {
            VolumeGone?.Invoke(this, EventArgs.Empty);
        }
    });

    /// <summary>The session's hold on its volume (<see cref="RemoteVolume.Work"/>); null on this machine's own.</summary>
    private readonly IDisposable? worksOn;

    private void OnVolumeBack() => UiThread.Post(() =>
    {
        if (!IsEnded)
        {
            VolumeBack?.Invoke(this, EventArgs.Empty);
        }
    });

    /// <summary>Whether what a read of the folder found says anything, its volume having answered after it
    /// (<see cref="RemoteVolume"/>); off the window's thread.</summary>
    private bool Answered() => Volume?.Answers() != false;

    /// <summary>The folder's layer rules, as the window last read its passenger-layers.json (<see cref="DependencyMap.LayersFile"/>);
    /// none while it has none, or the file cannot be read.</summary>
    public Roslyn.Extension.LayerRules? Layers { get; set; }

    /// <summary>Whether the folder is trusted (<see cref="WorkspaceTrust"/>), as it was as it opened or once trusted since
    /// (<see cref="Trust"/>). Untrusted, the session runs none of its code: no evaluation or design-time build of its
    /// projects, no C# language server, no reading of its build configurations; its builds, runs, tests and previews are
    /// refused (<see cref="Refusals.Untrusted"/>). A session with no folder has none to guard.</summary>
    public bool Trusted { get; private set; } = true;

    /// <summary>The folder came to be trusted, and what the session held back began; or its trust was taken back, and what
    /// trusting began ended where it could be.</summary>
    public event EventHandler? TrustChanged;

    /// <summary>The folders a trusted folder's solution and AppHosts reach outside it, the projects' beside it that its
    /// solution names and that its AppHosts name as services by path (<see cref="AspireFiles.Named"/>): trusted with it while
    /// it is open (<see cref="WorkspaceTrust.Lend"/>), and an agent's to work in as the folder is (<see cref="Mcp.AgentReach"/>).
    /// None while the folder is not trusted.</summary>
    public IReadOnlyList<string> Reached => Trusted ? beside : [];

    /// <summary>The folders of the real projects the solution and AppHosts name outside the open folder, as last worked out
    /// (<see cref="FollowReach"/>).</summary>
    private IReadOnlyList<string> beside = [];

    /// <summary>The folders the solution and the AppHosts in the open folder reach outside it, worked out again as either is
    /// read: each project's own folder where its project file is there, one no workspace may lend passed over
    /// (<see cref="WorkspaceTrust.Lends"/>). A solution or an AppHost's source Passenger wrote for an agent's call reaches no
    /// further than before (<see cref="Mcp.AgentReach.WroteFor"/>), until the person writes it (or opens the solution), so an
    /// agent's own edit never widens its reach or the trust lent.</summary>
    private void FollowReach()
    {
        if (Folder is not { } open || workspace is not { } now)
        {
            beside = [];
            reachedFrom = null;
            return;
        }
        reachedFrom = (now.Projects, now.ReadFrom, AspireFiles.Named);
        bool agentsSolution = now.ReadFrom.Any(r => Mcp.AgentReach.WroteFor(PathNames.Canonical(r.Path)));
        string[] solution = [.. now.Projects.Select(p => p.Path)];
        NamedServices[] hosts = [.. OwnAppHosts(open)];
        string[] persons = [.. agentsSolution ? [] : solution, .. hosts.SelectMany(h => h.Persons)];
        string[] agents = [.. agentsSolution ? solution : [], .. hosts.SelectMany(h => h.Agents)];
        IReadOnlyList<string> before = beside;
        beside = [.. Folders(persons).Union(Folders(agents).Where(f => before.Contains(f, PathNames.Comparer)), PathNames.Comparer)];

        // Only a project outside the folder is named by its folder, and asks the disk whether its file is there.
        IEnumerable<string> Folders(IEnumerable<string> projects) => projects.Where(p => IsProjectFile(p) && !PathNames.IsUnder(p, open)).Select(p => (Project: p, Folder: Path.GetDirectoryName(p)!))
            .Where(p => !PathNames.Within(p.Folder, open) && !NamedPaths.IsUnasked(p.Project) && File.Exists(p.Project) && WorkspaceTrust.Lends(p.Folder, open)).Select(p => p.Folder).Distinct(PathNames.Comparer);

        // Any of MSBuild's project files (.csproj, .esproj, .sqlproj), never another file a solution names as one.
        static bool IsProjectFile(string path) => Path.GetExtension(path) is { Length: > 5 } extension && extension.EndsWith("proj", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What <see cref="FollowReach"/> last worked from: the workspace's projects, the files it was read from and the
    /// AppHosts' names; null before it has.</summary>
    private (IReadOnlyList<ProjectModel> Projects, IReadOnlyList<Passenger.Host.Stamp> Read, IReadOnlyDictionary<string, NamedServices> Hosts)? reachedFrom;

    /// <summary>Whether the workspace reaches as when <see cref="FollowReach"/> last worked it out: the same projects by path,
    /// read from the same files, with the AppHosts naming the same, as a batch of evaluations landing leaves it.</summary>
    private bool ReachesAsBefore() =>
        workspace is { } now && reachedFrom is { } before && ReferenceEquals(before.Read, now.ReadFrom) && ReferenceEquals(before.Hosts, AspireFiles.Named)
        && ProjectModel.SamePaths(before.Projects, now.Projects);

    /// <summary>What the AppHosts in the open folder name as their services by path, as last read (<see cref="AspireFiles.Named"/>):
    /// an AppHost lent beside the folder lends nothing further.</summary>
    private IEnumerable<NamedServices> OwnAppHosts(string open) => AspireFiles.Named.Where(n => PathNames.Within(n.Key, open)).Select(n => n.Value);

    /// <summary>Whether a project is the folder's or one it reaches beside it (<see cref="Reached"/>): one an Aspire AppHost's
    /// orchestrator may have the IDE start.</summary>
    public bool Reaches(string project) =>
        Folder is { } open && PathNames.IsUnder(project, open) || Reached.Any(folder => PathNames.Within(project, folder));

    /// <summary>Why a project outside the folder and what it reaches (<see cref="Reaches"/>) is not reached, in Refusals'
    /// words: an AppHost in the folder naming it in a folder no workspace lends (<see cref="WorkspaceTrust.WhyNotLent"/>), or
    /// only an agent's edit of one naming it; any other lies outside both.</summary>
    public string WhyNotReached(string project)
    {
        string name = Path.GetFileNameWithoutExtension(project);
        NamedServices[] hosts = Folder is { } open ? [.. OwnAppHosts(open)] : [];
        if (Folder is null || !hosts.Any(h => h.All.Contains(project, PathNames.Comparer)))
        {
            return Refusals.NotReached(name).Shown;
        }
        string folder = Path.GetDirectoryName(project)!;
        return (WorkspaceTrust.WhyNotLent(folder, Folder) is { } unlent ? Refusals.NotLent(name, folder, unlent)
            : hosts.Any(h => h.Persons.Contains(project, PathNames.Comparer)) ? Refusals.NotReached(name)
            : Refusals.NamedByAgent(name)).Shown;
    }

    /// <summary>A trusted folder's projects outside it (a solution's beside it) are trusted with it while it is open, so what
    /// works on them (a run, a migration) runs as it does for those inside.</summary>
    private void LendTrust()
    {
        if (Trusted && Folder is { } open)
        {
            WorkspaceTrust.Lend(this, open, Reached);
        }
    }

    /// <summary>Why the folder has no C# language server: it is not trusted, or it has none.</summary>
    public Words WhyNoCSharp => Trusted ? Refusals.NoCSharp : Refusals.Untrusted;

    /// <summary>Why the folder's C# language server can't answer <paramref name="what"/> now: none runs for it (<see
    /// cref="WhyNoCSharp"/>), it was left stopped, it could not start, else what it is doing as it loads.</summary>
    public Words WhyCSharpCannot(Words what) => CSharp is not { } csharp ? WhyNoCSharp : csharp.IsStopped ? Refusals.CSharpStopped
        : csharp.Unavailable is { } down ? Refusals.CSharpUnavailable(down) : csharp.Unready(what);

    /// <summary>Why the C# language server can't count the uses of what a file declares whole (<see cref="UnloadedUser"/>),
    /// said in the place of a count; null where it can.</summary>
    public Words? WhyUsesUncounted(string path) =>
        UnloadedUser(path) is ({ } user, { } why) ? Refusals.NotLoadedIntoServer(user, why) : null;

    /// <summary>What a list of the uses or callers of what a file declares went without (<see cref="UnloadedUser"/>), said
    /// after the list; null where it went without none, or none that what may be named from <paramref name="reach"/> alone could be in.</summary>
    public Words? UsesWithout(string path, NameReach reach = NameReach.Everywhere) =>
        reach != NameReach.Body && UnloadedUser(path, reach) is ({ } user, { } why) ? Refusals.WithoutUnloaded(user, why) : null;

    /// <summary>What a list of what implements, overrides or derives from what a file declares went without (<see
    /// cref="UnloadedUser"/>), said after the list; null where it went without none.</summary>
    public Words? DeclaredWithout(string path) =>
        UnloadedUser(path) is ({ } user, { } why) ? Refusals.WithoutUnloadedDeclared(user, why) : null;

    /// <summary>The projects the C# language server met an error loading, each with the first it met, by name: what it may
    /// hold none of the code of.</summary>
    public IReadOnlyList<(string Project, string Error)> FailedLoads =>
        [.. (CSharp?.ProjectProblems ?? []).Where(p => p.Severity == ProblemSeverity.Error).GroupBy(p => p.Project, PathNames.Comparer)
            .Select(g => (Path.GetFileNameWithoutExtension(g.Key), g.First().Message))];

    /// <summary>What a look through a program's code, its project's and that of those it references, went without, said after
    /// what it found: the first of them that did not load into the C# language server; null where each did.</summary>
    public Words? ReachWithout(string project)
    {
        UiThread.Check();
        foreach (ProjectModel reached in Projects.FirstOrDefault(p => PathNames.Same(p.Path, project))?.WithReferenced(Projects) ?? [])
        {
            if (CSharp?.FailedLoadOf(reached.Path) is { } failed)
            {
                return Refusals.WithoutUnloaded(reached.Shown, failed.Said);
            }
        }
        return null;
    }

    /// <summary>The project the C# language server sees none of the uses in of what a file declares, with its load's first
    /// error: the file's own, or one that may use it (referencing it, or one MSBuild could not read), that did not load into
    /// it, or a web site that does and couldn't be read; null where each loaded, or the file is of no project of the folder's.</summary>
    private (string User, Words Why)? UnloadedUser(string path, NameReach reach = NameReach.Everywhere)
    {
        UiThread.Check();
        IReadOnlyList<ProjectModel> projects = Projects;
        if (CSharp is not { } csharp || ProjectModel.Owning(projects, path) is not { } owner)
        {
            return null;
        }
        if (reach == NameReach.Project)
        {
            return csharp.FailedLoadOf(owner.Path) is { } unloaded ? (owner.Shown, unloaded.Said) : null;
        }
        HashSet<string> users = ProjectModel.Dependents(projects, owner.Path);
        foreach (ProjectModel project in projects.OrderBy(p => !PathNames.Same(p.Path, owner.Path)))
        {
            if ((PathNames.Same(project.Path, owner.Path) || users.Contains(project.Path) || !project.IsEvaluated) && csharp.FailedLoadOf(project.Path) is { } failed)
            {
                return (project.Shown, failed.Said);
            }
        }
        foreach (WebSite site in Workspace?.WebSites ?? [])
        {
            if (site.References.Any(r => PathNames.Same(r, owner.Path) || users.Contains(r)) && SiteCode.WhyLeftOut(site.Folder) is { } why)
            {
                return (site.Name, why);
            }
        }
        return null;
    }

    /// <summary>The folder came to be trusted: what the session held back begins as an open begins it, Git's status read
    /// with the repository's configuration, the language server, the projects' evaluations (and so their design-time
    /// builds), the build configurations read, and its web languages' own code. Once.</summary>
    public void Trust()
    {
        UiThread.Check();
        if (Trusted || IsEnded)
        {
            return;
        }
        Trusted = true;
        LendTrust();
        IdeErrors.Write($"Trusted {Folder}: its code runs from now on");
        // Git's reads take the repository's own configuration from now on.
        IdeErrors.Observe(Vcs.RefreshAsync());
        ReadBuildChoices();
        opensOn = buildChoicesRead;
        StartCSharp();
        Evaluate();
        Web?.Trust();
        Stylesheets.DownloadsChanged();
        TrustChanged?.Invoke(this, EventArgs.Empty);
        LookElsewhere();
    }

    /// <summary>The folder's trust was taken back: what trusting began is held back where it can be, the language server
    /// (and one started ahead) ended, the project hosts handed out for it ended, which may hold its tasks loaded, the
    /// folders it lent let go, Git's reads without the repository's own configuration, and its web languages on Passenger's
    /// own TypeScript; what the person started runs on until it ends (<see cref="StillRunning"/>). Once.</summary>
    public void Untrust()
    {
        UiThread.Check();
        if (!Trusted || IsEnded || Folder is not { } folder)
        {
            return;
        }
        Trusted = false;
        WorkspaceTrust.Lend(this, folder, []);
        IdeErrors.Write($"Trust taken back from {folder}: none of its code runs from now on");
        // Untrusted, it ends the server and starts none.
        StartCSharp();
        IdeErrors.Observe(EndAhead());
        IdeErrors.Observe(BackgroundWork.Run(() => ProjectHosts.EndServingAsync(folder, WorkspaceWords.TrustTakenBack(folder))));
        IdeErrors.Observe(Vcs.RefreshAsync());
        Web?.Untrust();
        TrustChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What of the folder's code the person started still runs, each as a sentence names it
    /// (<see cref="Refusals.UntrustedRunsOn"/>).</summary>
    public IReadOnlyList<Words> StillRunning()
    {
        List<Words> running = [];
        if (Builder.IsRunning)
        {
            running.Add(WindowWords.RunsOnBuild);
        }
        if (RunProgram.IsRunning)
        {
            running.Add(WindowWords.RunsOnProgram);
        }
        if (Debug.IsDebugging)
        {
            running.Add(WindowWords.RunsOnDebugged);
        }
        if (Profiled is not null)
        {
            running.Add(WindowWords.RunsOnProfiled);
        }
        if (Tests.IsBusy)
        {
            running.Add(WindowWords.RunsOnTests);
        }
        if (Aspire.IsRunning)
        {
            running.Add(WindowWords.RunsOnAspire);
        }
        if (ContainerRun is { IsStopped: false })
        {
            running.Add(WindowWords.RunsOnContainers);
        }
        if (games.Count > 0)
        {
            running.Add(WindowWords.RunsOnGame);
        }
        return running;
    }

    /// <summary>The solution or project opened by name, which a folder with several keeps over the solution its name would
    /// pick.</summary>
    public string? NamedSolution { get; private set; }

    /// <summary>The folder's solution and projects, read when it opens and again when a solution or project changes; null
    /// with no folder.</summary>
    public WorkspaceModel? Workspace
    {
        get => workspace;
        private set
        {
            workspace = value is null ? null : value with { Build = BuildChoices.Choice };
            if (workspace?.Unity is { } unity)
            {
                Unity.UnityPackageCache.Learn(unity);
            }
            FollowEvaluations();
            if (!ReachesAsBefore())
            {
                FollowReach();
                LendTrust();
            }
        }
    }

    private WorkspaceModel? workspace;

    /// <summary>Why nothing here is built: every project is one Unity generated for its project, whose code Unity's editor
    /// compiles itself (<see cref="WorkspaceModel.IsUnitys"/>); null where something is built.</summary>
    public Words? UnityCompiles => Workspace is { UnityCompilesAll: true } ? Refusals.UnityCompiles : null;

    /// <summary>What each evaluated project says of where its restore and build put things and what its C# is parsed with,
    /// by its path, replaced whole, so the XAML service reads it from any thread.</summary>
    private volatile System.Collections.Immutable.ImmutableDictionary<string, ProjectEvaluation> evaluations =
        System.Collections.Immutable.ImmutableDictionary.Create<string, ProjectEvaluation>(PathNames.Comparer);

    /// <summary>The model and framework each project's entry in <see cref="evaluations"/> was made from, by its path: a
    /// project still the same model, in the same framework, keeps its entry, so a batch of evaluations makes its own alone.</summary>
    private readonly Dictionary<string, (ProjectModel Model, string? Framework)> evaluatedFrom = new(PathNames.Comparer);

    /// <summary>The projects <see cref="FollowEvaluations"/> last walked, each followed as it stood there.</summary>
    private IReadOnlyList<ProjectModel>? followedProjects;

    /// <summary>The projects' evaluations taken anew, an open file in a package folder they name made read-only, and the
    /// XAML of a project whose evaluation moved something, changed what its C# is parsed with, or whose framework chosen
    /// changed, read again. A multi-targeted project's is the framework chosen's (<see cref="Frameworks"/>).</summary>
    private void FollowEvaluations(bool frameworksChosen = false)
    {
        System.Collections.Immutable.ImmutableDictionary<string, ProjectEvaluation> was = evaluations;
        System.Collections.Immutable.ImmutableDictionary<string, ProjectEvaluation>.Builder? now = null;
        List<string>? changed = null;
        bool packageFolders = false;
        int seen = 0;
        IReadOnlyList<ProjectModel> projects = workspace?.Projects ?? [];
        // The list followed last, whose models at the same places stand followed but where a framework was chosen since.
        IReadOnlyList<ProjectModel>? last = frameworksChosen ? null : followedProjects;
        followedProjects = projects;
        for (int i = 0; i < projects.Count; i++)
        {
            ProjectModel project = projects[i];
            if (project.Evaluated is not { } evaluated)
            {
                continue;
            }
            seen++;
            if (last is not null && i < last.Count && ReferenceEquals(last[i], project))
            {
                continue;
            }
            string? framework = Frameworks.Of(project);
            if (evaluatedFrom.TryGetValue(project.Path, out (ProjectModel Model, string? Framework) from) && ReferenceEquals(from.Model, project) && from.Framework == framework)
            {
                continue;
            }
            evaluatedFrom[project.Path] = (project, framework);
            packageFolders |= PackageFolders.Learn(project);
            ProjectEvaluation made = EvaluationOf(project, evaluated, framework);
            if (!was.TryGetValue(project.Path, out ProjectEvaluation? before) || !Same(before, made))
            {
                (now ??= was.ToBuilder())[project.Path] = made;
                (changed ??= []).Add(project.Path);
            }
        }
        if (seen != evaluatedFrom.Count && (last is null || !ProjectModel.SamePaths(last, projects)))
        {
            // A project gone, or no longer evaluated, takes its entry with it.
            HashSet<string> standing = new(workspace?.Projects.Where(p => p.Evaluated is not null).Select(p => p.Path) ?? [], PathNames.Comparer);
            foreach (string gone in evaluatedFrom.Keys.Where(p => !standing.Contains(p)).ToList())
            {
                evaluatedFrom.Remove(gone);
                (now ??= was.ToBuilder()).Remove(gone);
            }
        }
        if (packageFolders)
        {
            foreach (OpenDocument document in setup.Editors.Documents)
            {
                document.FollowWhereItLies();
            }
        }
        if (now is not null)
        {
            evaluations = now.ToImmutable();
        }
        if (changed is not null)
        {
            Xaml.EvaluationsChanged(changed);
        }
        // A Godot project's C# is read against its scenes once its evaluation says which folder they are in.
        CSharp?.GodotProjectsChanged();
        GodotFilesChanged();

        // Made apart from the walk, whose every project would otherwise make the closure of a project's framework.
        static ProjectEvaluation EvaluationOf(ProjectModel project, Passenger.Host.EvaluatedProject evaluated, string? framework)
        {
            Passenger.Host.FrameworkDependencies? chosen = framework is null ? evaluated.Dependencies.FirstOrDefault()
                : evaluated.Dependencies.FirstOrDefault(d => string.Equals(d.Framework, framework, StringComparison.OrdinalIgnoreCase));
            string? previewed = project.PreviewedFor(framework);
            return new(
                evaluated.Properties.GetValueOrDefault(Passenger.Host.CarriedProperties.ProjectAssetsFile)?.Value,
                evaluated.Properties.GetValueOrDefault(Passenger.Host.CarriedProperties.NuGetPackageRoot)?.Value,
                project.Packages.Where(p => p.Version is { Length: > 0 }).DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(p => p.Name, p => p.Version!, StringComparer.OrdinalIgnoreCase),
                BuildOutputOf(project, previewed))
            {
                Parsing = CompilationSymbols.Of(project, framework),
                TargetFramework = framework,
                PreviewFramework = previewed,
                Packs = [.. chosen?.TargetingPacks.Select(p => new ReferencePack(p.Framework, p.Name, p.Version)) ?? []],
                Made = [.. project.Made.Where(m => m.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(m => m.Path)],
            };
        }

        static bool Same(ProjectEvaluation a, ProjectEvaluation b) =>
            a.AssetsFile == b.AssetsFile && a.PackageRoot == b.PackageRoot && a.TargetPath == b.TargetPath && ReferenceEquals(a.Parsing, b.Parsing)
            && a.TargetFramework == b.TargetFramework && a.PreviewFramework == b.PreviewFramework && a.Packs.SequenceEqual(b.Packs) && a.Made.SequenceEqual(b.Made, StringComparer.Ordinal) && a.Versions.Count == b.Versions.Count
            && a.Versions.All(v => b.Versions.TryGetValue(v.Key, out string? version) && version == v.Value);
    }

    public SolutionModel? Solution => Workspace?.Solution;

    /// <summary>The projects unloaded in the Solution view: the person's, which the folder keeps, and those the solution
    /// filter opened leaves out.</summary>
    public ISet<string> Unloaded { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The projects the solution filter opened leaves out and the person has not loaded, which are the filter's to
    /// unload and never kept as the person's.</summary>
    private readonly HashSet<string> filteredOut = new(StringComparer.Ordinal);

    /// <summary>The solution filter <see cref="filteredOut"/> was taken from, null with none.</summary>
    private SolutionFilter? filter;

    /// <summary>The projects the person unloaded, which the folder keeps.</summary>
    public IReadOnlyList<string> KeptUnloaded => [.. Unloaded.Where(p => !filteredOut.Contains(p))];

    /// <summary>Unloads a project, or loads one unloaded by the person or left out by the filter, as the person chose; false
    /// when it already was.</summary>
    public bool ChooseUnloaded(string project, bool unloaded)
    {
        if (unloaded)
        {
            return Unloaded.Add(project);
        }
        filteredOut.Remove(project);
        return Unloaded.Remove(project);
    }

    /// <summary>Takes the solution filter a read of the folder has: the solution's projects it leaves out are unloaded in
    /// place of those the one before left out, and those the person loaded since stay loaded while it is the same filter
    /// of the same solution (one a project added was put in, say). The programs beside the solution are none of its
    /// projects, so no filter unloads them.</summary>
    private void TakeFilter(WorkspaceModel read)
    {
        if (read.Filter is { } now ? now.Keeps(filter) : filter is null)
        {
            return;
        }
        HashSet<string> loaded = filter is { } before && read.Filter is { } after
            && PathNames.Same(before.Path, after.Path) && PathNames.Same(before.Solution, after.Solution)
            ? [.. (Workspace?.Projects ?? []).Where(p => !p.IsProgram && !before.Projects.Contains(p.Path) && !Unloaded.Contains(p.Path)).Select(p => p.Path)]
            : [];
        Unloaded.ExceptWith(filteredOut);
        filteredOut.Clear();
        filter = read.Filter;
        foreach (ProjectModel project in filter is { } kept ? read.Projects.Where(p => kept.LeavesOut(p) && !loaded.Contains(p.Path)) : [])
        {
            if (Unloaded.Add(project.Path))
            {
                filteredOut.Add(project.Path);
            }
        }
    }

    /// <summary>The workspace's projects, but those unloaded.</summary>
    public IReadOnlyList<ProjectModel> Projects
    {
        get
        {
            if (Workspace is not { } now)
            {
                return [];
            }
            if (Unloaded.Count == 0)
            {
                return now.Projects;
            }
            // Kept while the workspace and what is unloaded stand: every follower of a batch of evaluations reads it.
            if (loadedProjects is not { } kept || !ReferenceEquals(kept.Of, now) || !kept.Unloaded.SetEquals(Unloaded))
            {
                loadedProjects = kept = (now, [.. Unloaded], [.. now.Projects.Where(p => !Unloaded.Contains(p.Path))]);
            }
            return kept.Projects;
        }
    }

    private (WorkspaceModel Of, HashSet<string> Unloaded, IReadOnlyList<ProjectModel> Projects)? loadedProjects;

    /// <summary>The folder's projects a list of what its projects have sees nothing of: those unloaded, those whose file is gone
    /// and those MSBuild could not read, by name.</summary>
    public IReadOnlyList<ProjectLeftOut> LeftOut =>
        [.. ListedProject.Of((Workspace?.Projects ?? []).Where(p => !p.IsProgram && (Unloaded.Contains(p.Path) || !p.Exists || p.Problem is not null)))
            .Select(l => new ProjectLeftOut(l.Project, Unloaded.Contains(l.Path) ? WhyLeftOut.Unloaded : !l.Project.Exists ? WhyLeftOut.Missing : WhyLeftOut.Failed))];

    /// <summary>The loaded project a file or folder (a canonical path) belongs to, the nearest one holding it; null outside
    /// them all.</summary>
    public ProjectModel? ProjectOf(string path) => Workspace is null ? null : ProjectModel.Owning(Workspace.Projects, path, Unloaded);

    /// <summary>The evaluated output assembly for the requested framework, or the outer evaluation's for a single target.</summary>
    internal static string? BuildOutputOf(ProjectModel project, string? framework) => framework is null || project.TargetFrameworks.Count < 2
        ? project.Property(Passenger.Host.CarriedProperties.TargetPath)
        : project.Evaluated?.Dependencies.FirstOrDefault(each => string.Equals(each.Framework, framework, StringComparison.OrdinalIgnoreCase))?.TargetPath;

    /// <summary>The code of the project a file belongs to with the configurations of the programs that run it
    /// (<see cref="ConfiguredCode"/>), a test project's own and those of the apps it tests, whose settings an app a test starts
    /// is given; null outside them all, or where no program of the folder runs it.</summary>
    public ConfiguredCode? ConfiguredCodeOf(string path)
    {
        if (ProjectOf(path) is not { } project)
        {
            return null;
        }
        IReadOnlyList<ProjectModel> all = Projects;
        IReadOnlyList<ProjectModel> programs = [.. project.ProgramsRunning(all), .. project.ProgramsTested(all)];
        return programs.Count == 0 ? null
            : new ConfiguredCode(project.Path, [.. programs.OrderBy(p => p == project ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => ConfigurationOf(p, all))]);
    }

    /// <summary>The configuration a run of a loaded program is given (<see cref="ConfigurationOf"/>), by its project's path;
    /// null for one not loaded.</summary>
    public ConfigurationProject? ProgramConfigurationOf(string project) =>
        Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } program ? ConfigurationOf(program, Projects) : null;

    /// <summary>A program's configuration: its evaluated UserSecretsId, the folders from its own up to the folder open whose
    /// compose files may run it, the folders of the AppHosts that run it as a service (<see cref="AspireFiles.AppHostsRunning"/>),
    /// and the projects among <paramref name="all"/> whose code it runs.</summary>
    private ConfigurationProject ConfigurationOf(ProjectModel project, IReadOnlyList<ProjectModel> all)
    {
        List<string> composing = [];
        for (string? folder = Path.GetDirectoryName(project.Path); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            composing.Add(folder);
            if (Folder is null || !PathNames.IsUnder(folder, Folder) || PathNames.Same(folder, Folder))
            {
                break;
            }
        }
        string[] hosts = [.. AspireFiles.AppHostsRunning(project.Path).Select(host => Path.GetDirectoryName(host)!)];
        return new ConfigurationProject(project.Path, project.Property(Passenger.Host.CarriedProperties.UserSecretsId) is { Length: > 0 } id ? id : null, composing, hosts,
            [.. project.CodeItRuns(all).Select(p => p.Path)])
        {
            Loaded = [.. settingsLoadedBy.Where(l => PathNames.Same(l.Project, project.Path)).Select(l => l.File)],
        };
    }

    /// <summary>The JSON files the programs' code adds to its configuration by name (AddJsonFile), each where
    /// <see cref="AppSettingsFiles.Loaded"/> places it, as the C# server last read the code; none before it has.</summary>
    public IReadOnlyList<string> SettingsLoaded { get; private set; } = [];

    /// <summary><see cref="SettingsLoaded"/>, each with the program whose code adds it.</summary>
    public IReadOnlyList<(string Project, string File)> SettingsLoadedBy => settingsLoadedBy;

    private IReadOnlyList<(string Project, string File)> settingsLoadedBy = [];

    /// <summary>The read of <see cref="SettingsLoaded"/> under way, and whether another was asked for meanwhile.</summary>
    private (Task? Under, bool Again) settingsReading;

    /// <summary>Reads again which JSON files the programs' code adds to its configuration (<see cref="SettingsLoaded"/>), an
    /// open one read otherwise now told its server again as it is read (<see cref="Passenger.App.Web.WebLanguages.ConfigurationChanged"/>).
    /// One asked while a read is under way follows it once, never beside it: both would bind every document of the
    /// programs' code, where the one after finds the first's reads kept.</summary>
    private Task ReadSettingsLoadedAsync()
    {
        if (settingsReading.Under is { IsCompleted: false })
        {
            settingsReading.Again = true;
            return Task.CompletedTask;
        }
        Task reading = InTurnAsync();
        settingsReading = (reading, false);
        return reading;

        async Task InTurnAsync()
        {
            do
            {
                settingsReading.Again = false;
                await ReadSettingsLoadedOnceAsync();
            }
            while (settingsReading.Again);
        }
    }

    private async Task ReadSettingsLoadedOnceAsync()
    {
        if (CSharp is not { IsReady: true } csharp)
        {
            return;
        }
        IReadOnlyList<(string Project, string File)> loaded = await SettingsAssist.LoadedOfAsync(csharp, [.. Projects.Where(p => p.OwnsConfiguration).Select(p => p.Path)]);
        if (CSharp == csharp && !loaded.SequenceEqual(settingsLoadedBy))
        {
            settingsLoadedBy = loaded;
            SettingsLoaded = [.. loaded.Select(l => l.File).Distinct(PathNames.Comparer)];
            Web?.ConfigurationChanged();
            // The keys they give are given to the reads of their programs' code.
            csharp.ConfigurationChanged();
        }
    }

    /// <summary>The programs whose configuration a settings file gives, as <see cref="ConfiguredCodeOf"/> finds them for code:
    /// an app's settings file's (<see cref="AppSettingsFiles.Is(string)"/>), the one whose folder holds it; a file the code of
    /// programs adds to its configuration (<see cref="SettingsLoaded"/>), theirs; a secrets.json under the
    /// user secrets' folder, those whose UserSecretsId names its folder. A project that owns no configuration
    /// (<see cref="ProjectModel.OwnsConfiguration"/>) is none, as nothing reads its files.</summary>
    public IReadOnlyList<ConfigurationProject> ConfiguredBy(string path)
    {
        IReadOnlyList<ProjectModel> all = Projects;
        if (AppSettingsFiles.Is(path))
        {
            return ProjectOf(path) is { OwnsConfiguration: true } project && PathNames.Same(Path.GetDirectoryName(project.Path)!, Path.GetDirectoryName(path)!)
                ? [ConfigurationOf(project, all)] : [];
        }
        if (settingsLoadedBy.Where(l => AppSettingsFiles.Names(l.File, path)).Select(l => all.FirstOrDefault(p => PathNames.Same(p.Path, l.Project)))
            .OfType<ProjectModel>().Where(p => p.OwnsConfiguration).Distinct().ToList() is { Count: > 0 } loading)
        {
            return [.. loading.Select(p => ConfigurationOf(p, all))];
        }
        if (ConfigurationFiles.SecretsIdOf(path) is not { } id)
        {
            return [];
        }
        string secrets = PathNames.Canonical(UserSecrets.FileOf(id)!);
        return [.. all.Where(p => p.OwnsConfiguration).Select(p => ConfigurationOf(p, all)).Where(c => c.SecretsIn(EditorArea.ReadText) is { } own && PathNames.Same(own, secrets))];
    }

    /// <summary>Where a relative path in a program's console or the terminal is looked for: the folder of the project its
    /// output came from (or the terminal's shell is in), the open folder, then the folder's projects'.</summary>
    public IReadOnlyList<string> ConsoleFolders(string? project)
    {
        List<string> folders = [];
        if (project is not null)
        {
            folders.Add(project);
        }
        if (Folder is not null)
        {
            folders.Add(Folder);
        }
        folders.AddRange(Projects.Select(p => p.Folder).Where(f => !folders.Contains(f)));
        return folders;
    }

    /// <summary>A project of the folder, unloaded or not, by its file, as words name it alone: told apart from another whose file
    /// has its name (<see cref="ProjectModel.Apart"/>).</summary>
    public string ProjectShown(string project) =>
        Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { Apart: not null } told ? told.Shown : Path.GetFileNameWithoutExtension(project);

    /// <summary>Why nothing here takes a project, by its file: it is unloaded, else it is none of the folder's.</summary>
    public Words WhyNotLoaded(string project) =>
        Unloaded.Contains(project) ? WindowWords.IsUnloaded(ProjectShown(project)) : Refusals.NotOfFolder(ProjectShown(project));

    /// <summary>The name of the project a file belongs to, as Find and Problems group by it, a shared project's file by the
    /// shared project, a generator's code copied by the project it was made for, a web site's by the site; outside them all, Miscellaneous
    /// Files.</summary>
    public string ProjectNameOf(string path) => ProjectOf(path) is { } owner ? Path.GetFileNameWithoutExtension(owner.Path)
        : SharedProjectOf(path) is { } shared ? Path.GetFileNameWithoutExtension(shared)
        : GeneratedCopies.ProjectNameOf(GeneratedCode.Folder, path)
            ?? Workspace?.WebSites.Where(site => PathNames.Within(path, site.Folder)).MaxBy(site => site.Folder.Length)?.Name ?? OfNoProject;

    /// <summary>What <see cref="ProjectNameOf"/> names files outside every project by.</summary>
    [VerbatimWords("the name such files are grouped by, which ProjectGroup says in the person's language")]
    public const string OfNoProject = "Miscellaneous Files";

    /// <summary>A group of files as Find and Problems say it, by the name <see cref="ProjectNameOf"/> gives them.</summary>
    public static Words ProjectGroup(string name) => name == OfNoProject ? WindowWords.MiscellaneousFiles : Words.Verbatim(name);

    /// <summary>The solution's shared project (its .shproj) whose folder holds a path, the nearest, where no project of the
    /// folder's own holds it nearer: the home of the files it shares; null for a path in none.</summary>
    public string? SharedProjectOf(string path)
    {
        string? found = Workspace?.SharedProjects.Where(p => PathNames.IsUnder(path, Path.GetDirectoryName(p)!)).MaxBy(p => p.Length);
        return found is not null && ProjectOf(path) is { } owner && PathNames.IsUnder(owner.Folder, Path.GetDirectoryName(found)!) ? null : found;
    }

    /// <summary>The read of the folder under way, done once it has landed: a folder without a solution is walked for its
    /// projects on a worker, which an agent's Open waits for before it says what the workspace holds.</summary>
    public Task WorkspaceRead { get; private set; } = Task.CompletedTask;

    /// <summary>The folder's documents in the store, while the window keeps them; null otherwise.</summary>
    public ProjectState? State { get; private set; }

    /// <summary>Every file of the folder, as Go to File and Find in Files search them.</summary>
    public FileIndex Index { get; } = new();

    /// <summary>What another program changes in the folder, seen at once; null with no folder.</summary>
    public FolderWatcher? Watcher { get; private set; }

    /// <summary>The secrets files outside the folder its configuration reads, watched for what another program writes there.</summary>
    public SecretsWatch Secrets { get; } = new();

    /// <summary>The last read of which secrets files to watch, of those begun: only its answer is taken.</summary>
    private int secretsRead;

    /// <summary>Has the secrets files the folder's projects and AppHosts read now watched (<see cref="SecretsWatch.ReadBy"/>),
    /// read off the window's thread, as projects are read and evaluated and the AppHosts of another language come or go.</summary>
    private void FollowSecrets()
    {
        if (closing || Folder is null)
        {
            return;
        }
        // Only a program, or what owns a configuration, reads its user secrets.
        (string Project, string? Id, bool AppHost)[] projects = [.. Projects.Where(p => p.OwnsConfiguration || p.IsAspireHost).Select(p => (p.Path,
            p.Property(Passenger.Host.CarriedProperties.UserSecretsId) is { Length: > 0 } id ? id : null, p.IsAspireHost))];
        string[] scripts = [.. Configurations.SingleFileAppHosts.Where(AspireAppHosts.RunsThroughCli)];
        Func<string, string?> text = setup.Editors.Texts().Text;
        int read = ++secretsRead;
        IdeErrors.Observe(FollowAsync());

        async Task FollowAsync()
        {
            IReadOnlyList<string> files = await BackgroundWork.Run(() => SecretsWatch.ReadBy(projects, scripts, text));
            if (!closing && read == secretsRead)
            {
                Secrets.Follow(files);
            }
        }
    }

    /// <summary>The folder's Local History; null with no folder.</summary>
    public LocalHistory? LocalHistory { get; private set; }

    /// <summary>The files the person had in front lately, which Recent Files, Go to File and Go to Everything list.</summary>
    public RecentFiles Recent { get; } = new();

    /// <summary>The places Back and Forward go to, and those edited.</summary>
    public NavigationHistory Navigation { get; } = new();

    /// <summary>Which regions each file opens folded.</summary>
    public FoldMemory Folds { get; } = new();

    /// <summary>The target framework chosen for each multi-targeted project, which its XAML, its preview and its C# follow.</summary>
    public TargetFrameworkChoices Frameworks { get; } = new();

    /// <summary>The environment the Migrations window runs dotnet ef in for each startup project.</summary>
    public Migrations.EfEnvironmentChoices MigrationEnvironments { get; } = new();

    /// <summary>The project, startup projects and contexts chosen in the Migrations window.</summary>
    public Migrations.EfChoices MigrationChoices { get; } = new();

    /// <summary>The folder Add Migration was last given for each context.</summary>
    public Migrations.EfFolderChoices MigrationFolders { get; } = new();

    /// <summary>Where each project of devices, emulators or simulators runs, and each one's targets as last listed.</summary>
    public Run.Devices.DeviceChoices Targets { get; } = new();

    /// <summary>The build configuration and platform chosen for the folder, which every build, run, test and evaluation of it
    /// takes (<see cref="WorkspaceModel.Build"/>).</summary>
    public BuildConfigurationChoices BuildChoices { get; } = new();

    /// <summary>The build configuration chosen changed, and the workspace with it: what shows it follows.</summary>
    public event EventHandler? BuildChosen;

    /// <summary>The configuration chosen given from now on: the workspace takes it, the design-time builds made under the one
    /// before stand no more, and every project is evaluated again under it, the language server loading each again as it is.</summary>
    private void FollowBuildChoice()
    {
        if (IsEnded || Workspace is not { } now)
        {
            return;
        }
        Workspace = now;
        DesignTimeBuilds.Reconfigured();
        Evaluate();
        BuildChosen?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The last read of what the folder offers to build as, which a run waits for (<see cref="WorkspaceOfAsync"/>).</summary>
    private Task buildChoicesRead = Task.CompletedTask;

    /// <summary>The first read of what the folder builds as (<see cref="ReadBuildChoices"/>, as it starts or comes to be
    /// trusted), which its first evaluations and the language server's first design-time builds wait for, so each project
    /// is evaluated, built and loaded once, under the configuration the folder opens on.</summary>
    private Task opensOn = Task.CompletedTask;

    /// <summary>Whether an evaluation asked for while <see cref="opensOn"/> is read waits for it.</summary>
    private bool evaluatesOnceOpened;

    /// <summary>What the folder offers to build as, read again: its solution's configurations, else its projects'.</summary>
    public void ReadBuildChoices()
    {
        if (!IsEnded && Trusted && Folder is { } folder && Workspace is { } now)
        {
            buildChoicesRead = BuildChoices.ReadAsync(folder, now);
            IdeErrors.Observe(buildChoicesRead);
        }
    }

    /// <summary>The workspace a run of a configuration reads, the one answer for what every path of its run builds, evaluates
    /// and starts as: the folder's, with the build configuration the configuration names (<see cref="RunConfiguration.BuildConfiguration"/>)
    /// in place of the folder's choice, and what its project is built with to run on this system where it names a build for another; why not where the one it names cannot be given. A run begun as the folder's choices
    /// are read builds as they come to, never as nothing chosen, which a WinUI app's solution of processors alone refuses.</summary>
    public async Task<(WorkspaceModel? Workspace, Words? Problem)> WorkspaceOfAsync(RunConfiguration configuration)
    {
        UiThread.Check();
        await buildChoicesRead.Ended();
        if (Workspace is not { } now || Folder is not { } folder || configuration.BuildConfiguration.Length == 0)
        {
            return (Here(Workspace), null);
        }
        (BuildChoice? choice, Words? problem) = await BuildChoices.ForRunAsync(folder, now, configuration.BuildConfiguration);
        // Read again after the solution was asked: a reload meanwhile is what the run reads.
        return problem is null ? (Here((Workspace ?? now) with { Build = choice }), null)
            : (null, LaunchWords.CannotBuildAs(configuration.Name, configuration.BuildConfiguration, problem));

        WorkspaceModel? Here(WorkspaceModel? read) => read is not null && configuration.Program.Length == 0 && !configuration.IsContainer
            ? read with { RunsHere = project => PathNames.Same(project, configuration.Project) } : read;
    }

    /// <summary>A project's framework was chosen (by its path; null for every project's, as the folder's kept choices are
    /// taken), and its XAML and C# followed: what shows the choice, and the previews of its XAML, follow it.</summary>
    public event EventHandler<string?>? FrameworkChosen;

    /// <summary>What a run takes made the framework chosen (<see cref="ProjectModel.RunFramework"/>), the XAML read again against
    /// it and the open C# files answered for in it, then the window told.</summary>
    private void FollowFramework(string? project)
    {
        if (!IsEnded && workspace is { } before)
        {
            Workspace = project is null ? Models.Apply(before) : Models.Apply(before, [project]);
            Configurations.ConfigureAsKept(Projects);
        }
        FollowEvaluations(frameworksChosen: true);
        CSharp?.FrameworkChosen();
        FrameworkChosen?.Invoke(this, project);
    }

    /// <summary>Find in Files' scope as its popup left it last.</summary>
    public FindScopeState FindScope { get; set; } = new();

    /// <summary>The rows of the Solution view Find in Files was opened on last, when they are a scope of their own: its key,
    /// its words in the Scope drop-down and what it searches.</summary>
    public (string Name, Words Shown, IReadOnlyList<string> Files, IReadOnlyList<string> Folders, IReadOnlyList<string> Projects)? ChosenScope { get; set; }

    public RunConfigurations Configurations { get; }

    /// <summary>Which of the folder's Compose configurations surely start no .NET service, as last read of their files.</summary>
    public Containers.ComposeDotnet ComposeDotnet { get; } = new();

    /// <summary>The user folders every Godot the session starts keeps in place of the person's: the window's
    /// (<see cref="Godot.GodotUserFolders"/>); none for a person's.</summary>
    public IReadOnlyDictionary<string, string>? GodotEnvironment => setup.GodotEnvironment;

    public AspireController Aspire { get; }

    /// <summary>The folder's AppHosts, and what each C# file is to them.</summary>
    public AspireFiles AspireFiles { get; }

    /// <summary>The folder's own analyzer and generator projects built older than their sources, or not built.</summary>
    public StaleAnalyzers StaleAnalyzers { get; }

    /// <summary>The packages of the folder's programs with no native library for the system they run on here.</summary>
    public MissingNatives MissingNatives { get; }

    /// <summary>The packages of the folder's projects for native AOT, or trimmed, that don't say they work so.</summary>
    public UnstatedPackages UnstatedPackages { get; }

    /// <summary>What the native AOT compiler finds in the folder's programs, looked at after each build.</summary>
    public AotReadiness AotReadiness { get; }

    /// <summary>What the folder's apps for native AOT can't be published on this machine for want of.</summary>
    public MissingAotTools MissingAotTools { get; }

    /// <summary>What won't work once published with native AOT, in every file, as Problems lists it.</summary>
    public AotProblems AotProblems { get; }

    /// <summary>What the projects' packages lack is looked at again: projects were evaluated, or a restore written.</summary>
    public void LookAtPackagesAgain()
    {
        MissingNatives.LookAgain();
        UnstatedPackages.LookAgain();
        MissingAotTools.LookAgain();
    }

    /// <summary>The restores of what the projects' packages.config list, as the projects are read and before each build.</summary>
    public PackagesFolderRestores PackagesFolders { get; }

    /// <summary>The look for known vulnerabilities that a restore went without, made up for once a feed that knows of them answers again.</summary>
    public UncheckedPackages UncheckedPackages { get; }

    /// <summary>Done once the folder's single-file AppHosts have been read from its first walk.</summary>
    public Task AspireFilesRead => Folder is null ? Task.CompletedTask : AspireFiles.Read;

    /// <summary>The folder's Node packages, whose scripts are run configurations.</summary>
    public Web.NodeFiles NodeFiles { get; }

    /// <summary>Done once the folder's Node packages have been read from its first walk.</summary>
    public Task NodeFilesRead => Folder is null ? Task.CompletedTask : NodeFiles.Read;

    /// <summary>What the folder's .editorconfig files set over Settings' rows.</summary>
    public Settings.FolderEditorConfigs EditorConfigs { get; }

    /// <summary>What the folder's projects declare for dotnet ef, as the Migrations window asks: its projects, and whether the
    /// folder holds one it serves where no evaluation says so.</summary>
    public Migrations.EfProjects EfProjects { get; }

    /// <summary>What the folder holds of the kinds of project tool windows serve (<see cref="FolderHolding"/>), as its run
    /// configurations were last made from its projects, the files its index lists and the apps inspected say.</summary>
    public FolderHolds Holds { get; private set; }

    /// <summary>What the folder holds changed (<see cref="Holds"/>), on the window's thread.</summary>
    public event EventHandler? HoldsChanged;

    /// <summary>What the files the index lists say (<see cref="FolderHolding.OfFiles"/>), as its last walk and what came and
    /// went since have it.</summary>
    private FolderHolds filesHold;

    /// <summary>Whether a line was bookmarked since the folder opened, or was as it opened: taking the last away leaves the
    /// Bookmarks window where the person has it.</summary>
    private bool bookmarked;

    /// <summary>What the folder's projects and files hold, as last read, before the apps inspected are taken in.</summary>
    private FolderHolds projectsHold;

    /// <summary>Bumped by each look among the files listed, so one overtaken lands nothing.</summary>
    private int fileLooks;

    /// <summary>What the folder holds, asked again as its projects or its files change (<paramref name="projects"/>), or the
    /// apps inspected, the first bookmark or a program debugged, which alone ask nothing of the projects.</summary>
    private void FollowHolds(bool projects)
    {
        if (Folder is null || IsEnded)
        {
            return;
        }
        if (projects)
        {
            projectsHold = FolderHolding.Of(Projects, Workspace?.GodotGames ?? [], Configurations.SingleFileAppHosts.Count > 0, filesHold,
                EfProjects.ReachedByRestore) | (Workspace?.Unity is null ? FolderHolds.None : FolderHolds.UnityProject);
        }
        FolderHolds now = projectsHold | (LiveSource is not null || Inspecting.Count > 0 ? FolderHolds.InspectedApp : FolderHolds.None)
            | (bookmarked ? FolderHolds.Bookmarks : FolderHolds.None) | (Debug.IsDebugging ? FolderHolds.Debugging : FolderHolds.None);
        if (now != Holds)
        {
            Holds = now;
            HoldsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What the files a walk listed say, looked for off the window's thread.</summary>
    private async Task LookAtFilesAsync(IReadOnlyList<string> files)
    {
        int look = ++fileLooks;
        FolderHolds found = await BackgroundWork.Run(() => FolderHolding.OfFiles(files));
        if (look == fileLooks)
        {
            filesHold = found;
            FollowHolds(projects: true);
        }
    }

    /// <summary>Files come or gone since the walk: the first of a kind come tells at once, and one gone or the first come asks
    /// the files listed again, as a look under way read them before.</summary>
    private void HeldFilesCameOrWent(IReadOnlyList<string> came, IReadOnlyList<string> gone)
    {
        FolderHolds first = FolderHolding.OfFiles(came) & ~filesHold;
        if (first != FolderHolds.None)
        {
            filesHold |= first;
            FollowHolds(projects: true);
        }
        if (first != FolderHolds.None || (FolderHolding.OfFiles(gone) & filesHold) != 0)
        {
            IdeErrors.Observe(LookAtFilesAsync(Index.Files));
        }
    }

    /// <summary>The folder's first bookmark has the Bookmarks window stand while it is open.</summary>
    private void FollowBookmarks()
    {
        if (!bookmarked && Bookmarks.All.Count > 0)
        {
            bookmarked = true;
            FollowHolds(projects: false);
        }
    }

    /// <summary>Files come or gone since the walk, by their paths from the folder, weighed against what the folder's read found,
    /// the one way projects, programs and Godot projects come or gone are followed: a solution's, an import's or a shared
    /// project's file, a project or project.godot the read's walk would find anew, a known one's gone and not listed again,
    /// or a C# file come that is a program now and was not (or the reverse) has the folder read again. One listed again (with
    /// its folder, or replaced in place as Godot's editor's safe save does) is known, its text the evaluation's.</summary>
    private void ProjectsCameOrWent(IReadOnlyList<string> came, IReadOnlyList<string> gone)
    {
        if (IsEnded || Folder is not { } folder || Workspace is not { } workspace || !came.Any(Weighed) && !gone.Any(Weighed))
        {
            return;
        }
        HashSet<string> listed = new(came, StringComparer.Ordinal);
        HashSet<string> known = new(workspace.Projects.Select(p => p.Path), PathNames.Comparer);
        string[] projectFolders = [.. workspace.Projects.Where(p => !p.IsProgram).Select(p => p.Folder)];
        List<string> games = [.. workspace.GodotGames, .. Projects.Select(p => p.NamedGodotFolder).OfType<string>()];
        if (came.Any(Comes) || gone.Any(file => !listed.Contains(file) && Goes(Path.Join(folder, file))))
        {
            ReadAgain();
            return;
        }
        // Whether a C# file come is a program is in its head, read off the window's thread once its folder has stood still.
        ProgramArrivals.Came(came.Where(Passenger.Host.ProgramFiles.IsProgram).Select(file => Path.Join(folder, file)));

        bool Comes(string file)
        {
            string path = Path.Join(folder, file);
            bool found = FolderWalk.Enters(folder, Path.GetDirectoryName(file.AsSpan()), built: true);
            return FolderWatcher.IsReadFor(path) && !WorkspaceModel.IsProjectFile(path)
                || found && WorkspaceModel.IsProject(path) && !known.Contains(path)
                || found && IsGodotProject(path) && NewGame(Path.GetDirectoryName(path)!);
        }
        bool Goes(string path) => FolderWatcher.IsReadFor(path) ? !WorkspaceModel.IsProjectFile(path) || known.Contains(path)
            : IsGodotProject(path) ? games.Any(game => PathNames.Same(game, Path.GetDirectoryName(path)!))
            : Passenger.Host.ProgramFiles.IsProgram(path) && known.Contains(path);
        // A folder the walk takes for no game of its own: a known one, one holding a project or under one, or under a game.
        bool NewGame(string at) => !games.Any(game => PathNames.Within(at, game)) && !projectFolders.Any(project => PathNames.Within(at, project));

        static bool IsGodotProject(string path) => Path.GetFileName(path.AsSpan()).Equals(GodotProject.FileName, StringComparison.Ordinal);
        static bool Weighed(string file) => FolderWatcher.IsReadFor(file) || IsGodotProject(file) || Passenger.Host.ProgramFiles.IsProgram(file);
    }

    /// <summary>The C# files come, read for whether each is a program once their folders have stood still.</summary>
    private StandingStill ProgramArrivals => programArrivals ??= new StandingStill(sources =>
    {
        if (!IsEnded && Workspace is { } workspace)
        {
            IdeErrors.Observe(ProgramsCameAsync(sources, workspace, reads));
        }
    });

    private StandingStill? programArrivals;

    /// <summary>The C# files come, each now a program and not one of the folder's, or the reverse: the folder is read again,
    /// unless a read came since, whose walk found them; one gone since it came is passed over.</summary>
    private async Task ProgramsCameAsync(IReadOnlyList<string> sources, WorkspaceModel workspace, int read)
    {
        IReadOnlyList<ProjectModel> projects = Projects;
        bool changed = await BackgroundWork.Run(() => sources.Any(path => File.Exists(path)
            && workspace.IsProgramNow(path, projects) != projects.Any(p => p.IsProgram && PathNames.Same(p.Path, path))));
        if (changed && read == reads && !IsEnded)
        {
            ReadAgain();
        }
    }

    /// <summary>The folder's builds, rebuilds and cleans, in the window's Build console.</summary>
    public ProcessRunner Builder { get; }

    /// <summary>The program Run started in the window's Run console, while it runs or since it last did.</summary>
    public ProcessRunner Runner { get; }

    /// <summary>The errors and warnings the last build found, each once.</summary>
    public List<Problem> Problems { get; } = [];

    /// <summary>The parts of runs of several parts and the copies of games Run runs (<see cref="PartRun.Copy"/>), in tabs of
    /// the Run window, in the order they were started, those of a run started since gone.</summary>
    public List<PartRun> PartRuns { get; } = [];

    /// <summary>Those of <see cref="PartRuns"/> that run in a console of their own, beside the Run console's program.</summary>
    private IEnumerable<PartRun> OwnParts => PartRuns.Where(part => part.Runner != Runner && part.IsRunning);

    /// <summary>Those of a run of several parts whose projects run in the terminal, each in a tab of its own there, while they run.</summary>
    public List<TerminalRun> PartsInTerminal { get; } = [];

    /// <summary>The program Run last started in a tab of the Terminal window, until a run in the Run console comes after it.</summary>
    public TerminalRun? InTerminal { get; set; }

    /// <summary>The program Run started last, wherever it runs: in a tab of the terminal, else the Run console's (a container
    /// run's log there too).</summary>
    public IRunningProgram RunProgram => InTerminal is { } terminal ? terminal : Runner;

    /// <summary>The plan Run last started a program by, in the Run console or the terminal; null after a container run.</summary>
    public LaunchPlan? RunPlan { get; set; }

    /// <summary>The container configuration Run brought up, its log followed by <see cref="Runner"/>, until Stop takes it
    /// down (or the next run comes); its containers are the folder's (<see cref="Containers"/>) until then.</summary>
    public Containers.ContainerRun? ContainerRun { get; set; }

    /// <summary>The container runs Detach let go of, their containers the folder's (taken down as it ends) until the person
    /// chooses to leave them running as theirs as Passenger quits or the folder closes.</summary>
    public List<Containers.ContainerRun> RunsLetGo { get; } = [];

    /// <summary>The dashboards of the project runs that collect their logs and traces, each from its start's bringing it up
    /// until it is taken down with its program; its containers are the folder's (<see cref="Containers"/>) until then.</summary>
    public List<Telemetry.RunDashboard> Dashboards { get; } = [];

    /// <summary>The starts of runs of services under way (Run's, Debug's or Profile's of a container configuration or an Aspire
    /// AppHost), each from its first moment until it is up or has given up: a start of what one starts ends it first, and the
    /// folder's end ends them all, as Stop does.</summary>
    public List<Run.StartUnderWay> Starting { get; } = [];

    /// <summary>Stop of a container run (the one under way, or <paramref name="which"/>, one a start made): its log no longer
    /// followed, and its containers taken down (the .NET services alone when backing services are kept, which then go with
    /// the folder); done once the engine has answered. A run another has replaced is only taken down, its own containers
    /// alone, the one under way left as it is; one Detach let go of is left to the folder.</summary>
    public Task StopContainersAsync(Containers.ContainerRun? which = null)
    {
        UiThread.Check();
        // One Detach let go of is no run's to take down: its containers are the folder's.
        if ((which ?? ContainerRun) is not { IsLetGo: false } run)
        {
            return Task.CompletedTask;
        }
        if (run != ContainerRun)
        {
            return run.StopAsync(run.IsStopped ? null : run.EndSessionsAsync(Debug));
        }
        Runner.Stop();
        // The services debugged and profiled end first, or the adapter fails and the trace loses its rundown.
        Task stopped = run.StopAsync(run.IsStopped ? null : run.EndSessionsAsync(Debug));
        if (!run.Plan.KeepBacking || run.Plan.Backing.Count == 0)
        {
            Containers.EndedProject(run.Plan.Compose);
        }
        return stopped;
    }

    /// <summary>The run being profiled, or null.</summary>
    public ProfilingSession? Profiling
    {
        get;
        set
        {
            field = value;
            ProfiledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The program Profile started, from its hand-over until its end has landed in the Run console, its snapshot
    /// taken or not: Kill, Stop and the folder's end end it.</summary>
    public ProfiledProgram? Profiled
    {
        get => profiled;
        set
        {
            profiled = value;
            ProfiledChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private ProfiledProgram? profiled;

    /// <summary>Profile's program was handed over or has ended, or the run recorded has: the toolbar's Stop and Profile follow.</summary>
    public event EventHandler? ProfiledChanged;

    /// <summary>Ends the Profile still starting (its program running, not yet at the profiler, so not yet <see cref="Profiling"/>),
    /// with the folder as Kill ends it; null when none is.</summary>
    public CancellationTokenSource? ProfileStarting { get; set; }

    /// <summary>The folder's unit tests: those its test projects declare, their runs and their results.</summary>
    public TestController Tests { get; }

    /// <summary>The folder's continuous testing, on while its repository's answer says so.</summary>
    public ContinuousTests Continuous { get; }

    /// <summary>The folder's debugger, its breakpoints with it.</summary>
    public DebugController Debug { get; }

    /// <summary>The Avalonia or WPF app of the Debug tab chosen, which the Live Visual Tree, binding values and agents' app
    /// tools inspect; null while the chosen tab's program is another, or no tab is. Each tab holds its own app
    /// (<see cref="ToolWindows.DebugTab.App"/>), ended with its debugging, so several debugged at once each keep theirs.</summary>
    public LiveApp? LiveApp => Aspire.SelectedService is not null ? Aspire.SelectedInspection : Debug.Chosen?.App;

    /// <summary>What the Live Visual Tree shows: the inspected app (<see cref="LiveApp"/>), else the Godot game chosen
    /// (<see cref="Game"/>), else the app Run runs (<see cref="RunShown"/>), else the Play mode of the Unity Editor linked to
    /// the window (<see cref="UnityPlay"/>); one that has ended only while none of them runs, nor dotnet watch
    /// (<see cref="Watched"/>).</summary>
    public ILiveTreeSource? LiveSource
    {
        get
        {
            ILiveTreeSource?[] sources = [LiveApp, Game, RunShown is { } shown ? shown() : RunApp, UnityPlay];
            return sources.FirstOrDefault(source => source is { State: not LiveAppState.Ended }) ?? (Watched is null ? sources.FirstOrDefault(source => source is not null) : null);
        }
    }

    /// <summary>The app Run runs in the tab the Run window shows; null until a window says, which is <see cref="RunApp"/>.</summary>
    public Func<LiveApp?>? RunShown { get; set; }

    /// <summary>The Run window shows another tab, so what the Live Visual Tree shows may be another.</summary>
    public void RunShownChanged()
    {
        UiThread.Check();
        LiveAppChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The configuration whose run started an app Run runs, no debugger on it, which debugging it starts again; null
    /// for an app of Debug's, a service's, or none.</summary>
    public string? RunOf(ILiveTreeSource? source) => source is not LiveApp app || Debug.Apps.Any(a => a.App == app) ? null
        : app == RunApp ? app.Name : partApps.Where(p => p.App == app).Select(p => p.Run).FirstOrDefault();

    /// <summary>The apps Run runs in tabs of the Run window of their own (a run of several projects), each with its tab's name
    /// and its run's configuration; an ended one until another starts.</summary>
    private readonly List<(string Name, string Run, LiveApp App)> partApps = [];

    /// <summary>A plan as Run launches it in a tab of its own (<paramref name="run"/>'s configuration started it): an app this
    /// machine draws carries the inspector, as Run's one program does; null for any other.</summary>
    public LiveApp? InspectedPart(LaunchPlan plan, string run)
    {
        UiThread.Check();
        foreach ((_, _, LiveApp ended) in partApps.Where(p => p.Name == plan.Name || p.App.State == LiveAppState.Ended))
        {
            ended.Dispose();
        }
        partApps.RemoveAll(p => p.Name == plan.Name || p.App.State == LiveAppState.Ended);
        LiveApp? app = plan.Device is null && plan.MacCatalyst is null ? Reloaded(LiveTree.LiveApp.For(plan, Overlays)) : null;
        if (app is not null)
        {
            partApps.Add((plan.Name, run, app));
            InspectedChanged?.Invoke(this, EventArgs.Empty);
        }
        return app;
    }

    /// <summary>The app dotnet watch runs for Run, which carries no inspector (a file-based program's, say), by its
    /// configuration's name; null for none, a program that draws no windows of its own among them.</summary>
    public string? Watched => watched is { } plan && LiveTree.LiveApp.Inspected(plan) is not null ? plan.Name : null;

    /// <summary>What dotnet watch runs for Run, asked anew whether it is an app, as watch builds it first.</summary>
    private LaunchPlan? watched;

    /// <summary>dotnet watch ended.</summary>
    public void WatchedEnded()
    {
        UiThread.Check();
        if (watched is not null)
        {
            watched = null;
            LiveAppChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The Play mode of the Unity Editor linked to the window, from its start until another starts, saying it ended
    /// once it stops; null before the editor first plays.</summary>
    internal Unity.UnityPlayMode? UnityPlay { get; private set; }

    /// <summary>A Unity Editor linked to the window began to play: its Play mode is what the Live Visual Tree shows where no
    /// app or game is.</summary>
    internal void TakeUnityPlay(Unity.UnityPlayMode play)
    {
        UiThread.Check();
        UnityPlay?.End();
        UnityPlay = play;
        LiveAppChanged?.Invoke(this, EventArgs.Empty);
        play.Begin();
    }

    /// <summary>The Godot game chosen among those running (<see cref="Games"/>), the one started last unless another was
    /// chosen, which Passenger is the remote debugger of: its scene tree, errors and monitors; null before one. Once it
    /// ends it stays chosen, saying so, unless another still runs, which is chosen in its place.</summary>
    public Godot.GodotGame? Game { get; private set; }

    private readonly List<Godot.GodotGame> games = [];

    /// <summary>The Godot games Run, Debug and Profile started that have not ended, the first started first: each a source the
    /// Live Visual Tree can be given (<see cref="ChooseGame"/>). Each ends with its launch's program, and all with the folder.</summary>
    public IReadOnlyList<Godot.GodotGame> Games => games;

    /// <summary>Chooses a running game as the one the Live Visual Tree and agents' tools follow.</summary>
    public void ChooseGame(Godot.GodotGame game)
    {
        UiThread.Check();
        if (games.Contains(game) && Game != game)
        {
            Game = game;
            LiveAppChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A plan as a launch starts it, a Godot game's with Passenger listening for it as its remote debugger, the game
    /// chosen (<see cref="Game"/>) and among <see cref="Games"/> until the launch ends it with its program; any other plan as
    /// it is, and no game. With <paramref name="scripts"/> (Debug's) its GDScript is debugged from its first line.</summary>
    public (LaunchPlan Plan, Godot.GodotGame? Game) Listened(LaunchPlan plan, Godot.GodotScriptStart? scripts = null)
    {
        UiThread.Check();
        (LaunchPlan listened, Godot.GodotGame? game) = Godot.GodotGame.Listen(plan, scripts);
        if (game is not null && plan.GodotInPane && InPane is { } pane)
        {
            listened = pane(listened, game);
        }
        if (game is not null)
        {
            TakeGame(game);
        }
        return (listened, game);
    }

    /// <summary>What a game whose configuration draws it in the window's Game window is started with to draw there, the
    /// window taking it to hold; the plan as it was, said why, where it cannot.</summary>
    public Func<LaunchPlan, Godot.GodotGame, LaunchPlan>? InPane { get; set; }

    /// <summary>A game taken among <see cref="Games"/> and chosen: one a launch listens for, or one Godot's editor plays, heard
    /// through Passenger's addon there (<see cref="Godot.GodotGame.Relay"/>).</summary>
    public void TakeGame(Godot.GodotGame game)
    {
        UiThread.Check();
        if (Game is { State: LiveAppState.Ended } ended && !games.Contains(ended))
        {
            ended.Dispose();
        }
        games.Add(game);
        game.StateChanged += (_, _) => OnGameState(game);
        Game = game;
        GameStarted?.Invoke(this, game);
        LiveAppChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A game that ended leaves <see cref="Games"/>; where it was chosen and another runs, the newest of those is.</summary>
    private void OnGameState(Godot.GodotGame game)
    {
        if (game.State != LiveAppState.Ended || !games.Remove(game) || IsEnded)
        {
            return;
        }
        if (Game == game && games.Count > 0)
        {
            Game = games[^1];
            game.Dispose();
        }
        LiveAppChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A Godot game was launched, Passenger listening for it.</summary>
    public event EventHandler<Godot.GodotGame>? GameStarted;

    /// <summary>The errors the last Godot game launched raised, pinned to their lines.</summary>
    public Godot.GodotErrorPins ErrorPins { get; } = new();

    /// <summary>How each step of the features last run went, on its line.</summary>
    public Bdd.StepRuns StepRuns { get; } = new();

    /// <summary>The chosen Debug tab's app as <see cref="LiveAppChanged"/> last told it.</summary>
    private LiveApp? liveAppTold;

    /// <summary>Another app is being inspected, or none.</summary>
    public event EventHandler? LiveAppChanged;

    /// <summary>A plan as Debug launches it, and the app it is: an Avalonia or WPF app's carries the inspector the Live Visual
    /// Tree talks to (its startup hook, and a socket of the app's own), which its Debug tab holds; any other's is the plan
    /// itself, with no app.</summary>
    public (LaunchPlan Plan, LiveApp? App) Inspected(LaunchPlan plan)
    {
        UiThread.Check();
        LiveApp? app = Reloaded(LiveTree.LiveApp.For(plan, Overlays, debugged: true));
        return (app?.Plan ?? plan, app);
    }

    /// <summary>An app Run, Debug or an AppHost launches, given its XAML Hot Reload, which keeps what its build read of the folder's XAML.</summary>
    private LiveApp? Reloaded(LiveApp? app)
    {
        if (app is not null)
        {
            LiveTree.XamlHotReload xaml = new(app, setup.Editors.TextOf, Xaml.ProjectAsync);
            app.Xaml = xaml;
            if (Index.Root is { } root)
            {
                IdeErrors.Observe(xaml.KeepBuiltAsync([.. Index.Files.Where(LiveTree.XamlHotReload.Reaches).Select(f => Path.Combine(root, f))]));
            }
        }
        return app;
    }

    /// <summary>A Debug tab came, went or was chosen: the chosen tab's app may be another, and the apps whose failed bindings
    /// Problems lists others.</summary>
    private void OnDebugTabsChanged()
    {
        if (IsEnded)
        {
            return;
        }
        if (LiveApp != liveAppTold)
        {
            liveAppTold = LiveApp;
            LiveAppChanged?.Invoke(this, EventArgs.Empty);
        }
        InspectedChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The starts of apps Run and Debug started on devices, each held from before its first step there until what it
    /// put in is out again: Stop waits for them, and the folder's end takes out what each still holds within a limit of its
    /// own (<see cref="EndOnDevices"/>), so a Passenger that quits leaves no port forwarded to an app, nor an app marked as
    /// debugged.</summary>
    private readonly List<DeviceStart> onDevices = [];

    /// <summary>A start of the app of a program named <paramref name="name"/> on its device, held from now until what it puts
    /// in there is out again, however its start, its run or session, or the folder ends.</summary>
    public DeviceStart StartsOnDevice(string name, IDeviceApp app)
    {
        UiThread.Check();
        onDevices.RemoveAll(d => d.Out.IsCompleted);
        DeviceStart start = new(name, app);
        onDevices.Add(start);
        return start;
    }

    /// <summary>Done once the apps on devices of the program named <paramref name="name"/> (of every program where null) have
    /// ended there, their processes gone and what their starts put in taken out, however each ended, and each of their
    /// starts still under way, as Stop ends it, has taken out what it put in or handed it to its run's or session's end:
    /// what a Stop waits for after its runs and sessions here.</summary>
    public Task EndedOnDevicesAsync(string? name = null)
    {
        UiThread.Check();
        return Task.WhenAll(onDevices.Where(d => name is null || d.Name == name).Select(d => d.Settled.IsCompleted ? d.Out : d.Settled));
    }

    /// <summary>The simulators the folder's starts booted, by their simctl and UDID, shut down again at its end
    /// (<see cref="EndOnDevices"/>); those it found running are left as they were.</summary>
    private readonly List<(string Simctl, string Udid)> booted = [];

    private readonly Lock bootedGate = new();

    /// <summary>Whether the folder's end has taken the simulators it booted, so one booted later is shut down at once.</summary>
    private bool bootedTaken;

    /// <summary>A simulator a start of the folder's booted, shut down with the folder, at once where the folder has ended. Any thread.</summary>
    public void Booted(string simctl, string udid)
    {
        AppleSimulators.Booting(simctl, udid);
        lock (bootedGate)
        {
            if (!bootedTaken)
            {
                booted.Add((simctl, udid));
                return;
            }
        }
        // Unheld: the folder has ended, and the process may wait for nothing more.
        IdeErrors.Observe(BackgroundWork.Unheld(() => AppleSimulators.ShutDownAsync(simctl, udid)));
    }

    /// <summary>A simulator a start of the folder's booted shut down again at once, as that start ended before its install,
    /// and no longer the folder's to shut down at its end. Any thread; done once it is down.</summary>
    public Task ShutDownBootedAsync(string simctl, string udid)
    {
        lock (bootedGate)
        {
            booted.Remove((simctl, udid));
        }
        return AppleSimulators.ShutDownAsync(simctl, udid);
    }

    /// <summary>What every start on a device still holds there taken out at once, then the simulators the folder's starts
    /// booted shut down, off the window's thread, whose loop may stop first: done once all of it is out, or
    /// <see cref="DeviceLaunches.EndLimit"/> after, the rest named in the log.</summary>
    private Task EndOnDevices()
    {
        Task starts = Task.WhenAll(onDevices.Select(d => d.Out.IsCompleted ? d.Out : BackgroundWork.Unheld(d.EndNowAsync)));
        (string Simctl, string Udid)[] shut;
        lock (bootedGate)
        {
            bootedTaken = true;
            shut = [.. booted];
            booted.Clear();
        }
        // Unheld: the process waits for it once the window's loop has stopped.
        Task down = shut.Length == 0 ? starts : BackgroundWork.Unheld(async () =>
        {
            await starts.Ended();
            await Task.WhenAll(shut.Select(b => AppleSimulators.ShutDownAsync(b.Simctl, b.Udid)));
        });
        return Within(DeviceLaunches.EndLimit, Folder, [("the apps on devices", down)]);
    }

    /// <summary>The Avalonia or WPF app Run started last, inspected for its failed bindings, agents' tools and, where no
    /// app is debugged, the Live Visual Tree; null after any other program, or one Hot Reload runs. It ends with its run, and with the
    /// folder.</summary>
    public LiveApp? RunApp { get; private set; }

    /// <summary>A plan as Run launches it: an Avalonia or WPF app's carries the inspector, as Debug's does, unless Hot Reload
    /// runs it, whose dotnet watch is a .NET program of its own that would load the inspector first.</summary>
    public LaunchPlan InspectedRun(LaunchPlan plan, bool hotReload)
    {
        UiThread.Check();
        RunApp?.Dispose();
        RunApp = hotReload ? null : Reloaded(LiveTree.LiveApp.For(plan, Overlays));
        watched = hotReload ? plan : null;
        InspectedChanged?.Invoke(this, EventArgs.Empty);
        LiveAppChanged?.Invoke(this, EventArgs.Empty);
        return RunApp?.Plan ?? plan;
    }

    /// <summary>The Avalonia app Profile started last, which records its frames for the profiler while it is profiled and
    /// shows the overlays the Run window sets (its output is the Run window's); null after any other program. It ends with
    /// its run, and with the folder.</summary>
    public LiveApp? ProfiledApp { get; private set; }

    /// <summary>A plan as Profile launches it: an Avalonia app's carries the inspector, as Run's does; a WPF app's none, as
    /// what it records (frames, overlays) is Avalonia's.</summary>
    public LaunchPlan InspectedProfile(LaunchPlan plan)
    {
        UiThread.Check();
        ProfiledApp?.Dispose();
        ProfiledApp = LiveTree.LiveApp.For(plan, Overlays, wpf: false);
        InspectedChanged?.Invoke(this, EventArgs.Empty);
        return ProfiledApp?.Plan ?? plan;
    }

    /// <summary>Avalonia's renderer debug overlays (by the names of its flags) an inspected launch shows from its first
    /// window: the launch option the Run and Debug windows' overlay toggles leave, so a launch after shows what the one
    /// before was left showing.</summary>
    public IReadOnlyList<string> Overlays { get; set; } = [];

    /// <summary>Run, Debug or Profile launched another app, inspected or not.</summary>
    public event EventHandler? InspectedChanged;

    /// <summary>The bindings that failed in the inspected apps Problems lists (<see cref="InspectedApps"/>), each once with
    /// its count: those of an app that ended stay until the next Run, or while its tab is there.</summary>
    public IEnumerable<(LiveApp App, BindingFailure Failure)> FailedBindings =>
        InspectedApps.SelectMany(app => app.Bindings.Select(failure => (app, failure)));

    /// <summary>The apps the folder's launches put Passenger's inspector in, an app once: Run's last, Profile's last, each
    /// Debug tab's, and each service an AppHost runs; ended ones too, until the next of their kind. Problems, agents' app
    /// tools and the overlays each take those they act on from it.</summary>
    public IReadOnlyList<InspectedApp> Inspecting => [.. new[]
        {
            RunApp is { } run ? new InspectedApp(run, RunningKind.Run, "run") : null,
            ProfiledApp is { } profiled ? new InspectedApp(profiled, RunningKind.Profile, "profile") : null,
        }.OfType<InspectedApp>()
        .Concat(partApps.Select(p => new InspectedApp(p.App, RunningKind.Run, p.Name)))
        .Concat(Debug.Apps.Select(a => new InspectedApp(a.App, RunningKind.Debug, a.Tab.Name) { Tab = a.Tab }))
        .Concat(Aspire.Apps.SelectMany(app => app.Services.Where(service => service.Inspection is not null)
            .Select(service => new InspectedApp(service.Inspection!, RunningKind.Service, app.NameOf(service)))))
        .DistinctBy(a => a.App)];

    /// <summary>The inspected apps whose failed bindings Problems lists: all but Profile's, whose output is the profiler's.</summary>
    public IEnumerable<LiveApp> InspectedApps => Inspecting.Where(a => a.Kind != RunningKind.Profile).Select(a => a.App);

    /// <summary>The runs of services under way: the container run's, and each Aspire AppHost's the window started.</summary>
    public IReadOnlyList<ServiceRun> ServiceRuns => [.. ContainerRun is { IsStopped: false } containers ? new ServiceRun[] { containers } : [],
        .. Aspire.Apps.Where(app => !app.IsTest && !app.IsStopped)];

    /// <summary>What the folder runs now, a program once: Run's (in the Run console or the terminal, while Run's plan is its),
    /// each project of a run of several parts and each copy of a game in a tab of its own, Profile's until its end has landed, each live Debug tab's, and each started .NET service of the runs of services under
    /// way. The one list the Requests window, the routes' addresses and Attach Profiler read.</summary>
    public IReadOnlyList<RunningProgram> Running
    {
        get
        {
            List<RunningProgram> running = [];
            if (RunProgram is { IsRunning: true } run && RunPlan is { } plan && !PartsInTerminal.Any(part => part == run))
            {
                running.Add(new RunningProgram(RunningKind.Run, plan.Name, plan.Project) { Process = run.ProcessId, Plan = plan, App = RunApp });
            }
            running.AddRange(OwnParts.Where(part => part.Plan is not null).Select(part =>
                new RunningProgram(RunningKind.Run, part.Name, part.Plan!.Project) { Process = part.ProcessId, Plan = part.Plan, App = part.App, Part = part }));
            running.AddRange(PartsInTerminal.Where(part => part is { IsRunning: true, Plan: not null }).Select(part =>
                new RunningProgram(RunningKind.Run, part.Name, part.Plan!.Project) { Process = part.ProcessId, Plan = part.Plan, Part = part }));
            if (Profiled is { } program && !program.Landed.IsCompleted)
            {
                running.Add(new RunningProgram(RunningKind.Profile, program.Name, null)
                {
                    Process = program.Run.Place is null ? program.Run.ProcessId : null,
                    App = ProfiledApp,
                });
            }
            foreach (DebugTab tab in Debug.Tabs.Where(t => t.IsLive && t.Session is not null))
            {
                Task<int> started = tab.Session!.ProcessStarted;
                bool local = tab.Session.IsLocal;
                running.Add(new RunningProgram(RunningKind.Debug, tab.Name, tab.Plan?.Project)
                {
                    Process = local && started.IsCompletedSuccessfully ? started.Result : null,
                    Starting = local && !started.IsCompleted ? started : null,
                    Plan = tab.Plan,
                    App = tab.App,
                    Tab = tab,
                });
            }
            foreach (ServiceRun services in ServiceRuns)
            {
                running.AddRange(services.Services.Where(s => s.Starts && !services.LeftUnstarted(s)).Select(service =>
                    new RunningProgram(RunningKind.Service, services.NameOf(service), service.Project)
                    {
                        Services = services,
                        Service = service,
                        App = (service as AspireResourceRun)?.Inspection,
                    }));
            }
            return running;
        }
    }

    /// <summary>The folder's Git working tree, once its lookup (<see cref="Start"/>) has found one.</summary>
    public VcsController Vcs { get; } = new();

    /// <summary>The other repositories the folder holds (<see cref="Passenger.Vcs.GitRepositories"/>), each with Git of its own, found once
    /// the folder's own lookup has ended.</summary>
    public IReadOnlyList<VcsController> Others => others;

    private readonly List<VcsController> others = [];

    /// <summary>Done once the folder's other repositories are found and read.</summary>
    public Task OthersFound { get; private set; } = Task.CompletedTask;

    /// <summary>Every repository of the folder with Git to show: its own, where it is in one, then the others.</summary>
    public IReadOnlyList<VcsController> Repositories => [.. Vcs.Repository is null ? [] : new[] { Vcs }, .. others.Where(o => o.Repository is not null)];

    /// <summary>The other repositories found, or the folder's own taken in or let go.</summary>
    public event EventHandler? RepositoriesChanged;

    /// <summary>A file's text as it was by the hashes a program's symbols record of it: Local History's, else the one a commit checked
    /// out lately holds; null where neither has it.</summary>
    public async Task<byte[]?> KeptTextAsync(string path, IReadOnlyList<Dap.DapChecksum> recorded) =>
        LocalHistory is { } history && await BackgroundWork.Run(() => recorded.Where(sum => sum.Algorithm == "SHA256").Select(sum => history.ContentHashed(sum.Checksum)).FirstOrDefault(bytes => bytes is not null)) is { } seen ? seen
            : VcsFor(path).Repository is { } git ? await git.LatelyAsync(path, bytes => Debugging.BuiltTexts.Matches(recorded, bytes)) : null;

    /// <summary>The Git of the repository holding a path: the innermost of the others holding it, else the folder's own.</summary>
    public VcsController VcsFor(string path) =>
        others.Where(o => o.Repository is { } other && PathNames.Within(path, other.Root)).MaxBy(o => o.Repository!.Root.Length) ?? Vcs;

    /// <summary>The Git of the repository a file or folder lies in, as git finds it there: the folder's own, another the
    /// folder holds, or, for one of neither (a repository beside the folder, a submodule's file), one opened for the asker
    /// alone, which ends with the answer. None where git finds none there, with why where it refused the one it found.</summary>
    public async Task<FoundRepository> RepositoryAtAsync(string path)
    {
        (VcsController? followed, Passenger.Vcs.GitLookup? found) = await LookedForAsync(path);
        if (followed is not null || found?.Tree is not { } tree)
        {
            return new FoundRepository(followed, found?.Refused);
        }
        VcsController own = new() { Work = setup.Work, Watching = setup.Watching };
        await own.OpenAsync(tree.Root);
        return new FoundRepository(own.Repository is null ? null : own, own.Refused, own);
    }

    /// <summary>Whether a file or folder lies in the folder's own repository, whose files alone the Git window's history and
    /// the branches and revisions a file is compared with are of.</summary>
    public async Task<bool> InOwnRepositoryAsync(string path) => (await LookedForAsync(path)).Followed == Vcs;

    /// <summary>Whether a file lies in a repository the session follows, the folder's own or another it holds.</summary>
    public async Task<bool> IsFollowedAsync(string path) => (await LookedForAsync(path)).Followed is not null;

    /// <summary>The folder's Git holding a file or folder, else what git finds where it lies (where it lay, deleted): a
    /// submodule's top is its repository's, which records it as one of its files.</summary>
    private async Task<(VcsController? Followed, Passenger.Vcs.GitLookup? Found)> LookedForAsync(string path)
    {
        UiThread.Check();
        await Vcs.Opened;
        if (Repositories.FirstOrDefault(r => r.Submodules.Contains(path, PathNames.Comparer)) is { } above)
        {
            return (above, null);
        }
        Passenger.Vcs.GitLookup found = await Passenger.Vcs.Git.OpenAsync(await BackgroundWork.Run(() =>
        {
            string there = path;
            while (!Directory.Exists(there) && Path.GetDirectoryName(there) is { } holding)
            {
                there = holding;
            }
            return there;
        }));
        return (found.Tree is { } tree ? Repositories.FirstOrDefault(r => PathNames.Same(r.Repository!.Root, tree.Root)) : null, found);
    }

    /// <summary>Which Git each open file follows, its change bars and blame, by the repository holding it.</summary>
    private readonly Dictionary<OpenDocument, VcsController> following = [];

    /// <summary>The Git an open file follows, of the repository holding it.</summary>
    public VcsController GitOf(OpenDocument document) => following.GetValueOrDefault(document) ?? Vcs;

    /// <summary>Raised on the window's thread as a file's blame lands, whichever repository holds it.</summary>
    public event EventHandler<OpenDocument>? Blamed;

    /// <summary>Which of the folder's files Git ignores, asked for many at once.</summary>
    public IgnoredFiles Ignored => ignored ??= new IgnoredFiles(Folder, async () =>
    {
        // Asked from the thread pool, where the repositories are the window's thread's to name, once they are found.
        Task opened = await UiThread.InvokeAsync(() => Vcs.Opened);
        await opened;
        return await UiThread.InvokeAsync<IReadOnlyList<IgnoredFiles.Place>>(() => [.. Repositories.Select(r => new IgnoredFiles.Place(r.Repository!, r.Submodules))]);
    });

    private IgnoredFiles? ignored;

    /// <summary>Finds the folder's other repositories once its own lookup has ended, each opened with Git of its own, and
    /// moves the open files under one to it.</summary>
    private async Task FindOthersAsync()
    {
        string? folder = Folder;
        await Vcs.Opened;
        if (folder is null || Folder != folder)
        {
            return;
        }
        IReadOnlyList<Passenger.Vcs.Git> found = await Passenger.Vcs.GitRepositories.UnderAsync(folder, Vcs.Repository?.Root);
        if (found.Count == 0 || Folder != folder || IsEnded)
        {
            return;
        }
        foreach (Passenger.Vcs.Git tree in found)
        {
            VcsController other = new() { Work = setup.Work, Watching = setup.Watching };
            other.Activity = name => LocalHistory?.During(name.Shown);
            other.ActivityOver = (name, files) => LocalHistory?.OverOwn(name.Shown, files);
            other.LookFirst = paths => LookFirstAsync(other, paths);
            other.Changed += (_, _) => HeldBack.Follow(other);
            other.HistoryChanged += (_, _) => Ignored.Forget();
            other.Blamed += (_, document) => Blamed?.Invoke(this, document);
            others.Add(other);
            await other.OpenAsync(tree.Root);
        }
        FollowRepositories([.. following.Keys]);
        RepositoriesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Has open files followed by the Git of the repository each lies in now.</summary>
    private void FollowRepositories(IEnumerable<OpenDocument> documents)
    {
        foreach (OpenDocument document in documents)
        {
            if (following.TryGetValue(document, out VcsController? was) && VcsFor(document.Path) is { } now && now != was)
            {
                bool wanted = was.IsBlameWanted(document);
                was.Detach(document);
                now.Attach(document);
                now.WantBlame(document, wanted);
                following[document] = now;
            }
        }
    }

    /// <summary>Ends once every move made so far is in the index of each repository it is of.</summary>
    public Task MovesIndexed => Task.WhenAll([Vcs.MovesIndexed, .. others.Select(o => o.MovesIndexed)]);

    private RepositoryMoves InRepositories => inRepositories ??= new RepositoryMoves(() => Repositories, Vcs);

    private RepositoryMoves? inRepositories;

    public BookmarkStore Bookmarks { get; } = new();

    /// <summary>What the folder had the container engine start, and the labels it goes on with: ended with the folder.</summary>
    public Containers.FolderContainers Containers { get; }

    /// <summary>Where the container tools come from that reach a program in a container, for Attach and a container run alike.</summary>
    public Containers.ContainerToolsSource ContainerTools => setup.ContainerTools();

    /// <summary>What the folder's .http requests may take from the person's computer to a host, as they answered.</summary>
    public Endpoints.EndpointGrants EndpointGrants { get; } = new();

    /// <summary>The environment the folder's .http requests go with.</summary>
    public Endpoints.EndpointEnvironment EndpointEnvironment { get; } = new();

    /// <summary>The last exchange of each named .http request the session sent, in its memory alone, which request variables read.</summary>
    public Endpoints.SentRequests SentRequests { get; } = new();

    /// <summary>The requests the person changed in a route's window and saved in no .http file, in the session's memory alone.</summary>
    public Endpoints.RouteDrafts RouteDrafts { get; } = new();

    /// <summary>The OpenAPI documents the person named for the folder's web projects whose code names none.</summary>
    public Endpoints.OpenApiNames OpenApiNames { get; } = new();

    /// <summary>The OpenAPI document each of the folder's apps last gave a test or a generate.</summary>
    public Endpoints.AppDocuments AppDocuments { get; } = new();

    /// <summary>The routes the folder's web projects declare in their code, as the language server's extension last read them.</summary>
    public Endpoints.RouteCatalog Routes { get; } = new();

    /// <summary>The Reqnroll and SpecFlow projects' bindings, read from their code.</summary>
    public Bdd.StepCatalog Steps { get; } = new();

    /// <summary>The profile each project last published with, which Publish Again publishes it with.</summary>
    public PublishMemory Publishing { get; } = new();

    /// <summary>The messages committed from the Commit window in each of the folder's repositories, which its message history offers.</summary>
    public Passenger.App.Vcs.CommitMessages CommitMessages { get; } = new();

    /// <summary>The files and changes unticked in the Commit window in each of the folder's repositories, left out of its
    /// commits and of an agent's that names no file, followed through each status read of them.</summary>
    public Passenger.App.Vcs.HeldBack HeldBack { get; } = new();

    /// <summary>What is read of the files a Git operation of <paramref name="vcs"/> is about to write: Local History their
    /// bytes, and the holds of those held back whole the changes they make, which a stash takes away; neither stops it.</summary>
    private Task LookFirstAsync(VcsController vcs, IReadOnlyList<string> paths)
    {
        Task changes = HeldBack.ReadChangesAsync(vcs, paths);
        IdeErrors.Observe(changes);
        return Task.WhenAll(LocalHistory?.LookBeforeAsync(paths) ?? Task.CompletedTask, changes.Ended());
    }

    /// <summary>The language server on the folder's projects, or null for a folder with none (or no folder).</summary>
    public CSharpService? CSharp { get; private set; }

    /// <summary>The XAML of the folder's projects, read by Passenger's own XAML for each XAML file open.</summary>
    public Xaml.XamlService Xaml { get; } = new();

    /// <summary>The scenes and resources of the folder's Godot projects, read once each is asked about and followed.</summary>
    public Godot.GodotSceneIndex GodotScenes { get; }

    /// <summary>The text-serialized assets of the folder's Unity project, read as asked and followed through the folder's watcher.</summary>
    public Unity.UnityAssetIndex UnityAssets { get; }

    /// <summary>The run settings file a GoDotTest game's project names (RunSettingsFilePath, as MSBuild evaluates it) and
    /// the test scene it names (<see cref="Testing.GoDotTests.SceneParameter"/>); nulls for none.</summary>
    private async Task<(string? Settings, string? Scene)> GoDotChosenAsync(string project)
    {
        if (Folder is not { } root || Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is not { } model
            || await Testing.TestAssemblies.RunSettingsOfAsync(model, root, Workspace, CancellationToken.None) is not { } settings)
        {
            return (null, null);
        }
        return (settings, await BackgroundWork.Run(() => File.Exists(settings) ? Testing.GoDotTests.ChosenScene(File.ReadAllText(settings)) : null));
    }

    /// <summary>Where a GoDotTest game's tests start (<see cref="Testing.GoDotTests.StartOf"/>), its scripts read off the
    /// window's thread as the disk holds them, with the game's symbols.</summary>
    private static Task<Testing.GoDotTests.Start> GoDotStartAsync(Passenger.Workspace.GodotScenes scenes, (string? Settings, string? Scene) chosen,
        Microsoft.CodeAnalysis.CSharp.CSharpParseOptions? parsing)
    {
        return BackgroundWork.Run(() => Testing.GoDotTests.StartOf(scenes, res => scenes.FileOf(res) is { } file ? Read(file) : null, chosen.Scene, parsing) with
        {
            Settings = chosen.Settings,
        });

        string? Read(string file)
        {
            try
            {
                return File.Exists(file) ? File.ReadAllText(file) : null;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>The engine's API and classes as the Godot Settings name or found gives them.</summary>
    internal Godot.GodotEngineApis GodotApis { get; }

    /// <summary>The stylesheets the folder's pages link, read as they are asked for and followed through the watcher.</summary>
    public Web.PageStylesheets Stylesheets { get; }

    /// <summary>The marks of the open Godot scenes and resources, read against their project's scenes and code.</summary>
    internal Godot.GodotSceneMarks GodotMarks { get; }

    /// <summary>Godot's shader front end, which the session's shaders are checked by.</summary>
    internal Godot.GodotShaderChecker GodotShaderChecker { get; }

    /// <summary>The person's Godot editors open on the folder's projects, asked for what completion offers; let go of with it.</summary>
    internal Godot.GodotIdeLink GodotIde { get; } = new();

    /// <summary>The open shaders' marks from Godot's compiler, and what it read of their uniforms.</summary>
    internal Godot.GodotShaderMarks GodotShaders { get; }

    /// <summary>The door for Passenger's addon in Godot's editors on the folder's Godot project, listening once the window
    /// asks and ended with the session.</summary>
    internal Godot.GodotEditorLink GodotEditors { get; } = new();

    /// <summary>The door for Passenger's package in the Unity editors on the folder's Unity project, listening once the window
    /// asks and ended with the session.</summary>
    internal Unity.UnityEditorLink UnityEditors { get; } = new();

    /// <summary>The open GDScripts' own trees and types.</summary>
    internal Godot.GodotScriptTypes GodotScriptTypes { get; }

    /// <summary>What the open Godot files are read against changed (the project's files, or which Godot project a file is of):
    /// the open scenes, shaders and scripts each checked again once such changes pause.</summary>
    private void GodotFilesChanged()
    {
        GodotMarks.Changed();
        GodotShaders.Changed();
        GodotScriptTypes.Changed();
    }

    /// <summary>Holds the next reading of an open GDScript (<see cref="Godot.GodotScriptTypes.HoldNextTyping"/>).</summary>
    public Task HoldNextScriptReading(Task until) => GodotScriptTypes.HoldNextTyping(until);

    /// <summary>The folder of the Godot project a file is of: the one its project builds a game for or runs as a host
    /// (<see cref="ProjectModel.NamedGodotFolder"/>), else the Godot project of GDScript alone it lies in
    /// (<see cref="WorkspaceModel.ScriptGames"/>), the innermost; null for a file of none.</summary>
    public string? GodotOf(string path) => ProjectOf(path)?.NamedGodotFolder
        ?? Workspace?.ScriptGames(Projects).Where(g => PathNames.IsUnder(path, g)).MaxBy(g => g.Length);

    /// <summary>The project of a game engine keeping companions beside its files that a path is of (<see cref="CompanionFiles"/>):
    /// its Godot project, else the folder's Unity project where it lies among its assets or packages; null for none.</summary>
    public CompanionProject? CompanionsOf(string path) =>
        GodotOf(path) is { } godot ? new CompanionProject(GameEngine.Godot, godot)
        : Workspace?.Unity is { } unity && UnityProject.OwnFolders(unity).Any(own => PathNames.IsUnder(path, own)) ? new CompanionProject(GameEngine.Unity, unity)
        : null;

    /// <summary>The folder of the Godot project a C# file's project builds a game for or runs as a host; null for a file of none.</summary>
    private string? BuiltGodotOf(string path) => ProjectOf(path)?.NamedGodotFolder;

    /// <summary>What Run, Debug and Profile run among: the folder's projects, then what stands for each Godot project of
    /// GDScript alone it holds (<see cref="ProjectModel.OfScriptGame"/>), which no other part of the IDE takes for a project.</summary>
    public IReadOnlyList<ProjectModel> RunProjects => Workspace?.ScriptGames(Projects).ToList() is { Count: > 0 } games
        ? [.. Projects, .. games.Select(ProjectModel.OfScriptGame)] : Projects;

    /// <summary>The code help in the folder's project, .props and .targets files, from MSBuild's evaluation in the project host.</summary>
    public MSBuild.MSBuildService MSBuild { get; }

    /// <summary>The open files Passenger reads for itself (an .editorconfig, a .slnx) marked where it cannot use what they say.</summary>
    internal FileChecks FileChecks => field ??= new FileChecks(() => CSharp, () => Vcs.Repository, ToolSaidOf);

    /// <summary>What was said of each file, and of those it includes, as its code was last made (<see cref="CustomTool"/>), by its path.</summary>
    private readonly Dictionary<string, IReadOnlyList<ToolSaid>> toolSaid = new(PathNames.Comparer);

    /// <summary>What was said as a file's code was made, shown at its lines in the open files until it is made again.</summary>
    internal void ToolSaid(string source, IReadOnlyList<ToolSaid> said)
    {
        if (toolSaid.GetValueOrDefault(source, []).Count == 0 && said.Count == 0)
        {
            return;
        }
        toolSaid[source] = said;
        FileChecks.Changed();
    }

    private IReadOnlyList<ToolSaid> ToolSaidOf(string path) => [.. toolSaid.Values.SelectMany(s => s).Where(s => PathNames.Same(s.Path, path)).Distinct()];

    /// <summary>The open .feature files read and their steps matched to their project's bindings.</summary>
    internal Bdd.FeatureChecks Features => field ??= new Bdd.FeatureChecks(this);

    /// <summary>The open Unity shaders read as ShaderLab, their mistakes marked (<see cref="Unity.ShaderLabChecks"/>).</summary>
    internal Unity.ShaderLabChecks ShaderLab { get; } = new();

    /// <summary>The open Web Forms pages read for their directives and server controls (<see cref="WebForms.PageChecks"/>).</summary>
    internal WebForms.PageChecks Pages => field ??= new WebForms.PageChecks(Xaml, document => Web?.For(document), () => setup.Editors.Texts(), () => Folder, () => (Index.Root, Index.Files),
        SiteReferences.WhyNot, () => CSharp?.Session);

    /// <summary>The open views of .NET Framework's Razor, whose C# the language server answers (<see cref="WebForms.ViewChecks"/>).</summary>
    internal WebForms.ViewChecks Views => field ??= new WebForms.ViewChecks(() => CSharp?.Session, document => Web?.For(document), () => setup.Editors.Texts(), () => Folder, () => (Index.Root, Index.Files));

    /// <summary>The code of the folder's web sites of no project file, as the C# service has it.</summary>
    internal WebForms.SiteCode SiteCode
    {
        get
        {
            if (field is null)
            {
                field = new WebForms.SiteCode(() => Workspace?.WebSites ?? [], SiteReferences.WhyNot, Xaml.SiteAsync, () => setup.Editors.Texts(),
                    path => Projects.FirstOrDefault(p => PathNames.Same(p.Path, path))?.Property(Passenger.Host.CarriedProperties.TargetPath),
                    Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "siteCode"));
                Pages.PageOf = field.PageOf;
                field.Changed += (changed, gone) =>
                {
                    CSharp?.Reload(changed);
                    IdeErrors.Observe(CSharp?.UnloadAsync(gone) ?? Task.CompletedTask);
                };
            }
            return field;
        }
    }

    /// <summary>What the pages of a web site of no project file know .NET Framework's controls by, brought as the first lacks it.</summary>
    private WebForms.SiteReferences SiteReferences
    {
        get
        {
            if (field is null)
            {
                field = new WebForms.SiteReferences(this, Passenger.App.State.StateStore.CacheIn(setup.StateFolder, "siteReferences"));
                field.Ended += (_, _) =>
                {
                    Pages.Changed();
                    SiteCode.Read();
                };
                TrustChanged += (_, _) => Pages.Changed();
            }
            return field;
        }
    }

    /// <summary>The open Unity assets' references into actions assets checked through the linked Unity Editor (<see cref="Unity.UnityAssetChecks"/>).</summary>
    internal Unity.UnityAssetChecks UnityChecks => field ??= new Unity.UnityAssetChecks(
        path => CompanionsOf(path) is { Engine: Passenger.Workspace.GameEngine.Unity } unity ? (UnityAssets, unity.Folder) : null,
        folder => UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder)));

    /// <summary>For a test: the next check of an AppHost of another language holds once it has read its Aspire secrets,
    /// until let go.</summary>
    public CheckHold HoldNextAppHostCheck() => AppHostChecks.HoldNextCheck();

    /// <summary>The open AppHosts of another language than C# read for their resource names (<see cref="Passenger.App.Aspire.AppHostChecks"/>).</summary>
    internal AppHostChecks AppHostChecks => field ??= Checking(new AppHostChecks(
        path => AspireAppHosts.RunsThroughCli(path) && Configurations.SingleFileAppHosts.Contains(path, PathNames.Comparer), document => Web?.For(document),
        () => setup.Editors.Texts()));

    /// <summary>The AppHost checks, each read of an open AppHost telling its services' help that what it gives them may have changed.</summary>
    private AppHostChecks Checking(AppHostChecks checks)
    {
        checks.Read += _ => CSharp?.AspireGraphChanged();
        return checks;
    }

    /// <summary>The AppHosts the open files were last read for.</summary>
    private IReadOnlyList<string>? appHostsChecked;

    /// <summary>The folder's NuGet: its package sources, feeds and known vulnerabilities, and the one way its projects'
    /// packages change, which the NuGet window, MSBuild files' code help, Migrations and an agent all use.</summary>
    public FolderPackages Packages { get; }

    /// <summary>JavaScript, TypeScript, HTML, CSS and JSON for the folder's files, each kind's language server started as
    /// its first file opens; null with no folder.</summary>
    public Web.WebLanguages? Web { get; private set; }

    /// <summary>Where an open file's outline comes from, which File Structure, the Structure window and an agent's
    /// outline read: a Markdown file's headings, a XAML file's elements, a Razor file's markup and code, a GDScript's
    /// members and a Unity shader's blocks as Passenger reads them, else the C# server's document, else its web
    /// language's, else a C# file's own parse until the server has it, else a Godot project's scene or a Unity project's
    /// asset as Passenger reads it; null while none has it.</summary>
    public Passenger.App.Navigation.FileOutline? OutlineOf(OpenDocument document) =>
        document.Language == Languages.Language.Markdown ? new Editors.MarkdownOutline(document.Text)
        : document.Language == Languages.Language.Xaml ? new Xaml.XamlOutline(document.Text)
        : document.Language == Languages.Language.Razor ? new CSharp.RazorOutline(document, this, path => setup.Editors.Find(path)?.Text.Snapshot)
        : document.Language == Languages.Language.Gherkin ? new Editors.FeatureOutline(document, Features)
        : Godot.GodotScriptTypes.IsScript(document.Path) ? new Godot.GDScriptOutline(document.Text)
        : document.Language == Languages.Language.ShaderLab ? new Unity.ShaderLabOutline(document.Text)
        : (CSharp?.For(document)?.Lsp ?? Web?.For(document)?.Lsp) is { } lsp ? Passenger.App.Navigation.FileOutline.Served(lsp)
        : document.Syntax is { } syntax ? new CSharp.CSharpOutline(syntax, document.Text)
        : Passenger.Workspace.GodotFileKinds.IsText(document.Path) && GodotOf(document.Path) is { } folder ? new Godot.GodotSceneOutline.Source(GodotScenes, folder)
        : Passenger.Workspace.UnityAssetFile.IsAsset(document.Path) && CompanionsOf(document.Path) is { Engine: Passenger.Workspace.GameEngine.Unity } unity
            ? new Unity.UnityAssetOutline.Source(UnityAssets, unity.Folder)
        : null;

    /// <summary>A language server started (or none, after one ended) in place of the one before.</summary>
    public event EventHandler? CSharpChanged;

    /// <summary>The folder's solution or projects were read again: what the Explorer, the run configurations and the tests
    /// show follows.</summary>
    public event EventHandler? WorkspaceChanged;

    /// <summary>The folder's projects as MSBuild evaluates them, in the project host.</summary>
    public ProjectModels Models { get; } = new();

    /// <summary>Why there is no run configuration to run, debug or profile (the <paramref name="verb"/>): no SDK to
    /// load the projects with, or no executable project (<see cref="Refusals.NothingTo"/>).</summary>
    public Words NothingTo(string verb) => Refusals.NothingTo(verb, Models.MissingSdk, Folder, reading: Projects.Any(p => p.Exists && p.Evaluated is null));

    /// <summary>The folder's projects as the project host builds them at design time, which the language server loads.</summary>
    public ProjectBuilds DesignTimeBuilds { get; }

    /// <summary>The projects the language server loads, those it loads first (<see cref="ActiveProjectsAsync"/>) apart.</summary>
    private async Task<(IReadOnlyList<string> First, IReadOnlyList<string> All)> LoadOrderAsync()
    {
        IReadOnlyList<string> first = await ActiveProjectsAsync();
        // Where the solution maps projects apart, a build is told its references' mapping, which only their evaluations say.
        Deadline until = Deadline.In(TimeSpan.FromMinutes(2));
        while (Workspace?.Build is { MapsApart: true } && (!Models.Followed || !Models.Idle.IsCompleted) && !until.Passed && !IsEnded)
        {
            if (Models.Followed && !Models.Idle.IsCompleted)
            {
                await WaitUpToAsync(Models.Idle, until.Left);
            }
            else if (!opensOn.IsCompleted)
            {
                await WaitUpToAsync(opensOn.Ended(), until.Left);
            }
            else
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10));
            }
        }
        return (first, [.. Projects.Where(p => p.Exists).Select(p => p.Path).Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>Projects evaluated (or evaluated again) landed in the workspace: what the Solution view shows of them, and
    /// whether which projects hold tests or what packages they reference changed.</summary>
    public event EventHandler<EvaluatedProjects>? ProjectsEvaluated;

    /// <summary>When the folder opened, which its first complete Solution view is timed from; 0 once it is.</summary>
    private long openedAt;

    /// <summary>Has each project of the workspace evaluated that needs it, the file shown's first; none of a folder not trusted.</summary>
    public void Evaluate()
    {
        if (IsEnded || !Trusted || Workspace is not { } following)
        {
            return;
        }
        if (!opensOn.IsCompleted)
        {
            if (!evaluatesOnceOpened)
            {
                evaluatesOnceOpened = true;
                IdeErrors.Observe(EvaluateOnceOpenedAsync());
            }
            return;
        }
        Models.Follow(following, setup.Editors.Active?.FilePath);
    }

    /// <summary>Evaluates once the configuration the folder opens on is read, however that read ended.</summary>
    private async Task EvaluateOnceOpenedAsync()
    {
        await opensOn.Ended();
        evaluatesOnceOpened = false;
        Evaluate();
    }

    /// <summary>Restores what was never restored of the projects the language server is to load, before their first design-time builds
    /// (<see cref="FirstRestore"/>), as an opening begun ahead has done.</summary>
    private async Task<BegunRestore> RestoreFirstAsync(IReadOnlyList<string> projects, CancellationToken cancel)
    {
        if (!Trusted || Folder is not { } folder || Workspace is not { } opened)
        {
            return BegunRestore.Nothing;
        }
        Dictionary<string, Host.EvaluatedProject?> known = opened.Projects.DistinctBy(p => p.Path, PathNames.Comparer).ToDictionary(p => p.Path, p => p.Evaluated, PathNames.Comparer);
        if (!await BackgroundWork.Run(() => FirstRestore.MayLack(projects, known.GetValueOrDefault)))
        {
            return BegunRestore.Nothing;
        }
        await EvaluatedAsync(cancel);
        if (IsEnded || Workspace is not { } read)
        {
            return BegunRestore.Nothing;
        }
        HashSet<string> loaded = new(projects, PathNames.Comparer);
        Host.EvaluatedProject[] evaluated = [.. read.Projects.Where(p => loaded.Contains(p.Path)).Select(p => p.Evaluated).OfType<Host.EvaluatedProject>()];
        Task brought = PackagesFolders.FirstLook;
        FirstRestore first = new(read, folder, Passenger.App.State.StateStore.CacheIn(setup.StateFolder), DesignTimeBuilds.Restores, () => ProjectHosts.ForAsync(folder));
        IReadOnlyList<string> ready = await BackgroundWork.Run(() => first.Ready(evaluated));
        return ready.Count == evaluated.Length ? BegunRestore.Nothing : new BegunRestore(ready, BackgroundWork.Run(() => first.MadeAsync(evaluated, brought, cancel)).Ended());
    }

    /// <summary>Whether the folder's projects are read as it opened on them (<see cref="EvaluatedAsync"/>).</summary>
    public bool IsEvaluated => WorkspaceRead.IsCompleted && opensOn.IsCompleted && Models.Idle.IsCompleted && !EvaluationsToBegin;

    /// <summary>Whether the folder's first evaluations are still to begin: <see cref="ProjectModels.Idle"/> is done until they do.</summary>
    private bool EvaluationsToBegin => Trusted && !IsEnded && Workspace is not null && (evaluatesOnceOpened || !Models.Followed);

    /// <summary>Done once the folder's projects are read, however new the folder: the walk for them, the configuration it
    /// opens on, then the evaluations made under it, with which its run configurations come; of a folder not trusted, once
    /// the walk is.</summary>
    public async Task EvaluatedAsync(CancellationToken cancel = default)
    {
        UiThread.Check();
        while (!WorkspaceRead.IsCompleted || !opensOn.IsCompleted)
        {
            await WorkspaceRead.WaitAsync(cancel);
            await opensOn.Ended().WaitAsync(cancel);
        }
        if (EvaluationsToBegin)
        {
            Evaluate();
        }
        await Models.Idle.WaitAsync(cancel);
    }

    /// <summary>Done once the projects stand as written, written a moment ago before the folder's watcher may have heard (an
    /// agent's edit, the save a start or a build makes): the solution, or the filter it is read through, is read again; else
    /// a project's file, a file one imports, or an import come where a project's wildcards look, has its projects evaluated
    /// now; either waited for, <paramref name="waiting"/> told while it is; at once where nothing was.</summary>
    public async Task ProjectsAsWrittenAsync(Action<string?>? waiting, CancellationToken cancel)
    {
        UiThread.Check();
        // The first evaluations are made once the configuration the folder opens on is read.
        await opensOn.Ended().WaitAsync(cancel);
        if (IsEnded || Workspace is not { } before)
        {
            return;
        }
        Task<bool> solution = ProjectModels.WrittenNowAsync(before.ReadFrom, WorkspaceEdits.Catching);
        bool projects = await Models.ReadWrittenNowAsync(WorkspaceEdits.Catching);
        // Unless the watcher heard of it meanwhile and read it again.
        bool reread = await solution && ReferenceEquals(Workspace?.ReadFrom, before.ReadFrom);
        if (IsEnded || !reread && !projects)
        {
            return;
        }
        if (reread)
        {
            ReadAgain();
        }
        else
        {
            Evaluate();
        }
        waiting?.Invoke($"Waiting for {Folder ?? "the folder"}'s projects to be read");
        try
        {
            await WorkspaceRead.WaitAsync(cancel);
            await Models.Idle.WaitAsync(cancel);
        }
        finally
        {
            waiting?.Invoke(null);
        }
    }

    /// <summary>Files or folders were made, moved or deleted, by the IDE or another program (<see cref="CameOrWent"/>).</summary>
    public event EventHandler<IReadOnlyCollection<string>>? FilesCameOrWent;

    /// <summary>Files or folders made, moved or deleted, by the IDE or another program, followed: what was kept of a project
    /// that could not be evaluated where one came is let go (<see cref="ProjectModels.Came"/>), the solution is read again
    /// given <paramref name="readAgain"/>, a project shown missing whose file stands there now is taken as it is, and each
    /// project is evaluated that needs it.</summary>
    public void CameOrWent(IReadOnlyCollection<string> paths, bool readAgain = false)
    {
        if (IsEnded)
        {
            return;
        }
        Recent.LookAgain(Navigation.EditedFiles);
        FilesCameOrWent?.Invoke(this, paths);
        Models.Came(paths);
        if (readAgain)
        {
            ReadAgain();
            return;
        }
        HashSet<string> back = [.. (Workspace?.Projects ?? []).Where(p => !p.Exists && !p.IsElsewhere && paths.Any(c => PathNames.Within(p.Path, c)) && File.Exists(p.Path)).Select(p => p.Path)];
        if (back.Count > 0)
        {
            Reload(Workspace!.WithProjects(p => back.Contains(p.Path) ? ProjectModel.Unevaluated(p.Path) : p));
            return;
        }
        Evaluate();
    }

    /// <summary><see cref="ActiveProjects"/> once the evaluation has said what each of them references (the file shown's
    /// project is evaluated first), which the language server waits a few seconds for at most, the folder's first round
    /// waited for even before it has begun.</summary>
    private async Task<IReadOnlyList<string>> ActiveProjectsAsync()
    {
        Deadline until = Deadline.In(TimeSpan.FromSeconds(5));
        while ((!Models.Followed || !Models.Idle.IsCompleted) && !until.Passed && ActiveProjects(out string? lacking) is null)
        {
            if (Models.Followed && !Models.Idle.IsCompleted)
            {
                // Only the one not evaluated yet is waited for: looked for anew at each landing, a large solution's would cost the square of its projects.
                TaskCompletionSource progressed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                EventHandler<EvaluatedProjects> arrived = (_, landed) =>
                {
                    if (landed.Projects.Any(p => p.Path == lacking))
                    {
                        progressed.TrySetResult();
                    }
                };
                ProjectsEvaluated += arrived;
                try
                {
                    await WaitUpToAsync(Task.WhenAny(progressed.Task, Models.Idle), until.Left);
                }
                finally
                {
                    ProjectsEvaluated -= arrived;
                }
            }
            else if (!opensOn.IsCompleted)
            {
                await WaitUpToAsync(opensOn.Ended(), until.Left);
            }
            else
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10));
            }
        }
        return ActiveProjects(out _, evaluated: false) ?? [];
    }

    /// <summary>Awaits <paramref name="task"/> up to <paramref name="limit"/>, returning quietly if time runs out.</summary>
    private static async Task WaitUpToAsync(Task task, TimeSpan limit)
    {
        if (limit <= TimeSpan.Zero)
        {
            return;
        }
        try
        {
            await task.WaitAsync(limit);
        }
        catch (TimeoutException)
        {
            // The caller rechecks its own deadline and state.
        }
    }

    /// <summary>The project of the file shown and every project it references, through their references, as MSBuild
    /// evaluated them, those unloaded left out: what the language server opens before the rest. None when that is every
    /// project, or nothing is shown; null, asked for <paramref name="evaluated"/> ones only, while one is not evaluated yet
    /// (<paramref name="lacking"/>).</summary>
    private IReadOnlyList<string>? ActiveProjects(out string? lacking, bool evaluated = true)
    {
        lacking = null;
        IReadOnlyList<ProjectModel> loaded = Projects;
        if (setup.Editors.Active?.FilePath is not { } shown || ProjectModel.Owning(loaded, shown) is not { } owner)
        {
            return [];
        }
        Dictionary<string, ProjectModel> byPath = loaded.DistinctBy(p => p.Path).ToDictionary(p => p.Path, StringComparer.Ordinal);
        List<string> found = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        Queue<string> next = new([owner.Path]);
        while (next.TryDequeue(out string? path))
        {
            if (!seen.Add(path) || !byPath.TryGetValue(path, out ProjectModel? project))
            {
                continue;
            }
            if (evaluated && project.Evaluated is null)
            {
                lacking = path;
                return null;
            }
            found.Add(path);
            foreach (string reference in project.ProjectReferences)
            {
                next.Enqueue(reference);
            }
        }
        return found.Count < byPath.Count ? found : [];
    }

    /// <summary>Evaluations landed: the workspace and the run configurations take them in, and the window hears which.</summary>
    private void OnEvaluated(IReadOnlyCollection<string> changed)
    {
        if (IsEnded || Workspace is not { } before)
        {
            return;
        }
        Workspace = Models.Apply(before, changed);
        // The batch's projects as they were and are: every other keeps its model, so what follows reads these alone.
        (ProjectModel First, ProjectModel Second)[] landed = Landed(before.Projects, Workspace.Projects);
        Configurations.ConfigureAsKept(Projects);
        // A project evaluated again is loaded again by the language server too, which watches only some imports.
        CSharp?.Reload([.. landed.Where(p => !Unloaded.Contains(p.First.Path) && (p.First.Evaluated is { Complete: true } || p.Second.BuiltToRunHere().Count > 0)).Select(p => p.First.Path).Distinct(StringComparer.Ordinal)]);
        bool features = landed.Any(p => p.First.FeatureFiles is { Count: > 0 } known
            ? p.Second.FeatureFiles is null || !known.SetEquals(p.Second.FeatureFiles)
            : p.Second.FeatureFiles is { Count: > 0 });
        if (features)
        {
            Steps.FeaturesChanged();
        }
        bool tests = features || Moved(landed, static p => p.IsTestProject)
            || landed.Any(p => TestFinder.HoldsTests(p.Second)
                && (!ReferenceEquals(CompilationSymbols.Of(p.First), CompilationSymbols.Of(p.Second))
                    || !TestFinder.Elsewhere(p.First).SequenceEqual(TestFinder.Elsewhere(p.Second), PathNames.Comparer)))
            // A Godot project's folder, whose GDScript GUT's tests may be in, is known once its C# project is evaluated.
            || Moved(landed, static p => p.NamedGodotFolder);
        // A multi-targeted project's outer evaluation lacks its frameworks' own references: told once they are in.
        bool packages = landed.Any(p => p.Second.Evaluated is not { Complete: false }
            && (p.First.Evaluated is { Complete: false } || p.First.Problem != p.Second.Problem || !FrameworkPackages(p.First).SequenceEqual(FrameworkPackages(p.Second)) || MovedCentrally(p.First, p.Second)));
        ProjectsEvaluated?.Invoke(this, new EvaluatedProjects([.. landed.Select(p => p.Second)], tests, packages));
        if (Workspace.WebSites.Any(s => s.References.Any(r => landed.Any(p => PathNames.Same(p.Second.Path, r)))))
        {
            SiteCode.Read();
        }
        StaleAnalyzers.LookAgain();
        LookAtPackagesAgain();
        PackagesFolders.LookAgain();
        UncheckedPackages.LookAgain();
        if (Workspace.Solution is null)
        {
            // With no solution, what the folder builds as is what its projects declare.
            ReadBuildChoices();
        }
        Web?.Checks.CodeChanged();
        // The programs a file's code runs in, and what configures them, are known only as their projects are evaluated.
        if (Moved(landed, ConfiguresAs))
        {
            CSharp?.ConfigurationChanged();
        }
        if (Moved(landed, SecretsOf))
        {
            FollowSecrets();
        }
        // A server ready before the programs were known (one taken up warm, say) read which files none of them adds.
        if (Moved(landed, static p => p.OwnsConfiguration))
        {
            IdeErrors.Observe(ReadSettingsLoadedAsync());
        }
        MSBuild.ProjectsEvaluated();
        TimeSolutionView();
    }

    /// <summary>The projects whose models differ at the same places of two lists, as they were and are: a batch's own, found
    /// by place, as every landing asks it of the whole solution.</summary>
    private static (ProjectModel First, ProjectModel Second)[] Landed(IReadOnlyList<ProjectModel> before, IReadOnlyList<ProjectModel> now)
    {
        List<(ProjectModel, ProjectModel)> landed = [];
        for (int i = 0; i < Math.Min(before.Count, now.Count); i++)
        {
            if (!ReferenceEquals(before[i], now[i]))
            {
                landed.Add((before[i], now[i]));
            }
        }
        return [.. landed];
    }

    /// <summary>Whether what <paramref name="of"/> reads of a project moved in any of a batch's, as it was and is.</summary>
    private static bool Moved<T>((ProjectModel First, ProjectModel Second)[] landed, Func<ProjectModel, T> of) =>
        landed.Any(p => !EqualityComparer<T>.Default.Equals(of(p.First), of(p.Second)));

    /// <summary>What of a project <see cref="FollowSecrets"/> reads: a program's, or an owner's of a configuration, or an
    /// AppHost's UserSecretsId; nothing of any other.</summary>
    private static (bool Reads, string? Id, bool Host) SecretsOf(ProjectModel project) =>
        project.OwnsConfiguration || project.IsAspireHost ? (true, project.Property(Passenger.Host.CarriedProperties.UserSecretsId), project.IsAspireHost) : default;

    /// <summary>What of a project the configuration its code runs with is found from (<see cref="ConfiguredCodeOf"/>): whether
    /// it runs as a program or owns a configuration, what it references, its UserSecretsId and whether it is an AppHost.</summary>
    private static (string Path, bool Runs, bool Owns, bool Host, string? Secrets, string References) ConfiguresAs(ProjectModel project) =>
        (project.Path, project.IsRunnable, project.OwnsConfiguration, project.IsAspireHost, project.Property(Passenger.Host.CarriedProperties.UserSecretsId),
            string.Join('\n', project.ProjectReferences));

    /// <summary>A project's package references, each framework's, as a change of any one is told.</summary>
    private static IEnumerable<(string? Framework, string Name, string? Version)> FrameworkPackages(ProjectModel project) =>
        project.Evaluated is { Dependencies.Count: > 0 } evaluated
            ? evaluated.Dependencies.SelectMany(d => d.Packages.Select(r => (d.Framework, r.Name, r.Version)))
            : project.Packages.Select(r => ((string?)null, r.Name, r.Version));

    /// <summary>Whether a project's central versions, or whether it pins what it gets only through others to them, are not as
    /// they were.</summary>
    private static bool MovedCentrally(ProjectModel before, ProjectModel after) => Passenger.App.MSBuild.CentralPackages.Pins(before) != Passenger.App.MSBuild.CentralPackages.Pins(after)
        || !(before.Evaluated?.Dependencies ?? []).SelectMany(d => d.Central).SequenceEqual((after.Evaluated?.Dependencies ?? []).SelectMany(d => d.Central));

    /// <summary>The log's phase of a folder's opening: the Solution view with every project as MSBuild evaluates it.</summary>
    private void TimeSolutionView()
    {
        if (openedAt != 0 && Workspace is { } shown && shown.Projects.Where(p => p.Exists).All(p => p.Evaluated is { Complete: true }))
        {
            IdeErrors.Write($"Solution view shows the {Numbers.Said(shown.Projects.Count)} projects of {shown.Name} as MSBuild evaluates them {Durations.Said(System.Diagnostics.Stopwatch.GetElapsedTime(openedAt))} after the folder opened ({Numbers.Said(Models.Evaluations)} evaluated)");
            openedAt = 0;
        }
    }

    /// <summary>Whether the session has been left, or its window closed.</summary>
    public bool IsEnded => closing || ending is not null;

    /// <summary>The folder's documents from now on: what the store kept of the folder's own (its breakpoints, bookmarks,
    /// configurations, Find in Files' scope, unloaded projects, folds and recent files) taken first, beside what the session
    /// has, so restoring them writes nothing back.</summary>
    public void Keep(ProjectState kept)
    {
        UiThread.Check();
        // Those of the state folder, which a folder just trusted leaves, are not written what the .passenger's bring.
        State = null;
        Debug.Breakpoints.Restore(kept.Breakpoints.Value);
        Bookmarks.Restore(kept.Bookmarks.Value);
        EndpointGrants.Keep(kept.Endpoints);
        OpenApiNames.Keep(kept.EndpointDocuments);
        EndpointEnvironment.Keep(kept.EndpointDocuments);
        Publishing.Keep(kept.Publish);
        CommitMessages.Keep(kept.Commit);
        HeldBack.Keep(kept.Commit);
        foreach (VcsController each in (VcsController[])[Vcs, .. others])
        {
            HeldBack.Follow(each);
        }
        FindScope = kept.FindScope;
        WorkspaceState workspace = kept.Workspace.Value;
        foreach (string project in workspace.UnloadedProjects)
        {
            Unloaded.Add(project);
        }
        State = kept;
        Frameworks.Keep(kept.Workspace);
        MigrationEnvironments.Keep(kept.Workspace);
        MigrationFolders.Keep(kept.Workspace);
        MigrationChoices.Keep(kept.Workspace);
        Targets.Keep(kept.Workspace);
        BuildChoices.Keep(kept.Workspace);
        Configurations.Keep(kept.RunConfigurations, kept.RunSecrets, Projects);
        Folds.Restore(workspace.Folds);
        // One on a share stays listed unasked, for the person to open.
        foreach (string file in workspace.RecentFiles.Where(f => !FoundPaths.Askable(f) || FoundPaths.IsRemote(f) || File.Exists(f)).Reverse())
        {
            Recent.Seen(file);
        }
    }

    /// <summary>A file the editor opened: the language server, the debugger, Git, the bookmarks and the places follow it,
    /// its gutter showing their marks.</summary>
    public void Attach(OpenDocument document)
    {
        foreach ((Action<OpenDocument> attach, _) in PathFollowers())
        {
            attach(document);
        }
        GodotScenes.Attach(document);
        Debug.Attach(document);
        VcsController vcs = VcsFor(document.Path);
        vcs.Attach(document);
        following[document] = vcs;
        Bookmarks.Attach(document.Path, document.Text);
        Navigation.Attach(document.Path, document.Text);
        // A JSON file opened may be one the code has come to add to its configuration since it was last read.
        if (Web?.For(document) is { Kind: Passenger.App.Web.WebServerKind.Json })
        {
            IdeErrors.Observe(ReadSettingsLoadedAsync());
        }
    }

    /// <summary>The checks of Passenger's beside C#'s that mark a file opened here, each as an agent is told while it is
    /// under way; none for a file no check reads, whose lack of marks says nothing of it.</summary>
    public IReadOnlyList<string> ChecksOf(OpenDocument document)
    {
        List<string> checks = [];
        if (Web?.For(document) is { } web)
        {
            checks.Add(web.Checker);
        }
        if (Xaml.For(document) is not null)
        {
            checks.Add(Passenger.App.Xaml.XamlDocument.Checker);
        }
        if (MSBuild.For(document) is not null)
        {
            checks.Add(Passenger.App.MSBuild.MSBuildDocument.Checker);
        }
        foreach (string? check in (string?[])[GodotMarks.CheckOf(document), GodotShaders.CheckOf(document), GodotScriptTypes.CheckOf(document), FileChecks.CheckOf(document), Features.CheckOf(document), ShaderLab.CheckOf(document), UnityChecks.CheckOf(document),
            AppHostChecks.CheckOf(document), Pages.CheckOf(document), Views.CheckOf(document)])
        {
            if (check is not null)
            {
                checks.Add(check);
            }
        }
        return checks;
    }

    /// <summary>A file the editor closed, which they follow no more.</summary>
    public void Detach(OpenDocument document)
    {
        foreach ((_, Action<OpenDocument> detach) in PathFollowers())
        {
            detach(document);
        }
        GodotScenes.Detach(document);
        Debug.Detach(document);
        (following.Remove(document, out VcsController? followed) ? followed : Vcs).Detach(document);
        Bookmarks.Detach(document.Path);
        Navigation.Detach(document.Path);
    }

    /// <summary>A file or folder moved: its bookmarks and breakpoints, Git, the recent files, the places, Local History and
    /// the solution or project opened by name follow it, and the language server knows an open file at its new path.</summary>
    public void Moved(FileMove move)
    {
        if (NamedSolution is { } named)
        {
            NamedSolution = PathNames.Moved(named, move.From, move.To);
        }
        InRepositories.Moved(move.From, move.To);
        LocalHistory?.Moved(move.From, move.To);
        CarryChoices(move.From, PathNames.Canonical(move.To));
        Followed(move);
    }

    /// <summary>What the person chose for the projects a move took along, kept by their paths, stays theirs: which are unloaded, their
    /// framework, migrations, device, publishing and OpenAPI document.</summary>
    private void CarryChoices(string from, string to)
    {
        string[] unloaded = [.. Unloaded.Where(p => PathNames.Within(p, from))];
        foreach (string project in unloaded)
        {
            string now = PathNames.Moved(project, from, to);
            Unloaded.Remove(project);
            Unloaded.Add(now);
            if (filteredOut.Remove(project))
            {
                filteredOut.Add(now);
            }
        }
        if (unloaded.Length > 0 && State is { } state)
        {
            state.Workspace.Set(state.Workspace.Value with { UnloadedProjects = [.. KeptUnloaded] });
        }
        Frameworks.Moved(from, to);
        MigrationEnvironments.Moved(from, to);
        MigrationFolders.Moved(from, to);
        MigrationChoices.Moved(from, to);
        Targets.Moved(from, to);
        Publishing.Moved(from, to);
        OpenApiNames.Moved(from, to);
    }

    /// <summary>A folder another program moved, which open files followed: its bookmarks and breakpoints, the recent
    /// files and the places follow it too, and the language servers know the open files at their new paths, a C# file
    /// held back from its server until its project's load takes it in. Git and Local History read that move from the disk
    /// themselves.</summary>
    public void Followed(FileMove move)
    {
        Bookmarks.Move(move.From, move.To);
        Debug.Breakpoints.Move(move.From, move.To);
        Navigation.Move(move.From, move.To);
        Recent.Moved(move.From, move.To);
        FollowRepositories(move.Documents);
        // Told first: a C# file moved into a project waits for the project's load, never opened as a program of its own.
        CSharp?.FilesCameOrWent([.. move.Documents.Select(d => d.Path)]);
        foreach (OpenDocument document in move.Documents)
        {
            foreach ((Action<OpenDocument> attach, Action<OpenDocument> detach) in PathFollowers())
            {
                detach(document);
                attach(document);
            }
        }
    }

    /// <summary>What follows an open file by its path, told of it in this order as it opens and closes, and told again at its
    /// new path as it moves: the language servers, the XAML and MSBuild readers, Godot's marks, shaders and scripts, Passenger's
    /// own checks and the features' steps.</summary>
    private IEnumerable<(Action<OpenDocument> Attach, Action<OpenDocument> Detach)> PathFollowers()
    {
        if (CSharp is { } csharp)
        {
            yield return (csharp.Attach, csharp.Detach);
        }
        if (Web is { } web)
        {
            yield return (web.Attach, web.Detach);
        }
        yield return (Xaml.Attach, Xaml.Detach);
        yield return (GodotMarks.Attach, GodotMarks.Detach);
        yield return (GodotShaders.Attach, GodotShaders.Detach);
        yield return (GodotScriptTypes.Attach, GodotScriptTypes.Detach);
        yield return (MSBuild.Attach, MSBuild.Detach);
        yield return (FileChecks.Attach, FileChecks.Detach);
        yield return (Features.Attach, Features.Detach);
        yield return (ShaderLab.Attach, ShaderLab.Detach);
        yield return (UnityChecks.Attach, UnityChecks.Detach);
        yield return (AppHostChecks.Attach, AppHostChecks.Detach);
        yield return (Pages.Attach, Pages.Detach);
        yield return (Views.Attach, Views.Detach);
    }

    /// <summary>What the folder's watcher heard may change the folder's read: a solution, an import or a program written, or
    /// changes it <paramref name="lost"/>. Where the solution it was read from stands as read (asked off the window's thread),
    /// what it holds is as it was: its programs are walked for, its projects' evaluations weighed again (<see cref="Evaluate"/>),
    /// and for changes lost what the window shows and the run configurations taken again as they are kept, so the read costs
    /// what changed; else it is read again whole (<see cref="ReadAgain"/>).</summary>
    public void ReadAgainHeard(IReadOnlyCollection<string> paths, bool lost)
    {
        if (IsEnded || Folder is not { } folder || Workspace is not { } before)
        {
            return;
        }
        Recent.LookAgain(Navigation.EditedFiles);
        FilesCameOrWent?.Invoke(this, paths);
        Models.Came(paths);
        string? named = NamedSolution;
        int read = ++reads;
        IdeErrors.Observe(ReadAsync());

        async Task ReadAsync()
        {
            (bool answered, bool stands, WorkspaceModel? solution, UnreadSolution? unread, string? none) = await BackgroundWork.Run(() =>
            {
                if (before.Solution is not null && before.ReadFrom.Count > 0 && before.ReadFrom.All(Passenger.Host.Stamps.Holds))
                {
                    return (true, true, (WorkspaceModel?)null, (UnreadSolution?)null, (string?)null);
                }
                WorkspaceModel? found = WorkspaceModel.ReadSolution(folder, named, out UnreadSolution? notRead, out string? why);
                return (Answered(), false, found, notRead, why);
            });
            if (!answered || IsEnded || read != reads || !ReferenceEquals(Workspace?.ReadFrom, before.ReadFrom))
            {
                return;
            }
            if (!stands)
            {
                Read(solution, unread, none);
                return;
            }
            if (lost)
            {
                Configurations.ConfigureAsKept(Projects, filesMoved: true);
                WorkspaceChanged?.Invoke(this, EventArgs.Empty);
            }
            StaleAnalyzers.LookAgain();
            LookAtPackagesAgain();
            WalkForProjects();
            Evaluate();
        }
    }

    /// <summary>Reads the folder's solution again (after a package or project change, here or on disk), keeping the run
    /// configuration chosen when it is still there.</summary>
    public void ReadAgain()
    {
        if (Folder is not null)
        {
            Read(WorkspaceModel.ReadSolution(Folder, NamedSolution, out UnreadSolution? unread, out string? none), unread, none);
        }
    }

    /// <summary>The same folder opened again, with the solution or project named this time, or none: the folder is read
    /// again with it, and the language server starts again only when what it loads changed. Why its read found no solution
    /// is <paramref name="none"/> (<see cref="WorkspaceModel.NoSolution"/>).</summary>
    public void Reopen(string? named, WorkspaceModel? withSolution, UnreadSolution? unread, string? none)
    {
        NamedSolution = named;
        OpenedByPerson(withSolution);
        Read(withSolution, unread, none);
    }

    /// <summary>A solution opened outside an agent's call is the person's to reach from, what an agent wrote of it taken as
    /// theirs, as it is in a Passenger started anew (<see cref="Mcp.AgentReach.Opened"/>).</summary>
    private static void OpenedByPerson(WorkspaceModel? read)
    {
        if (Mcp.AgentCall.Current is null)
        {
            foreach (Passenger.Host.Stamp solution in read?.ReadFrom ?? [])
            {
                Mcp.AgentReach.Opened(PathNames.Canonical(solution.Path));
            }
        }
    }

    /// <summary>Takes the folder's solution, read now, with the programs beside it it had; or for a folder without one (or
    /// with one that does not read, <paramref name="unread"/>; why none, <paramref name="none"/>) the projects it had, read
    /// again now; and those added or gone since once a worker has walked its folders for them.</summary>
    private void Read(WorkspaceModel? withSolution, UnreadSolution? unread, string? none)
    {
        reads++;
        Reload(withSolution?.KeepingPrograms(Workspace!) ?? Workspace!.Reread() with { Unread = unread, NoSolution = none });
        WalkForProjects();
    }

    /// <summary>Starts what a folder runs once the window has bound its views to the session: Git's lookup, the language
    /// server, and the walk for its programs (and, for a folder without a solution, its projects).</summary>
    public void Start()
    {
        IdeErrors.Observe(Vcs.OpenAsync(Folder!));
        OthersFound = FindOthersAsync();
        IdeErrors.Observe(OthersFound);
        StartCSharp();
        // The walk begun ahead is the first, and what the session has not taken of the opening once it lands is ended.
        WalkForProjects(ahead?.Read);
        // Its solution's configurations, or its projects' as the evaluations it opened with say them.
        ReadBuildChoices();
        opensOn = buildChoicesRead;
        // Once the files it opens with are open, so the one shown's project is evaluated first.
        UiThread.Post(Evaluate);
        LookElsewhere();
    }

    /// <summary>Walks the folder for its projects off the window's thread, as background work, or takes the walk given
    /// (begun ahead), and takes what it finds when it differs from what the session has, unless another read came first
    /// or the session was left.</summary>
    private void WalkForProjects(Task<WorkspaceModel>? begun = null)
    {
        string walking = Folder!;
        string? named = NamedSolution;
        int walk = ++reads;
        TaskCompletionSource landed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WorkspaceRead = landed.Task;
        // Held through the walk, then by the crossing, which lets go of what it can never deliver.
        IDisposable held = BackgroundWork.Scope();
        IdeErrors.Observe((begun ?? BackgroundWork.Unheld(() => WorkspaceModel.Read(walking, named))).ContinueWith(walked =>
        {
            bool answered = Answered();
            // Seen here, so a walk that failed after another read began is no unobserved task's error later.
            _ = walked.Exception;
            UiThread.Post(() =>
            {
                try
                {
                    if (answered && walk == reads && !IsEnded && walked.GetAwaiter().GetResult() is { } found
                        && (!Workspace!.LoadsAs(found) || !Workspace.GodotGames.SequenceEqual(found.GodotGames, PathNames.Comparer) || Workspace.Unity != found.Unity
                            || Workspace.UnityCompiledAs != found.UnityCompiledAs))
                    {
                        Reload(found);
                    }
                }
                finally
                {
                    landed.TrySetResult();
                    if (begun is not null)
                    {
                        IdeErrors.Observe(EndAhead());
                    }
                }
            });
            held.Dispose();
        }, TaskScheduler.Default));
    }

    /// <summary>Ends what the session did not take of the opening begun ahead (the language server it started), once.</summary>
    private Task EndAhead()
    {
        HeadStart? ended = ahead;
        ahead = null;
        return ended?.EndAsync() ?? Task.CompletedTask;
    }

    /// <summary>Takes a new read of the folder. The language server starts again only when what it loaded changed: another
    /// solution, or other projects.</summary>
    private void Reload(WorkspaceModel read)
    {
        if (Workspace?.Solution is { } had && read.Solution is null && read.ProjectFile is null)
        {
            IdeLog.Write(IdeLog.Ide, $"A read of {Folder} found no solution where it had {had.Path}: {read.NoSolution ?? "its read gave no reason"}");
        }
        bool loaded = Workspace is not null && Workspace.LoadsAs(read);
        IReadOnlyList<string>? programs = loaded ? null : Workspace?.ProgramsAddedIn(read);
        TakeFilter(read);
        Workspace = Models.Apply(read);
        if (loaded)
        {
            // The same projects: what each made stands while it is the same model, every file it was read from asked again apart.
            Configurations.ConfigureAsKept(Projects, filesMoved: true);
        }
        else
        {
            Configurations.Configure(Projects);
        }
        FollowSecrets();
        Xaml.ProjectsListed();
        // Programs found beside what it loaded are loaded beside them, where a server fed its projects can take them.
        if (!loaded && !(programs is not null && CSharp?.Load(Workspace, programs) == true))
        {
            StartCSharp();
        }
        // A Godot project of GDScript alone found by the walk is the open Godot files' project from now on.
        GodotFilesChanged();
        WorkspaceChanged?.Invoke(this, EventArgs.Empty);
        StaleAnalyzers.LookAgain();
        LookAtPackagesAgain();
        ReadBuildChoices();
        // Each project whose evaluation no longer stands (its file or an import changed) is evaluated again.
        Evaluate();
        LookElsewhere();
    }

    /// <summary>Has what the files of a folder trusted name on other computers looked for, off the window's thread, as one may be
    /// away, and the folder read again where that found anything otherwise than it was known (<see cref="NamedPaths"/>).</summary>
    private void LookElsewhere()
    {
        if (Trusted && !IsEnded)
        {
            IdeErrors.Observe(LookElsewhereAsync());
        }
    }

    private async Task LookElsewhereAsync()
    {
        if (await BackgroundWork.Run(NamedPaths.Look) && !IsEnded && Trusted)
        {
            ReadAgain();
        }
    }

    /// <summary>What the folder's watcher saw: the reads of C# files come in its folders put off again (<see cref="ProgramArrivals"/>),
    /// the Compose configurations it touches read again, and for the C# language server told through its service, or kept for the one the session makes while a server
    /// started ahead waits for it.</summary>
    public void FilesChanged(FolderChanges changes)
    {
        programArrivals?.Heard(changes.Paths);
        ComposeDotnet.FilesChanged(changes);
        StaleAnalyzers.LookAgain();
        if (CSharp is { } csharp)
        {
            csharp.FilesChanged(changes);
            IdeErrors.Observe(ReloadTypedAsync(csharp, [.. changes.Paths]));
        }
        else if (ahead is not null && Folder is { } folder)
        {
            (unheardAhead ??= new HeldChanges(folder)).Add(changes);
        }
    }

    /// <summary>The server loads again each project whose last design-time builds made a class of a .resx changed (written in
    /// place or put in its place), so the project is built again and its class made anew (<see
    /// cref="ProjectBuilds.TypedOfAsync"/>).</summary>
    private async Task ReloadTypedAsync(CSharpService csharp, IReadOnlyList<string> changed)
    {
        IReadOnlyList<string> typed = await DesignTimeBuilds.TypedOfAsync(changed);
        if (typed.Count > 0 && CSharp == csharp)
        {
            csharp.Reload(typed);
        }
    }

    /// <summary>The language server on the workspace, in place of the one before, the files open its too; none for a
    /// folder with neither a solution nor a project, one not trusted, nor in a window that starts none.</summary>
    private void StartCSharp()
    {
        IdeErrors.Observe(CSharp?.DisposeAsync().AsTask() ?? Task.CompletedTask);
        CSharp = null;
        Tests.Finder.ServerLoading = false;
        Tests.Finder.Components = null;
        if (!IsEnded && Trusted && setup.StartsLanguageServer && Workspace is { } opening && (opening.Solution is not null || opening.Projects.Count + opening.WebSites.Count > 0))
        {
            Settings.AppSettings shown = setup.Settings();
            SiteCode.Read();
            CSharp = new CSharpService(setup.WarmServer, ahead)
            {
                SolutionWide = setup.SolutionWide(),
                Hints = (shown.ParameterHints, shown.TypeHints),
                Interceptors = shown.InterceptorHints,
                FirstProjects = ActiveProjectsAsync,
                ProjectsNow = () => SiteCode.With(Projects),
                LayersNow = () => Layers,
                AotIn = AotReadiness.InAsync,
                JsonEndpointsIn = AotProblems.EndpointsInAsync,
                UnloadedNow = () => [.. Workspace?.Projects.Where(p => Unloaded.Contains(p.Path)) ?? []],
                Frameworks = Frameworks,
                Feed = SiteCode.Feed(DesignTimeBuilds.Feed),
                BuildsStand = DesignTimeBuilds.Standing,
                // Razor's HTML is the HTML server's to answer.
                HtmlServer = Web is { } web ? web.HtmlAsync : null,
                AspireRoleOf = AspireFiles.RoleOf,
                AspireGraphOf = path => AspireFiles.GraphOfAsync(path, setup.Editors.Texts().Text),
                AspireAppHostOf = path => AspireFiles.AppHostOf(path) is { } host
                    ? new AspireAppHostSettings(host, Projects.FirstOrDefault(p => PathNames.Same(p.Path, host))?.Property(Passenger.Host.CarriedProperties.UserSecretsId))
                    : null,
                ComposeGaps = () => Web?.Checks.Gaps ?? [],
                ConfiguredCodeOf = ConfiguredCodeOf,
                Texts = setup.Editors.Texts,
                Unseen = document => !setup.Editors.HasTab(document),
                OnScreen = setup.Editors.OnScreen,
                GodotOf = BuiltGodotOf,
                BlazorPrograms = () => Projects.All(p => p.IsEvaluated)
                    ? [.. Projects.Where(p => p.IsRunnable && (p.IsWeb || p.RunsInBrowser))
                        .Select(p => new Passenger.Roslyn.Extension.BlazorProgram(p.Path, [.. p.InBrowser(Projects).Select(b => b.Path)]))] : [],
                GodotProjects = folder => WorkspaceModel.BuildingGodot(Projects, folder),
                GodotScenes = GodotScenes,
                UnityOf = path => CompanionsOf(path) is { Engine: Passenger.Workspace.GameEngine.Unity } unity ? (UnityAssets, unity.Folder) : null,
                GodotIde = GodotIde,
                GodotCodeRead = GodotMarks.Changed,
                Stylesheets = Stylesheets,
                HoldsStepDefinitions = () => (Holds & FolderHolds.StepDefinitions) != 0,
            };
            // Read ahead or as kept, before what they say was looked at: read as they are run here.
            CSharp.Reload([.. opening.Projects.Where(p => !Unloaded.Contains(p.Path) && p.BuiltToRunHere().Count > 0).Select(p => p.Path)]);
            CSharpChanged?.Invoke(this, EventArgs.Empty);
            CSharpService started = CSharp;
            Tests.Finder.ServerLoading = true;
            // The test projects' tests written in Razor components are read from what Razor's generator makes of them in the server.
            Tests.Finder.Components = started.ComponentsCodeAsync;
            bool loaded = false;
            started.StateChanged += (_, _) =>
            {
                // Loaded, the projects' code can be read for what their compose files' services need.
                if (started.IsReady != loaded && (loaded = started.IsReady) && CSharp == started)
                {
                    Web?.Checks.CodeChanged();
                    IdeErrors.Observe(ReadSettingsLoadedAsync());
                    GodotMarks.Changed();
                    FileChecks.Changed();
                    Xaml.ServerLoaded();
                    Pages.Changed();
                    Views.Changed();
                }
            };
            // A project the server loaded again (a script moved or added) is code the open scenes were read against as it was.
            started.ProjectsLoaded += (_, _) =>
            {
                if (CSharp == started)
                {
                    GodotMarks.Changed();
                    FileChecks.Changed();
                    if (started.IsReady)
                    {
                        Xaml.ServerLoaded();
                        Pages.Changed();
                        Views.Changed();
                        IdeErrors.Observe(ReadSettingsLoadedAsync());
                    }
                    // The test projects' files are read at full pace once the server says the whole solution loaded.
                    Tests.Finder.ServerLoading = !started.IsReady;
                    Tests.Finder.ComponentsMayHaveMoved();
                }
            };
            started.PackagesRestored += (_, _) =>
            {
                if (CSharp == started)
                {
                    Evaluate();
                }
            };
            CSharp.Start(opening);
            CSharp.WaitsForRestore(DesignTimeBuilds.Restores.Opening);
            foreach (FolderChanges held in unheardAhead?.Take() ?? [])
            {
                CSharp.FilesChanged(held);
            }
            foreach (OpenDocument open in setup.Editors.Documents)
            {
                CSharp.Attach(open);
            }
            return;
        }
        CSharpChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Leaves the folder while its window stays: everything it runs ends (one the debugger attached to let go as the
    /// window's close lets it go, <see cref="DebugController.LeaveAsync"/>), and the task finishes once each end has landed
    /// (a stopped build's outcome, a killed program's exit, said before another folder takes the views) and the session has
    /// let go of the window's views, or <see cref="MainWindow.EndLimit"/> after (apps on devices <see cref="DeviceLaunches.EndLimit"/>),
    /// each late one named in the log; what else ends with it (the folder's terminals, the window's) alike.</summary>
    public Task LeaveAsync(params (string What, Task Ending)[] with)
    {
        UiThread.Check();
        if (ending is not null)
        {
            return ending;
        }
        Task debuggers = Debug.LeaveAsync();
        List<(string What, Task Ending)> parts = [.. with, ("the debuggers", debuggers)];
        // Their ends are posted to the window's thread, which carries on while it waits.
        if (Builder.IsRunning)
        {
            parts.Add(("the build", Builder.Ended));
        }
        if (RunProgram.IsRunning)
        {
            parts.Add((RunProgram == InTerminal ? "the program in the terminal" : "the program", RunProgram.Ended));
        }
        parts.AddRange(OwnParts.Select(part => (part.Name, (Task)part.Ended)));
        if (Profiled is { } program)
        {
            parts.Add(("the profiled program", program.Landed));
        }
        Task ended = Task.WhenAll(Within(MainWindow.EndLimit, Folder, End(parts, debuggers)), EndOnDevices());
        ending = LetGoOnceEnded();
        return ending;

        async Task LetGoOnceEnded()
        {
            await ended;
            LetGo();
        }
    }

    /// <summary>Ends what the folder runs as its window closes: programs and builds killed, the rest asked to end, and the
    /// task finishes once those have, or <see cref="MainWindow.EndLimit"/> after (its apps' ends on devices
    /// <see cref="DeviceLaunches.EndLimit"/>). It needs no UI thread once begun, so the process can wait for it after the
    /// window's loop has stopped.</summary>
    public Task CloseAsync(params (string What, Task Ending)[] with)
    {
        UiThread.Check();
        if (ending is not null)
        {
            return ending;
        }
        Task debuggers = Debug.CloseAsync();
        ending = Task.WhenAll(Within(MainWindow.EndLimit, Folder, End([.. with, ("the debuggers", debuggers)], debuggers)), EndOnDevices());
        LetGo();
        return ending;
    }

    public ValueTask DisposeAsync() => new(CloseAsync());

    /// <summary>What ends at once (the store's documents, the watcher, Local History, the bookmarks', places' and breakpoints'
    /// hold on the files left open, programs, builds, the profiled run and its port, a test run), and what is asked to end:
    /// a git that may ask, its questions refused, the test runner and the language server, with the parts given.</summary>
    private List<(string What, Task Ending)> End(List<(string What, Task Ending)> parts, Task debuggers)
    {
        closing = true;
        State = null;
        reached?.Dispose();
        Volume?.Back -= OnVolumeBack;
        Volume?.Gone -= OnVolumeGone;
        worksOn?.Dispose();
        Models.Close();
        DesignTimeBuilds.Close();
        DesignTimeBuilds.Restores.End();
        madeLanded.Stop();
        AotReadiness.End();
        FollowMade([]);
        Watcher?.Dispose();
        Secrets.Dispose();
        LocalHistory?.Release();
        // Files left open are the next session's to follow; what each store kept of them stays where it was carried.
        Bookmarks.DetachAll();
        Navigation.DetachAll();
        Debug.Breakpoints.DetachAll();
        // A build stopped now says so with nothing of this folder's in Problems, which another folder's take next.
        Problems.Clear();
        parts.Add(("the Aspire applications", Aspire.DisposeAsync().AsTask()));
        parts.Add(("git", Vcs.EndGitAsync()));
        RunProgram.End();
        foreach (PartRun part in OwnParts.ToList())
        {
            part.End();
        }
        parts.Add(("the output of what its programs left running", Task.WhenAll([Runner.LetGoOfLeft(), .. OwnParts.Select(part => part.Runner.LetGoOfLeft())])));
        Builder.Stop();
        parts.Add(("the builds' MSBuild nodes", Builder.EndNodesAsync()));
        Packages.Stop();
        ProfileStarting?.Cancel();
        foreach (Run.StartUnderWay start in Starting.ToList())
        {
            start.Work.Cancel();
        }
        // Profile's program ends with the others, and each run, read by no one now, leaves no port listening.
        Profiled?.Kill();
        foreach (ProfilingSession run in new[] { Profiling, Profiled?.Run }.OfType<ProfilingSession>().Distinct())
        {
            // Not held, and off the window's thread, whose loop may stop first: nothing it does is drawn.
            parts.Add(("the profiler", BackgroundWork.Unheld(() => run.LetGoAsync().AsTask())));
        }
        Profiling = null;
        foreach ((_, LiveApp app) in Debug.Apps)
        {
            app.Dispose();
        }
        RunApp?.Dispose();
        partApps.ForEach(p => p.App.Dispose());
        ProfiledApp?.Dispose();
        foreach (Godot.GodotGame running in games.ToList())
        {
            running.Dispose();
        }
        Game?.Dispose();
        Tests.Stop();
        Continuous.Dispose();
        parts.Add(("the test runner", Tests.DisposeAsync().AsTask()));
        parts.Add(("the language server", CSharp?.DisposeAsync().AsTask() ?? Task.CompletedTask));
        CSharp = null;
        parts.Add(("the language server started ahead", EndAhead()));
        parts.Add(("the web language servers", Web?.DisposeAsync().AsTask() ?? Task.CompletedTask));
        Web = null;
        // No child holds a container: the engine ends what the folder started, once Compose has stopped making them.
        Task abandoned = ContainerRun?.Abandon() ?? Task.CompletedTask;
        parts.Add(("the folder's containers", Containers.EndAsync(Task.WhenAll(debuggers, abandoned))));
        Xaml.Dispose();
        GodotScenes.Stop();
        GodotMarks.Dispose();
        GodotShaders.Dispose();
        GodotScriptTypes.Dispose();
        parts.Add(("Godot's editors", GodotEditors.DisposeAsync().AsTask()));
        parts.Add(("the Unity editors", UnityEditors.DisposeAsync().AsTask()));
        parts.Add(("the Godot editor's IDE messaging connection", GodotIde.DisposeAsync().AsTask()));
        MSBuild.Dispose();
        FileChecks.Dispose();
        Features.Dispose();
        ShaderLab.Dispose();
        UnityChecks.Dispose();
        AppHostChecks.Dispose();
        Pages.Dispose();
        Views.Dispose();
        return parts;
    }

    /// <summary>The session lets go of the window's consoles, Debug window and open files, which the next session's runners,
    /// debugger and Git take.</summary>
    private void LetGo()
    {
        WorkspaceTrust.Lend(this, Folder ?? string.Empty, []);
        Builder.Dispose();
        Runner.Dispose();
        Debug.Dispose();
        Vcs.Dispose();
        foreach (VcsController other in others)
        {
            other.Dispose();
        }
    }

    /// <summary>Waits for what is ending, for at most the limit, naming in the log what had not ended by then.</summary>
    private static Task Within(TimeSpan limit, string? folder, IReadOnlyList<(string What, Task Ending)> parts)
    {
        if (parts.All(p => p.Ending.IsCompleted))
        {
            return Task.CompletedTask;
        }
        // Not held: nothing it does is drawn, and the process waits for it once the window's loop has stopped.
        return BackgroundWork.Unheld(async () =>
        {
            try
            {
                await Task.WhenAll(parts.Select(p => p.Ending)).WaitAsync(limit);
            }
            catch (TimeoutException)
            {
                string late = Plural.Listed([.. parts.Where(p => !p.Ending.IsCompleted).Select(p => p.What)]);
                IdeErrors.Write($"Closing{(folder is null ? string.Empty : $" {folder}")}: {late} had not ended after {Durations.Said(limit)}");
            }
            catch (Exception error)
            {
                IdeErrors.Write($"Closing{(folder is null ? string.Empty : $" {folder}")}: ending what it started failed: {error}");
            }
        });
    }
}

/// <summary>The Git of the repository a path lies in (<see cref="ProjectSession.RepositoryAtAsync"/>), none where it lies in
/// none, <paramref name="Refused"/> saying why where git refused it; <paramref name="Lent"/> is one opened for this answer,
/// let go of with it.</summary>
public sealed record FoundRepository(VcsController? Vcs, Words? Refused, VcsController? Lent = null) : IDisposable
{
    public void Dispose() => Lent?.Dispose();
}
