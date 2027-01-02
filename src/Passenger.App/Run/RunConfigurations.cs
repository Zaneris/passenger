using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A folder's run configurations: those its projects generate, each with the person's changes put over it, its runs
/// of several parts the team keeps (its solution's multi-project launch profiles, read from the files beside it, <see
/// cref="SolutionLaunch"/>, then the folder's <see cref="RunsFile"/>, the files their store), and the person's own (kept with
/// the folder's state, their paths relative to the folder there), in the order every list shows them
/// (<see cref="ListedConfiguration.Ordered"/>), and the one chosen in the toolbar, which Run, Debug and Profile launch. A
/// UI-thread object of its <see cref="ProjectSession"/>.</summary>
public sealed class RunConfigurations(string? folder, Func<WorkspaceModel?>? workspace = null)
{
    /// <summary>Where Edit Configurations is in the menus, as a message sends a person to a configuration.</summary>
    public static Words Place => MainMenu.PlaceOf("Run", ActionTitles.EditConfigurations);

    private List<RunConfiguration> own = [];

    /// <summary>What making the list keeps for the next batch of evaluations (<see cref="GenerationKept"/>).</summary>
    private readonly GenerationKept generation = new();

    /// <summary>The solution's projects by their place in it, taken once for each read of its file (<see cref="FirstListed"/>),
    /// by what it was read from: a batch of evaluations landing gives the solution anew, its projects as evaluated.</summary>
    private (string Solution, IReadOnlyList<Passenger.Host.Stamp> Read, Dictionary<string, int> Places)? listed;
    private StateDocument<RunConfigurationsState>? kept;

    /// <summary>Where the secret values of the configurations are kept apart from them, where they are kept in the folder's
    /// .passenger (<see cref="RunSecretsState"/>); null where they are kept whole.</summary>
    private StateDocument<RunSecretsState>? secrets;

    /// <summary>The person's changes to generated configurations by their names, paths full (<see cref="ConfigurationEdit"/>);
    /// those whose configuration is not made now are kept as they are.</summary>
    private Dictionary<string, JsonObject> edits = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The projects the list was last made from.</summary>
    private IReadOnlyList<ProjectModel> projects = [];

    /// <summary>Whether the one chosen was the person's choice (in the toolbar, Edit Configurations or the store), which
    /// stays chosen, rather than the first there was, which follows the projects as their evaluations land.</summary>
    private bool picked;
    private string? preferred;
    private List<string> commands = [];

    /// <summary>The command lines Run Anything ran in the folder, the latest first.</summary>
    public IReadOnlyList<string> RecentCommands => commands;

    /// <summary>A command line Run Anything ran, kept first to be offered again, the oldest past those kept let go of.</summary>
    public void Ran(string command)
    {
        UiThread.Check();
        commands.Remove(command);
        commands.Insert(0, command);
        if (commands.Count > RunConfigurationsState.RecentCommandsKept)
        {
            commands.RemoveRange(RunConfigurationsState.RecentCommandsKept, commands.Count - RunConfigurationsState.RecentCommandsKept);
        }
        Write();
    }

    /// <summary>A command line run before let go of, offered no more.</summary>
    public void Forget(string command)
    {
        UiThread.Check();
        if (commands.Remove(command))
        {
            Write();
        }
    }

    /// <summary>Every configuration, in the order each list of them shows (<see cref="ListedConfiguration.Ordered"/>).</summary>
    public IReadOnlyList<RunConfiguration> All { get; private set; } = [];

    /// <summary>The person's own, in their order.</summary>
    public IReadOnlyList<RunConfiguration> Own => own;

    /// <summary>The solution's multi-project launch profiles, the team's file's then the person's, as last read.</summary>
    public IReadOnlyList<RunConfiguration> Profiles { get; private set; } = [];

    /// <summary>The runs of several parts the folder's <see cref="RunsFile"/> holds, as last read.</summary>
    public IReadOnlyList<RunConfiguration> FileRuns { get; private set; } = [];

    /// <summary>Every run of several parts: the solution's launch profiles, the folder's file's, then the person's own.</summary>
    public IReadOnlyList<RunConfiguration> Several => [.. Profiles, .. FileRuns, .. own.Where(c => c.IsMultiple)];

    /// <summary>Why a file of the solution's launch profiles, or the folder's file of runs, could not be read as it was last,
    /// each; none when each read.</summary>
    public IReadOnlyList<Words> ProfileProblems { get; private set; } = [];

