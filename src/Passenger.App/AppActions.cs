using System.Globalization;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The ids of the IDE's own actions, beside the editor's (<see cref="EditorActions"/>), and the keymaps of each
/// platform that bind both by id, keys and mouse gestures: Rider's Visual Studio keymaps for these too, its VS Code
/// keymaps, IntelliJ IDEA's and its Emacs keymap. Each action is declared by its feature (<see cref="IdeAction"/>, in the window's <see
/// cref="ActionRegistry"/>).</summary>
[IdentifierHome]
public static class AppActions
{
    /// <summary>A solution or project to open as the workspace: Rider's Open Solution (RiderOpenSolution), Ctrl+Shift+O in
    /// every keymap but VS Code's on Windows, which gives it Ctrl+K, Ctrl+O.</summary>
    public const string OpenSolution = "app.openSolution";

    /// <summary>A folder to open: the system's panel takes files or folders, not both. Rider's keymaps have no keys for
    /// it.</summary>
    public const string OpenFolder = "app.openFolder";

    /// <summary>A file to open in the editor, never as the workspace: IntelliJ's Open (OpenFile), which Rider's Visual Studio
    /// and VS Code keymaps give Ctrl+O (Cmd+O on the Mac) and IntelliJ IDEA's none.</summary>
    public const string OpenFile = "app.openFile";

    /// <summary>Rider's New Solution (RiderNewSolution), which its keymaps give no keys.</summary>
    public const string NewSolution = "app.newSolution";

    /// <summary>Rider's New Project (NewRiderProject), a project added to the open solution.</summary>
    public const string NewProject = "app.newProject";
    public const string Exit = "app.exit";

    // Rider's NextProjectWindow and PreviousProjectWindow (Next and Previous Solution Window), whose keys its Visual Studio
    // keymaps take from their parents: Mac OS X 10.5+'s and $default's.
    public const string NextProjectWindow = "app.nextProjectWindow";
    public const string PreviousProjectWindow = "app.previousProjectWindow";

    // Rider's File Encoding (ChangeFileEncodingAction) and Line Separators (ConvertTo*LineSeparators), which its keymaps
    // give no keys.
    public const string FileEncoding = "app.fileEncoding";
    public const string LineSeparatorsCrlf = "app.lineSeparators.crlf";
    public const string LineSeparatorsLf = "app.lineSeparators.lf";
    public const string LineSeparatorsCr = "app.lineSeparators.cr";

    // The indent widget's menu, which no keys open, and its conversions of a file's lines.
    public const string FileIndentation = "app.fileIndentation";
    public const string ConvertIndentationToTabs = "app.convertIndentation.tabs";
    public const string ConvertIndentationToSpaces = "app.convertIndentation.spaces";

    // Rider's ChangeTargetFramework (Target Framework), the status bar's context widget, which its keymaps give no keys.
    public const string TargetFramework = "app.code.targetFramework";
    public const string Save = "app.save";
    public const string SaveAll = "app.saveAll";
    public const string CloseTab = "app.closeTab";
    public const string NextTab = "app.nextTab";
    public const string PreviousTab = "app.previousTab";

    // Rider's Switcher: Ctrl+Tab, and Ctrl+Shift+Tab going the other way, in $default's and Mac OS X 10.5+'s own lists,
    // which every keymap here takes; Control on the Mac too.
    public const string Switcher = "app.switcher";
    public const string SwitcherBackward = "app.switcherBackward";
    public const string GoToFile = "app.goToFile";
    public const string GoToLine = "app.goToLine";
    public const string GoToSymbol = "app.goToSymbol";

    // Rider's SearchEverywhere: a double Shift in every keymap, with Ctrl+T (Cmd+T on the Mac) in its Visual Studio keymaps
    // and F1 and Ctrl+Shift+A in its VS Code keymap for Windows and Linux.
    public const string GoToEverything = "app.goToEverything";
    public const string FileStructure = "app.fileStructure";

    // Rider's ShowNavBar (Jump to Navigation Bar): Ctrl+F2 (Cmd+F2 on the Mac) in its Visual Studio keymaps, Ctrl+Shift+;
    // (Cmd+Shift+; on the Mac) in its VS Code keymaps, Alt+Home in $default's and Mac OS X 10.5+'s, whose Cmd+Up is the
    // editor's Text Start here.
    public const string JumpToNavigationBar = "app.jumpToNavigationBar";

    // Rider's GotoRelated (Related Symbol), here a XAML or Razor file's code-behind and back: its Visual Studio keymaps'
    // Ctrl+Alt+F7 and Cmd+Shift+F7, its VS Code keymaps' (from their parents) Ctrl+Alt+Home and Ctrl+Cmd+Up.
    public const string GoToRelated = "app.goToRelated";
    public const string FindAction = "app.findAction";
    public const string FindInFiles = "app.findInFiles";
    public const string RecentFiles = "app.recentFiles";

    // Rider's RecentChangedFiles (Recently Changed Files), RecentLocations, JumpToLastChange (Last Edit Location) and
    // JumpToNextChange (Next Edit Location); the last has no keys in its Visual Studio keymaps, Recent Locations none in
    // the macOS one.
    public const string RecentChangedFiles = "app.recentChangedFiles";
    public const string RecentLocations = "app.recentLocations";
    public const string LastEditLocation = "app.lastEditLocation";
    public const string NextEditLocation = "app.nextEditLocation";

    // Bookmarks: Rider's, on the Visual Studio keymaps' Ctrl+K chords.
    public const string ToggleBookmark = "app.bookmarks.toggle";
    public const string NextBookmark = "app.bookmarks.next";
    public const string PreviousBookmark = "app.bookmarks.previous";
    public const string ShowBookmarks = "app.bookmarks.show";

    // The numbered bookmarks: Rider's ToggleBookmark0 to 9 on Ctrl+Shift and the digit (but 5 in its VS Code keymaps), and
    // GotoBookmark0 to 9 on Ctrl and the digit, in every keymap, the Mac's too.
    public const string ToggleBookmark0 = "app.bookmarks.toggle0";
    public const string ToggleBookmark1 = "app.bookmarks.toggle1";
    public const string ToggleBookmark2 = "app.bookmarks.toggle2";
    public const string ToggleBookmark3 = "app.bookmarks.toggle3";
    public const string ToggleBookmark4 = "app.bookmarks.toggle4";
    public const string ToggleBookmark5 = "app.bookmarks.toggle5";
    public const string ToggleBookmark6 = "app.bookmarks.toggle6";
    public const string ToggleBookmark7 = "app.bookmarks.toggle7";
    public const string ToggleBookmark8 = "app.bookmarks.toggle8";
    public const string ToggleBookmark9 = "app.bookmarks.toggle9";
    public const string GoToBookmark0 = "app.bookmarks.goTo0";
    public const string GoToBookmark1 = "app.bookmarks.goTo1";
    public const string GoToBookmark2 = "app.bookmarks.goTo2";
    public const string GoToBookmark3 = "app.bookmarks.goTo3";
    public const string GoToBookmark4 = "app.bookmarks.goTo4";
    public const string GoToBookmark5 = "app.bookmarks.goTo5";
    public const string GoToBookmark6 = "app.bookmarks.goTo6";
    public const string GoToBookmark7 = "app.bookmarks.goTo7";
    public const string GoToBookmark8 = "app.bookmarks.goTo8";
    public const string GoToBookmark9 = "app.bookmarks.goTo9";

    /// <summary>Each digit's Toggle Bookmark and Go to Bookmark, at the digit's place.</summary>
    public static IReadOnlyList<(string Toggle, string GoTo)> NumberedBookmarks { get; } =
    [
        (ToggleBookmark0, GoToBookmark0), (ToggleBookmark1, GoToBookmark1), (ToggleBookmark2, GoToBookmark2), (ToggleBookmark3, GoToBookmark3),
        (ToggleBookmark4, GoToBookmark4), (ToggleBookmark5, GoToBookmark5), (ToggleBookmark6, GoToBookmark6), (ToggleBookmark7, GoToBookmark7),
        (ToggleBookmark8, GoToBookmark8), (ToggleBookmark9, GoToBookmark9),
    ];
    public const string ReplaceInFiles = "app.replaceInFiles";
    public const string ShowSettings = "app.settings";
    public const string ShowLog = "app.showLog";

    // GitHub's new issue page filled in, in the person's browser: no key of Rider's.
    public const string ReportProblem = "app.reportProblem";
    public const string About = "app.about";
    public const string CheckForUpdates = "app.checkForUpdates";
    public const string RestartToUpdate = "app.restartToUpdate";

    // The running version's release notes: no key of Rider's.
    public const string WhatsNew = "app.whatsNew";
    public const string ShowNuGet = "app.showNuGet";
    public const string Profile = "app.profile";
    public const string ShowProfiler = "app.showProfiler";

    // Attach the profiler to the program Run or Debug started: no key of Rider's.
    public const string AttachProfiler = "app.profiler.attach";

    // Get Memory Snapshot of the program being profiled: no key of Rider's.
    public const string MemorySnapshot = "app.profiler.memorySnapshot";

    // Profile async operations on or off, the setting's, from the Async page or Find Action: no key of Rider's.
    public const string ProfileAsyncOperations = "app.profiler.asyncOperations";

    // The Live Visual Tree of an app being debugged: no key of Rider's or Visual Studio's.
    public const string ShowLiveTree = "app.showLiveTree";
    public const string SelectElement = "app.liveTree.selectElement";
    public const string SelectIn3D = "app.liveTree.selectIn3D";

    // A Godot game's loop paused and stepped a frame from the Live Visual Tree, the debugger not breaking in: no key of Rider's.
    public const string PauseGameLoop = "app.godot.pauseLoop";
    public const string NextFrame = "app.godot.nextFrame";

    // The Game window over a Godot game drawn in Passenger, and the keys handed to the game drawn there and taken back
    // (heard by Passenger's helper in the game while it has them): no key of Rider's; the second Passenger's own.
    public const string ShowGame = "app.godot.showGame";
    public const string GameKeys = "app.godot.gameKeys";

    // A debugged Godot game's audio muted from the Debug window, kept with the folder: no key of Rider's.
    public const string MuteGameAudio = "app.godot.muteAudio";

    // Passenger made the script editor of the Godot found, in its editor settings: no key of Rider's.
    public const string GodotScriptEditor = "app.godot.scriptEditor";

    // The Unity Editor open on the folder's Unity project: Play, Debug (the debugger attached, then Play), Stop and Refresh,
    // through Passenger's package or its Visual Studio Editor package's messages, and the editor opened on it: no keys of
    // Rider's. Its Play mode pauses by Pause Game Loop.
    public const string UnityPlay = "app.unity.play";
    public const string UnityDebug = "app.unity.debug";
    public const string UnityStop = "app.unity.stop";
    public const string UnityRefresh = "app.unity.refresh";
    public const string UnityOpen = "app.unity.open";

    // The console of the Unity Editor open on the folder's Unity project in the Run window, its package's or its log file's: no key of Rider's.
    public const string UnityConsole = "app.unity.console";

    // Passenger's own package written into the folder's Unity project, which links its editor to the window: no key of Rider's.
    public const string UnityPackage = "app.unity.package";

    // The Unity Packages window over the folder's Unity project's manifest, listed again and every update it lists made:
    // no keys of Rider's.
    public const string ShowUnityPackages = "app.unity.showPackages";
    public const string UnityPackagesRefresh = "app.unity.packages.refresh";
    public const string UnityPackagesUpdateAll = "app.unity.packages.updateAll";

    // C# script templates for Godot's Attach Script dialog written in the project's style: no key of Rider's.
    public const string GodotScriptTemplates = "app.godot.scriptTemplates";

    // Godot's editor on the scene at hand, at its node, through Passenger's addon where it runs: no key of Rider's.
    public const string GodotOpenInEditor = "app.godot.openInEditor";

    // Passenger's addon written into a Godot project, so Godot's Play builds and debugs here: no key of Rider's.
    public const string GodotAddon = "app.godot.addon";

    // A Godot project's page over its project.godot: no key of Rider's.
    public const string GodotProject = "app.godot.project";

    // The Godot found's export templates installed from a .tpz the person picks: no key of Rider's.
    public const string InstallGodotTemplates = "app.godot.installTemplates";

    // A C# Godot game's own solution, which Godot's exports take its C# from, written where there is none: no key of Rider's.
    public const string GodotSolution = "app.godot.solution";

    // The open folder trusted, so its code runs: no key of Rider's.
    public const string TrustFolder = "app.trustFolder";

    // The .NET found where no PATH names it put on the person's shell's PATH: no key of Rider's.
    public const string AddDotnetToPath = "app.dotnet.addToPath";

    // Lines Passenger 0.5 wrote into a shell's startup file, which outweigh another .NET, taken out, and the .NET in use said: no keys of Rider's.
    public const string TakeOutDotnetLines = "app.dotnet.takeOutLines";
    public const string DotnetInUse = "app.dotnet.inUse";

    // The passenger-ide command on macOS, linked in ~/.local/bin and taken away again: no keys of Rider's.
    public const string AddCommand = "app.command.add";
    public const string RemoveCommand = "app.command.remove";

    // What a mobile project needs: the .NET workloads it lacks, and the Android SDK and JDK through the Android workload's installer: no keys of Rider's.
    public const string InstallWorkloads = "app.dotnet.installWorkloads";
    public const string InstallAndroidDependencies = "app.android.install";

    // A Node package's dependencies installed by its own package manager, what the web languages' tools lack: no key of Rider's.
    public const string InstallNodePackages = "app.web.installPackages";

    // The edits a mobile project's heads need to build here, made to its project and Info.plist: no key of Rider's.
    public const string MakeMobileEdits = "app.mobile.makeEdits";

    // A Mac Catalyst head's Debug build kept whole of .NET's own assemblies, for Passenger's inspector and update handlers' hook: no key of Rider's.
    public const string KeepAssembliesWhole = "app.mobile.keepAssembliesWhole";

    // The Endpoints window over the folder's .http files, and Test of the request chosen there: no key of Rider's.
    public const string ShowEndpoints = "app.showEndpoints";
    public const string TestEndpoint = "app.endpoints.test";

    /// <summary>Requests for a web project's .http file from its app's OpenAPI document: no key of Rider's.</summary>
    public const string GenerateOpenApiRequests = "app.endpoints.openApiRequests";

    /// <summary>Names a web project's OpenAPI document where its code names none: no key of Rider's.</summary>
    public const string NameOpenApiDocument = "app.endpoints.openApiDocument";

    // The Requests window over the running web app's live requests and their database commands: no key of Rider's.
    public const string ShowRequests = "app.showRequests";
    public const string RequestsCommandConsole = "app.requests.commandConsole";

    // The Migrations window over the folder's EF Core contexts, its commands, and the fix of what keeps dotnet ef from
    // working that it shows first: no key of Rider's.
    public const string ShowMigrations = "app.showMigrations";
    // DB Deck: its connections, their explorer, a table's data and query consoles.
    public const string ShowDatabase = "app.showDatabase";
    public const string DatabaseRefresh = "app.database.refresh";
    public const string DatabaseConnect = "app.database.connect";
    public const string DatabaseAdd = "app.database.add";
    public const string DatabaseConnectionEdit = "app.database.connectionEdit";
    public const string DatabaseConnectionRename = "app.database.connectionRename";
    public const string DatabaseConnectionRemove = "app.database.connectionRemove";
    public const string DatabaseOpenTable = "app.database.openTable";
    public const string DatabaseCancel = "app.database.cancel";
    // An object's DDL: Show DDL on Go to Declaration's keys in DB Deck, as Rider's Jdbc.OpenEditor.DDL takes them
    // (KeysIn); its scripts into a console, no key of Rider's.
    public const string DatabaseShowDdl = "app.database.showDdl";
    public const string DatabaseScriptCreate = "app.database.scriptCreate";
    public const string DatabaseScriptAlter = "app.database.scriptAlter";
    public const string DatabaseScriptDrop = "app.database.scriptDrop";

    // A console's Run Statement, Rider's Console.Execute.Multiline: Ctrl+Enter, the Mac's Cmd+Enter, which Visual Studio's,
    // VS Code's and IntelliJ IDEA's keymaps give the editor's Start New Line Before, Start New Line and Split Line, so a SQL
    // file takes theirs (KeysIn).
    public const string DatabaseConsole = "app.database.console";
    public const string DatabaseNewConsole = "app.database.newConsole";
    public const string DatabaseRun = "app.database.run";
    // Stop Statement, Rider's Console.Jdbc.Cancel, on Stop's keys in a console running a statement (KeysIn).
    public const string DatabaseRunStop = "app.database.runStop";
    // A SQL file run whole: no key of Rider's. The console's connection's history: Rider's Console.History.Browse, Ctrl+Alt+E.
    public const string DatabaseRunFile = "app.database.runFile";
    public const string DatabaseHistory = "app.database.history";
    // A console's statement explained as a plan's tree: Rider's Console.Jdbc.ExplainPlan, no key of its own.
    public const string DatabaseExplain = "app.database.explain";
    // A console's transaction in manual commit: Rider's Console.Transaction.Commit, $default's Ctrl+Alt+Shift+Enter.
    public const string DatabaseCommit = "app.database.commit";
    public const string DatabaseRollback = "app.database.rollback";
    // A table's changes not yet written: Submit on Run Statement's keys, Add Row on Generate's, Delete Rows on Delete Line's
    // and Revert on Rollback's, as Rider's data grid takes them (KeysIn).
    public const string DatabaseSubmit = "app.database.submit";
    public const string DatabaseRevert = "app.database.revert";
    public const string DatabaseAddRow = "app.database.addRow";
    public const string DatabaseDeleteRows = "app.database.deleteRows";
    // A table's page read again, its first page, the one before or after it and its last, its rows counted, its read
    // stopped, and its filter applied or cleared, as its bar's buttons and its More menu run them: no key of Rider's for any.
    public const string DatabaseTableReadAgain = "app.database.tableReadAgain";
    public const string DatabaseTableFirstPage = "app.database.tableFirstPage";
    public const string DatabaseTablePreviousPage = "app.database.tablePreviousPage";
    public const string DatabaseTableNextPage = "app.database.tableNextPage";
    public const string DatabaseTableLastPage = "app.database.tableLastPage";
    public const string DatabaseTableCount = "app.database.tableCount";
    public const string DatabaseTableStop = "app.database.tableStop";
    public const string DatabaseTableFilter = "app.database.tableFilter";
    public const string DatabaseTableClearFilter = "app.database.tableClearFilter";
    // A Redis key's time to live set or taken away: no key of Rider's.
    public const string DatabaseExpire = "app.database.expire";
    // A connection's AWS profile signed in through IAM Identity Center: no key of Rider's.
    public const string DatabaseSignIn = "app.database.signIn";
    // Its sign-in, or a connection's Entra ID account's, forgotten as Passenger kept it: no key of Rider's.
    public const string DatabaseSignOut = "app.database.signOut";
    // A connection marked read-only or production: no key of Rider's.
    public const string DatabaseReadOnly = "app.database.readOnly";
    public const string DatabaseProduction = "app.database.production";
    // A table's or a result's rows written to a file, a file's read into a table, and a grid's chosen cells copied in a
    // format: no key of Rider's for any.
    public const string DatabaseExport = "app.database.export";
    public const string DatabaseImport = "app.database.import";
    // A schema's tables drawn as a diagram, and two schemas compared into a script: no key of Rider's for either.
    public const string DatabaseDiagram = "app.database.diagram";
    public const string DatabaseCompare = "app.database.compare";
    // The diagram shown copied as Mermaid's text, as Aspire's graph is: no key of Rider's.
    public const string DatabaseDiagramMermaid = "app.database.diagramMermaid";
    // The diagram shown read again from its schema, and its boxes laid out as they first were: no key of Rider's.
    public const string DatabaseDiagramReadAgain = "app.database.diagramReadAgain";
    public const string DatabaseDiagramLayOut = "app.database.diagramLayOut";
    public const string CopyAsCsv = "app.table.copyAsCsv";
    public const string CopyAsTsv = "app.table.copyAsTsv";
    public const string CopyAsJson = "app.table.copyAsJson";
    public const string CopyAsInserts = "app.table.copyAsInserts";
    public const string MigrationsRefresh = "app.migrations.refresh";
    public const string AddMigration = "app.migrations.add";
    public const string RemoveLastMigration = "app.migrations.removeLast";
    public const string UpdateDatabase = "app.migrations.update";
    public const string UpdateDatabaseTo = "app.migrations.updateTo";
    public const string ScriptMigrations = "app.migrations.script";
    public const string BundleMigrations = "app.migrations.bundle";
    public const string MigrationsFix = "app.migrations.fix";
    public const string MigrationsEnvironment = "app.migrations.environment";
    public const string MigrationsDatabase = "app.migrations.database";

