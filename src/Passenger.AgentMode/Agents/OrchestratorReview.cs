using System.Globalization;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;

namespace Passenger.AgentMode.Agents;

/// <summary>The orchestrator's verdict on a plan or a change: whether it approves, and its reasons in a few lines.</summary>
public sealed record ReviewVerdict(bool Approves, string Reasons);

/// <summary>What the orchestrator is asked when it reviews a subagent's plan or change, and how its answer is read: the
/// answer ends with a line "Verdict: approve" or "Verdict: changes", the lines before it its reasons. An answer without
/// such a line asks for changes, so nothing is approved by an answer the orchestrator never gave. Pure, for unit tests.</summary>
public static class OrchestratorReview
{
    public const string Approve = "Verdict: approve";
    public const string Changes = "Verdict: changes";

    /// <summary>The reasons an answer gives where it ends with no verdict.</summary>
    public const string NoVerdict = "The orchestrator's review ended without a verdict";

    public static string PlanPrompt(Issue issue, Plan plan) =>
        $"You are the orchestrator. Review the plan a subagent wrote for issue #{issue.Id}: {issue.Title}.\n"
        + "Read the code it names as you need to. Change no file. Check it does what the issue asks, stays within it, and says how it is tested.\n"
        + $"Answer in a few lines, then end with a line \"{Approve}\" or \"{Changes}\".\n\n"
        + "## The issue\n" + issue.Text + "\n\n## The plan\n" + plan.Text;

    public static string ChangePrompt(Issue issue, Plan plan, string report, string worktree) =>
        $"You are the orchestrator. Review the change a subagent made for issue #{issue.Id}: {issue.Title}, in the worktree {worktree}.\n"
        + "Read its diff against the branch it started from (git diff with the merge base) and the tests' results. Change no file.\n"
        + "Check it does what its plan says, touches nothing outside it, and its tests pass.\n"
        + $"Answer in a few lines, then end with a line \"{Approve}\" or \"{Changes}\".\n\n"
        + "## The plan\n" + plan.Text + "\n\n## The subagent's report\n" + report;

    /// <summary>The verdict an answer gives.</summary>
    public static ReviewVerdict Of(string answer)
    {
        string[] lines = [.. answer.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];
        int at = Array.FindLastIndex(lines, l => l.StartsWith("Verdict:", StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            return new ReviewVerdict(false, NoVerdict);
        }
        bool approves = lines[at].Equals(Approve, StringComparison.OrdinalIgnoreCase);
        string reasons = string.Join(' ', lines.Take(at)).Trim();
        return new ReviewVerdict(approves, reasons.Length > 0 ? reasons : approves ? "Matches its plan" : "It asks for changes without saying which");
    }
}

/// <summary>A moment kept in agent mode's files, as the person reads it: "2026-11-28 10:22".</summary>
public static class Moments
{
    public static string Now() => DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
