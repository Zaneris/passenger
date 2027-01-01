namespace Passenger.App.Mcp;

/// <summary>Each MCP tool's name, as an agent calls it: what its [McpServerTool] declares and what the tests call, so a
/// misspelt one is a build error.</summary>
[IdentifierHome]
public static class McpTools
{
    public const string AppBindingErrors = "app_binding_errors";
    public const string AppClick = "app_click";
    public const string AppDetails = "app_details";
    public const string AppKey = "app_key";
    public const string AppScreenshot = "app_screenshot";
    public const string AppScroll = "app_scroll";
    public const string AppTree = "app_tree";
    public const string AppType = "app_type";
    public const string ApplyCodeAction = "apply_code_action";
    public const string BreakpointSet = "breakpoint_set";
    public const string Build = "build";
    public const string Clones = "clones";
    public const string CodeActions = "code_actions";
    public const string CodeUsages = "code_usages";
    public const string ContainerAction = "container_action";
    public const string ContainerExec = "container_exec";
    public const string Containers = "containers";
    public const string Database = "database";
    public const string DebugAttach = "debug_attach";
    public const string DebugContinue = "debug_continue";
    public const string DebugEvaluate = "debug_evaluate";
    public const string DebugInput = "debug_input";
    public const string DebugPause = "debug_pause";
    public const string DebugSetNextStatement = "debug_set_next_statement";
    public const string DebugStart = "debug_start";
    public const string DebugState = "debug_state";
    public const string DebugStep = "debug_step";
    public const string Definition = "definition";
    public const string Dependencies = "dependencies";
    public const string Diagnostics = "diagnostics";
    public const string Edit = "edit";
    public const string EditorText = "editor_text";
    public const string EngineEditor = "engine_editor";
    public const string FindInFiles = "find_in_files";
    public const string FindSymbol = "find_symbol";
    public const string Format = "format";
    public const string HotReload = "hot_reload";
    public const string IdeAction = "ide_action";
    public const string IdeActions = "ide_actions";
    public const string LocalHistory = "local_history";
    public const string LocalHistoryLabel = "local_history_label";
    public const string LocalHistoryRevert = "local_history_revert";
    public const string NugetInstall = "nuget_install";
    public const string NugetSearch = "nuget_search";
    public const string Open = "open";
    public const string Outline = "outline";
    public const string Output = "output";
    public const string Profile = "profile";
    public const string Refactor = "refactor";
    public const string Rename = "rename";
    public const string ReplaceInFiles = "replace_in_files";
    public const string RequestFullAccess = "request_full_access";
    public const string Run = "run";
    public const string SaveAll = "save_all";
    public const string Settings = "settings";
    public const string SettingsSet = "settings_set";
    public const string Stop = "stop";
    public const string SymbolInfo = "symbol_info";
    public const string Telemetry = "telemetry";
    public const string TerminalRun = "terminal_run";
    public const string TestsList = "tests_list";
    public const string TestsRun = "tests_run";
    public const string UiDesign = "ui_design";
    public const string UiShow = "ui_show";
    public const string VcsCheckout = "vcs_checkout";
    public const string VcsCommit = "vcs_commit";
    public const string VcsLog = "vcs_log";
    public const string VcsResolve = "vcs_resolve";
    public const string VcsStash = "vcs_stash";
    public const string VcsStatus = "vcs_status";
    public const string Workspace = "workspace";

