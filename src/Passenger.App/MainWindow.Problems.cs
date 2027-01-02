using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Passenger.App.CSharp;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Problems: the current file's as they are typed (the status bar counts its errors and warnings), the
/// solution's with solution-wide analysis on (the status bar's glyph beside those counts counts its errors, a click showing
/// them, its menu turning it on and off), the projects' load problems under Toolset, Environment, and the last build's
/// apart. A link in a problem (an advisory) opens in the browser.</summary>
public partial class MainWindow
{
    /// <summary>The file Problems' File tab lists, and the diff's tab shown while one is.</summary>
    private OpenDocument? problemsFile;
    private OpenDocument? problemsDiff;

    private void AddProblems()
    {
        Editors.ActiveChanged += (_, _) => FollowActiveFile();
        Bottom.Problems.LinkClicked += (_, link) => Browse(link);
        ShowAnalysis();
        AnalysisButton.ContextRequested += OnAnalysisMenu;
        Add(AppActions.NextErrorInSolution, ActionTitles.NextErrorInSolution, ActionGroups.Navigate, _ => StepSolutionErrors(forward: true), _ => WhyNotStepSolutionErrors(),
            ("Navigate", 3, 2), words: ["Go to Next Error in Solution"]);
        Add(AppActions.PreviousErrorInSolution, ActionTitles.PreviousErrorInSolution, ActionGroups.Navigate, _ => StepSolutionErrors(forward: false), _ => WhyNotStepSolutionErrors(),
            ("Navigate", 3, 3), words: ["Go to Previous Error in Solution"]);
        Add(AppActions.RefreshProblems, ActionTitles.RefreshProblems, ActionGroups.Code, _ => IdeErrors.Observe(RefreshProblemsAsync()),
            _ => session.CSharp is null ? session.WhyNoCSharp : null, words: ["Check Problems Again", "Reanalyze Solution"]);
        AddInspections();
    }

    /// <summary>The Problems window's view, its Refresh asking for <see cref="AppActions.RefreshProblems"/> and greyed as it is.</summary>
    private ProblemsView MakeProblemsView()
    {
        ProblemsView view = new(Bottom.Problems);
        view.ActionRequested += (_, action) => Request(action);
        ActionButtons.Greys(view.Refresh, AppActions.RefreshProblems, actions!);
        view.Refresh.AttachedToVisualTree += (_, _) => ShowAnalysis();
        return view;
    }

    /// <summary>Problems' Refresh: the folder's files looked at again for what went unheard, the projects whose design-time
    /// builds read what has changed since (their packages or references) loaded again, and the solution analyzed anew, the
    /// solution's errors told once that round has listed them.</summary>
    private async Task RefreshProblemsAsync()
    {
        if (BeginWork(AppActions.RefreshProblems, WindowWords.ProblemsLookingAgain) is not { } working)
        {
            return;
        }
        using (working)
        {
            await LookAgainAsync();
            IReadOnlyList<string> fallen = await session.DesignTimeBuilds.FallenAsync();
            if (session.CSharp is not { } csharp)
            {
                working.Tell(false, session.WhyNoCSharp);
                return;
            }
            if (fallen.Count > 0)
            {
                working.Say(WindowWords.ProblemsLoadingAgain(fallen.Count));
                csharp.Reload(fallen);
            }
            if (!csharp.SolutionWide)
            {
                working.Tell(true, WindowWords.ProblemsRefreshedUnanalysed);
                return;
            }
            working.Say(WindowWords.ProblemsAnalysingAnew);
            csharp.AnalyseAnew();
            TaskCompletionSource analysed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Heard(object? sender, EventArgs e)
            {
                if (!csharp.IsAnalysing)
                {
                    analysed.TrySetResult();
                }
            }
            csharp.AnalysingChanged += Heard;
            try
            {
                if (csharp.IsAnalysing)
                {
                    await analysed.Task;
                }
            }
            finally
            {
                csharp.AnalysingChanged -= Heard;
            }
            working.Tell(true, WindowWords.ProblemsRefreshed(Bottom.Problems.SolutionErrors));
        }
    }

    /// <summary>How long a round of the analysis after its first must run before the window shows it checking: a round a key
    /// begins ends sooner in most solutions, so typing never has the sign come and go.</summary>
    private static readonly TimeSpan CheckingShownAfter = TimeSpan.FromSeconds(1);

