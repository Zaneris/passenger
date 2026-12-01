using System.Globalization;

namespace Passenger.AgentMode.Agents;

/// <summary>Where an issue's agent works, apart from the person's own tree: a branch of the issue's own and a worktree of it
/// in a folder beside the repository (never inside it, where the watcher, MSBuild and the person's tools would take it
/// for the repository's own files), "shop.worktrees/issue-15" beside "shop".</summary>
public static class Worktrees
{
    /// <summary>The branch an issue is built on.</summary>
    public static string BranchOf(int issue) => "agent/issue-" + issue.ToString(CultureInfo.InvariantCulture);

    /// <summary>The worktree an issue is built in, beside the repository whose top is <paramref name="root"/>.</summary>
    public static string PathOf(string root, int issue)
    {
        string top = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string parent = Path.GetDirectoryName(top) ?? top;
        return Path.Combine(parent, Path.GetFileName(top) + ".worktrees", "issue-" + issue.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The commit message an issue's change lands as.</summary>
    public static string LandingMessage(int issue, string title) => $"#{issue.ToString(CultureInfo.InvariantCulture)} {title}";
}