    /// <summary>The names tools had before, each with the tool that does its work now and how what it was given is given there:
    /// one called by an agent that learned it is answered with them (<see cref="McpHost.AnswerFormer"/>), never run, as what it
    /// was given may mean another thing.</summary>
    public static IReadOnlyDictionary<string, (string Tool, string Given)> Former { get; } = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["hierarchy"] = (CodeUsages, "direction callers, which was what it did unasked, callees, supertypes, subtypes or implementations; the rest as before"),
        ["usages"] = (CodeUsages, "all as before"),
    };

    /// <summary>The tools that mean something only beside a person, on their window (<c>--mcp-attach</c>): asking them for
    /// every tool at once. An agent's own Passenger (<c>--mcp</c>), which asks nobody, lists the rest.</summary>
    public static IReadOnlySet<string> AttachedOnly { get; } = new HashSet<string>(StringComparer.Ordinal) { RequestFullAccess };

    /// <summary>The parameters by which a call names a file or folder, whatever tool has them, each with whether a relative
    /// path is one: a project and a dependency map's node are names too, so only a full path there is a place. The worktree
    /// they lie in is the one the call is answered about (<see cref="WorktreeRouter"/>); vcs_commit's lines name files as
    /// its keys.</summary>
    public static IReadOnlyDictionary<string, bool> Places { get; } = new Dictionary<string, bool>(StringComparer.Ordinal)
    {
        ["path"] = true,
        ["paths"] = true,
        ["lines"] = true,
        ["within"] = true,
        ["directory"] = true,
        ["project"] = false,
        ["node"] = false,
    };

    /// <summary>The tools whose call is the open folder's whatever worktree a path it names lies in: open, which chooses what is
    /// open; the debugger's places, which are a debugged program's, built anywhere; and Local History, which the Passenger
    /// that saw a file's versions keeps.</summary>
    public static IReadOnlySet<string> OfTheOpenFolder { get; } =
        new HashSet<string>(StringComparer.Ordinal) { Open, BreakpointSet, DebugContinue, DebugSetNextStatement, LocalHistory, LocalHistoryRevert };

    /// <summary>The tools whose answer is of no folder's code: a program's that runs, an app's shown, a database's, a feed's, or
    /// Passenger's own.</summary>
    public static IReadOnlySet<string> OfNoFolder { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        Open, RequestFullAccess, SaveAll, Settings, SettingsSet, IdeActions, Output, Stop, Telemetry, Database, NugetSearch, Containers, ContainerExec, ContainerAction,
        AppScreenshot, AppTree, AppDetails, AppClick, AppType, AppKey, AppScroll, AppBindingErrors,
        DebugAttach, DebugState, DebugContinue, DebugStep, DebugPause, DebugSetNextStatement, DebugInput, DebugEvaluate,
    };

    /// <summary>The IDE's actions a tool does for an agent, each with that tool, so an agent has one way to do each thing:
    /// ide_action refuses them naming the tool, and ide_actions leaves them out. The tool takes a path, a name or a place
    /// where the action takes the person's caret, tab or chosen row, and answers what it came to.</summary>
    public static IReadOnlyDictionary<string, string> Covered { get; } = Covering(
        (Build, [AppActions.Build, AppActions.Publish]),
        (Run, [AppActions.RunProgram, AppActions.RunInTerminal]),
        (DebugStart, [AppActions.Debug, AppActions.DebugInTerminal]),
        (Profile, [AppActions.Profile, AppActions.ProfileInTerminal, AppActions.AttachProfiler]),
        (Stop, [AppActions.StopAll, AppActions.Detach]),
        (SaveAll, [AppActions.SaveAll]),
        (Format, [AppActions.Reformat]),
        (Rename, [AppActions.Rename]),
        (Refactor, [AppActions.ChangeSignature, AppActions.Move, AppActions.SafeDelete, AppActions.ExtractInterface, AppActions.PullMembersUp,
            AppActions.PushMembersDown, AppActions.IntroduceField, AppActions.IntroduceParameter, AppActions.EncapsulateField,
            AppActions.OptimizeUsings, AppActions.CodeCleanup]),
        (Definition, [AppActions.GoToDeclaration]),
        (CodeUsages, [AppActions.FindUsages, AppActions.ShowUsages, AppActions.CallHierarchy, AppActions.TypeHierarchy, AppActions.GoToImplementation]),
        (SymbolInfo, [AppActions.QuickDocumentation]),
        (FindSymbol, [AppActions.GoToSymbol]),
        (Outline, [AppActions.FileStructure]),
        (FindInFiles, [AppActions.FindInFiles]),
        (ReplaceInFiles, [AppActions.ReplaceInFiles]),
        (Diagnostics, [AppActions.RunInspectionByName]),
        (Clones, [AppActions.FindClones]),
        (Open, [AppActions.OpenFolder, AppActions.OpenSolution, AppActions.OpenFile]),
        (BreakpointSet, [AppActions.ToggleBreakpoint, AppActions.ToggleTemporaryBreakpoint, AppActions.ToggleMethodBreakpoint, AppActions.ToggleSnapshotPoint]),
        (DebugContinue, [AppActions.Resume, AppActions.RunToCursor]),
        (DebugPause, [AppActions.Pause]),
        (DebugStep, [AppActions.StepOver, AppActions.StepInto, AppActions.StepOut, AppActions.StepBack, AppActions.StepForward]),
        (DebugSetNextStatement, [AppActions.SetNextStatement]),
        (DebugEvaluate, [AppActions.Evaluate, AppActions.QuickEvaluate]),
        (DebugAttach, [AppActions.AttachToProcess]),
        (HotReload, [AppActions.ApplyHotReloadChanges]),
        (TestsRun, [AppActions.RunAllTests, AppActions.CoverAllTests]),
        (VcsCommit, [AppActions.Commit, AppActions.CommitAndPush]),
        (VcsCheckout, [AppActions.NewBranch]),
        (VcsStash, [AppActions.Stash, AppActions.Unstash]),
        (LocalHistoryLabel, [AppActions.PutLabel]),
        (ContainerAction, [AppActions.ContainerStart, AppActions.ContainerStop, AppActions.ContainerRestart, AppActions.ContainerRemove]),
        (SettingsSet, [AppActions.ShowSettings]));

    private static Dictionary<string, string> Covering(params (string Tool, string[] Actions)[] tools) =>
        tools.SelectMany(tool => tool.Actions.Select(action => (Action: action, tool.Tool))).ToDictionary(c => c.Action, c => c.Tool, StringComparer.Ordinal);

    /// <summary>The tools a window whose folder is not trusted refuses, each with why: those that run the open folder's code
    /// (build it, run, debug, test or profile its programs, restore its packages, apply Hot Reload to them, type any
    /// command in a shell there, or act in Godot's editor or the Unity Editor, which run the project's own scripts as a
    /// scene changes, <see cref="Refusals.Untrusted"/>), and nuget_search, which asks the feeds the folder's nuget.config
    /// names (<see cref="Refusals.UntrustedFeeds"/>).</summary>
    public static IReadOnlyDictionary<string, string> Untrusted { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Build] = Refusals.Untrusted.English,
        [Run] = Refusals.Untrusted.English,
        [DebugStart] = Refusals.Untrusted.English,
        [TestsRun] = Refusals.Untrusted.English,
        [Profile] = Refusals.Untrusted.English,
        [HotReload] = Refusals.Untrusted.English,
        [NugetInstall] = Refusals.Untrusted.English,
        [TerminalRun] = Refusals.Untrusted.English,
        [EngineEditor] = Refusals.Untrusted.English,
        [NugetSearch] = Refusals.UntrustedFeeds.English,
    };
}
