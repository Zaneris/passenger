using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Plans;
using Passenger.Text;

namespace Passenger.AgentMode.Issues;

/// <summary>A board's five columns, left to right as work moves.</summary>
public enum BoardColumn
{
    Backlog,
    Planning,
    Building,
    Review,
    Landed,
}

/// <summary>One issue as its card shows it: its number, title and file, the column it stands in, the tag its state needs
/// (null for none), whether that state waits for the person, the state itself, the first line of what it is for, and its
/// plan's to-dos ticked of all there are (0 of 0 for none), and the issues not yet landed it waits on.</summary>
public sealed record BoardCard(int Id, string Title, string Path, BoardColumn Column, string? Tag, bool WaitsForPerson, IssueState State,
    string? Summary = null, int ToDosDone = 0, int ToDos = 0, string? WaitsOn = null)
{
    /// <summary>What an agent is doing on the issue now, in a few words; null while none works on it.</summary>
    public string? Doing { get; init; }
}

/// <summary>Which of a milestone's cards the board shows: all, those waiting for the person, or those an agent works on.</summary>
public enum BoardFilter
{
    All,
    NeedsYou,
    AgentsWorking,
}

/// <summary>How far a milestone has come: its issues landed, those under way (planning, building or in review), and all
/// it holds, a dropped issue left out.</summary>
public readonly record struct MilestoneProgress(int Landed, int Working, int All);

/// <summary>Which column each state stands in and how a milestone's cards are laid in them: by the milestone's list, then
/// the issues it does not list by number. A dropped issue stands in none.</summary>
public static class BoardColumns
{
    /// <summary>Each column with its title, in order.</summary>
    public static IReadOnlyList<(BoardColumn Column, string Title)> All { get; } =
    [
        (BoardColumn.Backlog, "Backlog"),
        (BoardColumn.Planning, "Planning"),
        (BoardColumn.Building, "Building"),
        (BoardColumn.Review, "Review"),
        (BoardColumn.Landed, "Landed"),
    ];

    /// <summary>The column a state stands in; null for a dropped issue, which the board leaves out.</summary>
    public static BoardColumn? Of(IssueState state) => state switch
    {
        IssueState.Draft or IssueState.Backlog => BoardColumn.Backlog,
        IssueState.Planning or IssueState.PlanWaiting => BoardColumn.Planning,
        IssueState.Building or IssueState.Testing or IssueState.ChangesRequested => BoardColumn.Building,
        IssueState.ReviewWaiting or IssueState.Landing => BoardColumn.Review,
        IssueState.Landed => BoardColumn.Landed,
        _ => null,
    };

    /// <summary>The state an issue moved to a column takes: the column's own, a review waiting for the person.</summary>
    public static IssueState StateOf(BoardColumn column) => column switch
    {
        BoardColumn.Backlog => IssueState.Backlog,
        BoardColumn.Planning => IssueState.Planning,
        BoardColumn.Building => IssueState.Building,
        BoardColumn.Review => IssueState.ReviewWaiting,
        _ => IssueState.Landed,
    };

    /// <summary>The words a card shows beside its title for a state its column alone does not say; null for one it does.</summary>
    public static string? TagOf(IssueState state) => state switch
    {
        IssueState.Draft => "Draft",
        IssueState.PlanWaiting => "Plan waits for you",
        IssueState.Testing => "Testing",
        IssueState.ChangesRequested => "Changes requested",
        IssueState.ReviewWaiting => "Change waits for you",
        IssueState.Landing => "Landing",
        _ => null,
    };

    /// <summary>Whether a state waits for the person: a plan to approve, or a change to review.</summary>
    public static bool WaitsForPerson(IssueState state) => state is IssueState.PlanWaiting or IssueState.ReviewWaiting;

    /// <summary>Whether an issue waits for the person, as its level has it: work the orchestrator gave up on at every
    /// level; a plan (at Full control) or a change (below Auto) once the orchestrator has passed it.</summary>
    public static bool WaitsForPerson(IssueBoard board, Issue issue)
    {
        if (issue.Keys[IssueFile.NeedsKey] is { Length: > 0 })
        {
            return true;
        }
        string passed = issue.Keys[IssueFile.ReviewedKey] ?? "";
        bool reviewed = issue.State == IssueState.PlanWaiting ? passed == "plan" : issue.State == IssueState.ReviewWaiting && passed == "change";
        return reviewed && ControlLevels.WaitsForPerson(ControlLevels.Of(board, issue).Level, issue.State);
    }

    /// <summary>The words a card shows for an issue, as its level and the orchestrator have it.</summary>
    public static string? TagOf(IssueBoard board, Issue issue) => issue switch
    {
        _ when issue.Keys[IssueFile.NeedsKey] is { Length: > 0 } => "Needs you",
        { State: IssueState.PlanWaiting } when !WaitsForPerson(board, issue) => "Orchestrator reviewing the plan",
        { State: IssueState.ReviewWaiting } when !WaitsForPerson(board, issue) => "Orchestrator reviewing",
        _ => TagOf(issue.State),
    };

