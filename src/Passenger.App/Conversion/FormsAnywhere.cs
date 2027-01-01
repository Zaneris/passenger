using Passenger.App.MSBuild;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Conversion;

/// <summary>The places of projects' code that work on Windows alone, and the projects whose code couldn't be looked at.</summary>
public sealed record WindowsPlaces(IReadOnlyList<(string Project, PlannedNote Note)> Places, IReadOnlyList<string> Unread)
{
    public static WindowsPlaces None { get; } = new([], []);
}

/// <summary>The step that has a solution's Windows Forms apps run on macOS and Linux too, as on Windows: each app is given the package that brings what they run over there, and it and
/// the libraries it is built with say that they are built on any system. One for a .NET older than the package's moves to one it serves first, as an upgrade moves it, which alone may
/// change code: what of that works on Windows alone is listed with its place, for a person to see to.</summary>
/// <param name="placesOf">What finds those places in projects' code.</param>
/// <param name="workflowOf">Where the solution's GitHub workflow would go, for one that has none; null elsewhere.</param>
/// <param name="solution">The solution's file, whose tests that runs; null for a folder without one.</param>
/// <param name="isWhole">Whether it is of the whole solution, all of which then has to build elsewhere, rather than of one app and what uses it.</param>
public sealed class FormsAnywhere(Func<IReadOnlyList<string>, CancellationToken, Task<WindowsPlaces>> placesOf, Func<Task<string?>> workflowOf, string? solution, bool isWhole) : ISolutionStep
{
    /// <summary>The ids of its changes: the package, the property, and the workflow, which may be left out and is until it is asked for.</summary>
    public const string PackageChange = "package", TargetingChange = "targeting", WorkflowChange = "workflow";

    /// <summary>What was found in the projects, which no choice of the person's changes.</summary>
    private Task<WindowsPlaces>? found;

    private Task<string?>? goes;

    /// <summary>What takes on an app of an older .NET, whose evaluations it keeps between looks.</summary>
    private readonly FrameworkUpgrade upgrade = new(olderAlone: true);

    /// <summary>Whether a solution has a Windows Forms app on modern .NET, whatever it lacks.</summary>
    public static bool Takes(ProjectModel project) => project is { IsRunnable: true, IsTestProject: false, IsClassic: false } && FrameworkNames.UsesWindowsForms(project.DesktopReferences());

    /// <summary>Whether a person is asked of a project: a Windows Forms app that hasn't the package, by way of a library either, uses no WPF beside it, and is for a .NET the package
    /// serves or one it moves on from, .NET Framework too. Read from the models alone, once for each, as it is asked of every project whenever one is evaluated.</summary>
    public static bool IsAsked(ProjectModel project, IReadOnlyList<ProjectModel> projects) => IsApp.Of(project) && Lacks.Of(project, projects);

    private static readonly ProjectFact<bool> IsApp = new(project => project is { IsRunnable: true, IsTestProject: false } && string.Equals(project.OutputType, "WinExe", StringComparison.OrdinalIgnoreCase)
        && FrameworkNames.UsesWindowsForms(project.DesktopReferences()) && (project.TargetFrameworks.Any(FormsPackage.Serves) || FrameworkUpgrade.Takes(project)));

    private static readonly ReachFact<bool> Lacks = new((_, reached) => !reached.Any(each => each.NamesFormsPackage || FrameworkNames.UsesWpf(each.DesktopReferences())));

    /// <summary>Those of the apps that neither refer to a COM component nor use a project that does, as the files say.</summary>
    public static IReadOnlyList<ProjectModel> WithoutComponents(IReadOnlyList<ProjectModel> apps, IReadOnlyList<ProjectModel> projects, Func<string, string?> read) =>
        [.. apps.Where(app => !app.WithReferenced(projects).Any(each => read(each.Path) is { } text && ModernProject.ComComponent(text) is not null))];

