using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>An agent's open of another folder or solution in the window: whose connection it is, which stays let in there, what it
/// opens, and when the agent gives up on it. What leaving the open folder asks is the person's to answer, over the window as an
/// agent's questions are, and a no, or no answer, refuses the open.</summary>
[VerbatimWords("an agent's answer, in English in every language")]
public sealed record AgentOpening(AgentConnection Connection, string Path, CancellationToken Cancel)
{
    /// <summary>What the person's answer to a question of this open came to where it isn't Allow, as its refusal:
    /// <paramref name="left"/>, the folder open, stays.</summary>
    public RefusedException Refused(MainWindow window, Admission said, string left) => new(said switch
    {
        Admission.NotAllowed => $"The person at this Passenger window did not let {Connection.Agent.English} open {Path} in place of {left}. Ask them, or work in {left}.",
        Admission.FolderChanged => Refusals.FolderChanged(left),
        _ => $"Nobody at {AgentConnection.Where(window).English} answered within {AgentConnection.Limit(window)} whether {Connection.Agent.English} may open {Path} in place of {left}. A later call asks again.",
    });

    /// <summary>The refusal where the person agreed to leave but what they chose for what the folder holds could not all be done: a
    /// table's changes the database refused, say.</summary>
    public RefusedException Unsettled(string left) =>
        new($"{left} stays open: what opening {Path} in place of it would lose is not all written or ended yet. Work in {left}, or ask the person.");
}