    /// <summary>The milestones a board can show, by name: each milestone's file and each an issue names, then null for the
    /// issues of none where there are any.</summary>
    public static IReadOnlyList<string?> Milestones(IssueBoard board)
    {
        List<string?> named = [.. board.Milestones.Select(m => m.Value.Title).Concat(board.Issues.Select(i => i.Value.Milestone).OfType<string>())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (board.Issues.Any(i => i.Value.Milestone is null))
        {
            named.Add(null);
        }
        return named;
    }

    /// <summary>A milestone's cards (the issues of none for null), each column's in the milestone's list order, then those
    /// it does not list by number.</summary>
    public static IReadOnlyDictionary<BoardColumn, IReadOnlyList<BoardCard>> Cards(IssueBoard board, string? milestone)
    {
        List<int> listed = milestone is not null && board.MilestoneOf(milestone) is { } file ? [.. file.Value.Order] : [];
        int PlaceOf(int id) => listed.IndexOf(id) is var at and >= 0 ? at : int.MaxValue;
        List<BoardCard> cards = [.. board.Issues
            .Where(i => i.Value.Milestone == milestone && Of(i.Value.State) is not null)
            .OrderBy(i => PlaceOf(i.Value.Id)).ThenBy(i => i.Value.Id)
            .Select(i => CardOf(board, i))];
        return All.ToDictionary(c => c.Column, c => (IReadOnlyList<BoardCard>)[.. cards.Where(card => card.Column == c.Column)]);
    }

    private static BoardCard CardOf(IssueBoard board, Placed<Issue> placed)
    {
        Issue issue = placed.Value;
        IReadOnlyList<(string Step, bool Done)> toDos = board.PlanOf(issue.Id) is { } plan ? PlanFile.ToDosOf(plan.Value) : [];
        int[] waits = [.. issue.After.Where(id => board.IssueOf(id)?.Value.State != IssueState.Landed)];
        return new BoardCard(issue.Id, issue.Title, placed.Path, Of(issue.State)!.Value, TagOf(board, issue), WaitsForPerson(board, issue), issue.State,
            SummaryOf(issue), toDos.Count(t => t.Done), toDos.Count,
            waits.Length == 0 || issue.State == IssueState.Landed ? null : "Waits on " + string.Join(", ", waits.Select(id => $"#{id}")));
    }

    /// <summary>The first line of what an issue is for, else of its body, a heading, a fence or a list's mark passed over;
    /// null where it says nothing yet.</summary>
    public static string? SummaryOf(Issue issue)
    {
        string text = issue.Section(IssueFile.WhatItsFor) ?? issue.Text[issue.Keys.BodyStart..];
        for (int start = 0; start < text.Length; start = TextNavigation.NextLineStart(text, start))
        {
            string line = text[start..TextNavigation.LineEnd(text, start)].Trim();
            if (line.Length > 0 && !line.StartsWith('#') && !line.StartsWith("```", StringComparison.Ordinal) && !line.StartsWith("~~~", StringComparison.Ordinal))
            {
                string words = line.TrimStart('-', '*', ' ').Trim();
                return words.Length > 0 ? words : null;
            }
        }
        return null;
    }

    /// <summary>The cards a filter shows of a column's.</summary>
    public static IReadOnlyList<BoardCard> Shown(IReadOnlyList<BoardCard> cards, BoardFilter filter) => filter switch
    {
        BoardFilter.NeedsYou => [.. cards.Where(c => c.WaitsForPerson)],
        BoardFilter.AgentsWorking => [.. cards.Where(c => c.Doing is not null)],
        _ => cards,
    };

    /// <summary>How far a milestone's issues (the issues of none for null) have come.</summary>
    public static MilestoneProgress Progress(IssueBoard board, string? milestone)
    {
        IReadOnlyDictionary<BoardColumn, IReadOnlyList<BoardCard>> cards = Cards(board, milestone);
        int working = cards[BoardColumn.Planning].Count + cards[BoardColumn.Building].Count + cards[BoardColumn.Review].Count;
        return new MilestoneProgress(cards[BoardColumn.Landed].Count, working, cards.Values.Sum(c => c.Count));
    }

    /// <summary>The issues that wait for the person, in any milestone, oldest first: what "Next for you" offers in turn.</summary>
    public static IReadOnlyList<Issue> WaitingInTurn(IssueBoard board) =>
        [.. board.Issues.Select(i => i.Value).Where(i => WaitsForPerson(board, i)).OrderBy(i => i.Id)];

    /// <summary>How many of the folder's issues, in any milestone, wait for the person.</summary>
    public static int WaitingForPerson(IssueBoard board) => board.Issues.Count(i => WaitsForPerson(board, i.Value));
}
