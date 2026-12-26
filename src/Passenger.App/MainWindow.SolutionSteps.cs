using Avalonia.Controls;
using Passenger.App.Conversion;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The steps that move a solution on (<see cref="ISolutionStep"/>), one way for each: the look in a dialog that writes
/// nothing, what is agreed to written as one command Undo takes back whole, then the projects built, and what is left for the
/// person listed in Problems. The first is Upgrade .NET Framework Projects, on a project, on the solution, and from the banner
/// over one that holds any of the classic format.</summary>
public partial class MainWindow
{
    /// <summary>The last step made, done once its projects have built: what the status bar then says.</summary>
    public Task<Words?>? StepResult { get; private set; }

    /// <summary>What looks at a step left for the person, in Problems' Upgrade tab.</summary>
    private readonly UpgradeNotes upgradeNotes = new();

    /// <summary>The files written since the notes were last found in them, until the pause after ends.</summary>
    private readonly HashSet<string> notesWritten = new(PathNames.Comparer);
    private Debounce? notesFinding;

    private void AddSolutionSteps()
    {
        actions!.Add(new IdeAction(AppActions.UpgradeFramework, ActionTitles.UpgradeFramework, ActionGroups.Explorer, c => ShowUpgrade(UpgradedFrom(c)))
        {
            WhyNot = c => WhyNotUpgrade(UpgradedFrom(c)),
            Menus = [new MenuPlace("Tools", 1, 3)],
            Words = ["SDK-style", ".NET Framework", "csproj", "packages.config", "Upgrade Project", "Migrate"],
        });
        ClassicBanner.Link(ActionTitles.UpgradeFramework, () => Request(AppActions.UpgradeFramework));
        upgradeNotes.Changed += (_, _) => Bottom.Problems.ShowUpgrade(upgradeNotes.Problems);
        Bottom.Problems.Done += (_, done) => upgradeNotes.Remove(done);
        notesFinding = new Debounce(TypingPauses.GitNames, FindNotesAsync);
        FileText.Wrote += OnNotedWritten;
        Closed += (_, _) => FileText.Wrote -= OnNotedWritten;
        HideLink(ClassicBanner, () => ClassicKey(), ShowClassicBanner);
    }

    private void BindSolutionSteps(ProjectSession next)
    {
        ShowClassicBanner();
        next.ProjectsEvaluated += (_, _) => WhileBound(next, ShowClassicBanner);
    }

    /// <summary>A file written, in whichever window: the notes about it are found in it again.</summary>
    private void OnNotedWritten(string path, byte[]? before, byte[]? after) => UiThread.Post(() =>
    {
        if (upgradeNotes.All.Any(n => PathNames.Same(n.Path, path)))
        {
            notesWritten.Add(path);
            notesFinding!.Restart();
        }
    });

    /// <summary>What an agent's look left, listed as a person's is.</summary>
    internal void KeepNotes(IReadOnlyList<ProjectPlan> plans)
    {
        upgradeNotes.Keep(plans);
        IdeErrors.Observe(upgradeNotes.LocateAsync(TextOnDisk));
    }

    private Task FindNotesAsync()
    {
        string[] written = [.. notesWritten];
        notesWritten.Clear();
        return upgradeNotes.LocateAsync(TextOnDisk, written);
    }

    /// <summary>Whether a project is upgraded by <see cref="FrameworkUpgrade"/>: a classic one, or one of the SDK's on .NET Framework
    /// alone.</summary>
    private bool OnFramework(ProjectModel project) => session.Workspace?.IsUnitys(project) != true
        && (project.IsClassic || (WorkspaceModel.IsCSharpProject(project.Path) && project.TargetFrameworks is [{ } only] && FrameworkNames.IsNetFramework(only)));

    /// <summary>The solution's projects of the classic format, but Unity's, which Unity writes.</summary>
    private IEnumerable<ProjectModel> Classic => session.Projects.Where(p => p.IsClassic && session.Workspace?.IsUnitys(p) != true);

    /// <summary>Whether the solution holds a project on .NET Framework, or may: one MSBuild hasn't evaluated yet, as right after opening, is asked of its file by the look
    /// itself, off the window's thread.</summary>
    private bool MayHoldFramework => session.Projects.Any(p => p.IsEvaluated ? OnFramework(p) : p.Exists && WorkspaceModel.IsCSharpProject(p.Path) && session.Workspace?.IsUnitys(p) != true);

