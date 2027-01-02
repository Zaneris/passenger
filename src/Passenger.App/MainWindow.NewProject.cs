using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.MSBuild;
using Passenger.App.Run;
using Passenger.App.Templates;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>New Solution (File, the Welcome screen, the project widget) and New Project (Add on the solution and a
/// solution folder in the Solution view, and its keys), both in <see cref="NewProjectDialog"/> from the templates
/// dotnet new has installed and those of the known packages it can install (<see cref="TemplatePacks"/>). A new
/// solution opens as the workspace through <see cref="Open"/>, kept in Recent Solutions, and builds in the window it
/// opens in; a new project goes into the open solution, in the solution folder chosen, and the solution filter open, by
/// <see cref="SolutionEdits"/>, as one command Undo takes back whole. A service is set up to run as the dialog chose
/// (<see cref="SetUpAsync"/>) once it is open.</summary>
public partial class MainWindow
{
    private void AddNewProjectActions()
    {
        actions!.Add(new IdeAction(AppActions.NewSolution, ActionTitles.NewSolution, ActionGroups.Ide, _ => ShowNewSolution())
        {
            WhyNot = _ => WithoutAnySdk(),
            Menus = [new MenuPlace("File", 0, -2)],
        });
        actions.Add(new IdeAction(AppActions.NewProject, ActionTitles.NewProject, ActionGroups.Ide, _ => ShowNewProject(ChosenSolutionFolder()))
        {
            WhyNot = _ => Solution is null ? Refusals.NoSolution : WithoutAnySdk(),
        });
        Activated += (_, _) => ProjectTemplates.LookAgain();
    }

    /// <summary>dotnet new's templates read ahead of New Solution (where it puts a solution) once a person's window is up,
    /// so the dialog opens with them; a process reads them once for each template home and keeps them fresh
    /// (<see cref="ProjectTemplates.Preload"/>). An agent's headless IDE and a screenshot, which keep no settings, read
    /// them only when their dialog opens.</summary>
    private void PreloadTemplates()
    {
        if (KeepsSettings)
        {
            ProjectTemplates.Preload(BesideLast());
        }
    }

    /// <summary>New Solution: the dialog over this window, and the solution opened, built, once it is made.</summary>
    public NewProjectDialog ShowNewSolution()
    {
        NewProjectDialog dialog = new(BesideLast(), null, ContainersWhyNot(), settings.GodotExecutable, RecentTemplates(), RepositoryKept(), settings.UnityEditor)
        {
            Workloads = InstallAskedWorkloadsAsync, WorkloadPlace = WorkloadFoldersAsync,
        };
        dialog.Closed += (_, _) =>
        {
            KeepTemplate(dialog);
            if (keepsWorkspace && dialog.Created is not null)
            {
                state!.NewSolution.Set(dialog.RepositoryChosen);
            }
            // What Passenger made is the person's own code, opened trusted, but in a Git repository only the person trusts.
            if (dialog.Created is { } created && (created.Solution is not null || created.Game || created.Unity)
                && PathNames.Canonical(created.Solution is { } named ? Path.GetDirectoryName(named)! : created.Folder) is { } own
                && WorkspaceTrust.TrustsAlone(own))
            {
                TrustFolder(own);
            }
            if (dialog.Created is { Solution: { } solution } made)
            {
                IdeErrors.Observe(OpenNewSolutionAsync(solution, made));
            }
            else if (dialog.Created is { Game: true } game)
            {
                // A Godot game of GDScript is its folder, which opens as the workspace.
                IdeErrors.Observe(OpenNewGameAsync(game.Folder));
            }
            else if (dialog.Created is { Unity: true } unity)
            {
                // A Unity project is its folder, which opens as the workspace.
                Open(unity.Folder, opened => opened.status.Text = WindowWords.UnityProjectMade(Path.GetFileName(unity.Folder)));
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>The templates New Solution and New Project made something from lately, the newest first: those the person's
    /// window keeps, or in a window nobody sees those kept where PASSENGER_SETTINGS names, read as its settings are there,
    /// keeping nothing; none in any other.</summary>
    private IReadOnlyList<string> RecentTemplates() => keepsWorkspace ? state!.Templates.Value.Newest()
        : Unseen && State.StateStore.Named is { } named
        ? State.StateDocument<RecentTemplatesState>.KeptUnwritten(Path.Combine(named, State.StateStore.TemplatesFile))?.Newest() ?? []
        : [];

    /// <summary>What New Solution made for Git with the last solution, as <see cref="RecentTemplates"/> reads the recent
    /// templates; every file and the repository in a window that keeps none.</summary>
    private RepositoryChoices RepositoryKept() => keepsWorkspace ? state!.NewSolution.Value
        : Unseen && State.StateStore.Named is { } named
        ? State.StateDocument<RepositoryChoices>.KeptUnwritten(Path.Combine(named, State.StateStore.NewSolutionFile)) ?? new RepositoryChoices()
        : new RepositoryChoices();

    /// <summary>Keeps the template a dialog made something from among the recent ones, in the person's window.</summary>
    private void KeepTemplate(NewProjectDialog dialog)
    {
        if (keepsWorkspace && dialog.Created is not null && dialog.Chosen is { } made)
        {
            state!.Templates.Set(state.Templates.Value.Made(NewProjectDialog.KnownBy(made), DateTimeOffset.UtcNow));
        }
    }

    /// <summary>New Project's Install of a workload, the person's ask: the window's one install of workloads, asking nothing more.</summary>
    public Task<(bool Installed, Words Said, string? ToRun)> InstallAskedWorkloadsAsync(IReadOnlyList<string> ids, Action<Words> stages, Action<string> lines, CancellationToken stop) =>
        InstallWorkloadsAsync(ids, asks: false, stages, lines, stop);

    /// <summary>Add, New Project: the dialog over this window for a project in the open solution, in a solution folder
    /// (by its path in the solution) or at its top; null with no solution open.</summary>
    public NewProjectDialog? ShowNewProject(string? into)
    {
        if (Solution is not { } solution)
        {
            Refuse(Refusals.NoSolution);
            return null;
        }
        ProjectTarget target = new(solution.Path, into, [.. solution.Projects.Select(p => Path.GetFileNameWithoutExtension(p.Path))],
            Projects.FirstOrDefault(p => p.Exists && p.IsAspireHost)?.Name);
        NewProjectDialog dialog = new(ProjectFolderFor(solution, into), target, ContainersWhyNot(), settings.GodotExecutable, RecentTemplates())
        {
            Workloads = InstallAskedWorkloadsAsync, WorkloadPlace = WorkloadFoldersAsync,
        };
        dialog.Closed += (_, _) =>
        {
            KeepTemplate(dialog);
            if (dialog.Created is { } made && Solution?.Path == solution.Path)
            {
                Task<Words?> adding = AddMadeAsync(made);
                ServiceSetUp = adding;
                IdeErrors.Observe(adding);
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;

        async Task<Words?> AddMadeAsync(CreatedProjects made)
        {
            using CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.NewProjectCommand(Path.GetFileNameWithoutExtension(made.Projects[0])));
            Words? wrote = TemplateWrote(made, recording);
            Words? unrestored = made.Central.Count > 0 ? await CentralizeAsync(made, recording) : made.Unrestored;
            IReadOnlyList<string> added = await AddEachAsync(made.Projects, (file, project) => SolutionEdits.AddProject(file, into, project), Path.GetFileNameWithoutExtension,
                recording, projects: true, besides: wrote);
            if (added.Count == 0)
            {
                return status.Text;
            }
            Explorer.RevealAdded(into, added);
            Words? problem = null;
            if (made.Setup != ProjectSetup.None)
            {
                (problem, Words said) = await SetUpAsync(made.Projects[0], made.Setup, recording);
                if (wrote is not null)
                {
                    status.Say(Clauses.Then(said, wrote), problem is null ? null : ProblemSeverity.Warning);
                }
            }
            if (problem is null && await UnlandedAsync(recording) is { } unlanded)
            {
                problem = status.Text = WindowWords.CouldNotSetUp(Path.GetFileNameWithoutExtension(made.Projects[0]), RefusedException.Of(unlanded));
            }
            if (problem is null && unrestored is not null)
            {
                problem = unrestored;
                status.Text = wrote is null ? unrestored : Clauses.Then(unrestored, wrote);
            }
            // What the template and the set-up made in the project's folder goes and comes back with the folder.
            recording.Leave(made.Folder);
            recording.Also(await MadeFolderAsync(made.Folder));
            if (problem is null && made.Game)
            {
                OfferGodotEditor(WindowWords.IsGodotGame(Path.GetFileNameWithoutExtension(made.Projects[0])));
            }
            return problem;
        }
    }

    /// <summary>What a new project's template wrote outside its folder (a test template's global.json) made part of New
    /// Project's command, which its Undo takes back, as the status bar says it ("its template made global.json"); null for
    /// nothing. A file open in the editor follows the disk as it does, its change no part of the command.</summary>
    private Words? TemplateWrote(CreatedProjects made, CommandHistory.Recording recording)
    {
        List<string> madeThere = [];
        List<string> changed = [];
        foreach ((string path, FileText? before) in made.Outside)
        {
            if (Editors.Documents.Any(d => PathNames.Same(d.Path, path)))
            {
                (before is null ? madeThere : changed).Add(PathNames.Shown(path, Folder));
            }
            else if (before is null)
            {
                recording.Made(path);
                madeThere.Add(PathNames.Shown(path, Folder));
            }
            else if (File.Exists(path) && FileText.Load(path) is { } now)
            {
                recording.Wrote(path, TextSnapshot.From(before.Text), TextSnapshot.From(now.Text));
                changed.Add(PathNames.Shown(path, Folder));
            }
        }
        return (madeThere.Count, changed.Count) switch
        {
            (> 0, > 0) => WindowWords.TemplateMadeAndChanged(Plural.Listed(Words.Names(madeThere)), Plural.Listed(Words.Names(changed))),
            (> 0, _) => WindowWords.TemplateMade(Plural.Listed(Words.Names(madeThere))),
            (_, > 0) => WindowWords.TemplateChanged(Plural.Listed(Words.Names(changed))),
            _ => null,
        };
    }

    /// <summary>The projects New Project or New Solution made where packages are managed centrally put in that form (their
    /// versions moved into the Directory.Packages.props that manages them, <see cref="CentralPackages"/>), within the command
    /// given (else on their own), then what was made restored: why one could not be written or restored, else null.</summary>
    private async Task<Words?> CentralizeAsync(CreatedProjects made, CommandHistory.Recording? into)
    {
        string name = Path.GetFileNameWithoutExtension(made.Projects[0]);
        List<string> paths = [.. made.Central.Select(c => c.Project), .. made.Central.Select(c => c.Central.Props).Distinct(PathNames.Comparer)];
        if (await ChangeFileAsync(paths, () =>
        {
            Dictionary<string, List<(string Id, string Version)>> pins = new(PathNames.Comparer);
            foreach ((string project, CentralPackages central) in made.Central)
            {
                (string text, IReadOnlyList<(string Id, string Version)> pinned) = ProjectEdits.Centralized(Written(project).Text, central.Versions, central.Overrides);
                Write(project, text);
                (pins.TryGetValue(central.Props, out List<(string Id, string Version)>? held) ? held : pins[central.Props] = []).AddRange(pinned);
            }
            foreach ((string props, List<(string Id, string Version)> pinned) in pins.Where(p => p.Value.Count > 0))
            {
                Write(props, CentralPackages.Pinned(Written(props).Text, pinned));
            }
            return null;
        }, into) is { } unwritten)
        {
            return WindowWords.NotCentralized(name, unwritten);
        }
        foreach (string project in made.Projects)
        {
            status.Text = WindowWords.Restoring(Path.GetFileNameWithoutExtension(project));
            if (await ProjectTemplates.RestoreAsync(project, made.Folder) is { } said)
            {
                return WindowWords.NotRestored(Path.GetFileNameWithoutExtension(project), said);
            }
        }
        return null;

        static FileText Written(string path) => FileText.Load(path) ?? throw new Passenger.App.Workspace.FileRefusedException(WindowWords.NotTextFile(Path.GetFileName(path)));

        static void Write(string path, string text)
        {
            FileText file = Written(path);
            if (file.Text != text)
            {
                FileText.SaveOver(path, file, text);
            }
        }
    }

    /// <summary>Why no container can be set up here, asked off the window's thread: no container engine's command.</summary>
    private Task<Words?> ContainersWhyNot() =>
        BackgroundWork.Run(() => Engine.Look() is null ? WindowWords.NoDockerCommand : null);

    /// <summary>The new solution with its project in it, opened as the workspace on its main file and built, ready to run: by
    /// the window it opens in once its session there has begun, since Open may first ask where, open it in another window,
    /// or leave this one's solution first, once the solution's file holds them.</summary>
    private async Task OpenNewSolutionAsync(string solution, CreatedProjects made)
    {
        IReadOnlyList<string> projects = made.Projects;
        Words? unrestored = made.Central.Count > 0 ? await CentralizeAsync(made, null) : made.Unrestored;
        // A project the template put in the solution already is where it is asked to be.
        List<Words> refused = [.. projects.Select(project => Change(() => SolutionEdits.AddProject(solution, null, project), Path.GetFileNameWithoutExtension(solution)) is { } problem
            && problem != ProjectWords.AlreadyInSolution(Path.GetFileNameWithoutExtension(project)) ? problem : null).OfType<Words>()];
        if (unrestored is not null)
        {
            refused.Add(unrestored);
        }
        if (await UnlandedAsync([solution]) is { } unlanded)
        {
            refused.Add(WindowWords.SolutionNotChanged(Path.GetFileNameWithoutExtension(solution), RefusedException.Of(unlanded)));
        }
        string? main = await MainFileAsync([.. projects.Select(p => Path.GetDirectoryName(p)!)]);
        Open(solution, opened =>
        {
            opened.ShowMain(main);
            if (refused.Count > 0)
            {
                opened.status.Text = refused.Aggregate(Clauses.Then);
                return;
            }
            if (made.Setup != ProjectSetup.None && projects.Count > 0)
            {
                Task<Words?> setUp = opened.SetUpNewAsync(projects[0], made.Setup);
                opened.ServiceSetUp = setUp;
                IdeErrors.Observe(setUp);
                return;
            }
            opened.BuildSolution(made.Game ? built => opened.OfferGodotEditor(built.Message) : null, BuildCause.NewSolution);
        });
    }

    private async Task OpenNewGameAsync(string folder)
    {
        string? main = await MainFileAsync([folder]);
        Open(folder, opened =>
        {
            opened.ShowMain(main);
            opened.OfferGodotEditor(null);
        });
    }

    /// <summary>A new solution's service set up to run as New Solution chose, one command Undo takes back, then the solution
    /// built, how the set-up went said again before the build's words once it ends, a failure marked as one: null once its
    /// configuration is chosen, else why not.</summary>
    private async Task<Words?> SetUpNewAsync(string project, ProjectSetup setup)
    {
        Words? problem;
        Words said;
        using (CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.SetUpCommand(Path.GetFileNameWithoutExtension(project), SetupKind(setup))))
        {
            (problem, said) = await SetUpAsync(project, setup, recording);
            if (problem is null && await UnlandedAsync(recording) is { } unlanded)
            {
                (problem, said) = NotSetUp(WindowWords.CouldNotSetUp(Path.GetFileNameWithoutExtension(project), RefusedException.Of(unlanded)));
            }
        }
        TaskCompletionSource<BuildOutcome> building = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BuildSolution(ended => building.TrySetResult(ended), BuildCause.NewSolution);
        BuildOutcome built = await building.Task;
        status.Say(Clauses.Then(said, built.Message), problem is null ? null : ProblemSeverity.Warning, buildRun.Place(built));
        return problem;
    }

    /// <summary>A new Godot game opened: what was said of it, then Passenger offered as Godot's script editor, a click on the
    /// words making it so (<see cref="AppActions.GodotScriptEditor"/>).</summary>
    private void OfferGodotEditor(Words? said)
    {
        Words title = actions?[AppActions.GodotScriptEditor]?.TitleWhere(actions.Context()) ?? Words.Verbatim(AppActions.GodotScriptEditor);
        Words opens = WindowWords.OpensScriptsFromGodot(title);
        status.Say(said is null ? opens : Clauses.Then(said, opens), null,
            new StatusPlace(title.TrimmedEnd('…').Uncapitalized(), () => Request(AppActions.GodotScriptEditor)));
    }

    /// <summary>Where a new project goes by default: the folder on disk a solution folder is named after (src for /src/),
    /// when the solution's folder has it, else the solution's folder.</summary>
    private static string ProjectFolderFor(SolutionModel solution, string? into)
    {
        string root = Path.GetDirectoryName(solution.Path)!;
        if (into is null)
        {
            return root;
        }
        string named = Path.Combine([root, .. into.Split('/', StringSplitOptions.RemoveEmptyEntries)]);
        return Directory.Exists(named) ? PathNames.Canonical(named) : root;
    }

    /// <summary>The solution folder chosen in the Solution view, where New Project's keys put a project.</summary>
    private string? ChosenSolutionFolder() =>
        Explorer.Selected is { Kind: NodeKind.SolutionFolder, SolutionPath: { } path } ? path : null;
}