    /// <summary>The solution whose launch profiles are read beside it (a solution filter's own solution), or null with none open.</summary>
    public string? Solution => workspace?.Invoke()?.Solution?.Path;

    /// <summary>The configuration chosen in the toolbar.</summary>
    public RunConfiguration? Chosen { get; private set; }

    /// <summary>Single-file AppHosts discovered independently of MSBuild project evaluation.</summary>
    public IReadOnlyList<string> SingleFileAppHosts { get; private set; } = [];

    public void ConfigureAppHosts(IReadOnlyList<string> paths)
    {
        UiThread.Check();
        SingleFileAppHosts = paths;
        Configure(projects, picked ? preferred : null);
    }

    /// <summary>The folder's Node packages, whose scripts are configurations (<see cref="Web.NodeFiles"/>).</summary>
    public IReadOnlyList<NodePackage> Packages { get; private set; } = [];

    /// <summary>Takes the folder's Node packages as last read.</summary>
    public void ConfigurePackages(IReadOnlyList<NodePackage> packages)
    {
        UiThread.Check();
        Packages = packages;
        Configure(projects, picked ? preferred : null);
    }

    /// <summary>The list or the one chosen changed, for the toolbar's widget.</summary>
    public event EventHandler? Changed;

    /// <summary>Takes the folder's own, the changes to generated ones, the one chosen and Run Anything's command lines from
    /// the store, which keeps each change from now; the one chosen before stays chosen when the store names none.</summary>
    public void Keep(StateDocument<RunConfigurationsState> document, StateDocument<RunSecretsState>? apart, IReadOnlyList<ProjectModel> projects)
    {
        secrets = apart;
        RunConfigurationsState read = apart is null ? document.Value : apart.Value.Into(document.Value);
        own = [.. read.Configurations.Select(FromStore)];
        edits = new(read.Edits.Where(e => e.Value is JsonObject).Select(e => KeyValuePair.Create(e.Key, ConfigurationEdit.Mapped((JsonObject)e.Value!, Full))),
            StringComparer.OrdinalIgnoreCase);
        kept = document;
        commands = [.. read.RecentCommands];
        picked |= read.Selected is not null;
        preferred = read.Selected ?? preferred ?? Chosen?.Name;
        Configure(projects, preferred);
    }

    /// <summary>Makes the list again from the projects loaded now and the folder's own, the one the person chose kept while
    /// it is there.</summary>
    public void Configure(IReadOnlyList<ProjectModel> projects) => Configure(projects, picked ? preferred : null);

    /// <summary>Makes the list again as a batch of evaluations lands: from the launch files as last read, asking the disk
    /// nothing on the window's thread (<see cref="FileLook"/>), each file read for it then asked again apart and the list
    /// made again where any changed since; <paramref name="filesMoved"/>, where a file may have come, gone or changed with
    /// nothing saying which, every file any of the list was read from, however long ago.</summary>
    public void ConfigureAsKept(IReadOnlyList<ProjectModel> projects, bool filesMoved = false) =>
        Configure(projects, picked ? preferred : null, asKept: true, filesMoved);

    /// <summary>The configuration of the program the solution lists first, in its own order, a project's first where it makes
    /// several; null with no solution, or none of its projects making one. A batch landing asks this of the configurations
    /// made alone: the solution's places are taken once for each read of its file.</summary>
    private RunConfiguration? FirstListed(IReadOnlyList<RunConfiguration> generated)
    {
        if (workspace?.Invoke() is not { Solution: { } solution } read)
        {
            return null;
        }
        if (listed is not { } kept || !ReferenceEquals(kept.Read, read.ReadFrom) || !PathNames.Same(kept.Solution, solution.Path))
        {
            Dictionary<string, int> places = new(PathNames.Comparer);
            foreach (ProjectModel project in solution.Projects)
            {
                places.TryAdd(project.Path, places.Count);
            }
            kept = (solution.Path, read.ReadFrom, places);
            listed = kept;
        }
        RunConfiguration? first = null;
        int least = int.MaxValue;
        for (int i = 0; i < generated.Count; i++)
        {
            if (generated[i].Kind == RunKind.Project && kept.Places.TryGetValue(generated[i].Project, out int place) && place < least)
            {
                (first, least) = (generated[i], place);
            }
        }
        return first;
    }

