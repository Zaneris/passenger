using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A window's projects as MSBuild evaluates them, in the project host (<see cref="ProjectHosts"/>): the
/// folder's cache of its last evaluations first (<see cref="ProjectModelCache"/>, kept by a window that keeps state,
/// read off the UI thread), then each project whose inputs changed since, or that was never evaluated, evaluated again,
/// the active file's first, each landing on the UI thread as it comes (<see cref="Changed"/>), as background work. One
/// round of checks and evaluations runs at a time; one asked for meanwhile follows it, and finds by the stamps whatever
/// changed while the first ran. A UI-thread object.</summary>
public sealed class ProjectModels
{
    internal ProjectChecks Checks { get; } = new(Stamps.Holds);

    private readonly Dictionary<string, EvaluatedProject> known = new(StringComparer.Ordinal);

    /// <summary>The central versions the last evaluation taken in was given (<see cref="Sharing"/>).</summary>
    private IReadOnlyList<CentralVersion> central = [];
    private readonly ConcurrentQueue<(int Generation, string? Given, EvaluatedProject Project)> landed = new();

    /// <summary>What each evaluation known was given, as a key (<see cref="GivenOf"/>): one given otherwise than a round
    /// gives its project stands for nothing in it, nor is it kept.</summary>
    private readonly Dictionary<string, string?> under = new(StringComparer.Ordinal);
    private StateDocument<ProjectModelCache>? kept;
    private string? folder;
    private string? sdk;

    /// <summary>What the last round gave each project, as a key (<see cref="GivenOf"/>): what the folder keeps is what was
    /// given it.</summary>
    private Dictionary<string, string> asked = new(StringComparer.Ordinal);

    /// <summary>Bumped as a folder is taken up or let go, so what lands for the one before is dropped.</summary>
    private int generation;

    /// <summary>The generation a round is running for, or -1 with none running.</summary>
    private int running = -1;

    /// <summary>The workspace and active file to follow once the round running ends.</summary>
    private (WorkspaceModel Workspace, string? Active)? wanted;

    /// <summary>The cache's read under way, which the first round waits for, so it evaluates only what changed since.</summary>
    private Task reading = Task.CompletedTask;

    /// <summary>Whether the evaluations known were begun ahead of the window and are not yet in the folder's cache, which
    /// the first round keeps whether or not it evaluates anything.</summary>
    private bool unkept;

    /// <summary>Ends the folder's round in the host as the folder is let go, so the next folder's work need not wait.</summary>
    private CancellationTokenSource ending = new();

    /// <summary>Whether evaluations wait to land (<see cref="Land"/>), posted to the window's thread.</summary>
    private int posting;

    /// <summary>Whether evaluations wait to be taken in on the window's thread: a test's way to what goes before them.</summary>
    public bool Landing => Volatile.Read(ref posting) == 1;

    /// <summary>A project whose next evaluation waits for a task, as a slow MSBuild keeps it (<see cref="HoldEvaluation"/>).</summary>
    private (string Project, Task Until, TaskCompletionSource Reached)? held;

    /// <summary>What the next round's end waits for once the host has answered it (<see cref="HoldRoundEnd"/>).</summary>
    private (Task Until, TaskCompletionSource Answered)? heldEnd;

    /// <summary>Projects evaluated (or evaluated again) landed, by path; raised on the UI thread, a batch at a time.</summary>
    public event EventHandler<IReadOnlyCollection<string>>? Changed;

    /// <summary>How many projects the host has evaluated for this window, each counted once it is complete: a folder that
    /// opens on its cache with nothing changed evaluates none.</summary>
    public int Evaluations { get; private set; }

    /// <summary>How many rounds have begun, each reading again what every project's evaluation read (its files and the
    /// folders its wildcards walked) to find those to evaluate.</summary>
    public int Rounds { get; private set; }

    /// <summary>Why the host could not evaluate the folder's projects, the last time it was asked; null when it could.</summary>
    public Words? Problem { get; private set; }

    /// <summary>Why the host loaded no .NET SDK for the folder, the last time it was asked; null while it loads one.</summary>
    public MissingSdk? MissingSdk { get; private set; }

    /// <summary>The version of the SDK the host loaded for the folder, once it has; null before, or with none.</summary>
    public string? SdkVersion { get; private set; }

    /// <summary>What the global.json that chose that SDK asks of it, read as the host was found; null with none.</summary>
    public GlobalJsonSdk? SdkAsked { get; private set; }

    /// <summary>The global.json over the folder as the last round began, whose sdk paths a bootstrapper may install the SDK
    /// in, read whether a host was found or not; null with none.</summary>
    private GlobalJsonSdk? globalJson;