    // The Containers window over the person's container engine and its actions on the row chosen there: no keys of Rider's,
    // whose Services window has none in its Visual Studio keymaps.
    public const string ShowContainers = "app.showContainers";
    public const string ContainersRefresh = "app.containers.refresh";
    public const string ContainerStart = "app.containers.start";
    public const string ContainerStop = "app.containers.stop";
    public const string ContainerRestart = "app.containers.restart";
    public const string ContainerPause = "app.containers.pause";
    public const string ContainerRemove = "app.containers.remove";
    public const string ContainerScale = "app.containers.scale";
    public const string ContainerPull = "app.containers.pull";
    public const string ContainerPrune = "app.containers.prune";
    public const string ContainerInspect = "app.containers.inspect";
    public const string ScoutBaseImages = "app.containers.scoutBaseImages";
    public const string ContainerShell = "app.containers.shell";

    // The Containers window's tabs, its log's Find, and its Telemetry's log trace and span logs, as Aspire's are.
    public const string ContainersLog = "app.containers.log";
    public const string ContainersStats = "app.containers.stats";
    public const string ContainersFiles = "app.containers.files";
    public const string ContainersDetails = "app.containers.details";
    public const string ContainersTelemetry = "app.containers.telemetry";
    public const string ContainersLogFind = "app.containers.logFind";
    public const string ContainersShowTrace = "app.containers.showTrace";
    public const string ContainersShowRelatedLogs = "app.containers.showRelatedLogs";

    // A .NET service of a run of services under way (a container run's, an AppHost's), chosen in the Containers or Aspire
    // window or by its gutter icon, the run left up: debugged from its start, attached to as it runs, let go by the debugger,
    // or profiled. No keys of Rider's. The ids each window had for them before they were one set still name them (Formerly).
    public const string ServiceDebug = "app.service.debug";
    public const string ServiceAttach = "app.service.attach";
    public const string ServiceRun = "app.service.runWithoutDebugger";
    public const string ServiceProfile = "app.service.profile";

    /// <summary>The ids actions had before, by the id each has now: a person's shortcuts kept under one (settings.json's
    /// <c>shortcuts</c>, read as the new id's) and an agent's <c>ide_action</c> naming one reach the action it is now.</summary>
    public static IReadOnlyDictionary<string, string> Formerly { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["app.containers.service.debug"] = ServiceDebug,
        ["app.containers.service.attach"] = ServiceAttach,
        ["app.containers.service.run"] = ServiceRun,
        ["app.containers.service.profile"] = ServiceProfile,
        ["app.aspire.debug"] = ServiceDebug,
        ["app.aspire.attach"] = ServiceAttach,
        ["app.aspire.runWithoutDebugger"] = ServiceRun,
        ["app.aspire.profile"] = ServiceProfile,
        ["app.open"] = OpenSolution,
        ["app.editor.markdownEditorOnly"] = EditorOnly,
        ["app.editor.markdownEditorAndPreview"] = EditorAndPreview,
        ["app.editor.markdownPreviewOnly"] = PreviewOnly,
    };

    /// <summary>An action's id now, for one it had before (<see cref="Formerly"/>), else the id itself.</summary>
    public static string Now(string id) => Formerly.GetValueOrDefault(id, id);

    // Avalonia's renderer debug overlays in an app Run, Debug or Profile launched (Avalonia's own names): no key of Rider's.
    public const string OverlayFps = "app.avalonia.overlay.Fps";
    public const string OverlayDirtyRects = "app.avalonia.overlay.DirtyRects";
    public const string OverlayLayoutTimeGraph = "app.avalonia.overlay.LayoutTimeGraph";
    public const string OverlayRenderTimeGraph = "app.avalonia.overlay.RenderTimeGraph";
    public const string Find = "app.find";
    public const string Replace = "app.replace";
    public const string FindNext = "app.findNext";
    public const string FindPrevious = "app.findPrevious";

    // Rider's FindWordAtCaret and FindPrevWordAtCaret, the word at the caret looked for again forward and back (Ctrl+F3 and
    // Ctrl+Shift+F3, Cmd on the Mac's Visual Studio keymap); ToggleFindInSelection, the find bar's In Selection (Ctrl+Alt+E
    // outside the Visual Studio keymaps); and IncrementalSearch, the find bar opened empty (Ctrl+I, Cmd+I, in them).
    public const string FindWordAtCaret = "app.findWordAtCaret";
    public const string FindPreviousWordAtCaret = "app.findPreviousWordAtCaret";
    public const string FindInSelection = "app.findInSelection";
    public const string IncrementalSearch = "app.incrementalSearch";
    public const string FocusExplorer = "app.focusExplorer";

    // The file shown chosen in the Explorer: Rider's LocateInSolutionView in its Visual Studio keymaps (its own descriptor's
    // Alt+Shift+L), SelectInProjectView in its VS Code keymaps (Ctrl+K, E; Cmd+K, E on macOS), no key in IntelliJ IDEA's.
    public const string SelectOpenedFile = "app.explorer.selectOpenedFile";

    // The Explorer switched between the solution's projects and the folder's files on disk: no key of Rider's.
    public const string SwitchExplorerView = "app.explorer.switchView";

    // The Explorer's own actions, on the row its menu opened on or the one chosen while it has the keys: NewFile, NewDir,
    // Class/Interface, the solution's own, Add Reference, Docker Support and Compose, Aspire Orchestration, NuGet, Manage
    // User Secrets (no keys of Rider's), Edit Project File, Unload and Reload Project, Compare Files (CompareTwoFiles, by
    // Duplicate's keys: KeysIn), Copy Path (CopyPaths), Reveal in Finder (RevealIn) and Open in Terminal. Rename and
    // Delete are Rename's and the editor's Delete, one action wherever they are pressed.
    public const string NewFile = "app.explorer.newFile";
    public const string NewFolder = "app.explorer.newFolder";
    public const string NewType = "app.explorer.newType";

    // New Item: dotnet new's item templates and Passenger's own, by Rider's New (NewElement) keys where Generate does not take
    // them (Visual Studio's keymaps; VS Code's give them all to Generate).
    public const string NewItem = "app.explorer.newItem";

    // A folder's .editorconfig, .gitignore and .gitattributes made, or opened where one is: no keys of Rider's.
    public const string NewEditorConfig = "app.explorer.newEditorConfig";
    public const string NewGitIgnore = "app.explorer.newGitIgnore";
    public const string NewGitAttributes = "app.explorer.newGitAttributes";
    public const string NewSolutionFolder = "app.explorer.newSolutionFolder";
    public const string AddExistingProject = "app.explorer.addExistingProject";
    public const string AddExistingItem = "app.explorer.addExistingItem";
    public const string AddReference = "app.explorer.addReference";
    public const string AddDockerSupport = "app.explorer.addDockerSupport";
    public const string UpgradeFramework = "app.explorer.upgradeFramework";
    public const string FormsAnywhere = "app.explorer.formsAnywhere";
    public const string AddDockerCompose = "app.explorer.addDockerCompose";
    public const string AddAspireOrchestration = "app.explorer.addAspireOrchestration";
    public const string ManageNuGet = "app.explorer.manageNuGet";
    public const string UpdatePackage = "app.explorer.updatePackage";
    public const string ShowInNuGet = "app.explorer.showInNuGet";
    public const string ManageNuGetForSolution = "app.explorer.manageNuGetForSolution";
    public const string ManageUserSecrets = "app.explorer.manageUserSecrets";
    public const string EditProjectFile = "app.explorer.editProjectFile";

    // Rider's keymaps give a project's Properties no keys.
    public const string ProjectProperties = "app.explorer.projectProperties";
    public const string EditSolutionFile = "app.explorer.editSolutionFile";
    public const string UnloadProject = "app.explorer.unloadProject";
    public const string ReloadProject = "app.explorer.reloadProject";
    public const string IncludeInProject = "app.explorer.includeInProject";
    public const string ExcludeFromProject = "app.explorer.excludeFromProject";
    public const string RunCustomTool = "app.explorer.runCustomTool";
    public const string CompareFiles = "app.explorer.compareFiles";
    public const string CopyPath = "app.explorer.copyPath";
    public const string RevealInFileManager = "app.explorer.reveal";
    public const string OpenInTerminal = "app.explorer.openInTerminal";

    // An HTML file opened in the person's browser (Rider's WebOpenInAction): its plugin's Alt+F2 for $default, which every
    // keymap takes from it, and Ctrl+Alt+F2 beside it in the Visual Studio keymap for Windows and Linux. Every keymap but
    // Visual Studio's gives Alt+F2 to Next Error in Solution too, which an HTML page takes it from (KeysIn).
    public const string OpenInBrowser = "app.explorer.openInBrowser";

    public const string Build = "app.build";
    public const string RebuildSolution = "app.build.rebuildSolution";
    public const string CleanSolution = "app.build.cleanSolution";
    public const string BuildSelected = "app.build.selected";
    public const string RebuildSelected = "app.build.rebuildSelected";
    public const string CleanSelected = "app.build.cleanSelected";

    // Publish of the chosen project to a folder through a profile, and again with the profile it last published with: no
    // keys of Rider's.
    public const string Publish = "app.build.publish";
    public const string PublishAgain = "app.build.publishAgain";
    public const string RunProgram = "app.run";
    public const string Debug = "app.debug";

    // Run of a Godot game from the scene open (or the scene a script open runs in): no key of Rider's.
    public const string RunCurrentScene = "app.run.currentScene";

    // One more copy of a Godot game run or debugged beside its copies running now: no key of Rider's.
    public const string RunAnotherCopy = "app.run.anotherCopy";
    public const string DebugAnotherCopy = "app.debug.anotherCopy";

    // Run, Debug or Profile again in a tab of the Terminal window, of a program whose output in the Run or Debug window said
    // it needs a terminal: no keys of Rider's.
    public const string RunInTerminal = "app.run.inTerminal";
    public const string DebugInTerminal = "app.debug.inTerminal";
    public const string ProfileInTerminal = "app.profile.inTerminal";

    // Run, Debug and Profile of the program at hand (a gutter icon's, an Explorer row's, the open file's): Rider's RunClass
    // and DebugClass, Ctrl+Alt+F5 in its Visual Studio keymaps and Ctrl+Shift+D on the Mac, the tests' where its other
    // keymaps give the tests the same keys; Profile Here has none.
    public const string RunHere = "app.run.here";
    public const string DebugHere = "app.debug.here";
    public const string ProfileHere = "app.profile.here";
    public const string Stop = "app.stop";
    public const string StopAll = "app.stopAll";
    // What the status bar says is under way that is no program and no build, ended by the bar's own Stop: no key of Rider's.
    public const string StopWork = "app.stopWork";
    public const string Rerun = "app.rerun";
    // The Run window's own Rerun and Stop, of the program it shows (the part whose tab is chosen, else its console's), as its
    // console's buttons run them, beside Rerun and Stop of every run: no keys of Rider's.
    public const string RunWindowRerun = "app.runWindow.rerun";
    public const string RunWindowStop = "app.runWindow.stop";
    // The Debug window's, of the program whose tab it shows. Rerun's and Stop's keys run a window's own while it has them (KeysIn).
    public const string DebugWindowRerun = "app.debugWindow.rerun";
    public const string DebugWindowStop = "app.debugWindow.stop";
    public const string EditConfigurations = "app.editConfigurations";

    // Rider's RunAnything (Ctrl tapped twice in every keymap), ChooseRunConfiguration and ChooseDebugConfiguration, bound as
    // its keymaps bind them (RiderKeys): a run configuration or a command line run from one popup, and a configuration
    // chosen and run, or debugged, from another.
    public const string RunAnything = "app.runAnything";
    public const string ChooseRunConfiguration = "app.chooseRunConfiguration";
    public const string ChooseDebugConfiguration = "app.chooseDebugConfiguration";

    // Where the log, span or metric chosen in the Run or Debug window's Telemetry is written.
    public const string GoToTelemetrySource = "app.telemetry.goToSource";
    public const string FindTelemetrySites = "app.telemetry.findSites";
    public const string CaptureTelemetry = "app.telemetry.capture";

    // Where the chosen configuration's app runs (a device, an emulator or a simulator), the widget beside the configuration's.
    public const string ChooseRunTarget = "app.chooseRunTarget";

    // The build configuration and platform every build takes, the widget before the run configuration's: no keys of Rider's.
    public const string ChooseBuildConfiguration = "app.chooseBuildConfiguration";

    // One of the folder's own run configurations saved as a launch profile of its project: no keys of Rider's.
    public const string SaveAsLaunchProfile = "app.saveAsLaunchProfile";
    public const string ShowBuild = "app.showBuild";
    public const string ShowRun = "app.showRun";
    public const string ShowAspire = "app.showAspire";

    // The Hierarchy and Local History windows, by Rider's ActivateHierarchyToolWindow, which has no keys, and none of Rider's.
    public const string ShowHierarchyWindow = "app.showHierarchy";
    public const string ShowLocalHistoryWindow = "app.showLocalHistory";
    public const string AspireRefresh = "app.aspire.refresh";
    public const string AspireDiscover = "app.aspire.discover";
    public const string AspireCommand = "app.aspire.command";
    public const string AspireLogFind = "app.aspire.logFind";
    public const string AspireShowTrace = "app.aspire.showTrace";
    public const string AspireShowRelatedLogs = "app.aspire.showRelatedLogs";
    public const string AspireResources = "app.aspire.resources";
    public const string AspireConsole = "app.aspire.console";
    public const string AspireTelemetry = "app.aspire.telemetry";
    public const string AspireStats = "app.aspire.stats";
    public const string AspireGraph = "app.aspire.graph";
    public const string AspireGraphMermaid = "app.aspire.graphMermaid";
    public const string AspireLogs = "app.aspire.logs";
    public const string AspireTraces = "app.aspire.traces";
    public const string AspireAppHostConsole = "app.aspire.appHostConsole";
    // The AppHost whose log the Aspire window shows stopped, as its log's Stop does: no key of Rider's.
    public const string AspireStopAppHost = "app.aspire.stopAppHost";
    public const string AspireOpenLink = "app.aspire.openLink";
    public const string AspireDashboard = "app.aspire.dashboard";
    public const string AspireSource = "app.aspire.source";
    public const string AspireContainer = "app.aspire.container";
    public const string ShowProblems = "app.showProblems";
    public const string ShowFind = "app.showFind";
    public const string ToggleSolutionAnalysis = "app.toggleSolutionAnalysis";

    // Passenger's own: the team files an earlier Passenger kept at a folder's top, which Git tracks, moved into its .passenger; no keys.
    public const string MoveTeamFilesIn = "app.moveTeamFilesIn";

    // Problems' Refresh: the disk looked at again, projects whose packages or references changed loaded again, the solution
    // analyzed anew. No keys of Rider's.
    public const string RefreshProblems = "app.problems.refresh";

    // The C# language server started again in place of the one running, or of one left stopped for ending too often: no
    // key of Rider's.
    public const string RestartCSharpServer = "app.restartCSharpServer";
    public const string ShowDebug = "app.showDebug";
    public const string ShowCodeMetrics = "app.showCodeMetrics";
    public const string ShowCodeQuality = "app.showCodeQuality";
    public const string HideToolWindow = "app.hideToolWindow";
    public const string CloseToolWindow = "app.closeToolWindow";
    public const string DockToolWindow = "app.dockToolWindow";
    public const string Back = "app.back";
    public const string Forward = "app.forward";

    // Code actions, on the active editor.
    public const string Complete = "app.code.complete";
    public const string QuickFix = "app.code.quickFix";
    public const string Rename = "app.code.rename";
    public const string GoToDeclaration = "app.code.goToDeclaration";
    public const string GoToImplementation = "app.code.goToImplementation";

    // From a call to the interceptor a source generator writes in its place; Rider binds no key to it.
    public const string GoToInterceptor = "app.code.goToInterceptor";

    // Rider's GotoTypeDeclaration, and GotoSuperMethod and GotoImplementation, which it names Base Symbols and Derived
    // Symbols; its Go to Implementation is ReSharperGotoImplementation.
    public const string GoToTypeDeclaration = "app.code.goToTypeDeclaration";
    public const string BaseSymbols = "app.code.baseSymbols";
    public const string DerivedSymbols = "app.code.derivedSymbols";

    public const string FindUsages = "app.code.findUsages";

    // Rider's ShowUsages, its popup at the caret: Shift+Alt+F12 in its Visual Studio keymaps, Shift+F12 in VS Code's, $default's
    // Ctrl+Alt+F7 (Cmd+Alt+F7 on the Mac); none of them gives it a gesture.
    public const string ShowUsages = "app.code.showUsages";
    public const string HighlightUsages = "app.code.highlightUsages";
    public const string Reformat = "app.code.reformat";
    public const string CodeCleanup = "app.code.cleanup";

    // Passenger's own, for a GDScript: the style guide's Code order, kept out of Reformat Code; no keymap gives it keys.
    public const string OrderScriptParts = "app.code.orderScriptParts";

    // Reqnroll's Find Unused Step Definitions, which its Visual Studio extension gives no keys either.
    public const string FindUnusedStepDefinitions = "app.code.findUnusedStepDefinitions";

    // The Step Library window over the folder's step definitions, and Insert Step into Feature of the one chosen there: no
    // keys of Rider's.
    public const string ShowStepLibrary = "app.showStepLibrary";
    public const string InsertStep = "app.steps.insert";

    // Rider's ReformatWithPrettierAction (its Visual Studio keymaps give its keys to VcsShowPrevChangeMarker) and
    // Javascript.Linters.EsLint.Fix, which it names Fix ESLint Problems; both in the editor's menu.
    public const string ReformatWithPrettier = "app.code.reformatWithPrettier";
    public const string FixEslintProblems = "app.code.fixEslintProblems";
    public const string RefactorThis = "app.code.refactorThis";
    public const string Generate = "app.code.generate";
    public const string ExtractMethod = "app.code.extractMethod";
    public const string IntroduceVariable = "app.code.introduceVariable";
    public const string Inline = "app.code.inline";
    public const string ParameterInfo = "app.code.parameterInfo";

