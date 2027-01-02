using System.Diagnostics.CodeAnalysis;
using Avalonia.VisualTree;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The window's session (<see cref="ProjectSession"/>): a folder opened makes one and the window's views are
/// bound to it; another folder opened here first leaves this one (its editors kept with it and closed, what it runs ended
/// and waited for, within <see cref="EndLimit"/>), and Close Solution leaves it for the Welcome screen.</summary>
public partial class MainWindow
{
    /// <summary>The end of the session left last, which the next one waits for before it opens.</summary>
    private Task ending = Task.CompletedTask;

    /// <summary>Bumped by each folder opened, so an open still waiting for the last session's end gives way to a later one.</summary>
    private int opens;

    /// <summary>The folder an open waiting to begin will open, as of the open <see cref="openingAt"/> counts.</summary>
    private string? opening;
    private int openingAt;

    /// <summary>When the open <see cref="opens"/> counts last was asked for, as the recent ones keep it (<see cref="AskedAt"/>).</summary>
    private DateTimeOffset openAsked;

    /// <summary>The folder open in the window and what it has and runs; one with no folder before any opens.</summary>
    public ProjectSession Session => session;

    /// <summary>The open folder's solution and projects; null with no folder open.</summary>
    public WorkspaceModel? WorkspaceModel => session.Workspace;

    /// <summary>The open folder's solution, read from its files, or null for a folder without one.</summary>
    public SolutionModel? Solution => session.Solution;

    /// <summary>The workspace's projects, but those unloaded in the Solution view.</summary>
    public IReadOnlyList<ProjectModel> Projects => session.Projects;

    /// <summary>The loaded project a file or folder (a canonical path) belongs to; null outside them all.</summary>
    public ProjectModel? ProjectOf(string path) => session.ProjectOf(path);

    /// <summary>The name of the project a file belongs to, as Find and Problems group by it (<see cref="ProjectSession.ProjectNameOf"/>).</summary>
    public string ProjectNameOf(string path) => session.ProjectNameOf(path);

    /// <summary>The read of the open folder under way, done once it has landed.</summary>
    public Task WorkspaceRead => session.WorkspaceRead;

    /// <summary>What a session of this window is made with: its editors, where it keeps state, how it watches folders, the
    /// warm server it may take up, its consoles, Debug window and tests tree, a test run's build (which the session's builds
    /// and runs make), the Terminal tab the debugger asks for, and where its container tools and 32-bit debugger come from.</summary>
    private SessionSetup Setup() => new(Editors, StateFolder, HistoryKeeping, Watching, () => settings.SolutionWideAnalysis, WarmServer, Bottom,
        (projects, cancel) => buildRun.BuildTestsAsync(projects, cancel), RunForDebugger, () => settings, work, () => Engine)
    {
        ContainerTools = () => ContainerToolsFrom ?? Containers.ContainerToolsSource.Default(Releases),
        DebuggerHosts = () => DebuggerHostsFrom ?? Debugging.DebuggerHosts.Default(Releases),
        DockerHub = DockerHub,
        GodotEnvironment = GodotFolders,
        StartsLanguageServer = StartsLanguageServer,
        GodotHeadlessAtOpen = GodotHeadlessAtOpen,
        Unseen = Unseen,
        HeadStart = headStart,
    };

    /// <summary>The opening of the folder the process was started on, begun before the window was built, which the first
    /// session of the window takes up (<see cref="SessionSetup.HeadStart"/>); a windowless Passenger's. None for a person's
    /// window, which opens its folder itself.</summary>
    public HeadStart? HeadStart
    {
        get => headStart;
        init => headStart = value;
    }

    /// <summary>The head start until the window's first folder has opened, which alone takes it up.</summary>
    private HeadStart? headStart;

    /// <summary>Where this window's Dockerfile server asks for image tags in Docker Hub's place: the one given, else
    /// the place <c>PASSENGER_DOCKER_HUB</c> names, else Docker Hub's own.</summary>
    public Uri? DockerHub { get; init; }

    /// <summary>The user folders every Godot this window starts keeps its settings, caches and logs in, in place of the
    /// person's: a test's (<see cref="Godot.GodotUserFolders"/>).</summary>
    public IReadOnlyDictionary<string, string>? GodotEnvironment { get; init; }

    /// <summary>Whether opening a GDScript starts Godot's headless editor to serve it, as a test of Godot's own server
    /// asks; else one starts only for what Passenger's own reading has no answer for (<see cref="Web.WebLanguages.AskGodot"/>).</summary>
    public bool GodotHeadlessAtOpen { get; init; }

    /// <summary>The user folders the window's Godots keep: those it was given, else those
    /// <see cref="Godot.GodotUserFolders.HomeVariable"/> names; none for a person's window, whose Godots keep the person's.</summary>
    private IReadOnlyDictionary<string, string>? GodotFolders => GodotEnvironment ?? Godot.GodotUserFolders.OfVariable();