    /// <summary>The folder came to have no .NET SDK to load, build and run its projects, or has one again
    /// (<see cref="MissingSdk"/>).</summary>
    public event EventHandler? SdkChanged;

    /// <summary>Whether every project of the workspace last followed has its complete evaluation in.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>Whether a workspace was given to follow since the folder was taken up: until then no round has begun, so
    /// <see cref="Idle"/> says nothing of its evaluations.</summary>
    public bool Followed { get; private set; }

    private TaskCompletionSource idle = Done();

    /// <summary>Done while no round runs: what an agent's Open waits for before it says what the projects are.</summary>
    public Task Idle => idle.Task;

    /// <summary>The holds on folders about to go or move (<see cref="HoldOff"/>).</summary>
    private readonly List<FoldersHeld> heldOff = [];

    /// <summary>Holds off the rounds that would look at a project reaching a folder about to go or move
    /// (<see cref="FolderBuilds.Reaches"/>: one under it, or whose evaluation read a file or walked a folder under it) until
    /// disposed, the workspace followed meanwhile evaluated once it is, and is done (<c>Evaluated</c>) once no round runs:
    /// a round reads what each project's evaluation read, and evaluates in the host, and on Windows a folder with a file or
    /// folder under it open does not move.</summary>
    public (IDisposable Held, Task Evaluated) HoldOff(IReadOnlyList<string> going)
    {
        UiThread.Check();
        FoldersHeld held = new(this, going);
        heldOff.Add(held);
        return (held, idle.Task);
    }

    /// <summary>Whether a hold reaches a project of a workspace, as last evaluated.</summary>
    private bool HeldBack(WorkspaceModel workspace) =>
        heldOff.Count > 0 && workspace.Projects.Any(p => heldOff.Any(h => h.Reaches(p.Path, known.GetValueOrDefault(p.Path))));

    private sealed class FoldersHeld(ProjectModels models, IReadOnlyList<string> going) : IDisposable
    {
        /// <summary>Whether a project, as last <paramref name="evaluated"/>, reaches a folder it holds.</summary>
        public bool Reaches(string project, EvaluatedProject? evaluated) =>
            going.Any(folder => FolderBuilds.Reaches(project, evaluated is null ? null : evaluated.Inputs.Concat(evaluated.Folders), folder));

        public void Dispose()
        {
            if (models.heldOff.Remove(this) && models.running != models.generation && models.reading.IsCompleted)
            {
                models.Next();
            }
        }
    }

    /// <summary>The next round that evaluates a project waits until <paramref name="until"/> has ended before it asks the
    /// host, as a slow evaluation keeps the project unread meanwhile: done once that round is waiting.</summary>
    public Task HoldEvaluation(string project, Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        held = (project, until, reached);
        return reached.Task;
    }

    /// <summary>The next round asked of the host ends only once <paramref name="until"/> has, its evaluations waiting to land
    /// meanwhile: done once the host has answered. As <paramref name="until"/> is completed off the window's thread the end is
    /// queued on it, for a test of what goes before it.</summary>
    public Task HoldRoundEnd(Task until)
    {
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        heldEnd = (until, answered);
        return answered.Task;
    }

