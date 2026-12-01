namespace Passenger.App.AgentMode;

/// <summary>What the person does with a plan waiting for them: read it, approve it, or ask for it again with a note.</summary>
public enum PlanAnswer
{
    Open,
    Approve,
    AskAgain,
}