    /// <summary>What the builds and runs of this window's sessions show themselves in and start with.</summary>
    private BuildRunParts BuildRunParts() => new(Bottom, Editors, Dock, () => settings, Say, ShowInTerminal,
        OpenBrowserOnceListening, () => StateFolder, work, ShowAspireEngineAsync)
    {
        TakeDisk = TakeDisk,
        Reveal = project =>
        {
            containersView?.Reveal(project);
            containersView?.TelemetryChanged();
        },
        TelemetryChanged = () => containersView?.TelemetryChanged(),
        DevCertificates = DevCertificates,
        AskCertificate = AskCertificateAsync,
        AskReplace = AskReplaceAsync,
        AskSigningPassword = AskSigningPasswordAsync,
        AskRunAgain = AskRunAgainAsync,
        AskFormsPackage = AskFormsPackageAsync,
        AskAotLinker = AskAotLinkerAsync,
        AsksNoOne = AgentsOwn,
        Unseen = Unseen,
        SdkChosen = ChosenSdk,
        Navigate = NavigateTo,
        ProfileService = RecordRunServiceAsync,
        ShowFolder = ShowInFileManager,
        Trimmed = OfferWhole,
        NeedsTerminal = OfferTerminal,
        OfferRebuild = OfferRebuild,
        LandFiles = LandFilesAsync,
        KeepCount = KeepCountAsync,
        InEditor = (chosen, debug, cancel) => chosen.UnityEditor ? PlayInUnityEditorAsync(debug) : PlayInGodotEditorAsync(chosen, debug, cancel),
        StopInEditor = () => Task.WhenAll(StopInGodotEditorAsync(), StopInUnityEditorAsync()),
        UnityPlayer = BuildUnityPlayerAsync,
        PlaysInEditor = () => PlaysInGodotEditor || PlaysInUnityEditor,
    };

    /// <summary>Opens a folder, or a solution (.sln, .slnx) or project over its folder, as the workspace (a
    /// person's choice through <see cref="Open"/>): the one open only read again, its server and files kept; another's
    /// session left first (the person asked first where that stops a program Hot Reload changed), the new one made once
    /// what it ran has ended. Done once open, given up or taken over by a later open. <paramref name="opener"/>, the agent
    /// whose open it is, stays let in; <paramref name="opened"/> runs once the session has begun or been read again.</summary>
    public Task OpenFolder(string path, Mcp.AgentOpening? opener = null, Action? opened = null) => OpenFolder(path, opener, opened, looked: false);

    /// <summary><see cref="OpenFolder(string, Mcp.AgentOpening?, Action?)"/> gone on with once the person answered what leaving
    /// the open folder asked: the folder was looked at for links (<see cref="OpenOnceLookedAsync"/>) before they were asked.</summary>
    private Task OpenAnsweredAsync(string path, Mcp.AgentOpening? opener, Action? opened) => OpenFolder(path, opener, opened, looked: true);

    /// <summary><see cref="OpenAnsweredAsync"/> where what leaving asked was answered so that the folder may go
    /// (<paramref name="goesOn"/>); else it stays open, an agent told so.</summary>
    private Task OpenOnceAnsweredAsync(bool goesOn, string path, Mcp.AgentOpening? opener, Action? opened) =>
        goesOn ? OpenAnsweredAsync(path, opener, opened) : opener is null ? Task.CompletedTask : throw opener.Unsettled(session.Folder ?? path);

    private Task OpenFolder(string path, Mcp.AgentOpening? opener, Action? opened, bool looked) =>
        RemoteVolume.Of(path) is { } volume ? OpenOnShareAsync(volume, path, opener, opened, looked) : OpenFolder(path, opener, opened, looked, asked: false);

    /// <summary><see cref="OpenFolder(string, Mcp.AgentOpening?, Action?)"/> of a folder on a share, opened once the share
    /// says that it is there, at once where it does; the status bar says so where it isn't answering, and nothing opens.</summary>
    private async Task OpenOnShareAsync(RemoteVolume volume, string path, Mcp.AgentOpening? opener, Action? opened, bool looked)
    {
        Task<bool> answers = volume.AnswersAsync();
        Synchronously.Run(() => answers.EndedWithin(RemoteVolume.AtOnce));
        using IDisposable? held = answers.IsCompleted ? null : BackgroundWork.Scope();
        if (!answers.IsCompleted)
        {
            status.Text = EditorWords.WaitingForShare(volume.Name);
        }
        if (!await answers)
        {
            status.Text = RemoteVolumeWords.NotAnswering(volume.Name);
            return;
        }
        Task open;
        using (volume.Work())
        {
            open = OpenFolder(path, opener, opened, looked, asked: false);
        }
        await open;
    }