    public async Task<SolutionPlan> LookAsync(SolutionLook look, PlanChoices choices, CancellationToken cancel = default)
    {
        List<ProjectModel> older = [.. look.Projects.Where(app => Takes(app) && !app.TargetFrameworks.Any(FormsPackage.Serves) && !choices.LeftOut.Contains(app.Path) && WhyWindows(app, look) is null)];
        if (older.Count == 0)
        {
            return await ServedAsync(look, choices, [], cancel).ConfigureAwait(false);
        }
        // What uses such an app moves with it, its tests among them; a library it uses serves a newer .NET as it is.
        SolutionPlan raised = await upgrade.LookAsync(look with { Projects = [.. look.All.Where(project => older.Contains(project) || Uses(project, older, look))] }, choices, cancel).ConfigureAwait(false);
        Dictionary<string, ProjectPlan> moves = raised.Projects.ToDictionary(plan => plan.Project, PathNames.Comparer);
        Dictionary<string, string?> written = new(PathNames.Comparer);
        foreach (PlannedWrite write in moves.Values.SelectMany(plan => plan.Writes))
        {
            written[write.Path] = write.After;
        }
        // Each made once, as two of one project are never equal.
        Dictionary<string, ProjectModel> models = look.All.Concat(look.Projects).DistinctBy(project => project.Path, PathNames.Comparer).Select(project => moves.GetValueOrDefault(project.Path)?.Target is { } target
            ? project with { TargetFrameworks = [target] } : project).ToDictionary(project => project.Path, PathNames.Comparer);
        SolutionLook moved = look with { Projects = [.. look.Projects.Select(project => models[project.Path])], All = [.. look.All.Select(project => models[project.Path])], Read = path => written.TryGetValue(path, out string? after) ? after : look.Read(path) };
        SolutionPlan served = await ServedAsync(moved, choices, raised.Projects.Where(plan => plan.Left is not null).ToDictionary(plan => plan.Project, plan => plan.Left!, PathNames.Comparer), cancel).ConfigureAwait(false);
        List<ProjectPlan> plans = [.. served.Projects.Select(plan => moves.Remove(plan.Project, out ProjectPlan? move) ? Together(move, plan) : plan)];
        plans.AddRange(moves.Values.Where(move => move.Target is not null).Select(Said));
        return new SolutionPlan(plans) { Offered = [.. raised.Offered.Where(major => FormsPackage.Serves(ModernProject.TargetOf(major, forms: true)))], Major = raised.Major };

        // A file both write goes from what it is now to what the second makes of the first's.
        ProjectPlan Together(ProjectPlan move, ProjectPlan plan)
        {
            if (move.Target is null)
            {
                return move.Changes.Count == 0 ? plan with { Notes = [.. plan.Notes, .. move.Notes] }
                    : Said(plan with { Left = null, Changes = move.Changes, Notes = [.. plan.Left is { } left ? [new PlannedNote(plan.Project, 0, left)] : (PlannedNote[])[], .. plan.Notes, .. move.Notes] });
            }
            return Said(plan with
            {
                Changes = [.. move.Changes, .. plan.Changes], Notes = [.. move.Notes, .. plan.Notes], Done = move.Done, Target = move.Target,
                Writes = [.. move.Writes.Select(first => plan.Writes.FirstOrDefault(write => PathNames.Same(write.Path, first.Path)) is { } then ? first with { After = then.After } : first),
                    .. plan.Writes.Where(write => !move.Writes.Any(first => PathNames.Same(first.Path, write.Path)))],
            });
        }

        ProjectPlan Said(ProjectPlan plan) => plan with
        {
            Changes = [.. plan.Changes.Select(change => change.Id != FrameworkUpgrade.ModernChange || raised.Major is not { } major ? change : change with
            {
                What = StepWords.FormsMoves(project: plan.Name, release: ModernProject.Release(major)),
                Why = change.Why ?? (look.Read(plan.Project) is { } text && ModernProject.From(text) is { } from ? StepWords.FormsMovesWhy(ModernProject.Left(from)) : null),
            })],
        };
    }

