using Avalonia.Controls;
using Passenger.App.Conversion;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The steps that move a solution on (<see cref="ISolutionStep"/>), one way for each: the look in a dialog that writes
/// nothing, what is agreed to written as one command Undo takes back whole, then the projects built. The first is Convert to
/// .NET SDK Format, on a classic project, on the solution, and from the banner over one that holds any.</summary>
public partial class MainWindow
{
    /// <summary>The last step made, done once its projects have built: what the status bar then says.</summary>
    public Task<Words?>? StepResult { get; private set; }

    private void AddSolutionSteps()
    {
        actions!.Add(new IdeAction(AppActions.ConvertToSdk, ActionTitles.ConvertToSdk, ActionGroups.Explorer, c => ShowConvertToSdk(ConvertedFrom(c)))
        {
            WhyNot = c => WhyNotConvert(ConvertedFrom(c)),
            Menus = [new MenuPlace("Tools", 1, 3)],
            Words = ["SDK-style", ".NET Framework", "csproj", "packages.config", "Upgrade Project", "Migrate"],
        });
        ClassicBanner.Link(ActionTitles.ConvertToSdk, () => Request(AppActions.ConvertToSdk));
        HideLink(ClassicBanner, () => ClassicKey(), ShowClassicBanner);
    }

    private void BindSolutionSteps(ProjectSession next)
    {
        ShowClassicBanner();
        next.ProjectsEvaluated += (_, _) => WhileBound(next, ShowClassicBanner);
    }

    /// <summary>The solution's projects of the classic format, but Unity's, which Unity writes.</summary>
    private IEnumerable<ProjectModel> Classic => session.Projects.Where(p => p.IsClassic && session.Workspace?.IsUnitys(p) != true);

    /// <summary>Whether a project is classic, or, for none, whether the solution holds one that is.</summary>
    private bool ClassicIn(string? project) => Classic.Any(p => project is null || PathNames.Same(p.Path, project));

    private string? ConvertedFrom(ActionContext context) => RowOf(context) is { Kind: NodeKind.Project, Path: { } project } ? project : null;

    private string ClassicKey() => HiddenBanner.Key(HiddenBanner.Classic, Solution?.Path ?? Folder ?? string.Empty);

    private void ShowClassicBanner()
    {
        List<ProjectModel> classic = [.. Classic];
        ClassicBanner.Say(classic.Count == 0 || BannerHidden(ClassicKey()) ? null : StepWords.ClassicBanner(count: classic.Count, project: classic[0].Name));
    }

    internal Words? WhyNotConvert(string? project) =>
        Folder is null ? Refusals.NoFolder
        : Untrusted() ?? (ClassicIn(project) ? project is null ? null : Refusals.ReadOnlyProject(project) : project is null ? StepWords.NoClassic : StepWords.SdkAlready(Path.GetFileNameWithoutExtension(project)));

    /// <summary>Convert to .NET SDK Format on a project and the classic ones it references, or on every one of the solution's:
    /// the look, then what is agreed to. Null, saying why, where there is nothing to convert.</summary>
    public SolutionStepDialog? ShowConvertToSdk(string? project)
    {
        if (WhyNotConvert(project) is { } refused)
        {
            Refuse(refused);
            return null;
        }
        StepWording wording = new(ActionTitles.ConvertToSdk.TrimmedEnd('…'), StepWords.Convert,
            plans => plans.Count(p => p.Writes.Count > 0) is > 0 and int projects ? StepWords.ConvertAbout(projects: projects, left: plans.Count(p => p.Left is not null)) : StepWords.ConvertNone);
        return ShowStep(new ClassicProjects(), ConvertScope(project), wording, StepWords.ConvertCommand);
    }

    /// <summary>The projects a conversion takes: a project's with those it references, or all the solution's.</summary>
    internal IReadOnlyList<ProjectModel> ConvertScope(string? project) =>
        project is not null && session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } one ? ClassicProjects.With(one, session.Projects) : session.Projects;

    private SolutionStepDialog ShowStep(ISolutionStep step, IReadOnlyList<ProjectModel> projects, StepWording wording, Words command)
    {
        SolutionStepDialog dialog = new(wording, (choices, cancel) => LookAsync(step, projects, choices, cancel), ShowWrite);
        IdeErrors.Observe(ApplyAsync());
        return dialog;

        async Task ApplyAsync()
        {
            if (await dialog.ShowDialog<IReadOnlyList<ProjectPlan>?>(this) is { Count: > 0 } agreed)
            {
                StepResult = MakeStepAsync(agreed, command);
                await StepResult;
            }
        }
    }

    /// <summary>What a step makes of projects now, off the window's thread: their files as the editors hold them, else as the
    /// disk does. It writes nothing.</summary>
    internal Task<IReadOnlyList<ProjectPlan>> LookAsync(ISolutionStep step, IReadOnlyList<ProjectModel> projects, PlanChoices choices, CancellationToken cancel = default)
    {
        Dictionary<string, string> open = Editors.Documents.Where(d => !d.OfNoFile && d.IsModified).ToDictionary(d => PathNames.Canonical(d.Path), d => d.Text.Snapshot.ToString(), PathNames.Comparer);
        WorkspaceModel workspace = session.Workspace!;
        SolutionLook look = new(projects, workspace.BuildPropertiesOf, ProjectHosts.ForAsync, path => open.GetValueOrDefault(PathNames.Canonical(path)) ?? TextOnDisk(path));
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
        status.Text = StepWords.Converted(agreed.Count);
        TaskCompletionSource<BuildOutcome> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Build(BuildKind.Build, [.. agreed.Select(p => p.Project)], ended.SetResult);
        BuildOutcome built = await ended.Task;
        return status.Text = built.Succeeded ? StepWords.ConvertedBuilt(agreed.Count) : StepWords.ConvertedNotBuilt(agreed.Count);
    }
}