    /// <summary><see cref="OpenFolder(string, Mcp.AgentOpening?, Action?)"/>, the folder <paramref name="looked"/> at already
    /// for links to another computer, the share of the folder left <paramref name="asked"/> already whether it is there.</summary>
    private Task OpenFolder(string path, Mcp.AgentOpening? opener, Action? opened, bool looked, bool asked)
    {
        UiThread.Check();
        StopLooking();
        string named = PathNames.Canonical(path);
        bool fileNamed = File.Exists(named) && WorkspaceModel.Opens(named);
        string opening = fileNamed ? Path.GetDirectoryName(named)! : named;
        if (opening == session.Folder)
        {
            ReadAgain(opening, fileNamed ? named : null);
            opened?.Invoke();
            return Task.CompletedTask;
        }
        if (!looked && !WorkspaceTrust.Trusts(opening))
        {
            return OpenOnceLookedAsync(path, opening, opener, opened);
        }
        // Another folder's files are its own: this one's are kept with it and close, saved.
        if (session.Folder is not null)
        {
            // Nobody is at an agent's own IDE to ask. An agent's open was refused for it before it was asked of, and is where it came since.
            if (opener is not null && WhyNotLeave(path) is { } why)
            {
                throw new InvalidOperationException(why);
            }
            if (opener is null && !AgentsOwn && HeldByLeaving() is { Count: > 0 } held)
            {
                return OpenHeldAsync(held, path, opening, opened);
            }
            if (AsksOfLetGo)
            {
                return OpenLetGoAsync(path, opening, opener, opened);
            }
            if (AsksOfDatabase)
            {
                return OpenDatabaseAsync(path, opening, opener, opened);
            }
            if (HoldsNewDiagram)
            {
                return OpenDiagramAnsweredAsync(path, opener, opened);
            }
            if (AsksOfTerminal)
            {
                return OpenTerminalAskedAsync(path, opening, opener, opened);
            }
            if (!asked && AskedOfVolume() is { } answers)
            {
                return OnceVolumeAskedAsync(answers, () => OpenFolder(path, opener, opened, looked: true, asked: true));
            }
            if (!LeaveFolder(gone: LeaveAway()))
            {
                return Task.CompletedTask;
            }
            EndSession();
        }
        AgentsGoTo(opening, opener?.Connection);
        Autosave();
        // The session with no folder ends too, with what it ran; its open files stay, the new session's.
        Task none = session.LeaveAsync();
        ending = ending.IsCompleted ? none : Task.WhenAll(ending, none);
        int open = ++opens;
        // The folder's documents read off the window's thread meanwhile, so its restore takes them in with no read.
        Task reading = keepsWorkspace ? HoldReadAsync(opening, open) : Task.CompletedTask;
        openAsked = AskedAt();
        if (ending.IsCompleted && reading.IsCompleted)
        {
            Begin(opening, fileNamed ? named : null, opener);
            opened?.Invoke();
            return Task.CompletedTask;
        }
        (this.opening, openingAt) = (opening, open);
        return BeginOnceEndedAsync(open, opening, fileNamed ? named : null, opener, reading, opened);
    }

    /// <summary>The folder open now, opened again: with the solution it has, read again; with another (a solution or project
    /// named), read with that one, its files and what it runs kept.</summary>
    private void ReadAgain(string folder, string? named)
    {
        WorkspaceModel? withSolution = WorkspaceModel.ReadSolution(folder, named ?? session.NamedSolution, out UnreadSolution? unread, out string? none);
        if ((withSolution?.OpenedAs ?? folder) == session.Workspace?.OpenedAs)
        {
            session.Reopen(session.NamedSolution, withSolution, unread, none);
            return;
        }
        Autosave();
        session.Reopen(named, withSolution, unread, none);
        Explorer.Load(session.Workspace!, explorerView);
        ShowWorkspaceName();
        UpdateStatus();
        Remember(AskedAt());
    }

    private async Task BeginOnceEndedAsync(int open, string folder, string? named, Mcp.AgentOpening? opener, Task reading, Action? opened)
    {
        // Held while it waits, so a screenshot or a test finds the folder open rather than the moment between.
        using IDisposable held = BackgroundWork.Scope();
        status.Text = WindowWords.OpeningFolder(Path.GetFileName(folder));
        await ending;
        await reading;
        if (open == opens && Ended is null)
        {
            Begin(folder, named, opener);
            opened?.Invoke();
        }
    }

    /// <summary>The folder's session made and the window bound to it: the Explorer, Git, the language server, the tests
    /// found from code, what the store kept of the folder, the folder among the recent ones, and what is seen of it first
    /// (<see cref="ShowFirst"/>), but for an agent's open (<paramref name="opener"/>).</summary>
    private void Begin(string folder, string? named, Mcp.AgentOpening? opener)
    {
        // Begun, the folder is the session's: kept as opening, a Close Solution after would leave the window holding it.
        opening = null;
        TrustLaunchedWorktree(folder);
        WorkspaceModel? withSolution = WorkspaceModel.ReadSolution(folder, named, out UnreadSolution? unread);
        State.ProjectState? kept = keepsWorkspace || keepsCaches ? Hold(folder) : null;
        // The projects as MSBuild last evaluated them, from the folder's cache, before any is evaluated again.
        ProjectSession opened = ProjectSession.Open(Setup(), folder, named, withSolution, unread, kept);
        // The head start is this first folder's: one opened later, this one again too, is read and evaluated afresh.
        headStart = null;
        // The consoles are another folder's: what it ran said its last there before its end landed.
        Bottom.Run.Clear();
        Bottom.Run.ShowWaiting(null);
        Bottom.Build.Clear();
        Bottom.Debug.Clear();
        Bind(opened);
        IdeErrors.Observe(FollowRepositorySettingsAsync());
        // In the view the folder keeps from the start, so its rows are made once.
        explorerView = kept?.Workspace.Value.ExplorerView ?? Passenger.App.Explorer.ExplorerViewKind.Solution;
        Explorer.Load(opened.Workspace!, explorerView, kept?.Workspace.Value.ExplorerRows ?? []);
        opened.Start();
        FindTests();
        Editors.ShowFolderHint();
        // Hidden while the folder is open; made again as it shows (Welcome).
        welcome = null;
        RestoreWorkspace();
        terminal?.FolderCame();
        FollowUnsaved(opened);
        if (localHistoryView is { Shown: null } history && history.IsAttachedToVisualTree())
        {
            ShowLatestHistory();
        }
        IdeErrors.Observe(TeamFilesInAsync(folder));
        ShowWorkspaceName();
        UpdateStatus();
        ShowUnreadSolution();
        SayStateNews();
        Remember(openAsked);
        IdeErrors.Observe(KeepSnapshotsAsync());
        // Untrusted, the folder is asked of once the window has it, nothing of its code begun meanwhile.
        if (!opened.Trusted && answeredFor != folder)
        {
            AskTrust(folder);
        }
        answeredFor = null;
        RunWaitingToOpen(folder);
        if (opener is null)
        {
            ShowFirst(opened);
        }
    }