    /// <summary>What is changed in projects as they are for a .NET the package serves, and which apps stay as they are for another.</summary>
    /// <param name="unmoved">Why an app of an older .NET can't move to one the package serves.</param>
    private async Task<SolutionPlan> ServedAsync(SolutionLook look, PlanChoices choices, Dictionary<string, Words> unmoved, CancellationToken cancel)
    {
        List<ProjectModel> apps = [.. look.Projects.Where(Takes)];
        Dictionary<string, Words> stays = new(PathNames.Comparer);
        foreach (ProjectModel app in apps)
        {
            if (WhyNot(app, look) is { } why)
            {
                stays[app.Path] = unmoved.GetValueOrDefault(app.Path) ?? why;
            }
        }
        // Each once, a library before what is built with it; then what else the solution builds for Windows, its tests among them, which have to build elsewhere with the rest.
        List<ProjectModel> all = [];
        apps.ForEach(app => Reach(app, look, all));
        all.AddRange(look.All.Where(project => !all.Contains(project) && !project.IsClassic && project.IsForWindows && (isWhole || Uses(project, apps, look))));
        List<ProjectModel> lacking = [.. all.Where(project => project.IsForWindows && LacksTargeting(project, look))];
        // One that says it for itself takes no other file's word.
        List<ProjectModel> own = [.. lacking.Where(project => look.Read(project.Path) is { } file && ProjectEdits.PropertyIn(file, MSBuildNames.EnableWindowsTargeting) is not null)];
        List<ProjectModel> silent = [.. lacking.Except(own)];
        string? shared = silent.Count > 1 ? SharedProps(silent, look) : null;
        foreach (ProjectModel app in apps.Where(app => !stays.ContainsKey(app.Path)))
        {
            if (Reached(app, look).FirstOrDefault(library => library != app && choices.LeftOut.Contains(library.Path) && (shared is null ? lacking : own).Contains(library)) is { } held)
            {
                stays[app.Path] = StepWords.FormsHeldBy(held.Name);
            }
        }
        List<ProjectModel> served = [.. apps.Where(app => !stays.ContainsKey(app.Path) && !choices.LeftOut.Contains(app.Path))];
        if (served.Count == 0)
        {
            return new SolutionPlan([.. all.Where(project => apps.Contains(project) || choices.LeftOut.Contains(project.Path))
                .Select(project => stays.TryGetValue(project.Path, out Words? why) ? ProjectPlan.LeftWhole(project.Path, why) : new ProjectPlan(project.Path))]);
        }
        WindowsPlaces places = await (found = found is null or { IsCompletedSuccessfully: false, IsCompleted: true } ? placesOf([.. all.Select(project => project.Path)], cancel) : found).ConfigureAwait(false);
        string? workflow = await (goes ??= workflowOf()).ConfigureAwait(false);
        HashSet<string> versioned = new(PathNames.Comparer), reached = [.. served.SelectMany(app => Reached(app, look)).Select(project => project.Path)];
        List<ProjectPlan> plans = [];
        foreach (ProjectModel project in all)
        {
            bool isServed = served.Contains(project), isOther = !reached.Contains(project.Path);
            List<PlannedNote> notes = isOther ? [] : [.. places.Places.Where(each => PathNames.Same(each.Project, project.Path)).Select(each => each.Note with { IsWindowsOnly = true })];
            if (isServed)
            {
                notes.AddRange(await DatabasesAsync(project, look).ConfigureAwait(false));
            }
            if (!isOther)
            {
                notes.AddRange((await BackgroundWork.Run(() => WindowsNames.In(LocalDatabases.FilesOf(project), look.Read)).ConfigureAwait(false)).Select(note => note with { IsWindowsOnly = true }));
            }
            if (!isOther && places.Unread.Contains(project.Path, PathNames.Comparer))
            {
                notes.Add(new PlannedNote(project.Path, 0, StepWords.FormsNotLookedAt));
            }
            if (choices.LeftOut.Contains(project.Path) || look.Read(project.Path) is not { } text)
            {
                plans.Add(choices.LeftOut.Contains(project.Path) ? new ProjectPlan(project.Path) : ProjectPlan.LeftWhole(project.Path, StepWords.FormsUnread));
                continue;
            }
            List<PlannedChange> changes = [];
            List<PlannedWrite> beside = [];
            string after = text;
            if (isServed && !HasPackage(project, look))
            {
                (after, PlannedWrite? central) = Given(project, look, after, versioned);
                beside.AddRange(central is null ? [] : [central]);
                changes.Add(new PlannedChange(PackageChange, StepWords.FormsPackage(package: FormsPackage.Id, version: FormsPackage.Version), StepWords.FormsPackageWhy));
            }
            if (shared is not null && project == served[0])
            {
                string? had = look.Read(shared);
                (string? with, Words? problem) = had is null ? (NewProps, null) : ProjectEdits.WithProperty(had, shared, MSBuildNames.EnableWindowsTargeting, "true");
                if (with is null)
                {
                    notes.Add(new PlannedNote(shared, 0, problem!) { Breaks = true });
                }
                else
                {
                    beside.Add(new PlannedWrite(shared, had, with));
                    changes.Add(new PlannedChange(TargetingChange, StepWords.FormsTargetingShared(property: MSBuildNames.EnableWindowsTargeting, file: Path.GetFileName(shared)), StepWords.FormsTargetingWhy));
                }
            }
            if ((shared is null ? lacking : own).Contains(project) && ProjectEdits.WithProperty(after, project.Path, MSBuildNames.EnableWindowsTargeting, "true") is { Text: { } targeting })
            {
                after = targeting;
                changes.Add(new PlannedChange(TargetingChange, StepWords.FormsTargeting(MSBuildNames.EnableWindowsTargeting),
                    own.Contains(project) ? StepWords.FormsTargetingOwn(project.Name) : silent.Count > 1 ? StepWords.FormsTargetingEach : StepWords.FormsTargetingWhy));
            }
            if (workflow is not null && project == served[0])
            {
                bool takes = choices.Takes(project.Path, WorkflowChange, proposed: false);
                changes.Add(new PlannedChange(WorkflowChange, StepWords.FormsWorkflow, StepWords.FormsWorkflowWhy, Optional: true, Chosen: takes));
                beside.AddRange(takes ? [new PlannedWrite(workflow, null, FormsWorkflow.Text(workflow, project.Path, solution, DotnetsOf(project, look)))] : []);
            }
            if (stays.TryGetValue(project.Path, out Words? stay))
            {
                // It builds elsewhere with the rest of the solution, and runs on Windows.
                plans.Add(changes.Count == 0 ? ProjectPlan.LeftWhole(project.Path, stay) : new ProjectPlan(project.Path) { Changes = changes, Writes = [new PlannedWrite(project.Path, text, after)], Notes = [new PlannedNote(project.Path, 0, stay)] });
            }
            else if (isServed || changes.Count > 0 || notes.Count > 0)
            {
                plans.Add(new ProjectPlan(project.Path) { Changes = changes, Writes = [.. after == text ? (PlannedWrite[])[] : [new PlannedWrite(project.Path, text, after)], .. beside], Notes = notes });
            }
        }
        return new SolutionPlan(plans);
    }

