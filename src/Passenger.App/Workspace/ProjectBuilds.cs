using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Host;
using Passenger.Lsp;
using Passenger.Packages;
using Passenger.Roslyn.Extension;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A folder's projects as Roslyn's server loads them, built at design time by the project host
/// (<see cref="ProjectHost"/>) rather than by the server's own build host, and kept from one opening to the next
/// (<see cref="ProjectBuildCache"/>): the server is given each project's builds that still stand at once, and asks for the
/// rest (<see cref="IProjectFeed"/>), which the host builds, those the server will want first first, while the server is
/// still starting. A UI-thread object; <see cref="Feed"/> is what the server's client asks on its own threads.</summary>
public sealed class ProjectBuilds
{
    internal ProjectChecks Checks { get; init; } = new(Stamps.Holds);

    private readonly Dictionary<string, KeptBuild> known = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TaskCompletionSource<BuiltProject>> waiting = new(StringComparer.Ordinal);
    private readonly List<string> queued = [];
    private readonly Func<Task<(IReadOnlyList<string> First, IReadOnlyList<string> All)>> projects;
    private readonly Func<IReadOnlyDictionary<string, string>> solution;
    private readonly Func<WorkspaceModel?> workspace;
    private readonly Func<Task> opensOn;
    private StateDocument<ProjectBuildCache>? kept;
    private string? folder;
    private string? sdk;

    /// <summary>The solution the builds known were made under (its global properties), which a build under another does
    /// not stand for.</summary>
    private string? builtUnder;

    /// <summary>The build configuration the builds known were made under (<see cref="BuildConfiguration.Key"/>), null for the
    /// one MSBuild takes given none: under another, none stands.</summary>
    private string? builtConfigured;

    /// <summary>The global properties the server's restores are given (<see cref="WorkspaceModel.RestoredWith"/>), as of the
    /// configuration chosen when its projects were last asked for or the choice last changed; read on any thread.</summary>
    private IReadOnlyDictionary<string, string>? restored;
    private int generation;
    private bool building;

    /// <summary>The cache's read under way, off the UI thread, which what the server asks first waits for.</summary>
    private Task<ProjectBuildCache>? reading;

    /// <summary>Whether the builds known were begun ahead of the window and are not yet in the folder's cache, which they
    /// are put in once they land (<see cref="KeepAheadAsync"/>).</summary>
    private bool unkept;

    /// <summary>Ends the folder's round in the host as the folder is let go, so the next folder's builds need not wait.</summary>
    private CancellationTokenSource ending = new();

    /// <summary>The hold on the host's design-time builds that a build of the IDE's own has until it ends.</summary>
    private CancellationTokenSource? holding;

    /// <summary>The turn at restoring that such a build has until its own restore is over (<see cref="RestoredByBuild"/>).</summary>
    private IDisposable? restoring;

    /// <summary>Whose turn it is to restore the folder's projects: a build's of the IDE's, a package change's or the server's.</summary>
    public RestoreTurns Restores { get; init; } = new();

    /// <summary>Restores what was never restored of the projects to load, once, before the first of them is built; null where there is
    /// nothing to do, or it is done.</summary>
    public Func<IReadOnlyList<string>, CancellationToken, Task<BegunRestore>>? RestoresFirst { get; set; }

    /// <summary>The state's cache, where what restores the solution's projects is written (<see cref="SolutionRestores"/>).</summary>
    public string Cache { get; init; } = Path.GetTempPath();

    /// <summary>The host building the folder's round while it builds, and the projects asked of it whose folders going
    /// would hold it (<see cref="FolderChanged"/>).</summary>
    private (ProjectHost Host, List<string> Projects)? inHost;

    /// <summary>The round the host builds now, from its asking to the end of its build session, which a folder going waits
    /// for on Windows (<see cref="HoldOff"/>).</summary>
    private DesignTimeRound? running;

    /// <summary>The project whose next builds the server asks for are held for a test (<see cref="HoldNextAsked"/>).</summary>
    private (string Project, Task Until, TaskCompletionSource Reached)? asked;

    /// <summary>What the next look at a project's builds for the server runs as it begins, for a test (<see cref="WhileNextLook"/>).</summary>
    private (string Project, Action What)? meanwhile;

    /// <param name="projects">The open workspace's projects to load, those of the file shown (and those it references)
    /// apart, asked on the UI thread as the server is ready for them.</param>
    /// <param name="workspace">The open workspace, whose solution's global properties and build configuration chosen
    /// (<see cref="WorkspaceModel.Build"/>) each project is built with, as a build of it would.</param>
    /// <param name="opensOn">Done once the configuration the folder opens on is read, which the server's first load and the builds kept or begun ahead wait for.</param>
    public ProjectBuilds(Func<Task<(IReadOnlyList<string> First, IReadOnlyList<string> All)>> projects, Func<WorkspaceModel?> workspace, Func<Task>? opensOn = null)
    {
        this.projects = projects;
        this.workspace = workspace;
        this.opensOn = opensOn ?? (() => Task.CompletedTask);
        solution = () => workspace() is { } open ? ProjectModels.Properties(open) : new Dictionary<string, string>();
        Feed = new Crossing(this);
    }

    /// <summary>The builds as the server's client asks for them, from any thread.</summary>
    public IProjectFeed Feed { get; }

    /// <summary>How many projects the host has built at design time for this window: a folder whose builds all stand
    /// builds none as it opens.</summary>
    public int Builds { get; private set; }

    /// <summary>How many projects the language server is waiting for the builds of.</summary>
    public int Awaited { get; private set; }

    /// <summary>The code a project's builds as last known wrote under its intermediate output for it to compile
    /// (<see cref="BuiltProject.Made"/>): none before it is built, or once its builds no longer stand.</summary>
    public IReadOnlyList<EvaluatedItem> MadeBy(string project) => known.TryGetValue(project, out KeptBuild? build) ? build.Made : NoneMade;

