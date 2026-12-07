using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>What the window says of the solution's own analyzer and generator projects built older than their sources, or
/// not built (<see cref="StaleAnalyzers"/>): the banner over each open C# file of a project using one, offering that
/// project's build, and a row in Problems' Toolset. Nothing builds one but the person.</summary>
public partial class MainWindow
{
    /// <summary>The open files whose banner says a stale analyzer project, each with the words it says: the notices this owns.</summary>
    private readonly Dictionary<OpenDocument, Words> analyzerNotices = [];

    private void AddStaleAnalyzers()
    {
        Editors.Opened += (_, document) => NoticeStaleAnalyzer(document);
        Editors.Closed += (_, document) => analyzerNotices.Remove(document);
    }

    private void BindStaleAnalyzers(ProjectSession next)
    {
        next.StaleAnalyzers.Changed += (_, _) => WhileBound(next, () =>
        {
            ShowProjectProblems();
            FollowStaleAnalyzers();
        });
        // A file's project may have changed with the projects read or evaluated again.
        next.ProjectsEvaluated += (_, _) => WhileBound(next, FollowStaleAnalyzers);
        buildRun.BuildFinished += (_, _) => WhileBound(next, next.StaleAnalyzers.LookAgain);
    }

    /// <summary>Each open file's banner says what it now should of the analyzer projects its project uses.</summary>
    private void FollowStaleAnalyzers()
    {
        foreach (OpenDocument document in Editors.Documents)
        {
            NoticeStaleAnalyzer(document);
        }
    }

    /// <summary>The banner over a C# file of a project using a stale analyzer project says so and offers its build; it says
    /// nothing of one where the file's banner says another notice, and takes back only its own.</summary>
    private void NoticeStaleAnalyzer(OpenDocument document)
    {
        StaleAnalyzer? stale = document.OfNoFile || document.Language != Languages.Language.CSharp ? null : session.StaleAnalyzers.LoadedBy(ProjectOf(document.Path));
        bool own = analyzerNotices.TryGetValue(document, out Words? said) && ReferenceEquals(document.Notice, said);
        if (stale is null)
        {
            if (own)
            {
                document.Notice = null;
                document.NoticeAction = null;
            }
            analyzerNotices.Remove(document);
            return;
        }
        Words now = StaleAnalyzers.Said(stale);
        if ((document.Notice is not null && !own) || (own && said!.English == now.English))
        {
            return;
        }
        string project = stale.Project.Path;
        document.Notice = now;
        document.NoticeAction = new NoticeAction(WorkspaceWords.BuildAnalyzer(Words.Verbatim(stale.Project.Name)), () => Build(BuildKind.Build, [project]));
        analyzerNotices[document] = now;
    }

    /// <summary>Problems' Toolset rows of the stale analyzer projects, each under its project, at its project file.</summary>
    private IEnumerable<Problem> StaleAnalyzerProblems() => session.StaleAnalyzers.Now.Select(stale => new Problem(ProblemSeverity.Warning,
        StaleAnalyzers.Said(stale).English, null, stale.Project.Path, new Passenger.Text.TextPosition(0, 0), stale.Project.Name)
    {
        Worded = StaleAnalyzers.Said(stale), Unplaced = true,
    });
}