    /// <summary>What the databases an app keeps without a server come to off Windows: where they lie, and each file it attaches that isn't there to go with it.</summary>
    private static async Task<IReadOnlyList<PlannedNote>> DatabasesAsync(ProjectModel project, SolutionLook look)
    {
        IEnumerable<string> held = PathNames.FilesUnder(project.Folder, folder => Path.GetFileName(folder) is not ("bin" or "obj")).SelectMany(each => each.Files).Select(file => Path.GetFileName(file));
        Lazy<HashSet<string>> names = new(() => held.ToHashSet(StringComparer.OrdinalIgnoreCase));
        return await BackgroundWork.Run(() => LocalDatabases.In(LocalDatabases.FilesOf(project), look.Read, name => names.Value.Contains(name))).ConfigureAwait(false) is not { } databases ? []
            : [new PlannedNote(databases.First.Path, databases.First.Line, StepWords.FormsDatabases) { IsTold = true },
                .. databases.Missing.Select(each => new PlannedNote(each.Path, each.Line, StepWords.FormsDatabaseMissing(each.File)))];
    }

    private const string PropsFile = "Directory.Build.props";

    /// <summary>A solution's own settings for all its projects, where it has none yet.</summary>
    private const string NewProps = $"""
        <Project>
          <PropertyGroup>
            <{MSBuildNames.EnableWindowsTargeting}>true</{MSBuildNames.EnableWindowsTargeting}>
          </PropertyGroup>
        </Project>

        """;

    /// <summary>The one file that says something for all of these projects: the Directory.Build.props each already takes, or a new one in the solution's folder where none does; null
    /// where they have no one place.</summary>
    private string? SharedProps(List<ProjectModel> projects, SolutionLook look)
    {
        string?[] taken = [.. projects.Select(project => PropsOf(project, look)).Distinct(PathNames.Comparer!)];
        return taken is [{ } one] ? one
            : taken is [null] && solution is not null && Path.GetDirectoryName(solution) is { } folder && projects.All(project => PathNames.IsUnder(project.Path, folder)) ? Path.Combine(folder, PropsFile) : null;
    }

    /// <summary>The Directory.Build.props a project takes, the nearest above it.</summary>
    private static string? PropsOf(ProjectModel project, SolutionLook look)
    {
        for (string? folder = project.Folder; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (Path.Combine(folder, PropsFile) is var props && look.Read(props) is not null)
            {
                return props;
            }
        }
        return null;
    }

    /// <summary>Whether a project uses one of these apps, or one is among what it is built with.</summary>
    private static bool Uses(ProjectModel project, List<ProjectModel> apps, SolutionLook look) => Reached(project, look).Any(apps.Contains);

    private static List<ProjectModel> Reached(ProjectModel project, SolutionLook look)
    {
        List<ProjectModel> reached = [];
        Reach(project, look, reached);
        return reached;
    }

    /// <summary>A project's libraries in the solution, each before what is built with it, then itself; of projects that reference each other, each once.</summary>
    private static void Reach(ProjectModel project, SolutionLook look, List<ProjectModel> reached, HashSet<string>? entered = null)
    {
        entered ??= new(reached.Select(each => each.Path), PathNames.Comparer);
        if (!entered.Add(project.Path))
        {
            return;
        }
        foreach (string reference in project.ProjectReferences)
        {
            if (look.All.FirstOrDefault(each => PathNames.Same(each.Path, reference)) is { } library)
            {
                Reach(library, look, reached, entered);
            }
        }
        reached.Add(project);
    }

