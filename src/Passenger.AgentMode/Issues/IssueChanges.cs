using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Plans;

namespace Passenger.AgentMode.Issues;

/// <summary>One file a change writes: its path, its whole new text, and whether it is made new (written only where no file
/// is there yet, in the folder's own line breaks) rather than changed in place.</summary>
public sealed record FileWrite(string Path, string Text, bool New);

/// <summary>A change of agent mode's files, named as Undo names it, and every file it writes, written as one.</summary>
public sealed record IssueChange(string Title, IReadOnlyList<FileWrite> Writes);

/// <summary>Each change the board makes, worked out from what the board read as the files it writes, nothing written yet:
/// so a change and its Undo are one, and what it writes is held by unit tests. An issue's order lives in its milestone's
/// list alone, so a change of milestone or of order writes lists, a change of state the issue's file alone.</summary>
public static class IssueChanges
{
    /// <summary>A new issue in the backlog, with the next id, at the end of <paramref name="milestone"/>'s list (made too
    /// where the folder has none of that title); in no milestone with null.</summary>
    public static IssueChange NewIssue(IssueBoard board, string title, string? milestone)
    {
        Issue issue = IssueFile.New(board.NextId, title, milestone, "\n");
        List<FileWrite> writes = [new FileWrite(IssueFolder.NewIssuePath(board.Folder, issue), issue.Text, New: true)];
        if (milestone is not null)
        {
            writes.Add(Listed(board, milestone, [.. Order(board, milestone), issue.Id], issue));
        }
        return new IssueChange($"New Issue #{issue.Id}", writes);
    }

    /// <summary>Several new issues at once, as the person adds an orchestrator's proposal: each in the backlog at the end of
    /// the milestone's list in the order given, each waiting on those of the proposal it names by its place among them
    /// (from 1), with what it is for and when it is done where the proposal says, one change Undo takes back whole.</summary>
    public static IssueChange NewIssues(IssueBoard board, IReadOnlyList<Agents.ProposedIssue> proposed, string? milestone)
    {
        List<Issue> made = [];
        for (int i = 0; i < proposed.Count; i++)
        {
            Issue issue = IssueFile.New(board.NextId + i, proposed[i].Title, milestone, "\n");
            if (proposed[i].WhatItsFor is { Length: > 0 } purpose)
            {
                issue = IssueFile.WithSection(issue, IssueFile.WhatItsFor, purpose);
            }
            if (proposed[i].DoneWhen is { Length: > 0 } done)
            {
                issue = IssueFile.WithSection(issue, IssueFile.DoneWhen, "- " + done);
            }
            IReadOnlyList<int> after = [.. proposed[i].After.Where(at => at >= 1 && at <= proposed.Count && at != i + 1).Select(at => board.NextId + at - 1)];
            made.Add(after.Count > 0 ? IssueFile.WithAfter(issue, after) : issue);
        }
        List<FileWrite> writes = [.. made.Select(issue => new FileWrite(IssueFolder.NewIssuePath(board.Folder, issue), issue.Text, New: true))];
        if (milestone is not null && made.Count > 0)
        {
            writes.Add(ListedMaking(board, milestone, [.. Order(board, milestone), .. made.Select(i => i.Id)], made));
        }
        return new IssueChange(made.Count == 1 ? $"New Issue #{made[0].Id}" : $"New Issues #{made[0].Id} to #{made[^1].Id}", writes);
    }

    /// <summary>The issue in another state, as <paramref name="by"/> asks: refused (<see cref="MoveRefused"/>) where the
    /// Gatekeeper says that mover may not make that move.</summary>
    public static IssueChange NewState(IssueBoard board, int id, IssueState state, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        Gate(board, issue, state, by);
        return new IssueChange($"Move #{id} to {IssueStates.WordOf(state)}", [Rewritten(issue, IssueFile.WithState(issue.Value, state))]);
    }

    /// <summary>Several issues dropped at once (a list's Drop, Drop All Landed), each in its own file, one change Undo takes
    /// back whole; refused whole where the Gatekeeper refuses any of them.</summary>
    public static IssueChange Dropped(IssueBoard board, IReadOnlyList<int> ids, Mover by)
    {
        List<FileWrite> writes = [.. ids.SelectMany(id => NewState(board, id, IssueState.Dropped, by).Writes)];
        return new IssueChange(ids.Count == 1 ? $"Drop #{ids[0]}" : $"Drop {ids.Count} issues", writes);
    }

