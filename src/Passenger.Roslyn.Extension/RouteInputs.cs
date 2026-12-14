using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

internal static partial class RouteReading
{
    // Keep only stamps and the registrations that affect a library, never the old solution or its symbols.
    private static readonly SolutionKept<ProjectId, RouteInputs> Inputs = SolutionKept.ByProject<RouteInputs>();

    private sealed record RouteInputs(
        VersionStamp Declarations,
        Dictionary<ProjectId, GroupVersion> Groups,
        HashSet<ControllerMap>? Controllers);

    // A caller's own bodies matter. Of its dependencies, only declarations and the helpers we actually followed do.
    private readonly record struct GroupVersion(VersionStamp Text, VersionStamp Declarations)
    {
        public static async Task<GroupVersion> OfAsync(Project project, CancellationToken cancel) => new(
            await project.GetLatestDocumentVersionAsync(cancel).ConfigureAwait(false),
            await project.GetDependentSemanticVersionAsync(cancel).ConfigureAwait(false));
    }

    private static async Task<bool> UnchangedAsync(
        IEnumerable<Project> targets,
        IReadOnlyDictionary<ProjectId, RouteInputs> previous,
        RouteCalls calls,
        CancellationToken cancel)
    {
        foreach (Project project in targets)
        {
            if (!previous.TryGetValue(project.Id, out RouteInputs? before)
                || await project.GetDependentSemanticVersionAsync(cancel).ConfigureAwait(false) != before.Declarations)
            {
                return false;
            }

            foreach ((ProjectId id, GroupVersion version) in before.Groups)
            {
                if (project.Solution.GetProject(id) is not { } other
                    || await GroupVersion.OfAsync(other, cancel).ConfigureAwait(false) != version)
                {
                    return false;
                }
            }

            // An edit to the app only affects its libraries' controllers if their mount points changed.
            if (before.Controllers is { } mappings)
            {
                if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
                {
                    return false;
                }
                ProjectRoutes reading = new(project, compilation, [], calls, cancel);
                if (!mappings.SetEquals(await reading.ControllerMappingsAsync().ConfigureAwait(false)))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private sealed partial class ProjectRoutes
    {
        private readonly HashSet<ProjectId> followed = [];
        private HashSet<ControllerMap>? mappings;

        private void Follow(Project other)
        {
            if (other.Id != project.Id)
            {
                followed.Add(other.Id);
            }
        }

        public async Task<RouteInputs> InputsAsync()
        {
            Dictionary<ProjectId, GroupVersion> groups = [];
            foreach (ProjectId id in followed)
            {
                Project other = project.Solution.GetProject(id)!;
                groups.Add(id, await GroupVersion.OfAsync(other, cancel).ConfigureAwait(false));
            }
            VersionStamp declarations = await project.GetDependentSemanticVersionAsync(cancel).ConfigureAwait(false);
            return new RouteInputs(declarations, groups, mappings);
        }
    }
}