    /// <summary>Shows that a round past <see cref="CheckingShownAfter"/> is checking, once it has run that long.</summary>
    private Debounce? checkingShows;

    /// <summary>Whether the status bar and Problems show the analysis checking the solution again.</summary>
    private bool checkingShown;

    /// <summary>The analysis began or ended a round after its first: shown once it has run <see cref="CheckingShownAfter"/>,
    /// taken away at once as it ends.</summary>
    private void FollowChecking(CSharpService service)
    {
        if (service.IsChecking)
        {
            if (!checkingShown && checkingShows is not { IsWaiting: true })
            {
                checkingShows ??= new Debounce(CheckingShownAfter, () =>
                {
                    if (session.CSharp is { IsChecking: true } && !checkingShown)
                    {
                        checkingShown = true;
                        ShowAnalysis();
                    }
                    return Task.CompletedTask;
                }, unheld: "the sign that the analysis checks again, which a settle never waits for, as later rounds are no background work");
                checkingShows.Restart();
            }
            return;
        }
        checkingShows?.Stop();
        if (checkingShown)
        {
            checkingShown = false;
            ShowAnalysis();
        }
    }

    /// <summary>Next or Previous Error in Solution: the solution's error after the caret (before it, going back) as Problems'
    /// Solution tab lists them, wrapping, gone to and chosen there, the status bar saying it and which of how many it is.</summary>
    private void StepSolutionErrors(bool forward)
    {
        ProblemsModel problems = Bottom.Problems;
        OpenDocument? file = Editors.ActiveFile;
        TextPosition caret = file is null ? new TextPosition(0, 0) : Editors.CodeEditor.Document.Snapshot.GetPosition(Editors.CodeEditor.Selections.Primary.Caret);
        if (problems.SolutionErrorFrom(file?.Path, caret, forward) is not { Path: { } path } error)
        {
            return;
        }
        IReadOnlyList<Problem> errors = problems.SolutionErrorsListed;
        NavigateTo(path, error.Position);
        problems.ChooseRow(error);
        Say(WindowWords.SolutionErrorStepped(error.Worded ?? Words.Verbatim(error.Message), Numbers.Words(errors.ToList().IndexOf(error) + 1), errors.Count));
    }

    /// <summary>Why Next or Previous Error in Solution has nothing to step through: no C#, the analysis off, no error listed
    /// (its first round still under way, or the filter hiding those found), or none found.</summary>
    private string? WhyNotStepSolutionErrors() =>
        (session.CSharp is null ? session.WhyNoCSharp
        : !Bottom.Problems.ListsSolution ? Refusals.SolutionAnalysisOff
        : Bottom.Problems.SolutionErrorsListed.Count > 0 ? null
        : Bottom.Problems.SolutionErrors == 0 && session.CSharp.IsAnalysing ? Refusals.SolutionStillAnalysing
        : Refusals.NoSolutionErrors(Bottom.Problems.SolutionErrors))?.Shown;

    /// <summary>Whether Show Fixes is being asked at a problem gone to, wherever the keys are by then.</summary>
    private bool fixingProblem;

    /// <summary>Show Fixes and Refactorings with the keys in Problems is its chosen row's, as its menu's Show Fixes: the problem gone
    /// to, then its fixes; anywhere else, what it was. Added once every action is.</summary>
    private void AddProblemFixes()
    {
        Bottom.Problems.FixRequested += (_, problem) =>
        {
            NavigateTo(problem.Path!, problem.Position);
            fixingProblem = true;
            try
            {
                Request(AppActions.QuickFix);
            }
            finally
            {
                fixingProblem = false;
            }
        };
        actions!.Over(AppActions.QuickFix, action => action with
        {
            Run = context =>
            {
                if (!InProblems(context))
                {
                    action.Run(context);
                }
                else if (Bottom.Problems.Selected is { } problem)
                {
                    Bottom.Problems.Fix(problem);
                }
            },
            WhyNot = context => !InProblems(context) ? action.WhyNot(context) : Bottom.Problems.Selected is { } problem ? Bottom.Problems.WhyNotFix(problem) : Refusals.NoRowChosen,
        });

        bool InProblems(ActionContext context) => !fixingProblem && !context.ByAgent && context.ToolWindow?.Id == ToolWindowIds.Problems;
    }

    /// <summary>The Problems window's view, built as it is asked for; what it lists is <see cref="ToolViews.Problems"/>,
    /// kept while it is not.</summary>
    public ProblemsView ProblemsWindow => (ProblemsView)Dock[ToolWindowIds.Problems].Content;