    /// <summary>The control level an issue runs at, set by the person on the issue itself (null for none, its milestone's
    /// then), logged in its History; refused to anyone else.</summary>
    public static IssueChange IssueLevel(IssueBoard board, int id, ControlLevel? level, string when, Mover by)
    {
        Refuse(Gatekeeper.WhyNotLevel(by));
        Placed<Issue> issue = Sure(board, id);
        (ControlLevel was, LevelFrom from) = ControlLevels.Of(board, issue.Value);
        Issue set = IssueFile.Read(issue.Value.Keys.With(ControlLevels.Key, level is { } l ? ControlLevels.WordOf(l) : "")).Sure;
        string said = level is { } now
            ? $"You set {ControlLevels.NameOf(now)} (was {ControlLevels.NameOf(was)}{(from == LevelFrom.Issue ? "" : ", from the " + from.ToString().ToLowerInvariant())})"
            : $"You let it follow its milestone (was {ControlLevels.NameOf(was)})";
        return new IssueChange($"Level of #{id}", [Rewritten(issue, IssueFile.WithHistory(set, when, said))]);
    }

    /// <summary>The control level a milestone's issues run at where they set none (null for none, the project's then).</summary>
    public static IssueChange MilestoneLevel(IssueBoard board, string milestone, ControlLevel? level, Mover by)
    {
        Refuse(Gatekeeper.WhyNotLevel(by));
        Placed<Milestone> placed = board.MilestoneOf(milestone) ?? throw new ArgumentException($"The board has no milestone {milestone}", nameof(milestone));
        string text = placed.Value.Keys.With(ControlLevels.Key, level is { } l ? ControlLevels.WordOf(l) : "");
        return new IssueChange($"Level of milestone {milestone}", [new FileWrite(placed.Path, text, New: false)]);
    }

    /// <summary>The control level of the whole project, in its own file, made where the folder has none.</summary>
    public static IssueChange ProjectLevel(IssueBoard board, ControlLevel level, Mover by)
    {
        Refuse(Gatekeeper.WhyNotLevel(by));
        string word = ControlLevels.WordOf(level);
        string text = board.Project is { } keys ? keys.With(ControlLevels.Key, word) : $"{FrontMatter.Fence}\n{ControlLevels.Key}: {word}\n{FrontMatter.Fence}\n";
        return new IssueChange("Project level", [new FileWrite(IssueFolder.ProjectOf(board.Folder), text, New: board.Project is null)]);
    }

    /// <summary>The orchestrator reviewed and passed an issue's plan or change ("plan", "change"), so it now waits for the
    /// person where the level asks for them; its reasons logged.</summary>
    public static IssueChange Reviewed(IssueBoard board, int id, string what, string reasons, string when, Mover by)
    {
        Refuse(by is Mover.Orchestrator or Mover.Person ? null : "Only the orchestrator reviews a subagent's work");
        Placed<Issue> issue = Sure(board, id);
        Issue passed = IssueFile.Read(issue.Value.Keys.With(IssueFile.ReviewedKey, what)).Sure;
        return new IssueChange($"Review #{id}", [Rewritten(issue, IssueFile.WithHistory(passed, when, $"The orchestrator passed the {what}: {Agents.Plainly.Line(reasons)}"))]);
    }

    private static Issue Unreviewed(Issue issue) =>
        issue.Keys[IssueFile.ReviewedKey] is { Length: > 0 } ? IssueFile.Read(issue.Keys.With(IssueFile.ReviewedKey, "")).Sure : issue;

    private static string Who(Mover by) => by switch
    {
        Mover.Orchestrator => "The orchestrator",
        Mover.Person => "You",
        Mover.Agent => "Its agent",
        _ => "Passenger",
    };

