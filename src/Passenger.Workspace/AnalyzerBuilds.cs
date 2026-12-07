using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A project of the solution whose build other projects' compilers load as analyzers and source generators, built
/// older than its sources or not built at all, so what it generates and reports in them is its last build's, or nothing:
/// the project, those using it, and whether it has no build.</summary>
public sealed record StaleAnalyzer(ProjectModel Project, IReadOnlyList<ProjectModel> Users, bool Unbuilt);

/// <summary>Whether a solution's own analyzer and generator projects are built as their sources stand: each project another
/// loads as analyzers (<see cref="ProjectModel.AnalyzerProjects"/>), its build (the newest of its frameworks' assemblies)
/// set against the newest of what it compiles (its C# and project file, and those of the projects it references).</summary>
public static class AnalyzerBuilds
{
    /// <summary>The analyzer projects among <paramref name="projects"/> built older than their sources or not built, each with
    /// the projects using it; <paramref name="written"/> gives a file's last write, null where it is not there. It reads the
    /// disk, so it runs off the window's thread.</summary>
    public static IReadOnlyList<StaleAnalyzer> Stale(IReadOnlyList<ProjectModel> projects, Func<string, DateTime?> written)
    {
        List<StaleAnalyzer> stale = [];
        IEnumerable<(ProjectModel User, ProjectModel? Analyzer)> loads = projects.SelectMany(user => user.AnalyzerProjects
            .Select(path => (user, projects.FirstOrDefault(p => p.IsEvaluated && PathNames.Same(p.Path, path)))));
        foreach (IGrouping<ProjectModel, ProjectModel> used in loads.Where(load => load.Analyzer is not null).GroupBy(load => load.Analyzer!, load => load.User))
        {
            ProjectModel analyzer = used.Key;
            string[] builds = [.. analyzer.Evaluated!.Dependencies.Select(d => d.TargetPath).OfType<string>().Distinct(PathNames.Comparer)];
            if (builds.Length == 0)
            {
                continue;
            }
            DateTime? built = builds.Select(written).Max();
            if (built is null || Sources(analyzer, projects).Select(written).Max() > built)
            {
                stale.Add(new StaleAnalyzer(analyzer, [.. used.Distinct()], built is null));
            }
        }
        return stale;
    }

    /// <summary>What a project's build compiles from: its own C# and project file, and those of the projects it references.</summary>
    private static IEnumerable<string> Sources(ProjectModel project, IReadOnlyList<ProjectModel> projects) =>
        project.WithReferenced(projects).SelectMany(p => p.HeldItems.Where(i => i.Type == MSBuildNames.Compile).Select(i => i.Path).Prepend(p.Path));
}
