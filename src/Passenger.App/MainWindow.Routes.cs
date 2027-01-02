using Avalonia.Controls;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Endpoints;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The web projects' routes, read from their code by the language server's extension (<see
/// cref="Handlers.WebRoutes"/>): listed in the Endpoints window by project, an icon on each route's line in an open file
/// that sends its request (its project's .http file's, else one made up for it and written nowhere until it is saved), Go
/// to Declaration from an .http request to its route and Find Usages from a route to its requests. A project's routes are
/// read again once a C#, Razor or .proto file of it changes (typed, or on disk), off the UI thread, a pause after the
/// change; an icon stands only while its file's text is the one its route was read from.</summary>
public partial class MainWindow
{
    private Debounce? routesLater;
    private Task? routesRead;
    private CSharpService? routesFrom;
    private readonly Dictionary<OpenDocument, (int Version, string Hash)> routeHashes = [];

    /// <summary>The send icon's menu last opened, a route's or an .http file's request's.</summary>
    public MenuFlyout? RouteMarkMenu { get; private set; }

    private void AddRoutes()
    {
        routesLater = new Debounce(TypingPauses.Routes, () =>
        {
            IdeErrors.Observe(ReadRoutesAsync());
            return Task.CompletedTask;
        });
        Closed += (_, _) => routesLater.Stop();
        Editors.Opened += (_, document) =>
        {
            if (!IsRouteSource(document.Path))
            {
                return;
            }
            document.Text.Changed += (_, _) =>
            {
                // Until the routes are first read any project may be a web one, and a read under way may predate this change.
                if (session.ProjectOf(document.Path) is { } project && (!session.Routes.HasRead || session.Routes.IsWeb(project.Path)))
                {
                    session.Routes.Stale(project.Path);
                    // No longer the text its routes were read from: its icons go until the routes are read again.
                    if (document.RouteMarks.Count > 0)
                    {
                        document.RouteMarks = [];
                    }
                    if (ReadsRoutes)
                    {
                        routesLater.Restart();
                    }
                }
            };
            ShowRouteMarks(document);
            WantRoutes(opening: true);
        };
        Editors.Closed += (_, document) => routeHashes.Remove(document);
    }

    /// <summary>The Endpoints window's routes, as it is built: a row's request sent, its declaration gone to, and the routes
    /// read once it is shown.</summary>
    private void FollowRoutes(EndpointsView view)
    {
        view.RouteSendRequested += (_, route) => IdeErrors.Observe(SendRouteAsync(route));
        view.RouteEditRequested += (_, route) => IdeErrors.Observe(EditRouteAsync(route));
        view.RouteSaveRequested += (_, route) => IdeErrors.Observe(SaveRouteAsync(route));
        view.RouteGoToRequested += (_, route) => GoToRoute(route);
        view.AttachedToVisualTree += (_, _) => WantRoutes();
        view.LooksForRoutes = () => !routesFailed && session is { Routes.HasRead: false, CSharp: { IsStopped: false, IsUnavailable: false } };
    }

    /// <summary>Files whose text can declare a route.</summary>
    private static bool IsRouteSource(string path) => PathNames.HasExtension(path, [".cs", RazorFiles.Component, RazorFiles.Page, ".proto"]);

    /// <summary>The routes are read once typing pauses when a read is due and someone looks: the Endpoints window shown, or a
    /// file open that could declare one (<paramref name="opening"/> one now, which the open files may not list yet).</summary>
    private void WantRoutes(bool opening = false)
    {
        if (ReadsRoutes && session.Routes.Wants && (opening || Dock.IsSeen(ToolWindowIds.Endpoints) || Dock.IsSeen(ToolWindowIds.Requests) || requestsAsked
            || Editors.Documents.Any(d => IsRouteSource(d.Path))))
        {
            routesLater?.Restart();
        }
    }

    /// <summary>Whether the language server can read routes now. Until it can, a pause before a read would be waited
    /// out for nothing: what is due stays due, and the server's being ready reads it
    /// (<see cref="RoutesServerChanged"/>).</summary>
    private bool ReadsRoutes => session.CSharp is { IsReady: true, Session: not null };

    /// <summary>A new session: its routes are its own, none shown until read.</summary>
    private void ForgetRoutes(ProjectSession next)
    {
        routesFrom = null;
        routeHashes.Clear();
        endpoints?.ShowRoutes(next.Routes.All);
        foreach (OpenDocument document in Editors.Documents.Where(d => !HttpFile.Is(d.Path)))
        {
            document.RouteMarks = [];
        }
    }

    /// <summary>The language server is ready on the folder's projects (or a new one is): every project's routes are read again.</summary>
    private void RoutesServerChanged(CSharpService service)
    {
        if (service == session.CSharp && !session.IsEnded && service.IsReady && routesFrom != service)
        {
            routesFrom = service;
            session.Routes.Forget();
            WantRoutes();
        }
    }

    /// <summary>The server loaded projects (more of them, or one again): every project's routes are read again, a read before,
    /// or one under way, having found none of a project it had yet to load.</summary>
    private void RoutesProjectsLoaded(CSharpService service)
    {
        if (service == session.CSharp && !session.IsEnded)
        {
            session.Routes.Forget();
            WantRoutes();
        }
    }

    /// <summary>Files changed on disk: the routes of the web projects that own them are read again; a project file's change
    /// reads every project's.</summary>
    private void RouteFilesChanged(FolderChanges changes)
    {
        if (changes.Projects || changes.Lost)
        {
            session.Routes.Forget();
        }
        foreach (string path in changes.Paths.Where(IsRouteSource))
        {
            if (session.ProjectOf(path) is { } project)
            {
                session.Routes.Stale(project.Path);
            }
        }
        WantRoutes();
    }

    /// <summary>Reads the routes due, one read at a time: a read asked for while one is under way is that one.</summary>
    private Task ReadRoutesAsync()
    {
        if (routesRead is { IsCompleted: false } under)
        {
            return under;
        }
        routesRead = ReadRoutesCoreAsync();
        return routesRead;
    }

    /// <summary>Whether the last read of the routes was not answered, so the list waits for none until one is asked for again.</summary>
    private bool routesFailed;

    private async Task ReadRoutesCoreAsync()
    {
        ProjectSession current = session;
        if (!current.Routes.Wants || current.IsEnded || current.CSharp is not { IsReady: true, Session: { } roslyn })
        {
            return;
        }
        RoutesAsked asked = current.Routes.ToRead();
        RoutesRequest request = new(asked.Projects, TestProjects());
        RoutesFound? found = await BackgroundWork.Run(async () =>
        {
            try
            {
                RoutesFound answer = await roslyn.ExtensionAsync<RoutesFound>(Handlers.WebRoutes, request).ConfigureAwait(false);
                // Thousands of routes can share a project or controller. Canonicalize each path once.
                Dictionary<string, string> paths = new(StringComparer.Ordinal);
                string Canonical(string path)
                {
                    if (!paths.TryGetValue(path, out string? full))
                    {
                        full = PathNames.Canonical(path);
                        paths.Add(path, full);
                    }
                    return full;
                }

                return new RoutesFound([.. answer.Routes.Select(r => r with
                {
                    Project = Canonical(r.Project),
                    SourceProject = r.SourceProject is { } source ? Canonical(source) : null,
                    Path = Canonical(r.Path),
                    HandlerPath = r.HandlerPath is { } handler ? Canonical(handler) : null,
                })], [.. answer.Projects.Select(Canonical)]);
            }
            catch (LanguageServerFailed)
            {
                return null;
            }
        });
        if (session != current || current.IsEnded)
        {
            return;
        }
        routesFailed = found is null;
        if (found is null)
        {
            endpoints?.ShowRoutes(current.Routes.All);
            return;
        }
        current.Routes.Took(found, asked);
        requestLog?.Reroute();
        // Its endpoints' JSON types may be known now, or not any more.
        current.AotProblems.LookAgain();
        endpoints?.ShowRoutes(current.Routes.All);
        foreach (OpenDocument document in Editors.Documents.Where(d => IsRouteSource(d.Path)))
        {
            ShowRouteMarks(document);
        }
        // A change while it read: read again for it.
        if (current.Routes.Wants)
        {
            routesLater?.Restart();
        }
    }

    /// <summary>The routes as read now, read again first where a read is due, for an agent; the language server is the
    /// caller's to wait for.</summary>
    public async Task<IReadOnlyList<WebRoute>> RoutesAsync(CancellationToken cancel = default)
    {
        for (int turn = 0; turn < 4 && (session.Routes.Wants || routesRead is { IsCompleted: false }); turn++)
        {
            await ReadRoutesAsync().WaitAsync(cancel);
        }
        return session.Routes.All;
    }

    /// <summary>The routes an open file declares in the text it has now (read from that text), each with its editor line.</summary>
    private IEnumerable<(WebRoute Route, TextPosition At, TextPosition End)> RoutesIn(OpenDocument document)
    {
        List<WebRoute> here = [.. session.Routes.All.Where(r => PathNames.Same(r.Path, document.Path))];
        if (here.Count == 0)
        {
            yield break;
        }
        int version = document.Text.Version;
        if (!routeHashes.TryGetValue(document, out (int Version, string Hash) known) || known.Version != version)
        {
            known = (version, TextHash.Of(document.Text.Snapshot.ToString()));
            routeHashes[document] = known;
        }
        TextSnapshot text = document.Text.Snapshot;
        foreach (WebRoute route in here.Where(r => r.SourceHash == known.Hash))
        {
            yield return (route, ServerPlaces.PositionOf(text, new LspPosition(route.At.Line, route.At.Character)),
                ServerPlaces.PositionOf(text, new LspPosition(route.End.Line, route.End.Character)));
        }
    }

    private void ShowRouteMarks(OpenDocument document)
    {
        RunMark[] marks = [.. RoutesIn(document).Where(r => RouteRequests.Sendable(r.Route)).Select(r => r.At.Line).Distinct().Select(l => new RunMark(l))];
        if (!marks.SequenceEqual(document.RouteMarks))
        {
            document.RouteMarks = marks;
        }
    }

    /// <summary>The route icon's menu: Send of each route its line declares that asks for nothing first, and Edit and Send of
    /// each.</summary>
    private void ShowRouteMarkMenu(CodeEditor editor, OpenDocument document, int line)
    {
        MenuFlyout menu = new();
        // By app, then route, as a person reads them, whatever order the server found them in.
        WebRoute[] routes = [.. RoutesIn(document)
            .Where(r => r.At.Line == line && RouteRequests.Sendable(r.Route))
            .Select(r => r.Route)
            .OrderBy(r => Path.GetFileNameWithoutExtension(r.Project), Collation.Shown)
            .ThenBy(RouteRequests.Title, Collation.Shown)];
        bool severalHosts = routes.Any(r => !PathNames.Same(r.Project, routes[0].Project));
        foreach (WebRoute route in routes)
        {
            string title = RouteRequests.Title(route);
            string? app = severalHosts ? Path.GetFileNameWithoutExtension(route.Project) : null;
            if (!RouteRequests.Asks(route))
            {
                menu.Items.Add(ToolWindows.ListMenus.Item(app is null ? WindowWords.SendRoute(title) : WindowWords.SendRouteTo(route: title, app: app),
                    () => IdeErrors.Observe(SendRouteAsync(route))));
            }
            menu.Items.Add(ToolWindows.ListMenus.Item(app is null ? WindowWords.EditAndSendRoute(title) : WindowWords.EditAndSendRouteTo(route: title, app: app),
                () => IdeErrors.Observe(EditRouteAsync(route))));
        }
        if (menu.Items.Count == 0)
        {
            return;
        }
        RouteMarkMenu = menu;
        menu.Placement = PlacementMode.Pointer;
        menu.ShowAt(editor, showAtPointer: true);
    }

    /// <summary>Opens a route where its code declares it.</summary>
    public void GoToRoute(WebRoute route) => NavigateTo(route.Path, new LspPosition(route.At.Line, route.At.Character));

    /// <summary>A route's Send: its request sent through the Endpoints window to the running app's address, else the file's, or,
    /// where it takes a body or a value (<see cref="RouteRequests.Asks"/>), opened first to be sent from its window. Nothing is
    /// written. Says why when it cannot be sent, and returns that.</summary>
    public async Task<Words?> SendRouteAsync(WebRoute route)
    {
        if (RouteRequests.Asks(route))
        {
            await EditRouteAsync(route);
            return null;
        }
        ProjectSession current = session;
        if (await RequestOfAsync(route) is not { } found)
        {
            return status.Text;
        }
        string? address = await RunningAddressAsync(route.Project);
        return session == current && !current.IsEnded ? await SendToAsync(route, found.Draft, found.File, address) : null;
    }

    /// <summary>A route's Edit and Send: its request opened to change before it goes, from where it is sent, and, while no file
    /// has it, saved.</summary>
    public async Task EditRouteAsync(WebRoute route)
    {
        if (await RequestOfAsync(route) is { } found)
        {
            OpenRoute(route, found.Draft, found.File);
        }
    }

    /// <summary>A route's request opened in its window, unless one opened while this was asked for.</summary>
    private void OpenRoute(WebRoute route, RequestDraft draft, HttpFile file)
    {
        if (InteractiveTest is { IsVisible: true })
        {
            return;
        }
        OpenInteractiveTest(draft.Request, new RouteWindow(route, draft, file)
        {
            Address = () => RunningAddressAsync(route.Project),
            Save = stands => SaveRouteAsync(route, stands),
            Sent = (shown, sent, address, again) =>
            {
                OfferRun(route, sent, shown, address, again);
                OfferRun(route, sent, Endpoints.Response, address, async () => await SendToAsync(route, sent, file, await RunningAddressAsync(route.Project)));
            },
        });
    }

    /// <summary>A route's request: the project's .http files' that calls it, else the one the person last left in its window, else
    /// one made up for it, to where its app answers; with its file, as the editor has it where it is open. The Endpoints window
    /// is shown, where its answer comes. Null, said, where no request can reach the route.</summary>
    private async Task<(RequestDraft Draft, HttpFile File)?> RequestOfAsync(WebRoute route)
    {
        UiThread.Check();
        ProjectSession current = session;
        if (!RouteRequests.Sendable(route))
        {
            status.Text = WindowWords.RouteIsGrpc(RouteRequests.Title(route));
            return null;
        }
        ShowToolWindow(ToolWindowIds.Endpoints);
        string folder = Path.GetDirectoryName(route.Project)!;
        // The open .http files' text as the editor has it, the rest read from disk off the UI thread.
        Dictionary<string, TextSnapshot> open = Editors.Documents.Where(d => HttpFile.Is(d.Path) && PathNames.IsUnder(d.Path, folder))
            .ToDictionary(d => d.Path, d => d.Text.Snapshot, PathNames.Comparer);
        IEnumerable<string> files = Projects.FirstOrDefault(p => PathNames.Same(p.Path, route.Project)) is { } project
            ? FolderWalk.ProjectFiles(project).Where(HttpFile.Is)
            : HttpFilesUnder(folder);
        string own = PathNames.Canonical(RouteRequests.FileFor(route.Project));
        ((EndpointRequest Request, HttpFile File)? found, HttpFile unsaved) = await BackgroundWork.Run(() => (CallerIn(files, open, route), OwnFile(own, open)));
        if (session != current || current.IsEnded)
        {
            return null;
        }
        if (found is { } saved)
        {
            return (RequestDraft.Of(saved.Request), saved.File);
        }
        RequestDraft? left = current.RouteDrafts.Of(route);
        string? body = left is null ? await RouteBodyAsync(route) : null;
        string address = await RunningAddressAsync(route.Project) ?? AddressIn(unsaved, route.Project);
        if (session != current || current.IsEnded)
        {
            return null;
        }
        return (left?.At(address) ?? RouteRequests.Made(route, body, own, address), unsaved);
    }

    /// <summary>A project's own .http file as it reads now, with no request where there is none yet.</summary>
    private static HttpFile OwnFile(string path, Dictionary<string, TextSnapshot> open)
    {
        try
        {
            return HttpFile.Parse(path, open.TryGetValue(path, out TextSnapshot? text) ? text.ToString() : File.Exists(path) ? File.ReadAllText(path) : string.Empty);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return HttpFile.Parse(path, string.Empty);
        }
    }

    /// <summary>Where a project's app answers while it is not running: its .http file's address, else its first profile's.</summary>
    private string AddressIn(HttpFile file, string project) =>
        file.Variables.GetValueOrDefault(RouteRequests.HostVariable(project)) is { Length: > 0 } written && !written.Contains("{{", StringComparison.Ordinal) ? written
        : ProfileAddress(project) ?? HttpFile.DefaultAddress;

    /// <summary>Sends a route's request as it is, its row saying what it came to; where nothing took the connection as the folder
    /// runs nothing of the project, says that its app is not running and offers to run it.</summary>
    private async Task<Words?> SendToAsync(WebRoute route, RequestDraft draft, HttpFile file, string? address)
    {
        ProjectSession current = session;
        await Endpoints.TestAsync(draft.Request, draft.GoesToApp ? address : null, file, route);
        return session == current
            ? OfferRun(route, draft, Endpoints.Response, address, async () => await SendToAsync(route, draft, file, await RunningAddressAsync(route.Project))) : null;
    }

    /// <summary>Over an answer that never came as a route's app is not running: why, with a link that runs it and sends
    /// <paramref name="again"/>. Why, or null where it came, went elsewhere, or nothing here runs the app.</summary>
    private Words? OfferRun(WebRoute route, RequestDraft sent, ResponseView shown, string? address, Func<Task> again)
    {
        if (address is not null || !sent.GoesToApp || shown.Response is not { Unreached: true } || ConfigurationRunning(route.Project) is not { } configuration)
        {
            return null;
        }
        Words why = Refusals.NotRunning(Words.Verbatim(Path.GetFileNameWithoutExtension(route.Project)));
        shown.Offer(why, EndpointWords.RunAndSend(Words.Verbatim(configuration.Name)), () => IdeErrors.Observe(RunThenSendAsync(route.Project, configuration.Name, shown, again)));
        return why;
    }

    /// <summary>The configuration that runs a project's app: the one chosen where it runs it, else the first the folder makes
    /// of it that runs here; null where none does.</summary>
    private RunConfiguration? ConfigurationRunning(string project) =>
        session.Configurations.Chosen is { Kind: RunKind.Project, Unsupported: null } chosen && PathNames.Same(chosen.Project, project) ? chosen
        : session.Configurations.All.FirstOrDefault(c => c is { Kind: RunKind.Project, Generated: true, Unsupported: null } && PathNames.Same(c.Project, project));

    /// <summary>The offer where a route's app is not running: the app run as <paramref name="configuration"/> runs it, as Run
    /// does, then its request sent <paramref name="again"/> once the app answers where it runs, the status and the answer's pane
    /// saying it waits meanwhile, and why not where it never ran or answered.</summary>
    private async Task RunThenSendAsync(string project, string configuration, ResponseView shown, Func<Task> again)
    {
        UiThread.Check();
        ProjectSession current = session;
        Words name = Words.Verbatim(Path.GetFileNameWithoutExtension(project));
        if (await StartConfigurationAsync(new ConfigurationStart(configuration, Debug: false)) is { } why)
        {
            NotSent(why);
            return;
        }
        Task ended = RunEnd;
        if (session != current || ended.IsCompleted || await RunningAddressAsync(project) is not { } running || BrowserLaunch.Address(running) is not { } address)
        {
            if (session == current)
            {
                NotSent(Refusals.NotRunning(name));
            }
            return;
        }
        TimeSpan limit = Waits.Of(BrowserLaunch.AnswerLimit);
        Words waiting = EndpointWords.WaitingToSend(name, Words.Verbatim(address.ToString()));
        Say(waiting);
        shown.Sending(waiting);
        using CancellationTokenSource gone = new();
        // Not background work: it lasts as long as the app takes to answer, which no screenshot or settling test waits for.
        Task<bool?> answering = BackgroundWork.Unheld(() => BrowserLaunch.AnsweringAsync(address, limit, gone.Token));
        if (await Task.WhenAny(answering, ended) != answering)
        {
            gone.Cancel();
        }
        bool? up = await answering;
        if (session != current)
        {
            return;
        }
        if (up == true)
        {
            await again();
            return;
        }
        NotSent(up is null ? Refusals.NotRunning(name) : EndpointWords.NotAnsweredToSend(name, Words.Verbatim(address.ToString()), Durations.Words(limit)));

        void NotSent(Words refused)
        {
            shown.Refused(refused);
            Refuse(refused);
        }
    }

    /// <summary>The first request of a project's .http files that calls a route, with its file as it reads now.</summary>
    private static (EndpointRequest Request, HttpFile File)? CallerIn(IEnumerable<string> files, Dictionary<string, TextSnapshot> open, WebRoute route)
    {
        foreach (HttpFile file in HttpFilesRead(files, open))
        {
            if (file.Requests.FirstOrDefault(r => RouteRequests.Calls(r, route)) is { } request)
            {
                return (request, file);
            }
        }
        return null;
    }

    /// <summary>Where each request of some .http files that calls one of the routes stands.</summary>
    private static IReadOnlyList<LspLocation> CallersIn(IEnumerable<string> files, Dictionary<string, TextSnapshot> open, IReadOnlyList<WebRoute> routes) =>
        [.. HttpFilesRead(files, open).SelectMany(file => file.Requests.Where(r => routes.Any(route => RouteRequests.Calls(r, route)))
            .Select(r => new LspLocation(DocumentUris.FromPath(file.Path), new LspRange(new LspPosition(r.Line, 0), new LspPosition(r.Line, 0)))))];

    /// <summary>Each of some .http files and of the open ones read in turn, by name, an open one's text as its editor has it; one that
    /// can't be read passed over.</summary>
    private static IEnumerable<HttpFile> HttpFilesRead(IEnumerable<string> files, Dictionary<string, TextSnapshot> open)
    {
        foreach (string path in files.Concat(open.Keys).Distinct(PathNames.Comparer).Order(StringComparer.OrdinalIgnoreCase))
        {
            string text;
            try
            {
                text = open.TryGetValue(path, out TextSnapshot? held) ? held.ToString() : File.ReadAllText(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            yield return HttpFile.Parse(path, text);
        }
    }

    /// <summary>The JSON body a request of a route sends, shaped from the body's type by the C# server's extension as it is
    /// asked for (<see cref="Handlers.RouteBody"/>), so no route listed holds one; null where it takes none, or where the
    /// server cannot say.</summary>
    public async Task<string?> RouteBodyAsync(WebRoute route)
    {
        UiThread.Check();
        if (route.BodyType is null || session.CSharp is not { IsReady: true, Session: { } roslyn })
        {
            return null;
        }
        RouteBodyAsked asked = new(route.DeclaringProject, route.Path, route.At, route.Template, TestProjects());
        return await BackgroundWork.Run(async () =>
        {
            try
            {
                return (await roslyn.ExtensionAsync<RouteBodyShaped>(Handlers.RouteBody, asked).ConfigureAwait(false)).Body;
            }
            catch (LanguageServerFailed)
            {
                return null;
            }
        });
    }

    /// <summary>A folder's .http and .rest files, as the folder's walk finds them.</summary>
    private static IEnumerable<string> HttpFilesUnder(string folder) => FolderWalk.Files(folder).Where(HttpFile.Is);

    /// <summary>Save Request on a route's row: its request as its window last had it, else as it is made up, written in its
    /// project's .http file.</summary>
    private async Task SaveRouteAsync(WebRoute route)
    {
        if (await RequestOfAsync(route) is { } found && found.Draft.Request.Line < 0)
        {
            await SaveRouteAsync(route, found.Draft);
        }
    }

    /// <summary>A route's request written at the end of its project's .http file (made beside the project when it has none),
    /// through <see cref="AppendRequestsAsync"/>, but for a secret written out in it, and said once, with a link to it; the
    /// request as the file has it, or null, said, where the file did not take it.</summary>
    private async Task<(EndpointRequest Request, HttpFile File)?> SaveRouteAsync(WebRoute route, RequestDraft draft)
    {
        string path = draft.Request.File;
        Words title = Words.Code(RouteRequests.Title(route));
        Words file = Words.Verbatim(Path.GetFileName(path));
        string address = draft.Host;
        // Held to its secrets as a change of a request is, one with none of its values before it.
        EndpointRequest bare = draft.Request with { Headers = [], Url = RouteRequests.WithoutCredentials(RequestQuery.Split(draft.Request.Url).Base) };
        RequestChange change = new RequestChange(null, draft.Request.Url, [.. draft.Request.Headers.Select(h => (true, h.Key, h.Value))], null, null)
            .WithoutSecrets(bare, RequestSecrets.WrittenOut, out IReadOnlyList<Words> left);
        EndpointRequest kept = HttpFileEdit.Wanted(bare with { Body = bare.Body.TrimEnd() }, change);
        EndpointRequest wanted = RouteRequests.Hosted(kept, route.Project, address);
        if (HttpFile.Parse(path, RouteRequests.Entry(kept, route.Project, string.Empty, address)).Requests is not [var alone] || !HttpFileEdit.Same(alone, wanted))
        {
            Refuse(EndpointWords.RequestUnwritable(title, file));
            return null;
        }
        (string? now, string was, Words? refused) = await AppendRequestsAsync(path, existing => RouteRequests.Entry(kept, route.Project, existing, address), WindowWords.GenerateRequestCommand);
        if (now is null)
        {
            Refuse(WindowWords.RequestNotWritten(title, file, refused ?? Words.Verbatim(string.Empty)));
            return null;
        }
        session.RouteDrafts.LetGo(route);
        HttpFile read = HttpFile.Parse(path, now);
        int from = was.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Length - 1;
        EndpointRequest saved = read.Requests.First(r => r.Line >= from);
        Words said = WindowWords.RequestWritten(title, PathNames.Shown(path, session.Folder));
        Say(left.Count == 0 ? said : EndpointWords.KeptButSecrets(said, Plural.Listed(left), left.Count),
            new StatusPlace(BuildWords.OpenFile(file), () => NavigateTo(path, new TextPosition(saved.Line, 0))));
        return (saved, read);
    }

    /// <summary>Requests written at the end of an .http file (made where it is not), what to write made from its text as it
    /// reads (its line ends as '\n'): in the editor as its own undo step when the file is open, else as a command Undo takes
    /// back whole, done once the file has landed. Its text now and before, or null and why not.</summary>
    private async Task<(string? Now, string Was, Words? Refused)> AppendRequestsAsync(string path, Func<string, string> added, Words command)
    {
        try
        {
            if (Editors.Find(path) is { } document)
            {
                if (document.ReadOnlyWhy is { } readOnly)
                {
                    return (null, string.Empty, readOnly);
                }
                string before = document.Text.Snapshot.ToString();
                TextEdit[] edits = [new TextEdit(before.Length, 0, LineEndings.In(added(before.Replace("\r\n", "\n", StringComparison.Ordinal)), document.Text.LineEnding))];
                document.Text.Edit(edits, document.Selections, TextEditing.MapThrough(document.Selections, edits));
                return (document.Text.Snapshot.ToString(), before, null);
            }
            FileText? had = File.Exists(path) ? FileText.Load(path) : null;
            string existing = had?.Text ?? string.Empty;
            string entries = added(existing.Replace("\r\n", "\n", StringComparison.Ordinal));
            string text = string.Empty;
            if (await ChangeFileAsync(command, [path], () =>
            {
                text = (had is null ? FileText.SaveNew(path, entries) : FileText.SaveOver(path, had, existing + entries.Replace("\n", had.Break, StringComparison.Ordinal))).Written.Text;
                return null;
            }) is { } refused)
            {
                return (null, existing, refused);
            }
            endpoints?.Reload(session.Folder);
            return (text, existing, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, string.Empty, RefusedException.Of(error));
        }
    }

    /// <summary>The address a project's app answers at now: the first of the programs the folder runs of it
    /// (<see cref="ProjectSession.Running"/>) that says one, Run's or a Debug tab's by the plan it was launched by, a .NET
    /// service's of a run of services as its run publishes it; null when none runs it.</summary>
    private async Task<string?> RunningAddressAsync(string project)
    {
        RunningProgram[] running = [.. session.Running.Where(p => p.Project is { } of && PathNames.Same(of, project))];
        if (running.Select(p => p.Plan is { } plan ? AddressOf(plan) : null).FirstOrDefault(a => a is not null) is { } here)
        {
            return here;
        }
        using IDisposable held = BackgroundWork.Scope();
        foreach (RunningProgram service in running.Where(p => p.Services is not null))
        {
            try
            {
                if (await service.Services!.AddressAsync(service.Service!, CancellationToken.None) is { } published)
                {
                    return published;
                }
            }
            catch (Exception error) when (service.Services!.Refused(error) || error is InvalidOperationException or System.Text.Json.JsonException)
            {
                // An engine or AppHost that does not answer leaves the file's own address.
            }
        }
        return null;
    }

    /// <summary>Where a program answers by the plan it was launched by; null where that names nowhere.</summary>
    private static string? AddressOf(LaunchPlan plan) => RouteRequests.AddressOf(plan.Environment.GetValueOrDefault(AspNetCoreVariables.Urls))
        ?? (Uri.TryCreate(plan.BrowserUrl, UriKind.Absolute, out Uri? browsed) ? browsed.GetLeftPart(UriPartial.Authority) : null);

    /// <summary>The address a project's first launch profile that runs it gives (its applicationUrl's HTTP one first).</summary>
    private string? ProfileAddress(string project) =>
        session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } model
            ? LaunchProfile.Read(model).Where(p => p.RunsProject).Select(p => RouteRequests.AddressOf(p.ApplicationUrl)).FirstOrDefault(a => a is not null)
            : null;

    /// <summary>The routes the request on an .http file's line calls, for Go to Declaration from it.</summary>
    private IReadOnlyList<LspLocation> HttpRouteTargets(string path, int line)
    {
        if (Editors.Find(path) is not { } document
            || RouteRequests.RequestAt(path, document.Text.Snapshot.ToString(), line) is not { } request)
        {
            return [];
        }
        return [.. session.Routes.All
            .Where(r => RouteRequests.Calls(request, r))
            .Select(r => new LspLocation(
                DocumentUris.FromPath(r.Path),
                new LspRange(new LspPosition(r.At.Line, r.At.Character), new LspPosition(r.End.Line, r.End.Character))))
            .Distinct()];
    }

    /// <summary>The .http requests of the open folder that call the route an open file declares at an offset, an open file's as its
    /// editor has it: null where it declares none.</summary>
    private (string Title, Task<IReadOnlyList<LspLocation>> Requests)? RouteCallers(string path, int offset)
    {
        if (Editors.Find(path) is not { } document)
        {
            return null;
        }
        TextSnapshot text = document.Text.Snapshot;
        TextPosition caret = text.GetPosition(Math.Min(offset, text.Length));
        List<WebRoute> here = [.. RoutesIn(document).Where(r => Compare(r.At, caret) <= 0 && Compare(caret, r.End) <= 0).Select(r => r.Route)];
        if (here.Count == 0)
        {
            return null;
        }
        Dictionary<string, TextSnapshot> open = Editors.Documents.Where(d => HttpFile.Is(d.Path)).ToDictionary(d => d.Path, d => d.Text.Snapshot, PathNames.Comparer);
        return (string.Join(", ", here.Select(RouteRequests.Title).Distinct()),
            session.Folder is { } folder ? BackgroundWork.Run(() => CallersIn(HttpFilesUnder(folder), open, here)) : Task.FromResult<IReadOnlyList<LspLocation>>([]));

        static int Compare(TextPosition left, TextPosition right) => left.Line != right.Line ? left.Line.CompareTo(right.Line) : left.Column.CompareTo(right.Column);
    }
}