    /// <summary>The orchestrator gave up on an issue: why, and what it asks the person, kept on it until they answer, and logged.</summary>
    public static IssueChange GaveUp(IssueBoard board, int id, string why, string when, Mover by)
    {
        if (by is not (Mover.Orchestrator or Mover.Person))
        {
            throw new MoveRefused("Only the orchestrator gives up on an issue");
        }
        Placed<Issue> issue = Sure(board, id);
        Issue stopped = IssueFile.Read(issue.Value.Keys.With(IssueFile.NeedsKey, why)).Sure;
        return new IssueChange($"#{id} needs you", [Rewritten(issue, IssueFile.WithHistory(stopped, when, "The orchestrator stopped: " + why))]);
    }

    /// <summary>The person's answer to what the orchestrator asked when it gave up: the ask let go, the answer logged.</summary>
    public static IssueChange AnsweredNeeds(IssueBoard board, int id, string answer, string when, Mover by)
    {
        Refuse(by == Mover.Person ? null : "Only you answer what the orchestrator asks you");
        Placed<Issue> issue = Sure(board, id);
        Issue going = IssueFile.Read(issue.Value.Keys.With(IssueFile.NeedsKey, "")).Sure;
        return new IssueChange($"Answer #{id}", [Rewritten(issue, IssueFile.WithHistory(going, when, "You answered: " + answer))]);
    }

    /// <summary>A line logged on an issue: a note the person left for the orchestrator, or what the orchestrator did.</summary>
    public static IssueChange Logged(IssueBoard board, int id, string when, string what)
    {
        Placed<Issue> issue = Sure(board, id);
        return new IssueChange($"Note on #{id}", [Rewritten(issue, IssueFile.WithHistory(issue.Value, when, what))]);
    }

    private static void Refuse(string? why)
    {
        if (why is not null)
        {
            throw new MoveRefused(why);
        }
    }

    /// <summary>The issue's sections written anew by the person, each by its heading, the rest of the file as it was.</summary>
    public static IssueChange NewSections(IssueBoard board, int id, IReadOnlyList<(string Heading, string Body)> sections)
    {
        Placed<Issue> issue = Sure(board, id);
        Issue written = issue.Value;
        foreach ((string heading, string body) in sections)
        {
            written = IssueFile.WithSection(written, heading, body.Trim('\r', '\n').ReplaceLineEndings(written.Keys.LineBreak));
        }
        return new IssueChange($"Edit #{id}", [Rewritten(issue, written)]);
    }

    /// <summary>The issue's new title, its milestone's list naming it so too.</summary>
    public static IssueChange NewTitle(IssueBoard board, int id, string title)
    {
        Placed<Issue> issue = Sure(board, id);
        Issue named = IssueFile.WithTitle(issue.Value, title);
        List<FileWrite> writes = [Rewritten(issue, named)];
        if (named.Milestone is { } milestone && board.MilestoneOf(milestone) is not null)
        {
            writes.Add(Listed(board, milestone, Order(board, milestone), named));
        }
        return new IssueChange($"Rename #{id}", writes);
    }

    /// <summary>The issue in another milestone, or none with null: out of its old list, at the end of its new one.</summary>
    public static IssueChange NewMilestone(IssueBoard board, int id, string? milestone)
    {
        Placed<Issue> issue = Sure(board, id);
        Issue moved = IssueFile.WithMilestone(issue.Value, milestone);
        List<FileWrite> writes = [Rewritten(issue, moved)];
        if (issue.Value.Milestone is { } left && left != milestone && board.MilestoneOf(left) is not null)
        {
            writes.Add(Listed(board, left, [.. Order(board, left).Where(i => i != id)], null));
        }
        if (milestone is not null && milestone != issue.Value.Milestone)
        {
            writes.Add(Listed(board, milestone, [.. Order(board, milestone).Where(i => i != id), id], moved));
        }
        return new IssueChange(milestone is null ? $"Take #{id} out of its milestone" : $"Move #{id} to {milestone}", writes);
    }

    /// <summary>A milestone's issues in a new order, its list alone written again.</summary>
    public static IssueChange NewOrder(IssueBoard board, string milestone, IReadOnlyList<int> order) =>
        new($"Reorder {milestone}", [Listed(board, milestone, order, null)]);

