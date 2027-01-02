using System.Text;
using Passenger.Core;
using Passenger.Host;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What the C# language server restores the projects of a solution by, as it asks before each restore: the solution, or a
/// filter of it where a project it lists is gone (<see cref="GoneProjects"/>), and one file for those due that its configuration
/// doesn't build, which a restore of it passes over (<see cref="RestoredTogether"/>). Both are written in the state's cache.</summary>
internal static class SolutionRestores
{
    /// <summary>The answer to a server about to restore the projects <paramref name="due"/>: where the solution can't be asked of
    /// MSBuild, or the cache can't be written, the server goes by the solution and each project alone. On any thread.</summary>
    public static async Task<RestoreTurn> TurnAsync(IReadOnlyList<string> due, Func<Task<ProjectHost>> hosting, WorkspaceModel read, BuildChoice? choice, string cache)
    {
        if (read.Solution is not { } solution)
        {
            return new RestoreTurn(null, [], null);
        }
        IReadOnlyList<string> leftOut = await LeftOutAsync(solution, hosting, choice).ConfigureAwait(false);
        HashSet<string> passedOver = new(leftOut, PathNames.Comparer);
        string[] apart = [.. due.Where(passedOver.Contains).Order(StringComparer.Ordinal)];
        string? together = null;
        try
        {
            together = apart.Length == 0 ? null : RestoredTogether.PathOf(solution.Path, apart, cache, Write);
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"The {Numbers.Said(apart.Length)} projects {solution.Path} doesn't build are restored one by one: {unwritten.Message}");
        }
        return new RestoreTurn(GoneProjects.Filter(solution.Path, cache, Write)?.Path, leftOut, together);
    }

    private static void Write(string file, string text) => AtomicFile.Write(file, Encoding.UTF8.GetBytes(text));

    /// <summary>The solution's projects that its configuration doesn't build, as MSBuild reads it.</summary>
    private static async Task<IReadOnlyList<string>> LeftOutAsync(SolutionModel solution, Func<Task<ProjectHost>> hosting, BuildChoice? choice)
    {
        try
        {
            SolutionBuild build = await (await hosting().ConfigureAwait(false)).SolutionBuildAsync(solution.Path, CancellationToken.None,
                choice is { OfSolution: true } ? new SolutionConfiguration(choice.Chosen.Configuration, choice.Chosen.Platform) : null).ConfigureAwait(false);
            HashSet<string> built = new(build.Projects.Select(p => p.Project), PathNames.Comparer);
            return build.Problem is not null ? [] : [.. solution.Projects.Where(p => p.Exists && !built.Contains(p.Path)).Select(p => p.Path)];
        }
        catch (Exception unread) when (unread is ProjectHostFailed or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Which projects of {solution.Path} its configuration leaves out was not read: {unread.Message}");
            return [];
        }
    }
}
