using Passenger.AgentMode.Issues;

namespace Passenger.AgentMode.Gates;

/// <summary>How much the orchestrator does on its own: at Auto it approves plans and lands changes; at Review before
/// landing it approves plans and each change waits for the person's Land; at Full control the person approves each plan
/// and each change. The orchestrator reviews first at every level, and Revert is the person's at every level.</summary>
public enum ControlLevel
{
    Auto,
    Review,
    Full,
}

/// <summary>Where an issue's level comes from: the issue's own key, its milestone's, the project's, or the default.</summary>
public enum LevelFrom
{
    Issue,
    Milestone,
    Project,
    Default,
}

/// <summary>The level an issue runs at, the most specific that says one winning: the issue's <c>level:</c> key, its
/// milestone's, then the project's (<see cref="IssueFolder.ProjectOf"/>), else <see cref="Default"/>.</summary>
public static class ControlLevels
{
    /// <summary>The key a level is kept under, in an issue's, a milestone's and the project's front matter.</summary>
    public const string Key = "level";

    /// <summary>The level where nothing says one: the owner's design, the orchestrator landing on its own.</summary>
    public const ControlLevel Default = ControlLevel.Auto;

    /// <summary>The level an issue runs at and where that comes from.</summary>
    public static (ControlLevel Level, LevelFrom From) Of(IssueBoard board, Issue issue)
    {
        if (Parse(issue.Keys[Key]) is { } own)
        {
            return (own, LevelFrom.Issue);
        }
        if (issue.Milestone is { } title && board.MilestoneOf(title) is { } milestone && Parse(milestone.Value.Keys[Key]) is { } its)
        {
            return (its, LevelFrom.Milestone);
        }
        return OfProject(board) is { } project ? (project, LevelFrom.Project) : (Default, LevelFrom.Default);
    }

    /// <summary>The level the project's file sets, or null where it sets none.</summary>
    public static ControlLevel? OfProject(IssueBoard board) => Parse(board.Project?[Key]);

    /// <summary>The level a milestone's file sets, or null where it sets none.</summary>
    public static ControlLevel? OfMilestone(IssueBoard board, string? milestone) =>
        milestone is not null && board.MilestoneOf(milestone) is { } placed ? Parse(placed.Value.Keys[Key]) : null;

    /// <summary>The level a milestone's issues run at where they set none: the milestone's, else the project's, else the default.</summary>
    public static ControlLevel ForMilestone(IssueBoard board, string? milestone) => OfMilestone(board, milestone) ?? OfProject(board) ?? Default;

    /// <summary>A level's word in the files: auto, review, full.</summary>
    public static string WordOf(ControlLevel level) => level switch
    {
        ControlLevel.Review => "review",
        ControlLevel.Full => "full",
        _ => "auto",
    };

    /// <summary>A level's name as the person reads it.</summary>
    public static string NameOf(ControlLevel level) => level switch
    {
        ControlLevel.Review => "Review before landing",
        ControlLevel.Full => "Full control",
        _ => "Auto",
    };

    /// <summary>The level a word names, or null for none or a word naming no level.</summary>
    public static ControlLevel? Parse(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "auto" => ControlLevel.Auto,
        "review" => ControlLevel.Review,
        "full" => ControlLevel.Full,
        _ => null,
    };

    /// <summary>Whether a state waits for the person at a level: a plan only at Full control, a change at Review before
    /// landing and Full control; work the orchestrator gave up on waits at every level (<see cref="IssueFile.NeedsKey"/>).</summary>
    public static bool WaitsForPerson(ControlLevel level, IssueState state) => state switch
    {
        IssueState.PlanWaiting => level == ControlLevel.Full,
        IssueState.ReviewWaiting => level != ControlLevel.Auto,
        _ => false,
    };
}