    /// <summary>A new milestone with no issue, its Goal and Issues empty.</summary>
    public static IssueChange NewMilestone(IssueBoard board, string title) =>
        new($"New Milestone {title.Trim()}", [new FileWrite(IssueFolder.NewMilestonePath(board.Folder, title), MilestoneFile.New(title, "\n").Text, New: true)]);

    /// <summary>The issue a place earlier (<paramref name="step"/> -1) or later (1) among its column's cards: swapped in its
    /// milestone's list with the card beside it there, those the list leaves out taken in after it by number. Null at the
    /// column's end, or for an issue of no milestone, which has no order of its own.</summary>
    public static IssueChange? MovedInColumn(IssueBoard board, int id, int step)
    {
        if (Sure(board, id).Value.Milestone is not { } milestone)
        {
            return null;
        }
        (BoardColumn column, IReadOnlyList<BoardCard> cards) = BoardColumns.Cards(board, milestone).First(c => c.Value.Any(card => card.Id == id));
        int at = cards.ToList().FindIndex(c => c.Id == id);
        return at + step < 0 || at + step >= cards.Count ? null : Placed(board, id, column, at + step, Mover.Person);
    }

    /// <summary>The issue's card placed in <paramref name="column"/> before the card at <paramref name="index"/> among that
    /// column's others (after them all past their end): the issue taking the column's own state where it is another
    /// column's, and its place in its milestone's list, those the list leaves out taken in after it by number. Null where
    /// that changes nothing, a drop where it was, or a drop in its own column of an issue of no milestone.</summary>
    public static IssueChange? Placed(IssueBoard board, int id, BoardColumn column, int index, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        bool across = BoardColumns.Of(issue.Value.State) != column;
        if (across)
        {
            Gate(board, issue, BoardColumns.StateOf(column), by);
        }
        if (!across && BoardColumns.Cards(board, issue.Value.Milestone)[column].ToList().FindIndex(c => c.Id == id) is var stands
            && Math.Clamp(index, 0, BoardColumns.Cards(board, issue.Value.Milestone)[column].Count - 1) == stands)
        {
            return null;
        }
        Issue moved = across ? IssueFile.WithState(issue.Value, BoardColumns.StateOf(column)) : issue.Value;
        List<FileWrite> writes = across ? [Rewritten(issue, moved)] : [];
        if (issue.Value.Milestone is { } milestone)
        {
            List<int> was = [.. Order(board, milestone)];
            was.AddRange(board.Issues.Where(i => i.Value.Milestone == milestone && !was.Contains(i.Value.Id)).Select(i => i.Value.Id).Order());
            List<int> others = [.. BoardColumns.Cards(board, milestone)[column].Select(c => c.Id).Where(i => i != id)];
            List<int> order = [.. was.Where(i => i != id)];
            int at = Math.Clamp(index, 0, others.Count) is var place && place < others.Count ? order.IndexOf(others[place])
                : others.Count > 0 ? order.IndexOf(others[^1]) + 1 : order.Count;
            order.Insert(at, id);
            if (!order.SequenceEqual(was))
            {
                writes.Add(Listed(board, milestone, order, null));
            }
        }
        return writes.Count == 0 ? null
            : new IssueChange(across ? $"Move #{id} to {IssueStates.WordOf(BoardColumns.StateOf(column))}" : $"Move #{id}", writes);
    }

    /// <summary>Approve Plan: the issue's plan marked approved at <paramref name="when"/> and the issue on to building, one
    /// change, the person's alone (the Gatekeeper refuses any other); refused where the issue waits on no plan.</summary>
    public static IssueChange ApprovePlan(IssueBoard board, int id, string when, Mover by)
    {
        (Placed<Issue> issue, Placed<Plan> plan) = Waiting(board, id);
        Gate(board, issue, IssueState.Building, by);
        return new IssueChange($"Approve #{id}'s Plan",
        [
            new FileWrite(plan.Path, PlanFile.Approved(plan.Value, when).Text, New: false),
            Rewritten(issue, IssueFile.WithHistory(IssueFile.WithState(issue.Value, IssueState.Building), when, $"{Who(by)} approved the plan")),
        ]);
    }

