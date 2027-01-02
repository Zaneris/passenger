using Passenger.App.CSharp;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>An agent's tools in the person's words, which the question about a call (<see cref="AgentToolDialog"/>), the
/// status bar and Settings' Agents page show, while agents keep reading each tool's own title and parameter names: what
/// each tool that changes something does, and each argument a tool that asks takes, named by its meaning, one name for
/// one meaning wherever a parameter's name means it, a tool whose parameter means something else naming it apart
/// (<see cref="NamedIn"/>). McpAttachTests holds every such tool and argument to having its words here.</summary>
public static class ToolsInWords
{
    /// <summary>What a tool that changes something does, or a kind of its work (<see cref="Work"/>), as it follows "wants
    /// to"; null for one that changes nothing.</summary>
    public static Words? Does(string work) => Done.GetValueOrDefault(work)
        ?? (work.EndsWith(InOwnWindows, StringComparison.Ordinal) ? Does(work[..^InOwnWindows.Length]) : Done.GetValueOrDefault(work.Split(' ')[0]));

    /// <summary>What a tool does, kind by kind where each has words of its own: all that a yes to the whole tool covers.</summary>
    public static IEnumerable<Words> AllOf(string tool)
    {
        List<Words> kinds = [.. Done.Where(work => work.Key.StartsWith($"{tool} ", StringComparison.Ordinal)).Select(work => work.Value).DistinctBy(words => words.English)];
        // The words for the whole tool name its other kinds, where it has any.
        return Done.TryGetValue(tool, out Words? whole) && !(kinds.Count > 0 && tool is McpTools.UiUse or McpTools.GitAct) ? [whole, .. kinds] : kinds;
    }

    /// <summary>What a person's yes to a call is kept under: its work (<see cref="Work"/>), so it covers what the question said and no
    /// other kind of the tool's; every kind on stashes as one, and input to Passenger's own windows apart.</summary>
    public static string AllowedAs(string tool, IEnumerable<(string Name, JsonElement Value)> arguments, bool ownWindows)
    {
        string work = Work(tool, arguments);
        string kept = Done.TryGetValue(work, out Words? does) && does.English == AgentToolWords.VcsStash.English ? $"{McpTools.GitAct} stash" : work;
        return ownWindows ? kept + InOwnWindows : kept;
    }

    private const string InOwnWindows = $" {PassengerTools.OwnWindows}";

    /// <summary>The work a call asks of its tool: of one that does several kinds, the tool and the kind asked, where that has words
    /// of its own, else the tool.</summary>
    public static string Work(string tool, IEnumerable<(string Name, JsonElement Value)> arguments) =>
        tool == McpTools.DebugStart && PassengerTools.Attaches(arguments) ? $"{tool} {Attach}"
            : tool == McpTools.CodeEdit && PassengerTools.ReplacesEverywhere(arguments) ? $"{tool} {Everywhere}" : KindOf(tool, arguments) is { } kind ? $"{tool} {kind.Value.GetString()!.Trim().ToLowerInvariant()}" : tool;

    /// <summary>The argument that says the kind of work, where the work's words say it already.</summary>
    public static (string Name, JsonElement Value)? KindOf(string tool, IEnumerable<(string Name, JsonElement Value)> arguments)
    {
        foreach ((string Name, JsonElement Value) argument in arguments)
        {
            if (argument is { Name: "action" or "kind", Value.ValueKind: JsonValueKind.String } && Done.ContainsKey($"{tool} {argument.Value.GetString()!.Trim().ToLowerInvariant()}"))
            {
                return argument;
            }
        }
        return null;
    }

    /// <summary>An argument of a tool's call, by the person's name for what it means there; null for one with none.</summary>
    public static Words? Argument(string tool, string parameter) => NamedIn.GetValueOrDefault((tool, parameter)) ?? Named.GetValueOrDefault(parameter);

    private const string Attach = "attach";
    private const string Everywhere = "everywhere";