    /// <summary>Whether the status bar says an error, a warning or neither, as its icon shows it.</summary>
    public ProblemSeverity? StatusSeverity => status.Severity;

    /// <summary>Problems' Toolset, Environment: each project's load warnings and errors, under the project, the file its
    /// words name (else its project file) the place to go to and the advisory or page its message names the link; what a
    /// project's build lacks to reach its Godot folder, which nothing else says; and the analyzer projects built older than
    /// their sources (<see cref="StaleAnalyzerProblems"/>); the packages with no native library for this system; a .NET Framework
    /// older than is supported; and what packages.config's restore couldn't bring.</summary>
    private void ShowProjectProblems()
    {
        ShowUncheckedProblems();
        // Each where MSBuild placed it in its project's file, with its code, as every tab lays a row out.
        Bottom.Problems.ShowToolset([.. (session.CSharp?.ProjectProblems ?? []).Select(p => new Problem(p.Severity, p.Message, p.Code,
            p.File is { } named && FoundPaths.Askable(named) ? named : p.Listed,
            new TextPosition(Math.Max(p.Line - 1, 0), Math.Max(p.Column - 1, 0)), Path.GetFileNameWithoutExtension(p.Listed))
            {
                Link = Problem.LinkIn(p.Message), Worded = p.Worded, Unplaced = p.Line <= 0,
            }),
            .. Projects.Select(p => (p.Path, Message: p.GodotLayoutProblem)).Where(p => p.Message is not null)
                .Select(p => new Problem(ProblemSeverity.Warning, p.Message!, null, p.Path, new TextPosition(0, 0), Path.GetFileNameWithoutExtension(p.Path)) { Unplaced = true }),
            .. UnsupportedFrameworkProblems(), .. PassedOverProblems(),
            .. StaleAnalyzerProblems(), .. MissingNativeProblems(), .. PackagesFolderProblems(), .. UncheckedPackageProblems()]);
    }

    /// <summary>Problems' Toolset rows of the projects built for a .NET Framework older than is supported, for information alone,
    /// and of those that don't build, their tests of a framework only Visual Studio brings, their workflows of
    /// Workflow 3 or their database's of the format only Visual Studio builds; a warning of what is deployed as something only
    /// Visual Studio's own build steps make.</summary>
    private IEnumerable<Problem> UnsupportedFrameworkProblems()
    {
        foreach (ProjectModel project in Projects.Concat(session.Workspace?.SetupProjects ?? []))
        {
            if (!project.Exists && !project.IsElsewhere && session.Workspace is { Solution: { } solution } && !VisualStudioProjects.IsSetup(project.Path))
            {
                Words gone = ProjectWords.FileGone(project: project.Name, file: PathNames.Shown(project.Path, session.Folder));
                yield return Row(ProblemSeverity.Warning, gone, project) with { Path = solution.Path };
            }
            if (project.PackageUnmade is { } unmade)
            {
                yield return Row(ProblemSeverity.Warning, unmade, project);
            }
            if (project.UnsupportedNetFramework is { } said && session.Workspace?.IsUnitys(project) != true)
            {
                yield return Row(ProblemSeverity.Message, said, project);
            }
            if ((project.TestsOfVisualStudio ?? project.WorkflowsUnbuilt ?? project.DataToolsUnbuilt) is { } lacking)
            {
                yield return Row(ProblemSeverity.Error, lacking, project);
            }
        }

        static Problem Row(ProblemSeverity severity, Words said, ProjectModel project) =>
            new(severity, said.English, null, project.Path, new TextPosition(0, 0), project.Name) { Worded = said, Unplaced = true };
    }

    /// <summary>Problems' Toolset rows of the projects the solution's build leaves out with nothing said of it, each at its entry, where
    /// Show Fixes has the solution say that it is built (<see cref="PassedOverFixes"/>). One that doesn't build anyway says so itself.</summary>
    private IEnumerable<Problem> PassedOverProblems() => Solution is not { } solution ? [] : solution.PassedOver
        .Where(p => session.Projects.FirstOrDefault(listed => listed.Path == p.Project) is { Exists: true, DataToolsUnbuilt: null })
        .Select(p =>
        {
            Words said = ProjectWords.NotBuiltWithSolution(project: Path.GetFileNameWithoutExtension(p.Project), solution: Path.GetFileName(solution.Path));
            return new Problem(ProblemSeverity.Warning, said.English, null, solution.Path, p.At, Path.GetFileNameWithoutExtension(p.Project)) { Worded = said, Fixable = true };
        });