    /// <summary>Ask Again: the person's note added to the issue's plan and the issue back to planning, one change.</summary>
    public static IssueChange AskAgain(IssueBoard board, int id, string note, Mover by)
    {
        (Placed<Issue> issue, Placed<Plan> plan) = Waiting(board, id);
        Gate(board, issue, IssueState.Planning, by);
        return new IssueChange($"Ask Again for #{id}'s Plan",
        [
            new FileWrite(plan.Path, PlanFile.WithNote(plan.Value, note).Text, New: false),
            Rewritten(issue, IssueFile.WithHistory(IssueFile.WithState(issue.Value, IssueState.Planning), Agents.Moments.Now(), $"{Who(by)} asked for the plan again")),
        ]);
    }

    /// <summary>The agent's plan for an issue it planned: its file written in the agent's words, the person's notes of an
    /// earlier plan kept under them, and the issue on to wait for the person, one change.</summary>
    public static IssueChange PlanWritten(IssueBoard board, int id, string words, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        Gate(board, issue, IssueState.PlanWaiting, by);
        Placed<Plan>? had = board.PlanOf(id);
        Plan plan = PlanFile.New(id, words, had?.Value.Keys.LineBreak ?? "\n");
        if (had?.Value.Section(PlanFile.YourNotes) is { Length: > 0 } notes)
        {
            plan = PlanFile.Read(Sections.With(plan.Text, plan.Keys.BodyStart, PlanFile.YourNotes, notes, plan.Keys.LineBreak)).Sure;
        }
        List<FileWrite> writes =
        [
            new FileWrite(had?.Path ?? PlanFile.PathOf(board.Folder, id), plan.Text, New: had is null),
            Rewritten(issue, Unreviewed(IssueFile.WithState(issue.Value, IssueState.PlanWaiting))),
        ];
        if (had is not null)
        {
            writes.Add(new FileWrite(PlanFile.PreviousOf(board.Folder, id), had.Value.Text, New: board.PreviousPlanOf(id) is null));
        }
        return new IssueChange($"Plan #{id}", writes);
    }

    /// <summary>The agent's report of an issue it built and tested: the issue's review file holding it, and the issue on to
    /// wait for the person's review, one change.</summary>
    public static IssueChange Reported(IssueBoard board, int id, string report, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        Gate(board, issue, IssueState.ReviewWaiting, by);
        string path = Path.Combine(IssueFolder.ReviewsOf(board.Folder), id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".md");
        string text = $"# #{id} {issue.Value.Title}\n\n## The agent's report\n{report.Trim('\r', '\n')}\n";
        bool made = !board.Reviews.Contains(path, StringComparer.Ordinal);
        return new IssueChange($"Report #{id}", [new FileWrite(path, text, New: made), Rewritten(issue, Unreviewed(IssueFile.WithState(issue.Value, IssueState.ReviewWaiting)))]);
    }

    /// <summary>The issue landed, as Passenger lands it, the commit it landed as kept in its file for Revert.</summary>
    public static IssueChange Landed(IssueBoard board, int id, string commit, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        Gate(board, issue, IssueState.Landed, by);
        Issue landed = IssueFile.Read(IssueFile.WithState(issue.Value, IssueState.Landed).Keys.With(IssueFile.LandedKey, commit)).Sure;
        return new IssueChange($"Land #{id}", [Rewritten(issue, IssueFile.WithHistory(landed, Agents.Moments.Now(), $"Landed as {commit[..Math.Min(7, commit.Length)]}"))]);
    }

    /// <summary>A landed change taken back by the person: the issue to the backlog again, the commit it landed as let go.</summary>
    public static IssueChange Reverted(IssueBoard board, int id, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        Gate(board, issue, IssueState.Backlog, by);
        Issue back = IssueFile.Read(IssueFile.WithState(issue.Value, IssueState.Backlog).Keys.With(IssueFile.LandedKey, "")).Sure;
        return new IssueChange($"Revert #{id}", [Rewritten(issue, back)]);
    }

    /// <summary>The heading over the person's notes on a change, in its review file, which the agent builds again from.</summary>
    public const string YourNotesOnChange = "Your notes on the change";

