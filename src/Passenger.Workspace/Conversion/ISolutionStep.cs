using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>What a step looks at: projects as the solution holds them, the global properties a build gives each, the host that
/// evaluates each, and a file's text as the person has it, open or on disk (null for none).</summary>
public sealed record SolutionLook(IReadOnlyList<ProjectModel> Projects, Func<string, IReadOnlyDictionary<string, string>> PropertiesOf,
    Func<string, CancellationToken, Task<ProjectHost>> HostOf, Func<string, string?> Read);

/// <summary>One step of moving a solution on: it looks at the projects and says what it would change in each, given what the
/// person left out of an earlier look. It writes nothing; what is agreed to is written from its plans' writes, in one
/// command, and built after.</summary>
public interface ISolutionStep
{
    /// <summary>What the step makes of each project it is for, in the order they depend on each other; none where it has
    /// nothing to do.</summary>
    Task<IReadOnlyList<ProjectPlan>> LookAsync(SolutionLook look, PlanChoices choices, CancellationToken cancel = default);
}