    /// <summary>What no build made, one list for every project with none, so it compares as the same.</summary>
    private static readonly IReadOnlyList<EvaluatedItem> NoneMade = [];

    /// <summary>The builds known came, went or were made again, so what <see cref="MadeBy"/> answers may have changed.</summary>
    public event Action? MadeChanged;

    /// <summary>Takes up a folder, with the store's cache of its builds when the window keeps one, read off the UI thread
    /// as the folder opens, or the builds begun <paramref name="ahead"/> of the window (kept in that cache once they land),
    /// which the server's first question waits for.</summary>
    public void Open(string opened, StateDocument<ProjectBuildCache>? cache, Task<ProjectBuildCache>? ahead = null)
    {
        UiThread.Check();
        Close();
        folder = opened;
        kept = cache;
        unkept = ahead is not null && cache is not null;
        reading = ahead ?? cache?.ValueAsync();
        if (unkept)
        {
            IdeErrors.Observe(KeepAheadAsync());
        }
    }

    /// <summary>The builds begun ahead of the window put in the folder's cache once they land: the server they were made
    /// for, started ahead too, may load them all without asking the window.</summary>
    private async Task KeepAheadAsync()
    {
        int mine = generation;
        await TakeCacheAsync();
        if (mine == generation && unkept && known.Count > 0)
        {
            Keep();
        }
    }

    /// <summary>The cache, once read, in what the builds know.</summary>
    private async Task TakeCacheAsync()
    {
        if (reading is not { } pending)
        {
            return;
        }
        int mine = generation;
        ProjectBuildCache value = await pending;
        if (unkept && kept is { } cache)
        {
            // Begun ahead, they go into the cache, whose file of megabytes a change is merged over: read off the window's thread.
            await cache.ValueAsync();
        }
        // Made under the configuration the folder opens on or not, which its first read says.
        await opensOn().Ended();
        if (mine != generation || reading != pending)
        {
            return;
        }
        reading = null;
        sdk = value.Sdk;
        builtUnder = value.Solution;
        builtConfigured = workspace()?.Build?.Chosen.Key;
        Volatile.Write(ref restored, workspace()?.RestoredWith ?? BuildChoice.Restored(null));
        if (value.Configured != builtConfigured)
        {
            // Made under another build configuration (begun ahead of the window, or kept before a choice): none stands.
            return;
        }
        foreach ((string path, KeptBuild build) in value.Projects)
        {
            known[path] = build;
        }
        MadeChanged?.Invoke();
    }

    /// <summary>Lets the folder go: what is still being built for it is dropped as it lands, and what waits for it, or asks
    /// for it later, fails.</summary>
    public void Close()
    {
        UiThread.Check();
        Release();
        ending.Cancel();
        ending = new CancellationTokenSource();
        reading = null;
        generation++;
        folder = null;
        kept = null;
        unkept = false;
        sdk = null;
        builtUnder = null;
        builtConfigured = null;
        known.Clear();
        queued.Clear();
        building = false;
        inHost = null;
        running = null;
        foreach (TaskCompletionSource<BuiltProject> waiter in waiting.Values)
        {
            waiter.TrySetResult(new BuiltProject(string.Empty, RawJson.EmptyArray, [], Closed));
        }
        waiting.Clear();
        MadeChanged?.Invoke();
    }

    /// <summary>Why a project asked of a folder let go has no builds.</summary>
    private const string Closed = "the folder was closed";

    /// <summary>Holds the project host's design-time builds of WPF and Avalonia projects off (every window's on that host)
    /// for a build of the IDE's own, which writes the generated code and resources they write in obj/: done once those running, named to
    /// <paramref name="waiting"/>, have ended, and none starts until <see cref="Release"/>. Done at once without a host. The
    /// build's turn at restoring is waited for first, <paramref name="restores"/> told of it.</summary>
    public async Task HoldAsync(Action restores, Action<IReadOnlyList<string>> waiting, CancellationToken cancel)
    {
        UiThread.Check();
        Release();
        if (folder is not { } following)
        {
            return;
        }
        CancellationTokenSource hold = holding = CancellationTokenSource.CreateLinkedTokenSource(ending.Token, cancel);
        CancellationToken released = hold.Token;
        IDisposable turn = await Restores.TakeAsync(restores, released);
        if (released.IsCancellationRequested)
        {
            turn.Dispose();
            released.ThrowIfCancellationRequested();
        }
        restoring = turn;
        try
        {
            ProjectHost host = await BackgroundWork.Run(() => ProjectHosts.ForAsync(following, released));
            await host.HoldAsync(running => UiThread.Post(() => waiting(running)), released);
        }
        catch (ProjectHostFailed)
        {
            // No host for the folder, or it ended: it builds nothing meanwhile.
        }
    }

    /// <summary>Lets the host's design-time builds go on once the IDE's own build has ended.</summary>
    public void Release()
    {
        UiThread.Check();
        holding?.Cancel();
        holding?.Dispose();
        holding = null;
        RestoredByBuild();
    }

    /// <summary>The IDE's own build is past its restore, which comes before any project is compiled: the server's may begin,
    /// however long the build still takes.</summary>
    public void RestoredByBuild()
    {
        UiThread.Check();
        restoring?.Dispose();
        restoring = null;
    }

    /// <summary>The build configuration chosen changed: no build known stands, so each project the server asks for next is
    /// built anew under it.</summary>
    public void Reconfigured()
    {
        UiThread.Check();
        known.Clear();
        builtConfigured = workspace()?.Build?.Chosen.Key;
        Volatile.Write(ref restored, workspace()?.RestoredWith ?? BuildChoice.Restored(null));
        MadeChanged?.Invoke();
    }

