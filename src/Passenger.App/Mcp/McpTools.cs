namespace Passenger.App.Mcp;

/// <summary>Each MCP tool's name, as an agent calls it: what its [McpServerTool] declares and what the tests call, so a
/// misspelt one is a build error.</summary>
[IdentifierHome]
public static class McpTools
{
    public const string UiElement = "ui_element";
    public const string CodeApplyFix = "code_apply_fix";
    public const string DebugBreakpoint = "debug_breakpoint";
    public const string ProjectBuild = "project_build";
    public const string CodeDuplicates = "code_duplicates";
    public const string CodeFixes = "code_fixes";
    public const string CodeUsages = "code_usages";
    public const string ContainerAct = "container_act";
    public const string ContainerList = "container_list";
    public const string DatabaseRead = "database_read";
    public const string DebugEvaluate = "debug_evaluate";
    public const string RunInput = "run_input";
    public const string DebugStart = "debug_start";
    public const string DebugState = "debug_state";
    public const string DebugStep = "debug_step";
    public const string CodeDefinition = "code_definition";
    public const string CodeDependencies = "code_dependencies";
    public const string CodeProblems = "code_problems";
    public const string CodeEdit = "code_edit";
    public const string CodeRead = "code_read";
    public const string EngineEdit = "engine_edit";
    public const string CodeFindText = "code_find_text";
    public const string CodeFindSymbol = "code_find_symbol";
    public const string RunHotReload = "run_hot_reload";
    public const string IdeAction = "ide_action";
    public const string IdeFind = "ide_find";
    public const string HistoryList = "history_list";
    public const string HistoryLabel = "history_label";
    public const string HistoryRevert = "history_revert";
    public const string NugetInstall = "nuget_install";
    public const string NugetSearch = "nuget_search";
    public const string IdeOpen = "ide_open";
    public const string CodeOutline = "code_outline";
    public const string RunOutput = "run_output";
    public const string RunProfile = "run_profile";
    public const string CodeRefactor = "code_refactor";
    public const string CodeRename = "code_rename";
    public const string IdeFullAccess = "ide_full_access";
    public const string RunStart = "run_start";
    public const string CodeSaveAll = "code_save_all";
    public const string IdeSet = "ide_set";
    public const string RunStop = "run_stop";
    public const string CodeSymbol = "code_symbol";
    public const string RunTelemetry = "run_telemetry";
    public const string TerminalRun = "terminal_run";
    public const string TestList = "test_list";
    public const string TestRun = "test_run";
    public const string UiDesign = "ui_design";
    public const string UiTree = "ui_tree";
    public const string UiUse = "ui_use";
    public const string UiShow = "ui_show";
    public const string GitAct = "git_act";
    public const string GitStatus = "git_status";
    public const string GitCommit = "git_commit";
    public const string IdeWorkspace = "ide_workspace";

