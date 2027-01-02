using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Containers;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Endpoints;

/// <summary>What the Endpoints window works with: the window's actions' work (a test is one), the open folder's answers
/// to what its requests may take from the person's computer, the session's named requests' last exchanges, the environment
/// its requests go with, the status bar, its rows' menus' items of the window's actions (greyed with why), and the OpenAPI documents its answers are held
/// to.</summary>
public sealed record EndpointsParts(ActionWork Work, Func<EndpointGrants> Grants, Func<SentRequests> Sent, Func<EndpointEnvironment> Environment, StatusSay Say, Func<string, MenuItem> Item)
{
    /// <summary>The OpenAPI document of the app a request went to, where the folder runs it and it describes itself; null for
    /// any other.</summary>
    public Func<Uri, CancellationToken, Task<OpenApiDocument?>>? DocumentOf { get; init; }

    /// <summary>The OpenAPI document the app at an address last gave the folder, no app asked; null for none.</summary>
    public Func<Uri, OpenApiDocument?>? KnownDocument { get; init; }
}

/// <summary>A request as it is to be sent: as written, or as changed in the Interactive Test dialog.</summary>
public sealed record EndpointDraft(string Method, string Url, IReadOnlyList<KeyValuePair<string, string>> Headers, string Body);

/// <summary>What became of a send: answered, refused for what the request is (a variable with no value), or never sent
/// (not allowed, stopped, or another under way).</summary>
public enum EndpointSent
{
    Answered,
    Refused,
    Withheld,
}

/// <summary>The Endpoints window: the routes the web projects' code declares, then every request of the open folder's .http
/// and .rest files, under its file, each with its method and what its last send came to; Test sends one as written, a
/// route's as made up for it, and Edit and Send opens it in a dialog to change first. A file's and a project's rows close
/// and open under it, as a tree's (<see cref="TreeKeys"/>), closed for as long as the folder is open and opened by a filter
/// for what it finds. The answer of the last test shows under the list. The environment chosen gives the requests' <c>{{variables}}</c> their values.</summary>
public sealed class EndpointsView : DockPanel
{
    /// <summary>A heading the rows under it close and open with.</summary>
    public abstract record HeadingRow(string Path, string Name);

    /// <summary>A file's heading in the list.</summary>
    public sealed record FileRow(string Path, string Name) : HeadingRow(Path, Name);

    /// <summary>A web project's heading over the routes its code declares.</summary>
    public sealed record ProjectRow(string Path, string Name) : HeadingRow(Path, Name);

    /// <summary>How a row stands in the tree: a heading open or closed, or a request or a route under one.</summary>
    private sealed record Standing(int Depth, bool Expands, bool IsExpanded) : ITreeRow;

    private static readonly Standing Opened = new(0, Expands: true, IsExpanded: true);
    private static readonly Standing Shut = new(0, Expands: true, IsExpanded: false);
    private static readonly Standing Under = new(1, Expands: false, IsExpanded: false);

    private readonly TreeList list;

    /// <summary>The headings closed, by the path of their file or project.</summary>
    private readonly HashSet<string> closed = new(PathNames.Comparer);
    private readonly FilterOpenings<HeadingRow, string> openings;
    private event Action? HeadingsTurned;
    private readonly TextBox filter = SearchBox.Finding(EndpointWords.FilterEndpoints);
    private readonly EmptyState placeholder;
    private readonly ComboBox environments;
    private readonly EndpointsParts parts;
    private readonly Dictionary<(string File, string Request), bool> outcomes = [];
    private event Action? OutcomesChanged;
    private IReadOnlyList<HttpFile> files = [];
    private IReadOnlyList<WebRoute> routes = [];
    private readonly AvaloniaList<object> visible = [];
    private List<object> allRows = [];

    /// <summary>The rows the filter leaves, those under closed headings among them.</summary>
    private List<object> listed = [];

    /// <summary>The filter's words the rows were last listed by.</summary>
    private string? filteredBy;
    private string[]? searchText;

    /// <summary>The projects whose routes are of several kinds, each of whose rows says which.</summary>
    private HashSet<string> mixed = new(PathNames.Comparer);
    private string? root;
    private int reads;

    /// <summary>Whether the environments are being listed, so what is chosen then is no choice of the person's.</summary>
    private bool listing;
    private bool shown;
    private bool stale;
    private CancellationTokenSource? sending;

    /// <summary>The last read of the folder's files, whose environments a send waits for.</summary>
    private Task reading = Task.CompletedTask;

