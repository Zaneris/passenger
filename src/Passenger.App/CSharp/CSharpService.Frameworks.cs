using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Workspace;

namespace Passenger.App.CSharp;

/// <summary>The one target framework chosen per multi-targeted project (<see cref="TargetFrameworkChoices"/>) as the server
/// answers for its files: a file the server has in that project's frameworks alone is answered for in the one chosen, and
/// a framework chosen in its switcher is the project's from then on. A file in several projects keeps a choice of its own.</summary>
public sealed partial class CSharpService
{
    /// <summary>The folder's choice of framework for each multi-targeted project; none leaves the server's own.</summary>
    public TargetFrameworkChoices? Frameworks { get; init; }

    /// <summary>A file's contexts in the order its project lists its frameworks, where they are that project's, as the
    /// Explorer and a XAML file's switcher list them (the server gives its own order); as given otherwise.</summary>
    internal IReadOnlyList<ProjectContext> InProjectsOrder(string path, IReadOnlyList<ProjectContext> contexts)
    {
        if (FrameworksOf(path, contexts) is not { } project)
        {
            return contexts;
        }
        List<string> frameworks = [.. project.TargetFrameworks];
        return [.. contexts.OrderBy(c => frameworks.FindIndex(f => string.Equals(f, ProjectContext.FrameworkOf(c.Label), StringComparison.OrdinalIgnoreCase)) is int at and >= 0 ? at : int.MaxValue)];
    }

    /// <summary>The project whose frameworks a file's contexts are, all of them one project's; null for a file in several
    /// projects, or in none of the folder's.</summary>
    private ProjectModel? FrameworksOf(string path, IReadOnlyList<ProjectContext> contexts)
    {
        if (contexts.Count == 0 || contexts.Any(c => ProjectContext.FrameworkOf(c.Label) is null)
            || contexts.Select(c => ProjectContext.ProjectOf(c.Label)).Distinct(StringComparer.Ordinal).Count() > 1)
        {
            return null;
        }
        return CompilationSymbols.Named(ProjectsNow?.Invoke() ?? [], path, contexts[0].Label);
    }