    /// <summary>One of the person's own told why the launch profile it names cannot run here, where it can't: it runs its
    /// project itself, without it, as it always has; one naming another program than the profile's runs that, and needs no
    /// telling.</summary>
    public static RunConfiguration Told(RunConfiguration own, IReadOnlyList<ProjectModel> projects)
    {
        Words? why = own is { Kind: RunKind.Project, LaunchProfile.Length: > 0 } && projects.FirstOrDefault(p => PathNames.Same(p.Path, own.Project)) is { } project
            && LaunchProfile.Read(project).FirstOrDefault(p => p.Name == own.LaunchProfile) is { Unsupported: { } unsupported } profile
            && (own.Program.Length == 0 || own.Program == RunConfiguration.From(project, profile).Program) ? unsupported : null;
        return own.WithoutProfile?.English == why?.English ? own : own with { WithoutProfile = why };
    }

    /// <summary>Why a configuration cannot launch here among the projects loaded now, as the toolbar's menu greys it; null
    /// when it can.</summary>
    public Words? WhyNotHere(RunConfiguration configuration) => WhyNotHere(configuration, All);

    /// <summary><see cref="WhyNotHere(RunConfiguration)"/> of one among <paramref name="all"/>, whose names those it runs before
    /// and after itself are: as Edit Configurations has them.</summary>
    public Words? WhyNotHere(RunConfiguration configuration, IReadOnlyList<RunConfiguration> all) =>
        configuration.WhyNotHere(projects) ?? (configuration.HasSteps ? RunSteps.Of(configuration, all, projects).Problem : null);

    /// <summary>Why the configuration chosen cannot launch here (<see cref="WhyNotHere"/>), which Run greys with as its start
    /// refuses it, and Debug and Profile where the debugger's own refusal (<see cref="RunConfiguration.NotDebugged"/>) says
    /// nothing first; null with none chosen, or one that can.</summary>
    public Words? ChosenWhyNotHere => Chosen is { } chosen ? WhyNotHere(chosen) : null;

    /// <summary>Makes the list from the launch files as they stand, each parsed again only once its stamp moved; <paramref
    /// name="asKept"/>, as last read instead (<see cref="ConfigureAsKept"/>).</summary>
    private void Configure(IReadOnlyList<ProjectModel> projects, string? keep, bool asKept = false, bool filesMoved = false)
    {
        this.projects = projects;
        if (!asKept)
        {
            generation.Forget();
        }
        FileLook look = FileLook.Begin(asKept);
        IReadOnlyList<RunConfiguration> generated;
        using (look)
        {
            generated = [.. RunConfiguration.Generate(projects, workspace?.Invoke(), SingleFileAppHosts, Packages, generation).Select(Edited)];
            (Profiles, IReadOnlyList<Words> problems) = Solution is { } solution ? Read(solution, generated.Select(g => g.Name).Concat(own.Select(o => o.Name))) : ([], []);
            (FileRuns, Words? fileProblem) = folder is not null ? ReadRuns(folder, generated.Select(g => g.Name).Concat(Profiles.Select(p => p.Name)).Concat(own.Select(o => o.Name))) : ([], null);
            ProfileProblems = fileProblem is null ? problems : [.. problems, fileProblem];
            own = [.. own.Select(o => Told(o, projects))];
            All = ListedConfiguration.Ordered(generated, [.. Profiles, .. FileRuns], own, c => c);
        }
        // With none picked, an AppHost's before its services', then the first program the solution lists, as Visual Studio's.
        Chosen = All.FirstOrDefault(c => string.Equals(c.Name, keep, StringComparison.OrdinalIgnoreCase)) ?? All.FirstOrDefault(c => c.Aspire)
            ?? FirstListed(generated) ?? All.FirstOrDefault();
        generation.Read.Take(look);
        Changed?.Invoke(this, EventArgs.Empty);
        if (asKept)
        {
            IdeErrors.Observe(LookAgainAsync(filesMoved ? generation.Read.Copied() : look, generation.Forgotten));
        }
    }

    /// <summary>How many looks at the launch files are under way (<see cref="LookAgainAsync"/>).</summary>
    private int looking;

    /// <summary>What was kept (<see cref="GenerationKept.Forgotten"/>) as a look found a file of it changed; null for none.</summary>
    private int? moved;

    /// <summary>The launch files a list was made from asked again off the window's thread, and the list made again where any
    /// changed since, the one chosen kept while it is there. A list made meanwhile may have kept what those files made, so
    /// what a look found stands until the files are read anew; the looks a stream of batches begins make it again once.</summary>
    private async Task LookAgainAsync(FileLook look, int asOf)
    {
        looking++;
        try
        {
            if (await BackgroundWork.Run(look.Again) && asOf == generation.Forgotten)
            {
                moved = asOf;
            }
        }
        finally
        {
            looking--;
        }
        if (looking == 0 && moved == generation.Forgotten)
        {
            generation.Forget();
            Configure(projects, picked ? preferred : Chosen?.Name, asKept: true);
        }
    }

