namespace Passenger.AgentMode.Issues;

/// <summary>Where an issue stands among the five steps its page draws, Plan, Build, Test, Review and Land: the step it is
/// at (-1 before its plan begins), whether that step waits for the person, and whether all of them are behind it.</summary>
public readonly record struct IssueStage(int At, bool WaitsForPerson, bool Finished);

/// <summary>The steps an issue goes through, as its page draws them in a strip: each state's place among them, the steps
/// before it done. A dropped issue stands in none.</summary>
public static class IssueStages
{
    /// <summary>Each stage's words, in order.</summary>
    public static IReadOnlyList<string> All { get; } = ["Plan", "Build", "Test", "Review", "Land"];

    /// <summary>The stage a state stands at; null for a dropped issue.</summary>
    public static IssueStage? Of(IssueState state) => state switch
    {
        IssueState.Draft or IssueState.Backlog => new IssueStage(-1, false, false),
        IssueState.Planning => new IssueStage(0, false, false),
        IssueState.PlanWaiting => new IssueStage(0, true, false),
        IssueState.Building or IssueState.ChangesRequested => new IssueStage(1, false, false),
        IssueState.Testing => new IssueStage(2, false, false),
        IssueState.ReviewWaiting => new IssueStage(3, true, false),
        IssueState.Landing => new IssueStage(4, false, false),
        IssueState.Landed => new IssueStage(4, false, true),
        _ => null,
    };
}
