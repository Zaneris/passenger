using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.App.Aspire;

/// <summary>A resource of the Aspire window's list at its depth: a parent's children are listed under it, opened and
/// closed by its chevron.</summary>
public sealed record AspireRow(AspireResource Resource, int Depth, bool Expands, bool Expanded) : ITreeRow
{
    bool ITreeRow.IsExpanded => Expanded;

    /// <summary>Whether its run left it unstarted, as its configuration says Don't start: Not started, never a failure.</summary>
    public bool LeftUnstarted { get; init; }
}

/// <summary>The Aspire window over an AppHost's resources: an icon toolbar of the window's actions, the resources as rows
/// (<see cref="RunRows"/>: a chevron over a parent's children, the state's dot, health's tag and addresses as links), the
/// chosen one's metrics (<see cref="MetricsPane"/>) and Details (<see cref="AspireDetailsPane"/>), the AppHost's graph
/// (<see cref="AspireGraph"/>), the resources' consoles
/// merged (<see cref="MergedLog"/>), the dashboard's structured logs and traces (<see cref="TelemetryView"/>'s pages), and the
/// AppHost's own console, on the frame of a run's windows (<see cref="RunWindowFrame"/>). A view of the session's
/// <see cref="AspireModel"/>, built as the window is first shown.</summary>
public sealed class AspireView : DockPanel, IDisposable, IRunWindow
{
    private const string LogTab = AspireModel.LogTab;
    private const string TelemetryTab = AspireModel.TelemetryTab;
    private const string StatsTab = AspireModel.StatsTab;

    private readonly TextBlock status = new() { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly EmptyState empty = new();
    private readonly List<(Button Button, string Action)> tools = [];
    private readonly Button commands;
    private readonly ContentControl page = new();
    private readonly ContentControl appHostConsole = new();
    private readonly TextBlock readiness = new WrappingWords { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Normal, Gaps.Small) };
    private readonly ToolTabs.Strip<string> tabs;
    private readonly Dictionary<string, Control> pages;
    private readonly TextBlock consoleStatus = Said();
    private AspireModel model;
    private bool updating;
    private bool disposed;

    /// <summary>Each shown resource's console stream, by its name: the generation it reads, what ends it and, once it is over, how it ended.</summary>
    private readonly Dictionary<string, (string Generation, CancellationTokenSource Cancel, Words? Ended)> consoleStreams = new(StringComparer.Ordinal);
    private (string Name, string Words)[] offeredConsoles = [];

    /// <summary>Whether the console shows its streams' lines from their start, so a stream that comes or restarts adds its
    /// own after them; false once they are stopped, the next update reading the console again whole.</summary>
    private bool consoleLive;
    private int consoleGeneration;
    private Func<string, bool>? requestAction;
    private Func<string, MenuItem>? actionItem;

    /// <summary>The Graph tab's page, the graph under its zoom bar, whose menu copies it as Mermaid once the window's actions
    /// are bound.</summary>
    private readonly Control graphPage;