    public EndpointsView(EndpointsParts parts)
    {
        this.parts = parts;
        Response = new ResponseView(EndpointWords.TestToSee, Links);
        Response.LinkClicked += (_, link) => LinkClicked?.Invoke(this, link);
        openings = new FilterOpenings<HeadingRow, string>(heading => heading.Path, IsOpen, (heading, open) => _ = open ? closed.Remove(heading.Path) : closed.Add(heading.Path), comeOpen: true);
        list = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = visible,
        };
        ReusedRows.Use(list, Row);
        TypedText.Hear(filter, ApplyFilter);
        ListFilter.Over(filter, list, () => list.Items.FirstOrDefault(row => row is WebRoute or EndpointRequest));
        // Only Enter on the list sends a request. Accepting a search result opens its source.
        TreeKeys.Attach<object>(list, StandingOf, Toggle, _ => GoToChosen(), new ListActs
        {
            Enter = SendChosen,
            FilterEnter = () => GoToChosen(),
        });
        ListMenus.Attach(list, () => list.SelectedItem is WebRoute route ?
        [
            .. RouteRequests.Sendable(route) ? (IEnumerable<MenuItem>)
            [
                ListMenus.Open(SendWords(route), () => RouteSendRequested?.Invoke(this, route)),
                ListMenus.Item(EndpointWords.InteractiveTest, () => RouteEditRequested?.Invoke(this, route)),
                SaveItem(route),
            ] : [],
            ListMenus.Source(() => RouteGoToRequested?.Invoke(this, route)),
            new Separator(),
            parts.Item(AppActions.GenerateOpenApiRequests),
            parts.Item(AppActions.NameOpenApiDocument),
        ] : list.SelectedItem is ProjectRow ? [parts.Item(AppActions.GenerateOpenApiRequests), parts.Item(AppActions.NameOpenApiDocument)]
        : list.SelectedItem is not EndpointRequest chosen ? [] :
        [
            ListMenus.Open(EndpointWords.Test, () => IdeErrors.Observe(TestAsync(chosen))),
            ListMenus.Item(EndpointWords.InteractiveTest, () => InteractiveRequested?.Invoke(this, chosen)),
            ListMenus.Source(() => GoToChosen()),
        ]);
        placeholder = new EmptyState();

        environments = new ToolDropDown(EndpointWords.NoEnvironmentChosen) { VerticalAlignment = VerticalAlignment.Center };
        environments.SelectionChanged += (_, _) =>
        {
            if (!listing && environments.SelectedIndex >= 0)
            {
                parts.Environment().Choose(Environment ?? string.Empty);
            }
        };
        environments[ShownWords.TipProperty] = EndpointWords.EnvironmentTip(HttpVariables.PublicFile);
        Button refresh = ToolButtons.Of(AppActions.EndpointsRefresh, IconKeys.Rerun, ActionTitles.EndpointsRefresh, action => ActionRequested?.Invoke(this, action));
        Children.Add(ToolBars.Top(ToolBars.Flow(
            Gaps.Tight,
            ToolDropDown.Labelled(EndpointWords.Environment, environments),
            refresh)));
        Children.Add(ToolBars.Filter(filter));