    /// <summary>A change sent back by the person: its notes added under the review's own heading, and the issue to Changes
    /// Requested, where its agent takes it to build again.</summary>
    public static IssueChange RequestChanges(IssueBoard board, int id, string notes, Mover by)
    {
        Placed<Issue> issue = Sure(board, id);
        if (issue.Value.State != IssueState.ReviewWaiting)
        {
            throw new MoveRefused($"#{id} has no change waiting for your review: it is {IssueStates.WordOf(issue.Value.State)}");
        }
        Gate(board, issue, IssueState.ChangesRequested, by);
        string path = Path.Combine(IssueFolder.ReviewsOf(board.Folder), id.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".md");
        string had = board.ReportOf(id) ?? $"# #{id} {issue.Value.Title}\n";
        int from = Sections.Of(had, 0) is [var first, ..] ? first.HeadingStart : had.Length;
        string kept = Sections.Text(had, from, YourNotesOnChange) is { Length: > 0 } earlier ? earlier + "\n" : "";
        string line = "- " + notes.ReplaceLineEndings(" ").Trim();
        string text = Sections.With(had, from, YourNotesOnChange, kept + line, "\n");
        bool made = !board.Reviews.Contains(path, StringComparer.Ordinal);
        return new IssueChange($"Request Changes on #{id}", [new FileWrite(path, text, New: made),
            Rewritten(issue, IssueFile.WithHistory(IssueFile.WithState(issue.Value, IssueState.ChangesRequested), Agents.Moments.Now(), $"{Who(by)} sent the change back: {Agents.Plainly.Line(notes)}"))]);
    }

    /// <summary>An issue waiting on its plan, and that plan; refused where it waits on none.</summary>
    private static (Placed<Issue> Issue, Placed<Plan> Plan) Waiting(IssueBoard board, int id)
    {
        Placed<Issue> issue = Sure(board, id);
        if (issue.Value.State != IssueState.PlanWaiting)
        {
            throw new MoveRefused($"#{id} is not waiting on its plan: it is {IssueStates.WordOf(issue.Value.State)}");
        }
        return (issue, board.PlanOf(id) ?? throw new MoveRefused($"#{id} has no plan to look at: its file {Path.GetFileName(PlanFile.PathOf(board.Folder, id))} is not there"));
    }

    /// <summary>Throws where the Gatekeeper refuses <paramref name="by"/> the issue's move to <paramref name="to"/>.</summary>
    private static void Gate(IssueBoard board, Placed<Issue> issue, IssueState to, Mover by)
    {
        if (Gatekeeper.WhyNot(issue.Value.State, to, by, ControlLevels.Of(board, issue.Value).Level) is { } why)
        {
            throw new MoveRefused(why);
        }
    }

    private static Placed<Issue> Sure(IssueBoard board, int id) =>
        board.IssueOf(id) ?? throw new ArgumentException($"The board has no issue #{id}", nameof(id));

    private static FileWrite Rewritten(Placed<Issue> issue, Issue now) => new(issue.Path, now.Text, New: false);

    private static IReadOnlyList<int> Order(IssueBoard board, string milestone) => board.MilestoneOf(milestone)?.Value.Order ?? [];

    /// <summary>A milestone's list written again in <paramref name="order"/>, each line titled by the board's issue, else by
    /// <paramref name="named"/>, the issue the change makes or renames; the milestone made new where the folder has none.</summary>
    private static FileWrite Listed(IssueBoard board, string milestone, IReadOnlyList<int> order, Issue? named) =>
        ListedMaking(board, milestone, order, named is null ? [] : [named]);

    /// <summary>As <see cref="Listed"/>, for several issues the change makes.</summary>
    private static FileWrite ListedMaking(IssueBoard board, string milestone, IReadOnlyList<int> order, IReadOnlyList<Issue> named)
    {
        (int Id, string Title)[] lines = [.. order.Select(id => (id, named.FirstOrDefault(n => n.Id == id)?.Title ?? board.IssueOf(id)?.Value.Title ?? ""))];
        if (board.MilestoneOf(milestone) is { } had)
        {
            return new FileWrite(had.Path, MilestoneFile.WithOrder(had.Value, lines).Text, New: false);
        }
        return new FileWrite(IssueFolder.NewMilestonePath(board.Folder, milestone), MilestoneFile.WithOrder(MilestoneFile.New(milestone, "\n"), lines).Text, New: true);
    }
}
