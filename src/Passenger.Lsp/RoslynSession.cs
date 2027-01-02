using System.Runtime.CompilerServices;
using System.Text.Json;
using Passenger.Core;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.Lsp;

/// <summary>Roslyn's language server working on one folder: it opens the solution it is given (or, with
/// none, the projects) and keeps every open C# document in step. Requests are made per document
/// (<see cref="LspDocument"/>), in the editor's own offsets.</summary>
public sealed partial class RoslynSession : IAsyncDisposable, IDocumentHost
{
    private readonly Dictionary<string, LspDocument> documents = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource coloured = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Each project's turn at its whole analysis, by the id the server gives the project (<see cref="ProjectWideTurnAsync"/>).</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> projectWideTurns = new(StringComparer.Ordinal);
    private int projectWideWaiting;

    /// <summary>How many documents' project-wide pulls wait now for another of their project's to answer.</summary>
    public int ProjectWideWaiting => Volatile.Read(ref projectWideWaiting);

    /// <summary>The project's turn at a pull answered from its whole analysis (<see cref="LspDocument.ProjectWideSource"/>),
    /// taken once no other is under way, to give back once answered. Roslyn runs the analysis again for each such pull under
    /// way at once, each on a copy of the compilation; one after another, the later ones are answered from the first's.</summary>
    internal async Task<SemaphoreSlim> ProjectWideTurnAsync(string project, CancellationToken cancel)
    {
        SemaphoreSlim turn = projectWideTurns.GetOrAdd(project, _ => new SemaphoreSlim(1, 1));
        Interlocked.Increment(ref projectWideWaiting);
        try
        {
            await turn.WaitAsync(cancel).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref projectWideWaiting);
        }
        return turn;
    }

    private RoslynSession(LanguageServer server, string folder, string? solution, IReadOnlyList<string> projects)
    {
        Server = server;
        Folder = folder;
        Solution = solution;
        Projects = projects;
        server.ProjectsLoaded += (_, _) =>
        {
            // The server says so after each open it was sent: the projects opened first, the rest, and each reload meanwhile.
            lock (counting)
            {
                completed++;
                foreach ((int loads, TaskCompletionSource ended) in awaited.Where(a => a.Loads <= completed).ToList())
                {
                    awaited.Remove((loads, ended));
                    ended.TrySetResult();
                }
                if (completed < opens)
                {
                    return;
                }
                IsLoaded = true;
            }
            Loaded?.Invoke(this, EventArgs.Empty);
        };
        // A server that ended by itself opens nothing more (OpenRestAsync), and loads nothing.
        server.Exited += (_, _) =>
        {
            ending.Cancel();
            EndLoads();
        };
        server.Logged += (_, said) => HearLoads(said.Message);
        server.ProjectGiven += (_, built) =>
        {
            if (built.Infos is { } infos)
            {
                Loading(built.Project, infos);
            }
            // Builds given as what they read changed (a restore landing) load again: the server never reloads for that itself.
            if (built.Stale)
            {
                Reload([built.Project]);
            }
        };
    }

    /// <summary>How many opens the server was sent that its load waits for (a reload sent while it loads among them, as the
    /// server's word that one ended names none), and how many it has said it finished.</summary>
    private int opens = 1;
    private int completed;
    private readonly Lock counting = new();

    /// <summary>Whether loads of the start are still to be sent, the projects sent so far, and those asked to load again before they were.</summary>
    private bool starting;
    private readonly HashSet<string> sent = new(StringComparer.Ordinal);
    private readonly HashSet<string> again = new(StringComparer.Ordinal);

    /// <summary>The start's loads are sent: what was asked again meanwhile and came in none of them (a program found since) loads now.</summary>
    private void Started()
    {
        string[] left;
        lock (counting)
        {
            starting = false;
            left = [.. again];
            again.Clear();
        }
        Reload(left);
    }

    /// <summary>The start's opens: the projects opened first and the rest.</summary>
    private void Expect(int starting)
    {
        lock (counting)
        {
            // A reload may have been sent already, and counted.
            opens += starting - 1;
        }
    }

    /// <summary>What waits for the server to have said that so many loads ended.</summary>
    private readonly List<(int Loads, TaskCompletionSource Ended)> awaited = [];

    /// <summary>Once every load sent so far has ended, a reload's among them, as only then the next isn't taken into one batch with it:
    /// true, or false where the server is gone. <paramref name="least"/>: how many were
    /// sent at least, where the loads asked aren't counted (the server's own opens).</summary>
    private async Task<bool> AllLoadedAsync(int least = 0)
    {
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (counting)
        {
            int sent = Math.Max(least, LoadsAsked);
            if (completed >= sent)
            {
                return true;
            }
            awaited.Add((sent, ended));
        }
        try
        {
            await ended.Task.WaitAsync(TimeSpan.FromMinutes(5), ending.Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Never said: the next are opened anyway, the server taking them in turn.
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        return true;
    }

    /// <summary>Cancelled as the session is disposed or its server ends by itself, which ends the wait for the projects
    /// opened first: its clock would keep the session, its server and what feeds the server (a window's) until it ran out.</summary>
    private readonly CancellationTokenSource ending = new();

    /// <summary>The projects have loaded, so answers now know the whole solution. Raised on any
    /// thread.</summary>
    public event EventHandler? Loaded;

    public LanguageServer Server { get; }
    public string Folder { get; }
    public string? Solution { get; }

    /// <summary>The projects it was started on: those it opened with no solution to open, else those the solution listed
    /// then (with the programs beside it).</summary>
    public IReadOnlyList<string> Projects { get; }

    public bool IsLoaded { get; private set; }

    /// <summary>Done once the server has first given a document its colours.</summary>
    public Task FirstColours => coloured.Task;

    internal void Coloured() => coloured.TrySetResult();

    void IDocumentHost.Coloured() => Coloured();

    void IDocumentHost.Forget(LspDocument document) => Forget(document);

    /// <summary>Roslyn's diagnostics are pulled, from each source it registers.</summary>
    bool IDocumentHost.PullsDiagnostics => true;

    PushPace IDocumentHost.Pushes => PushPace.Latest;

    /// <summary>Starts a server on a folder and has it open the solution, else the projects, those <paramref name="first"/>
    /// names loaded alone before the rest. <paramref name="started"/> is given the server before it opens anything; with
    /// <paramref name="feed"/>, a server that has Passenger's project loader loads the projects from their design-time
    /// builds, asked for as it starts so they are built meanwhile. Cancelled or failed, it ends the server it started, so
    /// one given up (another folder opened) never goes on loading this folder unseen.</summary>
    public static async Task<RoslynSession> StartAsync(string folder, string? solution, IReadOnlyList<string> projects, string logFolder,
        CancellationToken cancel = default, IReadOnlyDictionary<string, object>? options = null, Action<LanguageServer>? started = null,
        Func<Task<IReadOnlyList<string>>>? first = null, IProjectFeed? feed = null, string? stateCache = null)
    {
        Task<FedProjects?>? feeding = feed?.ProjectsAsync(cancel);
        LanguageServer server;
        try
        {
            server = await LanguageServer.StartRoslynAsync(folder, logFolder, cancel, options, stateCache).ConfigureAwait(false);
        }
        catch
        {
            Observe(feeding);
            throw;
        }
        RoslynSession session = new(server, folder, solution, projects);
        try
        {
            cancel.ThrowIfCancellationRequested();
            started?.Invoke(server);
            LoaderReady? loader = feeding is null ? null : await LoaderAsync(server, cancel).ConfigureAwait(false);
            if (feeding is not null && loader is null)
            {
                // The server builds its projects itself; the builds asked for are kept for the folder's next opening.
                Observe(feeding);
                feeding = null;
            }
            // Awaited from here, its fault the start's own.
            Task<FedProjects?>? asked = feeding;
            feeding = null;
            if (asked is not null && await asked.ConfigureAwait(false) is { } fed)
            {
                session.Heard(loader!);
                server.Feed = feed;
                session.starting = true;
                session.Fed = true;
                server.WatchedFiles.HasLoader = true;
                server.WatchedFiles.ReadFrom(fed.Read);
                if (fed.First.Count == 0 && fed.Shown is not null)
                {
                    session.Expect(fed.Rest is null ? 1 : 2);
                    Core.UnawaitedWork.Observe(session.LoadOrderedAsync(fed));
                    return session;
                }
                List<IReadOnlyList<ProjectToOpen>> loads = session.Taken(fed);
                session.Expect(loads.Count + (fed.Rest is null ? 0 : 1));
                await session.LoadAsync(loads[0]).ConfigureAwait(false);
                Core.UnawaitedWork.Observe(session.LoadInTurnAsync(loads[1..], fed.Rest?.Invoke()));
                return session;
            }
            IReadOnlyList<string> ahead = first is null ? [] : await first().ConfigureAwait(false);
            if (ahead.Count > 0)
            {
                session.Expect(2);
                await server.NotifyAsync(LspMethods.ProjectOpen, new OpenProjectParams([.. ahead.Select(DocumentUris.FromPath)])).ConfigureAwait(false);
                // The rest once those have loaded: opened at once, the server would take them all in one batch.
                Core.UnawaitedWork.Observe(session.OpenRestAsync(() => solution is not null
                    ? server.NotifyAsync(LspMethods.SolutionOpen, new OpenSolutionParams(DocumentUris.FromPath(solution)))
                    : server.NotifyAsync(LspMethods.ProjectOpen, new OpenProjectParams([.. projects.Select(DocumentUris.FromPath)]))));
                return session;
            }
            if (solution is not null)
            {
                await server.NotifyAsync(LspMethods.SolutionOpen, new OpenSolutionParams(DocumentUris.FromPath(solution))).ConfigureAwait(false);
            }
            else
            {
                await server.NotifyAsync(LspMethods.ProjectOpen, new OpenProjectParams([.. projects.Select(DocumentUris.FromPath)])).ConfigureAwait(false);
            }
        }
        catch
        {
            Observe(feeding);
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        return session;
    }

    /// <summary>The design-time builds asked for as a server started that will not load them: a fault in the asking is
    /// said as it faults.</summary>
    private static void Observe(Task? feeding)
    {
        if (feeding is not null)
        {
            Core.UnawaitedWork.Observe(feeding);
        }
    }

    /// <summary>Opens the rest of the solution once the projects opened first have loaded; a server gone meanwhile opens
    /// nothing more.</summary>
    private async Task OpenRestAsync(Func<Task> open)
    {
        if (!await AllLoadedAsync(least: 1).ConfigureAwait(false))
        {
            return;
        }
        try
        {
            await open().ConfigureAwait(false);
        }
        catch (LanguageServerFailed)
        {
            // Gone: a server started again opens everything afresh.
        }
    }

    /// <summary>What a feed gave, those of the file shown now first where none was shown as it was asked.</summary>
    private static async Task<FedProjects> OrderedAsync(FedProjects fed)
    {
        if (fed.First.Count > 0 || fed.Shown is not { } shown)
        {
            return fed;
        }
        HashSet<string> now = new(await shown().ConfigureAwait(false), StringComparer.Ordinal);
        return fed with { First = [.. fed.Later.Where(p => now.Contains(p.Path))], Later = [.. fed.Later.Where(p => !now.Contains(p.Path))] };
    }

    /// <summary>What a feed gave, in the loads it is sent in: what is to come first, then the others; one of none where it gave none,
    /// as the server says that one ended too. Their files are kept as the builds read them before the server watches any.</summary>
    private List<IReadOnlyList<ProjectToOpen>> Taken(FedProjects fed)
    {
        foreach (ProjectToOpen project in fed.First.Concat(fed.Later))
        {
            if (project.Infos is { } infos)
            {
                Server.WatchedFiles.Given(infos, fed.Inputs?.GetValueOrDefault(project.Path) ?? []);
            }
        }
        return fed.First.Count == 0 ? [fed.Later] : fed.Later.Count == 0 ? [fed.First] : [fed.First, fed.Later];
    }

    /// <summary>Loads what a feed gave once it is known which of it the file shown needs, beside the start, which never waits for that:
    /// only the window's thread can say it.</summary>
    private async Task LoadOrderedAsync(FedProjects fed)
    {
        Task<FedProjects>? rest = fed.Rest?.Invoke();
        List<IReadOnlyList<ProjectToOpen>> loads = Taken(await OrderedAsync(fed).ConfigureAwait(false));
        lock (counting)
        {
            opens += loads.Count - 1;
        }
        await LoadInTurnAsync(loads, rest).ConfigureAwait(false);
    }

    /// <summary>Loads each once all before it have: sent at once, the server would take them in one batch
    /// in an order of its own. Then what waited for something (<see cref="FedProjects.Rest"/>).</summary>
    private async Task LoadInTurnAsync(List<IReadOnlyList<ProjectToOpen>> loads, Task<FedProjects>? rest)
    {
        try
        {
            foreach (IReadOnlyList<ProjectToOpen> load in loads)
            {
                if (!await AllLoadedAsync().ConfigureAwait(false))
                {
                    return;
                }
                await LoadAsync(load).ConfigureAwait(false);
            }
            if (rest is null)
            {
                return;
            }
            List<IReadOnlyList<ProjectToOpen>> last = Taken(await OrderedAsync(await rest.ConfigureAwait(false)).ConfigureAwait(false));
            lock (counting)
            {
                opens += last.Count - 1;
            }
            foreach (IReadOnlyList<ProjectToOpen> load in last)
            {
                if (!await AllLoadedAsync().ConfigureAwait(false))
                {
                    return;
                }
                await LoadAsync(load).ConfigureAwait(false);
            }
        }
        catch (LanguageServerFailed)
        {
            // Gone: a server started again opens everything afresh.
        }
        finally
        {
            Started();
        }
    }

    /// <summary>The answer of the server's project loader where it has Passenger's (the extension composed with it); null
    /// where it refuses the question.</summary>
    private static async Task<LoaderReady?> LoaderAsync(LanguageServer server, CancellationToken cancel)
    {
        try
        {
            return await server.RequestAsync<LoaderReady>(ProjectMethods.Ready, new { }, cancel).ConfigureAwait(false);
        }
        catch (LanguageServerFailed)
        {
            return null;
        }
    }

    /// <summary>Has the server load projects, those given their builds loading from then on (<see cref="Loading"/>).</summary>
    private Task LoadAsync(IReadOnlyList<ProjectToOpen> projects)
    {
        lock (counting)
        {
            sent.UnionWith(projects.Select(p => p.Path));
            // Asked again since it was given: what was given of it may be of before.
            projects = [.. projects.Select(p => again.Remove(p.Path) ? new ProjectToOpen(p.Path, null) : p)];
        }
        foreach (ProjectToOpen project in projects)
        {
            if (project.Infos is { } infos)
            {
                Loading(project.Path, infos);
            }
        }
        Interlocked.Increment(ref loadsAsked);
        return Server.NotifyAsync(ProjectMethods.Load, new LoadProjectsParams(projects, Solution, Server.Feed?.Restored));
    }

    /// <summary>How many loads the server was sent: it says its projects loaded once after each (<see
    /// cref="LanguageServer.ProjectLoads"/>), once every load sent before has ended.</summary>
    public int LoadsAsked => Volatile.Read(ref loadsAsked);

    private int loadsAsked;

    /// <summary>Whether the server loads its projects from the client's design-time builds (<see cref="IProjectFeed"/>)
    /// rather than building them itself.</summary>
    public bool Fed { get; private set; }

    /// <summary>Has a server fed by the client load projects again, from the design-time builds it asks for: their files
    /// or what they import changed, which the server watches only in part. One sent while the server loads is waited for
    /// too, before <see cref="IsLoaded"/>; one whose turn in the start's loads is still to come keeps it, as sent beside the
    /// first load the server would take both in one batch, in an order of its own. How many loads the server was sent by
    /// then, this one among them (<see cref="LoadsAsked"/>); none where it was sent none.</summary>
    public int Reload(IReadOnlyList<string> projects)
    {
        if (!Fed || projects.Count == 0)
        {
            return 0;
        }
        lock (counting)
        {
            if (starting)
            {
                again.UnionWith(projects.Where(p => !sent.Contains(p)));
                projects = [.. projects.Where(sent.Contains)];
                if (projects.Count == 0)
                {
                    return LoadsAsked + 1;
                }
            }
            if (!IsLoaded)
            {
                opens++;
            }
        }
        int asked = Interlocked.Increment(ref loadsAsked);
        Server.Notify(ProjectMethods.Load, new LoadProjectsParams([.. projects.Select(p => new ProjectToOpen(p, null))], Solution, Server.Feed?.Restored));
        return asked;
    }

    /// <summary>Has a server fed by the client let go of projects, which it answers from no longer; done once it has, with
    /// whether it held any of them. Nothing pulled before it answered stands (<see cref="LanguageServer.Changes"/>).</summary>
    public async Task<bool> UnloadAsync(IReadOnlyList<string> projects)
    {
        if (!Fed || projects.Count == 0)
        {
            return false;
        }
        // Counted as sent and again once answered: a pull answered meanwhile may have read the projects still held.
        Server.AnswersMoved();
        try
        {
            return await Server.RequestAsync<bool>(ProjectMethods.Unload, new UnloadProjectsParams(projects)).ConfigureAwait(false);
        }
        finally
        {
            Server.AnswersMoved();
        }
    }

    /// <summary>Names every file the server may load by itself where no project holds it (<see cref="ProjectMethods.LooseFiles"/>),
    /// in place of those named before; nothing pulled before stands. It loads none until it is told.</summary>
    public void NameLooseFiles(IReadOnlyList<string> files)
    {
        Server.AnswersMoved();
        Server.Notify(ProjectMethods.LooseFiles, new LooseFilesParams(files));
    }

    /// <summary>Has a server fed by the client that has loaded its projects load them again, from the design-time builds
    /// it asks for, and waits for that load as for its first: <see cref="IsLoaded"/> until it says it has. For a server
    /// taken up after files came.</summary>
    public void LoadAgain(IReadOnlyList<string> projects)
    {
        if (!Fed || projects.Count == 0)
        {
            return;
        }
        lock (counting)
        {
            IsLoaded = false;
            opens = completed + 1;
        }
        Interlocked.Increment(ref loadsAsked);
        Server.Notify(ProjectMethods.Load, new LoadProjectsParams([.. projects.Select(p => new ProjectToOpen(p, null))], Solution, Server.Feed?.Restored));
    }

    /// <summary>Starts following a document open in an editor: the server is sent its text, then every
    /// change to it, in order.</summary>
    public LspDocument Open(string path, TextDocument text)
    {
        string uri = DocumentUris.FromPath(path);
        if (documents.TryGetValue(uri, out LspDocument? open))
        {
            return open;
        }
        LspDocument document = new(this, uri, text);
        documents[uri] = document;
        return document;
    }

    internal void Forget(LspDocument document) => documents.Remove(document.Uri);

    /// <summary>A message to Passenger's extension in the server about the whole solution, and its answer
    /// (<see cref="RoslynExtension"/>).</summary>
    public Task<T> ExtensionAsync<T>(string handler, object message, CancellationToken cancel = default) =>
        RoslynExtension.AskWorkspaceAsync<T>(Server, handler, message, cancel);

    /// <summary>Where a library's type, or a member of it, that a file names is declared, as Go to Declaration finds it in
    /// C#: its source in the solution, else the code the server writes of its metadata, which it reads on from as it reads
    /// C#'s; none where the compilation of the file's project has no such type (<see cref="Roslyn.Extension.LibraryAsked"/>).</summary>
    public async Task<IReadOnlyList<LspLocation>> LibraryDeclarationAsync(string path, string type, string? member, string? kind, string? id = null, CancellationToken cancel = default) =>
        [.. (await ExtensionAsync<Roslyn.Extension.LibraryDeclared>(Roslyn.Extension.Handlers.LibraryDeclaration, new Roslyn.Extension.LibraryAsked(path, type, member, kind, id), cancel)
            .ConfigureAwait(false)).Places.Select(p => new LspLocation(p.Uri, new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character))))];

    /// <summary>Has the server hold a file of Passenger's own copy of a library's code as it holds its own copies, before the
    /// file is opened in it (<see cref="Roslyn.Extension.Handlers.LibraryHold"/>): <paramref name="entry"/> the folder its
    /// library's version's files are kept in, <paramref name="assembly"/> the assembly they are of where known. False where
    /// the server holds it nowhere: it has no extension to ask, or no C# project to read it for.</summary>
    public async Task<bool> HoldLibraryAsync(string path, string entry, string? assembly, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null && (await ExtensionAsync<Roslyn.Extension.LibraryFileHeld>(Roslyn.Extension.Handlers.LibraryHold,
            new Roslyn.Extension.LibraryFileGiven(DocumentUris.FromPath(path), entry, assembly), cancel).ConfigureAwait(false)).Held;

    /// <summary>Has the server hold a library's source it reads where it lies (<see cref="MetadataAsSource.ReadInPlace"/>) as
    /// Go to Declaration would, before the file is opened in it (<see cref="Roslyn.Extension.Handlers.LibrarySourceHold"/>).
    /// False where the server holds it nowhere: it has no extension to ask, or no build it loaded names the file.</summary>
    public async Task<bool> HoldLibrarySourceAsync(string path, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null && (await ExtensionAsync<Roslyn.Extension.LibraryFileHeld>(Roslyn.Extension.Handlers.LibrarySourceHold,
            new Roslyn.Extension.LibrarySourceGiven(DocumentUris.FromPath(path)), cancel).ConfigureAwait(false)).Held;

    /// <summary>The server's own wording, in the language it speaks, of each title asked by its English
    /// (<see cref="Roslyn.Extension.Handlers.ServerWordings"/>).</summary>
    public Task<Roslyn.Extension.WordingsFound> WordingsAsync(IReadOnlyList<Roslyn.Extension.WordingAsked> asked, CancellationToken cancel = default) =>
        RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.WordingsFound>(Server, Roslyn.Extension.Handlers.ServerWordings, new Roslyn.Extension.WordingsAsked(asked), cancel);

    /// <summary>The texts the server holds for files of the solution, by their fingerprints (null for one it has no
    /// document of), which an edit placed by its lines and columns needs the disk to match.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.TextHeld>> HeldTextsAsync(IReadOnlyList<string> paths, CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.TextsHeld>(Roslyn.Extension.Handlers.DocumentTexts, new Roslyn.Extension.TextsAsked(paths), cancel).ConfigureAwait(false)).Texts;

    /// <summary>The solution's documents written on disk at or after a time (UTC), or gone from it since, and those heard
    /// changed that no command has seen the server read since, which it may hold as they were.</summary>
    public Task<WrittenLately> WrittenSinceAsync(DateTime since, CancellationToken cancel = default) => WrittenLately.AskAsync(Server, since, null, cancel);

    /// <summary>The solution's documents written on disk at or after a time (UTC), or gone from it since, and of those heard
    /// changed that no command has seen the server read since, those heard after the change numbered
    /// <paramref name="heardAfter"/> (<see cref="WrittenLately.AsOf"/>): for a look that follows the files written, settling
    /// none, which has seen the rest.</summary>
    public Task<WrittenLately> WrittenSinceAsync(DateTime since, long heardAfter, CancellationToken cancel = default) => WrittenLately.AskAsync(Server, since, heardAfter, cancel);

    /// <summary>Has the server read now the assemblies its projects reference that a build wrote; done once it holds them,
    /// nothing pulled before then standing (<see cref="LanguageServer.Changes"/>), however few it read now: hearing of a file
    /// as the build went may have had it read one first, and the word of a file written may come after this.</summary>
    public async Task<Roslyn.Extension.ReferencesTaken> ReadReferencesAsync(CancellationToken cancel = default)
    {
        try
        {
            return await ExtensionAsync<Roslyn.Extension.ReferencesTaken>(Roslyn.Extension.Handlers.ReferencesRead, new Roslyn.Extension.ReferencesAsked(), cancel).ConfigureAwait(false);
        }
        finally
        {
            Server.AnswersMoved();
        }
    }

    /// <summary>Done once the source generators' runs the server has queued, as a load changing a project's analyzers queues
    /// one, have run: before then it answers for a project's generated code as its generators made it before. With the
    /// files its projects' builds write that it holds otherwise than the disk, which it has yet to hear of, but those under
    /// a folder let go of (<see cref="LetGo"/>): the extension reads none of them, and none is named.</summary>
    public async Task<Roslyn.Extension.GeneratorsRan> GeneratorsRunAsync(CancellationToken cancel = default)
    {
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string[] passing;
        lock (goingGate)
        {
            passing = [.. going.SelectMany(folders => folders)];
            asking.Add(ended.Task);
        }
        try
        {
            Roslyn.Extension.GeneratorsRan ran = await ExtensionAsync<Roslyn.Extension.GeneratorsRan>(Roslyn.Extension.Handlers.GeneratorsRun,
                new Roslyn.Extension.GeneratorsAsked(passing), cancel).ConfigureAwait(false);
            lock (goingGate)
            {
                return new Roslyn.Extension.GeneratorsRan([.. ran.Unread.Where(path => !going.Any(folders => folders.Any(folder => PathNames.Within(path, folder))))]);
            }
        }
        finally
        {
            lock (goingGate)
            {
                asking.Remove(ended.Task);
            }
            ended.TrySetResult();
        }
    }

    /// <summary>The folders about to go or move, each let-go's own (<see cref="LetGo"/>), and the generators' questions under
    /// way (<see cref="GeneratorsRunAsync"/>), each done once answered.</summary>
    private readonly List<IReadOnlyList<string>> going = [];
    private readonly List<Task> asking = [];
    private readonly Lock goingGate = new();

    /// <summary>Has the generators' questions read nothing under folders about to go or move until disposed (<c>Held</c>):
    /// the extension reads each document its projects' builds wrote to answer one, and Windows moves no folder with a file
    /// under it open. <c>Asked</c> is done once those asked before, which may still read there, are answered, and the loads
    /// under way reading there have ended (<see cref="loads"/>).</summary>
    public (IDisposable Held, Task Asked) LetGo(IReadOnlyList<string> folders)
    {
        Task[] under;
        lock (goingGate)
        {
            going.Add(folders);
            under = [.. asking, .. loads.Where(l => folders.Any(l.Reaches)).Select(l => l.Ended.Task)];
        }
        return (new LettingGo(this, folders), Task.WhenAll(under));
    }

    private sealed class LettingGo(RoslynSession session, IReadOnlyList<string> folders) : IDisposable
    {
        public void Dispose()
        {
            lock (session.goingGate)
            {
                session.going.Remove(folders);
            }
        }
    }

    /// <summary>A message to Passenger's extension about the solution that nothing waits on, as a debugging session ends.</summary>
    public void TellExtension(string handler, object message) => RoslynExtension.TellWorkspace(Server, handler, message);

    /// <summary>Symbols across the workspace whose names match a query (Roslyn matches by pattern: initials and camel
    /// humps as well as substrings).</summary>
    public async Task<IReadOnlyList<SymbolInformation>> SymbolsAsync(string query, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<SymbolInformation>>(LspMethods.WorkspaceSymbol, new WorkspaceSymbolParams(query), cancel) ?? [];

    /// <summary>The solution's own symbols a name names exactly (Passenger's extension's <see cref="Roslyn.Extension.SymbolsAsked"/>),
    /// at most <paramref name="limit"/>.</summary>
    public Task<Roslyn.Extension.SymbolsFound> SymbolsNamedAsync(string name, int limit, CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.SymbolsFound>(Roslyn.Extension.Handlers.SymbolsNamed, new Roslyn.Extension.SymbolsAsked(name, limit), cancel);

    /// <summary>A level of the dependency map (Passenger's extension's <see cref="Roslyn.Extension.DependenciesAsked"/>): the
    /// children of a node and what each depends on, the solution's projects for none, each multi-targeted project read in the
    /// framework <paramref name="frameworks"/> chooses for its file, each edge judged by the folder's layer rules.</summary>
    public Task<Roslyn.Extension.DependenciesFound> DependenciesAsync(string? of, IReadOnlyDictionary<string, string> frameworks, Roslyn.Extension.LayerRules? rules,
        CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.DependenciesFound>(Roslyn.Extension.Handlers.Dependencies, new Roslyn.Extension.DependenciesAsked(of, frameworks, rules), cancel);

    /// <summary>Who reaches a symbol or lines changed, and the tests that do (Passenger's extension's <see cref="Roslyn.Extension.ReachAsked"/>).</summary>
    public Task<Roslyn.Extension.ReachFound> ReachAsync(Roslyn.Extension.ReachAsked asked, CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.ReachFound>(Roslyn.Extension.Handlers.CodeReach, asked, cancel);

    /// <summary>A class diagram's types as the code stands (Passenger's extension's <see cref="Roslyn.Extension.DiagramAsked"/>),
    /// each multi-targeted project read in the framework <paramref name="frameworks"/> chooses for its file, and the types
    /// deriving from the one <paramref name="derivedOf"/> names.</summary>
    public Task<Roslyn.Extension.DiagramFound> DiagramAsync(IReadOnlyList<Roslyn.Extension.DiagramTypeAsked> types, IReadOnlyDictionary<string, string> frameworks,
        string? derivedOf, CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.DiagramFound>(Roslyn.Extension.Handlers.ClassDiagram, new Roslyn.Extension.DiagramAsked(types, frameworks, derivedOf), cancel);

    /// <summary>Code metrics for the projects requested, in the framework chosen for each.</summary>
    public Task<Roslyn.Extension.CodeMetricsReport> CodeMetricsAsync(IReadOnlyList<string> projects, IReadOnlyDictionary<string, string> frameworks, CancellationToken cancel) =>
        ExtensionAsync<Roslyn.Extension.CodeMetricsReport>(Roslyn.Extension.Handlers.CodeMetrics, new Roslyn.Extension.CodeMetricsRequest(projects, frameworks), cancel);

    /// <summary>What the symbols declared at places the server named are in (Passenger's extension's <see
    /// cref="Roslyn.Extension.ContainersAsked"/>), in order, as <see cref="SymbolsNamedAsync"/> names a symbol's container: a
    /// member's type, a type's namespace; null when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<string?>?> ContainersAsync(IReadOnlyList<LspLocation> declarations, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.ContainersFound>(Roslyn.Extension.Handlers.SymbolContainers, new Roslyn.Extension.ContainersAsked([.. declarations.Select(d =>
                new Roslyn.Extension.UriSpan(d.Uri, new Roslyn.Extension.Place(d.Range.Start.Line, d.Range.Start.Character), new Roslyn.Extension.Place(d.Range.End.Line, d.Range.End.Character)))]),
                cancel).ConfigureAwait(false)).Containers
            : null;

    /// <summary>Places the server named, a source generator's document's each taken to the file its code was written in (a
    /// Razor component's C# to its .razor, as the server takes a reference's), the rest as they were; all as they were when
    /// the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<LspLocation>> WrittenAsync(IReadOnlyList<LspLocation> places, CancellationToken cancel = default)
    {
        int[] generated = [.. places.Index().Where(p => DocumentUris.GeneratedName(p.Item.Uri) is not null).Select(p => p.Index)];
        if (generated.Length == 0 || Server.ExtensionProblem is not null)
        {
            return places;
        }
        Roslyn.Extension.WrittenSpans asked = new([.. generated.Select(i => new Roslyn.Extension.UriSpan(places[i].Uri,
            new Roslyn.Extension.Place(places[i].Range.Start.Line, places[i].Range.Start.Character), new Roslyn.Extension.Place(places[i].Range.End.Line, places[i].Range.End.Character)))]);
        Roslyn.Extension.WrittenSpans written = await ExtensionAsync<Roslyn.Extension.WrittenSpans>(Roslyn.Extension.Handlers.WrittenPlaces, asked, cancel).ConfigureAwait(false);
        LspLocation[] all = [.. places];
        foreach ((int i, Roslyn.Extension.UriSpan span) in generated.Zip(written.Spans))
        {
            all[i] = new LspLocation(span.Uri, new LspRange(new LspPosition(span.Start.Line, span.Start.Character), new LspPosition(span.End.Line, span.End.Character)));
        }
        return all;
    }

    /// <summary>The texts of documents source generators made, with each one's project and generator (Passenger's
    /// extension's <see cref="Roslyn.Extension.GeneratedAsked"/>), in order, null for one no generator makes now; null
    /// when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.GeneratedText?>?> GeneratedAsync(IReadOnlyList<Roslyn.Extension.GeneratedSource> documents, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.GeneratedFound>(Roslyn.Extension.Handlers.GeneratedTexts, new Roslyn.Extension.GeneratedAsked(documents), cancel).ConfigureAwait(false)).Texts
            : null;

    /// <summary>The texts of the documents source generators make under a file name for the projects of a name (Passenger's
    /// extension's <see cref="Roslyn.Extension.GeneratedNameAsked"/>), each with its project and generator; null when the
    /// server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.GeneratedText?>?> GeneratedNamedAsync(string project, string file, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.GeneratedFound>(Roslyn.Extension.Handlers.GeneratedNamed, new Roslyn.Extension.GeneratedNameAsked(project, file), cancel).ConfigureAwait(false)).Texts
            : null;

    /// <summary>The documents the source generators of the projects named by their files make now, every target framework's
    /// (Passenger's extension's <see cref="Roslyn.Extension.GeneratedListAsked"/>); null when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.GeneratedFile>?> GeneratedListAsync(IReadOnlyList<string> projects, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.GeneratedListFound>(Roslyn.Extension.Handlers.GeneratedListed, new Roslyn.Extension.GeneratedListAsked(projects), cancel).ConfigureAwait(false)).Files
            : null;

    /// <summary>The projects named by their files that the server has loaded, and the C# Razor's generator makes of each of
    /// their Razor components (Passenger's extension's <see cref="Roslyn.Extension.ComponentsCodeAsked"/>); null when the
    /// server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.ComponentsCodeFound?> ComponentsCodeAsync(IReadOnlyList<string> projects, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.ComponentsCodeFound>(Roslyn.Extension.Handlers.ComponentsCode, new Roslyn.Extension.ComponentsCodeAsked(projects), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The members source generators add to the types of the projects named by their files and to those the C# files
    /// named declare, as the code of the project <paramref name="asking"/> reaches them, with the files the projects give
    /// their generators (Passenger's extension's <see cref="Roslyn.Extension.GeneratedMembersAsked"/>), as the compilation has
    /// them now; null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.GeneratedMembersFound?> GeneratedMembersAsync(IReadOnlyList<string> projects, IReadOnlyList<string> files, string asking,
        CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.GeneratedMembersFound>(Roslyn.Extension.Handlers.GeneratedMembers, new Roslyn.Extension.GeneratedMembersAsked(projects, files, asking), cancel).ConfigureAwait(false)
            : null;

    /// <summary>Where each span of a source generator's document shows in the file of the project's own its code is written
    /// from (Passenger's extension's <see cref="Roslyn.Extension.MadePlaces"/>), in order: null for one written from none,
    /// and for every one when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.MadePlace?>> MadePlacesAsync(IReadOnlyList<Roslyn.Extension.UriSpan> spans, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.MadePlacesFound>(Roslyn.Extension.Handlers.MadePlaces, new Roslyn.Extension.MadePlacesAsked(spans), cancel).ConfigureAwait(false)).Places
            : [.. spans.Select(_ => (Roslyn.Extension.MadePlace?)null)];

    /// <summary>Whether each document the server names is generated code as Roslyn's own check tells it (Passenger's
    /// extension's <see cref="Roslyn.Extension.GeneratedDocumentsAsked"/>), in order; null when the server has no extension
    /// to ask.</summary>
    public async Task<IReadOnlyList<bool>?> GeneratedCodeAsync(IReadOnlyList<string> uris, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.GeneratedDocumentsFound>(Roslyn.Extension.Handlers.GeneratedDocuments, new Roslyn.Extension.GeneratedDocumentsAsked(uris), cancel).ConfigureAwait(false)).Generated
            : null;

    /// <summary>What completion offers at a place in a MAUI XAML file's C# expression (Passenger's extension's
    /// <see cref="Roslyn.Extension.MauiExpressionCompletion"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.MauiCompletions?> MauiCompletionAsync(string path, Roslyn.Extension.MauiExpression expression, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.MauiCompletions>(Roslyn.Extension.Handlers.MauiExpressionCompletion, new Roslyn.Extension.MauiExpressionAsked(path, expression, at), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The symbol a place in a MAUI XAML file's C# expression names (Passenger's extension's
    /// <see cref="Roslyn.Extension.MauiExpressionSymbol"/>); null for none, or when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.NamedSymbol?> MauiSymbolAsync(string path, Roslyn.Extension.MauiExpression expression, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.SymbolsFound>(Roslyn.Extension.Handlers.MauiExpressionSymbol, new Roslyn.Extension.MauiExpressionAsked(path, expression, at), cancel).ConfigureAwait(false)).Symbols.FirstOrDefault()
            : null;

    /// <summary>The hover card of a place in a MAUI XAML file's C# expression, in Markdown (Passenger's extension's
    /// <see cref="Roslyn.Extension.MauiExpressionHover"/>); null for none, or when the server has no extension to ask.</summary>
    public async Task<string?> MauiHoverAsync(string path, Roslyn.Extension.MauiExpression expression, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.MauiHover>(Roslyn.Extension.Handlers.MauiExpressionHover, new Roslyn.Extension.MauiExpressionAsked(path, expression, at), cancel).ConfigureAwait(false)).Markdown
            : null;

    /// <summary>Where a MAUI XAML file's expressions name a C# symbol, by its documentation id (Passenger's extension's
    /// <see cref="Roslyn.Extension.MauiExpressionUses"/>); null when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.MauiUse>?> MauiUsesAsync(string path, IReadOnlyList<Roslyn.Extension.MauiExpression> expressions, string id,
        CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.MauiUsesFound>(Roslyn.Extension.Handlers.MauiExpressionUses, new Roslyn.Extension.MauiUsesAsked(path, expressions, id), cancel).ConfigureAwait(false)).Uses
            : null;

    /// <summary>A MAUI XAML file's problems as its text stands, MAUI's source generator's and C#'s in its expressions
    /// (Passenger's extension's <see cref="Roslyn.Extension.MauiXamlChecks"/>); null when the server has no extension to ask.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.MauiCheck>?> MauiChecksAsync(string path, string text, IReadOnlyList<Roslyn.Extension.MauiExpression> expressions, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.MauiChecksFound>(Roslyn.Extension.Handlers.MauiXamlChecks, new Roslyn.Extension.MauiChecksAsked(path, text, expressions), cancel).ConfigureAwait(false)).Checks
            : null;

    /// <summary>The C# of a .NET Framework view as its text stands (Passenger's extension's <see cref="Roslyn.Extension.RazorViewCode"/>), which the
    /// questions of a XAML page's x:Code then take; null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.XamlCode?> RazorViewAsync(Roslyn.Extension.RazorViewAsked asked, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null ? await ExtensionAsync<Roslyn.Extension.XamlCode>(Roslyn.Extension.Handlers.RazorViewCode, asked, cancel).ConfigureAwait(false) : null;

    /// <summary>The actions, controllers and views a .NET Framework view names (Passenger's extension's
    /// <see cref="Roslyn.Extension.RazorViewNames"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.RazorViewNamesFound?> RazorViewNamesAsync(Roslyn.Extension.RazorViewNamesAsked asked, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null ? await ExtensionAsync<Roslyn.Extension.RazorViewNamesFound>(Roslyn.Extension.Handlers.RazorViewNames, asked, cancel).ConfigureAwait(false) : null;

    /// <summary>Where a Razor file's hints of these ids are about what is written in it (Passenger's extension's
    /// <see cref="Roslyn.Extension.RazorFindings"/>); null where that can't be said.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.RazorFinding>?> RazorFindingsAsync(string path, IReadOnlyList<string> codes, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.RazorFindingsFound>(Roslyn.Extension.Handlers.RazorFindings, new Roslyn.Extension.RazorFindingsAsked(path, codes), cancel).ConfigureAwait(false)).Written
            : null;

    /// <summary>The fixes of the problems on the line of a place in code within markup (Passenger's extension's
    /// <see cref="Roslyn.Extension.XamlCodeFixes"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.XamlCodeFixesFound?> XamlCodeFixesAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.XamlCodeFixesFound>(Roslyn.Extension.Handlers.XamlCodeFixes, new Roslyn.Extension.XamlCodeAsked(path, text, code, at), cancel).ConfigureAwait(false) : null;

    /// <summary>What of the folder's C# goes with an action of ASP.NET MVC 5 (Passenger's extension's <see cref="Roslyn.Extension.ActionNames"/>);
    /// null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.ActionNamesFound?> ActionNamesAsync(Roslyn.Extension.ActionNamesAsked asked, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null ? await ExtensionAsync<Roslyn.Extension.ActionNamesFound>(Roslyn.Extension.Handlers.ActionNames, asked, cancel).ConfigureAwait(false) : null;

    /// <summary>Where the folder's C# names a property for ASP.NET's model binding (Passenger's extension's <see cref="Roslyn.Extension.BoundNames"/>);
    /// none when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.BoundNamesFound> BoundNamesAsync(string path, string id, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.BoundNamesFound>(Roslyn.Extension.Handlers.BoundNames, new Roslyn.Extension.BoundNamesAsked(path, id), cancel).ConfigureAwait(false) : new([], []);

    /// <summary>The model's property that a member of the class holding its attributes speaks for (Passenger's extension's
    /// <see cref="Roslyn.Extension.TwinModel"/>); null for any other member, or when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.NamedSymbol?> TwinModelAsync(string path, string id, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.TwinModelFound>(Roslyn.Extension.Handlers.TwinModel, new Roslyn.Extension.TwinModelAsked(path, id), cancel).ConfigureAwait(false)).Property : null;

    /// <summary>What completion offers at a place (an offset of the file) in a XAML page's x:Code (Passenger's extension's
    /// <see cref="Roslyn.Extension.XamlCodeCompletion"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.MauiCompletions?> XamlCodeCompletionAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.MauiCompletions>(Roslyn.Extension.Handlers.XamlCodeCompletion, new Roslyn.Extension.XamlCodeAsked(path, text, code, at), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The symbol a place in a XAML page's x:Code names (Passenger's extension's <see cref="Roslyn.Extension.XamlCodeSymbol"/>);
    /// null for none, or when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.NamedSymbol?> XamlCodeSymbolAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.SymbolsFound>(Roslyn.Extension.Handlers.XamlCodeSymbol, new Roslyn.Extension.XamlCodeAsked(path, text, code, at), cancel).ConfigureAwait(false)).Symbols.FirstOrDefault()
            : null;

    /// <summary>The hover card of a place in a XAML page's x:Code, in Markdown (Passenger's extension's
    /// <see cref="Roslyn.Extension.XamlCodeHover"/>); null for none, or when the server has no extension to ask.</summary>
    public async Task<string?> XamlCodeHoverAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.MauiHover>(Roslyn.Extension.Handlers.XamlCodeHover, new Roslyn.Extension.XamlCodeAsked(path, text, code, at), cancel).ConfigureAwait(false)).Markdown
            : null;

    /// <summary>The signatures of the call a place in a XAML page's x:Code is in, as a C# file's are given (Passenger's
    /// extension's <see cref="Roslyn.Extension.XamlCodeSignatures"/>), <paramref name="asked"/> for by the person or not; null for
    /// none, or when the server has no extension to ask.</summary>
    public async Task<SignatureHelp?> XamlCodeSignaturesAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, bool asked, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? (await ExtensionAsync<Roslyn.Extension.XamlCodeSignaturesFound>(Roslyn.Extension.Handlers.XamlCodeSignatures, new Roslyn.Extension.XamlCodeAsked(path, text, code, at) { Asked = asked }, cancel)
                .ConfigureAwait(false)).Help?.Deserialize<SignatureHelp>(Json.Options)
            : null;

    /// <summary>Where a XAML page's x:Code names a C# symbol, by its documentation id, as offsets of the file, and with
    /// <paramref name="elsewhere"/> where the solution's own files name it, or what a place <paramref name="at"/> in it names (Passenger's
    /// extension's <see cref="Roslyn.Extension.XamlCodeUses"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.XamlCodeUsesFound?> XamlCodeUsesAsync(string path, Roslyn.Extension.XamlCode code, string id, bool elsewhere = false,
        int? at = null, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.XamlCodeUsesFound>(Roslyn.Extension.Handlers.XamlCodeUses, new Roslyn.Extension.XamlCodeUsesAsked(path, code, id, elsewhere, at), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The symbol at a place in a XAML page's x:Code renamed to <paramref name="name"/>: its edits in the x:Code and in
    /// the solution's files (Passenger's extension's <see cref="Roslyn.Extension.XamlCodeRename"/>); null when the server has
    /// no extension to ask.</summary>
    public async Task<Roslyn.Extension.XamlCodeRenamed?> XamlCodeRenameAsync(string path, string text, Roslyn.Extension.XamlCode code, int at, string name, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.XamlCodeRenamed>(Roslyn.Extension.Handlers.XamlCodeRename,
                new Roslyn.Extension.XamlCodeRenameAsked(new Roslyn.Extension.XamlCodeAsked(path, text, code, at), name), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The problems C# finds in a XAML page's x:Code, and its colours (Passenger's extension's <see cref="Roslyn.Extension.XamlCodeChecks"/>);
    /// null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.XamlCodeChecksFound?> XamlCodeChecksAsync(string path, Roslyn.Extension.XamlCode code, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.XamlCodeChecksFound>(Roslyn.Extension.Handlers.XamlCodeChecks, new Roslyn.Extension.XamlCodeChecked(path, code), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The class a Razor component's file makes, and where the server takes it (Passenger's extension's
    /// <see cref="Roslyn.Extension.ComponentAsked"/>); null when the server has no extension to ask.</summary>
    public async Task<Roslyn.Extension.ComponentFound?> ComponentAsync(string path, CancellationToken cancel = default) =>
        Server.ExtensionProblem is null
            ? await ExtensionAsync<Roslyn.Extension.ComponentFound>(Roslyn.Extension.Handlers.ComponentClass, new Roslyn.Extension.ComponentAsked(path), cancel).ConfigureAwait(false)
            : null;

    /// <summary>The edit renaming the symbol at a place of a document no editor has open (a source generator's, by its URI);
    /// null where nothing can be renamed.</summary>
    public Task<JsonElement?> RenameAsync(Roslyn.Extension.UriSpan at, string newName, CancellationToken cancel = default) =>
        LspDocument.RenameAsync(Server, new TextDocumentIdentifier(at.Uri), new LspPosition(at.Start.Line, at.Start.Character), newName, null, cancel);

    /// <summary>Every place the symbol at a place of a document no editor has open is used, its declaration included.</summary>
    public Task<IReadOnlyList<LspLocation>> ReferencesAsync(Roslyn.Extension.UriSpan at, CancellationToken cancel = default) =>
        LspDocument.ReferencesAsync(Server, new TextDocumentIdentifier(at.Uri), new LspPosition(at.Start.Line, at.Start.Character), cancel);

    /// <summary>A hierarchy item's callers, each with where the calls are: of a partial member, the half's that declares it,
    /// which every call to it is bound to.</summary>
    public async Task<IReadOnlyList<IncomingCall>> IncomingCallsAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await Server.IncomingCallsAsync(await HalfAsync(item, body: false, cancel).ConfigureAwait(false), cancel).ConfigureAwait(false);

    /// <summary>What a hierarchy item calls: of a partial member, what the half with its body calls.</summary>
    public async Task<IReadOnlyList<OutgoingCall>> OutgoingCallsAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await Server.OutgoingCallsAsync(await HalfAsync(item, body: true, cancel).ConfigureAwait(false), cancel).ConfigureAwait(false);

    /// <summary>The item of the half of a partial member asked for (Passenger's extension's <see cref="Roslyn.Extension.HalfAsked"/>);
    /// the item itself for any other member, and where the server has no extension to ask.</summary>
    private async Task<HierarchyItem> HalfAsync(HierarchyItem item, bool body, CancellationToken cancel)
    {
        if (Server.ExtensionProblem is not null)
        {
            return item;
        }
        Roslyn.Extension.UriSpan at = new(item.Uri, new Roslyn.Extension.Place(item.SelectionRange.Start.Line, item.SelectionRange.Start.Character),
            new Roslyn.Extension.Place(item.SelectionRange.End.Line, item.SelectionRange.End.Character));
        Roslyn.Extension.HalfFound found = await ExtensionAsync<Roslyn.Extension.HalfFound>(Roslyn.Extension.Handlers.PartialHalf, new Roslyn.Extension.HalfAsked(at, body), cancel).ConfigureAwait(false);
        return found.Half is not { } half ? item
            : (await LspDocument.PrepareCallHierarchyAsync(Server, new TextDocumentIdentifier(half.Uri), new LspPosition(half.Start.Line, half.Start.Character), cancel).ConfigureAwait(false)) ?? item;
    }

    /// <summary>A document the server makes itself (a source generator's, by its URI) to ask about at places in a text showing
    /// it, and never opened there: a generator's document opened in the server would stay as it is, in every compilation,
    /// whatever the code it is made from becomes.</summary>
    public LspDocument Unopened(string uri, TextDocument text) => new(this, uri, text, opened: false);

    /// <summary>Closes the documents, on the caller's thread as they are its, then ends the server without holding it.</summary>
    public async ValueTask DisposeAsync()
    {
        ending.Cancel();
        EndLoads();
        foreach (LspDocument document in documents.Values.ToList())
        {
            document.Dispose();
        }
        await Server.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>What keeps a server's open documents: Roslyn's session, or another server's (<see cref="LanguageSession"/>).</summary>
internal interface IDocumentHost
{
    LanguageServer Server { get; }

    void Forget(LspDocument document);

    /// <summary>The server has first given a document its colours.</summary>
    void Coloured();

    /// <summary>Whether the server's diagnostics are asked for (<c>textDocument/diagnostic</c>), rather than sent as it
    /// finds them (<c>textDocument/publishDiagnostics</c>).</summary>
    bool PullsDiagnostics { get; }

    /// <summary>How the diagnostics it pushes naming no version follow the texts it is sent.</summary>
    PushPace Pushes { get; }
}

/// <summary>One document as the server knows it: opened with its text, which is copied and written off the thread that
/// opens it, then sent every change as it happens (an LSP incremental sync), closed when the editor lets go. Each request
/// is made against the document as it is now, and reports which version it answered for, so a late answer can be
/// recognised and dropped. One the server makes itself is only asked about (<see cref="RoslynSession.Unopened"/>).</summary>
public sealed class LspDocument : IDisposable
{
    private readonly IDocumentHost session;
    private readonly Lock gate = new();
    private bool closed;

    /// <summary>The diagnostics a server that pushes them last sent, with the version they answer (told as they came; null
    /// before any came, or for a push that answers the text whenever it is read).</summary>
    private (IReadOnlyList<Diagnostic> Diagnostics, int? Version) pushed = ([], null);

    /// <summary>The version of the text last sent (opened, or changed) and when it was sent; and, for a server that pushes
    /// once for each text that changed, the versions it has yet to answer, in order.</summary>
    private int sent;
    private long sentAt;
    private readonly Queue<int> unanswered = new();

    /// <summary>The version a push answers that answers no text the editor has had: one before a debouncing server's rest.</summary>
    private const int NoVersion = -1;

    /// <summary>When the latest colours and diagnostics the server gave were asked for and when they came.</summary>
    private (long Asked, long Came) coloured;
    private (long Asked, long Came) diagnosed;

    /// <summary>A pull of the document's diagnostics, with the text's version, the server's count of changes and the project
    /// (<see cref="Context"/>) it was asked at and in (<see cref="LastDiagnosticsAsync"/>).</summary>
    private sealed record Pulled(IReadOnlyList<Diagnostic> Items, int Version, long Changes, ProjectContext? In);

    /// <summary>The last pull of each part (<see cref="DiagnosticPull"/>, by its value).</summary>
    private readonly Pulled?[] pulled = new Pulled?[3];

    internal LspDocument(IDocumentHost session, string uri, TextDocument text, [IdentifierOf(typeof(LanguageIds))] string? languageId = null, bool opened = true,
        Func<TextSnapshot, string>? told = null)
    {
        this.session = session;
        this.told = told;
        Uri = uri;
        Text = text;
        IsRazor = languageId is null && RazorFiles.Is(uri);
        IsVisualBasic = languageId is null && uri.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        LanguageId = languageId ?? (IsRazor ? LanguageIds.Razor : IsVisualBasic ? LanguageIds.VisualBasic : LanguageIds.CSharp);
        closed = !opened;
        if (opened)
        {
            int version = text.Version;
            TextSnapshot snapshot = text.Snapshot;
            Sent(version, changed: true);
            // The text as it stands, copied and written off this thread: every change and question after it goes after it.
            session.Server.NotifyApart(LspMethods.DidOpen, () => new DidOpenTextDocumentParams(new TextDocumentItem(uri, LanguageId, version, Told(snapshot))));
            text.Changed += OnChanged;
        }
    }

    /// <summary>What the server is told of a text, each character at its own place in it, where that isn't the text itself: a Web
    /// Forms page's markup, its code blanked out.</summary>
    private readonly Func<TextSnapshot, string>? told;

    private string Told(TextSnapshot text) => told is null ? text.ToString() : told(text);

    /// <summary>A text sent, before it goes, so a push that answers it, however soon it comes, is told so.</summary>
    private void Sent(int version, bool changed)
    {
        lock (gate)
        {
            sent = version;
            sentAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (changed && session.Pushes.EachText)
            {
                unanswered.Enqueue(version);
            }
        }
    }

    /// <summary>The version a push naming none answers, as it arrives (under the gate): the next a server that pushes once
    /// a text has yet to answer (the latest sent for the last, which changes since left as it was); for a debouncing one
    /// the latest sent, once it has rested, else none, but null (the text whenever it is read) for a clean push from one
    /// that pushes nothing for a clean text after it, so it is never kept from clearing what the text before showed; else
    /// the latest sent.</summary>
    private int? Answered(bool clean)
    {
        PushPace pace = session.Pushes;
        if (pace.EachText)
        {
            return unanswered.TryDequeue(out int version) && unanswered.Count > 0 ? version : sent;
        }
        if (clean && pace.QuietWhenClean)
        {
            return null;
        }
        return System.Diagnostics.Stopwatch.GetElapsedTime(sentAt) >= pace.Rest ? sent : NoVersion;
    }

    public string Uri { get; }
    public TextDocument Text { get; }

    /// <summary>The language the server was told the document is in: C#'s or Razor's (<see cref="LanguageIds"/>), or a web
    /// language's (<c>typescript</c>, <c>javascriptreact</c>, <c>html</c>, <c>scss</c>, <c>jsonc</c>).</summary>
    [IdentifierOf(typeof(LanguageIds))]
    public string LanguageId { get; }

    /// <summary>The server sent the document's diagnostics, as one that pushes them does; raised on any thread, the list
    /// then in <see cref="DiagnosticsAsync"/>.</summary>
    public event EventHandler? DiagnosticsPushed;

    /// <summary>The diagnostics the server pushed, kept for the version they answer: the one it named, else the one its
    /// <see cref="PushPace"/> says, told as they arrive (a version read later, on another thread, may be a text sent since).</summary>
    internal void Publish(PublishDiagnosticsParams published)
    {
        lock (gate)
        {
            pushed = (published.Diagnostics, published.Version ?? Answered(published.Diagnostics.Count == 0));
        }
        DiagnosticsPushed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The server is done with a version of the text, every diagnostic it finds in it pushed
    /// (<see cref="PushPace.SaysWhenDone"/>); raised on any thread, with the version.</summary>
    public event EventHandler<int>? Analyzed;

    internal void Done(int version) => Analyzed?.Invoke(this, version);

    /// <summary>The diagnostics the server last pushed and the version they answer (none for the text now before any came).</summary>
    public (IReadOnlyList<Diagnostic> Diagnostics, int Version) Pushed
    {
        get
        {
            lock (gate)
            {
                return (pushed.Diagnostics, pushed.Version ?? Text.Version);
            }
        }
    }

    /// <summary>When the latest colours the server gave the document (the whole file's or a range's) were asked for and
    /// when they came, as Stopwatch timestamps (zeros before any came), an answer to an earlier question never taking
    /// the place of a later one's.</summary>
    public (long Asked, long Came) Coloured
    {
        get
        {
            lock (gate)
            {
                return coloured;
            }
        }
    }

    /// <summary>When the latest diagnostics pulled for the document were asked for and when they came, as
    /// <see cref="Coloured"/> are.</summary>
    public (long Asked, long Came) Diagnosed
    {
        get
        {
            lock (gate)
            {
                return diagnosed;
            }
        }
    }

    /// <summary>An answer come to a question asked at <paramref name="asked"/>, kept unless a later question's came
    /// first.</summary>
    private void Came(ref (long Asked, long Came) latest, long asked)
    {
        long came = System.Diagnostics.Stopwatch.GetTimestamp();
        lock (gate)
        {
            if (asked >= latest.Asked)
            {
                latest = (asked, came);
            }
        }
    }

    /// <summary>The colours the document writes (CSS's), each with its range, as the server finds them.</summary>
    public async Task<(IReadOnlyList<ColorInformation> Colours, int Version)> ColoursAsync(CancellationToken cancel = default)
    {
        int version = Text.Version;
        return (await Server.RequestAsync<List<ColorInformation>>(LspMethods.DocumentColor, new DocumentColorParams(Identifier), cancel) ?? [], version);
    }

    /// <summary>The forms the server writes a colour in over a stretch of the text as it stands (CSS's #hex, rgb(), hsl()).</summary>
    public async Task<IReadOnlyList<ColorPresentation>> ColourPresentationsAsync(LspColor colour, TextRange range, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<ColorPresentation>>(LspMethods.ColorPresentation, new ColorPresentationParams(Identifier, colour, RangeOf(range)), cancel) ?? [];

    /// <summary>The project the server answers for the document in, chosen from its <see cref="ProjectContextsAsync"/>;
    /// null for the one the server chooses.</summary>
    public ProjectContext? Context { get; set; }

    /// <summary>The document as each request names it, in its <see cref="Context"/>.</summary>
    public TextDocumentIdentifier Identifier => new(Uri, Context);

    private LanguageServer Server => session.Server;

    /// <summary>A Razor file (.razor, .cshtml), which the server hands to Razor, cohosted in it: its colours have Razor's
    /// legend (<see cref="LanguageServer.RazorLegend"/>) and its diagnostics are Razor's one source.</summary>
    public bool IsRazor { get; }

    /// <summary>A Visual Basic file, which the server answers with Roslyn's Visual Basic carried beside it, asked only as the
    /// protocol asks: Passenger's extension answers C# alone (<see cref="Extended"/>).</summary>
    public bool IsVisualBasic { get; }

    /// <summary>A C# file, of the server's documents the one language Passenger's own C# help (its refactorings, its
    /// extension's readings of the code) answers for.</summary>
    public bool IsCSharp => LanguageId == LanguageIds.CSharp;

    /// <summary>Whether Passenger's extension answers the document's completion, cards, colours, call hierarchy and usings
    /// tidied (<see cref="TidyUsingsAsync"/>): a C# file's, once it is up.</summary>
    public bool Extended => Server.ExtensionProblem is null && IsCSharp;

    /// <summary>Whether the document is a library's code the server holds apart from the solution
    /// (<see cref="MetadataAsSource.ReadsDocument"/>): nothing found in it is the person's to put right, so none of its
    /// diagnostics is asked for (<see cref="DiagnosticsAsync(DiagnosticPull, CancellationToken)"/>).</summary>
    public bool IsLibraryCode => MetadataAsSource.ReadsDocument(Uri);

    public void Saved() => Tell(LspMethods.DidSave, new DidSaveTextDocumentParams(new TextDocumentIdentifier(Uri)));

    /// <summary>Tells the server of the document's save or close, alone where it takes what it is told at once in any order
    /// (<see cref="PushPace.SaysWhenDone"/>, <see cref="LanguageServer.NotifyAlone"/>).</summary>
    private void Tell(string method, object told)
    {
        if (session.Pushes.SaysWhenDone)
        {
            Server.NotifyAlone(method, told, Uri, Volatile.Read(ref sent));
        }
        else
        {
            Server.Notify(method, told);
        }
    }

    public void Dispose()
    {
        if (closed)
        {
            return;
        }
        closed = true;
        Text.Changed -= OnChanged;
        session.Forget(this);
        if (!Server.HasExited)
        {
            Tell(LspMethods.DidClose, new DidCloseTextDocumentParams(new TextDocumentIdentifier(Uri)));
            if (IsRazor)
            {
                // Razor's own word that the file closed, so it lets go of its HTML too.
                Server.Tell(LspMethods.RazorDocumentClosed, new TextDocumentIdentifier(Uri));
            }
        }
        if (IsRazor)
        {
            Server.ForgetRazorHtml(DocumentUris.ToPath(Uri));
        }
    }

    /// <summary>Completion at an offset: invoked, after a trigger character, or asked again as more is typed into a list
    /// the server said was incomplete. Through Passenger's extension the list comes in parts, what is in scope first, its
    /// later part asked for at once (<see cref="CompletionList.Later"/>) and given up with it.</summary>
    public async Task<(CompletionList? List, int Version)> CompletionAsync(int offset, string? trigger, CancellationToken cancel = default, bool incomplete = false)
    {
        int version = Text.Version;
        CompletionContext context = incomplete ? new CompletionContext(CompletionTriggerKind.TriggerForIncompleteCompletions)
            : trigger is null ? new CompletionContext(CompletionTriggerKind.Invoked) : new CompletionContext(CompletionTriggerKind.TriggerCharacter, trigger);
        string method = CompletionMethod;
        // Sent now, after the changes before it; read off the caller's thread: a list may hold every type in reach.
        CompletionAnswer? answer = await Read(Server.RequestAsync<CompletionAnswer>(method,
            new CompletionParams(Identifier, PositionOf(offset), context) { Parts = method == ExtensionMethods.Completion ? true : null }, cancel));
        if (answer?.List is { LaterId: { } later } first)
        {
            // Sent from the thread pool, so this part goes on to the caller while it is written.
            first.Later = BackgroundWork.Run(() => LaterCompletionAsync(later, cancel), cancel);
            // A list let go of before its later part came leaves the part unawaited.
            UnawaitedWork.Dismiss(first.Later);
        }
        return (answer?.List, version);
    }

    private async Task<CompletionList?> LaterCompletionAsync(long later, CancellationToken cancel)
    {
        CompletionList? list = (await Read(Server.RequestAsync<CompletionAnswer>(ExtensionMethods.LaterCompletion, new LaterAsked(later), cancel)))?.List;
        foreach (CompletionItem item in list?.Items ?? [])
        {
            item.NeedsUsing = true;
        }
        return list;
    }

    /// <summary>How completion is asked for: of a C# file, through Passenger's extension once it is up, whose list says how
    /// well each item fits where it is asked for; else as the protocol asks it.</summary>
    public string CompletionMethod => Extended ? ExtensionMethods.Completion : LspMethods.Completion;

    /// <summary>An item's details (<see cref="ResolveMethod"/>).</summary>
    public Task<CompletionItem?> ResolveAsync(CompletionItem item, CancellationToken cancel = default) =>
        Server.RequestAsync<CompletionItem>(ResolveMethod, item.Given ?? item, cancel);

    /// <summary>What the server says of a place (<see cref="HoverMethod"/>); of a C# symbol, with its whole documentation where
    /// <paramref name="whole"/> asks it of Passenger's extension (<see cref="Hover.Documentation"/>).</summary>
    public async Task<Hover?> HoverAsync(int offset, CancellationToken cancel = default, bool whole = false) =>
        await Server.RequestAsync<Hover>(HoverMethod, whole && CodedCards ? new WholeHoverParams(Identifier, PositionOf(offset), Whole: true)
            : new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel);

    /// <summary>Where the symbol carried by a hover signature part is declared.</summary>
    public async Task<IReadOnlyList<LspLocation>> HoverDeclarationAsync(string symbolKey) =>
        Shapes.Locations(await Read(Server.RequestAsync<JsonElement>(ExtensionMethods.HoverDeclaration,
            new { textDocument = Identifier, symbolKey }, default)));

    /// <summary>The signatures of the call at a place (<see cref="SignatureHelpMethod"/>), <paramref name="asked"/> for by the
    /// person, or as they type: then none of a C# call whose lambda's statements the place is among.</summary>
    public async Task<SignatureHelp?> SignatureHelpAsync(int offset, bool asked, CancellationToken cancel = default) =>
        await Server.RequestAsync<SignatureHelp>(SignatureHelpMethod, CodedCards ? new SignaturesParams(Identifier, PositionOf(offset), asked)
            : new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel);

    /// <summary>How a completion item is resolved: of a C# file, through Passenger's extension once it is up, its
    /// documentation's code in parts (<see cref="CompletionItem.Code"/>); else as the protocol asks it.</summary>
    public string ResolveMethod => CodedCards ? ExtensionMethods.CompletionResolve : LspMethods.CompletionResolve;

    /// <summary>How a hover is asked for: of a C# file, through Passenger's extension once it is up, its code in parts
    /// (<see cref="Hover.Code"/>); else as the protocol asks it.</summary>
    public string HoverMethod => CodedCards ? ExtensionMethods.Hover : LspMethods.Hover;

    /// <summary>How signatures are asked for: of a C# file, through Passenger's extension once it is up, each label in parts
    /// (<see cref="SignatureInformation.Code"/>); else as the protocol asks it.</summary>
    public string SignatureHelpMethod => CodedCards ? ExtensionMethods.SignatureHelp : LspMethods.SignatureHelp;

    /// <summary>Whether the cards' answers come through Passenger's extension, with their code in parts: a C# file's, once it is up.</summary>
    private bool CodedCards => Extended;

    /// <summary>Where the symbol at an offset is declared. Like every answer that grows with the solution or the file, read
    /// on the thread pool before the caller resumes (<see cref="Read"/>). In a library's code, where the server answers
    /// nothing for a symbol that code declares itself, where it declares it (<see cref="Roslyn.Extension.Handlers.LibraryDeclaredHere"/>).</summary>
    public async Task<IReadOnlyList<LspLocation>> DefinitionAsync(int offset, CancellationToken cancel = default)
    {
        IReadOnlyList<LspLocation> found = await ShownAsync(Server, Shapes.Locations(await Read(Server.RequestAsync<JsonElement>(LspMethods.Definition, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel))));
        return found.Count > 0 || !MetadataAsSource.ReadsDocument(Uri) || Server.ExtensionProblem is not null ? found
            : [.. (await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.LibraryDeclared>(Server, Roslyn.Extension.Handlers.LibraryDeclaredHere,
                new Roslyn.Extension.LibraryCaret(Uri, PlaceOf(offset)), cancel).ConfigureAwait(false)).Places.Select(Located)];
    }

    /// <summary>The places of an answer as the client shows them (<see cref="IProjectFeed.ShownAsync"/>).</summary>
    private static Task<IReadOnlyList<LspLocation>> ShownAsync(LanguageServer server, IReadOnlyList<LspLocation> places) => server.Feed?.ShownAsync(places) ?? Task.FromResult(places);

    /// <summary>A place Passenger's extension names, as the protocol's.</summary>
    public static LspLocation Located(Roslyn.Extension.UriSpan place) =>
        new(place.Uri, new LspRange(new LspPosition(place.Start.Line, place.Start.Character), new LspPosition(place.End.Line, place.End.Character)));

    /// <summary>Where the parts source generators made of the type at an offset declare it (<see cref="Roslyn.Extension.PartsFound"/>);
    /// none for anything else, or from a server with no extension to ask.</summary>
    public async Task<IReadOnlyList<LspLocation>> GeneratedPartsAsync(int offset, CancellationToken cancel = default)
    {
        if (Server.ExtensionProblem is not null)
        {
            return [];
        }
        Roslyn.Extension.PartsFound found = await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.PartsFound>(Server, Roslyn.Extension.Handlers.GeneratedParts,
            new Roslyn.Extension.PartsAsked(Identifier.Uri, PlaceOf(offset)), cancel).ConfigureAwait(false);
        return [.. found.Parts.Select(p => new LspLocation(p.Uri, new LspRange(new LspPosition(p.Start.Line, p.Start.Character), new LspPosition(p.End.Line, p.End.Character))))];
    }

    /// <summary>Where the type of the symbol at an offset (a variable's, a member's, a parameter's) is declared.</summary>
    public async Task<IReadOnlyList<LspLocation>> TypeDefinitionAsync(int offset, CancellationToken cancel = default) =>
        Shapes.Locations(await Read(Server.RequestAsync<JsonElement>(LspMethods.TypeDefinition, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel)));

    /// <summary>The implementations of the symbol at an offset: an interface's in a solution may be thousands.</summary>
    public async Task<IReadOnlyList<LspLocation>> ImplementationAsync(int offset, CancellationToken cancel = default) =>
        await ShownAsync(Server, Shapes.Locations(await Read(Server.RequestAsync<JsonElement>(LspMethods.Implementation, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel))));

    /// <summary>Every place the symbol at an offset is used, its declaration included, each once: Roslyn names a place
    /// once for each symbol declared there (a type and its primary constructor, a record's positional property and its
    /// parameter), so such a declaration came twice. Told apart as their URIs write them (<see cref="DocumentUris.Once"/>),
    /// as the server's answer and Passenger's extension's spell one file two ways (com.example.kit@1.2.0's @ escaped, a
    /// Windows drive as vscode-uri writes it), never by a path made canonical, which asks the disk once a place.</summary>
    public Task<IReadOnlyList<LspLocation>> ReferencesAsync(int offset, CancellationToken cancel = default) =>
        ReferencesAsync(Server, Identifier, PositionOf(offset), cancel);

    /// <summary>Every place the symbol at a place of a document is used (<see cref="ReferencesAsync(int, CancellationToken)"/>),
    /// a partial member's two halves among them, of which the server names only one as its declaration, and a library's
    /// symbol declared where Go to Declaration goes (<see cref="LibraryDeclaredAsync"/>); asked in a library's code, where that
    /// code declares and uses it and the solution uses it too (<see cref="Roslyn.Extension.Handlers.LibraryUsages"/>).</summary>
    internal static async Task<IReadOnlyList<LspLocation>> ReferencesAsync(LanguageServer server, TextDocumentIdentifier document, LspPosition at, CancellationToken cancel)
    {
        IReadOnlyList<LspLocation> served = Shapes.Locations(await Read(server.RequestAsync<JsonElement>(LspMethods.References,
            new ReferenceParams(document, at, new ReferenceContext(true)), cancel)));
        if (MetadataAsSource.ReadsDocument(document.Uri) && server.ExtensionProblem is null)
        {
            served = [.. served, .. (await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.LibraryDeclared>(server, Roslyn.Extension.Handlers.LibraryUsages,
                new Roslyn.Extension.LibraryCaret(document.Uri, new Roslyn.Extension.Place(at.Line, at.Character)), cancel).ConfigureAwait(false)).Places.Select(Located)];
        }
        served = server.Feed is { } feed ? await feed.UsedAsync(served) : served;
        served = await LibraryDeclaredAsync(server, document, at, served, cancel);
        return DocumentUris.Once(served.Concat(await HalvesAsync(server, document, at, cancel)));
    }

    /// <summary>A library's symbol's usages with its declaration in the library's code asked from, where that file declares it
    /// (<see cref="Roslyn.Extension.Handlers.LibraryDeclaredHere"/>), else in the code of it Go to Declaration opens. The
    /// server names it in code of the library's signatures it writes again for the answer, a copy apart from both; any
    /// other answer is as given.</summary>
    private static async Task<IReadOnlyList<LspLocation>> LibraryDeclaredAsync(LanguageServer server, TextDocumentIdentifier document, LspPosition at,
        IReadOnlyList<LspLocation> served, CancellationToken cancel)
    {
        bool Copied(LspLocation place) => MetadataAsSource.HoldsDocument(place.Uri) && !DocumentUris.Same(place.Uri, document.Uri);
        if (!served.Any(Copied))
        {
            return served;
        }
        IReadOnlyList<LspLocation> declared = MetadataAsSource.ReadsDocument(document.Uri) && server.ExtensionProblem is null
            ? [.. (await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.LibraryDeclared>(server, Roslyn.Extension.Handlers.LibraryDeclaredHere,
                new Roslyn.Extension.LibraryCaret(document.Uri, new Roslyn.Extension.Place(at.Line, at.Character)), cancel).ConfigureAwait(false)).Places.Select(Located)]
            : [];
        if (declared.Count == 0)
        {
            declared = [.. Shapes.Locations(await Read(server.RequestAsync<JsonElement>(LspMethods.Definition, new TextDocumentPositionParams(document, at), cancel)))
                .Where(place => MetadataAsSource.ReadsDocument(place.Uri))];
        }
        return declared.Count == 0 ? served : [.. served.Where(place => !Copied(place)), .. declared];
    }

    /// <summary>Where both halves of the partial member at a place are declared, the half that declares it and the half with
    /// its body (Passenger's extension's <see cref="Roslyn.Extension.HalfAsked"/>, which names the other half of the one
    /// asked at); none for any other symbol, and where the server has no extension to ask.</summary>
    private static async Task<IReadOnlyList<LspLocation>> HalvesAsync(LanguageServer server, TextDocumentIdentifier document, LspPosition at, CancellationToken cancel)
    {
        if (server.ExtensionProblem is not null)
        {
            return [];
        }
        Roslyn.Extension.Place place = new(at.Line, at.Character);
        Roslyn.Extension.UriSpan asked = new(document.Uri, place, place);
        Roslyn.Extension.UriSpan? declaring = await HalfAsync(server, asked, body: false, cancel).ConfigureAwait(false);
        Roslyn.Extension.UriSpan? body = await HalfAsync(server, asked, body: true, cancel).ConfigureAwait(false);
        declaring ??= body is null ? null : await HalfAsync(server, body, body: false, cancel).ConfigureAwait(false);
        body ??= declaring is null ? null : await HalfAsync(server, declaring, body: true, cancel).ConfigureAwait(false);
        return [.. new[] { declaring, body }.OfType<Roslyn.Extension.UriSpan>()
            .Select(half => new LspLocation(half.Uri, new LspRange(new LspPosition(half.Start.Line, half.Start.Character), new LspPosition(half.End.Line, half.End.Character))))];
    }

    private static async Task<Roslyn.Extension.UriSpan?> HalfAsync(LanguageServer server, Roslyn.Extension.UriSpan at, bool body, CancellationToken cancel) =>
        (await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.HalfFound>(server, Roslyn.Extension.Handlers.PartialHalf,
            new Roslyn.Extension.HalfAsked(at, body), cancel).ConfigureAwait(false)).Half;

    /// <summary>A request's answer awaited so that what follows the await, reading it into records, runs on the thread pool
    /// however it came (in already, or where it arrived), never on the caller's thread: the UI thread gets the records made,
    /// as completion's list is (thousands of usages, a file's hints, a project's code actions).</summary>
    private static ConfiguredTaskAwaitable<T?> Read<T>(Task<T?> answer) => answer.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

    public async Task<IReadOnlyList<DocumentHighlight>> HighlightsAsync(int offset, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<DocumentHighlight>>(LspMethods.DocumentHighlight, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel) ?? [];

    /// <param name="texts">The files' texts as the caller applies the edit to them (<see cref="IProjectFeed.Kept"/>).</param>
    public Task<JsonElement?> RenameAsync(int offset, string newName, Func<string, TextSnapshot?>? texts = null, CancellationToken cancel = default) =>
        RenameAsync(Server, Identifier, PositionOf(offset), newName, texts, cancel);

    /// <summary>The edit renaming the symbol at a place of a document to a new name; null where nothing can be renamed.</summary>
    internal static async Task<JsonElement?> RenameAsync(LanguageServer server, TextDocumentIdentifier document, LspPosition at, string newName, Func<string, TextSnapshot?>? texts, CancellationToken cancel)
    {
        JsonElement result = await server.RequestAsync<JsonElement>(LspMethods.Rename, new RenameParams(document, at, newName), cancel);
        return result.ValueKind != JsonValueKind.Object ? null : server.Feed is { } feed ? feed.Kept(result, texts) : result;
    }

    /// <summary>The actions for a range, asked without the whitespace at either end of it: lines selected with Shift+Down
    /// from a statement's first word end in the next line's indentation, which Roslyn's Extract Method replaced with the
    /// call, joining the statement after it onto the call's line. Asked as a person asks whoever does: to a question the
    /// window marks as its own (Automatic) TypeScript's server leaves out most of the refactorings it gives a person.</summary>
    public Task<IReadOnlyList<CodeAction>> CodeActionsAsync(TextRange range, IReadOnlyList<Diagnostic> diagnostics, CancellationToken cancel = default) =>
        CodeActionsAsync(range, diagnostics, part: null, before: 0, cancel);

    /// <summary>Whether the document's fixes and refactorings come in parts (<see cref="CodeActionParts"/>): a C# file's,
    /// from Passenger's extension, so a list shows the parts that answer quickly while the rest is worked out.</summary>
    public bool CodeActionsInParts => Extended && session is RoslynSession;

    /// <summary>One part of the actions for a range (<see cref="CodeActionParts"/>), asked as of a list that already holds
    /// <paramref name="before"/> actions (<see cref="ClientCommands.Counted"/>), each naming its part and that count; with
    /// <paramref name="part"/> null, a server's whole list.</summary>
    public Task<IReadOnlyList<CodeAction>> CodeActionsAsync(TextRange range, IReadOnlyList<Diagnostic> diagnostics, int? part, int before,
        CancellationToken cancel = default) => CodeActionsAsync(RangeOf(Trimmed(Text.Snapshot, range)), diagnostics, part, before, cancel);

    private async Task<IReadOnlyList<CodeAction>> CodeActionsAsync(LspRange range, IReadOnlyList<Diagnostic> diagnostics, int? part, int before, CancellationToken cancel)
    {
        await LaidOutAsync(cancel);
        int? counted = part is null ? null : before;
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(part is null ? LspMethods.CodeAction : ExtensionMethods.CodeAction,
            new CodeActionParams(Identifier, range, new CodeActionContext(diagnostics, TriggerKind: CodeActionTriggerKind.Invoked)) { Part = part, Before = counted }, cancel));
        IReadOnlyList<CodeAction> actions = Shapes.CodeActions(result);
        foreach (CodeAction action in actions)
        {
            (action.Part, action.Before) = (part, counted);
        }
        return actions;
    }

    /// <summary>Every <see cref="UnboundCodeActionsAsync"/> asks as though its project had yet to compile, and the window
    /// takes no project for compiled, until set again: a test's way to the list a load's end opens, as a test's project has
    /// compiled by the time it asks.</summary>
    public static bool AsIfUncompiled { get; set; }

    /// <summary>The refactorings for a range that bind nothing (<see cref="CodeActionParts.Unbound"/>), each naming that part,
    /// with the document's project file, where the project's compilation has yet to stand; null where it stands, or has, so
    /// the parts that need it answer soon.</summary>
    public async Task<UnboundActions?> UnboundCodeActionsAsync(TextRange range, IReadOnlyList<string> binding, CancellationToken cancel = default)
    {
        await LaidOutAsync(cancel);
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(ExtensionMethods.UnboundCodeAction,
            new CodeActionParams(Identifier, RangeOf(Trimmed(Text.Snapshot, range)), new CodeActionContext([], TriggerKind: CodeActionTriggerKind.Invoked))
            {
                Part = CodeActionParts.Unbound,
                Before = 0,
                Uncompiled = AsIfUncompiled ? true : null,
                Binding = binding,
            }, cancel));
        if (JsonMembers.Bool(result, CodeActionParts.Compiled) == true)
        {
            return null;
        }
        IReadOnlyList<CodeAction> actions = JsonMembers.Value(result, CodeActionParts.Actions) is { } listed ? Shapes.CodeActions(listed) : [];
        foreach (CodeAction action in actions)
        {
            (action.Part, action.Before) = (CodeActionParts.Unbound, 0);
        }
        IReadOnlyList<string> bound = JsonMembers.Value(result, CodeActionParts.Binding) is { ValueKind: JsonValueKind.Array } names
            ? [.. names.EnumerateArray().Select(n => n.GetString()).OfType<string>()] : [];
        return new UnboundActions(actions, JsonMembers.Text(result, CodeActionParts.Project), bound);
    }

    /// <summary>A range without the white space at its ends; one of nothing else is left as it is.</summary>
    private static TextRange Trimmed(TextSnapshot text, TextRange range) => TextRange.Trimmed(text, range) is { Length: > 0 } trimmed ? trimmed : range;

    /// <summary>The actions of one kind the server has for the whole document (ESLint's <c>source.fixAll.eslint</c>).</summary>
    public async Task<IReadOnlyList<CodeAction>> SourceActionsAsync(string kind, CancellationToken cancel = default)
    {
        await LaidOutAsync(cancel);
        LspRange whole = new(new LspPosition(0, 0), PositionOf(Text.Snapshot.Length));
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(LspMethods.CodeAction,
            new CodeActionParams(Identifier, whole, new CodeActionContext([], [kind], TriggerKind: CodeActionTriggerKind.Automatic)), cancel));
        return Shapes.CodeActions(result);
    }

    public async Task<CodeAction?> ResolveAsync(CodeAction action, CancellationToken cancel = default)
    {
        await LaidOutAsync(cancel);
        return await Server.RequestAsync<CodeAction>(action.Part is null ? LspMethods.CodeActionResolve : ExtensionMethods.CodeActionResolve, action, cancel);
    }

    /// <summary>What tells the server how the document lays itself out before a request whose answer may write in it (a code
    /// action's): for a server that keeps one layout for every file (TypeScript 7's), so it writes in the asking file's;
    /// null for one told otherwise, or never.</summary>
    public Func<CancellationToken, Task>? Laying { get; set; }

    private Task LaidOutAsync(CancellationToken cancel) => Laying?.Invoke(cancel) ?? Task.CompletedTask;

    /// <summary>Whether the document's server runs a command itself (<see cref="LanguageServer.Runs"/>).</summary>
    public bool Runs(LspCommand command) => Server.Runs(command.Command);

    /// <summary>Runs a command on the document's server, what it asks of the client meanwhile taken by <paramref name="run"/>
    /// (<see cref="LanguageServer.ExecuteCommandAsync(LspCommand, CommandRun, CancellationToken)"/>).</summary>
    public Task<JsonElement> ExecuteCommandAsync(LspCommand command, CommandRun run, CancellationToken cancel = default) =>
        Server.ExecuteCommandAsync(command, run, cancel);

    /// <summary>A chosen code action with its edit: as it came when it had one, resolved when the server left it for later,
    /// and a fix-all's resolved for the scope chosen (Roslyn's codeAction/resolveFixAll).</summary>
    public async Task<CodeAction> ResolveChosenAsync(CodeAction action, string? scope, CancellationToken cancel = default)
    {
        if (scope is not null)
        {
            await LaidOutAsync(cancel);
            return await Server.RequestAsync<CodeAction>(action.Part is null ? LspMethods.CodeActionResolveFixAll : ExtensionMethods.CodeActionResolveFixAll,
                ClientCommands.FixAll(action, scope), cancel) ?? action;
        }
        return action.Edit is null && action.Data is not null ? await ResolveAsync(action, cancel) ?? action : action;
    }

    /// <summary>A message to Passenger's extension in the server about this document, and its answer
    /// (<see cref="RoslynExtension"/>); refused here, asking the server nothing, while the server holds the document where
    /// the extension's handlers are not (<see cref="LanguageServerFailed.InNoProject"/>), as it said since its projects last loaded.</summary>
    public async Task<T> ExtensionAsync<T>(string handler, object message, CancellationToken cancel = default)
    {
        int loads = Server.ProjectLoads;
        if (Volatile.Read(ref refusedAt) == loads)
        {
            throw new LanguageServerFailed(LspWords.InNoProject, handler) { InNoProject = true };
        }
        try
        {
            return await RoslynExtension.AskAsync<T>(Server, handler, message, Identifier, cancel).ConfigureAwait(false);
        }
        catch (LanguageServerFailed failed) when (failed.InNoProject)
        {
            Volatile.Write(ref refusedAt, loads);
            throw;
        }
    }

    /// <summary>The server's count of project loads (<see cref="LanguageServer.ProjectLoads"/>) as it last refused the extension's
    /// handlers the document, as in none of the workspaces they serve; asked again once its projects load again, which may
    /// take the file in. -1 while it has not.</summary>
    private int refusedAt = -1;

    /// <summary>The texts the document's server holds for files of its solution, by their fingerprints (null for one it
    /// has no document of), which an edit placed by its lines and columns needs the disk to match.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.TextHeld>> HeldTextsAsync(IReadOnlyList<string> paths, CancellationToken cancel = default) =>
        (await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.TextsHeld>(Server, Roslyn.Extension.Handlers.DocumentTexts, new Roslyn.Extension.TextsAsked(paths), cancel).ConfigureAwait(false)).Texts;

    /// <summary>Texts the document's server gave in the language it speaks said in English (<see cref="RoslynExtension.EnglishAsync"/>).</summary>
    public Task<IReadOnlyList<string>> EnglishAsync(IReadOnlyList<string> texts, CancellationToken cancel = default) => RoslynExtension.EnglishAsync(Server, texts, cancel);

    /// <summary>A server's edits of documents source generators made taken to the files of the solution's own the code is
    /// made from (<see cref="Roslyn.Extension.Handlers.MadeEdits"/>).</summary>
    public Task<Roslyn.Extension.MadeEditsPlaced> MadeEditsAsync(IReadOnlyList<Roslyn.Extension.MadeDocumentEdits> documents, CancellationToken cancel = default) =>
        RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.MadeEditsPlaced>(Server, Roslyn.Extension.Handlers.MadeEdits, new Roslyn.Extension.MadeEditsAsked(documents), cancel);

    /// <summary>The documents of the solution written on disk at or after a time (UTC), or gone from it since, and those
    /// heard changed that no command has seen the document's server read since, which it may hold as they were.</summary>
    public Task<WrittenLately> WrittenSinceAsync(DateTime since, CancellationToken cancel = default) => WrittenLately.AskAsync(Server, since, null, cancel);

    /// <summary>The symbol at an offset, the one a name there refers to or a declaration there declares, with its
    /// documentation id; in a library's code the server wrote, the symbol as the project it was written for knows it
    /// (<see cref="Roslyn.Extension.Handlers.LibrarySymbolAt"/>); none where there is no symbol.</summary>
    public async Task<Roslyn.Extension.NamedSymbol?> SymbolAtAsync(int offset, CancellationToken cancel = default) =>
        (MetadataAsSource.ReadsDocument(Uri)
            ? await RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.SymbolsFound>(Server, Roslyn.Extension.Handlers.LibrarySymbolAt,
                new Roslyn.Extension.LibraryCaret(Uri, PlaceOf(offset)), cancel).ConfigureAwait(false)
            : await ExtensionAsync<Roslyn.Extension.SymbolsFound>(Roslyn.Extension.Handlers.SymbolAt, new Roslyn.Extension.Caret(PlaceOf(offset)), cancel).ConfigureAwait(false))
        .Symbols.FirstOrDefault();

    /// <summary>The aliases the parameter list at an offset names, each with the type it stands for written whole, as the
    /// compiler binds them: the file's own and those its project's every file takes.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.AliasFound>> ParameterAliasesAsync(int offset, CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.AliasesFound>(Roslyn.Extension.Handlers.ParameterAliases, new Roslyn.Extension.Caret(PlaceOf(offset)), cancel).ConfigureAwait(false)).Aliases;

    /// <summary>The document's usings tidied by the extension (<see cref="Roslyn.Extension.Handlers.TidyUsings"/>): those
    /// nothing needs removed and the rest sorted, as the edits that make both.</summary>
    public Task<Roslyn.Extension.UsingsTidied> TidyUsingsAsync(CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.UsingsTidied>(Roslyn.Extension.Handlers.TidyUsings, new Roslyn.Extension.UsingsAsked(), cancel);

    /// <summary>The uses of what the MVVM Toolkit makes of the field or method at an offset, with the names they take as it
    /// is renamed to <paramref name="name"/> (<see cref="Roslyn.Extension.ToolkitFound"/>); none for any other symbol.</summary>
    public Task<Roslyn.Extension.ToolkitFound> ToolkitRenamesAsync(int offset, string name, CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.ToolkitFound>(Roslyn.Extension.Handlers.ToolkitRenames, new Roslyn.Extension.ToolkitAsked(PlaceOf(offset), name), cancel);

    public Task<string[]> RenameSuggestionsAsync(int offset, CancellationToken cancel) =>
        ExtensionAsync<string[]>(Roslyn.Extension.Handlers.RenameSuggestions, new Roslyn.Extension.Caret(PlaceOf(offset)), cancel);

    /// <summary>Whether the method whose name, just written, ends at <paramref name="offset"/> is called where it stands,
    /// and takes arguments.</summary>
    public Task<Roslyn.Extension.CallFound> CompletionCallAsync(int offset, CancellationToken cancel = default) =>
        ExtensionAsync<Roslyn.Extension.CallFound>(Roslyn.Extension.Handlers.CompletionCall, new Roslyn.Extension.CallAsked(PlaceOf(offset)), cancel);

    /// <summary>The counts of the signposts above declarations whose names stand at offsets of the text as it stands, in one
    /// request (<see cref="Roslyn.Extension.SignpostsAsked"/>): each one's own usages and what inherits from it, as asked, with
    /// the places its usages count where <paramref name="places"/>.</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.SignpostCount>> SignpostsAsync(IReadOnlyList<int> names, bool usages, bool inheriting, bool places = false,
        CancellationToken cancel = default)
    {
        Roslyn.Extension.SignpostsAsked asked = new([.. names.Select(PlaceOf)], usages, inheriting, places);
        // A Razor file is no C# document of the server's: what its code declares is found by its path.
        return (await (IsRazor ? RoslynExtension.AskWorkspaceAsync<Roslyn.Extension.SignpostsFound>(Server, Roslyn.Extension.Handlers.RazorSignposts, new Roslyn.Extension.RazorSignpostsAsked(DocumentUris.ToPath(Uri), asked), cancel)
            : ExtensionAsync<Roslyn.Extension.SignpostsFound>(Roslyn.Extension.Handlers.Signposts, asked, cancel)).ConfigureAwait(false)).Counts;
    }

    /// <summary>The dependency map's ids from the project down of the symbol at an offset, else of the declaration around it,
    /// else of the document's first type (<see cref="Roslyn.Extension.DependencyPlace"/>); none in a document of no project's.</summary>
    public async Task<IReadOnlyList<string>> DependencyAtAsync(int offset, CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.DependencyPlace>(Roslyn.Extension.Handlers.DependencyAt, new Roslyn.Extension.Caret(PlaceOf(offset)), cancel).ConfigureAwait(false)).Path;

    /// <summary>The uses in the document that break a folder's layer rules, each where it is written (Passenger's extension's
    /// <see cref="Roslyn.Extension.LayersAsked"/>).</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.LayerBreak>> LayersBrokenAsync(Roslyn.Extension.LayerRules rules, CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.LayersBroken>(Roslyn.Extension.Handlers.LayerChecks, new Roslyn.Extension.LayersAsked(rules), cancel).ConfigureAwait(false)).Broken;

    /// <summary>The names the document gives for a model that the model has no property of (Passenger's extension's
    /// <see cref="Roslyn.Extension.BoundChecks"/>).</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.BoundMissing>> BoundMissingAsync(CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.BoundChecksFound>(Roslyn.Extension.Handlers.BoundChecks, new Roslyn.Extension.BoundChecksAsked(), cancel).ConfigureAwait(false)).Missing;

    /// <summary>Where the document's calls an interceptor takes the place of end their names (Passenger's extension's
    /// <see cref="Roslyn.Extension.InterceptionsAsked"/>).</summary>
    public async Task<IReadOnlyList<Roslyn.Extension.Place>> InterceptedCallsAsync(CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.InterceptionsFound>(Roslyn.Extension.Handlers.Interceptions, new Roslyn.Extension.InterceptionsAsked(), cancel)
            .ConfigureAwait(false)).Calls;

    /// <summary>The interceptor of the call whose name an offset is in or ends at; null where none takes its place.</summary>
    public async Task<Roslyn.Extension.Interceptor?> InterceptorAtAsync(int offset, CancellationToken cancel = default) =>
        (await ExtensionAsync<Roslyn.Extension.InterceptionsFound>(Roslyn.Extension.Handlers.Interceptions,
            new Roslyn.Extension.InterceptionsAsked(PlaceOf(offset)), cancel).ConfigureAwait(false)).Interceptor;

    /// <summary>An offset as the extension's messages give a place.</summary>
    public Roslyn.Extension.Place PlaceOf(int offset)
    {
        LspPosition position = PositionOf(offset);
        return new Roslyn.Extension.Place(position.Line, position.Character);
    }

    /// <summary>The projects the server compiles the document in, a target framework of a multi-targeted project each,
    /// and the one it answers for; null when it has the document in none.</summary>
    public async Task<ProjectContextList?> ProjectContextsAsync(CancellationToken cancel = default)
    {
        ProjectContextList? found = await Server.RequestAsync<ProjectContextList>(LspMethods.GetProjectContexts,
            new GetProjectContextsParams(new TextDocumentItem(Uri, LanguageId, Text.Version, string.Empty)), cancel).ConfigureAwait(false);
        Volatile.Write(ref answeredIn, found?.Default);
        return found;
    }

    /// <summary>The project the server last said it answers for the document in by default.</summary>
    private ProjectContext? answeredIn;

    /// <summary>The project the server answers for the document in, by its id: the one chosen (<see cref="Context"/>), else
    /// the one the server said it chooses, asked where it has not said; null for Miscellaneous Files, or where it can't say yet.</summary>
    private async Task<string?> ProjectAsync(CancellationToken cancel)
    {
        ProjectContext? answering = Context ?? Volatile.Read(ref answeredIn);
        if (answering is null)
        {
            try
            {
                answering = (await ProjectContextsAsync(cancel).ConfigureAwait(false))?.Default;
            }
            catch (LanguageServerFailed)
            {
                // Its projects still loading: the pull goes as it would have, in no project's turn.
                return null;
            }
        }
        return answering is { IsMiscellaneous: false } ? answering.Id : null;
    }

    /// <summary>The document's outline: its types, and their members under them. A server that answers with a flat list
    /// (the Dockerfile server's instructions, as <see cref="SymbolInformation"/>) gives each as a symbol with no children.</summary>
    public async Task<IReadOnlyList<DocumentSymbol>> OutlineAsync(CancellationToken cancel = default)
    {
        TextSnapshot asked = Text.Snapshot;
        JsonElement found = await Read(Server.RequestAsync<JsonElement>(LspMethods.DocumentSymbol, new DocumentSymbolParams(Identifier), cancel));
        if (found.ValueKind != JsonValueKind.Array)
        {
            return [];
        }
        IReadOnlyList<DocumentSymbol> outline = [.. found.EnumerateArray().Select(symbol => JsonMembers.Value(symbol, "location") is not null
            ? symbol.Deserialize<SymbolInformation>(Json.Options) is { } flat ? new DocumentSymbol(flat.Name, null, flat.Kind, flat.Location.Range, flat.Location.Range) : null
            : symbol.Deserialize<DocumentSymbol>(Json.Options)).OfType<DocumentSymbol>().Where(symbol => !IsRazor || !IsMarkups(symbol))];
        return IsVisualBasic ? VisualBasicOutline.Whole(outline, ServerLines.Of(asked)) : told is not null ? DocumentSymbol.AsWritten(outline, asked.ToString()) : outline;
    }

    /// <summary>Whether a symbol is the method Razor writes for a file's markup, which its server gives for a file with no member
    /// of its own: bare of the type a person's own method has after its name.</summary>
    private static bool IsMarkups(DocumentSymbol symbol) => symbol.Name is "BuildRenderTree()" or "ExecuteAsync()";

    /// <summary>The whole document formatted in its indentation, its end and its trailing whitespace as the text and its
    /// .editorconfig ask (<see cref="FormattingOptions.Of"/>).</summary>
    public async Task<IReadOnlyList<LspTextEdit>> FormatAsync(IndentOptions indent, EditorConfig conventions, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<LspTextEdit>>(LspMethods.Formatting,
            new DocumentFormattingParams(Identifier, FormattingOptions.Of(indent, conventions, Text.Snapshot)), cancel) ?? [];

    /// <summary>The whole document formatted as <see cref="FormatAsync(IndentOptions, EditorConfig, CancellationToken)"/>
    /// formats it; null where the server answers none, as one that lays none of the document out does.</summary>
    public async Task<IReadOnlyList<LspTextEdit>?> FormattedAsync(IndentOptions indent, EditorConfig conventions, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<LspTextEdit>?>(LspMethods.Formatting,
            new DocumentFormattingParams(Identifier, FormattingOptions.Of(indent, conventions, Text.Snapshot)), cancel);

    /// <summary>Whether the server formats a range of a document, not only the whole.</summary>
    public bool FormatsRanges => Server.Provides("documentRangeFormattingProvider");

    /// <summary>A range of the document formatted, the code around it left as it is, by the options the whole document's
    /// formatting takes.</summary>
    public async Task<IReadOnlyList<LspTextEdit>> FormatAsync(TextRange range, IndentOptions indent, EditorConfig conventions, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<LspTextEdit>>(LspMethods.RangeFormatting,
            new DocumentRangeFormattingParams(Identifier, RangeOf(range), FormattingOptions.Of(indent, conventions, Text.Snapshot)), cancel) ?? [];

    /// <summary>Whether the server formats around a character once it is typed (<see cref="LanguageServer.FormattingTriggers"/>).</summary>
    public bool FormatsTyped(char typed)
    {
        foreach (string trigger in Server.FormattingTriggers)
        {
            if (trigger.Length == 1 && trigger[0] == typed)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The server's formatting of what a character typed at an offset ends (the statement a ';' ends, the block a
    /// '}' closes), the caret past it, by the options the whole document's formatting takes.</summary>
    public async Task<IReadOnlyList<LspTextEdit>> FormatTypedAsync(int offset, string typed, IndentOptions indent, EditorConfig conventions, CancellationToken cancel = default) =>
        await Server.RequestAsync<List<LspTextEdit>>(LspMethods.OnTypeFormatting,
            new DocumentOnTypeFormattingParams(Identifier, PositionOf(offset), typed, FormattingOptions.Of(indent, conventions, Text.Snapshot)), cancel) ?? [];

    /// <summary>Whether the server may write more on its own once a character is typed (<see cref="LanguageServer.AutoInsertTriggers"/>).</summary>
    public bool AutoInserts(char typed) => Server.AutoInsertTriggers.Any(t => t.Length == 1 && t[0] == typed);

    /// <summary>What the server writes on its own after a character typed at an offset, the caret past it (Razor's end
    /// tag after a start tag's '>', C#'s block laid out after the line break that opened it); null where it writes nothing.</summary>
    public async Task<AutoInserted?> AutoInsertAsync(int offset, string typed, IndentOptions indent, EditorConfig conventions, CancellationToken cancel = default) =>
        await Server.RequestAsync<AutoInserted>(LspMethods.OnAutoInsert,
            new AutoInsertParams(Identifier, PositionOf(offset), typed, FormattingOptions.Of(indent, conventions, Text.Snapshot)), cancel) is { TextEdit: not null } answer
            ? answer : null;

    /// <summary>A Razor file's HTML as Razor makes it of the text as it stands, its C# blanked out so its places are the
    /// file's: a fold's question, the cheapest, has Razor give it first. Null for a file not Razor's, or one Razor gave
    /// none for.</summary>
    public async Task<string?> RazorHtmlAsync(CancellationToken cancel = default)
    {
        if (!IsRazor)
        {
            return null;
        }
        await Read(Server.RequestAsync<JsonElement>(LspMethods.FoldingRange, new FoldingRangeParams(new TextDocumentIdentifier(Uri)), cancel));
        return Server.RazorHtmlOf(DocumentUris.ToPath(Uri));
    }

    /// <summary>The whole document's tokens; <paramref name="sent"/>, when given, is told where the request reached the
    /// server among its words that its colours moved.</summary>
    public async Task<(SemanticTokens? Tokens, int Version)> SemanticTokensAsync(CancellationToken cancel = default, SentRequest? sent = null)
    {
        int version = Text.Version;
        long asked = System.Diagnostics.Stopwatch.GetTimestamp();
        SemanticTokensParams parameters = new(Identifier);
        if (sent is not null)
        {
            Server.Follow(parameters, sent);
        }
        SemanticTokens? tokens = await Server.RequestAsync<SemanticTokens>(ColoursMethod, parameters, cancel);
        Came(ref coloured, asked);
        if (tokens is { Data.Length: > 0 })
        {
            session.Coloured();
        }
        return (tokens, version);
    }

    /// <summary>The tokens of a range only, encoded from the document's start as the whole file's are: Roslyn colours a
    /// screen of lines in milliseconds, where a long file takes it about a second.</summary>
    public async Task<(SemanticTokens? Tokens, int Version)> SemanticTokensAsync(TextRange range, CancellationToken cancel = default, SentRequest? sent = null)
    {
        int version = Text.Version;
        long asked = System.Diagnostics.Stopwatch.GetTimestamp();
        SemanticTokensRangeParams parameters = new(Identifier, RangeOf(range));
        if (sent is not null)
        {
            Server.Follow(parameters, sent);
        }
        SemanticTokens? tokens = await Server.RequestAsync<SemanticTokens>(RangeColoursMethod, parameters, cancel);
        Came(ref coloured, asked);
        return (tokens, version);
    }

    /// <summary>How a C# file's colours are asked for, the whole file's: through Passenger's extension once it is up, which
    /// leaves a name the server could not bind to the colour its syntax gives it and colours a file in no project; else as
    /// the protocol asks them.</summary>
    public string ColoursMethod => Extended ? ExtensionMethods.Colours : LspMethods.SemanticTokensFull;

    /// <summary>How a range's colours are asked for, as <see cref="ColoursMethod"/>.</summary>
    public string RangeColoursMethod => Extended ? ExtensionMethods.RangeColours : LspMethods.SemanticTokensRange;

    /// <summary>The symbol at an offset as a call hierarchy's root, if it is one that calls or is called: from a use of a
    /// member declared in another file and at a record's positional parameter too where Passenger's extension answers
    /// (<see cref="ExtensionMethods.CallHierarchy"/>), as the server's own makes an item only for what the file declares.</summary>
    public async Task<HierarchyItem?> PrepareCallHierarchyAsync(int offset, CancellationToken cancel = default) =>
        Extended
            ? (await Server.RequestAsync<List<HierarchyItem>>(ExtensionMethods.CallHierarchy, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel))?.FirstOrDefault()
            : await PrepareCallHierarchyAsync(Server, Identifier, PositionOf(offset), cancel);

    internal static async Task<HierarchyItem?> PrepareCallHierarchyAsync(LanguageServer server, TextDocumentIdentifier document, LspPosition at, CancellationToken cancel) =>
        (await server.RequestAsync<List<HierarchyItem>>(LspMethods.PrepareCallHierarchy, new TextDocumentPositionParams(document, at), cancel).ConfigureAwait(false))?.FirstOrDefault();

    /// <summary>The type at an offset as a type hierarchy's root.</summary>
    public async Task<HierarchyItem?> PrepareTypeHierarchyAsync(int offset, CancellationToken cancel = default) =>
        (await Server.RequestAsync<List<HierarchyItem>>(LspMethods.PrepareTypeHierarchy, new TextDocumentPositionParams(Identifier, PositionOf(offset)), cancel))?.FirstOrDefault();

    /// <summary>The words the server would show inside the document's lines (parameter names before their
    /// arguments), and the version they are for.</summary>
    public async Task<(IReadOnlyList<LspInlayHint> Hints, int Version)> InlayHintsAsync(CancellationToken cancel = default)
    {
        int version = Text.Version;
        LspRange whole = new(new LspPosition(0, 0), PositionOf(Text.Snapshot.Length));
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(LspMethods.InlayHint, new InlayHintParams(Identifier, whole), cancel));
        return (Shapes.InlayHints(result), version);
    }

    /// <summary>What the server says folds in the document (Razor's: its C#, its markup's elements and its own blocks, in one
    /// list), and the version it answers.</summary>
    public async Task<(IReadOnlyList<LspFoldingRange> Ranges, int Version)> FoldingRangesAsync(CancellationToken cancel = default)
    {
        int version = Text.Version;
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(LspMethods.FoldingRange, new FoldingRangeParams(Identifier), cancel));
        return (Shapes.FoldingRanges(result), version);
    }

    /// <summary>What the server says of a hint it gave (a type's description, a parameter's), its text or its markup content
    /// as given; null when it says nothing. A hint given before the server read the document again (an .editorconfig, or
    /// what a build writes, changed its options) it refuses, so the hint it gives now at that place with those words is
    /// asked instead.</summary>
    public async Task<JsonElement?> InlayHintTooltipAsync(LspInlayHint hint, CancellationToken cancel = default)
    {
        try
        {
            return await TooltipAsync(hint, cancel);
        }
        catch (LanguageServerFailed failed) when (failed.Outdated)
        {
            IReadOnlyList<LspInlayHint> now = (await InlayHintsAsync(cancel)).Hints;
            if (now.FirstOrDefault(h => h.Position == hint.Position && h.Label == hint.Label && h.Kind == hint.Kind) is not { } same)
            {
                throw;
            }
            return await TooltipAsync(same, cancel);
        }
    }

    private async Task<JsonElement?> TooltipAsync(LspInlayHint hint, CancellationToken cancel)
    {
        JsonElement result = await Read(Server.RequestAsync<JsonElement>(LspMethods.InlayHintResolve,
            new { position = hint.Position, label = hint.Label, kind = hint.Kind, data = hint.Data }, cancel));
        return JsonMembers.Value(result, "tooltip")?.Clone();
    }

    /// <summary>The source of what analyzers report in a document from analysing its whole project, which the server has
    /// with solution-wide analysis on: Passenger's extension's, which runs only the analyzers that can report outside the
    /// document they analyse; in a large project it answers a change long after the document's own sources.</summary>
    public const string ProjectWideSource = Roslyn.Extension.ExtensionMethods.ProjectWideSource;

    /// <summary>Roslyn's own source of <see cref="ProjectWideSource"/>'s diagnostics, which runs every analyzer over every file
    /// of the project: pulled only from a server without the extension's.</summary>
    [IdentifierHome]
    public const string ServerProjectWideSource = "NonLocal";

    /// <summary>The source the server answers the project-wide part from (<see cref="DiagnosticPull.ProjectWide"/>): the
    /// extension's, else Roslyn's own; null where it has neither.</summary>
    private string? ProjectWideOf => Server.DiagnosticSources.Contains(ProjectWideSource) ? ProjectWideSource
        : Server.DiagnosticSources.Contains(ServerProjectWideSource) ? ServerProjectWideSource : null;

    /// <summary>Whether the server has a source of a C# document's diagnostics that answers from its whole project's
    /// analysis (<see cref="DiagnosticPull.ProjectWide"/>).</summary>
    public bool PullsProjectWide => IsCSharp && session is RoslynSession && ProjectWideOf is not null;

    /// <summary>Every diagnostic the server has for the document, pulled from each source it
    /// registered (a Razor file's from Razor's one, with its HTML's from the HTML server), and the version they are for;
    /// those it last pushed, from a server that pushes them.</summary>
    public Task<(IReadOnlyList<Diagnostic> Diagnostics, int Version)> DiagnosticsAsync(CancellationToken cancel = default) =>
        DiagnosticsAsync(DiagnosticPull.All, cancel);

    /// <summary>Every diagnostic the server has for the document as <see cref="DiagnosticsAsync(CancellationToken)"/> pulls
    /// them, answered from the last such pull where neither the text, nor the framework it is answered in, nor anything the
    /// server was told has changed since (<see cref="LanguageServer.Changes"/>): an agent's second ask costs the server nothing. Pulled afresh
    /// for a Razor file, another server's, and with solution-wide analysis on (<paramref name="wholeSolution"/>), whose
    /// project-wide part comes later.</summary>
    public async Task<(IReadOnlyList<Diagnostic> Diagnostics, int Version)> LastDiagnosticsAsync(bool wholeSolution, CancellationToken cancel = default)
    {
        int version = Text.Version;
        long changes = Server.Changes;
        // Another framework chosen is told the server by the next request alone, so nothing it was told says so.
        bool Stands(Pulled? last) => last is not null && last.Version == version && last.Changes == changes && last.In == Context;
        if (!wholeSolution && Stands(pulled[(int)DiagnosticPull.All]))
        {
            return (pulled[(int)DiagnosticPull.All]!.Items, version);
        }
        // The window's own pull of the file's sources, then of its project-wide one, answers as one of every source would.
        if (!wholeSolution && Stands(pulled[(int)DiagnosticPull.Own]) && (!PullsProjectWide || Stands(pulled[(int)DiagnosticPull.ProjectWide])))
        {
            IEnumerable<Diagnostic> wide = PullsProjectWide ? pulled[(int)DiagnosticPull.ProjectWide]!.Items : [];
            return ([.. pulled[(int)DiagnosticPull.Own]!.Items.Concat(wide).DistinctBy(d => (d.Range, d.Message, d.Code))], version);
        }
        return await DiagnosticsAsync(DiagnosticPull.All, cancel);
    }

    /// <summary>The document's diagnostics from the sources <paramref name="part"/> names, as
    /// <see cref="DiagnosticsAsync(CancellationToken)"/> pulls every one; the project-wide part of a server that pushes them,
    /// or has no such source, is empty, as is every part of a library's code (<see cref="IsLibraryCode"/>).</summary>
    public async Task<(IReadOnlyList<Diagnostic> Diagnostics, int Version)> DiagnosticsAsync(DiagnosticPull part, CancellationToken cancel = default)
    {
        int version = Text.Version;
        if (IsLibraryCode)
        {
            return ([], version);
        }
        if (!session.PullsDiagnostics)
        {
            return part == DiagnosticPull.ProjectWide ? ([], version) : Pushed;
        }
        TextSnapshot text = Text.Snapshot;
        TextDocumentIdentifier identifier = Identifier;
        long asked = System.Diagnostics.Stopwatch.GetTimestamp();
        // Counted before the pull is sent, so a change sent while it runs leaves the answer stale.
        long changes = Server.Changes;
        List<Diagnostic> all = [];
        string? wide = PullsProjectWide ? ProjectWideOf : null;
        IReadOnlyList<string?> sources = IsRazor || session is not RoslynSession ? (part == DiagnosticPull.ProjectWide ? [] : [null])
            : [.. Server.DiagnosticSources.Where(s => (s is not (ProjectWideSource or ServerProjectWideSource) || s == wide)
                && (part == DiagnosticPull.All || (s == wide) == (part == DiagnosticPull.ProjectWide)))];
        // Gathered on the thread pool, so a file's thousands of warnings reach the caller as one list.
        foreach (string? source in sources)
        {
            // In its project's turn, the project-wide one: another under way would be the same whole analysis made twice.
            SemaphoreSlim? turn = source == wide && session is RoslynSession roslyn && await ProjectAsync(cancel) is { } project
                ? await roslyn.ProjectWideTurnAsync(project, cancel)
                : null;
            try
            {
                // Named by its source, so a long wait says which: the project-wide one is a whole project's analysis.
                DocumentDiagnosticReport? report = await Read(Server.RequestAsync<DocumentDiagnosticReport>(LspMethods.DocumentDiagnostic,
                    new DocumentDiagnosticParams(identifier, source), cancel, about: source));
                all.AddRange(report?.Items ?? []);
            }
            finally
            {
                turn?.Release();
            }
        }
        if (IsRazor && session is RoslynSession razor && all.Any(IsHintOfCSharp))
        {
            string[] codes = [.. all.Where(IsHintOfCSharp).Select(d => d.Code!).Distinct()];
            if (await Read(razor.RazorFindingsAsync(DocumentUris.ToPath(Uri), codes, cancel)) is { } written)
            {
                all.RemoveAll(d => IsHintOfCSharp(d) && !written.Any(w => w.Code == d.Code && d.Range.Start == new LspPosition(w.At.Line, w.At.Character)));
            }
        }
        if (IsRazor && Server.HtmlServer is not null && part != DiagnosticPull.ProjectWide)
        {
            // Razor makes the file's HTML as a question needs it: a fold's, the cheapest, has the HTML server's copy current.
            await Read(Server.RequestAsync<JsonElement>(LspMethods.FoldingRange, new FoldingRangeParams(new TextDocumentIdentifier(Uri)), cancel));
            all.AddRange(await Server.RazorHtmlDiagnosticsAsync(DocumentUris.ToPath(Uri), text.ToString(), cancel).ConfigureAwait(false));
        }
        bool unread = IsCSharp && Server.Feed?.IsUnread(DocumentUris.ToPath(Uri)) == true;
        List<Diagnostic> distinct = all
            .Where(d => !unread || !UnknownNames.Says(d))
            .DistinctBy(d => (d.Range, d.Message, d.Code))
            .ToList();
        Came(ref diagnosed, asked);
        if (session is RoslynSession && !IsRazor)
        {
            pulled[(int)part] = new Pulled(distinct, version, changes, identifier.ProjectContext);
        }
        return (distinct, version);
    }

    /// <summary>Whether a Razor file's diagnostic is a hint, or fades what it is at, and of its C#, not of Razor's own (RZ…): what
    /// may be about the C# Razor made alone. An error or a warning is the build's too, and said wherever it is placed.</summary>
    private static bool IsHintOfCSharp(Diagnostic found) => found.Code is { Length: > 0 } code && !code.StartsWith("RZ", StringComparison.Ordinal)
        && (found.Severity is DiagnosticSeverity.Information or DiagnosticSeverity.Hint || found.Tags?.Contains(DiagnosticTag.Unnecessary) == true);

    /// <summary>An offset as an LSP position: the server's line (<see cref="ServerLines"/>), and a column in UTF-16
    /// units, which is what the editor's columns already are.</summary>
    public LspPosition PositionOf(int offset) => ServerLines.Of(Text.Snapshot).PositionOf(offset);

    public LspRange RangeOf(TextRange range) => ServerLines.Of(Text.Snapshot).RangeOf(range);

    public int OffsetOf(LspPosition position) => ServerLines.Of(Text.Snapshot).OffsetOf(position);

    /// <summary>The offsets of many places at once, as <see cref="ServerLines.OffsetsOf"/> gives them.</summary>
    public int[] OffsetsOf(IReadOnlyList<LspPosition> positions) => ServerLines.Of(Text.Snapshot).OffsetsOf(positions);

    /// <summary>The edits sent last to first, the order an incremental sync is read in, so each change's place in the text
    /// before the edit is its place in the text the changes sent before it left. Edits that touch go as one change: the
    /// later one can decide whether a '\r' where they meet ends a line. A change that begins or ends between the halves of
    /// "\r\n" takes in the half beside it and puts it back (<see cref="Unsplit"/>). The server's lines are carried to the
    /// new text here, so the next change, and every request until then, finds them without reading the file.</summary>
    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        ServerLines before = ServerLines.Of(e.Before);
        ServerLines.After(e);
        if (Server.TakesWholeTexts || session.Pushes.SaysWhenDone || told is not null)
        {
            // Told whole: to a server that takes nothing else (Godot's) or may lose a change (F#'s), and a text told otherwise than it stands.
            Sent(e.Version, changed: !session.Pushes.EachText || Changes(e));
            TellWhole(e.Version, e.After);
            if (session.Pushes.SaysWhenDone)
            {
                // Not held: nothing waits on a text being told again.
                UnawaitedWork.Observe(BackgroundWork.Unheld(() => TellAgainAsync(e.Version, e.After)));
            }
            return;
        }
        List<TextDocumentContentChangeEvent> changes = [];
        for (int last = e.Edits.Count - 1; last >= 0;)
        {
            int first = last;
            while (first > 0 && e.Edits[first - 1].End == e.Edits[first].Start)
            {
                first--;
            }
            string text = first == last ? e.Edits[last].Text : string.Concat(e.Edits.Skip(first).Take(last - first + 1).Select(edit => edit.Text));
            (TextRange range, text) = Unsplit(e.Before, TextRange.FromBounds(e.Edits[first].Start, e.Edits[last].End), text);
            changes.Add(new TextDocumentContentChangeEvent(before.RangeOf(range), text));
            last = first - 1;
        }
        Sent(e.Version, changed: !session.Pushes.EachText || Changes(e));
        Server.Notify(LspMethods.DidChange, new DidChangeTextDocumentParams(new VersionedTextDocumentIdentifier(Uri, e.Version), changes));
    }

    /// <summary>Tells the server the text as it stands once more, for a server that left it unchecked and now would not: F#'s, once
    /// a project compiles a file none did as it was opened.</summary>
    public void TellAgain()
    {
        (int version, TextSnapshot text) = (Text.Version, Text.Snapshot);
        Sent(version, changed: true);
        TellWhole(version, text);
        // Not held: nothing waits on a text being told again.
        UnawaitedWork.Observe(BackgroundWork.Unheld(() => TellAgainAsync(version, text)));
    }

    private void TellWhole(int version, TextSnapshot text) =>
        Server.NotifyApart(LspMethods.DidChange, () => new DidChangeTextDocumentParams(new VersionedTextDocumentIdentifier(Uri, version), [new(null, Told(text))]));

    /// <summary>How long a server rests before a text it said nothing of is told again, and how many times at most.</summary>
    private static readonly TimeSpan ToldAgainAfter = TimeSpan.FromSeconds(1);
    private const int ToldAgainAtMost = 3;

    /// <summary>Tells the server the text again where it rests and has said nothing of it, as F#'s loses one of two changes that
    /// come at once now and then, and would go on with the text before until the next key. One still at work is waited for, as a
    /// long file's check begins again with each text told.</summary>
    private async Task TellAgainAsync(int version, TextSnapshot text)
    {
        for (int told = 0; told < ToldAgainAtMost;)
        {
            bool rested = await Server.RestsAsync(Waits.Of(ToldAgainAfter)).ConfigureAwait(false);
            if (Volatile.Read(ref closed) || Volatile.Read(ref sent) != version || Server.HasExited || Server.IsDoneWith(Uri, version))
            {
                return;
            }
            if (rested)
            {
                TellWhole(version, text);
                told++;
            }
        }
    }

    /// <summary>Whether a change leaves the text otherwise than it was, as a server pushing once a text pushes only then.</summary>
    private static bool Changes(DocumentChangedEventArgs e)
    {
        foreach (TextEdit edit in e.Edits)
        {
            if (edit.Text.Length != edit.End - edit.Start || e.Before.GetText(edit.Start, edit.End - edit.Start) != edit.Text)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A change as the server can be sent it. Roslyn reads a column past a line's end as the end, before its break,
    /// as the LSP says to, so no position is between a "\r\n"'s halves: a change made there would land before the '\r',
    /// and the server's lines would differ from the editor's from then on, until a change sent past its last line ended
    /// it. Such an end moves out past the half beside it, which the change's text puts back; no neighbouring change
    /// overlaps it then, since one that touched it was sent as part of it.</summary>
    private static (TextRange Range, string Text) Unsplit(TextSnapshot before, TextRange range, string text)
    {
        int start = range.Start;
        int end = range.End;
        if (Splits(before, start))
        {
            start--;
            text = "\r" + text;
        }
        if (Splits(before, end))
        {
            end++;
            text += "\n";
        }
        return (TextRange.FromBounds(start, end), text);
    }

    /// <summary>Whether an offset is between the '\r' and the '\n' of a "\r\n".</summary>
    private static bool Splits(TextSnapshot text, int offset) => offset > 0 && offset < text.Length && text[offset - 1] == '\r' && text[offset] == '\n';
}
