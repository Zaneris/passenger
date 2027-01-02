using Avalonia.Controls;
using Passenger.App.Conversion;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App;

/// <summary>The steps that move a solution on (<see cref="ISolutionStep"/>), one way for each: the look in a dialog that writes
/// nothing, what is agreed to written as one command Undo takes back whole, then the projects built, and what is left for the
/// person listed in Problems. The first is Upgrade Projects to a Newer .NET, on a project, on the solution, and from the banner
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
            Words = ["SDK-style", ".NET Framework", "csproj", "packages.config", "Upgrade .NET Framework Projects", "TargetFramework", "Migrate"],
        });
        actions.Add(new IdeAction(AppActions.FormsAnywhere, ActionTitles.FormsAnywhere, ActionGroups.Explorer, c => ShowFormsAnywhere(UpgradedFrom(c)))
        {
            WhyNot = c => WhyNotFormsAnywhere(UpgradedFrom(c)),
            Menus = [new MenuPlace("Tools", 1, 4)],
            Words = ["WinForms", "cross-platform", FormsPackage.Id, MSBuildNames.EnableWindowsTargeting, "Port", "Migrate"],
        });
        ClassicBanner.Link(ActionTitles.UpgradeFramework, () => Request(AppActions.UpgradeFramework));
        upgradeNotes.Changed += (_, _) => Bottom.Problems.ShowUpgrade(upgradeNotes.Problems);
        Bottom.Problems.Done += (_, done) => upgradeNotes.Remove(done);
        notesFinding = new Debounce(TypingPauses.GitNames, FindNotesAsync);
        FileText.Wrote += OnNotedWritten;
        Closed += (_, _) => FileText.Wrote -= OnNotedWritten;
        HideLink(ClassicBanner, () => [.. ToMoveOn().Select(ClassicKey)], ShowClassicBanner);
        AddFormsQuestion();
        AddAgentRules();
    }

    private void BindSolutionSteps(ProjectSession next)
    {
        (formsApps, formsBound, formsNext) = ([], DateTimeOffset.UtcNow, null);
        FormsBanner.Say(null);
        ClassicBanner.Say(null);
        next.ProjectsEvaluated += (_, _) => WhileBound(next, () => FollowSteps(next));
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

    /// <summary>Whether a project is upgraded by <see cref="FrameworkUpgrade"/>, but Unity's, which Unity writes.</summary>
    private bool IsUpgraded(ProjectModel project) => session.Workspace?.IsUnitys(project) != true && FrameworkUpgrade.Takes(project);

    /// <summary>The solution's projects of the classic format, but Unity's, which Unity writes.</summary>
    private IEnumerable<ProjectModel> Classic => session.Projects.Where(p => p.IsClassic && session.Workspace?.IsUnitys(p) != true);

    /// <summary>The solution's projects for a .NET that Microsoft no longer supports, which the upgrade moves on.</summary>
    private IEnumerable<ProjectModel> Unsupported => session.Projects.Where(p => OlderNet.Of(p) is { } major && !ModernProject.IsSupported(major, DateTime.Today) && session.Workspace?.IsUnitys(p) != true);

    /// <summary>The .NET release a project that the upgrade takes is for, null for .NET Framework's and any other project's: worked out once
    /// for each model, as the banner asks it of every project at each evaluation that lands.</summary>
    private static readonly ProjectFact<int?> OlderNet = new(p => !p.IsClassic && FrameworkUpgrade.Takes(p) ? FrameworkNames.Major(p.TargetFrameworks[0]) : null);

    /// <summary>Whether the solution holds a project to upgrade, or may: one MSBuild hasn't evaluated yet, as right after opening, is asked of its file by the look
    /// itself, off the window's thread.</summary>
    private bool MayUpgrade => session.Projects.Any(p => p.IsEvaluated ? IsUpgraded(p) : p.Exists && WorkspaceModel.IsCSharpProject(p.Path) && session.Workspace?.IsUnitys(p) != true);

    /// <summary>Whether a project is one to upgrade as its own file says, which stands whether or not the solution holds it and MSBuild has evaluated it.</summary>
    private bool UpgradesOf(string project) => session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { IsEvaluated: true } evaluated ? IsUpgraded(evaluated)
        : session.Workspace?.IsUnitys(ProjectModel.Unevaluated(project)) != true && TextNow(project) is { } text && FrameworkUpgrade.Takes(project, text);

    private string? UpgradedFrom(ActionContext context) =>
        RowOf(context) is { Path: { } project } row && (row.Kind == NodeKind.Project || (row.Kind == NodeKind.File && WorkspaceModel.IsCSharpProject(project))) ? project : null;

    /// <summary>What is wrong with the solution where it names a project that isn't there: the one asked for, or any.</summary>
    private Words? Gone(string? project) =>
        session.Projects.FirstOrDefault(p => !p.Exists && (project is null || PathNames.Same(p.Path, project))) is { } gone ? ConversionWords.LeftGone(PathNames.Shown(gone.Path, null)) : null;

    private static string ClassicKey(ProjectModel project) => HiddenBanner.Key(HiddenBanner.Classic, project.Path);

    /// <summary>What the banner is about: the projects of the classic format, else those for a .NET no longer supported, but those the
    /// question of Windows Forms speaks for.</summary>
    private List<ProjectModel> ToMoveOn() => Older(project => !FormsSpeaksFor(project));

    private List<ProjectModel> Older(Func<ProjectModel, bool> among) => Classic.Where(among).ToList() is { Count: > 0 } classic ? classic : [.. Unsupported.Where(among)];

    private void ShowClassicBanner()
    {
        List<ProjectModel> projects = ToMoveOn();
        ClassicBanner.Say(projects.All(p => BannerHidden(ClassicKey(p))) ? null
            : projects[0].IsClassic ? StepWords.ClassicBanner(count: projects.Count, project: projects[0].Name)
            : StepWords.UnsupportedBanner(count: projects.Count, project: projects[0].Name, release: ModernProject.Left(projects[0].TargetFrameworks[0])));
    }

    public Words? WhyNotUpgrade(string? project) =>
        Folder is null ? Refusals.NoFolder
        : Untrusted() ?? (project is null ? MayUpgrade ? null : Gone(null) ?? NotUpgraded
            : UpgradesOf(project) ? Refusals.ReadOnlyProject(project) : Gone(project)
                ?? (session.Projects.Any(p => PathNames.Same(p.Path, project) && FrameworkUpgrade.IsForHost(p)) ? StepWords.UpgradeHost(session.ProjectShown(project)) : NotUpgraded));

    private static Words NotUpgraded { get; } = StepWords.UpgradeTakes(ModernProject.Release(ModernProject.First));

    /// <summary>Upgrade Projects to a Newer .NET on a project and those it references, or on every one of the solution's: the look,
    /// then what is agreed to. Null, saying why, where there is nothing to upgrade.</summary>
    public SolutionStepDialog? ShowUpgrade(string? project)
    {
        if (WhyNotUpgrade(project) is { } refused)
        {
            Refuse(refused);
            return null;
        }
        return ShowStep(new FrameworkUpgrade(), UpgradeScope(project), UpgradeWording);
    }

    internal static StepWording UpgradeWording { get; } = new(ActionTitles.UpgradeFramework.TrimmedEnd('…'), StepWords.Upgrade,
            looked => looked.Projects.Count(p => p.Writes.Count > 0) is > 0 and int projects ? StepWords.UpgradeAbout(projects: projects, left: looked.Projects.Count(p => p.Left is not null)) : StepWords.UpgradeNone);

    /// <summary>The projects an upgrade takes: a project's with those it references, or all the solution's.</summary>
    internal IReadOnlyList<ProjectModel> UpgradeScope(string? project) =>
        project is null ? session.Projects : ClassicProjects.With(session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) ?? ProjectModel.Unevaluated(project), session.Projects);

    /// <summary>Why there is no app to take: those of the classic format are for .NET Framework, from which another step moves them first.</summary>
    private Words NoFormsApp => Classic.Any(p => FrameworkNames.UsesWindowsForms(p.DesktopReferences())) ? FormsAnywhere.UpgradeFirst : StepWords.FormsNoApp;

    public Words? WhyNotFormsAnywhere(string? project) => Folder is null ? Refusals.NoFolder
        : Untrusted() ?? (FormsScope(project).Count == 0 ? project is null ? Gone(null) ?? NoFormsApp : NoFormsApp : project is null ? null : Refusals.ReadOnlyProject(project));

    /// <summary>The Windows Forms apps the step takes: one, or all the solution's.</summary>
    internal IReadOnlyList<ProjectModel> FormsScope(string? project) => [.. session.Projects.Where(p => FormsAnywhere.Takes(p) && (project is null || PathNames.Same(p.Path, project)))];

    /// <summary>Run Windows Forms Apps on macOS and Linux, on one app or on every one of the solution's: the look, then what is agreed to. Null, saying why, where there is none.</summary>
    public SolutionStepDialog? ShowFormsAnywhere(string? project)
    {
        if (WhyNotFormsAnywhere(project) is { } refused)
        {
            Refuse(refused);
            return null;
        }
        return ShowStep(FormsStep(project), FormsScope(project), FormsWording);
    }

    internal static StepWording FormsWording { get; } = new(ActionTitles.FormsAnywhere.TrimmedEnd('…'), StepWords.FormsMake, looked =>
    {
        int places = looked.Projects.Sum(p => p.Notes.Count(n => n.IsWindowsOnly)), changed = FilesOf(looked.Projects);
        return changed > 0 ? StepWords.FormsAbout(files: changed, code: FilesOf(looked.Projects, code: true), places: places) : StepWords.FormsNone(places);
    })
    {
        Command = StepWords.FormsCommand, Counted = plans => FilesOf(plans), Made = count => StepWords.FormsMade(count), Built = count => StepWords.FormsBuilt(count), NotBuilt = count => StepWords.FormsNotBuilt(count),
        Proves = (window, agreed) => window.BuildsEverywhereAsync(agreed), NotMade = why => StepWords.FormsNotMade(why), DiffTitle = file => StepWords.FormsDiffTitle(file), Then = StepWords.FormsDiffThen,
    };

    /// <summary>How many files these write, the one all projects take counted once, as its links show them; or how many of those are code.</summary>
    private static int FilesOf(IReadOnlyList<ProjectPlan> plans, bool code = false) =>
        plans.SelectMany(plan => plan.Writes).Select(write => write.Path).Where(path => !code || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Distinct(PathNames.Comparer).Count();

    /// <summary>What the last step's proof came to, a line for each thing it tried.</summary>
    private IReadOnlyList<Words> proven = [];

    /// <summary>Each app changed built for each of the three systems, one after another, and that said of each; the first that doesn't build ends it, its output left to be read, and is
    /// what is said. They are built in a folder apart: the C# server restores the projects just then, as they name a package anew, and wrote their assets over for no system between a
    /// build's restore and its compile. A person's own bin and obj have nothing of the three either, nor has the one folder a project that came from .NET Framework names for every build (OutputPath).</summary>
    private async Task<Words?> BuildsEverywhereAsync(IReadOnlyList<ProjectPlan> agreed)
    {
        List<Words> said = [];
        string apart = Path.Combine(UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(StateStore.DefaultRoot, UserTemporary.Proofs))), $"{Guid.NewGuid():N}"[..8]);
        try
        {
            foreach (string app in agreed.Select(p => p.Project).Where(p => session.Projects.Any(project => PathNames.Same(project.Path, p) && FormsAnywhere.Takes(project))))
            {
                foreach ((string system, string runtime) in ((string, string)[])[("Windows", "win-x64"), ("macOS", "osx-arm64"), ("Linux", "linux-x64")])
                {
                    BuildOutcome built = await buildRun.BuildForAsync(new BuildStep(app, null, Path.Combine(apart, runtime))
                    {
                        Properties = [PropertySwitch.Of(MSBuildNames.RuntimeIdentifier, runtime), PropertySwitch.Of(MSBuildNames.UseArtifactsOutput, "true"), PropertySwitch.Of(MSBuildNames.ArtifactsPath, apart)],
                    }, CancellationToken.None);
                    string name = Path.GetFileNameWithoutExtension(app);
                    if (!built.Succeeded)
                    {
                        said.Add(StepWords.FormsBuildsNotFor(project: name, system: system));
                        Bottom.Build.Say(said);
                        return said[^1];
                    }
                    said.Add(StepWords.FormsBuildsFor(project: name, system: system));
                }
            }
        }
        finally
        {
            // A build's server may hold a library of it for a while on Windows.
            IdeErrors.Observe(BackgroundWork.Run(() => UserTemporary.LetGoOfLoadedAsync(apart, TimeSpan.FromMinutes(1))));
        }
        proven = said;
        return null;
    }

    internal FormsAnywhere FormsStep(string? project) => new((projects, cancel) => UiThread.InvokeAsync(() => WindowsPlacesAsync(projects, cancel)), () => UiThread.InvokeAsync(WorkflowPlaceAsync), Solution?.Path, isWhole: project is null);

    /// <summary>How long the places wait for a first restore, as a solution just cloned has, and for what it brings: without its packages a project's code says little.</summary>
    private static readonly TimeSpan RestoresLimit = TimeSpan.FromMinutes(3);

    /// <summary>The places of projects' code that work on Windows alone, as the C# server finds them once it has loaded; every project unread where it doesn't run.</summary>
    private async Task<WindowsPlaces> WindowsPlacesAsync(IReadOnlyList<string> projects, CancellationToken cancel)
    {
        if (session.CSharp is not { } csharp || !await ReadyAsync(csharp, cancel) || csharp.Session is not { } server)
        {
            return new WindowsPlaces([], projects);
        }
        // Until it has loaded a project changed just now again, as by the upgrade before this look, it answers of the project before.
        await csharp.UnplacedAsync(RestoresLimit, looking: false, (_, project) => projects.Contains(project, PathNames.Comparer), null, cancel);
        for (Deadline until = Deadline.In(RestoresLimit); csharp.IsReady && (csharp.ReloadingWhat(null) is not null || csharp.RestoreAwaited() is not null) && !until.Passed;)
        {
            await Task.Delay(50, cancel);
        }
        OffWindowsFound found;
        try
        {
            found = await server.ExtensionAsync<OffWindowsFound>(Handlers.OffWindowsPlaces, new OffWindowsAsked(projects, UiLanguage.InForce.Tag), cancel);
        }
        catch (LanguageServerFailed)
        {
            return new WindowsPlaces([], projects);
        }
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(Editors);
        return new WindowsPlaces([.. found.Places.Select(p => (p.Project, Noted(p, ServerPlaces.PositionOf(texts(p.Path), new LspPosition(p.At.Line, p.At.Character)))))], found.Unread);

        static PlannedNote Noted(OffWindowsPlace place, TextPosition at) => new(place.Path, at.Line + 1, Words.Verbatim(place.Message).InEnglishAs(place.English)) { Column = at.Column + 1, Named = place.Code };
    }

    /// <summary>Where the solution's GitHub workflow goes, in a repository that is on GitHub and has none; null elsewhere.</summary>
    private async Task<string?> WorkflowPlaceAsync()
    {
        const string GitHub = "github.com";
        if (session.Vcs.Repository?.Root is not { } repository || !(await session.Vcs.RemoteUrlsAsync()).Any(remote => remote.Url.Contains(GitHub, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        string workflows = Path.Combine(repository, ".github", "workflows");
        return await BackgroundWork.Run(() => Directory.Exists(workflows) && Directory.EnumerateFiles(workflows).Any()) ? null : Path.Combine(workflows, "build.yml");
    }

    private SolutionStepDialog ShowStep(ISolutionStep step, IReadOnlyList<ProjectModel> projects, StepWording wording)
    {
        SolutionStepDialog dialog = new(wording, (choices, cancel) => LookAsync(step, projects, choices, cancel), (over, write) => ShowWrite(over, write, wording));
        IdeErrors.Observe(ApplyAsync());
        return dialog;

        async Task ApplyAsync()
        {
            IReadOnlyList<ProjectPlan>? agreed = await dialog.ShowDialog<IReadOnlyList<ProjectPlan>?>(this);
            // What was found stays listed whether or not anything is written, to be worked through before or after.
            upgradeNotes.Keep(dialog.Plans);
            if (agreed is { Count: > 0 })
            {
                StepResult = MakeStepAsync(agreed, wording);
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
    private void ShowWrite(Window over, PlannedWrite write, StepWording wording) => IdeErrors.Observe(ShowWriteAsync(over, write, wording));

    private async Task ShowWriteAsync(Window over, PlannedWrite write, StepWording wording)
    {
        TextDocument then = new(write.After!);
        FileDiff diff = await ComparedAsync(write.Before ?? string.Empty, then.Snapshot);
        Words title = wording.DiffTitle(Path.GetFileName(write.Path));
        DiffWindow window = new(Editors, new DiffContent(title, $"step\n{write.Path}", write.Path, null,
            () => Diffs.ForFile(title, diff, then, null, (StepWords.DiffNow, wording.Then), write.Path, write.Path, (null, null))), WireDiff);
        windowKeys.Attach(window);
        window.Show(over);
    }

    /// <summary>What was agreed to, written as one command Undo takes back whole, only over files still as they were looked
    /// at, then its projects built: what came of it, which the status bar says too.</summary>
    internal async Task<Words?> MakeStepAsync(IReadOnlyList<ProjectPlan> agreed, StepWording wording)
    {
        // A file several projects compile is each one's, and written once.
        List<PlannedWrite> writes = [.. agreed.SelectMany(p => p.Writes).DistinctBy(w => (w.Path, w.After))];
        List<PlannedWrite> texts = [.. writes.Where(w => w.After is not null)];
        using (CommandHistory.Recording recording = Editors.Commands.RecordWrites(wording.Command))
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
                return status.Text = wording.NotMade(await recording.TakenBackAsync(refused));
            }
        }
        ReloadSolution();
        upgradeNotes.Add(agreed);
        IdeErrors.Observe(upgradeNotes.LocateAsync(TextOnDisk));
        status.Text = wording.Made(wording.Counted(agreed));
        if (wording.Proves is { } proves && await proves(this, agreed) is { } not)
        {
            return status.Text = not;
        }
        TaskCompletionSource<BuildOutcome> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Build(BuildKind.Build, [.. agreed.Select(p => p.Project)], ended.SetResult);
        BuildOutcome built = await ended.Task;
        // Under the build's own output, which each of the builds before it had cleared.
        Bottom.Build.Say(built.Succeeded ? proven : []);
        proven = [];
        if (built.Succeeded)
        {
            wording.Follows?.Invoke(this);
        }
        return status.Text = built.Succeeded ? wording.Built(wording.Counted(agreed)) : wording.NotBuilt(wording.Counted(agreed));
    }
}
