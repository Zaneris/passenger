using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;

namespace Passenger.UnitTests.AgentMode;

/// <summary>The diagrams a plan draws, read as Passenger draws them, and the plan's and the landing's own keeping: the
/// version before a plan is written again, and the commit a change landed as, which Revert lets go.</summary>
public class DiagramsTests
{
    [Fact]
    public void Plans_er_diagrams_and_flowcharts_read_as_drawn_and_other_kinds_stay_code() => Cases.All(
        ("an ER diagram's tables, fields and relations, with each side's cardinality", () =>
        {
            Diagram diagram = Diagrams.Read("erDiagram\n  RECEIPT ||--o{ RECEIPT_LINE : has\n  RECEIPT_LINE {\n    decimal Price\n    int Quantity\n  }\n")!;
            Assert.Equal<string>(["RECEIPT", "RECEIPT_LINE"], diagram.Entities.Select(e => e.Name));
            Assert.Equal<string>(["decimal Price", "int Quantity"], diagram.Entities[1].Fields);
            Assert.Equal(new Relation("RECEIPT", "1", "RECEIPT_LINE", "many", "has"), diagram.Relations[0]);
        }),
        ("a flowchart's nodes by level, an arrow's words kept, across for LR", () =>
        {
            Diagram diagram = Diagrams.Read("flowchart LR\n  A[Read the cart] --> B{Has a code?}\n  B -->|yes| C[Apply it]\n  B --> D[Total]\n  C --> D\n")!;
            Assert.True(diagram.Across);
            Assert.Equal<string>(["Read the cart", "Has a code?", "Apply it", "Total"], diagram.Nodes.Select(n => n.Words));
            Assert.Equal("yes", diagram.Edges.First(e => e.To == "C").Words);
            Assert.Equal<int>([0, 1, 2, 3], Diagrams.Levels(diagram).Select((level, i) => i).ToArray());
        }),
        ("a sequence diagram is no kind Passenger draws", () => Assert.Null(Diagrams.Read("sequenceDiagram\n  A->>B: hi\n"))));

    [Fact]
    public void A_plan_written_again_keeps_the_version_before_and_a_landing_keeps_its_commit_until_reverted() => Cases.All(
        ("the plan's version before goes to plans/previous as the new one is written", () =>
        {
            IssueBoard board = IssueBoard.Of("/work", [("/work/issues/15.md", "---\nid: 15\ntitle: A\nstate: planning\nmilestone:\n---\n")], [],
                [("/work/plans/15.md", "---\nissue: 15\n---\n\n# First\n")]);
            IssueChange change = IssueChanges.PlanWritten(board, 15, "# Second", Mover.Agent);
            FileWrite kept = change.Writes.Single(w => w.Path == PlanFile.PreviousOf("/work", 15));
            Assert.Contains("# First", kept.Text, StringComparison.Ordinal);
            Assert.True(kept.New, "The first version before is not written as a new file");
        }),
        ("a landing keeps its commit, and Revert lets it go with the issue back in the backlog", () =>
        {
            IssueBoard landing = IssueBoard.Of("/work", [("/work/issues/15.md", "---\nid: 15\ntitle: A\nstate: landing\nmilestone:\n---\n")], []);
            string landed = IssueChanges.Landed(landing, 15, "a1f3c9e", Mover.Passenger).Writes[0].Text;
            Assert.True(IssueFile.Read(landed).Sure is { State: IssueState.Landed, LandedAs: "a1f3c9e" }, $"The landing did not keep its commit:\n{landed}");
            IssueBoard after = IssueBoard.Of("/work", [("/work/issues/15.md", landed)], []);
            string reverted = IssueChanges.Reverted(after, 15, Mover.Person).Writes[0].Text;
            Assert.True(IssueFile.Read(reverted).Sure is { State: IssueState.Backlog, LandedAs: null }, $"Revert did not put the issue back in the backlog:\n{reverted}");
        }));
}
