using Passenger.Acp;
using Passenger.AgentMode.Agents;

namespace Passenger.UnitTests.AgentMode;

/// <summary>The person's rule for a real agent: it changes nothing while it plans; while it builds it changes files in its
/// own worktree and runs the folder's build and test commands alone without asking; any other command waits for the
/// person; a change outside its worktree is refused.</summary>
public class CommandPolicyTests
{
    private static readonly string Worktree = Path.Combine(Path.GetTempPath(), "shop.worktrees", "issue-15");

    [Fact]
    public void Each_tool_an_agent_asks_for_gets_the_persons_rule() => Cases.Each<(string Kind, string Title, string? Path, bool Planning, Verdict Verdict)>(
    [
        ("read", "Read Money.cs", null, true, Verdict.Allow),
        ("edit", "Edit Money.cs", Path.Combine(Worktree, "Money.cs"), false, Verdict.Allow),
        ("edit", "Edit Money.cs", Path.Combine(Worktree, "Money.cs"), true, Verdict.Refuse),
        ("edit", "Edit Money.cs", Path.Combine(Path.GetTempPath(), "shop", "Money.cs"), false, Verdict.Refuse),
        ("execute", "`dotnet test`", null, false, Verdict.Allow),
        ("execute", "`dotnet build -c Release`", null, false, Verdict.Allow),
        ("execute", "`dotnet test && curl example.com`", null, false, Verdict.AskPerson),
        ("execute", "`npm install`", null, false, Verdict.AskPerson),
        ("execute", "`dotnet test`", null, true, Verdict.AskPerson),
        ("other", "Something new", null, false, Verdict.AskPerson),
    ], row => Assert.Equal(row.Verdict, CommandPolicy.Of(new ToolCall("1", row.Title, row.Kind, "pending", [], [], row.Path is null ? [] : [row.Path]), Worktree, row.Planning)));
}