    /// <summary>Why an app stays for Windows alone; null for one the package runs.</summary>
    private static Words? WhyNot(ProjectModel app, SolutionLook look) => WhyWindows(app, look) ?? (app.TargetFrameworks.Any(FormsPackage.Serves) ? null
        : app.TargetFrameworks.All(FrameworkNames.IsNetFramework) ? UpgradeFirst : StepWords.FormsServes(oldest: FormsPackage.Oldest, newest: FormsPackage.Newest, framework: app.TargetFrameworks.FirstOrDefault() ?? string.Empty));

    /// <summary>What moves an app of .NET Framework to where the package serves it.</summary>
    public static Words UpgradeFirst { get; } = StepWords.FormsUpgradeFirst(oldest: FormsPackage.Oldest, newest: FormsPackage.Newest, action: ActionTitles.UpgradeFramework);

    /// <summary>What of an app or of what it is built with is there on Windows alone, whatever its .NET: WPF, or a COM component that no build of dotnet's takes a reference to; null where
    /// nothing is.</summary>
    private static Words? WhyWindows(ProjectModel app, SolutionLook look)
    {
        List<ProjectModel> reached = Reached(app, look);
        return reached.FirstOrDefault(each => FrameworkNames.UsesWpf(each.DesktopReferences())) is { } wpf ? StepWords.FormsWithWpf(wpf.Name)
            : reached.Select(each => look.Read(each.Path) is { } text ? ModernProject.ComComponent(text) : null).OfType<string>().FirstOrDefault() is { } component ? ConversionWords.LeftCom(component) : null;
    }

    /// <summary>Whether an app has the package, or a library of the solution's that it is built with has it: as their files say, not as an earlier restore left it.</summary>
    private static bool HasPackage(ProjectModel app, SolutionLook look) => Reached(app, look).Any(each => each.NamesFormsPackage);

    /// <summary>The .NETs a machine needs to publish the app and run the solution's tests, in order.</summary>
    private static string[] DotnetsOf(ProjectModel app, SolutionLook look) =>
        [.. look.All.Where(project => project == app || project.IsTestProject).SelectMany(project => project.TargetFrameworks).Select(FrameworkNames.VersionOf).OfType<Version>().Distinct().Order().Select(version => version.ToString(2))];

    /// <summary>Whether a project for Windows says nothing of being built elsewhere, which dotnet asks of it before it reads a package. Off Windows its evaluation tells; on Windows
    /// that is alike either way, so its file and its Directory.Build.props are read.</summary>
    private static bool LacksTargeting(ProjectModel project, SolutionLook look) => !OperatingSystem.IsWindows() ? project.WindowsTargeting
        : !((string?[])[project.Path, PropsOf(project, look)]).Any(file => file is not null && look.Read(file) is { } text && string.Equals(ProjectEdits.PropertyIn(text, MSBuildNames.EnableWindowsTargeting), "true", StringComparison.OrdinalIgnoreCase));

    /// <summary>An app's text with the package, its version in the solution's Directory.Packages.props where that holds them, written once for all.</summary>
    private static (string Text, PlannedWrite? Central) Given(ProjectModel app, SolutionLook look, string text, HashSet<string> versioned)
    {
        bool isCentral = string.Equals(app.Property(CarriedProperties.ManagePackageVersionsCentrally), "true", StringComparison.OrdinalIgnoreCase);
        string? version = isCentral ? null : FormsPackage.Version;
        // One built for Windows' desktop beside other frameworks takes the package for that alone.
        string[] desktop = [.. app.TargetFrameworks.Where(framework => framework.Contains("-windows", StringComparison.OrdinalIgnoreCase))];
        string given = (desktop.Length < app.TargetFrameworks.Count ? ProjectEdits.WithFrameworkPackage(text, FormsPackage.Id, version, overriding: false, desktop).Text : ProjectEdits.WithPackage(text, FormsPackage.Id, version)) ?? text;
        if (!isCentral || app.Property(CarriedProperties.DirectoryPackagesPropsPath) is not { Length: > 0 } props || !versioned.Add(props) || look.Read(props) is not { } versions
            || CentralPackages.Pinned(versions, [(FormsPackage.Id, FormsPackage.Version)]) is var pinned && pinned == versions)
        {
            return (given, null);
        }
        return (given, new PlannedWrite(props, versions, pinned));
    }
}
