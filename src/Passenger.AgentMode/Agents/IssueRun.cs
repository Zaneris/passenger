using System.Text;
using Passenger.Acp;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;

namespace Passenger.AgentMode.Agents;

/// <summary>One issue's work by an agent over ACP: planned while in the backlog, then built and tested once the person has
/// approved its plan, built again while its tests fail, then reported for the person's review. Every move goes through
/// <paramref name="change"/>, the folder's store, as an agent's, so the Gatekeeper stops it at each of the person's
/// approvals; null once a step is done, else why it stopped. Each step it takes is told to <paramref name="told"/> as it
/// begins or ends, in a few words; each build's answer is handed to <paramref name="built"/> (which keeps what it changed
/// in the issue's worktree), and why that failed stops the run.</summary>
public sealed class IssueRun(AcpSession session, Func<Func<IssueBoard, IssueChange>, Task<string?>> change, Action<string>? told = null,
    Func<Issue, int, Task<string?>>? built = null)
{
    /// <summary>How many times an issue's tests run before it waits for the person instead.</summary>
    public const int MostTestRuns = 3;

    /// <summary>The words that end an answer to a test prompt, by how the tests went.</summary>
    public const string TestsPassed = "Tests: passed";
    public const string TestsFailed = "Tests: failed";

    public static string PlanPrompt(Issue issue) =>
        $"Plan issue #{issue.Id}: {issue.Title}\nWrite the plan as Markdown, starting with a \"# \" heading. Change no file yet.\n\n{issue.Text}";

    public static string BuildPrompt(Issue issue, Plan plan, string? notes = null) =>
        $"Build issue #{issue.Id}: {issue.Title}\nDo what its approved plan says.{(notes is null ? "" : $"\nThe person sent your change back with these notes; answer each:\n{notes}")}\n\n{plan.Text}";

    public static string TestPrompt(Issue issue) =>
        $"Test issue #{issue.Id}: {issue.Title}\nBegin your answer with a short paragraph of what the change does and what you ran. "
        + $"Where you did not test something or are unsure of it, add a \"{ChangeReport.WorthALookLabel}:\" section, a \"- \" line each. "
        + $"Say how the run went in a line \"{TestCounts.CountsLabel} N passed, M failed\", and name each failing test in a line \"{TestCounts.FailedLabel} TestName\". "
        + $"End your answer with a line \"{TestsPassed}\" or \"{TestsFailed}\".";

    /// <summary>Plans an issue in the backlog or planning: it moves to planning, the agent writes its plan, and it waits.</summary>
    public async Task<string?> PlanAsync(Issue issue)
    {
        if (issue.State == IssueState.Backlog && await change(b => IssueChanges.NewState(b, issue.Id, IssueState.Planning, Mover.Agent)) is { } refused)
        {
            return refused;
        }
        told?.Invoke($"Reading the code for #{issue.Id}");
        string plan = await AskAsync(PlanPrompt(issue));
        string? written = await change(b => IssueChanges.PlanWritten(b, issue.Id, plan, Mover.Agent));
        told?.Invoke(written ?? $"Plan written: #{issue.Id} waits for your approval");
        return written;
    }

    /// <summary>Builds an issue in building, as its approved plan says: built, tested, built again while its tests fail (at
    /// most <see cref="MostTestRuns"/> runs), then reported, and it waits for the person's review.</summary>
    public async Task<string?> BuildAsync(Issue issue, Plan plan, string? notes = null)
    {
        if (issue.State is IssueState.ChangesRequested or IssueState.Testing && await change(b => IssueChanges.NewState(b, issue.Id, IssueState.Building, Mover.Agent)) is { } back)
        {
            return back;
        }
        List<string> said = [];
        for (int run = 1; run <= MostTestRuns; run++)
        {
            told?.Invoke(run == 1 ? (notes is null ? $"Building #{issue.Id}" : $"Building #{issue.Id} again from your notes") : $"Building #{issue.Id} again");
            said.Add(await AskAsync(BuildPrompt(issue, plan, notes)));
            if (built is not null && await built(issue, run) is { } unkept)
            {
                return unkept;
            }
            if (await change(b => IssueChanges.NewState(b, issue.Id, IssueState.Testing, Mover.Agent)) is { } testing)
            {
                return testing;
            }
            told?.Invoke($"Testing #{issue.Id}, try {run} of {MostTestRuns}");
            string tested = await AskAsync(TestPrompt(issue));
            said.Add(tested);
            if (TestCounts.Of(tested) is { } counts)
            {
                int tryNumber = run;
                await change(b => IssueChanges.Logged(b, issue.Id, Moments.Now(), counts.Said(tryNumber)));
            }
            if (Passed(tested))
            {
                told?.Invoke($"Tests passed: #{issue.Id} waits for your review");
                return await change(b => IssueChanges.Reported(b, issue.Id, string.Join("\n\n", said), Mover.Agent));
            }
            told?.Invoke($"Tests failed on try {run} of {MostTestRuns}");
            if (await change(b => IssueChanges.NewState(b, issue.Id, IssueState.Building, Mover.Agent)) is { } building)
            {
                return building;
            }
        }
        string why = $"its tests failed {MostTestRuns} times. Say what it should do, and its agent builds again";
        told?.Invoke($"#{issue.Id}: the orchestrator stopped and needs you");
        return await change(b => IssueChanges.GaveUp(b, issue.Id, why, Moments.Now(), Mover.Orchestrator));
    }

    /// <summary>The orchestrator's review of a plan written: approved at Auto and Review before landing, passed on to the
    /// person at Full control, else asked for again with its reasons as the note.</summary>
    public async Task<string?> ReviewPlanAsync(Issue issue, Plan plan, ControlLevel level)
    {
        told?.Invoke($"The orchestrator is reviewing #{issue.Id}'s plan");
        ReviewVerdict verdict = OrchestratorReview.Of(await AskAsync(OrchestratorReview.PlanPrompt(issue, plan)));
        string when = Moments.Now();
        if (!verdict.Approves)
        {
            return await change(b => IssueChanges.AskAgain(b, issue.Id, "The orchestrator: " + verdict.Reasons, Mover.Orchestrator));
        }
        return level == ControlLevel.Full
            ? await change(b => IssueChanges.Reviewed(b, issue.Id, "plan", verdict.Reasons, when, Mover.Orchestrator))
            : await change(b => IssueChanges.ApprovePlan(b, issue.Id, when, Mover.Orchestrator));
    }

    /// <summary>The orchestrator's review of a change reported: landed at Auto through <paramref name="land"/>, passed on to
    /// the person at the other levels, else sent back with its reasons as the notes.</summary>
    public async Task<string?> ReviewChangeAsync(Issue issue, Plan plan, string report, string worktree, ControlLevel level, Func<int, Task<string?>> land)
    {
        told?.Invoke($"The orchestrator is reviewing #{issue.Id}'s change");
        ReviewVerdict verdict = OrchestratorReview.Of(await AskAsync(OrchestratorReview.ChangePrompt(issue, plan, report, worktree)));
        string when = Moments.Now();
        if (!verdict.Approves)
        {
            return await change(b => IssueChanges.RequestChanges(b, issue.Id, "The orchestrator: " + verdict.Reasons, Mover.Orchestrator));
        }
        if (await change(b => IssueChanges.Reviewed(b, issue.Id, "change", verdict.Reasons, when, Mover.Orchestrator)) is { } refused)
        {
            return refused;
        }
        if (level != ControlLevel.Auto)
        {
            told?.Invoke($"#{issue.Id}'s change waits for you to land it");
            return null;
        }
        told?.Invoke($"The orchestrator is landing #{issue.Id}");
        return await land(issue.Id);
    }

    /// <summary>Whether an answer to a test prompt ends saying the tests passed.</summary>
    public static bool Passed(string answer) =>
        answer.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.Length > 0) is { } last && last.Equals(TestsPassed, StringComparison.OrdinalIgnoreCase);

    /// <summary>The agent's whole answer to a prompt, once its turn has ended.</summary>
    private async Task<string> AskAsync(string prompt)
    {
        StringBuilder text = new();
        bool worked = false;
        void Heard(TextChunk chunk)
        {
            lock (text)
            {
                // Words after a tool call begin a new paragraph, so its sentences never run into the last ones.
                if (worked && text.Length > 0 && text[^1] != '\n')
                {
                    text.Append("\n\n");
                }
                worked = false;
                text.Append(chunk.Text);
            }
        }
        void Worked(ToolCall call)
        {
            lock (text)
            {
                worked = true;
            }
        }
        session.TextReceived += Heard;
        session.ToolCallChanged += Worked;
        try
        {
            await session.PromptAsync(prompt);
        }
        finally
        {
            session.TextReceived -= Heard;
            session.ToolCallChanged -= Worked;
        }
        lock (text)
        {
            return text.ToString();
        }
    }
}