    public AspireView(AspireModel model)
    {
        this.model = model;
        AppSelector = new ToolDropDown(AspireWords.NoAppHostRunning) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Small, 0) };
        // Each AppHost in Passenger's words, its state too, said again as the language changes.
        ReusedRows.Use(AppSelector, () =>
        {
            TextBlock said = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            return said.Showing<AspireApp>(app => ShownWords.Set(said, TextBlock.TextProperty, app.Said));
        });
        ShownWords.Set(AppSelector, AutomationProperties.NameProperty, AspireWords.AppHostSelector);
        ShownWords.Set(AppSelector, ToolTip.TipProperty, AspireWords.AppHostSelectorTip);
        DashboardLink = new Button { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = AspireWords.Dashboard, Name = "aspireDashboard",
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Small, 0), IsVisible = false };
        DashboardLink.Click += (_, _) => Request(AppActions.AspireDashboard);
        ToolFlow bar = RunWindowFrame.Tools(AppSelector, DashboardLink);
        // Its Refresh, then the service actions (titled once bound), then the resource's own.
        foreach ((string action, string icon, Words tip) in (ReadOnlySpan<(string, string, Words)>)[
            (AppActions.AspireDiscover, IconKeys.Search, AspireWords.DiscoverTip),
            (AppActions.AspireRefresh, IconKeys.Rerun, AspireWords.RefreshTip),
            .. RunWindows.ServiceActions.Select(service => (service.Action, service.Icon, Words.Verbatim(service.Action))),
            (AppActions.AspireCommand, IconKeys.Menu, AspireWords.CommandsTip),
            (AppActions.AspireOpenLink, IconKeys.Endpoints, AspireWords.OpenLinkTip),
            (AppActions.AspireSource, IconKeys.DocumentText, AspireWords.SourceTip),
            (AppActions.AspireContainer, IconKeys.Containers, AspireWords.ContainerTip)])
        {
            Button button = ToolButtons.Of(action, icon, tip, Request);
            tools.Add((button, action));
            bar.Children.Add(button);
        }
        commands = tools.Single(t => t.Action == AppActions.AspireCommand).Button;
        ToolFlow.SetFills(status, new ToolLayout.Fills(120));
        bar.Children.Add(status);

        ResourceList = new TreeList
        {
            Classes = { StyleClasses.Tree },
        };
        RunRows.Use<AspireRow>(ResourceList, Row, row => this.model.Toggle(row), uri => Browse?.Invoke(uri), "aspireUrl");
        ShownWords.Set(ResourceList, AutomationProperties.NameProperty, AspireWords.ResourcesName);
        ResourceList.SelectionChanged += (_, _) =>
        {
            if (!updating && !this.model.Filling)
            {
                this.model.Choose(ResourceList.SelectedItem as RunItem<AspireRow>);
                RowChosen?.Invoke(this, EventArgs.Empty);
                ActionsChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        RunRows.Toggles<AspireRow>(ResourceList, row => this.model.Toggle(row), new ListActs { Source = () => Request(AppActions.AspireSource) });
        ListMenus.Attach(ResourceList, RowMenu);
        AppSelector.SelectionChanged += (_, _) =>
        {
            ShownWords.Set(AppSelector, ToolTip.TipProperty, (AppSelector.SelectedItem as AspireApp)?.Said ?? AspireWords.ChooseAppHost);
            if (!updating)
            {
                this.model.ChooseApp(AppSelector.SelectedItem as AspireApp);
            }
        };

        Details = new AspireDetailsPane(uri => Browse?.Invoke(uri), OpenFile, name => this.model.ChooseNamed(name));
        Graph = new AspireGraph(name => this.model.ChooseNamed(name));
        Log = new MergedLog("aspireLogFind", consoleStatus);
        Log.Toggled += (_, _) => UpdateConsole(again: true);
        // A log's trace and a span's logs are the window's actions here, as its other buttons are.
        Telemetry = new TelemetryView(AppActions.AspireShowTrace, AppActions.AspireShowRelatedLogs, id => requestAction?.Invoke(id) == true);
        Telemetry.LinkClicked += (_, link) => LinkClicked?.Invoke(this, link);
        Telemetry.PageWanted += (_, _) => this.model.ShowPage(TelemetryTab);
        Telemetry.ShownChanged += (_, _) => UpdateTelemetry();
        Console.LinkClicked += (_, link) => LinkClicked?.Invoke(this, link);

        pages = new(StringComparer.Ordinal)
        {
            [LogTab] = Log,
            [StatsTab] = Metrics,
            [AspireModel.DetailsTab] = Details,
            [AspireModel.GraphTab] = graphPage = Zoomable(Graph),
            [TelemetryTab] = Telemetry.Both,
            [AspireModel.AppHostTab] = WithHeader(readiness, appHostConsole),
        };
        tabs = RunWindowFrame.Build(this, bar, new Panel { Children = { ResourceList, empty } }, page, AspireModel.Pages, AspireModel.PageAction, "aspire", Request);
        DetachedFromVisualTree += (_, _) => this.model.SetDisplayVisible(false);
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && !IsVisible)
            {
                this.model.SetDisplayVisible(false);
            }
        };
        Follow(model);
        ShowAll();
    }

    public ComboBox AppSelector { get; }

    /// <summary>The chosen AppHost's dashboard, opened signed in, shown while Passenger runs it and knows where it opens.</summary>
    public Button DashboardLink { get; }

    /// <summary>The resources, each a row (<see cref="AspireRow"/>) at its depth.</summary>
    public TreeList ResourceList { get; }

    /// <summary>The chosen resource's Details tab.</summary>
    public AspireDetailsPane Details { get; }

    /// <summary>The AppHost's resources at once, the Graph tab.</summary>
    public AspireGraph Graph { get; }

    /// <summary>The chosen resource's metrics, the Stats tab, read only while it is shown.</summary>
    public MetricsPane Metrics { get; } = new();

    /// <summary>The resources' consoles merged, a toggle each, with Find.</summary>
    public MergedLog Log { get; }

    public Editors.FindBar Find => Log.Find;
    public OutputView Console => Log.Console;

    /// <summary>The AppHost's structured logs and traces.</summary>
    public TelemetryView Telemetry { get; }
    public ListBox StructuredLogs => Telemetry.StructuredLogs;
    public ListBox TraceList => Telemetry.TraceList;
    public ListBox SpanList => Telemetry.SpanList;

    /// <summary>The window's toolbar buttons, by the actions they run.</summary>
    public IReadOnlyDictionary<string, Button> Tools => tools.ToDictionary(t => t.Action, t => t.Button);

    /// <inheritdoc/>
    public IReadOnlyList<(Button Button, string Action)> ToolbarActions => tools;

    /// <inheritdoc/>
    public event EventHandler? ActionsChanged;

    /// <summary>Opens an address in the browser (the window's one way to it).</summary>
    public Action<Uri>? Browse { get; set; }

    /// <summary>A person chose a resource's row (a click, the keys), never the list read again.</summary>
    public event EventHandler? RowChosen;
    public event EventHandler<LinkTarget>? LinkClicked;

    /// <summary>Shows another session's model, what the last one streamed let go.</summary>
    public void Bind(AspireModel next)
    {
        UiThread.Check();
        if (next == model)
        {
            return;
        }
        Unfollow(model);
        model = next;
        Follow(next);
        StopConsole();
        offeredConsoles = [];
        Log.Offer([], forget: true);
        ClearTelemetry();
        ShowAll();
    }

    private void Follow(AspireModel followed)
    {
        followed.AppsChanged += OnAppsChanged;
        followed.RowsChanged += OnRowsChanged;
        followed.StatusChanged += OnStatusChanged;
        followed.AppHostChanged += OnAppHostChanged;
        followed.PageShown += OnPageShown;
        followed.StreamsDue += OnStreamsDue;
        followed.Reading += OnReading;
        followed.AppReset += OnAppReset;
    }

    private void Unfollow(AspireModel followed)
    {
        followed.AppsChanged -= OnAppsChanged;
        followed.RowsChanged -= OnRowsChanged;
        followed.StatusChanged -= OnStatusChanged;
        followed.AppHostChanged -= OnAppHostChanged;
        followed.PageShown -= OnPageShown;
        followed.StreamsDue -= OnStreamsDue;
        followed.Reading -= OnReading;
        followed.AppReset -= OnAppReset;
    }

    /// <summary>Everything the model holds, as the view is built or bound to another.</summary>
    private void ShowAll()
    {
        updating = true;
        try
        {
            ResourceList.ItemsSource = model.Items;
        }
        finally
        {
            updating = false;
        }
        ShowApps();
        ShowRows(reveal: false);
        ShowStatus();
        ShowAppHost();
        ShowPage(another: true);
    }

    private void OnAppsChanged(object? sender, EventArgs e) => ShowApps();
    private void OnRowsChanged(object? sender, bool reveal) => ShowRows(reveal);
    private void OnStatusChanged(object? sender, EventArgs e) => ShowStatus();
    private void OnAppHostChanged(object? sender, EventArgs e) => ShowAppHost();
    private void OnPageShown(object? sender, bool another) => ShowPage(another);

    private void OnStreamsDue(object? sender, EventArgs e)
    {
        UpdateConsole();
        UpdateTelemetry();
        UpdateMetrics();
    }

    private void OnReading(object? sender, EventArgs e)
    {
        StopConsole();
        ClearTelemetry();
    }

    private void OnAppReset(object? sender, EventArgs e)
    {
        StopConsole();
        offeredConsoles = [];
        Log.Offer([], forget: true);
        ClearTelemetry();
        UpdateTelemetry();
    }

    private void ShowApps()
    {
        updating = true;
        try
        {
            AppSelector.ItemsSource = model.Apps;
            AppSelector.SelectedItem = model.SelectedApp;
        }
        finally
        {
            updating = false;
        }
        ShownWords.Set(AppSelector, ToolTip.TipProperty, model.SelectedApp?.Said ?? AspireWords.ChooseAppHost);
        ActionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ShowRows(bool reveal)
    {
        updating = true;
        try
        {
            ResourceList.SelectedItem = model.ChosenItem;
        }
        finally
        {
            updating = false;
        }
        if (reveal && model.ChosenItem is { } chosen)
        {
            ResourceList.ScrollIntoView(chosen);
        }
        ShowEmpty();
        Details.Show(model.SelectedResource, model.Chosen?.LeftUnstarted == true, model.ResourceSnapshots);
        Graph.Show(model.ResourceSnapshots);
        UpdateMetrics();
        ActionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>What the window says of its AppHost and resources: beside the toolbar, and in the list's place while it is empty.</summary>
    private void ShowStatus()
    {
        ShownWords.Set(status, TextBlock.TextProperty, model.Status);
        ShownWords.Set(status, ToolTip.TipProperty, model.Status);
        ShowEmpty();
    }

    private void ShowEmpty()
    {
        empty.Say(model.Status);
        empty.IsVisible = model.Items.Count == 0;
    }

    private void ShowAppHost()
    {
        ShownWords.Set(readiness, TextBlock.TextProperty, model.ContainerStatus);
        DashboardLink.IsVisible = model.Dashboard is not null;
        ShownWords.Set(DashboardLink, ToolTip.TipProperty, model.Dashboard is { } dashboard ? AspireWords.DashboardTip(dashboard.AbsoluteUri) : null);
        if (appHostConsole.Content == model.AppHostConsole)
        {
            return;
        }
        if (appHostConsole.Content is OutputView previous)
        {
            previous.LinkClicked -= AppHostLinkClicked;
            previous.ActionRequested -= AppHostAsked;
        }
        appHostConsole.Content = model.AppHostConsole;
        if (model.AppHostConsole is { } output)
        {
            output.LinkClicked += AppHostLinkClicked;
            output.ActionRequested += AppHostAsked;
        }
    }

    private void AppHostLinkClicked(object? sender, LinkTarget link) => LinkClicked?.Invoke(this, link);

    private void AppHostAsked(object? sender, string action) => Request(action);


    /// <summary>The project of the AppHost whose resources are shown; null with none.</summary>
    public string? ShownAppHost => model.SelectedApp?.AppHostPath;

    private string? AppHostFolder() => model.SelectedApp is { } app ? Path.GetDirectoryName(app.AppHostPath) : null;

    /// <summary>Has the resources' console find and name the paths their programs name as every program's console does, from
    /// the folder <paramref name="session"/> has open, the chosen AppHost's folder first (<see cref="ConsoleLinks.Follow"/>).</summary>
    public void FollowLinks(Func<ProjectSession> session)
    {
        Console.Links.Follow(session, AppHostFolder);
        Telemetry.FollowLinks(session, AppHostFolder);
    }

    private void ShowPage(bool another)
    {
        tabs.Choice = model.ShownPage;
        page.Content = pages[model.ShownPage];
        if (another)
        {
            UpdateConsole();
            UpdateTelemetry();
            UpdateMetrics();
        }
    }

    /// <summary>The window's actions run by the toolbar's buttons (each showing its work), the tabs and the rows' menus, whose
    /// items <paramref name="item"/> makes as the window's row menus make them (greyed with why).</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public void BindActions(ActionRegistry actions, Func<string, bool> request, Func<string, MenuItem> item)
    {
        if (requestAction is not null)
        {
            throw new InvalidOperationException("Aspire actions are already bound.");
        }
        requestAction = request;
        actionItem = item;
        ContextMenu graphMenu = new();
        graphMenu.Opening += (_, _) => graphMenu.ItemsSource = (Control[])[item(AppActions.AspireGraphMermaid)];
        graphPage.ContextMenu = graphMenu;
        foreach ((Button button, string action) in tools)
        {
            ActionTips.Set(button, action, actions[action]?.Title ?? (Words?)(ToolTip.GetTip(button) as string) ?? action);
        }
    }

    /// <summary>The chosen resource's addresses as a menu under the toolbar's button, each opened in the browser.</summary>
    public void ShowEndpointChoices()
    {
        if (model.SelectedResource is not { } resource)
        {
            return;
        }
        ContextMenu menu = new();
        foreach (Uri target in AspireModel.Links(resource))
        {
            menu.Items.Add(ListMenus.Item(target.AbsoluteUri, () => model.AskLink(target, () => requestAction?.Invoke(AppActions.AspireOpenLink))));
        }
        menu.Open(tools.Single(t => t.Action == AppActions.AspireOpenLink).Button);
    }

    private void OpenFile(string path) => LinkClicked?.Invoke(this, new FileLink(path, new TextPosition(0, 0)));

    public void OpenFind() => Find.Open(replace: false);

    public void ShowSelectedTrace() => Telemetry.ShowSelectedTrace();

    public void ShowRelatedLogs() => Telemetry.ShowRelatedLogs();

    /// <summary>The chosen resource's commands as a menu under the toolbar's button.</summary>
    public void ShowCommandChoices()
    {
        if (model.Selection is not { } selected)
        {
            return;
        }
        ContextMenu menu = new() { ItemsSource = CommandItems(selected) };
        menu.Open(commands);
    }

    /// <summary>A resource's commands as menu items, those it advertises disabled (or that need a form the CLI must give) greyed.</summary>
    private IReadOnlyList<Control> CommandItems(AspireSelection selected) =>
    [
        .. selected.Resource.Commands.Where(command => !command.Hidden).OrderBy(Order).Select(command =>
        {
            string? whyNot = (model.EndsNow?.Invoke(selected, command.Name) == true ? null
                : model.Executing ? Refusals.CommandRunning
                : !command.Enabled ? Refusals.CommandDisabled
                : command.HasArguments && model.ArgumentCommand is null ? AspireWords.CommandNeedsArguments
                : null)?.Shown;
            MenuItem item = ListMenus.Item(command.DisplayName, () => model.AskCommand(selected, command.Name, () => requestAction?.Invoke(AppActions.AspireCommand)), whyNot);
            if (whyNot is null)
            {
                ShownWords.Set(item, ToolTip.TipProperty, Words.Verbatim(command.Description ?? command.Name));
            }
            return (Control)item;
        }),
    ];

    private static int Order(AspireResourceCommand command) => JsonMembers.Number(command.Data, "sortOrder") ?? 0;

    private void StopConsole()
    {
        consoleGeneration++;
        consoleLive = false;
        foreach ((_, CancellationTokenSource cancel, _) in consoleStreams.Values)
        {
            cancel.Cancel();
            cancel.Dispose();
        }
        consoleStreams.Clear();
    }

    /// <summary>Streams the consoles of the resources whose toggles are on into the merged log while the Console page shows.
    /// A resource that comes, or restarts (another generation), has its own stream started and its lines added after those
    /// shown, one that goes has its stream ended, and the rest stream on; the console is cleared and every stream read again
    /// from its start only when it was stopped (hidden, another tab, Refresh) or <paramref name="again"/> (a toggle turned)
    /// asks, so one resource's restart never reads the others' backlogs again.</summary>
    private void UpdateConsole(bool again = false)
    {
        UiThread.Check();
        if (disposed || model.IsDisposed || !model.IsDisplayed || model.ShownPage != LogTab || model.SelectedApp is not { } app || model.ConsoleProvider is not { } provider)
        {
            StopConsole();
            return;
        }
        AspireResource[] offered = model.Visible();
        if (!again)
        {
            (string Name, string Words)[] sources = [.. offered.Select(resource => (resource.Name, resource.DisplayName))];
            if (!sources.SequenceEqual(offeredConsoles))
            {
                offeredConsoles = sources;
                Log.Offer(sources, forget: false);
            }
        }
        AspireResource[] shown = [.. offered.Where(resource => Log.Shows(resource.Name))];
        if (again || !consoleLive)
        {
            StopConsole();
            consoleLive = true;
            Console.Clear();
        }
        HashSet<string> named = shown.Select(resource => resource.Name).ToHashSet(StringComparer.Ordinal);
        foreach ((string name, (string generation, CancellationTokenSource cancel, _)) in consoleStreams.ToArray())
        {
            if (!named.Contains(name) || shown.First(resource => resource.Name == name).Generation != generation)
            {
                cancel.Cancel();
                cancel.Dispose();
                consoleStreams.Remove(name);
            }
        }
        foreach (AspireResource resource in shown.Where(resource => !consoleStreams.ContainsKey(resource.Name)))
        {
            CancellationTokenSource reading = new();
            consoleStreams.Add(resource.Name, (resource.Generation, reading, null));
            AspireSelection selected = new(app.AppHostPath, resource);
            IAsyncEnumerable<IReadOnlyList<AspireConsoleLog>>? stream = provider(selected, reading.Token);
            if (stream is not null)
            {
                IdeErrors.Observe(ReadConsoleAsync(stream, consoleGeneration, selected, reading.Token));
            }
        }
        SayConsole();
    }

    /// <summary>What the console does, beside Find: live while any of its streams is, else how the last of them ended.</summary>
    private void SayConsole(Words? last = null)
    {
        bool over = consoleStreams.Count > 0 && consoleStreams.Values.All(stream => stream.Ended is not null);
        ShownWords.Set(consoleStatus, TextBlock.TextProperty, over ? last ?? consoleStreams.Values.Last().Ended! : AspireWords.LiveBounded);
    }

    /// <summary>Whether a stream still stands for its resource's console: the console not read again since it began and its
    /// resource's stream the one of its generation.</summary>
    private bool Streams(int version, AspireSelection selected, CancellationToken cancel) =>
        !disposed && model.IsDisplayed && !cancel.IsCancellationRequested && version == consoleGeneration && model.ShownPage == LogTab
        && model.SelectedApp?.AppHostPath == selected.AppHostPath
        && consoleStreams.TryGetValue(selected.Resource.Name, out (string Generation, CancellationTokenSource Cancel, Words? Ended) stream)
        && stream.Generation == selected.Resource.Generation;

    private async Task ReadConsoleAsync(IAsyncEnumerable<IReadOnlyList<AspireConsoleLog>> stream, int version,
        AspireSelection selected, CancellationToken cancel)
    {
        Words ended = AspireWords.ConsoleEnded;
        int? lastLineNumber = null;
        try
        {
            await foreach (IReadOnlyList<AspireConsoleLog> lines in stream.WithCancellation(cancel).ConfigureAwait(false))
            {
                await UiThread.InvokeAsync(() =>
                {
                    if (Streams(version, selected, cancel))
                    {
                        foreach (AspireConsoleLog line in lines)
                        {
                            if (line.LineNumber is { } lineNumber)
                            {
                                if (lastLineNumber is { } previous && lineNumber <= previous)
                                {
                                    continue;
                                }
                                lastLineNumber = lineNumber;
                            }
                            Console.Sink.Write($"[{selected.Resource.DisplayName}] {line.Content}\n", line.IsError ? ConsoleStream.Error : ConsoleStream.Output);
                        }
                    }
                    return true;
                }).WaitAsync(cancel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            ended = AspireWords.ConsoleStopped;
        }
        catch (Exception error) when (AspireModel.Expected(error))
        {
            ended = AspireWords.ConsoleUnavailable;
        }
        if (!cancel.IsCancellationRequested)
        {
            UiThread.Post(() =>
            {
                if (Streams(version, selected, cancel))
                {
                    consoleStreams[selected.Resource.Name] = consoleStreams[selected.Resource.Name] with { Ended = ended };
                    SayConsole(ended);
                }
            });
        }
    }

    private void UpdateTelemetry() =>
        Telemetry.Watch(!disposed && !model.IsDisposed && model.IsDisplayed && model.SelectedApp is { } selected ? model.TelemetryProvider?.Invoke(selected.AppHostPath) : null,
            model.ShownPage == TelemetryTab ? Telemetry.Shown : null);

    /// <summary>The chosen resource's metrics read while the Stats tab is shown and the window displayed, else none.</summary>
    private void UpdateMetrics()
    {
        if (disposed || model.IsDisposed || !model.IsDisplayed || model.ShownPage != StatsTab || model.Selection is not { } selected)
        {
            Metrics.Show(null, null, model.ShownPage == StatsTab && model.Items.Count > 0 ? AspireWords.ChooseToChart : null);
            return;
        }
        AspireResource resource = selected.Resource;
        string? none = (resource.State is AspireStates.Running ? null : Refusals.NotRunning(resource.DisplayName))?.Shown;
        Metrics.Show(resource.DisplayName, none is null ? model.ProgramOf?.Invoke(selected) : null, none);
    }

    private void ClearTelemetry()
    {
        Console.Clear();
        Telemetry.Clear();
        ShownWords.Set(consoleStatus, TextBlock.TextProperty, Words.Verbatim(string.Empty));
    }

    /// <summary>A resource's row (<see cref="RunRows"/>): its state's dot, what it runs after its name, its health's tag and
    /// its addresses as links.</summary>
    private static RunRow Row(AspireRow row)
    {
        AspireResource resource = row.Resource;
        return new RunRow(row.Depth, Words.Verbatim(resource.DisplayName))
        {
            Expands = row.Expands,
            Expanded = row.Expanded,
            State = row.LeftUnstarted ? RunState.Stopped : StateOf(resource),
            StateTip = row.LeftUnstarted ? AspireWords.NotStartedTip(AspireAppRun.NotStartedWhy)
                : resource.State == AspireStates.ValueMissing ? AspireWords.ValueMissingTip(AspireDetailsPane.ValueMissingWhy)
                : resource.IsUnsetParameter ? AspireWords.StateTip(AspireStates.Said(resource.State), AspireDetailsPane.UnsetWhy)
                : resource.State is null ? AspireWords.UnknownState : AspireStates.Said(resource.State),
            Health = AspireDetailsPane.Health(resource),
            Links = [.. AspireModel.Links(resource).Take(3).Select(url => new RunLink(url.Authority, url, url.AbsoluteUri))],
            Detail = Words.Verbatim(resource.Source is { } source ? Path.IsPathFullyQualified(source) ? Path.GetFileName(source) : source
                : resource.TypeShown ?? string.Empty),
            Tip = resource.Said,
        };
    }

    /// <summary>A resource's state as the dot says it: failed first (red), as Aspire's own style of it says or its state does
    /// (<see cref="AspireStates.IsFailed"/>), then running (unhealthy while a health report fails), between states, the rest
    /// stopped.</summary>
    private static RunState StateOf(AspireResource resource) =>
        AspireJson.String(resource.Data, "stateStyle") == "error" || AspireStates.IsFailed(resource.State) ? RunState.Failed
        : resource.State == AspireStates.Running ? ToolWindows.HealthStates.IsUnhealthy(resource.HealthStatus) ? RunState.Unhealthy : RunState.Running
        : AspireStates.IsBetween(resource.State) ? RunState.Between
        : RunState.Stopped;

    /// <summary>A row's menu: the service actions first (greyed with why on a resource that is no .NET service), then its
    /// commands, then its address, source and container.</summary>
    private IReadOnlyList<Control> RowMenu()
    {
        if (model.Selection is not { } selected || actionItem is not { } made)
        {
            return [];
        }
        Control Item(string id) => made(id);
        IReadOnlyList<Control> advertised = CommandItems(selected);
        return
        [
            .. RunWindows.ServiceActions.Select(service => Item(service.Action)),
            .. advertised.Count > 0 ? (Control[])[new Separator(), .. advertised] : [],
            new Separator(),
            Item(AppActions.AspireOpenLink),
            ListMenus.OnKey(made(AppActions.AspireSource), ListKeys.SourceKey),
            Item(AppActions.AspireContainer),
        ];
    }

    /// <summary>One of the window's actions asked for by a button or a tab, once bound.</summary>
    private void Request(string action) => requestAction?.Invoke(action);

    /// <summary>Shows the Telemetry tab on one of its pages, as a log's trace or a span's logs asks for it.</summary>
    public void ShowTelemetry(TelemetryPage shown)
    {
        model.ShowPage(TelemetryTab);
        Telemetry.ShowPage(shown);
    }

    private static TextBlock Said() => new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>The graph under its zoom bar, at the bar's end as every zoomed view's is.</summary>
    private static DockPanel Zoomable(AspireGraph graph)
    {
        ToolFlow bar = new() { Margin = new Thickness(Gaps.Normal, Gaps.Hair), Spacing = Gaps.Hair };
        bar.Children.AddRange([ToolFlow.Spring(), .. ZoomBar.Parts(graph)]);
        return WithHeader(ToolBars.Top(bar), graph);
    }

    private static DockPanel WithHeader(Control header, Control body)
    {
        DockPanel.SetDock(header, Dock.Top);
        return new DockPanel { Children = { header, body } };
    }

    public void Dispose()
    {
        UiThread.Check();
        if (!disposed)
        {
            disposed = true;
            Unfollow(model);
            if (appHostConsole.Content is OutputView shown)
            {
                shown.LinkClicked -= AppHostLinkClicked;
                shown.ActionRequested -= AppHostAsked;
            }
            appHostConsole.Content = null;
            Find.Detach();
            Telemetry.Dispose();
            Metrics.Stop();
            StopConsole();
        }
    }
}