    private static readonly Dictionary<string, Words> Done = new(StringComparer.Ordinal)
    {
        [McpTools.CodeApplyFix] = AgentToolWords.ApplyCodeAction,
        [McpTools.DebugBreakpoint] = AgentToolWords.BreakpointSet,
        [McpTools.ProjectBuild] = AgentToolWords.Build,
        [McpTools.ContainerAct] = AgentToolWords.ContainerAction,
        [$"{McpTools.ContainerAct} exec"] = AgentToolWords.ContainerExec,
        [$"{McpTools.DebugStart} {Attach}"] = AgentToolWords.DebugAttach,
        [$"{McpTools.DebugStep} continue"] = AgentToolWords.DebugContinue,
        [McpTools.DebugEvaluate] = AgentToolWords.DebugEvaluate,
        [McpTools.RunInput] = AgentToolWords.DebugInput,
        [$"{McpTools.DebugStep} pause"] = AgentToolWords.DebugPause,
        [$"{McpTools.DebugStep} jump"] = AgentToolWords.DebugSetNextStatement,
        [McpTools.DebugStart] = AgentToolWords.DebugStart,
        [McpTools.DebugStep] = AgentToolWords.DebugStep,
        [McpTools.CodeEdit] = AgentToolWords.Edit,
        [McpTools.EngineEdit] = AgentToolWords.EngineEditor,
        [$"{McpTools.CodeRefactor} reformat"] = AgentToolWords.Format,
        [McpTools.RunHotReload] = AgentToolWords.HotReload,
        [McpTools.IdeAction] = AgentToolWords.IdeAction,
        [McpTools.HistoryLabel] = AgentToolWords.LocalHistoryLabel,
        [McpTools.HistoryRevert] = AgentToolWords.LocalHistoryRevert,
        [McpTools.NugetInstall] = AgentToolWords.NugetInstall,
        [McpTools.IdeOpen] = AgentToolWords.Open,
        [McpTools.RunProfile] = AgentToolWords.Profile,
        [McpTools.CodeRefactor] = AgentToolWords.Refactor,
        [McpTools.CodeRename] = AgentToolWords.Rename,
        [$"{McpTools.CodeEdit} {Everywhere}"] = AgentToolWords.ReplaceInFiles,
        [McpTools.IdeFullAccess] = AgentToolWords.RequestFullAccess,
        [McpTools.RunStart] = AgentToolWords.Run,
        [McpTools.CodeSaveAll] = AgentToolWords.SaveAll,
        [McpTools.IdeSet] = AgentToolWords.SettingsSet,
        [McpTools.RunStop] = AgentToolWords.Stop,
        [McpTools.TerminalRun] = AgentToolWords.TerminalRun,
        [McpTools.TestRun] = AgentToolWords.TestsRun,
        [McpTools.UiDesign] = AgentToolWords.UiDesign,
        [McpTools.UiUse] = AgentToolWords.UiUse,
        [$"{McpTools.UiUse} click"] = AgentToolWords.AppClick,
        [$"{McpTools.UiUse} key"] = AgentToolWords.AppKey,
        [$"{McpTools.UiUse} scroll"] = AgentToolWords.AppScroll,
        [$"{McpTools.UiUse} type"] = AgentToolWords.AppType,
        [McpTools.GitAct] = AgentToolWords.GitAct,
        [$"{McpTools.GitAct} checkout"] = AgentToolWords.VcsCheckout,
        [McpTools.GitCommit] = AgentToolWords.VcsCommit,
        [$"{McpTools.GitAct} resolve"] = AgentToolWords.VcsResolve,
        [$"{McpTools.GitAct} apply"] = AgentToolWords.VcsStash,
        [$"{McpTools.GitAct} drop"] = AgentToolWords.VcsStash,
        [$"{McpTools.GitAct} pop"] = AgentToolWords.VcsStash,
        [$"{McpTools.GitAct} stash"] = AgentToolWords.VcsStash,
    };