    /// <summary>The names tools had before, each with the tool that does its work now and how what it was given is given there:
    /// one called by an agent that learned it is answered with them (<see cref="McpHost.AnswerFormer"/>), never run, as what it
    /// was given may mean another thing.</summary>
    public static IReadOnlyDictionary<string, (string Tool, string Given)> Former { get; } = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
    {
        ["app_binding_errors"] = (CodeProblems, "bindings true; app as before"),
        ["app_click"] = (UiUse, "action click; the rest as before"),
        ["app_details"] = (UiElement, "all as before"),
        ["app_key"] = (UiUse, "action key; the rest as before"),
        ["app_screenshot"] = (UiShow, "all as before, control as element, and no path"),
        ["app_scroll"] = (UiUse, "action scroll; the rest as before"),
        ["app_tree"] = (UiTree, "all as before"),
        ["app_type"] = (UiUse, "action type; the rest as before"),
        ["app_windows"] = (UiTree, "no control, as its answer begins with the windows; app as before"),
        ["apply_code_action"] = (CodeApplyFix, "all as before"),
        ["breakpoint_set"] = (DebugBreakpoint, "all as before"),
        ["build"] = (ProjectBuild, "all as before"),
        ["clones"] = (CodeDuplicates, "all as before"),
        ["code_actions"] = (CodeFixes, "all as before"),
        ["container_action"] = (ContainerAct, "all as before"),
        ["container_exec"] = (ContainerAct, "action exec; the rest as before"),
        ["containers"] = (ContainerList, "all as before"),
        ["database"] = (DatabaseRead, "all as before"),
        ["debug_attach"] = (DebugStart, "attach true; the rest as before"),
        ["debug_continue"] = (DebugStep, "kind continue; the rest as before"),
        ["debug_input"] = (RunInput, "all as before"),
        ["debug_pause"] = (DebugStep, "kind pause; the rest as before"),
        ["debug_set_next_statement"] = (DebugStep, "kind jump; the rest as before"),
        ["definition"] = (CodeDefinition, "all as before"),
        ["dependencies"] = (CodeDependencies, "all as before"),
        ["diagnostics"] = (CodeProblems, "all as before, but that severity takes in what is severer"),
        ["edit"] = (CodeEdit, "all as before"),
        ["editor_text"] = (CodeRead, "all as before"),
        ["engine_editor"] = (EngineEdit, "all as before"),
        ["find_in_files"] = (CodeFindText, "all as before"),
        ["find_symbol"] = (CodeFindSymbol, "all as before"),
        ["format"] = (CodeRefactor, "kind reformat; path as before"),
        ["godot_editor"] = (EngineEdit, "all as before"),
        ["hierarchy"] = (CodeUsages, "direction callers, which was what it did unasked, callees, supertypes, subtypes or implementations; the rest as before"),
        ["hot_reload"] = (RunHotReload, "all as before"),
        ["ide_actions"] = (IdeFind, "all as before"),
        ["local_history"] = (HistoryList, "all as before"),
        ["local_history_label"] = (HistoryLabel, "all as before"),
        ["local_history_revert"] = (HistoryRevert, "all as before"),
        ["open"] = (IdeOpen, "all as before"),
        ["outline"] = (CodeOutline, "all as before"),
        ["output"] = (RunOutput, "all as before"),
        ["profile"] = (RunProfile, "all as before"),
        ["refactor"] = (CodeRefactor, "all as before"),
        ["rename"] = (CodeRename, "all as before"),
        ["replace_in_files"] = (CodeEdit, "everywhere true, text as oldText and replacement as newText; the rest as before"),
        ["request_full_access"] = (IdeFullAccess, "all as before"),
        ["run"] = (RunStart, "all as before"),
        ["save_all"] = (CodeSaveAll, "all as before"),
        ["settings"] = (IdeFind, "what settings"),
        ["settings_set"] = (IdeSet, "all as before"),
        ["stop"] = (RunStop, "all as before"),
        ["symbol_info"] = (CodeSymbol, "all as before"),
        ["telemetry"] = (RunTelemetry, "all as before"),
        ["tests_list"] = (TestList, "all as before"),
        ["tests_run"] = (TestRun, "all as before"),
        ["usages"] = (CodeUsages, "all as before"),
        ["vcs_checkout"] = (GitAct, "action checkout; the rest as before"),
        ["vcs_commit"] = (GitCommit, "all as before"),
        ["vcs_log"] = (GitStatus, "what log; the rest as before"),
        ["vcs_resolve"] = (GitAct, "action resolve; the rest as before"),
        ["vcs_stash"] = (GitAct, "action stash for push, pop, apply or drop, the rest as before; git_status lists them, what stashes"),
        ["vcs_status"] = (GitStatus, "all as before"),
        ["workspace"] = (IdeWorkspace, "all as before"),
    };

    /// <summary>What an agent's own rules by the names before are read against (<see cref="Agents.AgentRules"/>).</summary>
    public static Agents.AgentRenames Renames { get; } = new(Former.ToDictionary(was => was.Key, was => was.Value.Tool, StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal) { DebugStart, DebugStep }, new HashSet<string>(StringComparer.Ordinal) { "app_windows", "godot_editor" });