    /// <summary>The context of the framework chosen for a file's project, where its contexts are that project's
    /// frameworks; null where there is none to follow.</summary>
    internal ProjectContext? ChosenContext(string path, IReadOnlyList<ProjectContext> contexts) =>
        Frameworks is { } choices && FrameworksOf(path, contexts) is { } project && choices.Of(project) is { } framework
            ? contexts.FirstOrDefault(c => string.Equals(ProjectContext.FrameworkOf(c.Label), framework, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>A context chosen in a file's switcher, made its project's framework where its contexts are that project's;
    /// false where the file keeps the choice alone.</summary>
    internal bool ChooseFramework(string path, IReadOnlyList<ProjectContext> contexts, ProjectContext context)
    {
        if (Frameworks is not { } choices || FrameworksOf(path, contexts) is not { } project || ProjectContext.FrameworkOf(context.Label) is not { } framework)
        {
            return false;
        }
        choices.Choose(project, framework);
        return true;
    }

    /// <summary>A file's diagnostics as they are shown: as given, but one that says so where its project is compiled for .NET
    /// Framework with none of that framework's reference assemblies, in place of an error on every type the file names.</summary>
    internal IReadOnlyList<Diagnostic> Referenced(IReadOnlyList<Diagnostic> found, string path, string? context) =>
        found.FirstOrDefault(LacksFoundation) is { } first && Unreferenced(path, context) is { } said ? [said.At(first.Range)] : found;

    /// <summary>A closed file's report as Problems lists it: <see cref="Referenced"/>, on the project file, so a project's many
    /// files list it once.</summary>
    private WorkspaceReport Referenced(WorkspaceReport report) =>
        report.Problems.Any(p => LacksFoundation(p.Diagnostic)) && Unreferenced(report.Path, report.Context?.Label) is { } said
            ? report with { Path = said.Project, Problems = [new SolutionProblem(said.Project, said.At(new LspRange(new LspPosition(0, 0), new LspPosition(0, 0))), default)] }
            : report;

    private static bool LacksFoundation(Diagnostic diagnostic) =>
        diagnostic.Code == RoslynNames.PredefinedTypeMissing && RoslynNames.FoundationTypes.Any(t => diagnostic.Message.Contains(t, StringComparison.Ordinal));

    /// <summary>What is said of a file's project compiled for a .NET Framework target without its reference assemblies; null
    /// where it is compiled for another.</summary>
    private Unreferencing? Unreferenced(string path, string? context)
    {
        IReadOnlyList<ProjectModel> projects = ProjectsNow?.Invoke() ?? [];
        ProjectModel? project = CompilationSymbols.Named(projects, path, context) ?? ProjectModel.Owning(projects, path);
        return project?.NetFrameworkOf(context is null ? null : ProjectContext.FrameworkOf(context)) is { } framework
            ? new Unreferencing(project.Path, AssistWords.NetFrameworkUnreferenced(project.Shown, framework)) : null;
    }

    private sealed record Unreferencing(string Project, Words Said)
    {
        public Diagnostic At(LspRange range) => new() { Range = range, Severity = DiagnosticSeverity.Error, Message = Said.English, Worded = Said };
    }

    /// <summary>A project's framework was chosen: each open file answered for in its project's choice from now on, and
    /// solution-wide analysis follows it.</summary>
    public void FrameworkChosen()
    {
        UiThread.Check();
        foreach (CSharpDocument document in documents.Values)
        {
            document.FollowFramework();
        }
        AnalyseChosenFrameworks();
    }

    /// <summary>The framework solution-wide analysis takes each multi-targeted project in, by its file: the one its files are
    /// answered for in, so Problems lists what the editor shows and no other framework's build is analysed.</summary>
    internal Dictionary<string, string> AnalysedFrameworks()
    {
        Dictionary<string, string> chosen = new(StringComparer.Ordinal);
        if (Frameworks is { } choices && workspace is { } opened)
        {
            foreach (ProjectModel project in ProjectsNow?.Invoke() ?? opened.Projects)
            {
                if (choices.Of(project) is { } framework)
                {
                    chosen[project.Path] = framework;
                }
            }
        }
        return chosen;
    }

    /// <summary>A level of the dependency map from the server running now, each multi-targeted project read in the framework
    /// its files are answered for in, as Problems analyses it, its edges judged by the folder's layer rules: the projects for
    /// <paramref name="of"/> null, else the level below that node.</summary>
    internal Task<Roslyn.Extension.DependenciesFound> DependenciesAsync(string? of) =>
        session is { } running ? running.DependenciesAsync(of, AnalysedFrameworks(), Layers) : throw new RefusedException(NotRunning);

    /// <summary>What a symbol or lines changed reach, from the server running now (<see cref="Roslyn.Extension.ReachAsked"/>),
    /// each multi-targeted project read in the framework its files are answered for in.</summary>
    internal Task<Roslyn.Extension.ReachFound> ReachAsync(Roslyn.Extension.PathPlace? of, IReadOnlyList<Roslyn.Extension.LinesTouched> changed, int levels, IReadOnlyList<string> tests, int seconds,
        int enough, CancellationToken cancel) =>
        session is { } running ? running.ReachAsync(new Roslyn.Extension.ReachAsked(of, changed, levels, tests, seconds, AnalysedFrameworks(), enough), cancel) : throw new RefusedException(NotRunning);

    /// <summary>A class diagram's types from the server running now, each multi-targeted project read in the framework its
    /// files are answered for in, and the types deriving from the one <paramref name="derivedOf"/> names.</summary>
    internal Task<Roslyn.Extension.DiagramFound> DiagramAsync(IReadOnlyList<Roslyn.Extension.DiagramTypeAsked> types, string? derivedOf = null) =>
        session is { } running ? running.DiagramAsync(types, AnalysedFrameworks(), derivedOf) : throw new RefusedException(NotRunning);

    internal Task<Roslyn.Extension.CodeMetricsReport> CodeMetricsAsync(IReadOnlyList<string> projects, CancellationToken cancel) =>
        session is { } running ? running.CodeMetricsAsync(projects, AnalysedFrameworks(), cancel) : throw new RefusedException(NotRunning);

    /// <summary>Solution-wide analysis made to follow the frameworks chosen: the reports of a framework no longer chosen let
    /// go of at once, and the pulls asked again with the choices as they stand, the new framework's reports coming as the
    /// server analyses it.</summary>
    private void AnalyseChosenFrameworks()
    {
        if (!solutionWide || Frameworks is not { } choices || workspace is not { } opened)
        {
            return;
        }
        IReadOnlyList<ProjectModel> projects = ProjectsNow?.Invoke() ?? opened.Projects;
        HashSet<string> files = new(PathNames.Comparer);
        foreach ((ReportKey key, WorkspaceReport report) in solutionReports.ToList())
        {
            if (report.Context is { } context && ProjectContext.FrameworkOf(context.Label) is { } framework
                && CompilationSymbols.Named(projects, report.Path, context.Label) is { } project && choices.Of(project) is { } chosen
                && !string.Equals(framework, chosen, StringComparison.OrdinalIgnoreCase))
            {
                Forget(key, report.Path);
                files.Add(report.Path);
            }
        }
        foreach (string path in files)
        {
            Merge(path);
        }
        if (files.Count > 0)
        {
            SolutionProblemsChanged?.Invoke(this, files);
        }
        // Taken apart first: a pull let go may end at once, leaving the list as it does.
        foreach (CancellationTokenSource asked in askedPulls.Keys.ToList())
        {
            asked.Cancel();
        }
    }
}