    /// <summary>Whether a project is on .NET Framework as its own file says, which stands whether or not the solution holds it and MSBuild has evaluated it.</summary>
    private bool FrameworkOf(string project) => session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { IsEvaluated: true } evaluated ? OnFramework(evaluated)
        : session.Workspace?.IsUnitys(ProjectModel.Unevaluated(project)) != true && TextNow(project) is { } text && FrameworkUpgrade.Takes(project, text);

    private string? UpgradedFrom(ActionContext context) =>
        RowOf(context) is { Path: { } project } row && (row.Kind == NodeKind.Project || (row.Kind == NodeKind.File && WorkspaceModel.IsCSharpProject(project))) ? project : null;

    /// <summary>What is wrong with the solution where it names a project that isn't there: the one asked for, or any.</summary>
    private Words? Gone(string? project) =>
        session.Projects.FirstOrDefault(p => !p.Exists && (project is null || PathNames.Same(p.Path, project))) is { } gone ? ConversionWords.LeftGone(PathNames.Shown(gone.Path, null)) : null;

    private string ClassicKey() => HiddenBanner.Key(HiddenBanner.Classic, Solution?.Path ?? Folder ?? string.Empty);

    private void ShowClassicBanner()
    {
        List<ProjectModel> classic = [.. Classic];
        ClassicBanner.Say(classic.Count == 0 || BannerHidden(ClassicKey()) ? null : StepWords.ClassicBanner(count: classic.Count, project: classic[0].Name));
    }

    internal Words? WhyNotUpgrade(string? project) =>
        Folder is null ? Refusals.NoFolder
        : Untrusted() ?? (project is null ? MayHoldFramework ? null : Gone(null) ?? StepWords.NoClassic
            : FrameworkOf(project) ? Refusals.ReadOnlyProject(project) : Gone(project) ?? StepWords.SdkAlready(Path.GetFileNameWithoutExtension(project)));

    /// <summary>Upgrade .NET Framework Projects on a project and those it references, or on every one of the solution's: the look,
    /// then what is agreed to. Null, saying why, where there is nothing to upgrade.</summary>
    public SolutionStepDialog? ShowUpgrade(string? project)
    {
        if (WhyNotUpgrade(project) is { } refused)
        {
            Refuse(refused);
            return null;
        }
        StepWording wording = new(ActionTitles.UpgradeFramework.TrimmedEnd('…'), StepWords.Upgrade,
            looked => looked.Projects.Count(p => p.Writes.Count > 0) is > 0 and int projects ? StepWords.UpgradeAbout(projects: projects, left: looked.Projects.Count(p => p.Left is not null)) : StepWords.UpgradeNone);
        return ShowStep(new FrameworkUpgrade(), UpgradeScope(project), wording, StepWords.UpgradeCommand);
    }

