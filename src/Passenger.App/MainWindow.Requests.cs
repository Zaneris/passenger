using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.App.Endpoints;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Profiler;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App;

/// <summary>The Requests window (#418): the live requests of the web apps running from the folder and the database commands
/// each issued, heard from ASP.NET Core's and EF Core's own diagnostic events at each program's diagnostic port
/// (<see cref="LiveRequests"/>), with no change to the apps: Run's program, Profile's, each Debug tab's on this machine, and
/// each .NET service of a container run (through Passenger's tools in its container) or an AppHost's run (on this machine).
/// They are followed only while the window shows, from the moment it does or a program starts, and let go as it hides or
/// the program ends. A request opens at its route's handler (the folder's routes, <see cref="ProjectSession.Routes"/>), or
/// where its exception was thrown; a command's text opens in a read-only tab.</summary>
public partial class MainWindow
{
    private RequestsView? requestsView;
    private RequestLog? requestLog;
    private readonly Dictionary<string, (RequestTarget Target, LiveRequests Live)> followedRequests = new(StringComparer.Ordinal);
    private bool followingRequests;
    private bool followRequestsAgain;

    /// <summary>The program a pass is starting to follow, with what its start asks with, canceled once it is no longer due.</summary>
    private (RequestTarget Target, CancellationTokenSource Asked)? startingRequests;

    /// <summary>Whether an agent has asked for the requests: from then on they are followed as while the window shows, which a
    /// windowless IDE's never does.</summary>
    private bool requestsAsked;

    /// <summary>The debugged programs' starts waited for, each once.</summary>
    private readonly HashSet<Task<int>> waitedStarts = [];

    /// <summary>Whether someone looks at the requests: the window shows, or an agent asked for them.</summary>
    private bool RequestsLooked => requestsView is { IsShown: true } || requestsAsked;

    /// <summary>A program whose requests are followed: what it is known by, what the window calls it, its project when known,
    /// its process id where it runs, and where that is when not on this machine (a container's tools), with the container's
    /// name as the Containers window shows it (<paramref name="In"/>).</summary>
    private sealed record RequestTarget(string Key, string Name, string? Project, int Process, ProfilePlace? Place, string? In = null)
    {
        /// <summary>The dotnet watch that runs it, under Hot Reload: the process Run started, which serves no request itself.</summary>
        public int? Watch { get; init; }

        /// <summary>Where it answers, as its plan or its run says; null where neither does.</summary>
        public string? Address { get; init; }
    }

    /// <summary>How often the app is looked for that dotnet watch has yet to start, or to start again: nothing tells of its start.</summary>
    private static readonly TimeSpan LookForWatched = TimeSpan.FromMilliseconds(500);

    /// <summary>Whether a look for the app under dotnet watch is due already.</summary>
    private bool lookingForWatched;

    /// <summary>The program dotnet watch had yet to start as the last pass looked for it; null where none was missing.</summary>
    private string? unstartedByWatch;

    /// <summary>The Requests window's view, built as it is first shown or asked for; what it lists is <see cref="RequestLog"/>,
    /// kept while it is not.</summary>
    public RequestsView Requests => requestsView ?? (RequestsView)Dock[ToolWindowIds.Requests].Content;

    /// <summary>The live requests heard, and what the window says it follows.</summary>
    public RequestLog RequestLog => requestLog!;