    /// <summary>What a person's yes to a tool of a name before is kept under now: the tool that does its work and, of one that does
    /// several kinds, that kind alone (<see cref="ToolsInWords.AllowedAs"/>), so a yes covers what it did when it was given.</summary>
    public static IReadOnlyDictionary<string, string> FormerlyAsked { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["app_click"] = $"{UiUse} click",
        ["app_key"] = $"{UiUse} key",
        ["app_scroll"] = $"{UiUse} scroll",
        ["app_type"] = $"{UiUse} type",
        ["apply_code_action"] = CodeApplyFix,
        ["breakpoint_set"] = DebugBreakpoint,
        ["build"] = ProjectBuild,
        ["container_action"] = ContainerAct,
        ["container_exec"] = $"{ContainerAct} exec",
        ["debug_attach"] = $"{DebugStart} attach",
        ["debug_input"] = RunInput,
        ["edit"] = CodeEdit,
        ["engine_editor"] = EngineEdit,
        ["format"] = $"{CodeRefactor} reformat",
        ["hot_reload"] = RunHotReload,
        ["local_history_revert"] = HistoryRevert,
        ["open"] = IdeOpen,
        ["profile"] = RunProfile,
        ["refactor"] = CodeRefactor,
        ["rename"] = CodeRename,
        ["replace_in_files"] = $"{CodeEdit} everywhere",
        ["request_full_access"] = IdeFullAccess,
        ["run"] = RunStart,
        ["save_all"] = CodeSaveAll,
        ["settings_set"] = IdeSet,
        ["stop"] = RunStop,
        ["tests_run"] = TestRun,
        ["vcs_checkout"] = $"{GitAct} checkout",
        ["vcs_commit"] = GitCommit,
        ["vcs_resolve"] = $"{GitAct} resolve",
        ["vcs_stash"] = $"{GitAct} stash",
    };

    /// <summary>The tools that mean something only beside a person, on their window (<c>--mcp-attach</c>): asking them for
    /// every tool at once. An agent's own Passenger (<c>--mcp</c>), which asks nobody, lists the rest.</summary>
    public static IReadOnlySet<string> AttachedOnly { get; } = new HashSet<string>(StringComparer.Ordinal) { IdeFullAccess };

    /// <summary>The parameters by which a call names a file or folder, whatever tool has them, each with whether a relative
    /// path is one: a project and a dependency map's node are names too, so only a full path there is a place. The worktree
    /// they lie in is the one the call is answered about (<see cref="WorktreeRouter"/>); git_commit's lines name files as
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
        new HashSet<string>(StringComparer.Ordinal) { IdeOpen, DebugBreakpoint, DebugStep, HistoryList, HistoryRevert };

    /// <summary>The tools whose answer is of no folder's code: a program's that runs, an app's shown, a database's, a feed's, or
    /// Passenger's own.</summary>
    public static IReadOnlySet<string> OfNoFolder { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        IdeOpen, IdeFullAccess, CodeSaveAll, IdeSet, IdeFind, RunOutput, RunStop, RunTelemetry, DatabaseRead, NugetSearch, ContainerList, ContainerAct,
        UiTree, UiElement, UiUse,
        DebugState, DebugStep, RunInput, DebugEvaluate,
    };