    /// <summary>The projects the server is to load: each with its builds when they stand, the rest built now, those the
    /// server opens first first; none to give when the host will not start for the folder.</summary>
    private async Task<FedProjects?> ProjectsAsync()
    {
        int mine = generation;
        await opensOn().Ended();
        await TakeCacheAsync();
        (IReadOnlyList<string> first, IReadOnlyList<string> all) = await projects();
        if (Volatile.Read(ref startHeld) is { } waits && all.Any(p => PathNames.IsUnder(p, waits.Folder)))
        {
            await waits.Until.Ended();
        }
        BegunRestore begun = BegunRestore.Nothing;
        if (RestoresFirst is { } restoresFirst)
        {
            RestoresFirst = null;
            Task<BegunRestore> asked = restoresFirst(all, ending.Token);
            await asked.Ended();
            begun = asked.IsCompletedSuccessfully ? await asked : BegunRestore.Nothing;
            if (begun.Ready.Count == 0)
            {
                await begun.Made;
            }
            if (mine != generation)
            {
                return new FedProjects([], [], null);
            }
        }
        string? host = await HostSdkAsync();
        if (mine != generation)
        {
            return new FedProjects([], [], null);
        }
        if (host is null)
        {
            return null;
        }
        string? under = Under();
        string? configured = workspace()?.Build?.Chosen.Key;
        Volatile.Write(ref restored, workspace()?.RestoredWith ?? BuildChoice.Restored(null));
        if (sdk is null || !PathNames.Same(sdk, host) || under != builtUnder || configured != builtConfigured)
        {
            // Built with another SDK's MSBuild, or under another solution's properties or configuration: none of it stands.
            known.Clear();
            MadeChanged?.Invoke();
            sdk = host;
            builtUnder = under;
            builtConfigured = configured;
        }
        if (begun.Ready.Count == 0)
        {
            return await GivenAsync(mine, first, all);
        }
        HashSet<string> ready = new(begun.Ready, PathNames.Comparer);
        FedProjects now = await GivenAsync(mine, first.All(ready.Contains) ? first : [], [.. all.Where(ready.Contains)]);
        return now with { Rest = () => UiThread.InvokeAsync(RestAsync) };

        async Task<FedProjects> RestAsync()
        {
            await begun.Made;
            if (mine != generation)
            {
                return new FedProjects([], [], null);
            }
            (IReadOnlyList<string> shown, IReadOnlyList<string> every) = await projects();
            return await GivenAsync(mine, [.. shown.Where(p => !ready.Contains(p))], [.. every.Where(p => !ready.Contains(p))]);
        }
    }

    /// <summary>Projects as the server is given them, those to come <paramref name="first"/> apart: each with its builds where they stand,
    /// the rest built from now on.</summary>
    private async Task<FedProjects> GivenAsync(int mine, IReadOnlyList<string> first, IReadOnlyList<string> all)
    {
        HashSet<string> priority = new(first, StringComparer.Ordinal);
        List<string> rest = [.. all.Where(p => !priority.Contains(p))];
        WorkspaceModel? givenBy = workspace();
        Dictionary<string, KeptBuild> held = new(known.Where(k => k.Value.Given == GivenOf(givenBy, k.Key)), StringComparer.Ordinal);
        DateTime looked = DateTime.UtcNow;
        // Read off the window's thread: a large solution's builds are megabytes.
        Dictionary<string, ProjectToOpen> standing = await BackgroundWork.Run(() =>
        {
            using ProjectChecks.Pass pass = Checks.Begin();
            Func<Stamp, bool> holds = pass.Holds;
            Func<string, bool> there = KeptBuild.PackagesThere();
            return all
                .Where(p => held.TryGetValue(p, out KeptBuild? build) && build.Stands(holds, there))
                .ToDictionary(
                    p => p,
                    p => new ProjectToOpen(p, held[p].Read(), Said(held[p].Diagnostics)),
                    StringComparer.Ordinal);
        });
        if (mine != generation)
        {
            return new FedProjects([], [], null);
        }
        foreach (string path in first.Where(p => !standing.ContainsKey(p)))
        {
            Queue(path);
        }
        foreach (string path in rest.Where(p => !standing.ContainsKey(p)))
        {
            Queue(path);
        }
        Pump(priority);
        if (first.Count > 0)
        {
            IdeErrors.Write($"C# language server loads {string.Join(", ", first.Select(Path.GetFileNameWithoutExtension))} first, for the file shown ({Numbers.Said(first.Count(standing.ContainsKey))} of them as built before)");
        }
        return new FedProjects([.. first.Select(Open)], [.. rest.Select(Open)], standing.Count > 0 ? looked : null,
            standing.Keys.ToDictionary(p => p, p => (IReadOnlyList<InputRead>)AsRead(held[p].Inputs), StringComparer.Ordinal),
            Shown: () => UiThread.InvokeAsync(async () => (await projects()).First));

        ProjectToOpen Open(string path) => standing.GetValueOrDefault(path) ?? new(path, null);
    }

    /// <summary>The errors and warnings a project's builds logged, as the server is given them.</summary>
    internal static List<ProjectDiagnostic> Said(IReadOnlyList<BuildDiagnostic>? logged) =>
        [.. (logged ?? []).Select(d => new ProjectDiagnostic(d.Error, d.Message, d.Project, d.Restored, d.Code, d.Line, d.Column, d.File, d.PackageGone))];

    /// <summary>The SDK the folder's host loads, which the builds kept were made with or not; null when it will not start.</summary>
    private async Task<string?> HostSdkAsync()
    {
        if (folder is not { } following)
        {
            return null;
        }
        try
        {
            return (await BackgroundWork.Run(() => ProjectHosts.ForAsync(following))).Sdk;
        }
        catch (ProjectHostFailed)
        {
            return null;
        }
    }

    /// <summary>The folder whose projects' first builds a test holds (<see cref="HoldStart"/>), until a task has ended.</summary>
    private sealed record HeldStart(string Folder, Task Until);

