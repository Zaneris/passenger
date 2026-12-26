using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The folder's own analyzer and generator projects built older than their sources, or not built (<see
/// cref="AnalyzerBuilds"/>), looked at again after what may change that: projects evaluated, files written, a build ended,
/// the window in front. What Problems' Toolset, the banner over a file of a project using one and an agent's diagnostics
/// say; Passenger never builds one by itself.</summary>
public sealed class StaleAnalyzers(Func<IReadOnlyList<ProjectModel>> projects) : LookedAgain<StaleAnalyzer>
{
    /// <summary>The stale analyzer project a project's compiler loads, the first where it loads several; null where none.</summary>
    public StaleAnalyzer? LoadedBy(ProjectModel? project) =>
        project is null ? null : Now.FirstOrDefault(stale => stale.Users.Any(user => PathNames.Same(user.Path, project.Path)));

    /// <summary>What a person or an agent is told of a stale analyzer project: its build is older than its source, or it has
    /// none, and building it brings what it generates.</summary>
    public static Words Said(StaleAnalyzer stale) =>
        stale.Unbuilt ? WorkspaceWords.AnalyzerUnbuilt(Words.Verbatim(stale.Project.Name)) : WorkspaceWords.AnalyzerBuiltOlder(Words.Verbatim(stale.Project.Name));

    protected override async Task<IReadOnlyList<StaleAnalyzer>> FindAsync()
    {
        IReadOnlyList<ProjectModel> now = projects();
        return now.Count == 0 ? [] : await BackgroundWork.Run(() => AnalyzerBuilds.Stale(now, path => FileStamp.Of(path)?.Written));
    }

    /// <summary>Whether two looks found the same projects stale, alike, used by the same projects.</summary>
    protected override bool Same(IReadOnlyList<StaleAnalyzer> one, IReadOnlyList<StaleAnalyzer> other) =>
        one.Count == other.Count && one.Zip(other).All(pair => PathNames.Same(pair.First.Project.Path, pair.Second.Project.Path)
            && pair.First.Unbuilt == pair.Second.Unbuilt && pair.First.Users.Select(u => u.Path).SequenceEqual(pair.Second.Users.Select(u => u.Path), PathNames.Comparer));
}