    /// <summary>What the open folder had in the window goes, kept with it in the store first: its editors close, each saved
    /// (false, the rest left open, when one cannot be; with the folder <paramref name="gone"/>, only those left open), and the
    /// editors' undo across files with them.</summary>
    private bool LeaveFolder(bool gone = false)
    {
        KeepWorkspace();
        // A folder gone keeps nothing where it was.
        leftOpen = gone ? session.State?.Workspace.Value : null;
        if (!Editors.CloseAll(keepUnsaved: gone) && !gone)
        {
            return false;
        }
        Editors.Commands.Clear();
        return true;
    }

    /// <summary>Ends the session left: programs and builds at once, the debugger, the tests and the folder's terminals as
    /// asked, then its language server; a session with no folder takes its place, what the tool windows kept of the folder let
    /// go (<see cref="Docking.DockHost.LeaveFolder"/>), its documents in the store too, and its end is what the next folder
    /// waits for. The terminals stay where the folder is <paramref name="gone"/>: what removed it, an agent perhaps, may be
    /// running in one.</summary>
    private void EndSession(bool gone = false)
    {
        ProjectSession leaving = session;
        StopLooking();
        readmeClosed = false;
        terminalNames = gone ? terminalNames : [];
        IdeErrors.Write($"Closed {leaving.Folder}");
        Task terminals = Task.CompletedTask;
        if (!gone && terminal is { Tabs.Count: > 0 })
        {
            Dock.Hide(ToolWindowIds.Terminal);
            terminals = terminal.CloseAllAsync();
        }
        ending = leaving.LeaveAsync(("the terminal", terminals));
        LetGoFolder();
        Bind(ProjectSession.None(Setup()));
        IdeErrors.Observe(FollowRepositorySettingsAsync());
        // A popup lists the folder's files, and what one found there may still be replaced in.
        if (popups.IsOpen)
        {
            popups.Close();
        }
        Dock.LeaveFolder();
    }

    /// <summary>What a handler of <paramref name="next"/>'s parts does, done only while it is the window's session: what it
    /// hears once the window has taken another, or none, is passed over.</summary>
    private void WhileBound(ProjectSession next, Action act)
    {
        if (session == next)
        {
            act();
        }
    }