    // Rider's MethodOverloadSwitchDown and MethodOverloadSwitchUp: Parameter Info's next and previous overload, on the keys
    // the editor's own action has there (KeysIn).
    public const string NextOverload = "app.code.nextOverload";
    public const string PreviousOverload = "app.code.previousOverload";

    // The completion list's filters by the kind of member, which no keymap of Rider's has: each on Alt and its badge's
    // letter, taken only while the list shows them (InEditor), the key typing as before anywhere else.
    public const string CompletionProperties = "app.code.completion.properties";
    public const string CompletionMethods = "app.code.completion.methods";
    public const string CompletionExtensionMethods = "app.code.completion.extensionMethods";
    public const string CompletionFields = "app.code.completion.fields";
    public const string CompletionEvents = "app.code.completion.events";
    public const string CompletionAttachedProperties = "app.code.completion.attachedProperties";

    // Rider's SurroundWith (its Visual Studio keymaps clear its own keys and give theirs to SurroundWithLiveTemplate, which
    // it is here), EditorCompleteStatement, OptimizeImports (named Optimize Imports in C# too; its id says usings, which
    // Find Action reads), SafeDelete, IntroduceField, IntroduceParameter and RiderBackendAction-EncapsulateField.
    public const string SurroundWith = "app.code.surroundWith";
    public const string CompleteStatement = "app.code.completeStatement";
    public const string OptimizeUsings = "app.code.optimizeUsings";
    public const string SafeDelete = "app.code.safeDelete";
    public const string IntroduceField = "app.code.introduceField";
    public const string IntroduceParameter = "app.code.introduceParameter";
    public const string EncapsulateField = "app.code.encapsulateField";

    // Rider's ChangeSignature, ExtractInterface, Move, MembersPullUp and MemberPushDown, the refactorings that ask
    // their options in a dialog.
    public const string ChangeSignature = "app.code.changeSignature";
    public const string ExtractInterface = "app.code.extractInterface";
    public const string Move = "app.code.move";
    public const string PullMembersUp = "app.code.pullMembersUp";
    public const string PushMembersDown = "app.code.pushMembersDown";

    // Rider's XAML refactorings (XamlExtractResource, XamlExtractStyle), which its keymaps give no keys.
    public const string ExtractResource = "app.code.extractResource";
    public const string ExtractStyle = "app.code.extractStyle";
    public const string QuickDocumentation = "app.code.quickDocumentation";

    // Rider's ContextHelp (F1, Cmd+Shift+F1 in Mac OS X 10.5+ and VSCode OSX, none in VSCode) with ExternalJavaDoc's
    // Shift+F1 (and Cmd+F1 in Visual Studio OSX): the caret's symbol's page in its documentation.
    public const string ContextHelp = "app.contextHelp";
    public const string NextError = "app.code.nextError";
    public const string PreviousError = "app.code.previousError";

    // Rider's ReSharperGotoNextErrorInSolution and ReSharperGotoPrevErrorInSolution: Problems' solution errors stepped
    // through in its Solution tab's order. Alt+F2 in $default's, which Open in Browser takes in an HTML file (KeysIn).
    public const string NextErrorInSolution = "app.code.nextErrorInSolution";
    public const string PreviousErrorInSolution = "app.code.previousErrorInSolution";

    // Rider's NextOccurence and PreviousOccurence: the Find window's usages or matches stepped through from any window, in
    // the order its rows list them. Ctrl+Alt+Down and Up (Cmd+Alt on the Mac), with F8 and Shift+F8 in Visual Studio's;
    // none in VS Code's.
    public const string NextOccurrence = "app.find.nextOccurrence";
    public const string PreviousOccurrence = "app.find.previousOccurrence";

    // Rider's InspectThis: what the caret's symbol's value comes from and goes to, its callers and callees, its base and
    // derived types, offered at the caret and shown in the Hierarchy window.
    public const string InspectThis = "app.hierarchy.inspectThis";

    // Rider's RunInspection: one analyzer rule chosen by name and run over the solution, whatever its severity, its places
    // listed in Problems.
    public const string RunInspectionByName = "app.code.runInspectionByName";
    public const string FocusEditor = "app.focusEditor";

    // The keys to the window's next and previous region (the toolbar, each tool window shown, the editor, the status bar),
    // which no keymap of Rider's has an action for: Ctrl+Alt+` (Ctrl+Cmd+` on the Mac), Shift for back, in every keymap.
    public const string NextRegion = "app.nextRegion";
    public const string PreviousRegion = "app.previousRegion";

    // What the thing at hand says, as plain text to read (a card, the caret's problems, the terminal's last command, a
    // diff's changes, a test's result, the last message), which no keymap of Rider's has an action for: Ctrl+Alt+R
    // (Ctrl+Cmd+R on the Mac) in every keymap.
    public const string ReadAsText = "app.readAsText";

    // The debugger's, on the active editor and the session.
    public const string ToggleBreakpoint = "app.debug.toggleBreakpoint";

    // Rider's ToggleTemporaryLineBreakpoint, which every keymap takes from $default's Ctrl+Alt+Shift+F8 or Mac OS X 10.5+'s
    // Cmd+Alt+Shift+F8 and Cmd+Alt+Shift+\.
    public const string ToggleTemporaryBreakpoint = "app.debug.toggleTemporaryBreakpoint";

    // A method breakpoint on the method at the caret, which Rider's keymaps give no keys.
    public const string ToggleMethodBreakpoint = "app.debug.toggleMethodBreakpoint";

    // A snapshot point on the caret's line, capturing each hit as the program goes on, which Rider's keymaps give no keys.
    public const string ToggleSnapshotPoint = "app.debug.toggleSnapshotPoint";
    public const string ToggleBreakpointEnabled = "app.debug.toggleBreakpointEnabled";

    // Step back debugging, which Rider's keymaps give no keys: the programs debugged record their calls, and a stop steps
    // back and forward through them one step at a time on the shown method's own lines. Brackets mean time in every keymap:
    // Ctrl+Cmd's on the Mac (Option's type there), Alt's elsewhere.
    public const string RestartToRecord = "app.debug.restartToRecord";
    // At a stop on an exception, the moment it was thrown and the call it was thrown in, which its offer steps back to.
    public const string StepBackToThrow = "app.debug.stepBackToThrow";
    public const string StepBackToThrowingCall = "app.debug.stepBackToThrowingCall";
    public const string StepBack = "app.debug.stepBack";
    public const string StepForward = "app.debug.stepForward";
    public const string ShowLiveStop = "app.debug.showLiveStop";
    // Back to where the chosen row's value, or the expression at the caret, last changed.
    public const string WhenChanged = "app.debug.whenDidThisChange";
    public const string MuteBreakpoints = "app.debug.muteBreakpoints";

    // Just My Code on or off, the setting's, from the Debug window or Find Action, which Rider's keymaps give no keys.
    public const string JustMyCode = "app.debug.justMyCode";
    public const string Resume = "app.debug.resume";
    public const string Pause = "app.debug.pause";
    public const string StepOver = "app.debug.stepOver";
    public const string StepInto = "app.debug.stepInto";
    public const string SmartStepInto = "app.debug.smartStepInto";
    public const string StepOut = "app.debug.stepOut";
    public const string RunToCursor = "app.debug.runToCursor";
    public const string SetNextStatement = "app.debug.setNextStatement";
    public const string ExtendSelection = "app.editor.extendSelection";
    public const string CallHierarchy = "app.hierarchy.calls";
    public const string TypeHierarchy = "app.hierarchy.types";
    public const string ShrinkSelection = "app.editor.shrinkSelection";

    // Moves by the code's structure (MainWindow.Structure), bound as Rider's keymaps bind them (RiderKeys): its MethodUp
    // and MethodDown, GotoNext/PrevElementUnderCaretUsage, ReSharperGoto/SelectContainingDeclaration, EditorCodeBlockStart
    // and End with their WithSelection, and GotoCustomRegion.
    public const string MethodUp = "app.editor.methodUp";
    public const string MethodDown = "app.editor.methodDown";
    public const string NextUsage = "app.editor.nextUsage";
    public const string PreviousUsage = "app.editor.previousUsage";
    public const string GoToContainingDeclaration = "app.editor.goToContainingDeclaration";
    public const string SelectContainingDeclaration = "app.editor.selectContainingDeclaration";
    public const string CodeBlockStart = "app.editor.codeBlockStart";
    public const string CodeBlockEnd = "app.editor.codeBlockEnd";
    public const string CodeBlockStartWithSelection = "app.editor.codeBlockStartWithSelection";
    public const string CodeBlockEndWithSelection = "app.editor.codeBlockEndWithSelection";
    public const string GoToRegion = "app.goToRegion";

    // Peeks at the caret, bound as Rider's keymaps bind them (RiderKeys): its QuickImplementations, ShowErrorDescription,
    // ExpressionTypeInfo and ShowFilePath.
    public const string QuickImplementations = "app.code.quickImplementations";
    public const string ErrorDescription = "app.code.errorDescription";
    public const string ExpressionTypeInfo = "app.code.expressionTypeInfo";
    public const string ShowFilePath = "app.showFilePath";

    // Folds of the person's own (OpenDocument.FoldOwn), bound as Rider's keymaps bind them (RiderKeys): its
    // CollapseSelection and CollapseBlock.
    public const string CollapseSelection = "app.editor.collapseSelection";
    public const string CollapseBlock = "app.editor.collapseBlock";

    // Rider's PasteMultiple (Paste from History), CopyReference and SmartTypeCompletion, bound as its keymaps bind them
    // (RiderKeys): a text copied before pasted, what the caret stands on named, and completion of what fits the type there.
    public const string PasteFromHistory = "app.editor.pasteFromHistory";
    public const string CopyReference = "app.copyReference";
    public const string SmartTypeCompletion = "app.code.smartTypeCompletion";

    // Copy Path with Line, Passenger's own and keyless: a file's path and the caret's line or the selection's lines, what
    // stands at the caret aside, in the editor, a diff's side and a merge's result.
    public const string CopyPathWithLine = "app.copyPathWithLine";

    // Rider's Git.CreateNewBranch, Git.Commit.And.Push.Executor and Vcs.QuickListPopupAction, bound as its keymaps bind them
    // (RiderKeys): a branch made from the head, a commit pushed as it is made, and the Git menu's actions in a popup.
    public const string NewBranch = "app.vcs.newBranch";
    public const string CommitAndPush = "app.vcs.commitAndPush";
    public const string VcsOperations = "app.vcs.operations";

    // Rider's ForceStepInto, ForceStepOver and ForceRunToCursor (past Just My Code and every breakpoint on the way),
    // RiderRemoveAllLineBreakpoints, OpenExceptionSettings and CancelBuildAction, bound as its keymaps bind them (RiderKeys).
    public const string ForceStepInto = "app.debug.forceStepInto";
    public const string ForceStepOver = "app.debug.forceStepOver";
    public const string ForceRunToCursor = "app.debug.forceRunToCursor";
    public const string RemoveAllBreakpoints = "app.debug.removeAllBreakpoints";
    public const string ExceptionSettings = "app.debug.exceptionSettings";
    public const string CancelBuild = "app.build.cancel";
    // The Build window's Rerun: its last build, rebuild, clean or publish again, of what it built: no key of Rider's.
    public const string RerunBuild = "app.build.rerun";
    public const string ShowExecutionPoint = "app.debug.showExecutionPoint";

    // Rider's MoveStatementUp and MoveStatementDown, MoveElementLeft and MoveElementRight, Unwrap and AutoIndentLines, bound
    // as its keymaps bind them (RiderKeys): edits by the code's structure, each one step of Undo.
    public const string MoveStatementUp = "app.editor.moveStatementUp";
    public const string MoveStatementDown = "app.editor.moveStatementDown";
    public const string MoveElementLeft = "app.editor.moveElementLeft";
    public const string MoveElementRight = "app.editor.moveElementRight";
    public const string Unwrap = "app.editor.unwrap";
    public const string AutoIndentLines = "app.editor.autoIndentLines";

    // Rider's XDebugger.AttachToProcess and RiderReattach, on its Visual Studio keymaps' Ctrl+Alt+P (Cmd+Alt+P) and
    // Alt+Shift+P, and RiderDetachDebuggerAction, after Stop, which no keymap gives keys.
    public const string AttachToProcess = "app.debug.attachToProcess";
    public const string ReattachToProcess = "app.debug.reattachToProcess";
    public const string Detach = "app.debug.detach";

    // Rider's RiderDebuggerApplyEncChagnes, "Apply Hot Reload Changes", on Alt+F10 in both its Visual Studio keymaps.
    public const string ApplyHotReloadChanges = "app.debug.applyHotReloadChanges";
    public const string Evaluate = "app.debug.evaluate";
    public const string AddToWatches = "app.debug.addToWatches";

    // Rider's QuickEvaluateExpression: $default's Ctrl+Alt+F8 (Cmd+Alt+F8 on the Mac) and Alt-click, which its Visual Studio
    // keymaps take from it; VS Code's give the keys alone, their Alt-click adding a caret.
    public const string QuickEvaluate = "app.debug.quickEvaluate";

    // The expression at the caret pinned after its line, its value read again at each stop, the pins listed and all taken away,
    // which Rider's keymaps give no keys.
    public const string PinToLine = "app.debug.pinToLine";
    public const string GoToPin = "app.debug.goToPin";
    public const string UnpinAll = "app.debug.unpinAll";
    public const string ShowContextMenu = "app.contextMenu";

    // Unit tests, run where the caret or the Unit Tests window's selection is.
    public const string RunTests = "app.tests.run";
    public const string DebugTests = "app.tests.debug";
    public const string RunAllTests = "app.tests.runAll";
    public const string RunTestsUntilFailure = "app.tests.runUntilFailure";
    public const string RerunTests = "app.tests.rerun";
    public const string RerunFailedTests = "app.tests.rerunFailed";
    public const string StopTests = "app.tests.stop";
    public const string ShowTests = "app.showTests";

    // Test sessions, the tests' quick list and Go to Test, as Rider's keymaps bind them (RiderKeys): its New Session, Append to
    // Session and Run Current Session (Ctrl+U, N, A and Y in its Visual Studio keymaps, Ctrl+;'s in the others), Unit Test
    // Explorer and Session (Ctrl+Alt+U and T in its Visual Studio keymaps), Unit Test Quick List (Alt+Shift+U), and Go to Test
    // with Go to Linked Types (Ctrl+Shift+T in $default's, Ctrl+U, G in its Visual Studio keymaps).
    public const string NewTestSession = "app.tests.newSession";
    public const string AppendToTestSession = "app.tests.appendToSession";
    public const string RunTestSession = "app.tests.runSession";
    public const string ShowAllTests = "app.tests.showAll";
    public const string ShowTestSession = "app.tests.showSession";
    public const string RenameTestSession = "app.tests.renameSession";
    public const string TestsQuickList = "app.tests.quickList";
    public const string GoToTest = "app.goToTest";

    // Coverage, measured by a run of tests: Rider's Cover All Tests from Solution (its dotCover descriptor's keys, Ctrl+U, K in
    // its Visual Studio keymaps and Ctrl+;, K in IntelliJ's, which VS Code's take from their parents); the rest have none.
    public const string CoverTests = "app.tests.cover";
    public const string CoverAllTests = "app.tests.coverAll";
    public const string ClearCoverage = "app.tests.clearCoverage";
    public const string ExportCoverage = "app.tests.exportCoverage";
    public const string ShowCoverage = "app.showCoverage";

    // The Modules window and the Debug window's Memory and Snapshots tabs and its Timeline, which Rider's keymaps give no keys.
    public const string ShowModules = "app.showModules";
    public const string ShowDebugMemory = "app.showDebugMemory";
    public const string ShowDebugSnapshots = "app.showDebugSnapshots";
    public const string ShowDebugTimeline = "app.showDebugTimeline";
    // Mark Object on Variables' chosen row: Rider's Debugger.MarkObject, which takes Toggle Bookmark's keys there (KeysIn).
    public const string MarkObject = "app.debug.markObject";
    public const string ShowIlViewer = "app.showIlViewer";

    // Code clones, which Rider's keymaps give no keys: found across the solution or for the selection, two compared side by
    // side, and a group made to share one method.
    public const string FindClones = "app.code.findClones";
    public const string FindClonesOfSelection = "app.code.findClonesOfSelection";
    public const string CompareClones = "app.clones.compare";
    public const string ExtractClones = "app.clones.extractMethod";

    // Test doubles, which Rider's keymaps give no keys: a fake of the type at the caret written into a test project, and a
    // call's missing arguments filled with the doubles of the mocking library its project references.
    public const string CreateFake = "app.code.createFake";
    public const string FillArgumentsWithDoubles = "app.code.fillArgumentsWithDoubles";

    // The Dependency Map at the caret, the Explorer's row or the solution, which Rider's keymaps give no keys.
    public const string ShowDependencyMap = "app.showDependencyMap";
    // Every level the Dependency Map shows read again from the code: no key of Rider's.
    public const string DependencyMapReadAgain = "app.dependencyMap.readAgain";
    // The map or class diagram shown copied as Mermaid's text, as Aspire's graph and a schema's diagram are: no key of Rider's.
    public const string DependencyMapMermaid = "app.dependencyMap.mermaid";
    // A class diagram in the Dependency Map: the type at the caret, the Explorer's file or the map's node shown in one (a
    // .cd file opened as one), its chosen type's bases, derived types and held types added, it removed, the diagram saved
    // as a .cd, its .cd's text opened in the editor, and closed: no keys of Rider's.
    public const string ShowInClassDiagram = "app.showInClassDiagram";
    public const string DiagramAddBases = "app.dependencyMap.diagramAddBases";
    public const string DiagramAddDerived = "app.dependencyMap.diagramAddDerived";
    public const string DiagramAddHeld = "app.dependencyMap.diagramAddHeld";
    public const string DiagramRemove = "app.dependencyMap.diagramRemove";
    public const string DiagramSaveAs = "app.dependencyMap.diagramSaveAs";
    public const string DiagramText = "app.dependencyMap.diagramText";
    public const string DiagramClose = "app.dependencyMap.diagramClose";
    public const string CalculateCodeMetrics = "app.code.calculateCodeMetrics";
    public const string ShowStructure = "app.showStructure";
    public const string ShowSyntaxTree = "app.showSyntaxTree";

    // Continuous testing, turned on and off for the folder's repository, and the tests its map runs the caret's line with.
    public const string ContinuousTesting = "app.tests.continuous";
    public const string TestsAtLine = "app.tests.atLine";

    // Editor splits: Rider's, from the tab's menu (no keys in its Visual Studio keymaps).
    public const string SplitRight = "app.editor.splitRight";
    public const string SplitDown = "app.editor.splitDown";
    public const string MoveToOppositeGroup = "app.editor.moveToOppositeGroup";

    // Rider's Open Tab in New Window (EditSourceInNewWindow): Shift+F4 in both of its Visual Studio keymaps, from their parents.
    public const string OpenInNewWindow = "app.editor.openInNewWindow";

    // Rider's Window > Editor Tabs (ReopenClosedTab, PinActiveEditorTab, CloseAllEditorsButActive, CloseAllEditors,
    // CloseAllUnpinnedEditors, CloseAllToTheLeft and -Right, Unsplit, UnsplitAll): no keys in its Visual Studio keymaps
    // or their parents.
    public const string ReopenClosedTab = "app.editor.reopenClosedTab";
    public const string PinTab = "app.editor.pinTab";
    public const string CloseOtherTabs = "app.editor.closeOthers";
    public const string CloseAllTabs = "app.editor.closeAll";
    public const string CloseUnpinned = "app.editor.closeUnpinned";
    public const string CloseTabsLeft = "app.editor.closeLeft";
    public const string CloseTabsRight = "app.editor.closeRight";
    public const string Unsplit = "app.editor.unsplit";
    public const string UnsplitAll = "app.editor.unsplitAll";

