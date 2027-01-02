using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Xaml.Localization;

namespace Passenger.App.CSharp;

/// <summary>C# for the open folder: Roslyn's language server started on the workspace's solution or projects, its state
/// for the status bar, and a <see cref="CSharpDocument"/> for every C# file open in a tab. Files opened before the
/// server is ready are attached once it is, a file of a project it is loading once that project has loaded. A server
/// that ends on its own (during its start too), or stops answering, is started again with the open files, a few times at
/// most, and whenever a person asks (<see cref="Restart"/>). What the server tells the person (a project that did not
/// load or loaded with warnings, and why) is said in the status bar and logged, each project's load problems kept for
/// Problems, the load's progress shown, and each start's phases timed. A UI-thread object: what the server says from its
/// threads crosses through <see cref="UiThread"/>.</summary>
public sealed partial class CSharpService : IAsyncDisposable
{
    /// <summary>How long after an error the server logged a message it shows can be its reason (a project's failure to
    /// load is logged before the message that there were problems loading it).</summary>
    private static readonly TimeSpan ReasonWindow = TimeSpan.FromSeconds(10);

    /// <summary>The variable that gives <see cref="SlowLoad"/> in milliseconds.</summary>
    [IdentifierHome]
    public const string SlowLoadVariable = "PASSENGER_CSHARP_SLOW_LOAD_MS";

    /// <summary>How long a server started ahead may take to start, and then the projects to load, before the status bar
    /// warns that C# is still starting or loading, C# going on however long they take: 5 minutes, or what
    /// <see cref="SlowLoadVariable"/> gives; a value there that is no whole number of milliseconds above 0 is fatal.</summary>
    public static TimeSpan SlowLoad => EnvironmentValues.Milliseconds(SlowLoadVariable, TimeSpan.FromMinutes(5));

    /// <summary>The variable that turns <see cref="SolutionWideByDefault"/> off.</summary>
    [IdentifierHome]
    public const string SolutionWideVariable = "PASSENGER_SOLUTION_ANALYSIS";

    /// <summary>Settings' Solution-wide analysis where no settings.json says otherwise: on, unless <see
    /// cref="SolutionWideVariable"/> is <c>off</c>, as a test run keeps it for the windows that never look at the
    /// solution's problems, or this Passenger answers about a worktree (<see cref="Mcp.McpProxy.Worktree"/>), whose problems few
    /// agents ask for; a value other than <c>off</c> or <c>on</c> is fatal as the IDE starts.</summary>
    [VerbatimWords("a stand-in variable's value refused as Passenger starts, read in English by the developer or test run that set it")]
    public static bool SolutionWideByDefault => Environment.GetEnvironmentVariable(SolutionWideVariable) switch
    {
        null or "" => Mcp.McpProxy.Worktree is null,
        "on" => true,
        "off" => false,
        string other => throw new FormatException($"{SolutionWideVariable} takes off or on, not '{other}'"),
    };

    private readonly Dictionary<OpenDocument, CSharpDocument> documents = [];
    private readonly ServerRestarts restarts = new();

    /// <summary>How many servers were ended for not responding since C# started or a person started it again: each one
    /// started in their place waits twice as long as the one before for its check (<see cref="LanguageServer.ResponseLimit"/>).</summary>
    private int hangs;

    /// <summary>Whether the status bar was told the session's server is busy (<see cref="Busy"/>), not yet told it ended.</summary>
    private bool busySaid;
    private readonly WarmServer? warm;
    private readonly HeadStart? headStart;

    /// <summary>What this service hung on its server's events, undone when the server is kept for another window.</summary>
    private readonly List<Action> unhooks = [];
    private RoslynSession? session;

    /// <summary>What the server registered to hear of as files change on disk, watched for it while it is this service's.</summary>
    private ServerWatches? watching;

    /// <summary>The folders about to go or move (<see cref="LetGoOf"/>), let go of by the watches of every server this service
    /// has until each is done: a server's start waits for the design-time builds a move waits out, so its watches can come
    /// while the move waits. Released on any thread (an Undo's move), so held under <see cref="goingGate"/>.</summary>
    private readonly List<FoldersGoing> going = [];
    private readonly Lock goingGate = new();

    /// <summary>What the folder's watcher saw before the watches were made (the server starting, or started again), told
    /// once they are.</summary>
    private HeldChanges? unheard;
    private CancellationTokenSource? starting;
    private WorkspaceModel? workspace;
    private bool disposed;

    /// <summary>When the window heard the server had loaded every project (a Stopwatch timestamp), for the start's
    /// timing.</summary>
    private (RoslynSession Session, long At)? loadedAt;

    /// <summary>The projects a server has said it loaded (a load report naming each), and that server: a file one of them
    /// holds is opened in it from then on (<see cref="ConnectLoaded"/>).</summary>
    private (LanguageServer? Server, HashSet<string> Projects) reported = (null, new HashSet<string>(PathNames.Comparer));

    /// <summary>A service that starts its own server and ends it with itself, or, given a <see cref="WarmServer"/>, takes
    /// up the server kept there and leaves its own there as it ends; given a <see cref="HeadStart"/>, it takes up the
    /// server started there for its folder, once.</summary>
    public CSharpService(WarmServer? warm = null, HeadStart? headStart = null)
    {
        this.warm = warm;
        this.headStart = headStart;
        Generated = new GeneratedCode(() => session);
        othersPause = new Debounce(Editors.TypingPauses.Diagnostics, PullOthers);
        UiLanguage.Changed += FollowLanguage;
        WorkspaceTrust.Changed += FollowTrust;
    }

    /// <summary>The server speaks the language it was started in: one speaking another than the language in force now is
    /// started again in it (<see cref="ServerLocales"/>), its titles and messages read in the person's words.</summary>
    private void FollowLanguage(object? sender, EventArgs e) => UiThread.Post(() =>
    {
        if (!disposed && session is { } running && running.Server.Locale != ServerLocales.InForce)
        {
            IdeErrors.Write($"The C# language server, speaking {running.Server.Locale}, is started again in {ServerLocales.InForce}, the language now in force");
            Restart();
        }
    });

    /// <summary>The code source generators made, copied where places lead into it and shown read-only.</summary>
    public GeneratedCode Generated { get; }

    /// <summary>The types each project can name, as the server last gave them.</summary>
    internal ImportIndex Imports { get; } = new();

    /// <summary>The namespaces known so far, by which C#'s problems are shown with their types short.</summary>
    internal KnownNamespaces Names { get; private set; } = KnownNamespaces.None;

    /// <summary>More namespaces are known (<see cref="Names"/>): what was shown by those before is shown again by these.</summary>
    internal event EventHandler? NamesGrew;

    /// <summary>The files and the projects whose namespaces were asked for, each once.</summary>
    private readonly HashSet<string> namesAsked = new(PathNames.Comparer);

    /// <summary>Takes what a message names of a file (null for none) needs to be written short, .NET's own namespaces and its project's
    /// as they were last kept, where it holds a name that may be: read on the thread pool, once a project.</summary>
    internal void LearnNames(string? path, string message)
    {
        if (!ShortNames.MayHold(message) || !namesAsked.Add(path ?? string.Empty))
        {
            return;
        }
        string? project = path is null ? null : ProjectModel.Owning(ProjectsNow?.Invoke() ?? workspace?.Projects ?? [], path)?.Path;
        if (project is null || namesAsked.Add(project))
        {
            IdeErrors.Observe(TakeNamesAsync(project));
        }
    }

    /// <summary>Takes the namespaces of the project a file is shown in as the server has them now, asked once a file when its compilation
    /// stands. Nobody waits for it.</summary>
    internal async Task AskNamesAsync(OpenDocument document, LspDocument lsp)
    {
        await Imports.RefreshAsync(lsp, document.Path);
        await TakeNamesAsync(ProjectOf(document));
    }

    private async Task TakeNamesAsync(string? project)
    {
        IReadOnlyList<string> runtime = await KnownNamespaces.OfRuntimeAsync();
        ImportableNames? kept = project is null ? null : await Imports.OfAsync(project);
        Learn([.. runtime, .. kept?.Found.Namespaces?.Select(n => n.Name) ?? []]);
    }