    /// <summary>The window's views and controllers follow a session from now: what it says reaches them while it is the
    /// window's, never after.</summary>
    [MemberNotNull(nameof(buildRun))]
    private void Bind(ProjectSession next)
    {
        session = next;
        conventions.Folder = next.Folder;
        conventions.Lines = next.EditorConfigs;
        signposts?.Bind(next.Vcs);
        // The tool windows follow what the folder holds, before anything of the session shows one.
        Dock.Serve();
        FolderHolds held = next.Holds;
        next.HoldsChanged += (_, _) => WhileBound(next, () =>
        {
            Dock.Serve();
            FolderHolds changed = held ^ next.Holds;
            held = next.Holds;
            // A design shown before the folder's projects were read brings its windows once they serve it.
            if ((changed & ToolWindowServes.Designs.Kinds) != FolderHolds.None)
            {
                FollowDesignWindows();
            }
        });
        ForgetRunMarks();
        Bottom.RunWindow.Program = null;
        Bottom.RunWindow.ShowParts([]);
        buildRun = new BuildRunController(next, BuildRunParts());
        BuildRunController runs = buildRun;
        runs.FollowTrust();
        // Detach acts on the container run under way: whole from the Run window or with nothing chosen, else the chosen service alone.
        next.Debug.RunDetach = new(runs.DetachesContainers, runs.WhyNotDetachContainers, runs.DetachContainersAsync);
        BindAspire(next);
        BindSoundCues(next);
        BindErrorFiles(next);
        BindStaleAnalyzers(next);
        BindMissingNatives(next);
        BindUnstatedPackages(next);
        BindAotReadiness(next);
        BindPackagesFolders(next);
        BindSolutionSteps(next);
        next.WorkspaceChanged += (_, _) => WhileBound(next, () =>
        {
            Editors.ProjectsChanged();
            // What builds, and whether there is a solution's view, came with the projects read.
            FollowActionButtons();
        });
        buildRun.RunningChanged += (_, _) => WhileBound(next, () =>
        {
            if (!next.RunProgram.IsRunning)
            {
                // It asked about the program that ran.
                questions?.Leave(Passenger.App.Settings.Declared.RunWithHotReload);
            }
            ShowStop();
            ShowHotReloadButtons();
        });
        next.ProfiledChanged += (_, _) => WhileBound(next, () => ShowStop());
        BindTests(next);
        next.FilesCameOrWent += (_, paths) => FollowFolderItems(next, paths);
        BindCoverage(next);
        BindContinuous(next);
        BindDebug(next);
        BindModules(next);
        BindExceptionCard(next);
        ReadLayers();
        profiler?.Rebind();
        liveTree?.Bind(next);
        bindingValues?.Bind(next);
        godotValues?.Bind(next);
        overlays?.Bind(next);
        gameAudio?.Bind(next);
        BindVcs(next);
        FollowVolume(next);
        BindBookmarks(next);
        BindGamePane(next);
        BindErrorPins(next);
        BindStepRuns(next);
        BindEndpoints(next);
        BindStepLibrary(next);
        BindMigrations(next);
        BindDatabase(next);
        BindPackages(next);
        BindContainers(next);
        // The Explorer's filter shows the files the index has, so it follows them as they are walked, come and go.
        next.Index.Walked += (_, _) => WhileBound(next, () => Explorer.Refilter());
        next.Index.Changed += (_, _) => WhileBound(next, () => Explorer.Refilter());
        next.Features.DialectChanged += (_, document) => WhileBound(next, () =>
        {
            if (Editors.Active == document)
            {
                structure?.Invalidate();
            }
            foreach (Editors.EditorGroup group in Editors.Groups.Where(g => g.Active == document))
            {
                IdeErrors.Observe(group.Navigation.ReadAsync());
            }
        });
        // The uses a scene makes, written on disk or typed, are counted again among the signposts'.
        next.GodotScenes.Changed += (_, _) => WhileBound(next, () => signposts?.Recount());
        // A scene's tree takes in the scenes it instances and the scripts it names, written on disk or typed.
        next.GodotScenes.Changed += (_, _) =>
        {
            if (session == next && Editors.Active is { } shown && Passenger.Workspace.GodotFileKinds.IsText(shown.Path) && next.GodotOf(shown.Path) is not null)
            {
                structure?.Invalidate();
            }
        };
        // Files open as it binds (a file opened with no folder) are its too.
        foreach (Workspace.OpenDocument document in Editors.Documents)
        {
            next.Attach(document);
        }
        ShowStop();
        ShowHotReloadButtons();
        ShowTrust();
        // The last folder's build said nothing of this one.
        Bottom.Problems.ForgetBuild();
        buildRun.ShowBindings();
        Dock[ToolWindowIds.Problems].Title = ToolWindowTitles.Problems;
        Explorer.Tree.Unloaded = next.Unloaded;
        next.CSharpChanged += (_, _) => WhileBound(next, () => OnCSharpChanged(next.CSharp));
        next.Xaml.ProjectChanged += (_, project) => WhileBound(next, () =>
        {
            assist.XamlProjectRead(project);
            next.Pages.Changed();
        });
        next.MSBuild.Message += (_, message) => WhileBound(next, () => status.Text = message);
        if (next.Web is { } web)
        {
            web.StateChanged += (_, _) => WhileBound(next, () =>
            {
                status.ShowLanguage(LanguageLabel());
                ShowUncheckedProblems();
                structure?.FollowServer();
                Editors.OutlinesMayHaveCome();
                usages.Refresh();
            });
            // Each stop is logged with why, so the log is where to see more; one left stopped is started again from its words.
            web.Stopped += (_, lost) =>
            {
                if (session != next)
                {
                    return;
                }
                if (lost.StartAgain is { } again)
                {
                    Say(WindowWords.ClickToStartAgain(lost.Said), StartAgainPlace(again));
                    return;
                }
                Say(lost.Said, LogPlace);
            };
            web.Message += (_, message) => WhileBound(next, () => status.Text = message);
            web.InstallAsked += (_, _) => WhileBound(next, () => Request(AppActions.InstallNodePackages));
            web.Tools.Browse += (_, page) => WhileBound(next, () => Browse(page));
        }
        FollowGodotEditors(next);
        FollowUnityEditors(next);
        next.Models.SdkChanged += (_, _) => WhileBound(next, () =>
        {
            ShowDotnet();
            ShowSdk();
            // The installation the folder's projects take may be another now that it has an SDK, or none.
            IdeErrors.Observe(ReadDotnetAsync());
        });
        next.Models.Changed += (_, changed) => WhileBound(next, () =>
        {
            // A failed round says why, one finding another SDK weighs the projects again; a batch alone moves it in ProjectsEvaluated.
            if (changed.Count == 0 || dotnetAsked != DotnetAskedNow)
            {
                ShowDotnet();
            }
            OfferGodotEditor();
            OfferAgents();
            IdeErrors.Observe(OfferGodotTemplatesAsync());
            IdeErrors.Observe(LeaveGodotTemplatesOutAsync());
            ListenForGodotEditors();
        });
        // A folder opened anew seeks an installation building its projects again.
        builderSought = null;
        ShowDotnet();
        ShowSdk();
        // The installation the new folder's projects take may be another (Dotnet.Find(folder)).
        IdeErrors.Observe(ReadDotnetAsync());
        unreadSaid = null;
        next.WorkspaceChanged += (_, _) => WhileBound(next, () =>
        {
            Explorer.Reload(next.Workspace!);
            // A project the want named may have gone.
            ShowDotnet();
            ShowUnreadSolution();
            ShowWorkspaceName();
            FollowSymbols();
            FindTests();
            // A Godot project of GDScript alone the walk found outlines its open scene from now on.
            structure?.FollowServer();
            Editors.OutlinesMayHaveCome();
            // Each Godot or Unity project the walk found has its editors taken from now on.
            ListenForGodotEditors();
            ListenForUnityEditors();
            // Each file's project, which Problems lists the solution's under, as the projects now are.
            ShowSolutionProblems();
            // What the solution lists that isn't there, or isn't built, as it now says.
            ShowProjectProblems();
        });
        next.ProjectsEvaluated += (_, evaluated) => WhileBound(next, () =>
        {
            if (DotnetWant.MovedBy(evaluated.Projects.Select(p => (p.Name, p.TargetFrameworks))))
            {
                ShowDotnet();
            }
            Explorer.UpdateProjects(next.Workspace!, evaluated.Projects);
            FollowSymbols();
            ShowProjectProblems();
            if (evaluated.TestsChanged)
            {
                FindTests();
            }
            // A package installed, updated or removed, or a folder's projects come, show in the NuGet window once evaluated.
            if (evaluated.PackagesChanged)
            {
                ListPackagesAgain();
            }
        });
        // The code a project's builds made shows in its rows, and the Explorer's filter takes it, as its builds land.
        next.ProjectsBuilt += (_, built) => WhileBound(next, () => Explorer.UpdateProjects(next.Workspace!, built));
        next.NodeFiles.Changed += (_, _) => WhileBound(next, () => Explorer.ShowPackages(next.NodeFiles.Packages));
        Explorer.ShowPackages(next.NodeFiles.Packages);
        next.Configurations.Changed += (_, _) => WhileBound(next, () =>
        {
            ShowChosenConfiguration(next.Configurations);
            FollowActionButtons();
            ShowRunTarget();
            // An AppHost evaluated or found since: its open files' resources are read, the others' kept.
            ReadOpenAspireMarks(again: false);
            // A file shown before its AppHost was evaluated pulled its diagnostics as no service's.
            next.CSharp?.AspireRolesChanged();
        });
        next.ComposeDotnet.Changed += (_, _) => WhileBound(next, FollowActionButtons);
        if (next.Watcher is { } watcher)
        {
            watcher.Changed += (_, changes) => WhileBound(next, () => OnFolderChanged(changes));
        }
        // A secrets file outside the folder written by another program: open, it takes the disk's text as one inside does.
        next.Secrets.Changed += path => WhileBound(next, () => FollowWritten([path]));
        ShowChosenConfiguration(next.Configurations);
        // A workspace read ahead of the window (an agent's head start) has its engines' editors taken from now on too.
        if (next.Workspace is not null)
        {
            ListenForGodotEditors();
            ListenForUnityEditors();
        }
        agentSocket?.Describe(next.Folder);
        shut?.Describe(next.Folder);
        OnCSharpChanged(next.CSharp);
        BindPreviews(next);
        BindDesigns(next);
        BindXamlWorkspace(next);
        BindTargetFrameworks(next);
        BindIlViewer(next);
        BindRunTargets(next);
        BindBuildConfigurations(next);
        BindMobile(next);
        BindSolutionAbove(next);
        BindFolderGone(next);
        BindUnsaved();
    }

