using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Why a list over the folder's projects sees nothing of one of them.</summary>
public enum WhyLeftOut
{
    Unloaded,
    Missing,
    Failed,
}

/// <summary>A project a list went without, and why, said one way by every list that couldn't see every project
/// (<see cref="Without"/>): the folder's are <see cref="ProjectSession.LeftOut"/>.</summary>
public sealed record ProjectLeftOut(ProjectModel Project, WhyLeftOut Why)
{
    /// <summary>What a list says it went without, each project with why; null where it saw every one.</summary>
    public static Words? Without(IReadOnlyList<ProjectLeftOut> left) =>
        left.Count == 0 ? null : Refusals.WithoutProjects(Plural.Listed([.. left.Select(l => l.Said)]));

    /// <summary>It by its name with why: "Data (unloaded)".</summary>
    private Words Said => Why switch
    {
        WhyLeftOut.Unloaded => Refusals.LeftOutUnloaded(Project.Shown),
        WhyLeftOut.Missing => Refusals.LeftOutMissing(Project.Shown),
        _ => Refusals.LeftOutFailed(Project.Shown),
    };

    /// <summary>Why those that did not load didn't, in MSBuild's words, a line each: the tip of what says they are left out;
    /// null with none.</summary>
    public static Words? Failures(IReadOnlyList<ProjectLeftOut> left) =>
        left.Select(l => l is { Why: WhyLeftOut.Failed, Project.Problem: { } problem } ? LaunchWords.PublishDidNotLoad(l.Project.Shown, problem) : null).OfType<Words>().ToArray() is { Length: > 0 } said
            ? Words.Joined("\n", said) : null;
}
