using Passenger.App.Aspire;
using Passenger.App.Containers;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>Unit testing in the IDE: the solution's tests shown as their code declares them from the moment
/// it opens, the test projects built and their tests found by a runner, runs of all of them, a chosen few or the ones
/// that failed, results as they come, and a test debugged under Passenger's own debugger. It works in the IDE's own
/// tests and outcomes, through <see cref="ITestRunner"/> (VSTest's and Microsoft.Testing.Platform's, <see cref="TestRunners"/>).
/// A UI-thread object: everything a run says crosses to the UI thread before it changes the tree.</summary>
public sealed class TestController : IAsyncDisposable
{
    private static readonly IReadOnlyList<TestSource> NoSources = [];

    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<Run.BuildOutcome>> build;
    private readonly Func<IReadOnlyList<ProjectModel>> projects;

    /// <summary>The folder's workspace as last read, whose solution's properties MSBuild is given where the tests build.</summary>
    private readonly Func<WorkspaceModel?> workspaceModel;
    private readonly Action<Words> log;
    private readonly Func<string, CancellationToken, Task<ITestRunner>> startRunner;
    private ITestRunner? runner;
    private string? folder;
    private IReadOnlyList<TestNode> lastRun = [];

    /// <summary>Which of <see cref="lastRun"/>'s rows name their tests (<see cref="Choice.Named"/>).</summary>
    private Func<TestNode, bool> lastNamed = NamesItsTests;

    /// <summary>The build, discovery or run under way, which Stop cancels whichever it is.</summary>
    private CancellationTokenSource? stopping;

    /// <summary>Where each test project asked builds its assemblies, with the build configuration chosen then, by the
    /// project as the folder last read it: kept until the folder's projects are read again (a project or props file
    /// changed), which makes them other objects, or another configuration is chosen.</summary>
    private readonly Dictionary<ProjectModel, (BuildChoice? Build, IReadOnlyList<TestAssembly> Assemblies)> resolved = new(ReferenceEqualityComparer.Instance);

    /// <summary>What discovery found in each assembly, by its path, with the assembly's stamp then, or why its tests could not
    /// be found: an assembly not built again since whose tests were found is not asked again.</summary>
    private readonly Dictionary<string, (FileStamp? Stamp, IReadOnlyList<TestItem> Tests, UnfoundTests? Unfound)> discovered = new(StringComparer.Ordinal);

    /// <summary>Those of them whose tests an earlier session's runner found: this one's, which runs only what it found itself, looks
    /// through them as it first runs tests.</summary>
    private readonly HashSet<string> unlooked = new(StringComparer.Ordinal);

    /// <summary>The tests a runner found in the assemblies of the projects it alone finds tests in, by assembly, as the
    /// folder's state keeps them (<see cref="RunnerFoundState"/>): listed at once while an assembly stands as built then.</summary>
    private IReadOnlyDictionary<string, RunnerFound> kept = new Dictionary<string, RunnerFound>(StringComparer.Ordinal);

    /// <summary>How many times the runner was asked to look through built assemblies for their tests, for a test that holds a
    /// look kept from an earlier session.</summary>
    public int RunnerLooks { get; private set; }

    /// <summary>The built assemblies whose tests could not be found when they were last looked for, with why.</summary>
    private IReadOnlyList<UnfoundTests> unfound = [];

    /// <summary>What the runner said of each assembly as it last looked through it, by the assembly's path (<see cref="FoundTests.Said"/>).</summary>
    private readonly Dictionary<string, LookSaid> looks = new(StringComparer.Ordinal);

    /// <summary>Each project's assemblies' tests as last discovered, by project path; a project's list is the same object
    /// until what was found in it changes, so the tree keeps the project as it was.</summary>
    private Dictionary<string, IReadOnlyList<TestSource>> sources = new(StringComparer.Ordinal);

    /// <summary>The tests each test project's code declares, by project path.</summary>
    private IReadOnlyDictionary<string, CodeTests> code = new Dictionary<string, CodeTests>();

    public TestController(TestTree tree, Func<IReadOnlyList<string>, CancellationToken, Task<Run.BuildOutcome>> build, Func<IReadOnlyList<ProjectModel>> projects,
        Func<WorkspaceModel?> workspaceModel, Action<Words> log, Func<string, CancellationToken, Task<ITestRunner>>? startRunner = null)
    {
        Tree = tree;
        this.build = build;
        this.projects = projects;
        this.workspaceModel = workspaceModel;
        this.log = log;
        this.startRunner = startRunner
            ?? ((workspace, _) => Task.FromResult<ITestRunner>(new TestRunners(workspace, declared: Declared, goDotStart: GoDotStartAsync, devices: Devices,
                unity: new UnityTestRunner((project, mode, names, ended, debug, cancel) => UnityRun is { } run ? run(project, mode, names, ended, debug, cancel)
                    : Task.FromResult<Words?>(TestingWords.UnityTestsUnrun), project => projects().FirstOrDefault(p => PathNames.Same(p.Path, project))))));
        Finder.Changed += (_, found) =>
        {
            code = found;
            Load();
            ReadGoDotStarts();
        };
        Finder.Moved += (_, moved) => Tree.Move(moved.Path, moved.Moved);
        Finder.CodeRead += (_, _) => Tree.CheckCode();
        Tree.CodeOf = method => method.FromCode is { Path: { } path } declared ? Finder.CodeOf(path, declared.FullyQualifiedName) : null;
        Load();
    }

    public TestTree Tree { get; }

    /// <summary>Runs a Unity project's tests in the Unity Editor open on it (<see cref="UnityTestRunner"/>); none where no
    /// window links an editor.</summary>
    public UnityTestRun? UnityRun { get; set; }

    /// <summary>Where a GoDotTest game's run of its tests starts, by its project (<see cref="GoDotTests.StartOf"/>); its main
    /// scene where nothing reads the game's scenes.</summary>
    public Func<string, Task<GoDotTests.Start>>? GoDotStartOf { get; set; }

    /// <summary>Where each GoDotTest game's tests start as last read, by project path, which the run actions grey by.</summary>
    private readonly Dictionary<string, GoDotTests.Start> goDotStarts = new(PathNames.Comparer);

    /// <summary>Where a GoDotTest game's tests start, read now and kept for the run actions.</summary>
    private async Task<GoDotTests.Start> GoDotStartAsync(string project)
    {
        GoDotTests.Start start = GoDotStartOf is { } of ? await of(project) : GoDotTests.Start.Main;
        await UiThread.InvokeAsync(() => goDotStarts[project] = start);
        return start;
    }

    /// <summary>Where each GoDotTest game's tests start, read again as the code the tests are found in changes.</summary>
    private void ReadGoDotStarts()
    {
        if (GoDotStartOf is null)
        {
            return;
        }
        foreach (ProjectModel game in projects().Where(GoDotTests.Carried))
        {
            IdeErrors.Observe(GoDotStartAsync(game.Path));
        }
    }

    /// <summary>Why the tests of these methods (every one shown, where none is named) are not run: each is a GoDotTest game's
    /// whose scenes never run its tests, as last read; null where any may run.</summary>
    public Words? NeverRuns(IEnumerable<TestNode>? methods = null)
    {
        UiThread.Check();
        List<string?> games = [.. (methods ?? Tree.Methods).Select(m => m.ProjectPath).Distinct(StringComparer.Ordinal)];
        foreach (string game in games.OfType<string>().Where(g => !goDotStarts.ContainsKey(g) && !reading.Contains(g)))
        {
            // A game not read yet is read now, for the next asking.
            if (GoDotStartOf is not null && projects().FirstOrDefault(p => PathNames.Same(p.Path, game)) is { } project && GoDotTests.Carried(project))
            {
                reading.Add(game);
                IdeErrors.Observe(GoDotStartAsync(game));
            }
        }
        return games.Count > 0 && games.All(p => p is not null && goDotStarts.TryGetValue(p, out GoDotTests.Start? start) && start.Never)
            ? Joined(games.Select(g => Refusals.GoDotTestStart(Path.GetFileNameWithoutExtension(g)!, goDotStarts[g!])).OfType<Words>()) : null;
    }

    /// <summary>The games whose start a read has been begun for, so asking again begins none.</summary>
    private readonly HashSet<string> reading = new(PathNames.Comparer);

    /// <summary>The window's work under way, which a run shows itself in from its first moment to its end, Stop ending it;
    /// null with no window to show it in.</summary>
    public ActionWork? Work { get; init; }

    /// <summary>Why no test project of the folder can be known: its projects are never read while it is not trusted; null
    /// while they are.</summary>
    public Func<Words?> Refused { get; init; } = () => null;

    /// <summary>The run under way as the window shows it.</summary>
    private Working? working;

    /// <summary>The tests the code declares, which the tree shows before any build.</summary>
    public TestFinder Finder { get; } = new();

