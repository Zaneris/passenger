using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;

namespace Passenger.UnitTests.AgentMode;

/// <summary>The board's columns: each state in its column with the tag it needs, the two that wait for the person marked,
/// a dropped issue left out, and a milestone's cards in its list's order before those it does not list.</summary>
public class BoardColumnsTests
{
    [Fact]
    public void Each_state_stands_in_its_column_with_the_tag_it_needs() => Cases.Each<(IssueState State, BoardColumn? Column, string? Tag, bool Waits)>(
    [
        (IssueState.Draft, BoardColumn.Backlog, "Draft", false),
        (IssueState.Backlog, BoardColumn.Backlog, null, false),
        (IssueState.Planning, BoardColumn.Planning, null, false),
        (IssueState.PlanWaiting, BoardColumn.Planning, "Plan waits for you", true),
        (IssueState.Building, BoardColumn.Building, null, false),
        (IssueState.Testing, BoardColumn.Building, "Testing", false),
        (IssueState.ChangesRequested, BoardColumn.Building, "Changes requested", false),
        (IssueState.ReviewWaiting, BoardColumn.Review, "Change waits for you", true),
        (IssueState.Landing, BoardColumn.Review, "Landing", false),
        (IssueState.Landed, BoardColumn.Landed, null, false),
        (IssueState.Dropped, null, null, false),
    ], row => Assert.Equal((row.Column, row.Tag, row.Waits), (BoardColumns.Of(row.State), BoardColumns.TagOf(row.State), BoardColumns.WaitsForPerson(row.State))));

    [Fact]
    public void A_milestones_cards_follow_its_list_then_the_issues_it_does_not_list() => Cases.All(
        ("the cards of a column come in the list's order, then by number, a dropped issue left out", () =>
        {
            IReadOnlyDictionary<BoardColumn, IReadOnlyList<BoardCard>> cards = BoardColumns.Cards(Board(), "0.5");
            Assert.Equal<int>([18, 15, 11], cards[BoardColumn.Backlog].Select(c => c.Id));
            Assert.Equal<int>([16], cards[BoardColumn.Planning].Select(c => c.Id));
            Assert.Empty(cards[BoardColumn.Landed]);
        }),
        ("the milestones are each one named, by name, then the issues of none", () =>
        {
            Assert.Equal<string?>(["0.4", "0.5", null], BoardColumns.Milestones(Board()));
            Assert.Equal<int>([7], BoardColumns.Cards(Board(), null)[BoardColumn.Backlog].Select(c => c.Id));
        }));

    [Fact]
    public void A_card_says_what_its_issue_is_for_and_its_milestone_how_far_it_has_come() => Cases.All(
        ("a card's summary is the first line of What it's for, else of the body past its headings", () =>
        {
            Issue said = IssueFile.Read("---\nid: 1\ntitle: T\nstate: backlog\n---\n\n## What it's for\n\n- Totals right to the cent\n").Sure;
            Issue plain = IssueFile.Read("---\nid: 2\ntitle: T\nstate: backlog\n---\n\n# T\n\nRound once.\n").Sure;
            Issue none = IssueFile.Read("---\nid: 3\ntitle: T\nstate: backlog\n---\n").Sure;
            Assert.Equal(("Totals right to the cent", "Round once.", (string?)null), (BoardColumns.SummaryOf(said), BoardColumns.SummaryOf(plain), BoardColumns.SummaryOf(none)));
        }),
        ("a card counts its plan's to-dos ticked of all", () =>
        {
            IssueBoard board = IssueBoard.Of("/work", [("/work/a.md", Issue(16, "building", "0.5"))], [],
                [("/work/plans/16.md", "---\nissue: 16\n---\n\n# P\n\n## To-dos\n- [x] One\n- [ ] Two (under way)\n- [ ] Three\n")]);
            Assert.True(BoardColumns.Cards(board, "0.5")[BoardColumn.Building] is [{ ToDosDone: 1, ToDos: 3 }], "The card does not count its plan's to-dos");
        }),
        ("a milestone's progress counts landed, under way and all, a dropped issue left out, and the filter keeps those waiting", () =>
        {
            Assert.Equal(new MilestoneProgress(0, 1, 4), BoardColumns.Progress(Board(), "0.5"));
            Assert.Equal<int>([16], BoardColumns.Shown(BoardColumns.Cards(Board(), "0.5")[BoardColumn.Planning], BoardFilter.NeedsYou).Select(c => c.Id));
            Assert.Equal(1, BoardColumns.WaitingForPerson(Board()));
        }),
        ("an issue's stage: a plan waiting is the third and waits for the person, landed has all behind it, dropped has none", () =>
        {
            Assert.Equal(((IssueStage?)new IssueStage(2, true, false), (IssueStage?)new IssueStage(6, false, true), (IssueStage?)null),
                (IssueStages.Of(IssueState.PlanWaiting), IssueStages.Of(IssueState.Landed), IssueStages.Of(IssueState.Dropped)));
        }));