    /// <summary>A session's debugger in the window: what it asks to run, what it says, where it stops and the toolbar's
    /// Stop, while it is the window's.</summary>
    private void BindDebug(ProjectSession next)
    {
        Debugging.DebugController debugger = next.Debug;
        BindHotReload(next);
        debugger.CaretAt = () => Editors.ActiveFile is { } document ? (document, Editors.CodeEditor.Selections.Primary.Caret) : null;
        debugger.ServedBy = file => next.CSharp?.For(file)?.Lsp;
        // Problems' Breakpoints follows what the debuggers say of each breakpoint, and the sessions coming and going.
        void ListBreakpoints()
        {
            if (session == next && next.Debug == debugger)
            {
                Bottom.Problems.ShowBreakpoints(debugger.BreakpointProblems());
            }
        }
        debugger.Breakpoints.AnyChanged += (_, _) => ListBreakpoints();
        debugger.StateChanged += (_, _) => ListBreakpoints();
        ListBreakpoints();
        debugger.Breakpoints.WaitsEnded += (_, ended) =>
        {
            if (session == next && next.Debug == debugger)
            {
                Say(ended.Words);
            }
        };
        debugger.RerunWhyNot = WhyNotRerunDebugged;
        debugger.ActionRequested += (_, action) =>
        {
            if (session == next && next.Debug == debugger)
            {
                Request(action);
            }
        };
        debugger.JustMyCodeAsked += (_, on) =>
        {
            if (session == next && next.Debug == debugger)
            {
                ApplySettings(settings with { JustMyCode = on });
            }
        };
        // The status bar's spinner says what the debugger is busy with to show a stop, while it lasts.
        Working? engineWork = null;
        debugger.EngineWorkChanged += (_, _) =>
        {
            if (session == next && next.Debug == debugger && debugger.EngineWork is { } busy)
            {
                if (engineWork is { HasEnded: false })
                {
                    engineWork.Say(Debugging.DebuggingWords.DebuggerBusy(busy));
                }
                else
                {
                    engineWork = work.Begin(Debugging.DebugController.EngineWorking, Debugging.DebuggingWords.DebuggerBusy(busy), stoppable: false);
                }
                return;
            }
            engineWork?.Dispose();
            engineWork = null;
        };
        debugger.Message += (_, message) =>
        {
            if (session == next && next.Debug == debugger)
            {
                // A stop at a binding error says it, and Problems' Bindings lists it.
                Say(message, debugger.BindingStop is { } stop && message == debugger.Summary ? BindingPlace(stop.Problem.Problem) : null);
            }
        };
        debugger.Navigate += (_, target) =>
        {
            if (session == next && next.Debug == debugger)
            {
                ShowStop(target.Path, target.Position);
            }
        };
        debugger.TextOpened += (_, sql) =>
        {
            if (session == next && next.Debug == debugger)
            {
                OpenQuerySql(sql);
            }
        };
        debugger.MemoryAsked += (_, asked) => WhileBound(next, () => ShowDebugTab(actions!.Context(), () => DebugWindow.ShowMemoryAt(asked.Address, asked.Expression)));
        debugger.QuickValueRead += (_, read) =>
        {
            if (session == next && next.Debug == debugger)
            {
                assist.ShowValue(read.Offset, read.Value);
            }
        };
        debugger.StateChanged += (_, _) => WhileBound(next, () => OnDebugStateChanged());
        // With nothing left to read in it, the Debug window that came for what was debugged goes back.
        debugger.AllEnded += (_, leftToRead) => WhileBound(next, () =>
        {
            if (!leftToRead)
            {
                Dock.Go(ToolWindowIds.Debug);
            }
        });
        debugger.PageFailed += (_, tab) => WhileBound(next, () => status.Say(Debugging.DebuggingWords.PageFailed, Run.ProblemSeverity.Error,
            new StatusPlace(Debugging.DebuggingWords.ShowPageError, () => IdeErrors.Observe(ShowConsoleOfAsync(tab)))));
        debugger.Resumed += (_, resumed) => WhileBound(next, () => GiveFrontBack(resumed));
        debugger.Stopped += (_, stopped) =>
        {
            if (session == next && next.Debug == debugger)
            {
                // Before the window moves among the others, which a stopped game's window it owns would hold.
                gamePane?.DebuggerStopped(stopped);
                FollowStop(stopped);
                StepAsideAtStop(stopped);
            }
        };
    }