    private static HeldStart? startHeld;

    /// <summary>Holds what a server that starts is given of the projects under <paramref name="folder"/> until <paramref name="until"/> has ended, as
    /// builds that take their time, for a test of what is read meanwhile.</summary>
    public static void HoldStart(string folder, Task until) => Volatile.Write(ref startHeld, new HeldStart(folder, until));

    /// <summary>The next builds of a project the server asks for wait until <paramref name="until"/> has ended before they
    /// are looked for, as a slow host keeps the server's load of it meanwhile, for a test: done once they wait.</summary>
    public Task HoldNextAsked(string project, Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        asked = (project, until, reached);
        return reached.Task;
    }

    /// <summary>The next look at what a project's builds read, for the server's answer, runs <paramref name="what"/> as it
    /// begins, on the window's thread, for a test of what has happened by then.</summary>
    public void WhileNextLook(string project, Action what) => meanwhile = (project, what);

    /// <summary>One project's builds as the server asks for them: those kept when they stand, else built now, with what
    /// they read that changed as they were made. A project under a folder about to go or move, or whose builds read files
    /// under it (its wildcards take them in), is answered once that is done (<see cref="HoldOff"/>): the answer looks at
    /// what its builds read, and the server then reads its files.</summary>
    private async Task<FedProject> InfoAsync(string path)
    {
        if (asked is { } hold && PathNames.Same(hold.Project, path))
        {
            asked = null;
            hold.Reached.TrySetResult();
            await hold.Until;
        }
        await TakeCacheAsync();
        await LetGoneAsync(path, known.GetValueOrDefault(path)?.Inputs);
        if (!waiting.ContainsKey(path) && known.TryGetValue(path, out KeptBuild? held) && held.Given == GivenOf(workspace(), path) && await LookAsync(path, held.Inputs, () => held.Stands()))
        {
            return new FedProject(new ProjectInfoResult(held.Read(), null, Said(held.Diagnostics)), [], AsRead(held.Inputs));
        }
        BuiltProject built;
        Awaited++;
        try
        {
            built = await Built(path);
            // One whose packages came as it was built is built again: nothing the server watches says they did.
            for (int tried = 1; tried < Tries && await BackgroundWork.Run(() => built.Inputs.Any(i => i.Presence && !Stamps.Holds(i))); tried++)
            {
                built = await Built(path);
            }
        }
        finally
        {
            Awaited--;
        }
        if (built.Problem is { } problem)
        {
            return new FedProject(new ProjectInfoResult(null, problem, Said(built.Diagnostics)), []);
        }
        await LetGoneAsync(path, built.Inputs);
        return new FedProject(new ProjectInfoResult(built.Infos.ToString(), null, Said(built.Diagnostics)), await LookAsync(path, built.Inputs, () => Changed(built.Inputs)), AsRead(built.Inputs));
    }

    /// <summary>How often a project's builds are made for one question of the server's while what they looked for comes and goes.</summary>
    private const int Tries = 3;

    /// <summary>The looks under way at what a project's builds read, each with its project and what they read, which a
    /// folder about to go or move under one or among what it read waits for (<see cref="HoldOff"/>).</summary>
    private readonly List<(string Project, IReadOnlyList<Stamp> Read, Task Looked)> looking = [];

    /// <summary>Looks at what a project's builds read off the window's thread, as a project's inputs are files by the
    /// hundred, among the looks under way until done.</summary>
    private async Task<T> LookAsync<T>(string project, IReadOnlyList<Stamp> read, Func<T> look)
    {
        if (meanwhile is { } told && PathNames.Same(told.Project, project))
        {
            meanwhile = null;
            told.What();
        }
        Task<T> looked = BackgroundWork.Run(look);
        (string, IReadOnlyList<Stamp>, Task) entry = (project, read, looked);
        looking.Add(entry);
        try
        {
            return await looked;
        }
        finally
        {
            looking.Remove(entry);
        }
    }

    /// <summary>Done once no folder about to go or move holds the project, or what its builds <paramref name="read"/>
    /// (<see cref="HoldOff"/>).</summary>
    private async Task LetGoneAsync(string project, IReadOnlyList<Stamp>? read)
    {
        while (heldOff.FirstOrDefault(h => h.Holds(project, read)) is { } held)
        {
            await held.Released;
        }
    }

    /// <summary>The files builds read, as they read them, as the server is given them with the builds.</summary>
    internal static List<InputRead> AsRead(IReadOnlyList<Stamp> inputs) =>
        [.. inputs.Where(input => !input.Folder && !input.Head && !input.Presence)
            .Select(input => new InputRead(input.Path, input.Length < 0 ? null : new FileStamp(input.Length, new DateTime(input.Ticks, DateTimeKind.Utc))))];

    /// <summary>The files among a build's inputs that are no longer as it found them, each as made, changed or gone (a
    /// folder's names changing names no file).</summary>
    internal static List<FileEvent> Changed(IReadOnlyList<Stamp> inputs)
    {
        List<FileEvent> changed = [];
        foreach (Stamp input in inputs.Where(input => !input.Folder && !Stamps.Holds(input)))
        {
            string path = PathNames.Canonical(input.Path);
            changed.Add(new FileEvent(path, !File.Exists(path) ? FileChangeType.Deleted : input.Length < 0 ? FileChangeType.Created : FileChangeType.Changed));
        }
        return changed;
    }

    /// <summary>A project's builds once the host has built them; asked once the folder was let go, no build at all, saying so.</summary>
    private Task<BuiltProject> Built(string path)
    {
        if (folder is null)
        {
            return Task.FromResult(new BuiltProject(path, RawJson.EmptyArray, [], Closed));
        }
        Queue(path);
        Pump();
        return waiting[path].Task;
    }