    /// <summary>A solution's launch profiles as configurations, each named as its file names it unless another configuration
    /// is (<paramref name="taken"/>), which its file's name for it stays; with the problems of files that do not read.</summary>
    private static (IReadOnlyList<RunConfiguration> Profiles, IReadOnlyList<Words> Problems) Read(string solution, IEnumerable<string> taken)
    {
        (IReadOnlyList<SolutionLaunchProfile> read, IReadOnlyList<Words> problems) = SolutionLaunch.Read(solution);
        return (Named(read.Select(OfProfile), taken), problems);
    }

    /// <summary>The folder's runs of several parts as configurations, each named as its file names it unless another
    /// configuration is (<paramref name="taken"/>), which its file's name for it stays; with why the file does not read.</summary>
    private static (IReadOnlyList<RunConfiguration> Runs, Words? Problem) ReadRuns(string folder, IEnumerable<string> taken)
    {
        (IReadOnlyList<RunsFileRun> read, Words? problem) = RunsFile.Read(folder, State.TeamFiles.Of(folder, RunsFile.FileName));
        return (Named(read.Select(OfRun), taken), problem);
    }

    /// <summary>Configurations read from a file, each named as the file names it unless another configuration is
    /// (<paramref name="taken"/>, read only where the file names any) or one read before it, which the file's name for it stays.</summary>
    private static IReadOnlyList<RunConfiguration> Named(IEnumerable<RunConfiguration> read, IEnumerable<string> taken)
    {
        HashSet<string>? names = null;
        List<RunConfiguration> named = [];
        foreach (RunConfiguration configuration in read)
        {
            names ??= new(taken, StringComparer.OrdinalIgnoreCase);
            string name = RunConfiguration.UniqueName(configuration.Name, names);
            names.Add(name);
            named.Add(configuration with { Name = name });
        }
        return named;
    }

    /// <summary>A run of the folder's file as the configuration that starts its parts.</summary>
    public static RunConfiguration OfRun(RunsFileRun run) => new()
    {
        Name = run.Name,
        Kind = RunKind.Projects,
        Starts = [.. run.Parts],
        Before = [.. run.Before],
        After = [.. run.After],
        Shared = true,
        RunRead = run,
    };

    /// <summary>A run of several parts as the folder's file is to hold it: under its file's name for it unless renamed since
    /// it was read (<paramref name="shown"/>, the name it was listed by then), and its place in the file where it was read
    /// from it.</summary>
    public static RunsFileRun ToRun(RunConfiguration configuration, string? shown) => new(
        configuration.RunRead is { } read && configuration.Name == shown ? read.Name : configuration.Name, [.. configuration.Starts])
    {
        Before = [.. configuration.Before],
        After = [.. configuration.After],
        Read = configuration.RunRead?.Read,
        Index = configuration.RunRead?.Index ?? -1,
    };

    /// <summary>The name a part goes by (<see cref="RunsFile.NameOf"/>), a script's or install's package by its own name.</summary>
    public string NameOf(RunPart part) => RunsFile.NameOf(part, manifest => Packages.FirstOrDefault(p => PathNames.Same(p.Manifest, manifest))?.Name);

    /// <summary>A part as an agent is told it: a .NET project by its file's name, its action and launch profile ("Api Start in
    /// https"), any other by its name and kind, then the wait it makes for the parts after it.</summary>
    public string Said(RunPart part)
    {
        string what = part.Kind == RunPartKind.Project
            ? $"{(part.Name.Length > 0 ? part.Name : Path.GetFileNameWithoutExtension(part.Project))} {part.Action?.ToString() ?? "(unknown action)"}{(part.LaunchProfile.Length > 0 ? $" in {part.LaunchProfile}" : string.Empty)}"
            : $"{NameOf(part)} ({RunPartsTable.KindWords(part.Kind).English}{(part.Action == ProjectLaunchAction.None ? ", None" : string.Empty)})";
        string ready = part.Ready switch
        {
            ReadyWhen.Exited => ", next once it ends with 0",
            ReadyWhen.Line => $", next once a line matches {part.ReadyText}",
            ReadyWhen.Listening => part.ReadyText.Length > 0 ? $", next once {part.ReadyText} listens" : ", next once its host has started",
            ReadyWhen.Healthy => ", next once its services are up",
            _ => string.Empty,
        };
        return part.Unread is { } unread ? $"{what}: {unread}" : what + ready;
    }

