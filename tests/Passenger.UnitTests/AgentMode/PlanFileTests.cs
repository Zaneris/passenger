using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;

namespace Passenger.UnitTests.AgentMode;

/// <summary>An issue's plan as a file: read and changed as written, the person's notes and the agent's to-dos kept under
/// their headings; and the person's two answers to it, approving it and asking for it again, each one change.</summary>
public class PlanFileTests
{
    private const string Folder = "/work";

    [Fact]
    public void A_plan_is_kept_as_written_and_the_person_alone_answers_it() => Cases.All(
        ("a plan says its issue and title, and its approval rewrites one key", () =>
        {
            Plan plan = PlanFile.New(15, "# Fix rounding\n\nRound once.", "\n");
            Assert.Equal((15, "Fix rounding", (string?)null), (plan.Issue, plan.Title, plan.Approved));
            Plan approved = PlanFile.Approved(plan, "2026-11-27 14:05");
            Assert.Equal(plan.Text.Replace("issue: 15\n", "issue: 15\napproved: 2026-11-27 14:05\n", StringComparison.Ordinal), approved.Text);
        }),
        ("notes gather under Your notes and to-dos are written whole under To-dos", () =>
        {
            Plan plan = PlanFile.WithNote(PlanFile.WithNote(PlanFile.New(15, "# A", "\n"), "Keep the old method"), "No new package");
            Assert.Equal("- Keep the old method\n- No new package", plan.Section(PlanFile.YourNotes));
            Plan ticked = PlanFile.WithToDos(plan, [("Read the code", true, false), ("Add Money.Round", false, true)]);
            Assert.Equal("- [x] Read the code\n- [ ] Add Money.Round (under way)", ticked.Section(PlanFile.ToDos));
            Assert.Equal("- Keep the old method\n- No new package", ticked.Section(PlanFile.YourNotes));
        }),
        ("approving a plan marks it approved and moves its issue to building, in one change", () =>
        {
            IssueChange change = IssueChanges.ApprovePlan(Waiting(), 15, "2026-11-27 14:05", Mover.Person);
            Assert.Equal<string>([PlanFile.PathOf(Folder, 15), "/work/15.md"], change.Writes.Select(w => w.Path));
            Assert.Equal("2026-11-27 14:05", PlanFile.Read(change.Writes[0].Text).Sure.Approved);
            Assert.Equal(IssueState.Building, IssueFile.Read(change.Writes[1].Text).Sure.State);
        }),
        ("asking again adds the note and moves the issue back to planning", () =>
        {
            IssueChange change = IssueChanges.AskAgain(Waiting(), 15, "Round half to even", Mover.Person);
            Assert.Equal("- Round half to even", PlanFile.Read(change.Writes[0].Text).Sure.Section(PlanFile.YourNotes));
            Assert.Equal(IssueState.Planning, IssueFile.Read(change.Writes[1].Text).Sure.State);
        }),
        ("an agent may not approve, and an issue waiting on no plan has none to answer", () =>
        {
            Assert.Equal("Only you approve a plan: the agent waits for your OK",
                Assert.Throws<MoveRefused>(() => IssueChanges.ApprovePlan(Waiting(), 15, "now", Mover.Agent)).Message);
            IssueBoard building = IssueBoard.Of(Folder, [("/work/15.md", "---\nid: 15\ntitle: A\nstate: building\nmilestone:\n---\n")], []);
            Assert.Contains("is not waiting on its plan", Assert.Throws<MoveRefused>(() => IssueChanges.ApprovePlan(building, 15, "now", Mover.Person)).Message, StringComparison.Ordinal);
        }));

    /// <summary>Issue 15 waiting on its plan, which the agent wrote.</summary>
    private static IssueBoard Waiting() => IssueBoard.Of(Folder,
        [("/work/15.md", "---\nid: 15\ntitle: Fix rounding\nstate: plan-waiting\nmilestone:\n---\n")],
        [],
        [(PlanFile.PathOf(Folder, 15), PlanFile.New(15, "# Fix rounding\n\nRound once.", "\n").Text)]);
}