    private void Queue(string path)
    {
        if (waiting.ContainsKey(path))
        {
            return;
        }
        waiting[path] = new TaskCompletionSource<BuiltProject>(TaskCreationOptions.RunContinuationsAsynchronously);
        queued.Add(path);
    }

    /// <summary>The holds on folders about to go (to the Trash) or move, whose projects', and those whose builds read under
    /// them, builds are held off and told to the server only once let go no more (<see cref="HoldOff"/>).</summary>
    private readonly List<HeldOff> heldOff = [];

    /// <summary>Holds off the design-time builds of the projects reaching folders about to go or move, and the server's
    /// answers for them (<see cref="FolderBuilds.Reaches"/>), until disposed; done (<c>Built</c>) once the builds under them
    /// running have landed, on Windows once the round that built one has ended too, and the looks under way at what their
    /// builds read: a build still writing obj/ would make a folder again where it was, and on Windows a folder with a file
    /// under it open does not move.</summary>
    public (IDisposable Held, Task Built) HoldOff(IReadOnlyList<string> going)
    {
        UiThread.Check();
        HeldOff held = new(this, going);
        heldOff.Add(held);
        List<(string Project, Task Landed)> building = [.. waiting.Where(w => !queued.Contains(w.Key)).Select(w => (w.Key, (Task)w.Value.Task))];
        Task built = Task.WhenAll([.. going.Select(folder => FolderBuilds.Awaited(folder, building, running, FolderBuilds.WorkingFoldersHeld)),
            .. looking.Where(l => held.Holds(l.Project, l.Read)).Select(l => l.Looked.Ended())]);
        return (held, built);
    }

    private sealed class HeldOff(ProjectBuilds builds, IReadOnlyList<string> going) : IDisposable
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Done once disposed.</summary>
        public Task Released => released.Task;

        /// <summary>Whether a project reaches a folder it holds, by what its builds <paramref name="read"/> (<see cref="FolderBuilds.Reaches"/>).</summary>
        public bool Holds(string project, IReadOnlyList<Stamp>? read) => going.Any(folder => FolderBuilds.Reaches(project, read, folder));