    /// <summary>A launch profile as the configuration that starts its projects.</summary>
    public static RunConfiguration OfProfile(SolutionLaunchProfile profile) => new()
    {
        Name = profile.Name,
        Kind = RunKind.Projects,
        LaunchProfile = profile.Name,
        Starts = [.. profile.Projects.Select(p => new RunPart(p.Project, p.Action, p.DebugTarget ?? string.Empty) { Launch = p })],
        Shared = profile.Shared,
        Launch = profile,
    };

    /// <summary>A multi-project configuration as its file is to hold it: under its file's name for it unless renamed since it
    /// was read (<paramref name="shown"/>, the name it was listed by then), each project with what its file held of it, and
    /// its place in the file it was read from where it stays in that file.</summary>
    public static SolutionLaunchProfile ToProfile(RunConfiguration configuration, string? shown) => new(
        configuration.Launch is { } read && configuration.Name == shown ? read.Name : configuration.Name,
        [.. configuration.Starts.Select(s => new SolutionLaunchProject(s.Project, s.Action, s.LaunchProfile.Length > 0 ? s.LaunchProfile : null)
        {
            Read = s.Launch?.Read,
            ActionWritten = s.Launch?.ActionWritten,
        })],
        configuration.Shared)
    {
        Read = configuration.Launch?.Read,
        Index = configuration.Launch is { } was && was.Shared == configuration.Shared ? was.Index : -1,
    };

    /// <summary>The configuration a run of several parts starts one of its .NET projects as: its launch profile's (the
    /// person's changes to it put over it), or for none named the first of the project's own that runs here, as dotnet run
    /// takes its first; null with why where there is none.</summary>
    public (RunConfiguration? Configuration, Words? WhyNot) ProjectOf(RunPart start)
    {
        string name = Path.GetFileNameWithoutExtension(start.Project);
        if (projects.FirstOrDefault(p => p.Exists && PathNames.Same(p.Path, start.Project)) is not { } project)
        {
            return (null, LaunchWords.PartProjectNotLoaded(name));
        }
        List<RunConfiguration> made = [.. All.Where(c => c is { Generated: true, Kind: RunKind.Project, GodotEditor: false } && PathNames.Same(c.Project, project.Path))];
        if (start.LaunchProfile.Length == 0)
        {
            return made.FirstOrDefault(c => c.Unsupported is null) is { } first ? (first, null)
                : (null, LaunchProfile.Runs(project) ? LaunchWords.NoProfileRunsHere(name) : LaunchWords.NotExecutableProject(name));
        }
        if (made.FirstOrDefault(c => c.LaunchProfile == start.LaunchProfile) is { } named)
        {
            return named.Unsupported is { } unsupported ? (null, LaunchWords.ProfileCannotRunHere(start.LaunchProfile, unsupported)) : (named, null);
        }
        LaunchProfile? profile = LaunchProfile.Read(project).FirstOrDefault(p => p.Name == start.LaunchProfile);
        if (profile is { Unsupported: null, RunsInContainer: false })
        {
            // A profile tied to a platform makes no configuration of its own (DeviceTargets.OwnProfiles), but runs as named.
            return (RunConfiguration.From(project, profile) with { Name = RunConfiguration.NameOf(project, profile.Name), Generated = true }, null);
        }
        return profile is not null
            ? (null, profile.RunsInContainer ? LaunchWords.ProfileRunsContainer(start.LaunchProfile) : LaunchWords.ProfileCannotRunHere(start.LaunchProfile, profile.Unsupported!))
            : (null, LaunchWords.NoProfileNamed(name, LaunchProfile.SettingsName(project.Path), start.LaunchProfile));
    }

    /// <summary>A generated configuration with the person's changes to it put over what its source makes.</summary>
    private RunConfiguration Edited(RunConfiguration generated) =>
        edits.TryGetValue(generated.Name, out JsonObject? edit) ? ConfigurationEdit.Over(generated, edit) : generated;