    // Rider's View > Active Editor: Soft-Wrap (EditorToggleUseSoftWraps) and Show Whitespaces (EditorToggleShowWhitespaces)
    // on its Visual Studio keymaps' Ctrl+E, W and Ctrl+R, W chords (Cmd on macOS), and Increase, Decrease and Reset Font
    // Size, every editor's (EditorIncreaseFontSizeGlobal and Decrease's, with the VS Code keymaps' EditorIncreaseFontSize).
    public const string SoftWrap = "app.editor.softWrap";
    public const string ShowWhitespaces = "app.editor.showWhitespaces";
    public const string IncreaseFontSize = "app.editor.increaseFontSize";
    public const string DecreaseFontSize = "app.editor.decreaseFontSize";
    public const string ResetFontSize = "app.editor.resetFontSize";

    // The XAML previewer beside the editor, under View: no action of Rider's keymaps; a XAML file shown takes the Markdown
    // preview's keys for it (KeysIn).
    public const string XamlPreview = "app.editor.xamlPreview";

    /// <summary>The XAML file's project built for what its preview draws alone: no key of Rider's.</summary>
    public const string BuildForPreview = "app.editor.buildForPreview";

    /// <summary>The previewed page given design-time data for its bindings: no key of Rider's.</summary>
    public const string AddDesignData = "app.editor.addDesignData";

    // A Markdown file's preview beside its editor, under View and on the editor's tab strip: the Visual Studio keymaps and
    // their parents give IntelliJ's Editor and Preview layout (TextEditorWithPreview.Layout.EditorAndPreview) no keys; its
    // VSCode keymaps give it Ctrl+K, V (Cmd+K, V on macOS).
    public const string MarkdownPreview = "app.editor.markdownPreview";

    // The layouts of a file with a preview (a Markdown, SVG, HTML or previewed XAML file), on its tab strip: IntelliJ's
    // TextEditorWithPreview.Layout actions. Only the VSCode keymaps give any keys, Preview Only's Ctrl+Shift+V (Cmd+Shift+V
    // on macOS); Editor and Preview's are the Markdown toggle's above, which each other kind's toggle takes for its own
    // files (KeysIn). The ids they had while they were a Markdown file's alone still name them (Formerly).
    public const string EditorOnly = "app.editor.editorOnly";
    public const string EditorAndPreview = "app.editor.editorAndPreview";
    public const string PreviewOnly = "app.editor.previewOnly";

    // A Windows Forms form's layouts, on its file's tab strip, View Designer under View too: Rider's OpenWinFormsCodeAction
    // and OpenWinFormsDesignerAction, F7 and Shift+F7 in its Visual Studio and Visual Studio OSX keymaps, where Shift+F7 is
    // Smart Step Into's too: a form's file shown takes it while the debugger has not stopped (KeysIn). Code and Design has
    // no key.
    public const string FormCodeOnly = "app.editor.formCodeOnly";
    public const string FormCodeAndDesign = "app.editor.formCodeAndDesign";
    public const string FormDesignOnly = "app.editor.formDesignOnly";

    // A form's design: its chosen components deleted (the Delete key's while the design has the keys), brought to the front
    // of what holds them or sent to its back, an item moved up or down its list, the Toolbox of what can be added to it, and the
    // Properties of what is chosen in it. No keymap of Rider's gives any but Delete keys.
    public const string FormDelete = "app.design.delete";
    public const string FormBringToFront = "app.design.bringToFront";
    public const string FormSendToBack = "app.design.sendToBack";
    public const string FormMoveUp = "app.design.moveUp";
    public const string FormMoveDown = "app.design.moveDown";

    // Several controls chosen in a design lined up, made alike or spaced out by the one chosen last. No keymap of Rider's has them.
    public const string FormAlignLefts = "app.design.alignLefts";
    public const string FormAlignCenters = "app.design.alignCenters";
    public const string FormAlignRights = "app.design.alignRights";
    public const string FormAlignTops = "app.design.alignTops";
    public const string FormAlignMiddles = "app.design.alignMiddles";
    public const string FormAlignBottoms = "app.design.alignBottoms";
    public const string FormSameWidth = "app.design.sameWidth";
    public const string FormSameHeight = "app.design.sameHeight";
    public const string FormSameSize = "app.design.sameSize";
    public const string FormSpaceAcross = "app.design.spaceAcross";
    public const string FormSpaceDown = "app.design.spaceDown";

    // The order the Tab key goes through a design's controls, shown on them and given by pressing them in turn.
    public const string FormTabOrder = "app.design.tabOrder";
    public const string ShowToolbox = "app.showToolbox";
    public const string ShowProperties = "app.showProperties";

    // An SVG file's picture beside its editor, under View: an SVG shown takes the Markdown preview's keys for it (KeysIn).
    public const string SvgPreview = "app.editor.svgPreview";

    // An HTML file's page beside its editor, under View: an HTML file shown takes the Markdown preview's keys for it (KeysIn).
    public const string HtmlPreview = "app.editor.htmlPreview";

    // Rider's Close Solution (CloseProject) and Restore Default Layout (RiderRestoreDefaultLayout, in Window > Layout
    // Settings): no keys there either; both Visual Studio keymaps take IntelliJ's Shift+F12 off its layout action.
    public const string CloseSolution = "app.closeSolution";

    // Rider's Manage Recent Projects shows its own dialog; the title bar's list is Passenger's.
    public const string SwitchSolution = "app.switchSolution";
    public const string RestoreDefaultLayout = "app.window.restoreDefaultLayout";

    // The terminal: a shell per tab in the open folder, and its New Session: no key of Rider's outside its terminal.
    public const string ShowTerminal = "app.showTerminal";
    public const string NewTerminalSession = "app.terminal.newSession";
    public const string RenameTerminalTab = "app.terminal.renameTab";

    // Rider's Clear All of a console, its terminal's Clear Buffer: no keys in its keymaps (the terminal's own Cmd+K on the Mac).
    public const string ClearConsole = "app.console.clear";

    // The tool windows' frame, and a tree's Expand All and Collapse All in its header: no keys of Rider's there.
    public const string MaximizeToolWindow = "app.window.maximize";
    public const string HideAllToolWindows = "app.window.hideAll";
    public const string MoreToolWindows = "app.window.more";

    // Rider's HideSideWindows, the left and right tool windows hidden and brought back: Ctrl+B (Cmd+B on the Mac) in its VS
    // Code keymaps alone. Its JumpToLastWindow, the tool window that last had the keys given them again: Ctrl+Alt+Backspace
    // and Alt+Shift+F6 in its Visual Studio keymap, Alt+Shift+F6 in its macOS one, F12 in IntelliJ IDEA's, none in VS
    // Code's. Its CloseActiveTab, the open tab of the tool window with the keys closed: Ctrl+Shift+F4 in every keymap but VS
    // Code's macOS one.
    public const string HideSideWindows = "app.window.hideSides";
    public const string LastToolWindow = "app.window.last";
    public const string CloseToolTab = "app.window.closeTab";

    // Rider's ZoomInIdeAction, ZoomOutIdeAction and ResetIdeScaleAction, the whole window's scale stepped through Settings'
    // Display scale: Alt+Shift+=, - and 0 in IntelliJ IDEA's and VS Code's keymaps, Ctrl+Alt on the Mac; its Visual
    // Studio keymap gives Reset alone its keys, as Alt+Shift+= and - are Extend and Shrink Selection's there. Its
    // ToggleFullScreen: Alt+Shift+Enter in its Visual Studio keymaps, Ctrl+Cmd+F in its other Mac ones.
    public const string ZoomIn = "app.window.zoomIn";
    public const string ZoomOut = "app.window.zoomOut";
    public const string ResetZoom = "app.window.resetZoom";
    public const string FullScreen = "app.window.fullScreen";

    // Rider's NextSplitter and PrevSplitter, the keys to the next and previous split of the window's editors: Alt+Tab and
    // Alt+Shift+Tab in its Mac keymaps, Ctrl+K and Ctrl+Right or Left in its VS Code keymap, none in its other ones.
    public const string NextSplit = "app.editor.nextSplit";
    public const string PreviousSplit = "app.editor.previousSplit";
    public const string ExpandAll = "app.window.expandAll";
    public const string CollapseAll = "app.window.collapseAll";

    // The Refresh of the windows that read what they show again on asking: no keys of Rider's.
    public const string EndpointsRefresh = "app.endpoints.refresh";
    public const string GitLogRefresh = "app.vcs.refreshLog";

    // Go to the Line's Other End, the Git log's arrow of a line cut short followed from the commit chosen: no keys of Rider's.
    public const string GitLogOtherEnd = "app.vcs.logOtherEnd";
    public const string StashesRefresh = "app.vcs.refreshStashes";
    public const string IlViewerRefresh = "app.ilViewer.refresh";

    // Commit Signing…, the Commit window's and the Git menu's: no keys of Rider's.
    public const string CommitSigning = "app.vcs.commitSigning";
    public const string CommitRefresh = "app.vcs.refreshChanges";

    // Rider's ChangesView.GroupBy.Directory, Group By | Directory over the Commit window's and the Git window's changed files.
    public const string GroupByDirectory = "app.vcs.groupByDirectory";

    // The Commit window's message history, Rider's Vcs.ShowMessageHistory: Ctrl+M in $default's and Mac OS X 10.5+'s, and
    // so VS Code's; Ctrl+H in its Visual Studio keymaps, Replace's there, as Ctrl+M is Match Brace's in the Mac's IntelliJ
    // IDEA, which it takes in the commit message (KeysIn); none in Emacs's.
    public const string CommitMessageHistory = "app.vcs.commitMessageHistory";
    public const string NuGetRefresh = "app.nuget.refresh";
    public const string NuGetUpdateAll = "app.nuget.updateAll";
    public const string NuGetUpdateEverywhere = "app.nuget.updateEverywhere";
    public const string NuGetUpdateSelected = "app.nuget.updateSelected";
    public const string NuGetRemoveUnreferenced = "app.nuget.removeUnreferenced";
    public const string LiveTreeRefresh = "app.liveTree.refresh";
    public const string LiveTreeParts = "app.liveTree.leaveOutParts";

    // The breakpoints' windows, the window's to show.
    public const string EditBreakpoint = "app.breakpoints.edit";
    public const string ViewBreakpoints = "app.breakpoints.view";

    // A folder's breakpoints written to a file, and a file's added, which Rider's keymaps give no keys.
    public const string ExportBreakpoints = "app.breakpoints.export";
    public const string ImportBreakpoints = "app.breakpoints.import";

    // Version control: Git over the open folder's working tree.
    public const string ShowCommit = "app.vcs.showCommit";
    public const string Commit = "app.vcs.commit";
    public const string Push = "app.vcs.push";
    public const string Branches = "app.vcs.branches";
    public const string DeleteGoneBranches = "app.vcs.deleteGoneBranches";
    public const string NextChange = "app.vcs.nextChange";
    public const string PreviousChange = "app.vcs.previousChange";
    public const string RollbackLines = "app.vcs.rollbackLines";
    public const string Rollback = "app.vcs.rollback";
    // Rider's Git.Stage.Add, which takes ChangesView.AddUnversioned's keys ($default's Ctrl+Alt+A); Unstage takes them
    // where what they act on is staged whole, as the change's own button turns.
    public const string Stage = "app.vcs.stage";
    public const string Unstage = "app.vcs.unstage";
    public const string ShowDiff = "app.vcs.showDiff";

    // Rider's Diff.ShowSettingsPopup, a diff's Settings: $default's Ctrl+Shift+D, none in its VS Code keymaps.
    public const string DiffSettings = "app.vcs.diffSettings";

    // Rider's NextDiff and PreviousDiff, and a merge's Diff.ApplyLeftSide and Diff.ApplyRightSide: keys a diff or a merge
    // takes for itself, whatever the keymap gives them elsewhere (Keymap.InPlace).
    public const string NextDifference = "app.vcs.nextDifference";
    public const string PreviousDifference = "app.vcs.previousDifference";
    public const string AcceptLeftSide = "app.vcs.acceptLeftSide";
    public const string AcceptRightSide = "app.vcs.acceptRightSide";

    // Rider's EditSource in a diff, Jump to Source: F4 there, as in every list, no key of the keymap's (which would take F4
    // from the lists).
    public const string DiffJumpToSource = "app.vcs.diffJumpToSource";
    public const string ShowGit = "app.vcs.showGit";
    public const string Annotate = "app.vcs.annotate";
    public const string UpdateProject = "app.vcs.update";
    public const string Fetch = "app.vcs.fetch";
    public const string UpdateSubmodules = "app.vcs.updateSubmodules";
    public const string Stash = "app.vcs.stash";
    public const string Unstash = "app.vcs.unstash";
    public const string CloneRepository = "app.vcs.clone";

    // Rider's Git.Init, Create Git Repository: no keys in its Visual Studio keymaps or their parents.
    public const string CreateRepository = "app.vcs.createRepository";

    // Rider's Git.ResolveConflicts, Git.Rebase.Continue, Git.Rebase.Skip, Git.Rebase.Abort, Git.Merge.Abort,
    // Git.CherryPick.Abort and Git.Revert.Abort: no keys in its Visual Studio keymaps or their parents.
    public const string ResolveConflicts = "app.vcs.resolveConflicts";

    // A conflict solved earlier in the merge opened again: no action of Rider's.
    public const string ReopenConflict = "app.vcs.reopenConflict";
    public const string ContinueRebase = "app.vcs.continueRebase";
    public const string SkipRebase = "app.vcs.skipRebase";
    public const string AbortRebase = "app.vcs.abortRebase";
    public const string AbortMerge = "app.vcs.abortMerge";
    public const string AbortCherryPick = "app.vcs.abortCherryPick";
    public const string AbortRevert = "app.vcs.abortRevert";

    // Rider's Git.Interactive.Rebase, the log's Interactively Rebase from Here: no keys in any of its keymaps.
    public const string InteractiveRebase = "app.vcs.interactiveRebase";

    // Rider's Git.CreateNewTag, New Tag…, and Git.CreateNewWorkingTree, New Worktree…: no keys in any of its keymaps.
    public const string NewTag = "app.vcs.newTag";
    public const string NewWorktree = "app.vcs.newWorktree";

    // Rider's Git.Show.WorkingTrees, its Working Trees tab, and Git.WorkingTrees.Open: no keys in any of its keymaps.
    public const string Worktrees = "app.vcs.worktrees";

    // Rider's Git.Configure.Remotes, Manage Remotes…, and Push to a remote other than the upstream (its Push dialog's
    // target): no keys in any of its keymaps.
    public const string ManageRemotes = "app.vcs.manageRemotes";
    public const string PushTo = "app.vcs.pushTo";

    // Rider's Vcs.ShowTabbedFileHistory, Vcs.ShowHistoryForBlock, Git.CompareWithBranch and Compare.Selected: no keys in
    // its Visual Studio keymaps or their parents.
    public const string ShowHistory = "app.vcs.showHistory";
    public const string ShowHistoryForSelection = "app.vcs.showHistoryForSelection";
    public const string CompareWithBranch = "app.vcs.compareWithBranch";
    public const string CompareWithRevision = "app.vcs.compareWithRevision";

    // Rider's Git.Get.From.Branch, its comparison's Get from Branch: no keys in any of its keymaps.
    public const string GetFromBranch = "app.vcs.getFromBranch";

    // A file or folder added to the repository's .gitignore, and the ignore file's line deciding whether git ignores one:
    // no keys of Rider's.
    public const string AddToGitIgnore = "app.vcs.addToGitIgnore";
    public const string GoToIgnoringLine = "app.vcs.goToIgnoringLine";

    // Rider's Local History (LocalHistory.ShowHistory, LocalHistory.ShowProjectHistory, RecentChanges and
    // LocalHistory.PutLabel): its Visual Studio keymaps give none of them keys, and take Recent Changes' Alt+Shift+C off.
    public const string ShowLocalHistory = "app.localHistory.show";
    public const string ShowProjectHistory = "app.localHistory.showProject";
    public const string RecentChanges = "app.localHistory.recentChanges";
    public const string PutLabel = "app.localHistory.putLabel";

    /// <summary>The keymap the person chose (<see cref="KeymapPreset"/>), the platform's.</summary>
    public static KeymapPreset Preset { get; private set; }

    /// <summary>The person's own shortcuts over the chosen keymap's, by action (an empty list unbinds it), as Settings
    /// keeps them for that keymap. The process's: every window has the one keymap, which the settings' store puts in
    /// force (<see cref="Settings.SettingsStore"/>).</summary>
    public static IReadOnlyDictionary<string, string[]> UserShortcuts { get; private set; } = new Dictionary<string, string[]>();

    private static Keymap? inForce;

    /// <summary>Puts a keymap and the person's shortcuts over it in force.</summary>
    public static void Choose(KeymapPreset preset, IReadOnlyDictionary<string, string[]> shortcuts)
    {
        Preset = preset;
        UserShortcuts = shortcuts;
        inForce = null;
    }

    /// <summary>The keymap in force: the chosen keymap with the person's shortcuts over it, made once until those
    /// change, since every tip and menu reads it; a caller reads it and never binds into it.</summary>
    public static Keymap Keymap() => inForce ??= Keymap(Preset, UserShortcuts);

    /// <summary>The action whose keys a place takes for one of its own, where Rider's keymaps give a key two told apart by
    /// place (the editor or a tool window, a console, a build running), each case one; an action the person gave keys of
    /// its own keeps them.</summary>
    public static string KeysIn(string id) => UserShortcuts.ContainsKey(id) ? id : id switch
    {
        ShowDiff or CompareFiles when Preset is not (KeymapPreset.VSCode or KeymapPreset.Emacs) => EditorActions.Duplicate,
        AddToWatches => Preset == KeymapPreset.VSCode ? EditorActions.StartNewLineBefore : CompleteStatement,
        FocusEditor => EditorActions.Escape,
        // Show Execution Point shows the live stop again from a recorded moment, as the moment's link does.
        ShowLiveStop => ShowExecutionPoint,
        NewItem when Preset != KeymapPreset.VisualStudio => Generate,
        CommitMessageHistory when Preset == KeymapPreset.VisualStudio => Replace,
        CommitMessageHistory when Preset == KeymapPreset.IntelliJ && OperatingSystem.IsMacOS() => EditorActions.MatchBrace,
        EditBreakpoint when Preset != KeymapPreset.VisualStudio => ViewBreakpoints,
        DatabaseRun when Preset == KeymapPreset.VisualStudio => EditorActions.StartNewLineBefore,
        DatabaseRun when Preset == KeymapPreset.VSCode => EditorActions.StartNewLine,
        DatabaseRun when Preset == KeymapPreset.IntelliJ => EditorActions.SplitLine,
        DatabaseSubmit => KeysIn(DatabaseRun),
        DatabaseAddRow => Generate,
        DatabaseDeleteRows => EditorActions.DeleteLine,
        DatabaseRevert => RollbackLines,
        DatabaseShowDdl => GoToDeclaration,
        DatabaseRunStop or RunWindowStop or DebugWindowStop => Stop,
        RunWindowRerun or DebugWindowRerun => KeysIn(Rerun),
        DatabaseHistory when HistoryKeyHolder(Preset) is { } holder => holder,
        CancelBuild when Preset is KeymapPreset.IntelliJ or KeymapPreset.Emacs => Build,
        OpenInBrowser when Preset != KeymapPreset.VisualStudio => NextErrorInSolution,
        NewBranch when Preset != KeymapPreset.VisualStudio => Inline,
        Rerun when Preset == KeymapPreset.IntelliJ && OperatingSystem.IsMacOS() => Replace,
        NextOverload when Preset is not (KeymapPreset.VSCode or KeymapPreset.Emacs) => OverloadKeys(down: true),
        PreviousOverload when Preset is not (KeymapPreset.VSCode or KeymapPreset.Emacs) => OverloadKeys(down: false),
        FormDesignOnly when Preset == KeymapPreset.VisualStudio => SmartStepInto,
        SvgPreview or HtmlPreview or XamlPreview => MarkdownPreview,
        MarkObject => ToggleBookmark,
        _ => id,
    };