        public void Dispose()
        {
            if (builds.heldOff.Remove(this))
            {
                released.TrySetResult();
                // Those it held build now: where their folder went or moved, they fail to load and write nothing.
                builds.Pump();
            }
        }
    }

    /// <summary>The projects whose last design-time builds (those kept or made ahead of the window too) made a strongly typed
    /// class of one of the .resx files changed, the .resx among what they read: only a build of the project makes the class
    /// again, which nothing else asks for as the .resx changes.</summary>
    public async Task<IReadOnlyList<string>> TypedOfAsync(IEnumerable<string> changed)
    {
        UiThread.Check();
        HashSet<string> resx = new(changed.Where(p => p.EndsWith(".resx", StringComparison.OrdinalIgnoreCase)), PathNames.Comparer);
        if (resx.Count == 0)
        {
            return [];
        }
        await TakeCacheAsync();
        return [.. known.Where(k => k.Value.Inputs.Any(i => !i.Folder && resx.Contains(i.Path))).Select(k => k.Key)];
    }

    /// <summary>The projects whose last design-time builds no longer stand (<see cref="KeptBuild.Stands"/>): what they read
    /// changed since, their packages or references among it, looked at off the window's thread.</summary>
    public async Task<IReadOnlyList<string>> FallenAsync()
    {
        UiThread.Check();
        await TakeCacheAsync();
        List<KeyValuePair<string, KeptBuild>> kept = [.. known];
        return await BackgroundWork.Run(() =>
        {
            Func<string, bool> there = KeptBuild.PackagesThere();
            return (IReadOnlyList<string>)[.. kept.Where(k => !k.Value.Stands(there)).Select(k => k.Key)];
        });
    }

    /// <summary>The projects' design-time builds as they are now, and, asked later, whether each is still the last made of its
    /// project and stands, looked at off the window's thread; never so where one isn't known.</summary>
    public Func<Task<bool>> Standing(IReadOnlyList<string> projects)
    {
        UiThread.Check();
        List<(string Project, KeptBuild? Build)> then = [.. projects.Select(p => (p, known.GetValueOrDefault(p)))];
        return async () =>
        {
            UiThread.Check();
            return then.All(t => t.Build is not null && !waiting.ContainsKey(t.Project) && ReferenceEquals(known.GetValueOrDefault(t.Project), t.Build)) && await BackgroundWork.Run(() =>
            {
                Func<string, bool> there = KeptBuild.PackagesThere();
                return then.All(t => t.Build!.Stands(there));
            });
        };
    }

    /// <summary>Ends the host building the folder's round once the folder of a project in it is seen to go (deleted from
    /// outside the IDE): MSBuild in the host never ends a build whose working folder was deleted under it, and every
    /// window's design-time builds wait behind it. Each round it held is asked of a host started anew.</summary>
    public void FolderChanged(FolderChanges changes)
    {
        UiThread.Check();
        if (inHost is not ({ HasExited: false } host, List<string> asked) || !(changes.Structure || changes.Lost))
        {
            return;
        }
        if (!asked.Any(waiting.ContainsKey))
        {
            return;
        }
        // Each folder the changes name or lie under, so only a project's the batch reaches is asked of the disk.
        HashSet<string>? named = changes.Lost ? null : new(changes.Paths, PathNames.Comparer);
        HashSet<string>? reached = named is null ? null : new(named.SelectMany(Above), PathNames.Comparer);
        // A folder above the round's projects among those named (one moved or deleted whole) asks each project's folders above it.
        bool above = named is not null && named.Any(FoldersAbove(asked).Contains);
        foreach (string project in asked.Where(waiting.ContainsKey))
        {
            // Named by these changes too: a project missing all along fails at once in the host, holding nothing.
            if (Path.GetDirectoryName(project) is { } place && (named is null || reached!.Contains(place) || above && Above(place).Skip(1).Any(named.Contains))
                && !RemoteVolume.FolderThere(place, unknown: true))
            {
                host.End(WorkspaceWords.FolderDeletedUnderBuild(project));
                return;
            }
        }
    }

    /// <summary>A path and each folder its name lies under.</summary>
    private static IEnumerable<string> Above(string path)
    {
        for (string? at = path; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            yield return at;
        }
    }

    /// <summary>The folders above a round's projects' folders, made once for the round: every batch the watcher hears while it
    /// builds asks it.</summary>
    private HashSet<string> FoldersAbove(List<string> round)
    {
        if (!ReferenceEquals(foldersAbove.Round, round))
        {
            foldersAbove = (round, new HashSet<string>(round.Select(Path.GetDirectoryName).OfType<string>().SelectMany(f => Above(f).Skip(1)), PathNames.Comparer));
        }
        return foldersAbove.Above;
    }

    private (List<string>? Round, HashSet<string> Above) foldersAbove = (null, []);

    /// <summary>Whether no folder about to go or move holds a project, or what its last builds read (<see cref="HoldOff"/>).</summary>
    private bool Unheld(string project) => !heldOff.Any(h => h.Holds(project, known.GetValueOrDefault(project)?.Inputs));

    /// <summary>Asks the host for one round of the queued projects it may build. The projects at the front in
    /// <paramref name="priority"/> finish first, so another window can take its turn before the rest.</summary>
    private void Pump(IReadOnlySet<string>? priority = null)
    {
        if (building || folder is null || queued.Count == 0)
        {
            return;
        }
        List<string> round = [.. queued.Where(Unheld)];
        if (round.Count == 0)
        {
            return;
        }
        building = true;
        queued.RemoveAll(Unheld);
        Dictionary<string, string> properties = Properties(solution());
        WorkspaceModel? givenBy = workspace();
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each = ProjectModels.Built(givenBy);
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        running = new DesignTimeRound(round, ended.Task);
        // Not background work: only the language server's load waits on it, and a large solution's round takes minutes.
        IdeErrors.Observe(RoundAsync(
            generation,
            folder,
            round,
            priority,
            properties,
            each,
            givenBy,
            ended,
            ending.Token));
    }

    /// <summary>What a project's design-time build depends on beyond the solution's properties, as a key a kept build
    /// carries (<see cref="KeptBuild.Given"/>): the configuration and platform its solution maps it to and what the projects
    /// it reaches are mapped to where it must be told (<see cref="WorkspaceModel.BuiltWith"/>), and what it is run here with,
    /// so a build stands only for the same, whatever is told of others; null for the configuration MSBuild takes.</summary>
    public static string? GivenOf(WorkspaceModel? workspace, string project) =>
        workspace is not null && (workspace with { RunsHere = _ => true }).BuiltWith(project) is var given && (workspace.Build is not null || given.Count > 0) ? ProjectModels.KeyOf(given) : null;

    /// <summary>The global properties the projects are built with at design time under a solution's.</summary>
    public static Dictionary<string, string> Properties(IReadOnlyDictionary<string, string> solution) => new(solution, StringComparer.OrdinalIgnoreCase)
    {
        // What Roslyn's server gives its own build host, so Razor's generated C# is in the builds as it would be there.
        [MSBuildNames.RazorDesignTimeTargets] = Path.Combine(Carried, "Targets", "Microsoft.NET.Sdk.Razor.DesignTime.targets"),
    };

    /// <summary>A test's stand-in for the folder this Passenger carries Roslyn's server in, as another copy of Passenger
    /// lies elsewhere.</summary>
    public static string? CarriedStandIn { get; set; }

    /// <summary>The folder this Passenger carries the files its builds read in (<see cref="CarriedRead"/>): Roslyn's
    /// server's (<see cref="RoslynServerFolder.Carried"/>), or a test's stand-in.</summary>
    internal static string Carried => CarriedStandIn ?? RoslynServerFolder.Carried;

    /// <summary>The solution the projects are built under now, by the path its global properties give.</summary>
    private string? Under() => solution().GetValueOrDefault(MSBuildNames.SolutionPath);

    /// <summary>Builds a round in the host, <paramref name="over"/> once the host has answered for all of it, which it does
    /// only once its build session has ended and the processes it started are gone, or once the folder is let go.</summary>
    private async Task RoundAsync(
        int mine,
        string following,
        List<string> round,
        IReadOnlySet<string>? priority,
        Dictionary<string, string> properties,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? each,
        WorkspaceModel? givenBy,
        TaskCompletionSource over,
        CancellationToken cancel)
    {
        string? configured = workspace()?.Build?.Chosen.Key;
        long began = Stopwatch.GetTimestamp();
        HashSet<string> landed = new(StringComparer.Ordinal);
        try
        {
            ProjectHost host = await BackgroundWork.Run(() => ProjectHosts.ForAsync(following));
            BuildDone done;
            try
            {
                done = await BuildAsync(host, round, round);
            }
            catch (ProjectHostFailed ended) when (ended.HostEnded && !cancel.IsCancellationRequested)
            {
                // Every window shares the host, which another folder's build may have ended: a host started anew builds the rest once.
                List<string> left = Left();
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) building the projects of {following} at design time: {ended.Reason}. The {Numbers.Said(left.Count)} not yet built are asked of a host started anew"));
                // A project whose folder has gone holds no host: it finds no project file there, and fails at once.
                (host, List<string> standing) = await BackgroundWork.Run(async () =>
                    (await ProjectHosts.ForAsync(following), left.Where(p => Directory.Exists(Path.GetDirectoryName(p))).ToList()));
                done = await BuildAsync(host, left, standing);
            }
            if (mine == generation)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Project host (process {host.ProcessId}) built {Numbers.Said(done.Built)} projects of {following} at design time in {Durations.Said(TimeSpan.FromSeconds(done.Seconds))}, {Durations.Said(Stopwatch.GetElapsedTime(began))} after they were asked for"));
                Keep();
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The folder was let go: the host was told to end its round.
        }
        catch (Exception error) when (error is ProjectHostFailed or IOException or UnauthorizedAccessException)
        {
            if (mine == generation)
            {
                string why = error is ProjectHostFailed failed ? failed.Reason : error.Message;
                IdeErrors.Write($"The project host could not build the projects of {following}: {why}");
                foreach (string path in Left())
                {
                    Land(mine, new BuiltProject(path, RawJson.EmptyArray, [], why), configured, given: null);
                }
            }
        }
        finally
        {
            over.TrySetResult();
            if (mine == generation)
            {
                building = false;
                inHost = null;
                running = null;
                Pump();
            }
        }

        Task<BuildDone> BuildAsync(ProjectHost asked, List<string> projects, List<string> watched)
        {
            if (mine == generation)
            {
                inHost = (asked, watched);
            }
            // A retry has only the projects still waiting, in their original order.
            int first = priority is null ? 0 : projects
                .TakeWhile(priority.Contains)
                .Count();

            return asked.BuildAsync(
                projects,
                properties,
                Built,
                cancel,
                each,
                first);

            void Built(BuiltProject built)
            {
                lock (landed)
                {
                    landed.Add(built.Path);
                }
                UiThread.Post(() => Land(mine, built, configured, GivenOf(givenBy, built.Path)));
            }
        }

        List<string> Left()
        {
            lock (landed)
            {
                return [.. round.Where(p => !landed.Contains(p))];
            }
        }
    }

    /// <summary>A project's builds landed, kept only where made under the configuration chosen now (<paramref name="configured"/>),
    /// with what they were given (<paramref name="given"/>, <see cref="GivenOf"/>).</summary>
    private void Land(int mine, BuiltProject built, string? configured, string? given)
    {
        if (mine != generation)
        {
            return;
        }
        if (built.Problem is null && configured == builtConfigured)
        {
            known[built.Path] = KeptBuild.Of(built, given);
            Builds++;
        }
        else
        {
            known.Remove(built.Path);
        }
        MadeChanged?.Invoke();
        if (waiting.Remove(built.Path, out TaskCompletionSource<BuiltProject>? waiter))
        {
            waiter.TrySetResult(built);
        }
    }

    /// <summary>Every build that stands, kept for the folder's next opening.</summary>
    private void Keep()
    {
        unkept = false;
        if (kept is not null && sdk is not null)
        {
            kept.Set(new ProjectBuildCache
            {
                Sdk = sdk,
                Solution = builtUnder,
                Configured = builtConfigured,
                Projects = new(known, StringComparer.Ordinal),
            });
        }
    }

    /// <summary>The server's client's way in: each question crosses to the UI thread, where the builds are.</summary>
    private sealed class Crossing(ProjectBuilds builds) : IProjectFeed
    {
        public Task<FedProjects?> ProjectsAsync(CancellationToken cancel) => UiThread.InvokeAsync(builds.ProjectsAsync);

        public Task<FedProject> InfoAsync(string path, CancellationToken cancel) => UiThread.InvokeAsync(() => builds.InfoAsync(path));

        public IReadOnlyDictionary<string, string>? Restored => Volatile.Read(ref builds.restored);

        public async Task<IDisposable?> RestoresAsync(CancellationToken cancel) => await builds.Restores.TakeAsync(null, cancel).ConfigureAwait(false);

        public async Task<RestoreTurn> RestoredByAsync(IReadOnlyList<string> due)
        {
            (string? folder, WorkspaceModel? open) = await UiThread.InvokeAsync(() => (builds.folder, builds.workspace())).ConfigureAwait(false);
            return folder is null || open is null ? new RestoreTurn(null, [], null)
                : await SolutionRestores.TurnAsync(due, () => ProjectHosts.ForAsync(folder), open, open.Build, builds.Cache).ConfigureAwait(false) with { Away = await FeedReach.AnyAwayAsync(open.RestoreRoot, CancellationToken.None).ConfigureAwait(false) };
        }
    }
}

