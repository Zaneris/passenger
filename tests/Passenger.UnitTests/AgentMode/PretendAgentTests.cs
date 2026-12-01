using Passenger.Acp;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;

namespace Passenger.UnitTests.AgentMode;

/// <summary>An issue's whole run by the pretend agent over real ACP, its files kept in memory: planned to wait for the
/// person, built only once they approved, its first failing test run built again, then reported to wait for their review;
/// every move the agent's, through the Gatekeeper.</summary>
public class PretendAgentTests
{
    private const string Folder = "/work";

    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal)
    {
        [Path.Combine(IssueFolder.IssuesOf(Folder), "15-fix-rounding.md")] = "---\nid: 15\ntitle: Fix rounding\nstate: backlog\nmilestone:\n---\n\n## Done when\n- Totals match\n",
    };

    [Fact]
    public async Task An_issue_is_planned_waits_for_approval_then_is_built_tested_again_and_waits_for_review()
    {
        await using PretendAgent agent = new();
        await agent.Session.InitializeAsync(TestContext.Current.CancellationToken);
        await agent.Session.NewSessionAsync(Folder, TestContext.Current.CancellationToken);
        IssueRun run = new(agent.Session, ChangeAsync);

        Assert.Null(await run.PlanAsync(Board().IssueOf(15)!.Value));
        Assert.Equal(IssueState.PlanWaiting, Board().IssueOf(15)!.Value.State);
        Plan plan = Board().PlanOf(15)!.Value;
        Assert.Equal("Fix rounding", plan.Title);

        // Only the person moves a plan on to building.
        Assert.Equal("Only you approve a plan: the agent waits for your OK", await ChangeAsync(b => IssueChanges.NewState(b, 15, IssueState.Building, Mover.Agent)));
        Assert.Null(await ChangeAsync(b => IssueChanges.ApprovePlan(b, 15, "2026-11-27 14:05", Mover.Person)));

        Assert.Null(await run.BuildAsync(Board().IssueOf(15)!.Value, Board().PlanOf(15)!.Value));
        Assert.Equal(IssueState.ReviewWaiting, Board().IssueOf(15)!.Value.State);
        string review = files[Path.Combine(IssueFolder.ReviewsOf(Folder), "15.md")];
        Assert.True(review.IndexOf(IssueRun.TestsFailed, StringComparison.Ordinal) is var failed and >= 0
            && review.IndexOf(IssueRun.TestsPassed, StringComparison.Ordinal) > failed, $"The report does not tell a failed test run, then a passing one:\n{review}");
    }

    [Fact]
    public async Task A_streaming_agent_tells_each_step_begun_with_its_output_and_ended_before_it_answers()
    {
        await using PretendAgent agent = new(streamed: 4);
        List<ToolCall> told = [];
        agent.Session.ToolCallChanged += call =>
        {
            lock (told)
            {
                told.Add(call);
            }
        };
        await agent.Session.InitializeAsync(TestContext.Current.CancellationToken);
        await agent.Session.NewSessionAsync(Folder, TestContext.Current.CancellationToken);

        Assert.Null(await new IssueRun(agent.Session, ChangeAsync).PlanAsync(Board().IssueOf(15)!.Value));

        List<IGrouping<string, ToolCall>> steps = [.. told.GroupBy(c => c.Id)];
        Assert.True(told.Count == 12 && steps.Count == 4, $"Four steps were to be told three times each, not {told.Count} updates of {steps.Count} steps");
        Assert.All(steps, step => Assert.True(step.Last().Status == "completed" && step.Any(c => c.Texts.Any(t => t.StartsWith("output of step", StringComparison.Ordinal))),
            $"Step {step.Key} did not end told with its output, so agent mode's session would show it without either"));
    }

    [Fact]
    public async Task A_conversation_keeps_the_persons_words_then_the_answer_and_refuses_blank_words()
    {
        await using PretendAgent agent = new();
        await agent.Session.InitializeAsync(TestContext.Current.CancellationToken);
        await agent.Session.NewSessionAsync(Folder, TestContext.Current.CancellationToken);
        Conversation conversation = new(agent.Session);

        Assert.False(await conversation.SendAsync("   "), "Words of only white space were sent");
        Assert.True(await conversation.SendAsync(" Plan the totals "), "The person's words were refused");
        Assert.True(conversation.Messages is [{ Who: Speaker.Person, Text: "Plan the totals" }, { Who: Speaker.Orchestrator } answer]
            && answer.Text.Contains("stand-in orchestrator", StringComparison.Ordinal) && !conversation.Answering,
            $"The conversation does not hold the person's words then the whole answer: {string.Join(" | ", conversation.Messages)}");
    }

    [Fact]
    public async Task The_orchestrators_brief_goes_with_the_first_message_alone_naming_the_issues_and_the_proposals_shape()
    {
        string brief = Orchestrator.Brief(Board(), "0.5", "Make totals right");
        Assert.True(brief.Contains(Proposal.Heading, StringComparison.Ordinal) && brief.Contains("#15 Fix rounding (backlog)", StringComparison.Ordinal)
            && brief.EndsWith("The person says:\nMake totals right", StringComparison.Ordinal), $"The brief misses the proposal's shape, the issues or the person's words:\n{brief}");

        await using PretendAgent agent = new();
        await agent.Session.InitializeAsync(TestContext.Current.CancellationToken);
        await agent.Session.NewSessionAsync(Folder, TestContext.Current.CancellationToken);
        List<string> framed = [];
        Conversation conversation = new(agent.Session, words =>
        {
            framed.Add(words);
            return "Brief.\n" + words;
        });
        Assert.True(await conversation.SendAsync("First"));
        Assert.True(await conversation.SendAsync("Second"));
        Assert.Equal<string>(["First"], framed);
        Assert.Equal("First", conversation.Messages[0].Text);
    }

    [Fact]
    public void A_test_answer_passes_only_where_its_last_line_says_so() => Cases.Each<(string Answer, bool Passed)>(
    [
        ("All good.\nTests: passed\n", true),
        ("Tests: passed\nbut then\nTests: failed", false),
        ("tests: PASSED", true),
        ("No line about tests", false),
    ], row => Assert.Equal(row.Passed, IssueRun.Passed(row.Answer)));

    [Fact]
    public void A_report_reads_as_its_summary_what_is_worth_a_look_and_the_rest_without_its_verdict() => Cases.Each<(string Report, string Summary, string[] Worth)>(
    [
        ("# #3 Print\n\n## The agent's report\nIt prints the totals.\n\n**Worth a look:**\n- Not tried in German\n- No test of rounding\n\nTests: passed\n",
            "It prints the totals.", ["Not tried in German", "No test of rounding"]),
        ("## Checks\n- built\n\nAll green, as\nplanned.\nTests: passed", "All green, as planned.", []),
        ("Worth a look: the date in tests\n\nDone.", "Done.", ["the date in tests"]),
    ], row =>
    {
        ChangeReport read = ChangeReport.Of(row.Report);
        Assert.Equal(row.Summary, read.Summary);
        Assert.Equal(row.Worth, read.WorthALook);
        Assert.DoesNotContain("Tests: passed", read.Whole, StringComparison.Ordinal);
    });

    /// <summary>The folder's files as a board, read from memory.</summary>
    private IssueBoard Board()
    {
        IEnumerable<(string, string?)> In(string folder) => files.Where(f => Path.GetDirectoryName(f.Key) == FolderOf(folder)).Select(f => (f.Key, (string?)f.Value));
        return IssueBoard.Of(Folder, In(IssueFolder.IssuesOf(Folder)), In(IssueFolder.MilestonesOf(Folder)), In(IssueFolder.PlansOf(Folder)),
            [.. files.Keys.Where(k => Path.GetDirectoryName(k) == FolderOf(IssueFolder.ReviewsOf(Folder)))]);
    }

    /// <summary>A folder as the system spells a file's folder, which turns '/' into the system's own separator.</summary>
    private static string? FolderOf(string folder) => Path.GetDirectoryName(Path.Combine(folder, "x"));

    /// <summary>A change written into memory, as the window's store writes it to disk; a refusal's words where refused.</summary>
    private Task<string?> ChangeAsync(Func<IssueBoard, IssueChange> planned)
    {
        try
        {
            foreach (FileWrite write in planned(Board()).Writes)
            {
                files[write.Path] = write.Text;
            }
            return Task.FromResult<string?>(null);
        }
        catch (MoveRefused refused)
        {
            return Task.FromResult<string?>(refused.Message);
        }
    }
}