    /// <summary>The IDE's actions a tool does for an agent, each with that tool, so an agent has one way to do each thing:
    /// ide_action refuses them naming the tool, and ide_find leaves them out. The tool takes a path, a name or a place
    /// where the action takes the person's caret, tab or chosen row, and answers what it came to.</summary>
    public static IReadOnlyDictionary<string, string> Covered { get; } = Covering(
        (ProjectBuild, [AppActions.Build, AppActions.Publish]),
        (RunStart, [AppActions.RunProgram, AppActions.RunInTerminal]),
        (DebugStart, [AppActions.Debug, AppActions.DebugInTerminal, AppActions.AttachToProcess]),
        (RunProfile, [AppActions.Profile, AppActions.ProfileInTerminal, AppActions.AttachProfiler]),
        (RunStop, [AppActions.StopAll, AppActions.Detach]),
        (CodeSaveAll, [AppActions.SaveAll]),
        (CodeRename, [AppActions.Rename]),
        (CodeRefactor, [AppActions.Reformat, AppActions.ChangeSignature, AppActions.Move, AppActions.SafeDelete, AppActions.ExtractInterface, AppActions.PullMembersUp,
            AppActions.PushMembersDown, AppActions.IntroduceField, AppActions.IntroduceParameter, AppActions.EncapsulateField,
            AppActions.OptimizeUsings, AppActions.CodeCleanup]),
        (CodeDefinition, [AppActions.GoToDeclaration]),
        (CodeUsages, [AppActions.FindUsages, AppActions.ShowUsages, AppActions.CallHierarchy, AppActions.TypeHierarchy, AppActions.GoToImplementation]),
        (CodeSymbol, [AppActions.QuickDocumentation]),
        (CodeFindSymbol, [AppActions.GoToSymbol]),
        (CodeOutline, [AppActions.FileStructure]),
        (CodeFindText, [AppActions.FindInFiles]),
        (CodeEdit, [AppActions.ReplaceInFiles]),
        (CodeProblems, [AppActions.RunInspectionByName]),
        (CodeDuplicates, [AppActions.FindClones]),
        (IdeOpen, [AppActions.OpenFolder, AppActions.OpenSolution, AppActions.OpenFile]),
        (DebugBreakpoint, [AppActions.ToggleBreakpoint, AppActions.ToggleTemporaryBreakpoint, AppActions.ToggleMethodBreakpoint, AppActions.ToggleSnapshotPoint]),
        (DebugStep, [AppActions.Resume, AppActions.RunToCursor, AppActions.Pause, AppActions.SetNextStatement, AppActions.StepOver, AppActions.StepInto, AppActions.StepOut, AppActions.StepBack, AppActions.StepForward]),
        (DebugEvaluate, [AppActions.Evaluate, AppActions.QuickEvaluate]),
        (RunHotReload, [AppActions.ApplyHotReloadChanges]),
        (TestRun, [AppActions.RunAllTests, AppActions.CoverAllTests]),
        (GitCommit, [AppActions.Commit, AppActions.CommitAndPush]),
        (GitAct, [AppActions.NewBranch, AppActions.Stash, AppActions.Unstash]),
        (HistoryLabel, [AppActions.PutLabel]),
        (ContainerAct, [AppActions.ContainerStart, AppActions.ContainerStop, AppActions.ContainerRestart, AppActions.ContainerRemove]),
        (IdeSet, [AppActions.ShowSettings]));

    private static Dictionary<string, string> Covering(params (string Tool, string[] Actions)[] tools) =>
        tools.SelectMany(tool => tool.Actions.Select(action => (Action: action, tool.Tool))).ToDictionary(c => c.Action, c => c.Tool, StringComparer.Ordinal);

    /// <summary>The tools a window whose folder is not trusted refuses, each with why: those that run the open folder's code
    /// (build it, run, debug, test or profile its programs, restore its packages, apply Hot Reload to them, type any
    /// command in a shell there, or act in Godot's editor or the Unity Editor, which run the project's own scripts as a
    /// scene changes, <see cref="Refusals.Untrusted"/>), and nuget_search, which asks the feeds the folder's nuget.config
    /// names (<see cref="Refusals.UntrustedFeeds"/>).</summary>
    public static IReadOnlyDictionary<string, string> Untrusted { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ProjectBuild] = Refusals.Untrusted.English,
        [RunStart] = Refusals.Untrusted.English,
        [DebugStart] = Refusals.Untrusted.English,
        [TestRun] = Refusals.Untrusted.English,
        [RunProfile] = Refusals.Untrusted.English,
        [RunHotReload] = Refusals.Untrusted.English,
        [NugetInstall] = Refusals.Untrusted.English,
        [TerminalRun] = Refusals.Untrusted.English,
        [EngineEdit] = Refusals.Untrusted.English,
        [NugetSearch] = Refusals.UntrustedFeeds.English,
    };
}
