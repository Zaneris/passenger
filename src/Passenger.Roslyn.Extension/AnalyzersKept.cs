using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Passenger.Roslyn.Extension;

/// <summary>What the server's diagnostic analysis keeps of each project's analyzers, let go of once no project of the
/// workspace has them. As any analyzer changes on disk (a generator project of the solution built again) the server makes
/// every analyzer of the solution anew, and its analysis keeps each project's analyzers by the list it was given, and a
/// record of each analyzer it ran by its type, for good: every build kept the solution's every analyzer, and all each one
/// holds, for as long as the server ran (#2820). Any thread.</summary>
internal static class AnalyzersKept
{
    /// <summary>Lets go of the analyzers the workspace's analysis keeps for lists no project of its solution now has, and of
    /// its records of the analyzers it ran, which it keeps for telemetry it never sends here.</summary>
    public static void LetGoOfOld(Microsoft.CodeAnalysis.Workspace workspace)
    {
        if (workspace.Services.GetService<IDiagnosticAnalyzerService>() is not DiagnosticAnalyzerService service)
        {
            return;
        }
        ImmutableInterlocked.Update(ref service._projectAnalyzerStateMap, static (kept, solution) =>
        {
            List<(ProjectId, IReadOnlyList<AnalyzerReference>)> old = [];
            foreach ((ProjectId, IReadOnlyList<AnalyzerReference>) key in kept.Keys)
            {
                if (solution.GetProject(key.Item1) is not { } project || !kept.KeyComparer.Equals(key, (project.Id, project.AnalyzerReferences)))
                {
                    old.Add(key);
                }
            }
            return old.Count == 0 ? kept : kept.RemoveRange(old);
        }, workspace.CurrentSolution);
        service._telemetry.ReportAndClear(correlationId: 0);
    }

    /// <summary>Lets go of what the workspace keeps of old analyzers whenever a change gives a project other analyzers or
    /// takes one away, for as long as the workspace lives.</summary>
    public static IDisposable Follow(Microsoft.CodeAnalysis.Workspace workspace) => workspace.RegisterWorkspaceChangedHandler(change =>
    {
        if (change.Kind is WorkspaceChangeKind.ProjectChanged or WorkspaceChangeKind.ProjectReloaded
            && change.ProjectId is { } changed
            && change.OldSolution.GetProject(changed)?.AnalyzerReferences == change.NewSolution.GetProject(changed)?.AnalyzerReferences)
        {
            return;
        }
        if (change.Kind is WorkspaceChangeKind.ProjectChanged or WorkspaceChangeKind.ProjectReloaded or WorkspaceChangeKind.ProjectRemoved
            or WorkspaceChangeKind.SolutionChanged or WorkspaceChangeKind.SolutionReloaded or WorkspaceChangeKind.SolutionRemoved or WorkspaceChangeKind.SolutionCleared)
        {
            LetGoOfOld(workspace);
        }
    });
}