    /// <summary>Turns solution-wide analysis on or off, as the status bar's glyph's menu does, and keeps the choice.</summary>
    public void ToggleSolutionAnalysis() => ApplySettings(settings with { SolutionWideAnalysis = !settings.SolutionWideAnalysis });

    /// <summary>Puts the analysis setting in force on the C# service there is (or the next one).</summary>
    private void ApplyAnalysis()
    {
        if (session.CSharp is not null)
        {
            session.CSharp.SolutionWide = settings.SolutionWideAnalysis;
        }
        ShowAnalysis();
    }

    /// <summary>A new C# service follows the window's analysis setting and reports to Problems.</summary>
    private void WatchProblems(CSharpService service)
    {
        service.AnalysingChanged += (_, _) =>
        {
            if (session.CSharp == service)
            {
                ShowAnalysis();
            }
        };
        service.CheckingChanged += (_, _) =>
        {
            if (session.CSharp == service)
            {
                FollowChecking(service);
            }
        };
        service.SolutionWide = settings.SolutionWideAnalysis;
        service.SolutionProblemsChanged += (_, files) =>
        {
            if (session.CSharp == service)
            {
                ShowSolutionProblems(files);
                FollowAnalysedErrors(service, files);
            }
        };
        FollowAnalysedErrors(service, null);
        service.NamesGrew += (_, _) =>
        {
            if (session.CSharp == service)
            {
                ShowSolutionProblems(null);
                buildRun.WordAgain();
            }
        };
        service.ProjectProblemsChanged += (_, _) =>
        {
            if (session.CSharp == service)
            {
                ShowProjectProblems();
            }
        };
    }

    /// <summary>Problems' File tab lists the file the tab shown stands for: its own, a diff's the file it is of while that is
    /// open, in a tab or held by the diff. One standing for no open file (a tool window's, DB Deck's, a commit's diff of a
    /// file not open) says nothing of a file's problems: the tab keeps the file it listed while that is still open.</summary>
    private void FollowActiveFile()
    {
        if (problemsFile is not null)
        {
            problemsFile.PropertyChanged -= OnProblemsFileChanged;
        }
        if (problemsDiff is not null)
        {
            problemsDiff.PropertyChanged -= OnProblemsDiffChanged;
        }
        OpenDocument? shown = Editors.Active;
        problemsDiff = shown?.Diff is null ? null : shown;
        if (problemsDiff is not null)
        {
            problemsDiff.PropertyChanged += OnProblemsDiffChanged;
        }
        problemsFile = Editors.ActiveFile ?? (shown?.FilePath is { } path ? Editors.Find(path) : null)
            ?? (shown is not null && problemsFile is { } listed && Editors.Documents.Contains(listed) ? listed : null);
        if (problemsFile is not null)
        {
            problemsFile.PropertyChanged += OnProblemsFileChanged;
        }
        problemsMoved?.Stop();
        ShowFileProblems();
        ShowFileProblemCounts();
        ShowUncheckedProblems();
    }

