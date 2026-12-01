using Passenger.AgentMode.Issues;

namespace Passenger.AgentMode.Gates;

/// <summary>Which move of an issue's state each mover may make, as the issue's level lets it: the person makes any move;
/// an agent only its own work's (planning, building, testing, reporting); Passenger only the lander's; the orchestrator
/// hands an issue out, asks for a plan again and sends a change back at every level, approves a plan below Full control
/// and lands a change only at Auto. A drop and a draft taken in are the person's alone at every level.</summary>
public static class Gatekeeper
{
    /// <summary>Every move made by one other than the person, as one table, with the most a level may be for it.</summary>
    private static readonly (IssueState From, IssueState To, Mover By, ControlLevel Upto)[] Moves =
    [
        (IssueState.Backlog, IssueState.Planning, Mover.Agent, ControlLevel.Full),
        (IssueState.Planning, IssueState.PlanWaiting, Mover.Agent, ControlLevel.Full),
        (IssueState.Building, IssueState.Testing, Mover.Agent, ControlLevel.Full),
        (IssueState.Testing, IssueState.Building, Mover.Agent, ControlLevel.Full),
        (IssueState.Testing, IssueState.ReviewWaiting, Mover.Agent, ControlLevel.Full),
        (IssueState.ChangesRequested, IssueState.Building, Mover.Agent, ControlLevel.Full),
        (IssueState.Landing, IssueState.Landed, Mover.Passenger, ControlLevel.Full),
        (IssueState.Landing, IssueState.ReviewWaiting, Mover.Passenger, ControlLevel.Full),
        (IssueState.Backlog, IssueState.Planning, Mover.Orchestrator, ControlLevel.Full),
        (IssueState.PlanWaiting, IssueState.Planning, Mover.Orchestrator, ControlLevel.Full),
        (IssueState.ReviewWaiting, IssueState.ChangesRequested, Mover.Orchestrator, ControlLevel.Full),
        (IssueState.PlanWaiting, IssueState.Building, Mover.Orchestrator, ControlLevel.Review),
        (IssueState.ReviewWaiting, IssueState.Landing, Mover.Orchestrator, ControlLevel.Auto),
    ];

    /// <summary>The moves one other than the person may make at a level, as the table has them.</summary>
    public static IEnumerable<(IssueState From, IssueState To)> MovesOf(Mover by, ControlLevel level = ControlLevel.Full) =>
        Moves.Where(m => m.By == by && level <= m.Upto).Select(m => (m.From, m.To));

    /// <summary>Why <paramref name="by"/> may not move an issue from <paramref name="from"/> to <paramref name="to"/> at
    /// <paramref name="level"/>, in the person's words; null where it may, the person always.</summary>
    public static string? WhyNot(IssueState from, IssueState to, Mover by, ControlLevel level = ControlLevel.Full)
    {
        if (by == Mover.Person || from == to || Array.Exists(Moves, m => m.From == from && m.To == to && m.By == by && level <= m.Upto))
        {
            return null;
        }
        return (from, to) switch
        {
            (IssueState.PlanWaiting, IssueState.Building) when by == Mover.Orchestrator => "At Full control only you approve a plan",
            (IssueState.ReviewWaiting, IssueState.Landing) when by == Mover.Orchestrator => $"At {ControlLevels.NameOf(level)} only you land a change",
            (IssueState.PlanWaiting, IssueState.Building) => "Only you or the orchestrator approve a plan: the agent waits",
            (IssueState.ReviewWaiting, IssueState.Landing) => "Only you or the orchestrator approve a change before it lands",
            (_, IssueState.Dropped) => "Only you drop an issue",
            (IssueState.Draft, _) => "Only you take a draft into the backlog",
            (IssueState.Landed, _) => "Only you revert a landed change",
            (_, IssueState.Building) when from is IssueState.Backlog or IssueState.Planning => "Every issue's plan is approved before building",
            (_, IssueState.Landing or IssueState.Landed) => "Only Passenger's lander lands a change, once it was approved",
            _ => $"{WhoOf(by)} may not move an issue from {IssueStates.WordOf(from)} to {IssueStates.WordOf(to)}",
        };
    }

    /// <summary>Why <paramref name="by"/> may not change a level: only the person does, at every level.</summary>
    public static string? WhyNotLevel(Mover by) => by == Mover.Person ? null : "Only you change how much the orchestrator does on its own";

    private static string WhoOf(Mover by) => by switch
    {
        Mover.Agent => "An agent",
        Mover.Orchestrator => "The orchestrator",
        _ => "Passenger",
    };
}

/// <summary>A move of an issue's state the Gatekeeper refused, with why in the person's words.</summary>
public sealed class MoveRefused(string why) : InvalidOperationException(why);