    private void AddRequests()
    {
        requestLog = new RequestLog(RouteReached);
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Requests, ToolWindowTitles.Requests, IconKeys.Requests, MakeRequests, Docking.ToolAnchor.BottomRight)
        {
            Purpose = ToolWindowPurposes.Requests,
            Serves = ToolWindowServes.WebApps,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.Emptied(RequestLog.Clear),
            Action = AppActions.ShowRequests,
            Menus = [new MenuPlace("Tools", 0, 4)],
            Chosen = () => requestsView?.Chosen,
        });
        actions!.Add(new IdeAction(AppActions.RequestsCommandConsole, ActionTitles.RequestsCommandConsole, ActionGroups.Requests,
            _ => IdeErrors.Observe(CommandIntoConsoleAsync((RequestsView.CommandRow)requestsView!.Chosen!)))
        {
            WhyNot = _ => requestsView?.Chosen is not RequestsView.CommandRow chosen ? Refusals.NoRequestCommand
                : chosen.Command.Database is null || DatabaseKinds.OfConnection(chosen.Command.Database.Connection) is null ? Refusals.NoCommandDatabase
                : Mcp.AgentCall.Current is not null || AgentsOwn ? Refusals.AsksThePerson : null,
            Words = [Languages.Language.Sql.Name, "EF Core", "Database"],
        });
        Closed += (_, _) => IdeErrors.Observe(LetGoOfRequestsAsync());
    }

    /// <summary>The Requests window's view over the log, as it is first shown or asked for.</summary>
    private RequestsView MakeRequests()
    {
        RequestsView view = requestsView = new RequestsView(RequestLog);
        view.ShownChanged += (_, shown) =>
        {
            // The routes the requests reach are read while the window shows.
            if (shown)
            {
                WantRoutes();
            }
            IdeErrors.Observe(FollowRequestsAsync());
        };
        view.RequestOpened += (_, request) => IdeErrors.Observe(OpenRequestAsync(request));
        view.RouteRequested += (_, request) => OpenRouteOf(request);
        view.SendRequested += (_, request) => IdeErrors.Observe(SendAgainAsync(request));
        view.CopyRequested += (_, request) => IdeErrors.Observe(CopyAsync(request.Url));
        view.AddressOpened += (_, address) => BrowsePage(address);
        view.Links.Follow(() => session, () => null);
        view.LinkClicked += (_, link) => OpenLink(link);
        view.CommandOpened += (_, command) => OpenCommand(command);
        view.ActionRequested += (_, action) => Request(action);
        return view;
    }

    /// <summary>A session's runs, debugging and profiling began or ended: the programs followed follow them.</summary>
    private void BindRequests(ProjectSession next)
    {
        // Another folder: an agent asks again for its requests.
        requestsAsked = false;
        waitedStarts.Clear();
        buildRun.RunningChanged += (_, _) => WhileBound(next, () => IdeErrors.Observe(FollowRequestsAsync()));
        next.Debug.StateChanged += (_, _) => WhileBound(next, () => IdeErrors.Observe(FollowRequestsAsync()));
        next.ProfiledChanged += (_, _) => WhileBound(next, () => IdeErrors.Observe(FollowRequestsAsync()));
        IdeErrors.Observe(FollowRequestsAsync());
    }

    /// <summary>The programs whose requests are followed now: what the folder runs (<see cref="ProjectSession.Running"/>) on
    /// this machine, or in a container its run reaches; one program once.</summary>
    private async Task<IReadOnlyList<RequestTarget>> RequestTargetsAsync()
    {
        List<RequestTarget> targets = [];
        unstartedByWatch = null;
        foreach (RunningProgram program in session.Running)
        {
            if (program.Kind != RunningKind.Service)
            {
                if (program is { Kind: RunningKind.Run, Part: null, Process: int watch, Plan: { } plan } && buildRun.WatchesHotReload)
                {
                    if (await WatchedTargetAsync(program, watch, plan.ProgramName) is { } watched)
                    {
                        targets.Add(watched);
                    }
                    continue;
                }
                if (program.Process is int process)
                {
                    targets.Add(new RequestTarget(program.Kind == RunningKind.Debug ? $"debug:{program.Name}" : program.Kind != RunningKind.Run ? "profile"
                            : program.Part is null ? "run" : $"run:{program.Name}",
                        program.Name, program.Kind == RunningKind.Run ? program.Project : null, process, null) { Address = program.Plan is { } running ? AddressOf(running) : null });
                }
                else if (program.Starting is { } started && waitedStarts.Add(started))
                {
                    // Its program is followed once the debugger says it has started.
                    IdeErrors.Observe(started.ContinueWith(_ => UiThread.Post(() => IdeErrors.Observe(FollowRequestsAsync())), TaskScheduler.Default));
                }
                continue;
            }
            (ServiceRun services, IRunService service) = (program.Services!, program.Service!);
            // One followed already is kept as it is: finding it again in its container costs docker commands each pass.
            if (followedRequests.TryGetValue($"{services.Name}:{service.Name}", out (RequestTarget Target, LiveRequests Live) known))
            {
                targets.Add(known.Target);
                continue;
            }
            try
            {
                if (await services.ProgramAsync(service, Task.CompletedTask, CancellationToken.None) is { WhyNot: null } found)
                {
                    string? container = found.Recorded is { } recorded ? await Engine.NameOfAsync(recorded.Where) : null;
                    targets.Add(new RequestTarget($"{services.Name}:{service.Name}", program.Name, service.Project, found.Id, found.Recorded, container) { Address = await services.AddressAsync(service, CancellationToken.None) });
                }
            }
            catch (Exception error) when (error is ServiceUnreachedException || services.Refused(error))
            {
                // A service not yet started, or one its tools cannot reach, is followed once it can be.
            }
        }
        return [.. targets.DistinctBy(t => t.Place is null ? string.Create(CultureInfo.InvariantCulture, $"process {t.Process}") : t.Key)];
    }

    /// <summary>The app dotnet watch runs now, as it is followed already or as it is found under it; null while it has started
    /// none, or its last ended and is yet to start again, when it is looked for again a moment later.</summary>
    private async Task<RequestTarget?> WatchedTargetAsync(RunningProgram program, int watch, string app)
    {
        if (followedRequests.TryGetValue("run", out (RequestTarget Target, LiveRequests Live) known) && known.Target.Watch == watch && !known.Live.Ended.IsCompleted)
        {
            return known.Target;
        }
        if (await BackgroundWork.Run(() => DotnetProcesses.Under(watch, app)) is int process)
        {
            return new RequestTarget("run", program.Name, program.Project, process, null) { Watch = watch, Address = program.Plan is { } plan ? AddressOf(plan) : null };
        }
        unstartedByWatch = program.Name;
        IdeErrors.Observe(LookForWatchedAgainAsync());
        return null;
    }

    /// <summary>Another pass a moment from now, while someone looks: not held as background work, as a build that fails under dotnet
    /// watch leaves the app unstarted until it is mended.</summary>
    private async Task LookForWatchedAgainAsync()
    {
        if (lookingForWatched)
        {
            return;
        }
        lookingForWatched = true;
        await Task.Delay(LookForWatched);
        lookingForWatched = false;
        if (RequestsLooked && buildRun.WatchesHotReload)
        {
            await FollowRequestsAsync();
        }
    }

    /// <summary>Follows the programs due (none while the window is hidden), letting go of those no longer due, one pass at a
    /// time: a change during a pass makes another. A program whose runtime has yet to open its diagnostic port is asked
    /// again for a few seconds.</summary>
    private async Task FollowRequestsAsync()
    {
        UiThread.Check();
        if (followingRequests)
        {
            followRequestsAgain = true;
            if (startingRequests is { } starting && !MayBeDue(starting.Target))
            {
                startingRequests = null;
                starting.Asked.Cancel();
            }
            return;
        }
        followingRequests = true;
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            do
            {
                followRequestsAgain = false;
                IReadOnlyList<RequestTarget> due = RequestsLooked ? await RequestTargetsAsync() : [];
                foreach ((string key, (RequestTarget target, LiveRequests live)) in followedRequests.ToArray())
                {
                    if (!due.Contains(target))
                    {
                        followedRequests.Remove(key);
                        await live.DisposeAsync();
                    }
                }
                foreach (RequestTarget target in due.Where(t => !followedRequests.ContainsKey(t.Key)))
                {
                    await FollowAsync(target);
                }
                SayFollowed(unstartedByWatch is { } unstarted ? WindowWords.WaitingForWatch(unstarted) : due.Count == 0 ? null : Words.Verbatim(string.Empty));
            }
            while (followRequestsAgain);
        }
        finally
        {
            followingRequests = false;
        }
    }

    /// <summary>One program followed; a start that failed said at once, and asked again, saying so, only while its runtime has
    /// yet to open its port (<see cref="SessionStarts.AskAgain"/>). One no longer due as it starts asks nothing more.</summary>
    private async Task FollowAsync(RequestTarget target)
    {
        RequestLog log = RequestLog;
        long first = Stopwatch.GetTimestamp();
        using CancellationTokenSource asked = new();
        startingRequests = (target, asked);
        try
        {
            while (true)
            {
                try
                {
                    LiveRequests live = target.Place is { } place
                        ? await LiveRequests.AttachAsync(target.Process, place, told => log.Hear(told, target.Name, target.Project), asked.Token)
                        : await LiveRequests.AttachAsync(target.Process, told => log.Hear(told, target.Name, target.Project),
                            wait => RequestLog.Following = wait.Saying(target.Name, ProfilerWords.FollowingRequests), asked.Token);
                    followedRequests[target.Key] = (target, live);
                    IdeErrors.Observe(live.Ended.ContinueWith(_ => UiThread.Post(() =>
                    {
                        if (followedRequests.TryGetValue(target.Key, out (RequestTarget Target, LiveRequests Live) now) && now.Live == live)
                        {
                            followedRequests.Remove(target.Key);
                            SayFollowed(WindowWords.TargetEnded(target.Name));
                            if (target.Watch is not null)
                            {
                                // dotnet watch starts it again after an edit it can't apply.
                                IdeErrors.Observe(FollowRequestsAsync());
                            }
                        }
                    }), TaskScheduler.Default));
                    return;
                }
                catch (ProfilingException failed)
                {
                    // Tools in a container that answered have said why: asking again would only say it again.
                    if (target.Watch is not null && !DotnetProcesses.Runs(target.Process))
                    {
                        IdeErrors.Observe(LookForWatchedAgainAsync());
                    }
                    if (target.Place is not null || !SessionStarts.AskAgain(failed, Stopwatch.GetElapsedTime(first), HeldStart.PortLimit))
                    {
                        RequestLog.Following = RefusedException.Of(failed);
                        return;
                    }
                    RequestLog.Following = WindowWords.WaitingForDiagnosticPort(target.Name);
                    await Task.Delay(TimeSpan.FromMilliseconds(200), asked.Token);
                }
            }
        }
        catch (OperationCanceledException) when (asked.IsCancellationRequested)
        {
            // No longer due: the pass after this one says what is followed.
        }
        finally
        {
            if (startingRequests is { } starting && starting.Asked == asked)
            {
                startingRequests = null;
            }
        }
    }

    /// <summary>Whether a program whose start is under way may still be due: someone looks, and the folder still runs it
    /// (a service's process in its run is the pass's to find again).</summary>
    private bool MayBeDue(RequestTarget target) => RequestsLooked && session.Running.Any(program => program.Kind == RunningKind.Service
        ? $"{program.Services!.Name}:{program.Service!.Name}" == target.Key
        : program.Process == (target.Watch ?? target.Process));

    /// <summary>The requests heard, for an agent: the window shown first (which follows the running apps), the last ones
    /// as lines, each request's method, path, status, time, route and handler, then its commands, repeated and slow ones
    /// marked; what the window follows heads them.</summary>
    public async Task<string> RequestsForAgentAsync(int most, CancellationToken cancel)
    {
        UiThread.Check();
        requestsAsked = true;
        ShowToolWindow(ToolWindowIds.Requests);
        // The routes the requests reached, read now where the language server is ready, later as it is.
        WantRoutes();
        if (session.CSharp is { IsReady: true })
        {
            await RoutesAsync(cancel);
            RequestLog.Reroute();
        }
        // The programs due are followed before the answer, so a request sent after it is heard.
        while (followingRequests)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), cancel);
        }
        await FollowRequestsAsync();
        StringBuilder said = new(RequestLog.Following.English);
        if (RequestLog.Requests.Count == 0 && followedRequests.Count > 0)
        {
            said.Append("\nNo request has come yet: each the app serves from now on is listed");
        }
        foreach (LiveRequest request in RequestLog.Requests.TakeLast(Math.Max(1, most)))
        {
            said.Append('\n').Append(request.Method).Append(' ').Append(request.Path).Append(request.Query)
                .Append(request.Status is { } status ? $" {status.ToString(CultureInfo.InvariantCulture)}" : " (under way)")
                .Append(request.Milliseconds is { } ms ? $" {Numbers.Said(ms, 0)} ms" : string.Empty);
            if (request.Route is { } route)
            {
                said.Append(" -> ").Append(RouteRequests.Title(route)).Append(", ").Append(route.Handler)
                    .Append(route.HandlerPath is { } handler ? string.Create(CultureInfo.InvariantCulture, $" ({PathNames.Shown(handler, session.Folder)}:{(route.HandlerAt?.Line ?? route.At.Line) + 1})") : string.Empty);
            }
            if (request.HasRepeats)
            {
                said.Append(" N+1");
            }
            if (request.Error is { } error)
            {
                said.Append("\n  failed: ").Append(error.Split('\n')[0].Trim());
            }
            foreach (LiveCommand command in request.Commands)
            {
                said.Append("\n  ").Append(SqlConsole.Line(command.Text))
                    .Append($" ({Numbers.Said(command.Milliseconds, 1)} ms")
                    .Append(command.Rows is { } rows and >= 0 ? $", {Numbers.Said(rows)} rows changed" : command.Reads is { } reads ? $", {Numbers.Said(reads)} reads" : string.Empty)
                    .Append(command.Parameters is { Length: > 0 } parameters ? $", {parameters}" : string.Empty)
                    .Append(command.Repeated ? $", run {Numbers.Said(command.Runs)} times in this request" : string.Empty)
                    .Append(command.Slow ? ", slow" : string.Empty)
                    .Append(command.Error is { } failed ? $", failed: {failed}" : string.Empty).Append(')');
            }
        }
        return said.ToString();
    }

    /// <summary>What the window says it follows; with none, why (<paramref name="none"/>, else that nothing runs).</summary>
    private void SayFollowed(Words? none)
    {
        RequestLog.Addresses = followedRequests.Count == 0 ? null : [.. followedRequests.Values.Select(f => BrowserLaunch.Address(f.Target.Address)).OfType<Uri>().Distinct()];
        if (followedRequests.Count > 0)
        {
            RequestLog.Following = WindowWords.FollowingTargets(Plural.Listed([.. followedRequests.Values.Select(f => f.Target.Place is { } place
                ? WindowWords.TargetInProcess(f.Target.Name, f.Target.In ?? place.Where, Pid(f.Target.Process)) : WindowWords.TargetProcess(f.Target.Name, Pid(f.Target.Process)))]));
        }
        else if (none is { IsEmpty: false })
        {
            RequestLog.Following = none;
        }
        else if (none is null)
        {
            RequestLog.Following = RequestsLooked ? WindowWords.NothingRunsForRequests : Words.Verbatim(string.Empty);
        }

        static string Pid(int process) => process.ToString(CultureInfo.InvariantCulture);
    }

    private async Task LetGoOfRequestsAsync()
    {
        if (startingRequests is { } starting)
        {
            startingRequests = null;
            starting.Asked.Cancel();
        }
        foreach ((RequestTarget _, LiveRequests live) in followedRequests.Values.ToArray())
        {
            await live.DisposeAsync();
        }
        followedRequests.Clear();
    }

    /// <summary>The folder's route a request's method and path reach, as ASP.NET Core's matcher would: of the program's own
    /// project when known, the first whose template fits, a literal one before one with parameters.</summary>
    private WebRoute? RouteReached(string method, string path, string? project)
    {
        IReadOnlyList<WebRoute> routes = session.Routes.All;
        WebRoute? reached = null;
        int fewest = int.MaxValue;
        for (int i = 0; i < routes.Count; i++)
        {
            WebRoute route = routes[i];
            if (route.Kind == RouteKinds.Grpc || (project is not null && !PathNames.Same(route.Project, project)) || !RouteRequests.Takes(route, method))
            {
                continue;
            }
            RouteTemplate template = RouteTemplate.Of(route.Template);
            if (template.Braces < fewest && template.Fits(path))
            {
                reached = route;
                fewest = template.Braces;
            }
        }
        return reached;
    }

    /// <summary>A request opened: where the exception that ended it was thrown in the folder's code, else its route's handler.</summary>
    private async Task OpenRequestAsync(LiveRequest request)
    {
        ProjectSession asked = session;
        (string Path, int Line)? at = request.Error is { } error ? await ThrownAtAsync(error) : null;
        if (session != asked)
        {
            return;
        }
        if (at is { } thrown)
        {
            NavigateTo(thrown.Path, new TextPosition(thrown.Line - 1, 0));
            return;
        }
        OpenRouteOf(request);
    }

    /// <summary>A request's route's handler opened, or that it reached none.</summary>
    private void OpenRouteOf(LiveRequest request)
    {
        if (request.Route is { } route)
        {
            NavigateTo(route.HandlerPath ?? route.Path, route.HandlerAt is { } handler ? new Lsp.LspPosition(handler.Line, handler.Character) : new Lsp.LspPosition(route.At.Line, route.At.Character));
            return;
        }
        status.Text = WindowWords.ReachedNoRoute(request.Method, request.Path);
    }

    /// <summary>A request sent again where the first went, by its route's request (its headers, and its body, which nothing heard
    /// tells): opened first where it carries a body or a secret that was masked as it was heard.</summary>
    private async Task SendAgainAsync(LiveRequest heard)
    {
        if (heard.Route is not { } route || await RequestOfAsync(route) is not { } found)
        {
            return;
        }
        EndpointRequest request = found.Draft.Request with { Line = -1, Name = string.Empty, Method = heard.Method, Url = heard.Url, File = PathNames.Canonical(RouteRequests.FileFor(route.Project)) };
        RequestDraft draft = RequestDraft.Of(request);
        if (request.Body.Length > 0 || heard.Url.Contains(ContainerSecrets.Masked, StringComparison.Ordinal))
        {
            OpenRoute(route, draft, found.File);
            return;
        }
        await SendToAsync(route, draft, found.File, null);
    }

    /// <summary>The first frame of an exception's stack in a file of the open folder, the disk asked off the window's thread.</summary>
    private async Task<(string Path, int Line)?> ThrownAtAsync(string error)
    {
        if (session.Folder is not { } folder)
        {
            return null;
        }
        foreach (Match frame in StackFrame().Matches(error))
        {
            if (int.TryParse(frame.Groups["line"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int line) && line > 0
                && await FoundPaths.FileAsync(frame.Groups["path"].Value.Trim()) is { } path && PathNames.IsUnder(path, folder))
            {
                return (path, line);
            }
        }
        return null;
    }

    [GeneratedRegex(@" in (?<path>.+?):line (?<line>\d+)")]
    private static partial Regex StackFrame();

    /// <summary>A command's text in a read-only tab, from a copy under the state's cache, its parameters, masked, as a comment
    /// over it.</summary>
    private void OpenCommand(LiveCommand command) =>
        OpenSql($"command-{(command.Id.Length > 0 ? command.Id : Guid.NewGuid().ToString("N"))}",
            command.Parameters is { Length: > 0 } parameters ? $"-- {parameters}\n{command.Text}" : command.Text, WindowWords.TheCommand);

    /// <summary>A command's text, its parameters as a comment over it, in a query console of DB Deck's connection
    /// to the database it ran on: the one reaching it, else a SQLite file's own, listed beside those found. Its work is held
    /// from its first moment, through finding the connections, and tells what it came to.</summary>
    private async Task CommandIntoConsoleAsync(RequestsView.CommandRow chosen)
    {
        if (chosen.Command.Database is not { } told || DatabaseKinds.OfConnection(told.Connection) is not { } kind)
        {
            Refuse(Refusals.NoCommandDatabase);
            return;
        }
        string named = told.Name.Length > 0 ? told.Name : told.Source;
        if (actions!.Work.Begin(AppActions.RequestsCommandConsole, WindowWords.OpeningCommandConsole(named), stoppable: false) is not { } work)
        {
            return;
        }
        using (work)
        {
            ProjectSession asked = session;
            string? folder = chosen.Request.Project is { } project ? Path.GetDirectoryName(project) : null;
            string place = kind.Engine.IsFile ? await BackgroundWork.Run(() => FoundPaths.Canonical(told.Source)) : told.Source;
            if (session != asked)
            {
                work.Tell(false, Refusals.SolutionClosed);
                return;
            }
            ShowToolWindow(ToolWindowIds.Database);
            await DatabasesFoundAsync();
            DatabaseSource? reaching = Database.Reaching(kind, place, told.Name, folder);
            if (reaching is null && kind.Engine.IsFile
                && DatabaseDiscovery.Source(Path.GetFileNameWithoutExtension(place), DatabaseWords.UsedByRequests(chosen.Request.From), $"Data Source={place}", folder ?? Path.GetDirectoryName(place)!,
                    kind.Engine.DriverPackage is { } package ? [package] : []) is { } file)
            {
                reaching = (await ShowDatabaseOfAsync(file, lasting: true)).Used;
            }
            if ((reaching is null ? Refusals.NoConnectionReaching(told.Name, told.Source) : WhyNotOpened(reaching)) is { } why)
            {
                Refuse(why);
                work.Tell(false, why);
                return;
            }
            LiveCommand command = chosen.Command;
            await IntoConsoleAsync(reaching!, told.Name.Length > 0 ? told.Name : reaching!.Database,
                (command.Parameters is { Length: > 0 } parameters ? $"-- {parameters}\n" : string.Empty) + SqlConsole.Ended(command.Text));
            work.Tell(true, WindowWords.OpenedCommandConsole(named));
        }
    }

    /// <summary>An EF Core query's SQL the debugger read (#420) in a read-only tab, as a command's opens: one copy for each
    /// text, so the same SQL opened again shows the tab it has.</summary>
    private void OpenQuerySql(string sql) =>
        OpenSql($"query-{FileNames.Hash(sql, 16)}", sql, WindowWords.TheQuerySql);

    /// <summary>SQL opened whole in a read-only tab, from a copy under the state's cache (<see cref="RequestLog.IsCommandCopy"/>).</summary>
    private void OpenSql(string name, string text, Words what) =>
        IdeErrors.Observe(OpenSqlCopyAsync(Path.Combine(State.StateStore.CacheIn(StateFolder, RequestLog.CommandCopies), $"{name}.sql"), text, what));
}