/// <summary>A folder's projects' design-time builds as the project host last made them, kept in the folder's place in the
/// store so the language server loads them from here as the folder opens again: each with what its builds read, so one
/// whose inputs changed since is built again, and the SDK they were built with.</summary>
public sealed record ProjectBuildCache : IStateDocument<ProjectBuildCache>
{
    public static bool IsSnapshot => true;

    public string? Sdk { get; init; }

    /// <summary>The solution they were built under, whose global properties a project's build may read.</summary>
    public string? Solution { get; init; }

    /// <summary>The build configuration they were built under (Release|Any CPU), null for the one MSBuild takes given none.</summary>
    public string? Configured { get; init; }

    public Dictionary<string, KeptBuild> Projects { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } =
        [StateStore.Unversioned, ForgetWindowsTargeting, ForgetAll, ForgetUnrestored, ForgetUnconfigured, ForgetUnlisted, ForgetUnimplemented, ForgetUntold];

    /// <summary>Every build, kept before a project's build was told what the solution maps the projects it references to
    /// (<see cref="ProjectModels.Built"/>), whose references to a project mapped otherwise read outputs it is not loaded with.</summary>
    private static void ForgetUntold(JsonObject document) => document.Remove("projects");

    /// <summary>Every build, kept before they named the assembly each project reference's reference assembly stands for, by
    /// which the language server finds the sources of a project it does not load (a Unity package's).</summary>
    private static void ForgetUnimplemented(JsonObject document) => document.Remove("projects");

    /// <summary>Every build, kept before they listed the code they made (<see cref="KeptBuild.Made"/>), which the Solution
    /// view and the searches would lack until each was built again for another reason.</summary>
    private static void ForgetUnlisted(JsonObject document) => document.Remove("projects");