    /// <summary>A new language server (or none) for the open folder: the status bar, the usages and Problems follow it.</summary>
    private void OnCSharpChanged(CSharpService? service)
    {
        if (service is not null)
        {
            service.ReadLayersAgain = ReadLayers;
            service.ComponentPlaced = (document, mode) => signposts?.Place(document, mode);
            service.Generated.Listed += (_, listed) =>
            {
                if (service == session.CSharp)
                {
                    Explorer.Tree.ShowGenerated(listed.Project, listed.Made);
                }
            };
            foreach (string project in generatedListed)
            {
                service.Generated.List(project);
            }
            service.ProjectsLoaded += (_, _) => dependencyMap?.CodeMoved();
            service.StateChanged += (_, _) => status.ShowLanguage(LanguageLabel());
            service.StateChanged += (_, _) =>
            {
                usages.Refresh();
                assist.RefreshFixes();
            };
            // A file opened, or renamed into C#, is offered nothing until the server has it, and its project has taken it in.
            service.Connected += (_, _) => assist.RefreshFixes();
            service.ProjectsLoaded += (_, _) => assist.RefreshFixes();
            service.StateChanged += (_, _) => OutlineWhenUnseen();
            service.StateChanged += (_, _) => structure?.FollowServer();
            service.StateChanged += (_, _) => Editors.OutlinesMayHaveCome();
            service.Connected += (_, _) => OutlineWhenUnseen();
            service.Connected += (_, _) => structure?.FollowServer();
            service.Connected += (_, _) => Editors.OutlinesMayHaveCome();
            service.StateChanged += (_, _) => RoutesServerChanged(service);
            service.ProjectsLoaded += (_, _) => RoutesProjectsLoaded(service);
            service.StateChanged += (_, _) => StepsServerChanged(service);
            service.ProjectsLoaded += (_, _) => StepsServerChanged(service, loaded: true);
            service.ProjectsLoaded += (_, _) =>
            {
                if (service == session.CSharp)
                {
                    signposts?.Recount();
                }
            };
            // A count asked while the server could not yet answer for the file is asked again once it can.
            service.StateChanged += (_, _) =>
            {
                if (service == session.CSharp && service.IsReady)
                {
                    signposts?.Soon();
                }
            };
            service.Connected += (_, _) =>
            {
                if (service == session.CSharp)
                {
                    signposts?.Soon();
                }
            };
            service.StateChanged += (_, _) =>
            {
                // Ready, as it loaded the folder's projects: the open AppHosts' resources are read from it once.
                if (service == session.CSharp && !session.IsEnded && service.IsReady && aspireMarksFrom != service)
                {
                    aspireMarksFrom = service;
                    ReadOpenAspireMarks(again: true);
                }
            };
            // Each stop is logged with why, so the log is where to see more; one left stopped is started again from its words.
            service.Stopped += (_, message) =>
            {
                if (service.IsStopped)
                {
                    Say(WindowWords.ActionStartsAgain(message, actions![AppActions.RestartCSharpServer]!.Title), RestartCSharpPlace);
                    return;
                }
                Say(message, LogPlace);
            };
            service.Said += (_, said) =>
            {
                // A project the server could not load for want of an SDK: the want is what the person can act on.
                if (said.Problem is not null && session.Models.MissingSdk is { } missing)
                {
                    SaySdk(missing);
                    return;
                }
                // A mobile project's load problem for want of a workload, the Android SDK, a JDK or Xcode: the banner's words say what to get.
                if (SayMobile(said))
                {
                    return;
                }
                status.Say(said.Text, said.Severity, said.Problem is { } problem ? LoadProblemPlace(problem) : null);
            };
            // A start or load running long is warned of with the log, which says where it is; its late end said plainly.
            service.LoadRanLong += (_, said) =>
            {
                if (!LoadsNothing)
                {
                    status.Say(said.Text, said.Severity, said.Severity is null ? null : LogPlace);
                }
            };
            // A request past its patience is said, never waited on in silence (#1233).
            service.WaitedLong += (_, said) => status.Say(said.Text, said.Severity, LogPlace);
            // A server at work past its check is waited for, said while it is, its words gone once it answers (#2568).
            service.Busy += (_, said) =>
            {
                if (said is not null)
                {
                    busySaid = said.Text;
                    status.Say(said.Text, said.Severity, LogPlace);
                    return;
                }
                if (busySaid is { } shown && status.Text == shown)
                {
                    status.Text = null;
                }
                busySaid = null;
            };
            WatchProblems(service);
            service.FollowIndent(Editors.Active);
        }
        status.ShowLanguage(LanguageLabel());
        ShowSolutionProblems();
        ShowProjectProblems();
        ShowUncheckedProblems();
    }

