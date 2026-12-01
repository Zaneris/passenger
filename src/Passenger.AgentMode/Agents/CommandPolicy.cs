using Passenger.Acp;
using Passenger.Core;

namespace Passenger.AgentMode.Agents;

/// <summary>What Passenger does with an agent's ask to use a tool: let it, refuse it, or ask the person.</summary>
public enum Verdict
{
    Allow,
    Refuse,
    AskPerson,
}

/// <summary>The person's rule for a real agent at work on an issue: while it plans it changes nothing; while it builds it
/// changes files inside its own worktree and runs the folder's build and test commands (and git's reading ones) without
/// asking; any other command waits for the person's Allow or Deny; a change outside its worktree is always refused.
/// Reading and searching go ahead. Pure, so each rule is held by unit tests.</summary>
public static class CommandPolicy
{
    /// <summary>The commands an agent runs without asking, by their first words.</summary>
    public static IReadOnlyList<string[]> Free { get; } =
    [
        ["dotnet", "build"], ["dotnet", "test"], ["dotnet", "restore"], ["dotnet", "format"],
        ["git", "status"], ["git", "diff"], ["git", "log"], ["git", "show"],
    ];

    /// <summary>What a shell reads as more than one command, or as a command's output sent elsewhere.</summary>
    private static readonly string[] Joins = ["&&", "||", ";", "|", ">", "<", "`", "$(", "\n"];

    /// <summary>The verdict on a tool call an agent asks to make, working in <paramref name="worktree"/>.</summary>
    public static Verdict Of(ToolCall call, string worktree, bool planning)
    {
        switch (call.Kind)
        {
            case "read" or "search" or "think" or "fetch" or "switch_mode":
                return Verdict.Allow;
            case "edit" or "delete" or "move":
                return !planning && TouchesOnly(call, worktree) ? Verdict.Allow : Verdict.Refuse;
            case "execute":
                return !planning && IsFree(CommandOf(call)) ? Verdict.Allow : Verdict.AskPerson;
            default:
                return Verdict.AskPerson;
        }
    }

    /// <summary>Whether an agent may write a file at <paramref name="path"/>, working in <paramref name="worktree"/>.</summary>
    public static bool MayWrite(string path, string worktree, bool planning) => !planning && Inside(path, worktree);

    /// <summary>The command line a tool call runs, as its title says it ("`dotnet build`", the backticks taken off).</summary>
    public static string CommandOf(ToolCall call) => call.Title.Trim().Trim('`').Trim();

    /// <summary>Whether a command line is one of the free commands, run alone.</summary>
    public static bool IsFree(string command)
    {
        if (command.Length == 0 || Joins.Any(join => command.Contains(join, StringComparison.Ordinal)))
        {
            return false;
        }
        string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Free.Any(free => words.Length >= free.Length && free.Select((word, i) => words[i] == word).All(same => same));
    }

    private static bool TouchesOnly(ToolCall call, string worktree)
    {
        string[] paths = [.. call.Locations, .. call.Diffs.Select(d => d.Path)];
        return paths.Length > 0 && paths.All(path => Inside(path, worktree));
    }

    private static bool Inside(string path, string worktree) => Path.IsPathFullyQualified(path) && PathNames.Within(Path.GetFullPath(path), worktree);
}