    /// <summary>Finding or running tests, the build before included: what Stop ends.</summary>
    public bool IsBusy
    {
        get => busy;
        private set
        {
            if (busy != value)
            {
                busy = value;
                // The person's own run takes the tree from continuous testing's.
                continuousShown &= !value;
                BusyChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private bool busy;

    /// <summary>Raised when <see cref="IsBusy"/> changes, for the Unit Tests window's Stop.</summary>
    public event EventHandler? BusyChanged;

    /// <summary>The last run's tally, for the window's status line.</summary>
    public Words Summary { get; private set; } = Words.Verbatim(string.Empty);

    /// <summary>The methods the last run ran, or the run under way runs, each holding that run's results alone.</summary>
    public IReadOnlyList<TestNode> RunMethods { get; private set; } = [];

    /// <summary>The test the last run was of, where it ran no other: the row it was asked for (an example of an outline, a data
    /// row), else its one method, the first of those it is in several target frameworks; null for a run of several.</summary>
    public TestNode? RanAlone => lastRun is [{ Kind: TestNodeKind.Row } row] ? row
        : RunMethods is [{ } first, ..] && (RunMethods.Count == 1 || (first.FullName is not null && RunMethods.All(m => m.FullName == first.FullName))) ? first : null;

    /// <summary>Every outcome the last run told, which its tally counts whatever the tree shows meanwhile (a test renamed
    /// as it ran leaves the tree, its result with it); none while a run is under way.</summary>
    public IReadOnlyList<TestOutcome> RunOutcomes { get; private set; } = [];

    /// <summary>Tests were found or results came in: the gutter's marks follow.</summary>
    public event EventHandler? Changed;

    /// <summary>Something for the status bar.</summary>
    public event EventHandler<Words>? Message;

    /// <summary>A run of tests ended, not stopped: how it ended.</summary>
    public event EventHandler<RunSummary>? Ran;

    /// <summary>A run ended, however: the results of each method it ran that told any, by the method's identity, to keep
    /// for a later session (<see cref="Keep"/>).</summary>
    public event EventHandler<IReadOnlyDictionary<string, KeptRun>>? ResultsToKeep;

    /// <summary>A runner found tests in other builds of the projects it alone finds tests in: every such assembly's, to keep
    /// for a later session in place of what was kept (<see cref="KeepFound"/>).</summary>
    public event EventHandler<IReadOnlyDictionary<string, RunnerFound>>? FoundToKeep;

    /// <summary>Takes the tests a runner found by convention as the folder's state kept them: each assembly's listed at once
    /// while it stands as it was built then, so its runner is asked again only once that build changes.</summary>
    public void KeepFound(IReadOnlyDictionary<string, RunnerFound> found)
    {
        UiThread.Check();
        kept = found;
        if (TakeKept())
        {
            Load();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The test projects whose runner alone finds their tests (<see cref="TestFinder.FoundByRunnerAlone"/>), by path.</summary>
    private HashSet<string> FoundByRunnerAlone() =>
        new(Finder.Projects.Where(p => p.IsTestProject && TestFinder.FoundByRunnerAlone(p)).Select(p => p.Path), PathNames.Comparer);

    /// <summary>Lists the kept tests of each assembly of such a project not looked through since that stands as it was built
    /// when they were found; whether any were.</summary>
    private bool TakeKept()
    {
        if (folder is null || kept.Count == 0)
        {
            return false;
        }
        HashSet<string> alone = FoundByRunnerAlone();
        List<RunnerFound> taken = [];
        foreach ((string path, RunnerFound found) in kept)
        {
            if (alone.Contains(found.Project) && !discovered.ContainsKey(path) && FileStamp.Of(path) == found.Stamp)
            {
                discovered[path] = (found.Stamp, found.Tests, null);
                unlooked.Add(path);
                taken.Add(found);
            }
        }
        if (taken.Count == 0)
        {
            return false;
        }
        Dictionary<string, IReadOnlyList<TestSource>> next = new(sources, StringComparer.Ordinal);
        foreach (IGrouping<string, RunnerFound> project in taken.GroupBy(f => f.Project, PathNames.Comparer))
        {
            next[project.Key] = [.. project.Select(f => new TestSource(f.Framework, f.Tests))];
        }
        sources = next;
        return true;
    }

    /// <summary>Has the folder's state keep what the runner found in the built assemblies of the projects it alone finds tests
    /// in, where any of them was built again since it was kept.</summary>
    private void KeepFoundByRunner(IReadOnlyList<TestAssembly> built)
    {
        HashSet<string> alone = FoundByRunnerAlone();
        Dictionary<string, RunnerFound> now = new(StringComparer.Ordinal);
        foreach (TestAssembly assembly in built.Where(a => alone.Contains(a.Project.Path)))
        {
            if (discovered.TryGetValue(assembly.Path, out (FileStamp? Stamp, IReadOnlyList<TestItem> Tests, UnfoundTests? Unfound) known) && known is { Unfound: null, Stamp: { } stamp })
            {
                now[assembly.Path] = new RunnerFound { Project = assembly.Project.Path, Framework = assembly.Framework, Stamp = stamp, Tests = [.. known.Tests] };
            }
        }
        if (now.Count != kept.Count || now.Any(n => !kept.TryGetValue(n.Key, out RunnerFound? was) || was.Stamp != n.Value.Stamp))
        {
            kept = now;
            FoundToKeep?.Invoke(this, now);
        }
    }

    /// <summary>An earlier session's results, which the tree shows as an earlier run's until each test runs again.</summary>
    public void Keep(IReadOnlyDictionary<string, KeptRun> runs)
    {
        UiThread.Check();
        Tree.Keep(runs);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>How the last run ended; null while one is under way, or when the last was stopped or refused.</summary>
    private RunSummary? ended;

    /// <summary>Asks the container engine before a run of a project that references Testcontainers: why it cannot serve
    /// (not running, no CLI), or the <see cref="EngineVariables.DockerHost"/> of its current context, for a test host that has none set.</summary>
    public Func<CancellationToken, Task<(Words? Problem, string? DockerHost)>>? ContainerEngine { get; set; }

    /// <summary>Asks before a run of a Godot project's tests what its test hosts are given and how its Godot starts
    /// (<see cref="GodotTestRuns.Variables"/>), on a worker.</summary>
    public Func<CancellationToken, Task<GodotTestRuns.Given>>? GodotVariables { get; set; }

    /// <summary>The folders of the workspace's Godot projects, whose GDScript GUT's tests may be in.</summary>
    public Func<IReadOnlyList<string>> GodotFolders { get; init; } = () => [];

    /// <summary>A test to debug: the debugger launches the test host the runner gives and says what process it is.</summary>
    public Func<TestHostStart, Task<int>>? LaunchUnderDebugger { get; set; }

    /// <summary>A Godot run of GUT's or GoDotTest's tests to debug: the debugger starts it as Debug starts its game
    /// (<see cref="ITestDebugLauncher.DebugGameAsync"/>).</summary>
    public Func<TestHostStart, string, int, bool, Action<string>?, Task<Task>>? DebugGame { get; set; }

    /// <summary>A device test project's app to debug where it runs: the debugger starts it as Debug starts an app on its
    /// device (<see cref="ITestDebugLauncher.DebugOnDeviceAsync"/>).</summary>
    public Func<Run.LaunchPlan, Action<string>?, Task<Task>>? DebugOnDevice { get; set; }

    /// <summary>A test to debug in a test host the runner started itself: the debugger attaches to it (with Hot Reload and
    /// its hook where the host was started for them), true once it has.</summary>
    public Func<int, TestHostReload?, RecorderRegion?, Task<bool>>? AttachDebugger { get; set; }

    /// <summary>What a debugged test host is started with to record its calls while recording is on; null while off.</summary>
    public Func<IReadOnlyDictionary<string, string>, (RecorderRegion Region, IReadOnlyDictionary<string, string> Variables)?>? RecorderFor { get; set; }

    /// <summary>What a debugged test host of a test assembly is started with for Hot Reload while the debugger has it on;
    /// null while off.</summary>
    public Func<string, IReadOnlyDictionary<string, string>, TestHostReload?>? ReloadFor { get; set; }

    /// <summary>Starts a project-scoped Aspire endpoint before its test host is launched.</summary>
    public Func<ProjectModel, bool, CancellationToken, Task<AspireTestRun?>>? BeginAspireTest { get; set; }

    /// <summary>Ends only the test hosts debugged by this run.</summary>
    public Func<Task>? EndDebugging { get; set; }

    /// <summary>Where a device test project's tests run, on the target its project runs on; null, where .NET starts every
    /// test host here. Given before the first run, which makes the runner.</summary>
    public DeviceTestHosts? Devices { get; init; }

    internal CancellationToken RunCancellation => stopping?.Token ?? CancellationToken.None;

    /// <summary>Opens a folder's tests, or the same folder's again after its projects were read again: its test projects'
    /// code is read for the tests it declares, and what was discovered in projects no longer there goes. Until a folder
    /// without a solution has been walked for its projects there are none to read, and the window says it is looking.</summary>
    public void Open(string? workspace, bool projectsRead = true)
    {
        UiThread.Check();
        if (workspace != folder && !IsBusy && !listing)
        {
            Forget(workspace);
        }
        if (projectsRead)
        {
            Finder.Scan(workspace, workspace is null ? [] : projects(), workspace is null ? [] : GodotFolders());
        }
        else if (workspace != Finder.Folder)
        {
            Finder.Scan(workspace, []);
        }
        awaitingProjects = !projectsRead;
        Load();
        if (projectsRead)
        {
            ListByRunner();
        }
    }

    private bool awaitingProjects;

    /// <summary>Whether the tests are still being found, as the window's "Looking for tests…" says: the folder's projects
    /// not yet walked, its test projects' files still being read, or the built assemblies of those whose runner alone finds
    /// their tests still being looked through (<see cref="ListByRunner"/>).</summary>
    public bool IsLooking => awaitingProjects || Finder.IsLooking || listing;

    /// <summary>Whether the tests of the projects whose runner alone finds them are being looked for in their built
    /// assemblies (<see cref="ListByRunner"/>).</summary>
    private bool listing;

    /// <summary>The last such look, which a run waits out.</summary>
    private Task listed = Task.CompletedTask;

    /// <summary>Whether a look for those tests was asked for while one was under way, to begin as it ends.</summary>
    private bool listAgain;

    /// <summary>Cancelled as the folder's session ends: a look for tests begun by itself stops.</summary>
    private readonly CancellationTokenSource ending = new();

    /// <summary>Lists the tests of the test projects whose runner alone finds them (<see cref="TestFinder.FoundByRunnerAlone"/>)
    /// as their runner finds them in their assemblies as last built, building nothing and saying nothing: as the folder's
    /// projects are read, and after a build. A project not built keeps saying why its tests are not listed. Nothing is
    /// asked while a run or another look is under way, in a folder not trusted, or where every test project's code names
    /// its tests.</summary>
    public void ListByRunner()
    {
        UiThread.Check();
        // A build landing while a look is under way may have written what that look has passed: one more looks once it ends.
        listAgain |= listing;
        if (folder is not { } workspace || IsBusy || listing || Refused() is not null)
        {
            return;
        }
        HashSet<string> alone = FoundByRunnerAlone();
        if (alone.Count == 0)
        {
            return;
        }
        TakeKept();
        listing = true;
        Load();
        listed = ListAsync(workspace, alone);
        IdeErrors.Observe(listed);
    }

    /// <summary>The look <see cref="ListByRunner"/> begins, held as background work until its tests are listed; one the
    /// folder's projects or their runner could not answer leaves them unlisted, saying why as before.</summary>
    private async Task ListAsync(string workspace, IReadOnlySet<string> scope)
    {
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            await DiscoverCore(workspace, build: false, ending.Token, scope, quiet: true);
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested)
        {
            return;
        }
        catch (Exception unanswered) when (unanswered is IOException or InvalidOperationException)
        {
            IdeLog.Write(IdeLog.Tests, $"The tests their runner alone finds were not listed: {RefusedException.Of(unanswered).English}");
        }
        finally
        {
            listing = false;
            LetGoOfStuck();
        }
        Load();
        Changed?.Invoke(this, EventArgs.Empty);
        if (listAgain)
        {
            listAgain = false;
            ListByRunner();
        }
    }

    /// <summary>Waits out a look for the tests their runner alone finds while one is under way, as a run or a person's look
    /// takes its runner and what it found; with none, goes on at once, so a run's build begins as it is asked.</summary>
    private Task ListedAsync(CancellationToken cancel) => listed.IsCompleted ? Task.CompletedTask : listed.Ended().WaitAsync(cancel);

    /// <summary>Whether a run builds before it starts: the folder has .NET projects, which a game of GDScript alone does not.</summary>
    public bool Builds => projects().Any(p => p.Exists && !p.IsScriptGame);

    /// <summary>Builds, then finds the tests of every test project. Null once found, or what stopped it.</summary>
    public async Task<Words?> DiscoverAsync(string workspace)
    {
        UiThread.Check();
        if (IsBusy)
        {
            return TestingWords.AlreadyRunning;
        }
        IsBusy = true;
        BackgroundWork.Begin();
        using CancellationTokenSource stop = Begin();
        Devices?.Begin(projects(), _ => { });
        try
        {
            await ListedAsync(stop.Token);
            return await DiscoverCore(workspace, build: true, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return Stopped();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            return TestingWords.NotFoundBecause(RefusedException.Of(error));
        }
        finally
        {
            stopping = null;
            IsBusy = false;
            BackgroundWork.End();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Run Until Failure: these rows' tests run again and again, built once, until one fails or Stop is
    /// pressed, each run counted as it goes; the failing run's results stay to read.</summary>
    public Task<Words?> RunUntilFailureAsync(string workspace, IEnumerable<TestNode> rows) => UntilFailureAsync(workspace, new Choice([.. rows], null, null, NamesItsTests));

    /// <summary>Run Until Failure of the methods a match takes once the first run's build has ended
    /// (<see cref="RunMatchingAsync"/>), those same methods run again after, naming those <paramref name="named"/> takes.</summary>
    public Task<Words?> RunUntilFailureAsync(string workspace, Func<TestNode, bool> match, Func<Words?, Words> none, Func<TestNode, bool>? named = null) =>
        UntilFailureAsync(workspace, new Choice(null, Methods(match), none, named ?? NamesNone));

    /// <summary>Run Until Failure of the rows a pick takes (<see cref="RunPickedAsync"/>), each naming its tests.</summary>
    public Task<Words?> RunPickedUntilFailureAsync(string workspace, Func<IReadOnlyList<TestNode>, List<TestNode>> pick, Func<Words?, Words> none) =>
        UntilFailureAsync(workspace, new Choice(null, pick, none, NamesItsTests));

    private async Task<Words?> UntilFailureAsync(string workspace, Choice choice)
    {
        stopRequested = false;
        for (int run = 1; ; run++)
        {
            if (await RunChoiceAsync(workspace, choice, debug: false, build: run == 1, counted: run) is { } problem)
            {
                return problem;
            }
            // As the tree has them since the build, a row it lost taking no result.
            List<TestNode> chosen = [.. lastRun.SelectMany(Now).Distinct()];
            choice = new Choice(chosen, null, null, lastNamed);
            Runs = run;
            if (FirstFailed(chosen) is { } failed)
            {
                Message?.Invoke(this, TestingWords.FailedOnRun(failed.Name, run));
                return null;
            }
            if (ended is { Aborted: true } broken)
            {
                Message?.Invoke(this, broken.Error is { } why ? TestingWords.BrokeOffWhy(run, why) : TestingWords.BrokeOff(run));
                return null;
            }
            if (stopRequested)
            {
                Message?.Invoke(this, TestingWords.StoppedAfter(run));
                return null;
            }
        }
    }

    /// <summary>How many runs the last Run Until Failure made.</summary>
    public int Runs { get; private set; }

    /// <summary>The first of these rows' tests that failed in the last run, if one did.</summary>
    public TestNode? FirstFailed(IEnumerable<TestNode> rows) =>
        rows.SelectMany(r => r.Kind == TestNodeKind.Row ? [r] : r.Methods).FirstOrDefault(m => m.State == TestState.Failed);

    private bool stopRequested;

    /// <summary>Runs tests: these rows' (all when none), after a build and a look for the tests built since, so a test
    /// the code declares runs once it has been built. A method's or a data row's row names its tests, a group's does not
    /// (<see cref="Choice.Named"/>).</summary>
    public Task<Words?> RunAsync(string workspace, IEnumerable<TestNode>? rows = null, bool debug = false, bool build = true, bool cover = false) =>
        RunChoiceAsync(workspace, new Choice(rows?.ToList(), null, null, NamesItsTests), debug, build, null, cover);

    /// <summary>Runs the tree's methods a match takes as they stand once the build and the look for the tests it built have
    /// ended, the test projects' changed files read first: a test written since the tree was last made, or one only a
    /// runner finds, runs with them. <paramref name="none"/> says what is said when it takes none, given why the tests of
    /// the projects concerned could not be found (null where they were); <paramref name="named"/>, which of the methods it
    /// takes it names (<see cref="Choice.Named"/>), none where it is null.</summary>
    public Task<Words?> RunMatchingAsync(string workspace, Func<TestNode, bool> match, Func<Words?, Words> none, bool debug = false, bool cover = false,
        Func<TestNode, bool>? named = null) =>
        RunChoiceAsync(workspace, new Choice(null, Methods(match), none, named ?? NamesNone), debug, build: true, counted: null, cover);

    /// <summary>Runs the rows a pick takes from the tree's methods as they stand once the build and the look for the tests it
    /// built have ended (<see cref="RunMatchingAsync"/>): a data row of a method alone, as an outline's example row, which
    /// names its tests where <paramref name="named"/> (<see cref="Choice.Named"/>).</summary>
    public Task<Words?> RunPickedAsync(string workspace, Func<IReadOnlyList<TestNode>, List<TestNode>> pick, Func<Words?, Words> none, bool named, bool debug = false,
        bool cover = false) =>
        RunChoiceAsync(workspace, new Choice(null, pick, none, named ? NamesItsTests : NamesNone), debug, build: true, counted: null, cover);

    /// <summary>Whether a row names its tests, as a method's and a data row's do where a person chose them.</summary>
    private static bool NamesItsTests(TestNode row) => row.Kind is TestNodeKind.Method or TestNodeKind.Row;

    private static bool NamesNone(TestNode row) => false;

    private static Func<IReadOnlyList<TestNode>, List<TestNode>> Methods(Func<TestNode, bool> match) => methods => [.. methods.Where(match)];

    /// <summary>Runs a choice of tests; with <paramref name="cover"/>, their coverage measured (<see cref="Coverage"/>), which a
    /// debugged run's never is; <paramref name="counted"/>, a run of Run Until Failure, said with its number.</summary>
    private async Task<Words?> RunChoiceAsync(string workspace, Choice choice, bool debug, bool build, int? counted, bool cover = false)
    {
        UiThread.Check();
        if (IsBusy)
        {
            return TestingWords.AlreadyRunning;
        }
        Words Counted(Words said) => counted is { } run ? TestingWords.RunNumbered(run, said) : said;
        IsBusy = true;
        BackgroundWork.Begin();
        holdingWork = true;
        ended = null;
        using CancellationTokenSource stop = Begin();
        working = Work?.Begin(AppActions.RunTests, build ? TestingWords.BuildingProjects : TestingWords.FindingTests);
        using CancellationTokenRegistration stopped = working?.Stopping.Register(stop.Cancel) ?? default;
        Devices?.Begin(projects(), UiThread.Marshal<Words>(stage => working?.Say(stage)));
        // What the run came to, told as its work ends: the tally, or why it did not run.
        (bool Ran, Words Said)? came = null;
        Words? Came(Words? problem)
        {
            came = (problem is null, problem ?? Summary);
            return problem;
        }
        try
        {
            await ListedAsync(stop.Token);
            ReadNow();
            if ((build || runner is null) && await DiscoverCore(workspace, build, stop.Token, ProjectsOf(choice)) is { } problem)
            {
                return Came(problem);
            }
            stop.Token.ThrowIfCancellationRequested();
            List<TestNode>? chosen = choice.Pick is { } pick ? pick(Tree.Methods) : choice.Rows;
            List<TestItem> tests = Chosen(chosen ?? Tree.Methods);
            if (tests.Count == 0)
            {
                Words? missed = MissedIn(chosen, build);
                return Came(choice.None?.Invoke(missed) ?? (chosen is null ? (missed is null ? TestingWords.NoTestsToRun : TestingWords.NoTestsToRunWhy(missed))
                    : missed is null ? TestingWords.NoneOfTheseFound : TestingWords.NoneOfTheseFoundWhy(missed)));
            }
            List<TestNode> methods = [.. tests.Select(Tree.Node).OfType<TestNode>().Select(n => n.Kind == TestNodeKind.Row ? n.Parent! : n).Distinct()];
            // A group's explicit test is left out where its project's explicit option is off, a test not explicit where it is only.
            IReadOnlyDictionary<(string, string?), ExplicitTests> options = await ExplicitOptionsAsync(tests, stop.Token);
            ExplicitTests OptionOf(TestItem test) => options.GetValueOrDefault((test.Project, test.Framework));
            HashSet<TestItem> named = new(chosen is null ? [] : Chosen(chosen.Where(choice.Named)), TestItem.ById);
            List<TestItem> leftOut = [.. tests.Where(t => IsExplicit(t) && !named.Contains(t) && OptionOf(t) == ExplicitTests.Off)];
            List<TestItem> unexplicit = [.. tests.Where(t => !IsExplicit(t) && OptionOf(t) == ExplicitTests.Only)];
            List<TestItem> asked = leftOut.Count + unexplicit.Count == 0 ? tests : [.. tests.Except([.. leftOut, .. unexplicit], TestItem.ById)];
            // A GoDotTest game none of whose scenes runs its tests is said before Godot starts, its start read as it stands.
            foreach (string game in tests.Select(t => t.Project).Distinct(StringComparer.Ordinal).Where(p => projects().Any(m => PathNames.Same(m.Path, p) && GoDotTests.Carried(m))))
            {
                await GoDotStartAsync(game);
            }
            if (NeverRuns(methods) is { } never)
            {
                Summary = Counted(never);
                Message?.Invoke(this, Summary);
                return Came(never);
            }
            HashSet<string> containerized = [.. projects().Where(p => p.Packages.Any(n => n.Name.StartsWith("Testcontainers", StringComparison.OrdinalIgnoreCase)))
                .Select(p => p.Path).Where(p => tests.Any(t => t.Project == p))];
            string? dockerHost = null;
            if (containerized.Count > 0 && ContainerEngine is { } engine)
            {
                // Testcontainers' own words for a missing engine are a page per test; the engine's state says it once.
                working?.Say(TestingWords.CheckingEngine);
                (Words? engineProblem, dockerHost) = await engine(stop.Token);
                if (engineProblem is not null)
                {
                    Words said = Counted(TestingWords.EngineProblem(engineProblem));
                    Summary = said;
                    Message?.Invoke(this, said);
                    return Came(said);
                }
            }
            // The C# games' tests and GUT's of each Godot project (its project.godot), which run on Godot.
            HashSet<string> csharp = [.. projects().Where(p => p.GodotFolder is not null && !p.IsScriptGame).Select(p => p.Path).Where(p => tests.Any(t => t.Project == p))];
            HashSet<string> games = [.. csharp, .. tests.Where(t => t.Framework == GutScripts.Framework).Select(t => t.Project)];
            IReadOnlyDictionary<string, string> godot = new Dictionary<string, string>();
            GodotStart? godotStart = null;
            if (games.Count > 0 && GodotVariables is { } godotOf)
            {
                (godot, Words? noCSharp, godotStart) = await godotOf(stop.Token);
                if (noCSharp is not null && csharp.Count > 0)
                {
                    log(noCSharp);
                }
            }
            lastRun = chosen ?? [];
            lastNamed = choice.Named;
            RunMethods = methods;
            RunOutcomes = [];
            CoverageRun? coverage = cover && !debug ? await BackgroundWork.Run(CoverageRun.Begin, stop.Token) : null;
            working?.Say(Counted(TestingWords.RunningTestsGoing(tests.Count)));
            DateTimeOffset began = DateTimeOffset.Now;
            Tree.Begin(tests);
            RunSummary? summary = null;
            List<AspireTestRun> aspireRuns = [];
            try
            {
                Changed?.Invoke(this, EventArgs.Empty);
                Message?.Invoke(this, Counted(TestingWords.RunningTests(tests.Count)));
                HashSet<TestOutcome> applied = new(ReferenceEqualityComparer.Instance);
                void Apply(IReadOnlyList<TestOutcome> outcomes) => Tree.Apply(outcomes.Where(applied.Add));
                IReadOnlyList<TestOutcome> leftOutcomes = RunSummary.LeftOut(leftOut, unexplicit);
                Apply(leftOutcomes);
                // Each test project's tests run with its launch profile's environment, so projects whose differ run apart.
                Dictionary<string, IReadOnlyDictionary<string, string>> environments = tests.Select(t => t.Project).Distinct(StringComparer.Ordinal)
                    .ToDictionary(p => p, p => containerized.Contains(p) ? WithDockerHost(EnvironmentOf(p), dockerHost) : EnvironmentOf(p), StringComparer.Ordinal);
                foreach (TestAssembly undrawn in environments.Keys.SelectMany(ResolvedOf).Where(a => TestFrames.Draws(a.Path) && !TestFrames.GoesInto(a.Path)))
                {
                    log(Run.LaunchWords.BuiltWithoutHooks(without: "frames", program: undrawn.Project.Name));
                }
                foreach (string game in games)
                {
                    environments[game] = GodotTestRuns.With(environments[game], godot);
                }
                if (BeginAspireTest is { } beginAspire)
                {
                    foreach (string path in environments.Keys.ToArray())
                    {
                        ProjectModel? project = ResolvedOf(path).FirstOrDefault()?.Project;
                        if (project is not null && await beginAspire(project, debug, stop.Token) is { } aspire)
                        {
                            aspireRuns.Add(aspire);
                            Dictionary<string, string> environment = new(environments[path], StringComparer.Ordinal);
                            environment.Remove(AspireVariables.DebugSessionCertificate);
                            foreach ((string name, string value) in aspire.Environment)
                            {
                                environment[name] = value;
                            }
                            environments[path] = environment;
                        }
                        stop.Token.ThrowIfCancellationRequested();
                    }
                }
                foreach (IGrouping<string, (TestItem Test, IReadOnlyDictionary<string, string> Environment)> group in asked
                    .Select(t => (Test: t, Environment: environments[t.Project]))
                    .GroupBy(t => string.Join('\n', t.Environment.Select(v => $"{v.Key}={v.Value}")), StringComparer.Ordinal))
                {
                    foreach (List<TestItem> its in Requests([.. group.Select(t => t.Test)], OptionOf))
                    {
                        if (summary is { Canceled: true })
                        {
                            break;
                        }
                        Task<RunSummary> Run() => runner!.RunAsync(
                            its,
                            UiThread.Marshal<IReadOnlyList<TestOutcome>>(Apply),
                            log: UiThread.Marshal(log),
                            debugger: debug ? new DebugLauncher(this) : null,
                            environment: group.First().Environment,
                            godot: godotStart,
                            coverage: coverage,
                            cancel: stop.Token);
                        RunSummary part = await PuttingBackAsync(GdUnit4Installs(its), Run);
                        summary = summary is null ? part : summary.And(part);
                    }
                }
                // Every test chosen may be one left out.
                summary ??= new RunSummary(TimeSpan.Zero, false, false, null);
                // A runner may tell an outcome on another thread behind the run's end: every one is in before the end is.
                Apply(summary.Outcomes);
                // Each test asked that told no result is shown not run, saying why.
                summary = summary.Accounted(tests, leftOutcomes);
                Apply(summary.Outcomes);
            }
            finally
            {
                // However the run ends, a runner's failure included, what it began and never heard of is no longer running.
                Tree.End();
                Keep(methods, began);
                await Task.WhenAll(aspireRuns.Select(aspire => aspire.DisposeAsync().AsTask()));
            }
            RunOutcomes = summary.Outcomes;
            Words tally = summary.Tally();
            if (coverage is not null)
            {
                working?.Say(Counted(TestingWords.ReadingCoverage));
                Action<Words> said = UiThread.Marshal(log);
                (Editors.OpenTexts texts, DateTime at) = read;
                CoverageReport report = await BackgroundWork.Run(() =>
                {
                    CoverageReport measured = coverage.Read(said);
                    measured.Measured = AsRead(measured, texts, at);
                    return measured;
                });
                Measured(report, coverage.Unmeasured);
                tally = Clauses.Then(tally, report.Said);
            }
            Summary = Counted(MissedIn(chosen, build) is { } unseen ? Clauses.Then(tally, unseen) : tally);
            Message?.Invoke(this, Summary);
            if (!summary.Canceled)
            {
                ended = summary;
                Ran?.Invoke(this, summary);
            }
            return Came(null);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return Came(Stopped());
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            return Came(TestingWords.CouldNotRun(RefusedException.Of(error)));
        }
        finally
        {
            try
            {
                if (debug && EndDebugging is { } endDebugging)
                {
                    await endDebugging();
                }
            }
            finally
            {
                LetGoOfStuck();
                stopping = null;
                IsBusy = false;
                if (came is { } told)
                {
                    working?.Tell(told.Ran, told.Said);
                }
                working?.Dispose();
                working = null;
                ReleaseWork();
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>The Godot projects GdUnit4's adapter will write its test runner into for these tests, its headless editor
    /// run on each then: the C# games' whose tests VSTest runs where the runner is not there yet. A worker's look at each.</summary>
    private Task<List<string>> GdUnit4Installs(IReadOnlyList<TestItem> tests)
    {
        List<string> games = [.. projects().Where(p => p is { IsTestProject: true, IsScriptGame: false, GodotFolder: not null } && tests.Any(t => t.Project == p.Path))
            .Select(p => p.GodotFolder!).Distinct(PathNames.Comparer)];
        return games.Count == 0 ? Task.FromResult(games) : BackgroundWork.Run(() => games.Where(g => !File.Exists(GdUnit4Settings.RunnerScene(g))).ToList());
    }

    /// <summary>A run, what a headless editor writes over in each of these Godot projects as it runs put back once it ends.</summary>
    private static async Task<RunSummary> PuttingBackAsync(Task<List<string>> projects, Func<Task<RunSummary>> run)
    {
        Func<Task<RunSummary>> kept = run;
        foreach (string project in await projects)
        {
            Func<Task<RunSummary>> inner = kept;
            kept = () => Godot.GodotScripts.PuttingBackAsync(project, inner);
        }
        return await kept();
    }

    /// <summary>Tells the results the run's methods told, those of a method shown under two groups once.</summary>
    private void Keep(IReadOnlyList<TestNode> methods, DateTimeOffset began)
    {
        Dictionary<string, KeptRun> runs = new(StringComparer.Ordinal);
        foreach (TestNode method in methods)
        {
            if (method.Identity?.Kept is { } identity && !runs.ContainsKey(identity) && method.Results.Any(r => r.Earlier is null))
            {
                runs[identity] = KeptRun.Of(method.Results, began, method.RanCode);
            }
        }
        if (runs.Count > 0)
        {
            ResultsToKeep?.Invoke(this, runs);
        }
    }

    /// <summary>A run under the debugger may stop for as long as the person looks: from the debugger's start it is the
    /// session's, not work a screenshot waits out.</summary>
    private void ReleaseWork()
    {
        if (holdingWork)
        {
            holdingWork = false;
            BackgroundWork.End();
        }
    }

    private bool holdingWork;

    /// <summary>Whether continuous testing's run shows in the tree: from its begin to its end, unless the person's own run
    /// began meanwhile, which the tree is then the person's.</summary>
    private bool continuousShown;

    /// <summary>The tests continuous testing found in its own build of a project, shown as found where no look of the
    /// person's runs has found the project's yet; one that has stands, as their runs find them again.</summary>
    public void FoundContinuously(string project, IReadOnlyList<TestSource> found)
    {
        UiThread.Check();
        if (IsBusy || sources.ContainsKey(project))
        {
            return;
        }
        sources = new(sources, StringComparer.Ordinal) { [project] = found };
        Load();
    }

    /// <summary>Continuous testing's run of these tests as it begins, shown running in the tree as the person's own runs are;
    /// false, showing nothing, while the person's own run is under way.</summary>
    public bool BeginContinuous(IReadOnlyList<TestItem> tests)
    {
        UiThread.Check();
        if (IsBusy)
        {
            return false;
        }
        continuousShown = true;
        Tree.Begin(tests);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Continuous testing's outcomes as they come, while its run shows in the tree.</summary>
    public void ApplyContinuous(IReadOnlyList<TestOutcome> outcomes)
    {
        UiThread.Check();
        if (continuousShown)
        {
            Tree.Apply(outcomes);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Continuous testing's run ended, however: what it began and never heard of is no longer running, and the
    /// results its methods told are kept for a later session, as a run of the person's are.</summary>
    public void EndContinuous(IReadOnlyList<TestItem> tests, DateTimeOffset began)
    {
        UiThread.Check();
        if (continuousShown)
        {
            Tree.End();
            Keep([.. tests.Select(Tree.Node).OfType<TestNode>().Select(n => n.Kind == TestNodeKind.Row ? n.Parent! : n).Distinct()], began);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        continuousShown = false;
    }

    /// <summary>The last coverage measured, by the last run with coverage; null before one, or once cleared.</summary>
    public CoverageReport? Coverage { get; private set; }

    /// <summary>What the last coverage measured left out, each with why.</summary>
    public IReadOnlyList<Words> Unmeasured { get; private set; } = [];

    /// <summary>The coverage measured changed: a run with coverage ended, or it was cleared.</summary>
    public event EventHandler? CoverageChanged;

    /// <summary>The open files' texts as the editor has them; none without a window.</summary>
    public Func<Editors.OpenTexts> OpenTexts { get; init; } = () => Editors.OpenTexts.None;

    /// <summary>The open files' texts as the tests' build read them, or as the run began where nothing was built, and when.</summary>
    private (Editors.OpenTexts Texts, DateTime At) read = (Editors.OpenTexts.None, DateTime.MinValue);

    private void ReadNow()
    {
        read = (OpenTexts(), DateTime.UtcNow);
        codeRead = code;
    }

    /// <summary>The tests each project's code declared as the last run began, which its build is made of.</summary>
    private IReadOnlyDictionary<string, CodeTests> codeRead = new Dictionary<string, CodeTests>();

    /// <summary>The files a report names as they were measured: an open one's text as it was read, any other's the disk's where nothing wrote it
    /// since. A worker's.</summary>
    private static Dictionary<string, MeasuredFile> AsRead(CoverageReport report, Editors.OpenTexts texts, DateTime at)
    {
        Dictionary<string, MeasuredFile> files = new(PathNames.Comparer);
        foreach ((string path, IReadOnlyList<CoveredLine> lines) in report.Files)
        {
            if ((texts.Open(path) ?? (FileStamp.WrittenAt(path) <= at ? texts.TextOf(path) : null)) is { } text)
            {
                Lsp.ServerLines? compiled = CSharp.ServerPlaces.Compiled(path, text);
                files[path] = new MeasuredFile(CoverageReport.Placed(lines, compiled), TestReachState.LinesOf(text.ToString()), compiled);
            }
        }
        return files;
    }

    /// <summary>Takes a run's coverage in, what it left out said in the run's output.</summary>
    private void Measured(CoverageReport report, IReadOnlyList<Words> unmeasured)
    {
        foreach (Words why in unmeasured)
        {
            log(why);
        }
        Coverage = report;
        Unmeasured = unmeasured;
        CoverageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lets go of the coverage measured, its marks with it.</summary>
    public void ClearCoverage()
    {
        UiThread.Check();
        if (Coverage is null)
        {
            return;
        }
        Coverage = null;
        Unmeasured = [];
        CoverageChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The last run's tests again, after a build.</summary>
    public Task<Words?> RerunAsync(string workspace) =>
        lastRun.Count == 0 ? RunAsync(workspace) : RunChoiceAsync(workspace, new Choice([.. lastRun], null, null, lastNamed), debug: false, build: true, counted: null);

    /// <summary>The tests that failed in their last run again, after a build; none failed is said to the action that asked.</summary>
    public Task<Words?> RerunFailedAsync(string workspace)
    {
        List<TestNode> failed = [.. Tree.Methods.Where(m => m.State == TestState.Failed)];
        if (failed.Count == 0)
        {
            ActionWork.Tell(false, TestingWords.NoneFailed);
            return Task.FromResult<Words?>(TestingWords.NoneFailed);
        }
        return RunAsync(workspace, failed);
    }

    /// <summary>Stops what is under way, whichever step it is at: the build, finding where the tests build, finding
    /// them, or running them (what has run keeps its result).</summary>
    public void Stop()
    {
        UiThread.Check();
        stopRequested = true;
        stopping?.Cancel();
    }

    /// <summary>Ends the runner on a worker thread, since its end waits for its process; it needs no UI thread, so the
    /// process can wait for it once the window's loop has stopped.</summary>
    public ValueTask DisposeAsync()
    {
        UiThread.Check();
        ending.Cancel();
        ITestRunner? closing = runner;
        runner = null;
        // Not held: the window's end waits for it with no UI thread to come back to (MainWindow.Ended).
        return closing is null ? ValueTask.CompletedTask : new ValueTask(BackgroundWork.Unheld(closing.Dispose));
    }

    /// <summary>The tests these rows run: a method's or a group's tests as a runner found them, a data row's own (its
    /// method's for a row its run made); none of a method no runner has found. A row no longer in the tree (a method found
    /// again for each of its project's frameworks, a test the tree showed again) runs as the tree's rows of its test now.</summary>
    private List<TestItem> Chosen(IEnumerable<TestNode> rows)
    {
        List<TestItem> tests = [];
        HashSet<TestItem> seen = new(TestItem.ById);
        foreach (TestNode row in rows.SelectMany(Now))
        {
            IEnumerable<TestItem> its = row.Kind == TestNodeKind.Row ? row.Item is { } item ? [item] : row.Parent!.Items : row.Methods.SelectMany(m => m.Items);
            tests.AddRange(its.Where(seen.Add));
        }
        return tests;
    }

    /// <summary>The requests a runner is asked these tests in: those explicit apart from the rest where a test of their
    /// project, as built for its framework, is not, as their framework runs an explicit test only beside other explicit tests,
    /// unless the project's explicit option (<paramref name="option"/>) runs them beside the rest.</summary>
    private List<List<TestItem>> Requests(List<TestItem> tests, Func<TestItem, ExplicitTests> option)
    {
        HashSet<(string, string?)> mixed = [.. tests.Where(t => !IsExplicit(t)).Select(t => (t.Project, t.Framework))];
        List<TestItem> apart = [.. tests.Where(t => IsExplicit(t) && option(t) == ExplicitTests.Off && mixed.Contains((t.Project, t.Framework)))];
        return apart.Count == 0 ? [tests] : [[.. tests.Except(apart, TestItem.ById)], apart];
    }

    /// <summary>The explicit option of each project among these tests, as built for their framework (<see cref="TestAssemblies.ExplicitOf"/>),
    /// read off the window's thread from the assemblies last found.</summary>
    private Task<IReadOnlyDictionary<(string, string?), ExplicitTests>> ExplicitOptionsAsync(IReadOnlyList<TestItem> tests, CancellationToken cancel)
    {
        List<((string, string?) Key, TestAssembly Assembly)> built = [.. tests.Select(t => (t.Project, t.Framework)).Distinct()
            .Select(key => (Key: key, Assembly: ResolvedOf(key.Project).FirstOrDefault(a => key.Framework is null || a.Framework == key.Framework)))
            .Where(b => b.Assembly is not null).Select(b => (b.Key, b.Assembly!))];
        return BackgroundWork.Run(() => (IReadOnlyDictionary<(string, string?), ExplicitTests>)built.ToDictionary(b => b.Key, b => TestAssemblies.ExplicitOf(b.Assembly)), cancel);
    }

    /// <summary>Whether a runner's test is one its code marks explicit, as the tree's method of it was read from the code.</summary>
    private bool IsExplicit(TestItem test) =>
        Tree.Node(test) is { } node && (node.Kind == TestNodeKind.Row ? node.Parent : node)?.FromCode?.Explicit == true;

    /// <summary>A row as the tree has it now: itself while it is in the tree; once gone, a method's or data row's test under
    /// the tree's methods of the same project and full name (its own framework's alone when it had one and that is there).</summary>
    private IEnumerable<TestNode> Now(TestNode row)
    {
        if (!row.Gone)
        {
            return [row];
        }
        if (row.Kind is not (TestNodeKind.Method or TestNodeKind.Row))
        {
            // A group keeps the methods it held as it left the tree.
            return row.Methods.SelectMany(Now).Distinct();
        }
        TestNode? method = row.Kind == TestNodeKind.Method ? row : row.Parent;
        if (method is not { FullName: { } name, ProjectPath: { } project })
        {
            return [];
        }
        List<TestNode> same = [.. Tree.Methods.Where(m => !m.Gone && m.FullName == name && m.ProjectPath is { } its && PathNames.Same(its, project))];
        if (method.Framework is { } framework && same.Where(m => m.Framework == framework).ToList() is { Count: > 0 } its)
        {
            same = its;
        }
        return row.Kind == TestNodeKind.Row ? same.SelectMany(m => m.Children.Where(c => c.Name == row.Name)) : same;
    }

    /// <summary>The tree for the test projects: each one's tests from its code and from what was discovered in it, and
    /// what the window says while it has none.</summary>
    private void Load()
    {
        IReadOnlyList<ProjectModel> tests = Finder.Projects;
        // A Godot project's GUT tests under its game's name, the GDScript said where its C# project's tests share it.
        Tree.Load([.. tests.Select(p => new ProjectTests(p.Path, NameOf(p, tests), code.GetValueOrDefault(p.Path) ?? CodeTests.None, sources.GetValueOrDefault(p.Path) ?? NoSources)
        {
            DeclaredFramework = p.TargetFrameworks is [{ } only] && !only.Contains('$', StringComparison.Ordinal) ? only : null,
        })]);
        Words? unlisted = folder is null || IsLooking || tests.Count == 0 ? null : ListedOnceRun();
        Tree.EmptyOffer = unlisted is null ? null : (AppActions.RunAllTests, ActionTitles.RunAllTests);
        Tree.EmptyText = folder is null ? TestingWords.OpenForTests
            : IsLooking ? TestingWords.LookingForTests
            : tests.Count == 0 ? Refused() ?? TestingWords.NoTestProjectsYet
            : unlisted ?? TestingWords.NoTestsYet;
    }

    /// <summary>Why the test projects that find their tests by convention list none (<see cref="TestFinder.FoundByRunnerAlone"/>):
    /// their runner lists them once they run, as their code names none; null where every test project's code names its tests.</summary>
    public Words? ListedOnceRun()
    {
        UiThread.Check();
        List<string> alone = [.. Finder.Projects.Where(TestFinder.FoundByRunnerAlone).Select(p => Path.GetFileNameWithoutExtension(p.Path))];
        return alone.Count == 0 ? null : TestingWords.ListedOnceRun(Plural.Listed(Words.Names(alone)));
    }

    private static string NameOf(ProjectModel project, IReadOnlyList<ProjectModel> tests)
    {
        string name = project.IsScriptGame ? project.Name : Path.GetFileNameWithoutExtension(project.Path);
        return project.IsScriptGame && tests.Any(p => !p.IsScriptGame && Path.GetFileNameWithoutExtension(p.Path) == name) ? $"{name} (GDScript)" : name;
    }

    /// <summary>Lets go of another folder's runner and what was discovered in it.</summary>
    private void Forget(string? workspace)
    {
        runner?.Dispose();
        runner = null;
        discovered.Clear();
        unlooked.Clear();
        unfound = [];
        sources = new(StringComparer.Ordinal);
        resolved.Clear();
        folder = workspace;
    }

    private CancellationTokenSource Begin()
    {
        CancellationTokenSource stop = new();
        stopping = stop;
        return stop;
    }

    /// <summary>What the window says of a run stopped before its tests ran; a build stopped says so itself.</summary>
    private Words Stopped()
    {
        LetGoOfStuck();
        Message?.Invoke(this, TestingWords.Stopped);
        return TestingWords.Stopped;
    }

    /// <summary>Ends a runner that cannot be asked again (one stopped that never said it had), its test hosts with it, off
    /// the window's thread; the next finds every assembly's tests again, which only it can run.</summary>
    private void LetGoOfStuck()
    {
        if (runner is { IsUsable: false } stuck)
        {
            runner = null;
            discovered.Clear();
            unlooked.Clear();
            IdeErrors.Observe(BackgroundWork.Unheld(stuck.Dispose));
        }
    }

    /// <summary>Builds the test projects of <paramref name="scope"/> (every one for null) and what they reference, where
    /// <paramref name="build"/> asks, then finds their tests, those of the rest kept as last found. Null once found, or what
    /// stopped it. A <paramref name="quiet"/> look, nobody's asking, says nothing and starts no runner where nothing is built.</summary>
    private async Task<Words?> DiscoverCore(string workspace, bool build, CancellationToken cancel, IReadOnlySet<string>? scope = null, bool quiet = false)
    {
        Action<Words> said = quiet ? _ => { } : log;
        bool Within(ProjectModel project) => scope is null || scope.Contains(project.Path);
        Task<Run.BuildOutcome> BuiltAsync(IReadOnlyList<string> building)
        {
            Task<Run.BuildOutcome> built = this.build(building, cancel);
            // Begun, the build has saved every file, which it reads as it is now.
            ReadNow();
            return built;
        }
        (IReadOnlyList<ProjectModel> every, List<(ProjectModel Project, string Framework)> declaring) = Testing();
        // A game of GDScript alone has nothing to build for GUT's tests.
        if (build && Building([.. every.Where(Within), .. declaring.Select(d => d.Project).Where(Within)]) is { Count: > 0 } building
            && await BuiltAsync(building) is { Succeeded: false } unbuilt)
        {
            return unbuilt.Message;
        }
        cancel.ThrowIfCancellationRequested();
        if (build)
        {
            working?.Say(TestingWords.FindingTests);
        }
        if (folder != workspace)
        {
            Forget(workspace);
        }
        // Read again: the build may have read the projects as written.
        (every, declaring) = Testing();
        if (every.Count == 0 && declaring.Count == 0)
        {
            sources = new(StringComparer.Ordinal);
            Load();
            return TestingWords.NoTestProjects;
        }
        IReadOnlyList<ProjectModel> tests = [.. every.Where(Within)];
        declaring = [.. declaring.Where(d => Within(d.Project))];
        IReadOnlyList<TestAssembly> assemblies = tests.Count == 0 ? [] : await Assemblies(tests, workspace, said, cancel);
        List<TestAssembly> built = [];
        List<UnfoundTests> elsewhere = [];
        foreach (TestAssembly assembly in assemblies)
        {
            // .NET Framework's test hosts run only on Windows: elsewhere its tests are missed, saying why.
            if (!OperatingSystem.IsWindows() && FrameworkNames.IsNetFramework(assembly.Framework))
            {
                elsewhere.Add(new UnfoundTests(assembly, ProjectWords.NetFrameworkOnWindowsAlone(assembly.Framework)));
            }
            else if (File.Exists(assembly.Path))
            {
                built.Add(assembly);
            }
            else
            {
                said(TestingWords.NotBuilt(Words.Verbatim(assembly.Project.Name), Words.Verbatim(Path.GetFileName(assembly.Path)), Words.Verbatim(assembly.Framework)));
            }
        }
        if (quiet && built.Count == 0)
        {
            return null;
        }
        // The build may have taken in files the folder's watcher has yet to tell of: their tests are read as built.
        await Finder.CatchUpAsync();
        cancel.ThrowIfCancellationRequested();
        // Only what was built again since it was last looked through, or could not be, is looked through again.
        Dictionary<string, FileStamp?> stamps = built.ToDictionary(a => a.Path, a => FileStamp.Of(a.Path), StringComparer.Ordinal);
        List<TestAssembly> stale = [.. built.Where(a => !discovered.TryGetValue(a.Path, out (FileStamp? Stamp, IReadOnlyList<TestItem> Tests, UnfoundTests? Unfound) known)
            || known.Stamp != stamps[a.Path] || known.Unfound is not null || !quiet && unlooked.Contains(a.Path))];
        // A run takes the runner whatever it finds stale; a quiet look starts it only to look.
        if (stale.Count > 0 || !quiet)
        {
            runner ??= await startRunner(workspace, cancel);
        }
        if (stale.Count > 0 && runner is { } looking)
        {
            RunnerLooks++;
            FoundTests found = await looking.DiscoverAsync(
                [.. stale.Select(a => a with { Declared = new DeclaredLines(code.GetValueOrDefault(a.Project.Path) ?? CodeTests.None) })], UiThread.Marshal(said), cancel);
            Dictionary<string, UnfoundTests> notFound = found.Unfound.ToDictionary(u => u.Assembly.Path, StringComparer.Ordinal);
            Dictionary<(string, string?), List<TestItem>> byAssembly = [];
            foreach (TestItem test in found.Tests)
            {
                if (!byAssembly.TryGetValue((test.Project, test.Framework), out List<TestItem>? its))
                {
                    byAssembly[(test.Project, test.Framework)] = its = [];
                }
                its.Add(test);
            }
            foreach (TestAssembly assembly in stale)
            {
                unlooked.Remove(assembly.Path);
                discovered[assembly.Path] = (stamps[assembly.Path], byAssembly.GetValueOrDefault((assembly.Project.Path, assembly.Framework)) ?? [],
                    notFound.GetValueOrDefault(assembly.Path));
                looks.Remove(assembly.Path);
                if (found.Said.TryGetValue(assembly.Path, out LookSaid? heard))
                {
                    looks[assembly.Path] = heard;
                }
            }
        }
        unfound = [.. unfound.Where(u => !Within(u.Assembly.Project)), .. built.Select(a => discovered[a.Path].Unfound).OfType<UnfoundTests>(), .. elsewhere];
        cancel.ThrowIfCancellationRequested();
        // The tests of projects this run neither built nor looked through stay as last found.
        Dictionary<string, IReadOnlyList<TestSource>> next = scope is null ? new(StringComparer.Ordinal)
            : new(sources.Where(s => !scope.Contains(s.Key)), StringComparer.Ordinal);
        foreach (IGrouping<string, TestAssembly> project in built.GroupBy(a => a.Project.Path))
        {
            List<TestSource> now = [.. project.Select(a => new TestSource(a.Framework, discovered[a.Path].Tests))];
            next[project.Key] = sources.TryGetValue(project.Key, out IReadOnlyList<TestSource>? was)
                && was.Select(s => (s.Framework, s.Tests)).SequenceEqual(now.Select(s => (s.Framework, s.Tests))) ? was : now;
        }
        // GUT's and GoDotTest's tests are the code's, told as found by their runners.
        foreach ((ProjectModel project, string framework) in declaring)
        {
            List<TestItem> found = [.. Declared(project.Path).Select(t => t with { Framework = framework })];
            next[project.Path] = sources.TryGetValue(project.Path, out IReadOnlyList<TestSource>? was) && was is [{ } known] && known.Tests.SequenceEqual(found)
                ? was : [new TestSource(framework, found)];
        }
        sources = next;
        Load();
        KeepFoundByRunner(built);
        int count = built.Sum(a => discovered[a.Path].Tests.Count) + declaring.Sum(d => next[d.Project.Path][0].Tests.Count);
        int projectCount = built.Where(a => discovered[a.Path].Unfound is null).Select(a => a.Project).Distinct().Count() + declaring.Count;
        if (!quiet)
        {
            Message?.Invoke(this, UnfoundIn(null) is { } missed ? Clauses.Then(TestingWords.Found(count, projectCount), missed) : TestingWords.Found(count, projectCount));
        }
        return null;
    }

    /// <summary>Why the tests of these rows' projects (every test project's, for no rows or rows of no project) could not be
    /// found in their built assemblies when last looked for; null where all were.</summary>
    private Words? UnfoundIn(IReadOnlyList<TestNode>? rows)
    {
        HashSet<string> projects = new(rows?.SelectMany(r => r.Kind == TestNodeKind.Row ? r.Parent?.Methods ?? [] : r.Methods)
            .Select(m => m.ProjectPath).OfType<string>() ?? [], PathNames.Comparer);
        List<UnfoundTests> said = [.. unfound.Where(u => projects.Count == 0 || projects.Contains(u.Assembly.Project.Path))];
        return said.Count == 0 ? null : Joined(said.Select(u => Refusals.TestsNotFound(Path.GetFileName(u.Assembly.Path), u.Assembly.Framework, u.Why)));
    }


    /// <summary>What a run of these rows (every test for none) went without: the assemblies whose tests could not be found
    /// (<see cref="UnfoundIn"/>), and the tests the code declares that a runner looking through what was just
    /// <paramref name="built"/> of it did not find.</summary>
    private Words? MissedIn(IReadOnlyList<TestNode>? rows, bool built) =>
        Joined(((Words?[])[UnfoundIn(rows), .. built ? Undiscovered(rows ?? Tree.Methods) : []]).OfType<Words>());

    /// <summary>The tests of these rows a project's code declares and its runner found in none of its assemblies, how many of
    /// each project, with what the runner said of it. Nothing of a project a target of which was not looked through, as they may
    /// be that one's; of one whose run settings leave tests out; nor of an explicit test, or one written since the run began.</summary>
    private IEnumerable<Words> Undiscovered(IReadOnlyList<TestNode> rows)
    {
        ILookup<string, TestNode> declared = rows.SelectMany(Now).SelectMany(r => r.Kind == TestNodeKind.Row ? [r.Parent!] : r.Methods)
            .Where(m => m is { Items.Count: 0, FromCode.Explicit: false }).Distinct().ToLookup(m => m.FromCode!.Project, StringComparer.Ordinal);
        foreach (IGrouping<string, TestNode> its in declared)
        {
            List<TestAssembly> assemblies = [.. ResolvedOf(its.Key).DistinctBy(a => a.Path)];
            if (assemblies.Count == 0 || projects().FirstOrDefault(p => p.Path == its.Key) is not { } project || assemblies.Count < project.TargetFrameworks.Count
                || assemblies.Any(a => !discovered.TryGetValue(a.Path, out (FileStamp? Stamp, IReadOnlyList<TestItem> Tests, UnfoundTests? Unfound) known) || known.Unfound is not null
                    || looks.GetValueOrDefault(a.Path)?.Filtered == true))
            {
                continue;
            }
            HashSet<string> found = [.. Tree.Methods.Where(m => m.Items.Count > 0 && m.ProjectPath == its.Key).Select(m => m.FullName!)];
            HashSet<string> written = [.. (codeRead.GetValueOrDefault(its.Key) ?? CodeTests.None).Tests.Select(t => t.Method)];
            int missed = its.Select(m => m.FullName!).Distinct(StringComparer.Ordinal).Count(name => written.Contains(name) && !found.Contains(name));
            if (missed == 0)
            {
                continue;
            }
            string named = Path.GetFileNameWithoutExtension(its.Key);
            yield return assemblies.Select(a => looks.GetValueOrDefault(a.Path)?.Complaint is { } said ? UnfoundTests.Of(a, said).Why : null).FirstOrDefault(why => why is not null) is { } because
                ? TestingWords.RunnerMissedWhy(tests: missed, project: named, why: because) : TestingWords.RunnerMissed(tests: missed, project: named);
        }
    }

    /// <summary>Clauses said one after the other, apart by semicolons; null for none.</summary>
    private static Words? Joined(IEnumerable<Words> clauses) => clauses.Aggregate((Words?)null, (said, next) => said is null ? next : Clauses.Then(said, next));

    /// <summary>The tests a project's code declares as last read, by its path.</summary>
    private IReadOnlyList<TestItem> Declared(string project) => (code.GetValueOrDefault(project) ?? CodeTests.None).Tests;

    /// <summary>The projects whose tests a run finds: the test projects; and those whose tests their code declares, GUT's
    /// of each Godot project carrying GUT (its project.godot), GoDotTest's of each C# game carrying it, and the Unity Test
    /// Framework's of each project Unity generated for a test assembly.</summary>
    private (IReadOnlyList<ProjectModel> Tests, List<(ProjectModel Project, string Framework)> Declaring) Testing() =>
        ([.. projects().Where(p => p.Exists && p.IsTestProject)],
        [.. Finder.Projects.Where(p => p.IsScriptGame).Select(p => (p, GutScripts.Framework)),
            .. Finder.Projects.Where(p => !p.IsTestProject && GoDotTests.Carried(p)).Select(p => (p, GoDotTests.Framework)),
            .. Finder.Projects.Where(p => p.IsUnityTests).Select(p => (p, UnityTestRuns.Framework))]);

    /// <summary>What a run's build of these projects' tests builds: each .NET project, and for a Godot project's GDScript
    /// the projects building its C#; none for a game of GDScript alone, nor for Unity's tests, which Unity compiles.</summary>
    private List<string> Building(IReadOnlyList<ProjectModel> testing)
    {
        List<ProjectModel> built = [.. projects().Where(p => p.Exists && !p.IsScriptGame)];
        return [.. testing.Where(p => !p.IsUnityTests).SelectMany(p => p.IsScriptGame ? WorkspaceModel.BuildingGodot(built, p.Folder) : [p.Path]).Distinct(PathNames.Comparer)];
    }

    /// <summary>The test projects a run of this choice builds and looks through: those of its rows, or of the tree's
    /// methods a pick takes as they stand; null, every one, where that names none.</summary>
    private HashSet<string>? ProjectsOf(Choice choice)
    {
        IEnumerable<TestNode>? rows = choice.Rows ?? (choice.Pick is { } pick ? pick(Tree.Methods) : null);
        HashSet<string> chosen = new(PathNames.Comparer);
        foreach (TestNode row in rows?.SelectMany(Now) ?? [])
        {
            if (row is { Kind: TestNodeKind.Project, Project: { } project })
            {
                chosen.Add(project);
            }
            foreach (TestNode method in row.Kind == TestNodeKind.Row ? row.Parent is { } parent ? [parent] : [] : row.Methods)
            {
                if (method.ProjectPath is { } its)
                {
                    chosen.Add(its);
                }
            }
        }
        return chosen.Count > 0 ? chosen : null;
    }

    /// <summary>These test projects' assemblies, from MSBuild once for each project as the folder last read it and the build
    /// configuration chosen, where a build of it alone puts them.</summary>
    private async Task<IReadOnlyList<TestAssembly>> Assemblies(IReadOnlyList<ProjectModel> tests, string workspace, Action<Words> said, CancellationToken cancel)
    {
        WorkspaceModel? model = workspaceModel();
        HashSet<ProjectModel> current = new(projects(), ReferenceEqualityComparer.Instance);
        foreach (ProjectModel gone in resolved.Keys.Where(p => !current.Contains(p)).ToList())
        {
            resolved.Remove(gone);
        }
        List<ProjectModel> asked = [.. tests.Where(p => !resolved.TryGetValue(p, out (BuildChoice? Build, IReadOnlyList<TestAssembly> Assemblies) known) || !Equals(known.Build, model?.Build))];
        if (asked.Count > 0)
        {
            IReadOnlyList<TestAssembly> found = await TestAssemblies.ResolveAsync(asked, workspace, model, UiThread.Marshal(said), cancel);
            foreach (ProjectModel project in asked)
            {
                resolved[project] = (model?.Build, [.. found.Where(a => ReferenceEquals(a.Project, project))]);
            }
        }
        return [.. tests.SelectMany(p => resolved.TryGetValue(p, out (BuildChoice? Build, IReadOnlyList<TestAssembly> Assemblies) known) ? known.Assemblies : [])];
    }

    /// <summary>The assemblies of a test project last asked where they build, by its path.</summary>
    private IEnumerable<TestAssembly> ResolvedOf(string project) => resolved.Values.SelectMany(r => r.Assemblies).Where(a => a.Project.Path == project);

    /// <summary>The environment a test project's tests run with: its first launch profile that runs the project, its
    /// variables; and for a project testing Avalonia headless under xunit v3, the hook that draws a failing test's windows
    /// into its result.</summary>
    private IReadOnlyDictionary<string, string> EnvironmentOf(string project)
    {
        List<TestAssembly> its = [.. ResolvedOf(project)];
        IReadOnlyDictionary<string, string> environment = its.FirstOrDefault()?.Project is { } built
            && Run.LaunchProfile.Read(built).FirstOrDefault(p => p.RunsProject) is { } profile
            ? profile.EnvironmentVariables
            : new Dictionary<string, string>();
        return its.Any(a => TestFrames.Draws(a.Path) && TestFrames.GoesInto(a.Path)) ? TestFrames.With(environment) : environment;
    }

    /// <summary>A Testcontainers project's environment with the engine's context's endpoint as <see cref="EngineVariables.DockerHost"/>, in
    /// the form its Docker client reads, unless its profile or the IDE's environment sets one: Testcontainers reads no Docker
    /// context of its own.</summary>
    private static IReadOnlyDictionary<string, string> WithDockerHost(IReadOnlyDictionary<string, string> environment, string? host)
    {
        if (host is null || environment.ContainsKey(EngineVariables.DockerHost) || Environment.GetEnvironmentVariable(EngineVariables.DockerHost) is { Length: > 0 })
        {
            return environment;
        }
        return new Dictionary<string, string>(environment) { [EngineVariables.DockerHost] = DockerEndpoints.ForDotnetClient(host) };
    }

    /// <summary>What a run runs: rows chosen (every test for none), or the rows a pick takes of the tree's methods once the
    /// tests built are found, and what is said when that is none, given why the tests of the projects concerned could not be
    /// found; and which of its rows name their tests, as a person picks a test, where a group's (a class, a project, a
    /// session, every test) asks for its tests as a whole: an explicit test runs only named.</summary>
    private sealed record Choice(List<TestNode>? Rows, Func<IReadOnlyList<TestNode>, List<TestNode>>? Pick, Func<Words?, Words>? None, Func<TestNode, bool> Named);

    /// <summary>The debugger for a run: the runner's test host started under it, or attached to, on the UI thread, from
    /// when the run is the debugger session's rather than work a screenshot waits for.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private sealed class DebugLauncher(TestController owner) : ITestDebugLauncher
    {
        private readonly CancellationToken run = owner.RunCancellation;
        private bool IsCurrent => owner.IsBusy && owner.RunCancellation == run && !run.IsCancellationRequested;

        public Task<int> LaunchAsync(TestHostStart start) =>
            owner.LaunchUnderDebugger is { } launch
                ? UiThread.InvokeAsync(() =>
                {
                    if (!IsCurrent)
                    {
                        return Task.FromCanceled<int>(new CancellationToken(canceled: true));
                    }
                    owner.ReleaseWork();
                    return launch(start);
                })
                : throw new InvalidOperationException("No debugger can start the test host");

        public Task<Task> DebugGameAsync(TestHostStart start, string folder, int leading, bool csharp, Action<string>? heard = null) =>
            owner.DebugGame is { } debug
                ? UiThread.InvokeAsync<Task>(() =>
                {
                    if (!IsCurrent)
                    {
                        return Task.FromCanceled<Task>(new CancellationToken(canceled: true));
                    }
                    owner.ReleaseWork();
                    return debug(start, folder, leading, csharp, heard);
                })
                : throw new InvalidOperationException("No debugger can start the game's tests");

        public Task<Task> DebugOnDeviceAsync(Run.LaunchPlan plan, Action<string>? heard = null) =>
            owner.DebugOnDevice is { } debug
                ? UiThread.InvokeAsync<Task>(() =>
                {
                    if (!IsCurrent)
                    {
                        return Task.FromCanceled<Task>(new CancellationToken(canceled: true));
                    }
                    owner.ReleaseWork();
                    return debug(plan, heard);
                })
                : throw new InvalidOperationException("No debugger can start the tests' app on its device");

        public TestHostReload? Reload(string assembly, IReadOnlyDictionary<string, string> environment) => owner.ReloadFor?.Invoke(assembly, environment);

        public (RecorderRegion Region, IReadOnlyDictionary<string, string> Variables)? Recorder(IReadOnlyDictionary<string, string> environment) =>
            owner.RecorderFor?.Invoke(environment);

        public Task<bool> AttachAsync(int processId, TestHostReload? reload = null, RecorderRegion? recorder = null) =>
            owner.AttachDebugger is { } attach
                ? UiThread.InvokeAsync(() =>
                {
                    if (!IsCurrent)
                    {
                        return Unattached(reload, recorder);
                    }
                    owner.ReleaseWork();
                    return attach(processId, reload, recorder);
                })
                : Unattached(reload, recorder);

        private static Task<bool> Unattached(TestHostReload? reload, RecorderRegion? recorder)
        {
            reload?.Hook.Dispose();
            recorder?.Dispose();
            return Task.FromResult(false);
        }
    }
}