    /// <summary>Every build, kept before they stamped the .editorconfig and .globalconfig files looked for over a project's
    /// sources, whose coming or going since would go unseen, the server given the analyzer configs that were there.</summary>
    private static void ForgetUnconfigured(JsonObject document) => document.Remove("projects");

    /// <summary>Builds kept before restore outputs were stamped before the build may lack package references even though
    /// their stamps still hold.</summary>
    private static void ForgetUnrestored(JsonObject document) => document.Remove("projects");

    /// <summary>Every build, kept before they stamped the Directory.Build.props, .targets and Directory.Packages.props
    /// MSBuild looks for above a project and the props and targets a restore writes, which may have come since unseen.</summary>
    private static void ForgetAll(JsonObject document) => document.Remove("projects");

    /// <summary>The builds that failed off Windows for want of EnableWindowsTargeting (NETSDK1100), kept before the host
    /// gave it, are built again.</summary>
    private static void ForgetWindowsTargeting(JsonObject document) => ProjectModelCache.Forget(document, kept => kept["diagnostics"] is JsonArray said
        && said.Any(d => ProjectModelCache.Text(d?["message"])?.Contains(MSBuildNames.EnableWindowsTargeting, StringComparison.Ordinal) == true));

    public ProjectBuildCache Clamped() => this with
    {
        Projects = (Projects ?? []).Where(p => p.Value is { Builds.Length: > 0 }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
    };
}

/// <summary>One project's builds, compressed (Brotli, as Base64: a large solution's command lines repeat themselves many
/// times over), and what they read: the files this Passenger carries apart (<see cref="CarriedRead"/>).</summary>
public sealed record KeptBuild
{
    public string Builds { get; init; } = string.Empty;

    public List<Stamp> Inputs { get; init; } = [];

    public List<CarriedRead> Carried { get; init; } = [];

    /// <summary>The errors and warnings the builds logged, which the server is given again with them.</summary>
    public List<BuildDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>The code the builds wrote under the project's intermediate output for it to compile (<see cref="BuiltProject.Made"/>).</summary>
    public List<EvaluatedItem> Made { get; init; } = [];

    /// <summary>What the builds were given beyond the solution's properties, as a key (<see cref="ProjectBuilds.GivenOf"/>):
    /// they stand only for a project given the same, whose solution maps it and what it references as it did.</summary>
    public string? Given { get; init; }

    public static KeptBuild Of(BuiltProject built, string? given)
    {
        using MemoryStream packed = new();
        using (BrotliStream brotli = new(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            brotli.Write(built.Infos.Utf8.Span);
        }
        List<Stamp> inputs = [];
        List<CarriedRead> carried = [];
        foreach (Stamp input in built.Inputs)
        {
            if (CarriedRead.Of(input) is { } own)
            {
                carried.Add(own);
            }
            else
            {
                inputs.Add(input);
            }
        }
        return new KeptBuild
        {
            Builds = Convert.ToBase64String(packed.ToArray()), Inputs = inputs, Carried = carried, Diagnostics = [.. built.Diagnostics ?? []], Made = [.. built.Made ?? []],
            Given = given,
        };
    }

    /// <summary>Whether everything the builds read is as they found it, the project's packages there as they were or gone as
    /// they were (<paramref name="there"/>, a look's own: <see cref="PackagesThere"/>), which no file the builds read says;
    /// asked off the window's thread, as a large solution's inputs are files by the hundred.</summary>
    public bool Stands(Func<string, bool>? there = null) => Stands(Stamps.Holds, there);

    internal bool Stands(Func<Stamp, bool> holds, Func<string, bool>? there) => Inputs.All(holds) && Carried.All(c => c.Holds())
        && Diagnostics.Any(d => d.PackageGone) == Inputs.Any(i => Path.GetFileName(i.Path) == Assets && RestoredPackages.Gone(i.Path, there ?? PackagesThere()) is not null);

    /// <summary>Whether a package's file is there, for one look over a solution's projects, which share most of their
    /// packages: each asked of the disk once, one whose path may not be asked of it taken as there.</summary>
    internal static Func<string, bool> PackagesThere()
    {
        Dictionary<string, bool> asked = new(StringComparer.Ordinal);
        return file =>
        {
            if (!asked.TryGetValue(file, out bool there))
            {
                asked[file] = there = !FoundPaths.Askable(file) || File.Exists(file);
            }
            return there;
        };
    }

    private const string Assets = "project.assets.json";

    public string Read()
    {
        using BrotliStream brotli = new(new MemoryStream(Convert.FromBase64String(Builds)), CompressionMode.Decompress);
        using StreamReader reader = new(brotli, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

/// <summary>A file this Passenger carries that a project's builds read (the Razor design-time targets), kept by where it
/// lies below the folder carrying it (<see cref="ProjectBuilds.Carried"/>) and its content's hash (SHA-256, null where it
/// was not there), never by where this copy of Passenger lies: a build kept by a Passenger in another folder (an installed
/// one, a build of the source) stands where the file is the same.</summary>
public sealed record CarriedRead(string Path, string? Hash)
{
    /// <summary>A file input of the builds that this Passenger carries, kept by what it is; null for any other.</summary>
    public static CarriedRead? Of(Stamp input) =>
        input is { Folder: false, Head: false, Presence: false } && PathNames.Relative(input.Path, ProjectBuilds.Carried) is { } below
            ? new CarriedRead(below, input.Length < 0 ? null : HashOf(input.Path) ?? string.Empty)
            : null;

    /// <summary>Whether the file this Passenger carries there is what the builds read.</summary>
    public bool Holds() => HashOf(System.IO.Path.Combine(ProjectBuilds.Carried, Path)) == Hash;

    /// <summary>A file's content hash; null where it is not there, empty where it cannot be read, which no hash is.</summary>
    private static string? HashOf(string path)
    {
        try
        {
            using FileStream read = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(read));
        }
        catch (Exception gone) when (gone is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