    /// <summary>The projects an upgrade takes: a project's with those it references, or all the solution's.</summary>
    internal IReadOnlyList<ProjectModel> UpgradeScope(string? project) =>
        project is null ? session.Projects : ClassicProjects.With(session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) ?? ProjectModel.Unevaluated(project), session.Projects);

    private SolutionStepDialog ShowStep(ISolutionStep step, IReadOnlyList<ProjectModel> projects, StepWording wording, Words command)
    {
        SolutionStepDialog dialog = new(wording, (choices, cancel) => LookAsync(step, projects, choices, cancel), ShowWrite);
        IdeErrors.Observe(ApplyAsync());
        return dialog;

        async Task ApplyAsync()
        {
            IReadOnlyList<ProjectPlan>? agreed = await dialog.ShowDialog<IReadOnlyList<ProjectPlan>?>(this);
            // What was found stays listed whether or not anything is written, to be worked through before or after.
            upgradeNotes.Keep(dialog.Plans);
            if (agreed is { Count: > 0 })
            {
                StepResult = MakeStepAsync(agreed, command);
                await StepResult;
            }
        }
    }

    /// <summary>What the feeds said of packages since the window opened.</summary>
    private PackageLook? packageLook;

    /// <summary>What a step makes of projects now, off the window's thread: their files as the editors hold them, else as the
    /// disk does. It writes nothing.</summary>
    internal Task<SolutionPlan> LookAsync(ISolutionStep step, IReadOnlyList<ProjectModel> projects, PlanChoices choices, CancellationToken cancel = default)
    {
        Dictionary<string, string> open = Editors.Documents.Where(d => !d.OfNoFile && d.IsModified).ToDictionary(d => PathNames.Canonical(d.Path), d => d.Text.Snapshot.ToString(), PathNames.Comparer);
        WorkspaceModel workspace = session.Workspace!;
        SolutionLook look = new(projects, session.Projects, workspace.BuildPropertiesOf, ProjectHosts.ForAsync, path => open.GetValueOrDefault(PathNames.Canonical(path)) ?? TextOnDisk(path),
            new Languages.CSharp.FrameworkUses(), packageLook ??= new PackageLook(() => session.Packages.FeedAsync(null)));
        return BackgroundWork.Run(() => step.LookAsync(look, choices, cancel));
    }

    /// <summary>A file's text as an editor holds it unsaved, else as the disk does; null where there is none.</summary>
    internal string? TextNow(string path) => Editors.TextOf(path)?.ToString() ?? TextOnDisk(path);

    private static string? TextOnDisk(string path)
    {
        try
        {
            return File.Exists(path) ? FileText.Load(path)?.Text : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A file as it is beside the file a step would write, in a window over the look.</summary>
    private void ShowWrite(Window over, PlannedWrite write) => IdeErrors.Observe(ShowWriteAsync(over, write));

    private async Task ShowWriteAsync(Window over, PlannedWrite write)
    {
        TextDocument then = new(write.After!);
        FileDiff diff = await ComparedAsync(write.Before ?? string.Empty, then.Snapshot);
        Words title = StepWords.DiffTitle(Path.GetFileName(write.Path));
        DiffWindow window = new(Editors, new DiffContent(title, $"step\n{write.Path}", write.Path, null,
            () => Diffs.ForFile(title, diff, then, null, (StepWords.DiffNow, StepWords.DiffThen), write.Path, write.Path, (null, null))), WireDiff);
        windowKeys.Attach(window);
        window.Show(over);
    }

    /// <summary>What was agreed to, written as one command Undo takes back whole, only over files still as they were looked
    /// at, then its projects built: what came of it, which the status bar says too.</summary>
    internal async Task<Words?> MakeStepAsync(IReadOnlyList<ProjectPlan> agreed, Words command)
    {
        List<PlannedWrite> writes = [.. agreed.SelectMany(p => p.Writes)];
        List<PlannedWrite> texts = [.. writes.Where(w => w.After is not null)];
        using (CommandHistory.Recording recording = Editors.Commands.RecordWrites(command))
        {
            Words? refused = await ChangeFileAsync([.. writes.Select(w => w.Path)], () =>
            {
                List<(PlannedWrite Write, FileText? Had)> read = [.. writes.Select(w => (w, File.Exists(w.Path) ? FileText.Load(w.Path) : null))];
                if (read.FirstOrDefault(r => r.Had?.Text != r.Write.Before).Write is { } moved)
                {
                    return StepWords.ChangedSince(Path.GetFileName(moved.Path));
                }
                foreach ((PlannedWrite write, FileText? had) in read.Where(r => r.Write.After is not null))
                {
                    if (had is null)
                    {
                        FileText.SaveNew(write.Path, write.After!);
                    }
                    else
                    {
                        FileText.SaveOver(write.Path, had, write.After!);
                    }
                }
                return null;
            }, recording);
            if (refused is null && writes.Where(w => w.After is null).Select(w => w.Path).ToList() is { Count: > 0 } going && !await DeleteAsync(going, asked: true, within: recording))
            {
                refused = status.Text;
            }
            if (refused is not null)
            {
                return status.Text = StepWords.NotConverted(await recording.TakenBackAsync(refused));
            }
        }
        ReloadSolution();
        upgradeNotes.Add(agreed);
        IdeErrors.Observe(upgradeNotes.LocateAsync(TextOnDisk));
        status.Text = StepWords.Converted(agreed.Count);
        TaskCompletionSource<BuildOutcome> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Build(BuildKind.Build, [.. agreed.Select(p => p.Project)], ended.SetResult);
        BuildOutcome built = await ended.Task;
        return status.Text = built.Succeeded ? StepWords.ConvertedBuilt(agreed.Count) : StepWords.ConvertedNotBuilt(agreed.Count);
    }
}