    [Fact]
    public void Agents_take_approved_work_first_then_delegated_then_the_ready_backlog_never_one_that_waits() => Cases.All(
        ("an approved plan is built before anything is planned, then a delegated issue, then autoplan's first ready one", () =>
        {
            IssueBoard board = IssueBoard.Of("/work",
                [("/work/a.md", Issue(15, "building", "0.5")), ("/work/b.md", Issue(18, "backlog", "0.5")), ("/work/c.md", Issue(11, "backlog", "0.5"))],
                [("/work/0.5.md", "---\ntitle: 0.5\n---\n## Issues\n1. #18\n2. #11\n3. #15\n")],
                [("/work/plans/15.md", "---\nissue: 15\napproved: 2026-11-27 10:00\n---\n\n# P\n")]);
            Assert.Equal((15, WorkKind.Build), Dispatch.Next(board, "0.5", new HashSet<int>(), [], autoplan: false)!.Value);
            Assert.Equal((11, WorkKind.Plan), Dispatch.Next(board, "0.5", new HashSet<int> { 15 }, [11], autoplan: true)!.Value);
            Assert.Equal((18, WorkKind.Plan), Dispatch.Next(board, "0.5", new HashSet<int> { 15 }, [], autoplan: true)!.Value);
            Assert.Null(Dispatch.Next(board, "0.5", new HashSet<int> { 15 }, [], autoplan: false));
        }),
        ("an issue after one not yet landed is never taken, and its card says what it waits on", () =>
        {
            IssueBoard board = IssueBoard.Of("/work",
                [("/work/a.md", Issue(18, "backlog", "0.5")), ("/work/b.md", Issue(19, "backlog", "0.5").Replace("milestone: 0.5\n", "milestone: 0.5\nafter: #18\n", StringComparison.Ordinal))],
                [("/work/0.5.md", "---\ntitle: 0.5\n---\n## Issues\n1. #19\n2. #18\n")]);
            Assert.Equal((18, WorkKind.Plan), Dispatch.Next(board, "0.5", new HashSet<int>(), [19], autoplan: true)!.Value);
            Assert.Equal<int>([18], BoardColumns.Cards(board, "0.5")[BoardColumn.Backlog].Where(c => c.WaitsOn is null).Select(c => c.Id));
            Assert.Equal("Waits on #18", BoardColumns.Cards(board, "0.5")[BoardColumn.Backlog].First(c => c.Id == 19).WaitsOn);
        }),
        ("a proposal reads its milestone and each issue with those it waits on, and adding it makes them as one change", () =>
        {
            Proposal proposal = Proposal.Of("Here is a split.\n\n## Proposed issues\nMilestone: 0.6\n1. Round in one place\n2. Show tax per line (after 1)\nnot an issue\n")!;
            Assert.Equal("0.6", proposal.Milestone);
            Assert.Equal<string>(["Round in one place", "Show tax per line"], proposal.Issues.Select(i => i.Title));
            IssueChange change = IssueChanges.NewIssues(Board(), proposal.Issues, proposal.Milestone);
            Assert.Equal(3, change.Writes.Count);
            Assert.Contains("after: #21", change.Writes[1].Text, StringComparison.Ordinal);
            Assert.Contains("1. #21 Round in one place\n2. #22 Show tax per line\n", change.Writes[2].Text, StringComparison.Ordinal);
        }));