    /// <summary>The action holding Query History's Ctrl+Alt+E (Cmd's in Visual Studio's on the Mac) where Rider's keymap gives
    /// it another too, which a console takes it from (<see cref="KeysIn"/>): Exception Settings in Visual Studio's, Find in
    /// Selection in IntelliJ IDEA's and VS Code's off the Mac and in Emacs's, whose Method Down keeps the key from both.</summary>
    private static string? HistoryKeyHolder(KeymapPreset preset) => preset switch
    {
        KeymapPreset.VisualStudio => ExceptionSettings,
        KeymapPreset.Emacs => FindInSelection,
        KeymapPreset.IntelliJ or KeymapPreset.VSCode when !OperatingSystem.IsMacOS() => FindInSelection,
        _ => null,
    };

    /// <summary>The action whose keys step through Parameter Info's overloads, as Rider's keymaps give them Ctrl+Up and Down,
    /// or Alt's on the Mac: the editor's scroll by a line, its line move on the Mac, or IntelliJ IDEA's selection steps
    /// there. Emacs's own lists give Ctrl+Up and Down to its paragraph moves, so the overloads have none there.</summary>
    private static string OverloadKeys(bool down) => (Preset, OperatingSystem.IsMacOS()) switch
    {
        (KeymapPreset.IntelliJ, true) => down ? ShrinkSelection : ExtendSelection,
        (_, true) => down ? EditorActions.MoveLineDown : EditorActions.MoveLineUp,
        _ => down ? EditorActions.ScrollDown : EditorActions.ScrollUp,
    };

    /// <summary>Whether a key pressed is one a place takes for an action (<see cref="KeysIn"/>), in the keymap in force.</summary>
    public static bool Presses(string id, Avalonia.Input.KeyEventArgs e) =>
        Keymap().ShortcutsFor(KeysIn(id)).Any(s => s.Second is null && s.First == Keystroke.From(e));

    /// <summary>The Visual Studio keymap with these shortcuts over it.</summary>
    public static Keymap Keymap(IReadOnlyDictionary<string, string[]> overrides) => Keymap(KeymapPreset.VisualStudio, overrides);

    /// <summary>The keymap settings choose, with their shortcuts for it over it.</summary>
    public static Keymap Keymap(Settings.AppSettings settings) => Keymap(settings.Keymap, settings.OwnShortcuts());

    /// <summary>A keymap with these shortcuts over the platform's, each action's keys and mouse shortcuts exactly those its
    /// list names; one that does not read is passed over.</summary>
    public static Keymap Keymap(KeymapPreset preset, IReadOnlyDictionary<string, string[]> overrides)
    {
        // A chord no keymap here takes and a game is unlikely to want, as the game hears it while it has the keys.
        Keymap keymap = Base(preset);
        foreach ((string action, string key) in RiderKeys[RiderKeymapOf(preset)])
        {
            keymap.Bind(action, key);
        }
        if (preset == KeymapPreset.Emacs)
        {
            // Rider's Emacs keymap's own lists of these, over $default's, each key taken from any action that had it.
            keymap.Own(MethodUp, "alt UP", "control alt A").Own(MethodDown, "alt DOWN", "control alt E")
                .Own(CodeBlockStart, "control OPEN_BRACKET", "control alt OPEN_BRACKET").Own(CodeBlockEnd, "control CLOSE_BRACKET", "control alt CLOSE_BRACKET")
                .Own(PasteFromHistory, "alt Y").Own(SmartTypeCompletion, "control shift SPACE", "control alt SLASH")
                .Own(AutoIndentLines, "control alt I", "control alt Q").Own(MoveStatementUp).Own(MoveStatementDown);
        }
        keymap.Bind(GameKeys, "control F11")
            .Bind(NextRegion, OperatingSystem.IsMacOS() ? "control meta BACK_QUOTE" : "control alt BACK_QUOTE")
            .Bind(PreviousRegion, OperatingSystem.IsMacOS() ? "control meta shift BACK_QUOTE" : "control alt shift BACK_QUOTE")
            .Bind(ReadAsText, OperatingSystem.IsMacOS() ? "control meta R" : "control alt R");
        bool mac = OperatingSystem.IsMacOS();
        keymap.Bind(StepBack, mac ? "control meta OPEN_BRACKET" : "alt OPEN_BRACKET")
            .Bind(StepForward, mac ? "control meta CLOSE_BRACKET" : "alt CLOSE_BRACKET");
        // F8 off the Mac alone, whose Visual Studio keymap of Rider's hasn't got it.
        keymap.InPlace(NextDifference, mac ? ["F7"] : ["F7", "F8"]).InPlace(PreviousDifference, mac ? ["shift F7"] : ["shift F7", "shift F8"])
            .InPlace(AcceptLeftSide, mac ? "control meta RIGHT" : "control alt R").InPlace(AcceptRightSide, mac ? "control meta LEFT" : "control alt A");
        // Rider's Console.History.Browse and Console.Transaction.Commit: $default's, the Mac's with Cmd for Ctrl, as KeysIn says.
        bool commandKey = OperatingSystem.IsMacOS() && preset != KeymapPreset.Emacs;
        keymap.Bind(DatabaseCommit, commandKey ? "meta alt shift ENTER" : "control alt shift ENTER");
        if (HistoryKeyHolder(preset) is null)
        {
            keymap.Bind(DatabaseHistory, commandKey ? "meta alt E" : "control alt E");
        }
        // Rider's Vcs.ShowMessageHistory where its own key is free: VS Code's, and IntelliJ IDEA's off the Mac.
        if (preset == KeymapPreset.VSCode || (preset == KeymapPreset.IntelliJ && !OperatingSystem.IsMacOS()))
        {
            keymap.Bind(CommitMessageHistory, "control M");
        }
        if (preset != KeymapPreset.Emacs)
        {
            // The Switcher's keys are the same in every keymap of Rider's but Emacs's, whose own list gives it Ctrl+X, B.
            keymap.Bind(Switcher, "control TAB").Bind(SwitcherBackward, "control shift TAB");
        }
        foreach ((string filter, string key) in CompletionFilterKeys)
        {
            // Passenger's own, where the keymap leaves the key free: Emacs moves by Alt+F and Alt+M and finds actions by Alt+X.
            if (keymap.ActionFor(Shortcut.Parse(key)) is null)
            {
                keymap.Bind(filter, key);
            }
        }
        for (int digit = 0; digit < NumberedBookmarks.Count; digit++)
        {
            keymap.Bind(NumberedBookmarks[digit].GoTo, string.Create(CultureInfo.InvariantCulture, $"control {digit}"));
            // Rider's VS Code keymaps give Toggle Bookmark 5 no keys, its Emacs keymap Toggle Bookmark 2.
            if (!(preset == KeymapPreset.VSCode && digit == 5) && !(preset == KeymapPreset.Emacs && digit == 2))
            {
                keymap.Bind(NumberedBookmarks[digit].Toggle, string.Create(CultureInfo.InvariantCulture, $"control shift {digit}"));
            }
        }
        foreach ((string action, string[] shortcuts) in overrides)
        {
            List<Shortcut> keys = [];
            List<MouseShortcut> gestures = [];
            foreach (string text in shortcuts)
            {
                try
                {
                    if (MouseShortcut.IsMouse(text))
                    {
                        gestures.Add(MouseShortcut.Parse(text));
                    }
                    else
                    {
                        keys.Add(Shortcut.Parse(text));
                    }
                }
                catch (FormatException)
                {
                }
            }
            keymap.Set(Now(action), keys, gestures);
        }
        return keymap;
    }

    /// <summary>The keymap of Rider's a preset follows on this system, by its name.</summary>
    private static string RiderKeymapOf(KeymapPreset preset) => (preset, OperatingSystem.IsMacOS()) switch
    {
        (KeymapPreset.VSCode, true) => "VSCode OSX",
        (KeymapPreset.VSCode, false) => "VSCode",
        (KeymapPreset.IntelliJ, true) => "Mac OS X 10.5+",
        (KeymapPreset.IntelliJ, false) or (KeymapPreset.Emacs, _) => "$default",
        (_, true) => "Visual Studio OSX",
        _ => "Visual Studio",
    };