    private static readonly Dictionary<string, Words> Named = new(StringComparer.Ordinal)
    {
        ["action"] = AgentArgumentWords.Action,
        ["all"] = AgentArgumentWords.AllMatches,
        ["amend"] = ToolWindows.ToolWindowWords.Amend,
        ["app"] = AgentArgumentWords.App,
        ["arguments"] = Run.LaunchWords.ArgumentsLabel,
        ["attach"] = AgentArgumentWords.Attach,
        ["attribute"] = AgentArgumentWords.Attribute,
        ["bindingErrors"] = AgentArgumentWords.BindingErrors,
        ["branch"] = Vcs.VcsWords.BranchLabel,
        ["button"] = AgentArgumentWords.MouseButton,
        ["capture"] = AgentArgumentWords.Capture,
        ["changed"] = AgentArgumentWords.ChangedValue,
        ["changes"] = AgentArgumentWords.UncommittedChanges,
        ["choice"] = AgentArgumentWords.Choice,
        ["column"] = AgentArgumentWords.Column,
        ["command"] = Run.LaunchWords.CommandLabel,
        ["commit"] = AgentArgumentWords.Commit,
        ["condition"] = Debugging.DebuggingWords.Condition,
        ["configuration"] = AgentArgumentWords.RunConfiguration,
        ["container"] = AgentArgumentWords.Container,
        ["control"] = AgentArgumentWords.Element,
        ["count"] = AgentArgumentWords.Clicks,
        ["coverage"] = AgentArgumentWords.Coverage,
        ["create"] = AgentArgumentWords.NewBranch,
        ["debug"] = AgentArgumentWords.Debug,
        ["describe"] = AgentArgumentWords.DescribeOnly,
        ["directory"] = AgentArgumentWords.Folder,
        ["dx"] = AgentArgumentWords.ScrollRight,
        ["dy"] = AgentArgumentWords.ScrollDown,
        ["enabled"] = Debugging.DebuggingWords.BreakpointEnabled,
        ["endColumn"] = AgentArgumentWords.EndColumn,
        ["endLine"] = AgentArgumentWords.EndLine,
        ["everywhere"] = AgentArgumentWords.Everywhere,
        ["exception"] = AgentArgumentWords.Exception,
        ["exportPath"] = AgentArgumentWords.ExportPath,
        ["expression"] = AgentArgumentWords.Expression,
        ["filter"] = AgentArgumentWords.Filter,
        ["force"] = AgentArgumentWords.DespiteConflicts,
        ["frame"] = AgentArgumentWords.Frame,
        ["framework"] = AgentArgumentWords.Framework,
        ["hitCondition"] = Debugging.DebuggingWords.HitCount,
        ["hotReload"] = AgentArgumentWords.HotReload,
        ["id"] = AgentArgumentWords.Package,
        ["index"] = AgentArgumentWords.Position,
        ["input"] = AgentArgumentWords.Input,
        ["keys"] = AgentArgumentWords.Keys,
        ["kind"] = AgentArgumentWords.Refactoring,
        ["letThreadsRun"] = AgentArgumentWords.LetThreadsRun,
        ["line"] = AgentArgumentWords.Line,
        ["lines"] = AgentArgumentWords.Lines,
        ["logMessage"] = Debugging.DebuggingWords.LogMessage,
        ["mark"] = AgentArgumentWords.MarkObject,
        ["mask"] = Navigation.NavigationWords.FileMask,
        ["matchCase"] = WindowWords.OptionMatchCase,
        ["memory"] = AgentArgumentWords.MemorySnapshot,
        ["message"] = Vcs.VcsWords.MessageLabel,
        ["method"] = AgentArgumentWords.Method,
        ["modifiers"] = AgentArgumentWords.KeysHeld,
        ["movesFirst"] = AgentArgumentWords.MovesMessage,
        ["name"] = AgentArgumentWords.Name,
        ["newline"] = AgentArgumentWords.PressEnter,
        ["newName"] = AgentArgumentWords.NewName,
        ["newText"] = AgentArgumentWords.NewText,
        ["object"] = AgentArgumentWords.SceneObject,
        ["oldText"] = AgentArgumentWords.OldText,
        ["options"] = AgentArgumentWords.Options,
        ["path"] = AgentArgumentWords.File,
        ["paths"] = AgentArgumentWords.Files,
        ["preset"] = Run.LaunchWords.PresetLabel,
        ["processId"] = Debugging.DebuggingWords.ProcessIdColumn,
        ["profile"] = AgentArgumentWords.PublishProfile,
        ["program"] = AgentArgumentWords.Program,
        ["project"] = Run.LaunchWords.ProjectLabel,
        ["properties"] = AgentArgumentWords.Properties,
        ["property"] = AgentArgumentWords.Property,
        ["publish"] = AgentArgumentWords.ProjectToPublish,
        ["push"] = AgentArgumentWords.PushAfter,
        ["record"] = AgentArgumentWords.StepBackDebugging,
        ["recursive"] = AgentArgumentWords.SubfoldersToo,
        ["regex"] = AgentArgumentWords.RegularExpression,
        ["remove"] = AgentArgumentWords.Remove,
        ["renameFiles"] = AgentArgumentWords.RenameFiles,
        ["replace"] = AgentArgumentWords.ReplaceItsText,
        ["replacement"] = AgentArgumentWords.ReplaceWith,
        ["resource"] = AgentArgumentWords.Resource,
        ["restart"] = AgentArgumentWords.RestartWhenNeeded,
        ["scenarios"] = AgentArgumentWords.Scenarios,
        ["scene"] = AgentArgumentWords.Scene,
        ["scope"] = AgentArgumentWords.SearchIn,
        ["scriptErrors"] = AgentArgumentWords.ScriptErrors,
        ["seconds"] = AgentArgumentWords.SecondsToProfile,
        ["session"] = AgentArgumentWords.DebugSession,
        ["set"] = AgentArgumentWords.HistoryVersion,
        ["signal"] = AgentArgumentWords.Signal,
        ["snapshot"] = AgentArgumentWords.Snapshot,
        ["snapshotLimit"] = AgentArgumentWords.SnapshotLimit,
        ["stage"] = AgentArgumentWords.StageOnly,
        ["suspend"] = AgentArgumentWords.SuspendProgram,
        ["symbol"] = AgentArgumentWords.Symbol,
        ["take"] = AgentArgumentWords.SideToTake,
        ["telemetry"] = AgentArgumentWords.Telemetry,
        ["temporary"] = AgentArgumentWords.Temporary,
        ["terminal"] = AgentArgumentWords.InTerminal,
        ["text"] = AgentArgumentWords.Text,
        ["title"] = AgentArgumentWords.FixOrRefactoring,
        ["to"] = AgentArgumentWords.TargetObject,
        ["top"] = AgentArgumentWords.HotSpots,
        ["type"] = AgentArgumentWords.Type,
        ["value"] = AgentArgumentWords.NewValue,
        ["version"] = AgentArgumentWords.PackageVersion,
        ["waitFor"] = Debugging.DebuggingWords.WaitFor,
        ["waitSeconds"] = AgentArgumentWords.SecondsToWait,
        ["wholeWords"] = AgentArgumentWords.WholeWords,
        ["window"] = AgentArgumentWords.Window,
        ["x"] = AgentArgumentWords.X,
        ["y"] = AgentArgumentWords.Y,
    };

