using Passenger.AgentMode.Issues;

namespace Passenger.AgentMode.Agents;

/// <summary>What an agent does next with an issue: plan it, or build it from its approved plan.</summary>
public enum WorkKind
{
    Plan,
    Build,

    /// <summary>The orchestrator reviews a plan written, approving it or asking again.</summary>
    ReviewPlan,

    /// <summary>The orchestrator reviews a change reported, landing it, passing it to the person, or sending it back.</summary>
    ReviewChange,
}

/// <summary>Which issue a free agent takes next in a milestone: an approved plan to build (or a change the person sent
/// back) first, then an issue the person delegated, then (with Autoplan on) the next of the backlog in the milestone's
/// order; never one an agent works on already, nor one waiting on an issue not yet landed. Pure, so its order is held by
/// unit tests.</summary>
public static class Dispatch
{
    /// <summary>Whether the orchestrator gave up on an issue and it waits for the person's answer.</summary>
    public static bool Needs(Issue issue) => issue.Keys[IssueFile.NeedsKey] is { Length: > 0 };

    /// <summary>The issues an issue still waits on: those it names that are not landed (one the board lacks counts as waited on).</summary>
    public static IReadOnlyList<int> WaitsOn(IssueBoard board, Issue issue) =>
        [.. issue.After.Where(id => board.IssueOf(id)?.Value.State != IssueState.Landed)];

    /// <summary>The backlog issues of a milestone an agent could plan now, in its order: one waiting on another is planned
    /// too, as only its build waits for that one to land.</summary>
    public static IReadOnlyList<BoardCard> Ready(IssueBoard board, string? milestone) =>
        [.. BoardColumns.Cards(board, milestone)[BoardColumn.Backlog].Where(c => c.State == IssueState.Backlog)];

    /// <summary>The next work for a free agent, or null for none.</summary>
    public static (int Id, WorkKind Kind)? Next(IssueBoard board, string? milestone, IReadOnlySet<int> busy, IReadOnlyList<int> delegated, bool autoplan)
    {
        // The orchestrator's reviews come first: each is short, and a plan or change waits on it.
        foreach (BoardCard card in BoardColumns.Cards(board, milestone).Values.SelectMany(c => c))
        {
            if (!busy.Contains(card.Id) && board.IssueOf(card.Id)?.Value is { } waiting && !Needs(waiting))
            {
                string reviewed = waiting.Keys[IssueFile.ReviewedKey] ?? "";
                if (waiting.State == IssueState.PlanWaiting && reviewed != "plan" && board.PlanOf(card.Id) is not null)
                {
                    return (card.Id, WorkKind.ReviewPlan);
                }
                if (waiting.State == IssueState.ReviewWaiting && reviewed != "change")
                {
                    return (card.Id, WorkKind.ReviewChange);
                }
            }
        }
        foreach (BoardCard card in BoardColumns.Cards(board, milestone)[BoardColumn.Building])
        {
            // Testing with no agent on it is a run Passenger left as it closed: it is built and tested again.
            if (card.State is IssueState.Building or IssueState.ChangesRequested or IssueState.Testing && !busy.Contains(card.Id) && board.PlanOf(card.Id)?.Value.Approved is not null
                && board.IssueOf(card.Id)?.Value is { } building && !Needs(building) && WaitsOn(board, building).Count == 0)
            {
                return (card.Id, WorkKind.Build);
            }
        }
        // A plan asked for again (by the person or the orchestrator) is planned again before new work.
        foreach (BoardCard card in BoardColumns.Cards(board, milestone)[BoardColumn.Planning])
        {
            if (card.State == IssueState.Planning && !busy.Contains(card.Id) && board.IssueOf(card.Id)?.Value is { } planning && !Needs(planning))
            {
                return (card.Id, WorkKind.Plan);
            }
        }
        IReadOnlyList<BoardCard> ready = Ready(board, milestone);
        foreach (int id in delegated)
        {
            if (!busy.Contains(id) && ready.Any(c => c.Id == id))
            {
                return (id, WorkKind.Plan);
            }
        }
        return autoplan && ready.FirstOrDefault(c => !busy.Contains(c.Id)) is { } next ? (next.Id, WorkKind.Plan) : null;
    }
}