    private void Learn(IEnumerable<string> names)
    {
        UiThread.Check();
        KnownNamespaces known = Names.With(names);
        if (!disposed && known != Names)
        {
            Names = known;
            Each(document => document.ShowAgain());
            NamesGrew?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The projects a starting server opens before the rest, asked on the UI thread as it is ready to open them:
    /// the file shown's and those it references, so that file's answers come first.</summary>
    public Func<Task<IReadOnlyList<string>>>? FirstProjects { get; set; }

    /// <summary>The projects' design-time builds, made by the project host: a server with Passenger's project loader loads
    /// its projects from these rather than building them itself.</summary>
    public IProjectFeed? Feed { get; set; }

    /// <summary>Asked as a solution's restore begins, tells once it has ended whether the design-time builds of the projects named
    /// are those there were then and still stand: a restore that left each project as it was has none to load again.</summary>
    public Func<IReadOnlyList<string>, Func<Task<bool>>>? BuildsStand { get; set; }

    /// <summary>The HTML language server, which Razor's questions about a Razor file's HTML go to (the folder's web
    /// languages'); null for Passenger's own few answers.</summary>
    public Func<CancellationToken, Task<LanguageServer?>>? HtmlServer { get; set; }

    /// <summary>Programs found beside the projects it was started on, in the workspace as it is now: loaded by a server fed
    /// its projects, now or as soon as it has started. False for one that builds its own, which loads only what it was
    /// started on.</summary>
    public bool Load(WorkspaceModel now, IReadOnlyList<string> programs)
    {
        UiThread.Check();
        if (session is { Fed: false })
        {
            return false;
        }
        workspace = now;
        if (session is null)
        {
            found.AddRange(programs);
        }
        else
        {
            session.Reload(programs);
        }
        return true;
    }

    /// <summary>Programs found, and projects changed, while the server started, loaded once it has.</summary>
    private readonly List<string> found = [];

    /// <summary>Has the server load projects again whose files or imports changed (a Directory.Build.props edited), which
    /// it registers to hear of only in part, each waited for until it has (<see cref="Reloading"/>); one that builds its own
    /// projects reloads those it hears of.</summary>
    public void Reload(IReadOnlyList<string> projects)
    {
        UiThread.Check();
        if (reloadsHeld is { } hold && projects.Any(p => PathNames.Same(p, hold.Project)))
        {
            hold.Reached.TrySetResult();
            projects = [.. projects.Where(p => !PathNames.Same(p, hold.Project))];
        }
        if (session is null)
        {
            // Still starting: it may have been given their builds as they were before.
            found.AddRange(projects);
            return;
        }
        // Before it is sent: the server may ask for the builds its load reads at once.
        DateTime asking = DateTime.UtcNow;
        Reloading(projects, asking, session.Reload(projects));
    }

    /// <summary>Holds back every load again the window asks of the server for a project until <paramref name="until"/> has
    /// ended, then asks one, as a window slow to evaluate the project would, for a test: done once one is held back.</summary>
    public Task HoldReloads(string project, Task until)
    {
        UiThread.Check();
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        reloadsHeld = (PathNames.Canonical(project), reached);
        IdeErrors.Observe(ReloadOnceLetGoAsync(until));
        return reached.Task;
    }

    /// <summary>The project a test holds back the loads again of (<see cref="HoldReloads"/>), done once one is.</summary>
    private (string Project, TaskCompletionSource Reached)? reloadsHeld;

    private async Task ReloadOnceLetGoAsync(Task until)
    {
        await until.Ended();
        UiThread.Post(() =>
        {
            if (reloadsHeld is { } hold)
            {
                reloadsHeld = null;
                if (hold.Reached.Task.IsCompleted)
                {
                    Reload([hold.Project]);
                }
            }
        });
    }

    /// <summary>Has the server let go of projects the window no longer loads, so nothing it says comes from the text it read
    /// of them: what references one goes on from its assembly. Done once it has; a server started again loads only what
    /// the window does.</summary>
    public async Task UnloadAsync(IReadOnlyList<string> projects)
    {
        UiThread.Check();
        if (session is not { } running)
        {
            return;
        }
        LetGoOfReloads(projects);
        bool held;
        try
        {
            held = await running.UnloadAsync(projects);
        }
        catch (LanguageServerFailed)
        {
            return;
        }
        if (held && session == running)
        {
            ProjectsChanged();
        }
    }

    /// <summary>Has the server let go of what the window does not load: a project it took up with a server started ahead of
    /// what the folder keeps, or one that was loading as it was unloaded, whose load unloading alone would not stop.</summary>
    private void LetGoOfUnloaded() => IdeErrors.Observe(UnloadAsync([.. UnloadedNow?.Invoke().Select(p => p.Path) ?? []]));

    /// <summary>The projects the server holds changed: the files' projects may be others.</summary>
    private void ProjectsChanged()
    {
        Each(document => document.FindContexts());
        Generated.Changed();
        ForgetEditorConfigKeys();
        ProjectsLoaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Done once the server holds what the last build wrote of the assemblies its projects reference: one a
    /// project it does not load makes, say, which what it answers from then on knows; and the projects that build left read
    /// otherwise are asked to load again.</summary>
    public Task ReferencesHeld { get; private set; } = Task.CompletedTask;

    /// <summary>A build ended, its assemblies on disk: the server reads now those of them its projects reference. It restored
    /// first, so the projects whose packages were gone load again, and where it <paramref name="succeeded"/>, those the
    /// server's own restore failed for: their assets may be as they were, which the server hears nothing of. So do those whose
    /// design-time builds no longer stand (<paramref name="fallen"/>), now and not once the folder's watcher says it.</summary>
    public void Built(bool succeeded, Func<Task<IReadOnlyList<string>>> fallen)
    {
        UiThread.Check();
        List<string> without = [.. loadProblems.Where(p => p.Value.Any(met => met.PackagesGone || (succeeded && met.RestoreSaid))).Select(p => p.Key)];
        if (without.Count > 0)
        {
            Reload(without);
        }
        if (session is { } running)
        {
            IdeErrors.Observe(ReferencesHeld = HoldBuiltAsync(running, without, fallen));
        }
    }

    private async Task HoldBuiltAsync(RoslynSession running, List<string> loading, Func<Task<IReadOnlyList<string>>> fallen)
    {
        List<string> again = [.. (await fallen()).Where(p => Holds(running, p) && !loading.Contains(p, PathNames.Comparer))];
        if (session != running)
        {
            return;
        }
        if (again.Count > 0)
        {
            Reload(again);
        }
        try
        {
            await running.ReadReferencesAsync();
        }
        catch (LanguageServerFailed)
        {
            // Gone, or without Passenger's extension: it reads them when it hears of them, if it can.
        }
    }

    /// <summary>What the folder's watcher saw change on disk, which the server hears of as it registered to: the files not
    /// open are read again from it, never an open one, whose text is the editor's.</summary>
    public void FilesChanged(FolderChanges changes)
    {
        UiThread.Check();
        Arrived(changes);
        if (watching is { } watches)
        {
            watches.Heard(changes);
        }
        else if (!disposed && workspace is { } opened)
        {
            (unheard ??= new HeldChanges(opened.Folder)).Add(changes);
        }
    }

    /// <summary>The state changed (starting, loading projects, ready, failed); raised on the UI thread.</summary>
    public event EventHandler? StateChanged;

    /// <summary>An open file was opened in the server, which answers for it from now on, whether or not the state changes
    /// after; raised on the UI thread.</summary>
    public event EventHandler<OpenDocument>? Connected;

    /// <summary>The server finished loading projects (the file shown's first, then the rest, or one loaded again); raised on
    /// the UI thread.</summary>
    public event EventHandler? ProjectsLoaded;

    /// <summary>Where the language servers keep their logs, a file to each server: beside the IDE's own log, so Help, Show
    /// Log finds them, and the newest kept as servers start.</summary>
    public static string LogFolder => Path.Combine(IdeErrors.LogFolder, "roslyn");

    /// <summary>The state's cache, where the server runs from a copy when it may not write beside itself in the
    /// app.</summary>
    public static string ServerCache => Passenger.App.State.StateStore.Cache();

    /// <summary>What the server is doing, as the status bar says it (Loading Shop.sln…, C# ready); nothing before it starts.</summary>
    public Words State { get; private set; } = string.Empty;

    /// <summary><see cref="State"/>, and, while projects still load, those that failed to already, with why the first did:
    /// what keeps a load waiting may be what failed them.</summary>
    public Words StateWithFailed => IsReady ? State : WithFailed(State);

    private Words WithFailed(Words state)
    {
        // Until a server loads them, only the design-time builds begun ahead of it have said which fail.
        (string Project, string Why)[] failed = session is null ? [.. headStart?.FailedBuilds ?? []]
            : [.. ProjectProblems.Where(p => p.Severity == ProblemSeverity.Error).DistinctBy(p => p.Project, PathNames.Comparer).Select(p => (p.Project, p.Message))];
        return failed.Length == 0 ? state
            : AssistWords.LoadingWithFailed(state, count: failed.Length, project: Path.GetFileName(failed[0].Project), error: ChildResult.FirstLineOf(failed[0].Why).TrimEnd('.'));
    }
    public bool IsReady => session is { IsLoaded: true } && !hearingSaid;

    /// <summary>Whether what a server started ahead said before this window took it up, its projects' load and restore among
    /// it, is still to be heard: until then the window knows nothing of that load but that it ended.</summary>
    private bool hearingSaid;

    /// <summary>Whether a restore the server ran as it loaded has ended and the projects it restored are still to load again,
    /// which until then the server answers for as loaded before their restore (with no package's build files, its
    /// generators among them); or have loaded again in a batch still under way, whose end begins the wait for the
    /// generators' run; or that run, or the server's read of what the load's builds wrote, is still to come (<see
    /// cref="WaitForGenerators"/>): for a file, none of a project the restore failed for; with none, the solution's.</summary>
    public bool ReloadingRestored(string? path)
    {
        UiThread.Check();
        if (!reloadingRestored && !restoredLoaded && !RestoredStillToLoad() && !GeneratorsWaited())
        {
            return false;
        }
        return path is null || workspace is not { } opened || ProjectModel.Owning(ProjectsNow?.Invoke() ?? opened.Projects, path) is not { } project
            || !restoreFailedFor.Contains(project.Path);
    }

    /// <summary>What an agent's question of a file, or with none of the whole solution, waits for while <see
    /// cref="ReloadingRestored"/> holds, in words; null when it waits for none of it.</summary>
    public Words? ReloadingWhat(string? path)
    {
        UiThread.Check();
        if (!ReloadingRestored(path))
        {
            return null;
        }
        if (RestoredStillToLoad())
        {
            return AssistWords.ServerToLoadRestored(Path.GetFileNameWithoutExtension(restoredToLoad.First()));
        }
        if (reloadingRestored || restoredLoaded)
        {
            return AssistWords.ServerToLoadRestoredProjects;
        }
        return unreadInputs.Count > 0 ? Reading(unreadInputs[0]) : AssistWords.ServerGeneratorsToRun;
    }

    /// <summary>What a question waits for while the server holds a file its builds wrote otherwise than the disk, in words.</summary>
    private static Words Reading(string file) => AssistWords.ServerToReadRewritten(Path.GetFileName(file));

    /// <summary>What the generators' wait last ran out still waiting for (<see cref="Reading"/>), and when, a timestamp of
    /// Stopwatch's: an agent's question waiting for it then is refused, as the server's answer would be of the text before.</summary>
    public (Words What, long At)? RanOutReading { get; private set; }

    /// <summary>How long after a load the generators are waited for, with no extension to say when they have run.</summary>
    private static readonly TimeSpan GeneratorsRerun = TimeSpan.FromSeconds(5);

    /// <summary>Whether a restore of a solution brought something to its projects, which load again with it in the batch
    /// after: the restore names no project, so that batch's end ends the wait, or the server's quiet where none comes
    /// (<see cref="LetGoOfQuietRestores"/>).</summary>
    private bool reloadingRestored;

    /// <summary>The projects a restore of theirs brought something to that the server has not loaded since: it loads each
    /// again once it hears of its assets, in a batch of its own after a batch of others' changes may have ended.</summary>
    private readonly HashSet<string> restoredToLoad = new(PathNames.Comparer);

    /// <summary>Whether a project of <see cref="restoredToLoad"/> loaded in the batch under way: its report comes before the
    /// batch's end, which may load it again (a load asked for meanwhile), and only that end queues the generators' wait.</summary>
    private bool restoredLoaded;

    /// <summary>When the server last said how its loads and restores went, or was given a project's builds to load: what a
    /// restore brought that it has not loaded again once it has said nothing for <see cref="LoadsQuiet"/>, with no restore
    /// under way and no builds asked for still to give, it never will (its assets written as they were).</summary>
    private long loadSaid;

    /// <summary>How many of its projects' design-time builds the server asked for that it has not been given yet: a load
    /// waits on each, however long the host takes to build.</summary>
    private int buildsAsked;

    private static TimeSpan LoadsQuiet => Waits.Of(TimeSpan.FromSeconds(15));

    /// <summary>Whether a project a restore brought something to is still to load again (<see cref="restoredToLoad"/>).</summary>
    private bool RestoredStillToLoad()
    {
        LetGoOfQuietRestores();
        return restoredToLoad.Count > 0;
    }

    /// <summary>Lets go for good of what a restore brought that the server has not loaded again, the projects restored or a
    /// solution's, none loaded in a batch under way, once it has said nothing of its loads for <see cref="LoadsQuiet"/>, with
    /// no restore under way and no builds asked for still to give: it never will (the restore left their assets as they
    /// were: a project's package references read otherwise than its restore reads them), so nothing waits for it again.</summary>
    private void LetGoOfQuietRestores()
    {
        bool solution = reloadingRestored && !restoredLoaded;
        if ((restoredToLoad.Count == 0 && !solution) || restoringTheirs || buildsAsked > 0 || Stopwatch.GetElapsedTime(loadSaid) < LoadsQuiet)
        {
            return;
        }
        List<string> restored = [.. restoredToLoad.Select(Path.GetFileName).OfType<string>()];
        if (solution)
        {
            restored.Add($"{Path.GetFileName(session?.Solution) ?? "the solution"}'s projects");
            reloadingRestored = false;
        }
        restoredToLoad.Clear();
        RestoresLetGo = RestoresLetGo with { Quiet = RestoresLetGo.Quiet + 1 };
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {session?.Server.ProcessId}) had loaded none of {string.Join(", ", restored)} again ")
            + Durations.Said(LoadsQuiet) + " after its restore, which left what their builds read as it was: agents' questions no longer wait for them");
    }

    /// <summary>How often a load after a restore was no longer waited for: at once, every design-time build standing (<see
    /// cref="BuildsStand"/>), or only once the server had said nothing for <see cref="LoadsQuiet"/>.</summary>
    public (int Standing, int Quiet) RestoresLetGo { get; private set; }

    /// <summary>A solution's restore ended: where it left every project's builds as they stood, no load comes of it.</summary>
    private async Task LetGoWhereNothingMovedAsync((int Projects, Func<Task<bool>> Stand) before)
    {
        int held = reported.Projects.Count;
        if (await before.Stand() && before == beforeRestore && held == before.Projects && reloadingRestored && !restoredLoaded)
        {
            reloadingRestored = false;
            RestoresLetGo = RestoresLetGo with { Standing = RestoresLetGo.Standing + 1 };
        }
    }

    /// <summary>The projects held as the last restore began, how many and whether their builds stand as they did then.</summary>
    private (int Projects, Func<Task<bool>> Stand)? beforeRestore;

    /// <summary>The files the server's builds wrote that it held otherwise than the disk as the generators' wait last looked
    /// (<see cref="WaitForGenerators"/>).</summary>
    private IReadOnlyList<string> unreadInputs = [];

    /// <summary>When the projects a restore brought, or a project asked to load again, loaded again, and the server's answer
    /// once the source generators' runs queued by then have run; with no extension to ask, none, the server's next word
    /// that its solution moved ending the wait.</summary>
    private (long At, Task? Run)? generatorsRun;

    /// <summary>What a server taken up said before then has been heard (posted in order before this): the window is ready
    /// once it has loaded.</summary>
    private void Heard(RoslynSession taken)
    {
        if (session == taken && hearingSaid)
        {
            hearingSaid = false;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A load that may have changed projects' generators ended: the server, which runs them again only a moment
    /// later, answers for their code as made before until then, so its extension is asked when they have run, and until
    /// the server holds as the disk has them the files the load's builds wrote again (<see cref="GeneratorsReadAsync"/>).</summary>
    private void WaitForGenerators()
    {
        int wait = ++generatorsWaits;
        Task? run = session is { Server.ExtensionProblem: null } asked ? GeneratorsReadAsync(asked, wait) : null;
        if (run is not null)
        {
            // A server gone, or refusing, has nothing left to run: the wait ends either way.
            UnawaitedWork.Dismiss(run);
        }
        generatorsRun = (Stopwatch.GetTimestamp(), run);
    }

    /// <summary>How many generators' waits began (<see cref="WaitForGenerators"/>): only the latest says what it waits for.</summary>
    private int generatorsWaits;

    /// <summary>Done once the generators' runs the server has queued have run and it holds as the disk has them the files in
    /// its projects' intermediate output folders: a load keeps the text it read of a file its builds wrote again (the
    /// settings MAUI's generator reads of a page) until the server hears it changed, and a generator run before then makes
    /// nothing of it. Each it holds otherwise is told it as changed, once for each time it was written (<see
    /// cref="TellUnreadAsync"/>), and asked again each moment while one is not, for <see cref="InputsUnheard"/> at most.</summary>
    private async Task GeneratorsReadAsync(RoslynSession asked, int wait)
    {
        long began = Stopwatch.GetTimestamp();
        Dictionary<string, FileStamp> told = new(PathNames.Comparer);
        try
        {
            while (true)
            {
                if (await RunAsked(asked) is not { } run)
                {
                    return;
                }
                IReadOnlyList<string> unread = run.Unread ?? [];
                if (session != asked)
                {
                    if (session is { } replacing)
                    {
                        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {asked.Server.ProcessId}) was replaced by process {replacing.Server.ProcessId} as its source generators' run ")
                            + "after its load was waited for: agents' questions wait for the new server's load instead");
                    }
                    return;
                }
                bool latest = wait == generatorsWaits;
                if (latest)
                {
                    unreadInputs = unread;
                }
                if (unread.Count == 0)
                {
                    return;
                }
                if (Stopwatch.GetElapsedTime(began) >= InputsUnheard)
                {
                    // A later wait, still under way, says what it comes to itself.
                    if (latest)
                    {
                        RanOutReading = (Reading(unread[0]), Stopwatch.GetTimestamp());
                        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {asked.Server.ProcessId}) still held {unread[0]} otherwise than the disk {Durations.Said(InputsUnheard)} after its load: ")
                            + "agents' questions waiting for it are refused, and those after no longer wait for it");
                    }
                    return;
                }
                await TellUnreadAsync(asked, unread, told);
                await Task.Delay(TimeSpan.FromMilliseconds(100));
            }
        }
        finally
        {
            if (session == asked && wait == generatorsWaits)
            {
                unreadInputs = [];
            }
        }
    }

    /// <summary>Tells the server that each file it holds otherwise than the disk changed, off the window's thread, unless it
    /// was told of the file as it stands already (<paramref name="told"/>, kept by the one wait): its builds' outputs are
    /// written in place, which a watcher behind the system's may never hear, and the server takes no file's text again
    /// until told.</summary>
    private static Task TellUnreadAsync(RoslynSession asked, IReadOnlyList<string> unread, Dictionary<string, FileStamp> told) => BackgroundWork.Run(() =>
    {
        List<FileEvent> changed = [];
        foreach (string path in unread)
        {
            if (FileStamp.Of(path) is { } stamp && (!told.TryGetValue(path, out FileStamp was) || was != stamp))
            {
                told[path] = stamp;
                changed.Add(new FileEvent(PathNames.Canonical(path), FileChangeType.Changed));
            }
        }
        if (changed.Count > 0)
        {
            asked.Server.WatchedFiles.TellFound(changed);
        }
    });

    /// <summary>The server's answer once the generators' runs it queued have run; null, said in the log, where it refused
    /// to say (it is waited for no more, so agents' questions go on as of whatever its generators made).</summary>
    private static async Task<Roslyn.Extension.GeneratorsRan?> RunAsked(RoslynSession asked)
    {
        try
        {
            return await asked.GeneratorsRunAsync();
        }
        catch (LanguageServerFailed refused)
        {
            // A server gone is said as it goes.
            if (refused.Ended)
            {
                return null;
            }
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {asked.Server.ProcessId}) did not say whether its source generators ran after its load ({refused.Reason}): ")
                + "agents' questions no longer wait for them");
            return null;
        }
    }

    /// <summary>How long after a load the server is waited for to read what its builds wrote again.</summary>
    private static TimeSpan InputsUnheard => Waits.Of(TimeSpan.FromSeconds(15));

    /// <summary>Whether a generators' run a load queued is still waited for (<see cref="WaitForGenerators"/>).</summary>
    private bool GeneratorsWaited() => generatorsRun is { } queued
        && (queued.Run is { } run ? !run.IsCompleted : Stopwatch.GetElapsedTime(queued.At) < Waits.Of(GeneratorsRerun));

    /// <summary>Whether a restore failed since the last batch's end, after which nothing loads again.</summary>
    private bool restoreFailed;

    /// <summary>The projects (or solution) each restore of the one under way restored and those of them it restored none of,
    /// one that restored some (a project of a solution's among them) having them load again; and the projects the last
    /// restore failed for.</summary>
    private readonly HashSet<string> restoring = new(PathNames.Comparer);
    private readonly HashSet<string> restoredNone = new(PathNames.Comparer);
    private readonly HashSet<string> restoreFailedFor = new(PathNames.Comparer);

    /// <summary>Whether the restore under way is of the person's projects, whose end starts their load again.</summary>
    private bool restoringTheirs;

    /// <summary>The projects that loaded without their packages, gone since their last restore (<see
    /// cref="LoadReportKind.ToRestore"/>), which the server restores and loads again: until that load has said how it went,
    /// their packages are no error.</summary>
    private readonly HashSet<string> toRestore = new(PathNames.Comparer);

    /// <summary>Whether a project of <see cref="toRestore"/> loaded in the batch under way, whose end says it is being
    /// restored; the server's own toast, that there were problems loading it, says nothing to the person.</summary>
    private bool toRestoreLoaded;

    /// <summary>Whether the server is still to restore the project holding a file, which it does once the batch loading it
    /// ends: a restore of the person's projects under way; the project loaded without its packages (<see cref="toRestore"/>);
    /// or the project's assets file, as its evaluation names it, not yet written while no restore has failed since the last
    /// batch's end and the project's last load or restore has not left it to a load to come (<see cref="RestoresNone"/>).</summary>
    public bool AwaitsRestore(string path)
    {
        UiThread.Check();
        if (restoringTheirs)
        {
            return true;
        }
        return workspace is { } opened && ProjectModel.Owning(ProjectsNow?.Invoke() ?? opened.Projects, path) is { } project
            && (toRestore.Contains(project.Path) || (!restoreFailed && RestoreAhead(project)));
    }

    /// <summary>The project the server is still to restore for a question of the whole solution, by name, as <see
    /// cref="AwaitsRestore"/> holds of a file's: one of the restore under way's (the folder's projects while it names none),
    /// else one that loaded without its packages, else the first it has loaded whose assets file is not yet written; null for
    /// none. Only those it loaded, as it restores no other.</summary>
    public Words? RestoreAwaited()
    {
        UiThread.Check();
        if (RestoreUnderWay() is { } underWay)
        {
            return underWay;
        }
        if (toRestore.FirstOrDefault() is { } owed)
        {
            return Path.GetFileNameWithoutExtension(owed);
        }
        if (restoreFailed || workspace is not { } opened || session is not { } running || reported.Server != running.Server)
        {
            return null;
        }
        return (ProjectsNow?.Invoke() ?? opened.Projects).FirstOrDefault(p => reported.Projects.Contains(p.Path) && RestoreAhead(p))?.Name;
    }

    /// <summary>The restore the server is running, by the name of what it began it for (the folder's projects while it names
    /// none), which every question waiting for a restore names, its file's own or the solution's; null while it runs none.</summary>
    public Words? RestoreUnderWay()
    {
        UiThread.Check();
        return !restoringTheirs ? null
            : restoring.FirstOrDefault() is { } begun ? Path.GetFileNameWithoutExtension(begun) : AssistWords.FolderProjects;
    }

    /// <summary>Whether the server is still to restore a project, its assets file, as its evaluation names it, not yet
    /// written, unless its last load or restore has left it to a load to come (<see cref="RestoresNone"/>).</summary>
    private bool RestoreAhead(ProjectModel project) => !RestoresNone(project.Path)
        && project.Evaluated?.Properties.GetValueOrDefault(Passenger.Host.CarriedProperties.ProjectAssetsFile)?.Value is { Length: > 0 } assets && !File.Exists(assets);

    /// <summary>Whether the server is to restore a project only once it loads it again: its last load failed, taking in
    /// nothing to restore, or its last restore failed, by itself or with the solution's.</summary>
    private bool RestoresNone(string project) =>
        loadProblems.TryGetValue(project, out List<ProjectLoadProblem>? met) && met.Any(p => p.FailedLoad || p.Restoring)
        || session?.Solution is { } solution && loadProblems.TryGetValue(solution, out List<ProjectLoadProblem>? ofSolution) && ofSolution.Any(p => p.Restoring);

    public RoslynSession? Session => session;

    /// <summary>The projects named that the server has loaded, and the C# Razor's generator makes of each of their components
    /// (<see cref="RoslynSession.ComponentsCodeAsync"/>); null while there is no server to ask, or no extension in it.</summary>
    public Task<Passenger.Roslyn.Extension.ComponentsCodeFound?> ComponentsCodeAsync(IReadOnlyList<string> projects) =>
        session is { } server ? server.ComponentsCodeAsync(projects) : Task.FromResult<Passenger.Roslyn.Extension.ComponentsCodeFound?>(null);

    /// <summary>What the server registered to hear of as files change on disk, watched for it; null with no server.</summary>
    public ServerWatches? Watching => watching;

    /// <summary>Stops watching for the server what is under folders the IDE deletes or moves (<see cref="ServerWatches.LetGo"/>),
    /// and has its extension's questions read nothing there (<see cref="RoslynSession.LetGo"/>), for a server started or
    /// taken up meanwhile too, until disposed (<c>Held</c>): Windows moves no folder with a folder inside it watched or a
    /// file inside it open. <c>Stopped</c> is done once the watchers stopped have stopped reading there, the questions
    /// asked before are answered and the server's loads reading there have ended.</summary>
    public (IDisposable Held, Task Stopped) LetGoOf(IReadOnlyList<string> folders)
    {
        UiThread.Check();
        FoldersGoing letting = new(this, folders);
        Task stopped = Task.CompletedTask;
        lock (goingGate)
        {
            if (watching?.LetGo(folders) is ({ } held, Task watchersStopped))
            {
                letting.Watches = held;
                stopped = watchersStopped;
            }
            if (session?.LetGo(folders) is ({ } questions, Task asked))
            {
                letting.Questions = questions;
                stopped = Task.WhenAll(stopped, asked);
            }
            going.Add(letting);
        }
        return (letting, stopped);
    }

    /// <summary>Has a server's new watches and its questions let go of every folder still going (<see cref="LetGoOf"/>), as
    /// they are made.</summary>
    private void LetGoOfGoing(ServerWatches watches, RoslynSession taken)
    {
        lock (goingGate)
        {
            foreach (FoldersGoing letting in going)
            {
                letting.Watches = watches.LetGo(letting.Folders).Held;
                letting.Questions = taken.LetGo(letting.Folders).Held;
            }
        }
    }

    /// <summary>Folders let go of for a move or a delete (<see cref="LetGoOf"/>), watched again once it is done.</summary>
    private sealed class FoldersGoing(CSharpService service, IReadOnlyList<string> folders) : IDisposable
    {
        public IReadOnlyList<string> Folders => folders;

        /// <summary>What the watches of the service's server let go of for it now; set under the service's gate.</summary>
        public IDisposable? Watches { get; set; }

        /// <summary>What the service's server's questions let go of for it now (<see cref="RoslynSession.LetGo"/>); set under
        /// the service's gate.</summary>
        public IDisposable? Questions { get; set; }

        public void Dispose()
        {
            IDisposable? watches;
            IDisposable? questions;
            lock (service.goingGate)
            {
                if (!service.going.Remove(this))
                {
                    return;
                }
                watches = Watches;
                questions = Questions;
            }
            watches?.Dispose();
            questions?.Dispose();
        }
    }

    /// <summary>Whether servers ended too often, so the last was left stopped, until it is started again
    /// (<see cref="Restart"/>).</summary>
    public bool IsStopped { get; private set; }

    /// <summary>Why the server could not start, in the words of what stopped it, until it is started again; null while it
    /// could.</summary>
    public Words? Unavailable { get; private set; }

    /// <summary>Whether the server could not start, <see cref="Unavailable"/> saying why, until it is started again.</summary>
    public bool IsUnavailable => Unavailable is not null;

    /// <summary>The server ended on its own or stopped answering, with what was done about it: started again, or left stopped
    /// (<see cref="IsStopped"/>), saying why. Raised on the UI thread.</summary>
    public event EventHandler<Words>? Stopped;

    /// <summary>What the server tells the person (<c>window/showMessage</c>, Roslyn's toasts), with what it logged when
    /// it says to see the log (the project and the warning or error it loaded with); raised on the UI thread, for the
    /// status bar, with whether it is an error or a warning.</summary>
    public event EventHandler<ServerSaid>? Said;

    /// <summary>A server started ahead took longer than <see cref="SlowLoad"/> to start, or the projects to load, C# going on
    /// with it (a warning), or C# was ready after it: what the status bar says of it; raised on the UI thread.</summary>
    public event EventHandler<ServerSaid>? LoadRanLong;

    /// <summary>A request waited past its patience (<see cref="LanguageServer.Patience"/>), someone waiting on it or the
    /// server leaving its check unanswered (<see cref="LongWait.Told"/>): what the status bar says of it, a warning with the
    /// log, which says where the conversation stood; raised on the UI thread.</summary>
    public event EventHandler<ServerSaid>? WaitedLong;

    /// <summary>The server's check went unanswered while it worked, so it is waited for (<see cref="LanguageServer.Busy"/>):
    /// what the status bar says while that lasts, a warning with the log; null once it answers again or is let go of. Raised
    /// on the UI thread.</summary>
    public event EventHandler<ServerSaid?>? Busy;

    /// <summary>The problems the server met loading the projects changed; raised on the UI thread.</summary>
    public event EventHandler? ProjectProblemsChanged;

    /// <summary>A project whose packages were gone has loaded again after the restore of them: what a restore changes of it
    /// with nothing it wrote to hear of (the build files its packages bring) is to be read again; raised on the UI thread.</summary>
    public event EventHandler? PackagesRestored;

    /// <summary>The warnings and errors each project last loaded with, as the server logged them, by project: what its own
    /// restore said as it failed once, left out where the project it names lists those words already (its load read
    /// them again from what the restore wrote, or the solution's restore said them as the project's did).</summary>
    public IReadOnlyList<ProjectLoadProblem> ProjectProblems
    {
        get
        {
            ProjectLoadProblem[] all = [.. loadProblems.Values.SelectMany(p => p)];
            HashSet<(string, string)> listed = [.. all.Where(p => !p.RestoreSaid && p.Told is not null).Select(p => (p.Listed, p.Told!))];
            return [.. all.Where(p => !p.RestoreSaid || p.Told is not { } told || !Listed(p.Listed, told) && listed.Add((p.Listed, told)))];

            // A message of several lines, as a feed's refusal is, is one of them joined in what the restore wrote.
            bool Listed(string at, string told) => listed.Contains((at, told.Replace('\n', ' '))) || told.Split('\n').All(line => listed.Contains((at, line)));
        }
    }

    /// <summary>What each project's last load reported, by its project file; a project that loads again without any
    /// problem leaves.</summary>
    private readonly Dictionary<string, List<ProjectLoadProblem>> loadProblems = new(PathNames.Comparer);

    /// <summary>The problems of the loads under way, in the order they came: one toast says the batch had problems, the
    /// first project's, so the status bar says the rest when the batch ends.</summary>
    private readonly List<ProjectLoadProblem> batch = [];

    /// <summary>How many of <see cref="batch"/> the status bar has said.</summary>
    private int batchSaid;

    /// <summary>The project whose load problem the status bar last named, until it loads without one.</summary>
    private string? saidProject;

    /// <summary>The work the server reports under way (its projects loading), as the status bar shows it: its title and how
    /// far it is; null when there is none.</summary>
    public Words? Progress { get; private set; }

    /// <summary>The first error the server logged since it last showed a message, and when: the reason a message that
    /// says to see the log is about.</summary>
    private (string Text, long At)? unsaid;

    /// <summary>The solution's problems changed (solution-wide analysis, or an open file's), with the files whose problems
    /// changed, or null for every file (the analysis turned on or off, or its first answer); raised on the UI thread.</summary>
    public event EventHandler<IReadOnlyCollection<string>?>? SolutionProblemsChanged;

    /// <summary>The scope Roslyn's analyzers and compiler run over with solution-wide analysis on: every document.</summary>
    private static readonly IReadOnlyDictionary<string, object> FullSolution = new Dictionary<string, object>
    {
        ["dotnet_analyzer_diagnostics_scope"] = "fullSolution",
        ["dotnet_compiler_diagnostics_scope"] = "fullSolution",
    };

    /// <summary>The scope with solution-wide analysis off: Roslyn's own defaults for its analyzers and compiler, given as
    /// values, since a running server keeps an option answered empty as it was.</summary>
    private static readonly IReadOnlyDictionary<string, object> OwnScope = new Dictionary<string, object>
    {
        ["dotnet_analyzer_diagnostics_scope"] = "visibleFilesAndOpenFilesWithPreviouslyReportedDiagnostics",
        ["dotnet_compiler_diagnostics_scope"] = "openFiles",
    };

    /// <summary>Each file's last report by source and by the project it was analysed in (none where the server names none),
    /// its URI made a path and its errors and warnings placed on the editor's lines off the UI thread as the report came
    /// (<see cref="Placed"/>).</summary>
    private readonly Dictionary<ReportKey, WorkspaceReport> solutionReports = [];

    /// <summary>The keys of <see cref="solutionReports"/> by file, so a pull merges again only the files it changed.</summary>
    private readonly Dictionary<string, List<ReportKey>> reportsOf = new(PathNames.Comparer);

    /// <summary>The errors and warnings of each file the reports have any in, every source's merged, each once.</summary>
    private readonly Dictionary<string, IReadOnlyList<SolutionProblem>> analysed = new(PathNames.Comparer);
    private CancellationTokenSource? analysing;
    private bool solutionWide;

    /// <summary>The open files' pulls under way, each from its change until it ends: the analysis asks the server again only
    /// once none is, so a burst of keys has the solution analysed once, after the open file's own answer, not for every key.</summary>
    private int filesPulling;

    /// <summary>Done as the last of <see cref="filesPulling"/> ends; null while nothing waits for it.</summary>
    private TaskCompletionSource? filesPulled;

    /// <summary>The analysis's pulls asked and unanswered, each with whether an open file's change may let it go: one the
    /// server has reported nothing for since it was asked is held open for the next change. The server's word that its
    /// solution moved lets every one go (<see cref="SolutionMoved"/>).</summary>
    private readonly Dictionary<CancellationTokenSource, bool> askedPulls = [];

    /// <summary>First rounds' pulls of a server with no word of when a pull has analysed every source (one without
    /// Passenger's extension), which the server's word that its solution moved never lets go: one asked again then may be
    /// held open for a change that came before it, and the round never answered.</summary>
    private readonly HashSet<CancellationTokenSource> keptThroughMoves = [];

    /// <summary>Where the server's answers stood (<see cref="LanguageServer.Changes"/>) as each pull under way was asked.</summary>
    private readonly Dictionary<CancellationTokenSource, long> askedAt = [];

    /// <summary>Where the server's answers stood as each source's latest pull to have analysed every document was asked (none
    /// named: the empty name): its problems are of every change the server was told before then.</summary>
    private readonly Dictionary<string, long> analysedAt = new(StringComparer.Ordinal);

    /// <summary>Where the server's answers stood as the latest pull to reach each project's own report was asked, by the
    /// project's file: a pull's sources come a project at a time, its own report last, so the project's problems are of
    /// every change the server was told before then (<see cref="UnanalysedSince"/>).</summary>
    private readonly Dictionary<string, long> projectsAnalysedAt = new(PathNames.Comparer);

    /// <summary>Each project's file by the URI its own report names, from its first full report: an unchanged one names
    /// no more than its URI.</summary>
    private readonly Dictionary<string, string> projectReports = new(StringComparer.Ordinal);

    /// <summary>A source's pull analysed every document, or answered (<see cref="AnalysedSince"/>); raised on the UI thread.</summary>
    public event EventHandler? PullAnalysed;

    /// <summary>Whether every source's problems are of a pull asked once the server's answers stood at <paramref name="changes"/>
    /// or later (<see cref="LanguageServer.Changes"/>), so of every change it was told before then.</summary>
    public bool AnalysedSince(long changes)
    {
        UiThread.Check();
        return session is not { } running
            || running.Server.WorkspaceDiagnosticSources.All(source => analysedAt.GetValueOrDefault(source ?? string.Empty, -1) >= changes);
    }

    /// <summary>Lets go of every pull asked before the server's answers stood at <paramref name="changes"/>, each asked again at
    /// once, as the server's word that its solution moved lets them go (<see cref="SolutionMoved"/>): a question of the
    /// solution's problems takes in every change heard before it, never waiting for that word, which comes seconds after.</summary>
    public void AskAgainSince(long changes)
    {
        UiThread.Check();
        // Taken apart first: a pull let go may end at once, leaving the list as it does.
        foreach (CancellationTokenSource asked in askedAt.Where(a => a.Value < changes && !keptThroughMoves.Contains(a.Key)).Select(a => a.Key).ToList())
        {
            asked.Cancel();
        }
    }

    /// <summary>A source's pull asked at <paramref name="changes"/> has analysed every document, or answered.</summary>
    private void Analysed(string? source, long changes)
    {
        string key = source ?? string.Empty;
        if (changes > analysedAt.GetValueOrDefault(key, -1))
        {
            analysedAt[key] = changes;
        }
        PullAnalysed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The projects the server holds whose problems solution-wide analysis has not found as of every change it was
    /// told before <paramref name="changes"/> (<see cref="AnalysedSince"/>), each with whether an earlier pull analysed it:
    /// those whose own report has not come in a pull asked since.</summary>
    public IReadOnlyList<(ProjectModel Project, bool Earlier)> UnanalysedSince(long changes)
    {
        UiThread.Check();
        if (!solutionWide || session is not { } running || workspace is not { } opened)
        {
            return [];
        }
        return [.. (ProjectsNow?.Invoke() ?? opened.Projects).Where(p => Holds(running, p.Path) && !LoadFailed(p.Path))
            .Select(p => (Project: p, At: projectsAnalysedAt.GetValueOrDefault(p.Path, -1)))
            .Where(p => p.At < changes)
            .Select(p => (p.Project, p.At >= 0))];
    }

    /// <summary>Whether a server holds a project: one it said it loaded, or with no word of its loads, one it was started on.</summary>
    private bool Holds(RoslynSession running, string project) =>
        reported.Server == running.Server ? reported.Projects.Contains(project) : running.Projects.Contains(project, PathNames.Comparer);

    /// <summary>A project's own report came in a pull asked as the server's answers stood at <paramref name="stood"/>.</summary>
    private void ProjectAnalysed(string project, long stood)
    {
        if (stood > projectsAnalysedAt.GetValueOrDefault(project, -1))
        {
            projectsAnalysedAt[project] = stood;
        }
    }

    /// <summary>How many pulls the analysis has asked of each source (none named: the empty name).</summary>
    private readonly Dictionary<string, int> pullsAsked = new(StringComparer.Ordinal);

    /// <summary>How many pulls solution-wide analysis has asked of a source of <see cref="LanguageServer.WorkspaceDiagnosticSources"/>
    /// since the service began: what a burst of keys costs the server.</summary>
    public int PullsAsked(string? source) => pullsAsked.GetValueOrDefault(source ?? string.Empty);

    /// <summary>The analysis's last steps, written over in turn (<see cref="AnalysisSteps"/>).</summary>
    private readonly AnalysisStep[] steps = new AnalysisStep[128];
    private int stepsTaken;

    private void Step(AnalysisStepKind kind, string? source = null, int count = 0) =>
        steps[stepsTaken++ % steps.Length] = new AnalysisStep(Stopwatch.GetTimestamp(), kind, source, count);

    /// <summary>The analysis's last steps, oldest first: which pull went when against the open files' pulls and the server's
    /// refreshes, for a test's words as it fails.</summary>
    public IReadOnlyList<AnalysisStep> AnalysisSteps()
    {
        UiThread.Check();
        int kept = Math.Min(stepsTaken, steps.Length);
        return [.. Enumerable.Range(stepsTaken - kept, kept).Select(i => steps[i % steps.Length])];
    }

    /// <summary>An open file's pull begun at its change, held until it ends: the analysis's pulls held open are let go, and
    /// none is asked again until no open file's pull is under way.</summary>
    internal IDisposable FilePulling(string? file = null)
    {
        UiThread.Check();
        filesPulling++;
        Step(AnalysisStepKind.FilePullBegun, file, filesPulling);
        // Taken apart first: a pull let go may end at once, leaving the list as it does.
        foreach (CancellationTokenSource held in askedPulls.Where(p => p.Value).Select(p => p.Key).ToList())
        {
            held.Cancel();
        }
        return new FilePull(this, file);
    }

    /// <summary>The server said its solution moved other than by an open file's text (projects loaded, its generators asked
    /// to run again, a file changed on disk): every analysis pull under way is let go and asked again at once, the first
    /// round's too (but <see cref="keptThroughMoves"/>), since what it has yet to analyse is of a solution gone. The server
    /// keeps each file's result by its project's version, so the pull asked again analyses only what the move reached.</summary>
    private void SolutionMoved()
    {
        // Taken apart first: a pull let go may end at once, leaving the list as it does.
        List<CancellationTokenSource> letGo = [.. askedPulls.Keys.Where(p => !keptThroughMoves.Contains(p))];
        Step(AnalysisStepKind.Refreshed, count: letGo.Count);
        foreach (CancellationTokenSource asked in letGo)
        {
            asked.Cancel();
        }
    }

    /// <summary>Whether an open file's pull is under way, whose problems solution-wide analysis lists once it lands.</summary>
    public bool PullsFiles => filesPulling > 0;

    /// <summary>Done once no open file's pull is under way.</summary>
    private Task FilesPulled() => filesPulling == 0 ? Task.CompletedTask
        : (filesPulled ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

    private sealed class FilePull(CSharpService service, string? file) : IDisposable
    {
        private bool ended;

        public void Dispose()
        {
            if (ended)
            {
                return;
            }
            ended = true;
            service.Step(AnalysisStepKind.FilePullEnded, file, service.filesPulling - 1);
            if (--service.filesPulling == 0 && service.filesPulled is { } waiting)
            {
                service.filesPulled = null;
                waiting.SetResult();
            }
        }
    }

    /// <summary>The analysis's sources whose first pull has not been answered.</summary>
    private int unanswered;

    /// <summary>Whether solution-wide analysis has yet to answer its first pull: an agent's look at the solution's problems
    /// waits for it, as the Problems window fills once it has.</summary>
    public bool IsAnalysing => unanswered > 0;

    /// <summary><see cref="IsAnalysing"/> changed: the analysis began its first round, or that round ended; raised on the
    /// UI thread.</summary>
    public event EventHandler? AnalysingChanged;

    /// <summary>One more source's first pull to answer, or one fewer, said as the first round begins or ends.</summary>
    private void Unanswered(int change)
    {
        bool was = IsAnalysing;
        unanswered += change;
        if (IsAnalysing != was)
        {
            AnalysingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The sources whose pull after the first round has yet to analyse every document (<see cref="IsChecking"/>).</summary>
    private readonly HashSet<string> checking = new(StringComparer.Ordinal);

    /// <summary>Whether solution-wide analysis checks the solution again after its first round: a source's pull asked since
    /// a change, or a change let one go, that has yet to analyse every document. Known only of a server with Passenger's
    /// extension, which says when a pull has; without it a pull is held open with no such word.</summary>
    public bool IsChecking => checking.Count > 0;

    /// <summary><see cref="IsChecking"/> changed; raised on the UI thread.</summary>
    public event EventHandler? CheckingChanged;

    private void Checking(string? source, bool on)
    {
        bool was = IsChecking;
        if (on)
        {
            checking.Add(source ?? string.Empty);
        }
        else
        {
            checking.Remove(source ?? string.Empty);
        }
        if (IsChecking != was)
        {
            CheckingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The reports of each source kept from before the analysis was asked anew (<see cref="AnalyseAnew"/>) that
    /// its first round has not sent again, forgotten once that round has analysed every document.</summary>
    private readonly Dictionary<string, HashSet<ReportKey>> unrenewed = new(StringComparer.Ordinal);

    /// <summary>Has the solution analysed anew, every document's problems sent again whatever the server sent before:
    /// the analysis starts over as at its first round (<see cref="IsAnalysing"/>), its old problems listed until each is
    /// sent again or that round ends without it.</summary>
    public void AnalyseAnew()
    {
        UiThread.Check();
        if (!solutionWide || session is not { IsLoaded: true })
        {
            return;
        }
        unrenewed.Clear();
        foreach ((ReportKey key, WorkspaceReport report) in solutionReports.ToList())
        {
            string source = key.Source ?? string.Empty;
            if (!unrenewed.TryGetValue(source, out HashSet<ReportKey>? kept))
            {
                unrenewed[source] = kept = [];
            }
            kept.Add(key);
            // No result to compare with: the server sends the document's problems whole.
            solutionReports[key] = report with { Previous = null };
        }
        StartAnalysis();
    }

    /// <summary>How long after a pull the server refused it is asked again, doubled while the server keeps refusing, up
    /// to <see cref="RefusedPullsAtMost"/>.</summary>
    private static readonly TimeSpan RefusedPull = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan RefusedPullsAtMost = TimeSpan.FromSeconds(30);

    /// <summary>Solution-wide analysis: every file's errors and warnings across the solution, kept current as code
    /// changes, without a build. Roslyn is asked to analyse every document, and its workspace diagnostics are pulled
    /// again after each change; an open file's are its own pull's, as they are typed.</summary>
    public bool SolutionWide
    {
        get => solutionWide;
        set
        {
            UiThread.Check();
            if (solutionWide == value)
            {
                return;
            }
            solutionWide = value;
            ForgetReports();
            analysing?.Cancel();
            session?.Server.SetOptions(ScopeSettings(value));
            StartAnalysis();
            // The open files no tab shows, whose problems the analysis lists from now on, as they stand.
            foreach (CSharpDocument features in value ? documents.Values.Where(d => d.Stale) : [])
            {
                features.RefreshDiagnostics();
            }
            SolutionProblemsChanged?.Invoke(this, null);
        }
    }

    private (bool Parameters, bool Types) hints = (true, true);

    /// <summary>The inlay hints the editors show, parameter names and types (Settings' two kinds): the server is told to
    /// make those alone, no file asks for any while neither is shown, and a change has every open file ask again at once.</summary>
    public (bool Parameters, bool Types) Hints
    {
        get => hints;
        set
        {
            UiThread.Check();
            if (hints == value)
            {
                return;
            }
            hints = value;
            session?.Server.SetOptions(HintSettings(value));
            Each(document => document.RefreshHints());
        }
    }

    /// <summary>Whether a file's pull asks the server for its inlay hints: while the editors show either kind.</summary>
    internal bool AsksHints => hints.Parameters || hints.Types;

    private bool interceptors = true;

    /// <summary>Whether the editors mark the calls an interceptor takes the place of (Settings' third kind of hint), which
    /// Passenger's extension finds, no server option: no file asks for them while off, turned off their marks go at once,
    /// and turned on every open file asks again.</summary>
    public bool Interceptors
    {
        get => interceptors;
        set
        {
            UiThread.Check();
            if (interceptors == value)
            {
                return;
            }
            interceptors = value;
            Each(document =>
            {
                if (value)
                {
                    document.RefreshHints();
                }
                else
                {
                    document.DropInterceptedHints();
                }
            });
        }
    }

    /// <summary>Roslyn's scope for its analyzers and compiler: every document with solution-wide analysis on, else its own.</summary>
    private static IReadOnlyDictionary<string, object> ScopeSettings(bool solutionWide) => solutionWide ? FullSolution : OwnScope;

    /// <summary>Roslyn's switches for each kind of inlay hint, by the names it asks for them under.</summary>
    private static Dictionary<string, object> HintSettings((bool Parameters, bool Types) shown) => new()
    {
        ["dotnet_enable_inlay_hints_for_parameters"] = shown.Parameters,
        ["csharp_enable_inlay_hints_for_types"] = shown.Types,
    };

    /// <summary>The indentation Roslyn was told to write where no .editorconfig gives one; its own default at first.</summary>
    private IndentOptions told = new();

    /// <summary>Roslyn's indentation where no .editorconfig gives one (its fixes, completions, generated code) made the C#
    /// file being edited's, so what it writes there indents as that file's own lines do. Roslyn's options are the whole
    /// server's, so they follow the file shown; an .editorconfig's, which Roslyn reads itself, come first in any case.</summary>
    public void FollowIndent(OpenDocument? shown)
    {
        UiThread.Check();
        if (shown is null || shown.Language != Languages.Language.CSharp || shown.Indentation.Options == told)
        {
            return;
        }
        told = shown.Indentation.Options;
        session?.Server.SetOptions(IndentSettings(told));
    }

    /// <summary>The options a server is started with for settings as they stand, before any file is shown.</summary>
    internal static Dictionary<string, object> StartOptions(Settings.AppSettings settings) =>
        StartOptions(new IndentOptions(), settings.SolutionWideAnalysis, (settings.ParameterHints, settings.TypeHints));

    /// <summary>The options a server is started with: an indentation, the analysis's scope and the inlay hints shown, each
    /// given a value whatever the settings, so a server taken up by a window whose settings differ takes every one.</summary>
    private static Dictionary<string, object> StartOptions(IndentOptions indent, bool solutionWide, (bool Parameters, bool Types) shown)
    {
        Dictionary<string, object> options = new(IndentSettings(indent), StringComparer.Ordinal);
        foreach ((string name, object value) in ScopeSettings(solutionWide).Concat(HintSettings(shown)))
        {
            options[name] = value;
        }
        return options;
    }

    /// <summary>Roslyn's options for an indentation, by the names it asks for them under.</summary>
    private static Dictionary<string, object> IndentSettings(IndentOptions indent) => new()
    {
        ["indent_style"] = indent.UseTabs ? "tab" : "space",
        ["indent_size"] = indent.Size.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["tab_width"] = indent.TabWidth.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>Every error, warning and message the solution-wide analysis has found, by file, each where it starts as the editor
    /// counts the file's lines; null with it off. An open file's are its own pull's, as they stand.</summary>
    public IReadOnlyList<SolutionProblem>? SolutionProblems
    {
        get
        {
            if (!solutionWide)
            {
                return null;
            }
            List<SolutionProblem> all = [];
            foreach ((string path, IReadOnlyList<SolutionProblem> problems) in analysed)
            {
                if (OpenAt(path) is null)
                {
                    all.AddRange(problems);
                }
            }
            foreach ((OpenDocument open, CSharpDocument features) in documents)
            {
                all.AddRange(OpenProblems(open, features));
            }
            return all;
        }
    }

    /// <summary>One file's problems as <see cref="SolutionProblems"/> has them, for a file it said changed.</summary>
    public IReadOnlyList<SolutionProblem> SolutionProblemsOf(string path) =>
        !solutionWide ? [] : OpenAt(path) is { } open ? OpenProblems(open.Key, open.Value) : analysed.GetValueOrDefault(path) ?? [];

    /// <summary>The open C# or Razor file at a path, with its features; null when it is not open.</summary>
    private KeyValuePair<OpenDocument, CSharpDocument>? OpenAt(string path)
    {
        foreach (KeyValuePair<OpenDocument, CSharpDocument> open in documents)
        {
            if (PathNames.Same(open.Key.Path, path))
            {
                return open;
            }
        }
        return null;
    }

    /// <summary>An open file's errors, warnings and messages: its own pull's, which the workspace's leave out and which follow
    /// typing.</summary>
    private static List<SolutionProblem> OpenProblems(OpenDocument open, CSharpDocument features)
    {
        List<SolutionProblem> problems = [];
        HashSet<(LspRange, string)>? seen = null;
        ServerLines? lines = null;
        foreach (Diagnostic diagnostic in features.Diagnostics)
        {
            if (Listed(diagnostic) && (seen ??= []).Add((diagnostic.Range, diagnostic.Message)))
            {
                lines ??= ServerLines.Of(open.Text.Snapshot);
                problems.Add(new SolutionProblem(open.Path, diagnostic, ServerPlaces.PositionOf(lines, diagnostic.Range.Start)));
            }
        }
        return problems;
    }

    /// <summary>Whether Problems lists a diagnostic: one drawn as an error, a warning or information, as the File tab lists its
    /// marker (<see cref="DiagnosticMarks.Kind"/>), never a hint the editor alone shows.</summary>
    private static bool Listed(Diagnostic diagnostic) => DiagnosticMarks.Kind(diagnostic.Severity) is not null;

    /// <summary>An open file's own diagnostics arrived: the solution's problems include them.</summary>
    internal void FileProblemsChanged(OpenDocument document)
    {
        if (solutionWide)
        {
            SolutionProblemsChanged?.Invoke(this, [document.Path]);
        }
    }

    /// <summary>The reports let go of: the analysis turned on or off, or the server gone.</summary>
    private void ForgetReports()
    {
        solutionReports.Clear();
        reportsOf.Clear();
        analysed.Clear();
        analysedAt.Clear();
        projectsAnalysedAt.Clear();
        projectReports.Clear();
        unrenewed.Clear();
    }

    /// <summary>The reports a pull changed, each URI made a path once and each file with problems looked at as the server read
    /// it (a file not open is the disk's) for breaks only the server counts, its problems placed on the editor's lines, a
    /// source generator's document's where <paramref name="made"/> shows them: off the UI thread, as they come.</summary>
    private static List<WorkspaceReport> Placed(IReadOnlyList<WorkspaceDocumentDiagnosticReport> changed, IReadOnlyDictionary<string, MadeShown> made, IProjectFeed? feed)
    {
        Dictionary<string, string> paths = DocumentUris.ToPaths(changed.Select(r => r.Uri));
        Dictionary<string, ServerLines?> lines = new(PathNames.Comparer);
        List<WorkspaceReport> placed = new(changed.Count);
        foreach (WorkspaceDocumentDiagnosticReport report in changed)
        {
            MadeShown? shown = made.GetValueOrDefault(report.Uri);
            string path = shown is null ? paths[report.Uri] : PathNames.Canonical(shown.Path);
            List<SolutionProblem> problems = [];
            bool unread = feed?.IsUnread(path) == true;
            foreach (Diagnostic diagnostic in report.Items ?? [])
            {
                if (!Listed(diagnostic) || unread && UnknownNames.Says(diagnostic))
                {
                    continue;
                }
                if (!lines.TryGetValue(path, out ServerLines? counted))
                {
                    lines[path] = counted = ServerPlaces.DifferingOnDisk(path);
                }
                LspPosition at = shown?.At?[problems.Count] ?? diagnostic.Range.Start;
                problems.Add(new SolutionProblem(path, diagnostic, ServerPlaces.PositionOf(counted, at)));
            }
            placed.Add(new WorkspaceReport(report.Uri, path, report.ResultId is { } id ? new PreviousResultId(report.Uri, id, report.ProjectContext) : null, problems,
                report.ProjectContext));
        }
        return placed;
    }

    /// <summary>Where the problems the reports list of source generators' documents show, by each report's URI: in the file
    /// of the project's own the code is written from, each at its place there, where every one shows in one such file (a
    /// MAUI page's expressions in its XAML, <see cref="Roslyn.Extension.MadePlaces"/>); else in the code as the build wrote it or
    /// copied (<see cref="GeneratedCode"/>), at its own places, as the server's URI names no file; where the server named them
    /// when it can't say.</summary>
    private async Task<IReadOnlyDictionary<string, MadeShown>> MadeShownAsync(RoslynSession running, IReadOnlyList<WorkspaceDocumentDiagnosticReport> changed,
        CancellationToken cancel)
    {
        List<(WorkspaceDocumentDiagnosticReport Report, Diagnostic[] Listed)> made = [.. changed.Where(r => DocumentUris.GeneratedName(r.Uri) is not null)
            .Select(r => (r, (r.Items ?? []).Where(Listed).ToArray())).Where(r => r.Item2.Length > 0)];
        Dictionary<string, MadeShown> shown = new(StringComparer.Ordinal);
        if (made.Count == 0)
        {
            return shown;
        }
        try
        {
            IReadOnlyList<Roslyn.Extension.MadePlace?> places = await running.MadePlacesAsync([.. made.SelectMany(m => m.Listed.Select(d => new Roslyn.Extension.UriSpan(
                m.Report.Uri, new Roslyn.Extension.Place(d.Range.Start.Line, d.Range.Start.Character), new Roslyn.Extension.Place(d.Range.End.Line, d.Range.End.Character))))], cancel);
            int next = 0;
            foreach ((WorkspaceDocumentDiagnosticReport report, Diagnostic[] listed) in made)
            {
                Roslyn.Extension.MadePlace?[] own = [.. places.Skip(next).Take(listed.Length)];
                next += listed.Length;
                if (own.Length == listed.Length && own.All(p => p is not null) && own.Select(p => p!.Path).Distinct(PathNames.Comparer).Count() == 1)
                {
                    shown[report.Uri] = new MadeShown(own[0]!.Path, [.. own.Select(p => new LspPosition(p!.At.Line, p.At.Character))]);
                    continue;
                }
                IReadOnlyList<LspLocation> written = await running.WrittenAsync([new LspLocation(report.Uri, listed[0].Range)], cancel);
                shown[report.Uri] = new MadeShown(new Uri((await Generated.CopiedAsync(written, cancel))[0].Uri).LocalPath, null);
            }
        }
        catch (LanguageServerFailed) when (!cancel.IsCancellationRequested)
        {
            shown.Clear();
        }
        return shown;
    }

    /// <summary>A file's report let go of, its file's problems merged again by the caller.</summary>
    private void Forget(ReportKey key, string path)
    {
        if (solutionReports.Remove(key) && reportsOf.TryGetValue(path, out List<ReportKey>? keys))
        {
            keys.Remove(key);
            if (keys.Count == 0)
            {
                reportsOf.Remove(path);
            }
        }
    }

    /// <summary>A file's problems merged again from every source's report of it, each once.</summary>
    private void Merge(string path)
    {
        List<SolutionProblem> merged = [];
        HashSet<(LspRange, string)> seen = [];
        foreach (ReportKey key in reportsOf.GetValueOrDefault(path) ?? [])
        {
            foreach (SolutionProblem problem in solutionReports[key].Problems)
            {
                if (seen.Add((problem.Diagnostic.Range, problem.Diagnostic.Message)))
                {
                    merged.Add(problem);
                }
            }
        }
        if (merged.Count > 0)
        {
            analysed[path] = merged;
        }
        else
        {
            analysed.Remove(path);
        }
    }

    /// <summary>Pulls the workspace's diagnostics from every source the server has for them, each in a loop of its own,
    /// the server holding each pull open until the source's next change. Only the first round is background
    /// work.</summary>
    private void StartAnalysis()
    {
        analysing?.Cancel();
        if (!solutionWide || session is not { IsLoaded: true } running)
        {
            return;
        }
        CancellationTokenSource cancel = new();
        analysing = cancel;
        foreach (string? source in running.Server.WorkspaceDiagnosticSources)
        {
            IdeErrors.Observe(AnalyseAsync(running, source, cancel.Token));
        }
    }

    /// <summary>One source's pulls, each asked again as the last answers and no open file's pull is under way, until the
    /// analysis is turned off or the session ends (a server started again is analysed afresh once it has loaded), its reports
    /// listed as the server sends them. A pull the server refuses or cuts short is asked again after a pause that grows while
    /// it keeps refusing; one held open that an open file's change let go, once that file's pull has ended; one the server's
    /// word that its solution moved let go (<see cref="SolutionMoved"/>), at once.</summary>
    private async Task AnalyseAsync(RoslynSession running, string? source, CancellationToken cancel)
    {
        bool first = true;
        bool listed = false;
        TimeSpan pause = RefusedPull;
        // Held from a wait for the open files' pulls until the pull asked after them: the wait ends by way of the thread pool.
        IDisposable? waiting = null;
        BackgroundWork.Begin();
        Unanswered(1);
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                if (!first && running.Server.ExtensionProblem is null)
                {
                    Checking(source, on: true);
                }
                // Looked at again as it ends: a key may have begun another pull meanwhile.
                while (!first && filesPulling > 0)
                {
                    waiting ??= BackgroundWork.Scope();
                    Step(AnalysisStepKind.Waiting, source, filesPulling);
                    await FilesPulled().WaitAsync(cancel);
                }
                List<PreviousResultId> previous = [.. solutionReports
                    .Where(r => r.Key.Source == source && r.Value.Previous is not null)
                    .Select(r => r.Value.Previous!)];
                IReadOnlyDictionary<string, string>? frameworks = running.Server.ExtensionProblem is null ? AnalysedFrameworks() : null;
                long asked = Stopwatch.GetTimestamp();
                long stood = running.Server.Changes;
                Channel<IReadOnlyList<WorkspaceDocumentDiagnosticReport>> streamed = Channel.CreateUnbounded<IReadOnlyList<WorkspaceDocumentDiagnosticReport>>(
                    new UnboundedChannelOptions { SingleReader = true });
                using CancellationTokenSource round = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                // The first round is the analysis's start: no open file's change lets it go, however long it takes.
                askedPulls[round] = !first;
                askedAt[round] = stood;
                if (first && frameworks is null)
                {
                    keptThroughMoves.Add(round);
                }
                pullsAsked[source ?? string.Empty] = PullsAsked(source) + 1;
                Step(AnalysisStepKind.Asked, source, PullsAsked(source));
                TaskCompletionSource analysed = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task<IReadOnlyList<WorkspaceDocumentDiagnosticReport>> pull = running.Server.WorkspaceDiagnosticsAsync(source, previous, reports => streamed.Writer.TryWrite(reports),
                    round.Token, frameworks, () => analysed.TrySetResult());
                waiting?.Dispose();
                waiting = null;
                IReadOnlyList<WorkspaceDocumentDiagnosticReport> answered = [];
                LanguageServerFailed? refused = null;
                bool letGo = false;
                int changed = 0;
                try
                {
                    // Roslyn sends what a pull found and holds it open until the next change, which an earlier pull may have taken.
                    Task<bool> more = streamed.Reader.WaitToReadAsync(CancellationToken.None).AsTask();
                    Task told = analysed.Task;
                    while (await Task.WhenAny(pull, more, told) is Task done && done != pull)
                    {
                        if (done == told)
                        {
                            // Every source analysed, and the pull held open: the first round has its answer, though the pull has none yet.
                            told = pull;
                            changed += await TakeAsync(Drain(streamed.Reader), stood);
                            Step(AnalysisStepKind.Analysed, source, first ? 1 : 0);
                            Answered();
                            Analysed(source, stood);
                            Checking(source, on: false);
                            continue;
                        }
                        List<WorkspaceDocumentDiagnosticReport> reports = Drain(streamed.Reader);
                        // A project's own report unchanged says only that the pull reached the project, not that it reported anything.
                        if (reports.Any(r => r.Kind != "unchanged" || !projectReports.ContainsKey(r.Uri)))
                        {
                            askedPulls[round] = false;
                        }
                        changed += await TakeAsync(reports, stood);
                        more = streamed.Reader.WaitToReadAsync(CancellationToken.None).AsTask();
                    }
                    answered = await pull;
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    letGo = true;
                }
                catch (LanguageServerFailed failed) when (!running.Server.HasExited)
                {
                    refused = failed;
                }
                finally
                {
                    askedPulls.Remove(round);
                    askedAt.Remove(round);
                    keptThroughMoves.Remove(round);
                    streamed.Writer.TryComplete();
                    // Left as the analysis ended, answered or not: its end is nobody's to hear.
                    UnawaitedWork.Dismiss(pull);
                }
                // What a pull sent before it answered or failed is the server's word as much as its answer.
                changed += await TakeAsync([.. Drain(streamed.Reader), .. answered], stood);
                cancel.ThrowIfCancellationRequested();
                Step(letGo ? AnalysisStepKind.LetGo : refused is not null ? AnalysisStepKind.Refused : AnalysisStepKind.Answered, source, changed);
                if (letGo)
                {
                    continue;
                }
                if (refused is not null)
                {
                    IdeErrors.Write($"Solution-wide analysis ({source ?? "every source"}) asks again in {Durations.Said(pause)}: {refused.Message}");
                    await Task.Delay(pause, cancel);
                    pause = TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, RefusedPullsAtMost.Ticks));
                    continue;
                }
                pause = RefusedPull;
                Answered();
                Analysed(source, stood);
                Checking(source, on: false);
                // A source with nothing to hold a pull open on answers at once: it is asked again only now and then.
                if (changed == 0 && Stopwatch.GetElapsedTime(asked) < TimeSpan.FromSeconds(1))
                {
                    Step(AnalysisStepKind.Resting, source);
                    await Task.Delay(TimeSpan.FromSeconds(2), cancel);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Turned off, or the server let go.
        }
        catch (LanguageServerFailed)
        {
            // The server went for good: one started again is analysed afresh once it has loaded.
        }
        finally
        {
            waiting?.Dispose();
            Checking(source, on: false);
            if (first)
            {
                BackgroundWork.End();
                Unanswered(-1);
            }
        }

        // The first round answered: its problems listed, even none, and the analysis no longer under way.
        void Answered()
        {
            if (!first)
            {
                return;
            }
            // What the analysis asked anew kept from before and has not sent again is of documents gone.
            if (unrenewed.Remove(source ?? string.Empty, out HashSet<ReportKey>? gone) && gone.Count > 0)
            {
                HashSet<string> files = new(PathNames.Comparer);
                foreach (ReportKey key in gone)
                {
                    if (solutionReports.TryGetValue(key, out WorkspaceReport? kept))
                    {
                        files.Add(kept.Path);
                        Forget(key, kept.Path);
                    }
                }
                foreach (string path in files)
                {
                    Merge(path);
                }
                SolutionProblemsChanged?.Invoke(this, listed ? files : null);
                listed = true;
            }
            if (!listed)
            {
                SolutionProblemsChanged?.Invoke(this, null);
                listed = true;
            }
            first = false;
            BackgroundWork.End();
            Unanswered(-1);
        }

        // The reports that changed placed off the UI thread and merged into each file's problems, which are said: how many;
        // each project's own, unchanged too, heard as its analysis in the pull asked as the server's answers stood at stood.
        async Task<int> TakeAsync(List<WorkspaceDocumentDiagnosticReport> reports, long stood)
        {
            List<WorkspaceDocumentDiagnosticReport> changed = [];
            foreach (WorkspaceDocumentDiagnosticReport report in reports)
            {
                if (report.Kind != "unchanged")
                {
                    changed.Add(report);
                }
                else if (projectReports.GetValueOrDefault(report.Uri) is { } project)
                {
                    ProjectAnalysed(project, stood);
                }
            }
            if (changed.Count == 0)
            {
                return 0;
            }
            IReadOnlyDictionary<string, MadeShown> made = await MadeShownAsync(running, changed, cancel);
            List<WorkspaceReport> placed = await BackgroundWork.Run(() => Placed(changed, made, Feed), cancel);
            cancel.ThrowIfCancellationRequested();
            HashSet<string> files = new(PathNames.Comparer);
            foreach (WorkspaceReport own in placed)
            {
                if (own.Previous is not null && Holds(running, own.Path))
                {
                    projectReports[own.Uri] = own.Path;
                    ProjectAnalysed(own.Path, stood);
                }
                WorkspaceReport report = Referenced(own);
                ReportKey key = new(source, report.Uri, report.Context?.Id);
                unrenewed.GetValueOrDefault(source ?? string.Empty)?.Remove(key);
                files.Add(report.Path);
                if (solutionReports.TryGetValue(key, out WorkspaceReport? kept) && !PathNames.Same(kept.Path, report.Path))
                {
                    // A generator's document whose problems show in another file now: they go from where they showed.
                    Forget(key, kept.Path);
                    files.Add(kept.Path);
                }
                // A report with no result says the document is gone from the source, or from the project it names.
                if (report.Previous is null && report.Problems.Count == 0)
                {
                    Forget(key, report.Path);
                    continue;
                }
                if (!solutionReports.ContainsKey(key))
                {
                    if (!reportsOf.TryGetValue(report.Path, out List<ReportKey>? keys))
                    {
                        reportsOf[report.Path] = keys = [];
                    }
                    keys.Add(key);
                }
                solutionReports[key] = report;
            }
            foreach (string path in files)
            {
                Merge(path);
            }
            SolutionProblemsChanged?.Invoke(this, listed ? files : null);
            listed = true;
            return changed.Count;
        }
    }

    /// <summary>Every batch of reports a pull has streamed so far, as one list.</summary>
    private static List<WorkspaceDocumentDiagnosticReport> Drain(ChannelReader<IReadOnlyList<WorkspaceDocumentDiagnosticReport>> streamed)
    {
        List<WorkspaceDocumentDiagnosticReport> all = [];
        while (streamed.TryRead(out IReadOnlyList<WorkspaceDocumentDiagnosticReport>? batch))
        {
            all.AddRange(batch);
        }
        return all;
    }

    /// <summary>Starts the server on the workspace's solution, or with none its projects: what the Explorer and the build
    /// see, so their answers agree.</summary>
    public void Start(WorkspaceModel workspace)
    {
        UiThread.Check();
        this.workspace = workspace;
        starting?.Cancel();
        CancellationTokenSource cancel = new();
        starting = cancel;
        IsStopped = false;
        Unavailable = null;
        reloadingRestored = restoreFailed = restoringTheirs = restoredLoaded = toRestoreLoaded = false;
        beforeRestore = null;
        toRestore.Clear();
        restoring.Clear();
        restoredNone.Clear();
        restoreFailedFor.Clear();
        restoredToLoad.Clear();
        restoreWorks.Clear();
        unreadInputs = [];
        generatorsRun = null;
        hearingSaid = false;
        SetState(AssistWords.StartingCSharp);
        BackgroundWork.Begin();
        IdeErrors.Observe(Run(workspace, cancel.Token));
    }

    /// <summary>Gives an open document its C# features, now or once the server is ready: a C# file, or a Razor file
    /// (.razor, .cshtml), which the server's Razor answers for, the C# in it included. A generator's code copied is followed
    /// instead (<see cref="Generated"/>): opened in the server, it would be one of its Miscellaneous Files.</summary>
    public void Attach(OpenDocument document)
    {
        UiThread.Check();
        if (document.Language.Service != Languages.LanguageService.CSharp || documents.ContainsKey(document))
        {
            return;
        }
        if (GeneratedCode.IsCopy(document.Path))
        {
            Generated.Opened(document);
            return;
        }
        CSharpDocument features = new(this, document);
        documents[document] = features;
        if (session is not null)
        {
            ConnectLoaded(session);
        }
    }

    /// <summary>Opens in the server each open file it can have in a project of its own now: every one once all the projects
    /// have loaded, before that one no project of the folder holds, or whose project the server has said it loaded; one come
    /// since its project loaded once a load of it has ended since (<see cref="HeldBack"/>). One opened while its project
    /// loads would be one of the server's Miscellaneous Files meanwhile, whose project it restores.</summary>
    private void ConnectLoaded(RoslynSession started)
    {
        NameLooseFiles(started);
        List<OpenDocument>? connected = null;
        TimeSpan? held = null;
        foreach ((OpenDocument open, CSharpDocument features) in documents)
        {
            if (features.Lsp is null && LibraryHoldOf(open.Path) is { } hold)
            {
                if (started.IsLoaded && libraryHolds.Add(open))
                {
                    IdeErrors.Observe(HoldLibraryAsync(started, open, features, hold));
                }
                continue;
            }
            if (features.Lsp is null && HeldBack(open.Path, out TimeSpan left))
            {
                held = held is { } shorter && shorter < left ? shorter : left;
                continue;
            }
            string? holder = started.IsLoaded ? null : HolderOf(open.Path);
            if ((started.IsLoaded || holder is null || (reported.Server == started.Server && reported.Projects.Contains(holder)))
                && features.Connect(started))
            {
                (connected ??= []).Add(open);
            }
        }
        HoldBack(held);
        foreach (OpenDocument open in connected ?? [])
        {
            Connected?.Invoke(this, open);
        }
    }

    /// <summary>The open files last named to a server as ones it may load by itself (<see cref="NameLooseFiles"/>).</summary>
    private (LanguageServer? Server, HashSet<string> Files) looseNamed = (null, []);

    /// <summary>Names to the server, before it is given them, the open files it may load by itself where no project of the
    /// folder's holds them: those whose own folder is trusted, as the server builds a file-based program with the MSBuild
    /// files beside it. The rest it takes for plain files, whatever is typed in them. The files whose answer changed.</summary>
    private HashSet<string> NameLooseFiles(RoslynSession started)
    {
        HashSet<string> files = [.. documents.Keys.Select(open => open.Path).Where(WorkspaceTrust.Trusts)];
        HashSet<string> before = looseNamed.Server == started.Server ? looseNamed.Files : [];
        if (looseNamed.Server == started.Server && files.SetEquals(before))
        {
            return [];
        }
        looseNamed = (started.Server, files);
        started.NameLooseFiles([.. files.Order(StringComparer.Ordinal)]);
        return [.. files.Except(before), .. before.Except(files)];
    }

    /// <summary>A folder was trusted, or its trust taken back: the open files it holds are named to the server or no longer,
    /// and read again.</summary>
    private void FollowTrust(object? sender, EventArgs e) => UiThread.Post(() =>
    {
        if (disposed || session is not { } current || NameLooseFiles(current) is not { Count: > 0 } changed)
        {
            return;
        }
        foreach ((OpenDocument open, CSharpDocument features) in documents)
        {
            if (features.Lsp is not null && changed.Contains(open.Path))
            {
                PullAgain(open, features);
                features.FindContexts();
            }
        }
    });

    /// <summary>The open files of a library's code the server is being asked to hold.</summary>
    private readonly HashSet<OpenDocument> libraryHolds = [];

    /// <summary>How the server is asked to hold an open file of a library's code before it is opened there: a file of
    /// Passenger's own copy of the library's code (<see cref="RoslynSession.HoldLibraryAsync"/>), or a package's source
    /// Unity fetched, read where it lies (<see cref="RoslynSession.HoldLibrarySourceAsync"/>); null for any other file.</summary>
    private static Func<RoslynSession, Task<bool>>? LibraryHoldOf(string path) =>
        Xaml.LibrarySources.EntryOf(path) is { } entry ? started => started.HoldLibraryAsync(path, entry.Folder, entry.Name)
        : Unity.UnityPackageCache.Holds(path) ? started => started.HoldLibrarySourceAsync(path) : null;

    /// <summary>Where Go to Declaration in C# finds a library's type or member a file names (a XAML file, a C# file's compiled
    /// code), asked of the project holding it (<see cref="Roslyn.Extension.LibraryAsked"/>): its source, else the code the server
    /// writes of its metadata, a generated document in its copy. Null where no server can say or the compilation has no such
    /// type: Passenger's own decompile (<see cref="Xaml.LibrarySources.Decompile(string, string, string, string, bool)"/>)
    /// goes there in its place.</summary>
    public async Task<LspLocation?> LibraryDeclaredAsync(string from, string type, string? member, string? kind, string? id = null)
    {
        if (session is not { IsLoaded: true, Server.ExtensionProblem: null } loaded)
        {
            return null;
        }
        try
        {
            IReadOnlyList<LspLocation> places = await loaded.LibraryDeclarationAsync(from, type, member, kind, id);
            if (places.Count == 0)
            {
                return null;
            }
            (places, _) = await UnloadedSources.OfAsync(places, UnloadedNow?.Invoke() ?? []);
            LspLocation place = (await Generated.CopiedAsync(places))[0];
            return DocumentUris.GeneratedName(place.Uri) is null ? place : null;
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>Opens in the server a file of a library's code once the server holds it as it holds its own copies, with the
    /// solution's projects loaded to read it for (<see cref="LibraryHoldOf"/>), so it is never one of its Miscellaneous Files;
    /// as one where the server can't hold it.</summary>
    private async Task HoldLibraryAsync(RoslynSession started, OpenDocument open, CSharpDocument features, Func<RoslynSession, Task<bool>> hold)
    {
        using (BackgroundWork.Scope())
        {
            try
            {
                await hold(started);
            }
            catch (LanguageServerFailed)
            {
                // A server that ended is started again, which asks anew.
                return;
            }
            finally
            {
                libraryHolds.Remove(open);
            }
        }
        if (session == started && !disposed && documents.GetValueOrDefault(open) == features && features.Connect(started))
        {
            Connected?.Invoke(this, open);
        }
    }

    /// <summary>The project of the folder's a file is shown in: that of the server's context it is shown in, else the one
    /// holding it; null for none.</summary>
    internal string? ProjectOf(OpenDocument document)
    {
        IReadOnlyList<ProjectModel> projects = ProjectsNow?.Invoke() ?? workspace?.Projects ?? [];
        return (CompilationSymbols.Named(projects, document.Path, document.ProjectContext) ?? ProjectModel.Owning(projects, document.Path))?.Path;
    }

    /// <summary>The projects whose compilation each language server has stood on: it answered a file's own diagnostics or a
    /// part of a list of fixes from it, or said it stood when asked for what binds nothing. A list asked in one waits for
    /// the server's first part, as no load's end is left to open before (<see cref="CodeActions"/>).</summary>
    private readonly ConditionalWeakTable<LanguageServer, ConcurrentDictionary<string, bool>> compiled = new();

    /// <summary>Whether the window's language server has stood on the compilation of the project a file is shown in; never
    /// while a test asks as though none had compiled (<see cref="LspDocument.AsIfUncompiled"/>).</summary>
    internal bool HasCompiled(OpenDocument document) =>
        !LspDocument.AsIfUncompiled && Session?.Server is { } server && compiled.TryGetValue(server, out ConcurrentDictionary<string, bool>? stood)
        && ProjectOf(document) is { } project && stood.ContainsKey(project);

    /// <summary>Notes that the server stood on the compilation of the project a file is shown in.</summary>
    internal void Compiled(OpenDocument document)
    {
        if (Session?.Server is { } server && ProjectOf(document) is { } project)
        {
            compiled.GetValue(server, static _ => new(PathNames.Comparer)).TryAdd(project, true);
        }
    }

    /// <summary>The project of the folder's that holds a file, by its path; null for none. Before a program beside it has
    /// been evaluated, which says what it includes, that program, so the file waits for it.</summary>
    private string? HolderOf(string path)
    {
        if (workspace is not { } opened)
        {
            return null;
        }
        IReadOnlyList<ProjectModel> projects = ProjectsNow?.Invoke() ?? opened.Projects;
        return ProjectModel.Owning(projects, path)?.Path
            ?? projects.FirstOrDefault(p => p.IsProgram && !p.IsEvaluated && PathNames.Same(p.Folder, Path.GetDirectoryName(path)!))?.Path;
    }

    /// <summary>A server has said a project loaded, with problems or none: its files open are opened in it.</summary>
    private void Reported(LanguageServer from, string project)
    {
        if (reported.Server != from)
        {
            reported = (from, new HashSet<string>(PathNames.Comparer));
        }
        reported.Projects.Add(project);
        if (session is { } current && current.Server == from)
        {
            Decide(project);
            ConnectLoaded(current);
        }
    }

    public void Detach(OpenDocument document)
    {
        UiThread.Check();
        Generated.Closed(document);
        if (documents.Remove(document, out CSharpDocument? features))
        {
            features.Dispose();
            // One held back from the server may have been the last.
            if (holding is not null && session is { } running)
            {
                ConnectLoaded(running);
            }
        }
    }

    public CSharpDocument? For(OpenDocument document) => documents.GetValueOrDefault(document);

    /// <summary>The server's document for an open file once a server has taken the file in (<see cref="Connected"/>), any
    /// but <paramref name="gone"/>, one whose server ended: at once where one has.</summary>
    public async Task<LspDocument> TakenInAsync(OpenDocument document, LspDocument? gone, CancellationToken cancel)
    {
        UiThread.Check();
        while (true)
        {
            if (For(document)?.Lsp is { } served && served != gone)
            {
                return served;
            }
            TaskCompletionSource taken = new(TaskCreationOptions.RunContinuationsAsynchronously);
            void Heard(object? sender, OpenDocument connected)
            {
                if (connected == document)
                {
                    taken.TrySetResult();
                }
            }
            Connected += Heard;
            try
            {
                await taken.Task.WaitAsync(cancel);
            }
            finally
            {
                Connected -= Heard;
            }
        }
    }

    /// <summary>A file's features let go of and made again: one gone too deep to give the server, closed there.</summary>
    internal void Reattach(OpenDocument document)
    {
        Detach(document);
        Attach(document);
    }

    /// <summary>Opens in the server the files it can have now: one read again after it went too deep.</summary>
    internal void Reconnect()
    {
        if (session is { } running)
        {
            ConnectLoaded(running);
        }
    }

    /// <summary>Loads again the project holding a file, which its last load left out as too deep to read.</summary>
    internal void ReloadHolder(string path)
    {
        if (HolderOf(path) is { } project)
        {
            Reload([project]);
        }
    }

    /// <summary>Lets the open files go and ends the server, or with a <see cref="WarmServer"/> leaves a loaded one there,
    /// its files closed and nothing of this service's hung on it. The server's end (shutdown, exit, a kill when it will
    /// not go) runs on a worker thread, so the process can wait for it once the window's loop has stopped.</summary>
    public ValueTask DisposeAsync()
    {
        UiThread.Check();
        disposed = true;
        UiLanguage.Changed -= FollowLanguage;
        WorkspaceTrust.Changed -= FollowTrust;
        othersPause.Stop();
        typedIn = null;
        Generated.Stop();
        analysing?.Cancel();
        starting?.Cancel();
        following?.Cancel();
        following = null;
        HoldBack(null);
        foreach (CSharpDocument features in documents.Values)
        {
            features.Dispose();
        }
        documents.Clear();
        RoslynSession? ending = session;
        Unhook();
        ServerWatches? watches = watching;
        watching = null;
        unheard = null;
        // Kept once its projects loaded, never in a load under way, whose problems are still coming.
        if (warm is not null && ending is { IsLoaded: true } && !ending.Server.HasExited && batch.Count == 0)
        {
            return new ValueTask(warm.Keep(ending, ProjectProblems, watches));
        }
        watches?.Dispose();
        // Not held: the window's end waits for it with no UI thread to come back to (MainWindow.Ended).
        return ending is null ? ValueTask.CompletedTask : new ValueTask(BackgroundWork.Unheld(() => ending.DisposeAsync().AsTask()));
    }

    /// <summary>Remembers how to take one of this service's handlers off its server again; from the UI thread, or the
    /// server's own as it starts.</summary>
    private void Hook(Action unhook)
    {
        lock (unhooks)
        {
            unhooks.Add(unhook);
        }
    }

    private void Unhook()
    {
        Action[] all;
        lock (unhooks)
        {
            all = [.. unhooks];
            unhooks.Clear();
        }
        foreach (Action unhook in all)
        {
            unhook();
        }
    }

    private async Task Run(WorkspaceModel opening, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        // Start's hold on background work, let go as C# is said to run long or as this ends.
        bool holding = true;
        try
        {
            string? solution = opening.Solution?.Path;
            string[] projects = [.. opening.Projects.Select(p => p.Path)];
            string logs = LogFolder;
            IndentOptions startedWith = told;
            (bool, bool) hintedWith = hints;
            bool wideWith = solutionWide;
            Dictionary<string, object> options = StartOptions(startedWith, wideWith, hintedWith);
            RoslynSession started;
            ServerWatches? handed = null;
            bool loadAgain = false;
            Words loading = solution is not null ? Words.Verbatim(Path.GetFileName(solution)) : AssistWords.ProjectsCount(projects.Length);
            Task<RoslynSession?>? takingAhead = null;
            bool late = false;
            if (warm is null && headStart is { } head && head.TakeServer(opening.Folder, solution, projects, options) is { } startedAhead)
            {
                takingAhead = startedAhead(cancel);
                late = await StillStartingAsync(head, takingAhead, loading, cancel);
                if (late)
                {
                    EndHold();
                }
            }
            RoslynSession? takenAhead = takingAhead is null ? null : await takingAhead;
            if (takenAhead is not null)
            {
                started = takenAhead;
                Hear(started.Server, opening.Folder);
                // Started with the default settings: this window's from now on.
                started.Server.ReplaceOptions(options);
                // What it said while no window listened, its projects' load among it, heard now in order, and only then ready.
                hearingSaid = true;
                started.Server.ReleaseSaid();
                UiThread.Post(() => Heard(takenAhead));
                // What it asks for from now on is this window's to answer.
                if (started.Fed)
                {
                    started.Server.Feed = Feed;
                }
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) started ahead taken up for {opening.Folder}, {loading.English} {(started.IsLoaded ? "loaded" : "loading")}"));
                IdeErrors.Observe(TimeFirstColoursAsync(started, began, cancel));
                IdeErrors.Observe(TimeActiveFileAsync(started, began));
            }
            else if (warm?.Take(opening.Folder, solution, projects, Feed) is { } taken)
            {
                started = taken.Session;
                Hear(started.Server, opening.Folder);
                HearKept(taken.Problems);
                started.Server.ReplaceOptions(options);
                loadAgain = taken.LoadAgain;
                handed = taken.Watches;
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) taken up warm for {opening.Folder}, {loading.English} loaded{(loadAgain ? ", to load again" : string.Empty)}"));
            }
            else
            {
                // Started on a worker: the process, its log and the wait for its answer are no work for the window's thread.
                Func<Task<IReadOnlyList<string>>>? first = FirstProjects is { } ahead ? () => UiThread.InvokeAsync(async () =>
                {
                    IReadOnlyList<string> named = await ahead();
                    if (named.Count > 0)
                    {
                        IdeErrors.Write($"C# language server loads {string.Join(", ", named.Select(Path.GetFileNameWithoutExtension))} first, for the file shown");
                    }
                    return named;
                }) : null;
                IProjectFeed? feed = Feed;
                started = await BackgroundWork.Run(async () =>
                {
                    RoslynSession begun = await RoslynSession.StartAsync(opening.Folder, solution, projects, logs, cancel, options, server => Hear(server, opening.Folder), first, feed, ServerCache);
                    // Said as its start comes back, however long the window's thread takes to get to it.
                    if (!cancel.IsCancellationRequested)
                    {
                        string copy = begun.Server.ServerCopy is { } from ? $", run from its copy in {from}" : string.Empty;
                        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {begun.Server.ProcessId}) started for {opening.Folder} in {Durations.Said(Stopwatch.GetElapsedTime(began))}{copy}, loading {loading.English}"));
                    }
                    return begun;
                }, cancel);
                if (cancel.IsCancellationRequested)
                {
                    // Disposed, or started again, just as this server started: nothing else will end it.
                    await started.DisposeAsync();
                    return;
                }
                IdeErrors.Observe(TimeFirstColoursAsync(started, began, cancel));
                IdeErrors.Observe(TimeActiveFileAsync(started, began));
            }
            // Its own titles of the actions Passenger runs, in the language it speaks, asked as it begins to load.
            IdeErrors.Observe(ServerTitles.LearnAsync(started, CancellationToken.None));
            TaskCompletionSource loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            TaskCompletionSource gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
            EventHandler onLoaded = (_, _) => loaded.TrySetResult();
            EventHandler onColours = (_, _) => UiThread.Post(() =>
            {
                foreach ((OpenDocument open, CSharpDocument features) in documents)
                {
                    ColourAgain(open, features);
                }
                Generated.Changed();
            });
            EventHandler onDiagnostics = (_, _) => UiThread.Post(() =>
            {
                Moved(started);
                Refreshed(started);
            });
            // Projects loaded: the file shown's first, then the rest, or one loaded again.
            EventHandler onProjects = (_, _) =>
            {
                int ended = started.Server.ProjectLoads;
                UiThread.Post(() =>
                {
                    Moved(started);
                    ProjectsChanged();
                    LetGoOfUnloaded();
                    LoadsEnded(started, ended);
                });
            };
            EventHandler<ProjectGiven> onGiven = (_, built) => OnProjectGiven(started.Server, built);
            EventHandler<string> onAsked = (_, _) => OnProjectAsked(started.Server);
            EventHandler<string> onExited = (_, _) =>
            {
                gone.TrySetResult();
                UiThread.Post(() => OnExited(started));
            };
            EventHandler<string> onHung = (_, why) => UiThread.Post(() => OnNotResponding(started, why));
            EventHandler<long> onHeld = (_, held) => UiThread.Post(() => OnHeldTooMuch(started, held));
            EventHandler<BusySpell> onBusy = (_, spell) => UiThread.Post(() => OnBusy(started, spell));
            EventHandler<LongWait> onWaited = (_, wait) =>
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}): {wait.Asked}: {wait.Conversation}"));
                UiThread.Post(() => OnWaitedLong(started, wait));
            };
            started.Loaded += onLoaded;
            started.Server.ColoursRefreshRequested += onColours;
            started.Server.DiagnosticsRefreshRequested += onDiagnostics;
            started.Server.ProjectsLoaded += onProjects;
            started.Server.ProjectGiven += onGiven;
            started.Server.ProjectAsked += onAsked;
            started.Server.Exited += onExited;
            started.Server.NotResponding += onHung;
            started.Server.HeldTooMuch += onHeld;
            started.Server.Busy += onBusy;
            started.Server.Waited += onWaited;
            started.Server.HtmlServer = HtmlServer;
            if (hangs > 0)
            {
                // In place of servers ended for not responding: a stuck spell that would only begin again is given longer.
                started.Server.ResponseLimit *= Math.Pow(2, hangs);
            }
            Hook(() =>
            {
                // A server kept for another window asks that window's HTML server, or none.
                started.Server.HtmlServer = null;
                started.Loaded -= onLoaded;
                started.Server.ColoursRefreshRequested -= onColours;
                started.Server.DiagnosticsRefreshRequested -= onDiagnostics;
                started.Server.ProjectsLoaded -= onProjects;
                started.Server.ProjectGiven -= onGiven;
                started.Server.ProjectAsked -= onAsked;
                started.Server.Exited -= onExited;
                started.Server.NotResponding -= onHung;
                started.Server.HeldTooMuch -= onHeld;
                started.Server.Busy -= onBusy;
                started.Server.Waited -= onWaited;
            });
            session = started;
            // Next turn, by when the window has what it keeps; one still loading goes as its load ends.
            UiThread.Post(LetGoOfUnloaded);
            ForgetArrivals();
            watching?.Dispose();
            if (handed is not null)
            {
                handed.Follow(opening.Folder);
            }
            watching = handed ?? new ServerWatches(started.Server, opening.Folder);
            LetGoOfGoing(watching, started);
            foreach (FolderChanges held in unheard?.Take() ?? [])
            {
                watching.Heard(held);
            }
            if (loadAgain)
            {
                // Files came since it loaded them: waited for as its load is.
                started.LoadAgain(projects);
            }
            if (found.Count > 0)
            {
                started.Reload([.. found.Distinct(PathNames.Comparer)]);
                found.Clear();
            }
            // One that ended before Exited was listened to (as its start came back to this thread) is replaced as any that ends.
            if (started.Server.Ended is not null)
            {
                gone.TrySetResult();
                UiThread.Post(() => OnExited(started));
            }
            // Settings changed as it started went to no server, or to the one before: told now.
            if (told != startedWith)
            {
                started.Server.SetOptions(IndentSettings(told));
            }
            if (hints != hintedWith)
            {
                started.Server.SetOptions(HintSettings(hints));
            }
            if (solutionWide != wideWith)
            {
                started.Server.SetOptions(ScopeSettings(solutionWide));
            }
            SetState(started.Solution is { } opened ? AssistWords.LoadingSolution(Words.Verbatim(Path.GetFileName(opened))) : AssistWords.LoadingProjects);
            ConnectLoaded(started);
            if (!started.IsLoaded)
            {
                TimeSpan slow = SlowLoad;
                // A wait with no fault to leave behind: a window gone meanwhile never hears its end.
                await Task.WhenAny(loaded.Task, gone.Task, Task.Delay(slow, cancel));
                cancel.ThrowIfCancellationRequested();
                if (!loaded.Task.IsCompleted && !gone.Task.IsCompleted && session == started)
                {
                    late = true;
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) had not loaded {loading.English} after {Durations.Said(slow)}, and goes on loading it"));
                    Words still = AssistWords.StillLoading(loading, Durations.Words(slow));
                    SetState(still);
                    LoadRanLong?.Invoke(this, new ServerSaid(WithFailed(still), ProblemSeverity.Warning));
                    EndHold();
                    // Never given up while the server lives: a large solution on a slow machine loads in its own time.
                    await Task.WhenAny(loaded.Task, gone.Task, Task.Delay(Timeout.InfiniteTimeSpan, cancel));
                    cancel.ThrowIfCancellationRequested();
                }
                if (!loaded.Task.IsCompleted || session != started)
                {
                    // Ended or let go as it loaded: OnExited says so, starting another or leaving C# stopped.
                    return;
                }
            }
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) loaded {loading.English} in {Durations.Said(Stopwatch.GetElapsedTime(began))}"));
            ConnectLoaded(started);
            loadedAt = (started, Stopwatch.GetTimestamp());
            SetState(AssistWords.CSharpReady);
            if (late)
            {
                LoadRanLong?.Invoke(this, new ServerSaid(AssistWords.CSharpReadyAfter(loading, Durations.Words(Stopwatch.GetElapsedTime(began))), null));
            }
            RefreshAll();
            StartAnalysis();
        }
        catch (Exception error) when (error is OperationCanceledException || cancel.IsCancellationRequested)
        {
            // Given up (another folder opened, the window closed): however its end came, there is nothing to say of it.
        }
        catch (LanguageServerFailed failed) when (failed.Ended)
        {
            IdeErrors.Write($"The C# language server ended as it started for {opening.Folder}: {failed}");
            Progress = null;
            Lost(workspace ?? opening, AssistWords.ServerEndedAsStarted);
        }
        catch (Exception error)
        {
            Words why = error is LanguageServerFailed failed ? failed.Why : RefusedException.Of(error);
            IdeErrors.Write($"The C# language server could not start for {opening.Folder}: {error}");
            Progress = null;
            Unavailable = why;
            SetState(AssistWords.CSharpUnavailable(why));
        }
        finally
        {
            EndHold();
        }

        // Once said to run long, C# waits on in the server's own time, which nothing waiting for the IDE to be quiet waits out.
        void EndHold()
        {
            if (holding)
            {
                holding = false;
                UiThread.Post(() => BackgroundWork.End());
            }
        }
    }

    /// <summary>Waits up to <see cref="SlowLoad"/> for the server started ahead, then, unless it has come or its start was
    /// given up, says C# is still starting and what for: its projects' design-time builds, every one of which it waits for
    /// before it loads any, or its own start. Whether it said so; the caller waits on however long the start takes.</summary>
    private async Task<bool> StillStartingAsync(HeadStart ahead, Task taking, Words loading, CancellationToken cancel)
    {
        TimeSpan slow = SlowLoad;
        // A wait with no fault to leave behind: the start's own is the caller's.
        await Task.WhenAny(taking, Task.Delay(slow, cancel));
        if (taking.IsCompleted || cancel.IsCancellationRequested)
        {
            return false;
        }
        string awaited = ahead.Builds.IsCompleted ? "the language server" : "its design-time builds";
        IdeErrors.Write($"C# language server started ahead for {ahead.Folder} had not begun loading {loading.English} after {Durations.Said(slow)}: it waits for {awaited}, and C# for it");
        Words still = AssistWords.StillStarting(loading, Durations.Words(slow), ahead.Builds.IsCompleted ? "server" : "builds");
        SetState(still);
        LoadRanLong?.Invoke(this, new ServerSaid(WithFailed(still), ProblemSeverity.Warning));
        return true;
    }

    /// <summary>Listens to a server on a folder as it starts, before it is asked to load anything (or as a warm one is taken
    /// up); on the server's thread, where its errors and warnings go to the log at once and only what the window shows
    /// crosses to it.</summary>
    private void Hear(LanguageServer server, string folder)
    {
        RestoreReports restores = new();
        EventHandler<LogMessageParams> logged = (_, message) =>
        {
            // The server's own project for files no project holds yet is restored as it is made: not a problem of the person's.
            if (message.Type == MessageType.Error || (message.Type == MessageType.Warning && !CanonicalProject.IsAbout(message.Message)))
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {server.ProcessId}) {(message.Type == MessageType.Error ? "error" : "warning")}: {message.Message}"));
            }
            if (message.Type == MessageType.Error)
            {
                long at = Stopwatch.GetTimestamp();
                UiThread.Post(() => unsaid ??= (message.Message, at));
            }
            if (LoadReport.Read(message.Message, server.LoaderWords) is { } read)
            {
                LoadReport report = read.Problem is { } problem ? read with { Problem = Bdd.FeatureLoadProblems.Said(problem) } : read;
                string? unwritable = report.Problem is { Severity: ProblemSeverity.Error } error ? FolderAccess.Unwritable(error, folder) : null;
                UiThread.Post(() => OnLoadReport(server, unwritable is null ? report : report with { Problem = Unwritable(unwritable, report.Problem!) }));
            }
            foreach (LoadReport failure in restores.Hear(message.Message, InFolder, server.LoaderWords))
            {
                ProjectLoadProblem failed = failure.Problem!;
                string? unwritable = FolderAccess.Unwritable(failed, folder);
                UiThread.Post(() => OnLoadReport(server, failure with
                {
                    Problem = unwritable is null ? failed with { Message = InFolder(failed.Message) } : Unwritable(unwritable, failed),
                }));
            }
        };
        EventHandler<LogMessageParams> shown = (_, message) =>
        {
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {server.ProcessId}) says: {message.Message}"));
            UiThread.Post(() => OnShown(server, message));
        };
        EventHandler<WorkProgress> progressed = (_, progress) => UiThread.Post(() => OnProgress(server, progress));
        // Said as it is heard, from its start on: one that ends before the window listens (OnExited) is in the log all the same.
        EventHandler<string> ended = (_, why) => IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The C# language server (process {server.ProcessId}) ended: {why}"));
        server.Logged += logged;
        server.Shown += shown;
        server.Progressed += progressed;
        server.Exited += ended;
        Hook(() =>
        {
            server.Logged -= logged;
            server.Shown -= shown;
            server.Progressed -= progressed;
            server.Exited -= ended;
        });
    }

    /// <summary>A message the server shows: in the status bar, an error as an error and a warning as a warning. Roslyn's
    /// toast that there were problems loading a project and to see the log is said as what it logged (the project and
    /// its warning or error); another that says to see the log for an error is the error it logged just before.</summary>
    private void OnShown(LanguageServer from, LogMessageParams message)
    {
        if (disposed || (session is { } current && current.Server != from))
        {
            return;
        }
        (string Text, long At)? reason = unsaid;
        unsaid = null;
        if (message.Type is MessageType.Error or MessageType.Warning && batch.Count > batchSaid)
        {
            SayLoadProblems();
            return;
        }
        if (message.Type == MessageType.Warning && toRestoreLoaded)
        {
            return;
        }
        ProblemSeverity? severity = message.Type switch { MessageType.Error => ProblemSeverity.Error, MessageType.Warning => ProblemSeverity.Warning, _ => null };
        // The server's own words, as it writes them.
        Said?.Invoke(this, new ServerSaid(Words.Verbatim(message.Type == MessageType.Error && reason is { } error && Stopwatch.GetElapsedTime(error.At) < ReasonWindow
            ? Readable(error.Text, workspace?.Folder)
            : message.Message), severity));
    }

    /// <summary>The server said its diagnostics moved: the solution's analysis and each shown file's are pulled again, a file
    /// no tab shows once shown or asked (<see cref="PullsWhenShown"/>); held while a test holds it (<see
    /// cref="HoldRefreshesPastRestore"/>).</summary>
    private void Refreshed(RoslynSession from)
    {
        if (refreshesHeld is { } held)
        {
            refreshHeard = from;
            held.TrySetResult();
            return;
        }
        if (refreshesHeldUntil is { IsCompleted: false })
        {
            heardWhileHeld = from;
            return;
        }
        if (session == from)
        {
            SolutionMoved();
            if (generatorsRun is { Run: null })
            {
                generatorsRun = null;
            }
        }
        foreach ((OpenDocument open, CSharpDocument features) in documents)
        {
            PullAgain(open, features);
        }
        Generated.Changed();
    }

    /// <summary>Holds the server's word that its diagnostics moved from now until the loads after its next restore have
    /// ended, then says it as their end is heard: a word the server sent of changes made before those loads, heard after
    /// them, as on a loaded machine; for a test. Done once a word is held.</summary>
    public Task HoldRefreshesPastRestore()
    {
        UiThread.Check();
        refreshesHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return refreshesHeld.Task;
    }

    /// <summary>Holds the server's word that its diagnostics moved until <paramref name="until"/> has ended, then says the last
    /// word heard meanwhile: as a server with nothing new to say would say none, for a test of what pulls a file again
    /// without it.</summary>
    public void HoldRefreshes(Task until)
    {
        UiThread.Check();
        refreshesHeldUntil = until;
        IdeErrors.Observe(LetGoOfRefreshesOnceAsync(until));
    }

    /// <summary>What a test holds the server's word that its diagnostics moved until (<see cref="HoldRefreshes"/>), and the
    /// server last heard to say so meanwhile.</summary>
    private Task? refreshesHeldUntil;
    private RoslynSession? heardWhileHeld;

    private async Task LetGoOfRefreshesOnceAsync(Task until)
    {
        await until.Ended();
        UiThread.Post(() =>
        {
            if (refreshesHeldUntil != until)
            {
                return;
            }
            refreshesHeldUntil = null;
            if (heardWhileHeld is { } heard)
            {
                heardWhileHeld = null;
                Refreshed(heard);
            }
        });
    }

    /// <summary>A test's hold on the server's word that its diagnostics moved, done once a word is held, and the server last
    /// heard to say so meanwhile.</summary>
    private TaskCompletionSource? refreshesHeld;
    private RoslynSession? refreshHeard;

    /// <summary>Holds the window's hearing of the end of the batch in which a project the server restored loads again until
    /// <paramref name="until"/> has ended, as a server loading the project once more in that batch keeps its end, for a
    /// test: done once one is held. What the server says meanwhile is heard as it comes.</summary>
    public Task HoldBatchEndPastRestore(Task until)
    {
        UiThread.Check();
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        batchEndHeld = (until, reached);
        return reached.Task;
    }

    /// <summary>The end of a batch a test holds the hearing of (<see cref="HoldBatchEndPastRestore"/>), and what is done once
    /// one is.</summary>
    private (Task Until, TaskCompletionSource Reached)? batchEndHeld;

    private async Task HearBatchEndAsync(LanguageServer from, LoadReport report, Task until)
    {
        await until.Ended();
        UiThread.Post(() => OnLoadReport(from, report));
    }

    /// <summary>Ends a test's hold on the server's word that its diagnostics moved, the word held said after what is heard
    /// now.</summary>
    private void LetGoOfRefreshes()
    {
        if (refreshesHeld is null)
        {
            return;
        }
        refreshesHeld = null;
        if (refreshHeard is { } heard)
        {
            refreshHeard = null;
            UiThread.Post(() => Refreshed(heard));
        }
    }

    /// <summary>What the server logged of a project's load: a warning or error replaces what the project's last load
    /// reported (the first of a batch) or joins it; a load with none takes them away; a batch's end says any problems the
    /// toast did not, and a failed restore's are said as it fails.</summary>
    private void OnLoadReport(LanguageServer from, LoadReport report)
    {
        if (disposed || (session is { } current && current.Server != from))
        {
            return;
        }
        LetGoOfQuietRestores();
        loadSaid = Stopwatch.GetTimestamp();
        // Of the projects restored together, each is told of by itself, as one restored alone is.
        if (report.Project is { } together && RestoredTogether.IsOne(together))
        {
            string? named = report.Problem is not { } said ? null : said.Under ?? (RestoredTogether.IsOne(said.Project) ? session?.Solution : said.Project);
            report = report with { Project = named, Problem = named is null ? null : report.Problem! with { Project = named, Under = null } };
        }
        // Restored without what is gone from it, it is the solution all the same.
        if (session?.Solution is { } whole)
        {
            report = report with
            {
                Project = report.Project is { } given && GoneProjects.IsFilter(given) ? whole : report.Project,
                Problem = report.Problem is { } met && GoneProjects.IsFilter(met.Project) ? met with { Project = whole } : report.Problem,
            };
        }
        switch (report)
        {
            case { Kind: LoadReportKind.Problem or LoadReportKind.RestoreFailed, Problem: { } problem }:
                // A load that met problems is a load all the same.
                restoredLoaded |= report.Kind == LoadReportKind.Problem && restoredToLoad.Remove(problem.Project);
                bool awaited = report.Kind == LoadReportKind.Problem && toRestore.Remove(problem.Project);
                if (!batch.Any(p => PathNames.Same(p.Project, problem.Project)) || !loadProblems.ContainsKey(problem.Project))
                {
                    loadProblems[problem.Project] = [];
                }
                if (!loadProblems[problem.Project].Contains(problem))
                {
                    loadProblems[problem.Project].Add(problem);
                }
                batch.Add(problem);
                ProjectProblemsChanged?.Invoke(this, EventArgs.Empty);
                Reported(from, problem.Project);
                if (awaited)
                {
                    PackagesRestored?.Invoke(this, EventArgs.Empty);
                }
                if (report.Kind == LoadReportKind.RestoreFailed)
                {
                    restoreFailed = true;
                    restoreFailedFor.Add(problem.Project);
                    // Its errors named by the path restored, not a project of it: it restored none.
                    if (report.Project is { } restored && PathNames.Same(restored, problem.Project))
                    {
                        restoredNone.Add(restored);
                    }
                    SayLoadProblems();
                }
                break;
            case { Kind: LoadReportKind.Restoring }:
                if (!restoringTheirs)
                {
                    restoreFailedFor.Clear();
                    beforeRestore = reported.Projects.Count > 0 && BuildsStand?.Invoke([.. reported.Projects]) is { } stand ? (reported.Projects.Count, stand) : null;
                }
                restoringTheirs = true;
                // The restore's work is under way among these: once each has ended, so has it, whatever its log says.
                restoreWorks.UnionWith(works.Keys);
                if (report.Project is { } begun)
                {
                    restoring.Add(begun);
                }
                break;
            case { Kind: LoadReportKind.Restored }:
                RestoreEnded();
                break;
            case { Kind: LoadReportKind.ToRestore, Project: { } without }:
                restoredLoaded |= restoredToLoad.Remove(without);
                toRestore.Add(without);
                toRestoreLoaded = true;
                // Not told as loaded, so its open files stay out of the server until the load after the restore, and no error is made of them.
                if (loadProblems.Remove(without))
                {
                    ProjectProblemsChanged?.Invoke(this, EventArgs.Empty);
                }
                break;
            case { Kind: LoadReportKind.Loaded, Project: { } project }:
                restoredLoaded |= restoredToLoad.Remove(project);
                bool packagesBack = toRestore.Remove(project);
                bool hadProblems = loadProblems.Remove(project);
                // Taken out first: the files come under it are decided as a load that took it in decides them.
                Reported(from, project);
                if (hadProblems)
                {
                    ProjectProblemsChanged?.Invoke(this, EventArgs.Empty);
                }
                if (packagesBack)
                {
                    PackagesRestored?.Invoke(this, EventArgs.Empty);
                }
                // The project the status bar named loads cleanly now (its vulnerable package updated): it says so.
                if (saidProject is { } named && PathNames.Same(named, project))
                {
                    saidProject = null;
                    Said?.Invoke(this, new ServerSaid(AssistWords.LoadedWithoutProblems(Words.Verbatim(Shown(project))), null));
                }
                break;
            case { Kind: LoadReportKind.BatchEnded } when restoredLoaded && batchEndHeld is { } hold:
                batchEndHeld = null;
                hold.Reached.TrySetResult();
                IdeErrors.Observe(HearBatchEndAsync(from, report, hold.Until));
                break;
            case { Kind: LoadReportKind.BatchEnded }:
                if (reloadingRestored || restoredLoaded)
                {
                    WaitForGenerators();
                    if (restoredToLoad.Count == 0)
                    {
                        LetGoOfRefreshes();
                    }
                }
                reloadingRestored = restoredLoaded = false;
                restoreFailed = false;
                // Every load of the batch was given its builds, or failed without them.
                buildsAsked = 0;
                if (batch.Count > batchSaid)
                {
                    SayLoadProblems();
                }
                else if (toRestoreLoaded && toRestore.FirstOrDefault() is { } owed)
                {
                    saidProject = owed;
                    Said?.Invoke(this, new ServerSaid(AssistWords.RestoringPackagesGone(Words.Verbatim(Shown(owed)), toRestore.Count - 1), null));
                }
                toRestoreLoaded = false;
                batch.Clear();
                batchSaid = 0;
                break;
        }
    }

    /// <summary>A restore of the person's projects ended: those it restored are to load again, a solution's all of them.</summary>
    private void RestoreEnded()
    {
        foreach (string restored in restoringTheirs ? restoring.Where(r => !restoredNone.Contains(r)) : [])
        {
            if (WorkspaceModel.IsSolution(restored))
            {
                reloadingRestored = true;
                if (beforeRestore is { } before)
                {
                    IdeErrors.Observe(LetGoWhereNothingMovedAsync(before));
                }
            }
            else if (!restoreFailedFor.Contains(restored))
            {
                restoredToLoad.Add(restored);
            }
        }
        restoringTheirs = false;
        restoring.Clear();
        restoredNone.Clear();
        restoreWorks.Clear();
    }

    /// <summary>The server's work under way as a restore of the person's projects began, its progress tokens, the restore's
    /// own among them: emptied as each ends, which ends the restore however its last line was worded.</summary>
    private readonly HashSet<string> restoreWorks = new(StringComparer.Ordinal);

    /// <summary>The problems a server taken up warm loaded its projects with, heard as its load reported them: in Problems,
    /// and said in the status bar as its batch's end said them.</summary>
    private void HearKept(IReadOnlyList<ProjectLoadProblem> problems)
    {
        if (problems.Count == 0)
        {
            return;
        }
        foreach (ProjectLoadProblem problem in problems)
        {
            if (!loadProblems.TryGetValue(problem.Project, out List<ProjectLoadProblem>? listed))
            {
                loadProblems[problem.Project] = listed = [];
            }
            listed.Add(problem);
            batch.Add(problem);
        }
        ProjectProblemsChanged?.Invoke(this, EventArgs.Empty);
        SayLoadProblems();
        batch.Clear();
        batchSaid = 0;
    }

    /// <summary>The status bar's word on the batch's load problems: the first error, else the first warning, by project and
    /// in the server's words, and how many more Problems lists.</summary>
    private void SayLoadProblems()
    {
        batchSaid = batch.Count;
        ProjectLoadProblem first = batch.OrderBy(p => p.Severity).First();
        saidProject = first.Project;
        int more = batch.Distinct().Count() - 1;
        string kind = first.Severity == ProblemSeverity.Error ? "error" : "warning";
        Words project = Words.Verbatim(Shown(first.Listed));
        Words message = first.Said;
        Said?.Invoke(this, new ServerSaid(more == 0 ? AssistWords.MetLoading(kind, project, message)
            : AssistWords.MetLoadingAndMore(kind, project, message, first.Message.EndsWith('.') ? "sentence" : "clause", more), first.Severity, first));
    }

    /// <summary>A project as the status bar names it.</summary>
    private string Shown(string project) => PathNames.Shown(project, workspace?.Folder);

    /// <summary>The status bar's word on the server's work, each piece by its token: its title, and whether it is held back
    /// from the person, as the canonical project's restore is (a restore is held until it names a project of theirs).</summary>
    private void OnProgress(LanguageServer from, WorkProgress progress)
    {
        if (disposed || (session is { } current && current.Server != from))
        {
            return;
        }
        if (progress.Ended)
        {
            if (restoreWorks.Remove(progress.Token) && restoreWorks.Count == 0 && restoringTheirs)
            {
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {from.ProcessId}) ended the work its restore was under way in without its log saying the restore ended"));
                RestoreEnded();
            }
            works.Remove(progress.Token, out Work? ended);
            if (ended is { Held: true } || (shownWork is not null && shownWork != progress.Token))
            {
                return;
            }
            shownWork = null;
            Progress = null;
            if (works.Count == 0 && IsReady && !ReloadingRestored(null))
            {
                openedBy = from;
            }
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (!works.TryGetValue(progress.Token, out Work? work))
        {
            // A restore's start names no project: what it then restores says whose it is.
            work = new Work(progress.Title) { Held = IsRestore(from, progress.Title) };
            works[progress.Token] = work;
        }
        else if (progress.Message is { Length: > 0 })
        {
            work.Held = false;
        }
        if (progress.Message is { Length: > 0 } said)
        {
            work.Said = said;
            work.Held |= CanonicalProject.IsNamedIn(said, ProjectNames);
        }
        if (work.Held)
        {
            if (shownWork == progress.Token)
            {
                shownWork = null;
                Progress = null;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
            return;
        }
        shownWork = progress.Token;
        if (openedBy != from && from.LoaderWords?.IsLoad(work.Title) == true && session is { } opening)
        {
            Progress = Opening(opening);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return;
        }
        // The server's own title for its work, as it writes it.
        Words what = ((IsRestore(from, work.Title) && work.Said is { } restoring ? session?.Solution is { } whole ? RestoredTogether.Named(restoring, whole) : restoring : null) ?? work.Title ?? work.Said) is { } titled ? Words.Verbatim(titled.TrimEnd('.', '…')) : AssistWords.ServerWorking;
        Progress = progress.Percentage is { } percent ? AssistWords.ServerWorkDone(what, percent) : AssistWords.Waiting(what);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>How far the opening of a folder is: how many of its projects have loaded, each counted once however many rounds the
    /// server loads them in, so the number only goes up; then, where a restore brought some packages, that those load again.</summary>
    private Words Opening(RoslynSession opening)
    {
        if (toOpen.Server != opening.Server)
        {
            HashSet<string> gone = new((ProjectsNow?.Invoke() ?? workspace?.Projects ?? []).Where(p => !p.Exists).Select(p => p.Path), PathNames.Comparer);
            toOpen = (opening.Server, opening.Projects.Count(p => !gone.Contains(p)));
        }
        int loaded = reported.Server == opening.Server ? Math.Min(reported.Projects.Count, toOpen.Count) : 0;
        return loaded == toOpen.Count && ReloadingRestored(null) ? AssistWords.LoadingAgain : AssistWords.LoadingOf(loaded: loaded, count: toOpen.Count);
    }

    /// <summary>How many projects a server was started with, without those a solution lists whose files are gone.</summary>
    private (LanguageServer? Server, int Count) toOpen;

    /// <summary>The server that has loaded all it was started with, its restore's projects again too: what it loads from then on is
    /// said as its own work.</summary>
    private LanguageServer? openedBy;

    /// <summary>Whether the server's work of a title is a restore, whose start names no project yet: by its loader's words, else
    /// the English resource.</summary>
    private static bool IsRestore(LanguageServer from, string? title) => from.LoaderWords is { } words ? words.IsRestore(title) : title == "Restore";

    /// <summary>The server's work under way, by its progress token.</summary>
    private readonly Dictionary<string, Work> works = new(StringComparer.Ordinal);

    /// <summary>The token of the work the status bar shows.</summary>
    private string? shownWork;

    /// <summary>A piece of the server's work: its title, said as it began, what it last said it was doing, and whether the
    /// person is not shown it.</summary>
    private sealed class Work(string? title)
    {
        public string? Title { get; } = title;

        public string? Said { get; set; }

        public bool Held { get; set; }
    }

    /// <summary>The file names of the folder's projects, against which a project the server names is told from its own.</summary>
    private IEnumerable<string> ProjectNames => workspace?.Projects.Select(p => Path.GetFileName(p.Path)) ?? [];

    /// <summary>The last phase of a start the log times: the first colours the server gives an open file, waited for with no
    /// fault to leave behind and never holding a screenshot, as a folder may have no C# file open for a long while.</summary>
    private async Task TimeFirstColoursAsync(RoslynSession started, long began, CancellationToken ended)
    {
        // Ended with its start (the service disposed, or started again), or the service and its window would wait out 10 minutes.
        await Task.WhenAny(started.FirstColours, Task.Delay(TimeSpan.FromMinutes(10), ended));
        if (started.FirstColours.IsCompleted && !disposed && session == started)
        {
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) gave an open file its colours {Durations.Said(Stopwatch.GetElapsedTime(began))} after it was started"));
        }
    }

    /// <summary>The phases of a start that say when the person can work: an open file in its own project at the server
    /// (not Miscellaneous Files, whose answers know nothing of the solution), then the first colours and diagnostics
    /// the editor asked for once the server had it there (<see cref="CSharpDocument.Placed"/>, or every project loaded,
    /// when the editor asks again; <see cref="LspDocument.Coloured"/>). Looked for every tenth of a second, asking the
    /// server nothing of its own.</summary>
    private async Task TimeActiveFileAsync(RoslynSession started, long began)
    {
        // A wait that never holds a screenshot: a folder may have no C# file open for a long while.
        Deadline until = Deadline.In(TimeSpan.FromMinutes(10));
        while (!disposed && (session is null || session == started) && !until.Passed && !started.Server.HasExited)
        {
            foreach ((OpenDocument open, CSharpDocument features) in documents)
            {
                if (features is not { Lsp: { IsRazor: false } lsp, Placed: { } placed })
                {
                    continue;
                }
                long inProject = loadedAt is { } loaded && loaded.Session == started ? Math.Min(placed.Asked, loaded.At) : placed.Asked;
                (long Asked, long Came) coloured = lsp.Coloured;
                (long Asked, long Came) diagnosed = lsp.Diagnosed;
                if (coloured.Asked >= inProject && diagnosed.Asked >= inProject)
                {
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {started.Server.ProcessId}) had {open.Name} in {placed.Project} {Durations.Said(Stopwatch.GetElapsedTime(began, placed.At))}, its colours {Durations.Said(Stopwatch.GetElapsedTime(began, coloured.Came))} and its diagnostics {Durations.Said(Stopwatch.GetElapsedTime(began, diagnosed.Came))} after it was started"));
                    return;
                }
            }
            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }
    }


    /// <summary>A load's error met where MSBuild cannot write, said as that folder's being read-only and the way on, the
    /// error's own words after.</summary>
    private ProjectLoadProblem Unwritable(string folder, ProjectLoadProblem error)
    {
        Words said = AssistWords.FolderUnwritable(Words.Verbatim(Shown(folder)), error.Worded ?? Words.Verbatim(InFolder(error.Message)));
        return error with { Message = said.English, Worded = said };
    }

    /// <summary>Words with the open folder's paths in them made relative to it.</summary>
    private string InFolder(string text) =>
        workspace?.Folder is { } folder ? text.Replace(folder + Path.DirectorySeparatorChar, string.Empty, StringComparison.Ordinal) : text;

    /// <summary>A message the server logged, as the status bar says it: without its tags ("[project/open]"), the open
    /// folder's paths made relative, its spaces single, and without MSBuild's repeat of the file at its end.</summary>
    private static string Readable(string logged, string? folder)
    {
        string text = Regex.Replace(logged, @"^\s*(\[[^\]]*\]\s*)+", string.Empty);
        if (folder is not null)
        {
            text = text.Replace(folder + Path.DirectorySeparatorChar, string.Empty, StringComparison.Ordinal);
        }
        text = Regex.Replace(text, @"\s+", " ").Trim();
        int last = text.LastIndexOf(". ", StringComparison.Ordinal);
        return last > 0 && text[..last].Contains(text[(last + 2)..], StringComparison.Ordinal) ? text[..(last + 1)] : text;
    }

    /// <summary>The server ended on its own: it crashed, or something else ended it (<see cref="Hear"/> logs why).</summary>
    private void OnExited(RoslynSession lost)
    {
        if (disposed || session != lost || workspace is null)
        {
            return;
        }
        Replace(lost, workspace, AssistWords.ServerEnded);
    }

    /// <summary>A request of the session's server waited past its patience: said in the status bar where the server says
    /// the person is told of it (<see cref="LongWait.Told"/>), its words in the log however it is.</summary>
    private void OnWaitedLong(RoslynSession slow, LongWait wait)
    {
        if (disposed || session != slow || !wait.Told)
        {
            return;
        }
        WaitedLong?.Invoke(this, new ServerSaid(AssistWords.SlowToAnswer(Words.Verbatim(wait.Asked)), ProblemSeverity.Warning));
    }

    /// <summary>The server stopped answering: it is ended at once, so every request waiting on it fails rather than
    /// waiting for ever, and replaced as one that ended is, the status bar saying so.</summary>
    private void OnNotResponding(RoslynSession hung, string why)
    {
        if (disposed || session != hung || workspace is null)
        {
            return;
        }
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The C# language server (process {hung.Server.ProcessId}) is not responding: {why}"));
        hung.Server.Kill();
        hangs++;
        Replace(hung, workspace, AssistWords.ServerNotResponding);
    }

    /// <summary>The server held more of the machine's memory than a helper may (<see cref="LanguageServer.MemoryBound"/>): it is
    /// ended at once and replaced as one that ended is, the status bar and the log saying so, so a server that keeps
    /// growing never takes the machine down.</summary>
    private void OnHeldTooMuch(RoslynSession large, long held)
    {
        if (disposed || session != large || workspace is null)
        {
            return;
        }
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture,
            $"The C# language server (process {large.Server.ProcessId}) held {Sizes.Said(held)}, past the {Sizes.Said(large.Server.MemoryBound)} a helper may hold, so it was ended"));
        large.Server.Kill();
        Replace(large, workspace, AssistWords.ServerHeldTooMuch(Sizes.Words(held)));
    }

    /// <summary>The session's server left its check unanswered while it worked, or answered it at last: said in the log,
    /// and in the status bar while it lasts (<see cref="Busy"/>).</summary>
    private void OnBusy(RoslynSession busy, BusySpell spell)
    {
        if (disposed || session != busy)
        {
            return;
        }
        if (spell.Over)
        {
            IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {busy.Server.ProcessId}) is no longer busy: {spell.Asked}"));
            Unbusy();
            return;
        }
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"C# language server (process {busy.Server.ProcessId}) is busy, so it is waited for: {spell.Asked}, and it {spell.Working}: {spell.Conversation}"));
        busySaid = true;
        Busy?.Invoke(this, new ServerSaid(AssistWords.ServerBusy(Words.Verbatim(spell.Asked)), ProblemSeverity.Warning));
    }

    /// <summary>The status bar told the server busy no longer is, where it was told so.</summary>
    private void Unbusy()
    {
        if (busySaid)
        {
            busySaid = false;
            Busy?.Invoke(this, null);
        }
    }

    /// <summary>A server gone: the open files go back to the parser's colours and are opened again in a new server,
    /// unless servers have gone too often to be worth it.</summary>
    private void Replace(RoslynSession lost, WorkspaceModel restarting, Words what)
    {
        LetGo(lost);
        Lost(restarting, what);
    }

    /// <summary>Starts the server again at a person's word, in place of the one running or starting, its restarts counted
    /// afresh: one left stopped for ending too often runs again once what ended it is gone. False where none starts: C# has
    /// ended with its window, or has no workspace yet.</summary>
    public bool Restart()
    {
        UiThread.Check();
        if (disposed || workspace is not { } restarting)
        {
            return false;
        }
        restarts.Forget();
        hangs = 0;
        if (session is { } running)
        {
            LetGo(running);
        }
        IdeErrors.Write($"The C# language server is started again for {restarting.Folder}, as asked");
        Start(restarting);
        return true;
    }

    /// <summary>A server, as it ran or as it started, gone: started again, unless servers have gone too often to be worth
    /// it, when C# is left stopped saying why.</summary>
    private void Lost(WorkspaceModel restarting, Words what)
    {
        if (!restarts.Again())
        {
            IsStopped = true;
            SetState(AssistWords.CSharpStopped);
            Stopped?.Invoke(this, ServerRestarts.LeftStopped(what));
            return;
        }
        Stopped?.Invoke(this, ServerRestarts.StartedAgain(what));
        Start(restarting);
    }

    /// <summary>A server let go of, ended in its own time: its work, problems and reports forgotten, and the open files back
    /// to the parser's colours until another opens them.</summary>
    private void LetGo(RoslynSession lost)
    {
        session = null;
        Unbusy();
        watching?.Dispose();
        watching = null;
        Progress = null;
        works.Clear();
        restoreWorks.Clear();
        shownWork = null;
        unsaid = null;
        ForgetLoadProblems();
        analysing?.Cancel();
        ForgetReports();
        IdeErrors.Observe(lost.DisposeAsync().AsTask());
        foreach (OpenDocument open in documents.Keys.ToList())
        {
            Detach(open);
            Attach(open);
        }
    }

    /// <summary>A server gone: one started again loads every project afresh and reports their problems again.</summary>
    private void ForgetLoadProblems()
    {
        batch.Clear();
        batchSaid = 0;
        toRestore.Clear();
        toRestoreLoaded = false;
        saidProject = null;
        if (loadProblems.Count > 0)
        {
            loadProblems.Clear();
            ProjectProblemsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>What a C# file is to Aspire (the session's <see cref="Aspire.AspireFiles.RoleOf"/>): only an AppHost's and a
    /// service's ask Passenger's extension for Aspire's help; none for a service started without a session.</summary>
    public Func<string, Aspire.AspireRole>? AspireRoleOf { get; init; }

    /// <summary>The AppHost an AppHost's C# file is of, as its parameters' values are read (its folder, its UserSecretsId); null
    /// for any other file, and without a session.</summary>
    public Func<string, Aspire.AspireAppHostSettings?>? AspireAppHostOf { get; init; }

    /// <summary>The graph a service's C# file is given by its AppHost of another language (the session's
    /// <see cref="Aspire.AspireFiles.GraphOfAsync"/>), for the extension's help in place of a C# AppHost's; null for a file a C#
    /// AppHost runs, or none, and without a session.</summary>
    public Func<string, Task<Passenger.Roslyn.Extension.AspireGivenGraph?>>? AspireGraphOf { get; init; }

    /// <summary>An AppHost's text changed, so its graph may have: each open service file's Aspire warnings go and are pulled
    /// again, no other file's.</summary>
    internal void AspireGraphChanged() => Each(document =>
    {
        if (document.AspireRole == Aspire.AspireRole.Service)
        {
            document.AspireChanged();
        }
    });

    /// <summary>The folder's AppHosts or the projects they reference were evaluated or found again: each open file that is
    /// another thing to Aspire than its last pull asked as pulls again, no other file.</summary>
    internal void AspireRolesChanged() => Each(document => document.AspireRoleChanged());

    /// <summary>A C# file's code with the configurations of the programs that run it (the session's
    /// <see cref="ProjectSession.ConfiguredCodeOf"/>), against which its reads of keys nothing gives are warned of; none
    /// without a session, which warns of none.</summary>
    public Func<string, Workspace.ConfiguredCode?>? ConfiguredCodeOf { get; init; }

    /// <summary>Whether no tab shows an open file, which the server's refresh leaves to be pulled once shown or asked.</summary>
    public Func<OpenDocument, bool> Unseen { get; init; } = _ => false;

    /// <summary>Whether an open file's pull waits until a tab shows it or a tool asks (<see cref="Unseen"/>): never while
    /// solution-wide analysis is on, which lists every open file's problems from its own pull alone, as the server's
    /// workspace pull leaves open files out.</summary>
    internal bool PullsWhenShown(OpenDocument open) => !solutionWide && Unseen(open);

    /// <summary>A file's text changed: the server's diagnostics of another file may depend on it (a global using it
    /// declares, a type or member it holds), of which the server says nothing, so the others are pulled again once typing
    /// pauses (<see cref="PullOthers"/>).</summary>
    internal void OthersMayHaveMoved(OpenDocument changed)
    {
        typedIn = changed;
        othersPause.Restart();
    }

    /// <summary>The pause after an edit that the other files' pull waits for (<see cref="OthersMayHaveMoved"/>).</summary>
    private readonly Debounce othersPause;

    /// <summary>The file typed in last, which pulls its own diagnostics after the same pause.</summary>
    private OpenDocument? typedIn;

    /// <summary>Each file shown but the one typed in last pulled again, one no tab shows once shown (<see
    /// cref="PullsWhenShown"/>).</summary>
    private Task PullOthers()
    {
        if (disposed)
        {
            return Task.CompletedTask;
        }
        foreach ((OpenDocument open, CSharpDocument features) in documents)
        {
            if (open != typedIn)
            {
                PullAgain(open, features);
            }
        }
        typedIn = null;
        return Task.CompletedTask;
    }

    /// <summary>Whether an editor shows an open file now, its tab the one chosen in its group.</summary>
    public Func<OpenDocument, bool> OnScreen { get; init; } = _ => true;

    /// <summary>An open file pulled again as its diagnostics may have moved: one no tab shows once shown or asked (<see
    /// cref="PullsWhenShown"/>), one on screen now, one in a tab behind in turn with the rest behind (<see
    /// cref="PullBehindAsync"/>). An attached agent leaves each file it changes in a tab; pulled all at once at every refresh
    /// and edit, they ran the server so far behind that it held each pull's solution, growing by gigabytes (#2975).</summary>
    private void PullAgain(OpenDocument open, CSharpDocument features)
    {
        if (PullsWhenShown(open))
        {
            features.Stale = true;
        }
        else if (OnScreen(open))
        {
            features.RefreshDiagnostics();
        }
        else
        {
            features.Stale = true;
            if (behindLeft.Add(features))
            {
                behind.Enqueue(features);
            }
            if (!pullingBehind)
            {
                pullingBehind = true;
                IdeErrors.Observe(PullBehindAsync());
            }
        }
    }

    /// <summary>An open file's colours asked for again as the server says they moved: at once on screen (<see cref="OnScreen"/>),
    /// else once shown (<see cref="Shown"/>). The server says so about every second edit, and an attached agent leaves each
    /// file it changes in a tab: every tab asking for its whole file's colours at once at each word grew with the tabs (#2975).</summary>
    private void ColourAgain(OpenDocument open, CSharpDocument features)
    {
        if (OnScreen(open))
        {
            features.ColoursMoved();
        }
        else
        {
            features.ColoursStale = true;
        }
    }

    /// <summary>The open files behind the screen left to pull, one at a time, in the order they were left, each once.</summary>
    private readonly Queue<CSharpDocument> behind = [];
    private readonly HashSet<CSharpDocument> behindLeft = [];
    private bool pullingBehind;

    /// <summary>Pulls the files behind the screen one after another, as one file's pull to the solution's analysis, which
    /// waits for them all; a file shown or let go meanwhile is passed over.</summary>
    private async Task PullBehindAsync()
    {
        using IDisposable pulling = FilePulling();
        BackgroundWork.Begin();
        try
        {
            while (!disposed && behind.TryDequeue(out CSharpDocument? next))
            {
                behindLeft.Remove(next);
                if (next.Stale && documents.ContainsValue(next))
                {
                    await next.RefreshDiagnosticsAsync();
                }
            }
        }
        finally
        {
            pullingBehind = false;
            BackgroundWork.End();
        }
    }

    /// <summary>A file shown: one a refresh passed over while unseen is pulled now, its colours asked for if the server's word
    /// that they moved passed it over (<see cref="ColourAgain"/>).</summary>
    public void Shown(OpenDocument? document)
    {
        UiThread.Check();
        if (document is null || !documents.TryGetValue(document, out CSharpDocument? features))
        {
            return;
        }
        if (features.Stale)
        {
            features.RefreshDiagnostics();
        }
        if (features.ColoursStale)
        {
            features.ColoursMoved();
        }
    }

    /// <summary>The open files' texts as the editor has them now, for work off the UI thread (<see cref="Editors.EditorArea.Texts"/>);
    /// the disk's alone without a session.</summary>
    public Func<Editors.OpenTexts>? Texts { get; init; }

    /// <summary>The open files' texts now (<see cref="Texts"/>), taken on the UI thread.</summary>
    internal Editors.OpenTexts OpenTexts() => Texts?.Invoke() ?? Editors.OpenTexts.None;

    /// <summary>A settings file, user secrets or launch profile changed: each open file that warned of a key nothing gave, that
    /// reads configuration, or is an AppHost's, pulls its diagnostics again; no other file.</summary>
    internal void ConfigurationChanged() => Each(document => document.ConfigurationChanged());

    /// <summary>A .resx or XLIFF file changed: each open file that reads localized strings, or was warned of one a language
    /// lacks, pulls its diagnostics again; no other file.</summary>
    internal void LocalizationChanged() => Each(document => document.LocalizationChanged());

    /// <summary>The folder's layer rules (its passenger-layers.json) as they stand, which each open C# file is checked against
    /// as it is pulled; none while the folder has none, or its file cannot be read.</summary>
    public Func<Roslyn.Extension.LayerRules?>? LayersNow { get; init; }

    /// <summary>What the native AOT compiler found in a file's code, whose text is given (<see cref="AotReadiness.InAsync"/>).</summary>
    internal Func<string, TextSnapshot, CancellationToken, Task<IReadOnlyList<AotEntry>>>? AotIn { get; init; }

    /// <summary>A file's endpoints that native AOT answers with an error (<see cref="AotProblems.EndpointsInAsync"/>).</summary>
    internal Func<string, CancellationToken, Task<IReadOnlyList<Roslyn.Extension.JsonEndpoint>>>? JsonEndpointsIn { get; init; }

    /// <summary>The folder's layer rules as they stand (<see cref="LayersNow"/>).</summary>
    internal Roslyn.Extension.LayerRules? Layers => LayersNow?.Invoke();

    /// <summary>Reads the folder's layer rules again, as the window does when their file changes: for a fix that wrote it.</summary>
    internal Action? ReadLayersAgain { get; set; }

    /// <summary>What Passenger marks in the folder's code changed, its layer rules or what native AOT can't do there: each open
    /// file pulled again.</summary>
    internal void MarksChanged() => Each(document => document.RefreshDiagnostics());

    /// <summary>What the folder's pages link changed: each open Razor file's classes are checked again.</summary>
    internal void StylesheetsChanged() => Each(document => document.StylesheetsChanged());

    /// <summary>The localized strings a C# or Razor file reads, asked of Passenger's extension for the code as the server holds it,
    /// each key's resource with its files found and read off the UI thread (<see cref="ResourceFiles"/>), open ones as the
    /// editor has them; null without the server.</summary>
    internal async Task<Localized?> LocalizedAsync(string path, CancellationToken cancel)
    {
        if (session is not { } roslyn)
        {
            return null;
        }
        Roslyn.Extension.LocalizedReadsFound found;
        try
        {
            found = await roslyn.ExtensionAsync<Roslyn.Extension.LocalizedReadsFound>(Roslyn.Extension.Handlers.LocalizedReads, new Roslyn.Extension.LocalizedReadsRequest(path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
        if (found.Keys.Count == 0)
        {
            return new Localized([], [], []);
        }
        Func<string, TextSnapshot?> open = OpenTexts().Open;
        return await BackgroundWork.Run(() =>
        {
            IReadOnlyList<ResourceSet?> sets = [.. found.Resources.Select(r => Localized.SetOf(r, open))];
            return new Localized(found.Keys, found.Resources, sets) { Unnamed = Localized.UnnamedOf(path, found.Resources, sets, open) };
        }, cancel);
    }

    /// <summary>The calls of JavaScript a C# or Razor file makes through JS interop, asked of Passenger's extension for the code
    /// as the server holds it; null without the server.</summary>
    internal async Task<Roslyn.Extension.JsInteropFound?> JsInteropAsync(string path, CancellationToken cancel)
    {
        if (session is not { } roslyn)
        {
            return null;
        }
        try
        {
            return await roslyn.ExtensionAsync<Roslyn.Extension.JsInteropFound>(Roslyn.Extension.Handlers.JsInteropCalls, new Roslyn.Extension.JsInteropRequest(path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>The web programs of the session's projects, each with the projects whose code its pages run in the browser; none
    /// while a project is yet to be evaluated, and without a session.</summary>
    public Func<IReadOnlyList<Roslyn.Extension.BlazorProgram>>? BlazorPrograms { get; init; }

    /// <summary>A component's reading landed (<see cref="CSharpDocument.BlazorFindingsAsync"/>): where it runs, for the row above it.</summary>
    internal Action<OpenDocument, Roslyn.Extension.BlazorMode?>? ComponentPlaced { get; set; }

    /// <summary>Where a Razor component runs and the mistakes a run of it would show, asked of Passenger's extension for the
    /// code as the server holds it; in a folder of no web program only those that hold in any app. Null without the server.</summary>
    internal async Task<Roslyn.Extension.BlazorFound?> BlazorAsync(string path, CancellationToken cancel)
    {
        if (session is not { } roslyn)
        {
            return null;
        }
        IReadOnlyList<Roslyn.Extension.BlazorProgram> programs = BlazorPrograms?.Invoke() ?? [];
        try
        {
            return await roslyn.ExtensionAsync<Roslyn.Extension.BlazorFound>(Roslyn.Extension.Handlers.BlazorComponent, new Roslyn.Extension.BlazorAsked(path, programs), cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>What the component whose tag holds a place in a Razor file takes, asked of Passenger's extension; not known where
    /// it can't say.</summary>
    internal async Task<Roslyn.Extension.ComponentTaken> ComponentTakesAsync(string path, Roslyn.Extension.Place at, CancellationToken cancel)
    {
        try
        {
            return session is { } roslyn ? await roslyn.ExtensionAsync<Roslyn.Extension.ComponentTaken>(Roslyn.Extension.Handlers.ComponentTakes, new Roslyn.Extension.ComponentTakesAsked(path, at), cancel)
                : Roslyn.Extension.ComponentTaken.Unknown;
        }
        catch (LanguageServerFailed)
        {
            return Roslyn.Extension.ComponentTaken.Unknown;
        }
    }

    /// <summary>What the parts of a Razor text are, read by Razor's own parser in the server; asked once for a text, however many
    /// show its outline.</summary>
    internal Task<Roslyn.Extension.RazorPartsRead> RazorPartsAsync(TextSnapshot text, bool component, CancellationToken cancel)
    {
        if (session is not { } roslyn)
        {
            throw new LanguageServerFailed(State);
        }
        if (razorRead is not { } last || last.Text != text || last.Read.IsFaulted || last.Read.IsCanceled)
        {
            razorRead = last = (text, roslyn.ExtensionAsync<Roslyn.Extension.RazorPartsRead>(Roslyn.Extension.Handlers.RazorOutlines, new Roslyn.Extension.RazorPartsAsked(text.ToString(), component)));
        }
        return last.Read.WaitAsync(cancel);
    }

    /// <summary>The Razor text whose parts were last asked for, with them.</summary>
    private (TextSnapshot Text, Task<Roslyn.Extension.RazorPartsRead> Read)? razorRead;

    /// <summary>What follows Razor components about to move, asked of Passenger's extension while the server holds them where
    /// they are.</summary>
    internal async Task<Roslyn.Extension.ComponentsFollow> ComponentsMovingAsync(IReadOnlyList<Roslyn.Extension.FileMoving> moves, bool copies) => session is { } roslyn
        ? await roslyn.ExtensionAsync<Roslyn.Extension.ComponentsFollow>(Roslyn.Extension.Handlers.ComponentsMoved, new Roslyn.Extension.ComponentsMoving(moves, copies), CancellationToken.None)
        : Roslyn.Extension.ComponentsFollow.Nothing;

    /// <summary>The members a component's <c>@code</c> gave up put in its code-behind, and a code-behind's in its component's
    /// <c>@code</c>, worked out by Passenger's extension over the code as the server holds it.</summary>
    internal Task<Roslyn.Extension.CodeMoved> CodeToBehindAsync(Roslyn.Extension.CodeToBehindAsked asked) => AskWorkspaceAsync<Roslyn.Extension.CodeMoved>(Roslyn.Extension.Handlers.CodeToBehind, asked);

    /// <inheritdoc cref="CodeToBehindAsync"/>
    internal Task<Roslyn.Extension.CodeMoved> BehindToCodeAsync(Roslyn.Extension.BehindToCodeAsked asked) => AskWorkspaceAsync<Roslyn.Extension.CodeMoved>(Roslyn.Extension.Handlers.BehindToCode, asked);

    private Task<T> AskWorkspaceAsync<T>(string handler, object message) =>
        session is { } roslyn ? roslyn.ExtensionAsync<T>(handler, message) : throw new LanguageServerFailed(State, handler);

    /// <summary>The folder of the Godot project a C# file's project builds a game for or runs as a host (the session's
    /// project's <see cref="Passenger.Workspace.ProjectModel.NamedGodotFolder"/>); null for any other file, and without a session.</summary>
    public Func<string, string?>? GodotOf { get; init; }

    /// <summary>The project files of the session's projects that build a Godot project's game, by its folder; none without a session.</summary>
    public Func<string, IReadOnlyList<string>>? GodotProjects { get; init; }

    /// <summary>The folder's Godot scenes and resources, read once and followed; none without a session.</summary>
    public Godot.GodotSceneIndex? GodotScenes { get; init; }

    /// <summary>The assets of the Unity project a file lies in among its own folders, with the project's folder; null for a
    /// file of none, and without a session.</summary>
    public Func<string, (Unity.UnityAssetIndex Index, string Folder)?>? UnityOf { get; init; }

    /// <summary>A Unity project's settings or actions assets changed: each open file of a Unity project pulls again.</summary>
    internal void UnitySettingsChanged() => Each(document => document.UnityChanged());

    /// <summary>The person's Godot editors open on the folder's projects, which completion asks; none without a session.</summary>
    internal Godot.GodotIdeLink? GodotIde { get; init; }

    /// <summary>The stylesheets the folder's pages link, whose classes a Razor file's are checked against; none without a session.</summary>
    public Web.PageStylesheets? Stylesheets { get; init; }

    /// <summary>Whether the folder holds a Reqnroll or SpecFlow project, as its projects say (<see cref="FolderHolds.StepDefinitions"/>):
    /// only then are a C# file's step definitions asked of the extension; none without a session.</summary>
    public Func<bool>? HoldsStepDefinitions { get; init; }

    /// <summary>A Godot project's C# file was read against its scenes, as a pull of it read it: what the open scenes are
    /// read against may have changed.</summary>
    public Action? GodotCodeRead { get; init; }

    /// <summary>What Passenger's extension answers of a Godot project's code for a scene's connections, asked through one of
    /// its C# files (<see cref="Godot.GodotChecks.SceneAsks"/>); null without the server, or when it cannot answer.</summary>
    internal async Task<Roslyn.Extension.GodotCodeFound?> GodotSceneCodeAsync(Roslyn.Extension.GodotCodeRequest asked, CancellationToken cancel)
    {
        if (session is not { } roslyn)
        {
            return null;
        }
        try
        {
            return await roslyn.ExtensionAsync<Roslyn.Extension.GodotCodeFound>(Roslyn.Extension.Handlers.GodotCode, asked, cancel);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>A fix of a Godot check worked out by Passenger's extension (<see cref="Roslyn.Extension.GodotFixRequest"/>): the
    /// files it changes, or why it changes none; a server failing throws <see cref="LanguageServerFailed"/>.</summary>
    internal Task<Roslyn.Extension.Refactored> GodotFixAsync(Roslyn.Extension.GodotFixRequest asked, CancellationToken cancel) =>
        session is { } roslyn ? roslyn.ExtensionAsync<Roslyn.Extension.Refactored>(Roslyn.Extension.Handlers.GodotFix, asked, cancel)
            : Task.FromResult(new Roslyn.Extension.Refactored(Roslyn.Extension.Wording.Of(NotRunning), []));

    /// <summary>Why it answers nothing while its server is not running, in what it is doing.</summary>
    internal Words NotRunning => AssistWords.CSharpNotReady(State).Capitalized();

    /// <summary>A Godot scene or resource came, went or was written: each open file of a Godot project pulls again.</summary>
    internal void GodotScenesChanged() => Each(document => document.GodotChanged());

    /// <summary>The projects were evaluated: each open file whose Godot project is not the one its last pull read pulls again.</summary>
    internal void GodotProjectsChanged() => Each(document => document.GodotProjectChanged());

    /// <summary>What a Godot project's C# file and its scenes say of each other (<see cref="Godot.GodotChecks"/>): the scenes as
    /// they stand, and Passenger's extension asked of the code for the scenes its scripts run in, asked again where its code
    /// runs as scripts of classes deriving from it; null for a file of no Godot project, and without the server.</summary>
    internal async Task<Godot.GodotRead?> GodotAsync(string path, CancellationToken cancel)
    {
        if (session is not { } roslyn || GodotOf?.Invoke(path) is not { } folder || GodotScenes is not { } index)
        {
            return null;
        }
        Passenger.Workspace.GodotScenes scenes = await index.ScenesAsync(folder);
        string[] own = scenes.ResPathOf(path) is { } res ? [res] : [];
        try
        {
            Roslyn.Extension.GodotCodeRequest asked = await BackgroundWork.Run(() => Godot.GodotChecks.Asks(path, scenes, own), cancel);
            Roslyn.Extension.GodotCodeFound found = await roslyn.ExtensionAsync<Roslyn.Extension.GodotCodeFound>(Roslyn.Extension.Handlers.GodotCode, asked, cancel);
            string[] scripts = [.. found.Classes.SelectMany(c => c.Scripts).Distinct(StringComparer.Ordinal)];
            if (scripts.Except(own, StringComparer.Ordinal).Any())
            {
                asked = await BackgroundWork.Run(() => Godot.GodotChecks.Asks(path, scenes, scripts), cancel);
                found = await roslyn.ExtensionAsync<Roslyn.Extension.GodotCodeFound>(Roslyn.Extension.Handlers.GodotCode, asked, cancel);
            }
            return new Godot.GodotRead(folder, scenes, asked, found);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>The connection strings the open compose files' .NET services read that their environments do not set (the
    /// session's <see cref="Containers.EngineChecks.Gaps"/>), whose reads in the code are marked too; none without a session.</summary>
    public Func<IReadOnlyList<Containers.ComposeGap>>? ComposeGaps { get; init; }

    /// <summary>What the open compose files find missing changed: each open file that reads such a name, or was marked for one,
    /// pulls its diagnostics again; no other file.</summary>
    internal void ComposeGapsChanged() => Each(document => document.ComposeChanged());

    private void RefreshAll() => Each(document => document.Refresh());

    private void Each(Action<CSharpDocument> act)
    {
        foreach (CSharpDocument features in documents.Values)
        {
            act(features);
        }
    }

    /// <summary>The server waits to be given the projects while their packages are restored first (<see cref="FirstRestore"/>), or no longer.</summary>
    public void WaitsForRestore(bool waits)
    {
        UiThread.Check();
        if (session is null && (waits ? State == AssistWords.StartingCSharp : State == AssistWords.RestoringFirst))
        {
            SetState(waits ? AssistWords.RestoringFirst : AssistWords.StartingCSharp);
        }
    }

    /// <summary>Set at once, not posted: what asks the server as it starts again says why it cannot from <see cref="State"/>.</summary>
    private void SetState(Words state)
    {
        UiThread.Check();
        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the status bar says when a command (<paramref name="what"/>) asks the server before it can answer: its
    /// state while it is not ready; once it is, why it has not taken in the file asked of (<paramref name="document"/>).</summary>
    public Words Unready(Words what, OpenDocument? document = null)
    {
        if (!IsReady || document is null || For(document) is not { Lsp: null } features)
        {
            return AssistWords.NeedsCSharp(what, State);
        }
        return features.TooDeep ? AssistWords.CannotRun(what, Refusals.TooDeep(document.Name))
            : Refusals.NotInServerYet(what, document.Name, arriving.TryGetValue(document.Path, out Arrival? arrival) && !arrival.Decided
                ? Path.GetFileNameWithoutExtension(arrival.Project) : null);
    }
}

/// <summary>One error or warning of the solution's, in its file, where it starts as the editor counts the file's lines.</summary>
public readonly record struct SolutionProblem(string Path, Diagnostic Diagnostic, TextPosition At);

/// <summary>Where a source generator's document's listed problems show: the file, as given, and each one's place in it as
/// the server counts its lines, in the order listed (none where they keep the document's own places).</summary>
internal sealed record MadeShown(string Path, IReadOnlyList<LspPosition>? At);

/// <summary>A file's last report from one source of the solution-wide analysis: its URI, made a path once, the result id
/// to give back on the next pull, its errors and warnings placed, and the project it was analysed in where the server
/// names it.</summary>
internal sealed record WorkspaceReport(string Uri, string Path, PreviousResultId? Previous, IReadOnlyList<SolutionProblem> Problems, ProjectContext? Context);

/// <summary>What a file's report is kept by: its source, its URI, and the id of the project it was analysed in, if named.</summary>
internal readonly record struct ReportKey(string? Source, string Uri, string? Project);

/// <summary>What a step of solution-wide analysis was (<see cref="AnalysisStep"/>).</summary>
public enum AnalysisStepKind
{
    Asked,
    Analysed,
    Answered,
    LetGo,
    Refused,
    Resting,
    Waiting,
    Refreshed,
    FilePullBegun,
    FilePullEnded,
}

/// <summary>A step of solution-wide analysis, or of an open file's pull that holds it back, when it came
/// (<see cref="Stopwatch.GetTimestamp"/>): a pull of a source asked, its every source analysed, answered (with how many
/// reports changed), let go or refused, a source resting after an answer with nothing new, a source waiting for the file
/// pulls under way, the server's refresh (with how many pulls it let go), a file pull begun or ended (with how many are
/// under way). What a test says of the analysis as it fails.</summary>
public readonly record struct AnalysisStep(long At, AnalysisStepKind Kind, string? Source, int Count)
{
    public override string ToString()
    {
        string source = Source ?? "every source";
        return Kind switch
        {
            AnalysisStepKind.Asked => $"{source} asked (its pull {Numbers.Said(Count)})",
            AnalysisStepKind.Analysed => $"{source} said every file analysed{(Count > 0 ? ", its first round over" : string.Empty)}",
            AnalysisStepKind.Answered => $"{source} answered, {Plural.Of(Count, "report")} changed",
            AnalysisStepKind.LetGo => $"{source} let go",
            AnalysisStepKind.Refused => $"{source} refused",
            AnalysisStepKind.Resting => $"{source} answered at once with nothing new: asks again in 2 s",
            AnalysisStepKind.Waiting => $"{source} waits for {Plural.Of(Count, "file pull")}",
            AnalysisStepKind.Refreshed => $"the server's refresh, {Plural.Of(Count, "pull")} let go",
            AnalysisStepKind.FilePullBegun => $"a file pull begun, {Numbers.Said(Count)} under way",
            AnalysisStepKind.FilePullEnded => $"a file pull ended, {Numbers.Said(Count)} under way",
            _ => Kind.ToString(),
        };
    }
}