        Grid panes = new() { RowDefinitions = new RowDefinitions("*,1,*") };
        Panel top = new() { Children = { list, placeholder } };
        panes.Children.Add(top);
        HairlineDivider divider = new(GridResizeDirection.Rows) { [Grid.RowProperty] = 1 };
        panes.Children.Add(divider);
        Response[Grid.RowProperty] = 2;
        panes.Children.Add(Response);
        Children.Add(panes);
        Refresh();
    }

    /// <summary>What finds the files an answer's exception names, here and in a request's window.</summary>
    public ConsoleLinks Links { get; } = new();

    /// <summary>A place in an answer's exception clicked, to be opened as a console's link is.</summary>
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>Opens a link from a request's window, as one of its own.</summary>
    internal void Follow(LinkTarget link) => LinkClicked?.Invoke(this, link);

    /// <summary>The last test's answer.</summary>
    public ResponseView Response { get; }

    /// <summary>A request to open in the editor at its request line.</summary>
    public event EventHandler<EndpointRequest>? GoToRequested;

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>A route whose request is to be sent, from its row.</summary>
    public event EventHandler<WebRoute>? RouteSendRequested;

    /// <summary>A route whose request is to be opened to change before it is sent.</summary>
    public event EventHandler<WebRoute>? RouteEditRequested;

    /// <summary>A route whose request is to be written in its project's .http file.</summary>
    public event EventHandler<WebRoute>? RouteSaveRequested;

    /// <summary>A route to open in the editor where its code declares it.</summary>
    public event EventHandler<WebRoute>? RouteGoToRequested;

    /// <summary>The web projects' routes listed, as their code declares them.</summary>
    public IReadOnlyList<WebRoute> Routes => routes;

    /// <summary>Whether the folder's files are still to be read for requests, or being read.</summary>
    private bool looking;

    /// <summary>Whether the web projects' code is still to be read for routes, asked as the list has none to show.</summary>
    public Func<bool>? LooksForRoutes { get; set; }

    /// <summary>Lists the web projects' routes, over the .http files' requests.</summary>
    public void ShowRoutes(IReadOnlyList<WebRoute> found)
    {
        UiThread.Check();
        routes = found;
        Refresh();
    }

    /// <summary>A request to open in the Edit and Send dialog.</summary>
    public event EventHandler<EndpointRequest>? InteractiveRequested;

    /// <summary>The requests listed, in the files' order.</summary>
    public IReadOnlyList<EndpointRequest> Requests => [.. files.SelectMany(f => f.Requests)];

    /// <summary>The environment chosen, null with none: the list's first choice is none.</summary>
    public string? Environment => environments.SelectedIndex > 0 ? environments.SelectedItem as string : null;

    /// <summary>Whether a request's last test passed, failed (false) or has not run (null).</summary>
    public bool? Outcome(EndpointRequest request) => outcomes.TryGetValue(OutcomeKey(request), out bool passed) ? passed : null;

    /// <summary>Whether a route's last send passed, failed (false) or has not run (null).</summary>
    public bool? Outcome(WebRoute route) => outcomes.TryGetValue(OutcomeKey(route), out bool passed) ? passed : null;

    /// <summary>Chooses an environment by name, as the person would.</summary>
    public void ChooseEnvironment(string name) => environments.SelectedItem = name;

    /// <summary>Reads the folder's .http and .rest files again off the UI thread, or as the window is next shown while it
    /// is hidden, so a folder opened with it closed is walked once, by its file index alone; another folder's list goes
    /// at once.</summary>
    public void Reload(string? folder)
    {
        UiThread.Check();
        if (folder != root)
        {
            TypedText.Set(filter, string.Empty);
            openings.Forget();
            closed.Clear();
            files = [];
            outcomes.Clear();
            Response.Clear();
            Refresh();
        }
        root = folder;
        looking = folder is not null;
        int read = ++reads;
        stale = folder is not null && !shown;
        if (folder is null || !shown)
        {
            return;
        }
        reading = ReadAsync(folder, read);
        IdeErrors.Observe(reading);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        shown = true;
        if (stale)
        {
            Reload(root);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        shown = false;
    }

    private async Task ReadAsync(string folder, int read)
    {
        (List<HttpFile> found, List<string> names) = await BackgroundWork.Run(() =>
        {
            List<string> paths = [.. Workspace.FileIndex.Walk(folder).Select(p => Path.Combine(folder, p))];
            List<HttpFile> read = [.. paths.Where(HttpFile.Is).Order(StringComparer.OrdinalIgnoreCase).Select(TryRead).OfType<HttpFile>()];
            List<string> envFiles = [.. paths.Where(HttpVariables.IsEnvFile)];
            return (read, HttpVariables.Environments(envFiles).ToList());
        });
        if (read != reads)
        {
            return;
        }
        looking = false;
        files = found;
        EndpointEnvironment goesWith = parts.Environment();
        if (names.Count > 0)
        {
            goesWith.Offer(names[0]);
        }
        listing = true;
        environments.ItemsSource = (object[])[.. DropDown.Choices([EndpointWords.NoEnvironment]), .. names];
        // One no file names now is no place in the list: nothing is chosen until it is back.
        environments.SelectedIndex = goesWith.Name is not { Length: > 0 } name ? 0 : names.IndexOf(name) is >= 0 and int at ? at + 1 : -1;
        listing = false;
        Refresh();
    }

    private static HttpFile? TryRead(string path)
    {
        try
        {
            return HttpFile.Read(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Refresh()
    {
        mixed = [.. routes.GroupBy(r => r.Project, PathNames.Comparer).Where(g => g.DistinctBy(r => r.Kind).Skip(1).Any()).Select(g => g.Key)];
        // The routes first: a request saved in a file comes under them, so no route moves.
        List<object> rows = [];
        foreach (IGrouping<string, WebRoute> project in routes
            .GroupBy(r => r.Project, PathNames.Comparer)
            .OrderBy(g => Path.GetFileNameWithoutExtension(g.Key), Collation.Shown))
        {
            rows.Add(new ProjectRow(project.Key, Path.GetFileNameWithoutExtension(project.Key)));
            rows.AddRange(project);
        }
        foreach (HttpFile file in files.Where(f => f.Requests.Count > 0))
        {
            rows.Add(new FileRow(file.Path, Core.PathNames.Shown(file.Path, root)));
            rows.AddRange(file.Requests);
        }
        allRows = rows;
        searchText = null;
        ApplyFilter();
    }

    private ITreeRow StandingOf(object row) => row is not HeadingRow heading ? Under : IsOpen(heading) ? Opened : Shut;

    private bool IsOpen(HeadingRow heading) => !closed.Contains(heading.Path);

    /// <summary>Closes an open heading or opens a closed one, as its chevron does; the heading is chosen where the row chosen
    /// goes with those under it.</summary>
    private void Toggle(object row)
    {
        if (row is not HeadingRow heading)
        {
            return;
        }
        int at = visible.IndexOf(heading);
        if (!closed.Remove(heading.Path))
        {
            closed.Add(heading.Path);
            bool keys = list.IsKeyboardFocusWithin;
            int count = visible.Skip(at + 1).TakeWhile(r => r is not HeadingRow).Count();
            bool goes = list.SelectedIndex > at && list.SelectedIndex <= at + count;
            visible.RemoveRange(at + 1, count);
            if (goes)
            {
                list.SelectedItem = heading;
                if (keys)
                {
                    ListKeys.Hold(list);
                }
            }
        }
        else
        {
            visible.InsertRange(at + 1, listed.Skip(listed.IndexOf(heading) + 1).TakeWhile(r => r is not HeadingRow));
        }
        HeadingsTurned?.Invoke();
    }

    /// <summary>Every file's and project's rows shown.</summary>
    public void ExpandAll() => list.ExpandAll();

    /// <summary>The headings alone.</summary>
    public void CollapseAll() => list.CollapseAll();

    /// <summary>The rows shown of those the filter leaves: none under a closed heading.</summary>
    private List<object> Shown()
    {
        if (closed.Count == 0)
        {
            return listed;
        }
        List<object> rows = [];
        bool open = true;
        foreach (object row in listed)
        {
            open = row is HeadingRow heading ? IsOpen(heading) : open;
            if (open || row is HeadingRow)
            {
                rows.Add(row);
            }
        }
        return rows;
    }

    private void ApplyFilter()
    {
        object? selected = list.SelectedItem;
        string[] words = [.. TypedWords.Of(filter.Text).Words];
        // Other words typed look for a match, which the keys then go to: no heading stays chosen over it.
        bool stays = words.Length == 0 || filter.Text == filteredBy;
        filteredBy = filter.Text;
        listed = words.Length == 0 ? allRows : Matching(words);
        if (words.Length > 0)
        {
            openings.Filter(allRows.OfType<HeadingRow>(), listed.OfType<HeadingRow>());
        }
        else
        {
            openings.Clear(allRows.OfType<HeadingRow>());
        }
        List<object> rows = Shown();
        // Keep the containers of rows that have not moved. Another letter often leaves every match in place.
        int first = 0;
        int common = Math.Min(visible.Count, rows.Count);
        while (first < common && (ReferenceEquals(visible[first], rows[first])
            || visible[first] is HeadingRow && visible[first].Equals(rows[first])))
        {
            first++;
        }
        if (first < visible.Count)
        {
            visible.RemoveRange(first, visible.Count - first);
        }
        if (first < rows.Count)
        {
            visible.AddRange(first == 0 ? rows : rows.GetRange(first, rows.Count - first));
        }
        list.SelectedItem = selected is EndpointRequest was ? rows.OfType<EndpointRequest>().FirstOrDefault(r => r.File == was.File && r.Line == was.Line)
            : selected is WebRoute chosen ? rows.OfType<WebRoute>().FirstOrDefault(r => r.Project == chosen.Project
                && r.Template == chosen.Template && r.Query == chosen.Query && r.Handler == chosen.Handler
                && r.Kind == chosen.Kind && r.Methods.SequenceEqual(chosen.Methods))
            : selected is HeadingRow heading && stays ? rows.OfType<HeadingRow>().FirstOrDefault(heading.Equals)
            : null;
        placeholder.SayNone(EndpointWords.NoRequests, allRows.Count > 0 ? SharedWords.NothingMatches : null, looking || LooksForRoutes?.Invoke() == true ? EndpointWords.LookingForRequests : null);
        placeholder.IsVisible = rows.Count == 0;
        HeadingsTurned?.Invoke();
    }

    /// <summary>Filter the already grouped rows. A heading appears with its first match, never on its own.</summary>
    private List<object> Matching(string[] words)
    {
        // A verb before an explicit path selects the method. In plain words it can also name part of a path.
        string? verb = words.Length > 1
            ? HttpFile.Methods.FirstOrDefault(m => m.Equals(words[0], StringComparison.OrdinalIgnoreCase))
            : null;
        bool pathWord = verb is not null && !words.Any(w => w.StartsWith('/'));
        ReadOnlySpan<string> terms = words.AsSpan(verb is null ? 0 : 1);
        searchText ??= SearchText();
        List<object> matches = [];
        object? heading = null;
        for (int i = 0; i < allRows.Count; i++)
        {
            object row = allRows[i];
            switch (row)
            {
                case HeadingRow:
                    heading = row;
                    continue;
                case EndpointRequest request when verb is not null && request.Method != verb
                    && !(pathWord && request.Url.Contains(verb, StringComparison.OrdinalIgnoreCase)):
                case WebRoute route when verb is not null && (route.Kind == RouteKinds.SignalR || !RouteRequests.Takes(route, verb))
                    && !(pathWord && route.Template.Contains(verb, StringComparison.OrdinalIgnoreCase)):
                    continue;
            }

            if (!Fits(searchText[i], terms))
            {
                continue;
            }
            if (heading is not null)
            {
                matches.Add(heading);
                heading = null;
            }
            matches.Add(row);
        }
        return matches;
    }

    // Build the searchable text once, and only if a search is made.
    private string[] SearchText()
    {
        string group = string.Empty;
        string[] text = new string[allRows.Count];
        for (int i = 0; i < allRows.Count; i++)
        {
            text[i] = allRows[i] switch
            {
                FileRow file => group = file.Name,
                ProjectRow project => group = project.Name,
                EndpointRequest request => $"{group} {request.Method} {request.Url} {request.Name}",
                WebRoute route => $"{group} {RouteRequests.Title(route)} {route.Handler} {route.Kind} "
                    + $"{Path.GetFileName(route.Path)} {Path.GetFileNameWithoutExtension(route.DeclaringProject)}",
                _ => string.Empty,
            };
        }
        return text;
    }

    private static bool Fits(string text, ReadOnlySpan<string> terms)
    {
        foreach (string term in terms)
        {
            if (!TypedWords.Holds(text, term))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Test: the request sent as written, on a client of its own, its answer held to its criteria (an answer
    /// below 400 when it has none); to <paramref name="address"/> in place of the host it names when given (the running
    /// app's), its variables from <paramref name="file"/> as given (one just written) rather than as the list last read it;
    /// <paramref name="route"/>'s when given, whose row says what it came to.</summary>
    public async Task<EndpointSent> TestAsync(EndpointRequest request, string? address = null, HttpFile? file = null, WebRoute? route = null)
    {
        UiThread.Check();
        Choose(request, route);
        IReadOnlyList<Expectation> criteria = request.Expectations.Count > 0 ? request.Expectations : [Expectation.Answered];
        // Sent to the address given (the running app's), whatever host the file names.
        EndpointDraft draft = new(request.Method, address is null ? request.Url : RouteRequests.WithHost(request.Url, address), request.Headers, request.Body);
        EndpointSent sent = await SendAsync(request, draft, new SendOptions(), criteria, Response, TopLevel.GetTopLevel(this) as Window, file,
            () => TestAsync(request, address, file, route));
        Took(request, sent, Response, route);
        return sent;
    }

    /// <summary>Chooses what a send was asked of, its heading opened where it is closed: the route's row, else the request's,
    /// where the filter leaves it.</summary>
    private void Choose(EndpointRequest request, WebRoute? route)
    {
        int at = route is not null ? listed.FindIndex(r => r is WebRoute each && OutcomeKey(each) == OutcomeKey(route))
            : listed.FindIndex(r => r is EndpointRequest each && each.File == request.File && each.Line == request.Line);
        if (at >= 0 && listed.FindLastIndex(at, r => r is HeadingRow) is >= 0 and int over && !IsOpen((HeadingRow)listed[over]))
        {
            Toggle(listed[over]);
        }
        list.SelectedItem = at >= 0 ? listed[at] : null;
    }

    /// <summary>What a request's send came to, on its row and on its route's; one sent from its dialog has its answer
    /// (<paramref name="answer"/>) here too, its row chosen, where the person looks for it once the dialog has closed.</summary>
    internal void Took(EndpointRequest request, EndpointSent sent, ResponseView answer, WebRoute? route = null)
    {
        if (sent == EndpointSent.Withheld)
        {
            return;
        }
        if (answer != Response)
        {
            Choose(request, route);
            Response.ShowAs(answer);
        }
        bool passed = sent == EndpointSent.Answered && answer.Passed;
        if (route is not null)
        {
            outcomes[OutcomeKey(route)] = passed;
        }
        outcomes[OutcomeKey(request)] = passed;
        OutcomesChanged?.Invoke();
    }

    /// <summary>A request's method or URL changed in its file: its last outcome goes with it.</summary>
    internal void Renamed(EndpointRequest was, RequestChange change)
    {
        if (outcomes.Remove(OutcomeKey(was), out bool passed))
        {
            outcomes[OutcomeKey(was with { Method = change.Method ?? was.Method, Url = change.Url ?? was.Url })] = passed;
        }
    }

    /// <summary>Sends a request as Test does, from this window or the Interactive Test dialog: as the window's one test under
    /// way (the status bar says its stage, Stop ends it), its env files read off the UI thread, the person asked first when it
    /// takes something from their computer to a host the folder has not allowed, its body's file read only once it may go.
    /// What became of it shows in <paramref name="shown"/>; a named request's answer is kept for request variables, and one
    /// whose request was never sent offers to send that one, then this one again by <paramref name="again"/>.</summary>
    internal async Task<EndpointSent> SendAsync(EndpointRequest request, EndpointDraft draft, SendOptions options,
        IReadOnlyList<Expectation> criteria, ResponseView shown, Window? owner, HttpFile? written = null, Func<Task>? again = null)
    {
        UiThread.Check();
        if (parts.Work.Begin(AppActions.TestEndpoint, EndpointWords.Testing(draft.Method, request.Title)) is not { } testing)
        {
            parts.Say(parts.Work.Busy(AppActions.TestEndpoint));
            return EndpointSent.Withheld;
        }
        using Working held = testing;
        using CancellationTokenSource mine = CancellationTokenSource.CreateLinkedTokenSource(testing.Stopping);
        sending = mine;
        try
        {
            if (stale && root is { } due)
            {
                // Sent before the window was shown (from an .http file's icon): the read it put off chooses the environment.
                stale = false;
                reading = ReadAsync(due, ++reads);
                IdeErrors.Observe(reading);
            }
            if (!reading.IsCompleted)
            {
                testing.Say(EndpointWords.ReadingEnvironments);
                await reading;
            }
            HttpFile file = written ?? FileOf(request);
            string? environment = Environment;
            string? folder = root;
            SentRequests kept = parts.Sent();
            FileRequests requests = new([.. file.Requests.Select(r => r.Name).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)], kept.Of(request.File));
            (EndpointCall? call, Words? problem, string? first) = await BackgroundWork.Run(() =>
                HttpVariables.WhyUnread(file, folder, requests, [draft.Url, draft.Body, .. draft.Headers.SelectMany(h => (string[])[h.Key, h.Value])]) is { } unread ? (null, unread, null)
                    : EndpointClient.Prepare(request, draft.Method, draft.Url, draft.Headers, draft.Body, HttpVariables.For(file, environment, folder), folder, requests));
            mine.Token.ThrowIfCancellationRequested();
            if (call is null)
            {
                shown.Refused(problem!);
                if (first is not null && file.Requests.FirstOrDefault(r => r.Name == first) is { } earlier)
                {
                    shown.Offer(EndpointWords.ValueFromAnswer(Words.Code(earlier.Name)), EndpointWords.SendFirst(Words.Code(earlier.Name)),
                        () => IdeErrors.Observe(SendFirstAsync(earlier, file, again)));
                }
                Told(false, problem!);
                return EndpointSent.Refused;
            }
            foreach (string secret in SentRequests.Secrets(call))
            {
                ContainerSecrets.Mark(secret);
            }
            // The URL as words say it, a secret in it masked: one a request variable took among them.
            string url = ContainerSecrets.InSaid(call.Url);
            EndpointGrants grants = parts.Grants();
            if (grants.Unallowed(call).Count > 0)
            {
                if (owner is null)
                {
                    Refuse(EndpointWords.NothingCouldAsk(call.Host));
                    return EndpointSent.Withheld;
                }
                testing.Say(EndpointWords.WaitingForAnswer(request.Title, call.Host));
                EndpointQuestionDialog question = new(request.Title, call.Host, call.Reads);
                Question = question;
                bool allowed;
                try
                {
                    allowed = await question.ShowDialog<bool>(owner);
                }
                finally
                {
                    Question = null;
                }
                mine.Token.ThrowIfCancellationRequested();
                if (!allowed)
                {
                    Refuse(EndpointWords.NotAllowed(call.Host));
                    return EndpointSent.Withheld;
                }
                grants.Allow(call, question.Always.IsChecked == true);
            }
            testing.Say(EndpointWords.Sending(call.Method, url));
            shown.Sending(EndpointWords.Sending(call.Method, url));
            EndpointResponse response = await BackgroundWork.Run(() => EndpointClient.SendAsync(call, options, mine.Token), mine.Token);
            if (response.Error is null)
            {
                kept.Keep(request, new SentExchange(call.Headers, response.RequestBody, response));
            }
            // Held to the schema its app's document gives it, where the folder runs that app on this machine and it describes itself.
            OpenApiDocument? document = parts.DocumentOf is { } of && Uri.TryCreate(call.Url, UriKind.Absolute, out Uri? sent) && WebAddress.OnThisMachine(sent)
                ? await of(sent, mine.Token) : null;
            IReadOnlyList<SchemaBreak> breaks = document is null ? [] : OpenApiSources.Check(document, call.Method, call.Url, response);
            shown.Show(response, [.. criteria.Select(c => c.Check(response))], breaks);
            string status = response.Status.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // A request with no name is said by the URL it went to, its variables filled.
            string named = request.Name.Length > 0 ? request.Name : url;
            Told(shown.Passed, response.Error is { } error ? EndpointWords.TestFailed(named, error)
                : shown.Passed || (breaks.Count == 0 && criteria.All(c => ReferenceEquals(c, Expectation.Answered))) ? EndpointWords.TestAnswered(named, status, response.Reason, Durations.Words(response.Elapsed))
                : EndpointWords.TestAnsweredUnexpected(named, status, response.Reason, Durations.Words(response.Elapsed)));
            return EndpointSent.Answered;
        }
        catch (OperationCanceledException)
        {
            Refuse(EndpointWords.StoppedUnanswered);
            return EndpointSent.Withheld;
        }
        finally
        {
            if (sending == mine)
            {
                sending = null;
            }
        }

        // What it came to, said in the status bar in place of its last stage, and to an agent's action.
        void Told(bool passed, Words said)
        {
            testing.Tell(passed, said);
            parts.Say(said);
        }

        // Not sent: why, in its answer's pane and as what it came to.
        void Refuse(Words why)
        {
            shown.Refused(why);
            Told(false, why);
        }
    }

    /// <summary>The offer where a request variable's request has not been sent: that request sent as Test sends it, then,
    /// once it is answered, the one refused again (<paramref name="again"/>), as it was asked for.</summary>
    private async Task SendFirstAsync(EndpointRequest first, HttpFile file, Func<Task>? again)
    {
        if (await TestAsync(first, null, file) == EndpointSent.Answered && again is not null)
        {
            await again();
        }
    }

    /// <summary>A body for a request written with none, from the document the app it goes to last gave the folder, its address
    /// read in the environment chosen, off the window's thread; null where none is known. Nothing is sent.</summary>
    internal async Task<string?> SchemaBodyAsync(EndpointRequest request)
    {
        UiThread.Check();
        if (parts.KnownDocument is not { } known || OpenApiRequests.RoutePath(request.Url) is not { } path)
        {
            return null;
        }
        HttpFile file = FileOf(request);
        string? environment = Environment;
        string? folder = root;
        string url = await BackgroundWork.Run(() => HttpVariables.Resolve(request.Url, HttpVariables.For(file, environment, folder), new HttpVariables.Filling()).Trim());
        return Uri.TryCreate(EndpointClient.WithScheme(url), UriKind.Absolute, out Uri? app) ? OpenApiRequests.BodyFor(known(app), request.Method, path) : null;
    }

    /// <summary>The web project of the row chosen: its heading's, or a route's.</summary>
    public string? ChosenProject => list.SelectedItem switch
    {
        ProjectRow project => project.Path,
        WebRoute route => route.Project,
        _ => null,
    };

    /// <summary>The test under way, or null.</summary>
    public Working? Busy => parts.Work.Of(AppActions.TestEndpoint);

    /// <summary>The question a test asks now, for the tests.</summary>
    public EndpointQuestionDialog? Question { get; private set; }

    /// <summary>The request chosen in the list, which Test Request tests.</summary>
    public EndpointRequest? Chosen => list.SelectedItem as EndpointRequest;

    /// <summary>Stops a test under way, as the folder closes.</summary>
    public void Stop() => sending?.Cancel();

    private HttpFile FileOf(EndpointRequest request) =>
        files.FirstOrDefault(f => f.Path == request.File) ?? new HttpFile(request.File, new Dictionary<string, string>(), []);

    /// <summary>A request's last outcome is kept by its name, else its method and URL as written, so it stays with it as
    /// lines move.</summary>
    private static (string File, string Request) OutcomeKey(EndpointRequest request) =>
        (request.File, request.Name.Length > 0 ? "# @name " + request.Name : $"{request.Method} {request.Url}");

    /// <summary>A route's, by its project and title, as its request may be in no file.</summary>
    private static (string File, string Request) OutcomeKey(WebRoute route) => (route.Project, RouteRequests.Title(route));

    /// <summary>What a route's arrow does: it sends at once, or asks for its values first.</summary>
    private static Words SendWords(WebRoute route) => RouteRequests.Asks(route) ? EndpointWords.SendRequestAsks : EndpointWords.SendRequest;

    /// <summary>The menu item that writes a route's request in its project's .http file, greyed where a file has one.</summary>
    private MenuItem SaveItem(WebRoute route)
    {
        HttpFile? has = files.FirstOrDefault(f => PathNames.IsUnder(f.Path, Path.GetDirectoryName(route.Project)!) && f.Requests.Any(r => RouteRequests.Calls(r, route)));
        return ListMenus.Item(EndpointWords.SaveRequestIn(Words.Verbatim(Path.GetFileName(RouteRequests.FileFor(route.Project)))), () => RouteSaveRequested?.Invoke(this, route),
            has is null ? null : EndpointWords.RouteHasRequest(Words.Verbatim(Path.GetFileName(has.Path))));
    }

    /// <summary>Goes to the chosen request in its file, or the chosen route in its code; false for a heading, which goes
    /// nowhere.</summary>
    private bool GoToChosen()
    {
        if (list.SelectedItem is WebRoute route)
        {
            RouteGoToRequested?.Invoke(this, route);
        }
        else if (list.SelectedItem is EndpointRequest chosen)
        {
            GoToRequested?.Invoke(this, chosen);
        }
        return list.SelectedItem is WebRoute or EndpointRequest;
    }

    /// <summary>Tests the chosen request, or sends the chosen route one; a heading opens or closes.</summary>
    private void SendChosen()
    {
        if (list.SelectedItem is WebRoute route)
        {
            RouteSendRequested?.Invoke(this, route);
        }
        else if (list.SelectedItem is EndpointRequest chosen)
        {
            IdeErrors.Observe(TestAsync(chosen));
        }
        else if (list.SelectedItem is HeadingRow heading)
        {
            Toggle(heading);
        }
    }

    /// <summary>A row for whichever heading, request or route the list hands its container: a file's or project's chevron,
    /// icon and name; a request's Test and Edit and Send, its last outcome, its method and title (a named one's URL after it,
    /// muted); a route's last outcome, method, template, what declares it (muted), and both buttons where a request can reach
    /// it.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<object>(Toggle);
        chevron.Expands = true;
        Action turned = () => chevron.IsOpen = chevron.DataContext is not HeadingRow shown || IsOpen(shown);
        chevron.AttachedToVisualTree += (_, _) => HeadingsTurned += turned;
        chevron.DetachedFromVisualTree += (_, _) => HeadingsTurned -= turned;
        RowIcon headingIcon = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock headingName = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ShrinkingRow heading = new() { Height = ListRow.Height, Margin = new Thickness(0, 0, Gaps.Normal, 0), Children = { chevron, headingIcon, headingName } };
        Panel row = new();
        (DockPanel request, Action<EndpointRequest> showRequest) = RequestRow(row);
        (DockPanel route, Action<WebRoute> showRoute) = RouteRow(row);
        row.Children.Add(heading);
        row.Children.Add(request);
        row.Children.Add(route);
        return row.Showing<object>(item =>
        {
            heading.IsVisible = item is HeadingRow;
            chevron.IsOpen = item is not HeadingRow under || IsOpen(under);
            request.IsVisible = item is EndpointRequest;
            route.IsVisible = item is WebRoute;
            switch (item)
            {
                case FileRow file:
                    headingIcon.DataKey = IconKeys.DocumentText;
                    headingName.Text = file.Name;
                    ShownWords.Set(heading, ToolTip.TipProperty, Words.Verbatim(file.Path));
                    break;
                case ProjectRow project:
                    headingIcon.DataKey = IconKeys.Endpoints;
                    headingName.Text = project.Name;
                    ShownWords.Set(heading, ToolTip.TipProperty, Words.Verbatim(project.Path));
                    break;
                case EndpointRequest shown:
                    showRequest(shown);
                    break;
                case WebRoute shown:
                    showRoute(shown);
                    break;
            }
        });
    }

    /// <summary>What a request's and a route's line have alike, for what shows one in it.</summary>
    private sealed record SentLine(DockPanel Line, ShrinkingRow Buttons, Button Send, Border Method, Action ShowOutcome);

    /// <summary>The line a request and a route are listed in: what its last send came to, its method, its <paramref name="words"/>
    /// in the room left, and at its end the buttons that send it and open it to be changed first, acting on what the row
    /// shows.</summary>
    private SentLine LineOf<T>(Control row, (string Send, string Edit) names, Words tip, Action<T> send, Action<T> edit, Func<T, bool?> last, params Control[] words)
        where T : class
    {
        Button sends = ToolButtons.Coloured(IconKeys.Run, TokenKeys.Run, tip, () => On(send));
        Button edits = ToolButtons.Of(IconKeys.Edit, EndpointWords.InteractiveTest, () => On(edit));
        sends.Name = names.Send;
        edits.Name = names.Edit;
        ShrinkingRow buttons = new() { Spacing = Gaps.Hair, VerticalAlignment = VerticalAlignment.Center, Children = { sends, edits } };
        DockPanel.SetDock(buttons, Dock.Right);
        RowIcon outcome = OutcomeIcon(() => row.DataContext is T shown ? last(shown) : null, out Action showOutcome);
        Border method = MethodTag(string.Empty);
        DockPanel.SetDock(method, Dock.Left);
        DockPanel line = new() { Height = ListRow.Height, Margin = new Thickness(RowExpander.Column, 0, Gaps.Tight, 0), Children = { buttons, outcome, method } };
        line.Children.AddRange(words);
        return new SentLine(line, buttons, sends, method, showOutcome);

        void On(Action<T> act)
        {
            if (row.DataContext is T shown)
            {
                act(shown);
            }
        }
    }

    /// <summary>A request's line in a row, and what shows a request in it; its buttons act on the request the row shows.</summary>
    private (DockPanel Line, Action<EndpointRequest> Show) RequestRow(Control row)
    {
        // A request is heard by its title, after its method.
        TextBlock title = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        // What follows the title (a named request's URL, an unnamed one's address) shows after it, muted, where it fits whole.
        TextBlock url = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center };
        url.Classes.Add(StyleClasses.Muted);
        ShrinkingRow.SetKeepsWidth(title, true);
        ShrinkingRow.SetGoesWhole(url, true);
        // The title takes what the row leaves, so a narrow window ends it in an ellipsis and keeps the buttons.
        ShrinkingRow words = new() { Spacing = Gaps.Normal, VerticalAlignment = VerticalAlignment.Center, Children = { title, url } };
        SentLine line = LineOf<EndpointRequest>(row, ("endpointTest", "endpointInteractive"), EndpointWords.Test,
            request => IdeErrors.Observe(TestAsync(request)), request => InteractiveRequested?.Invoke(this, request), Outcome, words);
        string? methodColour = MethodColour(string.Empty);
        return (line.Line, request =>
        {
            line.ShowOutcome();
            ShowMethod(line.Method, ref methodColour, request.Method);
            (string lead, string after) = request.ShownIn(FileOf(request));
            title.Text = lead;
            ShownWords.Set(line.Line, ToolTip.TipProperty, Words.Verbatim($"{request.Method} {request.Url}"));
            title.MaxWidth = request.Name.Length > 0 ? 220 : double.PositiveInfinity;
            url.IsVisible = after.Length > 0;
            url.Text = after;
        });
    }

    /// <summary>A row's icon of what its last send came to, its room kept while there is none, so nothing moves as one comes;
    /// and what shows it.</summary>
    private RowIcon OutcomeIcon(Func<bool?> last, out Action show)
    {
        RowIcon outcome = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(outcome, Dock.Left);
        // Recording an answer leaves the request and its row in place. Only visible icons need to hear it.
        Action showing = () =>
        {
            bool? passed = last();
            outcome.DataKey = passed is not { } done ? null : done ? IconKeys.TestPassed : IconKeys.TestFailed;
            outcome.ForegroundKey = passed is not { } ran ? null : ran ? TokenKeys.Test_Passed : TokenKeys.Test_Failed;
        };
        outcome.AttachedToVisualTree += (_, _) => OutcomesChanged += showing;
        outcome.DetachedFromVisualTree += (_, _) => OutcomesChanged -= showing;
        show = showing;
        return outcome;
    }

    /// <summary>A route's line in a row, and what shows a route in it: its last outcome, its method, its template, what declares
    /// it (muted), and Send and Edit and Send where a request can reach it, which act on the route the row shows.</summary>
    private (DockPanel Line, Action<WebRoute> Show) RouteRow(Control row)
    {
        // The template first: what declares it takes the room it leaves, and goes before the template ends in an ellipsis.
        TextBlock template = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        DockPanel.SetDock(template, Dock.Left);
        TextBlock kind = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, Gaps.Tight, 0), TextAlignment = TextAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis };
        kind.Classes.Add(StyleClasses.Muted);
        SentLine line = LineOf<WebRoute>(row, ("routeSend", "routeEdit"), EndpointWords.SendRequest,
            route => RouteSendRequested?.Invoke(this, route), route => RouteEditRequested?.Invoke(this, route), Outcome, template, kind);
        string? methodColour = MethodColour(string.Empty);
        return (line.Line, route =>
        {
            line.ShowOutcome();
            line.Buttons.IsVisible = RouteRequests.Sendable(route);
            ToolButtons.Tip(line.Send, SendWords(route));
            ShowMethod(line.Method, ref methodColour, route.Kind == RouteKinds.SignalR ? "HUB" : route.Methods.Count == 0 ? "ANY" : route.Methods[0]);
            template.Text = route.Template + (route.Query is { } query ? "?" + query : string.Empty);
            kind.IsVisible = mixed.Contains(route.Project);
            kind.Text = route.Kind;
            ShownWords.Set(line.Line, ToolTip.TipProperty, EndpointWords.RouteTipOfKind(Words.Code(RouteRequests.Title(route)), Words.Code(route.Handler), Words.Verbatim(route.Kind)));
        });
    }

    /// <summary>Shows a method in a tag <see cref="MethodTag"/> made, its colour bound anew only for another colour.</summary>
    private static void ShowMethod(Border tag, ref string? colour, string method)
    {
        TextBlock text = Tags.WordsOf(tag);
        text.Text = method;
        text.Resource(TextBlock.ForegroundProperty, ref colour, MethodColour(method));
    }

    /// <summary>A method's tag, in its method's colour.</summary>
    internal static Border MethodTag(string method)
    {
        Border tag = Tags.Method(method);
        TextBlock text = Tags.WordsOf(tag);
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(MethodColour(method)));
        tag.Margin = new Thickness(0, 0, Gaps.Normal, 0);
        return tag;
    }

    /// <summary>The colour a method's tag shows its name in.</summary>
    internal static string MethodColour(string method) => method switch
    {
        "GET" => TokenKeys.Test_Passed,
        "POST" => TokenKeys.Link,
        "PUT" => TokenKeys.Warning,
        "PATCH" => TokenKeys.Syntax_Number,
        "DELETE" => TokenKeys.Error,
        "QUERY" => TokenKeys.Syntax_Method,
        _ => TokenKeys.TextMuted,
    };
}