    [Fact]
    public void A_change_sent_back_keeps_the_notes_and_its_agent_builds_it_again_in_a_worktree_beside_the_repository() => Cases.All(
        ("request changes adds the note under the review's own heading and moves the issue to changes requested", () =>
        {
            IssueBoard board = IssueBoard.Of("/work", [("/work/issues/15.md", Issue(15, "review-waiting", "0.5"))], [],
                reportTexts: [("/work/.passenger/reviews/15.md", "# #15 Issue 15\n\n## The agent's report\nTests: passed\n")]);
            IssueChange change = IssueChanges.RequestChanges(board, 15, "Guard a negative total", Mover.Person);
            Assert.Contains("## " + IssueChanges.YourNotesOnChange + "\n- Guard a negative total\n", change.Writes[0].Text, StringComparison.Ordinal);
            Assert.Contains("Tests: passed", change.Writes[0].Text, StringComparison.Ordinal);
            Assert.Contains("state: changes-requested", change.Writes[1].Text, StringComparison.Ordinal);
            Assert.Throws<MoveRefused>(() => IssueChanges.RequestChanges(board, 15, "x", Mover.Agent));
        }),
        ("a change sent back with an approved plan is built again before anything new", () =>
        {
            IssueBoard board = IssueBoard.Of("/work", [("/work/a.md", Issue(15, "changes-requested", "0.5")), ("/work/b.md", Issue(18, "backlog", "0.5"))], [],
                [("/work/plans/15.md", "---\nissue: 15\napproved: 2026-11-27 10:00\n---\n\n# P\n")]);
            Assert.Equal((15, WorkKind.Build), Dispatch.Next(board, "0.5", new HashSet<int>(), [18], autoplan: true)!.Value);
        }),
        ("an issue's worktree stands beside the repository, never in it, on a branch of its own", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "shop");
            Assert.Equal(Path.Combine(Path.GetTempPath(), "shop.worktrees", "issue-15"), Worktrees.PathOf(root, 15));
            Assert.Equal("agent/issue-15", Worktrees.BranchOf(15));
            Assert.Equal("#15 Fix rounding", Worktrees.LandingMessage(15, "Fix rounding"));
        }));

    /// <summary>Milestone 0.5 listing 18 then 15, with 11 it does not list, 16 waiting on its plan and 20 dropped; 9 named
    /// milestone 0.4, which has no file; 7 in none.</summary>
    private static IssueBoard Board() => IssueBoard.Of("/work",
        [
            ("/work/a.md", Issue(15, "backlog", "0.5")),
            ("/work/b.md", Issue(18, "backlog", "0.5")),
            ("/work/c.md", Issue(11, "backlog", "0.5")),
            ("/work/d.md", Issue(16, "plan-waiting", "0.5")),
            ("/work/e.md", Issue(20, "dropped", "0.5")),
            ("/work/f.md", Issue(9, "building", "0.4")),
            ("/work/g.md", Issue(7, "backlog", "")),
        ],
        [("/work/0.5.md", "---\ntitle: 0.5\n---\n## Issues\n1. #18\n2. #15\n3. #16\n")]);

    private static string Issue(int id, string state, string milestone) => $"---\nid: {id}\ntitle: Issue {id}\nstate: {state}\nmilestone: {milestone}\n---\n";
}
