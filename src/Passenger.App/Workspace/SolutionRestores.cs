using System.Diagnostics;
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

    /// <summary>What restores the projects due, as the server would be told (<see cref="TurnAsync"/>).</summary>
    public static async Task<IReadOnlyList<string>> PathsAsync(string[] due, Func<Task<ProjectHost>> hosting, WorkspaceModel read, string cache)
    {
        // .NET's MSBuild refuses a solution with a web site of no project file whole.
        if (read.Solution is not { } solution || solution.WebSites.Any())
        {
            return due;
        }
        RestoreTurn by = await TurnAsync(due, hosting, read, read.Build, cache).ConfigureAwait(false);
        HashSet<string> leftOut = new(by.LeftOut, PathNames.Comparer), listed = new(solution.Projects.Select(p => p.Path), PathNames.Comparer);
        string[] apart = [.. due.Where(leftOut.Contains)];
        return
        [
            .. due.Any(p => listed.Contains(p) && !leftOut.Contains(p)) ? [by.Solution ?? solution.Path] : Array.Empty<string>(),
            .. apart.Length == 0 ? [] : by.Together is { } together ? [together] : apart,
            .. due.Where(p => !listed.Contains(p)),
        ];
    }

    /// <summary>A restore of Passenger's own by the .NET SDK, each line it writes <paramref name="heard"/>, ended with all it started as
    /// <paramref name="ending"/> is canceled; <paramref name="locked"/>: a lock file is kept to, never written, what it refuses said by the
    /// server's restore; <paramref name="more"/>: what its environment holds beside. Whether it ran to its end, whatever it came to.</summary>
    public static async Task<bool> RunAsync(string path, string folder, WorkspaceModel read, bool locked, IReadOnlyDictionary<string, string>? more, Action<string> heard, CancellationToken ending)
    {
        Process process;
        try
        {
            ProcessStartInfo start = ChildProcesses.DotnetCommand(["restore", path, "--nologo", "-nodeReuse:false", "-v:n"], folder);
            foreach ((string name, string value) in read.RestoredWith.Concat(more ?? new Dictionary<string, string>()))
            {
                start.Environment[name] = value;
            }
            if (locked)
            {
                start.Environment[CarriedProperties.RestoreLockedMode] = "true";
            }
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            process = await ChildProcesses.StartAsync(start).ConfigureAwait(false);
        }
        catch (Exception unstarted) when (unstarted is FileNotFoundException || ChildFailures.Of(unstarted))
        {
            IdeErrors.Write($"The restore of {path} did not start: {unstarted.Message}");
            return false;
        }
        using (process)
        {
            ChildProcesses.HoldFamily(process);
            using CancellationTokenRegistration stopping = ending.Register(() => ChildProcesses.Kill(process));
            await ChildProcesses.Hear(process, heard, heard, longest: 2000).ConfigureAwait(false);
        }
        return !ending.IsCancellationRequested;
    }
}