    /// <summary>Chooses a configuration by name, as the toolbar's menu does; false when there is none.</summary>
    public bool Select(string name)
    {
        if (All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } chosen)
        {
            return false;
        }
        Chosen = chosen;
        preferred = chosen.Name;
        picked = true;
        Changed?.Invoke(this, EventArgs.Empty);
        Write();
        return true;
    }

    /// <summary>The choice as it stands: the one chosen, and whether the person picked it.</summary>
    public RunChoice Held => new(Chosen?.Name, preferred, picked);

    /// <summary>Puts back a choice held before another was made for a launch that never began, as it stood, unless it
    /// stands so still.</summary>
    public void PutBack(RunChoice held)
    {
        UiThread.Check();
        if (Held == held)
        {
            return;
        }
        preferred = held.Preferred;
        picked = held.Picked;
        Chosen = All.FirstOrDefault(c => string.Equals(c.Name, held.Chosen, StringComparison.OrdinalIgnoreCase)) ?? Chosen;
        Changed?.Invoke(this, EventArgs.Empty);
        Write();
    }

    /// <summary>Takes the folder's own as Edit Configurations leaves them, and the one chosen there.</summary>
    public void Set(IReadOnlyList<RunConfiguration> mine, string? chosen, IReadOnlyList<ProjectModel> projects) => Set(mine, [], chosen, projects);

    /// <summary>Takes the folder's own and the generated ones as Edit Configurations leaves them, each generated one's
    /// changes from its <see cref="RunConfiguration.Source"/> kept as its edit (none when it has no source: as made), and the
    /// one chosen there.</summary>
    public void Set(IReadOnlyList<RunConfiguration> mine, IReadOnlyList<RunConfiguration> generated, string? chosen, IReadOnlyList<ProjectModel> projects)
    {
        UiThread.Check();
        // The person's own runs of several parts are written with the team's (SetOwnRuns).
        own = [.. mine.Where(c => !c.IsMultiple).Select(c => c with { Generated = false, Unsupported = null, Origin = null, Source = null }), .. own.Where(c => c.IsMultiple)];
        foreach (RunConfiguration each in generated)
        {
            Change(each.Name, each.Source is { } source ? ConfigurationEdit.Between(source, each) : null);
        }
        picked |= chosen is not null;
        preferred = chosen ?? preferred ?? Chosen?.Name;
        Configure(projects, preferred);
        Write();
    }

    /// <summary>Takes the person's own runs of several parts, those neither Visual Studio's <c>.slnLaunch.user</c> nor the
    /// folder's file keeps, as Edit Configurations writes the runs; kept with the folder's state.</summary>
    public void SetOwnRuns(IReadOnlyList<RunConfiguration> runs)
    {
        UiThread.Check();
        own = [.. own.Where(c => !c.IsMultiple), .. runs.Select(c => c with { Generated = false, Unsupported = null, Origin = null, Source = null, Launch = null, RunRead = null, Shared = false })];
        Configure(projects, picked ? preferred : null);
        Write();
    }

    /// <summary>Turns a configuration's Collect logs and traces on or off, kept as Edit Configurations keeps its box (a
    /// generated one's as its change, the folder's own in place), the choice of configuration left as it was; false where
    /// none has the name.</summary>
    public bool Collect(string name, bool on) => Alter(name, found => found.Telemetry == on ? null : found with { Telemetry = on });

    /// <summary>Has a configuration's program run in a tab of the Terminal window or the Run and Debug windows' consoles, kept
    /// as Edit Configurations keeps its Use external console, the choice of configuration left as it was; false where none
    /// has the name.</summary>
    public bool UseConsole(string name, ConsoleKind console) => Alter(name, found => found.Console == console ? null : found with { Console = console });

    /// <summary>A configuration changed as Edit Configurations keeps a change (a generated one's as its change, the folder's
    /// own in place), the choice of configuration left as it was: <paramref name="change"/> gives it changed, or null where
    /// it stands so already; false where none has the name.</summary>
    private bool Alter(string name, Func<RunConfiguration, RunConfiguration?> change)
    {
        UiThread.Check();
        if (All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } found)
        {
            return false;
        }
        if (change(found) is { } made)
        {
            // A generated one changed for the first time has no source yet: what it is now is what its project makes.
            RunConfiguration changed = made with { Source = found.Generated ? found.Source ?? found : null };
            Set(found.Generated ? own : [.. own.Select(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase) ? changed : c)],
                found.Generated ? [changed] : [], null, projects);
        }
        return true;
    }

    /// <summary>The person's changes to a generated configuration as kept now (a copy), or null for none.</summary>
    public JsonObject? EditOf(string name) => edits.TryGetValue(name, out JsonObject? edit) ? (JsonObject)edit.DeepClone() : null;

    /// <summary>Puts a generated configuration's changes as they were, as Undo of writing them to a launch profile does.</summary>
    public void SetEdit(string name, JsonObject? edit)
    {
        UiThread.Check();
        Change(name, edit is null ? null : (JsonObject)edit.DeepClone());
        Configure(projects);
        Write();
    }

    /// <summary>A generated configuration made again from its source as the disk has it now (a launch profile just written),
    /// with what of <paramref name="edited"/> still differs from it kept as its change; null when it is no longer made.</summary>
    public RunConfiguration? Rebase(string name, RunConfiguration edited)
    {
        UiThread.Check();
        Configure(projects);
        if (All.FirstOrDefault(c => c.Generated && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } made)
        {
            return null;
        }
        Change(name, ConfigurationEdit.Between(made.Source ?? made, edited));
        Configure(projects);
        Write();
        return All.FirstOrDefault(c => c.Generated && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>One of the folder's own given way to the configuration a launch profile just written for it makes (Save as
    /// Launch Profile): the own one gone, what of it the profile does not hold kept as the generated one's change, and the
    /// toolbar's choice of it the generated one's; null, the own one kept, when the profile makes none.</summary>
    public RunConfiguration? Share(string name, string project, string profile)
    {
        UiThread.Check();
        if (own.FindIndex(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not (>= 0 and var at))
        {
            return null;
        }
        RunConfiguration mine = own[at];
        own.RemoveAt(at);
        Configure(projects);
        if (All.FirstOrDefault(c => c.Generated && c.Kind == RunKind.Project && c.LaunchProfile == profile && PathNames.Same(c.Project, project)) is not { } made)
        {
            own.Insert(at, mine);
            Configure(projects);
            return null;
        }
        Change(made.Name, ConfigurationEdit.Between(made.Source ?? made, mine with { Name = made.Name }));
        if (string.Equals(preferred, name, StringComparison.OrdinalIgnoreCase))
        {
            preferred = made.Name;
        }
        Configure(projects, picked ? preferred : null);
        Write();
        return All.FirstOrDefault(c => c.Generated && string.Equals(c.Name, made.Name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Undo of <see cref="Share"/>: the folder's own back in its place, the generated one's change as it was before,
    /// and the own one chosen again if it was.</summary>
    public void Unshare(RunConfiguration mine, int at, string generated, JsonObject? edit, bool chosen)
    {
        UiThread.Check();
        own.Insert(Math.Clamp(at, 0, own.Count), mine);
        Change(generated, edit is null ? null : (JsonObject)edit.DeepClone());
        if (chosen)
        {
            preferred = mine.Name;
            picked = true;
        }
        Configure(projects, picked ? preferred : null);
        Write();
    }

    private void Change(string name, JsonObject? edit)
    {
        if (edit is null)
        {
            edits.Remove(name);
        }
        else
        {
            edits[name] = edit;
        }
    }

    private void Write()
    {
        RunConfigurationsState state = new()
        {
            Configurations = [.. own.Select(ForStore)],
            Edits = new(edits.Select(e => KeyValuePair.Create(e.Key, (JsonNode?)ConfigurationEdit.Mapped(e.Value, Relative))), StringComparer.OrdinalIgnoreCase),
            Selected = preferred ?? Chosen?.Name,
            RecentCommands = [.. commands],
        };
        if (secrets is null)
        {
            kept?.Set(state);
            return;
        }
        (RunConfigurationsState shared, RunSecretsState apart) = RunSecretsState.Split(state);
        kept?.Set(shared);
        secrets.Set(apart);
    }

    /// <summary>A configuration as the store keeps it: its project and every file it names relative to the folder
    /// (<see cref="WithPaths"/>), so a hand edit reads plainly.</summary>
    private RunConfiguration ForStore(RunConfiguration configuration) => folder is null ? configuration : WithPaths(configuration, Relative);

    private RunConfiguration FromStore(RunConfiguration configuration) => folder is null ? configuration : WithPaths(configuration, Full);

    /// <summary>A configuration with each path it names mapped: its project, a script, compose files, env files, a Dockerfile, a
    /// context, the projects chosen for services and those of its parts.</summary>
    private static RunConfiguration WithPaths(RunConfiguration configuration, Func<string, string> path) => configuration with
    {
        Project = path(configuration.Project),
        ScriptFile = path(configuration.ScriptFile),
        LinkedAppHosts = [.. configuration.LinkedAppHosts.Select(path)],
        ComposeFiles = [.. configuration.ComposeFiles.Select(path)],
        EnvFiles = [.. configuration.EnvFiles.Select(path)],
        Dockerfile = path(configuration.Dockerfile),
        Context = path(configuration.Context),
        ServiceProjects = configuration.ServiceProjects.ToDictionary(p => p.Key, p => path(p.Value)),
        Starts = [.. configuration.Starts.Select(s => s with { Project = path(s.Project), Folder = path(s.Folder), ComposeFiles = [.. s.ComposeFiles.Select(path)] })],
    };

    /// <summary>Has the person's own configurations, and their changes to generated ones, name the files and folders moved
    /// where they are now, a working folder and a Godot game's starting scene too, the one of the name <paramref name="only"/> alone where given: the names of
    /// those that changed, for the command that moved them to take back.</summary>
    public IReadOnlyList<string> Follow(IReadOnlyList<(string From, string To)> moves, string? only = null)
    {
        UiThread.Check();
        List<string> followed = [];
        List<RunConfiguration> now = [.. own.Select(c => Asked(c.Name) ? Followed(c) : c)];
        foreach ((string name, JsonObject edit) in edits.Where(e => Asked(e.Key)).ToList())
        {
            JsonObject mapped = ConfigurationEdit.Mapped(edit, Now);
            RunConfiguration? made = All.FirstOrDefault(c => c.Generated && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            string? at = made is null ? null : WorksFrom(made);
            ConfigurationEdit.MapWorkingFolder(mapped, typed => WorkingFolder(typed, at));
            ConfigurationEdit.MapScene(mapped, scene => made is null ? scene : Scene(scene, made.Project));
            if (!JsonNode.DeepEquals(edit, mapped))
            {
                edits[name] = mapped;
                followed.Add(name);
            }
        }
        if (followed.Count > 0)
        {
            own = now;
            Configure(projects, picked ? preferred : null);
            Write();
        }
        return followed;

        bool Asked(string name) => only is null || string.Equals(name, only, StringComparison.OrdinalIgnoreCase);

        string Now(string path) => path.Length == 0 ? path : PathNames.AfterMoves(path, moves);

        RunConfiguration Followed(RunConfiguration was)
        {
            RunConfiguration after = WithPaths(was, Now) with
            {
                WorkingDirectory = WorkingFolder(was.WorkingDirectory, WorksFrom(was)),
                GodotScene = was.GodotScene is { } starts ? Scene(starts, was.Project) : null,
            };
            if (ConfigurationEdit.Same(was, after))
            {
                return was;
            }
            followed.Add(was.Name);
            return after;
        }

        // A scene by its res:// path in the game of the project, which may have moved with it.
        string Scene(string starts, string project) => GameOf(project) is { } game && GodotResPaths.FileOf(game, starts) is { } file && GodotResPaths.Of(Now(game), Now(file)) is { } res ? res : starts;

        // A game of GDScript alone is no project of the folder's: its project.godot stands for it.
        string? GameOf(string project) => Path.GetFileName(project) == GodotProject.FileName ? Path.GetDirectoryName(project)
            : projects.FirstOrDefault(p => PathNames.Same(p.Path, project) || PathNames.Same(p.Path, Now(project)))?.NamedGodotFolder;

        // As it was typed where that still names it: from a folder that moved with it, or neither did. One with a variable stays.
        string WorkingFolder(string typed, string? from)
        {
            if (from is null || typed.Length == 0 || typed.AsSpan().ContainsAny('$', '%'))
            {
                return typed;
            }
            string there = Now(Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed, from)));
            string fromNow = Now(from);
            return PathNames.Same(Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed, fromNow)), there) ? typed
                : Path.IsPathRooted(typed) ? there : PathNames.Slashed(Path.GetRelativePath(fromNow, there));
        }
    }

    /// <summary>The folder a configuration's working folder is typed from: its project's, or the open folder for a shell
    /// command; null where it names none.</summary>
    private string? WorksFrom(RunConfiguration configuration) => configuration.IsShell ? folder
        : configuration.Project.Length == 0 ? null
        : configuration.UnityEditor || configuration.UnityPlayer || configuration.WebSite ? configuration.Project
        : Path.GetDirectoryName(configuration.Project);

    private string Relative(string path) => folder is not null && path.Length > 0 && PathNames.Relative(path, folder) is { } relative ? relative : path;

    private string Full(string path) => folder is null || path.Length == 0 ? path : FoundPaths.Canonical(Path.Combine(folder, path));
}

/// <summary>The run configuration chosen at a moment (<see cref="RunConfigurations.Held"/>): its name, the name kept as the
/// person's, and whether they picked it.</summary>
public sealed record RunChoice(string? Chosen, string? Preferred, bool Picked);