    /// <summary>What the status bar said of the folder's want of a .NET SDK, while it says it.</summary>
    private Words? sdkSaid;

    /// <summary>What the status bar said of the C# language server busy past its check, while it is.</summary>
    private Words? busySaid;

    /// <summary>The folder's want of a .NET SDK, or its end, shown where a person looks: the status bar, a click on it
    /// downloading the SDK, and each project's row in the Solution view, whose tip has dotnet's words whole.</summary>
    private void ShowSdk()
    {
        if (session.Models.MissingSdk is not { } missing)
        {
            Explorer.Tree.ShowSdk(null);
            if (sdkSaid is not null && status.Text == sdkSaid)
            {
                status.Text = null;
            }
            sdkSaid = null;
            return;
        }
        Explorer.Tree.ShowSdk(WindowWords.NoSdkTip(SdkWords(missing), Words.Verbatim(missing.Said)));
        SaySdk(missing);
    }

    /// <summary>Says once, with the log, that the project host serving the open folder grew past what a helper may hold
    /// and was ended (<see cref="ProjectHosts.HeldTooMuch"/>): the next read of the projects starts another.</summary>
    private void AddProjectHostEnds()
    {
        EventHandler<HostHeldTooMuch> ended = (_, held) => UiThread.Post(() =>
        {
            if (session.Folder is { } folder && held.Folders.Any(f => PathNames.Same(f, folder)))
            {
                Say(ProjectHostWords.GrewTooLarge(Sizes.Words(held.Held)), LogPlace);
            }
        });
        ProjectHosts.HeldTooMuch += ended;
        Closed += (_, _) => ProjectHosts.HeldTooMuch -= ended;
    }

    /// <summary>The want of a .NET SDK in the banner's words, or dotnet's before the machine's .NET is read.</summary>
    private Words SdkWords(MissingSdk missing) => WithoutSdk() ?? Refusals.NoSdk(missing, Folder);

    /// <summary>The want of a .NET SDK said in the status bar as an error.</summary>
    private void SaySdk(MissingSdk missing)
    {
        sdkSaid = SdkWords(missing);
        status.Say(sdkSaid, ProblemSeverity.Error, SdkPlace(missing));
    }

    /// <summary>What the status bar said of the folder's solution that does not read, while the folder is read without it.</summary>
    private Words? unreadSaid;

    /// <summary>The folder's solution that does not read, said in the status bar as an error once it is found so, a click
    /// there opening it where its reader stopped; its words taken away once it reads again.</summary>
    private void ShowUnreadSolution()
    {
        UnreadSolution? unread = session.Workspace?.Unread;
        Words? said = unread is null ? null : UnreadWords(unread);
        if (said == unreadSaid)
        {
            return;
        }
        if (unreadSaid is not null && status.Text == unreadSaid)
        {
            status.Text = null;
        }
        unreadSaid = said;
        if (said is not null)
        {
            status.Say(said, ProblemSeverity.Error, UnreadSolutionPlace(unread!));
        }
    }

    /// <summary>What a solution that does not read is said as: its name, what is open in its place, its reader's words and
    /// where it stopped, as the editor counts the file's lines.</summary>
    private Words UnreadWords(UnreadSolution unread) => UnreadPosition(unread) is { } at
        ? WindowWords.SolutionUnreadAt(PathNames.Shown(unread.Path, Folder), unread.Why, Invariant(at.Line + 1), Invariant(at.Column + 1))
        : WindowWords.SolutionUnread(PathNames.Shown(unread.Path, Folder), unread.Why);

    /// <summary>Where a solution's reader stopped, in the editor's lines and columns; null where it cannot tell.</summary>
    private TextPosition? UnreadPosition(UnreadSolution unread) => ServerPlaces.XmlPositionOf(Editors, unread.Path, unread.Line, unread.Column);

    /// <summary>Reads the solution's files again (after a package or project change, here or on disk), keeping the run
    /// configuration chosen when it is still there and the Explorer's rows open.</summary>
    public void ReloadSolution() => session.ReadAgain();

    /// <summary>The window's project widget, its title, its status bar and its editors' empty area name the solution (or
    /// the project opened alone), the folder only without one (<see cref="FolderNamed"/>).</summary>
    private void ShowWorkspaceName()
    {
        if (FolderNamed is not { } shown)
        {
            return;
        }
        ProjectName[ShownWords.TextProperty] = Words.Verbatim(shown);
        Editors.NameFolder(shown);
        ProjectBadgeText.Text = Initials(shown);
        ShowProjectBadge();
        UpdateStatus();
    }
}