    /// <summary>The diff shown took another file's diff in its tab, as the Commit window's choice moves.</summary>
    private void OnProblemsDiffChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.Diff))
        {
            FollowActiveFile();
        }
    }

    /// <summary>Problems' File and Toolset tabs say why nothing checked what they would list: a C# file shown with no C#
    /// language server (the folder not trusted, or it has none) or of a project whose load failed, and projects never
    /// loaded while the folder is not trusted.</summary>
    private void ShowUncheckedProblems()
    {
        Bottom.Problems.ShowUnchecked(WhyFileUnchecked(), Untrusted());
        ShowFileProblemCounts();
    }

    /// <summary>Why no server checked anything in the file shown: a C# or Visual Basic file's has none running, or its
    /// project's last load failed, which the Toolset tab lists; a web language's (F#'s among them) cannot start, or no
    /// project compiles an F# file; null where one checks it.</summary>
    private Words? WhyFileUnchecked() =>
        problemsFile is not { } file ? null
        : session.Web?.WhyUnchecked(file) is { } web ? web
        : file.Language != Languages.Language.CSharp && file.Language != Languages.Language.VisualBasic ? null
        : session.CSharp is not { } csharp ? session.WhyNoCSharp
        : file.Path is { } path && session.ProjectOf(path) is { } project && csharp.FailedLoadOf(project.Path) is not null
            ? ToolWindowWords.FileProjectNotLoaded(project.Shown, ProblemsModel.TitleOf(ProblemsTab.Toolset))
        : null;

    private void OnProblemsFileChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OpenDocument.Markers) || problemsFile is not { } file)
        {
            return;
        }
        ShowFileProblemCounts();
        if (file.Text.Version == problemsShownAt)
        {
            // The server's problems for the text the tab already shows: listed at once.
            problemsMoved?.Stop();
            ShowFileProblems();
            return;
        }
        // Every key moves the file's markers: thousands of problems are placed and listed again once typing pauses.
        (problemsMoved ??= new Debounce(ProblemsPause, () =>
        {
            ShowFileProblems();
            return Task.CompletedTask;
        })).Restart();
    }

    /// <summary>How long typing pauses before the File tab lists where the keys moved the file's problems, less than the
    /// server's pull waits, so the problems it finds for that text are listed as they land.</summary>
    public static readonly TimeSpan ProblemsPause = TimeSpan.FromMilliseconds(250);

    private Debounce? problemsMoved;

    /// <summary>The version of the file's text the File tab last listed problems for.</summary>
    private int problemsShownAt = -1;

    /// <summary>The File tab's problems as last listed, in the order of their markers, and the file they are of, by its name then.</summary>
    private Problem[] fileProblems = [];
    private OpenDocument? fileProblemsOf;
    private string? fileProblemsName;

    /// <summary>Lists the file's problems from its markers: one listed before, saying the same in the same place, is listed
    /// as it was, so a pause that moved or found a few of thousands makes those alone, and one that changed none lists none.</summary>
    private void ShowFileProblems()
    {
        if (problemsFile is not { } file)
        {
            fileProblems = [];
            fileProblemsOf = null;
            fileProblemsName = null;
            Bottom.Problems.ShowFile(null, []);
            return;
        }
        TextSnapshot text = file.Text.Snapshot;
        problemsShownAt = file.Text.Version;
        IReadOnlyList<Marker> markers = file.Markers;
        bool again = fileProblemsOf == file && fileProblemsName == file.Name;
        Problem[] before = again ? fileProblems : [];
        List<Problem> problems = new(Math.Min(markers.Count, before.Length + 16));
        string? project = markers.Count > 0 ? ProjectNameOf(file.Path) : null;
        int next = 0;
        bool same = again;
        for (int i = 0; i < markers.Count; i++)
        {
            Marker marker = markers[i];
            ProblemSeverity? severity = marker.Kind switch
            {
                MarkerKind.Error => ProblemSeverity.Error,
                MarkerKind.Warning => ProblemSeverity.Warning,
                MarkerKind.Info => ProblemSeverity.Message,
                _ => null,
            };
            if (severity is null)
            {
                continue;
            }
            TextPosition at = text.GetPosition(Math.Min(marker.Range.Start, text.Length));
            // The markers and the problems listed from them are both in order of place: those before this one's are gone.
            while (next < before.Length && before[next].Position.CompareTo(at) < 0)
            {
                next++;
            }
            Problem? kept = null;
            for (int k = next; k < before.Length && before[k].Position == at; k++)
            {
                Problem listed = before[k];
                if (listed.Severity == severity && marker.Says(listed.Message) && listed.Worded == marker.Worded && listed.Code == marker.Code && listed.Link == marker.Link
                    && listed.LinkText == marker.LinkText && listed.Path == file.Path && listed.Project == project)
                {
                    kept = listed;
                    break;
                }
            }
            same &= kept is not null && problems.Count < before.Length && ReferenceEquals(before[problems.Count], kept);
            // Its code in a column of its own beside its place, as every tab lays a row out.
            problems.Add(kept ?? new Problem(severity.Value, marker.Said, marker.Code, file.Path, at, project)
            {
                Link = marker.Link,
                LinkText = marker.LinkText,
                Worded = marker.Worded,
            });
        }
        if (same && problems.Count == before.Length)
        {
            return;
        }
        fileProblems = [.. problems];
        fileProblemsOf = file;
        fileProblemsName = file.Name;
        Bottom.Problems.ShowFile(file.Name, fileProblems);
    }

    /// <summary>Problems' Solution tab made to list the solution's problems: every file's, or only those of the files named,
    /// as a typing pause changes the open file's, each file's project found once.</summary>
    private void ShowSolutionProblems(IReadOnlyCollection<string>? files = null)
    {
        if (files is not null && session.CSharp is { } service && Bottom.Problems.ListsSolution)
        {
            foreach (string path in files)
            {
                IReadOnlyList<SolutionProblem> found = service.SolutionProblemsOf(path);
                string? project = found.Count > 0 ? ProjectNameOf(path) : null;
                Bottom.Problems.ShowSolutionFile(path, [.. found.Select(p => ProblemOf(service, p, project!))]);
            }
        }
        else
        {
            Dictionary<string, string> projects = new(Passenger.Core.PathNames.Comparer);
            Bottom.Problems.ShowSolution(session.CSharp?.SolutionProblems?.Select(p => ProblemOf(session.CSharp, p,
                projects.TryGetValue(p.Path, out string? project) ? project : projects[p.Path] = ProjectNameOf(p.Path))).ToList());
        }
        ShowAnalysis();
    }

    /// <summary>One of the solution's problems as Problems lists it, under its file's project.</summary>
    private static Problem ProblemOf(CSharpService service, SolutionProblem problem, string project)
    {
        service.LearnNames(problem.Path, problem.Diagnostic.Message);
        return new Problem(
            problem.Diagnostic.Severity switch
            {
                DiagnosticSeverity.Error => ProblemSeverity.Error,
                DiagnosticSeverity.Warning => ProblemSeverity.Warning,
                _ => ProblemSeverity.Message,
            },
            problem.Diagnostic.Message,
            problem.Diagnostic.Code,
            problem.Path,
            problem.At,
            project) { Worded = service.Names.Worded(problem.Diagnostic) };
    }

    /// <summary>The file shown's errors and warnings as the status bar counts them; null while it shows no file of text
    /// (a diff, a tool window's tab).</summary>
    public (int Errors, int Warnings)? FileProblemsShown => FileProblemsButton.IsVisible ? fileCountsShown : null;

    /// <summary>Why nothing checked the file shown, as the status bar says it in its counts' place; null where something
    /// checks it, or no file of text is shown.</summary>
    public string? FileUncheckedShown => FileProblemsButton.IsVisible && FileUncheckedIcon.IsVisible ? fileCountsUnchecked : null;

    /// <summary>The counts the status bar shows and the file it shows them of, by its name then: markers moved by a key,
    /// which change no count, word nothing again.</summary>
    private (int Errors, int Warnings) fileCountsShown;
    private OpenDocument? fileCountsOf;
    private string? fileCountsName;
    private string? fileCountsUnchecked;

    /// <summary>The status bar's counts of the file shown: its errors and warnings, each with its icon while there are
    /// some, or a green tick with none; a file nothing checked (<see cref="WhyFileUnchecked"/>) a hollow mark saying
    /// why, as Problems' File tab does; nothing with no file of text shown.</summary>
    private void ShowFileProblemCounts()
    {
        if (Editors.ActiveFile is null || problemsFile is not { HoldsText: true } file)
        {
            FileProblemsButton.IsVisible = false;
            ProblemsWidget.IsVisible = AnalysisButton.IsVisible;
            fileCountsOf = null;
            return;
        }
        (int errors, int warnings) = file.Decorations.Problems;
        Words? notChecked = WhyFileUnchecked();
        if (fileCountsOf == file && fileCountsName == file.Name && fileCountsShown == (errors, warnings) && fileCountsUnchecked == notChecked?.Shown
            && FileProblemsButton.IsVisible)
        {
            return;
        }
        fileCountsOf = file;
        fileCountsName = file.Name;
        fileCountsShown = (errors, warnings);
        fileCountsUnchecked = notChecked?.Shown;
        // What a reading of it as a file of no project found counts nothing: nothing checked it.
        FileUncheckedIcon.IsVisible = notChecked is not null;
        FileCleanIcon.IsVisible = notChecked is null && errors + warnings == 0;
        FileErrors.IsVisible = notChecked is null && errors > 0;
        ShownWords.SetText(FileErrorsText, Numbers.Words(errors));
        FileWarnings.IsVisible = notChecked is null && warnings > 0;
        ShownWords.SetText(FileWarningsText, Numbers.Words(warnings));
        ToolButtons.Tip(FileProblemsButton, notChecked ?? (errors + warnings == 0 ? WindowWords.FileClean(file.Name)
            : errors == 0 ? WindowWords.FileWarnings(warnings, file.Name)
            : warnings == 0 ? WindowWords.FileErrors(errors, file.Name)
            : WindowWords.FileErrorsAndWarnings(errors, warnings, file.Name)));
        FileProblemsButton.IsVisible = ProblemsWidget.IsVisible = true;
    }

    /// <summary>The status bar's counts were clicked: the editor with the keys goes to its file's next error or warning, and
    /// Problems shows on that file's tab.</summary>
    private void OnFileProblemsClicked(object? sender, RoutedEventArgs e)
    {
        CodeEditor editor = Editors.CodeEditor;
        editor.GoToNextProblem();
        editor.Focus();
        ShowToolWindow(ToolWindowIds.Problems);
        Bottom.Problems.Shown = ProblemsTab.File;
    }

    /// <summary>The status bar's analysis glyph, the solution's, beside the file's counts: muted while off, a turning ring
    /// while its first round is under way, or a later one has run a moment (<see cref="FollowChecking"/>), with the errors
    /// found so far, then green, or red with the solution's error count; Problems' Refresh turns its ring then too.</summary>
    private void ShowAnalysis()
    {
        Bottom.Problems.LookThroughSolution(settings.SolutionWideAnalysis && session.CSharp is { IsAnalysing: true });
        int errors = Bottom.Problems.ListsSolution ? Bottom.Problems.SolutionErrors : 0;
        bool analysing = settings.SolutionWideAnalysis && (session.CSharp is { IsAnalysing: true } || (checkingShown && session.CSharp is { IsChecking: true }));
        if (Dock.Windows.FirstOrDefault(w => w.Id == ToolWindowIds.Problems) is { IsBuilt: true } && !ActionButtons.IsWorking(ProblemsWindow.Refresh))
        {
            ActionButtons.Ring(ProblemsWindow.Refresh, analysing);
        }
        (string brush, Words? text, Words tip) = !settings.SolutionWideAnalysis
            ? (TokenKeys.StatusBar_Icon, null, SetByRepository(nameof(AppSettings.SolutionWideAnalysis)) ?? WindowWords.AnalysisOffTip)
            : analysing
                ? (TokenKeys.StatusBar_Passed, errors > 0 ? Numbers.Words(errors) : null, errors > 0 ? WindowWords.AnalysisUnderWayErrorsTip(errors) : WindowWords.AnalysisUnderWayTip)
            : errors == 0
                ? (TokenKeys.StatusBar_Passed, null, WindowWords.AnalysisNoErrorsTip)
                : (TokenKeys.StatusBar_Error, Numbers.Words(errors), WindowWords.AnalysisErrorsTip(errors));
        AnalysisIcon.Bind(PathIcon.ForegroundProperty, AnalysisIcon.GetResourceObservable(brush));
        AnalysisIcon.IsVisible = !analysing;
        AnalysisWorking.IsVisible = analysing;
        ShownWords.SetText(AnalysisText, text);
        AnalysisText.IsVisible = text is not null;
        ToolButtons.Tip(AnalysisButton, tip);
        AnalysisButton.IsVisible = session.CSharp is not null;
        ProblemsWidget.IsVisible = AnalysisButton.IsVisible || FileProblemsButton.IsVisible;
    }

    /// <summary>The status bar's analysis glyph was clicked: Problems shows the solution's problems on its Solution tab, the
    /// analysis turned on first where it was off, or why it can't be said.</summary>
    private void OnAnalysisClicked(object? sender, RoutedEventArgs e)
    {
        if (!settings.SolutionWideAnalysis && actions!.Run(AppActions.ToggleSolutionAnalysis) is { } why)
        {
            Refuse(why);
            return;
        }
        ShowToolWindow(ToolWindowIds.Problems);
        Bottom.Problems.Shown = ProblemsTab.Solution;
    }

    /// <summary>The analysis glyph's menu, rising from over it as the status bar's widgets' menus do: the analysis turned on
    /// or off, ticked while on.</summary>
    private void OnAnalysisMenu(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        ActionContext context = actions!.Context();
        Open(new ContextMenu { ItemsSource = (Control[])[FlyoutEntry(new MenuEntry(AppActions.ToggleSolutionAnalysis), context)] }, AnalysisButton);
    }
}