    private static readonly Dictionary<(string Tool, string Parameter), Words> NamedIn = new()
    {
        [(McpTools.CodeRefactor, "abstract")] = AssistWords.MakeAbstract,
        [(McpTools.CodeRefactor, "callValue")] = AssistWords.ValuePassedByEveryCall,
        [(McpTools.CodeRefactor, "defaultValue")] = AssistWords.DefaultValueColumn,
        [(McpTools.CodeRefactor, "deleteAnyway")] = AssistWords.DeleteAnyway,
        [(McpTools.CodeRefactor, "file")] = AssistWords.TargetFileName,
        [(McpTools.CodeRefactor, "from")] = AgentArgumentWords.OldName,
        [(McpTools.CodeRefactor, "members")] = AssistWords.Members,
        [(McpTools.CodeRefactor, "modifier")] = AssistWords.ModifierColumn,
        [(McpTools.CodeRefactor, "namespace")] = AssistWords.TargetNamespace,
        [(McpTools.CodeRefactor, "parameters")] = AssistWords.Parameters,
        [(McpTools.CodeRefactor, "returnType")] = AssistWords.ReturnType,
        [(McpTools.CodeRefactor, "scope")] = Navigation.NavigationWords.InScope,
        [(McpTools.CodeRefactor, "target")] = AssistWords.BaseType,
        [(McpTools.ProjectBuild, "debug")] = AgentArgumentWords.DebugExport,
        [(McpTools.HistoryRevert, "path")] = AgentArgumentWords.FileOrFolder,
        [(McpTools.GitAct, "text")] = AgentArgumentWords.MergedText,
        [(McpTools.IdeSet, "changes")] = AgentArgumentWords.SettingsChanged,
        [(McpTools.UiDesign, "changes")] = AgentArgumentWords.DesignChanges,
        [(McpTools.GitAct, "index")] = AgentArgumentWords.Stash,
    };
}