    private static TaskCompletionSource Done()
    {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    /// <summary>Takes up a folder, with the store's cache of its evaluations when the window keeps one, or the evaluations
    /// begun <paramref name="ahead"/> of the window (kept in that cache by the first round), either landing as
    /// <see cref="Changed"/> once there; the first round waits for them, so it evaluates only what changed since.</summary>
    public void Open(string opened, StateDocument<ProjectModelCache>? cache, Task<ProjectModelCache>? ahead = null)
    {
        UiThread.Check();
        Close();
        folder = opened;
        kept = cache;
        unkept = ahead is not null && cache is not null;
        if ((ahead ?? cache?.ValueAsync()) is { } evaluations)
        {
            idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            reading = TakeCacheAsync(generation, evaluations);
        }
    }

    private async Task TakeCacheAsync(int mine, Task<ProjectModelCache> evaluations)
    {
        ProjectModelCache value = await evaluations;
        if (unkept && kept is { } cache)
        {
            // Begun ahead, they go into the cache, whose file of megabytes a change is merged over: read off the window's thread.
            await cache.ValueAsync();
        }
        if (mine != generation)
        {
            return;
        }
        // Evaluations given otherwise than the first round gives their projects are shown until it evaluates them again.
        sdk = value.Sdk;
        weighed = null;
        foreach ((string path, EvaluatedProject project) in value.Projects)
        {
            known[path] = Sharing(project);
            under[path] = value.Given.GetValueOrDefault(path);
            unkeptSince.Add(path);
        }
        if (value.Projects.Count > 0)
        {
            Changed?.Invoke(this, [.. value.Projects.Keys]);
        }
        if (running != generation)
        {
            Next();
        }
    }

    /// <summary>Has every project evaluated again at the next round, as another SDK's MSBuild would: what the SDK resolves
    /// changed under it (a workload installed).</summary>
    public void EvaluateAll()
    {
        UiThread.Check();
        sdk = null;
    }

    /// <summary>Has these projects evaluated again at the next round, however what they read stands: what they look for came
    /// where no project's files are (a packages folder's). What is shown of each stands until then.</summary>
    public void EvaluateAgain(IEnumerable<string> projects)
    {
        UiThread.Check();
        weighed = null;
        foreach (string path in projects)
        {
            under.Remove(path);
        }
    }

    /// <summary>Lets the folder go: what is still being evaluated for it is dropped as it lands.</summary>
    public void Close()
    {
        UiThread.Check();
        ending.Cancel();
        ending = new CancellationTokenSource();
        reading = Task.CompletedTask;
        generation++;
        running = -1;
        wanted = null;
        idle.TrySetResult();
        folder = null;
        kept = null;
        unkept = false;
        sdk = null;
        globalJson = null;
        asked = new(StringComparer.Ordinal);
        known.Clear();
        under.Clear();
        weighed = null;
        unkeptSince.Clear();
        lastKept = null;
        made.Clear();
        Problem = null;
        MissingSdk = null;
        SdkVersion = null;
        SdkAsked = null;
        IsComplete = false;
        Followed = false;
    }

    /// <summary>The models made of the evaluations known, each made once (its references are each a path made canonical).</summary>
    private readonly Dictionary<string, ProjectModel> made = new(StringComparer.Ordinal);

    /// <summary>The code a project's builds at design time made, as last known, which its model holds beside what its
    /// evaluation names (<see cref="ProjectModel.Made"/>): the same list while it stands.</summary>
    public Func<string, IReadOnlyList<EvaluatedItem>> MadeBy { get; set; } = _ => [];

    /// <summary>The target framework chosen for a project, by its path (<see cref="ProjectModel.ChosenFramework"/>).</summary>
    public Func<string, string?> ChosenFrameworkOf { get; set; } = _ => null;

    /// <summary>A project as last evaluated, with the code its builds made and the framework chosen for it, or as given while
    /// it never has been.</summary>
    public ProjectModel Apply(ProjectModel project)
    {
        if (!known.TryGetValue(project.Path, out EvaluatedProject? evaluated))
        {
            return project;
        }
        IReadOnlyList<EvaluatedItem> built = MadeBy(project.Path);
        string? framework = ChosenFrameworkOf(project.Path);
        if (!made.TryGetValue(project.Path, out ProjectModel? model) || !ReferenceEquals(model.Evaluated, evaluated) || model.ChosenFramework != framework
            || (!ReferenceEquals(model.Made, built) && !model.Made.SequenceEqual(built)))
        {
            made[project.Path] = model = ProjectModel.From(project.Path, evaluated, project.FeatureFiles) with { Made = built, ChosenFramework = framework, Apart = project.Apart };
        }
        else if (model.Apart != project.Apart)
        {
            made[project.Path] = model = model with { Apart = project.Apart };
        }
        return model;
    }

    /// <summary>A workspace as just read, its projects of one name told apart, each as last evaluated.</summary>
    public WorkspaceModel Apply(WorkspaceModel workspace) => workspace.ToldApart().WithProjects(Apply);

    /// <summary>The workspace with a batch of evaluations taken in: the projects it <paramref name="changed"/> as
    /// <see cref="Apply(ProjectModel)"/> makes them, the rest as they stand, so a landing reads its own projects alone.</summary>
    public WorkspaceModel Apply(WorkspaceModel workspace, IReadOnlyCollection<string> changed) => workspace.WithProjects(p => changed.Contains(p.Path) ? Apply(p) : p);

    /// <summary>Files or folders come: the evaluation that failed of a project at or under one, and the model made of it
    /// (shown missing when its file was), are let go once its file stands there, so the project is taken as it is there
    /// and evaluated again rather than kept as missing.</summary>
    public void Came(IReadOnlyCollection<string> paths)
    {
        UiThread.Check();
        if (paths.Count == 0)
        {
            return;
        }
        foreach (string path in known.Where(k => k.Value.Problem is not null && paths.Any(p => PathNames.Within(k.Key, p)) && File.Exists(k.Key)).Select(k => k.Key).ToList())
        {
            known.Remove(path);
            under.Remove(path);
            weighed = null;
            unkeptSince.Add(path);
            made.Remove(path);
        }
    }

    /// <summary>Whether a file under the folder that an evaluation known read was written since, <paramref name="within"/>
    /// ago at most (by an agent's own file tool, or saved, before the folder's watcher may have heard), or an import (a .props
    /// or .targets) came in a folder an evaluation's wildcards walked, which a project may import once it is there: its
    /// project is to be evaluated again. Looked at off the window's thread.</summary>
    public Task<bool> ReadWrittenNowAsync(TimeSpan within)
    {
        UiThread.Check();
        if (folder is not { } under)
        {
            return Task.FromResult(false);
        }
        List<Stamp> read = [.. known.Values.SelectMany(e => e.Inputs).Where(i => !i.Folder && !i.Presence && PathNames.IsUnder(i.Path, under)).Distinct()];
        List<Stamp> walked = [.. known.Values.SelectMany(e => e.Folders).Where(f => PathNames.Within(f.Path, under)).Distinct()];
        DateTime since = DateTime.UtcNow - within;
        return read.Count == 0 && walked.Count == 0 ? Task.FromResult(false)
            : BackgroundWork.Run(() => read.Any(i => Written(i, since)) || walked.Any(f => Written(f, since) && ImportCame(f.Path, since)));
    }

    /// <summary>Whether any of these files, stamped as they were read (a solution), was written since, <paramref name="within"/>
    /// ago at most, and stands otherwise now. Looked at off the window's thread.</summary>
    public static Task<bool> WrittenNowAsync(IReadOnlyList<Stamp> read, TimeSpan within)
    {
        DateTime since = DateTime.UtcNow - within;
        return read.Count == 0 ? Task.FromResult(false) : BackgroundWork.Run(() => read.Any(i => Written(i, since)));
    }

    /// <summary>Whether what was stamped was written since and stands otherwise now, its time looked at first, as it costs
    /// less than a folder's names.</summary>
    private static bool Written(Stamp stamp, DateTime since) => WrittenSince(stamp.Path, since) && !Stamps.Holds(stamp);

    private static readonly string[] Imports = [".props", ".targets"];

    /// <summary>Whether a .props or .targets file in a folder was written since.</summary>
    private static bool ImportCame(string folder, DateTime since)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles().Any(f => PathNames.HasExtension(f.Name, Imports) && f.LastWriteTimeUtc >= since);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool WrittenSince(string path, DateTime since)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path) >= since;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether an evaluation known read one of these files: a project's own, or one it imports.</summary>
    public bool Read(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0)
        {
            return false;
        }
        HashSet<string> asked = new(paths, PathNames.Comparer);
        return known.Values.Any(e => e.Inputs.Any(i => asked.Contains(i.Path)));
    }

    /// <summary>Whether, while the folder has no SDK, one of these files is a global.json, which may now ask for one installed.</summary>
    public bool SdkMayCome(IEnumerable<string> paths) =>
        MissingSdk is not null && paths.Any(p => Path.GetFileName(p).Equals("global.json", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether one of these files lies where a build's bootstrapper installs the SDK the folder's global.json asks
    /// for: a folder its sdk paths name before the running dotnet's own, as last read, or a folder below the global.json's
    /// holding one, which a watcher may name for what came in it; but the one whose SDK the folder took, once every
    /// project loaded with it, so one taken half written is heard until whole.</summary>
    public bool SdkPlaceChanged(IEnumerable<string> paths)
    {
        bool loaded = MissingSdk is null && Problem is null && !known.Values.Any(e => e.Problem is not null);
        (string Place, string Above)[] places = [.. SdkPlaces().Where(p => !loaded || sdk is null || !PathNames.Within(PathNames.Canonical(sdk), p.Place))];
        return paths.Any(p => places.Any(place => PathNames.Within(p, place.Place) || (PathNames.Within(place.Place, p) && PathNames.IsUnder(p, place.Above))));
    }

    /// <summary>The folders the folder's global.json's sdk paths name besides the running dotnet's own, as the last round
    /// read them, each with the global.json's folder; canonical.</summary>
    private IEnumerable<(string Place, string Above)> SdkPlaces() => globalJson is { Paths: { } named } asked
        ? named.Where(p => p != GlobalJsonSdk.HostPath && asked.Asks(p)).Select(p => (PathNames.Canonical(asked.Place(p)), PathNames.Canonical(Path.GetDirectoryName(asked.Path)!)))
        : [];

    /// <summary>Checks each project of a workspace against what its evaluation read, off the UI thread, and has those that
    /// changed or were never evaluated evaluated, the one holding <paramref name="active"/> first; the host is asked its SDK
    /// for the folder in any case, and a change of it has every project evaluated again.</summary>
    public void Follow(WorkspaceModel workspace, string? active)
    {
        UiThread.Check();
        if (folder is null)
        {
            return;
        }
        wanted = (workspace, active);
        Followed = true;
        IsComplete = workspace.Projects.Where(p => p.Exists).All(p => known.TryGetValue(p.Path, out EvaluatedProject? e) && e.Complete);
        // Until the cache is read, which follows what is wanted then.
        if (running != generation && reading.IsCompleted)
        {
            Next();
        }
    }

    private void Next()
    {
        // Held back, what is wanted stays wanted until let go.
        if (wanted is not { } next || folder is null || HeldBack(next.Workspace))
        {
            running = -1;
            idle.TrySetResult();
            return;
        }
        wanted = null;
        if (idle.Task.IsCompleted)
        {
            idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        running = generation;
        Rounds++;
        if (weighed is not { } round || !ReferenceEquals(round.Workspace, next.Workspace) || round.Active != next.Active)
        {
            weighed = round = Weigh(next.Workspace, next.Active);
        }
        asked = round.Given;
        BackgroundWork.Begin();
        IdeErrors.Observe(RoundAsync(generation, asked, folder, round.Projects, round.Before, round.Properties, round.Each, ending.Token));
    }

    /// <summary>What a round goes by: a workspace's projects in its order (<see cref="Ordered"/>), what each is given, and what is
    /// known of each given so.</summary>
    private sealed record Weighed(WorkspaceModel Workspace, string? Active, List<string> Projects, Dictionary<string, string> Properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Each, Dictionary<string, string> Given, Dictionary<string, EvaluatedProject> Before);

    /// <summary>The last round's, which the next goes by too while neither the workspace nor an evaluation known has changed, as at
    /// an import written that no project reads; null once one has.</summary>
    private Weighed? weighed;

    private Weighed Weigh(WorkspaceModel workspace, string? active)
    {
        List<string> projects = Ordered(workspace, active);
        Dictionary<string, string> properties = Properties(workspace);
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each = Each(workspace);
        Dictionary<string, string> given = GivenOfEach(projects, properties, each);
        Dictionary<string, EvaluatedProject> before = new(projects.Count, StringComparer.Ordinal);
        foreach (string path in projects)
        {
            // One given otherwise (another configuration, or the solution mapping it to another) is evaluated again, however its inputs stand.
            if (known.TryGetValue(path, out EvaluatedProject? evaluated) && under.GetValueOrDefault(path) == given[path])
            {
                before[path] = evaluated;
            }
        }
        return new Weighed(workspace, active, projects, properties, each, given, before);
    }

    /// <summary>The workspace's projects, the active file's first and then those it references as last evaluated, through
    /// their references: what the language server loads first. Made in lists of their size, as every round asks it.</summary>
    private List<string> Ordered(WorkspaceModel workspace, string? active)
    {
        List<string> paths = new(workspace.Projects.Count);
        HashSet<string> listed = new(workspace.Projects.Count, StringComparer.Ordinal);
        foreach (ProjectModel project in workspace.Projects)
        {
            if (project.Exists && listed.Add(project.Path))
            {
                paths.Add(project.Path);
            }
        }
        if (active is null || ProjectModel.Owning(workspace.Projects, active) is not { } owner || !listed.Contains(owner.Path))
        {
            return paths;
        }
        List<string> ordered = new(paths.Count);
        HashSet<string> first = new(StringComparer.Ordinal);
        Queue<string> next = new([owner.Path]);
        while (next.TryDequeue(out string? path))
        {
            if (!listed.Contains(path) || !first.Add(path))
            {
                continue;
            }
            ordered.Add(path);
            foreach (string reference in known.GetValueOrDefault(path)?.Dependencies.SelectMany(d => d.Projects) ?? [])
            {
                next.Enqueue(PathNames.Canonical(reference));
            }
        }
        foreach (string path in paths)
        {
            if (!first.Contains(path))
            {
                ordered.Add(path);
            }
        }
        return ordered;
    }

    /// <summary>What a project's evaluation is given, as a key its kept evaluation carries (<see cref="ProjectModelCache.Given"/>):
    /// the solution's properties and its own (<see cref="Each"/>), the configuration and platform the solution maps it to.</summary>
    public static string GivenOf(IReadOnlyDictionary<string, string> properties, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each, string project) =>
        KeyOf(HostProperties.Of(properties, each, project));

    /// <summary>What each project is given (<see cref="GivenOf"/>), the solution's alone keyed once for every project with none
    /// of its own: a round asks it of every project.</summary>
    private static Dictionary<string, string> GivenOfEach(IReadOnlyList<string> projects, IReadOnlyDictionary<string, string> properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each)
    {
        string? shared = null;
        Dictionary<string, string> given = new(projects.Count, StringComparer.Ordinal);
        foreach (string project in projects)
        {
            given[project] = each is not null && each.TryGetValue(project, out IReadOnlyDictionary<string, string>? own) && own.Count > 0
                ? GivenOf(properties, each, project)
                : shared ??= GivenOf(properties, each, project);
        }
        return given;
    }

    /// <summary>Global properties as a key, whatever their order: the one way a kept evaluation or design-time build names
    /// what it was given (<see cref="GivenOf"/>, <see cref="ProjectBuilds.GivenOf"/>).</summary>
    public static string KeyOf(IEnumerable<KeyValuePair<string, string>> given) =>
        FileNames.Hash(string.Join('\n', given.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => $"{p.Key}={p.Value}")), 16);

    /// <summary>The global properties a build of the solution gives its projects, which a Directory.Build.props may read.</summary>
    public static Dictionary<string, string> Properties(WorkspaceModel workspace)
    {
        Dictionary<string, string> properties = new(StringComparer.OrdinalIgnoreCase);
        if (workspace.Solution is { } solution)
        {
            properties[MSBuildNames.SolutionDir] = Path.GetDirectoryName(solution.Path)! + Path.DirectorySeparatorChar;
            properties[MSBuildNames.SolutionPath] = solution.Path;
            properties[MSBuildNames.SolutionName] = solution.Name;
            properties[MSBuildNames.SolutionFileName] = Path.GetFileName(solution.Path);
            properties[MSBuildNames.SolutionExt] = Path.GetExtension(solution.Path);
        }
        return properties;
    }

    /// <summary>The global properties one project is evaluated with for what a build of it makes (a launch's program, a test
    /// run's assemblies, a publish): the solution's, the configuration and platform chosen for it
    /// (<see cref="WorkspaceModel.Build"/>), and Windows targeting where the host loaded it with that.</summary>
    public static Dictionary<string, string> Properties(WorkspaceModel? workspace, ProjectModel project)
    {
        Dictionary<string, string> properties = workspace is null ? new(StringComparer.OrdinalIgnoreCase) : Properties(workspace);
        foreach ((string name, string value) in workspace?.BuildPropertiesOf(project.Path) ?? new Dictionary<string, string>())
        {
            properties[name] = value;
        }
        if (project.WindowsTargeting)
        {
            properties[MSBuildNames.EnableWindowsTargeting] = "true";
        }
        return properties;
    }

    /// <summary>The global properties each project of a workspace takes beyond the solution's for the configuration and
    /// platform chosen (<see cref="WorkspaceModel.Build"/>), by path; null for the configuration MSBuild takes.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Each(WorkspaceModel? workspace) =>
        workspace?.Build is null ? null
        : workspace.Projects.Select(p => p.Path).Distinct(StringComparer.Ordinal).ToDictionary(p => p, workspace.BuildPropertiesOf, StringComparer.Ordinal);

    /// <summary>The global properties each project's design-time build takes beyond the solution's: those a build of the
    /// workspace's projects together gives each (<see cref="WorkspaceModel.BuiltTogetherWith"/>), its own for the choice and
    /// what the solution maps the projects it references to, so a reference reads the outputs its project is loaded with;
    /// and what one is run here with (<see cref="WorkspaceModel.RunsHere"/>); null for the configuration MSBuild takes.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Built(WorkspaceModel? workspace)
    {
        if (workspace is null || workspace.Build is null && workspace.Projects.All(p => p.BuiltToRunHere().Count == 0))
        {
            return null;
        }
        workspace = workspace with { RunsHere = _ => true };
        List<string> projects = [.. workspace.Projects.Select(p => p.Path).Distinct(StringComparer.Ordinal)];
        Func<string, IReadOnlyDictionary<string, string>> built = workspace.BuiltTogetherWith(projects);
        return projects.ToDictionary(p => p, built, StringComparer.Ordinal);
    }

    private async Task RoundAsync(int mine, IReadOnlyDictionary<string, string> given, string following, List<string> projects, Dictionary<string, EvaluatedProject> before, Dictionary<string, string> properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        HashSet<string> evaluated = new(StringComparer.Ordinal);
        try
        {
            (List<string> stale, globalJson) = await BackgroundWork.Run(() =>
            {
                using ProjectChecks.Pass pass = Checks.Begin();
                Func<Stamp, bool> holds = pass.Holds;
                return (projects.Where(p => !before.TryGetValue(p, out EvaluatedProject? e) || !Holds(e, holds)).ToList(),
                    GlobalJsonSdk.Read(Dotnet.GlobalJsonIn(following)?.FullName));
            });
            (ProjectHost host, GlobalJsonSdk? asked) = await BackgroundWork.Run(async () =>
            {
                ProjectHost found = await ProjectHosts.ForAsync(following);
                return (found, GlobalJsonSdk.Read(found.GlobalJson));
            });
            if (mine != generation)
            {
                return;
            }
            if (sdk is null || !PathNames.Same(sdk, host.Sdk))
            {
                // Evaluated with another SDK's MSBuild (the folder's global.json changed since): none of it stands.
                stale = projects;
                sdk = host.Sdk;
            }
            SdkVersion = host.Version;
            SdkAsked = asked;
            Problem = null;
            SdkIs(null);
            if (stale.Count == 0)
            {
                if (unkept)
                {
                    Keep(projects);
                }
                return;
            }
            if (held is { } hold && stale.Any(p => PathNames.Same(p, hold.Project)))
            {
                held = null;
                hold.Reached.TrySetResult();
                await hold.Until;
            }
            EvaluateDone done;
            try
            {
                done = await EvaluateAsync(host, stale);
            }
            catch (ProjectHostFailed ended) when (ended.HostEnded && !cancel.IsCancellationRequested)
            {
                // Every window shares the host, which another folder's build may have ended: a host started anew evaluates the rest once.
                List<string> left;
                lock (evaluated)
                {
                    left = [.. stale.Where(p => !evaluated.Contains(p))];
                }
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) evaluating the projects of {following}: {ended.Reason}. The {Numbers.Said(left.Count)} not yet evaluated are asked of a host started anew"));
                host = await BackgroundWork.Run(() => ProjectHosts.ForAsync(following));
                done = await EvaluateAsync(host, left);
            }
            if (mine == generation && Landing)
            {
                // This continuation can come before the last landing posted, which still gives way to input.
                await UiThread.InvokeAsync(Land, Avalonia.Threading.DispatcherPriority.Background);
            }
            if (mine == generation)
            {
                Keep(projects);
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) evaluated {Numbers.Said(stale.Count)} of the {Numbers.Said(projects.Count)} projects of {following} in {Durations.Said(TimeSpan.FromSeconds(done.Seconds))}, {Durations.Said(Stopwatch.GetElapsedTime(began))} after they were checked"));
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The folder was let go: the host was told to end its round.
        }
        catch (Exception error) when (error is ProjectHostFailed or IOException or UnauthorizedAccessException)
        {
            // A folder deleted under the window, a host that would not start or ended: the projects stand as they were.
            if (mine == generation)
            {
                Problem = error is ProjectHostFailed failed ? failed.Why : RefusedException.Of(error);
                IdeErrors.Write($"The project host could not evaluate the projects of {following}: {Problem.English}");
                if (error is ProjectHostFailed { MissingSdk: { } missing })
                {
                    SdkVersion = null;
                    SdkAsked = null;
                    SdkIs(missing);
                }
                Changed?.Invoke(this, []);
            }
        }
        finally
        {
            if (mine == generation)
            {
                IsComplete = wanted is null;
                Next();
            }
            BackgroundWork.End();
        }

        Task<EvaluateDone> EvaluateAsync(ProjectHost asked, List<string> projects)
        {
            if (heldEnd is not { } end)
            {
                return AskAsync(asked, projects);
            }
            heldEnd = null;
            return EndingAsync(() => AskAsync(asked, projects), end.Until, end.Answered);
        }

        Task<EvaluateDone> AskAsync(ProjectHost asked, List<string> projects) => asked.EvaluateAsync(projects, properties, project =>
        {
            if (project.Complete)
            {
                lock (evaluated)
                {
                    evaluated.Add(project.Path);
                }
            }
            landed.Enqueue((mine, given.GetValueOrDefault(project.Path), project));
            if (Interlocked.Exchange(ref posting, 1) == 0)
            {
                // Below input: a large solution's evaluations land as a stream that would hold a person's keys and clicks behind it.
                UiThread.Post(Land, Avalonia.Threading.DispatcherPriority.Background);
            }
        }, cancel, each);

        // Asked off the window's thread, which the test holding the end may keep busy until the host has answered.
        static async Task<EvaluateDone> EndingAsync(Func<Task<EvaluateDone>> ask, Task until, TaskCompletionSource answered)
        {
            EvaluateDone done = await BackgroundWork.Unheld(ask).ConfigureAwait(false);
            answered.TrySetResult();
            await until.ConfigureAwait(false);
            return done;
        }
    }

    private void SdkIs(MissingSdk? missing)
    {
        if (missing != MissingSdk)
        {
            MissingSdk = missing;
            SdkChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>An evaluation holding the central versions the last one held where they are the same, as a folder's projects
    /// are given hundreds of them alike.</summary>
    private EvaluatedProject Sharing(EvaluatedProject evaluated)
    {
        if (evaluated.Dependencies.All(d => d.Central.Count == 0))
        {
            return evaluated;
        }
        return evaluated with { Dependencies = [.. evaluated.Dependencies.Select(d => d with { Central = central = d.Central.SequenceEqual(central) ? central : d.Central })] };
    }

    /// <summary>The evaluations landed since the last batch, taken in (those for a folder let go, dropped).</summary>
    private void Land()
    {
        Interlocked.Exchange(ref posting, 0);
        HashSet<string> changed = new(StringComparer.Ordinal);
        while (landed.TryDequeue(out (int Generation, string? Given, EvaluatedProject Project) one))
        {
            if (one.Generation != generation)
            {
                continue;
            }
            weighed = null;
            known[one.Project.Path] = Sharing(one.Project);
            under[one.Project.Path] = one.Given;
            unkeptSince.Add(one.Project.Path);
            changed.Add(one.Project.Path);
            if (one.Project.Complete)
            {
                Evaluations++;
            }
        }
        if (changed.Count > 0)
        {
            Changed?.Invoke(this, changed);
        }
    }

    /// <summary>The workspace's complete evaluations, kept for the folder's next opening: where the last keeping was of the
    /// same projects with the same SDK, only those whose evaluation came or went since (<see cref="unkeptSince"/>) are
    /// weighed again, so a round's end costs its own projects; else every one of them.</summary>
    private void Keep(IReadOnlyList<string> projects)
    {
        if (kept is null || sdk is null)
        {
            return;
        }
        unkept = false;
        bool since = lastKept is { } last && last.Sdk == sdk && last.Of.Count == projects.Count && projects.All(last.Of.Contains);
        ImmutableDictionary<string, EvaluatedProject>.Builder complete = since ? lastKept!.Value.Complete.ToBuilder() : ImmutableDictionary.CreateBuilder<string, EvaluatedProject>(StringComparer.Ordinal);
        ImmutableDictionary<string, string>.Builder given = since ? lastKept!.Value.Given.ToBuilder() : ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach (string path in since ? unkeptSince.Where(asked.ContainsKey) : projects)
        {
            // Only what was given as the round asked last gives it: one landing late from a round before it is not.
            if (known.TryGetValue(path, out EvaluatedProject? evaluated) && evaluated.Complete && asked.TryGetValue(path, out string? key) && under.GetValueOrDefault(path) == key)
            {
                complete[path] = evaluated;
                given[path] = key;
            }
            else
            {
                complete.Remove(path);
                given.Remove(path);
            }
        }
        unkeptSince.Clear();
        lastKept = (since ? lastKept!.Value.Of : new HashSet<string>(projects, StringComparer.Ordinal), sdk, complete.ToImmutable(), given.ToImmutable());
        kept.Set(new ProjectModelCache { Sdk = sdk, Given = lastKept.Value.Given, Projects = lastKept.Value.Complete });
    }

    /// <summary>What <see cref="Keep"/> last kept, for the projects it was of, never changed once kept (the store writes it
    /// later); null before it has, or since the folder was let go.</summary>
    private (HashSet<string> Of, string Sdk, ImmutableDictionary<string, EvaluatedProject> Complete, ImmutableDictionary<string, string> Given)? lastKept;

    /// <summary>The projects whose evaluation came or went since <see cref="Keep"/> last kept.</summary>
    private readonly HashSet<string> unkeptSince = new(StringComparer.Ordinal);

    /// <summary>Whether an evaluation stands: complete, and everything it read as it was then.</summary>
    internal static bool Holds(EvaluatedProject evaluated) => Holds(evaluated, Stamps.Holds);

    private static bool Holds(EvaluatedProject evaluated, Func<Stamp, bool> holds) =>
        evaluated.Complete && evaluated.Inputs.All(holds) && evaluated.Folders.All(holds);
}