    /// <summary>The structure moves, peeks, folds, Paste from History, Copy Reference, Smart Type Completion, New Branch, Commit
    /// and Push, VCS Operations, Run Anything, the configuration choosers, test sessions, Unit Test Operations and Go to Test as
    /// each of Rider's keymaps binds them, by its name. A key Rider gives one of them and an action here already stays that
    /// one's: Visual Studio's Move Line Alt+Up and Down, the Mac's Clone Caret Ctrl+Shift+Up and Down and Redo Cmd+Y, VS Code's
    /// Quick Fix Cmd+., Collapse Cmd+Alt+[ and Choose Run Configuration Ctrl+;, A; Select Containing Declaration takes Cmd+Alt+[.</summary>
    private static readonly Dictionary<string, (string Action, string Key)[]> RiderKeys = new()
    {
        ["Visual Studio"] =
        [
            (MoveStatementUp, "control alt shift UP"), (MoveStatementDown, "control alt shift DOWN"), (MoveElementLeft, "control alt shift LEFT"), (MoveElementRight, "control alt shift RIGHT"), (Unwrap, "control shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "control alt shift R"), (ChooseDebugConfiguration, "alt shift F9"),
            (NextUsage, "control shift DOWN"), (PreviousUsage, "control shift UP"), (GoToContainingDeclaration, "control OPEN_BRACKET"),
            (SelectContainingDeclaration, "control shift OPEN_BRACKET"), (CodeBlockStart, "alt shift OPEN_BRACKET"),
            (CodeBlockStartWithSelection, "control alt shift OPEN_BRACKET"), (CodeBlockEndWithSelection, "control alt shift CLOSE_BRACKET"),
            (GoToRegion, "control alt PERIOD"), (QuickImplementations, "alt F12"), (CollapseSelection, "control M , H"), (CollapseSelection, "control M , control H"),
            (CollapseBlock, "control shift PERIOD"), (PasteFromHistory, "control shift V"), (PasteFromHistory, "control shift INSERT"),
            (CopyReference, "control alt shift C"), (SmartTypeCompletion, "control alt SPACE"), (NewBranch, "control alt N"),
            (CommitAndPush, "control alt shift K"), (VcsOperations, "control alt Q"), (ForceStepInto, "alt F11"), (ForceStepOver, "alt shift F8"),
            (ForceRunToCursor, "control alt F9"), (RemoveAllBreakpoints, "control shift F9"), (ExceptionSettings, "control alt E"), (CancelBuild, "control CANCEL"),
            (NewTestSession, "control U , N"), (NewTestSession, "control U , control N"), (AppendToTestSession, "control U , A"),
            (AppendToTestSession, "control U , control A"), (RunTestSession, "control U , Y"), (RunTestSession, "control U , control Y"),
            (ShowAllTests, "control alt U"), (ShowTestSession, "control alt T"), (TestsQuickList, "alt shift U"), (GoToTest, "control U , G"),
            (GoToTest, "control U , control G"),
        ],
        ["Visual Studio OSX"] =
        [
            (MoveStatementUp, "control alt shift UP"), (MoveStatementDown, "control alt shift DOWN"), (MoveElementLeft, "meta alt shift LEFT"), (MoveElementRight, "meta alt shift RIGHT"), (Unwrap, "meta shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "meta alt shift R"), (ChooseDebugConfiguration, "control alt D"),
            (NextUsage, "control alt DOWN"), (PreviousUsage, "control alt UP"), (GoToContainingDeclaration, "meta OPEN_BRACKET"),
            (SelectContainingDeclaration, "meta alt OPEN_BRACKET"), (CodeBlockEnd, "meta alt CLOSE_BRACKET"),
            (CodeBlockStartWithSelection, "meta alt shift OPEN_BRACKET"), (CodeBlockEndWithSelection, "meta alt shift CLOSE_BRACKET"),
            (GoToRegion, "meta alt PERIOD"), (QuickImplementations, "alt SPACE"), (CollapseSelection, "meta PERIOD"), (CollapseBlock, "meta shift PERIOD"),
            (PasteFromHistory, "meta shift V"), (PasteFromHistory, "meta shift INSERT"), (CopyReference, "meta alt shift C"), (SmartTypeCompletion, "control alt SPACE"),
            (NewBranch, "meta alt N"), (CommitAndPush, "meta alt K"), (VcsOperations, "control V"), (ForceStepInto, "alt F11"), (ForceStepOver, "alt shift F8"),
            (ForceRunToCursor, "meta alt F9"), (RemoveAllBreakpoints, "meta shift F9"), (ExceptionSettings, "meta alt E"),
            (NewTestSession, "meta U , N"), (NewTestSession, "meta U , meta N"), (AppendToTestSession, "meta U , A"),
            (AppendToTestSession, "meta U , meta A"), (RunTestSession, "meta U , Y"), (RunTestSession, "meta U , meta Y"),
            (ShowAllTests, "meta alt U"), (ShowTestSession, "meta alt T"), (TestsQuickList, "alt shift U"), (GoToTest, "meta U , G"),
            (GoToTest, "meta U , meta G"),
        ],
        ["VSCode"] =
        [
            (MoveElementLeft, "control alt shift LEFT"), (MoveElementRight, "control alt shift RIGHT"), (Unwrap, "control shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "control SEMICOLON , A"), (ChooseDebugConfiguration, "alt shift F9"),
            (GoToContainingDeclaration, "alt shift OPEN_BRACKET"), (SelectContainingDeclaration, "control alt shift OPEN_BRACKET"),
            (GoToRegion, "control alt PERIOD"), (QuickImplementations, "alt F12"), (ErrorDescription, "control F1"), (ShowFilePath, "control alt F12"),
            (CollapseBlock, "control alt OPEN_BRACKET"), (CollapseBlock, "control K , control L"), (PasteFromHistory, "control shift INSERT"),
            (CopyReference, "control alt shift C"), (CommitAndPush, "control alt K"), (VcsOperations, "alt BACK_QUOTE"), (ForceStepInto, "alt shift F7"),
            (ForceRunToCursor, "control alt F9"), (RemoveAllBreakpoints, "control shift F9"), (CancelBuild, "control F9"),
            (NewTestSession, "control SEMICOLON , N"), (NewTestSession, "control SEMICOLON , control N"), (AppendToTestSession, "control SEMICOLON , control A"),
            (RunTestSession, "control SEMICOLON , Y"), (RunTestSession, "control SEMICOLON , control Y"), (TestsQuickList, "alt shift U"),
        ],
        ["VSCode OSX"] =
        [
            (MoveElementLeft, "meta alt shift LEFT"), (MoveElementRight, "meta alt shift RIGHT"), (Unwrap, "meta shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "meta SEMICOLON , A"), (ChooseDebugConfiguration, "control alt D"),
            (MethodUp, "control shift UP"), (MethodDown, "control shift DOWN"), (NextUsage, "control alt DOWN"), (PreviousUsage, "control alt UP"),
            (GoToContainingDeclaration, "control OPEN_BRACKET"), (SelectContainingDeclaration, "control shift OPEN_BRACKET"),
            (CodeBlockStartWithSelection, "meta alt shift OPEN_BRACKET"), (CodeBlockEndWithSelection, "meta alt shift CLOSE_BRACKET"),
            (GoToRegion, "meta alt PERIOD"), (QuickImplementations, "alt SPACE"), (QuickImplementations, "alt F12"), (ErrorDescription, "meta F1"),
            (ExpressionTypeInfo, "control shift P"), (ShowFilePath, "meta alt F12"), (CollapseBlock, "meta K , meta L"),
            (CopyReference, "meta alt shift C"), (SmartTypeCompletion, "control shift SPACE"), (CommitAndPush, "meta alt K"), (VcsOperations, "control V"),
            (ForceStepInto, "alt shift F7"), (ForceRunToCursor, "meta alt F9"), (RemoveAllBreakpoints, "meta shift F9"), (CancelBuild, "meta F9"),
            (NewTestSession, "meta SEMICOLON , N"), (NewTestSession, "meta SEMICOLON , meta N"), (AppendToTestSession, "meta SEMICOLON , meta A"),
            (RunTestSession, "meta SEMICOLON , Y"), (RunTestSession, "meta SEMICOLON , meta Y"), (TestsQuickList, "alt shift U"),
        ],
        ["$default"] =
        [
            (MoveStatementUp, "control shift UP"), (MoveStatementDown, "control shift DOWN"), (MoveElementLeft, "control alt shift LEFT"), (MoveElementRight, "control alt shift RIGHT"), (Unwrap, "control shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "alt shift F10"), (ChooseDebugConfiguration, "alt shift F9"),
            (MethodUp, "alt UP"), (MethodDown, "alt DOWN"), (GoToContainingDeclaration, "alt shift OPEN_BRACKET"),
            (SelectContainingDeclaration, "control alt shift OPEN_BRACKET"), (CodeBlockStart, "control OPEN_BRACKET"), (CodeBlockEnd, "control CLOSE_BRACKET"),
            (CodeBlockStartWithSelection, "control shift OPEN_BRACKET"), (CodeBlockEndWithSelection, "control shift CLOSE_BRACKET"),
            (GoToRegion, "control alt PERIOD"), (QuickImplementations, "control shift I"), (ErrorDescription, "control F1"),
            (ExpressionTypeInfo, "control shift P"), (ShowFilePath, "control alt F12"), (CollapseSelection, "control PERIOD"),
            (CollapseBlock, "control shift PERIOD"), (PasteFromHistory, "control shift V"), (PasteFromHistory, "control shift INSERT"),
            (CopyReference, "control alt shift C"), (SmartTypeCompletion, "control shift SPACE"), (CommitAndPush, "control alt K"),
            (VcsOperations, "alt BACK_QUOTE"), (ForceStepInto, "alt shift F7"), (ForceStepOver, "alt shift F8"), (ForceRunToCursor, "control alt F9"),
            (RemoveAllBreakpoints, "control shift F9"),
            (NewTestSession, "control SEMICOLON , N"), (NewTestSession, "control SEMICOLON , control N"), (AppendToTestSession, "control SEMICOLON , A"),
            (AppendToTestSession, "control SEMICOLON , control A"), (RunTestSession, "control SEMICOLON , Y"), (RunTestSession, "control SEMICOLON , control Y"),
            (TestsQuickList, "alt shift U"), (GoToTest, "control shift T"),
        ],
        ["Mac OS X 10.5+"] =
        [
            (MoveStatementUp, "meta shift UP"), (MoveStatementDown, "meta shift DOWN"), (MoveElementLeft, "meta alt shift LEFT"), (MoveElementRight, "meta alt shift RIGHT"), (Unwrap, "meta shift DELETE"), (AutoIndentLines, "control alt I"),
            (RunAnything, "control , control"), (ChooseRunConfiguration, "control alt R"), (ChooseDebugConfiguration, "control alt D"),
            (MethodUp, "control shift UP"), (MethodDown, "control shift DOWN"), (NextUsage, "control alt DOWN"), (PreviousUsage, "control alt UP"),
            (GoToContainingDeclaration, "control OPEN_BRACKET"), (SelectContainingDeclaration, "control shift OPEN_BRACKET"),
            (CodeBlockStart, "meta alt OPEN_BRACKET"), (CodeBlockEnd, "meta alt CLOSE_BRACKET"),
            (CodeBlockStartWithSelection, "meta alt shift OPEN_BRACKET"), (CodeBlockEndWithSelection, "meta alt shift CLOSE_BRACKET"),
            (GoToRegion, "meta alt PERIOD"), (QuickImplementations, "alt SPACE"), (QuickImplementations, "meta Y"), (ErrorDescription, "meta F1"),
            (ExpressionTypeInfo, "control shift P"), (ShowFilePath, "meta alt F12"), (CollapseSelection, "meta PERIOD"),
            (CollapseBlock, "meta shift PERIOD"), (PasteFromHistory, "meta shift V"), (PasteFromHistory, "meta shift INSERT"),
            (CopyReference, "meta alt shift C"), (SmartTypeCompletion, "control shift SPACE"), (CommitAndPush, "meta alt K"), (VcsOperations, "control V"),
            (ForceStepInto, "alt shift F7"), (ForceStepOver, "alt shift F8"), (ForceRunToCursor, "meta alt F9"), (RemoveAllBreakpoints, "meta shift F9"),
            (NewTestSession, "meta SEMICOLON , N"), (NewTestSession, "meta SEMICOLON , meta N"), (AppendToTestSession, "meta SEMICOLON , A"),
            (AppendToTestSession, "meta SEMICOLON , meta A"), (RunTestSession, "meta SEMICOLON , Y"), (RunTestSession, "meta SEMICOLON , meta Y"),
            (TestsQuickList, "alt shift U"), (GoToTest, "meta shift T"),
        ],
    };

    /// <summary>The completion list's filters by the kind of member, each on Alt and its badge's letter.</summary>
    private static readonly (string Filter, string Key)[] CompletionFilterKeys =
    [
        (CompletionProperties, "alt P"), (CompletionMethods, "alt M"), (CompletionExtensionMethods, "alt X"), (CompletionFields, "alt F"),
        (CompletionEvents, "alt E"), (CompletionAttachedProperties, "alt A"),
    ];

    private static Keymap Base(KeymapPreset preset)
    {
        if (preset == KeymapPreset.VSCode)
        {
            return VSCode(DefaultKeymaps.For(preset));
        }
        if (preset == KeymapPreset.IntelliJ)
        {
            return IntelliJ(DefaultKeymaps.For(preset), OperatingSystem.IsMacOS());
        }
        if (preset == KeymapPreset.Emacs)
        {
            // $default's whole, the editor's and the IDE's, then Emacs's own lists over both.
            return Emacs(DefaultKeymaps.Emacs(IntelliJ(DefaultKeymaps.IntelliJ(DefaultKeymaps.NameOf(preset)), mac: false)));
        }
        Keymap keymap = DefaultKeymaps.ForPlatform();
        if (OperatingSystem.IsMacOS())
        {
            return keymap
                .Bind(OpenSolution, "control shift O")
                .Bind(OpenFile, "meta O")
                .Bind(NewProject, "meta shift N")
                .Bind(NewItem, "meta N", "alt INSERT")
                .Bind(Save, "meta S")
                .Bind(SaveAll, "meta shift S")
                .Bind(CloseTab, "meta W", "meta F4")
                .Bind(NextTab, "meta shift CLOSE_BRACKET", "control RIGHT")
                .Bind(PreviousTab, "meta shift OPEN_BRACKET", "control LEFT")
                .Bind(GoToFile, "meta shift T")
                .Bind(GoToLine, "meta G")
                .Bind(GoToSymbol, "meta shift alt T")
                .Bind(GoToEverything, "shift , shift", "meta T")
                .Bind(FindAction, "meta shift A")
                .Bind(FindInFiles, "meta shift F")
                .Bind(RecentFiles, "control COMMA")
                .Bind(RecentChangedFiles, "meta shift COMMA")
                .Bind(LastEditLocation, "shift meta BACK_SPACE")
                .Bind(ToggleBookmark, "meta K , K", "meta K , meta K")
                .Bind(NextBookmark, "meta K , N", "meta K , meta N")
                .Bind(PreviousBookmark, "meta K , P", "meta K , meta P")
                .Bind(ShowBookmarks, "meta K , W", "meta K , meta W", "control BACK_QUOTE", "meta 2")
                .Bind(ReplaceInFiles, "meta shift H")
                .Bind(ShowSettings, "meta COMMA")
                .Bind(ShowNuGet, "meta 7", "meta shift 7")
                .Bind(FileStructure, "alt BACK_SLASH")
                .Bind(JumpToNavigationBar, "meta F2")
                .Bind(GoToRelated, "meta shift F7")
                .Bind(Find, "meta F")
                .Bind(Replace, "control H")
                .Bind(FindNext, "F3", "meta alt PAGE_DOWN")
                .Bind(FindPrevious, "shift F3", "meta alt PAGE_UP")
                .Bind(FindWordAtCaret, "meta F3")
                .Bind(FindPreviousWordAtCaret, "meta shift F3")
                .Bind(IncrementalSearch, "meta I")
                .Bind(FocusExplorer, "meta 1", "meta alt L")
                .Bind(SelectOpenedFile, "alt shift L")
                // CopyPaths: $default's Ctrl+Shift+C as Mac OS X 10.5+ takes it; RevealIn has none.
                .Bind(CopyPath, "meta shift C")
                .Bind(OpenInBrowser, "alt F2")
                .Bind(Build, "meta shift B")
                .Bind(RunProgram, "control F5")
                .Bind(Debug, "alt F5")
                .Bind(Stop, "shift F5")
                .Bind(Rerun, "alt shift F5")
                .Bind(RunHere, "control alt F5")
                .Bind(DebugHere, "control shift D")
                .Bind(ShowBuild, "meta 0")
                .Bind(ShowRun, "meta 4")
                .Bind(ShowFind, "meta 3", "meta alt F12")
                .Bind(ShowDebug, "meta 5")
                .Bind(ShowProblems, "meta 6")
                .Bind(ToggleBreakpoint, "F9")
                .Bind(ToggleTemporaryBreakpoint, "meta alt shift F8")
                .Bind(ToggleBreakpointEnabled, "meta F9")
                .Bind(Resume, "F5")
                .Bind(Pause, "meta PAUSE", "shift meta P")
                .Bind(StepOver, "F10")
                .Bind(StepInto, "F11", "meta F11")
                .Bind(SmartStepInto, "shift F7")
                .Bind(FormCodeOnly, "F7")
                .Bind(StepOut, "shift F11")
                .Bind(RunToCursor, "meta F10")
                .Bind(SetNextStatement, "meta shift F10")
                .Bind(ApplyHotReloadChanges, "alt F10")
                .Bind(ExtendSelection, "meta alt RIGHT")
                .Bind(CallHierarchy, "control alt H")
                .Bind(TypeHierarchy, "meta E , H", "meta E , meta H")
                .Bind(ShrinkSelection, "meta alt LEFT")
                .Bind(ShowExecutionPoint, "alt MULTIPLY")
                .Bind(AttachToProcess, "meta alt P")
                .Bind(ReattachToProcess, "alt shift P")
                .Bind(Evaluate, "shift F9")
                .Bind(QuickEvaluate, "meta alt F8", "alt button1")
                .Bind(ShowContextMenu, "shift F10")
                .Bind(EditBreakpoint, "alt F9")
                .Bind(ViewBreakpoints, "meta alt B")
                .Bind(MuteBreakpoints, "meta alt shift F10")
                .Bind(RunTests, "meta U , R", "meta U , meta R")
                .Bind(DebugTests, "meta U , D", "meta U , meta D")
                .Bind(RerunTests, "meta U , U", "meta U , meta U")
                .Bind(RerunFailedTests, "meta U , F", "meta U , meta F")
                .Bind(CoverAllTests, "meta U , K", "meta U , meta K")
                .Bind(RunAllTests, "meta U , L", "meta U , meta L")
                .Bind(RunTestsUntilFailure, "meta U , W", "meta U , meta W")
                .Bind(StopTests, "meta U , S", "meta U , meta S")
                .Bind(ShowTests, "meta 8", "meta shift 8")
                .Bind(ShowStructure, "control alt F")
                .Bind(MaximizeToolWindow, "meta shift QUOTE")
                .Bind(ZoomIn, "control alt EQUALS")
                .Bind(ZoomOut, "control alt MINUS")
                .Bind(ResetZoom, "control alt 0")
                .Bind(FullScreen, "alt shift ENTER")
                .Bind(NextSplit, "alt TAB")
                .Bind(PreviousSplit, "alt shift TAB")
                .Bind(LastToolWindow, "alt shift F6")
                .Bind(CloseToolTab, "control shift F4")
                .Bind(HideAllToolWindows, "meta shift F12")
                .Bind(HideToolWindow, "shift ESCAPE")
                .Bind(Commit, "meta alt shift K")
                .Bind(Push, "meta shift K")
                .Bind(NextChange, "shift meta alt N")
                .Bind(PreviousChange, "shift meta alt P")
                .Bind(RollbackLines, "meta alt Z")
                .Bind(Stage, "meta alt A")
                .Bind(DiffSettings, "meta shift D")
                .Bind(ShowGit, "meta 9")
                .Bind(ShowTerminal, "meta control 1")
                .Bind(UpdateProject, "meta alt W")
                .Bind(Back, "meta MINUS", "meta SUBTRACT", "button4")
                .Bind(Forward, "meta shift MINUS", "meta shift SUBTRACT", "button5")
                .Bind(Complete, "control SPACE", "control J")
                .Bind(QuickFix, "alt ENTER")
                .Bind(Rename, "meta R , R", "meta R , meta R")
                .Bind(GoToDeclaration, "F12", "meta button1")
                .Bind(GoToImplementation, "meta F12")
                .Bind(DerivedSymbols, "alt END", "meta alt button1")
                .Bind(GoToTypeDeclaration, "meta shift F11", "meta shift button1", "shift button2")
                .Bind(BaseSymbols, "control alt LEFT", "alt HOME")
                .Bind(FindUsages, "shift F12")
                .Bind(ShowUsages, "shift alt F12")
                .Bind(HighlightUsages, "shift alt F11")
                .Bind(Reformat, "meta alt ENTER", "meta K , F", "meta K , meta F", "meta K , D", "meta K , meta D")
                .Bind(ParameterInfo, "meta P")
                .Bind(CodeCleanup, "meta E , C", "meta E , meta C", "meta E , F", "meta E , meta F")
                .Bind(RefactorThis, "meta shift R")
                // Visual Studio OSX's own, which gives Cmd+N to New (NewElement).
                .Bind(Generate, "control meta N")
                .Bind(ExtractMethod, "meta R , M", "meta R , meta M")
                .Bind(IntroduceVariable, "meta R , V", "meta R , meta V")
                .Bind(Inline, "meta R , I", "meta R , meta I")
                .Bind(SurroundWith, "meta E , U", "meta E , meta U")
                // From Mac OS X 10.5+, which takes $default's Ctrl as Cmd.
                .Bind(CompleteStatement, "meta shift ENTER")
                .Bind(OptimizeUsings, "control alt O")
                // The keymap's third, Alt+Delete, is the editor's Delete to Word End there, which its parent gives it.
                .Bind(SafeDelete, "meta R , D", "meta R , meta D")
                .Bind(IntroduceField, "meta R , F", "meta R , meta F")
                .Bind(IntroduceParameter, "meta R , P", "meta R , meta P")
                .Bind(EncapsulateField, "meta R , E", "meta R , meta E")
                .Bind(ChangeSignature, "meta R , S", "meta R , meta S")
                .Bind(Move, "meta R , O", "meta R , meta O")
                .Bind(QuickDocumentation, "meta K , I", "meta K , meta I", "control shift F1")
                .Bind(ContextHelp, "F1", "shift F1", "meta F1")
                .Bind(NextError, "alt PAGE_DOWN")
                .Bind(PreviousError, "alt PAGE_UP")
                .Bind(NextErrorInSolution, "alt shift PAGE_DOWN")
                .Bind(PreviousErrorInSolution, "alt shift PAGE_UP")
                .Bind(NextOccurrence, "meta alt DOWN")
                .Bind(PreviousOccurrence, "meta alt UP")
                .Bind(InspectThis, "meta alt shift A")
                .Bind(RunInspectionByName, "meta alt shift I")
                .Bind(OpenInNewWindow, "shift F4")
                .Bind(SoftWrap, "meta E , W", "meta E , meta W")
                .Bind(ShowWhitespaces, "meta R , W", "meta R , meta W")
                .Bind(IncreaseFontSize, "control shift PERIOD")
                .Bind(DecreaseFontSize, "control shift COMMA")
                .Bind(NextProjectWindow, "meta alt BACK_QUOTE")
                .Bind(PreviousProjectWindow, "meta shift alt BACK_QUOTE");
        }
        return keymap
            .Bind(OpenSolution, "control shift O")
            .Bind(OpenFile, "control O")
            .Bind(NewProject, "control shift N")
            .Bind(NewItem, "control N")
            .Bind(Save, "control S")
            .Bind(SaveAll, "control shift S")
            .Bind(CloseTab, "control F4")
            .Bind(NextTab, "alt RIGHT")
            .Bind(PreviousTab, "alt LEFT")
            .Bind(GoToFile, "control shift T")
            .Bind(GoToLine, "control G")
            .Bind(GoToSymbol, "control shift alt T")
            .Bind(GoToEverything, "shift , shift", "control T")
            .Bind(FindAction, "control shift A")
            .Bind(FindInFiles, "control shift F")
            .Bind(RecentFiles, "control COMMA")
            .Bind(RecentChangedFiles, "control shift COMMA")
            .Bind(RecentLocations, "control shift E")
            .Bind(LastEditLocation, "shift control BACK_SPACE")
            .Bind(ToggleBookmark, "control K , K", "control K , control K")
            .Bind(NextBookmark, "control K , N", "control K , control N")
            .Bind(PreviousBookmark, "control K , P", "control K , control P")
            .Bind(ShowBookmarks, "control K , W", "control K , control W", "control BACK_QUOTE", "alt 2")
            .Bind(ReplaceInFiles, "control shift H")
            .Bind(ShowSettings, "control alt S")
            .Bind(ShowNuGet, "alt 7", "alt shift 7")
            .Bind(FileStructure, "alt BACK_SLASH")
            .Bind(JumpToNavigationBar, "control F2")
            .Bind(GoToRelated, "control alt F7")
            .Bind(Find, "control F", "alt F3")
            .Bind(Replace, "control H")
            .Bind(FindNext, "F3", "control alt PAGE_DOWN", "alt shift SLASH")
            .Bind(FindPrevious, "shift F3", "control alt PAGE_UP")
            .Bind(FindWordAtCaret, "control F3")
            .Bind(FindPreviousWordAtCaret, "control shift F3")
            .Bind(IncrementalSearch, "control I")
            .Bind(FocusExplorer, "alt 1", "control alt L")
            .Bind(SelectOpenedFile, "alt shift L")
            .Bind(CopyPath, "control shift C")
            .Bind(OpenInBrowser, "control alt F2", "alt F2")
            .Bind(Build, "control shift B")
            .Bind(BuildSelected, "control shift F7")
            .Bind(RunProgram, "control F5")
            .Bind(Debug, "alt F5")
            .Bind(Stop, "shift F5")
            .Bind(Rerun, "control shift F5")
            .Bind(RunHere, "control alt F5")
            .Bind(ShowBuild, "alt 0")
            .Bind(ShowRun, "alt 4")
            .Bind(ShowFind, "alt 3", "control alt F12")
            .Bind(ShowDebug, "alt 5")
            .Bind(ShowProblems, "alt 6")
            .Bind(ToggleBreakpoint, "F9")
            .Bind(ToggleTemporaryBreakpoint, "control alt shift F8")
            .Bind(ToggleBreakpointEnabled, "control F9")
            .Bind(Resume, "F5")
            .Bind(Pause, "control PAUSE", "shift control P", "control alt CANCEL")
            .Bind(StepOver, "F10")
            .Bind(StepInto, "F11")
            .Bind(SmartStepInto, "shift F7")
            .Bind(FormCodeOnly, "F7")
            .Bind(StepOut, "shift F11")
            .Bind(RunToCursor, "control F10")
            .Bind(SetNextStatement, "control shift F10")
            .Bind(ApplyHotReloadChanges, "alt F10")
            .Bind(ExtendSelection, "control W", "shift alt EQUALS", "control alt RIGHT")
            .Bind(CallHierarchy, "control alt H")
            .Bind(TypeHierarchy, "control E , H", "control E , control H")
            .Bind(ShrinkSelection, "control shift W", "shift alt MINUS", "control alt LEFT")
            .Bind(ShowExecutionPoint, "alt MULTIPLY")
            .Bind(AttachToProcess, "control alt P")
            .Bind(ReattachToProcess, "alt shift P")
            .Bind(Evaluate, "shift F9")
            .Bind(QuickEvaluate, "control alt F8", "alt button1")
            .Bind(ShowContextMenu, "shift F10", "CONTEXT_MENU")
            .Bind(EditBreakpoint, "alt F9")
            .Bind(ViewBreakpoints, "control alt B")
            .Bind(MuteBreakpoints, "control alt shift F10")
            .Bind(RunTests, "control U , R", "control U , control R")
            .Bind(DebugTests, "control U , D", "control U , control D")
            .Bind(RerunTests, "control U , U", "control U , control U")
            .Bind(RerunFailedTests, "control U , F", "control U , control F")
            .Bind(CoverAllTests, "control U , K", "control U , control K")
            .Bind(RunAllTests, "control U , L", "control U , control L")
            .Bind(RunTestsUntilFailure, "control U , W", "control U , control W")
            .Bind(StopTests, "control U , S", "control U , control S")
            .Bind(ShowTests, "alt 8", "alt shift 8")
            .Bind(ShowStructure, "control alt F")
            .Bind(MaximizeToolWindow, "control shift QUOTE")
            .Bind(ResetZoom, "alt shift 0")
            .Bind(FullScreen, "alt shift ENTER")
            .Bind(LastToolWindow, "control alt BACK_SPACE", "alt shift F6")
            .Bind(CloseToolTab, "control shift F4")
            .Bind(HideAllToolWindows, "control shift F12")
            .Bind(HideToolWindow, "shift ESCAPE")
            .Bind(Commit, "control alt K")
            .Bind(Push, "control shift K")
            .Bind(NextChange, "shift control alt N")
            .Bind(PreviousChange, "shift control alt P")
            .Bind(RollbackLines, "control alt Z")
            .Bind(Stage, "control alt A")
            .Bind(DiffSettings, "control shift D")
            .Bind(ShowGit, "alt 9")
            .Bind(Branches, "control shift BACK_QUOTE")
            .Bind(ShowTerminal, "control alt 1")
            .Bind(UpdateProject, "control alt W")
            .Bind(Back, "control MINUS", "control SUBTRACT", "button4")
            .Bind(Forward, "control shift MINUS", "control shift SUBTRACT", "button5")
            .Bind(Complete, "control SPACE", "control J")
            .Bind(QuickFix, "alt ENTER", "control PERIOD", "alt shift F10")
            .Bind(Rename, "control R , R", "control R , control R")
            .Bind(GoToDeclaration, "F12", "control button1", "button2")
            .Bind(GoToImplementation, "control F12")
            .Bind(DerivedSymbols, "alt END")
            .Bind(GoToTypeDeclaration, "control shift F11", "control shift button1")
            .Bind(BaseSymbols, "alt HOME")
            .Bind(FindUsages, "shift F12")
            .Bind(ShowUsages, "shift alt F12")
            .Bind(HighlightUsages, "shift alt F11")
            .Bind(Reformat, "control alt ENTER", "control K , F", "control K , control F", "control K , D", "control K , control D")
            .Bind(ParameterInfo, "shift control SPACE")
            .Bind(CodeCleanup, "control E , C", "control E , control C", "control E , F", "control E , control F")
            .Bind(RefactorThis, "control shift R")
            // Ctrl+N is New's (NewElement), and Alt+Insert, which Rider gives both, is Generate's in the editor.
            .Bind(Generate, "alt INSERT")
            .Bind(ExtractMethod, "control R , M", "control R , control M")
            .Bind(IntroduceVariable, "control R , V", "control R , control V")
            .Bind(Inline, "control R , I", "control R , control I")
            .Bind(SurroundWith, "control E , U", "control E , control U", "control K , S", "control K , control S")
            .Bind(CompleteStatement, "control shift ENTER")
            .Bind(OptimizeUsings, "control R , G", "control R , control G", "control alt O")
            .Bind(SafeDelete, "control R , D", "control R , control D", "alt DELETE")
            .Bind(IntroduceField, "control R , F", "control R , control F")
            .Bind(IntroduceParameter, "control R , P", "control R , control P")
            .Bind(EncapsulateField, "control R , E", "control R , control E")
            .Bind(ChangeSignature, "control R , S", "control R , control S")
            .Bind(Move, "control R , O", "control R , control O")
            .Bind(QuickDocumentation, "control K , I", "control K , control I", "control shift F1")
            .Bind(ContextHelp, "F1", "shift F1")
            .Bind(NextError, "alt PAGE_DOWN")
            .Bind(PreviousError, "alt PAGE_UP")
            .Bind(NextErrorInSolution, "alt shift PAGE_DOWN")
            .Bind(PreviousErrorInSolution, "alt shift PAGE_UP")
            .Bind(NextOccurrence, "control alt DOWN", "F8")
            .Bind(PreviousOccurrence, "control alt UP", "shift F8")
            .Bind(InspectThis, "control alt shift A")
            .Bind(RunInspectionByName, "control alt shift I")
            .Bind(OpenInNewWindow, "shift F4")
            .Bind(SoftWrap, "control E , W", "control E , control W")
            .Bind(ShowWhitespaces, "control R , W", "control R , control W")
            .Bind(NextProjectWindow, "control alt CLOSE_BRACKET")
            .Bind(PreviousProjectWindow, "control alt OPEN_BRACKET");
    }

    /// <summary>Rider's VSCode and VSCode OSX keymaps, with what they take from $default and Mac OS X 10.5+. A key IntelliJ
    /// gives two actions, told apart by where it is pressed, goes to one: F5 to Resume (Debug with nothing debugged), Ctrl+D
    /// to Select Next Occurrence (not Show Diff), Ctrl+Shift+F8 to View Breakpoints; else the keymap's own over the one it
    /// inherits: Ctrl+; L to Rerun, Ctrl+Shift+W to Close Solution, macOS's Ctrl+Shift+R to Refactor This and Alt+Shift+F5
    /// to Previous Change (not Run All Tests, Shrink Selection, Run Tests and Attach to Process).</summary>
    private static Keymap VSCode(Keymap keymap)
    {
        if (OperatingSystem.IsMacOS())
        {
            return keymap
                .Bind(OpenSolution, "control shift O")
                .Bind(OpenFile, "meta O")
                // VS Code's Ctrl+W, Switch Window; Cmd+Q is the application menu's Quit, as in the Visual Studio keymap.
                .Bind(NextProjectWindow, "control W")
                .Bind(PreviousProjectWindow, "meta alt shift BACK_QUOTE")
                .Bind(Save, "meta S")
                .Bind(SaveAll, "meta alt S")
                .Bind(CloseTab, "meta W")
                .Bind(NextTab, "meta shift CLOSE_BRACKET", "meta alt RIGHT")
                .Bind(PreviousTab, "meta shift OPEN_BRACKET", "meta alt LEFT")
                .Bind(GoToFile, "meta P")
                .Bind(GoToLine, "control G")
                .Bind(GoToSymbol, "meta T")
                .Bind(GoToEverything, "shift , shift")
                .Bind(FileStructure, "meta alt O", "meta shift O")
                .Bind(JumpToNavigationBar, "meta shift SEMICOLON")
                .Bind(GoToRelated, "control meta UP")
                .Bind(FindAction, "F1", "meta shift P", "meta shift A")
                .Bind(FindInFiles, "meta shift F")
                .Bind(RecentFiles, "meta E")
                .Bind(LastEditLocation, "meta K , meta Q")
                .Bind(ReplaceInFiles, "meta shift H")
                .Bind(ShowSettings, "meta COMMA")
                .Bind(ShowNuGet, "meta alt 7")
                .Bind(Find, "meta F")
                .Bind(Replace, "meta alt F")
                .Bind(FindNext, "meta G", "F3", "meta K , meta D")
                // Its third, Cmd+Shift+F5, is VS Code's Restart, Rerun here.
                .Bind(FindPrevious, "meta shift G", "shift F3")
                .Bind(FindInSelection, "control alt E")
                .Bind(FocusExplorer, "meta shift E")
                .Bind(SelectOpenedFile, "meta K , E")
                .Bind(NewFile, "meta N")
                .Bind(CopyPath, "meta alt C", "meta K , P")
                .Bind(RevealInFileManager, "meta K , R", "meta alt R")
                .Bind(NextErrorInSolution, "alt F2")
                .Bind(PreviousErrorInSolution, "alt shift F2")
                .Bind(Build, "meta shift B")
                .Bind(RunProgram, "control F5")
                .Bind(Stop, "shift F5")
                .Bind(Rerun, "meta SEMICOLON , L", "meta shift F5")
                .Bind(ShowRun, "meta shift U")
                .Bind(ShowProblems, "meta shift M")
                .Bind(ShowFind, "meta 3")
                .Bind(ShowDebug, "meta shift D", "meta shift Y")
                .Bind(ShowBookmarks, "meta 2")
                .Bind(ShowContainers, "meta 8")
                .Bind(HideToolWindow, "meta J")
                .Bind(Back, "control MINUS", "button4")
                .Bind(Forward, "control shift MINUS", "button5")
                .Bind(Complete, "meta I", "alt ESCAPE", "control SPACE")
                .Bind(QuickFix, "meta PERIOD", "alt ENTER")
                .Bind(Rename, "F2")
                .Bind(GoToDeclaration, "F12", "meta button1", "button2")
                .Bind(GoToTypeDeclaration, "control shift B", "shift meta button1")
                .Bind(DerivedSymbols, "meta F12")
                .Bind(FindUsages, "alt shift F12")
                .Bind(ShowUsages, "shift F12")
                .Bind(QuickEvaluate, "meta alt F8")
                .Bind(HighlightUsages, "meta shift F7")
                .Bind(Reformat, "alt shift F")
                .Bind(ReformatWithPrettier, "meta alt shift P")
                .Bind(RefactorThis, "control shift R")
                .Bind(Generate, "control ENTER")
                .Bind(ExtractMethod, "meta alt M")
                .Bind(IntroduceVariable, "meta alt V")
                .Bind(Inline, "meta alt N")
                .Bind(ParameterInfo, "meta shift SPACE")
                .Bind(SurroundWith, "meta alt J")
                .Bind(OptimizeUsings, "alt shift O")
                .Bind(IntroduceParameter, "meta alt P")
                .Bind(ChangeSignature, "meta F6")
                .Bind(QuickDocumentation, "meta K , meta I", "control button2")
                .Bind(ContextHelp, "meta shift F1", "shift F1")
                .Bind(NextError, "alt F8")
                .Bind(PreviousError, "shift F8", "alt shift F8")
                .Bind(InspectThis, "meta alt shift A")
                .Bind(RunInspectionByName, "meta alt shift I")
                .Bind(ToggleBreakpoint, "F9")
                .Bind(ToggleTemporaryBreakpoint, "meta alt shift F8")
                .Bind(Resume, "F5")
                .Bind(Pause, "F6")
                .Bind(StepOver, "F10")
                .Bind(StepInto, "F11", "F7")
                .Bind(SmartStepInto, "shift F7")
                .Bind(StepOut, "shift F11")
                .Bind(RunToCursor, "alt F9")
                .Bind(SetNextStatement, "meta alt shift F9")
                .Bind(ExtendSelection, "meta control shift RIGHT", "control shift RIGHT")
                .Bind(CallHierarchy, "alt shift H")
                .Bind(TypeHierarchy, "control H")
                .Bind(ShrinkSelection, "meta control shift LEFT")
                .Bind(ShowExecutionPoint, "alt F10")
                .Bind(ReattachToProcess, "meta alt shift F5")
                .Bind(ShowContextMenu, "shift F10")
                .Bind(RunTests, "meta SEMICOLON , R", "meta SEMICOLON , meta R")
                .Bind(DebugTests, "meta SEMICOLON , D", "meta SEMICOLON , meta D", "control shift D")
                .Bind(RunAllTests, "meta SEMICOLON , meta L")
                .Bind(RunTestsUntilFailure, "meta SEMICOLON , W", "meta SEMICOLON , meta W")
                .Bind(RerunTests, "meta SEMICOLON , T", "meta SEMICOLON , meta T")
                .Bind(RerunFailedTests, "meta SEMICOLON , F", "meta SEMICOLON , meta F")
                .Bind(StopTests, "meta SEMICOLON , S", "meta SEMICOLON , meta S")
                .Bind(CoverAllTests, "meta SEMICOLON , K", "meta SEMICOLON , meta K")
                .Bind(ShowTests, "meta alt 8")
                .Bind(ShowStructure, "meta 7")
                .Bind(SplitRight, "meta BACK_SLASH")
                .Bind(MoveToOppositeGroup, "meta control RIGHT")
                .Bind(OpenInNewWindow, "meta K , O")
                .Bind(MarkdownPreview, "meta K , V")
                .Bind(PreviewOnly, "meta shift V")
                .Bind(ReopenClosedTab, "meta shift T")
                .Bind(PinTab, "meta K , shift ENTER")
                .Bind(CloseOtherTabs, "meta alt T", "meta K , U")
                .Bind(CloseAllTabs, "meta K , meta W")
                .Bind(SoftWrap, "alt Z")
                .Bind(IncreaseFontSize, "meta EQUALS", "control shift PERIOD")
                .Bind(DecreaseFontSize, "meta MINUS", "control shift COMMA")
                .Bind(CloseSolution, "meta K , F", "meta shift W")
                .Bind(ShowTerminal, "control BACK_QUOTE")
                .Bind(MaximizeToolWindow, "meta shift QUOTE")
                .Bind(ZoomIn, "control alt EQUALS")
                .Bind(ZoomOut, "control alt MINUS")
                .Bind(ResetZoom, "control alt 0")
                .Bind(FullScreen, "control meta F")
                .Bind(NextSplit, "alt TAB")
                .Bind(PreviousSplit, "alt shift TAB")
                .Bind(HideSideWindows, "meta B")
                .Bind(ViewBreakpoints, "meta shift F8")
                .Bind(ShowCommit, "meta 0")
                .Bind(NextChange, "alt F3", "alt F5")
                .Bind(PreviousChange, "alt shift F3", "alt shift F5")
                .Bind(RollbackLines, "meta alt Z")
                .Bind(Stage, "meta alt A")
                .Bind(ShowGit, "control shift G")
                .Bind(RecentChanges, "alt shift C");
        }
        return keymap
            .Bind(OpenSolution, "control K , control O")
            .Bind(OpenFile, "control O")
            // VS Code's Ctrl+W closes the editor here, its Switch Window macOS's Ctrl+W; Next Project Window has no key.
            .Bind(Save, "control S")
            .Bind(SaveAll, "control K , S")
            .Bind(CloseTab, "control W")
            .Bind(NextTab, "control PAGE_DOWN")
            .Bind(PreviousTab, "control PAGE_UP")
            .Bind(GoToFile, "control P")
            .Bind(GoToLine, "control G")
            .Bind(GoToSymbol, "control T")
            .Bind(GoToEverything, "shift , shift", "F1", "control shift A")
            .Bind(FileStructure, "control shift O")
            .Bind(JumpToNavigationBar, "control shift SEMICOLON")
            .Bind(GoToRelated, "control alt HOME")
            .Bind(FindAction, "control shift P")
            .Bind(FindInFiles, "control shift F")
            .Bind(RecentFiles, "control E")
            .Bind(LastEditLocation, "control K , control Q")
            .Bind(ReplaceInFiles, "control shift H")
            .Bind(ShowSettings, "control COMMA")
            .Bind(ShowNuGet, "alt shift 7")
            .Bind(Find, "control F")
            .Bind(Replace, "control H")
            .Bind(FindNext, "F3", "control K , control D")
            .Bind(FindPrevious, "shift F3", "control shift F3")
            .Bind(FindInSelection, "control alt E")
            .Bind(FocusExplorer, "control shift E")
            .Bind(SelectOpenedFile, "control K , E")
            .Bind(CopyPath, "shift alt C", "control K , P")
            .Bind(RevealInFileManager, "shift alt R", "control K , R")
            .Bind(NextErrorInSolution, "alt F2")
            .Bind(PreviousErrorInSolution, "alt shift F2")
            .Bind(Build, "control shift B")
            .Bind(RunProgram, "control F5")
            .Bind(Stop, "shift F5")
            .Bind(Rerun, "control SEMICOLON , L", "control shift F5")
            .Bind(ShowRun, "control shift U")
            .Bind(ShowProblems, "control shift M")
            .Bind(ShowFind, "alt 3")
            .Bind(ShowDebug, "control shift Y", "control shift D")
            .Bind(ShowBookmarks, "alt 2")
            .Bind(ShowContainers, "alt 8")
            .Bind(HideToolWindow, "control J")
            .Bind(Back, "alt LEFT", "button4")
            .Bind(Forward, "alt RIGHT", "button5")
            .Bind(Complete, "control I", "control SPACE")
            .Bind(QuickFix, "control PERIOD")
            .Bind(Rename, "F2")
            .Bind(GoToDeclaration, "F12", "control button1")
            .Bind(GoToTypeDeclaration, "shift control button1")
            .Bind(DerivedSymbols, "control F12")
            .Bind(FindUsages, "alt shift F12")
            .Bind(ShowUsages, "shift F12")
            .Bind(QuickEvaluate, "control alt F8")
            .Bind(HighlightUsages, "control shift F7")
            .Bind(Reformat, "alt shift F")
            .Bind(ReformatWithPrettier, "control alt shift P")
            .Bind(RefactorThis, "control shift R")
            .Bind(Generate, "alt INSERT")
            .Bind(ExtractMethod, "control alt M")
            .Bind(IntroduceVariable, "control alt V")
            .Bind(Inline, "control alt N")
            .Bind(ParameterInfo, "control shift SPACE")
            .Bind(SurroundWith, "control alt J", "control alt T")
            .Bind(OptimizeUsings, "alt shift O")
            .Bind(SafeDelete, "alt DELETE")
            .Bind(IntroduceField, "control alt F")
            .Bind(IntroduceParameter, "control alt P")
            .Bind(ChangeSignature, "control F6")
            .Bind(QuickDocumentation, "control K , control I")
            .Bind(ContextHelp, "shift F1")
            .Bind(NextError, "alt F8")
            .Bind(PreviousError, "alt shift F8", "shift F8")
            .Bind(InspectThis, "control alt shift A")
            .Bind(RunInspectionByName, "control alt shift I")
            .Bind(ToggleBreakpoint, "F9")
            .Bind(ToggleTemporaryBreakpoint, "control alt shift F8")
            .Bind(Resume, "F5")
            .Bind(Pause, "F6")
            .Bind(StepOver, "F10")
            .Bind(StepInto, "F11")
            .Bind(SmartStepInto, "shift F7")
            .Bind(StepOut, "shift F11")
            .Bind(RunToCursor, "alt F9")
            .Bind(SetNextStatement, "control alt shift F9")
            .Bind(ExtendSelection, "alt shift RIGHT")
            .Bind(CallHierarchy, "alt shift H")
            .Bind(ShowExecutionPoint, "alt F10")
            .Bind(AttachToProcess, "control alt F5")
            .Bind(ReattachToProcess, "control alt shift F5")
            .Bind(ShowContextMenu, "shift F10", "CONTEXT_MENU")
            .Bind(RunTests, "control SEMICOLON , R", "control SEMICOLON , control R", "control shift F10")
            .Bind(DebugTests, "control SEMICOLON , D", "control SEMICOLON , control D")
            .Bind(RunAllTests, "control SEMICOLON , control L")
            .Bind(RunTestsUntilFailure, "control SEMICOLON , W", "control SEMICOLON , control W")
            .Bind(RerunTests, "control SEMICOLON , T", "control SEMICOLON , control T")
            .Bind(RerunFailedTests, "control SEMICOLON , F", "control SEMICOLON , control F")
            .Bind(StopTests, "control SEMICOLON , S", "control SEMICOLON , control S")
            .Bind(CoverAllTests, "control SEMICOLON , K", "control SEMICOLON , control K")
            .Bind(ShowTests, "alt shift 8")
            .Bind(ShowStructure, "alt 7")
            .Bind(SplitRight, "control BACK_SLASH")
            .Bind(MoveToOppositeGroup, "control alt RIGHT")
            .Bind(OpenInNewWindow, "control K , O")
            .Bind(MarkdownPreview, "control K , V")
            .Bind(PreviewOnly, "control shift V")
            .Bind(ReopenClosedTab, "control shift T")
            .Bind(PinTab, "control K , shift ENTER")
            .Bind(CloseOtherTabs, "control K , U")
            .Bind(CloseAllTabs, "control K , control W")
            .Bind(SoftWrap, "alt Z")
            .Bind(IncreaseFontSize, "control EQUALS", "alt shift PERIOD")
            .Bind(DecreaseFontSize, "control MINUS", "alt shift COMMA")
            .Bind(CloseSolution, "control K , F", "control shift W")
            .Bind(ShowTerminal, "control BACK_QUOTE")
            .Bind(MaximizeToolWindow, "control shift QUOTE")
            .Bind(ZoomIn, "alt shift EQUALS")
            .Bind(ZoomOut, "alt shift MINUS")
            .Bind(ResetZoom, "alt shift 0")
            .Bind(NextSplit, "control K , control RIGHT")
            .Bind(PreviousSplit, "control K , control LEFT")
            .Bind(HideSideWindows, "control B")
            .Bind(CloseToolTab, "control shift F4")
            .Bind(ViewBreakpoints, "control shift F8")
            .Bind(ShowCommit, "alt 0")
            .Bind(Branches, "control shift BACK_QUOTE")
            .Bind(NextChange, "alt F5")
            .Bind(PreviousChange, "alt shift F5")
            .Bind(RollbackLines, "control alt Z")
            .Bind(Stage, "control alt A")
            .Bind(ShowGit, "control shift G");
    }

    /// <summary>IntelliJ IDEA's $default and Mac OS X 10.5+ keymaps, with what Rider's descriptors add (its tests' Ctrl+;
    /// chords, Open Solution's Ctrl+Shift+O); Go to Symbol takes Go to Class's keys too, and Search Everywhere is a double
    /// Shift. A key IntelliJ gives two actions by place goes to one: Ctrl+Shift+F10 (macOS's Ctrl+Shift+R and D) to the
    /// tests, not Run and Debug Here; Ctrl+Shift+F8 to View Breakpoints; Alt+Insert (Cmd+N) to Generate, not New Item; the
    /// Mac's Cmd+R to Replace, not Rerun, and Cmd+T to Update Project, not the terminal's New Session.</summary>
    private static Keymap IntelliJ(Keymap keymap, bool mac)
    {
        if (mac)
        {
            // Cmd+Q, Exit's here, is the application menu's Quit, as in the other keymaps.
            return keymap
                .Bind(OpenSolution, "control shift O")
                .Bind(NextProjectWindow, "meta alt BACK_QUOTE")
                .Bind(PreviousProjectWindow, "meta alt shift BACK_QUOTE")
                .Bind(SaveAll, "meta S")
                .Bind(CloseTab, "meta W")
                .Bind(NextTab, "meta shift CLOSE_BRACKET", "control RIGHT")
                .Bind(PreviousTab, "meta shift OPEN_BRACKET", "control LEFT")
                .Bind(GoToFile, "meta shift O")
                .Bind(GoToLine, "meta L")
                .Bind(GoToSymbol, "meta O", "meta alt O")
                .Bind(GoToEverything, "shift , shift")
                .Bind(FileStructure, "meta F12")
                .Bind(JumpToNavigationBar, "alt HOME")
                .Bind(GoToRelated, "control meta UP")
                .Bind(FindAction, "meta shift A")
                .Bind(FindInFiles, "meta shift F")
                .Bind(RecentFiles, "meta E")
                .Bind(RecentLocations, "meta shift E")
                .Bind(LastEditLocation, "meta shift BACK_SPACE")
                .Bind(ToggleBookmark, "F3")
                .Bind(ShowBookmarks, "meta F3", "meta 2")
                .Bind(ReplaceInFiles, "meta shift R")
                .Bind(ShowSettings, "meta COMMA")
                .Bind(ShowNuGet, "meta alt 7")
                .Bind(Find, "meta F")
                .Bind(Replace, "meta R")
                .Bind(FindNext, "meta G")
                .Bind(FindPrevious, "meta shift G")
                .Bind(FindInSelection, "control alt E")
                .Bind(FocusExplorer, "meta 1")
                .Bind(CopyPath, "meta shift C")
                .Bind(NextErrorInSolution, "alt F2")
                .Bind(PreviousErrorInSolution, "alt shift F2")
                .Bind(NextOccurrence, "meta alt DOWN")
                .Bind(PreviousOccurrence, "meta alt UP")
                .Bind(Build, "meta F9")
                .Bind(RunProgram, "control R")
                .Bind(Debug, "control D")
                .Bind(Stop, "meta F2")
                .Bind(ShowRun, "meta 4")
                .Bind(ShowFind, "meta 3")
                .Bind(ShowDebug, "meta 5")
                .Bind(ShowProblems, "meta 6")
                .Bind(ShowStructure, "meta 7")
                .Bind(ShowContainers, "meta 8")
                .Bind(ShowTests, "meta alt 8")
                .Bind(ShowGit, "meta 9")
                .Bind(ShowCommit, "meta 0")
                .Bind(ShowTerminal, "alt F12")
                .Bind(HideToolWindow, "shift ESCAPE")
                .Bind(HideAllToolWindows, "meta shift F12")
                .Bind(MaximizeToolWindow, "meta shift QUOTE")
                .Bind(ZoomIn, "control alt EQUALS")
                .Bind(ZoomOut, "control alt MINUS")
                .Bind(ResetZoom, "control alt 0")
                .Bind(FullScreen, "control meta F")
                .Bind(NextSplit, "alt TAB")
                .Bind(PreviousSplit, "alt shift TAB")
                .Bind(LastToolWindow, "F12")
                .Bind(CloseToolTab, "control shift F4")
                .Bind(Back, "meta OPEN_BRACKET", "meta alt LEFT", "button4")
                .Bind(Forward, "meta CLOSE_BRACKET", "meta alt RIGHT", "button5")
                .Bind(Complete, "control SPACE")
                .Bind(QuickFix, "alt ENTER")
                .Bind(Rename, "shift F6")
                .Bind(GoToDeclaration, "meta B", "meta button1", "button2")
                .Bind(GoToTypeDeclaration, "meta shift B", "control shift B", "meta shift button1")
                .Bind(BaseSymbols, "meta U")
                .Bind(DerivedSymbols, "meta alt B", "meta alt button1")
                .Bind(FindUsages, "alt F7")
                .Bind(ShowUsages, "meta alt F7")
                .Bind(HighlightUsages, "meta shift F7")
                .Bind(Reformat, "meta alt L")
                .Bind(ReformatWithPrettier, "meta alt shift P")
                .Bind(RefactorThis, "control T")
                .Bind(Generate, "meta N", "control ENTER")
                .Bind(ExtractMethod, "meta alt M")
                .Bind(IntroduceVariable, "meta alt V")
                .Bind(Inline, "meta alt N")
                .Bind(ParameterInfo, "meta P")
                .Bind(SurroundWith, "meta alt T", "meta alt J")
                .Bind(CompleteStatement, "meta shift ENTER")
                .Bind(OptimizeUsings, "control alt O")
                .Bind(SafeDelete, "meta DELETE")
                .Bind(IntroduceField, "meta alt F")
                .Bind(IntroduceParameter, "meta alt P")
                .Bind(ChangeSignature, "meta F6")
                .Bind(Move, "F6")
                .Bind(QuickDocumentation, "F1", "control J", "control button2")
                .Bind(ContextHelp, "meta shift F1", "shift F1")
                .Bind(NextError, "F2")
                .Bind(PreviousError, "shift F2")
                .Bind(InspectThis, "meta alt shift A")
                .Bind(RunInspectionByName, "meta alt shift I")
                .Bind(ToggleBreakpoint, "meta F8")
                .Bind(ToggleTemporaryBreakpoint, "meta alt shift F8")
                .Bind(Resume, "meta alt R", "F9")
                .Bind(StepOver, "F8")
                .Bind(StepInto, "F7")
                .Bind(SmartStepInto, "shift F7")
                .Bind(StepOut, "shift F8")
                .Bind(RunToCursor, "alt F9")
                .Bind(SetNextStatement, "meta alt shift F9")
                .Bind(ExtendSelection, "alt UP")
                .Bind(ShrinkSelection, "alt DOWN")
                .Bind(CallHierarchy, "control alt H")
                .Bind(TypeHierarchy, "control H")
                .Bind(ShowExecutionPoint, "alt F10")
                .Bind(AttachToProcess, "alt shift F5")
                .Bind(ReattachToProcess, "meta alt shift F5")
                .Bind(Evaluate, "alt F8")
                .Bind(QuickEvaluate, "meta alt F8", "alt button1")
                .Bind(ViewBreakpoints, "meta shift F8")
                .Bind(RunTests, "meta SEMICOLON , R", "meta SEMICOLON , meta R", "control shift R")
                .Bind(DebugTests, "meta SEMICOLON , D", "meta SEMICOLON , meta D", "control shift D")
                .Bind(RunAllTests, "meta SEMICOLON , L", "meta SEMICOLON , meta L")
                .Bind(RunTestsUntilFailure, "meta SEMICOLON , W", "meta SEMICOLON , meta W")
                .Bind(RerunTests, "meta SEMICOLON , T", "meta SEMICOLON , meta T")
                .Bind(RerunFailedTests, "meta SEMICOLON , F", "meta SEMICOLON , meta F")
                .Bind(StopTests, "meta SEMICOLON , S", "meta SEMICOLON , meta S")
                .Bind(CoverAllTests, "meta SEMICOLON , K", "meta SEMICOLON , meta K")
                .Bind(OpenInNewWindow, "shift F4")
                .Bind(IncreaseFontSize, "control shift PERIOD")
                .Bind(DecreaseFontSize, "control shift COMMA")
                .Bind(RestoreDefaultLayout, "shift F12")
                .Bind(Commit, "meta K")
                .Bind(Push, "meta shift K")
                .Bind(UpdateProject, "meta T")
                .Bind(NextChange, "control alt shift DOWN")
                .Bind(PreviousChange, "control alt shift UP")
                .Bind(RollbackLines, "meta alt Z")
                .Bind(Stage, "meta alt A")
                .Bind(DiffSettings, "meta shift D")
                .Bind(RecentChanges, "alt shift C");
        }
        return keymap
            .Bind(OpenSolution, "control shift O")
            .Bind(NextProjectWindow, "control alt CLOSE_BRACKET")
            .Bind(PreviousProjectWindow, "control alt OPEN_BRACKET")
            .Bind(SaveAll, "control S")
            .Bind(CloseTab, "control F4")
            .Bind(NextTab, "alt RIGHT")
            .Bind(PreviousTab, "alt LEFT")
            .Bind(GoToFile, "control shift N")
            .Bind(GoToLine, "control G")
            .Bind(GoToSymbol, "control N", "control alt shift N")
            .Bind(GoToEverything, "shift , shift")
            .Bind(FileStructure, "control F12")
            .Bind(JumpToNavigationBar, "alt HOME")
            .Bind(GoToRelated, "control alt HOME")
            .Bind(FindAction, "control shift A")
            .Bind(FindInFiles, "control shift F")
            .Bind(RecentFiles, "control E")
            .Bind(RecentLocations, "control shift E")
            .Bind(LastEditLocation, "control shift BACK_SPACE")
            .Bind(ToggleBookmark, "F11")
            .Bind(ShowBookmarks, "shift F11", "alt 2")
            .Bind(ReplaceInFiles, "control shift R")
            .Bind(ShowSettings, "control alt S")
            .Bind(ShowNuGet, "alt shift 7")
            .Bind(Find, "control F", "alt F3")
            .Bind(Replace, "control R")
            .Bind(FindNext, "F3", "control L")
            .Bind(FindPrevious, "shift F3", "control shift L")
            .Bind(FindWordAtCaret, "control F3")
            .Bind(FindPreviousWordAtCaret, "control shift F3")
            .Bind(FindInSelection, "control alt E")
            .Bind(FocusExplorer, "alt 1")
            .Bind(CopyPath, "control shift C")
            .Bind(NextErrorInSolution, "alt F2")
            .Bind(PreviousErrorInSolution, "alt shift F2")
            .Bind(NextOccurrence, "control alt DOWN")
            .Bind(PreviousOccurrence, "control alt UP")
            .Bind(Build, "control F9")
            .Bind(RunProgram, "shift F10")
            .Bind(Debug, "shift F9")
            .Bind(Stop, "control F2")
            .Bind(Rerun, "control F5")
            .Bind(ShowRun, "alt 4")
            .Bind(ShowFind, "alt 3")
            .Bind(ShowDebug, "alt 5")
            .Bind(ShowProblems, "alt 6")
            .Bind(ShowStructure, "alt 7")
            .Bind(ShowContainers, "alt 8")
            .Bind(ShowTests, "alt shift 8")
            .Bind(ShowGit, "alt 9")
            .Bind(ShowCommit, "alt 0")
            .Bind(ShowTerminal, "alt F12")
            .Bind(HideToolWindow, "shift ESCAPE")
            .Bind(HideAllToolWindows, "control shift F12")
            .Bind(MaximizeToolWindow, "control shift QUOTE")
            .Bind(ZoomIn, "alt shift EQUALS")
            .Bind(ZoomOut, "alt shift MINUS")
            .Bind(ResetZoom, "alt shift 0")
            .Bind(LastToolWindow, "F12")
            .Bind(CloseToolTab, "control shift F4")
            .Bind(Back, "control alt LEFT", "button4")
            .Bind(Forward, "control alt RIGHT", "button5")
            .Bind(Complete, "control SPACE")
            .Bind(QuickFix, "alt ENTER")
            .Bind(Rename, "shift F6")
            .Bind(GoToDeclaration, "control B", "control button1")
            .Bind(GoToTypeDeclaration, "control shift B", "control shift button1")
            .Bind(BaseSymbols, "control U")
            .Bind(DerivedSymbols, "control alt B", "control alt button1")
            .Bind(FindUsages, "alt F7")
            .Bind(ShowUsages, "control alt F7")
            .Bind(HighlightUsages, "control shift F7")
            .Bind(Reformat, "control alt L")
            .Bind(ReformatWithPrettier, "control alt shift P")
            .Bind(RefactorThis, "control alt shift T")
            .Bind(Generate, "alt INSERT")
            .Bind(ExtractMethod, "control alt M")
            .Bind(IntroduceVariable, "control alt V")
            .Bind(Inline, "control alt N")
            .Bind(ParameterInfo, "control P")
            .Bind(SurroundWith, "control alt T", "control alt J")
            .Bind(CompleteStatement, "control shift ENTER")
            .Bind(OptimizeUsings, "control alt O")
            .Bind(SafeDelete, "alt DELETE")
            .Bind(IntroduceField, "control alt F")
            .Bind(IntroduceParameter, "control alt P")
            .Bind(ChangeSignature, "control F6")
            .Bind(Move, "F6")
            .Bind(QuickDocumentation, "control Q", "alt button2")
            .Bind(ContextHelp, "F1", "shift F1")
            .Bind(NextError, "F2")
            .Bind(PreviousError, "shift F2")
            .Bind(InspectThis, "control alt shift A")
            .Bind(RunInspectionByName, "control alt shift I")
            .Bind(ToggleBreakpoint, "control F8")
            .Bind(ToggleTemporaryBreakpoint, "control alt shift F8")
            .Bind(Resume, "F9")
            .Bind(StepOver, "F8")
            .Bind(StepInto, "F7")
            .Bind(SmartStepInto, "shift F7")
            .Bind(StepOut, "shift F8")
            .Bind(RunToCursor, "alt F9")
            .Bind(SetNextStatement, "control alt shift F9")
            .Bind(ExtendSelection, "control W")
            .Bind(ShrinkSelection, "control shift W")
            .Bind(CallHierarchy, "control alt H")
            .Bind(TypeHierarchy, "control H")
            .Bind(ShowExecutionPoint, "alt F10")
            .Bind(AttachToProcess, "control alt F5")
            .Bind(ReattachToProcess, "control alt shift F5")
            .Bind(Evaluate, "alt F8")
            .Bind(QuickEvaluate, "control alt F8", "alt button1")
            .Bind(ShowContextMenu, "CONTEXT_MENU")
            .Bind(ViewBreakpoints, "control shift F8")
            .Bind(RunTests, "control SEMICOLON , R", "control SEMICOLON , control R", "control shift F10")
            .Bind(DebugTests, "control SEMICOLON , D", "control SEMICOLON , control D")
            .Bind(RunAllTests, "control SEMICOLON , L", "control SEMICOLON , control L")
            .Bind(RunTestsUntilFailure, "control SEMICOLON , W", "control SEMICOLON , control W")
            .Bind(RerunTests, "control SEMICOLON , T", "control SEMICOLON , control T")
            .Bind(RerunFailedTests, "control SEMICOLON , F", "control SEMICOLON , control F")
            .Bind(StopTests, "control SEMICOLON , S", "control SEMICOLON , control S")
            .Bind(CoverAllTests, "control SEMICOLON , K", "control SEMICOLON , control K")
            .Bind(OpenInNewWindow, "shift F4")
            .Bind(IncreaseFontSize, "alt shift PERIOD")
            .Bind(DecreaseFontSize, "alt shift COMMA")
            .Bind(RestoreDefaultLayout, "shift F12")
            .Bind(Commit, "control K")
            .Bind(Push, "control shift K")
            .Bind(UpdateProject, "control T")
            .Bind(Branches, "control shift BACK_QUOTE")
            .Bind(NextChange, "control alt shift DOWN")
            .Bind(PreviousChange, "control alt shift UP")
            .Bind(RollbackLines, "control alt Z")
            .Bind(Stage, "control alt A")
            .Bind(DiffSettings, "control shift D")
            .Bind(RecentChanges, "alt shift C");
    }

    /// <summary>Rider's Emacs keymap's own lists of the IDE's actions over $default's, each in place of what $default gives
    /// it and taken from any action that had a key of it, as the keymap's own list goes before its parent's: Find's
    /// Ctrl+Alt+S from Settings, Ctrl+K (Cut to Line End) from Commit. Its Ctrl+X and Escape chords (Ctrl+X, Ctrl+S to Save
    /// All, Esc, X to Find Action) are chords as any; Reformat Code, Safe Delete, Introduce Field, Recent Files, Derived
    /// Symbols, Previous Project Window and the font size in every editor have none.</summary>
    private static Keymap Emacs(Keymap keymap)
    {
        Keymap emacs = EmacsOwn(keymap);
        // The Mac's Cmd+S, W and , which Rider's Emacs leaves out (Cmd+Q is the application menu's Quit in every keymap).
        return !OperatingSystem.IsMacOS() ? emacs : emacs
            .Bind(Save, "meta S")
            .Bind(CloseTab, "meta W")
            .Bind(ShowSettings, "meta COMMA");
    }

    private static Keymap EmacsOwn(Keymap keymap) => keymap
        // Split Line's Ctrl+Enter in $default, which Emacs gives Ctrl+O alone.
        .Own(DatabaseRun, "control ENTER")
        .Own(FindAction, "alt X", "ESCAPE , X")
        .Own(Find, "control alt S", "alt F3", "control S")
        .Own(FindNext, "F3", "alt S")
        .Own(FindPrevious, "shift F3", "alt R", "control R")
        .Own(Replace, "shift alt 5")
        .Own(FindUsages, "alt F7", "shift alt S")
        .Own(GoToDeclaration, "alt PERIOD", "control alt G", "ESCAPE , PERIOD", "control button1")
        .Own(GoToSymbol, "shift alt G", "control alt shift N")
        .Own(GoToFile, "control X , control F")
        .Own(GoToLine, "alt G")
        .Own(Switcher, "control X , B")
        .Own(SwitcherBackward)
        .Own(NextError, "F2", "control X , BACK_QUOTE")
        .Own(PreviousError, "shift F2", "shift control X , BACK_QUOTE")
        .Own(Complete, "alt SLASH")
        .Own(ParameterInfo, "shift alt P")
        .Own(ExtendSelection, "control alt W")
        .Own(SaveAll, "control X , control S")
        .Own(NextTab, "alt RIGHT", "control X , N")
        .Own(PreviousTab, "alt LEFT", "control X , P")
        .Own(CloseTab, "control F4", "control X , K", "control X , 0")
        .Own(CloseAllTabs, "control X , control C")
        .Own(SplitRight, "control X , 3")
        .Own(SplitDown, "control X , 2")
        .Own(UnsplitAll, "control X , 1")
        .Own(NextSplit, "control X , O")
        .Own(NextProjectWindow, "control X , control O")
        .Own(PreviousProjectWindow)
        .Own(Reformat)
        .Own(SafeDelete)
        .Own(IntroduceField)
        .Own(RecentFiles)
        .Own(DerivedSymbols)
        .Own(IncreaseFontSize)
        .Own(DecreaseFontSize);
}
